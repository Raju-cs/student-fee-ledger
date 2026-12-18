using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using StudentFeeLedger.Application.Branches;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Application.Payments;
using StudentFeeLedger.Application.Programs;
using StudentFeeLedger.Application.Reports;
using StudentFeeLedger.Application.Students;

namespace StudentFeeLedger.API.Controllers;

[ApiController]
[Route("branches")]
public class BranchesController : ControllerBase
{
    private readonly BranchService _branches;
    private readonly ReportService _reports;

    public BranchesController(BranchService branches, ReportService reports)
    {
        _branches = branches;
        _reports = reports;
    }

    [HttpGet]
    public Task<IReadOnlyList<BranchDto>> List(CancellationToken ct) => _branches.ListAsync(ct);

    [HttpPost]
    public async Task<ActionResult<BranchDto>> Create(CreateBranchRequest request, CancellationToken ct)
    {
        var branch = await _branches.CreateAsync(request, ct);
        return Created($"/branches/{branch.Id}", branch);
    }

    // GET /branches/1/collections?date=2026-12-17  (date is a Bangladesh calendar date)
    [HttpGet("{branchId:int}/collections")]
    public Task<DailyCollectionDto> Collections(int branchId, [FromQuery] string? date, CancellationToken ct) =>
        _reports.DailyCollectionAsync(branchId, ParseReportDate(date), ct);

    internal static DateOnly ParseReportDate(string? date)
    {
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            throw new RequestValidationException("date", "Provide the report date as YYYY-MM-DD.");
        return day;
    }
}

[ApiController]
[Route("collections")]
public class CollectionsController : ControllerBase
{
    private readonly ReportService _reports;

    public CollectionsController(ReportService reports) => _reports = reports;

    // GET /collections?date=2026-12-17  (all branches together)
    [HttpGet]
    public Task<DailyCollectionDto> AllBranches([FromQuery] string? date, CancellationToken ct) =>
        _reports.DailyCollectionAsync(null, BranchesController.ParseReportDate(date), ct);
}

[ApiController]
[Route("programs")]
public class ProgramsController : ControllerBase
{
    private readonly ProgramService _programs;

    public ProgramsController(ProgramService programs) => _programs = programs;

    [HttpGet]
    public Task<IReadOnlyList<ProgramDto>> List(CancellationToken ct) => _programs.ListAsync(ct);

    [HttpPost]
    public async Task<ActionResult<ProgramDto>> Create(CreateProgramRequest request, CancellationToken ct)
    {
        var program = await _programs.CreateAsync(request, ct);
        return Created($"/programs/{program.Id}", program);
    }
}

[ApiController]
[Route("courses")]
public class CoursesController : ControllerBase
{
    private readonly ProgramService _programs;

    public CoursesController(ProgramService programs) => _programs = programs;

    // Changes the current fee. Already admitted students keep their admission-time fee.
    [HttpPatch("{courseId:int}")]
    public Task<CourseDto> Update(int courseId, UpdateCourseRequest request, CancellationToken ct) =>
        _programs.UpdateCourseAsync(courseId, request, ct);
}

[ApiController]
[Route("students")]
public class StudentsController : ControllerBase
{
    private readonly StudentService _students;
    private readonly PaymentService _payments;

    public StudentsController(StudentService students, PaymentService payments)
    {
        _students = students;
        _payments = payments;
    }

    [HttpPost]
    public async Task<ActionResult<StudentLedgerDto>> Admit(AdmitStudentRequest request, CancellationToken ct)
    {
        var ledger = await _students.AdmitAsync(request, ct);
        return Created($"/students/{ledger.Id}", ledger);
    }

    [HttpGet]
    public Task<PagedResult<StudentListItemDto>> List(string? search, int? branchId, bool? hasDue, int page = 1, int pageSize = 20,
        CancellationToken ct = default) =>
        _students.ListAsync(search, branchId, hasDue, page, pageSize, ct);

    [HttpGet("{studentId:long}")]
    public Task<StudentLedgerDto> Get(long studentId, CancellationToken ct) => _students.GetLedgerAsync(studentId, ct);

    // Optional Idempotency-Key header (GUID): sending the same key again returns the first receipt
    // with 200 instead of creating a second payment.
    [HttpPost("{studentId:long}/payments")]
    public async Task<ActionResult<ReceiptDto>> ReceivePayment(long studentId, ReceivePaymentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        var result = await _payments.ReceiveAsync(studentId, request, ParseKey(idempotencyKey), ct);
        if (result.Replayed)
        {
            Response.Headers["Idempotent-Replayed"] = "true";
            return Ok(result.Value);
        }
        return Created($"/payments/{result.Value.PaymentId}", result.Value);
    }

    internal static Guid? ParseKey(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        if (Guid.TryParse(header, out var key)) return key;
        throw new RequestValidationException("Idempotency-Key", "Idempotency-Key header must be a GUID.");
    }
}

[ApiController]
[Route("payments")]
public class PaymentsController : ControllerBase
{
    private readonly PaymentService _payments;

    public PaymentsController(PaymentService payments) => _payments = payments;

    [HttpPost("{paymentId:long}/reversal")]
    public async Task<ActionResult<ReversalDto>> Reverse(long paymentId, ReversePaymentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct)
    {
        var result = await _payments.ReverseAsync(paymentId, request, StudentsController.ParseKey(idempotencyKey), ct);
        if (result.Replayed)
        {
            Response.Headers["Idempotent-Replayed"] = "true";
            return Ok(result.Value);
        }
        return Created($"/payments/{paymentId}/reversal", result.Value);
    }
}
