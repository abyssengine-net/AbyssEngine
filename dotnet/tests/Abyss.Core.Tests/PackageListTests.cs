using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's settings/packages.json: written by id with each version and where it came from, read
/// back, refused where it is not one; kept as packages are installed, updated and removed, a list
/// that cannot be read stopping each before anything is done; and the packages a game has that it
/// does not list listed, none listed changed.
/// </summary>
public sealed class PackageListTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-list-" + Guid.NewGuid().ToString("N"));

    private string Game => Path.Combine(_root, "game");

    private PackageRegistry Registry => new(Path.Combine(_root, "registry"));

    private string ListFile => PackageList.FileIn(Game);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private void Registered(string id, string version, string fields = "")
    {
        string made = Path.Combine(_root, "made", $"{id}-{version}");
        Directory.CreateDirectory(Path.Combine(made, "scripts"));
        File.WriteAllText(Path.Combine(made, PackageManifest.FileName), $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "0.0.1"{{(fields.Length > 0 ? ", " + fields : "")}} }""");
        File.WriteAllText(Path.Combine(made, "scripts", "Code.cs"), $"namespace {PackageManifest.NamespaceOf(id)}; // {version}");
        Registry.Export(made, version);
    }

    /// <summary>Written by id, each its version and where it came from, as the file a person reads; read back as written; none where there is no file.</summary>
    [Fact]
    public void AListIsWrittenByIdAndReadBack()
    {
        Assert.Empty(PackageList.Read(Game));

        PackageList.Write(Game, [new ListedPackage("acme.demo", "0.1.0", PackageSource.Project), new ListedPackage("abyss.physics3d", "0.9.0", PackageSource.Abyss), new ListedPackage("bob.tools", "2.0.0-beta.1", PackageSource.Assets)]);

        Assert.Equal(
            """
            {
              "abyssPackages": 1,
              "packages": {
                "abyss.physics3d": {
                  "version": "0.9.0",
                  "from": "abyss"
                },
                "acme.demo": {
                  "version": "0.1.0",
                  "from": "project"
                },
                "bob.tools": {
                  "version": "2.0.0-beta.1",
                  "from": "assets"
                }
              }
            }

            """.ReplaceLineEndings("\n"),
            File.ReadAllText(ListFile));
        Assert.Equal(
            [new ListedPackage("abyss.physics3d", "0.9.0", PackageSource.Abyss), new ListedPackage("acme.demo", "0.1.0", PackageSource.Project), new ListedPackage("bob.tools", "2.0.0-beta.1", PackageSource.Assets)],
            PackageList.Read(Game).Values);

        PackageList.Note(Game, "acme.demo", "0.2.0", PackageSource.Assets);
        Assert.Equal(new ListedPackage("acme.demo", "0.2.0", PackageSource.Assets), PackageList.Read(Game)["acme.demo"]);
        PackageList.Forget(Game, "acme.demo");
        PackageList.Forget(Game, "never.listed");
        Assert.Equal(["abyss.physics3d", "bob.tools"], PackageList.Read(Game).Keys);
    }

    /// <summary>Where a package came from: the engine's by its id, the person's own where a registry has it, else made in the game.</summary>
    [Fact]
    public void WhereAPackageCameFromIsWorkedOut()
    {
        Assert.Equal(PackageSource.Abyss, PackageList.SourceOf("abyss.physics2d", registered: false));
        Assert.Equal(PackageSource.Abyss, PackageList.SourceOf("abyss.physics2d", registered: true));
        Assert.Equal(PackageSource.Assets, PackageList.SourceOf("acme.rocks", registered: true));
        Assert.Equal(PackageSource.Project, PackageList.SourceOf("acme.rocks", registered: false));
        Assert.Equal(PackageSource.Project, PackageList.SourceOf("abyssal.rocks", registered: false));
    }

    /// <summary>A file that is not a list this reads is refused, saying why.</summary>
    [Theory]
    [InlineData("""{ "packages": {} }""", "does not say which version of a package list it is")]
    [InlineData("""{ "abyssPackages": 2, "packages": {} }""", "a later editor wrote")]
    [InlineData("""{ "abyssPackages": 1 }""", "has no \"packages\" object")]
    [InlineData("""{ "abyssPackages": 1, "packages": { "Bad": { "version": "1.0.0", "from": "abyss" } } }""", "\"Bad\", which is not a package's id")]
    [InlineData("""{ "abyssPackages": 1, "packages": { "acme.rocks": { "version": "one", "from": "abyss" } } }""", "gives acme.rocks no version")]
    [InlineData("""{ "abyssPackages": 1, "packages": { "acme.rocks": { "version": "1.0.0" } } }""", "came from \"\", which is none of")]
    [InlineData("""{ "abyssPackages": 1, "packages": """, "is not JSON")]
    [InlineData("""{ "abyssPackages": 1, "packages": { "acme.rocks": { "version": "1.0.0", "from": "assets", "profiles": "android" } } }""", "profiles that are not a list")]
    [InlineData("""{ "abyssPackages": 1, "packages": { "acme.rocks": { "version": "1.0.0", "from": "assets", "profiles": ["Android"] } } }""", "a profile 'Android', which is no profile's id")]
    public void AFileThatIsNotAListIsRefused(string text, string said)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ListFile)!);
        File.WriteAllText(ListFile, text);
        Assert.Contains(said, Assert.Throws<FormatException>(() => PackageList.Read(Game)).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Installing lists each package installed, those it needed among them, the engine's as abyss and
    /// another as the person's own; updating lists the version, keeping where it came from; removing
    /// takes it off.
    /// </summary>
    [Fact]
    public void InstallingUpdatingAndRemovingKeepTheList()
    {
        Registered("abyss.math", "1.0.0");
        Registered("abyss.math", "1.1.0");
        Registered("acme.rocks", "1.0.0", """ "dependencies": { "abyss.math": "^1.0.0" } """);
        PackageList.Write(Game, [new ListedPackage("acme.mine", "0.1.0", PackageSource.Project)]);

        Assert.Equal(["abyss.math", "acme.rocks"], Registry.Install("acme.rocks", "1.0.0", Game));
        Assert.Equal(
            [new ListedPackage("abyss.math", "1.1.0", PackageSource.Abyss), new ListedPackage("acme.mine", "0.1.0", PackageSource.Project), new ListedPackage("acme.rocks", "1.0.0", PackageSource.Assets)],
            PackageList.Read(Game).Values);

        Registry.Update("abyss.math", "1.0.0", Game, new HashSet<string>(StringComparer.Ordinal), _ => { });
        Assert.Equal(new ListedPackage("abyss.math", "1.0.0", PackageSource.Abyss), PackageList.Read(Game)["abyss.math"]);

        // Where it came from is kept as the list says, whatever it would be worked out as.
        PackageList.Note(Game, "abyss.math", "1.0.0", PackageSource.Project);
        Registry.Update("abyss.math", "1.1.0", Game, new HashSet<string>(StringComparer.Ordinal), _ => { });
        Assert.Equal(new ListedPackage("abyss.math", "1.1.0", PackageSource.Project), PackageList.Read(Game)["abyss.math"]);

        PackageRemoval.Remove(Game, "acme.rocks", path => Directory.Delete(path, recursive: true));
        Assert.Equal(["abyss.math", "acme.mine"], PackageList.Read(Game).Keys);
    }

    /// <summary>
    /// A package's entry names the Build Profiles whose builds it goes into, written and read back, each once; none
    /// named is every profile's; an update keeps them; and a profile's id changed, or the profile deleted, is
    /// followed, leaving a package that went into it alone in no build.
    /// </summary>
    [Fact]
    public void APackageIsPutIntoTheBuildsOfProfiles()
    {
        PackageList.Write(Game, [new ListedPackage("abyss.purchases.googleplay", "0.1.1", PackageSource.Abyss), new ListedPackage("acme.rustore", "1.0.0", PackageSource.Assets)]);
        Assert.True(PackageList.Read(Game)["acme.rustore"].IsIn("anything"));

        PackageList.PutInto(Game, "abyss.purchases.googleplay", ["android", "android"]);
        PackageList.PutInto(Game, "acme.rustore", ["android-rustore"]);
        PackageList.PutInto(Game, "acme.unlisted", ["android"]);
        ListedPackage play = PackageList.Read(Game)["abyss.purchases.googleplay"];
        Assert.Equal(["android"], play.Profiles);
        Assert.True(play.IsIn("android"));
        Assert.False(play.IsIn("android-rustore"));
        Assert.DoesNotContain("acme.unlisted", PackageList.Read(Game).Keys);

        PackageList.Note(Game, "abyss.purchases.googleplay", "0.1.2", PackageSource.Abyss);
        Assert.Equal(["android"], PackageList.Read(Game)["abyss.purchases.googleplay"].Profiles);

        string before = File.ReadAllText(ListFile);
        PackageList.RenameProfile(Game, "windows-steam", "steam");
        Assert.Equal(before, File.ReadAllText(ListFile));
        PackageList.RenameProfile(Game, "android", "android-play");
        Assert.Equal(["android-play"], PackageList.Read(Game)["abyss.purchases.googleplay"].Profiles);
        PackageList.RenameProfile(Game, "android-rustore", null);
        Assert.Equal([], PackageList.Read(Game)["acme.rustore"].Profiles!);
        Assert.False(PackageList.Read(Game)["acme.rustore"].IsIn("android-rustore"));

        PackageList.PutInto(Game, "acme.rustore", null);
        Assert.Null(PackageList.Read(Game)["acme.rustore"].Profiles);
    }

    /// <summary>A list that cannot be read stops installing, updating and removing before anything is done, saying so.</summary>
    [Fact]
    public void AListThatCannotBeReadStopsAChange()
    {
        Registered("acme.rocks", "1.0.0");
        Registered("acme.rocks", "1.1.0");
        Registry.Install("acme.rocks", "1.0.0", Game);
        File.WriteAllText(ListFile, "{ broken");
        string package = Path.Combine(Game, GamePackages.FolderName, "acme.rocks");

        Registered("acme.more", "1.0.0");
        Assert.Contains("settings/packages.json is not JSON", Assert.Throws<InvalidOperationException>(() => Registry.Install("acme.more", "1.0.0", Game)).Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(Game, GamePackages.FolderName, "acme.more")));

        Assert.Throws<InvalidOperationException>(() => Registry.Update("acme.rocks", "1.1.0", Game, new HashSet<string>(StringComparer.Ordinal), _ => { }));
        Assert.Equal("1.0.0", PackageManifest.Read(package).Version);

        Assert.Throws<InvalidOperationException>(() => PackageRemoval.Remove(Game, "acme.rocks", path => Directory.Delete(path, recursive: true)));
        Assert.True(Directory.Exists(package));
        Assert.Equal("{ broken", File.ReadAllText(ListFile));
    }

    /// <summary>The packages a game has that its list has not are listed at the versions they are, where they came from worked out; none listed is changed.</summary>
    [Fact]
    public void ThePackagesAGameHasAreListedWhereTheListHasThemNot()
    {
        Registered("acme.rocks", "1.0.0");
        Registered("abyss.math", "1.0.0");
        Registry.Install("acme.rocks", "1.0.0", Game);
        Registry.Install("abyss.math", "1.0.0", Game);
        string made = Path.Combine(Game, GamePackages.FolderName, "acme.mine");
        Directory.CreateDirectory(made);
        File.WriteAllText(Path.Combine(made, PackageManifest.FileName), """{ "abyssPackage": 1, "id": "acme.mine", "version": "0.3.0" }""");

        // A game from before the list, one listed at another version than its copy.
        File.Delete(ListFile);
        PackageList.Write(Game, [new ListedPackage("abyss.math", "2.0.0", PackageSource.Abyss)]);

        IReadOnlyList<ListedPackage> added = PackageList.ListUnlisted(Game, id => id == "acme.rocks");

        Assert.Equal([new ListedPackage("acme.mine", "0.3.0", PackageSource.Project), new ListedPackage("acme.rocks", "1.0.0", PackageSource.Assets)], added.OrderBy(listed => listed.Id, StringComparer.Ordinal));
        Assert.Equal(new ListedPackage("abyss.math", "2.0.0", PackageSource.Abyss), PackageList.Read(Game)["abyss.math"]);
        Assert.Empty(PackageList.ListUnlisted(Game, _ => true));
    }
}
