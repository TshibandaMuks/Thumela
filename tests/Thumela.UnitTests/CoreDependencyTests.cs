using Thumela.Core.Deliveries;

namespace Thumela.UnitTests;

public sealed class CoreDependencyTests
{
    private static readonly string[] ForbiddenPrefixes =
    [
        "Microsoft.AspNetCore",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Serilog",
    ];

    /// <summary>
    /// Guards the one architectural rule the rest of the design leans on: Core holds the delivery
    /// rules and must stay testable with no database and no web server. A reference added here
    /// would not break a build, so nothing but a test will catch it.
    /// </summary>
    [Fact]
    public void Core_references_no_infrastructure()
    {
        var offenders = typeof(DeliveryStatus).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => ForbiddenPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .ToArray();

        Assert.Empty(offenders);
    }
}
