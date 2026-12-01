using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MW.TinyMoney.Api.Import;
using MW.TinyMoney.Api.Import.Notifications;

namespace MW.TinyMoney.UnitTests.Helpers;

public class ImportServiceStub : IImportService
{
    public record NotificationImportCall(ParsedNotification Parsed, string Body, DateTime Date);

    public ICommandResult<int> SingleResult { get; set; }
    public List<NotificationImportCall> NotificationImports { get; } = new();

    public Task<ICommandResult<ImportResult>> ImportFile(Stream fileStream, string fileType, CancellationToken ct)
        => throw new NotImplementedException();

    public Task<ICommandResult<int>> ImportSingle(SingleTransactionRequest request, CancellationToken ct)
        => Task.FromResult(SingleResult);

    public Task<ICommandResult<int>> ImportNotificationTransaction(ParsedNotification parsed, string body, DateTime date,
        CancellationToken ct)
    {
        NotificationImports.Add(new NotificationImportCall(parsed, body, date));
        return Task.FromResult<ICommandResult<int>>(new CommandSuccess<int>(NotificationImports.Count));
    }
}
