using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Thumela.Core.Endpoints;
using Thumela.Core.Events;
using Thumela.Infrastructure.Persistence;

namespace Thumela.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class AtomicWriteTests(PostgresFixture postgres)
{
    /// <summary>
    /// The promise behind a 202 is that an accepted event will be delivered. That only holds if the
    /// event and its deliveries become visible together, so a failure while writing the deliveries
    /// must leave no event behind for anyone to find (FR-6, BR-1).
    /// </summary>
    /// <remarks>
    /// The failure is induced with a delivery pointing at an endpoint that was never saved, which
    /// violates the foreign key — the same class of error a real constraint violation would raise
    /// partway through the write.
    /// </remarks>
    [Fact]
    public async Task A_failure_writing_deliveries_leaves_no_event_behind()
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ThumelaDbContext>();

        var unsavedEndpoint = WebhookEndpoint.Register(
            SeedData.DevelopmentApplicationId,
            "https://receiver.test/never-registered",
            ["order.paid"],
            null,
            DateTimeOffset.UtcNow);

        var published = WebhookEvent.Publish(
            SeedData.DevelopmentApplicationId,
            "order.paid",
            """{"orderId":"A-3"}""",
            idempotencyKey: null,
            [unsavedEndpoint],
            DateTimeOffset.UtcNow);

        Assert.Single(published.Deliveries);

        database.Events.Add(published);

        await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());

        using var verificationScope = factory.Services.CreateScope();
        var verification = verificationScope.ServiceProvider.GetRequiredService<ThumelaDbContext>();

        Assert.False(await verification.Events.AnyAsync(stored => stored.Id == published.Id));
        Assert.False(await verification.Deliveries.AnyAsync(stored => stored.EventId == published.Id));
    }
}
