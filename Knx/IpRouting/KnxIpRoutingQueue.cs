using System.Collections.Concurrent;
using SRF.Network.Knx.Connection;
using Microsoft.Extensions.Logging;

namespace SRF.Network.Knx.IpRouting;

/// <summary>
/// Singleton send queue for KNX/IP routing frames. Holds the encoded frames and delegates
/// rate-limiting to an internal <see cref="KnxBusRateLimiter"/>. The actual UDP send and
/// rate-limiting delay are performed by the <c>KnxIpRoutingSender</c> background service
/// which injects this class directly to access its <c>internal</c> members.
/// <para>
/// Consumers should inject <see cref="IKnxIpRoutingQueue"/> to enqueue messages.
/// </para>
/// </summary>
public sealed class KnxIpRoutingQueue : IKnxIpRoutingQueue, IDisposable
{
    private readonly BlockingCollection<KnxIpRoutingQueueItem> _queue;
    private readonly KnxBusRateLimiter _rateLimiter;
    private readonly int _maxQueuedTelegrams;
    private readonly ILogger<KnxIpRoutingQueue> _logger;
    private long _droppedOnOverflow;

    /// <summary>
    /// Initializes a new instance of <see cref="KnxIpRoutingQueue"/>.
    /// </summary>
    public KnxIpRoutingQueue(KnxIpRoutingOptions options, TimeProvider timeProvider, ILogger<KnxIpRoutingQueue> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _rateLimiter = new KnxBusRateLimiter(options, timeProvider);
        _logger = logger;
        _maxQueuedTelegrams = Math.Max(1, options.MaxQueuedTelegrams);
        _queue = new BlockingCollection<KnxIpRoutingQueueItem>(_maxQueuedTelegrams);
    }

    /// <inheritdoc/>
    public void Enqueue(byte[] data, int bits)
    {
        ArgumentNullException.ThrowIfNull(data);

        var queueItem = new KnxIpRoutingQueueItem(data, bits);
        while (!_queue.IsAddingCompleted)
        {
            if (_queue.TryAdd(queueItem))
                return;

            if (!_queue.TryTake(out _))
                break;

            var dropped = Interlocked.Increment(ref _droppedOnOverflow);
            if (dropped == 1 || dropped % 100 == 0)
            {
                _logger.LogWarning(
                    "KNX routing queue overflow. Dropped oldest queued telegram to keep queue bounded at {Capacity}. Total overflow drops: {DroppedCount}.",
                    _maxQueuedTelegrams,
                    dropped);
            }
        }

        throw new InvalidOperationException("Cannot enqueue KNX routing telegram because queue is not accepting items.");
    }

    /// <inheritdoc/>
    public void NotifyReceived(int bits) => _rateLimiter.NotifyReceived(bits);

    /// <summary>
    /// Blocks the caller until a queued item is available, then returns it.
    /// Used internally by <c>KnxIpRoutingSender</c>.
    /// </summary>
    internal KnxIpRoutingQueueItem Take(CancellationToken cancellationToken) =>
        _queue.Take(cancellationToken);

    /// <summary>
    /// Waits until the rate limiter permits sending a telegram of <paramref name="bits"/> bits.
    /// Used internally by <c>KnxIpRoutingSender</c> before each UDP send.
    /// </summary>
    internal Task WaitForSendSlotAsync(int bits, CancellationToken cancellationToken) =>
        _rateLimiter.WaitForSendSlotAsync(bits, cancellationToken);

    /// <summary>
    /// Signals that no more items will be added to the queue.
    /// Used internally by <c>KnxIpRoutingSender</c> during shutdown.
    /// </summary>
    internal void CompleteAdding() => _queue.CompleteAdding();

    /// <summary>Gets a value indicating whether the queue has been completed and is empty.</summary>
    internal bool IsCompleted => _queue.IsCompleted;

    /// <inheritdoc/>
    public void Dispose() => _queue.Dispose();
}
