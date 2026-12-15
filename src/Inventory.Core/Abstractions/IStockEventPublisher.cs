using Inventory.Core.Domain;

namespace Inventory.Core.Abstractions;

public interface IStockEventPublisher
{
    void Publish(StockChange change);
}
