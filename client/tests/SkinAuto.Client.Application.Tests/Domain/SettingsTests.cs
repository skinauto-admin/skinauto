using SkinAuto.Client.Domain.Exceptions;
using AppSettings = SkinAuto.Client.Domain.Settings;

namespace SkinAuto.Client.Application.Tests.Domain;

public class SettingsTests
{
    [Test]
    public void New_HasTheShippedDefaults()
    {
        var settings = new AppSettings();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Id, Is.EqualTo(AppSettings.SingletonId));
            Assert.That(settings.Language, Is.EqualTo("en"));
            Assert.That(settings.VerboseActivity, Is.False);
            Assert.That(settings.ActivityCollapsed, Is.True);
            Assert.That(settings.DryRun, Is.False);
            Assert.That(settings.NotificationsEnabled, Is.True);
            Assert.That(settings.KeepRunningOnClose, Is.True);
        }
    }

    [Test]
    public void Update_ReplacesEveryField_ButLeavesDryRunAlone()
    {
        var settings = new AppSettings();
        settings.SetDryRun(true);

        settings.Update("uk", verboseActivity: true, activityCollapsed: false, notificationsEnabled: false, keepRunningOnClose: false);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Language, Is.EqualTo("uk"));
            Assert.That(settings.VerboseActivity, Is.True);
            Assert.That(settings.ActivityCollapsed, Is.False);
            Assert.That(settings.NotificationsEnabled, Is.False);
            Assert.That(settings.KeepRunningOnClose, Is.False);
            Assert.That(settings.DryRun, Is.True);
        }
    }

    [TestCase("")]
    [TestCase("  ")]
    public void Update_WithoutALanguage_IsRefused_AndChangesNothing(string language)
    {
        var settings = new AppSettings();

        Assert.Throws<DomainException>(() =>
            settings.Update(language, verboseActivity: true, activityCollapsed: false, notificationsEnabled: false, keepRunningOnClose: false));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.Language, Is.EqualTo("en"));
            Assert.That(settings.VerboseActivity, Is.False);
        }
    }
}