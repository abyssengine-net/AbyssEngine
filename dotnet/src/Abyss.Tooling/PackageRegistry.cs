using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Abyss.Core;

namespace Abyss.Tooling;

/// <summary>
/// Every file a package carries, each by its path in the package, <c>assets/models/rock.glb</c>, and
/// the SHA-256 of its bytes: what an archive of it holds, checked as it is read, and what a game's copy
/// of it keeps of its original as <see cref="FileName"/>, so what was changed there is known without
/// the registry.
/// </summary>
/// <remarks>
/// <b>What a package carries</b> is its manifest, its notes - a README, a CHANGELOG, a LICENSE - and
/// its <c>assets</c>, <c>shaders</c>, <c>scripts</c>, <c>rust</c> and <c>native</c>, every file in
/// them with its sidecar, and the pictures its README shows in <c>docs</c>; not a file or folder whose
/// name starts with a dot, nor anything else beside them. A game's copy leaves its docs out.
/// </remarks>
public sealed partial class PackageFiles
{
    /// <summary>What a package's hashes are kept as, beside its manifest.</summary>
    public const string FileName = "package.files.json";

    private static readonly string[] Notes = ["README", "CHANGELOG", "LICENSE", "LICENCE"];

    /// <summary>Its files' hashes, as given.</summary>
    /// <param name="hashes">Each file's path in the package, with forward slashes, and its SHA-256 in lowercase hexadecimal.</param>
    public PackageFiles(IReadOnlyDictionary<string, string> hashes)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        Hashes = new SortedDictionary<string, string>(hashes.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal), StringComparer.Ordinal);
    }

    /// <summary>Each file's path in the package and its SHA-256, in order of their paths.</summary>
    public IReadOnlyDictionary<string, string> Hashes { get; }

    /// <summary>The files a game's copy of the package keeps: all but its docs, which stay in its archive.</summary>
    public PackageFiles ForGame() =>
        new(Hashes.Where(file => !PackagePath.IsDocs(file.Key)).ToDictionary(file => file.Key, file => file.Value, StringComparer.Ordinal));

    /// <summary>Every file the package in <paramref name="folder"/> carries, by its path in it, with forward slashes.</summary>
    public static IReadOnlyList<string> CarriedBy(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        List<string> carried = [];
        foreach (string file in Directory.EnumerateFiles(folder))
        {
            string name = Path.GetFileName(file);
            if (name == PackageManifest.FileName || Notes.Any(note => name.StartsWith(note, StringComparison.OrdinalIgnoreCase)))
            {
                carried.Add(name);
            }
        }

        foreach (string top in PackagePath.Folders.Append(PackagePath.Docs).Where(top => Directory.Exists(Path.Combine(folder, top))))
        {
            Walk(Path.Combine(folder, top), top);
        }

        void Walk(string at, string relative)
        {
            foreach (string file in Directory.EnumerateFiles(at).Where(file => !Path.GetFileName(file).StartsWith('.')))
            {
                carried.Add(relative + "/" + Path.GetFileName(file));
            }

            foreach (string inner in Directory.EnumerateDirectories(at).Where(inner => !Path.GetFileName(inner).StartsWith('.')))
            {
                Walk(inner, relative + "/" + Path.GetFileName(inner));
            }
        }

        carried.Sort(StringComparer.Ordinal);
        return carried;
    }

    /// <summary>The hashes of every file the package in <paramref name="folder"/> carries, as they are now.</summary>
    public static PackageFiles Of(string folder) =>
        new(CarriedBy(folder).ToDictionary(path => path, path => HashOf(Path.Combine(folder, path)), StringComparer.Ordinal));

    /// <summary>The SHA-256 of a file's bytes, in lowercase hexadecimal.</summary>
    public static string HashOf(string file)
    {
        using FileStream read = File.OpenRead(file);
        return HashOf(read);
    }

    /// <summary>The SHA-256 of what <paramref name="stream"/> holds, in lowercase hexadecimal.</summary>
    public static string HashOf(Stream stream) => Convert.ToHexStringLower(SHA256.HashData(stream));

    /// <summary>The hashes a game's copy of a package keeps of its original; null where it keeps none, or none that can be read.</summary>
    public static PackageFiles? Read(string folder)
    {
        string file = Path.Combine(folder, FileName);
        try
        {
            return File.Exists(file) ? Parse(File.ReadAllText(file)) : null;
        }
        catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The hashes <paramref name="json"/> keeps.</summary>
    /// <exception cref="FormatException">It is not what <see cref="ToJson"/> writes.</exception>
    public static PackageFiles Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument read = JsonDocument.Parse(json);
            if (!read.RootElement.TryGetProperty("files", out JsonElement files) || files.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("it holds no \"files\"");
            }

            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JsonProperty file in files.EnumerateObject())
            {
                if (file.Value.ValueKind != JsonValueKind.String || file.Value.GetString() is not { Length: 64 } hash || !hash.All(char.IsAsciiHexDigitLower))
                {
                    throw new FormatException($"the hash of {file.Name} is no SHA-256");
                }

                hashes[file.Name] = hash;
            }

            return new PackageFiles(hashes);
        }
        catch (JsonException error)
        {
            throw new FormatException($"it cannot be read: {error.Message}", error);
        }
    }

    /// <summary>The hashes as a package keeps them, a file a line.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssPackageFiles", 1);
            writer.WriteStartObject("files");
            foreach ((string path, string hash) in Hashes)
            {
                writer.WriteString(path, hash);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()).ReplaceLineEndings("\n") + "\n";
    }
}

