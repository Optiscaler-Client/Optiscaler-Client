using System.Linq;
using System.Reflection;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class OsTraitMetaTests
{
    private static bool HasOsTrait(MemberInfo member, MemberInfo? declaringType)
    {
        foreach (var source in declaringType == null ? new[] { member } : new[] { member, declaringType })
        {
            if (source.GetCustomAttributesData().Any(a =>
                    a.AttributeType.Name == "TraitAttribute" &&
                    a.ConstructorArguments.Count == 2 &&
                    a.ConstructorArguments[0].Value as string == "OS" &&
                    !string.IsNullOrEmpty(a.ConstructorArguments[1].Value as string)))
                return true;
        }
        return false;
    }

    [Fact]
    public void EveryAvaloniaFact_HasAnOsTrait()
    {
        var assembly = typeof(OsTraitMetaTests).Assembly;
        var missing = assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                .Where(m => m.GetCustomAttributes<AvaloniaFactAttribute>(inherit: true).Any())
                .Where(m => !HasOsTrait(m, t))
                .Select(m => $"{t.FullName}.{m.Name}"))
            .ToList();

        missing.Should().BeEmpty(
            "CI filters headless UI tests by OS trait; an untagged AvaloniaFact would silently never run");
    }
}
