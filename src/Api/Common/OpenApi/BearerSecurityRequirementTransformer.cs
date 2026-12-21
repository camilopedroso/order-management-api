using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace OrderManagement.Api.Common.OpenApi;

/// <summary>
///     Marks every operation that needs a token, so Swagger UI sends it
///     and shows a lock next to the operation.
/// </summary>
/// <remarks>
///     Why per operation: the token endpoint is anonymous
///     (<c>[AllowAnonymous]</c>) and must not ask for a token.
/// </remarks>
internal sealed class BearerSecurityRequirementTransformer
    : IOpenApiOperationTransformer
{
    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        IList<object> metadata =
            context.Description.ActionDescriptor.EndpointMetadata;
        bool isAnonymous = metadata.OfType<IAllowAnonymous>().Any();
        if (isAnonymous)
        {
            return Task.CompletedTask;
        }

        OpenApiSecuritySchemeReference bearerScheme = new(
            BearerSecuritySchemeTransformer.SchemeName, context.Document);
        OpenApiSecurityRequirement requirement = new()
        {
            [bearerScheme] = []
        };
        operation.Security = [requirement];

        return Task.CompletedTask;
    }
}
