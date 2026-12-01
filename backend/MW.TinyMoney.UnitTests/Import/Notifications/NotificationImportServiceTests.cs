using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MW.TinyMoney.Api.AiSuggestions;
using MW.TinyMoney.Api.Import;
using MW.TinyMoney.Api.Import.Notifications;
using MW.TinyMoney.UnitTests.AiSuggestions;
using MW.TinyMoney.UnitTests.Helpers;
using Xunit;

namespace MW.TinyMoney.UnitTests.Import.Notifications;

public class NotificationImportServiceTests
{
    private const string CardPayment = "Nowa transakcja kartą 1234 **** **** 4321 w wysokości 8.39 PLN w NETTO 1122 SCO";
    private const string Unknown = "Twoja karta została obciążona kwotą 15 PLN w Biedronka";

    private readonly ImportServiceStub _importService = new();
    private readonly QueueStub _queue = new();
    private readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.Zero));

    private NotificationImportService CreateService(IOptions<OpenRouterOptions> options = null) =>
        new(_importService, _queue, options ?? OpenRouterTestOptions.Enabled(), _time,
            NullLogger<NotificationImportService>.Instance);

    [Fact]
    public async Task ImportsRecognizedNotification_WithVendorTextAndFullBody()
    {
        var result = await CreateService().Accept(new NotificationImportRequest(CardPayment, "VeloBank", null), CancellationToken.None);

        result.Should().BeOfType<CommandSuccess<NotificationOutcome>>()
            .Which.Result.Should().Be(NotificationOutcome.Imported);
        var call = _importService.NotificationImports.Should().ContainSingle().Subject;
        call.Body.Should().Be(CardPayment);
        call.Parsed.Vendor.Should().Be("NETTO 1122 SCO");
        call.Parsed.Amount.Should().Be(8.39m);
        _queue.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task UsesPolishLocalTimeAsTransactionDate()
    {
        await CreateService().Accept(new NotificationImportRequest(CardPayment, null, null), CancellationToken.None);

        // 23:30 UTC on 30 Nov is 00:30 on 1 Dec in Warsaw (CET, UTC+1)
        _importService.NotificationImports[0].Date.Should().Be(new DateTime(2026, 12, 1, 0, 30, 0));
    }

    [Fact]
    public async Task QueuesUnrecognizedNotificationForAi()
    {
        var result = await CreateService().Accept(new NotificationImportRequest(Unknown, "Revolut", "Biedronka"), CancellationToken.None);

        result.Should().BeOfType<CommandSuccess<NotificationOutcome>>()
            .Which.Result.Should().Be(NotificationOutcome.QueuedForAi);
        _importService.NotificationImports.Should().BeEmpty();
        _queue.Items.Should().ContainSingle()
            .Which.Should().Be(new PendingNotification(Unknown, "Revolut", "Biedronka", new DateTime(2026, 12, 1, 0, 30, 0)));
    }

    [Fact]
    public async Task Fails_WhenUnrecognizedAndAiDisabled()
    {
        var result = await CreateService(OpenRouterTestOptions.Disabled())
            .Accept(new NotificationImportRequest(Unknown, null, null), CancellationToken.None);

        result.Should().BeOfType<CommandFailure<NotificationOutcome>>();
        _queue.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Fails_WhenQueueIsFull()
    {
        _queue.IsFull = true;

        var result = await CreateService().Accept(new NotificationImportRequest(Unknown, null, null), CancellationToken.None);

        result.Should().BeOfType<CommandFailure<NotificationOutcome>>();
    }

    private class QueueStub : INotificationExtractionQueue
    {
        public bool IsFull { get; set; }
        public List<PendingNotification> Items { get; } = new();

        public bool TryEnqueue(PendingNotification notification)
        {
            if (IsFull)
                return false;
            Items.Add(notification);
            return true;
        }

        public IAsyncEnumerable<PendingNotification> ReadAllAsync(CancellationToken ct) => throw new NotImplementedException();
    }

    private class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
