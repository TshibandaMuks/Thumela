using Thumela.Core.Deliveries;
using Thumela.Core.Endpoints;

namespace Thumela.Core.Events;

/// <summary>
/// Something that happened in a sender's system, together with the deliveries it fans out to.
/// Named <c>WebhookEvent</c> because <c>Event</c> is a reserved word in other .NET languages
/// and forces every usage to be escaped as <c>@event</c>.
/// </summary>
public sealed class WebhookEvent
{
    private readonly List<Delivery> deliveries = [];

    private WebhookEvent()
    {
    }

    public Guid Id { get; private init; }

    public Guid ApplicationId { get; private init; }

    public string Type { get; private init; } = null!;

    /// <summary>The sender's JSON body, stored verbatim.</summary>
    public string Payload { get; private init; } = null!;

    public string? IdempotencyKey { get; private init; }

    public DateTimeOffset CreatedAt { get; private init; }

    public IReadOnlyList<Delivery> Deliveries => deliveries;

    /// <summary>
    /// Builds the event and one delivery per subscribing endpoint, so that persisting the result
    /// is a single write. The fan-out happens here rather than at save time because an event and
    /// its deliveries must become visible together or not at all (FR-6, BR-1).
    /// </summary>
    /// <remarks>
    /// An event matching no endpoint is still a valid event with zero deliveries (FR-9). Dropping
    /// it would lose the record of something that genuinely happened, and endpoints registered
    /// later are a reason to have kept it.
    /// </remarks>
    public static WebhookEvent Publish(
        Guid applicationId,
        string type,
        string payload,
        string? idempotencyKey,
        IEnumerable<WebhookEndpoint> candidateEndpoints,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);
        ArgumentNullException.ThrowIfNull(candidateEndpoints);

        var published = new WebhookEvent
        {
            Id = Guid.CreateVersion7(),
            ApplicationId = applicationId,
            Type = type,
            Payload = payload,
            IdempotencyKey = idempotencyKey,
            CreatedAt = now,
        };

        foreach (var endpoint in candidateEndpoints.Where(endpoint => endpoint.Subscribes(type)))
        {
            published.deliveries.Add(Delivery.Schedule(published.Id, endpoint.Id, now));
        }

        return published;
    }
}
