using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Infrastructure.Persistence;

namespace OrderManagement.Infrastructure.IntegrationTests.Persistence;

public class MigrationTests
{
    /// <summary>
    ///     Fails when the model changed and nobody added a migration.
    /// </summary>
    /// <remarks>
    ///     Why: the database is built only by the migrations, here and in
    ///     production. A model change without one would reach production as
    ///     a missing column or index. It needs no database: it compares the
    ///     model with the last migration's snapshot.
    /// </remarks>
    [Fact]
    [Trait("Category", "Persistence")]
    public void The_Migrations_Should_Match_The_Model()
    {
        // Arrange
        DesignTimeDbContextFactory factory = new();
        using OrderManagementDbContext context = factory.CreateDbContext([]);

        // Act
        bool pending = context.Database.HasPendingModelChanges();

        // Assert
        pending.Should().BeFalse(
            "every change to the model needs a migration "
            + "(dotnet ef migrations add)");
    }
}
