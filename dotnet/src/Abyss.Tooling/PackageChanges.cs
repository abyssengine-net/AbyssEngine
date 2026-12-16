using System.Collections.Concurrent;
using Abyss.Core;

namespace Abyss.Tooling;

/// <summary>What a game's copy of a package has that its original has not, by path in the package, with forward slashes.</summary>
/// <param name="Changed">Each file there in both, differing.</param>
/// <param name="Added">Each file the copy has and the original has not.</param>
/// <param name="Gone">Each file the original has and the copy has not.</param>
public sealed record PackageChanges(IReadOnlyList<string> Changed, IReadOnlyList<string> Added, IReadOnlyList<string> Gone)
{
    /// <summary>Whether the copy differs from its original at all.</summary>
    public bool Any => Count > 0;

    /// <summary>How many files differ, each once.</summary>
    public int Count => Changed.Count + Added.Count + Gone.Count;
}

/// <summary>A package's files, compared: what a game's copy of one has changed of its original.</summary>
public sealed partial class PackageFiles
{
    /// <summary>
    /// Each file's hash as last read, with the length and the time written it had then: read again
    /// only where either has changed, so asking what a package has changed reads only what has.
    /// </summary>
    private static readonly ConcurrentDictionary<string, (long Length, DateTime Written, string Hash)> s_read = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What <paramref name="now"/> has that these files, its original's, have not.</summary>
    public PackageChanges Against(PackageFiles now)
    {
        ArgumentNullException.ThrowIfNull(now);
        return new PackageChanges(
            [.. now.Hashes.Where(file => Hashes.TryGetValue(file.Key, out string? was) && was != file.Value).Select(file => file.Key)],
            [.. now.Hashes.Keys.Where(path => !Hashes.ContainsKey(path))],
            [.. Hashes.Keys.Where(path => !now.Hashes.ContainsKey(path))]);
    }

