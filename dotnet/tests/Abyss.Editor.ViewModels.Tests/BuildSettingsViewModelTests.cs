using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// File ▸ Build Settings: the scenes in a game's build, read from <c>settings/build.json</c> and
/// written back at every change — ticked, moved, taken out, dropped in, the open ones added — and
/// Build and Build And Run, into the game's own <c>builds/win64</c>, with how a build went.
/// </summary>
public sealed class BuildSettingsViewModelTests : IDisposable
{
    private static readonly AssetGuid Moons = AssetGuid.Parse("0f1e2d3c4b5a69788796a5b4c3d2e1f0");

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-build-settings-vm-{Guid.NewGuid():N}", "Orbiting");
    private readonly List<World> _worlds = [];

    public BuildSettingsViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "scenes"));
        Directory.CreateDirectory(Path.Combine(Assets, "levels"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        Scene("scenes/orbit.scene");
        Scene("levels/moons.scene");
        File.WriteAllText(Path.Combine(Assets, "levels", "moons.scene" + AssetDatabase.Sidecar), $$"""{ "version": 2, "guid": "{{Moons}}" }""");
        Scene("scenes/swarm.scene");
        Scene("scenes/extra.scene");
        File.WriteAllText(Path.Combine(Assets, "notes.txt"), "not a scene");

        // The moons were put in the build before they were moved into levels; the gone one is nowhere.
        new BuildSettings
        {
            Product = "Orbit",
            Width = 1920,
            Height = 1080,
            Scenes =
            {
                new BuildScene("scenes/orbit.scene", AssetGuid.None),
                new BuildScene("scenes/moons.scene", Moons),
                new BuildScene("scenes/gone.scene", AssetGuid.None, Enabled: false),
            },
        }.Write(_game);
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private void Scene(string path) =>
        File.WriteAllText(Path.Combine(Assets, path), """{ "abyssScene": 9, "entities": [ { "id": 1, "name": "Lone", "transform": {} } ] }""");

    private EditorViewModel Editor(bool game = true)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        if (game)
        {
            editor.Build.Publisher = new Publisher();
        }

        // Built for Windows, and shown so, whatever the tests run on.
        editor.Build.Platform = GamePlatform.Windows;
        editor.BuildSettings.Platform = GamePlatform.Windows;
        editor.BuildSettings.Reload();
        return editor;
    }

    private BuildSettings Written => BuildSettings.Read(_game);

    /// <summary>
    /// Opened, the window lists the build's scenes in its order: each where it is now — the moons
    /// found by their identity where they were moved — numbered among those ticked, and one that is
    /// nowhere said to be.
    /// </summary>
    [Fact]
    public void TheScenesAreListedWhereTheyAreNow()
    {
        BuildSettingsViewModel build = Editor().BuildSettings;

        Assert.Equal(
            [
                new BuildSceneRow("scenes/orbit.scene", AssetGuid.None, true, 0, false),
                new BuildSceneRow("levels/moons.scene", Moons, true, 1, false),
                new BuildSceneRow("scenes/gone.scene", AssetGuid.None, false, null, true),
            ],
            build.Scenes);
        Assert.Null(build.Problem);
        Assert.Equal("builds/win64", build.Destination);
    }

    /// <summary>
    /// Each change is written at once — a tick, a move, a removal — every scene where it is now and
    /// with its identity, and the game's name and window kept as the file had them.
    /// </summary>
    [Fact]
    public void EachChangeIsWrittenAndTheRestKept()
    {
        BuildSettingsViewModel build = Editor().BuildSettings;

        build.Toggle(0);
        Assert.Equal([false, true, false], Written.Scenes.Select(scene => scene.Enabled));
        Assert.Equal([null, 0, null], build.Scenes.Select(scene => scene.Index));

        build.Move(1, 0);
        Assert.Equal(["levels/moons.scene", "scenes/orbit.scene", "scenes/gone.scene"], Written.Scenes.Select(scene => scene.Path));
        Assert.Equal(0, build.Picked);

        build.Move(0, 3);
        Assert.Equal(["scenes/orbit.scene", "scenes/gone.scene", "levels/moons.scene"], Written.Scenes.Select(scene => scene.Path));

        build.Remove(1);
        BuildSettings written = Written;
        Assert.Equal(["scenes/orbit.scene", "levels/moons.scene"], written.Scenes.Select(scene => scene.Path));
        Assert.Equal(("Orbit", 1920, 1080), (written.Product, written.Width, written.Height));
        Assert.True(written.Scenes.TrueForAll(scene => scene.Guid.Known));

        // What names nothing in the list does nothing.
        build.Toggle(7);
        build.Move(0, 0);
        build.Remove(-1);
        build.Remove(9);
        Assert.Equal(2, Written.Scenes.Count);
    }

    /// <summary>
    /// Scenes come in ticked where they were dropped, or last: as a path under the assets or a whole
    /// path inside them, a scene only, and none the list holds already — by its path or its identity.
    /// </summary>
    [Fact]
    public void ScenesAreAddedWhereTheyAreDropped()
    {
        BuildSettingsViewModel build = Editor().BuildSettings;

        int added = build.Add(["scenes/swarm.scene", "notes.txt", "scenes/extra.scene", "levels/moons.scene", "scenes/orbit.scene"], at: 1);
        Assert.Equal(2, added);
        Assert.Equal(["scenes/orbit.scene", "scenes/swarm.scene", "scenes/extra.scene", "levels/moons.scene", "scenes/gone.scene"], build.Scenes.Select(scene => scene.Path));
        Assert.Equal([0, 1, 2, 3], build.Scenes.Take(4).Select(scene => scene.Index));

        build.Remove(1);
        Assert.Equal(1, build.Add([Path.Combine(Assets, "scenes", "swarm.scene"), Path.Combine(_game, "elsewhere.scene")]));
        Assert.Equal("scenes/swarm.scene", build.Scenes[^1].Path);
        Assert.Equal(5, Written.Scenes.Count);
    }

    /// <summary>Settings that cannot be read are said, and left as they are: no change is written over them.</summary>
    [Fact]
    public void UnreadableSettingsAreLeftAlone()
    {
        File.WriteAllText(BuildSettings.FileIn(_game), "{ \"abyssBuild\": 9 }");
        BuildSettingsViewModel build = Editor().BuildSettings;

        Assert.Contains("could not be read", build.Problem, StringComparison.Ordinal);
        build.Add(["scenes/orbit.scene"]);
        Assert.Equal("{ \"abyssBuild\": 9 }", File.ReadAllText(BuildSettings.FileIn(_game)));
    }

    /// <summary>
    /// Build builds into the game's own builds/win64, making builds and a .gitignore there that keeps
    /// it out of version control, and says how it went; it can be started again once it is done.
    /// </summary>
    [Fact]
    public void BuildGoesIntoTheGamesOwnBuildsFolder()
    {
        EditorViewModel editor = Editor();
        BuildSettingsViewModel build = editor.BuildSettings;
        Assert.True(build.CanBuild);
        Assert.Null(build.Working);

        build.Build(andRun: false);
        Assert.False(build.CanBuild);
        Assert.Equal("Building pack · waiting for imports", build.Working);
        Assert.Equal(0f, build.Fraction);

        Finish(editor);

        Assert.True(build.CanBuild);
        Assert.True(build.Succeeded);
        Assert.Matches(@"^Built builds/win64/Orbit\.exe in 0:\d\d$", build.Outcome);
        Assert.True(editor.Build.Last!.Took > TimeSpan.Zero);
        Assert.True(File.Exists(Path.Combine(_game, "builds", "win64", Pack.Main)));
        Assert.Equal("# What the editor builds, made again by building.\n*\n", File.ReadAllText(Path.Combine(_game, "builds", ".gitignore")));
    }

    /// <summary>Build And Run starts the game once it is built, and only then; a build that fails says why, and starts nothing.</summary>
    [Fact]
    public void BuildAndRunStartsTheGameOnceItIsBuilt()
    {
        EditorViewModel editor = Editor();
        BuildSettingsViewModel build = editor.BuildSettings;
        List<string> started = [];
        build.RunRequested += built => started.Add(built.Executable!);

        build.Build(andRun: true);
        Assert.Empty(started);
        Finish(editor);
        Assert.Equal([Path.Combine(_game, "builds", "win64", "Orbit.exe")], started);

        // A build started elsewhere — the command line's — after it starts nothing.
        editor.Build.StartDefault();
        Finish(editor);
        Assert.Single(started);

        build.Build(andRun: false);
        Finish(editor);
        Assert.Single(started);

        editor.Build.Publisher = new Publisher { Refusal = "the linker said no" };
        build.Build(andRun: true);
        Finish(editor);
        Assert.Single(started);
        Assert.False(build.Succeeded);
        Assert.Equal("Not built: the linker said no", build.Outcome);

        // A build that has more to say says how much, which the Logs say whole.
        editor.Build.Publisher = new Publisher { Said = ["Acme.Fast 1.0.0, a NuGet package the game uses, may not work in the built game"] };
        build.Build(andRun: false);
        Finish(editor);
        Assert.Matches(@"^Built builds/win64/Orbit\.exe in 0:\d\d · a note in the Logs$", build.Outcome);
        editor.Build.Publisher = new Publisher { Said = ["one", "two"] };
        build.Build(andRun: false);
        Finish(editor);
        Assert.EndsWith(" · 2 notes in the Logs", build.Outcome, StringComparison.Ordinal);
    }

    /// <summary>
    /// A platform picked that the editor does not build for is shown, not built: Build starts nothing,
    /// and it says where it is built — each desktop's but the editor's own, which says nothing.
    /// </summary>
    [Fact]
    public void AnotherPlatformPickedIsShownNotBuilt()
    {
        EditorViewModel editor = Editor();
        BuildSettingsViewModel build = editor.BuildSettings;
        Assert.True(build.CanBuild);

        build.Platform = GamePlatform.Desktop.First(platform => platform != editor.Build.Platform && !platform.Builds);
        Assert.False(build.CanBuild);
        build.Build(andRun: false);
        Assert.False(editor.Build.Busy);
        Assert.Equal(GamePlatform.Windows, editor.Build.Platform);

        Assert.All(GamePlatform.Desktop, platform => Assert.Equal(platform == GamePlatform.Host, platform.WhyNot is null));
        GamePlatform elsewhere = GamePlatform.Desktop.First(platform => platform != GamePlatform.Host);
        Assert.Equal($"Building for {elsewhere.Name} needs the editor running on {elsewhere.Where}", elsewhere.WhyNot);
        Assert.Equal(("a Mac", "Linux", "Windows"), (GamePlatform.Mac.Where, GamePlatform.Linux.Where, GamePlatform.Windows.Where));
    }

    /// <summary>
    /// iOS is built on a Mac alone, into <c>builds/ios</c>, an app installed on a device, with a phone's
    /// shaders and its own tab's ASTC textures; picked on a Mac without Xcode, it is not built and says
    /// what is missing, nor is anything asked of Xcode while another platform is shown. Run On and
    /// App Store are written into the game's Build Settings at once.
    /// </summary>
    [Fact]
    public void IOSIsBuiltOnAMacWithXcode()
    {
        GamePlatform ios = GamePlatform.IOS;
        Assert.Equal(("iOS", "ios", "a Mac"), (ios.Name, ios.Folder, ios.Where));
        Assert.Equal(GamePlatform.Host == GamePlatform.Mac, ios.Builds);
        Assert.True(ios.OnDevice);
        Assert.False(ios.Bundled);
        Assert.Equal([ShaderTarget.Mobile], ios.Shaders);
        Assert.Equal(TexturePlatform.IOS, ios.Textures);
        Assert.Equal(Path.Combine("builds", "ios", "Orbit.app"), ios.Built(Path.Combine("builds", "ios"), "Orbit"));
        Assert.Same(ios, GamePlatform.Named("ios"));
        Assert.Same(ios, GamePlatform.Named("iOS"));

        EditorViewModel editor = Editor();
        BuildSettingsViewModel build = editor.BuildSettings;
        int asked = 0;
        build.IOSToolsMissing = () =>
        {
            asked++;
            return ["Xcode, from the App Store, with its iOS platform (Xcode > Settings > Components)"];
        };
        Assert.Empty(build.IOSMissing);
        Assert.Equal(0, asked);

        build.Platform = ios;
        Assert.Equal(ios.Builds ? 1 : 0, build.IOSMissing.Count);
        Assert.False(build.CanBuild);
        build.Build(andRun: false);
        Assert.False(editor.Build.Busy);
        Assert.Equal($"{GameBuilder.BuildsFolder}/ios", build.Destination);

        Assert.Equal((false, false), (build.IOSDevice, build.IOSAppStore));
        build.IOSDevice = true;
        build.IOSAppStore = true;
        build.IOSUpload = true;
        BuildSettings written = BuildSettings.Read(editor.Project.Home);
        Assert.Equal((true, true, true), (written.IOSDevice, written.IOSAppStore, written.IOSUpload));
    }

    /// <summary>
    /// The web picked on a computer without Web Build Support is not built until it is installed:
    /// Install says how far it has come, and once it has, Build builds the game's page into
    /// <c>builds/web</c>, and Build for the editor's desktop again after builds its executable.
    /// Not on a Mac, which builds no web game.
    /// </summary>
    [Fact]
    public void TheWebIsBuiltOnceWebBuildSupportIsInstalled()
    {
        if (!GamePlatform.Web.Builds)
        {
            return;
        }

        EditorViewModel editor = Editor();
        BuildSettingsViewModel build = editor.BuildSettings;
        bool installed = false;
        using var release = new ManualResetEventSlim();
        build.WebBuildSupportInstalled = () => installed;
        build.WebBuildSupportInstaller = (progress, stop) => Task.Run(() =>
        {
            progress.Report(new WebBuildSupportProgress("Downloading the WASI SDK · 12 of 510 MB", 0.02f));
            release.Wait(stop);
            installed = true;
        }, stop);

        build.Platform = GamePlatform.Web;
        Assert.True(build.NeedsWebBuildSupport);
        Assert.False(build.CanBuild);
        build.Build(andRun: false);
        Assert.False(editor.Build.Busy);

        build.InstallWebBuildSupport();
        Assert.True(build.InstallingWebBuildSupport);
        SpinWait.SpinUntil(() => build.WebBuildSupportProgress?.Fraction > 0f, TimeSpan.FromSeconds(10));
        Assert.Equal("Downloading the WASI SDK · 12 of 510 MB", build.WebBuildSupportProgress?.Doing);
        release.Set();
        build.Finish();
        Assert.False(build.InstallingWebBuildSupport);
        Assert.Null(build.WebBuildSupportProblem);
        Assert.False(build.NeedsWebBuildSupport);

        Assert.Equal("builds/web", build.Destination);
        build.Build(andRun: false);
        Finish(editor);
        Assert.True(build.Succeeded, build.Outcome);
        Assert.Equal(Path.Combine(_game, "builds", "web", "index.html"), editor.Build.Last?.Executable);

        // The executable as this test's publisher names it, in the folder of the system the editor runs on.
        build.Platform = GamePlatform.Host;
        build.Build(andRun: false);
        Finish(editor);
        Assert.Equal(Path.Combine(_game, "builds", GamePlatform.Host.Folder, "Orbit.exe"), editor.Build.Last?.Executable);
    }

    /// <summary>
    /// Install Android Build Support shows Google's SDK license first where it installs the SDK, read
    /// once, and installs nothing until it is accepted — which waits for its text — then installs with
    /// it accepted; Cancel closes it. Where the SDK is here already, it installs at once, no license
    /// asked.
    /// </summary>
    [Fact]
    public void TheAndroidSdkIsInstalledOnceItsLicenseIsAccepted()
    {
        BuildSettingsViewModel build = Editor().BuildSettings;
        var license = new TaskCompletionSource<string>();
        int read = 0;
        List<bool> installs = [];
        build.AndroidPlanner = () => new AndroidInstallPlan(false, true, true, []);
        build.AndroidLicenseReader = _ =>
        {
            read++;
            return license.Task;
        };
        build.AndroidBuildSupportInstaller = (accepted, _, _) =>
        {
            installs.Add(accepted);
            return Task.CompletedTask;
        };
        build.Platform = GamePlatform.Android;
        Assert.True(build.NeedsAndroidBuildSupport);

        build.InstallAndroidBuildSupport();
        Assert.True(build.AndroidLicenseShown);
        Assert.Null(build.AndroidLicense);
        build.AcceptAndroidLicense();
        Assert.True(build.AndroidLicenseShown);
        Assert.False(build.InstallingAndroidBuildSupport);

        build.DeclineAndroidLicense();
        Assert.False(build.AndroidLicenseShown);
        build.InstallAndroidBuildSupport();
        Assert.True(build.AndroidLicenseShown);
        Assert.Equal(1, read);

        license.SetResult("The terms.");
        Assert.Equal("The terms.", build.AndroidLicense);
        build.AcceptAndroidLicense();
        Assert.False(build.AndroidLicenseShown);
        build.Finish();
        Assert.Equal([true], installs);

        BuildSettingsViewModel there = Editor().BuildSettings;
        List<bool> again = [];
        there.AndroidPlanner = () => new AndroidInstallPlan(false, false, true, []);
        there.AndroidLicenseReader = _ => throw new InvalidOperationException("no license is read where the SDK is here");
        there.AndroidBuildSupportInstaller = (accepted, _, _) =>
        {
            again.Add(accepted);
            return Task.CompletedTask;
        };
        there.Platform = GamePlatform.Android;
        there.InstallAndroidBuildSupport();
        Assert.False(there.AndroidLicenseShown);
        there.Finish();
        Assert.Equal([false], again);
    }

    /// <summary>An Install Web Build Support that fails says why, and leaves Build waiting for one that does not.</summary>
    [Fact]
    public void AnInstallThatFailsSaysWhy()
    {
        EditorViewModel editor = Editor();
        BuildSettingsViewModel build = editor.BuildSettings;
        build.WebBuildSupportInstalled = () => false;
        build.WebBuildSupportInstaller = (_, _) => Task.FromException(new InvalidDataException("the WASI SDK downloaded is not the archive released"));
        build.Platform = GamePlatform.Web;

        build.InstallWebBuildSupport();
        build.Finish();

        Assert.Equal("the WASI SDK downloaded is not the archive released", build.WebBuildSupportProblem);
        Assert.True(build.NeedsWebBuildSupport);
        Assert.False(build.CanBuild);
    }

    /// <summary>With no game open nothing is built; Show in Explorer shows the folder, and the game once it is built.</summary>
    [Fact]
    public void NothingIsBuiltWithNoGameAndTheFolderIsShown()
    {
        EditorViewModel none = Editor(game: false);
        Assert.False(none.BuildSettings.HasGame);
        Assert.False(none.BuildSettings.CanBuild);
        none.BuildSettings.Build(andRun: false);
        Assert.False(none.Build.Busy);

        EditorViewModel editor = Editor();
        List<string> shown = [];
        editor.BuildSettings.RevealRequested += shown.Add;
        editor.BuildSettings.Reveal();
        editor.BuildSettings.Build(andRun: false);
        Finish(editor);
        editor.BuildSettings.Reveal();

        Assert.Equal([Path.Combine(_game, "builds", "win64"), Path.Combine(_game, "builds", "win64", "Orbit.exe")], shown);
    }

    private static void Finish(EditorViewModel editor)
    {
        editor.Textures.Finish();
        editor.Models.Finish();
        editor.Show();
        editor.Build.Finish();
    }

    /// <summary>What a game's project would do, without compiling anything: writes the executable, or refuses.</summary>
    private sealed class Publisher : IPlayerPublisher
    {
        public string? Refusal { get; init; }

        /// <summary>What it says beside a game it built.</summary>
        public IReadOnlyList<string> Said { get; init; } = [];

        public PlayerPublished Publish(string folder, string name, string? resources, CancellationToken stop)
        {
            if (Refusal is { } refused)
            {
                return new PlayerPublished(null, [refused], TimeSpan.Zero);
            }

            string executable = Path.Combine(folder, name + ".exe");
            File.WriteAllText(executable, "a game");
            return new PlayerPublished(executable, [], TimeSpan.FromSeconds(1)) { Notes = Said };
        }

        public PlayerPublished PublishForWeb(string folder, string name, WebPageChoice choice, CancellationToken stop)
        {
            if (Refusal is { } refused)
            {
                return new PlayerPublished(null, [refused], TimeSpan.Zero);
            }

            string page = Path.Combine(folder, "index.html");
            File.WriteAllText(page, "a game's page");
            return new PlayerPublished(page, [], TimeSpan.FromSeconds(1)) { Notes = Said };
        }
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
