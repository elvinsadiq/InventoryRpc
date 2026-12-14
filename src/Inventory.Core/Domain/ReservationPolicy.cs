namespace Inventory.Core.Domain;

public sealed record ReservationPolicy(
    TimeSpan DefaultTtl,
    TimeSpan MinTtl,
    TimeSpan MaxTtl,
    int MaxQuantityPerReservation);
