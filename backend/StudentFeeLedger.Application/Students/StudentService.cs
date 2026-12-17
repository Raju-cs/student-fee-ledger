using Microsoft.EntityFrameworkCore;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Domain.Entities;
using StudentFeeLedger.Domain.Services;

namespace StudentFeeLedger.Application.Students;

public sealed class StudentService
{
    public const int MaxNameLength = 100;
    public const int MaxPageSize = 100;

    private readonly IAppDbContext _db;
    private readonly TimeProvider _time;

    public StudentService(IAppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    /// <summary>Server-side fee preview used by the admission screen (no data is saved).</summary>
    public async Task<AdmissionQuoteDto> QuoteAsync(AdmissionQuoteRequest request, CancellationToken ct)
    {
        var v = new Validator();
        ValidateProgramSelection(v, request.ProgramId, request.CourseIds, request.DiscountPercent);
        v.ThrowIfInvalid();

        var breakdown = await CalculateAsync(request.ProgramId!.Value, request.CourseIds!, request.DiscountPercent ?? 0m, ct);
        return ToQuote(request.ProgramId.Value, breakdown);
    }

    public async Task<StudentLedgerDto> AdmitAsync(AdmitStudentRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        var mobile = MobileNumber.Normalize(request.Mobile);

        var v = new Validator()
            .Check(name.Length > 0, "name", "Student name is required.")
            .Check(name.Length <= MaxNameLength, "name", $"Student name must be at most {MaxNameLength} characters.")
            .Check(mobile is not null, "mobile", "Enter a valid Bangladeshi mobile number, e.g. 01712345678.")
            .Check(request.BranchId is > 0, "branchId", "Select the admitting branch.");
        ValidateProgramSelection(v, request.ProgramId, request.CourseIds, request.DiscountPercent);
        v.ThrowIfInvalid();

        if (!await _db.Branches.AnyAsync(b => b.Id == request.BranchId, ct))
            throw new RequestValidationException("branchId", "The selected branch does not exist.");

        // Fees are read from the database at this moment and frozen into the admission snapshot.
        var breakdown = await CalculateAsync(request.ProgramId!.Value, request.CourseIds!, request.DiscountPercent ?? 0m, ct);

        if (request.ExpectedNetPayable is { } expected && expected != breakdown.NetPayable)
            throw new ConflictException("fees_changed",
                $"Course fees changed since the preview. The payable amount is now {breakdown.NetPayable:N0} taka. Please review and submit again.");

        var student = Student.Admit(name, mobile!, request.BranchId!.Value, request.ProgramId.Value, breakdown, _time.GetUtcNow());
        _db.Students.Add(student);
        await _db.SaveChangesAsync(ct);

        return await GetLedgerAsync(student.Id, ct);
    }

    public async Task<PagedResult<StudentListItemDto>> ListAsync(string? search, bool? hasDue, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var students = _db.Students.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            var digits = MobileNumber.DigitsOnly(search);
            // Allow searching "+8801712..." to match the stored "01712..." form.
            if (digits.StartsWith("880")) digits = digits[2..];
            students = digits.Length >= 3
                ? students.Where(s => s.Name.ToLower().Contains(term) || s.Mobile.Contains(digits))
                : students.Where(s => s.Name.ToLower().Contains(term));
        }

        var query =
            from s in students
            let paid = _db.Payments
                .Where(p => p.StudentId == s.Id && p.Reversal == null)
                .Sum(p => (long?)p.Amount) ?? 0
            select new { Student = s, Paid = paid };

        if (hasDue == true) query = query.Where(x => x.Student.NetPayable - x.Paid > 0);
        if (hasDue == false) query = query.Where(x => x.Student.NetPayable - x.Paid <= 0);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.Student.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new StudentListItemDto(
                x.Student.Id,
                x.Student.Name,
                x.Student.Mobile,
                x.Student.ProgramId,
                x.Student.Program.Name,
                x.Student.AdmissionBranchId,
                x.Student.AdmissionBranch.Name,
                x.Student.NetPayable,
                x.Paid,
                x.Student.NetPayable - x.Paid,
                x.Student.AdmittedAt))
            .ToListAsync(ct);

