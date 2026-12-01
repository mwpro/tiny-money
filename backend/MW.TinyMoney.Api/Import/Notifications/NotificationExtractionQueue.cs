using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;

namespace MW.TinyMoney.Api.Import.Notifications;

public record PendingNotification(string Body, string App, string Title, DateTime ReceivedAt);

public interface INotificationExtractionQueue
{
    bool TryEnqueue(PendingNotification notification);
    IAsyncEnumerable<PendingNotification> ReadAllAsync(CancellationToken ct);
}

public class NotificationExtractionQueue : INotificationExtractionQueue
{
    private const int Capacity = 500;

    private readonly Channel<PendingNotification> _channel = Channel.CreateBounded<PendingNotification>(
        new BoundedChannelOptions(Capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });

    public bool TryEnqueue(PendingNotification notification) => _channel.Writer.TryWrite(notification);

    public IAsyncEnumerable<PendingNotification> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}
