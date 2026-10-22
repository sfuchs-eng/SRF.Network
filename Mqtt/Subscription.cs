using Microsoft.Extensions.Logging;
using MQTTnet;

namespace SRF.Network.Mqtt;

public class Subscription : IDisposable
{
    private volatile bool _isActive = true;
    private readonly Action<Subscription>? _onDispose;
    private int _disposed;

    public string TopicPattern { get; }
    public bool IsActive => _isActive;
    public event EventHandler<MessageReceivedEventArgs>? MessageReceivedHandler;
    public event EventHandler<SubscribedEventArgs>? Subscribed;

    public Subscription(
        string topicPattern,
        EventHandler<MessageReceivedEventArgs> messageReceivedHandler,
        EventHandler<SubscribedEventArgs>? handleSubscribed = null,
        Action<Subscription>? onDispose = null)
    {
        TopicPattern = topicPattern;
        MessageReceivedHandler += messageReceivedHandler;
        if (handleSubscribed != null)
            Subscribed += handleSubscribed;

        _onDispose = onDispose;
    }

    public async Task NotifySubscribed(IMqttClient client, MqttClientSubscribeResultItem subscriptionResultItem, ILogger logger, CancellationToken cancel)
    {
        try
        {
            if (Subscribed != null)
                await Task.Run(() => Subscribed.Invoke(client, new SubscribedEventArgs(this, subscriptionResultItem)), cancel);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Subscribed event processing for topic '{mqttTopicFilter}' failed.", TopicPattern);
        }
    }

    internal void NotifyMessageReceived(MqttBrokerConnection client, MessageReceivedEventArgs args)
    {
        if (!_isActive)
            return;

        MessageReceivedHandler?.Invoke(client, args);
    }

    internal void Deactivate()
    {
        _isActive = false;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        Deactivate();

        try
        {
            _onDispose?.Invoke(this);
        }
        finally
        {
            MessageReceivedHandler = null;
            Subscribed = null;
        }
    }
}
