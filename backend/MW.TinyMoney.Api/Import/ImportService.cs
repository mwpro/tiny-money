using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MW.TinyMoney.Api.AiSuggestions;
using MW.TinyMoney.Api.Categories;
using MW.TinyMoney.Api.Import.Notifications;
using MW.TinyMoney.Api.Import.Parsers;
using MW.TinyMoney.Api.Vendors;
using MW.TinyMoney.Api.Infrastructure;
using MW.TinyMoney.Api.Tags.ApiModels;
using MW.TinyMoney.Api.Vendors.Matching;

namespace MW.TinyMoney.Api.Import;

public class ImportService : IImportService
{
    private const int DuplicateDetectionWindowDays = 3;

    private const string DuplicateCandidatesQuery = """
        SELECT t.amount, t.is_expense AS isExpense, t.transaction_date AS transactionDate
        FROM transaction t
        WHERE t.transaction_date BETWEEN @minDate AND @maxDate
        """;

    private readonly IEnumerable<IFileImportParser> _parsers;
    private readonly Transaction.ITransactionStore _transactionStore;
    private readonly MySqlConnectionFactory _connectionFactory;
    private readonly IVendorMatchingService _vendorMatchingService;
    private readonly ICategoriesStore _categoriesStore;
    private readonly IAiSuggestionQueue _aiSuggestionQueue;

    public ImportService(
        IEnumerable<IFileImportParser> parsers,
        Transaction.ITransactionStore transactionStore,
        MySqlConnectionFactory connectionFactory,
        IVendorMatchingService vendorMatchingService,
        ICategoriesStore categoriesStore,
        IAiSuggestionQueue aiSuggestionQueue)
    {
        _parsers = parsers;
        _transactionStore = transactionStore;
        _connectionFactory = connectionFactory;
        _vendorMatchingService = vendorMatchingService;
        _categoriesStore = categoriesStore;
        _aiSuggestionQueue = aiSuggestionQueue;
    }

    public async Task<ICommandResult<int>> ImportSingle(SingleTransactionRequest request, CancellationToken ct)
    {
        var id = await SaveSingle(request.Amount, request.IsExpense, request.Date, request.Description,
            vendorName: request.Description, TransactionPlaceholders.CreatedByImport, ct);
        return new CommandSuccess<int>(id);
    }

    public async Task<ICommandResult<int>> ImportNotificationTransaction(ParsedNotification parsed, string body,
        DateTime date, CancellationToken ct)
    {
        var id = await SaveSingle(parsed.Amount, parsed.IsExpense, date, body, VendorTextFor(parsed, body),
            TransactionPlaceholders.CreatedByNotification, ct);
        return new CommandSuccess<int>(id);
    }

    // Vendor matching runs on the captured vendor text, or on the whole notification when none was captured
    public static string VendorTextFor(ParsedNotification parsed, string body) =>
        string.IsNullOrWhiteSpace(parsed.Vendor) ? body : parsed.Vendor;

    private async Task<int> SaveSingle(decimal amount, bool isExpense, DateTime date, string description,
        string vendorName, string createdBy, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var now = DateTime.UtcNow;
        int? vendorId = null;
        int? subcategoryId = null;

        if (!string.IsNullOrWhiteSpace(vendorName))
        {
            var matcherTask = _vendorMatchingService.CreateMatcher();
            var categoriesTask = _categoriesStore.GetCategories();
            await Task.WhenAll(matcherTask, categoriesTask);
            var matchedVendor = matcherTask.Result.Match(vendorName, 1).FirstOrDefault();
            vendorId = matchedVendor?.Id;
            subcategoryId = DefaultSubcategoryFor(categoriesTask.Result, matchedVendor, isExpense, date);
        }

        var transaction = new Transaction.ApiModels.Transaction
        {
            Amount = amount,
            IsExpense = isExpense,
            TransactionDate = date,
            Description = description,
            VendorId = vendorId,
            SubcategoryId = subcategoryId,
            IsVerified = false,
            IsPossibleDuplicate = false,
            CreatedDate = now,
            CreatedBy = createdBy,
            ModifiedDate = now,
            Tags = new List<TagDto>()
        };

        await DetectDuplicates([transaction]);
        _transactionStore.SaveTransaction(transaction);
        _aiSuggestionQueue.EnqueueUnrecognized([transaction]);

        return transaction.Id;
    }

