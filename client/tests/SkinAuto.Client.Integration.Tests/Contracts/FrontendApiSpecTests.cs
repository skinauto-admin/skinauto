using SkinAuto.Client.Integration.Tests.Harness;

namespace SkinAuto.Client.Integration.Tests.Contracts;

// The frontend's hooks are generated from the committed spec, so a stale one compiles a client against an API that no
// longer exists. The test rewrites the file as it fails: run it, then commit the spec and `npm run gen:api`.
public class FrontendApiSpecTests : IntegrationTest
{
    [Test]
    public async Task CommittedSpec_MatchesTheEndpoints()
    {
        var spec = (await Client.GetStringAsync("/openapi/v1.json")).ReplaceLineEndings("\n") + "\n";
        var path = SpecPath();
        var committed = File.Exists(path) ? (await File.ReadAllTextAsync(path)).ReplaceLineEndings("\n") : null;

        if (committed != spec)
        {
            await File.WriteAllTextAsync(path, spec);
        }

        Assert.That(committed, Is.EqualTo(spec));
    }

    private static string SpecPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "SkinAuto.Client.slnx")))
        {
            dir = dir.Parent!;
        }

        return Path.Combine(dir.FullName, "src", "SkinAuto.Client.Frontend", "openapi.json");
    }
}