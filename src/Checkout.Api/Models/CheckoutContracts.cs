namespace Checkout.Api.Models;

public sealed record CreateReservationHttpRequest(
    string Sku,
    int Quantity,
    string OrderId,
    string IdempotencyKey,
    int? TtlSeconds = null);

public sealed record StockDto(
    string Sku,
    int AvailableQuantity,
    int ReservedQuantity,
    DateTimeOffset UpdatedAt);

public sealed record ReservationDto(
    string ReservationId,
    string Sku,
    int Quantity,
    string OrderId,
    string Status,
    DateTimeOffset ExpiresAt,
    StockDto Stock);
