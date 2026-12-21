using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrderManagement.PaymentService.Persistence;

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
    : IDesignTimeDbContextFactory<PaymentDbContext>
{
    private const string DesignTimeConnection =
        "Server=localhost;Database=Payments;Integrated Security=true";

    public PaymentDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<PaymentDbContext> options =
            new DbContextOptionsBuilder<PaymentDbContext>()
                .UseSqlServer(DesignTimeConnection)
                .Options;

        PaymentDbContext context = new(options);
        return context;
    }
}
