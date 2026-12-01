using FluentAssertions;
using MW.TinyMoney.Api.Import.Notifications;
using Xunit;

namespace MW.TinyMoney.UnitTests.Import.Notifications;

public class NotificationParserTests
{
    [Theory]
    [InlineData(
        "Wykonano przelew na kwotę 1466,78 PLN z konta *1234 na konto* 0001, odbiorca: WM SŁONECZNY DOM 1. Bank Pekao S.A.",
        "PekaoOutgoingTransfer", 1466.78, "PLN", true, "WM SŁONECZNY DOM 1")]
    [InlineData(
        "Wykonano przelew na kwotę 598,98 PLN z konta *1234 na konto* 7356, odbiorca: E.ON POLSKA S.A.. Bank Pekao S.A.",
        "PekaoOutgoingTransfer", 598.98, "PLN", true, "E.ON POLSKA S.A.")]
    [InlineData(
        "Wpłynęło 10000,00 PLN na konto *1234 od KOWALSKA ANNA. Bank Pekao S.A.",
        "PekaoIncomingTransfer", 10000.00, "PLN", false, "KOWALSKA ANNA")]
    [InlineData(
        "Zapłacono kwotę 130,29 PLN kartą *4321 dnia 30-11-2026 godz. 18:15:06 w Amazon.pl Amazon.pl LUXEMBOURG LUX. Bank Pekao S.A.",
        "PekaoCardPayment", 130.29, "PLN", true, "Amazon.pl Amazon.pl LUXEMBOURG LUX")]
    [InlineData(
        "Zrealizowaliśmy Twój przelew wychodzący w wysokości 229.99 PLN do PayPro S.A.\nwww.centrumrowerowe.pl.",
        "VeloOutgoingTransfer", 229.99, "PLN", true, "PayPro S.A. www.centrumrowerowe.pl.")]
    [InlineData(
        "Nowa transakcja kartą 1234 **** **** 4321 w wysokości 8.39 PLN w NETTO 1122 SCO",
        "VeloCardPayment", 8.39, "PLN", true, "NETTO 1122 SCO")]
    public void RecognizesTransactionNotifications(string body, string pattern, decimal amount, string currency,
        bool isExpense, string vendor)
    {
        NotificationParser.TryParse(body).Should().Be(new ParsedNotification(pattern, amount, currency, isExpense, vendor));
    }

    [Theory]
    [InlineData("Załóż dziecku konto oszczędnosciowe Mój Skarb, a zyska 5,5% w skali roku do kwoty\n5000 zł przez pierwsze 3 miesiące od otwarcia. Promocja do 1.02.2027 r.")]
    [InlineData("Zamówiono nowy PIN do serwisu telefonicznego dnia 10-11-2026 godz. 17:15:13. Bank Pekao S.A.")]
    [InlineData("Januszu, nie masz jeszcze aktywnej ochrony dla siebie i bliskich - pomyśl o tym już dziś!\nZawierając Pakiet Medyczny teraz, możesz zyskać dostęp do ochrony już od przyszłego")]
    [InlineData("")]
    [InlineData(null)]
    public void IgnoresNotificationsWithoutTransaction(string body)
    {
        NotificationParser.TryParse(body).Should().BeNull();
    }

    [Theory]
    [InlineData("1466,78", 1466.78)]
    [InlineData("229.99", 229.99)]
    [InlineData("1 466,78", 1466.78)]
    [InlineData("10000,00", 10000.00)]
    [InlineData("12", 12)]
    public void ParsesAmountFormats(string amount, decimal expected)
    {
        NotificationParser.ParseAmount(amount).Should().Be(expected);
    }

    [Fact]
    public void KeepsForeignCurrencyAmountAsIs()
    {
        var parsed = NotificationParser.TryParse("Nowa transakcja kartą 1234 **** **** 4321 w wysokości 12,00 EUR w LIDL BERLIN");

        parsed.Amount.Should().Be(12.00m);
        parsed.Currency.Should().Be("EUR");
    }

    [Fact]
    public void HandlesThousandsSeparatorAndNonBreakingSpaces()
    {
        var parsed = NotificationParser.TryParse(
            "Wykonano przelew na kwotę 1 466,78 PLN z konta *9822 na konto* 0001, odbiorca: WM SŁONECZNY DOM 1. Bank Pekao S.A.");

        parsed.Amount.Should().Be(1466.78m);
    }
}
