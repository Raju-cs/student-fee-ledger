namespace StudentFeeLedger.Domain.Services;

/// <summary>
/// Business days are Bangladesh calendar days (Asia/Dhaka, UTC+06:00, no DST since 2009).
/// Timestamps are stored in UTC; this class converts between instants and business dates
/// independently of the server's local timezone.
/// </summary>
public static class BusinessCalendar
{
    public const string TimeZoneId = "Asia/Dhaka";

    public static readonly TimeZoneInfo Zone = ResolveZone();

    private static TimeZoneInfo ResolveZone()
    {
        foreach (var id in new[] { "Asia/Dhaka", "Bangladesh Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        // Fallback when tz data is unavailable (e.g. minimal container): fixed +06:00.
        return TimeZoneInfo.CreateCustomTimeZone(TimeZoneId, TimeSpan.FromHours(6), "Bangladesh Time", "Bangladesh Time");
    }

    public static DateOnly ToBusinessDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);

    public static DateTimeOffset ToBusinessTime(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Zone);

    /// <summary>Half-open UTC range [start, end) covering the given Bangladesh calendar day.</summary>
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) DayRangeUtc(DateOnly businessDate)
    {
        var localStart = businessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var localEnd = businessDate.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var start = new DateTimeOffset(localStart, Zone.GetUtcOffset(localStart)).ToUniversalTime();
        var end = new DateTimeOffset(localEnd, Zone.GetUtcOffset(localEnd)).ToUniversalTime();
        return (start, end);
    }
}
