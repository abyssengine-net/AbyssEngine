using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// One way a game is built, as Build Settings lists them: a platform, an id its builds' folder and the
/// command line know it by, a name shown, the symbols its C# is compiled with, and, for Android and iOS,
/// what a build makes. In <c>settings/build.json</c> (<see cref="BuildSettings.Profiles"/>).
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
    /// Whether a build for Android makes an App Bundle, <c>.aab</c>, the file Google Play takes and
    /// makes each phone's app from, rather than an APK a phone installs. Build And Run always makes an
    /// APK, to install.
    /// </summary>
    public bool AndroidAppBundle { get; set; }

    /// <summary>
    /// Whether an App Bundle is uploaded to Google Play once it is made, to <see cref="AndroidTrack"/>, with Player's
    /// Google Play key; only with <see cref="AndroidAppBundle"/>.
    /// </summary>
    public bool AndroidUpload { get; set; }

    /// <summary>The Google Play track an upload goes to, one of <see cref="BuildSettings.AndroidTracks"/>.</summary>
    public string AndroidTrack { get; set; } = BuildSettings.DefaultAndroidTrack;

    /// <summary>
    /// Whether a build for iOS is for an iPhone or an iPad, signed for the developer's team, rather
    /// than for the Simulator on this Mac, which needs no team; the Simulator unless a game says.
    /// </summary>
    public bool IOSDevice { get; set; }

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

    /// <summary>A copy of it under another id and name, for the same platform, with everything else it says.</summary>
    /// <param name="id">The copy's id.</param>
    /// <param name="name">The copy's name.</param>
    public BuildProfile Copy(string id, string name)
    {
        var copy = new BuildProfile(id, name, Platform)
        {
            AndroidAppBundle = AndroidAppBundle,
            AndroidUpload = AndroidUpload,
            AndroidTrack = AndroidTrack,
            IOSDevice = IOSDevice,
            IOSAppStore = IOSAppStore,
            IOSUpload = IOSUpload,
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

        if (entry.TryGetProperty("android", out JsonElement android))
        {
            profile.AndroidAppBundle = android.TryGetProperty("appBundle", out JsonElement bundle) && bundle.ValueKind == JsonValueKind.True;
            profile.AndroidUpload = android.TryGetProperty("upload", out JsonElement upload) && upload.ValueKind == JsonValueKind.True;

            // A track Google Play does not name is internal testing, the one no player sees.
            string? track = JsonFiles.StringOrNull(android, "track");
            profile.AndroidTrack = track is not null && BuildSettings.AndroidTracks.Contains(track) ? track : BuildSettings.DefaultAndroidTrack;
        }

        if (entry.TryGetProperty("ios", out JsonElement ios))
        {
            profile.IOSDevice = ios.TryGetProperty("device", out JsonElement device) && device.ValueKind == JsonValueKind.True;
            profile.IOSAppStore = ios.TryGetProperty("appStore", out JsonElement store) && store.ValueKind == JsonValueKind.True;
            profile.IOSUpload = ios.TryGetProperty("upload", out JsonElement upload) && upload.ValueKind == JsonValueKind.True;
        }

        return profile;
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

        if (AndroidAppBundle || AndroidUpload || AndroidTrack != BuildSettings.DefaultAndroidTrack)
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

            writer.WriteEndObject();
        }

        if (IOSDevice || IOSAppStore || IOSUpload)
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

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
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
