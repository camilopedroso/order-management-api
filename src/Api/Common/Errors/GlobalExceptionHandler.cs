using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Api.Common.Errors;

/// <summary>
///     The last line of defense, for the exceptions nobody expected: logs
///     each one once, with its stack trace, and answers a 500 that shows no
///     internal detail.
/// </summary>
/// <remarks>
///     Why the message is never sent: an exception's text may carry table
///     names, SQL or connection details. The client gets the code
///     <c>Request.Unexpected</c> and the trace id, which leads to the full
///     error in the logs.
/// </remarks>
internal sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    // Not standard, but widely used for "the client left before the answer".
    private const int StatusClientClosedRequest = 499;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        bool cancelledByClient = exception is OperationCanceledException
            && httpContext.RequestAborted.IsCancellationRequested;
        if (cancelledByClient)
        {
            // Not an error of ours: nobody is waiting for the answer.
            logger.LogInformation(
                "The client cancelled {Method} {Path}",
                httpContext.Request.Method,
                httpContext.Request.Path);
            httpContext.Response.StatusCode = StatusClientClosedRequest;
            return true;
        }

        logger.LogError(
            exception,
            "Unhandled exception processing {Method} {Path}",
            httpContext.Request.Method,
            httpContext.Request.Path);

        Error error = RequestErrors.Unexpected;
        httpContext.Response.StatusCode =
            StatusCodes.Status500InternalServerError;
        string[] errorCodes = [error.Code];
        ProblemDetails problem = new()
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = error.Description,
            Type = error.Code
        };
        problem.Extensions[ApiProblemDetailsFactory.ErrorCodesKey] =
            errorCodes;
        ProblemDetailsContext context = new()
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem
        };

        bool written = await problemDetailsService.TryWriteAsync(context);
        return written;
    }
}
