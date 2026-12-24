using SkinAuto.Client.Domain.Accounts;
using SkinAuto.Client.Domain.Exceptions;

namespace SkinAuto.Client.Application.Tests.Domain;

public class ProfileTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Create_TrimsTheName_AndStampsBothTimes()
    {
        var profile = Profile.Create("  Main  ", Now);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(profile.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(profile.Name, Is.EqualTo("Main"));
            Assert.That(profile.CreatedAt, Is.EqualTo(Now));
            Assert.That(profile.LastViewedAt, Is.EqualTo(Now));
        }
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase(null)]
    public void Create_WithoutAName_IsRefused(string? name)
    {
        var refused = Assert.Throws<DomainException>(() => Profile.Create(name!, Now));

        Assert.That(refused!.Message, Is.EqualTo("Profile name must be provided."));
    }

    [Test]
    public void Name_AtTheLimit_IsKept_AndOneOver_IsRefused()
    {
        var atLimit = new string('a', Profile.NameMaxLength);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Profile.Create(atLimit, Now).Name, Is.EqualTo(atLimit));
            Assert.That(() => Profile.Create(atLimit + "a", Now),
                Throws.TypeOf<DomainException>().With.Message.EqualTo("Profile name cannot be longer than 40 characters."));
        }
    }

    [Test]
    public void Name_PaddedPastTheLimit_CountsOnlyWhatIsLeftAfterTrimming()
    {
        var padded = $"  {new string('a', Profile.NameMaxLength)}  ";

        Assert.That(Profile.Create(padded, Now).Name, Has.Length.EqualTo(Profile.NameMaxLength));
    }

    [Test]
    public void Rename_TrimsAndReplaces()
    {
        var profile = Profile.Create("Main", Now);

        profile.Rename(" Alt ");

        Assert.That(profile.Name, Is.EqualTo("Alt"));
    }

    [Test]
    public void Rename_ToBlank_IsRefused_AndKeepsTheOldName()
    {
        var profile = Profile.Create("Main", Now);

        Assert.Throws<DomainException>(() => profile.Rename(" "));
        Assert.That(profile.Name, Is.EqualTo("Main"));
    }

    [Test]
    public void View_MovesOnlyLastViewed()
    {
        var profile = Profile.Create("Main", Now);

        profile.View(Now.AddHours(1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(profile.LastViewedAt, Is.EqualTo(Now.AddHours(1)));
            Assert.That(profile.CreatedAt, Is.EqualTo(Now));
        }
    }
}