using System.Reflection;
using FluentAssertions;
using NetArchTest.Rules;

namespace OrderManagement.Architecture.Tests;

/// <summary>
///     Dependencies point inward: Domain ← Application ← Infrastructure / Api.
///     These rules read the compiled IL, so a forbidden dependency fails the
///     test run even when it compiles.
/// </summary>
public class LayerDependencyTests
{
    [Fact]
    [Trait("Category", "Architecture")]
    public void Domain_Should_Not_Know_About_Persistence_Or_Frameworks()
    {
        TestResult result = Types.InAssembly(Layers.Domain)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "System.ComponentModel.DataAnnotations",
                "FluentValidation",
                "Microsoft.AspNetCore",
                "Microsoft.Extensions")
            .GetResult();

        result.ShouldPass(
            "the domain knows nothing about persistence or frameworks");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Domain_Should_Not_Depend_On_Other_Layers()
    {
        TestResult result = Types.InAssembly(Layers.Domain)
            .ShouldNot()
            .HaveDependencyOnAny(
                "OrderManagement.Application",
                "OrderManagement.Infrastructure",
                "OrderManagement.Contracts",
                "OrderManagement.Api")
            .GetResult();

        result.ShouldPass("the domain is the innermost layer");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Domain_Assembly_Should_Reference_Only_The_Base_Class_Library()
    {
        AssemblyName[] references = Layers.Domain.GetReferencedAssemblies();
        List<string?> names =
            [.. references.Select(reference => reference.Name)];

        names.Should().OnlyContain(
            name => name!.StartsWith("System"),
            "the domain project references no package and no other project");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Application_Should_Not_Depend_On_Outer_Layers_Or_Data_Access()
    {
        TestResult result = Types.InAssembly(Layers.Application)
            .ShouldNot()
            .HaveDependencyOnAny(
                "OrderManagement.Infrastructure",
                "OrderManagement.Contracts",
                "OrderManagement.Api",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.Data.SqlClient",
                "Microsoft.AspNetCore")
            .GetResult();

        result.ShouldPass(
            "the application defines the abstractions and the outer layers "
            + "implement them");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Infrastructure_Should_Not_Depend_On_Api_Or_Web()
    {
        TestResult result = Types.InAssembly(Layers.Infrastructure)
            .ShouldNot()
            .HaveDependencyOnAny(
                "OrderManagement.Contracts",
                "OrderManagement.Api",
                "Microsoft.AspNetCore")
            .GetResult();

        result.ShouldPass(
            "the infrastructure does not depend on the presentation layer");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Contracts_Should_Not_Depend_On_Any_Layer()
    {
        TestResult result = Types.InAssembly(Layers.Contracts)
            .ShouldNot()
            .HaveDependencyOnAny(
                "OrderManagement.Domain",
                "OrderManagement.Application",
                "OrderManagement.Infrastructure",
                "OrderManagement.Api")
            .GetResult();

        result.ShouldPass(
            "the HTTP contracts are plain DTOs that API clients can share");
    }

    [Fact]
    [Trait("Category", "Architecture")]
    public void Api_Should_Not_Use_Data_Access()
    {
        TestResult result = Types.InAssembly(Layers.Api)
            .ShouldNot()
            .HaveDependencyOnAny(
                "OrderManagement.Infrastructure.Persistence",
                "Microsoft.EntityFrameworkCore")
            .GetResult();

        result.ShouldPass(
            "the API goes through the application's handlers, never "
            + "straight to the database");
    }
}
