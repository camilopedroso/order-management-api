using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrderManagement.WarehouseService.Persistence;

/// <summary>
///     Creates the context for the dotnet-ef tool, which builds the
///     migrations from the model.
/// </summary>
/// <remarks>
///     Why a fake connection string: adding a migration reads the model
///     and never connects. Without this factory, the tool would start the
///     whole service (and its RabbitMQ workers) to get a context.
/// </remarks>
internal sealed class DesignTimeDbContextFactory
    : IDesignTimeDbContextFactory<WarehouseDbContext>
{
    private const string DesignTimeConnection =
        "Server=localhost;Database=Warehouse;Integrated Security=true";

    public WarehouseDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<WarehouseDbContext> options =
            new DbContextOptionsBuilder<WarehouseDbContext>()
                .UseSqlServer(DesignTimeConnection)
                .Options;

        WarehouseDbContext context = new(options);
        return context;
    }
}
