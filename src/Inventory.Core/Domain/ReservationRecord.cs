namespace Inventory.Core.Domain;

public sealed record ReservationRecord(
    string ReservationId,
    string Sku,
    int Quantity,
    string OrderId,
    string IdempotencyKey,
    ReservationState State,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);
