using System.Text.RegularExpressions;

namespace StudentFeeLedger.Application.Common;

/// <summary>Bangladeshi mobile numbers, normalised to the 11-digit local form 01XXXXXXXXX.</summary>
public static partial class MobileNumber
{
    [GeneratedRegex("^01[3-9][0-9]{8}$")]
    private static partial Regex LocalFormat();

    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var digits = new string(input.Where(c => char.IsDigit(c) || c == '+').ToArray());
        if (digits.StartsWith("+880")) digits = "0" + digits[4..];
        else if (digits.StartsWith("880")) digits = "0" + digits[3..];
        return LocalFormat().IsMatch(digits) ? digits : null;
    }

    /// <summary>Digits-only form used for partial searches.</summary>
    public static string DigitsOnly(string input) => new(input.Where(char.IsDigit).ToArray());
}
