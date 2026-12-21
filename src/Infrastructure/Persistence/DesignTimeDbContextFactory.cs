using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
///     Creates the context for the dotnet-ef tool, which builds the
///     migrations from the model.
/// </summary>
/// <remarks>
///     Why: the tool needs a context, and this project has no host to give
///     it one. Used only at design time; the app builds its context in
///     <c>DependencyInjection</c>.
///     Why a fake connection string: adding a migration reads the model
///     and never connects. Applying one (database update) needs the real
///     string: pass it with <c>--connection</c>.
/// </remarks>
internal sealed class DesignTimeDbContextFactory
    : IDesignTimeDbContextFactory<OrderManagementDbContext>
{
    private const string DesignTimeConnection =
        "Server=localhost;Database=OrderManagement;Integrated Security=true";

    public OrderManagementDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<OrderManagementDbContext> options =
            new DbContextOptionsBuilder<OrderManagementDbContext>()
                .UseSqlServer(DesignTimeConnection)
                .Options;

        OrderManagementDbContext context = new(options);
        return context;
    }
}
