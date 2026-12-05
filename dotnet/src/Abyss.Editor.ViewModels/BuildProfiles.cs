using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A game's Build Profiles as the editor knows them: one for each platform until the game changes the
/// list, what an id and a name may be, and which profile is picked on this computer.
/// </summary>
/// <remarks>
/// <para>
/// <b>The defaults</b> are a profile for each platform, its id the folder its builds have always gone in
/// (<c>win64</c>, <c>android</c>) and its name the platform's, so a game that never changed them builds
/// as it did and lists what Build Settings always did; they are written to the game only once one
/// changes (<see cref="BuildSettings.Profiles"/>).
/// </para>
/// <para>
/// <b>The profile picked</b> is this computer's, kept in the project's <c>cache</c> folder, which version
/// control leaves out: two people on one game, one building for Android and one for Windows, each keep
/// their own. Where none is kept, or the one kept is gone, it is the first for the platform the editor
/// runs on, else the first.
/// </para>
/// </remarks>
public static class BuildProfiles
{
    /// <summary>The file, in the project's cache folder, that keeps the id of the profile picked on this computer.</summary>
    public const string PickedFile = "build-profile.json";

    /// <summary>
    /// The file, in the project's cache folder, that gives MSBuild the profile picked on this computer: its
    /// symbols, and its name and the packages its builds leave out, for the analyzer that says where code uses
    /// one. The game's project and its packages' import it (<c>dotnet/build/Abyss.Game.targets</c>), so the
    /// editor compiles the game as the profile says and a code editor reads it alike; a build of a profile gives
    /// its own on the command line, its id among them, which turns it off.
    /// </summary>
    public const string DefinesFile = "build-profile.props";

    private const int PickedVersion = 1;

