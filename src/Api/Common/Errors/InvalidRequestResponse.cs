using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace OrderManagement.Api.Common.Errors;

/// <summary>
///     The answer when ASP.NET Core cannot even read the request: malformed
///     JSON, or text where a number was expected. A 400 with the code
///     <c>Request.Invalid</c>.
/// </summary>
/// <remarks>
///     Why: without it, this 400 would come with no "errorCodes", unlike
///     every other error of the API.
///     Where it is used: <c>InvalidModelStateResponseFactory</c>, in the
///     API's <c>DependencyInjection</c>.
/// </remarks>
internal static class InvalidRequestResponse
{
    public static IActionResult Create(ActionContext context)
    {
        Domain.Common.Results.Error[] errors = [RequestErrors.Invalid];
        context.HttpContext.Items[HttpContextItemKeys.Errors] = errors;

        ProblemDetailsFactory factory = context.HttpContext.RequestServices
            .GetRequiredService<ProblemDetailsFactory>();
        ValidationProblemDetails problem =
            factory.CreateValidationProblemDetails(
                context.HttpContext, context.ModelState);

        BadRequestObjectResult result = new(problem)
        {
            ContentTypes = { "application/problem+json" }
        };
        return result;
    }
}
