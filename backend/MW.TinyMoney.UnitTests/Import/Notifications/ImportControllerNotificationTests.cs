using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using MW.TinyMoney.Api.Import;
using MW.TinyMoney.Api.Import.Notifications;
using MW.TinyMoney.UnitTests.Helpers;
using Xunit;

namespace MW.TinyMoney.UnitTests.Import.Notifications;

public class ImportControllerNotificationTests
{
    [Fact]
    public async Task Returns202_WhenNotificationAccepted()
    {
        var notificationImportService = new NotificationImportServiceStub();
        var controller = new ImportController(new ImportServiceStub(), notificationImportService);

        var result = await controller.ImportNotification(
            new ImportController.ImportNotificationRequest("body", "Pekao", "title"), CancellationToken.None);

        result.Should().BeOfType<AcceptedResult>();
        notificationImportService.LastRequest.Should().Be(new NotificationImportRequest("body", "Pekao", "title"));
    }

    private class NotificationImportServiceStub : INotificationImportService
    {
        public NotificationImportRequest LastRequest { get; private set; }

        public Task Accept(NotificationImportRequest request, CancellationToken ct)
        {
            LastRequest = request;
            return Task.CompletedTask;
        }
    }
}
