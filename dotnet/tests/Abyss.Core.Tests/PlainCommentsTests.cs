using System.Text.RegularExpressions;

namespace Abyss.Core.Tests;

/// <summary>
/// The engine's comments, C# and Rust, use ASCII symbols alone, as AGENTS.md says: <c>-</c>, <c>&gt;</c>,
/// <c>-&gt;</c>, <c>...</c> and words, never the typographic ones; strings, and the editor's own text a
/// <c>&lt;c&gt;</c> quotes exactly, keep what they hold.
/// </summary>
public sealed partial class PlainCommentsTests
{
    /// <summary>A symbol no comment uses, anywhere in it.</summary>
    [GeneratedRegex("[—–−‑▸…‘’“”±°√π§⁰¹²³⁴-⁹⁻ⁿ₀-₉⋯⋮▾ ]")]
    private static partial Regex Typographic();

    /// <summary>A symbol a comment uses only where a <c>&lt;c&gt;</c> quotes the editor's own text with it.</summary>
    [GeneratedRegex("[·×→›≈]")]
    private static partial Regex Quoted();

    /// <summary>What a C# comment quotes exactly: a <c>&lt;c&gt;</c> span.</summary>
    [GeneratedRegex("<c>.*?</c>")]
    private static partial Regex CodeSpan();

    /// <summary>Every comment of the engine's own C# and Rust uses plain ASCII symbols; each found says where.</summary>
    [Fact]
    public void EveryCommentUsesPlainSymbols()
    {
        string root = Root();
        var found = new List<string>();
        foreach (string file in Sources(root))
        {
            string text = File.ReadAllText(file);
            bool csharp = file.EndsWith(".cs", StringComparison.Ordinal);
            foreach ((int start, int end) in Comments(text, csharp))
            {
                string comment = text[start..end];
                Match match = Typographic().Match(comment);
                if (!match.Success)
                {
                    match = Quoted().Match(csharp ? CodeSpan().Replace(comment, string.Empty) : comment);
                }

                if (match.Success)
                {
                    int line = text.AsSpan(0, start).Count('\n') + comment.AsSpan(0, Math.Max(0, comment.IndexOf(match.Value, StringComparison.Ordinal))).Count('\n') + 1;
                    found.Add($"{Path.GetRelativePath(root, file)}:{line}: '{match.Value}' (U+{(int)match.Value[0]:X4}) in a comment; write it in ASCII");
                }
            }
        }

        Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
    }

