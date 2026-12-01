using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MW.TinyMoney.Api.Import.Notifications;

public class NotificationExtractionWorker : BackgroundService
{
    private const int MaxAttempts = 2;

    private readonly INotificationExtractionQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NotificationExtractionWorker> _logger;

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(10);

    public NotificationExtractionWorker(INotificationExtractionQueue queue, IServiceScopeFactory scopeFactory,
        ILogger<NotificationExtractionWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var notification in _queue.ReadAllAsync(stoppingToken))
            await Process(notification, stoppingToken);
    }

    public async Task Process(PendingNotification notification, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                await ExtractAndImport(notification, ct);
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                await HandleFailure(notification, ex, attempt, ct);
            }
        }
    }

    private async Task ExtractAndImport(PendingNotification notification, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var extractor = scope.ServiceProvider.GetRequiredService<INotificationExtractor>();
        var importService = scope.ServiceProvider.GetRequiredService<IImportService>();

        var parsed = await extractor.Extract(notification, ct);
        if (parsed == null)
        {
            LogDropped(notification);
            return;
        }

        var transactionId = await importService.ImportNotificationTransaction(parsed, notification.Body,
            notification.ReceivedAt, ct);
        _logger.LogInformation("Imported notification as transaction {TransactionId} using AI", transactionId);
    }

    private async Task HandleFailure(PendingNotification notification, Exception ex, int attempt, CancellationToken ct)
    {
        if (attempt < MaxAttempts)
        {
            _logger.LogWarning(ex, "AI notification extraction failed, retrying");
            await Task.Delay(RetryDelay, ct);
            return;
        }

        _logger.LogError(ex,
            "Dropped notification, AI extraction failed {Attempts} times. App: {App}, title: {Title}, body: {Body}",
            MaxAttempts, notification.App, notification.Title, notification.Body);
    }

    private void LogDropped(PendingNotification notification) =>
        _logger.LogWarning("Dropped notification, AI found no transaction. App: {App}, title: {Title}, body: {Body}",
            notification.App, notification.Title, notification.Body);
}
