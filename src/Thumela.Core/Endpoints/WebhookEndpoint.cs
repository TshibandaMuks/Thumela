namespace Thumela.Core.Endpoints;

/// <summary>
/// A receiver registered by a sender, named <c>WebhookEndpoint</c> rather than <c>Endpoint</c>
/// because ASP.NET Core already has a type of that name in scope throughout the API project.
/// </summary>
public sealed class WebhookEndpoint
{
    private WebhookEndpoint()
    {
    }

    public Guid Id { get; private init; }

    public Guid ApplicationId { get; private init; }

    public string Url { get; private set; } = null!;

    public IReadOnlyList<string> EventTypes { get; private set; } = [];

    public string? Description { get; private set; }

    public bool IsEnabled { get; private set; }

    public DateTimeOffset CreatedAt { get; private init; }

    /// <summary>Set on soft delete. History outlives the endpoint it belongs to (FR-2).</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    public static WebhookEndpoint Register(
        Guid applicationId,
        string url,
        IReadOnlyList<string> eventTypes,
        string? description,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentNullException.ThrowIfNull(eventTypes);

        if (eventTypes.Count == 0)
        {
            throw new ArgumentException("An endpoint must subscribe to at least one event type.", nameof(eventTypes));
        }

        return new WebhookEndpoint
        {
            Id = Guid.CreateVersion7(),
            ApplicationId = applicationId,
            Url = url,
            EventTypes = [.. eventTypes.Select(type => type.Trim()).Distinct(StringComparer.Ordinal)],
            Description = description,
            IsEnabled = true,
            CreatedAt = now,
        };
    }

    /// <summary>
    /// Stops new deliveries without losing history. Used by a sender turning an endpoint off and
    /// by the worker when a receiver answers 410 Gone (FR-2, FR-14).
    /// </summary>
    public void Disable() => IsEnabled = false;

    public void Enable() => IsEnabled = true;

    /// <summary>Soft delete, so past deliveries and attempts still resolve their endpoint (FR-2).</summary>
    public void SoftDelete(DateTimeOffset now) => DeletedAt ??= now;

    /// <summary>
    /// Whether this endpoint should receive an event of the given type. Deleted and disabled
    /// endpoints match nothing, which is what stops a disabled receiver accruing a backlog.
    /// </summary>
    public bool Subscribes(string eventType) =>
        IsEnabled
        && DeletedAt is null
        && EventTypes.Contains(eventType, StringComparer.Ordinal);
}