    /// <summary>The profile a game has for <paramref name="platform"/> until it changes the list: <c>win64</c>, called Windows.</summary>
    public static BuildProfile For(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);
        return new BuildProfile(platform.Folder, platform.Name, platform.Name);
    }

    /// <summary>The platforms in the order Build Settings lists them, and Add Profile: the desktops, the web, then the phones.</summary>
    public static IReadOnlyList<GamePlatform> Listed { get; } = [GamePlatform.Windows, GamePlatform.Linux, GamePlatform.Mac, GamePlatform.Web, GamePlatform.Android, GamePlatform.IOS];

    /// <summary>The profiles a game has until it changes the list: one for each platform, in Build Settings' order.</summary>
    public static List<BuildProfile> Defaults() => [.. Listed.Select(For)];

    /// <summary>The game's profiles: those its settings list, or <see cref="Defaults"/> where they list none.</summary>
    public static List<BuildProfile> Of(BuildSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Profiles ?? Defaults();
    }

    /// <summary>The platform a profile builds for; null for one the editor does not know.</summary>
    public static GamePlatform? PlatformOf(BuildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return GamePlatform.Named(profile.Platform);
    }

    /// <summary>
    /// An id no profile of <paramref name="profiles"/> has, from <paramref name="start"/>: itself where it
    /// is free, else with <c>-2</c>, <c>-3</c> after it.
    /// </summary>
    public static string FreeId(IEnumerable<BuildProfile> profiles, string start)
    {
        ArgumentNullException.ThrowIfNull(profiles);

        var taken = profiles.Select(profile => profile.Id).ToHashSet(StringComparer.Ordinal);
        if (!taken.Contains(start))
        {
            return start;
        }

        for (int number = 2; ; number++)
        {
            string suffix = $"-{number}";
            string id = start[..Math.Min(start.Length, BuildProfile.IdLength - suffix.Length)] + suffix;
            if (!taken.Contains(id))
            {
                return id;
            }
        }
    }

    /// <summary>A name no profile of <paramref name="profiles"/> has, from <paramref name="start"/>: itself where it is free, else with 2, 3 after it.</summary>
    public static string FreeName(IEnumerable<BuildProfile> profiles, string start)
    {
        ArgumentNullException.ThrowIfNull(profiles);

        var taken = profiles.Select(profile => profile.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(start))
        {
            return start;
        }

        for (int number = 2; ; number++)
        {
            string name = $"{start} {number}";
            if (!taken.Contains(name))
            {
                return name;
            }
        }
    }

    /// <summary>Why <paramref name="id"/> cannot be <paramref name="profile"/>'s among <paramref name="profiles"/>, as a sentence; null where it can.</summary>
    public static string? WhyNotId(IEnumerable<BuildProfile> profiles, BuildProfile? profile, string id)
    {
        ArgumentNullException.ThrowIfNull(profiles);

        if (!BuildProfile.IsId(id))
        {
            return $"An id is lowercase letters, digits and hyphens, starting with a letter, at most {BuildProfile.IdLength}";
        }

        return profiles.Any(other => other != profile && other.Id == id) ? $"Another profile has the id {id}" : null;
    }

    /// <summary>Why <paramref name="name"/> cannot be <paramref name="profile"/>'s among <paramref name="profiles"/>, as a sentence; null where it can.</summary>
    public static string? WhyNotName(IEnumerable<BuildProfile> profiles, BuildProfile? profile, string name)
    {
        ArgumentNullException.ThrowIfNull(profiles);

        if (string.IsNullOrWhiteSpace(name))
        {
            return "A profile needs a name";
        }

        return profiles.Any(other => other != profile && string.Equals(other.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ? $"Another profile is called {name.Trim()}"
            : null;
    }

    /// <summary>
    /// The profile picked among <paramref name="profiles"/>: the one <paramref name="kept"/> names, else
    /// the first for the platform the editor runs on, else the first; null where there are none.
    /// </summary>
    public static BuildProfile? Picked(IReadOnlyList<BuildProfile> profiles, string? kept)
    {
        ArgumentNullException.ThrowIfNull(profiles);

        return profiles.FirstOrDefault(profile => profile.Id == kept)
            ?? profiles.FirstOrDefault(profile => PlatformOf(profile) == GamePlatform.Host)
            ?? profiles.FirstOrDefault();
    }

    /// <summary>
    /// The profile picked for the game in <paramref name="home"/>, from its settings and what this computer
    /// kept, kept again so the game is compiled with its symbols: what the editor does as it opens a game,
    /// before it compiles it. Null where the game has no profiles.
    /// </summary>
    /// <param name="home">The game's folder.</param>
    public static BuildProfile? KeepPicked(string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);

        BuildSettings settings;
        try
        {
            settings = BuildSettings.Read(home);
        }
        catch (Exception unread) when (unread is FormatException or IOException)
        {
            // Build Settings says why as it opens; until then the game has the profiles of a game that never changed them.
            settings = new BuildSettings();
        }

        BuildProfile? picked = Picked(Of(settings), KeptIn(home));
        if (picked is not null)
        {
            Keep(home, picked);
        }

        return picked;
    }

    /// <summary>The id of the profile picked on this computer for the game in <paramref name="home"/>; null where none is kept, or it cannot be read.</summary>
    /// <param name="home">The game's folder; empty for none.</param>
    public static string? KeptIn(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        string file = Path.Combine(home, TextureCache.FolderName, PickedFile);
        if (home.Length == 0 || !File.Exists(file))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("abyssBuildProfile", out JsonElement version) && version.TryGetInt32(out int number) && number == PickedVersion
                && root.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String
                ? id.GetString()
                : null;
        }
        catch (Exception unread) when (unread is JsonException or IOException or UnauthorizedAccessException)
        {
            // Unread is none kept: the editor picks as it does for a project opened the first time.
            return null;
        }
    }

    /// <summary>
    /// Keeps <paramref name="profile"/> as the one picked on this computer for the game in <paramref name="home"/>:
    /// its id, and its symbols for MSBuild (<see cref="DefinesFile"/>). Kept again whenever they change.
    /// </summary>
    /// <param name="home">The game's folder; empty for none, which keeps nothing.</param>
    /// <param name="profile">The profile picked.</param>
    /// <returns>Why it could not be kept; null where it was.</returns>
    public static string? Keep(string home, BuildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(profile);

        if (TextureCache.MakeFolder(home, out string? problem) is not { } cache)
        {
            return problem;
        }

        try
        {
            using var text = new MemoryStream();
            using (var writer = new Utf8JsonWriter(text, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("abyssBuildProfile", PickedVersion);
                writer.WriteString("id", profile.Id);
                writer.WriteEndObject();
            }

            WriteIfChanged(Path.Combine(cache, PickedFile), System.Text.Encoding.UTF8.GetString(text.ToArray()) + "\n");
            WriteIfChanged(Path.Combine(cache, DefinesFile), PickedProject(profile, LeftOutOf(home, profile)));
            return null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return $"the profile picked could not be kept: {refused.Message}";
        }
    }

    /// <summary>
    /// The MSBuild file that gives a game's project <paramref name="profile"/>, picked, where its build is not of a
    /// profile of its own: its symbols, each one C# takes, so nothing to escape; its name; and the packages it
    /// leaves out, <paramref name="leftOut"/>, each its assembly and its name, for the analyzer
    /// (<c>Abyss.SourceGenerators/LeftOutPackageAnalyzer.cs</c>), which reads them as <c>assembly=name</c> apart by
    /// <c>|</c>.
    /// </summary>
    internal static string PickedProject(BuildProfile profile, IReadOnlyList<(string Assembly, string Name)> leftOut)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(leftOut);

        var text = new System.Text.StringBuilder();
        text.Append("<Project>\n");
        text.Append("  <!-- The Build Profile picked in the editor on this computer, written by the editor: its symbols, its name, and the packages its builds leave out. -->\n");
        text.Append("  <PropertyGroup Condition=\"'$(AbyssBuildProfile)' == ''\">\n");
        if (profile.Defines.Count > 0)
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"    <AbyssDefines Condition=\"'$(AbyssDefines)' == ''\">{string.Join(';', profile.Defines)}</AbyssDefines>\n");
        }

        text.Append(System.Globalization.CultureInfo.InvariantCulture, $"    <AbyssPickedProfile>{PropertyText(profile.Name)}</AbyssPickedProfile>\n");
        if (leftOut.Count > 0)
        {
            string listed = string.Join('|', leftOut.Select(package => $"{PropertyText(package.Assembly)}={PropertyText(package.Name)}"));
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"    <AbyssPickedPackagesLeftOut>{listed}</AbyssPickedPackagesLeftOut>\n");
        }

        text.Append("  </PropertyGroup>\n");
        text.Append("</Project>\n");
        return text.ToString();
    }

    /// <summary>
    /// The packages a build of <paramref name="profile"/> leaves out of the game in <paramref name="home"/>, each its
    /// assembly, the namespace its project is named by, and its name.
    /// </summary>
    internal static IReadOnlyList<(string Assembly, string Name)> LeftOutOf(string home, BuildProfile profile)
    {
        (IReadOnlyList<string> ids, _) = BuildPackages.Of(home, profile);
        if (ids.Count == 0)
        {
            return [];
        }

        return [.. GamePackages.In(home)
            .Where(package => ids.Contains(package.Manifest.Id))
            .Select(package => (package.Manifest.Namespace, package.Manifest.DisplayName))];
    }

    /// <summary>
    /// Text as an MSBuild property holds it in its file and the compiler reads it back: the characters that would
    /// part the analyzer's list, or end its line of the compiler's settings as a comment, made spaces; MSBuild's
    /// own escaped as it escapes them; and XML's.
    /// </summary>
    private static string PropertyText(string text)
    {
        var said = new System.Text.StringBuilder(text.Length);
        foreach (char c in text)
        {
            said.Append(c switch
            {
                '|' or '=' or ';' or '#' or '\n' or '\r' => " ",
                '%' or '$' or '@' or '\'' or '*' or '?' or '(' or ')' => $"%{(int)c:X2}",
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                _ => c.ToString(),
            });
        }

        return said.ToString();
    }

    /// <summary>Writes a file only where it says something else, so MSBuild, which goes by a file's time, compiles nothing again for nothing.</summary>
    private static void WriteIfChanged(string file, string text)
    {
        if (!File.Exists(file) || File.ReadAllText(file) != text)
        {
            File.WriteAllText(file, text);
        }
    }
}
