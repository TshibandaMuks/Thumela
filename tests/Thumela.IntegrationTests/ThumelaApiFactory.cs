using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Thumela.IntegrationTests;

/// <summary>
/// Boots the real application against a given database.
/// </summary>
/// <remarks>
/// The environment matters: Development applies migrations at start-up, which is what gives tests
/// a schema. Tests that deliberately point at an unreachable database must not run as Development,
/// because the application would fail to start rather than come up degraded — the behaviour they
/// exist to check.
/// </remarks>
internal sealed class ThumelaApiFactory(string connectionString, string environment = "Development")
    : WebApplicationFactory<Program>
{
    internal const string WithoutStartupMigration = "Staging";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:Default", connectionString);
    }
}
