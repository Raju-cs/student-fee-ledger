using System.Text.RegularExpressions;

namespace StudentFeeLedger.Domain.Services;

/// <summary>
/// Receipt numbers are 10 digits: 2-digit branch code + 8-digit per-branch sequence.
/// Example: branch "01", sequence 1 => "0100000001".
/// Capacity: 99 branches (01..99), 99,999,999 receipts per branch.
/// </summary>
public static partial class ReceiptNumber
{
    public const int SequenceDigits = 8;
    public const long MaxSequence = 99_999_999;

    [GeneratedRegex("^(0[1-9]|[1-9][0-9])$")]
    private static partial Regex BranchCodeRegex();

    public static bool IsValidBranchCode(string? code) => code is not null && BranchCodeRegex().IsMatch(code);

    public static string Format(string branchCode, long sequence)
    {
        if (!IsValidBranchCode(branchCode))
            throw new ArgumentException("Branch code must be two digits between 01 and 99.", nameof(branchCode));
        if (sequence < 1 || sequence > MaxSequence)
            throw new ArgumentOutOfRangeException(nameof(sequence), "Receipt sequence exhausted for this branch.");
        return branchCode + sequence.ToString(new string('0', SequenceDigits));
    }
}
