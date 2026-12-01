using System;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MW.TinyMoney.Api.Import.Notifications;

namespace MW.TinyMoney.Api.Import;

[ApiController, Route("/api/transactions/import"), Authorize(AuthenticationSchemes = $"{JwtBearerDefaults.AuthenticationScheme},ApiKey")]
public class ImportController : Controller
{
    private readonly IImportService _importService;
    private readonly INotificationImportService _notificationImportService;

    public ImportController(IImportService importService, INotificationImportService notificationImportService)
    {
        _importService = importService;
        _notificationImportService = notificationImportService;
    }

    public record ImportBankStatementResponse(int NumberOfImportedTransactions, int NumberOfPossibleDuplicates,
        int NumberOfQueuedForAiSuggestion);
    public record ImportSingleRequest(DateTime Date, bool IsExpense, decimal Amount, string Description);
    public record ImportSingleResponse(int Id);
    public record ImportNotificationRequest([Required] string Body, string App, string Title);

    [HttpPost("notification")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ImportNotification([FromBody] ImportNotificationRequest request, CancellationToken ct)
    {
        var result = await _notificationImportService.Accept(
            new NotificationImportRequest(request.Body, request.App, request.Title), ct);

        return result switch
        {
            CommandSuccess<NotificationOutcome> => Accepted(),
            _ => StatusCode(StatusCodes.Status400BadRequest)
        };
    }

    [HttpPost("single")]
    [ProducesResponseType(typeof(ImportSingleResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> ImportSingle([FromBody] ImportSingleRequest request, CancellationToken ct)
    {
        var result = await _importService.ImportSingle(
            new SingleTransactionRequest(request.Date, request.IsExpense, request.Amount, request.Description), ct);

        return result switch
        {
            CommandSuccess<int> success => StatusCode(StatusCodes.Status201Created, new ImportSingleResponse(success.Result)),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    [HttpPost("file")]
    [RequestSizeLimit(1 * 1024 * 1024)]
    [ProducesResponseType(typeof(ImportBankStatementResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> ImportFile(IFormFile file, [FromForm] string fileType, CancellationToken ct)
    {
        var result = await _importService.ImportFile(file.OpenReadStream(), fileType, ct);

        return result switch
        {
            CommandSuccess<ImportResult> success => StatusCode(StatusCodes.Status201Created,
                new ImportBankStatementResponse(success.Result.NumberOfImportedTransactions,
                    success.Result.NumberOfPossibleDuplicates, success.Result.NumberOfQueuedForAiSuggestion)),
            InvalidInputResult<ImportResult> invalid => BadRequest(invalid.Reason),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
