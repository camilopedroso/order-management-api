using Microsoft.AspNetCore.Server.Kestrel.Core;
using OrderManagement.Api;
using OrderManagement.Application;
using OrderManagement.Infrastructure;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddPresentation()
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

builder.WebHost.ConfigureKestrel(ConfigureKestrel);

WebApplication app = builder.Build();

// Unexpected exceptions become a 500 ProblemDetails (GlobalExceptionHandler);
// bodiless errors (a 401, a 404 for an unknown route) get one too.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    // Creates or updates the database, with its seed, at startup: whoever
    // runs the project needs no extra command.
    await app.Services.MigrateDatabaseAsync();

    // The OpenAPI document at /openapi/v1.json, and Swagger UI at /swagger.
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(ConfigureSwaggerUi);
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await app.RunAsync();

// Only on Kestrel, the real web server: the TestServer of most integration
// tests ignores these options, so KestrelTests is what checks them.
static void ConfigureKestrel(KestrelServerOptions kestrel)
{
    // Why 64 KB, and not the default of about 30 MB: the largest order, with
    // 100 items and the longest ids, takes about 11 KB. Anything above the
    // limit is refused (413) before it takes up memory.
    const long maxRequestBodyBytes = 64 * 1024;
    kestrel.Limits.MaxRequestBodySize = maxRequestBodyBytes;

    // No "Server: Kestrel" header: it tells an attacker what to look for.
    kestrel.AddServerHeader = false;
}

static void ConfigureSwaggerUi(
    Swashbuckle.AspNetCore.SwaggerUI.SwaggerUIOptions options)
{
    options.SwaggerEndpoint("/openapi/v1.json", "Order Management API v1");
}
