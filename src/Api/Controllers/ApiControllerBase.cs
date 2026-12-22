using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Net.Http.Headers;
using OrderManagement.Api.Common.Errors;
using OrderManagement.Application.Common.Exceptions;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Api.Controllers;

/// <summary>
///     The base of the API's controllers: turns the errors returned by the
///     Application into ProblemDetails responses.
/// </summary>
/// <remarks>
///     Why there is no <c>[Produces("application/json")]</c> here: it would
///     also replace the content type of the errors, which is
///     <c>application/problem+json</c>. Each action declares the content
///     type of its own responses.
/// </remarks>
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>
    ///     How long a client should wait before retrying a
    ///     <c>Concurrency.Conflict</c>, in seconds.
    /// </summary>
    /// <remarks>
    ///     Why 1 second: the conflict means another request changed the
    ///     same data a moment ago; it is usually over within a second.
    /// </remarks>
    private const string ConcurrencyRetryAfterSeconds = "1";

    /// <summary>
    ///     Validation errors become one 400 grouped by field; otherwise the
    ///     first error decides the status code.
    /// </summary>
    protected IActionResult Problem(IReadOnlyList<Error> errors)
    {
        // Read by the ApiProblemDetailsFactory, which adds "errorCodes".
        HttpContext.Items[HttpContextItemKeys.Errors] = errors;

        bool allValidation =
            errors.All(error => error.Type == ErrorType.Validation);
        if (allValidation)
        {
            IActionResult validationProblem = ValidationProblem(errors);
            return validationProblem;
        }

        Error first = errors[0];
        // Why the header: it tells the client this error is temporary and
        // when to try again; HTTP clients with a retry policy (Polly, for
        // example) read it on their own.
        if (first.Code == ConcurrencyErrors.Conflict.Code)
        {
            Response.Headers[HeaderNames.RetryAfter] =
                ConcurrencyRetryAfterSeconds;
        }

        int statusCode = ToStatusCode(first.Type);
        ObjectResult problem = Problem(
            statusCode: statusCode,
            title: first.Description,
            type: first.Code);
        return problem;
    }

    // Failure is a 422: the request was understood and valid, but a
    // business rule refused it (for example, an idempotency key reused for
    // another order).
    private static int ToStatusCode(ErrorType type)
    {
        int statusCode = type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Failure => StatusCodes.Status422UnprocessableEntity,
            _ => StatusCodes.Status500InternalServerError
        };

        return statusCode;
    }

    private ActionResult ValidationProblem(IReadOnlyList<Error> errors)
    {
        ModelStateDictionary modelState = new();
        foreach (Error error in errors)
        {
            // The ValidationProblemDetails groups the messages by field.
            string key = error.Field ?? error.Code;
            modelState.AddModelError(key, error.Description);
        }

        ActionResult problem = ValidationProblem(modelState);
        return problem;
    }
}
