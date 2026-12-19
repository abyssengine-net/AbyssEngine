using System.IO.Compression;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;
using Abyss.Tooling.Tests;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Window > Package Manager and the editor's preferences: the game's packages and the registry's
/// listed, one picked shown with what it needs; a package exported into the registry as a version,
/// removed, made new, a file of one added, and one installed with what it needs, each said; the
/// registry where the preferences say, kept in a file of the person's.
/// </summary>
public sealed class PackagesViewModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-packages-window-{Guid.NewGuid():N}");

    public PackagesViewModelTests()
    {
        Make("game/Game.csproj", "<Project />");
        Make("game/assets/textures/wall.png", "wall");
        Make("game/packages/acme.demo/package.json", $$"""{ "abyssPackage": 1, "id": "acme.demo", "displayName": "Acme Demo", "version": "1.2.0", "engine": "^{{EngineVersion.Current}}", "dependencies": { "acme.math": "^1.0.0" } }""");
        Make("game/packages/acme.demo/assets/textures/moss.png", "moss");
        Make("game/packages/acme.demo/scripts/Body.cs", "namespace Acme.Demo;");
    }

    private string Game => Path.Combine(_root, "game");

    private PackageRegistry Registry => new(Path.Combine(_root, "registry")) { Signers = TestSigning.Signers };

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

    private void Make(string path, string text)
    {
        string full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private PackagesViewModel Window(out ProjectViewModel project)
    {
        project = new ProjectViewModel();
        string assets = Path.Combine(Game, "assets");
        project.Scan(assets, AssetDatabase.Open(assets), ["shaders", "scripts"]);
        var window = new PackagesViewModel(() => Registry, project);
        window.Refresh();
        return window;
    }

    /// <summary>A package made in a folder of its own and exported into the registry, as an author's would be.</summary>
    private void Registered(string id, string version, string fields = "")
    {
        Make($"made/{id}-{version}/package.json", $$"""{ "abyssPackage": 1, "id": "{{id}}", "displayName": "{{id}} made", "version": "0.0.1"{{(fields.Length > 0 ? ", " + fields : "")}} }""");
        Make($"made/{id}-{version}/scripts/Code.cs", $"namespace {PackageManifest.NamespaceOf(id)};");
        Registry.Export(Path.Combine(_root, "made", $"{id}-{version}"), version);
    }

    /// <summary>
    /// The game's packages and the registry's the game has not are listed by id, a newer version the
    /// registry has of one the game has said beside it; the one picked shows what its manifest says,
    /// whether it is made for this engine and what it needs, with the version the game has.
    /// </summary>
    [Fact]
    public void TheGamesPackagesAndTheRegistrysAreListed()
    {
        Registered("acme.demo", "1.3.0");
        Registered("acme.math", "1.0.0");
        Registered("acme.math", "1.4.0");
        PackagesViewModel window = Window(out _);

        Assert.Equal([new PackageRow("acme.demo", "Acme Demo", "1.2.0", "1.3.0", true)], window.Installed);
        Assert.Equal([new PackageRow("acme.math", "acme.math made", "1.4.0", null, false)], window.Available);

        window.Picked = "acme.demo";
        Assert.True(window.PickedInstalled);
        Assert.Equal("Acme Demo", window.Manifest?.DisplayName);
        Assert.True(window.EngineFits);
        Assert.Equal([new PackageNeed("acme.math", "^1.0.0", null, false)], window.Needs);

        window.Picked = "acme.math";
        Assert.False(window.PickedInstalled);
        Assert.Equal(["1.4.0", "1.0.0"], window.Versions);
        Assert.Empty(window.Needs);
    }

    /// <summary>
    /// A package the game has goes into every profile's builds until it is put into some: the profiles offered
    /// are those of the platforms it is for, and what is picked - some, none, every one - is written to the
    /// game's list at once, a package not listed yet listed with it.
    /// </summary>
    [Fact]
    public void APackageIsPutIntoTheBuildsOfTheProfilesPicked()
    {
        Make("game/packages/acme.store/package.json", """{ "abyssPackage": 1, "id": "acme.store", "version": "1.0.0", "platforms": ["android"] }""");
        PackagesViewModel window = Window(out _);
        var play = new BuildProfile("android", "Play Store", "Android");
        var rustore = new BuildProfile("android-rustore", "RuStore", "Android");
        window.Profiles = () => [BuildProfiles.For(GamePlatform.Windows), play, rustore];

        window.Picked = "acme.store";
        Assert.Equal([play, rustore], window.PickedProfiles);
        Assert.Null(window.PickedInto);

        PackageList.Forget(Game, "acme.store");
        window.Refresh();
        window.PutPickedInto(["android"]);
        Assert.Equal(["android"], window.PickedInto);
        Assert.Equal(["android"], PackageList.Read(Game)["acme.store"].Profiles);

        window.PutPickedInto([]);
        Assert.Equal([], PackageList.Read(Game)["acme.store"].Profiles!);
        window.PutPickedInto(null);
        Assert.Null(PackageList.Read(Game)["acme.store"].Profiles);

        window.Picked = "acme.demo";
        Assert.Equal(3, window.PickedProfiles.Count);
    }

    /// <summary>
    /// A registry's package is installed at the version picked, with what it needs, and listed as the
    /// game's, which says the game changed; one that cannot be is said, and nothing of it installed.
    /// </summary>
    [Fact]
    public void APackageIsInstalledFromTheRegistry()
    {
        Registered("acme.math", "1.0.0");
        Registered("acme.noise", "2.0.0", """ "dependencies": { "acme.math": "^1.0.0" } """);
        Registered("acme.cloth", "1.0.0", """ "dependencies": { "acme.silk": "^1.0.0" } """);
        PackagesViewModel window = Window(out ProjectViewModel project);
        int changed = 0;
        window.Changed += () => changed++;

        window.Picked = "acme.noise";
        Assert.True(window.Install("2.0.0"));
        Assert.Equal(1, changed);
        Assert.Equal(("Installed acme.noise 2.0.0, with acme.math", false), (window.Note, window.Refused));
        Assert.Equal(["acme.demo", "acme.math", "acme.noise"], project.Packages.Select(package => package.Manifest.Id));
        Assert.Equal(["acme.demo", "acme.math", "acme.noise"], window.Installed.Select(row => row.Id));
        Assert.Equal(["acme.cloth"], window.Available.Select(row => row.Id));

        window.Picked = "acme.cloth";
        Assert.False(window.Install("1.0.0"));
        Assert.True(window.Refused);
        Assert.Equal("acme.cloth 1.0.0 was not installed: acme.cloth needs acme.silk ^1.0.0, and the registry has no version of it that takes", window.Note);
        Assert.DoesNotContain(project.Packages, package => package.Manifest.Id == "acme.cloth");
        Assert.Equal(1, changed);
    }

    /// <summary>
    /// Export starts at the package's own version, or its next patch where the registry has that, raised
    /// by a button; a version the registry has, or one that is none, is refused before it is tried; and
    /// what was exported is the registry's, the game's copy given the version.
    /// </summary>
    [Fact]
    public void AGamesPackageIsExportedAsAVersion()
    {
        PackagesViewModel window = Window(out ProjectViewModel project);
        window.Picked = "acme.demo";

        window.BeginExport();
        Assert.Equal("1.2.0", window.ExportVersion);
        Assert.Null(window.ExportProblem);
        Assert.True(window.Export());
        Assert.StartsWith("Exported acme.demo 1.2.0 into the registry", window.Note, StringComparison.Ordinal);
        Assert.Equal(["1.2.0"], Registry.Find("acme.demo")!.Versions.Select(version => version.Version));

        window.BeginExport();
        Assert.Equal("1.2.1", window.ExportVersion);
        window.Bump(PackageBump.Minor);
        Assert.Equal("1.3.0", window.ExportVersion);
        window.Bump(PackageBump.Major);
        Assert.Equal("2.0.0", window.ExportVersion);
        window.ExportVersion = "1.2.0";
        Assert.Equal("The registry has acme.demo 1.2.0 already; a version, once made, stays as it was made", window.ExportProblem);
        Assert.False(window.Export());
        window.ExportVersion = "1.3";
        Assert.Equal("A version is three numbers, major.minor.patch: 1.2.0", window.ExportProblem);
        window.ExportVersion = "1.3.0";
        Assert.True(window.Export());
        Assert.Equal("1.3.0", Assert.Single(project.Packages).Manifest.Version);

        window.Picked = null;
        Assert.Equal("Nothing is picked", window.ExportProblem);
    }

    /// <summary>
    /// A game's package is removed into the trash, what uses it said first, and what the registry
    /// could not give back: a version it has not, or a copy changed since; one the registry has
    /// stays picked, to install again.
    /// </summary>
    [Fact]
    public void AGamesPackageIsRemovedSayingFirstWhatUsesIt()
    {
        Make("game/assets/scenes/level.scene", """{ "assets": [{ "path": "acme.demo://textures/moss.png" }] }""");
        Make("game/scripts/Player.cs", "using Acme.Demo;");
        PackagesViewModel window = Window(out ProjectViewModel project);
        List<string> trashed = [];
        project.PutInTrash = path =>
        {
            trashed.Add(Path.GetFileName(path));
            Directory.Move(path, Path.Combine(_root, $"trash-{trashed.Count}"));
        };
        window.Picked = "acme.demo";
        int changed = 0;
        window.Changed += () => changed++;

        window.BeginRemove();
        Assert.Equal(["assets/scenes/level.scene"], window.RemoveUsers?.Files);
        Assert.Equal(["scripts/Player.cs"], window.RemoveUsers?.Scripts);
        Assert.Equal("The registry has no acme.demo 1.2.0, so nothing can install it again: Export it first to keep it", window.RemoveLoses);

        // Exported, the registry has it as it is; changed, the registry has it as it was.
        window.BeginExport();
        Assert.True(window.Export());
        window.BeginRemove();
        Assert.Null(window.RemoveLoses);
        File.AppendAllText(Path.Combine(Game, "packages", "acme.demo", "assets", "textures", "moss.png"), " grown");
        window.BeginRemove();
        Assert.Equal("It has been changed here since it was installed, and the registry's 1.2.0 has none of the changes", window.RemoveLoses);

        Assert.Equal(0, changed);
        Assert.True(window.Remove());
        Assert.Equal(1, changed);
        Assert.Equal(($"Removed acme.demo 1.2.0, into the {project.TrashName}", false), (window.Note, window.Refused));
        Assert.Equal(["acme.demo"], trashed);
        Assert.Empty(project.Packages);
        Assert.Equal(("acme.demo", false), (window.Picked, window.PickedInstalled));
        Assert.Equal(["acme.demo"], window.Available.Select(row => row.Id));
        Assert.Null(window.RemoveUsers);
    }

    /// <summary>
    /// A package that would not go is said, and is as it was: the trash's own refusal, a file a
    /// program holds - named with the program, where the platform says which - and no trash at all.
    /// </summary>
    [Fact]
    public void APackageThatWouldNotGoIsSaid()
    {
        PackagesViewModel window = Window(out ProjectViewModel project);
        window.Picked = "acme.demo";

        project.PutInTrash = _ => throw new IOException("no trash on this drive");
        Assert.False(window.Remove());
        Assert.Equal(("acme.demo was not removed, and is as it was: no trash on this drive", true), (window.Note, window.Refused));

        if (OperatingSystem.IsWindows())
        {
            project.PutInTrash = path => Directory.Move(path, Path.Combine(_root, "trash"));
            string body = Path.Combine(Game, "packages", "acme.demo", "scripts", "Body.cs");
            List<string> asked = [];
            window.Holders = path =>
            {
                asked.Add(path);
                return ["Paint"];
            };
            using (File.Open(body, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.False(window.Remove());
            }

            Assert.Equal("acme.demo was not removed, and is as it was: Paint has packages/acme.demo/scripts/Body.cs open; close it there, then remove it again", window.Note);
            Assert.Equal([body], asked);
            Assert.Equal("acme.demo", Assert.Single(project.Packages).Manifest.Id);
            Assert.True(File.Exists(Path.Combine(Game, "packages", "acme.demo", "assets", "textures", "moss.png")), "what was deleted is put back");

            window.Holders = null;
            using (File.Open(body, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.False(window.Remove());
            }

            Assert.StartsWith("acme.demo was not removed, and is as it was: packages/acme.demo/scripts/Body.cs would not be let go of (", window.Note, StringComparison.Ordinal);
            Assert.EndsWith("); close what has it open, then remove it again", window.Note, StringComparison.Ordinal);
        }

        project.PutInTrash = null;
        Assert.False(window.Remove());
        Assert.Equal("acme.demo was not removed: nothing here can delete a file", window.Note);
        Assert.Single(project.Packages);
    }

    /// <summary>
    /// A game's package changed since it was installed is marked, what it changed said, and put back
    /// as the registry's, the person's versions in the trash; one as it was, one made here and one
    /// whose version the registry has not cannot be, each saying why; one a program holds a file of
    /// is said with the program, and nothing is put back with no trash.
    /// </summary>
    [Fact]
    public void AChangedPackageIsMarkedAndPutBack()
    {
        Registered("acme.math", "1.0.0");
        PackagesViewModel window = Window(out ProjectViewModel project);
        var trashed = new List<string>();
        project.PutInTrash = path =>
        {
            trashed.Add(Path.GetFileName(path));
            Directory.Move(path, Path.Combine(_root, $"trash-{trashed.Count}"));
        };
        window.Picked = "acme.math";
        Assert.True(window.Install("1.0.0"));
        int changed = 0;
        window.Changed += () => changed++;
        Assert.Equal(["acme.demo", "acme.math"], window.Installed.Select(row => row.Id));
        Assert.Empty(window.ChangedIds);
        Assert.Equal("It is as it was installed", window.RevertProblem);

        string code = Path.Combine(Game, "packages", "acme.math", "scripts", "Code.cs");
        File.WriteAllText(code, "namespace Acme.Math; // mine");
        window.RefreshChanges();
        Assert.Equal(["acme.math"], window.ChangedIds);
        Assert.Equal(["scripts/Code.cs"], window.PickedChanges?.Changed);
        Assert.Null(window.RevertProblem);

        Assert.True(window.Revert());
        Assert.Equal(1, changed);
        Assert.Equal(($"Put acme.math back as the registry's 1.0.0: 1 file, your versions in the {project.TrashName}", false), (window.Note, window.Refused));
        Assert.Equal(["acme.math"], trashed);
        Assert.Equal("namespace Acme.Math;", File.ReadAllText(code));
        Assert.Empty(window.ChangedIds);

        window.Picked = "acme.demo";
        Assert.Null(window.PickedChanges);
        Assert.Equal("It was made here, so it has no original to put back", window.RevertProblem);
        window.Picked = "acme.math";

        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(code, "namespace Acme.Math; // mine again");
            window.RefreshChanges();
            window.Holders = _ => ["Paint"];
            using (File.Open(code, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.False(window.Revert());
            }

            Assert.Equal("acme.math was not put back, and is as it was: Paint has packages/acme.math/scripts/Code.cs open; close it there, then put it back again", window.Note);
            Assert.Equal("namespace Acme.Math; // mine again", File.ReadAllText(code));
        }
        else
        {
            File.WriteAllText(code, "namespace Acme.Math; // mine again");
            window.RefreshChanges();
        }

        project.PutInTrash = null;
        Assert.False(window.Revert());
        Assert.Equal("acme.math was not put back: nothing here can delete a file", window.Note);

        File.Delete(Registry.ArchiveOf("acme.math", "1.0.0"));
        window.Refresh();
        Assert.Equal("The registry has no acme.math 1.0.0 to put it back as", window.RevertProblem);
    }

    /// <summary>
    /// A game's package is changed to another version the registry has, newer or older: what it
    /// changes planned, each file only the version changed ticked and one the person changed too
    /// not, ticked and unticked by file, by folder and all at once, the manifest staying ticked;
    /// what is ticked taken and the rest kept, said; a version the registry has not, said.
    /// </summary>
    [Fact]
    public void AGamesPackageIsChangedToAnotherVersion()
    {
        Registered("acme.math", "1.0.0");
        Make("made/acme.math-1.1.0/package.json", """{ "abyssPackage": 1, "id": "acme.math", "version": "0.0.1" }""");
        Make("made/acme.math-1.1.0/scripts/Code.cs", "namespace Acme.Math; // 1.1");
        Make("made/acme.math-1.1.0/scripts/More.cs", "namespace Acme.Math; // more");
        Registry.Export(Path.Combine(_root, "made", "acme.math-1.1.0"), "1.1.0");
        PackagesViewModel window = Window(out ProjectViewModel project);
        project.PutInTrash = path => Directory.Move(path, Path.Combine(_root, $"trash-{Guid.NewGuid():N}"));
        window.Picked = "acme.math";
        Assert.True(window.Install("1.0.0"));
        Assert.Equal(["1.1.0"], window.UpdateVersions);
        Assert.Equal(["1.1.0", "1.0.0"], window.PickedVersions);
        int changed = 0;
        window.Changed += () => changed++;

        string code = Path.Combine(Game, "packages", "acme.math", "scripts", "Code.cs");
        File.WriteAllText(code, "namespace Acme.Math; // mine");
        window.BeginUpdate("1.1.0");
        Assert.Equal(["package.json", "scripts/Code.cs", "scripts/More.cs"], window.UpdatePlan?.Files.Select(file => file.Path));
        Assert.Equal(["package.json", "scripts/More.cs"], window.Ticked.Order(StringComparer.Ordinal));
        Assert.Null(window.UpdateProblem);
        Assert.True(window.UpdateAsks, "it would take a file the person changed too");

        window.Tick("scripts/", take: true);
        Assert.Equal(3, window.Ticked.Count);
        window.Tick(string.Empty, take: false);
        Assert.Equal(["package.json"], window.Ticked);
        window.Tick("scripts/More.cs", take: true);

        Assert.Equal(0, changed);
        Assert.True(window.Update());
        Assert.Equal(1, changed);
        Assert.Equal(("Updated acme.math 1.0.0 to 1.1.0: 2 files taken, 1 of yours kept", false), (window.Note, window.Refused));
        Assert.Equal("namespace Acme.Math; // mine", File.ReadAllText(code));
        Assert.True(File.Exists(Path.Combine(Game, "packages", "acme.math", "scripts", "More.cs")));
        Assert.Equal("1.1.0", Assert.Single(project.Packages, package => package.Manifest.Id == "acme.math").Manifest.Version);
        Assert.Null(window.UpdatePlan);
        Assert.Equal(["1.0.0"], window.UpdateVersions);
        Assert.Equal(["1.1.0", "1.0.0"], window.PickedVersions);

        window.BeginUpdate("1.0.0");
        window.Tick(string.Empty, take: true);
        Assert.True(window.Update());
        Assert.StartsWith("Went back with acme.math 1.1.0 to 1.0.0: 3 files taken, your versions of 1 in the ", window.Note, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(Game, "packages", "acme.math", "scripts", "More.cs")));

        window.BeginUpdate("1.1.0");
        Assert.False(window.UpdateAsks, "none of what it changes was changed here");

        window.BeginUpdate("9.9.9");
        Assert.Null(window.UpdatePlan);
        Assert.Equal(("acme.math cannot be changed to 9.9.9: the registry has no acme.math 9.9.9", true), (window.Note, window.Refused));
        Assert.Equal("Nothing is being updated", window.UpdateProblem);
        Assert.False(window.UpdateAsks);
    }

    /// <summary>
    /// An update asks nothing where it changes only files left as they were installed, a file of the
    /// person's own that it leaves alone kept; it is theirs to look over where it would leave another
    /// package outside the versions it needs, or cannot be done.
    /// </summary>
    [Fact]
    public void AnUpdateIsLookedOverOnlyWhereItTakesOrBreaksSomething()
    {
        Registered("acme.math", "1.0.0");
        Registered("acme.math", "1.1.0");
        Registered("acme.math", "2.0.0");
        Registered("acme.user", "1.0.0", """ "dependencies": { "acme.math": "^1.0.0" } """);
        PackagesViewModel window = Window(out _);
        window.Picked = "acme.user";
        Assert.True(window.Install("1.0.0"));
        Make("game/packages/acme.math/scripts/Mine.cs", "namespace Acme.Math; // mine");

        // Within every package's range, so it breaks none, but needing one the game has not.
        Registered("acme.math", "1.2.0", """ "dependencies": { "acme.missing": "^1.0.0" } """);

        window.Picked = "acme.math";
        window.BeginUpdate("1.0.0");
        Assert.Equal(["scripts/Mine.cs"], window.UpdatePlan?.Kept);
        Assert.False(window.UpdateAsks, "nothing of the person's taken, nothing broken");

        window.BeginUpdate("2.0.0");
        Assert.Contains("acme.user needs acme.math ^1.0.0, which 2.0.0 is not", window.UpdatePlan!.Warnings);
        Assert.True(window.UpdateAsks, "it would break acme.user");

        window.BeginUpdate("1.2.0");
        Assert.Empty(window.UpdatePlan!.Warnings);
        Assert.NotNull(window.UpdateProblem);
        Assert.True(window.UpdateAsks, "it cannot be done");
    }

    /// <summary>
    /// A package is installed, changed to another version and removed by its id, as an AI agent asks, the window's
    /// pick left as it was: what an install would add is planned with nothing written, what a removal would take is
    /// looked over first, and a change is made only where nothing of it is the person's to look over - each that
    /// would be refused, saying why, and the package left as it was.
    /// </summary>
    [Fact]
    public void APackageIsInstalledChangedAndRemovedByItsId()
    {
        Registered("acme.math", "1.0.0");
        Make("made/acme.math-1.1.0/package.json", """{ "abyssPackage": 1, "id": "acme.math", "version": "0.0.1" }""");
        Make("made/acme.math-1.1.0/scripts/Code.cs", "namespace Acme.Math; // 1.1");
        Registry.Export(Path.Combine(_root, "made", "acme.math-1.1.0"), "1.1.0");
        Registered("acme.math", "2.0.0");
        Registered("acme.user", "1.0.0", """ "dependencies": { "acme.math": "^1.0.0" } """);
        PackagesViewModel window = Window(out ProjectViewModel project);
        project.PutInTrash = path => Directory.Move(path, Path.Combine(_root, $"trash-{Guid.NewGuid():N}"));
        window.Picked = "acme.demo";
        int changed = 0;
        window.Changed += () => changed++;

        Assert.Equal(["acme.math", "acme.user"], window.PlanInstall("acme.user", "1.0.0").Select(each => each.Manifest.Id));
        Assert.Equal(["acme.demo"], project.Packages.Select(package => package.Manifest.Id));
        Assert.True(window.Registered("acme.math", "1.1.0"));
        Assert.False(window.Registered("acme.math", "1.5.0"));
        Assert.False(window.Registered("acme.none", "1.0.0"));

        // What it needs at the newest version that takes.
        Assert.True(window.Install("acme.user", "1.0.0"));
        Assert.Equal(("Installed acme.user 1.0.0, with acme.math", false, "acme.demo", 1), (window.Note, window.Refused, window.Picked, changed));
        Assert.Equal("1.1.0", Assert.Single(project.Packages, package => package.Manifest.Id == "acme.math").Manifest.Version);

        // Within what acme.demo and acme.user need, nothing of the person's taken: changed at once.
        Assert.True(window.Update("acme.math", "1.0.0"));
        Assert.Equal(("Went back with acme.math 1.1.0 to 1.0.0: 2 files taken", false, "acme.demo", 2), (window.Note, window.Refused, window.Picked, changed));

        // Outside it, and over a file of the person's, each is theirs to look over in the window.
        Assert.False(window.Update("acme.math", "2.0.0"));
        Assert.True(window.Refused);
        Assert.Equal(
            "acme.math was not changed to 2.0.0, and is as it was: acme.demo needs acme.math ^1.0.0, which 2.0.0 is not; update it in the Package Manager to look it over",
            window.Note);
        string code = Path.Combine(Game, "packages", "acme.math", "scripts", "Code.cs");
        File.WriteAllText(code, "namespace Acme.Math; // mine");
        Assert.False(window.Update("acme.math", "1.1.0"));
        Assert.Equal(
            "acme.math was not changed to 1.1.0, and is as it was: it would take 1 file changed here too, such as scripts/Code.cs; update it in the Package Manager to look it over",
            window.Note);
        Assert.False(window.Update("acme.math", "9.9.9"));
        Assert.Equal("acme.math cannot be changed to 9.9.9: the registry has no acme.math 9.9.9", window.Note);
        Assert.Equal(("1.0.0", "namespace Acme.Math; // mine", 2), (Assert.Single(project.Packages, package => package.Manifest.Id == "acme.math").Manifest.Version, File.ReadAllText(code), changed));
        Assert.Null(window.UpdatePlan);

        // What uses it, and what the registry could not give back, said before it goes.
        Make("game/scripts/Player.cs", "using Acme.Math;");
        (PackageUsers users, string? loses) = Assert.NotNull(window.LookOverRemoval("acme.math"));
        Assert.Equal(["scripts/Player.cs"], users.Scripts);
        Assert.Equal("It has been changed here since it was installed, and the registry's 1.0.0 has none of the changes", loses);
        Assert.Equal("The registry has no acme.demo 1.2.0, so nothing can install it again: Export it first to keep it", window.LookOverRemoval("acme.demo")?.Loses);
        Assert.Null(window.LookOverRemoval("acme.none"));
        Assert.Null(window.RemoveUsers);

        Assert.True(window.Remove("acme.math"));
        Assert.Equal(($"Removed acme.math 1.0.0, into the {project.TrashName}", "acme.demo", 3), (window.Note, window.Picked, changed));
        Assert.Equal(["acme.demo", "acme.user"], project.Packages.Select(package => package.Manifest.Id));
        Assert.False(window.Remove("acme.math"));
    }

    /// <summary>
    /// Who the editor trusts that signed a version the registry has is said by the trusted key's name, and the
    /// engine's own package at the version the editor carries as the editor's; one nobody trusted signed, or that
    /// the registry has not, is nobody's.
    /// </summary>
    [Fact]
    public void WhoSignedAVersionIsSaidOnlyWhereTheEditorTrustsIt()
    {
        Make("editor/packages/abyss.rocks/package.json", """{ "abyssPackage": 1, "id": "abyss.rocks", "version": "1.1.0" }""");
        Make("editor/packages/abyss.rocks/scripts/Rock.cs", "namespace Abyss.Rocks;");
        Assert.Empty(EnginePackages.Offer(Path.Combine(_root, "editor", "packages"), Registry).Refused);
        Registered("abyss.rocks", "1.0.0");
        Registered("acme.rocks", "1.0.0");
        Registered("acme.rocks", "1.1.0");
        TestSigning.Sign(Registry.ArchiveOf("acme.rocks", "1.1.0"));
        PackagesViewModel window = Window(out _);
        window.EnginePackagesFolder = Path.Combine(_root, "editor", "packages");

        Assert.Equal("abyss.test", window.TrustedSigner("acme.rocks", "1.1.0"));
        Assert.Null(window.TrustedSigner("acme.rocks", "1.0.0"));
        Assert.Equal("the editor", window.TrustedSigner("abyss.rocks", "1.1.0"));
        Assert.Null(window.TrustedSigner("abyss.rocks", "1.0.0"));
        Assert.Null(window.TrustedSigner("acme.rocks", "9.0.0"));

        using var other = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        TestSigning.Sign(Registry.ArchiveOf("acme.rocks", "1.1.0"), other);
        Assert.Null(window.TrustedSigner("acme.rocks", "1.1.0"));
    }

    /// <summary>
    /// A new package is made in the game's packages, its manifest at 0.1.0 with its description and store category, a
    /// README.md and its folders empty, and picked; an id that is none, one the game has, a description the store
    /// would refuse and a category not a package's are refused. Export says what the store would refuse of a package.
    /// </summary>
    [Fact]
    public void ANewPackageIsMadeInTheGamesPackages()
    {
        PackagesViewModel window = Window(out ProjectViewModel project);

        window.NewId = "Acme";
        Assert.Equal("An id is lowercase words joined by dots, its maker's first, each starting with a letter: acme.physics", window.NewProblem);
        window.NewId = "meow";
        Assert.Equal("An id names its maker first, then the package, joined by a dot: yourname.meow", window.NewProblem);
        int changed = 0;
        window.Changed += () => changed++;
        window.NewId = "acme.demo";
        Assert.Equal("The game has a folder packages/acme.demo already", window.NewProblem);
        Assert.False(window.CreatePackage());
        Assert.Equal(0, changed);

        window.NewId = "acme.trees";
        window.NewName = "Acme \"Trees\"";
        window.NewDescription = new string('a', 201);
        Assert.Equal("Its description is 201 characters, and the store takes 200 at most: README.md says the rest", window.NewProblem);
        window.NewDescription = "  Trees, bushes and grass.  ";
        window.NewCategory = "templates/starter";
        Assert.Equal("Its category, templates/starter, is a template's: a package's is any but those of Templates, such as tools/physics", window.NewProblem);
        window.NewCategory = "3d/vegetation";
        Assert.Null(window.NewProblem);
        Assert.True(window.CreatePackage());
        Assert.Equal(1, changed);

        PackageManifest made = Assert.Single(project.Packages, package => package.Manifest.Id == "acme.trees").Manifest;
        Assert.Equal(("Acme \"Trees\"", "0.1.0", "Acme.Trees"), (made.DisplayName, made.Version, made.Namespace));
        Assert.Equal(("Trees, bushes and grass.", "3d/vegetation"), (made.Description, made.Category));
        Assert.Equal("# Acme \"Trees\"\n\nTrees, bushes and grass.\n", File.ReadAllText(Path.Combine(Game, "packages", "acme.trees", "README.md")));
        Assert.StartsWith("^", made.Engine, StringComparison.Ordinal);
        foreach (string top in PackagePath.Folders.Where(top => top is not (PackagePath.Rust or PackagePath.Native or PackagePath.Web or PackagePath.Android or PackagePath.IOS)))
        {
            Assert.True(Directory.Exists(Path.Combine(Game, "packages", "acme.trees", top)), top);
        }

        Assert.False(Directory.Exists(Path.Combine(Game, "packages", "acme.trees", PackagePath.Rust)));
        Assert.False(Directory.Exists(Path.Combine(Game, "packages", "acme.trees", PackagePath.Native)));
        Assert.False(Directory.Exists(Path.Combine(Game, "packages", "acme.trees", PackagePath.Web)));
        Assert.False(Directory.Exists(Path.Combine(Game, "packages", "acme.trees", PackagePath.Android)));
        Assert.False(Directory.Exists(Path.Combine(Game, "packages", "acme.trees", PackagePath.IOS)));

        Assert.Equal(("acme.trees", "Made acme.trees in packages/acme.trees", "", ""), (window.Picked, window.Note, window.NewId, window.NewName));
        Assert.Equal(("", null), (window.NewDescription, window.NewCategory));
        Assert.Contains(window.Installed, row => row.Id == "acme.trees");
        window.BeginExport();
        Assert.Empty(window.ExportStoreProblems);

        // What the store refuses at upload is said when Export opens, which still exports it into the registry.
        string folder = Path.Combine(Game, "packages", "acme.trees");
        File.WriteAllText(Path.Combine(folder, "package.json"), """{ "abyssPackage": 1, "id": "acme.trees", "version": "0.1.0", "description": "Trees.\nAnd grass.", "category": "Nature" }""");
        File.WriteAllText(Path.Combine(folder, "README.md"), new string('a', 64_001));
        Directory.CreateDirectory(Path.Combine(folder, "docs", "shots"));
        File.WriteAllBytes(Path.Combine(folder, "docs", "shots", "grove.png"), [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]);
        File.WriteAllText(Path.Combine(folder, "docs", "notes.txt"), "Not a picture.");
        File.WriteAllText(Path.Combine(folder, "docs", "fake.png"), "Not a picture either.");
        File.WriteAllBytes(Path.Combine(folder, "docs", "large.jpg"), [0xFF, 0xD8, 0xFF, .. new byte[5_000_000]]);
        project.Rescan();
        window.Refresh();
        window.BeginExport();
        Assert.Equal(
            [
                "Its description is more than one line: the store shows one, and README.md says the rest",
                "Its category, Nature, is none of the store's, such as tools/physics or 3d/props",
                "Its README.md is 65 KB, and the store takes 64 KB at most",
                "docs/fake.png is not a PNG, JPEG, WebP or GIF picture: the docs folder holds the pictures README.md shows, and nothing else",
                "docs/notes.txt is not a PNG, JPEG, WebP or GIF picture: the docs folder holds the pictures README.md shows, and nothing else",
                "The pictures in its docs folder are 5.1 MB, and the store takes 5 MB at most",
            ],
            window.ExportStoreProblems);
        Assert.Null(window.ExportProblem);

        File.WriteAllBytes(Path.Combine(folder, "README.md"), [(byte)'#', 0xC3, 0x28]);
        window.BeginExport();
        Assert.Contains("Its README.md is not UTF-8 text, the only text the store reads", window.ExportStoreProblems);
    }

    /// <summary>
    /// A package's file is added to the registry and picked, said to be signed by whom; one no trusted key signed
    /// waits to be added anyway, or kept out; one that is not a package's file is refused, saying why.
    /// </summary>
    [Fact]
    public void APackagesFileIsAddedToTheRegistry()
    {
        Make("sent/acme.rocks/package.json", """{ "abyssPackage": 1, "id": "acme.rocks", "version": "3.0.0" }""");
        string archive = Path.Combine(_root, "sent", "acme.rocks-3.0.0.abypackage");
        PackageArchive.Write(Path.Combine(_root, "sent", "acme.rocks"), archive);
        PackagesViewModel window = Window(out _);

        // Not signed: it waits, and nothing is added until the person says so.
        Assert.False(window.Add(archive));
        Assert.Equal((archive, false, null, false), (window.Unsigned, window.UnsignedHasKey, window.Note, window.Refused));
        Assert.Empty(window.Available);
        window.KeepOut();
        Assert.Null(window.Unsigned);
        Assert.False(window.AddUnsigned(always: false));
        Assert.Null(Registry.Find("acme.rocks"));

        Assert.False(window.Add(archive));
        Assert.True(window.AddUnsigned(always: false));
        Assert.Null(window.Unsigned);
        Assert.Equal(("Added acme.rocks 3.0.0 to the registry", "acme.rocks"), (window.Note, window.Picked));
        Assert.Equal(["acme.rocks"], window.Available.Select(row => row.Id));
        Assert.Equal(("None", true), window.PickedSignature);

        // Signed by the website, it is added at once, in the unsigned one's place, and said to be the website's.
        TestSigning.Sign(archive);
        Assert.True(window.Add(archive));
        Assert.Equal(("abyss.test", false), window.PickedSignature);

        // Signed by a key nobody trusts, it waits as an unsigned one does.
        using var other = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        TestSigning.Sign(archive, other);
        Assert.False(window.Add(archive));
        Assert.Equal((archive, true), (window.Unsigned, window.UnsignedHasKey));

        Make("sent/broken.abypackage", "no zip");
        Assert.False(window.Add(Path.Combine(_root, "sent", "broken.abypackage")));
        Assert.True(window.Refused);
        Assert.StartsWith("broken.abypackage was not added to the registry: it cannot be read as an archive", window.Note, StringComparison.Ordinal);
    }

    /// <summary>
    /// Added anyway with always ticked, the preferences allow unsigned packages from then on: the next is added without
    /// asking and its Signature is no warning, until they no longer allow it. One whose signature does not hold is
    /// a warning still.
    /// </summary>
    [Fact]
    public void AlwaysAllowingUnsignedPackages_AddsTheNextWithoutAsking()
    {
        Make("sent/acme.rocks/package.json", """{ "abyssPackage": 1, "id": "acme.rocks", "version": "3.0.0" }""");
        Make("sent/acme.stones/package.json", """{ "abyssPackage": 1, "id": "acme.stones", "version": "1.0.0" }""");
        string rocks = Path.Combine(_root, "sent", "acme.rocks-3.0.0.abypackage");
        string stones = Path.Combine(_root, "sent", "acme.stones-1.0.0.abypackage");
        PackageArchive.Write(Path.Combine(_root, "sent", "acme.rocks"), rocks);
        PackageArchive.Write(Path.Combine(_root, "sent", "acme.stones"), stones);
        var preferences = new EditorPreferences(Path.Combine(_root, "settings", "editor.json"));
        PackagesViewModel window = Window(out _);
        window.Preferences = () => preferences;

        Assert.False(window.Add(rocks));
        Assert.True(window.AddUnsigned(always: true));
        Assert.True(new EditorPreferences(preferences.File).AllowUnsignedPackages);
        Assert.Equal(("acme.rocks", ("None", false)), (window.Picked, window.PickedSignature));

        Assert.True(window.Add(stones));
        Assert.Null(window.Unsigned);
        Assert.Equal(("acme.stones", ("None", false)), (window.Picked, window.PickedSignature));

        // Edit > Preferences allowing it no longer, the row warns at once and the next waits again.
        preferences.SetAllowUnsignedPackages(false);
        Assert.Equal(("None", true), window.PickedSignature);
        Assert.DoesNotContain("allowUnsignedPackages", File.ReadAllText(preferences.File), StringComparison.Ordinal);
        Assert.False(window.Add(stones));
        Assert.Equal(stones, window.Unsigned);
        window.KeepOut();

        // A signature that does not hold is never allowed away.
        preferences.SetAllowUnsignedPackages(true);
        using (ZipArchive zip = ZipFile.Open(Registry.ArchiveOf("acme.stones", "1.0.0"), ZipArchiveMode.Update))
        using (var write = new StreamWriter(zip.CreateEntry(PackageSignature.FileName).Open()))
        {
            write.Write(TestSigning.Json(TestSigning.IdOf(TestSigning.Key), Convert.ToBase64String(new byte[64])));
        }

        window.Refresh();
        Assert.Equal(("Does not hold", true), window.PickedSignature);
    }

    /// <summary>
    /// The engine's own package, unsigned as the editor offers what it carries, is said to come with the editor at the
    /// version it carries; at another, or one not the engine's, it is unsigned, as any other.
    /// </summary>
    [Fact]
    public void TheEnginesOwnPackagesComeWithTheEditor()
    {
        Make("editor/packages/abyss.rocks/package.json", """{ "abyssPackage": 1, "id": "abyss.rocks", "version": "1.1.0" }""");
        Make("editor/packages/abyss.rocks/scripts/Rock.cs", "namespace Abyss.Rocks;");
        Assert.Empty(EnginePackages.Offer(Path.Combine(_root, "editor", "packages"), Registry).Refused);
        Registered("abyss.rocks", "1.0.0");
        Registered("acme.rocks", "1.1.0");
        PackagesViewModel window = Window(out _);
        window.EnginePackagesFolder = Path.Combine(_root, "editor", "packages");

        window.Picked = "abyss.rocks";
        Assert.Equal(("Comes with the editor", false), window.PickedSignature);
        window.Picked = "acme.rocks";
        Assert.Equal(("None", true), window.PickedSignature);

        File.WriteAllText(Path.Combine(_root, "editor", "packages", "abyss.rocks", "package.json"), """{ "abyssPackage": 1, "id": "abyss.rocks", "version": "1.2.0" }""");
        window.Picked = "abyss.rocks";
        Assert.Equal(("None", true), window.PickedSignature);
    }

    /// <summary>
    /// The registry is where the preferences say, the person's own where they say nowhere; what is set
    /// is written at once and read back, and a file that cannot be read is as one that says nothing.
    /// </summary>
    [Fact]
    public void ThePreferencesSayWhereTheRegistryIs()
    {
        string file = Path.Combine(_root, "settings", "editor.json");
        var preferences = new EditorPreferences(file);
        Assert.Null(preferences.RegistryFolder);
        Assert.Equal(PackageRegistry.DefaultFolder, preferences.Registry);
        Assert.EndsWith(Path.Combine("AbyssEngine", "Registry"), PackageRegistry.DefaultFolder, StringComparison.Ordinal);

        string shared = Path.Combine(_root, "team", "registry");
        preferences.SetRegistryFolder(shared);
        Assert.Equal(shared, new EditorPreferences(file).Registry);
        Assert.Contains("\"registry\"", File.ReadAllText(file), StringComparison.Ordinal);

        preferences.SetRegistryFolder(null);
        Assert.Equal(PackageRegistry.DefaultFolder, new EditorPreferences(file).Registry);
        Assert.DoesNotContain("\"registry\"", File.ReadAllText(file), StringComparison.Ordinal);

        File.WriteAllText(file, "{ nope");
        Assert.Null(new EditorPreferences(file).RegistryFolder);

        // The editor's window reads the registry its preferences name, and whether they allow unsigned packages.
        var editor = new EditorViewModel(new Immediately()) { Preferences = new EditorPreferences(file) };
        editor.Preferences.SetRegistryFolder(shared);
        Assert.Equal(shared, editor.Packages.RegistryFolder);
        Assert.False(editor.Packages.AllowsUnsigned);
        editor.Preferences.SetAllowUnsignedPackages(true);
        Assert.True(editor.Packages.AllowsUnsigned);

        File.WriteAllText(file, """{ "abyssEditor": 1, "allowUnsignedPackages": "yes" }""");
        Assert.False(new EditorPreferences(file).AllowUnsignedPackages);
    }

    /// <summary>An engine thread that is this one, with no world: nothing here posts work to one.</summary>
    private sealed class Immediately : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }

    /// <summary>
    /// The Package Manager keeps settings/packages.json: a package the game has that it does not list
    /// listed as the window reads them, one made here listed as the project's, one exported at its new
    /// version; one listed and missing shown, and taken off the list; and one listed at another version
    /// than its copy, said.
    /// </summary>
    [Fact]
    public void ThePackageManagerKeepsTheGamesList()
    {
        // A package of the id about to be made is in the registry already: made here, it is still the project's.
        Registered("acme.made", "1.0.0");
        PackagesViewModel window = Window(out _);
        Assert.Equal(new ListedPackage("acme.demo", "1.2.0", PackageSource.Project), PackageList.Read(Game)["acme.demo"]);

        window.NewId = "acme.made";
        Assert.True(window.CreatePackage());
        Assert.Equal(new ListedPackage("acme.made", "0.1.0", PackageSource.Project), PackageList.Read(Game)["acme.made"]);

        window.Picked = "acme.made";
        window.ExportVersion = "0.2.0";
        Assert.True(window.Export());
        Assert.Equal(new ListedPackage("acme.made", "0.2.0", PackageSource.Project), PackageList.Read(Game)["acme.made"]);
        Assert.Null(window.ListedVersion);

        PackageList.Note(Game, "acme.gone", "3.0.0", PackageSource.Assets);
        window.Refresh();
        Assert.Equal(["acme.gone"], window.Missing.Select(listed => listed.Id));
        window.Picked = "acme.gone";
        Assert.True(window.PickedMissing);
        Assert.True(window.Forget());
        Assert.Equal(("Took acme.gone 3.0.0 off settings/packages.json", false), (window.Note, window.Refused));
        Assert.False(PackageList.Read(Game).ContainsKey("acme.gone"));
        Assert.Empty(window.Missing);
        Assert.False(window.Forget());

        PackageList.Note(Game, "acme.made", "0.9.0", PackageSource.Project);
        window.Refresh();
        window.Picked = "acme.made";
        Assert.Equal("0.9.0", window.ListedVersion);
        window.Picked = "acme.demo";
        Assert.Null(window.ListedVersion);
    }

    /// <summary>A list that cannot be read stops making and exporting a package before anything is done, saying so.</summary>
    [Fact]
    public void AListThatCannotBeReadStopsMakingAndExporting()
    {
        PackagesViewModel window = Window(out _);
        File.WriteAllText(PackageList.FileIn(Game), "{ broken");

        window.NewId = "acme.made";
        Assert.False(window.CreatePackage());
        Assert.StartsWith("acme.made was not made: settings/packages.json is not JSON", window.Note, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(Game, "packages", "acme.made")));

        window.Picked = "acme.demo";
        window.ExportVersion = "1.3.0";
        Assert.False(window.Export());
        Assert.StartsWith("acme.demo was not exported: settings/packages.json is not JSON", window.Note, StringComparison.Ordinal);
        Assert.Empty(Registry.Packages());
    }

    /// <summary>
    /// abyss. names the engine's own packages, which git may leave out as every build puts them back:
    /// New Package and Export refuse it, so nothing of the person's is taken for one.
    /// </summary>
    [Fact]
    public void TheEnginesNameIsNotThePersons()
    {
        Registered("abyss.rocks", "1.0.0");
        PackagesViewModel window = Window(out _);

        window.NewId = "abyss.boats";
        Assert.Equal("abyss. names the engine's own packages, which git may leave out as every build puts them back: name it yours, yourname.boats", window.NewProblem);
        Assert.False(window.CreatePackage());
        Assert.False(Directory.Exists(Path.Combine(Game, "packages", "abyss.boats")));
        window.NewId = "abyssal.boats";
        Assert.Null(window.NewProblem);

        window.Picked = "abyss.rocks";
        Assert.True(window.Install("1.0.0"));
        window.ExportVersion = "1.0.1";
        Assert.Equal("The engine's own packages come with the engine; a copy changed here stays in the game, kept in git", window.ExportProblem);
        Assert.False(window.Export());
    }

    /// <summary>
    /// Each source lists what it has: In Project the game's packages by where each came from, as the
    /// list says; Updates those the registry has a newer version of; the Abyss Registry every engine
    /// package and My Assets every other, each at its newest, those the game has marked with its version.
    /// </summary>
    [Fact]
    public void EachSourceListsWhatItHas()
    {
        Registered("abyss.math", "1.0.0");
        Registered("abyss.math", "1.1.0");
        Registered("abyss.trees", "1.0.0");
        Registered("acme.rocks", "1.0.0");
        PackagesViewModel window = Window(out _);
        window.Picked = "abyss.math";
        Assert.True(window.Install("1.0.0"));
        window.Picked = "acme.rocks";
        Assert.True(window.Install("1.0.0"));

        Assert.Equal(
            [("Abyss Registry", ["abyss.math"]), ("My Assets", ["acme.rocks"]), ("Made Here", ["acme.demo"])],
            window.Groups.Select(group => (group.Heading, group.Rows.Select(row => row.Id).ToArray())));
        Assert.Equal([("abyss.math", "1.1.0")], window.Updates.Select(row => (row.Id, row.Newer)));
        Assert.Equal(
            [("abyss.math", "1.1.0", true, "1.0.0"), ("abyss.trees", "1.0.0", false, null)],
            window.AbyssRegistry.Select(row => (row.Id, row.Version, row.Installed, row.Has)));
        Assert.Equal([("acme.rocks", "1.0.0", true, "1.0.0")], window.MyAssets.Select(row => (row.Id, row.Version, row.Installed, row.Has)));

        // Grouped as the list says it came, whatever it would be worked out as.
        PackageList.Note(Game, "acme.rocks", "1.0.0", PackageSource.Project);
        window.Refresh();
        Assert.Equal(["Abyss Registry", "Made Here"], window.Groups.Select(group => group.Heading));
        Assert.Equal(["acme.demo", "acme.rocks"], window.Groups[1].Rows.Select(row => row.Id));
        Assert.Equal(PackageView.InProject, window.View);
    }
}
