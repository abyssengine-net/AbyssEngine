using System.Text;
using System.Text.RegularExpressions;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The version of the engine's SDK a game names,
/// <c>&lt;Project Sdk="AbyssEngine.Sdk/0.1.0"&gt;</c>, and moving it to another: what opening a
/// game made with another engine does, as it is stamped.
/// </summary>
/// <remarks>
/// Read where MSBuild reads it: each project file in the game's folder — its <c>Sdk</c>
/// attribute, an <c>&lt;Sdk&gt;</c> element or an <c>&lt;Import&gt;</c> naming it — and the game's
/// <c>global.json</c>, whose <c>msbuild-sdks</c> can give the version instead. A game built from
/// the engine's repository names .NET's own SDK and the engine's projects, and has none to move.
/// </remarks>
public static partial class GameSdk
{
    /// <summary>The engine's SDK's package.</summary>
    public const string Name = "AbyssEngine.Sdk";

    /// <summary>The version of the engine's SDK the game in <paramref name="home"/> names first; null where it names none.</summary>
    public static string? VersionIn(string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);

        foreach (string file in Files(home))
        {
            string text = File.ReadAllText(file);
            foreach (Regex named in Named(file))
            {
                if (named.Match(text) is { Success: true } found)
                {
                    return found.Groups["version"].Value;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Names <paramref name="version"/> wherever the game in <paramref name="home"/> names the
    /// engine's SDK, each file written in the encoding it was read in and nothing else of it changed.
    /// </summary>
    /// <returns>Each file changed, whole; none where the game names the SDK at that version already, or not at all.</returns>
    /// <exception cref="IOException">A file could not be written.</exception>
    public static IReadOnlyList<string> Move(string home, string version)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);
        ArgumentException.ThrowIfNullOrEmpty(version);

        List<string> moved = [];
        foreach (string file in Files(home))
        {
            Encoding encoding;
            string text;
            using (var reader = new StreamReader(file, detectEncodingFromByteOrderMarks: true))
            {
                text = reader.ReadToEnd();
                encoding = reader.CurrentEncoding;
            }

            string written = text;
            foreach (Regex named in Named(file))
            {
                written = named.Replace(written, found => found.Value[..(found.Groups["version"].Index - found.Index)] + version + found.Value[(found.Groups["version"].Index + found.Groups["version"].Length - found.Index)..]);
            }

            if (written != text)
            {
                File.WriteAllText(file, written, encoding);
                moved.Add(file);
            }
        }

        return moved;
    }

    /// <summary>The files a game's SDK is named in: its project files, and its <c>global.json</c>.</summary>
    private static IEnumerable<string> Files(string home) =>
        Directory.Exists(home)
            ? [.. Directory.GetFiles(home, "*.csproj").Order(StringComparer.Ordinal), .. File.Exists(Path.Combine(home, "global.json")) ? [Path.Combine(home, "global.json")] : Array.Empty<string>()]
            : [];

    /// <summary>How a file names the SDK's version.</summary>
    private static Regex[] Named(string file) =>
        Path.GetFileName(file).Equals("global.json", StringComparison.OrdinalIgnoreCase)
            ? [Json()]
            : [Attribute(), Element(), Import()];

    /// <summary><c>Sdk="AbyssEngine.Sdk/0.1.0"</c>, alone or among others.</summary>
    [GeneratedRegex("""\bSdk\s*=\s*"[^"]*?\bAbyssEngine\.Sdk/(?<version>[^";]+)""")]
    private static partial Regex Attribute();

    /// <summary><c>&lt;Sdk Name="AbyssEngine.Sdk" Version="0.1.0" /&gt;</c>.</summary>
    [GeneratedRegex("""<Sdk\s+Name\s*=\s*"AbyssEngine\.Sdk"\s+Version\s*=\s*"(?<version>[^"]+)""")]
    private static partial Regex Element();

    /// <summary>
    /// <c>&lt;Import Project="Sdk.props" Sdk="AbyssEngine.Sdk" Version="0.1.0" /&gt;</c>.
    /// </summary>
    [GeneratedRegex("""\bSdk\s*=\s*"AbyssEngine\.Sdk"\s+Version\s*=\s*"(?<version>[^"]+)""")]
    private static partial Regex Import();

    /// <summary><c>"AbyssEngine.Sdk": "0.1.0"</c>, as <c>global.json</c>'s <c>msbuild-sdks</c> has it.</summary>
    [GeneratedRegex("""
        "AbyssEngine\.Sdk"\s*:\s*"(?<version>[^"]+)"
        """)]
    private static partial Regex Json();
}
