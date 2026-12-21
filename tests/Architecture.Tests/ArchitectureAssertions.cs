using FluentAssertions;
using NetArchTest.Rules;

namespace OrderManagement.Architecture.Tests;

internal static class ArchitectureAssertions
{
    /// <summary>
    ///     Fails with the reason and the full names of the types that broke
    ///     the rule.
    /// </summary>
    public static void ShouldPass(this TestResult result, string because)
    {
        List<string> failingTypes =
            [.. (result.FailingTypes ?? []).Select(type => type.FullName)];
        string violations = string.Join(", ", failingTypes);
        string reason = $"{because}. Violations: {violations}";

        result.IsSuccessful.Should().BeTrue(reason);
    }
}
