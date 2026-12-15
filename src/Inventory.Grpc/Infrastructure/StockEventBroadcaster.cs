using System.Collections.Concurrent;
using System.Threading.Channels;
using Inventory.Core.Abstractions;
using Inventory.Core.Domain;

namespace Inventory.Grpc.Infrastructure;

public sealed class StockEventBroadcaster : IStockEventPublisher, IStockEventReader
{
    private const int SubscriberCapacity = 256;

    private readonly ConcurrentDictionary<Guid, Subscription> _subscriptions = new();

    public void Publish(StockChange change)
    {
        foreach (var subscription in _subscriptions.Values)
        {
            if (subscription.Accepts(change.Sku))
            {
                subscription.Writer.TryWrite(change);
            }
        }
    }

    public IStockSubscription Subscribe(IReadOnlyCollection<string> skus)
    {
        // DropOldest keeps a slow watcher from blocking reservations; it just sees a gap.
        var channel = Channel.CreateBounded<StockChange>(new BoundedChannelOptions(SubscriberCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });

        var id = Guid.NewGuid();
        var subscription = new Subscription(
            channel,
            skus.ToHashSet(StringComparer.Ordinal),
            () => _subscriptions.TryRemove(id, out _));

        _subscriptions[id] = subscription;
        return subscription;
    }

    private sealed class Subscription(
        Channel<StockChange> channel,
        HashSet<string> skus,
        Action onDispose) : IStockSubscription
    {
        public ChannelReader<StockChange> Reader => channel.Reader;

        public ChannelWriter<StockChange> Writer => channel.Writer;

        public bool Accepts(string sku) => skus.Count == 0 || skus.Contains(sku);

        public void Dispose()
        {
            onDispose();
            channel.Writer.TryComplete();
        }
    }
}
