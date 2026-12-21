using OrderManagement.WarehouseService;

// The warehouse service: reads order.confirmed and order.cancelled from
// RabbitMQ, prepares each confirmed order for a while, and publishes
// order.shipped when its goods leave. A worker with no HTTP endpoint:
// nobody calls it; it only reacts to messages.

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWarehouseService(builder.Configuration);

IHost host = builder.Build();

IHostEnvironment environment =
    host.Services.GetRequiredService<IHostEnvironment>();
if (environment.IsDevelopment())
{
    // Creates or updates the database at startup: whoever runs the
    // project needs no extra command.
    await host.Services.MigrateDatabaseAsync();
}

await host.RunAsync();
