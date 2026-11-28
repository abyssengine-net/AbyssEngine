using System.Text.RegularExpressions;

namespace Abyss.Editor.ViewModels;

/// <summary>A place in a source file a log line names: the file, the line in it, and how the panel says it.</summary>
/// <param name="Path">The file, in full.</param>
/// <param name="Line">The line, from one.</param>
/// <param name="Shown">How the panel says it: its path under the game's folder, or its name elsewhere, and the line - <c>scripts/Wobble.cs:42</c>.</param>
public sealed record LogLocation(string Path, int Line, string Shown);

/// <summary>
/// The places in source files a log line names: a .NET stack trace's frames (<c>in C:\game\scripts\Wobble.cs:line 42</c>),
/// a compiler's errors (<c>scripts/Wobble.cs(42,9): error CS0103</c>) and Rust's (<c>src/lib.rs:42:9</c>).
/// </summary>
/// <remarks>
/// Only files that are there, the game's own first, each once, in the order the message names them: a
/// trace through the engine names its frames on the machine it was built on, which a game's maker does
/// not have.
/// </remarks>
public static partial class LogLocations
{
    /// <summary>A .NET stack frame's place, which may hold spaces: everything from <c>in </c> to <c>:line</c>.</summary>
    [GeneratedRegex(@"\bin (?<file>(?:[A-Za-z]:)?[^:\r\n]+?\.(?:cs|rs|wesl|wgsl)):line (?<line>\d+)")]
    private static partial Regex Frame();

    /// <summary>A compiler's place: a file, then its line and column in brackets.</summary>
    [GeneratedRegex(@"(?<file>(?:[A-Za-z]:)?[^\s:()""'<>|]+\.(?:cs|rs|wesl|wgsl))\((?<line>\d+)(?:,\d+)?\)")]
    private static partial Regex Compiler();

    /// <summary>Rust's place, and a shader's: a file, its line and maybe its column, after colons.</summary>
    [GeneratedRegex(@"(?<file>(?:[A-Za-z]:)?[^\s:()""'<>|]+\.(?:rs|cs|wesl|wgsl)):(?<line>\d+)(?::\d+)?")]
    private static partial Regex Colons();

    /// <summary>The places <paramref name="message"/> names that are files on this computer, the game's first.</summary>
    /// <param name="message">What a log line says.</param>
    /// <param name="home">The game's folder, which a relative path is under; empty for none.</param>
    public static IReadOnlyList<LogLocation> Of(string message, string home)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(home);

        var found = new List<(LogLocation Location, int At, bool Game)>();
        var seen = new HashSet<(string, int)>();
        foreach (Regex pattern in (Regex[])[Frame(), Compiler(), Colons()])
        {
            foreach (Match match in pattern.Matches(message))
            {
                if (!int.TryParse(match.Groups["line"].ValueSpan, out int line) || line < 1)
                {
                    continue;
                }

                string named = match.Groups["file"].Value.Trim();
                string path = System.IO.Path.IsPathRooted(named) || home.Length == 0 ? named : System.IO.Path.Combine(home, named);
                try
                {
                    path = System.IO.Path.GetFullPath(path);
                }
                catch (Exception refused) when (refused is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    continue;
                }

                if (!File.Exists(path) || !seen.Add((path.ToUpperInvariant(), line)))
                {
                    continue;
                }

                string under = home.Length == 0 ? path : System.IO.Path.GetRelativePath(home, path);
                bool game = home.Length > 0 && !under.StartsWith("..", StringComparison.Ordinal) && !System.IO.Path.IsPathRooted(under);
                string shown = $"{(game ? under.Replace('\\', '/') : System.IO.Path.GetFileName(path))}:{line}";
                found.Add((new LogLocation(path, line, shown), match.Index, game));
            }
        }

        return [.. found.OrderBy(each => each.Game ? 0 : 1).ThenBy(each => each.At).Select(each => each.Location)];
    }
}
