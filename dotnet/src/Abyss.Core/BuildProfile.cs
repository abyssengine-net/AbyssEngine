using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// One way a game is built, as Build Settings lists them: a platform, an id its builds' folder and the
/// command line know it by, a name shown, the symbols its C# is compiled with, for Android and iOS
/// what a build makes and the keys it is signed and published with, and where it says them, scenes of
/// its own and the fields of Player its builds make otherwise. In <c>settings/build.json</c>
/// (<see cref="BuildSettings.Profiles"/>).
/// </summary>
/// <remarks>
/// A platform can have several, one for each store a game is sold in, and none: a game built for no
/// store on Linux need not list Linux. The platform is fixed once a profile is made; the id and the
/// name can change.
/// </remarks>
public sealed class BuildProfile
{
    /// <summary>How long an id may be.</summary>
    public const int IdLength = 64;

    private string _id;
    private string _name;

    /// <summary>A profile with nothing of its own: no symbols, and what each platform makes unless told.</summary>
    /// <param name="id">What it is known by, as <see cref="IsId"/> takes: <c>android-play</c>.</param>
    /// <param name="name">What Build Settings and the toolbar call it: <c>Google Play</c>.</param>
    /// <param name="platform">What it builds for, as the editor names the platform: <c>Android</c>.</param>
    /// <exception cref="ArgumentException">The id is not one <see cref="IsId"/> takes, or the name or the platform is empty.</exception>
    public BuildProfile(string id, string name, string platform)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(platform);

