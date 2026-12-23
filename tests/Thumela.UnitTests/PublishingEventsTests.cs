using Thumela.Core.Deliveries;
using Thumela.Core.Endpoints;
using Thumela.Core.Events;

namespace Thumela.UnitTests;

public sealed class PublishingEventsTests
{
    private static readonly Guid ApplicationId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Fans_out_one_delivery_per_subscribing_endpoint()
    {
        var first = Endpoint("https://first.example/hook", "order.paid");
        var second = Endpoint("https://second.example/hook", "order.paid", "order.refunded");
        var unrelated = Endpoint("https://third.example/hook", "customer.created");

        var published = Publish("order.paid", first, second, unrelated);

        Assert.Equal(2, published.Deliveries.Count);
        Assert.Equal(
            new[] { first.Id, second.Id }.Order(),
            published.Deliveries.Select(delivery => delivery.EndpointId).Order());
    }

    [Fact]
    public void Accepts_an_event_that_matches_nothing()
    {
        var published = Publish("order.paid", Endpoint("https://example.test/hook", "customer.created"));

        Assert.Empty(published.Deliveries);
        Assert.Equal("order.paid", published.Type);
    }

    [Fact]
    public void Skips_disabled_endpoints()
    {
        var disabled = Endpoint("https://example.test/hook", "order.paid");
        disabled.Disable();

        Assert.Empty(Publish("order.paid", disabled).Deliveries);
    }

    [Fact]
    public void Skips_soft_deleted_endpoints()
    {
        var deleted = Endpoint("https://example.test/hook", "order.paid");
        deleted.SoftDelete(Now);

        Assert.Empty(Publish("order.paid", deleted).Deliveries);
    }

    [Fact]
    public void Schedules_the_first_attempt_immediately()
    {
        var delivery = Assert.Single(Publish("order.paid", Endpoint("https://example.test/hook", "order.paid")).Deliveries);

        Assert.Equal(DeliveryStatus.Pending, delivery.Status);
        Assert.Equal(0, delivery.AttemptCount);
        Assert.Equal(Now, delivery.NextAttemptAt);
    }

    [Fact]
    public void Matches_event_types_exactly()
    {
        var endpoint = Endpoint("https://example.test/hook", "order.paid");

        Assert.False(endpoint.Subscribes("order"));
        Assert.False(endpoint.Subscribes("order.paid.late"));
        Assert.False(endpoint.Subscribes("ORDER.PAID"));
        Assert.True(endpoint.Subscribes("order.paid"));
    }

    [Fact]
    public void Rejects_an_endpoint_with_no_event_types()
    {
        var failure = Assert.Throws<ArgumentException>(
            () => WebhookEndpoint.Register(ApplicationId, "https://example.test/hook", [], null, Now));

        Assert.Equal("eventTypes", failure.ParamName);
    }

    private static WebhookEndpoint Endpoint(string url, params string[] eventTypes) =>
        WebhookEndpoint.Register(ApplicationId, url, eventTypes, null, Now);

    private static WebhookEvent Publish(string type, params WebhookEndpoint[] endpoints) =>
        WebhookEvent.Publish(ApplicationId, type, """{"id":1}""", null, endpoints, Now);
}
