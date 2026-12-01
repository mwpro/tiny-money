using FluentAssertions;
using MW.TinyMoney.Api.Import;
using MW.TinyMoney.Api.Import.Notifications;
using Xunit;

namespace MW.TinyMoney.UnitTests.Import.Notifications;

public class ImportServiceNotificationVendorTextTests
{
    private const string Body = "Zapłacono kwotę 12,50 zł kartą *1234 w ŻABKA Z1234. Bank Pekao S.A.";

    [Fact]
    public void UsesCapturedVendor()
    {
        ImportService.VendorTextFor(new ParsedNotification("PekaoCardPayment", 12.50m, "PLN", true, "ŻABKA Z1234"), Body)
            .Should().Be("ŻABKA Z1234");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void FallsBackToBody_WhenNoVendorCaptured(string vendor)
    {
        ImportService.VendorTextFor(new ParsedNotification("AI", 12.50m, "PLN", true, vendor), Body)
            .Should().Be(Body);
    }
}
