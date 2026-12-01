using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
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

    [Fact]
    public async Task Returns400_WhenNotificationRejected()
    {
        var notificationImportService = new NotificationImportServiceStub
        {
            Result = new CommandFailure<NotificationOutcome>("Notification extraction queue is full")
        };
        var controller = new ImportController(new ImportServiceStub(), notificationImportService);

        var result = await controller.ImportNotification(
            new ImportController.ImportNotificationRequest("body", null, null), CancellationToken.None);

        result.Should().BeOfType<StatusCodeResult>()
            .Which.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    private class NotificationImportServiceStub : INotificationImportService
    {
        public NotificationImportRequest LastRequest { get; private set; }
        public ICommandResult<NotificationOutcome> Result { get; set; } =
            new CommandSuccess<NotificationOutcome>(NotificationOutcome.Imported);

        public Task<ICommandResult<NotificationOutcome>> Accept(NotificationImportRequest request, CancellationToken ct)
        {
            LastRequest = request;
            return Task.FromResult(Result);
        }
    }
}
