using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What copying files into the project did.</summary>
/// <param name="Copied">
/// Each file or folder copied, as its copy's path relative to the asset root with forward slashes,
/// in the order they were given.
/// </param>
/// <param name="Refused">Each one that was not, with why, in words.</param>
public sealed record CopyReport(IReadOnlyList<string> Copied, IReadOnlyList<string> Refused)
{
    /// <summary>Nothing copied and nothing refused.</summary>
    public static CopyReport None { get; } = new([], []);
}

/// <summary>
/// Copies files and folders from anywhere into a folder of the project, as a drop from the desktop
/// does.
/// </summary>
/// <remarks>
/// <para>
/// <b>A copy, not a move</b>: what was dropped stays where it was.
/// </para>
/// <para>
/// <b>A name that is taken gets a number</b>, after a space: 1, and the next until the name is
/// free, so <c>material.mat</c> becomes <c>material 1.mat</c>. The number goes before the
/// extension, which is from the first dot, so <c>pylon.prefab</c> becomes <c>pylon 1.prefab</c>
/// and is still a prefab. A name with a number already counts on from it
/// (see <see cref="Numbered"/>). Taken ignoring case, since the project's paths are compared that
/// way on every platform, where a disk that is not would hold both.
/// </para>
/// <para>
/// <b>Sidecars are not copied.</b> A copy is another asset, and a sidecar copied with it would give
/// the two one identity, which is what an identity is there to prevent; the copy is given its own
/// when the project is next read. A sidecar dropped on its own is refused, and one inside a folder
/// dropped is left out of the copy.
/// </para>
/// </remarks>
public static class AssetCopy
{
    /// <summary>Copies each of <paramref name="sources"/> into <paramref name="folder"/>.</summary>
    /// <param name="root">The asset root.</param>
    /// <param name="folder">The folder to copy into, relative to the root; empty for the root.</param>
    /// <param name="sources">Files and folders, as absolute paths.</param>
    /// <remarks>
    /// Never throws for what it is given: a path that is not there, a folder that would be copied
    /// into itself, or a copy the disk refuses, is reported, and the rest are still copied. A folder
    /// whose copy fails part way is taken out again, so it is copied whole or not at all.
    /// </remarks>
    public static CopyReport Into(string root, string folder, IEnumerable<string> sources)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(sources);

        string into = Path.GetFullPath(Path.Combine(root, folder));
        List<string> copied = [];
        List<string> refused = [];

        foreach (string source in sources)
        {
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));

            try
            {
                if (File.Exists(source))
                {
                    if (IsSidecar(source))
                    {
                        refused.Add($"{name} is a sidecar, which says what a file is called rather than being one");
                        continue;
                    }

                    string target = Unique(into, name);
                    File.Copy(source, target);
                    copied.Add(Relative(root, target));
                }
                else if (Directory.Exists(source))
                {
                    string whole = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
                    if (Holds(whole, into))
                    {
                        refused.Add($"{name} holds the folder it would be copied into, so its copy would never end");
                        continue;
                    }

                    string target = Unique(into, name);
                    CopyFolder(whole, target);
                    copied.Add(Relative(root, target));
                }
                else
                {
                    refused.Add($"{source} is not there");
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                refused.Add($"{name} could not be copied: {error.Message}");
            }
        }

        return new CopyReport(copied, refused);
    }

    /// <summary>The name <paramref name="name"/> takes in <paramref name="folder"/>: itself, or with a number.</summary>
    /// <returns>The full path, which nothing in the folder has, ignoring case.</returns>
    public static string Unique(string folder, string name)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);

        HashSet<string> taken = new(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(folder))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
            {
                taken.Add(Path.GetFileName(entry));
            }
        }

        if (!taken.Contains(name))
        {
            return Path.Combine(folder, name);
        }

        // From the first dot that is not the first letter, as a name is broken under its icon.
        int dot = name.IndexOf('.', 1);
        string stem = dot > 0 ? name[..dot] : name;
        string extension = dot > 0 ? name[dot..] : string.Empty;
        (stem, int had) = Numbered(stem, " ");

        for (int number = had + 1; ; number++)
        {
            string candidate = $"{stem} {number}{extension}";
            if (!taken.Contains(candidate))
            {
                return Path.Combine(folder, candidate);
            }
        }
    }

    /// <summary>
    /// Whether something in <paramref name="path"/>'s folder has its name, ignoring case, as
    /// <see cref="Unique"/> reads a name taken: a project is opened on Windows and macOS too, whose
    /// files are not told apart by case, so Linux's two names that differ by it alone would be one
    /// file there.
    /// </summary>
    public static bool Taken(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (File.Exists(path) || Directory.Exists(path))
        {
            return true;
        }

        string? folder = Path.GetDirectoryName(path);
        string name = Path.GetFileName(path);
        return folder is not null
            && Directory.Exists(folder)
            && Directory.EnumerateFileSystemEntries(folder).Any(entry => string.Equals(Path.GetFileName(entry), name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// <paramref name="stem"/> without the number at its end, after <paramref name="before"/>, and that
    /// number; the whole stem and zero for one without.
    /// </summary>
    /// <param name="stem">A name without its extension.</param>
    /// <param name="before">What comes between the name and its number: a space, or nothing for a script's.</param>
    /// <remarks>
    /// So a copy counts on from the number its name has already: a copy of <c>wall 1.png</c> is
    /// <c>wall 2.png</c> rather than <c>wall 1 1.png</c>, as the hierarchy's copies count on from
    /// theirs: the digits at its end are taken off and increased until the name is free.
    /// </remarks>
    internal static (string Stem, int Number) Numbered(string stem, string before)
    {
        int digits = stem.Length;
        while (digits > 0 && char.IsAsciiDigit(stem[digits - 1]))
        {
            digits--;
        }

        int start = digits - before.Length;
        if (digits == stem.Length || start <= 0 || !stem.AsSpan(start, before.Length).SequenceEqual(before)
            || !int.TryParse(stem.AsSpan(digits), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number)
            || number == int.MaxValue)
        {
            return (stem, 0);
        }

        return (stem[..start], number);
    }

    private static bool IsSidecar(string path) =>
        Path.GetExtension(path).Equals(AssetDatabase.Sidecar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="inner"/> is <paramref name="outer"/> or somewhere inside it.</summary>
    private static bool Holds(string outer, string inner)
    {
        string within = Path.TrimEndingDirectorySeparator(inner);
        return within.Equals(outer, StringComparison.OrdinalIgnoreCase)
            || within.StartsWith(outer + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Copies a folder and everything in it but sidecars, or nothing if any of it fails.</summary>
    private static void CopyFolder(string source, string target)
    {
        try
        {
            Directory.CreateDirectory(target);

            foreach (string inner in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, inner)));
            }

            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                if (!IsSidecar(file))
                {
                    File.Copy(file, Path.Combine(target, Path.GetRelativePath(source, file)));
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try
            {
                Directory.Delete(target, recursive: true);
            }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException)
            {
                // What could not be taken out stays, and the report says the copy failed.
            }

            throw;
        }
    }

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
}
