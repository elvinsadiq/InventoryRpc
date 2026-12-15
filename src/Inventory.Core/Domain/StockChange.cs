namespace Inventory.Core.Domain;

public enum StockChangeKind
{
    Reserved = 1,
    Confirmed = 2,
    Released = 3,
    Expired = 4
}

public sealed record StockChange(
    string EventId,
    string Sku,
    StockChangeKind Kind,
    int AvailableDelta,
    int AvailableQuantity,
    int ReservedQuantity,
    string ReservationId,
    DateTimeOffset OccurredAt);
