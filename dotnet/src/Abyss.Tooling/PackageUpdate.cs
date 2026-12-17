using Abyss.Core;
namespace Abyss.Tooling;

/// <summary>What another version of a package does to one file of a game's copy of it.</summary>
public enum UpdateKind
{
    /// <summary>The version has it and the copy's original had not.</summary>
    New,

    /// <summary>The version has it otherwise than the original had.</summary>
    Updated,

    /// <summary>The original had it and the version has not.</summary>
    Deleted,
}

/// <summary>What a game's copy has done to a file the version changes, where it has done anything.</summary>
public enum YoursKind
{
    /// <summary>Nothing: the copy's is the original's.</summary>
    Untouched,

    /// <summary>The copy's differs from the original's.</summary>
    Changed,

    /// <summary>The copy has one where the original had none.</summary>
    Added,

    /// <summary>The copy has none where the original had one.</summary>
    Deleted,
}

/// <summary>One file a package's update would change, by its path in the package, with forward slashes.</summary>
/// <param name="Path">Its path.</param>
/// <param name="Kind">What the version does to it.</param>
/// <param name="Yours">What the game's copy has done to it: where anything, taking the version's loses the person's.</param>
/// <param name="Locked">Whether it is always taken: the manifest, which carries the version.</param>
public sealed record UpdateFile(string Path, UpdateKind Kind, YoursKind Yours, bool Locked)
{
    /// <summary>Whether the version and the game's copy have both changed it, so which to keep is the person's to say.</summary>
    public bool Conflict => Yours != YoursKind.Untouched;
}

/// <summary>
/// What changing a game's copy of a package to another version the registry has would do: each file
/// it would change, what the copy has done to it, the files of the person's it leaves alone, and why
/// it cannot be done or what it would break.
/// </summary>
/// <param name="Id">The package.</param>
/// <param name="From">The version the game has.</param>
/// <param name="To">The version it would have.</param>
/// <param name="Files">Each file the version changes, by path.</param>
/// <param name="Kept">Each file the person changed and the version did not, kept as it is.</param>
/// <param name="Problems">Why it cannot be done: a package the version needs that the game has not at a version it takes.</param>
/// <param name="Warnings">What it would break: a package needing this one at versions the new one is not, an engine it is not made for.</param>
public sealed record PackageUpdate(
    string Id,
    string From,
    string To,
    IReadOnlyList<UpdateFile> Files,
    IReadOnlyList<string> Kept,
    IReadOnlyList<string> Problems,
    IReadOnlyList<string> Warnings);

/// <summary>What changing a package to another version did.</summary>
/// <param name="Taken">The files of the version written, or taken out where it has none.</param>
/// <param name="Kept">The files the version changes that the person kept as theirs.</param>
/// <param name="Trashed">The person's versions of files taken, put in the trash.</param>
public sealed record UpdateDone(int Taken, int Kept, int Trashed);

