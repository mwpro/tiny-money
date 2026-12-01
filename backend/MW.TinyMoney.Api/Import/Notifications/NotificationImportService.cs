using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MW.TinyMoney.Api.AiSuggestions;

namespace MW.TinyMoney.Api.Import.Notifications;

public record NotificationImportRequest(string Body, string App, string Title);

public interface INotificationImportService
{
    Task Accept(NotificationImportRequest request, CancellationToken ct);
}

public class NotificationImportService : INotificationImportService
{
    private static readonly TimeZoneInfo PolandTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    private readonly IImportService _importService;
    private readonly INotificationExtractionQueue _queue;
    private readonly OpenRouterOptions _openRouterOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<NotificationImportService> _logger;

    public NotificationImportService(IImportService importService, INotificationExtractionQueue queue,
        IOptions<OpenRouterOptions> openRouterOptions, TimeProvider timeProvider, ILogger<NotificationImportService> logger)
    {
        _importService = importService;
        _queue = queue;
        _openRouterOptions = openRouterOptions.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task Accept(NotificationImportRequest request, CancellationToken ct)
    {
        var receivedAt = TimeZoneInfo.ConvertTimeFromUtc(_timeProvider.GetUtcNow().UtcDateTime, PolandTimeZone);

        var parsed = NotificationParser.TryParse(request.Body);
        if (parsed != null)
        {
            var transactionId = await _importService.ImportNotificationTransaction(parsed, request.Body, receivedAt, ct);
            _logger.LogInformation("Imported notification as transaction {TransactionId} using pattern {Pattern}",
                transactionId, parsed.PatternName);
            return;
        }

        if (!_openRouterOptions.IsEnabled)
            throw new InvalidOperationException(
                $"Notification not recognized by any pattern and AI is disabled. App: {request.App}, title: {request.Title}, body: {request.Body}");

        if (!_queue.TryEnqueue(new PendingNotification(request.Body, request.App, request.Title, receivedAt)))
            throw new InvalidOperationException("Notification extraction queue is full");
    }
}
