using System.Text.RegularExpressions;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Tooling;

/// <summary>What in a game uses one of its packages, as removing it lists them.</summary>
/// <param name="Files">
/// The game's files, and its other packages', that name one of its files or components - a scene,
/// a prefab, a material - by path from the game's folder, with forward slashes.
/// </param>
/// <param name="Packages">The game's other packages that need it, by id.</param>
/// <param name="Scripts">The game's scripts, and its other packages', that name its namespace, by path from the game's folder.</param>
public sealed record PackageUsers(IReadOnlyList<string> Files, IReadOnlyList<string> Packages, IReadOnlyList<string> Scripts)
{
    /// <summary>
    /// The game's crate, and its other packages', whose manifests name its crate as one they need,
    /// by the manifest's path from the game's folder: <c>rust/Cargo.toml</c>.
    /// </summary>
    public IReadOnlyList<string> Crates { get; init; } = [];

    /// <summary>Whether anything uses it.</summary>
    public bool Any => Files.Count + Packages.Count + Scripts.Count + Crates.Count > 0;
}

/// <summary>
/// A file or folder of a package that would not be let go of - another program has it open - so
/// the package was not removed: it is as it was.
/// </summary>
public sealed class PackageHeldException : IOException
{
    /// <summary>What would not be let go of, and why, as the platform said.</summary>
    public PackageHeldException(string path, Exception reason)
        : base(reason?.Message, reason)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Path = path;
    }

    /// <summary>The file or folder, whole.</summary>
    public string Path { get; }
}

/// <summary>A game's packages, removed: what uses one, and taking it out of the game.</summary>
public static partial class PackageRemoval
{
    /// <summary>The kinds of file that name another's files or components, which <see cref="UsersOf"/> reads.</summary>
    private static readonly string[] Naming =
    [
        SceneFile.SceneExtension, SceneFile.PrefabExtension, MaterialFiles.Extension, AnimationClipFiles.Extension,
        ControllerFiles.Extension, UiDocumentFiles.Extension, StyleSheetFiles.Extension, .. ShaderFiles.Extensions, ".json", AssetDatabase.Sidecar,
    ];

    /// <summary>
    /// What in the game <paramref name="home"/> uses its package <paramref name="id"/>: each file
    /// outside it that names one of its files, by path or by identity, or one of its components, by
    /// its full name; each other package that needs it; each script that names its namespace; and
    /// each crate whose manifest names its crate.
    /// </summary>
    /// <remarks>
    /// Read as text: the game's <c>assets</c>, <c>shaders</c>, <c>settings</c> and C#, and every other
    /// package's. A scene names a package's model by <c>acme.demo://models/rock.gltf</c> and its identity,
    /// and its component by <c>Acme.Demo.Spin</c>. A comment naming the namespace counts too, as only a
    /// build could tell it from a <c>using</c>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The game has no package <paramref name="id"/>.</exception>
    public static PackageUsers UsersOf(string home, string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);
        ArgumentException.ThrowIfNullOrEmpty(id);

        IReadOnlyList<InstalledPackage> packages = GamePackages.In(home);
        InstalledPackage package = packages.FirstOrDefault(each => each.Manifest.Id == id)
            ?? throw new InvalidOperationException($"the game has no {id}");

        // What names it: its paths, each of its files' identities, and its namespace.
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (string top in (string[])["assets", "shaders"])
        {
            string folder = Path.Combine(package.Folder, top);
            if (Directory.Exists(folder))
            {
                foreach ((_, AssetGuid identity) in AssetDatabase.Open(folder, mint: false).Files)
                {
                    ids.Add(identity.ToString());
                }
            }
        }

        string paths = id + PackagePath.Separator;
        string space = Regex.Escape(package.Manifest.Namespace);
        var component = new Regex($@"(?<![\w.]){space}\.[A-Za-z_]", RegexOptions.CultureInvariant);
        var script = new Regex($@"(?<![\w.]){space}(?![\w])", RegexOptions.CultureInvariant);

        bool Names(string text) =>
            text.Contains(paths, StringComparison.Ordinal)
            || component.IsMatch(text)
            || Identities().Matches(text).Any(found => ids.Contains(found.Value.ToLowerInvariant()));