/// <summary>What an archive of a package says it is: its manifest, the hashes of the files it holds, and who signed it.</summary>
/// <param name="Manifest">What its manifest says.</param>
/// <param name="Files">What it holds, each file's hash checked.</param>
/// <param name="Signature">Who signed it, checked.</param>
public sealed record PackageInArchive(PackageManifest Manifest, PackageFiles Files, PackageSignature Signature);

/// <summary>
/// A package as one file, <c>acme.physics-1.2.0.abypackage</c>: a zip of what it carries
/// (<see cref="PackageFiles"/>) and <see cref="PackageFiles.FileName"/>, every file's hash, which is
/// what Export writes, the registry keeps and a store will send, the website's with
/// <see cref="PackageSignature.FileName"/> added. Any zip tool opens it.
/// </summary>
public static class PackageArchive
{
    /// <summary>What an archive of a package is named with.</summary>
    public const string Extension = ".abypackage";

    /// <summary>What an archive of a package is called where it is given away: <c>acme.physics-1.2.0.abypackage</c>.</summary>
    public static string NameOf(string id, string version) => $"{id}-{version}{Extension}";

    /// <summary>Writes the package in <paramref name="folder"/> as an archive, and says the hashes it holds.</summary>
    /// <exception cref="InvalidOperationException">Its manifest cannot be read.</exception>
    public static PackageFiles Write(string folder, string archive)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(archive);

        try
        {
            _ = PackageManifest.Read(folder);
        }
        catch (FormatException unread)
        {
            throw new InvalidOperationException($"its {PackageManifest.FileName} cannot be read: {unread.Message}", unread);
        }

