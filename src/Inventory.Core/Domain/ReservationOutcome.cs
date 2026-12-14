namespace Inventory.Core.Domain;

public sealed record ReservationOutcome(
    ReservationRecord Reservation,
    StockItem Stock);
