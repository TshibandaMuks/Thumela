using Thumela.Infrastructure.Persistence;

namespace Thumela.Api.Auth;

/// <summary>
/// Resolves every request to the seeded development application. Phase 7 replaces this with a
/// lookup from the request's API key; nothing else has to change, because callers already read the
/// identifier from <see cref="IApplicationContext"/> rather than assuming it.
/// </summary>
internal sealed class SeededApplicationContext : IApplicationContext
{
    public Guid ApplicationId => SeedData.DevelopmentApplicationId;
}
