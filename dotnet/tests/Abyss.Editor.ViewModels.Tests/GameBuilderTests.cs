using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game built into a folder: its pack first, then the executable beside it, named after the game -
/// stopped where the pack was not made, said where the executable was not, and nothing built with no
/// game open.
/// </summary>
/// <remarks>
/// The executable is made by a stand-in for the game's project here: compiling a real one takes
/// minutes, and is what <c>Abyss.Editor.App --build</c> does by hand.
/// </remarks>
[Trait("Category", "Build")]
public sealed class GameBuilderTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-game-builder-{Guid.NewGuid():N}", "Orbiting");
    private readonly List<World> _worlds = [];

    public GameBuilderTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "scenes"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.WriteAllText(Path.Combine(Assets, "scenes", "level.scene"), """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Lone", "transform": {} } ] }""");
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(_game);
        new PlayerSettings { Product = "Orbit: the game" }.Write(_game);
    }

    private string Assets => Path.Combine(_game, "assets");

    private static string Logo(int size, [System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "assets", "icons", "logo", $"abyss_{size}.png"));

    private string Output => Path.Combine(Path.GetDirectoryName(_game)!, "build");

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

    private EditorViewModel Editor()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);

        // Built for Windows, whatever the tests run on, but where a test says another platform; told
        // nothing by the environment the tests run in.
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Windows);
        editor.Build.Environment = static _ => null;
        return editor;
    }

    /// <summary>Lets the imports land, then the pack, then the executable.</summary>
    private static GameBuilt Built(EditorViewModel editor)
    {
        editor.Textures.Finish();
        editor.Models.Finish();
        editor.Show();
        editor.Build.Finish();
        return Assert.IsType<GameBuilt>(editor.Build.Last);
    }

    /// <summary>
    /// Built, a folder holds the game's pack and, beside it, the executable the game's project made,
    /// named after what its settings call it, with what a file name cannot hold taken out; the status
    /// bar says so while the executable is made, and the log when it is.
    /// </summary>
    [Fact]
    public void AGameIsBuiltIntoItsPackAndItsExecutable()
    {
        LogReader reader = LogReader.FromNow();
        EditorViewModel editor = Editor();
        var publisher = new Publisher { BuiltWith = [EngineModules.Gamepads, EngineModules.Ui] };
        editor.Build.Publisher = publisher;
        GameBuilt? told = null;
        editor.Build.Built += built => told = built;

        editor.Build.Start(Output);
        Assert.True(editor.Build.Busy);

        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded);
        Assert.Same(built, told);
        Assert.False(editor.Build.Busy);
        Assert.Null(editor.Build.Status);
        Assert.Equal(Path.GetFullPath(Output), built.Folder);
        Assert.Equal(("Orbit the game", Path.GetFullPath(Output)), (publisher.Name, publisher.Folder));
        Assert.Equal(Path.Combine(Path.GetFullPath(Output), "Orbit the game.exe"), built.Executable);
        Assert.True(File.Exists(Path.Combine(Output, Pack.Main)));
        using (Pack pack = Pack.Open(Path.Combine(Output, Pack.Main)))
        {
            Assert.Equal(PackEntryKind.Settings, pack.Find(BuildSettings.PathName).Kind);
        }

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "build" && entry.Message == $"built {built.Executable}, and its pack beside it");

        // And which of the engine's modules its build says it has, and which it was built without.
        Assert.Equal([EngineModules.Gamepads, EngineModules.Ui], built.Modules);
        Assert.Contains(said, entry => entry.Source == "build" && entry.Message == "Orbit the game's executable has the engine's modules gamepads and ui, and is built without audio, 3d, clouds and video, as nothing in it uses them");
    }

    /// <summary>
    /// A build takes its profile's packages: two of one exclusive kind stop it before anything is compiled,
    /// naming both; put into the builds of profiles of their own, it goes on, the game's project told which it
    /// leaves out, the symbols it compiles with, and the engine's modules found in what it packs.
    /// </summary>
    [Fact]
    public void ABuildTakesItsProfilesPackages()
    {
        EditorViewModel editor = Editor();
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        foreach (string store in (string[])["acme.itch", "acme.steam"])
        {
            Directory.CreateDirectory(Path.Combine(_game, "packages", store));
            File.WriteAllText(Path.Combine(_game, "packages", store, "package.json"), $$"""{ "abyssPackage": 1, "id": "{{store}}", "version": "1.0.0", "exclusive": "purchases-store" }""");
        }

        editor.Build.Profile = new BuildProfile("windows-steam", "Steam", "Windows") { Defines = { "STEAM" } };
        editor.Build.Start(Output);
        GameBuilt stopped = Built(editor);
        Assert.False(stopped.Succeeded);
        Assert.StartsWith("acme.itch and acme.steam are each a purchases-store, of which a build takes one", Assert.Single(stopped.Errors), StringComparison.Ordinal);
        Assert.Null(publisher.Folder);

        PackageList.Write(_game,
        [
            new ListedPackage("acme.itch", "1.0.0", PackageSource.Assets) { Profiles = ["windows-itch"] },
            new ListedPackage("acme.steam", "1.0.0", PackageSource.Assets) { Profiles = ["windows-steam"] },
        ]);
        editor.Build.Start(Output);
        GameBuilt built = Built(editor);
        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Equal(["acme.itch"], publisher.LeftOut);
        Assert.Equal(["STEAM"], publisher.Defines);

        // And the engine's modules found in what it packs: no sound here, so no audio but what its C# calls.
        Assert.Equal([EngineModules.Gamepads], publisher.Modules);
    }

    /// <summary>
    /// While the executable is built, the status bar and Build Settings say how long it has taken, and
    /// no more; that the first build after the engine changes takes minutes is Build Settings' tooltip,
    /// there only then. Stopped, as closing the editor stops it, the game's project is told, and the
    /// build lands as stopped.
    /// </summary>
    [Fact]
    public void AnExecutablesBuildStoppedLandsAsStopped()
    {
        EditorViewModel editor = Editor();
        var publisher = new Publisher { Held = true };
        editor.Build.Publisher = publisher;
        editor.Build.Stop();

        editor.Build.Start(Output);
        Assert.NotNull(editor.BuildSettings.Working);
        Assert.Null(editor.BuildSettings.WorkingTooltip);
        editor.Textures.Finish();
        editor.Models.Finish();
        editor.Show();
        editor.Pack.Finish();

        Assert.True(editor.Build.Publishing);
        Assert.Matches("^Building the player · 0:0[0-9]$", editor.Build.Status);
        Assert.Matches("^Building the player · 0:0[0-9]$", editor.BuildSettings.Working);
        Assert.Equal(
            "The first build after the engine changes compiles it too, which takes minutes",
            editor.BuildSettings.WorkingTooltip);

        editor.Build.Stop();
        editor.Build.Finish();

        GameBuilt built = Assert.IsType<GameBuilt>(editor.Build.Last);
        Assert.True(publisher.Told);
        Assert.Equal([GameBuilder.Stopped], built.Errors);
        Assert.Null(built.Executable);
        Assert.Null(editor.Build.Status);
        Assert.Null(editor.BuildSettings.WorkingTooltip);
        Assert.False(editor.Build.Busy);
        editor.Build.Stop();
    }

    /// <summary>
    /// Stopped while its pack is built, a build stops at the pack's next piece and builds no executable; stopped while
    /// its pack still waits for the imports, at once. Either lands as stopped, which the log says as no fault.
    /// </summary>
    [Fact]
    public void ABuildStoppedWhileItsPackIsBuiltBuildsNoExecutable()
    {
        LogReader reader = LogReader.FromNow();
        EditorViewModel editor = Editor();
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        using var reached = new ManualResetEventSlim();
        using var going = new ManualResetEventSlim();
        editor.Pack.Stepping = _ =>
        {
            reached.Set();
            going.Wait(TimeSpan.FromSeconds(30));
        };

        editor.Build.Start(Output);
        editor.Textures.Finish();
        editor.Models.Finish();
        editor.Show();
        Assert.True(reached.Wait(TimeSpan.FromSeconds(30)), "the pack reached no piece");
        Assert.False(editor.Build.Stopping);
        editor.Build.Stop();
        Assert.True(editor.Build.Stopping);
        going.Set();
        editor.Build.Finish();

        GameBuilt built = Assert.IsType<GameBuilt>(editor.Build.Last);
        Assert.Equal([GameBuilder.Stopped], built.Errors);
        Assert.Null(built.Executable);
        Assert.Null(publisher.Folder);
        Assert.Equal([PackBuilder.Stopped], editor.Pack.Last?.Notes);
        Assert.False(editor.Build.Busy);
        Assert.False(editor.Build.Stopping);

        editor.Pack.Stepping = null;
        editor.Build.Start(Output);
        Assert.True(editor.Build.Busy);
        editor.Build.Stop();
        Assert.False(editor.Build.Busy);
        Assert.Equal([GameBuilder.Stopped], editor.Build.Last?.Errors);
        Assert.Null(publisher.Folder);

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.DoesNotContain(said, entry => entry.Severity == LogSeverity.Error);
        Assert.Contains(said, entry => entry.Source == "build" && entry.Message.EndsWith($"was not built: {GameBuilder.Stopped}", StringComparison.Ordinal));
    }

    /// <summary>The executable not made is said, with what the game's project said; the pack is there still.</summary>
    [Fact]
    public void AnExecutableNotMadeIsSaid()
    {
        EditorViewModel editor = Editor();
        var publisher = new Publisher { Refusal = "Program.cs(3,1): error CS1002: ; expected" };
        editor.Build.Publisher = publisher;

        editor.Build.Start(Output);
        GameBuilt built = Built(editor);

        Assert.False(built.Succeeded);
        Assert.Null(built.Executable);
        Assert.Equal(["Program.cs(3,1): error CS1002: ; expected"], built.Errors);
        Assert.NotNull(built.Pack?.Written);
        Assert.Equal(0, publisher.Asked);
        Assert.False(File.Exists(Path.Combine(Output, ThirdPartyNotices.FileName)));
    }

    /// <summary>
    /// Built, the game has its third-party notices beside its executable - what the game's project says
    /// it carries, as a file of text, which leaves the executable as it was made.
    /// </summary>
    [Fact]
    public void TheNoticesAreWrittenBesideTheExecutable()
    {
        EditorViewModel editor = Editor();
        ThirdPartyNotice[] carried = [new ThirdPartyNotice("glam", "0.30.0", "MIT OR Apache-2.0", null, ["glam's MIT license"])];
        var publisher = new Publisher { Carried = carried };
        editor.Build.Publisher = publisher;

        editor.Build.Start(Output);
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded);
        Assert.Empty(built.Notes);
        string file = Path.Combine(Output, ThirdPartyNotices.FileName);
        Assert.Equal(ThirdPartyNotices.Compose("Orbit the game", carried), File.ReadAllText(file));
        Assert.Equal("Third"u8.ToArray(), File.ReadAllBytes(file)[..5]);
        Assert.Equal("a game", File.ReadAllText(built.Executable!));
        Assert.Equal(1, publisher.Asked);
    }

    /// <summary>
    /// A text file of the game's imported as a license is in the notices beside the executable, under
    /// the folder it is in, after what the game's project says it carries.
    /// </summary>
    [Fact]
    public void TheGamesLicensesAreInItsNotices()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "fonts", "Bytesized"));
        File.WriteAllText(Path.Combine(Assets, "fonts", "Bytesized", "OFL.txt"), "Bytesized's OFL");
        Assert.True(AssetDatabase.Open(Assets).SetTextImport("fonts/Bytesized/OFL.txt", new TextImport(TextImportAs.License, string.Empty, "OFL-1.1", string.Empty)));

        EditorViewModel editor = Editor();
        ThirdPartyNotice[] carried = [new ThirdPartyNotice("glam", "0.30.0", "MIT OR Apache-2.0", null, ["glam's MIT license"])];
        editor.Build.Publisher = new Publisher { Carried = carried };

        editor.Build.Start(Output);
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded);
        Assert.Empty(built.Notes);
        Assert.Equal(
            ThirdPartyNotices.Compose("Orbit the game", carried, [new ThirdPartyNotice("Bytesized", string.Empty, "OFL-1.1", null, ["Bytesized's OFL"])]),
            File.ReadAllText(Path.Combine(Output, ThirdPartyNotices.FileName)));
    }

    /// <summary>
    /// Where Player says to leave the notices out the game's project is not asked for them, and the
    /// file an earlier build wrote is taken away.
    /// </summary>
    [Fact]
    public void PlayerLeavesTheNoticesOut()
    {
        EditorViewModel editor = Editor();
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        editor.Build.Start(Output);
        Assert.True(Built(editor).Succeeded);
        string file = Path.Combine(Output, ThirdPartyNotices.FileName);
        Assert.True(File.Exists(file));

        new PlayerSettings { ThirdPartyNotices = false }.Write(_game);
        editor.Build.Start(Output);
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded);
        Assert.Empty(built.Notes);
        Assert.False(File.Exists(file));
        Assert.True(File.Exists(built.Executable));
        Assert.Equal(1, publisher.Asked);
    }

    /// <summary>
    /// Notices that cannot be found out do not stop the game being built: what went wrong is a note of
    /// the build, said in the log as a warning, and no file is written.
    /// </summary>
    [Fact]
    public void NoticesNotFoundOutAreSaidAndTheGameIsBuilt()
    {
        LogReader reader = LogReader.FromNow();
        EditorViewModel editor = Editor();
        editor.Build.Publisher = new Publisher { Unknowable = "cargo metadata failed: no network" };

        editor.Build.Start(Output);
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded);
        string note = Assert.Single(built.Notes);
        Assert.Equal($"{ThirdPartyNotices.FileName} was not written beside it: cargo metadata failed: no network", note);
        Assert.False(File.Exists(Path.Combine(Output, ThirdPartyNotices.FileName)));

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "build" && entry.Severity == LogSeverity.Warning && entry.Message == note);
    }

    /// <summary>
    /// What the executable's build says beside the game it built - a NuGet package NativeAOT cannot
    /// vouch for - is a note of the build with the notices', each in the log as a warning.
    /// </summary>
    [Fact]
    public void WhatTheExecutablesBuildSaysIsANoteBesideTheNotices()
    {
        LogReader reader = LogReader.FromNow();
        EditorViewModel editor = Editor();
        editor.Build.Publisher = new Publisher { Said = ["Acme.Fast 1.0.0, a NuGet package the game uses, may not work in the built game"], Unknowable = "no network" };

        editor.Build.Start(Output);
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded);
        Assert.Equal(["Acme.Fast 1.0.0, a NuGet package the game uses, may not work in the built game", $"{ThirdPartyNotices.FileName} was not written beside it: no network"], built.Notes);

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "build" && entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("Acme.Fast 1.0.0", StringComparison.Ordinal));
    }

    /// <summary>
    /// A pack that could not be made stops the build before the executable; with no game open nothing
    /// is built, and with one being built a second is not started.
    /// </summary>
    [Fact]
    public void NothingIsBuiltWithoutAPackOrAGame()
    {
        EditorViewModel editor = Editor();
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;

        // A folder where the pack would go is a file: the pack cannot be written there.
        Directory.CreateDirectory(Path.GetDirectoryName(Output)!);
        File.WriteAllText(Output, "in the way");
        editor.Build.Start(Output);
        GameBuilt stopped = Built(editor);

        Assert.False(stopped.Succeeded);
        Assert.Null(stopped.Pack?.Written);
        Assert.StartsWith("the pack was not made: ", Assert.Single(stopped.Errors), StringComparison.Ordinal);
        Assert.Null(publisher.Folder);

        EditorViewModel none = Editor();
        none.Build.Start(Output + "2");
        Assert.Equal(["there is no game open to build"], Assert.IsType<GameBuilt>(none.Build.Last).Errors);
        Assert.False(none.Build.Busy);

        File.Delete(Output);
        editor.Build.Start(Output);
        editor.Build.Start(Output + "3");
        Assert.True(Built(editor).Succeeded);
        Assert.Equal(Path.GetFullPath(Output), publisher.Folder);
    }

    /// <summary>A game is named what its settings call it, or after its folder where they call it nothing.</summary>
    [Fact]
    public void AGameIsNamedAsItsSettingsSay()
    {
        Assert.Equal("Orbit the game", GameBuilder.NameOf(_game));

        // Player's name once it has a file, which takes the name out of the build's.
        new PlayerSettings { Product = "Orbit: moons" }.Write(_game);
        Assert.Equal("Orbit moons", GameBuilder.NameOf(_game));
        File.Delete(PlayerSettings.FileIn(_game));
        Assert.Equal("Orbiting", GameBuilder.NameOf(_game));

        File.Delete(BuildSettings.FileIn(_game));
        Assert.Equal("Orbiting", GameBuilder.NameOf(_game));
        Assert.Equal(("Game", "Orbiting"), (GameBuilder.NameFor("<>", _game), GameBuilder.NameFor(string.Empty, _game)));
    }

    /// <summary>
    /// What the executable carries on Windows is made before it - its details from Player, and its
    /// icon at every size, the one Override for Windows gives 16 kept as it is - written into the
    /// editor's cache and handed to the game's project to link in.
    /// </summary>
    [Fact]
    public void TheExecutablesDetailsAndIconAreMadeForIt()
    {
        File.Copy(Logo(256), Path.Combine(Assets, "logo.png"));
        File.Copy(Logo(16), Path.Combine(Assets, "small.png"));
        var player = new PlayerSettings { Company = "Abyss Samples", Product = "Orbit", Version = "2.0.1", Icon = new SettingsImage("logo.png", AssetGuid.None), OverrideWindowsIcons = true };
        player.WindowsIcons[16] = new SettingsImage("small.png", AssetGuid.None);
        player.Write(_game);

        EditorViewModel editor = Editor();
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        editor.Build.Start(Output);
        Assert.True(Built(editor).Succeeded);

        Assert.Equal(("Orbit", GameBuilder.ResourcesIn(_game)), (publisher.Name, publisher.Resources));
        Assert.StartsWith(Path.Combine(_game, "cache"), publisher.Resources, StringComparison.Ordinal);
        byte[] made = File.ReadAllBytes(publisher.Resources!);
        Assert.Equal(PlayerSettings.WindowsIconSizes.Count, Kinds(made).Count(kind => kind == 3));
        Assert.Equal(1, Kinds(made).Count(kind => kind == 14));
        Assert.True(made.AsSpan().IndexOf(WindowsIcon.Png(Logo(16), 16)) >= 0);
        Assert.True(made.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes("2.0.1.0")) >= 0);
        Assert.True(made.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes("© ")) >= 0);

        // With no icon, the details alone.
        player.Icon = null;
        player.OverrideWindowsIcons = false;
        player.Write(_game);
        editor.Build.Start(Output);
        Assert.True(Built(editor).Succeeded);
        Assert.Equal([0, 16], Kinds(File.ReadAllBytes(publisher.Resources!)));
    }

    /// <summary>
    /// Built for Linux, into <c>builds/linux64</c>: the executable named as the game is, with no
    /// extension, and nothing made for Windows to link into it, nor anything signed.
    /// </summary>
    [Fact]
    public void ForLinuxTheExecutableIsTheGamesNameAlone()
    {
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Linux);
        var publisher = new Publisher { Platform = GamePlatform.Linux };
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Equal(Path.Combine(_game, "builds", "linux64", "Orbit the game"), built.Executable);
        Assert.Null(publisher.Resources);
        Assert.Empty(publisher.Signed);
        Assert.False(File.Exists(GameBuilder.ResourcesIn(_game)));
    }

    /// <summary>
    /// Built for the web, into <c>builds/web</c>: its page, made beside its pack once the pack is,
    /// with what its modules carry beside it, nothing made for an executable to carry and nothing
    /// signed. Not on a Mac, which builds no web game.
    /// </summary>
    [Fact]
    public void ForTheWebItsPageIsBuiltBesideItsPack()
    {
        if (!GamePlatform.Web.Builds)
        {
            return;
        }

        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Web);
        ThirdPartyNotice[] carried = [new ThirdPartyNotice("wasm-bindgen", "0.2.128", "MIT OR Apache-2.0", null, ["wasm-bindgen's MIT license"])];
        var publisher = new Publisher { Platform = GamePlatform.Web, Carried = carried };
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        string folder = Path.Combine(_game, "builds", "web");
        Assert.Equal(Path.Combine(folder, "index.html"), built.Executable);
        Assert.Equal((folder, "Orbit the game"), (publisher.Folder, publisher.Name));
        Assert.True(publisher.PackWasThere);
        Assert.Equal(ThirdPartyNotices.Compose("Orbit the game", carried), File.ReadAllText(Path.Combine(folder, ThirdPartyNotices.FileName)));
        Assert.Equal((0, 1), (publisher.Asked, publisher.AskedForWeb));
        Assert.Null(publisher.Resources);
        Assert.Empty(publisher.Signed);
        Assert.False(File.Exists(GameBuilder.ResourcesIn(_game)));
    }

    /// <summary>
    /// Built for the web, the page is as Player's Web says: which, its colors, its badge, and its icon
    /// the file of Player's Default Icon; a game with nothing said of its page gets a new game's, and
    /// one whose Player settings cannot be read is not built.
    /// </summary>
    [Fact]
    public void ForTheWebThePageIsAsPlayerSays()
    {
        if (!GamePlatform.Web.Builds)
        {
            return;
        }

        File.Copy(Logo(64), Path.Combine(Assets, "logo.png"));
        new PlayerSettings { Product = "Orbit", Icon = new SettingsImage("logo.png", AssetGuid.None), WebPage = WebPage.Framed, WebBackground = "#f6eefb", WebAccent = "#e0457b", WebBadge = false }.Write(_game);
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Web);
        var publisher = new Publisher { Platform = GamePlatform.Web };
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);

        Assert.Equal(new WebPageChoice("framed", "#f6eefb", "#e0457b", false, Path.Combine(Assets, "logo.png")), publisher.Page);
        Assert.Equal(WebPageChoice.Default, GameBuilder.WebPageOf(string.Empty, AssetDatabase.Empty));

        // Player's settings unreadable: the build says so and stops, the editor going on.
        File.WriteAllText(Path.Combine(_game, "settings", "player.json"), """{ "web": { "page": "framed" } }""");
        var refused = new Publisher { Platform = GamePlatform.Web };
        editor.Build.Publisher = refused;
        editor.Build.StartDefault();
        GameBuilt unread = Built(editor);
        Assert.False(unread.Succeeded);
        Assert.StartsWith("the page could not be written, as Player's settings could not be read: ", Assert.Single(unread.Errors), StringComparison.Ordinal);
        Assert.Null(refused.Page);
    }

    /// <summary>
    /// Built for Linux with an icon in Player, the executable is given it to carry, a PNG 256 pixels
    /// square in the editor's cache, written again only when the picture changed, so the same one is
    /// not linked again; and nothing of Windows' made.
    /// </summary>
    [Fact]
    public void ForLinuxTheExecutableCarriesPlayersIcon()
    {
        File.Copy(Logo(256), Path.Combine(Assets, "logo.png"));
        new PlayerSettings { Icon = new SettingsImage("logo.png", AssetGuid.None) }.Write(_game);
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Linux);
        var publisher = new Publisher { Platform = GamePlatform.Linux };
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);

        string icon = GameBuilder.LinuxIconIn(_game);
        Assert.Equal(icon, publisher.Resources);
        byte[] png = File.ReadAllBytes(icon);
        Assert.Equal((GameBuilder.LinuxIconSize, GameBuilder.LinuxIconSize), (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20))));
        Assert.False(File.Exists(GameBuilder.ResourcesIn(_game)));

        var before = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(icon, before);
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);
        Assert.Equal(before, File.GetLastWriteTimeUtc(icon));

        File.Copy(Logo(64), Path.Combine(Assets, "logo.png"), overwrite: true);
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);
        Assert.NotEqual(before, File.GetLastWriteTimeUtc(icon));
        Assert.NotEqual(png, File.ReadAllBytes(icon));
    }

    /// <summary>
    /// Built for a Mac, into <c>builds/macos</c>: an app of what was built - the executable and the
    /// packages' libraries in <c>Contents/MacOS</c>, the pack and the notices in
    /// <c>Contents/Resources</c> with the icon, and its <c>Info.plist</c> - signed, and said as what
    /// was built; built again, the app made again in place of the one before.
    /// </summary>
    [Fact]
    public void ForAMacTheGameIsMadeAnAppAndSigned()
    {
        File.Copy(Logo(256), Path.Combine(Assets, "logo.png"));
        new PlayerSettings { Company = "Abyss Samples", Product = "Orbit", Version = "2.0.1", Icon = new SettingsImage("logo.png", AssetGuid.None), MacBundleIdentifier = "net.abyss-samples.orbit" }.Write(_game);
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Mac);
        var publisher = new Publisher { Platform = GamePlatform.Mac, Carried = [new ThirdPartyNotice("Bevy", "0.19", "MIT", "https://bevy.org", [])] };
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        string folder = Path.Combine(_game, "builds", "macos");
        string app = Path.Combine(folder, "Orbit.app");
        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Equal(app, built.Executable);
        Assert.Equal([app], publisher.Signed);
        Assert.Null(publisher.SignedBy);
        Assert.Null(publisher.Resources);
        Assert.True(File.Exists(Path.Combine(app, "Contents", "MacOS", "Orbit")));
        Assert.True(File.Exists(Path.Combine(app, "Contents", "MacOS", "libbox2d.dylib")));
        Assert.True(File.Exists(Path.Combine(app, "Contents", "Resources", Pack.Main)));
        Assert.True(File.Exists(Path.Combine(app, "Contents", "Resources", ThirdPartyNotices.FileName)));
        Assert.True(File.Exists(Path.Combine(app, "Contents", "Resources", "Orbit.icns")));
        Assert.Equal(["Orbit.app"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName));
        string plist = File.ReadAllText(Path.Combine(app, "Contents", "Info.plist"));
        Assert.Contains("<string>net.abyss-samples.orbit</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<string>2.0.1</string>", plist, StringComparison.Ordinal);

        // Its icon of Apple's newer layers too, the Default Icon behind none, compiled before the app
        // is signed: the catalog in the app, named by CFBundleIconName, the flat .icns staying its file.
        Assert.Equal(["glass icon", "signed"], publisher.Steps);
        (string json, string[] images) = Assert.Single(publisher.GlassIcons);
        Assert.Equal(["background.png"], images);
        Assert.Contains("\"glass\": false", json, StringComparison.Ordinal);
        Assert.Contains("\"solid\": \"srgb:1.00000,1.00000,1.00000,1.00000\"", json, StringComparison.Ordinal);
        Assert.Equal("a catalog", File.ReadAllText(Path.Combine(app, "Contents", "Resources", MacBundle.AssetCatalog)));
        Assert.False(File.Exists(Path.Combine(app, "Contents", "Resources", "AppIcon.icns")), "actool's own flat icon is left out");
        Assert.Contains("<key>CFBundleIconName</key>\n\t<string>AppIcon</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>CFBundleIconFile</key>\n\t<string>Orbit.icns</string>", plist, StringComparison.Ordinal);
        Assert.DoesNotContain("<string>AppIcon</string>\n\t<key>CFBundleIconFile</key>", plist, StringComparison.Ordinal);

        // Again: the app made afresh, what the build put beside it moved in.
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);
        Assert.Equal(["Orbit.app"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(app, "Contents", "Resources", Pack.Main)));
        Assert.Equal(2, publisher.Signed.Count);
    }

    /// <summary>
    /// On a Mac with no Xcode a Mac app keeps its flat icon alone, said; and a game with no icon is
    /// given none of Apple's newer layers either, nor asked to compile one.
    /// </summary>
    [Fact]
    public void AMacWithNoXcodeGivesAnAppItsFlatIconAlone()
    {
        File.Copy(Logo(256), Path.Combine(Assets, "logo.png"));
        new PlayerSettings { Product = "Orbit", Icon = new SettingsImage("logo.png", AssetGuid.None), MacBundleIdentifier = "net.abyss-samples.orbit" }.Write(_game);
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Mac);
        var publisher = new Publisher { Platform = GamePlatform.Mac, NoXcode = true };
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        string app = Path.Combine(_game, "builds", "macos", "Orbit.app");
        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Contains("the app has no Liquid Glass icon for macOS 26, only its flat one, as this Mac has no Xcode, whose actool compiles it", built.Notes);
        Assert.False(File.Exists(Path.Combine(app, "Contents", "Resources", MacBundle.AssetCatalog)));
        Assert.DoesNotContain("CFBundleIconName", File.ReadAllText(Path.Combine(app, "Contents", "Info.plist")), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(app, "Contents", "Resources", "Orbit.icns")));

        new PlayerSettings { Product = "Orbit", MacBundleIdentifier = "net.abyss-samples.orbit" }.Write(_game);
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);
        Assert.Single(publisher.GlassIcons);
    }

    /// <summary>
    /// A Mac app is signed by the team its profile names, with the identity this Mac has of the team, so
    /// the Keychain keeps its protected preferences' key from one version to the next; with no team, or
    /// none of the team's on this Mac, ad hoc, said where a team was named.
    /// </summary>
    [Fact]
    public void AMacAppIsSignedByItsProfilesTeam()
    {
        new PlayerSettings { Product = "Orbit", MacBundleIdentifier = "net.abyss-samples.orbit" }.Write(_game);
        EditorViewModel editor = Editor();
        BuildProfile mac = BuildProfiles.For(GamePlatform.Mac);
        editor.Build.Profile = mac;
        var publisher = new Publisher { Platform = GamePlatform.Mac };
        editor.Build.Publisher = publisher;
        string sha1 = new('C', 40);
        List<string> asked = [];
        editor.Build.FindMacIdentity = team =>
        {
            asked.Add(team);
            return team == "5KP73JJQPH" ? new SigningIdentity(sha1, "Apple Development: Jane Doe (A1B2C3D4E5)", team) : null;
        };

        editor.Build.StartDefault();
        GameBuilt adHoc = Built(editor);
        Assert.True(adHoc.Succeeded, string.Join("; ", adHoc.Errors));
        Assert.Null(publisher.SignedBy);
        Assert.Empty(asked);

        mac.MacTeam = "5KP73JJQPH";
        editor.Build.StartDefault();
        GameBuilt signed = Built(editor);
        Assert.True(signed.Succeeded, string.Join("; ", signed.Errors));
        Assert.Equal(sha1, publisher.SignedBy);
        Assert.Equal(["5KP73JJQPH"], asked);
        Assert.DoesNotContain(signed.Notes, note => note.Contains("ad hoc", StringComparison.Ordinal));

        mac.MacTeam = "ABCDE12345";
        editor.Build.StartDefault();
        GameBuilt unsigned = Built(editor);
        Assert.True(unsigned.Succeeded, string.Join("; ", unsigned.Errors));
        Assert.Null(publisher.SignedBy);
        Assert.Contains("the app is signed ad hoc, as this Mac has no Developer ID Application or Apple Development certificate of the team ABCDE12345, so it keeps its protected preferences in the player's folder", unsigned.Notes);
    }

    /// <summary>
    /// A Mac app whose profile asks for it to be notarized is signed by the team's Developer ID identity to be, then
    /// notarized with the profile's API key; Build And Run's is signed as ever, and not notarized. Refused by the notary
    /// service, the build fails, saying why, as the app is not one to give players.
    /// </summary>
    [Fact]
    public void AMacAppIsNotarizedWhereItsProfileAsks()
    {
        new PlayerSettings { Product = "Orbit", MacBundleIdentifier = "net.abyss-samples.orbit" }.Write(_game);
        File.WriteAllText(Path.Combine(_game, "AuthKey_2X9R4HXF34.p8"), "key");
        EditorViewModel editor = Editor();
        BuildProfile mac = BuildProfiles.For(GamePlatform.Mac);
        mac.MacTeam = "5KP73JJQPH";
        mac.MacNotarize = true;
        mac.MacApiKey = "AuthKey_2X9R4HXF34.p8";
        mac.MacApiKeyId = "2X9R4HXF34";
        mac.MacApiIssuer = "57246542-96fe-1a63-e053-0824d011072a";
        editor.Build.Profile = mac;
        var publisher = new Publisher { Platform = GamePlatform.Mac };
        editor.Build.Publisher = publisher;
        string sha1 = new('C', 40);
        editor.Build.FindMacIdentity = team => new SigningIdentity(sha1, "Developer ID Application: Acme (5KP73JJQPH)", team);

        editor.Build.StartDefault();
        GameBuilt built = Built(editor);
        string app = Path.Combine(_game, "builds", "macos", "Orbit.app");
        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Equal(app, built.Executable);
        Assert.Equal((sha1, true), (publisher.SignedBy, publisher.SignedToNotarize));
        Assert.Equal([(app, new AppStoreConnectKey(Path.Combine(_game, "AuthKey_2X9R4HXF34.p8"), "2X9R4HXF34", "57246542-96fe-1a63-e053-0824d011072a"))], publisher.Notarized);
        Assert.Equal(["signed", "notarized"], publisher.Steps.TakeLast(2));

        editor.Build.ForRunning = true;
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);
        Assert.Equal((sha1, false), (publisher.SignedBy, publisher.SignedToNotarize));
        Assert.Single(publisher.Notarized);

        editor.Build.ForRunning = false;
        publisher.NotaryRefusal = "Apple's notary service refused the app (Invalid): The executable does not have the hardened runtime enabled. (Contents/MacOS/Orbit)";
        editor.Build.StartDefault();
        GameBuilt refused = Built(editor);
        Assert.False(refused.Succeeded);
        Assert.Equal([publisher.NotaryRefusal], refused.Errors);
    }

    /// <summary>
    /// A Mac app to be notarized is not built where it cannot be, the build stopping at once, before the pack, saying
    /// what is missing: the team, the API key whole, or this Mac's Developer ID Application certificate of the team, as
    /// the notary service takes an app signed by no other.
    /// </summary>
    [Fact]
    public void AMacAppThatCannotBeNotarizedIsNotBuilt()
    {
        new PlayerSettings { Product = "Orbit", MacBundleIdentifier = "net.abyss-samples.orbit" }.Write(_game);
        File.WriteAllText(Path.Combine(_game, "AuthKey_2X9R4HXF34.p8"), "key");
        EditorViewModel editor = Editor();
        BuildProfile mac = BuildProfiles.For(GamePlatform.Mac);
        mac.MacNotarize = true;
        editor.Build.Profile = mac;
        var publisher = new Publisher { Platform = GamePlatform.Mac };
        editor.Build.Publisher = publisher;
        SigningIdentity? identity = new(new('A', 40), "Apple Development: Jane Doe (A1B2C3D4E5)", "5KP73JJQPH");
        editor.Build.FindMacIdentity = _ => identity;

        GameBuilt Refused()
        {
            editor.Build.StartDefault();
            GameBuilt built = Built(editor);
            Assert.False(built.Succeeded);
            Assert.Null(built.Pack);
            return built;
        }

        Assert.Equal([GameBuilder.NoMacTeamToNotarize], Refused().Errors);

        mac.MacTeam = "5KP73JJQPH";
        Assert.Equal([GameBuilder.NoMacNotaryKey], Refused().Errors);

        mac.MacApiKey = "AuthKey_2X9R4HXF34.p8";
        Assert.Equal(["the App Store Connect API key needs its .p8 file, its Key ID and its Issuer ID"], Refused().Errors);

        mac.MacApiKeyId = "2X9R4HXF34";
        mac.MacApiIssuer = "57246542-96fe-1a63-e053-0824d011072a";
        Assert.Equal([GameBuilder.NoDeveloperId("5KP73JJQPH")], Refused().Errors);
        identity = null;
        Assert.Equal([GameBuilder.NoDeveloperId("5KP73JJQPH")], Refused().Errors);
        Assert.Empty(publisher.Signed);
        Assert.Empty(publisher.Notarized);

        // Build And Run does not notarize, so it needs none of it.
        editor.Build.ForRunning = true;
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);
        Assert.Empty(publisher.Notarized);
    }

    /// <summary>
    /// For a Mac, a game whose Player gives no bundle identifier is not built: the build stops at once,
    /// before the pack, saying where to give one, as none is made up.
    /// </summary>
    [Fact]
    public void ForAMacAGameWithNoBundleIdentifierIsNotBuilt()
    {
        new PlayerSettings { Company = "Abyss Samples", Product = "Orbit" }.Write(_game);
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Mac);
        var publisher = new Publisher { Platform = GamePlatform.Mac };
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        Assert.False(built.Succeeded);
        Assert.Equal([GameBuilder.NoBundleIdentifier], built.Errors);
        Assert.Null(built.Pack);
        Assert.Empty(publisher.Signed);

        // The game's Identifier, where Apple refuses it, stops it too, saying where it was typed.
        new PlayerSettings { Product = "Orbit", Identifier = "net.abyss_samples.orbit" }.Write(_game);
        editor.Build.StartDefault();
        string refused = Assert.Single(Built(editor).Errors);
        Assert.StartsWith("macOS takes no bundle identifier net.abyss_samples.orbit: ", refused, StringComparison.Ordinal);
        Assert.EndsWith("give macOS a Bundle Identifier of its own", refused, StringComparison.Ordinal);
    }

    /// <summary>For a Mac, the game's Identifier is its bundle identifier where macOS is given none of its own.</summary>
    [Fact]
    public void ForAMacTheIdentifierIsTheBundleIdentifier()
    {
        new PlayerSettings { Product = "Orbit", Identifier = "net.abyss-samples.orbit" }.Write(_game);
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Mac);
        var publisher = new Publisher { Platform = GamePlatform.Mac };
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        string plist = File.ReadAllText(Path.Combine(built.Executable!, "Contents", "Info.plist"));
        Assert.Contains("<string>net.abyss-samples.orbit</string>", plist, StringComparison.Ordinal);
    }

    /// <summary>
    /// For iOS, built into <c>builds/ios</c> with the Xcode found and Player's iOS, for the Simulator,
    /// its pack in the folder first: the app of it, flat, the executable, the pack and the notices
    /// inside, its <c>Info.plist</c> saying Player's bundle identifier and orientation; signed, and
    /// said as what was built.
    /// </summary>
    [Fact]
    public void ForIOSTheGameIsMadeAnAppForTheSimulatorAndSigned()
    {
        File.Copy(Logo(256), Path.Combine(Assets, "logo.png"));
        new PlayerSettings { Product = "Orbit", Version = "2.0.1", IOSBundleIdentifier = "net.abyssengine.orbit", IOSOrientation = ScreenOrientation.Portrait, Icon = new SettingsImage("logo.png", AssetGuid.None) }.Write(_game);
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.IOS);
        var xcode = new IOSTools("/Applications/Xcode.app/Contents/Developer", "26.1");
        editor.Build.FindIOSTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return xcode;
        };
        editor.Build.ToolchainOf = (_, _) => null;
        var publisher = new Publisher { Carried = [new ThirdPartyNotice("Bevy", "0.20", "MIT", "https://bevy.org", [])] };
        editor.Build.Publisher = publisher;
        LogReader reader = LogReader.FromNow();
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        string folder = Path.Combine(_game, "builds", "ios");
        string app = Path.Combine(folder, "Orbit.app");
        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Equal(app, built.Executable);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "build" && entry.Message == $"built {app}, its pack inside it");
        Assert.True(publisher.PackWasThere);
        Assert.Equal(new IOSChoice(xcode, Simulator: true, "net.abyssengine.orbit", ScreenOrientation.Portrait, StatusBarHidden: true), publisher.IOS! with { Entitlements = null });
        Assert.Equal("iossimulator-arm64", publisher.IOS!.Runtime);

        // The entitlements its executable is linked with, where the Simulator reads them: its
        // identifier, with no team, which its Keychain needs.
        Assert.Equal(Path.Combine(_game, TextureCache.FolderName, "build", "ios-signing", "simulator.entitlements"), publisher.IOS.Entitlements);
        Assert.Contains("<key>application-identifier</key>\n\t<string>net.abyssengine.orbit</string>", File.ReadAllText(publisher.IOS.Entitlements!), StringComparison.Ordinal);
        Assert.Equal([app], publisher.Signed);
        Assert.Equal(1, publisher.AskedForIOS);
        Assert.Equal(0, publisher.Asked);
        Assert.True(File.Exists(Path.Combine(app, "Orbit")));
        Assert.True(File.Exists(Path.Combine(app, Pack.Main)));
        Assert.Contains("Bevy", File.ReadAllText(Path.Combine(app, ThirdPartyNotices.FileName)), StringComparison.Ordinal);
        Assert.Equal(["Orbit.app"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName));
        string plist = File.ReadAllText(Path.Combine(app, "Info.plist"));
        Assert.Contains("<string>net.abyssengine.orbit</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<string>2.0.1</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<string>UIInterfaceOrientationPortrait</string>", plist, StringComparison.Ordinal);
        Assert.True(IOSBundle.IsApp(app));

        // Its icon compiled into it before it is signed, what actool says of it in its Info.plist.
        (string iconed, string catalog) = Assert.Single(publisher.CompiledIcons);
        Assert.Equal(app, iconed);
        Assert.Equal(["icon", "signed"], publisher.Steps);
        Assert.Equal(GameBuilder.IOSIcon(_game, AssetDatabase.Open(Assets)), File.ReadAllBytes(Path.Combine(catalog, "AppIcon.appiconset", "icon.png")));
        Assert.Contains("<key>CFBundleIconName</key>", plist, StringComparison.Ordinal);

        // One that cannot be compiled leaves the app iOS's blank icon, and says so.
        publisher.IconProblem = "error: the catalog is damaged";
        editor.Build.StartDefault();
        GameBuilt blank = Built(editor);
        Assert.True(blank.Succeeded, string.Join("; ", blank.Errors));
        Assert.Contains("the app has iOS's blank icon, as its own could not be compiled: error: the catalog is damaged", blank.Notes);
        Assert.DoesNotContain("CFBundleIconName", File.ReadAllText(Path.Combine(app, "Info.plist")), StringComparison.Ordinal);
    }

    /// <summary>
    /// For iOS, a game whose Player gives no bundle identifier is not built, nor one Apple refuses,
    /// nor one on a Mac with no Xcode that builds for iOS: each stops at once, before the pack, saying
    /// why.
    /// </summary>
    [Fact]
    public void ForIOSAGameIsNotBuiltWithoutABundleIdentifierOrXcode()
    {
        new PlayerSettings { Product = "Orbit" }.Write(_game);
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.IOS);
        editor.Build.FindIOSTools = (out IReadOnlyList<string> missing) =>
        {
            missing = ["Xcode, from the App Store, with its iOS platform (Xcode > Settings > Components)"];
            return null;
        };
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        Assert.False(built.Succeeded);
        Assert.Equal([GameBuilder.NoIOSBundleIdentifier], built.Errors);
        Assert.Null(built.Pack);

        new PlayerSettings { Product = "Orbit", Identifier = "net.abyss_samples.orbit" }.Write(_game);
        editor.Build.StartDefault();
        string refused = Assert.Single(Built(editor).Errors);
        Assert.StartsWith("iOS takes no bundle identifier net.abyss_samples.orbit: ", refused, StringComparison.Ordinal);
        Assert.EndsWith("give iOS a Bundle Identifier of its own", refused, StringComparison.Ordinal);

        new PlayerSettings { Product = "Orbit", IOSBundleIdentifier = "net.abyss-samples.orbit" }.Write(_game);
        editor.Build.StartDefault();
        built = Built(editor);
        Assert.Equal(["building for iOS needs Xcode, from the App Store, with its iOS platform (Xcode > Settings > Components)"], built.Errors);
        Assert.Null(built.Pack);
        Assert.Null(publisher.IOS);
    }

    /// <summary>
    /// For an iPhone or an iPad, as Build Settings says: signed for its Build Profile's team with what was
    /// found for it before anything was compiled - the identity, and the provisioning profile, which the
    /// app carries - with the provisioning profile's entitlements for the app, and not ad hoc; its runtime a
    /// device's. With no team in the Build Profile, or one Apple gives none of, it is not built.
    /// </summary>
    [Fact]
    public void ForAnIPhoneTheAppIsSignedForTheProfilesTeam()
    {
        new PlayerSettings { Product = "Orbit", IOSBundleIdentifier = "net.abyssengine.orbit" }.Write(_game);
        BuildProfile builds = BuildProfiles.For(GamePlatform.IOS);
        builds.IOSDevice = true;
        EditorViewModel editor = Editor();
        editor.Build.Profile = builds;
        var xcode = new IOSTools("/Applications/Xcode.app/Contents/Developer", "26.1");
        editor.Build.FindIOSTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return xcode;
        };
        string profileFile = Path.Combine(_game, "team.mobileprovision.in");
        File.WriteAllText(profileFile, "a profile");
        var entitlements = System.Xml.Linq.XElement.Parse("<dict><key>application-identifier</key><string>5KP73JJQPH.*</string><key>get-task-allow</key><true/></dict>");
        var profile = new ProvisioningProfile(profileFile, "iOS Team Provisioning Profile: *", "5KP73JJQPH", "5KP73JJQPH.*", ["PHONE"], DateTime.MaxValue, [], entitlements);
        var identity = new SigningIdentity(new string('A', 40), "Apple Development: Jane Doe (A1B2C3D4E5)", "5KP73JJQPH");
        var asked = new List<(string Team, string Identifier)>();
        editor.Build.SignForIOS = (tools, team, identifier, granting, work, stop) =>
        {
            asked.Add((team, identifier));
            return new IOSSigned(identity, profile, "PHONE");
        };
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;

        // No team: refused before the pack, and nothing asked of the keychain or Xcode.
        editor.Build.StartDefault();
        GameBuilt refused = Built(editor);
        Assert.Equal([GameBuilder.NoIOSTeam], refused.Errors);
        Assert.Null(refused.Pack);
        Assert.Empty(asked);

        builds.IOSTeam = "5KP73JJQPH";
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Equal([("5KP73JJQPH", "net.abyssengine.orbit")], asked);
        Assert.Equal(("ios-arm64", false, "5KP73JJQPH"), (publisher.IOS!.Runtime, publisher.IOS.Simulator, publisher.IOS.Team));
        string app = built.Executable!;
        Assert.Equal("a profile", File.ReadAllText(Path.Combine(app, IOSBundle.ProfileName)));
        Assert.True(IOSBundle.ForDevice(app));
        Assert.Empty(publisher.Signed);
        (string signedApp, string by, string granted) = Assert.Single(publisher.SignedForDevice);
        Assert.Equal((app, identity.Sha1), (signedApp, by));
        Assert.Contains("<string>5KP73JJQPH.net.abyssengine.orbit</string>", granted, StringComparison.Ordinal);
    }

    /// <summary>A push package's settings, a class's, whose key its Info.plist names.</summary>
    private sealed class PushSettings : ISettingsData
    {
        public void WritePreferences(System.Text.Json.Utf8JsonWriter writer) => throw new NotSupportedException();

        public void VisitSettings(string path, Action<object, string> visit) => visit(this, path);

        public void ReadPreferences(System.Text.Json.JsonElement element)
        {
        }
    }

    /// <summary>
    /// A package's ios/Info.plist and ios/Entitlements.plist reach the app: its keys in the app's
    /// Info.plist, a value that names the game's own settings filled from Project Settings; its
    /// entitlements asked of the profile, and the app signed with them for a device as the profile
    /// grants them, and ad hoc with them for App Store Connect, whose export Xcode signs with them.
    /// One that gives a key the engine writes another value stops the build, and so does settings it
    /// names that are not set.
    /// </summary>
    [Fact]
    public void APackagesInfoPlistAndEntitlementsReachTheIOSApp()
    {
        string package = Path.Combine(_game, "packages", "acme.push");
        Directory.CreateDirectory(Path.Combine(package, "ios"));
        File.WriteAllText(Path.Combine(package, "package.json"), """{"abyssPackage": 1, "id": "acme.push", "version": "1.0.0"}""");
        static string Plist(string dict) => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict>{dict}</dict></plist>\n";
        File.WriteAllText(Path.Combine(package, "ios", IOSPackagePlists.InfoPlist), Plist("<key>GADApplicationIdentifier</key><string>ca-app-pub-3940256099942544~1458002511</string><key>AcmePushKey</key><string>$(settings:push.Key)</string>"));
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        File.WriteAllText(Path.Combine(_game, "settings", "push.json"), """{"abyssSettings": 1, "fields": {"Key": "orbit-key"}}""");
        File.WriteAllText(Path.Combine(package, "ios", IOSPackagePlists.Entitlements), Plist("<key>aps-environment</key><string>development</string>"));
        new PlayerSettings { Product = "Orbit", IOSBundleIdentifier = "net.abyssengine.orbit", IOSIcon = new IconLayers(null, "#1d2a44", null) }.Write(_game);
        BuildProfile builds = BuildProfiles.For(GamePlatform.IOS);
        builds.IOSDevice = true;
        builds.IOSTeam = "5KP73JJQPH";
        EditorViewModel editor = Editor();
        _worlds[^1].RegisterSettings<PushSettings>("Acme.Push.PushSettings", "Push", "push", new SettingsShape("Acme.Push.PushSettings", [new SettingsMember("Key", SettingsValueKind.Text, false, false)]) { Start = """{"Key":""}""" });
        editor.Refresh();
        editor.Build.Profile = builds;
        editor.Build.FindIOSTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return new IOSTools("/Applications/Xcode.app/Contents/Developer", "26.1");
        };
        editor.Build.ToolchainOf = (tools, simulator) => new XcodeToolchain("2611", "17B100", "23B77", "25F84");
        string profileFile = Path.Combine(_game, "team.mobileprovision.in");
        File.WriteAllText(profileFile, "a profile");
        var granted = System.Xml.Linq.XElement.Parse("<dict><key>application-identifier</key><string>5KP73JJQPH.net.abyssengine.orbit</string><key>aps-environment</key><string>development</string><key>get-task-allow</key><true/></dict>");
        var profile = new ProvisioningProfile(profileFile, "iOS Team Provisioning Profile: net.abyssengine.orbit", "5KP73JJQPH", "5KP73JJQPH.net.abyssengine.orbit", ["PHONE"], DateTime.MaxValue, [], granted);
        var identity = new SigningIdentity(new string('A', 40), "Apple Development: Jane Doe (A1B2C3D4E5)", "5KP73JJQPH");
        List<string> asked = [];
        editor.Build.SignForIOS = (tools, team, identifier, granting, work, stop) =>
        {
            asked.AddRange(granting.Elements("key").Select(key => key.Value));
            return new IOSSigned(identity, profile, "PHONE");
        };
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;

        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Equal(["aps-environment"], asked);
        Assert.Contains("<key>GADApplicationIdentifier</key>\n\t<string>ca-app-pub-3940256099942544~1458002511</string>", File.ReadAllText(Path.Combine(built.Executable!, "Info.plist")), StringComparison.Ordinal);
        Assert.Contains("<key>AcmePushKey</key>\n\t<string>orbit-key</string>", File.ReadAllText(Path.Combine(built.Executable!, "Info.plist")), StringComparison.Ordinal);
        (_, _, string signedWith) = Assert.Single(publisher.SignedForDevice);
        Assert.Contains("<key>aps-environment</key>", signedWith, StringComparison.Ordinal);

        // For App Store Connect: signed ad hoc with what the package asks, which Xcode keeps as it exports it.
        builds.IOSAppStore = true;
        editor.Build.StartDefault();
        GameBuilt exported = Built(editor);
        Assert.True(exported.Succeeded, string.Join("; ", exported.Errors));
        Assert.Contains("<key>aps-environment</key>\n\t<string>development</string>", publisher.SignedWith, StringComparison.Ordinal);
        string archived = Path.Combine(_game, "builds", "ios", "Orbit.xcarchive", "Products", "Applications", "Orbit.app", "Info.plist");
        Assert.Contains("<key>GADApplicationIdentifier</key>", File.ReadAllText(archived), StringComparison.Ordinal);

        // A value the engine writes otherwise stops the build, naming the package.
        File.WriteAllText(Path.Combine(package, "ios", IOSPackagePlists.InfoPlist), Plist("<key>UIRequiresFullScreen</key><false/>"));
        editor.Build.StartDefault();
        GameBuilt refused = Built(editor);
        Assert.False(refused.Succeeded);
        Assert.StartsWith("the app could not be made: acme.push's Info.plist gives UIRequiresFullScreen as <false/>, where the engine writes <true/>", Assert.Single(refused.Errors), StringComparison.Ordinal);

        // Settings named that the project has not set stop it too.
        File.WriteAllText(Path.Combine(package, "ios", IOSPackagePlists.InfoPlist), Plist("<key>AcmePushKey</key><string>$(settings:push.Key)</string>"));
        File.Delete(Path.Combine(_game, "settings", "push.json"));
        editor.Build.StartDefault();
        GameBuilt unset = Built(editor);
        Assert.False(unset.Succeeded);
        Assert.Equal("the app could not be made: acme.push's ios/Info.plist names $(settings:push.Key), and Key of Push is not set: give it in Project Settings > Push", Assert.Single(unset.Errors));
    }

    /// <summary>
    /// A package's Android manifest and resources that name the game's own settings are filled from
    /// Project Settings for the Android build, which is told where; with none naming any, it is told
    /// of none. Settings named that the project has not set stop the build.
    /// </summary>
    [Fact]
    public void APackagesAndroidFilesNamingTheSettingsAreFilledForTheBuild()
    {
        string package = Path.Combine(_game, "packages", "acme.push");
        Directory.CreateDirectory(Path.Combine(package, "android", "res", "values"));
        File.WriteAllText(Path.Combine(package, "package.json"), """{"abyssPackage": 1, "id": "acme.push", "version": "1.0.0"}""");
        File.WriteAllText(Path.Combine(package, "android", "res", "values", "push.xml"), """<resources><string name="push_key">$(settings:push.Key)</string></resources>""");
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        File.WriteAllText(Path.Combine(_game, "settings", "push.json"), """{"abyssSettings": 1, "fields": {"Key": "orbit-key"}}""");
        new PlayerSettings { Product = "Orbit", AndroidPackage = "net.abyssengine.orbit" }.Write(_game);
        EditorViewModel editor = Editor();
        _worlds[^1].RegisterSettings<PushSettings>("Acme.Push.PushSettings", "Push", "push", new SettingsShape("Acme.Push.PushSettings", [new SettingsMember("Key", SettingsValueKind.Text, false, false)]) { Start = """{"Key":""}""" });
        editor.Refresh();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Android);
        editor.Build.FindAndroidTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return new AndroidTools("sdk", "ndk", "java", "gradle");
        };
        var publisher = new Publisher { Platform = GamePlatform.Android };
        editor.Build.Publisher = publisher;

        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Equal(AndroidPackageFiles.FolderIn(_game), publisher.Android!.Filled);
        Assert.Contains("<string name=\"push_key\">orbit-key</string>", File.ReadAllText(Path.Combine(publisher.Android.Filled!, "acme.push", "res", "values", "push.xml")), StringComparison.Ordinal);

        // Named nowhere, nothing is filled, and what the last build filled is gone.
        File.WriteAllText(Path.Combine(package, "android", "res", "values", "push.xml"), """<resources><string name="push_key">fixed</string></resources>""");
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);
        Assert.Null(publisher.Android!.Filled);
        Assert.False(Directory.Exists(AndroidPackageFiles.FolderIn(_game)));

        // Settings named that the project has not set stop it.
        File.WriteAllText(Path.Combine(package, "android", "res", "values", "push.xml"), """<resources><string name="push_key">$(settings:push.Key)</string></resources>""");
        File.Delete(Path.Combine(_game, "settings", "push.json"));
        editor.Build.StartDefault();
        GameBuilt unset = Built(editor);
        Assert.False(unset.Succeeded);
        Assert.Equal("the app could not be built: acme.push's android/res/values/push.xml names $(settings:push.Key), and Key of Push is not set: give it in Project Settings > Push", Assert.Single(unset.Errors));
    }

    /// <summary>
    /// For App Store Connect, where Build Settings ask: the app made for a device with Player's build
    /// number, a build server's over it, and what built it in its Info.plist; signed ad hoc, archived
    /// as builds/ios/Orbit.xcarchive with the app inside, and exported by Xcode for the App Store, the
    /// .ipa beside the archive and nothing else; no signing for a device asked; its icon compiled
    /// before it is signed. Without a team or an icon, or where what Xcode built it cannot be read,
    /// it is not built; an icon that cannot be compiled or a failed export stops the build, saying
    /// why; and Build And Run makes an app to install all the same.
    /// </summary>
    [Fact]
    public void ForAppStoreConnectTheAppIsArchivedAndExportedAsAnIpa()
    {
        new PlayerSettings { Product = "Orbit", Version = "2.0.1", IOSBundleIdentifier = "net.abyssengine.orbit", IOSBuildNumber = 7 }.Write(_game);
        BuildProfile builds = BuildProfiles.For(GamePlatform.IOS);
        builds.IOSAppStore = true;
        EditorViewModel editor = Editor();
        editor.Build.Profile = builds;
        var xcode = new IOSTools("/Applications/Xcode.app/Contents/Developer", "26.1");
        editor.Build.FindIOSTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return xcode;
        };
        var toolchain = new XcodeToolchain("2611", "17B100", "23B77", "25F84");
        editor.Build.ToolchainOf = (tools, simulator) => toolchain;
        editor.Build.SignForIOS = (tools, team, identifier, granting, work, stop) => throw new InvalidOperationException("an App Store build is signed by Xcode as it exports it");
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        GameBuilt Build(bool run)
        {
            editor.Build.ForRunning = run;
            editor.Build.StartDefault();
            return Built(editor);
        }

        Assert.Equal([GameBuilder.NoIOSTeam], Build(run: false).Errors);

        builds.IOSTeam = "5KP73JJQPH";
        Assert.Equal([GameBuilder.NoIOSIcon], Build(run: false).Errors);

        new PlayerSettings { Product = "Orbit", Version = "2.0.1", IOSBundleIdentifier = "net.abyssengine.orbit", IOSBuildNumber = 7, IOSIcon = new IconLayers(null, "#1d2a44", null) }.Write(_game);
        string written = File.ReadAllText(PlayerSettings.FileIn(_game));
        GameBuilt built = Build(run: false);

        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        string folder = Path.Combine(_game, "builds", "ios");
        Assert.Equal(Path.Combine(folder, "Orbit.ipa"), built.Executable);
        Assert.Equal(["Orbit.ipa", "Orbit.xcarchive"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(("ios-arm64", true, "5KP73JJQPH"), (publisher.IOS!.Runtime, publisher.IOS.AppStore, publisher.IOS.Team));
        Assert.Equal([Path.Combine(folder, "Orbit.app")], publisher.Signed);
        Assert.Equal(["icon", "signed", "exported"], publisher.Steps);
        (string archive, string options) = Assert.Single(publisher.Exported);
        Assert.Equal(Path.Combine(folder, "Orbit.xcarchive"), archive);
        Assert.Contains("<key>method</key>\n\t<string>app-store-connect</string>", options, StringComparison.Ordinal);
        Assert.Contains("<key>destination</key>\n\t<string>export</string>", options, StringComparison.Ordinal);
        Assert.Contains("<key>teamID</key>\n\t<string>5KP73JJQPH</string>", options, StringComparison.Ordinal);

        string app = Path.Combine(archive, "Products", "Applications", "Orbit.app");
        string plist = File.ReadAllText(Path.Combine(app, "Info.plist"));
        Assert.True(IOSBundle.ForDevice(app));
        Assert.Contains("<key>CFBundleVersion</key>\n\t<string>7</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<key>DTXcode</key>\n\t<string>2611</string>", plist, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(app, IOSBundle.ProfileName)));
        string archived = File.ReadAllText(Path.Combine(archive, "Info.plist"));
        Assert.Contains("<key>CFBundleVersion</key>\n\t\t<string>7</string>", archived, StringComparison.Ordinal);
        Assert.Contains("<string>Applications/Orbit.app</string>", archived, StringComparison.Ordinal);

        // A build server's build number over Player's, Player's file left as it was.
        editor.Build.CommandLine = new BuildOverrides(null, null, null, null, 12, BuildOverrides.IOSBuildNumberSwitch);
        Assert.True(Build(run: false).Succeeded);
        Assert.Contains("<key>CFBundleVersion</key>\n\t<string>12</string>", File.ReadAllText(Path.Combine(archive, "Products", "Applications", "Orbit.app", "Info.plist")), StringComparison.Ordinal);
        Assert.Equal(written, File.ReadAllText(PlayerSettings.FileIn(_game)));
        editor.Build.CommandLine = BuildOverrides.None;

        // The website's number, where the game keeps one online, asked with Player's.
        var asked = new List<(BuildStore Store, string App, int Desired)>();
        editor.Build.StoreNumber = (store, app, desired, stop) =>
        {
            asked.Add((store, app, desired));
            return Task.FromResult<StoreNumber?>(new StoreNumber(desired + 13, "abyss.test"));
        };
        Assert.True(Build(run: false).Succeeded);
        Assert.Equal([(BuildStore.AppStore, "net.abyssengine.orbit", 7)], asked);
        Assert.Contains("<key>CFBundleVersion</key>\n\t<string>20</string>", File.ReadAllText(Path.Combine(archive, "Products", "Applications", "Orbit.app", "Info.plist")), StringComparison.Ordinal);
        Assert.Equal(written, File.ReadAllText(PlayerSettings.FileIn(_game)));
        editor.Build.StoreNumber = null;

        publisher.IconProblem = "error: the catalog is damaged";
        Assert.Equal(["App Store Connect takes no app without an icon, and its own could not be compiled: error: the catalog is damaged"], Build(run: false).Errors);
        publisher.IconProblem = null;

        publisher.ExportProblem = "Xcode could not export the app for App Store Connect: No Accounts";
        GameBuilt refused = Build(run: false);
        Assert.Equal(["Xcode could not export the app for App Store Connect: No Accounts"], refused.Errors);
        publisher.ExportProblem = null;

        editor.Build.ToolchainOf = (_, _) => null;
        Assert.Contains("which App Store Connect reads of every upload", Assert.Single(Build(run: false).Errors), StringComparison.Ordinal);

        // Build And Run: an app for the Simulator, as Run On says, the App Store tick passed over.
        publisher.Exported.Clear();
        GameBuilt ran = Build(run: true);
        Assert.True(ran.Succeeded, string.Join("; ", ran.Errors));
        Assert.Equal(Path.Combine(folder, "Orbit.app"), ran.Executable);
        Assert.False(publisher.IOS!.AppStore);
        Assert.Empty(publisher.Exported);
    }

    /// <summary>
    /// Where Build Settings ask for it too, an App Store build is sent to App Store Connect once its
    /// .ipa is made: its archive exported again, to App Store Connect, and the build number it took,
    /// Player's, raised past in Player's file. A build server's number is sent and nothing raised; one
    /// App Store Connect refuses stops the build, saying so, the .ipa kept and nothing raised.
    /// </summary>
    [Fact]
    public void ForAppStoreConnectTheIpaIsSentAndPlayersBuildNumberRaised()
    {
        new PlayerSettings { Product = "Orbit", Version = "2.0.1", IOSBundleIdentifier = "net.abyssengine.orbit", IOSBuildNumber = 7, IOSIcon = new IconLayers(null, "#1d2a44", null) }.Write(_game);
        BuildProfile builds = BuildProfiles.For(GamePlatform.IOS);
        builds.IOSAppStore = true;
        builds.IOSUpload = true;
        builds.IOSTeam = "5KP73JJQPH";
        EditorViewModel editor = Editor();
        editor.Build.Profile = builds;
        editor.Build.FindIOSTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return new IOSTools("/Applications/Xcode.app/Contents/Developer", "26.1");
        };
        editor.Build.ToolchainOf = (_, _) => new XcodeToolchain("2611", "17B100", "23B77", "25F84");
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        GameBuilt Build()
        {
            editor.Build.StartDefault();
            return Built(editor);
        }

        GameBuilt sent = Build();

        Assert.True(sent.Succeeded, string.Join("; ", sent.Errors));
        Assert.Equal(7, sent.Uploaded);
        string folder = Path.Combine(_game, "builds", "ios");
        Assert.Equal(Path.Combine(folder, "Orbit.ipa"), sent.Executable);
        Assert.Equal(["Orbit.ipa", "Orbit.xcarchive"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(["icon", "signed", "exported", "exported"], publisher.Steps);
        Assert.Contains("<key>destination</key>\n\t<string>export</string>", publisher.Exported[0].Options, StringComparison.Ordinal);
        Assert.Contains("<key>destination</key>\n\t<string>upload</string>", publisher.Exported[1].Options, StringComparison.Ordinal);
        Assert.Equal(publisher.Exported[0].Archive, publisher.Exported[1].Archive);
        Assert.Equal(8, PlayerSettings.Read(_game).IOSBuildNumber);

        // A build server's number: sent, Player's left as it is.
        editor.Build.CommandLine = new BuildOverrides(null, null, null, null, 30, BuildOverrides.IOSBuildNumberSwitch);
        GameBuilt served = Build();
        Assert.True(served.Succeeded, string.Join("; ", served.Errors));
        Assert.Null(served.Uploaded);
        Assert.Equal(8, PlayerSettings.Read(_game).IOSBuildNumber);
        editor.Build.CommandLine = BuildOverrides.None;

        publisher.UploadProblem = "Xcode could not export the app for App Store Connect: The bundle version must be higher than the previously uploaded version.";
        GameBuilt refused = Build();
        Assert.Equal(["Orbit.ipa was made but App Store Connect did not take it: Xcode could not export the app for App Store Connect: The bundle version must be higher than the previously uploaded version."], refused.Errors);
        Assert.True(File.Exists(Path.Combine(folder, "Orbit.ipa")));
        Assert.Equal(8, PlayerSettings.Read(_game).IOSBuildNumber);
    }

    /// <summary>
    /// A build server's <c>--ios-upload</c> makes an iOS build for App Store Connect and sends it there whatever Build
    /// Settings say, Xcode signing in with its Build Profile's App Store Connect API key; a key missing a part stops the build,
    /// saying so.
    /// </summary>
    [Fact]
    public void IOSUploadSendsTheAppWithTheApiKey()
    {
        string p8 = Path.Combine(_game, "AuthKey_2X9R4HXF34.p8");
        File.WriteAllText(p8, "-----BEGIN PRIVATE KEY-----");
        new PlayerSettings
        {
            Product = "Orbit",
            Version = "2.0.1",
            IOSBundleIdentifier = "net.abyssengine.orbit",
            IOSBuildNumber = 7,
            IOSIcon = new IconLayers(null, "#1d2a44", null),
        }.Write(_game);
        static BuildProfile Keyed(string? id) => new("ios", "iOS", "iOS")
        {
            IOSTeam = "5KP73JJQPH",
            IOSApiKey = "AuthKey_2X9R4HXF34.p8",
            IOSApiKeyId = id,
            IOSApiIssuer = "57246542-96fe-1a63-e053-0824d011072a",
        };
        EditorViewModel editor = Editor();
        editor.Build.Profile = Keyed("2X9R4HXF34");
        editor.Build.FindIOSTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return new IOSTools("/Applications/Xcode.app/Contents/Developer", "26.1");
        };
        editor.Build.ToolchainOf = (_, _) => new XcodeToolchain("2611", "17B100", "23B77", "25F84");
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        editor.Build.CommandLine = BuildOverrides.None with { IOSUpload = true };
        GameBuilt Build()
        {
            editor.Build.StartDefault();
            return Built(editor);
        }

        GameBuilt sent = Build();

        Assert.True(sent.Succeeded, string.Join("; ", sent.Errors));
        Assert.Equal(7, sent.Uploaded);
        Assert.Equal(["icon", "signed", "exported", "exported"], publisher.Steps);
        Assert.Contains("<key>destination</key>\n\t<string>upload</string>", publisher.Exported[1].Options, StringComparison.Ordinal);
        Assert.Equal(new AppStoreConnectKey(p8, "2X9R4HXF34", "57246542-96fe-1a63-e053-0824d011072a"), publisher.IOS!.ApiKey);

        editor.Build.Profile = Keyed(null);
        Assert.Equal(["the app could not be built: the App Store Connect API key needs its .p8 file, its Key ID and its Issuer ID"], Build().Errors);
    }

    /// <summary>For iOS, the game's Identifier is its bundle identifier where iOS is given none of its own.</summary>
    [Fact]
    public void ForIOSTheIdentifierIsTheBundleIdentifier()
    {
        new PlayerSettings { Product = "Orbit", Identifier = "net.abyss-samples.orbit" }.Write(_game);
        var xcode = new IOSTools("/Applications/Xcode.app/Contents/Developer", "26.1");

        IOSChoice ios = GameBuilder.IOSOf(_game, BuildProfiles.For(GamePlatform.IOS), xcode);

        Assert.Equal("net.abyss-samples.orbit", ios.BundleIdentifier);
        Assert.True(ios.Simulator);
        Assert.Equal((ScreenOrientation.Landscape, true), (ios.Orientation, ios.StatusBarHidden));
    }

    /// <summary>
    /// For Android, the app is built with Player's Android and the tools found - its package name,
    /// its version, its orientation as its manifest says it - its pack in the folder for the build to
    /// put inside it, and the APK is what was built.
    /// </summary>
    [Fact]
    public void ForAndroidTheAppIsBuiltAsPlayerSays()
    {
        new PlayerSettings { Product = "Orbit", Version = "2.0.1", AndroidPackage = "net.abyssengine.orbit", AndroidOrientation = ScreenOrientation.Portrait }.Write(_game);
        EditorViewModel editor = Editor();
        var tools = new AndroidTools("sdk", "ndk", "java", "gradle");
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Android);
        editor.Build.FindAndroidTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return tools;
        };
        var publisher = new Publisher { Platform = GamePlatform.Android };
        editor.Build.Publisher = publisher;
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);

        Assert.True(built.Succeeded, string.Join("; ", built.Errors));
        Assert.Equal(Path.Combine(GameBuilder.FolderFor(_game, "android"), "Orbit.apk"), built.Executable);
        Assert.Equal(new AndroidChoice(tools, "net.abyssengine.orbit", "2.0.1", 20001, "sensorPortrait", true), publisher.Android);
        Assert.True(publisher.PackWasThere);

        // For x86-64 as well where Player says.
        Assert.False(GameBuilder.AndroidOf(_game, tools).X64);
        new PlayerSettings { Product = "Orbit", Version = "2.0.1", AndroidPackage = "net.abyssengine.orbit", AndroidX64 = true }.Write(_game);
        Assert.True(GameBuilder.AndroidOf(_game, tools).X64);

        // Its notices inside it, the game named in them, and none beside it.
        Assert.Contains("Orbit", publisher.AndroidNoticesGiven, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(GameBuilder.FolderFor(_game, "android"), ThirdPartyNotices.FileName)));

        // The game's Identifier is its package name where Android is given none of its own.
        new PlayerSettings { Product = "Orbit", Version = "2.0.1", Identifier = "net.abyssengine.moons" }.Write(_game);
        editor.Build.StartDefault();
        Assert.True(Built(editor).Succeeded);
        Assert.Equal("net.abyssengine.moons", publisher.Android?.Package);
    }

    /// <summary>
    /// For Android, the version code follows the Version until Player's is typed; a build server's
    /// environment tells one build its own, and the editor's command line over that, its Version too,
    /// which the pack's Player says, Player's file left as it was. One Google Play does not take, typed
    /// or told, or a Version none can be worked out of, stops the build before the pack, saying why.
    /// </summary>
    [Fact]
    public void ForAndroidTheVersionCodeFollowsTheVersionAndABuildServerOverridesIt()
    {
        new PlayerSettings { Product = "Orbit", Version = "1.2.3", AndroidPackage = "net.abyssengine.orbit" }.Write(_game);
        string written = File.ReadAllText(PlayerSettings.FileIn(_game));
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Android);
        editor.Build.FindAndroidTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return new AndroidTools("sdk", "ndk", "java", "gradle");
        };
        var publisher = new Publisher { Platform = GamePlatform.Android };
        editor.Build.Publisher = publisher;
        GameBuilt Build()
        {
            editor.Build.StartDefault();
            return Built(editor);
        }

        Assert.True(Build().Succeeded);
        Assert.Equal(("1.2.3", 10203), (publisher.Android?.Version, publisher.Android?.VersionCode));

        Dictionary<string, string> environment = new() { [BuildOverrides.AndroidVersionCodeVariable] = "900", [BuildOverrides.VersionVariable] = "1.3.0" };
        editor.Build.Environment = name => environment.GetValueOrDefault(name);
        Assert.True(Build().Succeeded);
        Assert.Equal(("1.3.0", 900), (publisher.Android?.Version, publisher.Android?.VersionCode));
        Assert.Equal("1.3.0", Packed(editor).Version);

        editor.Build.CommandLine = new BuildOverrides(null, null, 1000, BuildOverrides.AndroidVersionCodeSwitch);
        Assert.True(Build().Succeeded);
        Assert.Equal(("1.3.0", 1000), (publisher.Android?.Version, publisher.Android?.VersionCode));
        Assert.Equal(written, File.ReadAllText(PlayerSettings.FileIn(_game)));

        environment[BuildOverrides.AndroidVersionCodeVariable] = "lots";
        GameBuilt told = Build();
        Assert.False(told.Succeeded);
        Assert.Contains($"{BuildOverrides.AndroidVersionCodeVariable} gives the version code 'lots'", Assert.Single(told.Errors), StringComparison.Ordinal);

        environment.Clear();
        editor.Build.CommandLine = BuildOverrides.None;
        new PlayerSettings { Product = "Orbit", Version = "1.100.0", AndroidPackage = "net.abyssengine.orbit" }.Write(_game);
        Assert.Contains("no version code can be worked out of the Version 1.100.0", Assert.Single(Build().Errors), StringComparison.Ordinal);

        new PlayerSettings { Product = "Orbit", Version = "1.100.0", AndroidPackage = "net.abyssengine.orbit", AndroidVersionCode = 0 }.Write(_game);
        Assert.Contains("Google Play takes no version code", Assert.Single(Build().Errors), StringComparison.Ordinal);

        new PlayerSettings { Product = "Orbit", Version = "1.100.0", AndroidPackage = "net.abyssengine.orbit", AndroidVersionCode = 42 }.Write(_game);
        Assert.True(Build().Succeeded);
        Assert.Equal(42, publisher.Android?.VersionCode);
    }

    /// <summary>
    /// An App Bundle, which goes to Google Play, is made with the version code the website gives, asked with Player's;
    /// with Player's where the game keeps none online or the website cannot be asked, Player's file left as it was. An
    /// APK, and Build And Run, ask nothing.
    /// </summary>
    [Fact]
    public void AnAppBundlesVersionCodeIsTheWebsites()
    {
        new PlayerSettings { Product = "Orbit", Version = "1.2.3", AndroidPackage = "net.abyssengine.orbit" }.Write(_game);
        string written = File.ReadAllText(PlayerSettings.FileIn(_game));
        EditorViewModel editor = Editor();
        BuildProfile android = BuildProfiles.For(GamePlatform.Android);
        editor.Build.Profile = android;
        editor.Build.FindAndroidTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return new AndroidTools("sdk", "ndk", "java", "gradle");
        };
        var publisher = new Publisher { Platform = GamePlatform.Android };
        editor.Build.Publisher = publisher;
        var asked = new List<(BuildStore Store, string App, int Desired)>();
        StoreNumber? answer = new(10250, "abyss.test");
        SiteException? refusal = null;
        editor.Build.StoreNumber = (store, app, desired, stop) =>
        {
            asked.Add((store, app, desired));
            return refusal is null ? Task.FromResult<StoreNumber?>(answer) : Task.FromException<StoreNumber?>(refusal);
        };
        GameBuilt Build(bool run = false)
        {
            editor.Build.ForRunning = run;
            editor.Build.StartDefault();
            return Built(editor);
        }

        Assert.True(Build().Succeeded);
        Assert.Empty(asked);
        Assert.Equal(10203, publisher.Android?.VersionCode);

        android.AndroidAppBundle = true;
        Assert.True(Build().Succeeded);
        Assert.Equal([(BuildStore.GooglePlay, "net.abyssengine.orbit", 10203)], asked);
        Assert.Equal(10250, publisher.Android?.VersionCode);

        Assert.True(Build(run: true).Succeeded);
        Assert.Single(asked);
        Assert.Equal(10203, publisher.Android?.VersionCode);

        answer = null;
        Assert.True(Build().Succeeded);
        Assert.Equal(10203, publisher.Android?.VersionCode);

        refusal = new SiteException("abyss.test cannot be reached");
        Assert.True(Build().Succeeded);
        Assert.Equal(10203, publisher.Android?.VersionCode);
        Assert.Equal(3, asked.Count);
        Assert.Equal(written, File.ReadAllText(PlayerSettings.FileIn(_game)));
    }

    /// <summary>
    /// A build of a profile takes the fields of Player it sets over Player's file - an Android package name and version
    /// code - and the command line's over those; what Android refuses of the profile's is refused before compiling, as
    /// Player's own is.
    /// </summary>
    [Fact]
    public void AProfilesPlayerIsBuiltUnderTheCommandLine()
    {
        new PlayerSettings { Product = "Orbit", Version = "1.2.3", AndroidPackage = "net.abyssengine.orbit" }.Write(_game);
        EditorViewModel editor = Editor();
        BuildProfile google = BuildProfiles.For(GamePlatform.Android);
        google.Player.Set(PlayerField.AndroidPackage, "net.abyssengine.orbit.google");
        google.Player.Set(PlayerField.AndroidVersionCode, 77);
        editor.Build.Profile = google;
        editor.Build.FindAndroidTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return new AndroidTools("sdk", "ndk", "java", "gradle");
        };
        var publisher = new Publisher { Platform = GamePlatform.Android };
        editor.Build.Publisher = publisher;
        GameBuilt Build()
        {
            editor.Build.StartDefault();
            return Built(editor);
        }

        Assert.True(Build().Succeeded);
        Assert.Equal(("net.abyssengine.orbit.google", 77), (publisher.Android?.Package, publisher.Android?.VersionCode));
        Assert.Equal("net.abyssengine.orbit.google", Packed(editor).AndroidPackage);

        editor.Build.CommandLine = new BuildOverrides(null, null, 1000, BuildOverrides.AndroidVersionCodeSwitch);
        Assert.True(Build().Succeeded);
        Assert.Equal(("net.abyssengine.orbit.google", 1000), (publisher.Android?.Package, publisher.Android?.VersionCode));

        editor.Build.CommandLine = BuildOverrides.None;
        google.Player.Set(PlayerField.AndroidPackage, "not a package");
        Assert.Contains("Android takes no package name not a package", Assert.Single(Build().Errors), StringComparison.Ordinal);
        Assert.Equal("net.abyssengine.orbit", PlayerSettings.Read(_game).AndroidPackage);
    }

    /// <summary>
    /// For Android, Build makes an App Bundle where Build Settings ask for one and Build And Run an APK
    /// all the same; the app is signed with its Build Profile's release key once its keystore opens with its
    /// password and holds the key, and with the debug key with the release key off; a keystore that
    /// does not open, or holds no such key, stops the build before the pack, saying why.
    /// </summary>
    [Fact]
    public void ForAndroidTheAppIsAnAppBundleWhereAskedAndSignedWithTheProfilesKey()
    {
        string keystore = Path.Combine(_game, "orbit.keystore");
        File.WriteAllText(keystore, "a keystore");
        new PlayerSettings { Product = "Orbit", Version = "1.0.0", AndroidPackage = "net.abyssengine.orbit" }.Write(_game);
        EditorViewModel editor = Editor();
        var signed = new BuildProfile("android", "Android", "Android") { AndroidAppBundle = true, AndroidReleaseKey = true, AndroidKeystore = "orbit.keystore", AndroidKeyAlias = "orbit" };
        editor.Build.Profile = signed;
        editor.Build.FindAndroidTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return new AndroidTools("sdk", "ndk", "java", "gradle");
        };
        Dictionary<string, string> environment = new() { [AndroidSigning.KeystorePasswordVariable] = "hunter22" };
        editor.Build.Signing = new AndroidSigning(() => null, name => environment.GetValueOrDefault(name));
        (IReadOnlyList<string> Aliases, string? Problem) listed = (["orbit"], null);
        List<(string Java, string Keystore, string Password)> opened = [];
        editor.Build.ListKeys = (java, path, password) =>
        {
            opened.Add((java, path, password));
            return listed;
        };
        var publisher = new Publisher { Platform = GamePlatform.Android };
        editor.Build.Publisher = publisher;
        GameBuilt Build(bool run)
        {
            editor.Build.ForRunning = run;
            editor.Build.StartDefault();
            return Built(editor);
        }

        GameBuilt bundled = Build(run: false);
        Assert.True(bundled.Succeeded, string.Join("; ", bundled.Errors));
        Assert.True(publisher.Android?.AppBundle);
        Assert.Equal(new AndroidKey(keystore, "orbit", "hunter22", "hunter22"), publisher.Android?.Key);
        Assert.Equal(("java", keystore, "hunter22"), Assert.Single(opened));
        Assert.Equal(Path.Combine(GameBuilder.FolderFor(_game, "android"), "Orbit.aab"), publisher.Android?.Built(GameBuilder.FolderFor(_game, "android"), "Orbit"));

        Assert.True(Build(run: true).Succeeded);
        Assert.False(publisher.Android?.AppBundle);

        listed = ([], "orbit.keystore could not be opened with its password: keystore password was incorrect");
        Assert.Contains("keystore password was incorrect", Assert.Single(Build(run: false).Errors), StringComparison.Ordinal);

        listed = (["other"], null);
        Assert.Contains("holds no key orbit, only other", Assert.Single(Build(run: false).Errors), StringComparison.Ordinal);

        signed.AndroidReleaseKey = false;
        Assert.True(Build(run: false).Succeeded);
        Assert.Null(publisher.Android?.Key);
    }

    /// <summary>
    /// Where Build Settings ask for it, an App Bundle is uploaded to their Google Play track with the profile's Google Play key
    /// once it is made, and Player's version code raised past the one Google Play took. A build server's track over
    /// theirs, its own version code sent and nothing raised. No key, or the debug key, stops the build before the pack;
    /// Google Play's refusal stops it after, saying so; Build And Run uploads nothing.
    /// </summary>
    [Fact]
    public void AnAppBundleIsUploadedToGooglePlayAndTheVersionCodeRaised()
    {
        File.WriteAllText(Path.Combine(_game, "orbit.keystore"), "a keystore");
        File.WriteAllText(Path.Combine(_game, "play.json"), """{ "type": "service_account", "client_email": "uploader@orbit.iam.gserviceaccount.com", "private_key": "a key" }""");
        new PlayerSettings { Product = "Orbit", Version = "1.2.3", AndroidPackage = "net.abyssengine.orbit" }.Write(_game);
        var profile = new BuildProfile("android", "Android", "Android")
        {
            AndroidAppBundle = true,
            AndroidUpload = true,
            AndroidTrack = "beta",
            AndroidReleaseKey = true,
            AndroidKeystore = "orbit.keystore",
            AndroidKeyAlias = "orbit",
        };
        void Keys(bool release, string? play)
        {
            profile.AndroidReleaseKey = release;
            profile.AndroidGooglePlayKey = play;
        }

        EditorViewModel editor = Editor();
        editor.Build.Profile = profile;
        editor.Build.FindAndroidTools = (out IReadOnlyList<string> missing) =>
        {
            missing = [];
            return new AndroidTools("sdk", "ndk", "java", "gradle");
        };
        Dictionary<string, string> environment = new() { [AndroidSigning.KeystorePasswordVariable] = "hunter22" };
        editor.Build.Signing = new AndroidSigning(() => null, name => environment.GetValueOrDefault(name));
        editor.Build.ListKeys = (java, path, password) => (["orbit"], null);
        var publisher = new Publisher { Platform = GamePlatform.Android };
        editor.Build.Publisher = publisher;
        List<(GooglePlayKey Key, string Package, string Bundle, string Track)> uploads = [];
        string? refusal = null;
        editor.Build.UploadToGooglePlay = (key, package, bundle, track, stop) =>
        {
            uploads.Add((key, package, bundle, track));
            return refusal is null ? Task.FromResult(10203) : Task.FromException<int>(new GooglePlayException(refusal));
        };
        GameBuilt Build(bool run = false)
        {
            editor.Build.ForRunning = run;
            editor.Build.StartDefault();
            return Built(editor);
        }

        Assert.Equal([GameBuilder.NoGooglePlayKey], Build().Errors);
        Assert.Empty(uploads);

        Keys(release: true, play: "play.json");
        GameBuilt sent = Build();
        Assert.True(sent.Succeeded, string.Join("; ", sent.Errors));
        (GooglePlayKey key, string package, string bundle, string track) = Assert.Single(uploads);
        Assert.Equal(("uploader@orbit.iam.gserviceaccount.com", "net.abyssengine.orbit", sent.Executable, "beta"), (key.ClientEmail, package, bundle, track));
        Assert.True(publisher.Android?.AppBundle);
        Assert.Equal((10203, GamePlatform.Android), (sent.Uploaded, sent.Platform));
        Assert.Equal(10204, PlayerSettings.Read(_game).AndroidVersionCode);

        // A build server's track and version code: its code sent, Player's left as it is.
        editor.Build.CommandLine = new BuildOverrides(null, null, 20000, BuildOverrides.AndroidVersionCodeSwitch) { GooglePlayTrack = "internal" };
        GameBuilt served = Build();
        Assert.True(served.Succeeded, string.Join("; ", served.Errors));
        Assert.Equal(("internal", 20000), (uploads[^1].Track, publisher.Android?.VersionCode));
        Assert.Null(served.Uploaded);
        Assert.Equal(10204, PlayerSettings.Read(_game).AndroidVersionCode);
        editor.Build.CommandLine = BuildOverrides.None;

        refusal = "APK specifies a version code that has already been used";
        Assert.Equal([$"{Path.GetFileName(sent.Executable)} was made but Google Play did not take it: APK specifies a version code that has already been used"], Build().Errors);
        Assert.Equal(10204, PlayerSettings.Read(_game).AndroidVersionCode);
        refusal = null;

        uploads.Clear();
        Assert.True(Build(run: true).Succeeded);
        Assert.Empty(uploads);

        Keys(release: false, play: "play.json");
        Assert.Equal([GameBuilder.GooglePlayNeedsReleaseKey], Build().Errors);
        Assert.Empty(uploads);
    }

    /// <summary>
    /// An Android app's adaptive icon is written as its project's resources: each layer at every
    /// density, a color's own resource, the monochrome layer where there is one, and the icon naming
    /// them; the Default Icon as the background, inset to what a launcher shows, until any layer is
    /// set; none with no icon at all. The Mac app's icon is its layers on Apple's plate; an iOS app's,
    /// its layers filling an opaque square 1024 pixels on a side, the Default Icon filling it until any
    /// is set, none with no icon at all.
    /// </summary>
    [Fact]
    public void EachPlatformsIconIsMadeOfItsLayers()
    {
        File.Copy(Logo(256), Path.Combine(Assets, "logo.png"));
        File.Copy(Logo(64), Path.Combine(Assets, "front.png"));
        AssetDatabase database = AssetDatabase.Open(Assets);
        var logo = new SettingsImage("logo.png", AssetGuid.None);
        var front = new SettingsImage("front.png", AssetGuid.None);

        Assert.Null(GameBuilder.AndroidIcons(_game, database));

        new PlayerSettings { Icon = logo }.Write(_game);
        string res = Assert.IsType<string>(GameBuilder.AndroidIcons(_game, database));
        string adaptive = File.ReadAllText(Path.Combine(res, "mipmap-anydpi-v26", "ic_launcher.xml"));
        Assert.Contains("<background android:drawable=\"@mipmap/ic_launcher_background\" />", adaptive, StringComparison.Ordinal);
        Assert.Contains("@android:color/transparent", adaptive, StringComparison.Ordinal);
        foreach ((string density, int size) in LayeredIcon.AndroidSizes)
        {
            byte[] layer = File.ReadAllBytes(Path.Combine(res, $"mipmap-{density}", "ic_launcher_background.png"));
            Assert.Equal(LayeredIcon.AndroidLayerPng(Path.Combine(Assets, "logo.png"), size, inset: true), layer);
        }

        new PlayerSettings { Icon = logo, AndroidIcon = new IconLayers(null, "#1d2a44", front, front) }.Write(_game);
        res = Assert.IsType<string>(GameBuilder.AndroidIcons(_game, database));
        adaptive = File.ReadAllText(Path.Combine(res, "mipmap-anydpi-v26", "ic_launcher.xml"));
        Assert.Contains("@color/ic_launcher_background", adaptive, StringComparison.Ordinal);
        Assert.Contains("<foreground android:drawable=\"@mipmap/ic_launcher_foreground\" />", adaptive, StringComparison.Ordinal);
        Assert.Contains("<monochrome android:drawable=\"@mipmap/ic_launcher_monochrome\" />", adaptive, StringComparison.Ordinal);
        Assert.Contains("<color name=\"ic_launcher_background\">#1d2a44</color>", File.ReadAllText(Path.Combine(res, "values", "ic_launcher_colors.xml")), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(res, "mipmap-xxxhdpi", "ic_launcher_background.png")), "the background a color, its image of before gone");
        Assert.True(File.Exists(Path.Combine(res, "mipmap-xxxhdpi", "ic_launcher_monochrome.png")));

        // The Mac's: its layers on the plate, at every size an app carries.
        new PlayerSettings { Product = "Orbit", Icon = logo, MacBundleIdentifier = "net.abyss-samples.orbit", MacIcon = new IconLayers(null, "#1d2a44", front) }.Write(_game);
        string folder = Directory.CreateDirectory(Path.Combine(_game, "builds", "macos")).FullName;
        File.WriteAllText(Path.Combine(folder, "Orbit"), "a game");
        string app = GameBuilder.Bundle(_game, database, folder, "Orbit");
        byte[] icns = File.ReadAllBytes(Path.Combine(app, "Contents", "Resources", "Orbit.icns"));
        byte[] plate = LayeredIcon.MacPng(null, 0x1D2A44FF, Path.Combine(Assets, "front.png"), 256);
        Assert.True(icns.AsSpan().IndexOf(plate) >= 0, "the plate at 256 among the icon's sizes");

        // iOS's: the Default Icon filling the square until a layer is set, then the layers.
        Assert.Equal(LayeredIcon.IOSPng(Path.Combine(Assets, "logo.png"), 0xFFFFFFFF, null, 1024), GameBuilder.IOSIcon(_game, database));
        new PlayerSettings { Product = "Orbit", Icon = logo, IOSIcon = new IconLayers(null, "#1d2a44", front) }.Write(_game);
        byte[] square = Assert.IsType<byte[]>(GameBuilder.IOSIcon(_game, database));
        Assert.Equal(LayeredIcon.IOSPng(null, 0x1D2A44FF, Path.Combine(Assets, "front.png"), 1024), square);
        Assert.Equal((1024, 1024), PngSize(square));
        new PlayerSettings { Product = "Orbit" }.Write(_game);
        Assert.Null(GameBuilder.IOSIcon(_game, database));
    }

    /// <summary>A PNG's width and height, as its header says them.</summary>
    private static (int Width, int Height) PngSize(byte[] png) =>
        (System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));

    /// <summary>What the last build's main pack says of Player.</summary>
    private static PlayerSettings Packed(EditorViewModel editor)
    {
        using Pack pack = Pack.Open(Path.Combine(Assert.IsType<GameBuilt>(editor.Build.Last).Folder, Pack.Main));
        return PlayerSettings.Parse(System.Text.Encoding.UTF8.GetString(pack.Read(PlayerSettings.PathName)!));
    }

    /// <summary>
    /// For Android, a game whose Player gives no package name, or one Android refuses, or a computer
    /// without Android's tools, is not built: the build stops at once, before the pack, saying why.
    /// </summary>
    [Fact]
    public void ForAndroidAGameIsNotBuiltWithoutAPackageNameOrTheTools()
    {
        EditorViewModel editor = Editor();
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Android);
        editor.Build.FindAndroidTools = (out IReadOnlyList<string> missing) =>
        {
            missing = ["the Android NDK 27 or newer, which Android Studio's SDK Manager installs", "Gradle"];
            return null;
        };
        var publisher = new Publisher { Platform = GamePlatform.Android };
        editor.Build.Publisher = publisher;

        new PlayerSettings { Product = "Orbit" }.Write(_game);
        editor.Build.StartDefault();
        Assert.Equal([GameBuilder.NoAndroidPackage], Built(editor).Errors);

        new PlayerSettings { Product = "Orbit", AndroidPackage = "net.abyss-engine.orbit" }.Write(_game);
        editor.Build.StartDefault();
        string typed = Assert.Single(Built(editor).Errors);
        Assert.StartsWith("Android takes no package name net.abyss-engine.orbit", typed, StringComparison.Ordinal);
        Assert.EndsWith("It is Project Settings > Player > Android's Package Name", typed, StringComparison.Ordinal);

        // The Identifier Android follows, where it refuses it, is said as the Identifier.
        new PlayerSettings { Product = "Orbit", Identifier = "net.abyss-engine.orbit" }.Write(_game);
        editor.Build.StartDefault();
        Assert.EndsWith("give Android a Package Name of its own", Assert.Single(Built(editor).Errors), StringComparison.Ordinal);

        new PlayerSettings { Product = "Orbit", AndroidPackage = "net.abyssengine.orbit" }.Write(_game);
        editor.Build.StartDefault();
        GameBuilt built = Built(editor);
        Assert.Equal(["building for Android needs the Android NDK 27 or newer, which Android Studio's SDK Manager installs; Gradle"], built.Errors);
        Assert.Null(built.Pack);
        Assert.Null(publisher.Android);
    }

    /// <summary>A scene the build opens that could not be read stops it before the executable, saying which.</summary>
    [Fact]
    public void AnUnreadableSceneStopsTheBuild()
    {
        File.WriteAllText(Path.Combine(Assets, "scenes", "level.scene"), """{ "abyssScene": 1, "entities": [ """);

        EditorViewModel editor = Editor();
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        editor.Build.Start(Output);
        GameBuilt built = Built(editor);

        Assert.False(built.Succeeded);
        Assert.StartsWith("the pack was not made: scenes/level.scene could not be read: ", Assert.Single(built.Errors), StringComparison.Ordinal);
        Assert.Null(publisher.Name);
        Assert.False(File.Exists(Path.Combine(Output, Pack.Main)));
    }

    /// <summary>A game is named the same wherever it is built: what Windows refuses in a file's name taken out on every platform.</summary>
    [Fact]
    public void AGameIsNamedTheSameOnEveryPlatform() =>
        Assert.Equal("Orbit the game", GameBuilder.NameFor("Orbit: the <game>?", _game));

    /// <summary>An icon that is no image stops the build before the executable, saying which.</summary>
    [Fact]
    public void AnIconThatIsNoImageStopsTheBuild()
    {
        File.WriteAllText(Path.Combine(Assets, "broken.png"), "not an image");
        new PlayerSettings { Icon = new SettingsImage("broken.png", AssetGuid.None) }.Write(_game);

        EditorViewModel editor = Editor();
        var publisher = new Publisher();
        editor.Build.Publisher = publisher;
        editor.Build.Start(Output);
        GameBuilt built = Built(editor);

        Assert.False(built.Succeeded);
        string error = Assert.Single(built.Errors);
        Assert.StartsWith("the executable's details and icon could not be made: ", error, StringComparison.Ordinal);
        Assert.Contains("broken.png", error, StringComparison.Ordinal);
        Assert.Null(publisher.Name);
    }

    /// <summary>The kind of each entry of a resource file, in its order.</summary>
    private static List<int> Kinds(byte[] file)
    {
        var kinds = new List<int>();
        for (int at = 0; at < file.Length;)
        {
            int size = BitConverter.ToInt32(file, at);
            kinds.Add(BitConverter.ToUInt16(file, at + 10));
            at = (at + 32 + size + 3) & ~3;
        }

        return kinds;
    }

    /// <summary>What a game's project would do, without compiling anything: writes the executable, or refuses.</summary>
    private sealed class Publisher : IPlayerPublisher
    {
        public string? Refusal { get; init; }

        public string? Folder { get; private set; }

        public string? Name { get; private set; }

        public string? Resources { get; private set; }

        /// <summary>What it says the game carries.</summary>
        public IReadOnlyList<ThirdPartyNotice> Carried { get; init; } = [];

        /// <summary>Why it cannot say what the game carries, where it cannot.</summary>
        public string? Unknowable { get; init; }

        /// <summary>How many times it was asked what the game carries.</summary>
        public int Asked { get; private set; }

        /// <summary>What it says beside a game it built: NativeAOT's warnings of a NuGet package.</summary>
        public IReadOnlyList<string> Said { get; init; } = [];

        /// <summary>Whether it goes on until it is told to stop, as a build compiling the engine seems to.</summary>
        public bool Held { get; init; }

        /// <summary>Whether, held, it was told to stop.</summary>
        public bool Told { get; private set; }

        /// <summary>The platform it builds for, which its executable is named as: Windows unless a test says.</summary>
        public GamePlatform Platform { get; init; } = GamePlatform.Windows;

        /// <summary>The apps it was asked to sign, in order.</summary>
        public List<string> Signed { get; } = [];

        /// <summary>The ids of the packages the build was told it leaves out; null before one was.</summary>
        public IReadOnlyList<string>? LeftOut { get; private set; }

        /// <summary>The symbols the build was told it compiles with; null before one was.</summary>
        public IReadOnlyList<string>? Defines { get; private set; }

        /// <summary>The engine's modules the build was told it found in what the game packs; null before one was.</summary>
        public IReadOnlyList<string>? Modules { get; private set; }

        /// <summary>The engine's modules its build says it built the executable with; none said unless a test says.</summary>
        public IReadOnlyList<string>? BuiltWith { get; init; }

        public void Building(BuildProfile profile, IReadOnlyList<string> leftOut, IReadOnlyList<string> modules)
        {
            Defines = [.. profile.Defines];
            LeftOut = leftOut;
            Modules = modules;
        }

        public PlayerPublished Publish(string folder, string name, string? resources, CancellationToken stop)
        {
            Folder = folder;
            Name = name;
            Resources = resources;
            if (Held)
            {
                Told = stop.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
                return new PlayerPublished(null, ["held"], TimeSpan.Zero);
            }

            if (Refusal is { } refused)
            {
                return new PlayerPublished(null, [refused], TimeSpan.Zero);
            }

            string executable = Path.Combine(folder, Platform == GamePlatform.Windows ? name + ".exe" : name);
            File.WriteAllText(executable, "a game");
            if (Platform == GamePlatform.Mac)
            {
                // A package's library, which the build puts beside the executable.
                File.WriteAllText(Path.Combine(folder, "libbox2d.dylib"), "a library");
            }

            return new PlayerPublished(executable, [], TimeSpan.FromSeconds(1)) { Notes = Said, Modules = BuiltWith };
        }

        /// <summary>Whether, asked to build for the web, the game's pack was in the folder already.</summary>
        public bool PackWasThere { get; private set; }

        /// <summary>The page it was asked to build the game for the web on.</summary>
        public WebPageChoice? Page { get; private set; }

        /// <summary>The app it was asked to build for Android.</summary>
        public AndroidChoice? Android { get; private set; }

        /// <summary>The notices it was given to put inside the app, asked between its compiling and its making; null for none.</summary>
        public string? AndroidNoticesGiven { get; private set; }

        public PlayerPublished PublishForAndroid(string folder, string name, AndroidChoice android, Func<string?> notices, CancellationToken stop)
        {
            Android = android;
            AndroidNoticesGiven = notices();
            Folder = folder;
            Name = name;
            PackWasThere = File.Exists(Path.Combine(folder, Pack.Main));
            string apk = Path.Combine(folder, name + ".apk");
            File.WriteAllText(apk, "a game's app");
            return new PlayerPublished(apk, [], TimeSpan.FromSeconds(1));
        }

        public PlayerPublished PublishForWeb(string folder, string name, WebPageChoice choice, CancellationToken stop)
        {
            Page = choice;
            Folder = folder;
            Name = name;
            PackWasThere = File.Exists(Path.Combine(folder, Pack.Main));
            if (Refusal is { } refused)
            {
                return new PlayerPublished(null, [refused], TimeSpan.Zero);
            }

            string page = Path.Combine(folder, "index.html");
            File.WriteAllText(page, "a game's page");
            return new PlayerPublished(page, [], TimeSpan.FromSeconds(1)) { Notes = Said };
        }

        public IReadOnlyList<string> Sign(string app, string? entitlements = null, string? identity = null, bool notarized = false)
        {
            Signed.Add(app);
            Steps.Add("signed");
            SignedWith = entitlements is null ? null : File.ReadAllText(entitlements);
            SignedBy = identity;
            SignedToNotarize = notarized;
            return [];
        }

        /// <summary>Whether the last app was signed to be notarized.</summary>
        public bool SignedToNotarize { get; private set; }

        public IReadOnlyList<string> Notarize(string app, AppStoreConnectKey key, CancellationToken stop)
        {
            Notarized.Add((app, key));
            Steps.Add("notarized");
            return NotaryRefusal is null ? [] : [NotaryRefusal];
        }

        /// <summary>The apps it was asked to notarize, each with the key it was to be sent with.</summary>
        public List<(string App, AppStoreConnectKey Key)> Notarized { get; } = [];

        /// <summary>What it says the notary service answered; nothing, taken, unless a test says.</summary>
        public string? NotaryRefusal { get; set; }

        /// <summary>The entitlements the last app signed ad hoc was signed with, as its plist says them; null for none.</summary>
        public string? SignedWith { get; private set; }

        /// <summary>The identity the last app was signed by, its certificate's SHA-1; null for ad hoc.</summary>
        public string? SignedBy { get; private set; }

        /// <summary>What it was asked to do to an app, in order: its icon compiled, signed.</summary>
        public List<string> Steps { get; } = [];

        /// <summary>The apps it was asked to compile an icon into, each with its catalog.</summary>
        public List<(string App, string Catalog)> CompiledIcons { get; } = [];

        /// <summary>What it says went wrong compiling an icon; nothing unless a test says.</summary>
        public string? IconProblem { get; set; }

        /// <summary>What each Mac icon of Apple's newer layers it was asked to compile said, its <c>icon.json</c>, with its images' names.</summary>
        public List<(string Json, string[] Images)> GlassIcons { get; } = [];

        /// <summary>Whether it says this Mac has no Xcode to compile a Mac icon with.</summary>
        public bool NoXcode { get; init; }

        public IReadOnlyList<string>? CompileMacIcon(string icon, string output, string partial)
        {
            GlassIcons.Add((File.ReadAllText(Path.Combine(icon, "icon.json")), [.. Directory.EnumerateFiles(Path.Combine(icon, "Assets")).Select(Path.GetFileName).Order().OfType<string>()]));
            Steps.Add("glass icon");
            if (NoXcode)
            {
                return null;
            }

            // As actool writes them: the catalog, its own flat icon beside it, and the partial plist.
            File.WriteAllText(Path.Combine(output, MacBundle.AssetCatalog), "a catalog");
            File.WriteAllText(Path.Combine(output, MacBundle.GlassIconName + ".icns"), "actool's flat icon");
            File.WriteAllText(partial, "<plist version=\"1.0\"><dict><key>CFBundleIconFile</key><string>AppIcon</string><key>CFBundleIconName</key><string>AppIcon</string></dict></plist>");
            return [];
        }

        /// <summary>The archives it was asked to export, each with what its options said.</summary>
        public List<(string Archive, string Options)> Exported { get; } = [];

        /// <summary>What it says went wrong exporting an archive; nothing unless a test says.</summary>
        public string? ExportProblem { get; set; }

        /// <summary>What it says went wrong sending an archive to App Store Connect; nothing unless a test says.</summary>
        public string? UploadProblem { get; set; }

        public IReadOnlyList<string> ExportIOS(string archive, string options, string exported, IOSChoice ios, CancellationToken stop)
        {
            string said = File.ReadAllText(options);
            Exported.Add((archive, said));
            Steps.Add("exported");
            if (ExportProblem is { } problem)
            {
                return [problem];
            }

            if (said.Contains("<string>upload</string>", StringComparison.Ordinal))
            {
                return UploadProblem is { } refused ? [refused] : [];
            }

            File.WriteAllText(Path.Combine(exported, Path.GetFileNameWithoutExtension(archive) + ".ipa"), "an ipa");
            File.WriteAllText(Path.Combine(exported, "Packaging.log"), "what Xcode did");
            return [];
        }

        public IReadOnlyList<string> CompileIOSAssets(string app, string catalog, string partial, IOSChoice ios)
        {
            CompiledIcons.Add((app, catalog));
            Steps.Add("icon");
            if (IconProblem is { } problem)
            {
                return [problem];
            }

            File.WriteAllText(partial, "<plist version=\"1.0\"><dict><key>CFBundleIcons</key><dict><key>CFBundlePrimaryIcon</key><dict><key>CFBundleIconName</key><string>AppIcon</string></dict></dict></dict></plist>");
            return [];
        }

        public IReadOnlyList<ThirdPartyNotice> Notices()
        {
            Asked++;
            return Unknowable is { } why ? throw new InvalidOperationException(why) : Carried;
        }

        /// <summary>How many times it was asked what a page for the web carries.</summary>
        public int AskedForWeb { get; private set; }

        public IReadOnlyList<ThirdPartyNotice> WebNotices()
        {
            AskedForWeb++;
            return Unknowable is { } why ? throw new InvalidOperationException(why) : Carried;
        }

        /// <summary>The app it was asked to build for iOS.</summary>
        public IOSChoice? IOS { get; private set; }

        public PlayerPublished PublishForIOS(string folder, string name, IOSChoice ios, CancellationToken stop)
        {
            IOS = ios;
            Folder = folder;
            Name = name;
            PackWasThere = File.Exists(Path.Combine(folder, Pack.Main));
            string executable = Path.Combine(folder, name);
            File.WriteAllText(executable, "a game");
            return new PlayerPublished(executable, [], TimeSpan.FromSeconds(1));
        }

        /// <summary>The apps it was asked to sign for a device, each with the identity and the entitlements' text.</summary>
        public List<(string App, string Identity, string Entitlements)> SignedForDevice { get; } = [];

        public IReadOnlyList<string> SignForDevice(string app, string identity, string entitlements)
        {
            SignedForDevice.Add((app, identity, File.ReadAllText(entitlements)));
            return [];
        }

        /// <summary>How many times it was asked what an executable for iOS carries.</summary>
        public int AskedForIOS { get; private set; }

        public IReadOnlyList<ThirdPartyNotice> IOSNotices()
        {
            AskedForIOS++;
            return Carried;
        }
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
