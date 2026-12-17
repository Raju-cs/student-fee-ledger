using Microsoft.EntityFrameworkCore;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Application.Reports;

public sealed record CollectionPaymentDto(
    long PaymentId,
    string ReceiptNumber,
    long StudentId,
    string StudentName,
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
    long Amount,
    DateTimeOffset OriginalReceivedAt,
    DateTimeOffset ReversedAt,
    string Reason);

public sealed record DailyCollectionDto(
    int BranchId,
    string BranchCode,
    string BranchName,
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

public sealed record BranchTodayDto(int BranchId, string BranchCode, string BranchName, long Received, long Reversed, long Net);

public sealed record ProgramDueDto(int ProgramId, string ProgramName, int StudentCount, long TotalPayable, long TotalPaid, long Due);

public sealed record DashboardSummaryDto(
    DateOnly Today,
    int StudentCount,
    long TotalPayable,
    long TotalCollected,
    long OutstandingDue,
    long TodayReceived,
    long TodayReversed,
    long TodayNet,
    IReadOnlyList<BranchTodayDto> Branches,
    IReadOnlyList<ProgramDueDto> Programs);

public sealed class ReportService
{
    private readonly IAppDbContext _db;
    private readonly TimeProvider _time;

    public ReportService(IAppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    /// <summary>
    /// Daily collection for a branch on a Bangladesh calendar date. Payments are counted on their
    /// ReceivedAt date at the collecting branch; reversals on their ReversedAt date under the
    /// original payment's branch. The two are filtered independently so a later reversal never
    /// changes an earlier day's report.
    /// </summary>
    public async Task<DailyCollectionDto> DailyCollectionAsync(int branchId, DateOnly date, CancellationToken ct)
    {
        var branch = await _db.Branches.AsNoTracking()
            .Where(b => b.Id == branchId)
            .Select(b => new { b.Id, b.Code, b.Name })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Branch {branchId} was not found.");

        var (start, end) = BusinessCalendar.DayRangeUtc(date);

        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.BranchId == branchId && p.ReceivedAt >= start && p.ReceivedAt < end)
            .OrderBy(p => p.ReceivedAt).ThenBy(p => p.Id)
            .Select(p => new CollectionPaymentDto(
                p.Id, p.ReceiptNumber, p.StudentId, p.Student.Name, p.Amount, p.ReceivedAt,
                p.Reversal != null,
                p.Reversal != null ? p.Reversal.ReversedAt : null))
            .ToListAsync(ct);

        var reversals = await _db.PaymentReversals.AsNoTracking()
            .Where(r => r.Payment.BranchId == branchId && r.ReversedAt >= start && r.ReversedAt < end)
            .OrderBy(r => r.ReversedAt).ThenBy(r => r.Id)
            .Select(r => new CollectionReversalDto(
                r.Id, r.PaymentId, r.Payment.ReceiptNumber, r.Payment.StudentId, r.Payment.Student.Name,
                r.Payment.Amount, r.Payment.ReceivedAt, r.ReversedAt, r.Reason))
            .ToListAsync(ct);

        var paymentsTotal = payments.Sum(p => p.Amount);
        var reversalsTotal = reversals.Sum(r => r.Amount);

        return new DailyCollectionDto(
            branch.Id, branch.Code, branch.Name, date, BusinessCalendar.TimeZoneId, start, end,
            payments.Count, paymentsTotal, reversals.Count, reversalsTotal, paymentsTotal - reversalsTotal,
            payments, reversals);
    }

    public async Task<DashboardSummaryDto> DashboardAsync(CancellationToken ct)
    {
        var today = BusinessCalendar.ToBusinessDate(_time.GetUtcNow());
        var (start, end) = BusinessCalendar.DayRangeUtc(today);

        var studentCount = await _db.Students.CountAsync(ct);
        var totalPayable = await _db.Students.SumAsync(s => (long?)s.NetPayable, ct) ?? 0;
        var totalCollected = await _db.Payments.Where(p => p.Reversal == null).SumAsync(p => (long?)p.Amount, ct) ?? 0;

        var receivedByBranch = await _db.Payments.AsNoTracking()
            .Where(p => p.ReceivedAt >= start && p.ReceivedAt < end)
            .GroupBy(p => p.BranchId)
            .Select(g => new { BranchId = g.Key, Total = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.BranchId, x => x.Total, ct);

        var reversedByBranch = await _db.PaymentReversals.AsNoTracking()
            .Where(r => r.ReversedAt >= start && r.ReversedAt < end)
            .GroupBy(r => r.Payment.BranchId)
            .Select(g => new { BranchId = g.Key, Total = g.Sum(r => r.Payment.Amount) })
            .ToDictionaryAsync(x => x.BranchId, x => x.Total, ct);

        var branches = (await _db.Branches.AsNoTracking().OrderBy(b => b.Code)
                .Select(b => new { b.Id, b.Code, b.Name }).ToListAsync(ct))
            .Select(b =>
            {
                var received = receivedByBranch.GetValueOrDefault(b.Id);
                var reversed = reversedByBranch.GetValueOrDefault(b.Id);
                return new BranchTodayDto(b.Id, b.Code, b.Name, received, reversed, received - reversed);
            })
            .ToList();

        var programs = await _db.Programs.AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new
            {
                p.Id,
                p.Name,
                StudentCount = _db.Students.Count(s => s.ProgramId == p.Id),
                Payable = _db.Students.Where(s => s.ProgramId == p.Id).Sum(s => (long?)s.NetPayable) ?? 0,
                Paid = _db.Payments.Where(x => x.Student.ProgramId == p.Id && x.Reversal == null).Sum(x => (long?)x.Amount) ?? 0,
            })
            .ToListAsync(ct);

        var todayReceived = branches.Sum(b => b.Received);
        var todayReversed = branches.Sum(b => b.Reversed);

        return new DashboardSummaryDto(
            today, studentCount, totalPayable, totalCollected, totalPayable - totalCollected,
            todayReceived, todayReversed, todayReceived - todayReversed,
            branches,
            programs.Select(p => new ProgramDueDto(p.Id, p.Name, p.StudentCount, p.Payable, p.Paid, p.Payable - p.Paid)).ToList());
    }
}