/// <summary>The registry, a game's copy of a package changed to another version it has.</summary>
public sealed partial class PackageRegistry
{
    /// <summary>
    /// What changing the game's copy of its package <paramref name="id"/> to <paramref name="version"/>
    /// would do: each file compared three ways - what it was installed as, what it is now, what the
    /// version has - the version's taken where only it changed a file, and a file both changed a
    /// conflict, the person's to settle; with what the version needs and what needs it.
    /// </summary>
    /// <remarks>
    /// A copy made here keeps no original, so each file it and the version both have, differing, is a
    /// conflict, and each it has alone is the person's.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The game has no such package, or the registry has not the version, or cannot read it.</exception>
    public PackageUpdate PlanUpdate(string id, string version, string home)
    {
        (string folder, PackageManifest has, PackageInArchive theirs) = Updating(id, version, home);
        IReadOnlyDictionary<string, string> original = PackageFiles.Read(folder)?.Hashes ?? new Dictionary<string, string>();
        IReadOnlyDictionary<string, string> now = PackageFiles.Now(folder).Hashes;
        IReadOnlyDictionary<string, string> next = theirs.Files.ForGame().Hashes;

        List<UpdateFile> files = [];
        List<string> kept = [];
        foreach (string path in original.Keys.Concat(now.Keys).Concat(next.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            string? was = original.GetValueOrDefault(path);
            string? mine = now.GetValueOrDefault(path);
            string? will = next.GetValueOrDefault(path);
            if (will == mine)
            {
                continue;
            }

            YoursKind yours = mine == was ? YoursKind.Untouched : was is null ? YoursKind.Added : mine is null ? YoursKind.Deleted : YoursKind.Changed;
            if (yours != YoursKind.Untouched && will == was)
            {
                kept.Add(path);
                continue;
            }

            UpdateKind kind = will is null ? UpdateKind.Deleted : was is null ? UpdateKind.New : UpdateKind.Updated;
            files.Add(new UpdateFile(path, kind, yours, path == PackageManifest.FileName));
        }

        // What the version needs, which the game has to have first; and what needs this, which the
        // version may not do for.
        List<string> problems = [];
        Dictionary<string, PackageManifest> installed = GamePackages.In(home).ToDictionary(package => package.Manifest.Id, package => package.Manifest, StringComparer.Ordinal);
        foreach ((string needed, string range) in theirs.Manifest.Dependencies.OrderBy(need => need.Key, StringComparer.Ordinal))
        {
            if (!installed.TryGetValue(needed, out PackageManifest? other))
            {
                problems.Add($"{version} needs {needed} {range}, which the game has not: install it first");
            }
            else if (PackageVersion.Parse(other.Version) is not { } at || !at.Satisfies(range))
            {
                problems.Add($"{version} needs {needed} {range}, and the game has {other.Version}: update it first");
            }
        }

        List<string> warnings = [];
        foreach (PackageManifest other in installed.Values.Where(other => other.Id != id).OrderBy(other => other.Id, StringComparer.Ordinal))
        {
            if (other.Dependencies.TryGetValue(id, out string? range) && !(PackageVersion.Parse(version) is { } to && to.Satisfies(range)))
            {
                warnings.Add($"{other.Id} needs {id} {range}, which {version} is not");
            }
        }

        if (theirs.Manifest.Engine is { } engine && !(PackageVersion.Parse(EngineVersion.Current) is { } current && current.Satisfies(engine)))
        {
            warnings.Add($"{version} is made for the engine {engine}, and this editor is {EngineVersion.Current}");
        }

        return new PackageUpdate(id, has.Version, version, files, kept, problems, warnings);
    }

    /// <summary>
    /// Changes the game's copy of its package <paramref name="id"/> to <paramref name="version"/>: each file
    /// of <see cref="PlanUpdate"/> in <paramref name="take"/> is written as the version has it, or removed
    /// where it has none (the manifest always), and the rest are left alone. The person's versions of
    /// files whose changes are overwritten go to the system's trash first, through
    /// <paramref name="putInTrash"/>, and the version's hashes become the copy's original, so what the
    /// person kept shows as their change.
    /// </summary>
    /// <remarks>
    /// All of it happens, or nothing: every file it overwrites or removes is opened exclusively first, so
    /// one held by another program stops it before anything is done.
    /// </remarks>
    /// <exception cref="InvalidOperationException">As for <see cref="PlanUpdate"/>, or the version needs a package the game lacks at a compatible version.</exception>
    /// <exception cref="PackageHeldException">A file it would change is held by another program; nothing was done.</exception>
    /// <exception cref="IOException">The trash refused the person's versions; nothing was done.</exception>
    public UpdateDone Update(string id, string version, string home, IReadOnlySet<string> take, Action<string> putInTrash)
    {
        ArgumentNullException.ThrowIfNull(take);
        ArgumentNullException.ThrowIfNull(putInTrash);

        PackageUpdate plan = PlanUpdate(id, version, home);
        if (plan.Problems.Count > 0)
        {
            throw new InvalidOperationException(plan.Problems[0]);
        }

        IReadOnlyDictionary<string, ListedPackage> listed = PackageList.ReadToChange(home);

        string folder = Path.Combine(home, GamePackages.FolderName, id);
        string On(string path) => Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
        UpdateFile[] taken = [.. plan.Files.Where(file => file.Locked || take.Contains(file.Path))];

        // Every file it writes over or takes out, opened alone first.
        foreach (UpdateFile file in taken.Where(file => File.Exists(On(file.Path))))
        {
            try
            {
                using var alone = new FileStream(On(file.Path), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                throw new PackageHeldException(On(file.Path), held);
            }
        }

        string work = Path.Combine(home, "obj", "updating", Guid.NewGuid().ToString("N"));
        try
        {
            string next = Path.Combine(work, "next");
            PackageInArchive theirs;
            try
            {
                theirs = PackageArchive.Extract(ArchiveOf(id, version), next, Signers);
            }
            catch (FormatException unread)
            {
                throw new InvalidOperationException($"{id} {version} in the registry cannot be read: {unread.Message}", unread);
            }

            // The person's versions of what is taken over their own changes, into the trash as one
            // folder named by the package.
            UpdateFile[] overYours = [.. taken.Where(file => file.Conflict && File.Exists(On(file.Path)))];
            if (overYours.Length > 0)
            {
                string yours = Path.Combine(work, id);
                foreach (UpdateFile file in overYours)
                {
                    string to = Path.Combine(yours, file.Path.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    File.Copy(On(file.Path), to);
                }

                putInTrash(yours);
            }

            foreach (UpdateFile file in taken)
            {
                if (file.Kind == UpdateKind.Deleted)
                {
                    if (File.Exists(On(file.Path)))
                    {
                        File.SetAttributes(On(file.Path), FileAttributes.Normal);
                        File.Delete(On(file.Path));
                        Prune(folder, Path.GetDirectoryName(On(file.Path)));
                    }

                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(On(file.Path))!);
                File.Copy(Path.Combine(next, file.Path.Replace('/', Path.DirectorySeparatorChar)), On(file.Path), overwrite: true);
            }

            File.WriteAllText(Path.Combine(folder, PackageFiles.FileName), theirs.Files.ToJson(), new System.Text.UTF8Encoding(false));
            PackageFiles.Forget(folder);
            PackageList.Note(home, id, version, listed.TryGetValue(id, out ListedPackage? was) ? was.From : PackageList.SourceOf(id, registered: true));
            return new UpdateDone(taken.Length, plan.Files.Count - taken.Length + plan.Kept.Count, overYours.Length);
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

    /// <summary>The game's copy of a package, its manifest, and the version of it the registry has, read and checked.</summary>
    private (string Folder, PackageManifest Has, PackageInArchive Theirs) Updating(string id, string version, string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(version);
        ArgumentException.ThrowIfNullOrEmpty(home);

        string folder = Path.Combine(home, GamePackages.FolderName, id);
        if (!PackagePath.IsId(id) || !File.Exists(Path.Combine(folder, PackageManifest.FileName)))
        {
            throw new InvalidOperationException($"the game has no {id}");
        }

        string archive = ArchiveOf(id, version);
        if (!File.Exists(archive))
        {
            throw new InvalidOperationException($"the registry has no {id} {version}");
        }

        try
        {
            return (folder, PackageManifest.Read(folder), PackageArchive.Read(archive, Signers));
        }
        catch (FormatException unread)
        {
            throw new InvalidOperationException($"{id} {version} in the registry cannot be read: {unread.Message}", unread);
        }
    }

    /// <summary>Deletes each folder from <paramref name="at"/> up that is left empty, short of the package's own and its folders.</summary>
    private static void Prune(string folder, string? at)
    {
        for (; at is not null && at.Length > folder.Length && !PackagePath.Folders.Any(top => string.Equals(at, Path.Combine(folder, top), StringComparison.OrdinalIgnoreCase)) && !Directory.EnumerateFileSystemEntries(at).Any(); at = Path.GetDirectoryName(at))
        {
            Directory.Delete(at);
        }
    }
}
