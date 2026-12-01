using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MW.TinyMoney.Api.Infrastructure;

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

    public Task Process(PendingNotification notification, CancellationToken ct) =>
        Retry.Run(() => ExtractAndImport(notification, ct), MaxAttempts, RetryDelay,
            onRetry: ex => _logger.LogWarning(ex, "AI notification extraction failed, retrying"),
            onGiveUp: ex => _logger.LogError(ex,
                "Dropped notification, AI extraction failed {Attempts} times. App: {App}, title: {Title}, body: {Body}",
                MaxAttempts, notification.App, notification.Title, notification.Body),
            ct);

    private async Task ExtractAndImport(PendingNotification notification, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var extractor = scope.ServiceProvider.GetRequiredService<INotificationExtractor>();
        var importService = scope.ServiceProvider.GetRequiredService<IImportService>();

        var parsed = await extractor.Extract(notification, ct);
        if (parsed == null)
        {
            _logger.LogWarning("Dropped notification, AI found no transaction. App: {App}, title: {Title}, body: {Body}",
                notification.App, notification.Title, notification.Body);
            return;
        }

        var result = await importService.ImportNotificationTransaction(parsed, notification.Body, notification.ReceivedAt, ct);
        if (result is not CommandSuccess<int> success)
            throw new InvalidOperationException($"Saving the notification transaction failed: {result}");
        _logger.LogInformation("Imported notification as transaction {TransactionId} using AI", success.Result);
    }
}
