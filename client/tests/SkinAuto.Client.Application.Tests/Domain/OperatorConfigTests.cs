using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;

namespace SkinAuto.Client.Application.Tests.Domain;

public class OperatorConfigTests
{
    private static readonly OperatorRules Steam = new(
        OperatorId.Steam, 0.03m, 1m, SupportsBuyOrders: true, SupportsSnipe: false,
        TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(3), EnabledByDefault: false);

    private static readonly OperatorRules Tm = new(
        OperatorId.Tm, 0.01m, 0.01m, SupportsBuyOrders: true, SupportsSnipe: true,
        TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200), RequestsPerQuote: 2);

    [Test]
    public void ForVenue_SeedsFromTheVenuesRules_WithNoCurrencyYet()
    {
        var config = OperatorConfig.ForVenue(Steam);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(config.Operator, Is.EqualTo(OperatorId.Steam));
            Assert.That(config.Enabled, Is.False);
            Assert.That(config.PollInterval, Is.EqualTo(TimeSpan.FromMinutes(2)));
            Assert.That(config.LiveFeedEnabled, Is.True);
            Assert.That(config.Currency, Is.Null);
        }
    }

    [Test]
    public void OperatorRules_DefaultToOneRequestPerQuote_AndSwitchedOn()
    {
        var plain = new OperatorRules(OperatorId.Tm, 0.01m, 0.01m, true, true, TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(200));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plain.RequestsPerQuote, Is.EqualTo(1));
            Assert.That(plain.EnabledByDefault, Is.True);
        }
    }

    [Test]
    public void Restore_KeepsEveryStoredField()
    {
        var config = OperatorConfig.Restore(OperatorId.Tm, enabled: false, Currency.Eur, TimeSpan.FromSeconds(42), liveFeedEnabled: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(config.Operator, Is.EqualTo(OperatorId.Tm));
            Assert.That(config.Enabled, Is.False);
            Assert.That(config.Currency, Is.EqualTo(Currency.Eur));
            Assert.That(config.PollInterval, Is.EqualTo(TimeSpan.FromSeconds(42)));
            Assert.That(config.LiveFeedEnabled, Is.False);
        }
    }

    [Test]
    public void IsTradable_NeedsBothEnabledAndACurrency()
    {
        var config = OperatorConfig.ForVenue(Tm);
        var noCurrency = config.IsTradable;
        config.DetectCurrency(Currency.Usd);
        var ready = config.IsTradable;
        config.Disable();
        var disabled = config.IsTradable;
        config.Enable();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(noCurrency, Is.False);
            Assert.That(ready, Is.True);
            Assert.That(disabled, Is.False);
            Assert.That(config.IsTradable, Is.True);
        }
    }

    [Test]
    public void LiveFeed_TogglesBothWays()
    {
        var config = OperatorConfig.ForVenue(Tm);

        config.DisableLiveFeed();
        var off = config.LiveFeedEnabled;
        config.EnableLiveFeed();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(off, Is.False);
            Assert.That(config.LiveFeedEnabled, Is.True);
        }
    }

    [Test]
    public void PollEvery_OneSecond_IsTheFloor()
    {
        var config = OperatorConfig.ForVenue(Tm);

        config.PollEvery(TimeSpan.FromSeconds(1));

        Assert.That(config.PollInterval, Is.EqualTo(TimeSpan.FromSeconds(1)));
    }

    [TestCase(999)]
    [TestCase(0)]
    [TestCase(-1000)]
    public void PollEvery_UnderOneSecond_IsRefused_AndKeepsTheInterval(int milliseconds)
    {
        var config = OperatorConfig.ForVenue(Tm);

        var refused = Assert.Throws<DomainException>(() => config.PollEvery(TimeSpan.FromMilliseconds(milliseconds)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused!.Errors.Single().Field, Is.EqualTo("interval"));
            Assert.That(config.PollInterval, Is.EqualTo(TimeSpan.FromSeconds(10)));
        }
    }

    // Persisted as the name: renaming or removing one repoints every stored row.
    [Test]
    public void OperatorId_NamesArePinned()
    {
        Assert.That(Enum.GetNames<OperatorId>(), Is.EqualTo(["Steam", "Tm"]));
    }
}