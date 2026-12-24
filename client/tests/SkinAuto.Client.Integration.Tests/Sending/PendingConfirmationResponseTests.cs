using SkinAuto.Client.Application.Sending;
using SkinAuto.Client.Shell.Features.Sending.GetPendingConfirmations;

namespace SkinAuto.Client.Integration.Tests.Sending;

public class PendingConfirmationResponseTests
{
    [Test]
    public void From_CarriesSteamsOwnDescription()
    {
        var response = PendingConfirmationResponse.From(new PendingConfirmation(
            "c1",
            "12",
            "2938944632025665330",
            "nonce",
            "Community Market",
            ["Purchase confirmation needed"],
            "https://icon",
            DateTimeOffset.UnixEpoch));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.TradeOfferId, Is.EqualTo("2938944632025665330"));
            Assert.That(response.Headline, Is.EqualTo("Community Market"));
            Assert.That(response.Summary, Is.EqualTo(["Purchase confirmation needed"]));
        }
    }

    [Test]
    public void From_WithoutSummary_IsEmptyRatherThanNull()
    {
        var response = PendingConfirmationResponse.From(new PendingConfirmation("c1", SteamConfirmationType.Trade, "777", "nonce"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(response.Summary, Is.Empty);
            Assert.That(response.Headline, Is.Null);
        }
    }
}