    public async Task<ICommandResult<ImportResult>> ImportFile(Stream fileStream, string fileType, CancellationToken ct)
    {
        var parser = _parsers.FirstOrDefault(p => p.CanHandle(fileType));
        if (parser == null)
            return new InvalidInputResult<ImportResult>($"Unknown file type: {fileType}");

        var parsed = parser.ParseStream(fileStream);
        return await CreateAndSaveTransactions(parsed, ct);
    }

    private async Task<ICommandResult<ImportResult>> CreateAndSaveTransactions(
        IReadOnlyCollection<RawTransaction> parsed, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        
        if (parsed.Count == 0)
            return new CommandSuccess<ImportResult>(new ImportResult(0, 0, 0));

        var now = DateTime.UtcNow;
        var matcherTask = _vendorMatchingService.CreateMatcher();
        var categoriesTask = _categoriesStore.GetCategories();
        await Task.WhenAll(matcherTask, categoriesTask);
        var matcher = matcherTask.Result;
        var categories = categoriesTask.Result;
        var transactions = parsed.Select(raw =>
        {
            var matchedVendor = matcher.Match(raw.RawDescription, 1).FirstOrDefault();
            return new Transaction.ApiModels.Transaction
            {
                Amount = raw.Amount,
                IsExpense = raw.IsExpense,
                TransactionDate = raw.TransactionDate,
                Description = raw.RawDescription,
                VendorId = matchedVendor?.Id,
                SubcategoryId = DefaultSubcategoryFor(categories, matchedVendor, raw.IsExpense, raw.TransactionDate),
                IsVerified = false,
                IsPossibleDuplicate = false,
                CreatedDate = now,
                CreatedBy = TransactionPlaceholders.CreatedByImport,
                ModifiedDate = now,
                Tags = new List<TagDto>()
            };
        }).ToList();

        await DetectDuplicates(transactions);
        await _transactionStore.SaveTransactionsBatch(transactions);
        var numberOfQueuedForAiSuggestion = _aiSuggestionQueue.EnqueueUnrecognized(transactions);

        return new CommandSuccess<ImportResult>(new ImportResult(
            NumberOfImportedTransactions: transactions.Count,
            NumberOfPossibleDuplicates: transactions.Count(t => t.IsPossibleDuplicate),
            NumberOfQueuedForAiSuggestion: numberOfQueuedForAiSuggestion));
    }

    private async Task DetectDuplicates(IReadOnlyList<Transaction.ApiModels.Transaction> transactions)
    {
        var minDate = transactions.Min(t => t.TransactionDate).AddDays(-DuplicateDetectionWindowDays);
        var maxDate = transactions.Max(t => t.TransactionDate).AddDays(DuplicateDetectionWindowDays);

        await using var connection = _connectionFactory.CreateConnection();
        await connection.OpenAsync();

        var candidates = (await connection.QueryAsync<(decimal amount, bool isExpense, DateTime transactionDate)>(
            DuplicateCandidatesQuery, new { minDate, maxDate })).ToList();

        foreach (var transaction in transactions)
        {
            transaction.IsPossibleDuplicate = candidates.Any(c =>
                c.amount == transaction.Amount &&
                c.isExpense == transaction.IsExpense &&
                Math.Abs((c.transactionDate - transaction.TransactionDate).TotalDays) <= DuplicateDetectionWindowDays);
        }
    }
    
    // Vendor's default subcategory is used only when its category type (income/expense) matches the transaction direction
    // and the subcategory exists and is not hidden as of the transaction date
    public static int? DefaultSubcategoryFor(IReadOnlyCollection<Category> categories, Vendor matchedVendor, bool isExpense, DateTime transactionDate)
    {
        var subcategoryId = matchedVendor?.DefaultSubcategoryId;
        if (subcategoryId is null)
            return null;
        var category = categories.FirstOrDefault(c => c.Subcategories?.Any(s => s.Id == subcategoryId) == true);
        var subcategory = category?.Subcategories.First(s => s.Id == subcategoryId);
        if (subcategory is null || category.IsIncome == isExpense || subcategory.IsHiddenOn(transactionDate))
            return null;
        return subcategoryId;
    }
}
