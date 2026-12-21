using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Domain.OrderAggregate;
using OrderManagement.Infrastructure.Persistence.DataModels;
using OrderManagement.Infrastructure.Persistence.Seed;
using OrderManagement.Tests.Shared;

namespace OrderManagement.Infrastructure.IntegrationTests.Persistence;

[Collection(ContainersCollection.Name)]
public class SeedAndRestockTests(SqlServerFixture sqlServer)
    : IAsyncLifetime
{
    private readonly TestDatabase _database = new(sqlServer);

    public Task InitializeAsync()
    {
        Task created = _database.CreateAsync();
        return created;
    }

    public Task DisposeAsync()
    {
        Task deleted = _database.DeleteAsync();
        return deleted;
    }

    [Fact]
    [Trait("Category", "Seed")]
    public async Task The_Migrations_Should_Create_The_Example_Products()
    {
        // Act
        await using TestScope scope = _database.CreateScope();
        List<ProductDataModel> products = await scope.Context.Products
            .OrderBy(product => product.Id)
            .ToListAsync();

        // Assert: the two products of the assessment's example, at 50.00.
        products.Should().HaveCount(5);
        products.Should().OnlyContain(
            product => product.StockQuantity == ProductSeed.InitialStock);
        products[0].Id.Should().Be("PROD-001");
        products[0].Price.Should().Be(50.00m);
        products[1].Id.Should().Be("PROD-002");
        products[1].Price.Should().Be(50.00m);
    }

    [Fact]
    [Trait("Category", "Seed")]
    public async Task The_Restock_Script_Should_Add_Units_To_Every_Product()
    {
        // Arrange: an order reserves 30 units of PROD-001.
        await _database.PlaceAsync(
            "key-1", new RequestedItem("PROD-001", 30));
        string script = await File.ReadAllTextAsync("restock.sql");

        // Act
        await using (TestScope scope = _database.CreateScope())
        {
            await scope.Context.Database.ExecuteSqlRawAsync(script);
        }

        // Assert: 100 more units each; the reservation is kept.
        (await _database.StockOfAsync("PROD-001")).Should().Be(170);
        (await _database.StockOfAsync("PROD-002")).Should().Be(200);
    }
}
