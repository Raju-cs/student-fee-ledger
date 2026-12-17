using StudentFeeLedger.Domain.Exceptions;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Domain.Entities;

public class Branch
{
    public int Id { get; private set; }

    /// <summary>Two-digit code (01..99) used as receipt-number prefix. Immutable once created.</summary>
    public string Code { get; private set; } = null!;

    public string Name { get; private set; } = null!;
    public DateTimeOffset CreatedAt { get; private set; }

    public BranchReceiptCounter ReceiptCounter { get; private set; } = null!;

    private Branch() { }

    public static Branch Create(string code, string name, DateTimeOffset now)
    {
        if (!ReceiptNumber.IsValidBranchCode(code))
            throw new DomainException("invalid_branch_code", "Branch code must be two digits between 01 and 99.");
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("invalid_branch_name", "Branch name is required.");

        return new Branch
        {
            Code = code,
            Name = name.Trim(),
            CreatedAt = now,
            ReceiptCounter = BranchReceiptCounter.CreateEmpty(),
        };
    }
}

/// <summary>
/// One row per branch holding the last issued receipt sequence. It is incremented with
/// UPDATE ... RETURNING inside the payment transaction, so the row lock serialises receipt
/// issuance per branch across all API instances, and a rollback also rolls back the number
/// (gap-free numbering).
/// </summary>
public class BranchReceiptCounter
{
    public int BranchId { get; private set; }
    public long LastSequence { get; private set; }

    private BranchReceiptCounter() { }

    internal static BranchReceiptCounter CreateEmpty() => new() { LastSequence = 0 };
}
