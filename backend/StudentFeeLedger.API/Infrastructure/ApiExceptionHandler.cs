using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using StudentFeeLedger.Application.Common;
using StudentFeeLedger.Domain.Exceptions;

namespace StudentFeeLedger.API.Infrastructure;

/// <summary>
/// Maps application/domain exceptions to RFC 7807 problem details:
/// 400 invalid input, 404 not found, 409 conflict (e.g. second reversal), 422 business rule
/// violation (e.g. overpayment, future receivedAt), 500 unexpected.
/// </summary>
public sealed class ApiExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetails;
    private readonly ILogger<ApiExceptionHandler> _logger;

    public ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> logger)
    {
        _problemDetails = problemDetails;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails problem = exception switch
        {
            RequestValidationException v => WithCode(new ValidationProblemDetails(v.Errors.ToDictionary(k => k.Key, k => k.Value))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The request is invalid.",
                Detail = string.Join(" ", v.Errors.SelectMany(e => e.Value)),
            }, "validation_failed"),
            NotFoundException nf => WithCode(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Not found.",
                Detail = nf.Message,
            }, "not_found"),
            ConflictException c => WithCode(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Conflict.",
                Detail = c.Message,
            }, c.Code),
            DomainException d => WithCode(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Business rule violated.",
                Detail = d.Message,
            }, d.Code),
            OperationCanceledException when httpContext.RequestAborted.IsCancellationRequested => WithCode(new ProblemDetails
            {
                Status = 499,
                Title = "Request cancelled.",
            }, "cancelled"),
            _ => WithCode(new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Unexpected error.",
                Detail = "Something went wrong while processing the request. No partial financial change was saved.",
            }, "internal_error"),
        };

        if (problem.Status >= 500)
            _logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        problem.Instance = httpContext.Request.Path;
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;
        httpContext.Response.StatusCode = problem.Status ?? 500;

        return await _problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private static ProblemDetails WithCode(ProblemDetails problem, string code)
    {
        problem.Extensions["code"] = code;
        return problem;
    }
}
