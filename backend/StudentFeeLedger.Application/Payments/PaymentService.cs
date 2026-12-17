using Microsoft.EntityFrameworkCore;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Application.Students;
using StudentFeeLedger.Domain.Entities;
using StudentFeeLedger.Domain.Exceptions;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Application.Payments;

public sealed record ReceivePaymentRequest(int? BranchId, long? Amount, DateTimeOffset? ReceivedAt);

public sealed record ReversePaymentRequest(string? Reason, int? BranchId);

public sealed record ReceiptDto(
    long PaymentId,
    string ReceiptNumber,
    long Amount,
    DateTimeOffset ReceivedAt,
    DateTimeOffset RecordedAt,
    long DueAfterPayment,
    int BranchId,
    string BranchCode,
    string BranchName,
    long StudentId,
    string StudentName,
    string StudentMobile,
    string ProgramName,
    long StudentNetPayable,
    ReversalDto? Reversal);

/// <summary>Outcome of an idempotent command: <c>Replayed</c> is true when an earlier result was returned.</summary>
public sealed record CommandResult<T>(T Value, bool Replayed);

public sealed class PaymentService
{
    private readonly IAppDbContext _db;
    private readonly TimeProvider _time;

    public PaymentService(IAppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    /// <summary>
    /// Receives a payment. Due validation, receipt-number allocation and the insert run in one
    /// transaction while holding the student's row lock, so concurrent cashiers (on any API
    /// instance) cannot overpay, and receipt numbers stay unique, sequential and gap-free.
    /// </summary>
    public async Task<CommandResult<ReceiptDto>> ReceiveAsync(
        long studentId, ReceivePaymentRequest request, Guid? idempotencyKey, CancellationToken ct)
    {
        new Validator()
            .Check(request.BranchId is > 0, "branchId", "Select the branch collecting this payment.")
            .Check(request.Amount is > 0, "amount", "Amount must be a positive whole taka amount.")
            .ThrowIfInvalid();

        var now = _time.GetUtcNow();
        var receivedAt = request.ReceivedAt?.ToUniversalTime() ?? now;
        if (receivedAt > now)
            throw new DomainException("future_received_at", "Received time cannot be in the future.");

        var branch = await _db.Branches.AsNoTracking()
            .Where(b => b.Id == request.BranchId)
            .Select(b => new { b.Id, b.Code })
            .FirstOrDefaultAsync(ct)
            ?? throw new RequestValidationException("branchId", "The selected branch does not exist.");

        long paymentId;
        bool replayed;

        await using (var tx = await _db.BeginTransactionAsync(ct))
        {
            if (!await _db.LockStudentForUpdateAsync(studentId, ct))
                throw new NotFoundException($"Student {studentId} was not found.");

            // Duplicate submission (double click / client retry): return the original payment.
            var previous = idempotencyKey is null ? null : await FindByKeyAsync(idempotencyKey.Value, ct);
            if (previous is not null)
            {
                EnsureSamePayment(previous, studentId, branch.Id, request.Amount!.Value);
                paymentId = previous.Id;
                replayed = true;
            }
            else
            {
                var due = await CurrentDueAsync(studentId, ct);

                // Validate before consuming a receipt number (a rollback would undo it anyway).
                if (due <= 0)
                    throw new DomainException("no_due", "This student has no outstanding due.");
                if (request.Amount!.Value > due)
                    throw new DomainException("overpayment",
                        $"Payment of {request.Amount.Value:N0} taka exceeds the current due of {due:N0} taka.");

                var sequence = await _db.NextReceiptSequenceAsync(branch.Id, ct);
                var receipt = ReceiptNumber.Format(branch.Code, sequence);

                var payment = Payment.Receive(studentId, branch.Id, receipt, request.Amount.Value, due, receivedAt, now, idempotencyKey);
                _db.Payments.Add(payment);

                try
                {
                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    paymentId = payment.Id;
                    replayed = false;
                }
                catch (Exception ex) when (_db.GetUniqueViolationConstraint(ex) == ConstraintNames.PaymentIdempotencyKey)
                {
                    // Same key used concurrently for another student; the student lock makes this
                    // otherwise unreachable for the same student.
                    await tx.RollbackAsync(ct);
                    _db.ResetTracking();
                    throw new ConflictException("idempotency_key_reused", "This Idempotency-Key was already used for a different payment.");
                }
            }
        }

        return new CommandResult<ReceiptDto>(await GetReceiptAsync(paymentId, ct), replayed);
    }

    /// <summary>
    /// Reverses a payment. The original payment and receipt are kept; exactly one reversal per
    /// payment is allowed (application check under the student lock + unique index).
    /// </summary>
    public async Task<CommandResult<ReversalDto>> ReverseAsync(
        long paymentId, ReversePaymentRequest request, Guid? idempotencyKey, CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? "";
        new Validator()
            .Check(reason.Length > 0, "reason", "A reason is required to reverse a payment.")
            .Check(reason.Length <= PaymentReversal.MaxReasonLength, "reason",
                $"Reason must be at most {PaymentReversal.MaxReasonLength} characters.")
            .Check(request.BranchId is null or > 0, "branchId", "Invalid branch.")
            .ThrowIfInvalid();

        if (request.BranchId is { } bid && !await _db.Branches.AnyAsync(b => b.Id == bid, ct))
            throw new RequestValidationException("branchId", "The selected branch does not exist.");

        var studentId = await _db.Payments.AsNoTracking()
            .Where(p => p.Id == paymentId)
            .Select(p => (long?)p.StudentId)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Payment {paymentId} was not found.");

        long reversalId;
        bool replayed;

        await using (var tx = await _db.BeginTransactionAsync(ct))
        {
            await _db.LockStudentForUpdateAsync(studentId, ct);

            var payment = await _db.Payments
                .Include(p => p.Reversal)
                .FirstAsync(p => p.Id == paymentId, ct);

            if (payment.Reversal is not null)
            {
                if (idempotencyKey is not null && payment.Reversal.IdempotencyKey == idempotencyKey)
                {
                    reversalId = payment.Reversal.Id;
                    replayed = true;
                }
                else
                {
                    throw new ConflictException("already_reversed",
                        $"Payment {payment.ReceiptNumber} was already reversed on {payment.Reversal.ReversedAt:O}.");
                }
            }
            else
            {
                var reversal = PaymentReversal.Create(payment, reason, request.BranchId, _time.GetUtcNow(), idempotencyKey);
                _db.PaymentReversals.Add(reversal);
                try
                {
                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    reversalId = reversal.Id;
                    replayed = false;
                }
                catch (Exception ex) when (_db.GetUniqueViolationConstraint(ex) is ConstraintNames.ReversalPaymentId or ConstraintNames.ReversalIdempotencyKey)
                {
                    await tx.RollbackAsync(ct);
                    _db.ResetTracking();
                    throw new ConflictException("already_reversed", "This payment has already been reversed.");
                }
            }
        }

        var dto = await _db.PaymentReversals.AsNoTracking()
            .Where(r => r.Id == reversalId)
            .Select(r => new ReversalDto(r.Id, r.PaymentId, r.Reason, r.ReversedAt, r.PerformedAtBranchId,
                _db.Branches.Where(b => b.Id == r.PerformedAtBranchId).Select(b => b.Name).FirstOrDefault()))
            .FirstAsync(ct);

        return new CommandResult<ReversalDto>(dto, replayed);
    }

    public async Task<ReceiptDto> GetReceiptAsync(long paymentId, CancellationToken ct) =>
        await _db.Payments.AsNoTracking()
            .Where(p => p.Id == paymentId)
            .Select(p => new ReceiptDto(
                p.Id,
                p.ReceiptNumber,
                p.Amount,
                p.ReceivedAt,
                p.RecordedAt,
                p.DueAfterPayment,
                p.BranchId,
                p.Branch.Code,
                p.Branch.Name,
                p.StudentId,
                p.Student.Name,
                p.Student.Mobile,
                p.Student.Program.Name,
                p.Student.NetPayable,
                p.Reversal == null
                    ? null
                    : new ReversalDto(p.Reversal.Id, p.Id, p.Reversal.Reason, p.Reversal.ReversedAt, p.Reversal.PerformedAtBranchId,
                        _db.Branches.Where(b => b.Id == p.Reversal.PerformedAtBranchId).Select(b => b.Name).FirstOrDefault())))
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException($"Payment {paymentId} was not found.");

    private async Task<long> CurrentDueAsync(long studentId, CancellationToken ct)
    {
        var netPayable = await _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => s.NetPayable)
            .FirstAsync(ct);

        var paid = await _db.Payments.AsNoTracking()
            .Where(p => p.StudentId == studentId && p.Reversal == null)
            .SumAsync(p => (long?)p.Amount, ct) ?? 0;

        return netPayable - paid;
    }

    private Task<Payment?> FindByKeyAsync(Guid key, CancellationToken ct) =>
        _db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.IdempotencyKey == key, ct);

    private static void EnsureSamePayment(Payment previous, long studentId, int branchId, long amount)
    {
        if (previous.StudentId != studentId || previous.BranchId != branchId || previous.Amount != amount)
            throw new ConflictException("idempotency_key_reused",
                "This Idempotency-Key was already used for a different payment request.");
    }
}
