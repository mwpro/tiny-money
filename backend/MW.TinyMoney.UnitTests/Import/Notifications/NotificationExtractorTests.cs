using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using MW.TinyMoney.Api.Import.Notifications;
using MW.TinyMoney.UnitTests.AiSuggestions;
using Xunit;

namespace MW.TinyMoney.UnitTests.Import.Notifications;

public class NotificationExtractorTests
{
    private static readonly PendingNotification Notification =
        new("Płatność BLIK 42,50 PLN w Allegro", "mBank", "Płatność", new DateTime(2026, 12, 1, 9, 15, 0));

    private readonly LLMClientStub _llmClient = new();
    private readonly NotificationExtractor _extractor;

    public NotificationExtractorTests()
    {
        _extractor = new NotificationExtractor(_llmClient, NullLogger<NotificationExtractor>.Instance);
    }

    [Fact]
    public async Task ReturnsTransaction_WithTrimmedVendorAndUpperCaseCurrency()
    {
        _llmClient.ChatAnswer = new NotificationExtractionAnswer(true, 42.50m, " eur ", true, " Allegro ");

        var parsed = await _extractor.Extract(Notification, CancellationToken.None);

        parsed.Should().Be(new ParsedNotification("AI", 42.50m, "EUR", true, "Allegro"));
    }

    [Fact]
    public async Task DefaultsCurrencyToPln_WhenAiReturnsNone()
    {
        _llmClient.ChatAnswer = new NotificationExtractionAnswer(true, 42.50m, null, false, "Jan Kowalski");

        var parsed = await _extractor.Extract(Notification, CancellationToken.None);

        parsed.Currency.Should().Be("PLN");
    }

    [Fact]
    public async Task ReturnsNull_WhenAiSaysItIsNotATransaction()
    {
        _llmClient.ChatAnswer = new NotificationExtractionAnswer(false, null, null, null, null);

        var parsed = await _extractor.Extract(Notification, CancellationToken.None);

        parsed.Should().BeNull();
    }

    public static TheoryData<NotificationExtractionAnswer> IncompleteAnswers => new()
    {
        new NotificationExtractionAnswer(true, null, "PLN", true, "Allegro"),
        new NotificationExtractionAnswer(true, 0m, "PLN", true, "Allegro"),
        new NotificationExtractionAnswer(true, -5m, "PLN", true, "Allegro"),
        new NotificationExtractionAnswer(true, 42.50m, "PLN", null, "Allegro"),
    };

    [Theory]
    [MemberData(nameof(IncompleteAnswers))]
    public async Task Throws_WhenAiReturnsIncompleteTransaction(NotificationExtractionAnswer answer)
    {
        _llmClient.ChatAnswer = answer;

        var act = () => _extractor.Extract(Notification, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidAiAnswerException>();
    }

    [Fact]
    public async Task Throws_WhenAiReturnsNoAnswer()
    {
        _llmClient.ChatAnswer = null;

        var act = () => _extractor.Extract(Notification, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidAiAnswerException>();
    }

    [Fact]
    public async Task SendsAppTitleAndBodyToAi()
    {
        _llmClient.ChatAnswer = new NotificationExtractionAnswer(false, null, null, null, null);

        await _extractor.Extract(Notification, CancellationToken.None);

        _llmClient.LastChatRequest.UserMessage.Should()
            .Contain("App: mBank").And.Contain("Title: Płatność").And.Contain("Body: Płatność BLIK 42,50 PLN w Allegro");
    }
}
