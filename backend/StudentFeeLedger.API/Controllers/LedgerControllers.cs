using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using StudentFeeLedger.Application.Branches;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Application.Payments;
using StudentFeeLedger.Application.Programs;
using StudentFeeLedger.Application.Reports;
using StudentFeeLedger.Application.Students;

namespace StudentFeeLedger.API.Controllers;

// Controllers are deliberately thin: bind the request, call a use case, shape the HTTP response.

[ApiController]
[Route("branches")]
[Produces("application/json")]
public sealed class BranchesController : ControllerBase
{
    private readonly BranchService _branches;
    private readonly ReportService _reports;

    public BranchesController(BranchService branches, ReportService reports)
    {
        _branches = branches;
        _reports = reports;
    }

    /// <summary>List branches.</summary>
    [HttpGet]
    public Task<IReadOnlyList<BranchDto>> List(CancellationToken ct) => _branches.ListAsync(ct);

    /// <summary>Create a branch. Code (01-99) is optional and auto-assigned when omitted.</summary>
    [HttpPost]
    [ProducesResponseType<BranchDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BranchDto>> Create(CreateBranchRequest request, CancellationToken ct)
    {
        var branch = await _branches.CreateAsync(request, ct);
        return Created($"/branches/{branch.Id}", branch);
    }

    /// <summary>Daily collection for a branch on a Bangladesh (Asia/Dhaka) calendar date.</summary>
    [HttpGet("{branchId:int}/collections")]
    [ProducesResponseType<DailyCollectionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<DailyCollectionDto> Collections(int branchId, [FromQuery] string? date, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(date) ||
            !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            throw new RequestValidationException("date", "Provide the report date as YYYY-MM-DD.");
        }
        return _reports.DailyCollectionAsync(branchId, day, ct);
    }
}

[ApiController]
[Route("programs")]
[Produces("application/json")]
public sealed class ProgramsController : ControllerBase
{
    private readonly ProgramService _programs;
    public ProgramsController(ProgramService programs) => _programs = programs;

    /// <summary>List programs with their courses and current fees.</summary>
    [HttpGet]
    public Task<IReadOnlyList<ProgramDto>> List(CancellationToken ct) => _programs.ListAsync(ct);

    /// <summary>Create a program with new courses and/or existing course ids.</summary>
    [HttpPost]
    [ProducesResponseType<ProgramDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProgramDto>> Create(CreateProgramRequest request, CancellationToken ct)
    {
        var program = await _programs.CreateAsync(request, ct);
        return Created($"/programs/{program.Id}", program);
    }
}

[ApiController]
[Route("courses")]
[Produces("application/json")]
public sealed class CoursesController : ControllerBase
{
    private readonly ProgramService _programs;
    public CoursesController(ProgramService programs) => _programs = programs;

    /// <summary>Update a course's current fee. Existing admissions keep their admission-time fee.</summary>
    [HttpPatch("{courseId:int}")]
    [ProducesResponseType<CourseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<CourseDto> Update(int courseId, UpdateCourseRequest request, CancellationToken ct) =>
        _programs.UpdateCourseAsync(courseId, request, ct);
}

[ApiController]
[Route("students")]
[Produces("application/json")]
public sealed class StudentsController : ControllerBase
{
    private readonly StudentService _students;
    private readonly PaymentService _payments;

    public StudentsController(StudentService students, PaymentService payments)
    {
        _students = students;
        _payments = payments;
    }

    /// <summary>Admit a student. Course fees are snapshotted at admission time.</summary>
    [HttpPost]
    [ProducesResponseType<StudentLedgerDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentLedgerDto>> Admit(AdmitStudentRequest request, CancellationToken ct)
    {
        var ledger = await _students.AdmitAsync(request, ct);
        return Created($"/students/{ledger.Id}", ledger);
    }

    /// <summary>Preview the fee breakdown for an admission without saving anything.</summary>
    [HttpPost("quote")]
    [ProducesResponseType<AdmissionQuoteDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<AdmissionQuoteDto> Quote(AdmissionQuoteRequest request, CancellationToken ct) => _students.QuoteAsync(request, ct);

    /// <summary>List students with payable, paid and due. Search matches name or mobile.</summary>
    [HttpGet]
    public Task<PagedResult<StudentListItemDto>> List(
        [FromQuery] string? search, [FromQuery] bool? hasDue, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        _students.ListAsync(search, hasDue, page, pageSize, ct);

    /// <summary>The student's complete ledger: fee snapshot, payments, reversals and due.</summary>
    [HttpGet("{studentId:long}")]
    [ProducesResponseType<StudentLedgerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<StudentLedgerDto> Get(long studentId, CancellationToken ct) => _students.GetLedgerAsync(studentId, ct);

    /// <summary>
    /// Receive a payment at the given branch. Rejects amounts above the current due with 422.
    /// Send an Idempotency-Key header (GUID) to make retries/double clicks safe: a repeated key
    /// returns the original receipt with 200 and header Idempotent-Replayed: true.
    /// </summary>
    [HttpPost("{studentId:long}/payments")]
    [ProducesResponseType<ReceiptDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ReceiptDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ReceiptDto>> ReceivePayment(
        long studentId,
        ReceivePaymentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken ct)
    {
        var result = await _payments.ReceiveAsync(studentId, request, IdempotencyKey.Parse(idempotencyKey), ct);
        if (result.Replayed)
        {
            Response.Headers["Idempotent-Replayed"] = "true";
            return Ok(result.Value);
        }
        return Created($"/payments/{result.Value.PaymentId}", result.Value);
    }
}

[ApiController]
[Route("payments")]
[Produces("application/json")]
public sealed class PaymentsController : ControllerBase
{
    private readonly PaymentService _payments;
    public PaymentsController(PaymentService payments) => _payments = payments;

    /// <summary>Receipt details for a payment.</summary>
    [HttpGet("{paymentId:long}")]
    [ProducesResponseType<ReceiptDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ReceiptDto> Get(long paymentId, CancellationToken ct) => _payments.GetReceiptAsync(paymentId, ct);

    /// <summary>Reverse a payment with a mandatory reason. A second reversal returns 409.</summary>
    [HttpPost("{paymentId:long}/reversal")]
    [ProducesResponseType<ReversalDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ReversalDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReversalDto>> Reverse(
        long paymentId,
        ReversePaymentRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken ct)
    {
        var result = await _payments.ReverseAsync(paymentId, request, IdempotencyKey.Parse(idempotencyKey), ct);
        if (result.Replayed)
        {
            Response.Headers["Idempotent-Replayed"] = "true";
            return Ok(result.Value);
        }
        return Created($"/payments/{paymentId}/reversal", result.Value);
    }
}

[ApiController]
[Route("dashboard")]
[Produces("application/json")]
public sealed class DashboardController : ControllerBase
{
    private readonly ReportService _reports;
    public DashboardController(ReportService reports) => _reports = reports;

    /// <summary>Totals across all branches plus today's (Asia/Dhaka) collection per branch and due per program.</summary>
    [HttpGet("summary")]
    public Task<DashboardSummaryDto> Summary(CancellationToken ct) => _reports.DashboardAsync(ct);
}

internal static class IdempotencyKey
{
    public static Guid? Parse(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        if (Guid.TryParse(header, out var key)) return key;
        throw new RequestValidationException("Idempotency-Key", "Idempotency-Key header must be a GUID.");
    }
}
