namespace Thumela.Infrastructure.Persistence;

public static class SeedData
{
    /// <summary>
    /// A fixed application for Development and the integration tests, so there is something to own
    /// endpoints and events before API keys exist. Phase 7 issues real applications through the
    /// admin API and this becomes just one more sender.
    /// </summary>
    public static readonly Guid DevelopmentApplicationId = new("01930000-0000-7000-8000-000000000001");

    /// <summary>Fixed, because EF seed data must not change between migrations.</summary>
    public static readonly DateTimeOffset SeededAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
}
