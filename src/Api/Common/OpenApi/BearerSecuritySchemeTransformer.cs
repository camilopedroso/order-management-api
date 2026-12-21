using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace OrderManagement.Api.Common.OpenApi;

/// <summary>
///     Declares the Bearer scheme in the OpenAPI document, which gives
///     Swagger UI its "Authorize" button.
/// </summary>
internal sealed class BearerSecuritySchemeTransformer
    : IOpenApiDocumentTransformer
{
    public const string SchemeName = "Bearer";

    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        OpenApiSecurityScheme bearerScheme = new()
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description =
                "An access token from POST /api/dev/token (Development)."
        };
        document.AddComponent<IOpenApiSecurityScheme>(
            SchemeName, bearerScheme);

        return Task.CompletedTask;
    }
}
