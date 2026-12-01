using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MW.TinyMoney.Api.AiSuggestions;

namespace MW.TinyMoney.Api.Import.Notifications;

public record NotificationImportRequest(string Body, string App, string Title);

public enum NotificationOutcome
{
    Imported,
    QueuedForAi
}

public interface INotificationImportService
{
    Task<ICommandResult<NotificationOutcome>> Accept(NotificationImportRequest request, CancellationToken ct);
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

    public async Task<ICommandResult<NotificationOutcome>> Accept(NotificationImportRequest request, CancellationToken ct)
    {
        var receivedAt = TimeZoneInfo.ConvertTimeFromUtc(_timeProvider.GetUtcNow().UtcDateTime, PolandTimeZone);

        var parsed = NotificationParser.TryParse(request.Body);
        if (parsed != null)
        {
            var result = await _importService.ImportNotificationTransaction(parsed, request.Body, receivedAt, ct);
            if (result is not CommandSuccess<int> success)
                return Reject("Saving the notification transaction failed", request);

            _logger.LogInformation("Imported notification as transaction {TransactionId} using {Source}",
                success.Result, parsed.Source);
            return new CommandSuccess<NotificationOutcome>(NotificationOutcome.Imported);
        }

        if (!_openRouterOptions.IsEnabled)
            return Reject("Notification not recognized by any pattern and AI is disabled", request);

        if (!_queue.TryEnqueue(new PendingNotification(request.Body, request.App, request.Title, receivedAt)))
            return Reject("Notification extraction queue is full", request);

        return new CommandSuccess<NotificationOutcome>(NotificationOutcome.QueuedForAi);
    }

    private CommandFailure<NotificationOutcome> Reject(string reason, NotificationImportRequest request)
    {
        _logger.LogError("Dropped notification: {Reason}. App: {App}, title: {Title}, body: {Body}",
            reason, request.App, request.Title, request.Body);
        return new CommandFailure<NotificationOutcome>(reason);
    }
}
