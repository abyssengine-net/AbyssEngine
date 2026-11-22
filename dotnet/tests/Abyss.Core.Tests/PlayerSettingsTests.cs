using System.Text;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's Player — who makes it, what it is called, its version, its icon, its window and what its
/// Windows executable says — kept in <c>settings/player.json</c> and in its pack, and what the
/// engine's player makes of it.
/// </summary>
public sealed class PlayerSettingsTests : IDisposable
{
    private static readonly AssetGuid Logo = AssetGuid.Parse("0f1e2d3c4b5a69788796a5b4c3d2e1f0");

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-player-settings-{Guid.NewGuid():N}");

    public PlayerSettingsTests() => Directory.CreateDirectory(_root);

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

    private static PlayerSettings Orbit()
    {
        var player = new PlayerSettings
        {
            Company = "Abyss Samples",
            Product = "Orbit",
            Version = "1.2.3",
            Icon = new SettingsImage("textures/logo.png", Logo),
            Fullscreen = FullscreenMode.Borderless,
            Width = 1920,
            Height = 1080,
            Resizable = false,
            Description = "Orbit, the game",
            Copyright = "Nobody's",
            OverrideWindowsIcons = true,
            ThirdPartyNotices = false,
            Optimize = BuildOptimization.Size,
        };

        player.WindowsIcons[16] = new SettingsImage("textures/logo16.png", AssetGuid.None);
        return player;
    }

    /// <summary>Written and read back the same, every field and each size's own icon.</summary>
    [Fact]
    public void PlayerIsWrittenAndReadBackTheSame()
    {
        PlayerSettings written = Orbit();
        written.Write(_root);
        PlayerSettings read = PlayerSettings.Read(_root);

        Assert.Equal(
            ("Abyss Samples", "Orbit", "1.2.3", "textures/logo.png", Logo),
            (read.Company, read.Product, read.Version, read.Icon?.Path, read.Icon?.Guid));
        Assert.Equal((FullscreenMode.Borderless, 1920, 1080, false), (read.Fullscreen, read.Width, read.Height, read.Resizable));
        Assert.Equal(("Orbit, the game", "Nobody's"), (read.Description, read.Copyright));
        Assert.True(read.OverrideWindowsIcons);
        Assert.False(read.ThirdPartyNotices);
        Assert.Equal(BuildOptimization.Size, read.Optimize);
        Assert.Contains("\"optimize\": \"size\"", written.ToJson(), StringComparison.Ordinal);
        Assert.Equal(new SettingsImage("textures/logo16.png", AssetGuid.None), Assert.Single(read.WindowsIcons).Value);
        Assert.Equal(written.ToJson(), read.ToJson());
    }

