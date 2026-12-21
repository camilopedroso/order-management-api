using NetArchTest.Rules;
using OrderManagement.Application.Common.Interfaces.Persistence;

namespace OrderManagement.Architecture.Tests;

/// <summary>
///     The CQRS conventions and the layers' habits, which the compiler does
///     not check.
/// </summary>
public class ConventionTests
{
    [Theory]
    [Trait("Category", "Architecture")]
    [InlineData(typeof(IOrderRepository))]
    [InlineData(typeof(IProductRepository))]
    [InlineData(typeof(IUnitOfWork))]
    public void Queries_Should_Not_Use_The_Write_Side(Type writeSide)
    {
        TestResult result = Types.InAssembly(Layers.Application)
            .That().ResideInNamespaceContaining(".Queries")
            .ShouldNot().HaveDependencyOnAny(writeSide.FullName!)
            .GetResult();

        result.ShouldPass(
            "the queries read through IOrderQueries, never through the "
            + "aggregates or the unit of work (CQRS)");
    }

    /// <summary>
    ///     Every handler and validator of the Application is <c>sealed</c>.
    /// </summary>
    /// <remarks>
    ///     Why: extra behavior (logging, validation) comes in through
    ///     decorators, which wrap every handler at once. A subclass would
    ///     change one handler only and, registered in place of the original,
    ///     could even skip the decorators. The rule finds the classes by the
    ///     suffix of their names, so it also covers the ones still to come.
    /// </remarks>
    [Theory]
    [Trait("Category", "Architecture")]
    [InlineData("Handler", "extra behavior comes in through decorators")]
    [InlineData("Validator", "each validator checks a single request")]
    public void Handlers_And_Validators_Should_Be_Sealed(
        string nameSuffix,
        string because)
    {
        TestResult result = Types.InAssembly(Layers.Application)
            .That().AreClasses().And().HaveNameEndingWith(nameSuffix)
            .Should().BeSealed()
            .GetResult();

        result.ShouldPass(because);
    }
}
