using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The addresses a build refuses, as each would load a file other than the one asked for: one two
/// files have, which a load finds the first of by path, and one that is another file's path, which a
/// load by that path finds before the file at it. The editor's own loads find the first by path
/// meanwhile, so a scene still plays while one is put right.
/// </summary>
internal static class AddressRefusals
{
    /// <summary>Why a build refuses the project's addresses: a line for each address it refuses, in their order; none where it refuses none.</summary>
    public static IReadOnlyList<string> Of(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        HashSet<string> paths = Paths(database);
        List<string> refused = [];
        foreach (IGrouping<string, (string Path, AssetAddress Address)> held in database.Addresses
            .GroupBy(held => held.Address.Address, StringComparer.Ordinal)
            .OrderBy(held => held.Key, StringComparer.Ordinal))
        {
            string[] files = [.. held.Select(file => file.Path)];
            if (files.Length > 1)
            {
                refused.Add($"{files.Length} files have the address '{held.Key}', {string.Join(", ", files)}: give each its own");
            }
            else if (IsAnothersPath(held.Key, files[0], paths))
            {
                refused.Add($"the address of {files[0]}, '{held.Key}', is another file's path: give it another");
            }
        }

        return refused;
    }

    /// <summary>Why a build refuses each addressable file's address, as the editor says it, by the file's path; none for those it takes.</summary>
    public static IReadOnlyDictionary<string, string> ByFile(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        HashSet<string> paths = Paths(database);
        var refused = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (IGrouping<string, (string Path, AssetAddress Address)> held in database.Addresses.GroupBy(held => held.Address.Address, StringComparer.Ordinal))
        {
            string[] files = [.. held.Select(file => file.Path)];
            foreach (string file in files)
            {
                string[] others = [.. files.Where(other => !other.Equals(file, StringComparison.OrdinalIgnoreCase))];
                if (others.Length > 0)
                {
                    refused[file] = $"{string.Join(", ", others)} {(others.Length == 1 ? "has" : "have")} this address too, so the game does not build";
                }
                else if (IsAnothersPath(held.Key, file, paths))
                {
                    refused[file] = "This address is another file's path, so the game does not build";
                }
            }
        }

        return refused;
    }

    /// <summary>Why <paramref name="address"/> cannot be the address of the file at <paramref name="path"/>: another file has it, or it is another file's path; null where it can.</summary>
    public static string? Taken(AssetDatabase database, string address, string path)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(path);

        foreach ((string other, AssetAddress held) in database.Addresses)
        {
            if (held.Address == address && !other.Equals(path, StringComparison.OrdinalIgnoreCase))
            {
                return $"{other} has it";
            }
        }

        return IsAnothersPath(address, path, Paths(database)) ? "it is another file's path" : null;
    }

    /// <summary>Every file's path, matched as a load matches one: in any case.</summary>
    private static HashSet<string> Paths(AssetDatabase database) =>
        new(database.Files.Select(file => file.Path), StringComparer.OrdinalIgnoreCase);

    private static bool IsAnothersPath(string address, string path, HashSet<string> paths) =>
        !address.Equals(path, StringComparison.OrdinalIgnoreCase) && paths.Contains(address);
}
