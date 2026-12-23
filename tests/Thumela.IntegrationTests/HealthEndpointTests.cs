using System.Net;

namespace Thumela.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class HealthEndpointTests(PostgresFixture postgres)
{
    // Port 1 is never listening, and a one-second timeout keeps the failure fast.
    private const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=thumela;Username=thumela;Password=thumela;Timeout=1";

    [Fact]
    public async Task Liveness_passes_when_the_database_is_unreachable()
    {
        using var factory = new ThumelaApiFactory(
            UnreachableDatabase,
            ThumelaApiFactory.WithoutStartupMigration);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Readiness_passes_when_the_database_is_reachable()
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Readiness_fails_when_the_database_is_unreachable()
    {
        using var factory = new ThumelaApiFactory(
            UnreachableDatabase,
            ThumelaApiFactory.WithoutStartupMigration);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
