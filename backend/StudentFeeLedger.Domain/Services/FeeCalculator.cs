using StudentFeeLedger.Domain.Exceptions;

namespace StudentFeeLedger.Domain.Services;

public sealed record FeeLineInput(int CourseId, string CourseName, long Fee);

public sealed record FeeLine(int CourseId, string CourseName, long Fee, long DiscountAmount, long NetPayable);

public sealed record FeeBreakdown(
    IReadOnlyList<FeeLine> Lines,
    decimal DiscountPercent,
    long TotalFee,
    long TotalDiscount,
    long NetPayable);

/// <summary>
/// Single source of truth for admission-time fee calculation.
///
/// Rules:
///  * All money is whole taka (long).
///  * discountPercent is 0..100 with at most two decimal places.
///  * Total discount = round(totalFee * pct / 100) using midpoint-away-from-zero.
///  * The rounded total discount is allocated to courses with the largest-remainder
///    method so that course-wise discounts always sum exactly to the total discount.
/// </summary>
public static class FeeCalculator
{
    public const long MaxCourseFee = 10_000_000; // 1 crore taka per course; guards against absurd input/overflow

    public static bool IsValidDiscountPercent(decimal pct) =>
        pct >= 0m && pct <= 100m && decimal.Round(pct, 2) == pct;

    public static long CalculateTotalDiscount(long totalFee, decimal discountPercent)
    {
        EnsureValidPercent(discountPercent);
        if (totalFee < 0) throw new DomainException("invalid_fee", "Total fee cannot be negative.");
        var exact = totalFee * discountPercent / 100m;
        return (long)decimal.Round(exact, 0, MidpointRounding.AwayFromZero);
    }

    public static FeeBreakdown Calculate(IReadOnlyList<FeeLineInput> courses, decimal discountPercent)
    {
        EnsureValidPercent(discountPercent);
        if (courses.Count == 0)
            throw new DomainException("no_courses", "At least one course must be selected.");

        foreach (var c in courses)
        {
            if (c.Fee < 0 || c.Fee > MaxCourseFee)
                throw new DomainException("invalid_fee", $"Course '{c.CourseName}' has an invalid fee.");
        }

        var totalFee = courses.Sum(c => c.Fee);
        var totalDiscount = CalculateTotalDiscount(totalFee, discountPercent);

        // Largest-remainder allocation of the (already rounded) total discount.
        var exactShares = courses
            .Select((c, index) =>
            {
                var exact = totalFee == 0 ? 0m : (decimal)totalDiscount * c.Fee / totalFee;
                var floor = decimal.Floor(exact);
                return new { Index = index, Floor = (long)floor, Remainder = exact - floor };
            })
            .ToList();

        var allocated = exactShares.Sum(s => s.Floor);
        var leftover = totalDiscount - allocated; // 0 <= leftover < number of courses
        var bonusIndexes = exactShares
            .OrderByDescending(s => s.Remainder)
            .ThenBy(s => s.Index)
            .Take((int)leftover)
            .Select(s => s.Index)
            .ToHashSet();

        var lines = courses
            .Select((c, index) =>
            {
                var discount = exactShares[index].Floor + (bonusIndexes.Contains(index) ? 1 : 0);
                return new FeeLine(c.CourseId, c.CourseName, c.Fee, discount, c.Fee - discount);
            })
            .ToList();

        return new FeeBreakdown(lines, discountPercent, totalFee, totalDiscount, totalFee - totalDiscount);
    }

    private static void EnsureValidPercent(decimal pct)
    {
        if (!IsValidDiscountPercent(pct))
            throw new DomainException("invalid_discount",
                "Discount percent must be between 0 and 100 with at most two decimal places.");
    }
}
