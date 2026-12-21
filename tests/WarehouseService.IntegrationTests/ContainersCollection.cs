using OrderManagement.Tests.Shared;

namespace OrderManagement.WarehouseService.IntegrationTests;

/// <summary>
///     One SQL Server and one RabbitMQ, started once for every test class of
///     the collection. Each test still gets a database and a virtual host of
///     its own, so no test sees another's data or messages.
/// </summary>
[CollectionDefinition(Name)]
public sealed class ContainersCollection
    : ICollectionFixture<SqlServerFixture>, ICollectionFixture<RabbitMqFixture>
{
    public const string Name = "Containers";
}