        PackageFiles files = PackageFiles.Of(folder);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(archive))!);
        string writing = archive + ".writing";
        using (var zip = ZipFile.Open(writing, ZipArchiveMode.Create))
        {
            foreach (string path in files.Hashes.Keys)
            {
                using Stream entry = Entry(zip, path).Open();
                using FileStream file = File.OpenRead(Path.Combine(folder, path));
                file.CopyTo(entry);
            }

            using var write = new StreamWriter(Entry(zip, PackageFiles.FileName).Open(), new UTF8Encoding(false));
            write.Write(files.ToJson());
        }

        File.Move(writing, archive, overwrite: true);
        return files;
    }

    /// <summary>
    /// When every file in an archive says it was written: zip's earliest time, the same for all, so that the
    /// same files make the same archive whenever they were last touched. Extract gives each the time it is
    /// written out.
    /// </summary>
    private static readonly DateTimeOffset Written = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>A file's entry in an archive being written, saying it was written at <see cref="Written"/>.</summary>
    private static ZipArchiveEntry Entry(ZipArchive zip, string path)
    {
        ZipArchiveEntry entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        entry.LastWriteTime = Written;
        return entry;
    }

    /// <summary>
    /// What the archive <paramref name="archive"/> holds, every file checked against the hash it gives:
    /// a manifest, a hash for each file and a file for each hash, each where a package keeps one, no
    /// path twice; and who signed it, a signature a trusted key does not verify refused.
    /// </summary>
    /// <param name="archive">The archive.</param>
    /// <param name="signers">The keys trusted; <see cref="PackageSigner.Trusted"/> where none are given.</param>
    /// <exception cref="FormatException">It is not an archive of a package, a file differs from its hash, or its signature is not what a trusted key signed, saying which.</exception>
    public static PackageInArchive Read(string archive, IReadOnlyList<PackageSigner>? signers = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(archive);

            // A path twice would let what is checked differ from what is written out, the later written over the former.
            if (zip.Entries.GroupBy(entry => entry.FullName, StringComparer.Ordinal).FirstOrDefault(named => named.Count() > 1) is { } twice)
            {
                throw new FormatException($"it holds {twice.Key} more than once");
            }

            ZipArchiveEntry hashed = zip.GetEntry(PackageFiles.FileName) ?? throw new FormatException($"it holds no {PackageFiles.FileName}");
            byte[] listed = PackageSignature.BytesOf(hashed);
            PackageSignature signature = PackageSignature.Check(listed, zip.GetEntry(PackageSignature.FileName) is { } signed ? PackageSignature.BytesOf(signed) : null, signers ?? PackageSigner.Trusted);
            PackageFiles files;
            using (var read = new StreamReader(new MemoryStream(listed)))
            {
                files = PackageFiles.Parse(read.ReadToEnd());
            }

            var held = new HashSet<string>(StringComparer.Ordinal);
            foreach (ZipArchiveEntry entry in zip.Entries.Where(entry => entry.FullName is not (PackageFiles.FileName or PackageSignature.FileName) && !entry.FullName.EndsWith('/')))
            {
                string path = entry.FullName;
                if (!PackagePath.IsCarried(path))
                {
                    throw new FormatException($"it holds {path}, which is nowhere a package keeps a file");
                }

                if (!files.Hashes.TryGetValue(path, out string? hash))
                {
                    throw new FormatException($"it holds {path}, which its hashes do not list");
                }

                using Stream bytes = entry.Open();
                if (PackageFiles.HashOf(bytes) != hash)
                {
                    throw new FormatException($"{path} is not the file its hash says");
                }

                held.Add(path);
            }

            if (files.Hashes.Keys.FirstOrDefault(path => !held.Contains(path)) is { } missing)
            {
                throw new FormatException($"it lists {missing}, which it does not hold");
            }

            ZipArchiveEntry manifest = zip.GetEntry(PackageManifest.FileName) ?? throw new FormatException($"it holds no {PackageManifest.FileName}");
            using var text = new StreamReader(manifest.Open());
            return new PackageInArchive(PackageManifest.Parse(text.ReadToEnd()), files, signature);
        }
        catch (Exception refused) when (refused is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new FormatException($"it cannot be read as an archive: {refused.Message}", refused);
        }
    }

    /// <summary>
    /// Writes what the archive holds into <paramref name="folder"/> as a game's copy of the package,
    /// having checked it, and the hashes of what it wrote beside it as <see cref="PackageFiles.FileName"/>;
    /// what it held, its files those it wrote. Its docs and its signature stay in the archive: nothing in
    /// a game uses the pictures its README shows, and a game's copy is its own to change.
    /// </summary>
    /// <param name="archive">The archive.</param>
    /// <param name="folder">Where its files go.</param>
    /// <param name="signers">The keys trusted; <see cref="PackageSigner.Trusted"/> where none are given.</param>
    /// <exception cref="FormatException">As <see cref="Read"/>.</exception>
    public static PackageInArchive Extract(string archive, string folder, IReadOnlyList<PackageSigner>? signers = null)
    {
        PackageInArchive read = Read(archive, signers);
        Directory.CreateDirectory(folder);
        using ZipArchive zip = ZipFile.OpenRead(archive);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(entry => entry.FullName is not (PackageSignature.FileName or PackageFiles.FileName) && !entry.FullName.EndsWith('/') && !PackagePath.IsDocs(entry.FullName)))
        {
            string to = Path.Combine(folder, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            entry.ExtractToFile(to, overwrite: true);

            // Written now, not when the archive was made: a file is known changed by its length and
            // when it was written, and two versions' files of one length can be made in one moment.
            File.SetLastWriteTimeUtc(to, DateTime.UtcNow);
        }

        PackageFiles written = read.Files.ForGame();
        File.WriteAllText(Path.Combine(folder, PackageFiles.FileName), written.ToJson(), new UTF8Encoding(false));
        return read with { Files = written };
    }

}

