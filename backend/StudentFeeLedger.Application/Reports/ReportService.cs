using Microsoft.EntityFrameworkCore;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Application.Reports;

public sealed record CollectionPaymentDto(
    long PaymentId,
    string ReceiptNumber,
    long StudentId,
    string StudentName,
    int BranchId,
    string BranchName,
    long Amount,
    DateTimeOffset ReceivedAt,
    bool ReversedLater,
    DateTimeOffset? ReversedAt);

public sealed record CollectionReversalDto(
    long ReversalId,
    long PaymentId,
    string ReceiptNumber,
    long StudentId,
    string StudentName,
    int BranchId,
    string BranchName,
    long Amount,
    DateTimeOffset OriginalReceivedAt,
    DateTimeOffset ReversedAt,
    string Reason);

// BranchId, BranchCode and BranchName are null when the report covers all branches.
public sealed record DailyCollectionDto(
    int? BranchId,
    string? BranchCode,
    string? BranchName,
    DateOnly Date,
    string TimeZone,
    DateTimeOffset RangeStartUtc,
    DateTimeOffset RangeEndUtc,
    int PaymentCount,
    long PaymentsTotal,
    int ReversalCount,
    long ReversalsTotal,
    long NetCollection,
    IReadOnlyList<CollectionPaymentDto> Payments,
    IReadOnlyList<CollectionReversalDto> Reversals);

public sealed class ReportService
{
    private readonly IAppDbContext _db;

    public ReportService(IAppDbContext db)
    {
        _db = db;
    }

    // Payments count on the day they were received (at the collecting branch).
    // Reversals count on the day they were made, under the original payment's branch,
    // so a later reversal never changes an older day's total.
    // branchId = null means all branches.
    public async Task<DailyCollectionDto> DailyCollectionAsync(int? branchId, DateOnly date, CancellationToken ct)
    {
        var branch = branchId is null
            ? null
            : await _db.Branches.AsNoTracking()
                .Where(b => b.Id == branchId)
                .Select(b => new { b.Id, b.Code, b.Name })
                .FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException($"Branch {branchId} was not found.");

        var (start, end) = BusinessCalendar.DayRangeUtc(date);

        var paymentQuery = _db.Payments.AsNoTracking().Where(p => p.ReceivedAt >= start && p.ReceivedAt < end);
        var reversalQuery = _db.PaymentReversals.AsNoTracking().Where(r => r.ReversedAt >= start && r.ReversedAt < end);
        if (branchId is not null)
        {
            paymentQuery = paymentQuery.Where(p => p.BranchId == branchId);
            reversalQuery = reversalQuery.Where(r => r.Payment.BranchId == branchId);
        }

        var payments = await paymentQuery
            .OrderBy(p => p.ReceivedAt).ThenBy(p => p.Id)
            .Select(p => new CollectionPaymentDto(
                p.Id, p.ReceiptNumber, p.StudentId, p.Student.Name, p.BranchId, p.Branch.Name, p.Amount, p.ReceivedAt,
                p.Reversal != null,
                p.Reversal != null ? p.Reversal.ReversedAt : null))
            .ToListAsync(ct);

        var reversals = await reversalQuery
            .OrderBy(r => r.ReversedAt).ThenBy(r => r.Id)
            .Select(r => new CollectionReversalDto(
                r.Id, r.PaymentId, r.Payment.ReceiptNumber, r.Payment.StudentId, r.Payment.Student.Name,
                r.Payment.BranchId, r.Payment.Branch.Name, r.Payment.Amount, r.Payment.ReceivedAt, r.ReversedAt, r.Reason))
            .ToListAsync(ct);

        var paymentsTotal = payments.Sum(p => p.Amount);
        var reversalsTotal = reversals.Sum(r => r.Amount);

        return new DailyCollectionDto(
            branch?.Id, branch?.Code, branch?.Name, date, BusinessCalendar.TimeZoneId, start, end,
            payments.Count, paymentsTotal, reversals.Count, reversalsTotal, paymentsTotal - reversalsTotal,
            payments, reversals);
    }
}