    /// <summary>
    /// Where each comment of C# or Rust source is, as start and end: past its strings, raw, verbatim and
    /// interpolated, its characters and Rust's lifetimes, so what a string holds is never taken for one.
    /// </summary>
    private static IEnumerable<(int Start, int End)> Comments(string text, bool csharp)
    {
        int at = 0;
        while (at < text.Length)
        {
            char c = text[at];
            char next = at + 1 < text.Length ? text[at + 1] : '\0';
            if (c == '/' && next == '/')
            {
                int end = text.IndexOf('\n', at);
                end = end < 0 ? text.Length : end;
                yield return (at, end);
                at = end;
            }
            else if (c == '/' && next == '*')
            {
                int end = text.IndexOf("*/", at + 2, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 2;
                yield return (at, end);
                at = end;
            }
            else
            {
                at = csharp ? PastCSharp(text, at) : PastRust(text, at);
            }
        }
    }

    /// <summary>Where C# code at <paramref name="at"/> goes on: past a string or a character starting there, or one further.</summary>
    private static int PastCSharp(string text, int at)
    {
        int quotes = at;
        while (quotes < text.Length && text[quotes] == '$')
        {
            quotes++;
        }

        int count = 0;
        while (quotes + count < text.Length && text[quotes + count] == '"')
        {
            count++;
        }

        if (count >= 3)
        {
            int end = text.IndexOf(new string('"', count), quotes + count, StringComparison.Ordinal);
            return end < 0 ? text.Length : end + count;
        }

        bool verbatim = text[at] == '@' || (text[at] == '$' && at + 1 < text.Length && text[at + 1] == '@');
        int open = text.IndexOf('"', at, Math.Min(3, text.Length - at)) is int quote and >= 0 && (verbatim || quote == quotes) ? quote : -1;
        if (open >= 0 && (text[at] is '"' or '$' or '@'))
        {
            for (int inside = open + 1; inside < text.Length; inside++)
            {
                if (!verbatim && text[inside] == '\\')
                {
                    inside++;
                }
                else if (text[inside] == '"')
                {
                    if (verbatim && inside + 1 < text.Length && text[inside + 1] == '"')
                    {
                        inside++;
                        continue;
                    }

                    return inside + 1;
                }
                else if (!verbatim && text[inside] == '\n')
                {
                    return inside;
                }
            }

            return text.Length;
        }

        if (text[at] == '\'')
        {
            for (int inside = at + 1; inside < text.Length && text[inside] != '\n'; inside++)
            {
                if (text[inside] == '\\')
                {
                    inside++;
                }
                else if (text[inside] == '\'')
                {
                    return inside + 1;
                }
            }
        }

        return at + 1;
    }

    /// <summary>Where Rust code at <paramref name="at"/> goes on: past a string, a raw one, or a character starting there, or one further.</summary>
    private static int PastRust(string text, int at)
    {
        bool word = at > 0 && (char.IsLetterOrDigit(text[at - 1]) || text[at - 1] == '_');
        int raw = at;
        if (!word && raw < text.Length && text[raw] is 'b' or 'c' && raw + 1 < text.Length && text[raw + 1] == 'r')
        {
            raw++;
        }

        if (!word && raw + 1 < text.Length && text[raw] == 'r' && text[raw + 1] is '"' or '#')
        {
            int hashes = 0;
            while (raw + 1 + hashes < text.Length && text[raw + 1 + hashes] == '#')
            {
                hashes++;
            }

            if (raw + 1 + hashes < text.Length && text[raw + 1 + hashes] == '"')
            {
                string close = "\"" + new string('#', hashes);
                int end = text.IndexOf(close, raw + 2 + hashes, StringComparison.Ordinal);
                return end < 0 ? text.Length : end + close.Length;
            }
        }

        int open = text[at] == '"' ? at : !word && text[at] is 'b' or 'c' && at + 1 < text.Length && text[at + 1] == '"' ? at + 1 : -1;
        if (open >= 0)
        {
            for (int inside = open + 1; inside < text.Length; inside++)
            {
                if (text[inside] == '\\')
                {
                    inside++;
                }
                else if (text[inside] == '"')
                {
                    return inside + 1;
                }
            }

            return text.Length;
        }

        if (text[at] == '\'' && at + 2 < text.Length)
        {
            // A character, escaped or one code point, or else a lifetime.
            if (text[at + 1] == '\\')
            {
                int end = text.IndexOf('\'', at + 2);
                return end < 0 ? text.Length : end + 1;
            }

            int width = char.IsHighSurrogate(text[at + 1]) ? 2 : 1;
            if (at + 1 + width < text.Length && text[at + 1 + width] == '\'')
            {
                return at + 2 + width;
            }
        }

        return at + 1;
    }

    /// <summary>The engine's own C# and Rust: not what a build leaves, nor the libraries it carries as they come.</summary>
    private static IEnumerable<string> Sources(string root)
    {
        string[] skipped = ["bin", "obj", "target", "node_modules", ".git", "state", "cache", "builds", "patches", "jolt", "box2d", "recast", "astcenc"];
        foreach (string top in (string[])["dotnet", "rust", "packages", "templates", "tools"])
        {
            var folders = new Stack<string>([Path.Combine(root, top)]);
            while (folders.Count > 0)
            {
                string folder = folders.Pop();
                foreach (string inner in Directory.EnumerateDirectories(folder))
                {
                    string name = Path.GetFileName(inner);

                    // A game's packages folder, a sample's or a template's, holds copies of the engine's its build restored.
                    bool restored = name == "packages" && top is "dotnet" or "templates";
                    if (!skipped.Contains(name) && !restored)
                    {
                        folders.Push(inner);
                    }
                }

                foreach (string file in Directory.EnumerateFiles(folder))
                {
                    if (file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".rs", StringComparison.Ordinal))
                    {
                        yield return file;
                    }
                }
            }
        }
    }

    /// <summary>The repository, found upward from the tests' folder by its AGENTS.md.</summary>
    private static string Root()
    {
        string? at = AppContext.BaseDirectory;
        while (at is not null && !File.Exists(Path.Combine(at, "AGENTS.md")))
        {
            at = Path.GetDirectoryName(at);
        }

        return at ?? throw new DirectoryNotFoundException("The repository's AGENTS.md is above none of the tests' folders.");
    }
}
