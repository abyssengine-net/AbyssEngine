using System.Reflection;
using System.Reflection.Emit;
using System.Text;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's build settings — its name, its window and its scenes — kept in <c>settings/build.json</c>
/// and in its pack, and what the engine's player makes of them: where a game plays from, and which
/// scene it opens.
/// </summary>
public sealed class BuildSettingsTests : IDisposable
{
    private static readonly AssetGuid Level = AssetGuid.Parse("0f1e2d3c4b5a69788796a5b4c3d2e1f0");

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-build-settings-{Guid.NewGuid():N}");

    public BuildSettingsTests() => Directory.CreateDirectory(_root);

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

    private static BuildSettings Orbit()
    {
        var settings = new BuildSettings { Product = "Orbit", Width = 1920, Height = 1080 };
        settings.Scenes.Add(new BuildScene("scenes/menu.scene", AssetGuid.None, Enabled: false));
        settings.Scenes.Add(new BuildScene("scenes/level.scene", Level));
        return settings;
    }

    /// <summary>
    /// Written and read back the same, and written as a person would: what a build assumes left out
    /// — a window of the default size, a scene ticked — and every scene in its order.
    /// </summary>
    [Fact]
    public void WhatIsWrittenIsReadBackAndOnlyWhatDiffers()
    {
        BuildSettings settings = Orbit();
        settings.Write(_root);

        BuildSettings read = BuildSettings.Read(_root);
        Assert.Equal(("Orbit", 1920, 1080), (read.Product, read.Width, read.Height));
        Assert.Equal(settings.Scenes, read.Scenes);
        Assert.Equal(new BuildScene("scenes/level.scene", Level), read.FirstScene);

        Assert.Equal(
            """
            {
              "abyssBuild": 1,
              "scenes": [
                {
                  "path": "scenes/level.scene"
                }
              ]
            }

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.ToJson());
    }

    /// <summary>
    /// A window is written whole once either side differs from what a build assumes, and a side that
    /// is no size — nothing, or less — is read as what a build assumes.
    /// </summary>
    [Fact]
    public void AWindowIsWrittenWholeAndASizeOfNothingIsTheDefault()
    {
        string taller = new BuildSettings { Height = 900 }.ToJson();
        Assert.Contains("\"width\": 1280", taller, StringComparison.Ordinal);
        BuildSettings read = BuildSettings.Parse(taller);
        Assert.Equal((BuildSettings.DefaultWidth, 900), (read.Width, read.Height));

        BuildSettings odd = BuildSettings.Parse("""{ "abyssBuild": 1, "window": { "width": 0, "height": -5 } }""");
        Assert.Equal((BuildSettings.DefaultWidth, BuildSettings.DefaultHeight), (odd.Width, odd.Height));
    }

    /// <summary>
    /// A build for iOS is for the Simulator until a game says a device, and an app to install until
    /// it says App Store Connect, nothing written of either till then; each said is written alone,
    /// read back and kept through resolving.
    /// </summary>
    [Fact]
    public void AnIOSBuildIsForTheSimulatorUntilADeviceIsChosen()
    {
        Assert.False(new BuildSettings().IOSDevice);
        Assert.False(new BuildSettings().IOSAppStore);
        Assert.DoesNotContain("\"ios\"", new BuildSettings().ToJson(), StringComparison.Ordinal);

        var device = new BuildSettings { IOSDevice = true };
        Assert.True(BuildSettings.Parse(device.ToJson()).IOSDevice);
        Assert.False(BuildSettings.Parse(device.ToJson()).IOSAppStore);
        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(assets);
        Assert.True(device.Resolved(AssetDatabase.Open(assets)).IOSDevice);

        var store = new BuildSettings { IOSAppStore = true };
        Assert.Contains("\"appStore\": true", store.ToJson(), StringComparison.Ordinal);
        Assert.DoesNotContain("\"device\"", store.ToJson(), StringComparison.Ordinal);
        Assert.True(BuildSettings.Parse(store.ToJson()).IOSAppStore);
        Assert.True(store.Resolved(AssetDatabase.Open(assets)).IOSAppStore);

        var sent = new BuildSettings { IOSAppStore = true, IOSUpload = true };
        Assert.Contains("\"upload\": true", sent.ToJson(), StringComparison.Ordinal);
        Assert.True(BuildSettings.Parse(sent.ToJson()).IOSUpload);
        Assert.False(BuildSettings.Parse(store.ToJson()).IOSUpload);
        Assert.True(sent.Resolved(AssetDatabase.Open(assets)).IOSUpload);

        // Google Play: no upload and internal testing until a game says; a track Google Play does not name is internal.
        Assert.Equal((false, "internal"), (new BuildSettings().AndroidUpload, new BuildSettings().AndroidTrack));
        Assert.DoesNotContain("\"android\"", new BuildSettings().ToJson(), StringComparison.Ordinal);
        var played = new BuildSettings { AndroidAppBundle = true, AndroidUpload = true, AndroidTrack = "beta" };
        BuildSettings read = BuildSettings.Parse(played.ToJson());
        Assert.Equal((true, true, "beta"), (read.AndroidAppBundle, read.AndroidUpload, read.AndroidTrack));
        BuildSettings resolved = played.Resolved(AssetDatabase.Open(assets));
        Assert.Equal((true, "beta"), (resolved.AndroidUpload, resolved.AndroidTrack));
        Assert.Equal("internal", BuildSettings.Parse("""{ "abyssBuild": 1, "android": { "upload": true, "track": "nightly" } }""").AndroidTrack);
        Assert.Equal(["internal", "alpha", "beta", "production"], BuildSettings.AndroidTracks);
    }

    /// <summary>A game with no settings builds nothing in particular: no scene, the window a build assumes, no name.</summary>
    [Fact]
    public void AGameWithNoSettingsHasABuildOfNothing()
    {
        BuildSettings read = BuildSettings.Read(_root);

        Assert.Equal((string.Empty, BuildSettings.DefaultWidth, BuildSettings.DefaultHeight), (read.Product, read.Width, read.Height));
        Assert.Empty(read.Scenes);
        Assert.Null(read.FirstScene);
    }

    /// <summary>What is not a build's settings is refused, saying why: no version, a later one, a scene with no path, not JSON.</summary>
    [Theory]
    [InlineData("""{ "scenes": [] }""", "abyssBuild")]
    [InlineData("""{ "abyssBuild": 2 }""", "version 2")]
    [InlineData("""{ "abyssBuild": 1, "scenes": [ { "guid": "0f1e2d3c4b5a69788796a5b4c3d2e1f0" } ] }""", "no path")]
    [InlineData("not json", "not a build's settings")]
    public void WhatIsNotABuildsSettingsIsRefused(string json, string said)
    {
        FormatException refused = Assert.Throws<FormatException>(() => BuildSettings.Parse(json));

        Assert.Contains(said, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A scene moved since it was put in the build is named where it is now, found by its identity; one
    /// with none is given the identity of the file at its path; one that is nowhere keeps its path.
    /// </summary>
    [Fact]
    public void AMovedSceneIsNamedWhereItIsNow()
    {
        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(Path.Combine(assets, "levels"));
        File.WriteAllText(Path.Combine(assets, "levels", "first.scene"), "{}");
        File.WriteAllText(Path.Combine(assets, "levels", "first.scene" + AssetDatabase.Sidecar), $$"""{ "version": 2, "guid": "{{Level}}" }""");
        File.WriteAllText(Path.Combine(assets, "levels", "second.scene"), "{}");
        AssetDatabase database = AssetDatabase.Open(assets);

        var settings = new BuildSettings();
        settings.Scenes.Add(new BuildScene("scenes/level.scene", Level));
        settings.Scenes.Add(new BuildScene("levels/second.scene", AssetGuid.None));
        settings.Scenes.Add(new BuildScene("scenes/gone.scene", AssetGuid.None, Enabled: false));

        BuildSettings resolved = settings.Resolved(database);

        Assert.Equal(new BuildScene("levels/first.scene", Level), resolved.Scenes[0]);
        Assert.Equal(new BuildScene("levels/second.scene", database.IdOf("levels/second.scene")), resolved.Scenes[1]);
        Assert.True(resolved.Scenes[1].Guid.Known);
        Assert.Equal(new BuildScene("scenes/gone.scene", AssetGuid.None, Enabled: false), resolved.Scenes[2]);
    }

    /// <summary>
    /// A game plays from the pack <c>--pack</c> names, or the one beside it, with the settings the pack
    /// holds; with neither, from the folders beside it, with the settings there.
    /// </summary>
    [Fact]
    public void AGamePlaysFromItsPackOrItsFolders()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);
        new BuildSettings { Product = "From folders", Scenes = { new BuildScene("scenes/folder.scene", AssetGuid.None) } }.Write(home);

        PlayerStart folders = Player.Plan(home, []);
        Assert.Null(folders.Pack);
        Assert.Equal(("From folders", "scenes/folder.scene"), (folders.Settings.Product, folders.Settings.FirstScene?.Path));

        string beside = Path.Combine(home, Pack.Main);
        Packed(beside, Orbit());
        PlayerStart packed = Player.Plan(home, []);
        Assert.Equal(beside, packed.Pack);
        Assert.Equal(("Orbit", 1920, "scenes/level.scene"), (packed.Settings.Product, packed.Settings.Width, packed.Settings.FirstScene?.Path));

        string other = Path.Combine(_root, "other.abypack");
        Packed(other, null);
        PlayerStart named = Player.Plan(home, ["--pack", Path.Combine("..", "other.abypack")]);
        Assert.Equal(other, named.Pack);
        Assert.Equal(other, Player.Plan(home, ["--no-vsync", "--pack", Path.Combine("..", "other.abypack")]).Pack);
        Assert.Null(named.Settings.FirstScene);
        Assert.Equal(string.Empty, named.Settings.Product);
    }

    /// <summary>
    /// A game run from its build plays from the folders of the project its build names, read where
    /// they are, its settings and packages among them; from the folder beside it where a pack is
    /// there or named, and where its build names no project, or one that is not there.
    /// </summary>
    [Fact]
    public void AGameRunFromItsBuildPlaysFromItsProjectsFolders()
    {
        string beside = Path.Combine(_root, "bin");
        string project = Path.Combine(_root, "project");
        Directory.CreateDirectory(beside);
        Assembly game = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName($"game-{Guid.NewGuid():N}"),
            AssemblyBuilderAccess.Run,
            [new CustomAttributeBuilder(typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!, [Player.ProjectKey, project])]);

        Assert.Equal(beside, Player.HomeOf(game, beside, []));

        Directory.CreateDirectory(project);
        new BuildSettings { Product = "From the project" }.Write(project);
        Assert.Equal(project, Player.HomeOf(game, beside, []));
        Assert.Equal("From the project", Player.Plan(Player.HomeOf(game, beside, []), []).Settings.Product);
        Assert.Equal(beside, Player.HomeOf(game, beside, ["--pack", "other.abypack"]));
        Assert.Equal(beside, Player.HomeOf(game, beside, ["--no-vsync", "--pack", "other.abypack"]));
        Assert.Equal(project, Player.HomeOf(game, beside, ["--pack"]));
        Assert.Equal(beside, Player.HomeOf(typeof(BuildSettingsTests).Assembly, beside, []));

        Packed(Path.Combine(beside, Pack.Main), Orbit());
        Assert.Equal(beside, Player.HomeOf(game, beside, []));

        // In a Mac app: its pack in Contents/Resources, beside Contents/MacOS, where it plays from.
        string code = Path.Combine(_root, "Orbit.app", "Contents", "MacOS");
        string resources = Path.Combine(_root, "Orbit.app", "Contents", "Resources");
        Directory.CreateDirectory(code);
        Directory.CreateDirectory(resources);
        Assert.Equal(project, Player.HomeOf(game, code, []));
        Packed(Path.Combine(resources, Pack.Main), Orbit());
        Assert.Equal(resources, Player.HomeOf(game, code, []));
    }

    /// <summary>A game's window is its Player's, waiting for the display unless <c>--no-vsync</c> says otherwise.</summary>
    [Fact]
    public void AGamesWindowIsItsPlayersAndWaitsForTheDisplayUnlessToldNot()
    {
        var player = new PlayerSettings { Width = 800, Height = 600, Fullscreen = FullscreenMode.Borderless, Resizable = false };

        WindowSetup waiting = Player.WindowFor("Orbit", player, []);
        Assert.Equal(("Orbit", 800, 600, FullscreenMode.Borderless, false, true), (waiting.Title, waiting.Width, waiting.Height, waiting.Fullscreen, waiting.Resizable, waiting.VSync));
        Assert.False(Player.WindowFor("Orbit", player, ["--pack", "game.abypack", "--no-vsync"]).VSync);
    }

    /// <summary>On iOS a game's window fills the screen, borderless, whatever its Player says, at its Player's size until the screen's is known.</summary>
    [Fact]
    public void AnIPhonesWindowIsBorderlessWhateverPlayerSays()
    {
        var player = new PlayerSettings { Width = 1280, Height = 720, Fullscreen = FullscreenMode.Windowed };

        WindowSetup phone = Player.WindowFor("Orbit", player, [], wholeScreen: true);
        Assert.Equal((FullscreenMode.Borderless, 1280, 720), (phone.Fullscreen, phone.Width, phone.Height));
        Assert.Equal(FullscreenMode.Windowed, Player.WindowFor("Orbit", player, [], wholeScreen: false).Fullscreen);
    }

    /// <summary>A pack holding a scene and, unless there are none, the settings of the build it was made for.</summary>
    private static void Packed(string path, BuildSettings? settings)
    {
        using PackWriter writer = PackWriter.Create(path, AssetGuid.Parse("00112233445566778899aabbccddeeff"));
        writer.Add(Level, 0, PackEntryKind.Scene, "scenes/level.scene", [1, 2, 3]);
        if (settings is not null)
        {
            writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(settings.ToJson()));
        }

        writer.Finish();
    }
}
