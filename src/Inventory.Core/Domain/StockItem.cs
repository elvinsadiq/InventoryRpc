namespace Inventory.Core.Domain;

public sealed record StockItem(
    string Sku,
    int AvailableQuantity,
    int ReservedQuantity,
    DateTimeOffset UpdatedAt);
