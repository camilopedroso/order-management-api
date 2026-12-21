using NetArchTest.Rules;

namespace OrderManagement.Architecture.Tests;

/// <summary>
///     The services share no code: each one keeps its own copy of the
///     messages and of the messaging classes (see docs/decisions.md).
/// </summary>
public class ServiceBoundaryTests
{
    [Fact]
    [Trait("Category", "Architecture")]
    public void PaymentService_Should_Not_Depend_On_The_Other_Services()
    {
        TestResult result = Types.InAssembly(Layers.PaymentService)
            .ShouldNot()
            .HaveDependencyOnAny(
                "OrderManagement.Domain",
                "OrderManagement.Application",
                "OrderManagement.Infrastructure",
                "OrderManagement.Contracts",
                "OrderManagement.Api",
                "OrderManagement.WarehouseService")
            .GetResult();

        result.ShouldPass(
            "the payment service talks to the other services only through "
            + "messages");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void WarehouseService_Should_Not_Depend_On_The_Other_Services()
    {
        TestResult result = Types.InAssembly(Layers.WarehouseService)
            .ShouldNot()
            .HaveDependencyOnAny(
                "OrderManagement.Domain",
                "OrderManagement.Application",
                "OrderManagement.Infrastructure",
                "OrderManagement.Contracts",
                "OrderManagement.Api",
                "OrderManagement.PaymentService")
            .GetResult();

        result.ShouldPass(
            "the warehouse service talks to the other services only "
            + "through messages");
    }
}
