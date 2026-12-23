namespace Thumela.Core.Deliveries;

/// <summary>
/// The terminal-or-pending state of a single delivery attempt chain.
/// </summary>
public enum DeliveryStatus
{
    Pending,
    Succeeded,
    Dead,
    Cancelled,
}
