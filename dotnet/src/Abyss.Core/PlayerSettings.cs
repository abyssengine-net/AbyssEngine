using System.Globalization;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>How a built game's window fills the screen.</summary>
public enum FullscreenMode
{
    /// <summary>A window, of the size Player says.</summary>
    Windowed,

    /// <summary>A window without a border the size of the screen it is on, the desktop's resolution kept.</summary>
    Borderless,
}

/// <summary>Which way a game on a phone or a tablet is held.</summary>
public enum ScreenOrientation
{
    /// <summary>On its side, either way round, turned as the device is.</summary>
    Landscape,

    /// <summary>Upright, either way up, turned as the device is.</summary>
    Portrait,

    /// <summary>Any way, turned as the device is unless its owner has locked it.</summary>
    Auto,
}

/// <summary>What a built game's executable is compiled for: the engine's Rust, which most of it is; the game's C# is compiled as it is either way.</summary>
public enum BuildOptimization
{
    /// <summary>As fast as the engine runs.</summary>
    Speed,

    /// <summary>As small as it can be, some of the engine's speed given for it.</summary>
    Size,
}

/// <summary>The page a game built for the web plays on: one of the engine's, or its own.</summary>
public enum WebPage
{
    /// <summary>Black, its name and a thin bar, then the game in the whole window.</summary>
    Minimal,

    /// <summary>Its icon and name on its own colors, a rounded bar and how far along it is, then the game in the whole window.</summary>
    Branded,

    /// <summary>The game in a box at its shape on a page of its own colors, its name above and a Fullscreen button.</summary>
    Framed,

    /// <summary>Loaded, it waits for a press of Play, so the game's sound starts with its first frame.</summary>
    ClickToPlay,

    /// <summary>The game's own, its <c>web/index.html</c>.</summary>
    Own,
}

/// <summary>An image a setting names: by its path under the assets and by its identity, which finds it where it has been moved.</summary>
/// <param name="Path">The image, <c>textures/icon.png</c>.</param>
/// <param name="Guid">Its identity; <see cref="AssetGuid.None"/> for none.</param>
public sealed record SettingsImage(string Path, AssetGuid Guid);