        // The game's own, and each other package's, by path from the game.
        List<string> files = [];
        List<string> scripts = [];
        void Read(string folder, bool code, bool data, SearchOption depth = SearchOption.AllDirectories)
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            foreach (string file in Directory.EnumerateFiles(folder, "*", depth))
            {
                bool isCode = code && file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
                bool isData = data && Naming.Any(extension => file.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
                if (!isCode && !isData)
                {
                    continue;
                }

                string text;
                try
                {
                    text = File.ReadAllText(file);
                }
                catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                string relative = Path.GetRelativePath(home, file).Replace('\\', '/');
                if (isCode ? script.IsMatch(text) : Names(text))
                {
                    (isCode ? scripts : files).Add(relative);
                }
            }
        }

        foreach (string top in (string[])["assets", "shaders", "settings"])
        {
            Read(Path.Combine(home, top), code: false, data: true);
        }

        // The game's C# is every file of it the game's project builds: all but its build's, its
        // packages' and a hidden folder's.
        Read(home, code: true, data: false, SearchOption.TopDirectoryOnly);
        foreach (string folder in Directory.EnumerateDirectories(home))
        {
            string name = Path.GetFileName(folder);
            if (!name.StartsWith('.') && !((string[])["bin", "obj", "cache", "builds", GamePackages.FolderName]).Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                Read(folder, code: true, data: false);
            }
        }

        foreach (InstalledPackage other in packages.Where(other => other.Manifest.Id != id))
        {
            Read(Path.Combine(other.Folder, "assets"), code: false, data: true);
            Read(Path.Combine(other.Folder, "shaders"), code: false, data: true);
            Read(Path.Combine(other.Folder, "scripts"), code: true, data: false);
        }

        // And each crate that names its crate, the game's or another package's, which cargo would
        // refuse to build without it: by its manifest.
        List<string> crates = [];
        if (RustCrates.NameOf(Path.Combine(package.Folder, PackagePath.Rust, RustCrates.Manifest)) is { } crate)
        {
            IEnumerable<string> manifests = [
                Path.Combine(home, PackagePath.Rust, RustCrates.Manifest),
                .. packages.Where(other => other.Manifest.Id != id).Select(other => Path.Combine(other.Folder, PackagePath.Rust, RustCrates.Manifest))];
            crates.AddRange(manifests.Where(manifest => File.Exists(manifest) && RustCrates.Needs(manifest, crate)).Select(manifest => Path.GetRelativePath(home, manifest).Replace('\\', '/')));
        }

