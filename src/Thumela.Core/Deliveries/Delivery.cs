namespace Thumela.Core.Deliveries;

/// <summary>
/// One event's journey to one endpoint. Rows of this type are also the work queue: the worker
/// claims pending rows whose <see cref="NextAttemptAt"/> has passed.
/// </summary>
public sealed class Delivery
{
    private Delivery()
    {
    }

    public Guid Id { get; private init; }

    public Guid EventId { get; private init; }

    public Guid EndpointId { get; private init; }

    public DeliveryStatus Status { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>The delivery this one replays, if any. Replays keep the original history (FR-18).</summary>
    public Guid? ReplayOf { get; private init; }

    public DateTimeOffset CreatedAt { get; private init; }

    internal static Delivery Schedule(Guid eventId, Guid endpointId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        EventId = eventId,
        EndpointId = endpointId,
        Status = DeliveryStatus.Pending,
        AttemptCount = 0,

        // Due immediately. The first attempt is not delayed; only retries are (FR-12).
        NextAttemptAt = now,
        CreatedAt = now,
    };
}
