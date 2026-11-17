using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// Where a game downloads its add-ons from: <c>settings/addons.json</c>, which Project Settings'
/// Add-ons page lays out — the content address, and whether the game reads the list there as it
/// starts.
/// </summary>
/// <remarks>
/// <para>
/// <b>The content address is one for every platform</b>, <see cref="PlatformToken"/> in it given way
/// to the name of the folder a build for the platform is made in — <c>win64</c>, <c>macos</c>,
/// <c>linux64</c>, <c>web</c> — so <c>builds/win64-addons</c> is uploaded to
/// <c>https://cdn.example.com/knight/win64/</c> as it is. With none, a game downloads nothing, and
/// attaches only the add-ons on the computer.
/// </para>
/// <para>
/// <b>Checked on start</b>, the game reads its list there in the background as it starts, which lists
/// an add-on made after the game shipped, and a newer build of one.
/// </para>
/// <para>
/// <b>Named with their hash</b> (<see cref="HashedNames"/>), each add-on is hosted as
/// <c>levels_3f9a1c2bd4e5f607.abypack</c>, a name no other build of it has, and each version of the
/// game reads a list of its own, named by Player's Version, <c>catalog_1.23.1.json</c>: so a host's cache
/// never gives an old add-on for a new one, the add-ons are uploaded before the list that names them,
/// every version's lists and add-ons are kept in one place, an add-on two versions share is kept once,
/// and an older list put back names the add-ons it named. Named plainly, each is hosted as
/// <c>levels.abypack</c>, and every version reads <see cref="AddOnList.FileName"/>. On the player's
/// computer an add-on keeps its plain name either way.
/// </para>
/// </remarks>
public sealed class AddOnSettings
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "addons.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/addons.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>What a content address names the platform by: <c>{platform}</c>.</summary>
    public const string PlatformToken = "{platform}";

    /// <summary>What a content address names the game's version by: <c>{version}</c>, Player's Version.</summary>
    public const string VersionToken = "{version}";

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Where the add-ons are, <see cref="PlatformToken"/> in it for the platform's folder: <c>https://cdn.example.com/knight/{platform}/</c>; empty for none.</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>Whether the game reads the list at <see cref="Address"/> as it starts.</summary>
    public bool CheckOnStart { get; set; } = true;

    /// <summary>
    /// Whether each add-on is named on the host with its hash, <c>levels_3f9a1c2bd4e5f607.abypack</c>,
    /// and each version of the game reads a list of its own, <c>catalog_1.23.1.json</c>; else each is named as on
    /// the player's computer, <c>levels.abypack</c>, and every version reads <see cref="AddOnList.FileName"/>.
    /// </summary>
    public bool HashedNames { get; set; } = true;

    /// <summary>
    /// The name of the folder a build for the platform the game runs on is made in, which
    /// <see cref="PlatformToken"/> gives way to: <c>win64</c>, <c>macos</c>, <c>linux64</c> or <c>web</c>.
    /// </summary>
    public static string Platform =>
        Browser.IsHost ? "web"
        : OperatingSystem.IsWindows() ? "win64"
        : OperatingSystem.IsMacOS() ? "macos"
        : "linux64";

    /// <summary>Where a game keeps it: <c>settings/addons.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>
    /// The address as a platform reads it, its tokens given way to the platform's folder and the
    /// game's version, and ending in a slash, so a file's name is put after it; null for no address,
    /// or one that is not a whole http or https address.
    /// </summary>
    /// <param name="platform">The platform's folder: <see cref="Platform"/> for the one the game runs on.</param>
    /// <param name="version">The game's version, as Player says it: <c>1.23.1</c>.</param>
    public Uri? AddressFor(string platform, string version)
    {
        ArgumentException.ThrowIfNullOrEmpty(platform);
        ArgumentNullException.ThrowIfNull(version);

        string text = Address.Trim()
            .Replace(PlatformToken, platform, StringComparison.Ordinal)
            .Replace(VersionToken, Uri.EscapeDataString(version), StringComparison.Ordinal);
        if (text.Length == 0)
        {
            return null;
        }

        if (!text.EndsWith('/'))
        {
            text += "/";
        }

        return Uri.TryCreate(text, UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            ? address
            : null;
    }

    /// <summary>The list a game of <paramref name="version"/> reads at the address, and a build writes beside its add-ons: <see cref="AddOnList.FileName"/>, or the version's own, <c>catalog_1.23.1.json</c>.</summary>
    public string ListFor(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return HashedNames ? AddOnList.FileFor(version) : AddOnList.FileName;
    }

    /// <summary>
    /// What is wrong with the settings for a game of <paramref name="version"/>: an address that is
    /// not a whole http or https address, or a version that is no file's name where a list or the
    /// address is named by it; null for nothing.
    /// </summary>
    public string? WhyNot(string version)
    {
        ArgumentNullException.ThrowIfNull(version);

        bool named = HashedNames || Address.Contains(VersionToken, StringComparison.Ordinal);
        return Address.Trim().Length > 0 && AddressFor("win64", version.Length > 0 ? version : "0") is null
            ? $"its content address, {Address.Trim()}, is not a whole http or https address"
            : named && !IsVersionName(version)
            ? $"Player's Version, {(version.Length > 0 ? version : "none")}, names its list or its address, and is no file's name: letters, digits, dots, dashes, underscores and plus signs"
            : null;
    }

    /// <summary>Whether a version can name a file and a folder of an address alike: letters, digits, dots, dashes, underscores and plus signs, not dots alone.</summary>
    public static bool IsVersionName(string version) =>
        version.Length > 0
        && version.Trim('.').Length > 0
        && version.All(each => char.IsAsciiLetterOrDigit(each) || each is '.' or '-' or '_' or '+');

    /// <summary>A game's settings; the defaults, no address, for one with no <c>addons.json</c>.</summary>
    /// <exception cref="FormatException">The file is not settings this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static AddOnSettings Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new AddOnSettings();
    }

    /// <summary>Settings from their text.</summary>
    /// <exception cref="FormatException">It is not settings this build reads, saying why.</exception>
    public static AddOnSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssAddOns", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of add-on settings it is (\"abyssAddOns\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            var settings = new AddOnSettings();
            if (root.TryGetProperty("address", out JsonElement address) && address.ValueKind == JsonValueKind.String)
            {
                settings.Address = address.GetString()!;
            }

            if (root.TryGetProperty("checkOnStart", out JsonElement check) && check.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                settings.CheckOnStart = check.GetBoolean();
            }

            if (root.TryGetProperty("hashedNames", out JsonElement hashed) && hashed.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                settings.HashedNames = hashed.GetBoolean();
            }


            return settings;
        }
        catch (JsonException refused)
        {
            throw new FormatException($"it is not add-on settings: {refused.Message}", refused);
        }
    }

    /// <summary>The settings as their file holds them.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssAddOns", CurrentVersion);
            writer.WriteString("address", Address);
            writer.WriteBoolean("checkOnStart", CheckOnStart);
            writer.WriteBoolean("hashedNames", HashedNames);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>Writes the settings into a game's folder.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>A copy, to change without changing this.</summary>
    public AddOnSettings Copy() => (AddOnSettings)MemberwiseClone();
}