        _id = Checked(id);
        _name = Named(name);
        Platform = platform;
    }

    /// <summary>
    /// What it is known by: the folder its builds go in under <c>builds</c>, what <c>--profile</c> names,
    /// and what the game's package choices and cloud builds say. Lowercase letters, digits and hyphens.
    /// </summary>
    /// <exception cref="ArgumentException">Set to one <see cref="IsId"/> does not take.</exception>
    public string Id
    {
        get => _id;
        set => _id = Checked(value);
    }

    /// <summary>What Build Settings and the toolbar call it, any text: <c>Windows</c>, <c>Steam</c>.</summary>
    /// <exception cref="ArgumentException">Set to nothing.</exception>
    public string Name
    {
        get => _name;
        set => _name = Named(value);
    }

    /// <summary>The platform it builds for, as the editor names it: <c>Windows</c>, <c>Android</c>, <c>iOS</c>.</summary>
    public string Platform { get; }

    /// <summary>
    /// The symbols the game's C# and its packages' are compiled with in a build of it, and in the editor
    /// while it is the one picked, each as <see cref="IsDefine"/> takes: <c>STEAM</c>.
    /// </summary>
    public List<string> Defines { get; } = [];

    /// <summary>
    /// Whether its builds carry the Profiler, which the editor's Profiler connects to as Build And Run
    /// starts the game; without it, nothing of the Profiler is in the build.
    /// </summary>
    public bool Profiler { get; set; }

    /// <summary>
    /// Whether a build for Android makes an App Bundle, <c>.aab</c>, the file Google Play takes and
    /// makes each phone's app from, rather than an APK a phone installs. Build And Run always makes an
    /// APK, to install.
    /// </summary>
    public bool AndroidAppBundle { get; set; }

    /// <summary>
    /// Whether an App Bundle is uploaded to Google Play once it is made, to <see cref="AndroidTrack"/>, with
    /// <see cref="AndroidGooglePlayKey"/>; only with <see cref="AndroidAppBundle"/>.
    /// </summary>
    public bool AndroidUpload { get; set; }

    /// <summary>The Google Play track an upload goes to, one of <see cref="BuildSettings.AndroidTracks"/>.</summary>
    public string AndroidTrack { get; set; } = BuildSettings.DefaultAndroidTrack;

    /// <summary>
    /// Whether a build for Android is signed with the game's own release key, which Google Play takes,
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

    /// <summary>
    /// Whether a build for iOS is for an iPhone or an iPad, signed for <see cref="IOSTeam"/>, rather
    /// than for the Simulator on this Mac, which needs no team; the Simulator unless a game says.
    /// </summary>
    public bool IOSDevice { get; set; }

    /// <summary>
    /// The Apple Developer team an iOS app for an iPhone or an iPad is signed for: its Team ID, ten
    /// letters and digits, as the developer's account's Membership details show it. Null until typed;
    /// a build for the Simulator needs none.
    /// </summary>
    public string? IOSTeam { get; set; }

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

    /// <summary>
    /// The Apple Developer team a macOS app is signed for: its Team ID, ten letters and digits. Signed
    /// with the team's Developer ID Application certificate on the Mac, else its Apple Development
    /// one, the app keeps its protected preferences' key in the Keychain from one version to the
    /// next; null, or with no certificate of the team, it is signed ad hoc and keeps it in the
    /// player's folder.
    /// </summary>
    public string? MacTeam { get; set; }

    /// <summary>
    /// Whether a build for macOS is notarized: signed with the team's Developer ID Application certificate under the
    /// hardened runtime, sent to Apple's notary service with <see cref="MacApiKey"/>, and its ticket stapled to it, so
    /// macOS opens a copy downloaded on another Mac, asking only whether to as for anything downloaded, rather than
    /// refusing it. Build And Run never notarizes.
    /// </summary>
    public bool MacNotarize { get; set; }

    /// <summary>
    /// The App Store Connect API key a macOS app is notarized with: its private key's <c>.p8</c> file, a path of the
    /// game's folder or a whole one; null for none.
    /// </summary>
    public string? MacApiKey { get; set; }

    /// <summary>The notarizing API key's Key ID, ten letters and digits, as App Store Connect shows it beside the key; null for none.</summary>
    public string? MacApiKeyId { get; set; }

    /// <summary>The notarizing API key's Issuer ID, a UUID, as App Store Connect shows it over its keys; null for none.</summary>
    public string? MacApiIssuer { get; set; }

    /// <summary>
    /// Whether a build for iOS makes an <c>.ipa</c> for App Store Connect, signed for the App Store
    /// with the team's Apple Distribution certificate, rather than an app to install. Build And Run
    /// always makes an app, for the Simulator or the device as <see cref="IOSDevice"/> says.
    /// </summary>
    public bool IOSAppStore { get; set; }

    /// <summary>
    /// Whether a build for App Store Connect is sent there once it is made, with the Apple Account
    /// signed in to Xcode, rather than left as an <c>.ipa</c> to send; only with <see cref="IOSAppStore"/>.
    /// </summary>
    public bool IOSUpload { get; set; }

    /// <summary>
    /// Its own scenes, in their order, the first ticked the one its game opens, in place of the game's
    /// (<see cref="BuildSettings.Scenes"/>); null for the game's. A list of its own is whole: nothing of the game's is
    /// laid under it.
    /// </summary>
    public List<BuildScene>? Scenes { get; set; }

    /// <summary>What its builds make of Player otherwise: only the fields it sets, the rest Player's (<see cref="PlayerSettings.For"/>).</summary>
    public PlayerOverrides Player { get; private set; } = new();

    /// <summary>
    /// Whether <paramref name="id"/> can be a profile's: a lowercase letter, then lowercase letters,
    /// digits and hyphens, at most <see cref="IdLength"/> of them - <c>win64</c>, <c>android-play</c> -
    /// as a folder's name and a command line take it on every system.
    /// </summary>
    public static bool IsId(string? id) =>
        id is { Length: > 0 and <= IdLength } && id[0] is >= 'a' and <= 'z' && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    /// <summary>
    /// Whether <paramref name="symbol"/> can be a symbol C# is compiled with: a letter or an underscore,
    /// then letters, digits and underscores - <c>STEAM</c>, <c>DEMO_BUILD</c>.
    /// </summary>
    public static bool IsDefine(string? symbol) =>
        symbol is { Length: > 0 } && (char.IsAsciiLetter(symbol[0]) || symbol[0] == '_') && symbol.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>Whether <paramref name="team"/> is a Team ID Apple gives: ten capital letters and digits.</summary>
    public static bool IsAppleTeam(string? team) =>
        team is { Length: 10 } && team.All(letter => char.IsAsciiDigit(letter) || char.IsAsciiLetterUpper(letter));

    /// <summary>A copy of it under another id and name, for the same platform, with everything else it says.</summary>
    /// <param name="id">The copy's id.</param>
    /// <param name="name">The copy's name.</param>
    public BuildProfile Copy(string id, string name)
    {
        var copy = new BuildProfile(id, name, Platform)
        {
            Profiler = Profiler,
            AndroidAppBundle = AndroidAppBundle,
            AndroidUpload = AndroidUpload,
            AndroidTrack = AndroidTrack,
            AndroidReleaseKey = AndroidReleaseKey,
            AndroidKeystore = AndroidKeystore,
            AndroidKeyAlias = AndroidKeyAlias,
            AndroidGooglePlayKey = AndroidGooglePlayKey,
            IOSDevice = IOSDevice,
            IOSAppStore = IOSAppStore,
            IOSUpload = IOSUpload,
            IOSTeam = IOSTeam,
            IOSApiKey = IOSApiKey,
            IOSApiKeyId = IOSApiKeyId,
            IOSApiIssuer = IOSApiIssuer,
            MacTeam = MacTeam,
            MacNotarize = MacNotarize,
            MacApiKey = MacApiKey,
            MacApiKeyId = MacApiKeyId,
            MacApiIssuer = MacApiIssuer,
            Scenes = Scenes is null ? null : [.. Scenes],
            Player = Player.Copy(),
        };
        copy.Defines.AddRange(Defines);
        return copy;
    }

    /// <inheritdoc/>
    public override string ToString() => $"{Name} ({Id})";

    /// <summary>A profile from its entry in <c>settings/build.json</c>.</summary>
    /// <exception cref="FormatException">The entry is not a profile, saying why.</exception>
    internal static BuildProfile Parse(JsonElement entry)
    {
        string id = JsonFiles.StringOrNull(entry, "id") ?? string.Empty;
        if (!IsId(id))
        {
            throw new FormatException(id.Length == 0
                ? "a profile in it has no id"
                : $"a profile's id '{id}' is not lowercase letters, digits and hyphens, starting with a letter");
        }

        string name = JsonFiles.StringOrNull(entry, "name") is { Length: > 0 } named && !string.IsNullOrWhiteSpace(named) ? named : id;
        string platform = JsonFiles.StringOrNull(entry, "platform") is { Length: > 0 } built
            ? built
            : throw new FormatException($"the profile '{id}' names no platform");

        var profile = new BuildProfile(id, name, platform);
        if (entry.TryGetProperty("defines", out JsonElement defines))
        {
            foreach (JsonElement define in defines.EnumerateArray())
            {
                string symbol = define.GetString() ?? string.Empty;
                if (!IsDefine(symbol))
                {
                    throw new FormatException($"the profile '{id}' has a symbol '{symbol}' C# cannot be compiled with");
                }

                if (!profile.Defines.Contains(symbol))
                {
                    profile.Defines.Add(symbol);
                }
            }
        }

        profile.Profiler = entry.TryGetProperty("profiler", out JsonElement profiler) && profiler.ValueKind == JsonValueKind.True;

        if (entry.TryGetProperty("android", out JsonElement android))
        {
            profile.AndroidAppBundle = android.TryGetProperty("appBundle", out JsonElement bundle) && bundle.ValueKind == JsonValueKind.True;
            profile.AndroidUpload = android.TryGetProperty("upload", out JsonElement upload) && upload.ValueKind == JsonValueKind.True;

            // A track Google Play does not name is internal testing, the one no player sees.
            string? track = JsonFiles.StringOrNull(android, "track");
            profile.AndroidTrack = track is not null && BuildSettings.AndroidTracks.Contains(track) ? track : BuildSettings.DefaultAndroidTrack;
            profile.AndroidReleaseKey = android.TryGetProperty("releaseKey", out JsonElement release) && release.ValueKind == JsonValueKind.True;
            profile.AndroidKeystore = JsonFiles.StringOrNull(android, "keystore");
            profile.AndroidKeyAlias = JsonFiles.StringOrNull(android, "keyAlias");
            profile.AndroidGooglePlayKey = JsonFiles.StringOrNull(android, "googlePlayKey");
        }

        if (entry.TryGetProperty("ios", out JsonElement ios))
        {
            profile.IOSDevice = ios.TryGetProperty("device", out JsonElement device) && device.ValueKind == JsonValueKind.True;
            profile.IOSAppStore = ios.TryGetProperty("appStore", out JsonElement store) && store.ValueKind == JsonValueKind.True;
            profile.IOSUpload = ios.TryGetProperty("upload", out JsonElement upload) && upload.ValueKind == JsonValueKind.True;
            profile.IOSTeam = JsonFiles.StringOrNull(ios, "team");
            profile.IOSApiKey = JsonFiles.StringOrNull(ios, "apiKey");
            profile.IOSApiKeyId = JsonFiles.StringOrNull(ios, "apiKeyId");
            profile.IOSApiIssuer = JsonFiles.StringOrNull(ios, "apiIssuer");
        }

        if (entry.TryGetProperty("mac", out JsonElement mac))
        {
            profile.MacTeam = JsonFiles.StringOrNull(mac, "team");
            profile.MacNotarize = mac.TryGetProperty("notarize", out JsonElement notarize) && notarize.ValueKind == JsonValueKind.True;
            profile.MacApiKey = JsonFiles.StringOrNull(mac, "apiKey");
            profile.MacApiKeyId = JsonFiles.StringOrNull(mac, "apiKeyId");
            profile.MacApiIssuer = JsonFiles.StringOrNull(mac, "apiIssuer");
        }

        if (entry.TryGetProperty("scenes", out JsonElement scenes))
        {
            profile.Scenes = BuildSettings.ScenesFrom(scenes);
        }

        if (entry.TryGetProperty("player", out JsonElement player))
        {
            if (player.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"the profile '{id}' has a player that is not an object of Player's fields");
            }

            profile.Player = PlayerOverrides.Parse(player);
            if (PlayerProblem(profile.Player) is { } problem)
            {
                throw new FormatException($"the profile '{id}' {problem}");
            }
        }

        return profile;
    }

    /// <summary>What in <paramref name="overrides"/> Player does not read: a field it has not, or a value it cannot take there; null for nothing.</summary>
    private static string? PlayerProblem(PlayerOverrides overrides)
    {
        var player = new PlayerSettings();
        IReadOnlyDictionary<string, System.Text.Json.Nodes.JsonNode?> fields = player.Fields();
        if (overrides.Fields.FirstOrDefault(field => !fields.ContainsKey(field)) is { } unknown)
        {
            return $"overrides '{unknown}', which is no field of Player's";
        }

        try
        {
            player.With(overrides);
            return null;
        }
        catch (FormatException refused)
        {
            return $"gives Player's fields what Player does not read there: {refused.Message}";
        }
    }

    /// <summary>Writes it as its entry in <c>settings/build.json</c>: only what differs from what a build assumes.</summary>
    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("id", Id);
        writer.WriteString("name", Name);
        writer.WriteString("platform", Platform);
        if (Defines.Count > 0)
        {
            writer.WriteStartArray("defines");
            foreach (string symbol in Defines)
            {
                writer.WriteStringValue(symbol);
            }

            writer.WriteEndArray();
        }

        if (Profiler)
        {
            writer.WriteBoolean("profiler", true);
        }

        if (AndroidAppBundle || AndroidUpload || AndroidTrack != BuildSettings.DefaultAndroidTrack
            || AndroidReleaseKey || AndroidKeystore is not null || AndroidKeyAlias is not null || AndroidGooglePlayKey is not null)
        {
            writer.WriteStartObject("android");
            if (AndroidAppBundle)
            {
                writer.WriteBoolean("appBundle", true);
            }

            if (AndroidUpload)
            {
                writer.WriteBoolean("upload", true);
            }

            if (AndroidTrack != BuildSettings.DefaultAndroidTrack)
            {
                writer.WriteString("track", AndroidTrack);
            }

            if (AndroidReleaseKey)
            {
                writer.WriteBoolean("releaseKey", true);
            }

            WriteNamed(writer, "keystore", AndroidKeystore);
            WriteNamed(writer, "keyAlias", AndroidKeyAlias);
            WriteNamed(writer, "googlePlayKey", AndroidGooglePlayKey);
            writer.WriteEndObject();
        }

        if (IOSDevice || IOSAppStore || IOSUpload || IOSTeam is not null || IOSApiKey is not null || IOSApiKeyId is not null || IOSApiIssuer is not null)
        {
            writer.WriteStartObject("ios");
            if (IOSDevice)
            {
                writer.WriteBoolean("device", true);
            }

            if (IOSAppStore)
            {
                writer.WriteBoolean("appStore", true);
            }

            if (IOSUpload)
            {
                writer.WriteBoolean("upload", true);
            }

            WriteNamed(writer, "team", IOSTeam);
            WriteNamed(writer, "apiKey", IOSApiKey);
            WriteNamed(writer, "apiKeyId", IOSApiKeyId);
            WriteNamed(writer, "apiIssuer", IOSApiIssuer);
            writer.WriteEndObject();
        }

        if (MacTeam is not null || MacNotarize || MacApiKey is not null || MacApiKeyId is not null || MacApiIssuer is not null)
        {
            writer.WriteStartObject("mac");
            WriteNamed(writer, "team", MacTeam);
            if (MacNotarize)
            {
                writer.WriteBoolean("notarize", true);
            }

            WriteNamed(writer, "apiKey", MacApiKey);
            WriteNamed(writer, "apiKeyId", MacApiKeyId);
            WriteNamed(writer, "apiIssuer", MacApiIssuer);
            writer.WriteEndObject();
        }

        if (Scenes is not null)
        {
            BuildSettings.WriteScenes(writer, Scenes);
        }

        if (Player.Count > 0)
        {
            Player.Write(writer, "player");
        }

        writer.WriteEndObject();
    }

    private static void WriteNamed(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }

    private static string Checked(string id) => IsId(id)
        ? id
        : throw new ArgumentException($"'{id}' is not a profile's id: lowercase letters, digits and hyphens, starting with a letter, at most {IdLength}", nameof(id));

    private static string Named(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return name;
    }
}
