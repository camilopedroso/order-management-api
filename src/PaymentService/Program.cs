using System.Text.Json.Serialization;
using OrderManagement.PaymentService;
using OrderManagement.PaymentService.Simulation;

// The payment service: reads order.created from RabbitMQ, charges the
// order with a simulated provider and answers with payment.approved or
// payment.rejected. Its only HTTP endpoints are the simulation's, in
// Development: the orders service never calls it over HTTP.

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddPaymentService(builder.Configuration);
builder.Services.AddProblemDetails();

// Strict numbers: "0.5" as a string is refused, as in the orders API.
builder.Services.ConfigureHttpJsonOptions(ConfigureJson);

// A body that cannot be read (invalid JSON, a number as text) is a 400 in
// every environment. In Development, Minimal API throws instead, to show
// the exception, and the exception handler would turn it into a 500.
builder.Services.Configure<RouteHandlerOptions>(DoNotThrowOnBadRequest);

WebApplication app = builder.Build();

// Unexpected exceptions and bodiless errors (a 404 for an unknown route)
// become a ProblemDetails, with no internal detail.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    // Creates or updates the database at startup: whoever runs the
    // project needs no extra command.
    await app.Services.MigrateDatabaseAsync();

    // Only in Development: anyone who reached it would be able to reject
    // every payment.
    app.MapSimulationEndpoints();
}

await app.RunAsync();

static void DoNotThrowOnBadRequest(RouteHandlerOptions options)
{
    options.ThrowOnBadRequest = false;
}

static void ConfigureJson(Microsoft.AspNetCore.Http.Json.JsonOptions options)
{
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
}
