using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Thumela.Api.Endpoints;
using Thumela.Core.Deliveries;
using Thumela.Infrastructure.Persistence;

namespace Thumela.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class EventRoutesTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Writes_the_event_and_one_delivery_per_matching_endpoint()
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var eventType = UniqueEventType();
        var first = await RegisterAsync(client, eventType);
        var second = await RegisterAsync(client, eventType);
        await RegisterAsync(client, UniqueEventType());

        var response = await client.PostAsJsonAsync(
            "/v1/events",
            new PublishEventRequest(eventType, Payload("""{"orderId":"A-1","amount":4200}""")));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var accepted = await response.Content.ReadFromJsonAsync<PublishEventResponse>();
        Assert.NotNull(accepted);
        Assert.Equal(2, accepted.Deliveries);

        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ThumelaDbContext>();

        var stored = await database.Events
            .AsNoTracking()
            .Include(webhookEvent => webhookEvent.Deliveries)
            .SingleAsync(webhookEvent => webhookEvent.Id == accepted.Id);

        Assert.Equal(eventType, stored.Type);
        Assert.Equal(2, stored.Deliveries.Count);
        Assert.All(stored.Deliveries, delivery => Assert.Equal(DeliveryStatus.Pending, delivery.Status));
        Assert.All(stored.Deliveries, delivery => Assert.Equal(0, delivery.AttemptCount));
        Assert.Equal(
            new[] { first, second }.Order(),
            stored.Deliveries.Select(delivery => delivery.EndpointId).Order());
    }

    [Fact]
    public async Task Accepts_and_stores_an_event_that_matches_no_endpoint()
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/v1/events",
            new PublishEventRequest(UniqueEventType(), Payload("""{"nobody":"listening"}""")));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var accepted = await response.Content.ReadFromJsonAsync<PublishEventResponse>();
        Assert.NotNull(accepted);
        Assert.Equal(0, accepted.Deliveries);

        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<ThumelaDbContext>();
        Assert.True(await database.Events.AnyAsync(webhookEvent => webhookEvent.Id == accepted.Id));
    }

    [Fact]
    public async Task Returns_the_event_with_its_deliveries()
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var eventType = UniqueEventType();
        var endpointId = await RegisterAsync(client, eventType);

        var accepted = await (await client.PostAsJsonAsync(
                "/v1/events",
                new PublishEventRequest(eventType, Payload("""{"orderId":"A-2"}"""))))
            .Content.ReadFromJsonAsync<PublishEventResponse>();

        var fetched = await client.GetFromJsonAsync<EventResponse>($"/v1/events/{accepted!.Id}");

        Assert.NotNull(fetched);
        Assert.Equal(eventType, fetched.Type);
        Assert.Equal("A-2", fetched.Payload.GetProperty("orderId").GetString());

        var delivery = Assert.Single(fetched.Deliveries);
        Assert.Equal(endpointId, delivery.EndpointId);
        Assert.Equal("pending", delivery.Status);
    }

    [Fact]
    public async Task Returns_404_for_an_unknown_event()
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/v1/events/{Guid.CreateVersion7()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Rejects_an_event_with_no_type(string type)
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/v1/events",
            new PublishEventRequest(type, Payload("""{"a":1}""")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(
            "event type is required",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_a_payload_that_is_not_an_object_or_array()
    {
        using var factory = new ThumelaApiFactory(postgres.ConnectionString);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/v1/events",
            new PublishEventRequest(UniqueEventType(), Payload("\"just a string\"")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static string UniqueEventType() => $"test.{Guid.CreateVersion7():N}";

    private static JsonElement Payload(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static async Task<Guid> RegisterAsync(HttpClient client, string eventType)
    {
        var response = await client.PostAsJsonAsync(
            "/v1/endpoints",
            new RegisterEndpointRequest($"https://receiver.test/{Guid.CreateVersion7():N}", [eventType], null));

        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<EndpointResponse>();
        return created!.Id;
    }
}
