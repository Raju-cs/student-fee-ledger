using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Domain.Entities;
using StudentFeeLedger.Domain.Exceptions;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Tests.Unit;

public class FeeCalculatorTests
{
    private static FeeLineInput C(int id, long fee) => new(id, $"Course {id}", fee);

    [Fact]
    public void Assignment_example_30000_with_15_percent()
    {
        var b = FeeCalculator.Calculate(new[] { C(1, 10_000), C(2, 15_000), C(3, 5_000) }, 15m);

        Assert.Equal(30_000, b.TotalFee);
        Assert.Equal(4_500, b.TotalDiscount);
        Assert.Equal(25_500, b.NetPayable);
        Assert.Equal(new long[] { 1_500, 2_250, 750 }, b.Lines.Select(l => l.DiscountAmount));
        Assert.Equal(new long[] { 8_500, 12_750, 4_250 }, b.Lines.Select(l => l.NetPayable));
    }

    [Theory]
    [InlineData(1001, 50, 501)]      // 500.5 -> 501 (midpoint away from zero)
    [InlineData(1003, 50, 502)]      // 501.5 -> 502
    [InlineData(999, 33.33, 333)]    // 332.9667 -> 333
    [InlineData(1000, 0.05, 1)]      // 0.5 -> 1
    [InlineData(1000, 0.04, 0)]      // 0.4 -> 0
    [InlineData(30000, 100, 30000)]
    [InlineData(30000, 0, 0)]
    public void Total_discount_is_rounded_half_away_from_zero(long totalFee, double pct, long expected)
    {
        Assert.Equal(expected, FeeCalculator.CalculateTotalDiscount(totalFee, (decimal)pct));
    }

    [Fact]
    public void Course_allocation_always_sums_to_total_discount()
    {
        var rnd = new Random(42);
        for (var i = 0; i < 2_000; i++)
        {
            var courses = Enumerable.Range(1, rnd.Next(1, 7)).Select(id => C(id, rnd.Next(1, 50_000))).ToList();
            var pct = Math.Round((decimal)rnd.NextDouble() * 100m, 2);
            var b = FeeCalculator.Calculate(courses, pct);

            Assert.Equal(b.TotalDiscount, b.Lines.Sum(l => l.DiscountAmount));
            Assert.Equal(b.NetPayable, b.Lines.Sum(l => l.NetPayable));
            Assert.All(b.Lines, l => Assert.InRange(l.DiscountAmount, 0, l.Fee));
        }
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100.01)]
    [InlineData(12.345)]
    public void Invalid_discount_percent_is_rejected(double pct)
    {
        Assert.False(FeeCalculator.IsValidDiscountPercent((decimal)pct));
        Assert.Throws<DomainException>(() => FeeCalculator.Calculate(new[] { C(1, 1000) }, (decimal)pct));
    }
}

public class ReceiptNumberTests
{
    [Theory]
    [InlineData("01", 1, "0100000001")]
    [InlineData("02", 1, "0200000001")]
    [InlineData("99", 99_999_999, "9999999999")]
    public void Formats_ten_digit_receipts(string code, long seq, string expected) =>
        Assert.Equal(expected, ReceiptNumber.Format(code, seq));

    [Theory]
    [InlineData("00")]
    [InlineData("1")]
    [InlineData("100")]
    [InlineData("A1")]
    public void Rejects_invalid_branch_codes(string code) => Assert.False(ReceiptNumber.IsValidBranchCode(code));

    [Fact]
    public void Rejects_exhausted_sequence() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ReceiptNumber.Format("01", 100_000_000));
}

public class BusinessCalendarTests
{
    [Fact]
    public void Day_range_is_dhaka_midnight_to_midnight_in_utc()
    {
        var (start, end) = BusinessCalendar.DayRangeUtc(new DateOnly(2026, 12, 17));
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 18, 0, 0, TimeSpan.Zero), start);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.Zero), end);
    }

    [Theory]
    [InlineData("2026-12-16T17:59:59Z", "2026-12-16")]
    [InlineData("2026-12-16T18:00:00Z", "2026-12-17")]
    [InlineData("2026-12-17T00:30:00+06:00", "2026-12-17")]
    [InlineData("2026-12-17T23:59:00-05:00", "2026-12-18")]
    public void Business_date_does_not_depend_on_server_timezone(string instant, string expectedDate) =>
        Assert.Equal(DateOnly.Parse(expectedDate), BusinessCalendar.ToBusinessDate(DateTimeOffset.Parse(instant)));
}

public class PaymentRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Overpayment_is_rejected() =>
        Assert.Equal("overpayment", Assert.Throws<DomainException>(() =>
            Payment.Receive(1, 1, "0100000001", 10_501, 10_500, Now, Now, null)).Code);

    [Fact]
    public void Future_received_at_is_rejected() =>
        Assert.Equal("future_received_at", Assert.Throws<DomainException>(() =>
            Payment.Receive(1, 1, "0100000001", 100, 1_000, Now.AddSeconds(1), Now, null)).Code);

    [Fact]
    public void Due_after_payment_is_snapshotted()
    {
        var p = Payment.Receive(1, 1, "0100000001", 15_000, 25_500, Now, Now, null);
        Assert.Equal(10_500, p.DueAfterPayment);
    }
}

public class MobileNumberTests
{
    [Theory]
    [InlineData("01712345678", "01712345678")]
    [InlineData("+8801712345678", "01712345678")]
    [InlineData("880 1712-345678", "01712345678")]
    [InlineData("01212345678", null)]
    [InlineData("0171234567", null)]
    [InlineData("", null)]
    public void Normalizes_bangladeshi_numbers(string input, string? expected) =>
        Assert.Equal(expected, MobileNumber.Normalize(input));
}
