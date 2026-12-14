using Inventory.Core.Domain;

namespace Inventory.Core.Abstractions;

public interface IStockStore
{
    StockItem? GetStock(string sku);

    DomainResult<ReservationOutcome> Reserve(
        string sku,
        int quantity,
        string orderId,
        string idempotencyKey,
        DateTimeOffset now,
        TimeSpan ttl);

    DomainResult<ReservationOutcome> TransitionReservation(
        string reservationId,
        ReservationState targetState,
        DateTimeOffset now);
}
