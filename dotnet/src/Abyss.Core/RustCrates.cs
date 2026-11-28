using System.Text.RegularExpressions;

namespace Abyss.Core;

/// <summary>
/// What the engine reads of a crate's manifest, the <c>Cargo.toml</c> in a game's or a package's
/// <c>rust</c> folder: its package's name, and whether it names another crate as one it needs.
/// </summary>
/// <remarks>
/// Read as lines, a table's name in brackets and a key before an <c>=</c>, which is all a manifest
/// names a crate by; nothing of TOML's past that, as nothing else is asked of one.
/// </remarks>
public static partial class RustCrates
{
    /// <summary>What a crate's manifest is called, in its folder.</summary>
    public const string Manifest = "Cargo.toml";

    /// <summary>The name a crate's manifest gives its package, from its <c>[package]</c> table; null where it gives none or cannot be read.</summary>
    public static string? NameOf(string manifest)
    {
        ArgumentException.ThrowIfNullOrEmpty(manifest);

        string? table = null;
        foreach (string line in Lines(manifest))
        {
            if (Table().Match(line) is { Success: true } header)
            {
                table = header.Groups[1].Value;
            }
            else if (table == "package" && Key().Match(line) is { Success: true } key && key.Groups[1].Value == "name" && Text().Match(line[key.Length..]) is { Success: true } name)
            {
                return name.Groups[1].Value;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a crate's manifest names <paramref name="crate"/> as one it needs: by its name as a
    /// key of a table of dependencies - its own, a build's, its tests', a platform's - or as the
    /// table of it, or as the <c>package</c> a key of another name stands for.
    /// </summary>
    public static bool Needs(string manifest, string crate)
    {
        ArgumentException.ThrowIfNullOrEmpty(manifest);
        ArgumentException.ThrowIfNullOrEmpty(crate);

        bool inDependencies = false;
        foreach (string line in Lines(manifest))
        {
            if (Table().Match(line) is { Success: true } header)
            {
                // [dependencies], [target.'cfg(windows)'.dev-dependencies]; or the table of one
                // dependency, [dependencies.acme-physics].
                string[] names = header.Groups[1].Value.Split('.');
                int at = Array.FindLastIndex(names, name => name is "dependencies" or "dev-dependencies" or "build-dependencies");
                if (at >= 0 && at == names.Length - 2 && names[^1] == crate)
                {
                    return true;
                }

                inDependencies = at >= 0 && at == names.Length - 1;
                continue;
            }

            if (inDependencies
                && Key().Match(line) is { Success: true } key
                && (key.Groups[1].Value == crate || (Package().Match(line[key.Length..]) is { Success: true } package && package.Groups[1].Value == crate)))
            {
                return true;
            }
        }

        return false;
    }

    private static string[] Lines(string manifest)
    {
        try
        {
            return File.ReadAllLines(manifest);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>A table's header, or an array of tables', and its dotted name: <c>[dependencies]</c>, <c>[[bin]]</c>.</summary>
    [GeneratedRegex("""^\s*\[\[?\s*([^\[\]]+?)\s*\]\]?\s*(#.*)?$""")]
    private static partial Regex Table();

    /// <summary>A key at the start of a line, before its <c>=</c>.</summary>
    [GeneratedRegex("""^\s*["']?([A-Za-z0-9_\-]+)["']?\s*=""")]
    private static partial Regex Key();

    /// <summary>A quoted string, the first after the <c>=</c>.</summary>
    [GeneratedRegex("""^\s*["']([^"']*)["']""")]
    private static partial Regex Text();

    /// <summary>The <c>package</c> an inline table names: <c>{ path = "..", package = "acme-physics" }</c>.</summary>
    [GeneratedRegex("""package\s*=\s*["']([^"']+)["']""")]
    private static partial Regex Package();
}
