using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Which of a game's packages a build of a Build Profile takes: those for its platform, and of those, the ones
/// the game's list puts into its builds; and what stops a build whose packages do not hold together.
/// </summary>
public sealed class BuildPackagesTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), "abyss-build-packages-" + Guid.NewGuid().ToString("N"));

    public BuildPackagesTests()
    {
        Package("abyss.purchases", "Purchases", "");
        Package("abyss.purchases.appstore", "Purchases: App Store", """ "platforms": ["ios"], "exclusive": "purchases-store", "dependencies": { "abyss.purchases": "^0.3.0" }, """);
        Package("abyss.purchases.googleplay", "Purchases: Google Play", """ "platforms": ["android"], "exclusive": "purchases-store", "dependencies": { "abyss.purchases": "^0.3.0" }, """);
        Package("acme.rustore", "RuStore Billing", """ "platforms": ["android"], "exclusive": "purchases-store", "dependencies": { "abyss.purchases": "^0.3.0" }, """);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private void Package(string id, string name, string fields)
    {
        string folder = Path.Combine(_game, "packages", id);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "package.json"), $$"""{ "abyssPackage": 1, "id": "{{id}}", "displayName": "{{name}}", {{fields}} "version": "1.0.0" }""");
    }

    /// <summary>
    /// A package for other platforms is left out of a build; two of one exclusive kind for the platform stop it,
    /// naming both, until the game's list puts each into the builds of a profile of its own; and a package taken
    /// whose dependency is left out stops it too.
    /// </summary>
    [Fact]
    public void ABuildTakesThePackagesOfItsPlatformAndItsProfile()
    {
        var play = new BuildProfile("android", "Play Store", "Android");
        var rustore = new BuildProfile("android-rustore", "RuStore", "Android");

        (IReadOnlyList<string> leftOut, string? problem) = BuildPackages.Of(_game, play);
        Assert.Equal(["abyss.purchases.appstore"], leftOut);
        Assert.Equal("Purchases: Google Play and RuStore Billing are each a purchases-store, of which a build takes one: in Package Manager, put each into the builds of a profile of its own, and leave the others out of Play Store's", problem);

        PackageList.Write(_game,
        [
            new ListedPackage("abyss.purchases", "1.0.0", PackageSource.Abyss),
            new ListedPackage("abyss.purchases.appstore", "1.0.0", PackageSource.Abyss),
            new ListedPackage("abyss.purchases.googleplay", "1.0.0", PackageSource.Abyss) { Profiles = ["android"] },
            new ListedPackage("acme.rustore", "1.0.0", PackageSource.Assets) { Profiles = ["android-rustore"] },
        ]);
        (leftOut, problem) = BuildPackages.Of(_game, play);
        Assert.Equal(["abyss.purchases.appstore", "acme.rustore"], leftOut.Order());
        Assert.Null(problem);
        (leftOut, problem) = BuildPackages.Of(_game, rustore);
        Assert.Equal(["abyss.purchases.appstore", "abyss.purchases.googleplay"], leftOut.Order());
        Assert.Null(problem);
        (leftOut, problem) = BuildPackages.Of(_game, BuildProfiles.For(GamePlatform.Windows));
        Assert.Equal(["abyss.purchases.appstore", "abyss.purchases.googleplay", "acme.rustore"], leftOut.Order());
        Assert.Null(problem);

        PackageList.PutInto(_game, "abyss.purchases", ["win64"]);
        (_, problem) = BuildPackages.Of(_game, play);
        Assert.Equal("Purchases: Google Play needs Purchases, which Play Store's builds leave out: in Package Manager, put Purchases into them, or leave Purchases: Google Play out too", problem);

        Assert.Equal(("windows", "macos", "web", "ios"), (BuildPackages.NameOf(GamePlatform.Windows), BuildPackages.NameOf(GamePlatform.Mac), BuildPackages.NameOf(GamePlatform.Web), BuildPackages.NameOf(GamePlatform.IOS)));
        (IReadOnlyList<string> none, string? fine) = BuildPackages.Of(string.Empty, play);
        Assert.Empty(none);
        Assert.Null(fine);
    }

    /// <summary>
    /// The picked profile's MSBuild file names what it leaves out by each package's assembly and name, for the analyzer;
    /// a name's characters that would part its list or end its line are spaces, and MSBuild's and XML's are escaped;
    /// and all of it is the picked profile's alone, given nothing where a build is of a profile of its own.
    /// </summary>
    [Fact]
    public void ThePickedProfilesFileNamesWhatItLeavesOut()
    {
        PackageList.Write(_game, [new ListedPackage("acme.rustore", "1.0.0", PackageSource.Assets) { Profiles = ["android-rustore"] }]);
        var play = new BuildProfile("android", "Play|Store=$A;B#C <&>", "Android") { Defines = { "GOOGLE_PLAY" } };
        Assert.Equal(
            [("Abyss.Purchases.Appstore", "Purchases: App Store"), ("Acme.Rustore", "RuStore Billing")],
            BuildProfiles.LeftOutOf(_game, play).OrderBy(package => package.Assembly, StringComparer.Ordinal));

        string text = BuildProfiles.PickedProject(play, [("Acme.Rustore", "RuStore (Billing)"), ("Acme.Ads", "Ads")]);
        Assert.Contains("<PropertyGroup Condition=\"'$(AbyssBuildProfile)' == ''\">", text, StringComparison.Ordinal);
        Assert.Contains("<AbyssDefines Condition=\"'$(AbyssDefines)' == ''\">GOOGLE_PLAY</AbyssDefines>", text, StringComparison.Ordinal);
        Assert.Contains("<AbyssPickedProfile>Play Store %24A B C &lt;&amp;&gt;</AbyssPickedProfile>", text, StringComparison.Ordinal);
        Assert.Contains("<AbyssPickedPackagesLeftOut>Acme.Rustore=RuStore %28Billing%29|Acme.Ads=Ads</AbyssPickedPackagesLeftOut>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AbyssPickedPackagesLeftOut", BuildProfiles.PickedProject(play, []), StringComparison.Ordinal);
    }
}