    /// <summary>
    /// What the game's copy of a package in <paramref name="folder"/> has changed of the original its
    /// <see cref="FileName"/> keeps the hashes of; null where it keeps none - a package made here,
    /// never installed - so has no original to differ from.
    /// </summary>
    /// <remarks>
    /// A file is hashed again only where its length or the time it was written differs from when it
    /// was last hashed, so asking again of a package of thousands of files reads only those changed.
    /// </remarks>
    public static PackageChanges? ChangesOf(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        if (Read(folder) is not { } original)
        {
            return null;
        }

        try
        {
            return original.Against(Now(folder));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// What the package in <paramref name="folder"/> carries now, as <see cref="Of"/> hashes it, a file
    /// hashed again only where its length or the time it was written has changed since it last was.
    /// </summary>
    public static PackageFiles Now(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        return new PackageFiles(CarriedBy(folder).ToDictionary(path => path, path => KnownHashOf(Path.Combine(folder, path)), StringComparer.Ordinal));
    }

    /// <summary>
    /// Forgets the hash of every file under <paramref name="folder"/>, which the engine has just
    /// written: a drive keeping the time a file was written to the second may keep two writes of one
    /// length at one time.
    /// </summary>
    public static void Forget(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        string under = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (string file in s_read.Keys.Where(file => file.StartsWith(under, StringComparison.OrdinalIgnoreCase)))
        {
            s_read.TryRemove(file, out _);
        }
    }

    /// <summary>A file's SHA-256, read again only where its length or the time it was written has changed since it was last read.</summary>
    private static string KnownHashOf(string file)
    {
        var info = new FileInfo(file);
        (long length, DateTime written) = (info.Length, info.LastWriteTimeUtc);
        if (s_read.TryGetValue(info.FullName, out var known) && known.Length == length && known.Written == written)
        {
            return known.Hash;
        }

        string hash = HashOf(file);
        s_read[info.FullName] = (length, written, hash);
        return hash;
    }
}

/// <summary>The registry, a game's changed copy of a package put back as it has it.</summary>
public sealed partial class PackageRegistry
{
    /// <summary>
    /// Restores the game's copy of its package <paramref name="id"/> in <paramref name="home"/> to the
    /// registry's version: changed files rewritten, deleted ones restored, added ones removed, and its
    /// hashes stored again. The game's versions of what this changes or removes go to the system's trash
    /// first, through <paramref name="putInTrash"/>, so nothing of the person's is lost. Returns what it
    /// restored.
    /// </summary>
    /// <remarks>
    /// All of it happens, or nothing: every file it changes or removes is opened exclusively first, so one
    /// held by another program is reported before anything is done and before anything goes to the
    /// trash. A project file the engine wrote beside the package's files is not one of them and stays.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The game has no such package, or the registry lacks its version or cannot read it.</exception>
    /// <exception cref="PackageHeldException">A file it would change is held by another program; nothing was done.</exception>
    /// <exception cref="IOException">The trash refused the person's versions; nothing was done.</exception>
    public PackageChanges Revert(string id, string home, Action<string> putInTrash)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(home);
        ArgumentNullException.ThrowIfNull(putInTrash);

        string folder = Path.Combine(home, GamePackages.FolderName, id);
        if (!PackagePath.IsId(id) || !File.Exists(Path.Combine(folder, PackageManifest.FileName)))
        {
            throw new InvalidOperationException($"the game has no {id}");
        }

        string version = PackageManifest.Read(folder).Version;
        string archive = ArchiveOf(id, version);
        if (!File.Exists(archive))
        {
            throw new InvalidOperationException($"the registry has no {id} {version} to put it back as");
        }

        string work = Path.Combine(home, "obj", "reverting", Guid.NewGuid().ToString("N"));
        try
        {
            string original = Path.Combine(work, "original");
            PackageInArchive read;
            try
            {
                read = PackageArchive.Extract(archive, original, Signers);
            }
            catch (FormatException unread)
            {
                throw new InvalidOperationException($"{id} {version} in the registry cannot be read: {unread.Message}", unread);
            }

            PackageChanges changes = read.Files.Against(PackageFiles.Of(folder));
            string On(string path) => Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));

            // Every file it writes over or takes out, opened alone first: one another program has
            // open stops it before anything is done.
            foreach (string path in changes.Changed.Concat(changes.Added))
            {
                try
                {
                    using var alone = new FileStream(On(path), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                }
                catch (Exception held) when (held is IOException or UnauthorizedAccessException)
                {
                    throw new PackageHeldException(On(path), held);
                }
            }

            // The person's versions, into the trash as one folder named by the package.
            if (changes.Changed.Count + changes.Added.Count > 0)
            {
                string theirs = Path.Combine(work, id);
                foreach (string path in changes.Changed.Concat(changes.Added))
                {
                    string to = Path.Combine(theirs, path.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    File.Copy(On(path), to);
                }

                putInTrash(theirs);
            }

            foreach (string path in changes.Changed.Concat(changes.Gone))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(On(path))!);
                File.Copy(Path.Combine(original, path.Replace('/', Path.DirectorySeparatorChar)), On(path), overwrite: true);
            }

            foreach (string path in changes.Added)
            {
                File.SetAttributes(On(path), FileAttributes.Normal);
                File.Delete(On(path));

                // And each folder it was alone in, up to the package's own.
                Prune(folder, Path.GetDirectoryName(On(path)));
            }

            File.WriteAllText(Path.Combine(folder, PackageFiles.FileName), read.Files.ToJson(), new System.Text.UTF8Encoding(false));
            PackageFiles.Forget(folder);
            return changes;
        }
        finally
        {
            try
            {
                Directory.Delete(work, recursive: true);
            }
            catch (Exception left) when (left is IOException or UnauthorizedAccessException)
            {
                // In obj, which nothing reads it from.
            }
        }
    }
}