/// <summary>A version of a package the registry has: its archive, and what its manifest says.</summary>
/// <param name="Version">Its version.</param>
/// <param name="Archive">Its archive, whole.</param>
/// <param name="Manifest">What it says of itself.</param>
public sealed record RegisteredVersion(string Version, string Archive, PackageManifest Manifest);

/// <summary>A package the registry has, every version of it, oldest first.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Versions">Each version kept, oldest first.</param>
public sealed record RegisteredPackage(string Id, IReadOnlyList<RegisteredVersion> Versions)
{
    /// <summary>Its newest version.</summary>
    public RegisteredVersion Newest => Versions[^1];
}

/// <summary>
/// The registry: a folder of packages as their authors made them, every version an archive,
/// <c>acme.physics/1.2.0.abypackage</c>, which a game installs from, Export writes into, and a file
/// sent or downloaded is added to; never changed by a game's edits to its copy.
/// </summary>
/// <remarks>
/// Where it is is the editor's preference; <see cref="DefaultFolder"/> where it says none, one for
/// each person on the machine.
/// </remarks>
public sealed partial class PackageRegistry
{
    /// <summary>The registry at <paramref name="folder"/>, made where it is not there yet as anything is put into it.</summary>
    public PackageRegistry(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        Folder = Path.GetFullPath(folder);
    }

    /// <summary>
    /// Where the registry is where the editor's preferences name nowhere: the person's own local
    /// application data, <c>%LOCALAPPDATA%\AbyssEngine\Registry</c>, <c>~/.local/share/AbyssEngine/Registry</c>.
    /// </summary>
    public static string DefaultFolder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AbyssEngine", "Registry");

    /// <summary>Its folder, whole.</summary>
    public string Folder { get; }

    /// <summary>The keys whose signatures it trusts, checking every archive it adds or installs from: <see cref="PackageSigner.Trusted"/> unless others are given.</summary>
    public IReadOnlyList<PackageSigner> Signers { get; init; } = PackageSigner.Trusted;

    /// <summary>Where the registry keeps a version of a package.</summary>
    public string ArchiveOf(string id, string version) => Path.Combine(Folder, id, version + PackageArchive.Extension);

    /// <summary>
    /// Every package it has, in order of their ids, each version oldest first; an archive that cannot
    /// be read, or is not where its id and version say, is told to <paramref name="refused"/> and left out.
    /// </summary>
    public IReadOnlyList<RegisteredPackage> Packages(Action<string>? refused = null)
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        List<RegisteredPackage> packages = [];
        foreach (string folder in Directory.EnumerateDirectories(Folder).Order(StringComparer.Ordinal))
        {
            string id = Path.GetFileName(folder);
            List<RegisteredVersion> versions = [];
            foreach (string archive in Directory.EnumerateFiles(folder, "*" + PackageArchive.Extension))
            {
                try
                {
                    PackageManifest manifest = ManifestOf(archive);
                    if (manifest.Id != id || manifest.Version + PackageArchive.Extension != Path.GetFileName(archive))
                    {
                        refused?.Invoke($"{Path.GetRelativePath(Folder, archive)} is {manifest.Id} {manifest.Version}, and the registry keeps a version at {manifest.Id}/{manifest.Version}{PackageArchive.Extension}");
                        continue;
                    }

                    versions.Add(new RegisteredVersion(manifest.Version, archive, manifest));
                }
                catch (FormatException unread)
                {
                    refused?.Invoke($"{Path.GetRelativePath(Folder, archive)} cannot be read: {unread.Message}");
                }
            }

            if (versions.Count > 0)
            {
                packages.Add(new RegisteredPackage(id, [.. versions.OrderBy(version => PackageVersion.Parse(version.Version)!.Value)]));
            }
        }