        return new PackageUsers(
            [.. files.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            [.. packages.Where(other => other.Manifest.Dependencies.ContainsKey(id)).Select(other => other.Manifest.Id).Order(StringComparer.Ordinal)],
            [.. scripts.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)])
        {
            Crates = [.. crates.Order(StringComparer.Ordinal)],
        };
    }

    /// <summary>
    /// Removes the package <paramref name="id"/> from the game at <paramref name="home"/>: its folder goes
    /// to the system's trash through <paramref name="putInTrash"/>, and its project's build files are
    /// deleted from the game's <c>obj</c>. All of it goes, or none.
    /// </summary>
    /// <remarks>
    /// Moving a folder to the trash fails while another program has anything in it open, as a code
    /// editor with the solution open watches each package's scripts. So the folder is copied, the copy
    /// goes to the trash, and the folder is deleted in place, which a watcher does not prevent. A file
    /// that cannot be deleted (open without sharing) stops it, and what was deleted is restored. The build
    /// files are deleted as far as possible, since nothing reads them once the package is gone.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The game has no package <paramref name="id"/>.</exception>
    /// <exception cref="PackageHeldException">A file or folder of it could not be released; nothing changed.</exception>
    /// <exception cref="IOException">The trash refused it; nothing changed.</exception>
    public static void Remove(string home, string id, Action<string> putInTrash)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(putInTrash);

        string folder = Path.GetFullPath(Path.Combine(home, GamePackages.FolderName, id));
        if (!PackagePath.IsId(id) || !Directory.Exists(folder))
        {
            throw new InvalidOperationException($"the game has no {id}");
        }

        PackageList.ReadToChange(home);
        try
        {
            putInTrash(folder);
        }
        catch (IOException) when (Directory.Exists(folder))
        {
            if (!Held(folder))
            {
                throw;
            }

            RemoveHeld(home, folder, id, putInTrash);
        }

        PackageList.Forget(home, id);
        try
        {
            Directory.Delete(Path.Combine(home, "obj", GamePackages.FolderName, id), recursive: true);
        }
        catch (Exception left) when (left is IOException or UnauthorizedAccessException)
        {
            // Gone, or kept by what has it open until it lets go; nothing builds from it either way.
        }
    }

    /// <summary>
    /// Whether another program holds anything inside <paramref name="folder"/> open, so it cannot be
    /// moved - what the trash does with it - rather than the trash refusing it for a reason of its
    /// own: tried by moving it beside itself, and back.
    /// </summary>
    private static bool Held(string folder)
    {
        string beside = folder + ".moving";
        try
        {
            Directory.Move(folder, beside);
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
            return true;
        }

        Directory.Move(beside, folder);
        return false;
    }

    /// <summary>Removes a package whose folder another program holds: copied aside, deleted where it is, and the copy put in the trash.</summary>
    private static void RemoveHeld(string home, string folder, string id, Action<string> putInTrash)
    {
        string removing = Path.Combine(home, "obj", "removing", Guid.NewGuid().ToString("N"));
        string aside = Path.Combine(removing, id);
        try
        {
            Copy(folder, aside);
        }
        catch
        {
            Forget(removing);
            throw;
        }

        try
        {
            DeleteWhole(folder);
        }
        catch (PackageHeldException)
        {
            PutBack(aside, folder, removing);
            throw;
        }

        try
        {
            putInTrash(aside);
        }
        catch (IOException)
        {
            PutBack(aside, folder, removing);
            throw;
        }

        Forget(removing);
    }

    /// <summary>Copies a package's folder, every file and folder of it, saying which could not be read; a link in it is not followed, and refused.</summary>
    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string inner in Directory.EnumerateDirectories(from))
        {
            if (new DirectoryInfo(inner).LinkTarget is not null)
            {
                throw new PackageHeldException(inner, new IOException($"{inner} is a link to another folder, which a package's copy does not follow"));
            }

            Copy(inner, Path.Combine(to, Path.GetFileName(inner)));
        }

        foreach (string file in Directory.EnumerateFiles(from))
        {
            Let(file, () => File.Copy(file, Path.Combine(to, Path.GetFileName(file))));
        }
    }

    /// <summary>
    /// Deletes a package's folder and everything in it, saying what would not go: a link in it as a
    /// link, never what it points at, and each folder's manifest last, so one half deleted is still
    /// a package.
    /// </summary>
    private static void DeleteWhole(string folder)
    {
        foreach (string inner in Directory.EnumerateDirectories(folder))
        {
            if (new DirectoryInfo(inner).LinkTarget is not null)
            {
                Let(inner, () => Directory.Delete(inner));
            }
            else
            {
                DeleteWhole(inner);
            }
        }

        foreach (string file in Directory.EnumerateFiles(folder).OrderBy(file => Path.GetFileName(file) == PackageManifest.FileName))
        {
            Let(file, () =>
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            });
        }

        Let(folder, () => Directory.Delete(folder));
    }

    /// <summary>Puts back each file and folder of a package the copy has and its folder no longer does, and lets the copy go.</summary>
    private static void PutBack(string aside, string folder, string removing)
    {
        try
        {
            foreach (string inner in Directory.EnumerateDirectories(aside, "*", SearchOption.AllDirectories).Prepend(aside))
            {
                Directory.CreateDirectory(Path.Combine(folder, Path.GetRelativePath(aside, inner)));
            }

            foreach (string file in Directory.EnumerateFiles(aside, "*", SearchOption.AllDirectories))
            {
                string back = Path.Combine(folder, Path.GetRelativePath(aside, file));
                if (!File.Exists(back))
                {
                    File.Copy(file, back);
                }
            }
        }
        catch (Exception unput) when (unput is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"{folder} could not be put back whole, and all of it is in {aside}: {unput.Message}", unput);
        }

        Forget(removing);
    }

    /// <summary>Deletes a folder of the editor's own, as it can.</summary>
    private static void Forget(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception left) when (left is IOException or UnauthorizedAccessException)
        {
            // In obj, which nothing reads it from.
        }
    }

    /// <summary>Does something to one file or folder of a package, saying which would not let it.</summary>
    private static void Let(string path, Action action)
    {
        try
        {
            action();
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
            throw new PackageHeldException(path, held);
        }
    }

    /// <summary>An identity as files write it: 32 hexadecimal digits.</summary>
    [GeneratedRegex("[0-9a-fA-F]{32}", RegexOptions.CultureInvariant)]
    private static partial Regex Identities();
}
