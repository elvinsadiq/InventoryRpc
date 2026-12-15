using System.Threading.Channels;
using Inventory.Core.Domain;

namespace Inventory.Core.Abstractions;

public interface IStockSubscription : IDisposable
{
    ChannelReader<StockChange> Reader { get; }
}

public interface IStockEventReader
{
    /// <param name="skus">Normalized SKUs to follow; empty means all SKUs.</param>
    IStockSubscription Subscribe(IReadOnlyCollection<string> skus);
}
