using Testcontainers.PostgreSql;

namespace Thumela.IntegrationTests;

/// <summary>
/// A real PostgreSQL 17 in a container, shared by every test in a class. Tests run against the
/// same engine and version as production, so behaviour that only PostgreSQL has — row locking,
/// partial indexes, jsonb — is actually exercised rather than approximated.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:17").Build();

    public string ConnectionString => container.GetConnectionString();

    public Task InitializeAsync() => container.StartAsync();

    public Task DisposeAsync() => container.DisposeAsync().AsTask();
}
