using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Options;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Api.Common.Errors;

/// <summary>
///     Builds the body of every problem response of the controllers
///     (RFC 9457, <c>application/problem+json</c>), adding "errorCodes" and
///     "traceId".
/// </summary>
/// <remarks>
///     Why replace ASP.NET Core's factory: the default one has no
///     "errorCodes". With them, a client decides by a stable code, never by
///     the text of a message.
///     Where the codes come from: the errors the controller kept in
///     <see cref="HttpContextItemKeys.Errors"/>, or, for a problem the
///     framework raised on its own, <see cref="RequestErrors"/>.
/// </remarks>
internal sealed class ApiProblemDetailsFactory(
    IOptions<ApiBehaviorOptions> options) : ProblemDetailsFactory
{
    public const string ErrorCodesKey = "errorCodes";

    public override ProblemDetails CreateProblemDetails(
        HttpContext httpContext,
        int? statusCode = null,
        string? title = null,
        string? type = null,
        string? detail = null,
        string? instance = null)
    {
        int status = statusCode ?? StatusCodes.Status500InternalServerError;
        ProblemDetails problem = new()
        {
            Status = status,
            Title = title,
            Type = type,
            Detail = detail,
            Instance = instance
        };

        ApplyDefaults(httpContext, problem, status);
        return problem;
    }

    public override ValidationProblemDetails CreateValidationProblemDetails(
        HttpContext httpContext,
        ModelStateDictionary modelStateDictionary,
        int? statusCode = null,
        string? title = null,
        string? type = null,
        string? detail = null,
        string? instance = null)
    {
        int status = statusCode ?? StatusCodes.Status400BadRequest;
        ValidationProblemDetails problem = new(modelStateDictionary)
        {
            Status = status,
            Type = type,
            Detail = detail,
            Instance = instance
        };
        if (title is not null)
        {
            problem.Title = title;
        }

        ApplyDefaults(httpContext, problem, status);
        return problem;
    }

    private void ApplyDefaults(
        HttpContext httpContext,
        ProblemDetails problem,
        int statusCode)
    {
        // The standard title and link of the status (for example, "Not
        // Found"), when the problem has none of its own.
        bool hasMapping = options.Value.ClientErrorMapping
            .TryGetValue(statusCode, out ClientErrorData? mapping);
        if (hasMapping)
        {
            problem.Title ??= mapping!.Title;
            problem.Type ??= mapping!.Link;
        }

        // The id that ties this response to its logs.
        string traceId =
            Activity.Current?.Id ?? httpContext.TraceIdentifier;
        problem.Extensions["traceId"] = traceId;

        IReadOnlyList<Error>? errors =
            httpContext.Items[HttpContextItemKeys.Errors]
                as IReadOnlyList<Error>;
        Error? requestError = RequestErrors.ForStatusCode(statusCode);
        if (errors is null && requestError is not null)
        {
            errors = [requestError];
        }

        if (errors is not null)
        {
            List<string> codes =
                [.. errors.Select(error => error.Code).Distinct()];
            problem.Extensions[ErrorCodesKey] = codes;
        }
    }
}
