namespace Thumela.IntegrationTests;

/// <summary>
/// One PostgreSQL container shared by every integration test class. Starting a container per class
/// would multiply the slowest part of the suite; tests assert on the rows they created rather than
/// on table totals, so sharing is safe.
/// </summary>
[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
