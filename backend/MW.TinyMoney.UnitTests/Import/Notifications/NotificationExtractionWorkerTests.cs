using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MW.TinyMoney.Api.AiSuggestions;
using MW.TinyMoney.Api.Import;
using MW.TinyMoney.Api.Import.Notifications;
using MW.TinyMoney.UnitTests.AiSuggestions;
using MW.TinyMoney.UnitTests.Helpers;
using Xunit;

namespace MW.TinyMoney.UnitTests.Import.Notifications;

public class NotificationExtractionWorkerTests
{
    private static readonly DateTime ReceivedAt = new(2026, 12, 1, 9, 15, 0);
    private static readonly PendingNotification Notification =
        new("Płatność BLIK 42,50 PLN w Allegro", "mBank", "Płatność", ReceivedAt);

    private readonly LLMClientStub _llmClient = new();
    private readonly ImportServiceStub _importService = new();
    private readonly NotificationExtractionWorker _worker;

    public NotificationExtractionWorkerTests()
    {
        var services = new ServiceCollection()
            .AddSingleton<ILLMClient>(_llmClient)
            .AddSingleton<IImportService>(_importService)
            .AddSingleton<INotificationExtractor>(sp => new NotificationExtractor(
                sp.GetRequiredService<ILLMClient>(), NullLogger<NotificationExtractor>.Instance))
            .BuildServiceProvider();
        _worker = new NotificationExtractionWorker(null, services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<NotificationExtractionWorker>.Instance) { RetryDelay = TimeSpan.Zero };
    }

    [Fact]
    public async Task ImportsTransactionExtractedByAi_WithReceivedDateAndBody()
    {
        _llmClient.ChatAnswer = new NotificationExtractionAnswer(true, 42.50m, "pln", true, "Allegro");

        await _worker.Process(Notification, CancellationToken.None);

        var call = _importService.NotificationImports.Should().ContainSingle().Subject;
        call.Parsed.Should().Be(new ParsedNotification("AI", 42.50m, "PLN", true, "Allegro"));
        call.Body.Should().Be(Notification.Body);
        call.Date.Should().Be(ReceivedAt);
    }

    [Fact]
    public async Task SendsAppTitleAndBodyToAi()
    {
        _llmClient.ChatAnswer = new NotificationExtractionAnswer(false, null, null, null, null);

        await _worker.Process(Notification, CancellationToken.None);

        _llmClient.LastChatRequest.UserMessage.Should()
            .Contain("App: mBank").And.Contain("Title: Płatność").And.Contain("Body: Płatność BLIK 42,50 PLN w Allegro");
    }

    [Fact]
    public async Task Drops_WhenAiSaysItIsNotATransaction()
    {
        _llmClient.ChatAnswer = new NotificationExtractionAnswer(false, null, null, null, null);

        await _worker.Process(Notification, CancellationToken.None);

        _importService.NotificationImports.Should().BeEmpty();
    }

    [Fact]
    public async Task Drops_WhenAiReturnsTransactionWithoutAmount()
    {
        _llmClient.ChatAnswer = new NotificationExtractionAnswer(true, null, "PLN", true, "Allegro");

        await _worker.Process(Notification, CancellationToken.None);

        _importService.NotificationImports.Should().BeEmpty();
    }

    [Fact]
    public async Task DefaultsCurrencyToPln_WhenAiReturnsNone()
    {
        _llmClient.ChatAnswer = new NotificationExtractionAnswer(true, 42.50m, null, false, "Jan Kowalski");

        await _worker.Process(Notification, CancellationToken.None);

        _importService.NotificationImports.Should().ContainSingle()
            .Which.Parsed.Should().Be(new ParsedNotification("AI", 42.50m, "PLN", false, "Jan Kowalski"));
    }

    [Fact]
    public async Task Drops_WhenAiFails()
    {
        _llmClient.CompleteException = new HttpRequestException("OpenRouter unavailable");

        await _worker.Invoking(w => w.Process(Notification, CancellationToken.None)).Should().NotThrowAsync();

        _importService.NotificationImports.Should().BeEmpty();
    }
}
