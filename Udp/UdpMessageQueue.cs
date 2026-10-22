using System.Collections.Concurrent;

namespace SRF.Network.Udp;

/// <summary>
/// Singleton service that holds the UDP send queue and the underlying multicast client.
/// Consumers inject <see cref="IUdpMessageQueue"/> to enqueue messages. The
/// <see cref="Hosting.UdpConnectionManager"/> background service drains this queue.
/// </summary>
public sealed class UdpMessageQueue : IUdpMessageQueue, IDisposable
{
    private readonly BlockingCollection<UdpQueueItem> _queue;
    private readonly ILogger<UdpMessageQueue> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly int _maxQueuedMessages;
    private bool _disposed;
    private long _droppedOnOverflow;

    /// <summary>
    /// The underlying UDP multicast client used for actual transport.
    /// Consumers who need to receive messages or check connection status
    /// should inject <see cref="IUdpMulticastClient"/> directly.
    /// </summary>
    public IUdpMulticastClient Client { get; }

    public int QueuedMessageCount => _queue.Count;
    public bool IsCompleted => _queue.IsCompleted;

    public UdpMessageQueue(IUdpMulticastClient client, ILogger<UdpMessageQueue> logger, TimeProvider timeProvider, int maxQueuedMessages)
    {
        Client = client ?? throw new ArgumentNullException(nameof(client));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _maxQueuedMessages = Math.Max(1, maxQueuedMessages);
        _queue = new BlockingCollection<UdpQueueItem>(_maxQueuedMessages);
    }

    /// <inheritdoc />
    public UdpQueueItem Enqueue(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (_queue.IsAddingCompleted)
            throw new InvalidOperationException("Cannot enqueue: the message queue has been shut down.");

        var item = new UdpQueueItem(data, _timeProvider.GetUtcNow());
        TryEnqueueWithOverflowHandling(item, "enqueue");
        _logger.LogTrace("Enqueued UDP message ({ByteCount} bytes). Queue depth: {QueueDepth}",
            data.Length, _queue.Count);
        return item;
    }

    /// <summary>
    /// Blocks until a message is available or cancellation is requested.
    /// Called exclusively by <see cref="Hosting.UdpConnectionManager"/>.
    /// </summary>
    internal UdpQueueItem Take(CancellationToken cancellationToken)
        => _queue.Take(cancellationToken);

    /// <summary>
    /// Re-adds a previously dequeued item back to the queue, preserving its attempt count.
    /// Called exclusively by <see cref="Hosting.UdpConnectionManager"/> for retry/requeue logic.
    /// </summary>
    internal void Requeue(UdpQueueItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        TryEnqueueWithOverflowHandling(item, "requeue");
    }

    /// <summary>
    /// Signals that no more messages will be added to the queue.
    /// Called by <see cref="Hosting.UdpConnectionManager"/> during shutdown.
    /// </summary>
    internal void CompleteAdding() => _queue.CompleteAdding();

    public void Dispose()
    {
        if (_disposed)
            return;
        _queue.Dispose();
        _disposed = true;
    }

    private void TryEnqueueWithOverflowHandling(UdpQueueItem item, string operation)
    {
        while (!_queue.IsAddingCompleted)
        {
            if (_queue.TryAdd(item))
                return;

            if (!_queue.TryTake(out _))
                break;

            var dropped = Interlocked.Increment(ref _droppedOnOverflow);
            if (dropped == 1 || dropped % 100 == 0)
            {
                _logger.LogWarning(
                    "UDP queue overflow during {Operation}. Dropped oldest queued message to keep queue bounded at {Capacity}. Total overflow drops: {DroppedCount}.",
                    operation,
                    _maxQueuedMessages,
                    dropped);
            }
        }

        throw new InvalidOperationException("Cannot enqueue UDP message because queue is not accepting items.");
    }
}
