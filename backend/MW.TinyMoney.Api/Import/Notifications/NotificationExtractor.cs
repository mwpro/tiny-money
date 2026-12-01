using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MW.TinyMoney.Api.AiSuggestions;

namespace MW.TinyMoney.Api.Import.Notifications;

public record NotificationExtractionAnswer(bool IsTransaction, decimal? Amount, string Currency, bool? IsExpense, string Vendor);

public interface INotificationExtractor
{
    /// <summary>
    /// Returns the transaction found in the notification, or null when it isn't a transaction.
    /// Throws <see cref="InvalidAiAnswerException"/> when the AI says it's a transaction but leaves out required fields.
    /// </summary>
    Task<ParsedNotification> Extract(PendingNotification notification, CancellationToken ct);
}

public class InvalidAiAnswerException(string message) : Exception(message);

public class NotificationExtractor : INotificationExtractor
{
    private const string Source = "AI";

    private const string Prompt =
        """
        You read push notifications from banking apps for a Polish personal budgeting app. Decide whether the
        notification reports a completed money movement on the user's account: a card payment, a BLIK payment,
        an outgoing or incoming transfer, a cash withdrawal or deposit, a refund, a fee. Marketing, offers, product
        promotions, security notices, PIN or password changes, logins, statements being ready, and requests to
        confirm a payment are not transactions.
        For a transaction return: amount as a positive number in the currency shown, currency as an ISO 4217 code
        (zł means PLN), isExpense true when money left the account and false when it came in, and vendor as the
        merchant, payee or payer name exactly as written in the notification (without card or account numbers).
        For anything else return isTransaction false and null for the other fields.
        """;

    private static readonly object Schema = new
    {
        type = "object",
        properties = new
        {
            isTransaction = new { type = "boolean" },
            amount = new { type = new[] { "number", "null" } },
            currency = new { type = new[] { "string", "null" } },
            isExpense = new { type = new[] { "boolean", "null" } },
            vendor = new { type = new[] { "string", "null" } }
        },
        required = new[] { "isTransaction", "amount", "currency", "isExpense", "vendor" },
        additionalProperties = false
    };

    private readonly ILLMClient _llmClient;
    private readonly ILogger<NotificationExtractor> _logger;

    public NotificationExtractor(ILLMClient llmClient, ILogger<NotificationExtractor> logger)
    {
        _llmClient = llmClient;
        _logger = logger;
    }

    public async Task<ParsedNotification> Extract(PendingNotification notification, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = await _llmClient.Complete<NotificationExtractionAnswer>(
            new ChatRequest(Prompt, UserMessage(notification), Schema), ct);
        stopwatch.Stop();

        _logger.LogInformation(
            "AI notification extraction by {Model}: {InputTokens} input tokens, {OutputTokens} output tokens, cost {Cost}, {ElapsedMs} ms",
            result.Model, result.Usage?.PromptTokens, result.Usage?.CompletionTokens, result.Usage?.Cost,
            stopwatch.ElapsedMilliseconds);

        var answer = result.Answer;
        if (answer is { IsTransaction: false })
            return null;
        if (answer is not { Amount: > 0, IsExpense: not null })
            throw new InvalidAiAnswerException($"AI returned an incomplete transaction: {answer}");

        return new ParsedNotification(Source, answer.Amount.Value,
            string.IsNullOrWhiteSpace(answer.Currency) ? "PLN" : answer.Currency.Trim().ToUpperInvariant(),
            answer.IsExpense.Value, answer.Vendor?.Trim());
    }

    private static string UserMessage(PendingNotification notification)
    {
        var message = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(notification.App))
            message.AppendLine($"App: {notification.App}");
        if (!string.IsNullOrWhiteSpace(notification.Title))
            message.AppendLine($"Title: {notification.Title}");
        message.AppendLine($"Body: {notification.Body}");
        return message.ToString();
    }
}
