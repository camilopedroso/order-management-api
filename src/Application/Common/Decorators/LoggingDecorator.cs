using System.Diagnostics;
using Microsoft.Extensions.Logging;
using OrderManagement.Application.Common.Messaging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Application.Common.Decorators;

/// <summary>
///     Logs how long each request took and, when it fails, its error codes.
///     The request itself is not logged, because it may hold personal data.
///     Exceptions are left to the global exception handler, so that they are
///     not logged twice.
/// </summary>
/// <remarks>
///     <para>
///         The outermost decorator: <c>AddRequestHandlers</c> builds the
///         chain <c>LoggingDecorator → ValidationDecorator → handler</c>, so
///         the time measured includes the validation, and a request refused
///         by it is logged here as a failure, with its codes.
///     </para>
///     <para>
///         The constraint <c>TResult : IFailureResult&lt;TResult&gt;</c> is
///         what lets this generic class read
///         <see cref="IFailureResult{TSelf}.IsError"/> and
///         <see cref="IFailureResult{TSelf}.Errors"/> without knowing the
///         type of the value inside the <c>Result&lt;T&gt;</c>.
///     </para>
/// </remarks>
public sealed class LoggingDecorator<TRequest, TResult>(
    IRequestHandler<TRequest, TResult> innerHandler,
    ILogger<LoggingDecorator<TRequest, TResult>> logger)
    : IRequestHandler<TRequest, TResult>
    where TRequest : IRequest<TResult>
    where TResult : IFailureResult<TResult>
{
    public async Task<TResult> Handle(
        TRequest request,
        CancellationToken cancellationToken)
    {
        // Only the type's name (for example "PlaceOrderCommand") is logged,
        // never the request's values.
        string requestName = typeof(TRequest).Name;

        // A raw timestamp instead of a Stopwatch instance: nothing is
        // allocated per request.
        long startedAt = Stopwatch.GetTimestamp();

        // No try/catch: an exception goes straight up to the global
        // exception handler, which logs it once, with the stack trace.
        TResult result = await innerHandler.Handle(request, cancellationToken);

        TimeSpan elapsed = Stopwatch.GetElapsedTime(startedAt);
        double elapsedMs = elapsed.TotalMilliseconds;

        if (result.IsError)
        {
            // An expected failure (validation, not found, conflict) is a
            // Warning, not an Error: the API answered correctly with a 4xx.
            // Only the codes are logged; the descriptions may repeat what
            // the client sent.
            string[] errorCodes =
                [.. result.Errors.Select(error => error.Code)];

            logger.LogWarning(
                "{RequestName} failed in {ElapsedMs:0.0} ms with {ErrorCodes}",
                requestName,
                elapsedMs,
                errorCodes);
        }
        else
        {
            logger.LogInformation(
                "{RequestName} completed in {ElapsedMs:0.0} ms",
                requestName,
                elapsedMs);
        }

        // The result goes back unchanged: this decorator only observes.
        return result;
    }
}