        return new PagedResult<StudentListItemDto>(items, page, pageSize, total);
    }

    public async Task<StudentLedgerDto> GetLedgerAsync(long studentId, CancellationToken ct)
    {
        var s = await _db.Students.AsNoTracking()
            .Where(x => x.Id == studentId)
            .Select(x => new
            {
                x.Id, x.Name, x.Mobile, x.ProgramId,
                ProgramName = x.Program.Name,
                x.AdmissionBranchId,
                BranchName = x.AdmissionBranch.Name,
                x.AdmittedAt, x.DiscountPercent, x.TotalFee, x.DiscountAmount, x.NetPayable,
                Courses = x.Courses
                    .OrderBy(c => c.Id)
                    .Select(c => new FeeLineDto(c.CourseId, c.CourseName, c.Fee, c.DiscountAmount, c.NetPayable))
                    .ToList(),
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Student {studentId} was not found.");

        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.StudentId == studentId)
            .OrderBy(p => p.ReceivedAt).ThenBy(p => p.Id)
            .Select(p => new LedgerPaymentDto(
                p.Id,
                p.ReceiptNumber,
                p.Amount,
                p.BranchId,
                p.Branch.Name,
                p.ReceivedAt,
                p.RecordedAt,
                p.DueAfterPayment,
                p.Reversal != null,
                p.Reversal == null
                    ? null
                    : new ReversalDto(
                        p.Reversal.Id,
                        p.Id,
                        p.Reversal.Reason,
                        p.Reversal.ReversedAt,
                        p.Reversal.PerformedAtBranchId,
                        _db.Branches.Where(b => b.Id == p.Reversal.PerformedAtBranchId).Select(b => b.Name).FirstOrDefault())))
            .ToListAsync(ct);

        var totalReceived = payments.Sum(p => p.Amount);
        var totalReversed = payments.Where(p => p.IsReversed).Sum(p => p.Amount);
        var totalPaid = totalReceived - totalReversed;

        return new StudentLedgerDto(
            s.Id, s.Name, s.Mobile, s.ProgramId, s.ProgramName, s.AdmissionBranchId, s.BranchName, s.AdmittedAt,
            s.DiscountPercent, s.TotalFee, s.DiscountAmount, s.NetPayable,
            totalReceived, totalReversed, totalPaid, s.NetPayable - totalPaid,
            s.Courses, payments);
    }

    private static void ValidateProgramSelection(Validator v, int? programId, List<int>? courseIds, decimal? discountPercent)
    {
        v.Check(programId is > 0, "programId", "Select a program.")
         .Check(courseIds is { Count: > 0 }, "courseIds", "Select at least one course.")
         .Check(courseIds is null || courseIds.Distinct().Count() == courseIds.Count, "courseIds", "A course can only be selected once.")
         .Check(FeeCalculator.IsValidDiscountPercent(discountPercent ?? 0m), "discountPercent",
             "Discount must be between 0 and 100 with at most two decimal places.");
    }

    private async Task<FeeBreakdown> CalculateAsync(int programId, List<int> courseIds, decimal discountPercent, CancellationToken ct)
    {
        if (!await _db.Programs.AnyAsync(p => p.Id == programId, ct))
            throw new RequestValidationException("programId", "The selected program does not exist.");

        var courses = await _db.ProgramCourses.AsNoTracking()
            .Where(pc => pc.ProgramId == programId && courseIds.Contains(pc.CourseId))
            .Select(pc => new { pc.Course.Id, pc.Course.Name, pc.Course.Fee })
            .ToListAsync(ct);

        if (courses.Count != courseIds.Count)
            throw new RequestValidationException("courseIds", "One or more selected courses do not belong to the selected program.");

        // Keep the cashier's selection order.
        var byId = courses.ToDictionary(c => c.Id);
        var lines = courseIds.Select(id => new FeeLineInput(id, byId[id].Name, byId[id].Fee)).ToList();
        return FeeCalculator.Calculate(lines, discountPercent);
    }

    private static AdmissionQuoteDto ToQuote(int programId, FeeBreakdown b) =>
        new(programId, b.DiscountPercent, b.TotalFee, b.TotalDiscount, b.NetPayable,
            b.Lines.Select(l => new FeeLineDto(l.CourseId, l.CourseName, l.Fee, l.DiscountAmount, l.NetPayable)).ToList());
}
