using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.Json.Nodes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's build settings - its name, its window and its scenes - kept in <c>settings/build.json</c>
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
        var settings = new BuildSettings();
        settings.Scenes.Add(new BuildScene("scenes/menu.scene", AssetGuid.None, Enabled: false));
        settings.Scenes.Add(new BuildScene("scenes/level.scene", Level));
        return settings;
    }

    /// <summary>
    /// Written and read back the same, and written as a person would: what a build assumes left out -
    /// a scene ticked - and every scene in its order.
    /// </summary>
    [Fact]
    public void WhatIsWrittenIsReadBackAndOnlyWhatDiffers()
    {
        BuildSettings settings = Orbit();
        settings.Write(_root);

        BuildSettings read = BuildSettings.Read(_root);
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
    /// A game that never changed its profiles writes none, and lists none, which the editor reads as one
    /// for each platform; once written, each is read back with its id, name, platform and symbols, and of
    /// what Android and iOS make only what differs from a build's own - App Bundle, upload and track, a
    /// device, App Store Connect - and they are the same ones once resolved.
    /// </summary>
    [Fact]
    public void AProfileIsWrittenWithWhatItSaysAndReadBack()
    {
        Assert.Null(new BuildSettings().Profiles);
        Assert.DoesNotContain("\"profiles\"", new BuildSettings().ToJson(), StringComparison.Ordinal);
        Assert.Null(BuildSettings.Parse("""{ "abyssBuild": 1 }""").Profiles);

        var steam = new BuildProfile("windows-steam", "Steam", "Windows") { Defines = { "STEAM", "DEMO_BUILD" }, Profiler = true };
        var play = new BuildProfile("android", "Google Play", "Android") { AndroidAppBundle = true, AndroidUpload = true, AndroidTrack = "beta" };
        var phone = new BuildProfile("ios", "iOS", "iOS") { IOSDevice = true, IOSAppStore = true, IOSUpload = true };
        var settings = new BuildSettings { Profiles = [steam, play, phone] };
        settings.Scenes.Add(new BuildScene("scenes/level.scene", AssetGuid.None));
        Assert.Equal(
            """
            {
              "abyssBuild": 1,
              "profiles": [
                {
                  "id": "windows-steam",
                  "name": "Steam",
                  "platform": "Windows",
                  "defines": [
                    "STEAM",
                    "DEMO_BUILD"
                  ],
                  "profiler": true
                },
                {
                  "id": "android",
                  "name": "Google Play",
                  "platform": "Android",
                  "android": {
                    "appBundle": true,
                    "upload": true,
                    "track": "beta"
                  }
                },
                {
                  "id": "ios",
                  "name": "iOS",
                  "platform": "iOS",
                  "ios": {
                    "device": true,
                    "appStore": true,
                    "upload": true
                  }
                }
              ],
              "scenes": [
                {
                  "path": "scenes/level.scene"
                }
              ]
            }

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            settings.ToJson());

        List<BuildProfile> read = BuildSettings.Parse(settings.ToJson()).Profiles!;
        Assert.Equal(["windows-steam", "android", "ios"], read.Select(profile => profile.Id));
        Assert.Equal(("Steam", "Windows"), (read[0].Name, read[0].Platform));
        Assert.Equal(["STEAM", "DEMO_BUILD"], read[0].Defines);
        Assert.Equal((true, false), (read[0].Profiler, read[1].Profiler));
        Assert.Equal((true, true, "beta", false), (read[1].AndroidAppBundle, read[1].AndroidUpload, read[1].AndroidTrack, read[1].IOSDevice));
        Assert.Equal((true, true, true, false), (read[2].IOSDevice, read[2].IOSAppStore, read[2].IOSUpload, read[2].AndroidAppBundle));

        // Nothing said is what a build does: internal testing for a track Google Play does not name, a name its id.
        BuildProfile plain = Assert.Single(BuildSettings.Parse("""{ "abyssBuild": 1, "profiles": [ { "id": "web", "platform": "Web", "android": { "upload": true, "track": "nightly" } } ] }""").Profiles!);
        Assert.Equal(("web", "internal", false), (plain.Name, plain.AndroidTrack, plain.IOSDevice));
        Assert.Equal(["internal", "alpha", "beta", "production"], BuildSettings.AndroidTracks);

        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(assets);
        Assert.Same(settings.Profiles, settings.Resolved(AssetDatabase.Open(assets)).Profiles);
    }

    /// <summary>
    /// A profile's copy says all it does under another id and name, for the same platform, and is a profile of
    /// its own: what changes in one does not change the other.
    /// </summary>
    [Fact]
    public void ACopyOfAProfileSaysWhatItDoes()
    {
        var play = new BuildProfile("android", "Google Play", "Android") { AndroidAppBundle = true, AndroidTrack = "alpha", Defines = { "GOOGLE_PLAY" }, Profiler = true };

        BuildProfile copy = play.Copy("android-rustore", "RuStore");
        copy.Defines[0] = "RUSTORE";

        Assert.Equal(("android-rustore", "RuStore", "Android"), (copy.Id, copy.Name, copy.Platform));
        Assert.Equal((true, "alpha", true), (copy.AndroidAppBundle, copy.AndroidTrack, copy.Profiler));
        Assert.Equal(["GOOGLE_PLAY"], play.Defines);
    }

    /// <summary>
    /// The keys a profile's builds are signed and published with are none until chosen and written only once they
    /// are: Android's release key, keystore, alias and Google Play key; iOS's team and App Store Connect API key; a
    /// Mac's team, and whether it is notarized and with which API key.
    /// Each is read back and copied, and a profile with only them still writes its platform's section.
    /// </summary>
    [Fact]
    public void AProfilesKeysAreWrittenReadBackAndCopied()
    {
        var bare = new BuildProfile("android", "Android", "Android");
        Assert.Equal((false, null, null, null), (bare.AndroidReleaseKey, bare.AndroidKeystore, bare.AndroidKeyAlias, bare.AndroidGooglePlayKey));
        Assert.Equal((null, null, null, null, null), (bare.IOSTeam, bare.IOSApiKey, bare.IOSApiKeyId, bare.IOSApiIssuer, bare.MacTeam));
        Assert.Equal((false, null, null, null), (bare.MacNotarize, bare.MacApiKey, bare.MacApiKeyId, bare.MacApiIssuer));

        var play = new BuildProfile("android-play", "Google Play", "Android")
        {
            AndroidReleaseKey = true,
            AndroidKeystore = "keys/orbit.keystore",
            AndroidKeyAlias = "orbit",
            AndroidGooglePlayKey = "keys/play.json",
        };
        var phone = new BuildProfile("ios", "iOS", "iOS")
        {
            IOSTeam = "5KP73JJQPH",
            IOSApiKey = "keys/AuthKey_2X9R4HXF34.p8",
            IOSApiKeyId = "2X9R4HXF34",
            IOSApiIssuer = "57246542-96fe-1a63-e053-0824d011072a",
        };
        var mac = new BuildProfile("macos", "macOS", "macOS")
        {
            MacTeam = "5KP73JJQPH",
            MacNotarize = true,
            MacApiKey = "keys/AuthKey_2X9R4HXF34.p8",
            MacApiKeyId = "2X9R4HXF34",
            MacApiIssuer = "57246542-96fe-1a63-e053-0824d011072a",
        };
        string json = new BuildSettings { Profiles = [bare, play, phone, mac] }.ToJson();
        Assert.Contains(
            """
                  "android": {
                    "releaseKey": true,
                    "keystore": "keys/orbit.keystore",
                    "keyAlias": "orbit",
                    "googlePlayKey": "keys/play.json"
                  }
            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            json,
            StringComparison.Ordinal);
        Assert.Contains(
            """
                  "ios": {
                    "team": "5KP73JJQPH",
                    "apiKey": "keys/AuthKey_2X9R4HXF34.p8",
                    "apiKeyId": "2X9R4HXF34",
                    "apiIssuer": "57246542-96fe-1a63-e053-0824d011072a"
                  }
            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            json,
            StringComparison.Ordinal);

        Assert.Contains(
            """
                  "mac": {
                    "team": "5KP73JJQPH",
                    "notarize": true,
                    "apiKey": "keys/AuthKey_2X9R4HXF34.p8",
                    "apiKeyId": "2X9R4HXF34",
                    "apiIssuer": "57246542-96fe-1a63-e053-0824d011072a"
                  }
            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            json,
            StringComparison.Ordinal);
        Assert.DoesNotContain("\"mac\"", new BuildSettings { Profiles = [bare, phone] }.ToJson(), StringComparison.Ordinal);

        List<BuildProfile> read = BuildSettings.Parse(json).Profiles!;
        Assert.Equal((false, null), (read[0].AndroidReleaseKey, read[0].AndroidKeystore));
        foreach (BuildProfile android in (BuildProfile[])[read[1], play.Copy("android-rustore", "RuStore")])
        {
            Assert.Equal((true, "keys/orbit.keystore", "orbit", "keys/play.json"), (android.AndroidReleaseKey, android.AndroidKeystore, android.AndroidKeyAlias, android.AndroidGooglePlayKey));
        }

        foreach (BuildProfile ios in (BuildProfile[])[read[2], phone.Copy("ios-beta", "Beta")])
        {
            Assert.Equal(("5KP73JJQPH", "keys/AuthKey_2X9R4HXF34.p8", "2X9R4HXF34", "57246542-96fe-1a63-e053-0824d011072a"), (ios.IOSTeam, ios.IOSApiKey, ios.IOSApiKeyId, ios.IOSApiIssuer));
        }

        foreach (BuildProfile macos in (BuildProfile[])[read[3], mac.Copy("macos-demo", "Demo")])
        {
            Assert.Equal(("5KP73JJQPH", true, "keys/AuthKey_2X9R4HXF34.p8", "2X9R4HXF34", "57246542-96fe-1a63-e053-0824d011072a"), (macos.MacTeam, macos.MacNotarize, macos.MacApiKey, macos.MacApiKeyId, macos.MacApiIssuer));
        }

        Assert.Contains("\"notarize\": true", new BuildSettings { Profiles = [new BuildProfile("macos", "macOS", "macOS") { MacNotarize = true }] }.ToJson(), StringComparison.Ordinal);
    }

    /// <summary>A Team ID is ten capital letters and digits, as Apple gives one.</summary>
    [Theory]
    [InlineData("5KP73JJQPH", true)]
    [InlineData("ABCDE12345", true)]
    [InlineData("5kp73jjqph", false)]
    [InlineData("5KP73JJQP", false)]
    [InlineData("5KP73JJQPH1", false)]
    [InlineData("5KP73-JQPH", false)]
    [InlineData(null, false)]
    public void ATeamIsTenCapitalLettersAndDigits(string? team, bool taken) =>
        Assert.Equal(taken, BuildProfile.IsAppleTeam(team));

    /// <summary>
    /// An id is lowercase letters, digits and hyphens starting with a letter, as a folder's name and a command
    /// line take it anywhere, and a symbol is one C# compiles with; neither is taken otherwise.
    /// </summary>
    [Fact]
    public void AnIdAndASymbolAreWhatAFolderAndCSharpTake()
    {
        Assert.All((string[])["win64", "android-play", "a", "steam-2", new string('a', BuildProfile.IdLength)], id => Assert.True(BuildProfile.IsId(id), id));
        Assert.All((string?[])[null, "", "Steam", "2d", "-web", "steam_win", "steam/win", "steam win", "stéam", new string('a', BuildProfile.IdLength + 1)], id => Assert.False(BuildProfile.IsId(id), id));

        Assert.All((string[])["STEAM", "_DEMO", "Build2", "a_b"], symbol => Assert.True(BuildProfile.IsDefine(symbol), symbol));
        Assert.All((string?[])[null, "", "2D", "STEAM;DEMO", "DEMO BUILD", "A-B", "É"], symbol => Assert.False(BuildProfile.IsDefine(symbol), symbol));

        Assert.Throws<ArgumentException>(() => new BuildProfile("Steam", "Steam", "Windows"));
        Assert.Throws<ArgumentException>(() => new BuildProfile("steam", " ", "Windows"));
        Assert.Throws<ArgumentException>(() => new BuildProfile("steam", "Steam", "Windows") { Id = "steam/win" });
    }

    /// <summary>A game with no settings builds nothing in particular: no scene.</summary>
    [Fact]
    public void AGameWithNoSettingsHasABuildOfNothing()
    {
        BuildSettings read = BuildSettings.Read(_root);

        Assert.Empty(read.Scenes);
        Assert.Null(read.FirstScene);
    }

    /// <summary>
    /// What is not a build's settings is refused, saying why: no version, a later one, a scene with no path, not JSON,
    /// a profile with no id or one no folder takes, or no platform, a symbol C# does not take, two profiles of one id.
    /// </summary>
    [Theory]
    [InlineData("""{ "scenes": [] }""", "abyssBuild")]
    [InlineData("""{ "abyssBuild": 2 }""", "version 2")]
    [InlineData("""{ "abyssBuild": 1, "scenes": [ { "guid": "0f1e2d3c4b5a69788796a5b4c3d2e1f0" } ] }""", "no path")]
    [InlineData("not json", "not a build's settings")]
    [InlineData("""{ "abyssBuild": 1, "profiles": [ { "platform": "Windows" } ] }""", "a profile in it has no id")]
    [InlineData("""{ "abyssBuild": 1, "profiles": [ { "id": "Steam", "platform": "Windows" } ] }""", "'Steam' is not lowercase letters")]
    [InlineData("""{ "abyssBuild": 1, "profiles": [ { "id": "steam" } ] }""", "'steam' names no platform")]
    [InlineData("""{ "abyssBuild": 1, "profiles": [ { "id": "steam", "platform": "Windows", "defines": [ "A;B" ] } ] }""", "symbol 'A;B'")]
    [InlineData("""{ "abyssBuild": 1, "profiles": [ { "id": "web", "platform": "Web" }, { "id": "web", "platform": "Web" } ] }""", "two profiles in it have the id 'web'")]
    [InlineData("""{ "abyssBuild": 1, "profiles": [ { "id": "demo", "platform": "Web", "scenes": [ { "enabled": false } ] } ] }""", "no path")]
    [InlineData("""{ "abyssBuild": 1, "profiles": [ { "id": "demo", "platform": "Web", "player": 3 } ] }""", "the profile 'demo' has a player that is not an object")]
    [InlineData("""{ "abyssBuild": 1, "profiles": [ { "id": "demo", "platform": "Web", "player": { "prodcut": "Demo" } } ] }""", "the profile 'demo' overrides 'prodcut', which is no field of Player's")]
    [InlineData("""{ "abyssBuild": 1, "profiles": [ { "id": "demo", "platform": "Web", "player": { "window": { "width": "wide" } } } ] }""", "the profile 'demo' gives Player's fields what Player does not read there")]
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
        File.WriteAllText(Path.Combine(assets, "levels", "first.scene" + AssetDatabase.Sidecar), $$"""{ "version": 1, "guid": "{{Level}}" }""");
        File.WriteAllText(Path.Combine(assets, "levels", "second.scene"), "{}");
        AssetDatabase database = AssetDatabase.Open(assets);

        var settings = new BuildSettings();
        settings.Scenes.Add(new BuildScene("scenes/level.scene", Level));
        settings.Scenes.Add(new BuildScene("levels/second.scene", AssetGuid.None));
        settings.Scenes.Add(new BuildScene("scenes/gone.scene", AssetGuid.None, Enabled: false));
        var demo = new BuildProfile("win64-demo", "Demo", "Windows") { Scenes = [new BuildScene("scenes/level.scene", Level, Enabled: false)] };
        settings.Profiles = [demo];

        BuildSettings resolved = settings.Resolved(database);

        Assert.Equal(new BuildScene("levels/first.scene", Level), resolved.Scenes[0]);
        Assert.Equal(new BuildScene("levels/second.scene", database.IdOf("levels/second.scene")), resolved.Scenes[1]);
        Assert.True(resolved.Scenes[1].Guid.Known);
        Assert.Equal(new BuildScene("scenes/gone.scene", AssetGuid.None, Enabled: false), resolved.Scenes[2]);

        // A profile's own are named so too, in place, as the profiles are the same ones.
        Assert.Same(demo, Assert.Single(resolved.Profiles!));
        Assert.Equal([new BuildScene("levels/first.scene", Level, Enabled: false)], demo.Scenes);
    }

    /// <summary>
    /// A profile's own scenes and the fields of Player it sets are written with it, nested as <c>player.json</c>
    /// nests them, read back and copied apart; a profile with neither writes neither.
    /// </summary>
    [Fact]
    public void AProfilesOwnScenesAndPlayerAreWrittenReadBackAndCopied()
    {
        var demo = new BuildProfile("win64-demo", "Windows Demo", "Windows")
        {
            Scenes = [new BuildScene("scenes/menu.scene", AssetGuid.None), new BuildScene("scenes/level.scene", Level, Enabled: false)],
        };
        demo.Player.Set("product", "Orbit Demo");
        demo.Player.Set("window.width", 800);
        demo.Player.Set("icon", JsonNode.Parse("""{ "path": "textures/demo.png" }"""));
        BuildSettings settings = Orbit();
        settings.Profiles = [new BuildProfile("win64", "Windows", "Windows"), demo];

        string json = settings.ToJson();
        BuildSettings read = BuildSettings.Parse(json);

        Assert.Equal(json, read.ToJson());
        Assert.Contains("\"player\": {", json, StringComparison.Ordinal);
        Assert.Contains("\"window\": {", json, StringComparison.Ordinal);
        Assert.Null(read.Profiles![0].Scenes);
        Assert.Equal(0, read.Profiles[0].Player.Count);
        Assert.Equal(demo.Scenes, read.Profiles[1].Scenes);
        Assert.Equal(["icon", "product", "window.width"], read.Profiles[1].Player.Fields);
        Assert.Equal(1, json.Split("\"player\"").Length - 1);

        BuildProfile copy = read.Profiles[1].Copy("win64-demo-2", "Windows Demo 2");
        copy.Scenes!.Clear();
        copy.Player.Remove("product");
        Assert.Equal(2, read.Profiles[1].Scenes!.Count);
        Assert.True(read.Profiles[1].Player.Has("product"));
    }

    /// <summary>
    /// A build of a profile holds its own scenes where it has them, the game's otherwise; what it packs says which
    /// profile it is, which the game plays as, and lists no profiles, as the game is one of them.
    /// </summary>
    [Fact]
    public void ABuildOfAProfileHoldsItsScenesAndSaysWhichItIs()
    {
        BuildSettings settings = Orbit();
        var full = new BuildProfile("win64", "Windows", "Windows");
        var demo = new BuildProfile("win64-demo", "Windows Demo", "Windows") { Scenes = [new BuildScene("scenes/demo.scene", AssetGuid.None)] };
        settings.Profiles = [full, demo];

        Assert.Same(settings.Scenes, settings.ScenesOf(full));
        Assert.Equal("scenes/level.scene", settings.FirstSceneOf(full)?.Path);
        Assert.Equal("scenes/level.scene", settings.FirstSceneOf(null)?.Path);
        Assert.Equal("scenes/demo.scene", settings.FirstSceneOf(demo)?.Path);
        Assert.DoesNotContain("packedFor", settings.ToJson(), StringComparison.Ordinal);

        BuildSettings packed = BuildSettings.Parse(settings.For(demo).ToJson());
        Assert.Equal(("win64-demo", null), (packed.PackedFor, packed.Profiles));
        Assert.Equal(demo.Scenes, packed.Scenes);
        Assert.Equal(settings.Scenes, settings.For(full).Scenes);
        Assert.Null(settings.For(null).PackedFor);

        string home = Path.Combine(_root, "demo");
        Directory.CreateDirectory(home);
        Packed(Path.Combine(home, Pack.Main), settings.For(demo));
        Assert.Equal("win64-demo", Player.Plan(home, []).Settings.PackedFor);
    }

    /// <summary>
    /// The online project a game hosts through the relay as: written into its pack and read back from
    /// there, and read from <c>settings/project.json</c> where it plays from its folders.
    /// </summary>
    [Fact]
    public void AGameKnowsItsOnlineProjectFromItsPackOrItsStamp()
    {
        var online = Guid.Parse("01a1ecfa-66e0-7976-92a5-95fbc535db5f");
        BuildSettings settings = Orbit();
        Assert.DoesNotContain("onlineProject", settings.ToJson(), StringComparison.Ordinal);
        settings.OnlineProject = online;
        Assert.Equal(online, BuildSettings.Parse(settings.ToJson()).OnlineProject);

        string packed = Path.Combine(_root, "packed");
        Directory.CreateDirectory(packed);
        Packed(Path.Combine(packed, Pack.Main), settings);
        Assert.Equal(online, Player.Plan(packed, []).Settings.OnlineProject);

        string folders = Path.Combine(_root, "folders");
        Directory.CreateDirectory(folders);
        new BuildSettings { Scenes = { new BuildScene("scenes/folder.scene", AssetGuid.None) } }.Write(folders);
        Assert.Null(Player.Plan(folders, []).Settings.OnlineProject);
        (ProjectStamp.Now with { OnlineProject = online }).Write(folders);
        Assert.Equal(online, Player.Plan(folders, []).Settings.OnlineProject);
        File.WriteAllText(ProjectStamp.FileIn(folders), "{ not json");
        Assert.Null(Player.Plan(folders, []).Settings.OnlineProject);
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
        new BuildSettings { Scenes = { new BuildScene("scenes/folder.scene", AssetGuid.None) } }.Write(home);

        PlayerStart folders = Player.Plan(home, []);
        Assert.Null(folders.Pack);
        Assert.Equal("scenes/folder.scene", folders.Settings.FirstScene?.Path);

        string beside = Path.Combine(home, Pack.Main);
        Packed(beside, Orbit());
        PlayerStart packed = Player.Plan(home, []);
        Assert.Equal(beside, packed.Pack);
        Assert.Equal("scenes/level.scene", packed.Settings.FirstScene?.Path);

        string other = Path.Combine(_root, "other.abypack");
        Packed(other, null);
        PlayerStart named = Player.Plan(home, ["--pack", Path.Combine("..", "other.abypack")]);
        Assert.Equal(other, named.Pack);
        Assert.Equal(other, Player.Plan(home, ["--no-vsync", "--pack", Path.Combine("..", "other.abypack")]).Pack);
        Assert.Null(named.Settings.FirstScene);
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
        new BuildSettings { Scenes = { new BuildScene("scenes/project.scene", AssetGuid.None) } }.Write(project);
        Assert.Equal(project, Player.HomeOf(game, beside, []));
        Assert.Equal("scenes/project.scene", Player.Plan(Player.HomeOf(game, beside, []), []).Settings.FirstScene?.Path);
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
        using PackWriter writer = PackWriter.Create(path);
        writer.Add(Level, 0, PackEntryKind.Scene, "scenes/level.scene", [1, 2, 3]);
        if (settings is not null)
        {
            writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(settings.ToJson()));
        }

        writer.Finish();
    }
}
