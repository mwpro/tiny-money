using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MW.TinyMoney.Api.Import.Notifications;

public record ParsedNotification(string PatternName, decimal Amount, string Currency, bool IsExpense, string Vendor);

public record NotificationPattern(string Name, Regex Regex, bool IsExpense);

public static class NotificationParser
{
    private const string Amount = "(?<amount>[0-9][0-9 ]*(?:[.,][0-9]{1,2})?)";
    private const string Currency = "(?<currency>[A-Z]{3}|zł)";
    private const string PekaoFooter = @"\.\s*Bank Pekao S\.A\.?$";

    private static readonly IReadOnlyList<NotificationPattern> Patterns =
    [
        Pattern("PekaoOutgoingTransfer", isExpense: true,
            $@"^Wykonano przelew na kwotę {Amount} {Currency} z konta .*?odbiorca: (?<vendor>.+){PekaoFooter}"),
        Pattern("PekaoIncomingTransfer", isExpense: false,
            $@"^Wpłyn\w* {Amount} {Currency} na konto .*? od (?<vendor>.+){PekaoFooter}"),
        Pattern("PekaoCardPayment", isExpense: true,
            $@"^Zapłacono kwotę {Amount} {Currency} kartą .*? w (?<vendor>.+){PekaoFooter}"),
        Pattern("VeloOutgoingTransfer", isExpense: true,
            $@"^Zrealizowaliśmy Twój przelew wychodzący w wysokości {Amount} {Currency} do (?<vendor>.+)$"),
        Pattern("VeloCardPayment", isExpense: true,
            $@"^Nowa transakcja kartą .*? w wysokości {Amount} {Currency} w (?<vendor>.+)$"),
    ];

    public static ParsedNotification TryParse(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        var normalized = Normalize(body);
        foreach (var pattern in Patterns)
        {
            var match = pattern.Regex.Match(normalized);
            if (!match.Success)
                continue;

            return new ParsedNotification(
                pattern.Name,
                ParseAmount(match.Groups["amount"].Value),
                NormalizeCurrency(match.Groups["currency"].Value),
                pattern.IsExpense,
                match.Groups["vendor"].Value.Trim());
        }

        return null;
    }

    public static decimal ParseAmount(string amount) =>
        decimal.Parse(amount.Replace(" ", "").Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    private static string NormalizeCurrency(string currency) => currency == "zł" ? "PLN" : currency;
    private static string Normalize(string body) => Regex.Replace(body, @"\s+", " ").Trim();

    private static NotificationPattern Pattern(string name, bool isExpense, string regex) =>
        new(name, new Regex(regex, RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100)), isExpense);
}
