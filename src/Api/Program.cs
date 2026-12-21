using OrderManagement.Api;
using OrderManagement.Application;
using OrderManagement.Infrastructure;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddPresentation()
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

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

static void ConfigureSwaggerUi(
    Swashbuckle.AspNetCore.SwaggerUI.SwaggerUIOptions options)
{
    options.SwaggerEndpoint("/openapi/v1.json", "Order Management API v1");
}
