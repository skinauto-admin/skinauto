using SkinAuto.Client.Application.Profiles;

namespace SkinAuto.Client.Application.Tests.Profiles;

public class ProfileServicesTests
{
    [Test]
    public void Forget_ReleasesOnlyThatProfilesServices()
    {
        var services = new ProfileServices();
        var (gone, kept) = (Guid.NewGuid(), Guid.NewGuid());
        var goneBound = services.For(gone, () => new Bound());
        var keptBound = services.For(kept, () => new Bound());

        services.Forget(gone);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goneBound.Released, Is.EqualTo(1));
            Assert.That(keptBound.Released, Is.Zero);
            Assert.That(services.Existing<Bound>(gone), Is.Null);
        }
    }

    [Test]
    public void Clear_ReleasesEveryProfilesServices()
    {
        var services = new ProfileServices();
        var first = services.For(Guid.NewGuid(), () => new Bound());
        var second = services.For(Guid.NewGuid(), () => new Bound());

        services.Clear();

        Assert.That(new[] { first.Released, second.Released }, Is.EqualTo([1, 1]));
    }

    private sealed class Bound : IProfileBound
    {
        public int Released { get; private set; }

        public void Release() => Released++;
    }
}