/// <summary>
/// What a built game is, to a player and to the platform: Player in Project Settings,
/// <c>settings/player.json</c> beside the game's assets.
/// </summary>
/// <remarks>
/// <para>
/// The company, product name and version, and on Windows the executable's description and copyright,
/// which follow the product name and company unless written (null here). The icon: a PNG from the
/// assets made into every size an executable carries, on Windows each size its own image under
/// Override for Windows. The window: windowed or borderless, its size, and whether it resizes. What
/// each platform knows it by: a Mac and an iOS bundle identifier, an Android package name, and a
/// phone's orientation.
/// </para>
/// <para>
/// A game with no <c>player.json</c> takes its name and window from <c>settings/build.json</c>, which
/// held them first; writing Player takes them out of it.
/// </para>
/// </remarks>
public sealed class PlayerSettings
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "player.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/player.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The version a game starts at.</summary>
    public const string DefaultVersion = "0.1.0";

    /// <summary>The sizes a Windows executable carries its icon at, the largest first: what Explorer, the taskbar and the title bar ask for.</summary>
    public static IReadOnlyList<int> WindowsIconSizes { get; } = [256, 128, 64, 48, 32, 24, 16];

    /// <summary>Who makes the game.</summary>
    public string Company { get; set; } = string.Empty;

    /// <summary>What the game is called: its window's title and its executable's name; empty for the game's folder's.</summary>
    public string Product { get; set; } = string.Empty;

    /// <summary>Its version, <c>major.minor.patch</c>.</summary>
    public string Version { get; set; } = DefaultVersion;

    /// <summary>Its icon, a PNG from the assets; null for the platform's own.</summary>
    public SettingsImage? Icon { get; set; }

    /// <summary>How its window fills the screen.</summary>
    public FullscreenMode Fullscreen { get; set; } = FullscreenMode.Windowed;

    /// <summary>How wide its window opens, in logical pixels.</summary>
    public int Width { get; set; } = BuildSettings.DefaultWidth;

    /// <summary>How tall its window opens, in logical pixels.</summary>
    public int Height { get; set; } = BuildSettings.DefaultHeight;

    /// <summary>Whether a player can resize its window.</summary>
    public bool Resizable { get; set; } = true;

    /// <summary>The executable's description on Windows; null to follow <see cref="Product"/>.</summary>
    public string? Description { get; set; }

    /// <summary>The executable's copyright on Windows; null for "© year" and <see cref="Company"/>.</summary>
    public string? Copyright { get; set; }

    /// <summary>Whether the Windows executable's icon sizes may each be given an image of their own: Override for Windows.</summary>
    public bool OverrideWindowsIcons { get; set; }

    /// <summary>
    /// What every platform that knows an app by a name of its own knows the game by, unless its own
    /// section gives another: a domain its maker owns, reversed, and the game, <c>net.example.game</c>.
    /// Null until typed: none is made up, as one made from the company's name would name a domain
    /// nobody may own.
    /// </summary>
    public string? Identifier { get; set; }

    /// <summary>
    /// The Mac app's bundle identifier, which macOS knows it by — its settings, its place in the Dock, its
    /// permissions: a domain its maker owns, reversed, and the game, <c>net.example.game</c>, letters,
    /// digits and hyphens between dots. Null to follow <see cref="Identifier"/>, and a macOS build asks
    /// for one where neither is typed.
    /// </summary>
    public string? MacBundleIdentifier { get; set; }

    /// <summary>The Mac app's icon in layers, on Apple's plate; none set for the Default Icon filling it. See <see cref="IconLayers"/>.</summary>
    public IconLayers MacIcon { get; set; } = IconLayers.None;

    /// <summary>The Android app's adaptive icon in layers; none set for the Default Icon filling the launcher's shape. See <see cref="IconLayers"/>.</summary>
    public IconLayers AndroidIcon { get; set; } = IconLayers.None;

    /// <summary>
    /// The Android app's package name, which Android and Google Play know it by (its data, updates and
    /// store page): a reversed domain and the game, <c>net.example.game</c>, each part a letter then
    /// letters, digits and underscores. Null to follow <see cref="Identifier"/>; an Android build asks
    /// for one where neither is typed. Google Play never lets an app change it.
    /// </summary>
    public string? AndroidPackage { get; set; }

    /// <summary>
    /// The iOS app's bundle identifier, which iOS and the App Store know it by — its data, its updates,
    /// its store page: a reversed domain and the game, <c>net.example.game</c>, letters, digits and
    /// hyphens between dots. Null to follow <see cref="Identifier"/>, and an iOS build asks for one
    /// where neither is typed.
    /// </summary>
    public string? IOSBundleIdentifier { get; set; }

    /// <summary>The bundle identifier an iOS app is built with: <see cref="IOSBundleIdentifier"/>, or <see cref="Identifier"/>; null for neither.</summary>
    public string? EffectiveIOSBundleIdentifier => IOSBundleIdentifier ?? Identifier;

    /// <summary>Which way the game is held on an iPhone or an iPad; on its side unless a game says otherwise.</summary>
    public ScreenOrientation IOSOrientation { get; set; } = ScreenOrientation.Landscape;

    /// <summary>Whether iOS's status bar, the time and the battery, is hidden over the game; hidden unless a game says otherwise.</summary>
    public bool IOSStatusBarHidden { get; set; } = true;

    /// <summary>
    /// The Apple Developer team an iOS app for an iPhone or an iPad is signed for: its Team ID, ten
    /// letters and digits, as the developer's account's Membership details show it. Null until typed;
    /// a build for the Simulator needs none.
    /// </summary>
    public string? IOSTeam { get; set; }

    /// <summary>
    /// The iOS app's build number, <c>CFBundleVersion</c>, which App Store Connect tells one upload
    /// of a <see cref="Version"/> from another by and takes once only; players see the Version. The
    /// editor raises it by one after each upload. Null for 1.
    /// </summary>
    public int? IOSBuildNumber { get; set; }

    /// <summary>
    /// The App Store Connect API key an iOS app is signed and sent to App Store Connect with, in place of an Apple Account
    /// signed in to Xcode: its private key's <c>.p8</c> file, a path of the game's folder or a whole one; null for none.
    /// Cloud builds have it from the online project's secrets.
    /// </summary>
    public string? IOSApiKey { get; set; }

    /// <summary>The API key's Key ID, ten letters and digits, as App Store Connect shows it beside the key; null for none.</summary>
    public string? IOSApiKeyId { get; set; }

    /// <summary>The API key's Issuer ID, a UUID, as App Store Connect shows it over its keys; null for none.</summary>
    public string? IOSApiIssuer { get; set; }

    /// <summary>The build number an iOS app is built with: <see cref="IOSBuildNumber"/>, or 1.</summary>
    public int EffectiveIOSBuildNumber => IOSBuildNumber ?? 1;

    /// <summary>Whether App Store Connect takes <paramref name="number"/> as an iOS app's build number: a whole number from 1.</summary>
    public static bool IsIOSBuildNumber(int number) => number >= 1;

    /// <summary>The iOS app's icon in layers, filling the square iOS rounds; none set for the Default Icon filling it. See <see cref="IconLayers"/>.</summary>
    public IconLayers IOSIcon { get; set; } = IconLayers.None;

    /// <summary>Whether <paramref name="team"/> is a Team ID Apple gives: ten capital letters and digits.</summary>
    public static bool IsAppleTeam(string? team) =>
        team is { Length: 10 } && team.All(letter => char.IsAsciiDigit(letter) || char.IsAsciiLetterUpper(letter));

    /// <summary>The bundle identifier a Mac app is built with: <see cref="MacBundleIdentifier"/>, or <see cref="Identifier"/>; null for neither.</summary>
    public string? EffectiveMacBundleIdentifier => MacBundleIdentifier ?? Identifier;

    /// <summary>The package name an Android app is built with: <see cref="AndroidPackage"/>, or <see cref="Identifier"/>; null for neither.</summary>
    public string? EffectiveAndroidPackage => AndroidPackage ?? Identifier;

    /// <summary>The largest version code Google Play takes.</summary>
    public const int MaxAndroidVersionCode = 2_100_000_000;

    /// <summary>
    /// The Android app's version code, which Google Play tells one upload from another by, each larger
    /// than the last; players see <see cref="Version"/>. Null to follow the Version
    /// (<see cref="VersionCodeOf"/>).
    /// </summary>
    public int? AndroidVersionCode { get; set; }

    /// <summary>The version code an Android app is built with: <see cref="AndroidVersionCode"/>, or worked out of <see cref="Version"/>; null where neither gives one.</summary>
    public int? EffectiveAndroidVersionCode => AndroidVersionCode ?? VersionCodeOf(Version);

    /// <summary>
    /// The version code worked out of a version, its major times 10000, its minor times 100 and its
    /// patch, so that it rises as the version does: 10203 for 1.2.3. Null where a minor or a patch of
    /// 100 or more would not keep it rising, or the number is not one Google Play takes.
    /// </summary>
    public static int? VersionCodeOf(string version)
    {
        ArgumentNullException.ThrowIfNull(version);

        int[] parts = EngineVersion.Parts(version);
        long code = (parts[0] * 10_000L) + (parts[1] * 100L) + parts[2];
        return parts[1] < 100 && parts[2] < 100 && code is >= 1 and <= MaxAndroidVersionCode ? (int)code : null;
    }

    /// <summary>Whether Google Play takes a version code: a whole number from 1 to <see cref="MaxAndroidVersionCode"/>.</summary>
    public static bool IsAndroidVersionCode(int code) => code is >= 1 and <= MaxAndroidVersionCode;

    /// <summary>
    /// Whether an Android build is signed with the game's own release key, which Google Play takes,
    /// rather than the debug key each computer makes, which a phone installs and Play refuses.
    /// </summary>
    public bool AndroidReleaseKey { get; set; }

    /// <summary>
    /// The keystore the release key is in: a path of the game's folder, <c>keys/orbit.keystore</c>,
    /// or a whole one; null for none chosen. Its passwords are never written here.
    /// </summary>
    public string? AndroidKeystore { get; set; }

    /// <summary>The release key's alias in the keystore; null for none chosen.</summary>
    public string? AndroidKeyAlias { get; set; }

    /// <summary>
    /// The key of the Google Play service account an App Bundle is uploaded with: its JSON file, a path of the game's
    /// folder or a whole one; null for none. Cloud builds have it from the online project's secrets.
    /// </summary>
    public string? AndroidGooglePlayKey { get; set; }

    /// <summary>Which way the game is held on an Android phone or tablet; on its side unless a game says otherwise.</summary>
    public ScreenOrientation AndroidOrientation { get; set; } = ScreenOrientation.Landscape;

    /// <summary>
    /// Whether the game has the whole of an Android device's screen, its status and navigation bars
    /// hidden until a swipe from an edge shows them for a moment; on unless a game says otherwise.
    /// </summary>
    public bool AndroidFullscreen { get; set; } = true;

    /// <summary>
    /// How many samples a camera draws with on Android where it says none of its own: 1 for no MSAA,
    /// unless a game says otherwise, or 2, 4 or 8. A phone's GPU pays for MSAA in every pass Bevy
    /// draws a picture in; see <see cref="RenderSetup.CameraMsaa"/>.
    /// </summary>
    public int AndroidMsaa { get; set; } = 1;

    /// <summary>
    /// Whether an Android build is made for x86-64 as well as for 64-bit ARM: for Chromebooks and the
    /// emulator on a PC, which run no ARM app at full speed, at the cost of compiling the game twice
    /// and an app about twice the size. Off unless a game says otherwise.
    /// </summary>
    public bool AndroidX64 { get; set; }

    /// <summary>
    /// Whether a build writes <c>THIRD-PARTY-NOTICES.txt</c> beside the executable: the licenses of the
    /// code it carries, which most of them ask to go with it. On unless a game says otherwise.
    /// </summary>
    public bool ThirdPartyNotices { get; set; } = true;

    /// <summary>What its executable is compiled for; Speed unless a game says otherwise.</summary>
    public BuildOptimization Optimize { get; set; } = BuildOptimization.Speed;

    /// <summary>
    /// Whether its executable carries .NET's culture data: dates, numbers and text compared and
    /// cased as each language has them, which on Linux .NET reads from ICU, a library not every
    /// machine has. Off unless a game says otherwise: every culture the invariant one, and the game
    /// starts wherever it is copied.
    /// </summary>
    public bool CultureData { get; set; }

    /// <summary>The background of a new game's page for the web, a dark plum.</summary>
    public const string DefaultWebBackground = "#14121a";

    /// <summary>The accent of a new game's page for the web, its bar and buttons, a violet.</summary>
    public const string DefaultWebAccent = "#8b6cf0";

    /// <summary>The page a web build plays the game on; Branded unless a game says otherwise.</summary>
    public WebPage WebPage { get; set; } = WebPage.Branded;

    /// <summary>The page's background, <c>#rrggbb</c>, behind its icon and name and round the game's box.</summary>
    public string WebBackground { get; set; } = DefaultWebBackground;

    /// <summary>The page's accent, <c>#rrggbb</c>: its bar and its buttons.</summary>
    public string WebAccent { get; set; } = DefaultWebAccent;

    /// <summary>Whether the Branded and Framed pages say the game was made with the engine; on unless a game says otherwise.</summary>
    public bool WebBadge { get; set; } = true;

    /// <summary>What a page is called in the file and by the build: <c>minimal</c>, <c>branded</c>, <c>framed</c>, <c>click</c>, <c>own</c>.</summary>
    public static string NameOf(WebPage page) => page switch
    {
        WebPage.Minimal => "minimal",
        WebPage.Framed => "framed",
        WebPage.ClickToPlay => "click",
        WebPage.Own => "own",
        _ => "branded",
    };

    /// <summary>What an orientation is called in the file: <c>landscape</c>, <c>portrait</c>, <c>auto</c>.</summary>
    public static string NameOf(ScreenOrientation orientation) => orientation switch
    {
        ScreenOrientation.Portrait => "portrait",
        ScreenOrientation.Auto => "auto",
        _ => "landscape",
    };

    /// <summary>Whether <paramref name="samples"/> is a number of samples a camera draws with: 1 for none, 2, 4 or 8.</summary>
    public static bool IsMsaa(int samples) => samples is 1 or 2 or 4 or 8;

    /// <summary>
    /// Whether <paramref name="name"/> is a package name Android takes: two parts or more between dots,
    /// each a letter and then letters, digits and underscores.
    /// </summary>
    public static bool IsAndroidPackage(string? name) =>
        name is { Length: > 0 }
        && name.Split('.') is { Length: >= 2 } parts
        && parts.All(part => part.Length > 0 && char.IsAsciiLetter(part[0]) && part.All(each => char.IsAsciiLetterOrDigit(each) || each == '_'));

    /// <summary>
    /// Whether <paramref name="name"/> is a bundle identifier Apple takes: parts between dots, each of
    /// letters, digits and hyphens.
    /// </summary>
    public static bool IsBundleIdentifier(string? name) =>
        name is { Length: > 0 }
        && name.Split('.').All(part => part.Length > 0 && part.All(each => char.IsAsciiLetterOrDigit(each) || each == '-'));

    /// <summary>Whether <paramref name="color"/> is one a page takes: <c>#rrggbb</c>.</summary>
    public static bool IsWebColor(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);

    /// <summary>The images given to the Windows executable's sizes, by size: each used as it is in place of one made from <see cref="Icon"/>.</summary>
    public Dictionary<int, SettingsImage> WindowsIcons { get; } = [];

    /// <summary>What the game is called, its folder's name where Player does not say.</summary>
    /// <param name="fallback">What to call it otherwise: the game's folder's name, or its assembly's.</param>
    public string ProductOr(string fallback) => Product.Length > 0 ? Product : fallback;

    /// <summary>The description the executable is given: <see cref="Description"/>, or the product's name.</summary>
    public string DescriptionOr(string fallback) => Description ?? ProductOr(fallback);

    /// <summary>The copyright the executable is given: <see cref="Copyright"/>, or "© year" and the company; empty with no company.</summary>
    /// <param name="year">The year it says, the build's.</param>
    public string CopyrightFor(int year) =>
        Copyright ?? (Company.Length > 0 ? string.Create(CultureInfo.InvariantCulture, $"© {year} {Company}") : string.Empty);

    /// <summary>The image a Windows icon size is made from: its own where Override for Windows gives it one, the default icon otherwise; null for none.</summary>
    public SettingsImage? WindowsIconFor(int size) =>
        OverrideWindowsIcons && WindowsIcons.TryGetValue(size, out SettingsImage? own) ? own : Icon;

    /// <summary>The version as Windows' four numbers, <c>0.1.0</c> as 0, 1, 0, 0; what is not a number counts as nothing.</summary>
    public IReadOnlyList<int> FileVersion => EngineVersion.Parts(Version);

    /// <summary>Where a game keeps it: <c>settings/player.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>
    /// A game's Player; for one with no <c>player.json</c>, the name and window its <c>build.json</c> says.
    /// </summary>
    /// <exception cref="FormatException">A file is not settings this build reads.</exception>
    /// <exception cref="IOException">A file is there and cannot be read.</exception>
    public static PlayerSettings Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        if (File.Exists(file))
        {
            return Parse(File.ReadAllText(file));
        }

        BuildSettings build = BuildSettings.Read(game);
        return new PlayerSettings { Product = build.Product, Width = build.Width, Height = build.Height };
    }

    /// <summary>Settings from their text.</summary>
    /// <exception cref="FormatException">It is not settings this build reads, saying why.</exception>
    public static PlayerSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            int number = JsonFiles.VersionOf(root, "abyssPlayer", "Player settings", CurrentVersion);

            var settings = new PlayerSettings
            {
                Company = JsonFiles.StringOrNull(root, "company") ?? string.Empty,
                Product = JsonFiles.StringOrNull(root, "product") ?? string.Empty,
                Version = JsonFiles.StringOrNull(root, "version") ?? DefaultVersion,
                Icon = Image(root, "icon"),
                Description = JsonFiles.StringOrNull(root, "description"),
                Copyright = JsonFiles.StringOrNull(root, "copyright"),
                Identifier = JsonFiles.StringOrNull(root, "identifier"),
                ThirdPartyNotices = !root.TryGetProperty("thirdPartyNotices", out JsonElement notices) || notices.GetBoolean(),
                Optimize = JsonFiles.StringOrNull(root, "optimize") == "size" ? BuildOptimization.Size : BuildOptimization.Speed,
                CultureData = root.TryGetProperty("cultureData", out JsonElement culture) && culture.ValueKind == JsonValueKind.True,
            };

            if (root.TryGetProperty("window", out JsonElement window))
            {
                settings.Fullscreen = JsonFiles.StringOrNull(window, "fullscreen") == "borderless" ? FullscreenMode.Borderless : FullscreenMode.Windowed;
                settings.Width = Size(window, "width", BuildSettings.DefaultWidth);
                settings.Height = Size(window, "height", BuildSettings.DefaultHeight);
                settings.Resizable = !window.TryGetProperty("resizable", out JsonElement resizable) || resizable.GetBoolean();
            }

            if (root.TryGetProperty("windows", out JsonElement windows))
            {
                settings.OverrideWindowsIcons = windows.TryGetProperty("overrideIcons", out JsonElement overriding) && overriding.GetBoolean();
                if (windows.TryGetProperty("icons", out JsonElement icons))
                {
                    foreach (JsonProperty icon in icons.EnumerateObject())
                    {
                        if (int.TryParse(icon.Name, NumberStyles.None, CultureInfo.InvariantCulture, out int size)
                            && WindowsIconSizes.Contains(size)
                            && Image(icon.Value) is { } image)
                        {
                            settings.WindowsIcons[size] = image;
                        }
                    }
                }
            }

            if (root.TryGetProperty("mac", out JsonElement mac))
            {
                settings.MacBundleIdentifier = JsonFiles.StringOrNull(mac, "bundleIdentifier");
                settings.MacIcon = Layers(mac);
            }

            if (root.TryGetProperty("android", out JsonElement android))
            {
                settings.AndroidPackage = JsonFiles.StringOrNull(android, "package");
                settings.AndroidVersionCode = android.TryGetProperty("versionCode", out JsonElement code) && code.TryGetInt32(out int typed) ? typed : null;
                settings.AndroidReleaseKey = android.TryGetProperty("releaseKey", out JsonElement release) && release.ValueKind == JsonValueKind.True;
                settings.AndroidKeystore = JsonFiles.StringOrNull(android, "keystore");
                settings.AndroidKeyAlias = JsonFiles.StringOrNull(android, "keyAlias");
                settings.AndroidGooglePlayKey = JsonFiles.StringOrNull(android, "googlePlayKey");
                settings.AndroidIcon = Layers(android);
                string? orientation = JsonFiles.StringOrNull(android, "orientation");
                settings.AndroidOrientation = Enum.GetValues<ScreenOrientation>().FirstOrDefault(each => NameOf(each) == orientation, ScreenOrientation.Landscape);
                settings.AndroidFullscreen = !android.TryGetProperty("fullscreen", out JsonElement full) || full.GetBoolean();
                settings.AndroidMsaa = android.TryGetProperty("msaa", out JsonElement msaa) && msaa.TryGetInt32(out int samples) && IsMsaa(samples) ? samples : 1;
                settings.AndroidX64 = android.TryGetProperty("x64", out JsonElement x64) && x64.ValueKind == JsonValueKind.True;
            }

            if (root.TryGetProperty("ios", out JsonElement ios))
            {
                settings.IOSBundleIdentifier = JsonFiles.StringOrNull(ios, "bundleIdentifier");
                string? orientation = JsonFiles.StringOrNull(ios, "orientation");
                settings.IOSOrientation = Enum.GetValues<ScreenOrientation>().FirstOrDefault(each => NameOf(each) == orientation, ScreenOrientation.Landscape);
                settings.IOSStatusBarHidden = !ios.TryGetProperty("statusBarHidden", out JsonElement hidden) || hidden.GetBoolean();
                settings.IOSTeam = JsonFiles.StringOrNull(ios, "team");
                settings.IOSBuildNumber = ios.TryGetProperty("buildNumber", out JsonElement build) && build.TryGetInt32(out int built) && IsIOSBuildNumber(built) ? built : null;
                settings.IOSApiKey = JsonFiles.StringOrNull(ios, "apiKey");
                settings.IOSApiKeyId = JsonFiles.StringOrNull(ios, "apiKeyId");
                settings.IOSApiIssuer = JsonFiles.StringOrNull(ios, "apiIssuer");
                settings.IOSIcon = Layers(ios);
            }

            // A page or a color the engine does not know of is its own default, as the build takes it.
            if (root.TryGetProperty("web", out JsonElement web))
            {
                string? page = JsonFiles.StringOrNull(web, "page");
                settings.WebPage = Enum.GetValues<WebPage>().FirstOrDefault(each => NameOf(each) == page, WebPage.Branded);
                settings.WebBackground = JsonFiles.StringOrNull(web, "background") is { } background && IsWebColor(background) ? background.ToLowerInvariant() : DefaultWebBackground;
                settings.WebAccent = JsonFiles.StringOrNull(web, "accent") is { } accent && IsWebColor(accent) ? accent.ToLowerInvariant() : DefaultWebAccent;
                settings.WebBadge = !web.TryGetProperty("badge", out JsonElement badge) || badge.GetBoolean();
            }

            return settings;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or ArgumentException)
        {
            throw new FormatException($"it is not Player settings: {refused.Message}", refused);
        }
    }

    /// <summary>The settings as their file holds them: only what differs from what a game starts with.</summary>
    public string ToJson()
    {
        return JsonFiles.FileText(writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssPlayer", CurrentVersion);
            WriteText(writer, "company", Company);
            WriteText(writer, "product", Product);
            writer.WriteString("version", Version);
            WriteImage(writer, "icon", Icon);

            if (Description is not null)
            {
                writer.WriteString("description", Description);
            }

            if (Copyright is not null)
            {
                writer.WriteString("copyright", Copyright);
            }

            if (Identifier is not null)
            {
                writer.WriteString("identifier", Identifier);
            }

            // Only when it is off: a game says nothing of what every game does.
            if (!ThirdPartyNotices)
            {
                writer.WriteBoolean("thirdPartyNotices", false);
            }

            // And only when it is Size, as written here: the build reads it from the file so, as
            // `dotnet publish` alone does too (see dotnet/build/Abyss.Game.targets).
            if (Optimize == BuildOptimization.Size)
            {
                writer.WriteString("optimize", "size");
            }

            // Likewise only when it is on, read from the file by the build.
            if (CultureData)
            {
                writer.WriteBoolean("cultureData", true);
            }

            // The page for the web, where a game says anything of it but what every game has.
            if (WebPage != WebPage.Branded || WebBackground != DefaultWebBackground || WebAccent != DefaultWebAccent || !WebBadge)
            {
                writer.WriteStartObject("web");
                writer.WriteString("page", NameOf(WebPage));
                writer.WriteString("background", WebBackground);
                writer.WriteString("accent", WebAccent);
                writer.WriteBoolean("badge", WebBadge);
                writer.WriteEndObject();
            }

            writer.WriteStartObject("window");
            writer.WriteString("fullscreen", Fullscreen == FullscreenMode.Borderless ? "borderless" : "windowed");
            writer.WriteNumber("width", Width);
            writer.WriteNumber("height", Height);
            writer.WriteBoolean("resizable", Resizable);
            writer.WriteEndObject();

            if (OverrideWindowsIcons || WindowsIcons.Count > 0)
            {
                writer.WriteStartObject("windows");
                writer.WriteBoolean("overrideIcons", OverrideWindowsIcons);
                writer.WriteStartObject("icons");
                foreach (int size in WindowsIconSizes.Where(WindowsIcons.ContainsKey))
                {
                    WriteImage(writer, size.ToString(CultureInfo.InvariantCulture), WindowsIcons[size]);
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            if (MacBundleIdentifier is not null || !MacIcon.SaysNothing)
            {
                writer.WriteStartObject("mac");
                if (MacBundleIdentifier is not null)
                {
                    writer.WriteString("bundleIdentifier", MacBundleIdentifier);
                }

                WriteLayers(writer, MacIcon);
                writer.WriteEndObject();
            }

            if (AndroidPackage is not null || AndroidVersionCode is not null || AndroidOrientation != ScreenOrientation.Landscape || !AndroidFullscreen || AndroidMsaa != 1
                || AndroidX64 || AndroidReleaseKey || AndroidKeystore is not null || AndroidKeyAlias is not null || AndroidGooglePlayKey is not null || !AndroidIcon.SaysNothing)
            {
                writer.WriteStartObject("android");
                if (AndroidPackage is not null)
                {
                    writer.WriteString("package", AndroidPackage);
                }

                if (AndroidVersionCode is { } code)
                {
                    writer.WriteNumber("versionCode", code);
                }

                if (AndroidReleaseKey)
                {
                    writer.WriteBoolean("releaseKey", true);
                }

                if (AndroidKeystore is not null)
                {
                    writer.WriteString("keystore", AndroidKeystore);
                }

                if (AndroidKeyAlias is not null)
                {
                    writer.WriteString("keyAlias", AndroidKeyAlias);
                }

                if (AndroidGooglePlayKey is not null)
                {
                    writer.WriteString("googlePlayKey", AndroidGooglePlayKey);
                }

                WriteLayers(writer, AndroidIcon);

                writer.WriteString("orientation", NameOf(AndroidOrientation));
                writer.WriteBoolean("fullscreen", AndroidFullscreen);
                if (AndroidMsaa != 1)
                {
                    writer.WriteNumber("msaa", AndroidMsaa);
                }

                if (AndroidX64)
                {
                    writer.WriteBoolean("x64", true);
                }

                writer.WriteEndObject();
            }

            if (IOSBundleIdentifier is not null || IOSOrientation != ScreenOrientation.Landscape || !IOSStatusBarHidden || IOSTeam is not null || IOSBuildNumber is not null
                || IOSApiKey is not null || IOSApiKeyId is not null || IOSApiIssuer is not null || !IOSIcon.SaysNothing)
            {
                writer.WriteStartObject("ios");
                if (IOSBundleIdentifier is not null)
                {
                    writer.WriteString("bundleIdentifier", IOSBundleIdentifier);
                }

                writer.WriteString("orientation", NameOf(IOSOrientation));
                writer.WriteBoolean("statusBarHidden", IOSStatusBarHidden);
                if (IOSTeam is not null)
                {
                    writer.WriteString("team", IOSTeam);
                }

                if (IOSBuildNumber is { } number)
                {
                    writer.WriteNumber("buildNumber", number);
                }

                if (IOSApiKey is not null)
                {
                    writer.WriteString("apiKey", IOSApiKey);
                }

                if (IOSApiKeyId is not null)
                {
                    writer.WriteString("apiKeyId", IOSApiKeyId);
                }

                if (IOSApiIssuer is not null)
                {
                    writer.WriteString("apiIssuer", IOSApiIssuer);
                }

                WriteLayers(writer, IOSIcon);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }, JsonFiles.Options);
    }

    /// <summary>
    /// Writes Player into a game's folder, and takes the name and the window out of its <c>build.json</c>.
    /// </summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());

        if (File.Exists(BuildSettings.FileIn(game)))
        {
            BuildSettings build = BuildSettings.Read(game);
            if (build.Product.Length > 0 || build.Width != BuildSettings.DefaultWidth || build.Height != BuildSettings.DefaultHeight)
            {
                build.Product = string.Empty;
                build.Width = BuildSettings.DefaultWidth;
                build.Height = BuildSettings.DefaultHeight;
                build.Write(game);
            }
        }
    }

    /// <summary>
    /// The settings with each image named by the path it is at now — found by its identity where it
    /// was moved — and given the identity of the file at its path where it had none.
    /// </summary>
    public PlayerSettings Resolved(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        SettingsImage? Resolve(SettingsImage? image)
        {
            if (image is null)
            {
                return null;
            }

            string path = database.Resolve(image.Guid, image.Path) ?? image.Path;
            return new SettingsImage(path, image.Guid.Known ? image.Guid : database.IdOf(path));
        }

        PlayerSettings resolved = Copy();
        resolved.Icon = Resolve(Icon);
        IconLayers Layered(IconLayers layers) => layers with { Background = Resolve(layers.Background), Foreground = Resolve(layers.Foreground), Monochrome = Resolve(layers.Monochrome) };
        resolved.MacIcon = Layered(MacIcon);
        resolved.AndroidIcon = Layered(AndroidIcon);
        resolved.IOSIcon = Layered(IOSIcon);
        foreach (int size in WindowsIcons.Keys)
        {
            resolved.WindowsIcons[size] = Resolve(WindowsIcons[size])!;
        }

        return resolved;
    }

    /// <summary>A copy, to change without changing this.</summary>
    public PlayerSettings Copy()
    {
        var copy = new PlayerSettings
        {
            Company = Company,
            Product = Product,
            Version = Version,
            Icon = Icon,
            Fullscreen = Fullscreen,
            Width = Width,
            Height = Height,
            Resizable = Resizable,
            Description = Description,
            Copyright = Copyright,
            OverrideWindowsIcons = OverrideWindowsIcons,
            Identifier = Identifier,
            MacBundleIdentifier = MacBundleIdentifier,
            MacIcon = MacIcon,
            AndroidIcon = AndroidIcon,
            AndroidPackage = AndroidPackage,
            AndroidVersionCode = AndroidVersionCode,
            AndroidReleaseKey = AndroidReleaseKey,
            AndroidKeystore = AndroidKeystore,
            AndroidKeyAlias = AndroidKeyAlias,
            AndroidGooglePlayKey = AndroidGooglePlayKey,
            AndroidOrientation = AndroidOrientation,
            AndroidFullscreen = AndroidFullscreen,
            AndroidMsaa = AndroidMsaa,
            AndroidX64 = AndroidX64,
            IOSBundleIdentifier = IOSBundleIdentifier,
            IOSOrientation = IOSOrientation,
            IOSStatusBarHidden = IOSStatusBarHidden,
            IOSTeam = IOSTeam,
            IOSIcon = IOSIcon,
            IOSBuildNumber = IOSBuildNumber,
            IOSApiKey = IOSApiKey,
            IOSApiKeyId = IOSApiKeyId,
            IOSApiIssuer = IOSApiIssuer,
            ThirdPartyNotices = ThirdPartyNotices,
            Optimize = Optimize,
            CultureData = CultureData,
            WebPage = WebPage,
            WebBackground = WebBackground,
            WebAccent = WebAccent,
            WebBadge = WebBadge,
        };

        foreach ((int size, SettingsImage image) in WindowsIcons)
        {
            copy.WindowsIcons[size] = image;
        }

        return copy;
    }

    /// <summary>A platform's icon layers, from its section's <c>icon</c>; none for none, a color that is not <c>#rrggbb</c> as none.</summary>
    private static IconLayers Layers(JsonElement platform)
    {
        if (!platform.TryGetProperty("icon", out JsonElement icon) || icon.ValueKind != JsonValueKind.Object)
        {
            return IconLayers.None;
        }

        string? color = JsonFiles.StringOrNull(icon, "backgroundColor");
        return new IconLayers(
            Image(icon, "background"),
            IconLayers.Parse(color) is null ? null : color!.ToLowerInvariant(),
            Image(icon, "foreground"),
            Image(icon, "monochrome"));
    }

    /// <summary>A platform's icon layers into its section, as <c>icon</c>; nothing where none is set.</summary>
    private static void WriteLayers(Utf8JsonWriter writer, IconLayers layers)
    {
        if (layers.SaysNothing)
        {
            return;
        }

        writer.WriteStartObject("icon");
        if (layers.Background is { } background)
        {
            WriteImage(writer, "background", background);
        }

        if (layers.BackgroundColor is { } color)
        {
            writer.WriteString("backgroundColor", color);
        }

        if (layers.Foreground is { } foreground)
        {
            WriteImage(writer, "foreground", foreground);
        }

        if (layers.Monochrome is { } monochrome)
        {
            WriteImage(writer, "monochrome", monochrome);
        }

        writer.WriteEndObject();
    }


    private static SettingsImage? Image(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) ? Image(value) : null;

    private static SettingsImage? Image(JsonElement value) =>
        value.ValueKind == JsonValueKind.Object && JsonFiles.StringOrNull(value, "path") is { Length: > 0 } path
            ? new SettingsImage(path, AssetGuid.Parse(JsonFiles.StringOrNull(value, "guid")))
            : null;

    private static int Size(JsonElement window, string name, int fallback) =>
        window.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int size) && size > 0 ? size : fallback;

    private static void WriteText(Utf8JsonWriter writer, string name, string value)
    {
        if (value.Length > 0)
        {
            writer.WriteString(name, value);
        }
    }

    private static void WriteImage(Utf8JsonWriter writer, string name, SettingsImage? image)
    {
        if (image is null)
        {
            return;
        }

        writer.WriteStartObject(name);
        writer.WriteString("path", image.Path);
        if (image.Guid.Known)
        {
            writer.WriteString("guid", image.Guid.ToString());
        }

        writer.WriteEndObject();
    }
}
