using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Tests.Shared;
using OrderManagement.WarehouseService.Persistence;
using OrderManagement.WarehouseService.Shipments;

namespace OrderManagement.WarehouseService.IntegrationTests;

/// <summary>
///     The race between a confirmation and a cancel of the same order,
///     each inserting a shipment: the loser must be retried, not dropped.
/// </summary>
[Collection(ContainersCollection.Name)]
public sealed class ShipmentSavesTests(SqlServerFixture sqlServer)
    : IAsyncLifetime
{
    private static readonly DateTime Now =
        new(2026, 11, 27, 14, 0, 0, DateTimeKind.Utc);

    private readonly string _connectionString =
        sqlServer.CreateDatabaseConnectionString();

    public async Task InitializeAsync()
    {
        await using WarehouseDbContext context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using WarehouseDbContext context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task A_second_shipment_for_the_order_is_a_conflict()
    {
        // Arrange: the confirmation saved its shipment first.
        await using (WarehouseDbContext first = CreateContext())
        {
            Shipment prepared =
                Shipment.Prepare("ORD-10001", Now, TimeSpan.FromHours(1));
            first.Shipments.Add(prepared);
            await first.SaveNewShipmentAsync(default);
        }

        await using WarehouseDbContext second = CreateContext();
        Shipment cancelled =
            Shipment.CancelledBeforePreparation("ORD-10001", Now);
        second.Shipments.Add(cancelled);

        // Act
        Func<Task> save = () => second.SaveNewShipmentAsync(default);

        // Assert: not a unique violation, so the host retries it.
        await save.Should().ThrowAsync<ShipmentConflictException>();
    }

    private WarehouseDbContext CreateContext()
    {
        DbContextOptions<WarehouseDbContext> options =
            new DbContextOptionsBuilder<WarehouseDbContext>()
                .UseSqlServer(_connectionString)
                .Options;

        WarehouseDbContext context = new(options);
        return context;
    }
}
