using StudentFeeLedger.Domain.Exceptions;

namespace StudentFeeLedger.Domain.Entities;

/// <summary>
/// An immutable payment. Never updated or deleted (enforced in code and by a DB trigger);
/// mistakes are corrected with a <see cref="PaymentReversal"/>.
/// </summary>
public class Payment
{
    public long Id { get; private set; }
    public long StudentId { get; private set; }

    /// <summary>Collecting branch. Reports and reversals are attributed to this branch.</summary>
    public int BranchId { get; private set; }

    public string ReceiptNumber { get; private set; } = null!;
    public long Amount { get; private set; }

    /// <summary>When the money was received (UTC). Drives the daily collection report.</summary>
    public DateTimeOffset ReceivedAt { get; private set; }

    /// <summary>When the payment was recorded in the system (UTC, server clock).</summary>
    public DateTimeOffset RecordedAt { get; private set; }

    /// <summary>Snapshot of the student's due immediately after this payment was recorded.</summary>
    public long DueAfterPayment { get; private set; }

    public Guid? IdempotencyKey { get; private set; }

    public Student Student { get; private set; } = null!;
    public Branch Branch { get; private set; } = null!;
    public PaymentReversal? Reversal { get; private set; }

    private Payment() { }

    /// <summary>
    /// Creates a payment. Caller must hold the student's financial lock and pass the due
    /// computed inside the same transaction.
    /// </summary>
    public static Payment Receive(
        long studentId,
        int branchId,
        string receiptNumber,
        long amount,
        long currentDue,
        DateTimeOffset receivedAt,
        DateTimeOffset now,
        Guid? idempotencyKey)
    {
        if (amount <= 0)
            throw new DomainException("invalid_amount", "Payment amount must be a positive whole taka amount.");
        if (currentDue <= 0)
            throw new DomainException("no_due", "This student has no outstanding due.");
        if (amount > currentDue)
            throw new DomainException("overpayment", $"Payment of {amount} exceeds the current due of {currentDue}.");
        if (receivedAt > now)
            throw new DomainException("future_received_at", "Received time cannot be in the future.");

        return new Payment
        {
            StudentId = studentId,
            BranchId = branchId,
            ReceiptNumber = receiptNumber,
            Amount = amount,
            ReceivedAt = receivedAt.ToUniversalTime(),
            RecordedAt = now.ToUniversalTime(),
            DueAfterPayment = currentDue - amount,
            IdempotencyKey = idempotencyKey,
        };
    }
}

/// <summary>Reversal of a payment. At most one per payment (unique PaymentId).</summary>
public class PaymentReversal
{
    public const int MaxReasonLength = 500;

    public long Id { get; private set; }
    public long PaymentId { get; private set; }
    public string Reason { get; private set; } = null!;

    /// <summary>When the reversal was recorded (UTC). Counted on this Bangladesh date.</summary>
    public DateTimeOffset ReversedAt { get; private set; }

    /// <summary>Branch selected by the cashier who performed the reversal (audit only).</summary>
    public int? PerformedAtBranchId { get; private set; }

    public Guid? IdempotencyKey { get; private set; }

    public Payment Payment { get; private set; } = null!;

    private PaymentReversal() { }

    public static PaymentReversal Create(Payment payment, string reason, int? performedAtBranchId, DateTimeOffset now, Guid? idempotencyKey)
    {
        if (payment.Reversal is not null)
            throw new DomainException("already_reversed", "This payment has already been reversed.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("reason_required", "A reversal reason is required.");
        reason = reason.Trim();
        if (reason.Length > MaxReasonLength)
            throw new DomainException("reason_too_long", $"Reason must be at most {MaxReasonLength} characters.");

        return new PaymentReversal
        {
            PaymentId = payment.Id,
            Reason = reason,
            ReversedAt = now.ToUniversalTime(),
            PerformedAtBranchId = performedAtBranchId,
            IdempotencyKey = idempotencyKey,
        };
    }
}