    /// <summary>
    /// macOS's, Android's and iOS's icon layers are written in their sections only where any is set, and read
    /// back the same; a color that is not #rrggbb is none. Until any is set, a platform's icon is the
    /// Default Icon as its background, inset where it stands in for layers; with none either, none.
    /// </summary>
    [Fact]
    public void EachPlatformsIconLayersAreWrittenAndReadBack()
    {
        var logo = new SettingsImage("textures/logo.png", Logo);
        var front = new SettingsImage("textures/front.png", AssetGuid.None);
        var written = new PlayerSettings
        {
            Icon = logo,
            MacIcon = new IconLayers(null, "#1d2a44", front),
            AndroidIcon = new IconLayers(logo, null, front, new SettingsImage("textures/mono.png", AssetGuid.None)),
            IOSIcon = new IconLayers(null, "#0a0b0c", front),
        };
        written.Write(_root);
        PlayerSettings read = PlayerSettings.Read(_root);
        Assert.Equal(written.MacIcon, read.MacIcon);
        Assert.Equal(written.AndroidIcon, read.AndroidIcon);
        Assert.Equal(written.IOSIcon, read.IOSIcon);
        Assert.Equal(0x1D2A44FFu, read.MacIcon.ColorValue);
        Assert.Contains("\"backgroundColor\": \"#1d2a44\"", written.ToJson(), StringComparison.Ordinal);
        string plain = new PlayerSettings { Icon = logo }.ToJson();
        Assert.DoesNotContain("\"mac\"", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("\"android\"", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("\"ios\"", plain, StringComparison.Ordinal);

        Assert.Same(read.MacIcon, read.MacIcon.For(logo, out bool inset));
        Assert.False(inset);
        Assert.Equal(new IconLayers(logo, null, null), IconLayers.None.For(logo, out inset));
        Assert.True(inset);
        Assert.Null(IconLayers.None.For(null, out _));

        Assert.Null(IconLayers.Parse("navy"));
        Assert.Equal(0xFFFFFFFFu, IconLayers.None.ColorValue);
    }

    /// <summary>
    /// An Android version code is worked out of the Version, major times 10000, minor times 100 and
    /// patch, so it rises as the Version does; none where a minor or a patch of 100 or more would not,
    /// or the number is not one Google Play takes. One typed is kept in Android's section and read
    /// back, and none typed follows the Version and writes nothing.
    /// </summary>
    [Fact]
    public void TheVersionCodeFollowsTheVersionUntilTyped()
    {
        Assert.Equal(10203, PlayerSettings.VersionCodeOf("1.2.3"));
        Assert.Equal(20001, PlayerSettings.VersionCodeOf("2.0.1"));
        Assert.Equal(1, PlayerSettings.VersionCodeOf("0.0.1"));
        Assert.Equal(990099, PlayerSettings.VersionCodeOf("99.0.99-beta"));
        Assert.Null(PlayerSettings.VersionCodeOf("1.100.0"));
        Assert.Null(PlayerSettings.VersionCodeOf("1.2.100"));
        Assert.Null(PlayerSettings.VersionCodeOf("0.0.0"));
        Assert.Null(PlayerSettings.VersionCodeOf("210001.0.0"));
        Assert.True(PlayerSettings.IsAndroidVersionCode(PlayerSettings.MaxAndroidVersionCode));
        Assert.False(PlayerSettings.IsAndroidVersionCode(PlayerSettings.MaxAndroidVersionCode + 1));
        Assert.False(PlayerSettings.IsAndroidVersionCode(0));

        var following = new PlayerSettings { Version = "1.4.2" };
        Assert.Equal(10402, following.EffectiveAndroidVersionCode);
        Assert.DoesNotContain("versionCode", following.ToJson(), StringComparison.Ordinal);

        var typed = new PlayerSettings { Version = "1.4.2", AndroidVersionCode = 57 };
        typed.Write(_root);
        Assert.Contains("\"versionCode\": 57", File.ReadAllText(PlayerSettings.FileIn(_root)), StringComparison.Ordinal);
        PlayerSettings read = PlayerSettings.Read(_root);
        Assert.Equal((57, 57), (read.AndroidVersionCode, read.EffectiveAndroidVersionCode));
    }

    /// <summary>
    /// The page for the web is written where a game says anything of it — its page, colors and badge
    /// — and read back the same; a new game's says nothing, and a page or a color the engine does not
    /// know of is read as its default, as the build takes it.
    /// </summary>
    [Fact]
    public void ThePageForTheWebIsWrittenWhereAGameSaysAnythingOfIt()
    {
        Assert.DoesNotContain("\"web\"", new PlayerSettings().ToJson(), StringComparison.Ordinal);

        var written = new PlayerSettings { WebPage = WebPage.ClickToPlay, WebBackground = "#f6eefb", WebAccent = "#e0457b", WebBadge = false };
        written.Write(_root);
        PlayerSettings read = PlayerSettings.Read(_root);
        Assert.Equal((WebPage.ClickToPlay, "#f6eefb", "#e0457b", false), (read.WebPage, read.WebBackground, read.WebAccent, read.WebBadge));
        Assert.Contains("\"page\": \"click\"", written.ToJson(), StringComparison.Ordinal);
        Assert.Equal((WebPage.ClickToPlay, false), (read.Copy().WebPage, read.Copy().WebBadge));

        PlayerSettings odd = PlayerSettings.Parse("""{ "abyssPlayer": 1, "web": { "page": "fancy", "background": "pink", "accent": "#ABCDEF" } }""");
        Assert.Equal((WebPage.Branded, PlayerSettings.DefaultWebBackground, "#abcdef", true), (odd.WebPage, odd.WebBackground, odd.WebAccent, odd.WebBadge));
    }

    /// <summary>
    /// What a game starts with is written as little as it can be: no company, no name, no icon, no
    /// description or copyright of its own, and nothing for Windows' sizes; and read back as it was.
    /// </summary>
    [Fact]
    public void WhatAGameStartsWithIsWrittenAsLittleAsItCanBe()
    {
        string json = new PlayerSettings().ToJson();

        Assert.DoesNotContain("company", json, StringComparison.Ordinal);
        Assert.DoesNotContain("product", json, StringComparison.Ordinal);
        Assert.DoesNotContain("icon", json, StringComparison.Ordinal);
        Assert.DoesNotContain("description", json, StringComparison.Ordinal);
        Assert.DoesNotContain("copyright", json, StringComparison.Ordinal);
        Assert.DoesNotContain("windows", json, StringComparison.Ordinal);
        Assert.DoesNotContain("thirdPartyNotices", json, StringComparison.Ordinal);
        Assert.DoesNotContain("optimize", json, StringComparison.Ordinal);
        Assert.DoesNotContain("cultureData", json, StringComparison.Ordinal);
        Assert.EndsWith("}\n", json, StringComparison.Ordinal);

        PlayerSettings read = PlayerSettings.Parse(json);
        Assert.Equal((string.Empty, string.Empty, PlayerSettings.DefaultVersion), (read.Company, read.Product, read.Version));
        Assert.Equal((FullscreenMode.Windowed, BuildSettings.DefaultWidth, BuildSettings.DefaultHeight, true), (read.Fullscreen, read.Width, read.Height, read.Resizable));
        Assert.Null(read.Icon);
        Assert.Null(read.Description);
        Assert.Null(read.Copyright);
        Assert.False(read.OverrideWindowsIcons);
        Assert.True(read.ThirdPartyNotices);
        Assert.Equal(BuildOptimization.Speed, read.Optimize);
    }

    /// <summary>
    /// The description follows the product's name, and the copyright the year and the company, until
    /// somebody writes their own; with no company there is no copyright to make up.
    /// </summary>
    [Fact]
    public void TheDescriptionAndTheCopyrightFollowUntilWritten()
    {
        var player = new PlayerSettings();
        Assert.Equal("Orbiting", player.DescriptionOr("Orbiting"));
        Assert.Equal(string.Empty, player.CopyrightFor(2026));

        player.Product = "Orbit";
        player.Company = "Abyss Samples";
        Assert.Equal("Orbit", player.DescriptionOr("Orbiting"));
        Assert.Equal("© 2026 Abyss Samples", player.CopyrightFor(2026));

        player.Description = "A game of moons";
        player.Copyright = "Mine";
        Assert.Equal(("A game of moons", "Mine"), (player.DescriptionOr("Orbiting"), player.CopyrightFor(2026)));
    }

    /// <summary>
    /// The Mac app's bundle identifier is none until somebody types one — none is made of the company
    /// and the product, which would name a domain nobody may own — and the one typed is written and
    /// read back; with none, nothing is written.
    /// </summary>
    [Fact]
    public void CultureDataIsOffUntilWritten()
    {
        var player = new PlayerSettings();
        Assert.False(player.CultureData);
        Assert.False(PlayerSettings.Parse(player.ToJson()).CultureData);

        player.CultureData = true;
        Assert.Contains("\"cultureData\": true", player.ToJson(), StringComparison.Ordinal);
        Assert.True(PlayerSettings.Parse(player.ToJson()).CultureData);
        Assert.True(player.Copy().CultureData);
    }

    /// <summary>
    /// The Mac app's bundle identifier is none until somebody types one — none is made of the company
    /// and the product, which would name a domain nobody may own — and the one typed is written and
    /// read back; with none, nothing is written.
    /// </summary>
    [Fact]
    public void TheBundleIdentifierIsNoneUntilWritten()
    {
        var player = new PlayerSettings { Company = "Abyss Samples!", Product = "Orbit: the Game" };
        Assert.Null(player.MacBundleIdentifier);
        Assert.Null(PlayerSettings.Parse(player.ToJson()).MacBundleIdentifier);
        Assert.DoesNotContain("\"mac\"", player.ToJson(), StringComparison.Ordinal);

        player.MacBundleIdentifier = "net.abyssengine.orbit";
        Assert.Equal("net.abyssengine.orbit", PlayerSettings.Parse(player.ToJson()).MacBundleIdentifier);
        Assert.Equal("net.abyssengine.orbit", player.Copy().MacBundleIdentifier);
    }

    /// <summary>
    /// Android's: no package name until one is typed, on its side and hiding the system bars until a
    /// game says otherwise, and nothing written of it while it is all as a game starts; what is
    /// typed and picked is written, read back and copied.
    /// </summary>
    [Fact]
    public void AndroidsAreNoneUntilWritten()
    {
        var player = new PlayerSettings();
        Assert.Null(player.AndroidPackage);
        Assert.Equal(ScreenOrientation.Landscape, player.AndroidOrientation);
        Assert.True(player.AndroidFullscreen);
        Assert.DoesNotContain("\"android\"", player.ToJson(), StringComparison.Ordinal);

        player.AndroidPackage = "net.abyssengine.orbit";
        player.AndroidOrientation = ScreenOrientation.Portrait;
        player.AndroidFullscreen = false;
        PlayerSettings read = PlayerSettings.Parse(player.ToJson());
        Assert.Equal("net.abyssengine.orbit", read.AndroidPackage);
        Assert.Equal(ScreenOrientation.Portrait, read.AndroidOrientation);
        Assert.False(read.AndroidFullscreen);
        Assert.Equal(ScreenOrientation.Portrait, player.Copy().AndroidOrientation);
        Assert.Equal("net.abyssengine.orbit", player.Copy().AndroidPackage);
        Assert.False(player.Copy().AndroidFullscreen);

        // MSAA none unless a game says, written only where it does, and a number of samples no camera
        // has read as none.
        Assert.Equal(1, new PlayerSettings().AndroidMsaa);
        Assert.DoesNotContain("\"msaa\"", new PlayerSettings { AndroidPackage = "net.a.b" }.ToJson(), StringComparison.Ordinal);
        Assert.Equal(4, PlayerSettings.Parse(new PlayerSettings { AndroidMsaa = 4 }.ToJson()).AndroidMsaa);
        Assert.Equal(4, new PlayerSettings { AndroidMsaa = 4 }.Copy().AndroidMsaa);
        Assert.Equal(1, PlayerSettings.Parse("""{ "abyssPlayer": 1, "android": { "msaa": 3 } }""").AndroidMsaa);

        // 64-bit ARM alone unless a game says x86-64 as well, written only where it does.
        Assert.False(new PlayerSettings().AndroidX64);
        Assert.DoesNotContain("\"x64\"", new PlayerSettings { AndroidPackage = "net.a.b" }.ToJson(), StringComparison.Ordinal);
        Assert.Contains("\"x64\": true", new PlayerSettings { AndroidX64 = true }.ToJson(), StringComparison.Ordinal);
        Assert.True(PlayerSettings.Parse(new PlayerSettings { AndroidX64 = true }.ToJson()).AndroidX64);
        Assert.True(new PlayerSettings { AndroidX64 = true }.Copy().AndroidX64);

        // An orientation the engine does not know of is on its side.
        Assert.Equal(ScreenOrientation.Landscape, PlayerSettings.Parse("""{ "abyssPlayer": 1, "android": { "orientation": "sideways" } }""").AndroidOrientation);
    }

    /// <summary>
    /// iOS's: no bundle identifier until one is typed, following the game's Identifier until then, on
    /// its side with the status bar hidden until a game says otherwise, and nothing written of it
    /// while it is all as a game starts; what is typed and picked is written, read back and copied.
    /// </summary>
    [Fact]
    public void IOSsAreNoneUntilWritten()
    {
        var player = new PlayerSettings();
        Assert.Null(player.IOSBundleIdentifier);
        Assert.Equal(ScreenOrientation.Landscape, player.IOSOrientation);
        Assert.True(player.IOSStatusBarHidden);
        Assert.DoesNotContain("\"ios\"", player.ToJson(), StringComparison.Ordinal);

        player.Identifier = "net.abyssengine.orbit";
        Assert.Equal("net.abyssengine.orbit", player.EffectiveIOSBundleIdentifier);
        Assert.DoesNotContain("\"ios\"", player.ToJson(), StringComparison.Ordinal);

        player.IOSBundleIdentifier = "net.abyssengine.orbit-ios";
        player.IOSOrientation = ScreenOrientation.Auto;
        player.IOSStatusBarHidden = false;
        Assert.Equal("net.abyssengine.orbit-ios", player.EffectiveIOSBundleIdentifier);
        PlayerSettings read = PlayerSettings.Parse(player.ToJson());
        Assert.Equal(("net.abyssengine.orbit-ios", ScreenOrientation.Auto, false), (read.IOSBundleIdentifier, read.IOSOrientation, read.IOSStatusBarHidden));
        PlayerSettings copy = player.Copy();
        Assert.Equal(("net.abyssengine.orbit-ios", ScreenOrientation.Auto, false), (copy.IOSBundleIdentifier, copy.IOSOrientation, copy.IOSStatusBarHidden));

        // An orientation the engine does not know of is on its side.
        Assert.Equal(ScreenOrientation.Landscape, PlayerSettings.Parse("""{ "abyssPlayer": 1, "ios": { "orientation": "sideways" } }""").IOSOrientation);

        // No team until one is typed, written alone where it is all iOS says, read back and copied.
        Assert.Null(new PlayerSettings().IOSTeam);
        var teamed = new PlayerSettings { IOSTeam = "5KP73JJQPH" };
        Assert.Contains("\"team\": \"5KP73JJQPH\"", teamed.ToJson(), StringComparison.Ordinal);
        Assert.Equal("5KP73JJQPH", PlayerSettings.Parse(teamed.ToJson()).IOSTeam);
        Assert.Equal("5KP73JJQPH", teamed.Copy().IOSTeam);

        // The build number 1 until one is kept, written alone, read back and copied; one App Store
        // Connect does not take, read as none.
        Assert.Equal((null, 1), (new PlayerSettings().IOSBuildNumber, new PlayerSettings().EffectiveIOSBuildNumber));
        var numbered = new PlayerSettings { IOSBuildNumber = 12 };
        Assert.Contains("\"buildNumber\": 12", numbered.ToJson(), StringComparison.Ordinal);
        Assert.Equal(12, PlayerSettings.Parse(numbered.ToJson()).EffectiveIOSBuildNumber);
        Assert.Equal(12, numbered.Copy().IOSBuildNumber);
        Assert.Null(PlayerSettings.Parse("""{ "abyssPlayer": 1, "ios": { "buildNumber": 0 } }""").IOSBuildNumber);
        Assert.False(PlayerSettings.IsIOSBuildNumber(0));

        // No App Store Connect API key until one is chosen; one written alone, read back and copied.
        Assert.Equal((null, null, null), (new PlayerSettings().IOSApiKey, new PlayerSettings().IOSApiKeyId, new PlayerSettings().IOSApiIssuer));
        var keyed = new PlayerSettings { IOSApiKey = "keys/AuthKey_2X9R4HXF34.p8", IOSApiKeyId = "2X9R4HXF34", IOSApiIssuer = "57246542-96fe-1a63-e053-0824d011072a" };
        Assert.Contains("\"apiKey\": \"keys/AuthKey_2X9R4HXF34.p8\"", keyed.ToJson(), StringComparison.Ordinal);
        PlayerSettings keyRead = PlayerSettings.Parse(keyed.ToJson());
        Assert.Equal(("keys/AuthKey_2X9R4HXF34.p8", "2X9R4HXF34", "57246542-96fe-1a63-e053-0824d011072a"), (keyRead.IOSApiKey, keyRead.IOSApiKeyId, keyRead.IOSApiIssuer));
        PlayerSettings keyCopy = keyed.Copy();
        Assert.Equal(("keys/AuthKey_2X9R4HXF34.p8", "2X9R4HXF34", "57246542-96fe-1a63-e053-0824d011072a"), (keyCopy.IOSApiKey, keyCopy.IOSApiKeyId, keyCopy.IOSApiIssuer));
        Assert.Contains("\"apiIssuer\"", new PlayerSettings { IOSApiIssuer = "57246542-96fe-1a63-e053-0824d011072a" }.ToJson(), StringComparison.Ordinal);

        // No Google Play key until one is chosen; one written alone, read back and copied.
        Assert.Null(new PlayerSettings().AndroidGooglePlayKey);
        var played = new PlayerSettings { AndroidGooglePlayKey = "keys/play.json" };
        Assert.Contains("\"googlePlayKey\": \"keys/play.json\"", played.ToJson(), StringComparison.Ordinal);
        Assert.Equal("keys/play.json", PlayerSettings.Parse(played.ToJson()).AndroidGooglePlayKey);
        Assert.Equal("keys/play.json", played.Copy().AndroidGooglePlayKey);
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
        Assert.Equal(taken, PlayerSettings.IsAppleTeam(team));

    /// <summary>
    /// The game's identifier is none until written, and nothing is written of it; written, it is read
    /// back and copied, and is what macOS and Android are built with until each is given its own.
    /// </summary>
    [Fact]
    public void TheIdentifierIsWhatEachPlatformFollows()
    {
        var player = new PlayerSettings();
        Assert.Null(player.Identifier);
        Assert.DoesNotContain("\"identifier\"", player.ToJson(), StringComparison.Ordinal);
        Assert.Null(player.EffectiveMacBundleIdentifier);
        Assert.Null(player.EffectiveAndroidPackage);

        player.Identifier = "net.abyssengine.orbit";
        Assert.Equal("net.abyssengine.orbit", PlayerSettings.Parse(player.ToJson()).Identifier);
        Assert.Equal("net.abyssengine.orbit", player.Copy().Identifier);
        Assert.Equal(("net.abyssengine.orbit", "net.abyssengine.orbit"), (player.EffectiveMacBundleIdentifier, player.EffectiveAndroidPackage));
        Assert.DoesNotContain("\"mac\"", player.ToJson(), StringComparison.Ordinal);
        Assert.DoesNotContain("\"android\"", player.ToJson(), StringComparison.Ordinal);

        player.MacBundleIdentifier = "net.abyss-engine.orbit";
        player.AndroidPackage = "net.abyss_engine.orbit";
        Assert.Equal(("net.abyss-engine.orbit", "net.abyss_engine.orbit"), (player.EffectiveMacBundleIdentifier, player.EffectiveAndroidPackage));
    }

    /// <summary>A bundle identifier Apple takes: parts between dots, each of letters, digits and hyphens.</summary>
    [Theory]
    [InlineData("net.example.game", true)]
    [InlineData("net.example-studio.game-2", true)]
    [InlineData("game", true)]
    [InlineData("net.example_studio.game", false)]
    [InlineData("net..game", false)]
    [InlineData(".net.game", false)]
    [InlineData("net.ex ample.game", false)]
    [InlineData("", false)]
    public void ABundleIdentifierIsPartsBetweenDots(string name, bool taken) =>
        Assert.Equal(taken, PlayerSettings.IsBundleIdentifier(name));

    /// <summary>A package name Android takes: two parts or more between dots, each a letter and then letters, digits and underscores.</summary>
    [Theory]
    [InlineData("net.example.game", true)]
    [InlineData("net.example_2.game3", true)]
    [InlineData("game", false)]
    [InlineData("net.example-studio.game", false)]
    [InlineData("net.2example.game", false)]
    [InlineData("net..game", false)]
    [InlineData("net.example.", false)]
    [InlineData("", false)]
    public void AnAndroidPackageIsPartsBetweenDots(string name, bool taken) =>
        Assert.Equal(taken, PlayerSettings.IsAndroidPackage(name));

    /// <summary>The version as Windows' four numbers: what is missing or not a number is nothing, and what follows a dash is no part of it.</summary>
    [Theory]
    [InlineData("0.1.0", new[] { 0, 1, 0, 0 })]
    [InlineData("2", new[] { 2, 0, 0, 0 })]
    [InlineData("1.2.3.4.5", new[] { 1, 2, 3, 4 })]
    [InlineData("1.2.3-preview", new[] { 1, 2, 3, 0 })]
    [InlineData("one.2", new[] { 0, 2, 0, 0 })]
    [InlineData("", new[] { 0, 0, 0, 0 })]
    public void TheVersionIsFourNumbers(string version, int[] numbers)
    {
        Assert.Equal(numbers, new PlayerSettings { Version = version }.FileVersion);
    }

    /// <summary>
    /// Each Windows size is made from the default icon, unless Override for Windows gives it its own
    /// — and the image given is kept, but not used, while the box is unticked.
    /// </summary>
    [Fact]
    public void AWindowsSizeHasItsOwnIconOnlyWhenOverridden()
    {
        PlayerSettings player = Orbit();
        Assert.Equal("textures/logo16.png", player.WindowsIconFor(16)?.Path);
        Assert.Equal("textures/logo.png", player.WindowsIconFor(32)?.Path);

        player.OverrideWindowsIcons = false;
        Assert.Equal("textures/logo.png", player.WindowsIconFor(16)?.Path);
        Assert.Contains("logo16", player.ToJson(), StringComparison.Ordinal);

        player.Icon = null;
        Assert.Null(player.WindowsIconFor(32));
    }

    /// <summary>
    /// A window that says only some of itself is what a game starts with in the rest: one that says
    /// nothing of being resized can be, and one that says nothing of its height is the default's.
    /// </summary>
    [Fact]
    public void AWindowThatSaysLittleIsTheDefaultInTheRest()
    {
        PlayerSettings read = PlayerSettings.Parse("""{ "abyssPlayer": 1, "window": { "fullscreen": "borderless", "width": 800 } }""");

        Assert.Equal((FullscreenMode.Borderless, 800, BuildSettings.DefaultHeight, true), (read.Fullscreen, read.Width, read.Height, read.Resizable));
        Assert.Equal(FullscreenMode.Windowed, PlayerSettings.Parse("""{ "abyssPlayer": 1, "window": { "fullscreen": "exclusive" } }""").Fullscreen);
    }

    /// <summary>A size the executable does not carry is not read as one.</summary>
    [Fact]
    public void ASizeNoExecutableCarriesIsNotRead()
    {
        PlayerSettings read = PlayerSettings.Parse("""
            { "abyssPlayer": 1, "windows": { "overrideIcons": true, "icons": {
                "16": { "path": "a.png" }, "17": { "path": "b.png" }, "big": { "path": "c.png" }, "32": { "guid": "0f1e2d3c4b5a69788796a5b4c3d2e1f0" } } } }
            """);

        Assert.Equal([16], read.WindowsIcons.Keys);
    }

    /// <summary>What is not Player is refused, saying why: no version, a later one, not JSON, a field of the wrong kind.</summary>
    [Theory]
    [InlineData("""{ "product": "Orbit" }""", "abyssPlayer")]
    [InlineData("""{ "abyssPlayer": 2 }""", "version 2")]
    [InlineData("""{ "abyssPlayer": 0 }""", "version 0")]
    [InlineData("""{ "abyssPlayer": 1, "window": { "resizable": "yes" } }""", "not Player settings")]
    [InlineData("""{ "abyssPlayer": 1, "thirdPartyNotices": "no" }""", "not Player settings")]
    [InlineData("not json", "not Player settings")]
    public void WhatIsNotPlayerIsRefused(string json, string said)
    {
        FormatException refused = Assert.Throws<FormatException>(() => PlayerSettings.Parse(json));

        Assert.Contains(said, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A game with no <c>player.json</c> takes its name and its window from its <c>build.json</c>, as
    /// it said them before there was a Player; and writing Player takes them out of it, keeping its scenes.
    /// </summary>
    [Fact]
    public void PlayerTakesTheNameAndTheWindowFromTheBuildBeforeItHasAFile()
    {
        var build = new BuildSettings { Product = "Orbit", Width = 1920, Height = 1080 };
        build.Scenes.Add(new BuildScene("scenes/level.scene", Logo));
        build.Write(_root);

        PlayerSettings player = PlayerSettings.Read(_root);
        Assert.Equal(("Orbit", 1920, 1080), (player.Product, player.Width, player.Height));
        Assert.False(File.Exists(PlayerSettings.FileIn(_root)));

        player.Company = "Abyss Samples";
        player.Write(_root);

        BuildSettings after = BuildSettings.Read(_root);
        Assert.Equal((string.Empty, BuildSettings.DefaultWidth, BuildSettings.DefaultHeight), (after.Product, after.Width, after.Height));
        Assert.Equal("scenes/level.scene", Assert.Single(after.Scenes).Path);
        Assert.Equal(("Orbit", 1920, "Abyss Samples"), (PlayerSettings.Read(_root).Product, PlayerSettings.Read(_root).Width, PlayerSettings.Read(_root).Company));

        // And a game with neither starts as every game does.
        string empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);
        Assert.Equal(new PlayerSettings().ToJson(), PlayerSettings.Read(empty).ToJson());
    }

    /// <summary>
    /// An icon moved since it was picked is named where it is now, found by its identity; one with
    /// none is given the identity of the file at its path; one that is nowhere keeps its path. The
    /// settings resolved are a copy.
    /// </summary>
    [Fact]
    public void AMovedIconIsNamedWhereItIsNow()
    {
        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(Path.Combine(assets, "art"));
        File.WriteAllText(Path.Combine(assets, "art", "logo.png"), "png");
        File.WriteAllText(Path.Combine(assets, "art", "logo.png" + AssetDatabase.Sidecar), $$"""{ "version": 2, "guid": "{{Logo}}" }""");
        File.WriteAllText(Path.Combine(assets, "art", "small.png"), "png");
        AssetDatabase database = AssetDatabase.Open(assets);

        PlayerSettings player = Orbit();
        player.WindowsIcons[16] = new SettingsImage("art/small.png", AssetGuid.None);
        player.WindowsIcons[32] = new SettingsImage("art/gone.png", AssetGuid.None);

        PlayerSettings resolved = player.Resolved(database);

        Assert.Equal(new SettingsImage("art/logo.png", Logo), resolved.Icon);
        Assert.Equal(new SettingsImage("art/small.png", database.IdOf("art/small.png")), resolved.WindowsIcons[16]);
        Assert.True(resolved.WindowsIcons[16].Guid.Known);
        Assert.Equal(new SettingsImage("art/gone.png", AssetGuid.None), resolved.WindowsIcons[32]);
        Assert.Equal("textures/logo.png", player.Icon?.Path);
        Assert.Equal("art/small.png", player.WindowsIcons[16].Path);
        Assert.Equal((player.Company, player.Product, player.Fullscreen, player.OverrideWindowsIcons, player.ThirdPartyNotices, player.Optimize), (resolved.Company, resolved.Product, resolved.Fullscreen, resolved.OverrideWindowsIcons, resolved.ThirdPartyNotices, resolved.Optimize));
    }

    /// <summary>
    /// A game plays with the Player its pack holds; a pack made before Player has the name and the
    /// window its build's settings said; from its folders, the <c>player.json</c> there.
    /// </summary>
    [Fact]
    public void AGamePlaysWithThePlayerItsPackOrItsFoldersHold()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);
        new PlayerSettings { Product = "From folders", Fullscreen = FullscreenMode.Borderless }.Write(home);

        PlayerStart folders = Player.Plan(home, []);
        Assert.Equal(("From folders", FullscreenMode.Borderless), (folders.Player.Product, folders.Player.Fullscreen));

        string beside = Path.Combine(home, Pack.Main);
        Packed(beside, new BuildSettings { Product = "Old", Width = 800 }, Orbit());
        PlayerStart packed = Player.Plan(home, []);
        Assert.Equal(("Orbit", 1920, "Abyss Samples"), (packed.Player.Product, packed.Player.Width, packed.Player.Company));

        string old = Path.Combine(_root, "old.abypack");
        Packed(old, new BuildSettings { Product = "Old", Width = 800, Height = 600 }, null);
        PlayerStart before = Player.Plan(home, ["--pack", old]);
        Assert.Equal(("Old", 800, 600), (before.Player.Product, before.Player.Width, before.Player.Height));
    }

    /// <summary>A pack holding a scene, the build's settings and, unless there is none, Player.</summary>
    private static void Packed(string path, BuildSettings settings, PlayerSettings? player)
    {
        using PackWriter writer = PackWriter.Create(path, AssetGuid.Parse("00112233445566778899aabbccddeeff"));
        writer.Add(Logo, 0, PackEntryKind.Scene, "scenes/level.scene", [1, 2, 3]);
        writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(settings.ToJson()));
        if (player is not null)
        {
            writer.Add(AssetGuid.None, 1, PackEntryKind.Settings, PlayerSettings.PathName, Encoding.UTF8.GetBytes(player.ToJson()));
        }

        writer.Finish();
    }
}
