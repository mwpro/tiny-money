using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MW.TinyMoney.Api.Import.Notifications;

namespace MW.TinyMoney.Api.Import;

public record ImportResult(int NumberOfImportedTransactions, int NumberOfPossibleDuplicates, int NumberOfQueuedForAiSuggestion);

public record SingleTransactionRequest(DateTime Date, bool IsExpense, decimal Amount, string Description);

public interface IImportService
{
    Task<ICommandResult<ImportResult>> ImportFile(Stream fileStream, string fileType, CancellationToken ct);
    Task<ICommandResult<int>> ImportSingle(SingleTransactionRequest request, CancellationToken ct);
    Task<ICommandResult<int>> ImportNotificationTransaction(ParsedNotification parsed, string body, DateTime date, CancellationToken ct);
}