        return packages;
    }

    /// <summary>A package the registry has, by its id; null where it has none of it.</summary>
    public RegisteredPackage? Find(string id) => Packages().FirstOrDefault(package => package.Id == id);

    /// <summary>
    /// Copies the archive <paramref name="archive"/> into the registry, having checked it is one, its
    /// files are as its hashes say and its signature, where a trusted key made it, is that key's; where
    /// it is now. One of a version the registry has already, holding the same files, is where it was:
    /// an archive made again of the same files, elsewhere or by another zip tool, is not the same bytes;
    /// unless only the one added is signed by a key it trusts, which then takes the kept one's place,
    /// as one that cannot be read is replaced.
    /// </summary>
    /// <exception cref="FormatException">It is not a package's archive, saying why.</exception>
    /// <exception cref="InvalidOperationException">The registry has that version holding other files.</exception>
    public string Add(string archive)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);

        PackageInArchive added = PackageArchive.Read(archive, Signers);
        PackageManifest manifest = added.Manifest;
        string to = ArchiveOf(manifest.Id, manifest.Version);
        if (File.Exists(to) && Kept(to) is { } kept)
        {
            if (!Same(kept.Files.Hashes, added.Files.Hashes))
            {
                throw new InvalidOperationException($"the registry has another {manifest.Id} {manifest.Version}; a version, once made, stays as it was made");
            }

            if (kept.Signature.IsTrusted || !added.Signature.IsTrusted)
            {
                return to;
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(archive, to + ".adding", overwrite: true);
        File.Move(to + ".adding", to, overwrite: true);
        return to;
    }

    /// <summary>What a version's archive in the registry holds, or null where it cannot be read, and is written over.</summary>
    private PackageInArchive? Kept(string archive)
    {
        try
        {
            return PackageArchive.Read(archive, Signers);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Whether two lists of a package's files hold the same paths with the same hashes.</summary>
    private static bool Same(IReadOnlyDictionary<string, string> kept, IReadOnlyDictionary<string, string> now) =>
        kept.Count == now.Count && now.All(file => kept.TryGetValue(file.Key, out string? hash) && hash == file.Value);

    /// <summary>
    /// Puts the package in <paramref name="folder"/> into the registry at its manifest's version, as an
    /// archive, where the registry has none of it or other files at that version: what the editor does
    /// with the engine's own packages, which change at one version during development. A person's
    /// version goes in by <see cref="Add"/> and never changes.
    /// </summary>
    /// <returns>Where its archive is, and whether it was written now.</returns>
    /// <exception cref="InvalidOperationException">Its manifest cannot be read, saying why.</exception>
    public (string Archive, bool Written) Offer(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        PackageManifest manifest = ReadManifest(folder);
        string to = ArchiveOf(manifest.Id, manifest.Version);
        if (File.Exists(to) && Kept(to) is { } kept && Same(kept.Files.Hashes, PackageFiles.Of(folder).Hashes))
        {
            return (to, false);
        }

        PackageArchive.Write(folder, to);
        return (to, true);
    }

    /// <summary>
    /// Writes the package in <paramref name="folder"/> into the registry as <paramref name="version"/>:
    /// its manifest given that version, its archive made, and the hashes of what it now is kept beside
    /// it as its original's; where the archive is.
    /// </summary>
    /// <exception cref="InvalidOperationException">The version is none, or the registry has it already, or the package cannot be written, saying why.</exception>
    public string Export(string folder, string version)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(version);

        if (!PackageManifest.IsVersion(version))
        {
            throw new InvalidOperationException($"'{version}' is no version: major.minor.patch, such as 1.2.0");
        }

        PackageManifest manifest = ReadManifest(folder);
        string to = ArchiveOf(manifest.Id, version);
        if (File.Exists(to))
        {
            throw new InvalidOperationException($"the registry has {manifest.Id} {version} already; a version, once made, stays as it was made, so give it another");
        }

        if (manifest.Version != version)
        {
            string file = Path.Combine(folder, PackageManifest.FileName);
            File.WriteAllText(file, VersionField().Replace(File.ReadAllText(file), match => $"{match.Groups["name"].Value}\"{version}\"", 1), new UTF8Encoding(false));
        }

        PackageFiles files = PackageArchive.Write(folder, to);
        File.WriteAllText(Path.Combine(folder, PackageFiles.FileName), files.ToJson(), new UTF8Encoding(false));
        return to;
    }

    /// <summary>
    /// Installs <paramref name="version"/> of the package <paramref name="id"/> into the game
    /// <paramref name="home"/>, as its folder in the game's <c>packages</c>, with every package it
    /// needs that the game has not, each the newest version the registry has that its range takes;
    /// the ids installed, those needed first. Nothing is installed where any of them cannot be.
    /// </summary>
    /// <exception cref="InvalidOperationException">It, or a package it needs, cannot be installed, saying why.</exception>
    public IReadOnlyList<string> Install(string id, string version, string home)
    {
        // What is to be installed, worked out whole before anything is.
        IReadOnlyList<RegisteredVersion> plan = PlanInstall(id, version, home);

        // Read before anything is written, so a list that cannot be read stops the install whole.
        var listed = new Dictionary<string, ListedPackage>(PackageList.ReadToChange(home), StringComparer.Ordinal);

        // Each written beside the game's packages first and moved into them whole, so the editor
        // never reads one half written.
        string packages = Path.Combine(home, GamePackages.FolderName);
        Directory.CreateDirectory(packages);
        foreach (RegisteredVersion package in plan)
        {
            string staging = Path.Combine(home, "obj", "installing", package.Manifest.Id);
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }

            try
            {
                PackageArchive.Extract(package.Archive, staging, Signers);
            }
            catch (FormatException unread)
            {
                throw new InvalidOperationException($"{package.Manifest.Id} {package.Version} cannot be installed: {unread.Message}", unread);
            }

            Directory.Move(staging, Path.Combine(packages, package.Manifest.Id));
            PackageFiles.Forget(Path.Combine(packages, package.Manifest.Id));
            listed[package.Manifest.Id] = new ListedPackage(package.Manifest.Id, package.Version, PackageList.SourceOf(package.Manifest.Id, registered: true));
        }

        PackageList.Write(home, listed.Values);
        return [.. plan.Select(package => package.Manifest.Id)];
    }

    /// <summary>
    /// What <see cref="Install"/> would install of the registry's for <paramref name="version"/> of the package
    /// <paramref name="id"/> in the game <paramref name="home"/>: it, and every package it needs that the game has
    /// not, each the newest version the registry has that its range takes; those needed first. Nothing is written.
    /// </summary>
    /// <exception cref="InvalidOperationException">It, or a package it needs, cannot be installed, saying why.</exception>
    public IReadOnlyList<RegisteredVersion> PlanInstall(string id, string version, string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(version);
        ArgumentException.ThrowIfNullOrEmpty(home);

        Dictionary<string, PackageManifest> installed = GamePackages.In(home).ToDictionary(package => package.Manifest.Id, package => package.Manifest, StringComparer.Ordinal);
        if (installed.ContainsKey(id))
        {
            throw new InvalidOperationException($"the game has {id} already");
        }

        List<RegisteredVersion> plan = [];
        Dictionary<string, RegisteredPackage> registered = Packages().ToDictionary(package => package.Id, StringComparer.Ordinal);
        void Need(string wanted, string? exact, string? range, string? by)
        {
            if (installed.TryGetValue(wanted, out PackageManifest? has))
            {
                if (range is not null && PackageVersion.Parse(has.Version) is { } at && !at.Satisfies(range))
                {
                    throw new InvalidOperationException($"{by} needs {wanted} {range}, and the game has {wanted} {has.Version}, which that does not take: update it first");
                }

                return;
            }

            if (plan.Any(planned => planned.Manifest.Id == wanted))
            {
                return;
            }

            RegisteredVersion chosen = registered.TryGetValue(wanted, out RegisteredPackage? package)
                && (exact is not null ? package.Versions.FirstOrDefault(found => found.Version == exact) : package.Versions.FirstOrDefault(found => found.Version == PackageVersion.Newest(package.Versions.Select(each => each.Version), range!))) is { } found
                    ? found
                    : throw new InvalidOperationException(by is null
                        ? $"the registry has no {wanted} {exact}"
                        : $"{by} needs {wanted} {range}, and the registry has no version of it that takes");

            foreach ((string needed, string within) in chosen.Manifest.Dependencies)
            {
                Need(needed, null, within, chosen.Manifest.Id);
            }

            plan.Add(chosen);
        }

        Need(id, version, null, null);
        return plan;
    }

    /// <summary>What an archive's manifest says, without checking its files.</summary>
    private static PackageManifest ManifestOf(string archive)
    {
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(archive);
            ZipArchiveEntry manifest = zip.GetEntry(PackageManifest.FileName) ?? throw new FormatException($"it holds no {PackageManifest.FileName}");
            using var text = new StreamReader(manifest.Open());
            return PackageManifest.Parse(text.ReadToEnd());
        }
        catch (Exception refused) when (refused is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new FormatException($"it cannot be read as an archive: {refused.Message}", refused);
        }
    }

    private static PackageManifest ReadManifest(string folder)
    {
        try
        {
            return PackageManifest.Read(folder);
        }
        catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"its {PackageManifest.FileName} cannot be read: {unread.Message}", unread);
        }
    }

    [GeneratedRegex("(?<name>\"version\"\\s*:\\s*)\"[^\"]*\"")]
    private static partial Regex VersionField();
}
