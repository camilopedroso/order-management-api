using OrderManagement.Tests.Shared;

namespace OrderManagement.Infrastructure.IntegrationTests;

/// <summary>The test classes that share one SQL Server container.</summary>
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
