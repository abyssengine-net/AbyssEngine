using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Abyss.Core;

/// <summary>Which part of a version <see cref="PackageVersion.Next"/> raises.</summary>
public enum PackageBump
{
    /// <summary>A fix: <c>1.2.0</c> to <c>1.2.1</c>.</summary>
    Patch,

    /// <summary>Something added: <c>1.2.0</c> to <c>1.3.0</c>.</summary>
    Minor,

    /// <summary>Something that breaks what used it: <c>1.2.0</c> to <c>2.0.0</c>.</summary>
    Major,
}

/// <summary>
/// A package's version, <c>major.minor.patch</c> with a pre-release after <c>-</c> if it is one, as
/// its manifest gives it (<see cref="PackageManifest.IsVersion"/>), compared as semantic versions are,
/// and the ranges a package's dependencies are given in: <c>^1.2.0</c>, <c>~1.2.0</c>, <c>1.2.0</c>.
/// </summary>
/// <param name="Major">What changes where it breaks what used it.</param>
/// <param name="Minor">What changes where something is added.</param>
/// <param name="Patch">What changes for a fix.</param>
/// <param name="PreRelease">What it is before its release, <c>beta.1</c>; null for a release.</param>
public readonly record struct PackageVersion(int Major, int Minor, int Patch, string? PreRelease = null) : IComparable<PackageVersion>
{
    /// <summary>A version as its manifest writes it, build metadata left out; null where it is none.</summary>
    public static PackageVersion? Parse(string? text)
    {
        if (!PackageManifest.IsVersion(text))
        {
            return null;
        }

        string[] parts = text!.Split('+', 2)[0].Split('-', 2);
        string[] numbers = parts[0].Split('.');
        return int.TryParse(numbers[0], out int major) && int.TryParse(numbers[1], out int minor) && int.TryParse(numbers[2], out int patch)
            ? new PackageVersion(major, minor, patch, parts.Length == 2 ? parts[1] : null)
            : null;
    }

    /// <summary>The version after this one, raised as <paramref name="bump"/> says, the parts after it zero.</summary>
    public PackageVersion Next(PackageBump bump) => bump switch
    {
        PackageBump.Major => new PackageVersion(Major + 1, 0, 0),
        PackageBump.Minor => new PackageVersion(Major, Minor + 1, 0),
        _ => PreRelease is null ? new PackageVersion(Major, Minor, Patch + 1) : new PackageVersion(Major, Minor, Patch),
    };

    /// <inheritdoc/>
    public int CompareTo(PackageVersion other)
    {
        int numbers = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (numbers != 0)
        {
            return numbers;
        }

        // A pre-release comes before its release; two, word by word, numbers before words.
        if (PreRelease is null || other.PreRelease is null)
        {
            return (PreRelease is null ? 1 : 0) - (other.PreRelease is null ? 1 : 0);
        }

        string[] mine = PreRelease.Split('.');
        string[] theirs = other.PreRelease.Split('.');
        for (int at = 0; at < Math.Min(mine.Length, theirs.Length); at++)
        {
            bool number = int.TryParse(mine[at], out int a);
            bool other_ = int.TryParse(theirs[at], out int b);
            int word = number && other_ ? a.CompareTo(b) : number ? -1 : other_ ? 1 : string.CompareOrdinal(mine[at], theirs[at]);
            if (word != 0)
            {
                return word;
            }
        }

        return mine.Length.CompareTo(theirs.Length);
    }

    /// <summary>
    /// Whether this version is one <paramref name="range"/> takes: <c>^1.2.0</c> any from it to the
    /// next major — or, below 1, to the next minor, <c>^0.2.0</c> up to <c>0.3.0</c> — <c>~1.2.0</c>
    /// any from it to the next minor, and <c>1.2.0</c> it alone; a part left out is zero,
    /// <c>^1.0</c>. A pre-release only where the range names one of the same three numbers.
    /// </summary>
    public bool Satisfies(string range)
    {
        ArgumentNullException.ThrowIfNull(range);
        if (Range.Parse(range) is not { } read)
        {
            return false;
        }

        if (PreRelease is not null && ((Major, Minor, Patch) != (read.Low.Major, read.Low.Minor, read.Low.Patch) || read.Low.PreRelease is null))
        {
            return false;
        }

        return CompareTo(read.Low) >= 0 && (read.High is not { } high ? CompareTo(read.Low) == 0 : CompareTo(high) < 0);
    }

    /// <summary>Whether <paramref name="range"/> is a range a dependency may be given in.</summary>
    public static bool IsRange(string? range) => range is not null && Range.Parse(range) is not null;

    /// <summary>The newest of <paramref name="versions"/> that <paramref name="range"/> takes; null where none does.</summary>
    public static string? Newest(IEnumerable<string> versions, string range)
    {
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(range);
        return versions
            .Select(text => (Text: text, Version: Parse(text)))
            .Where(found => found.Version is { } version && version.Satisfies(range))
            .OrderByDescending(found => found.Version!.Value)
            .Select(found => found.Text)
            .FirstOrDefault();
    }

    /// <inheritdoc/>
    public override string ToString() => PreRelease is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{PreRelease}";

    /// <summary>A range read: the lowest version it takes, and the first it does not; no high for one version alone.</summary>
    private readonly record struct Range(PackageVersion Low, PackageVersion? High)
    {
        internal static Range? Parse(string text)
        {
            string range = text.Trim();
            char kind = range.Length > 0 && range[0] is '^' or '~' ? range[0] : '=';
            string rest = kind == '=' ? range : range[1..];
            string[] parts = rest.Split('-', 2);
            string[] numbers = parts[0].Split('.');
            if (numbers.Length is < 1 or > 3 || numbers.Any(number => number.Length == 0 || !number.All(char.IsAsciiDigit)) || (kind == '=' && numbers.Length != 3))
            {
                return null;
            }

            if (parts.Length == 2 && (parts[1].Length == 0 || !parts[1].Split('.').All(word => word.Length > 0 && word.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))))
            {
                return null;
            }

            int major = int.Parse(numbers[0], System.Globalization.CultureInfo.InvariantCulture);
            int minor = numbers.Length > 1 ? int.Parse(numbers[1], System.Globalization.CultureInfo.InvariantCulture) : 0;
            int patch = numbers.Length > 2 ? int.Parse(numbers[2], System.Globalization.CultureInfo.InvariantCulture) : 0;
            var low = new PackageVersion(major, minor, patch, parts.Length == 2 ? parts[1] : null);
            PackageVersion? high = kind switch
            {
                '^' when major > 0 || numbers.Length == 1 => new PackageVersion(major + 1, 0, 0),
                '^' when minor > 0 || numbers.Length == 2 => new PackageVersion(0, minor + 1, 0),
                '^' => new PackageVersion(0, 0, patch + 1),
                '~' when numbers.Length == 1 => new PackageVersion(major + 1, 0, 0),
                '~' => new PackageVersion(major, minor + 1, 0),
                _ => null,
            };
            return new Range(low, high);
        }
    }
}

/// <summary>
/// Every file a package carries, each by its path in the package, <c>assets/models/rock.glb</c>, and
/// the SHA-256 of its bytes: what an archive of it holds, checked as it is read, and what a game's copy
/// of it keeps of its original as <see cref="FileName"/>, so what was changed there is known without
/// the registry.
/// </summary>
/// <remarks>
/// <b>What a package carries</b> is its manifest, its notes — a README, a CHANGELOG, a LICENSE — and
/// its <c>assets</c>, <c>shaders</c>, <c>scripts</c>, <c>rust</c> and <c>native</c>, every file in
/// them with its sidecar; not a file or folder whose name starts with a dot, nor anything else
/// beside them.
/// </remarks>
public sealed partial class PackageFiles
{
    /// <summary>What a package's hashes are kept as, beside its manifest.</summary>
    public const string FileName = "package.files.json";

    /// <summary>
    /// The folders of a package that it carries whole: its Rust a crate in <see cref="Rust"/>, as
    /// source, its native libraries built for each platform in <see cref="Native"/>, and its scripts
    /// for a web game's page in <see cref="Web"/>.
    /// </summary>
    public static readonly IReadOnlyList<string> Folders = ["assets", "shaders", "scripts", Rust, Native, Web];

    /// <summary>
    /// The folder of a package's scripts for a web game's page, which its <c>[JSImport]</c> methods
    /// call: a web build puts them in packages/&lt;id&gt; beside the page, apart from the game's own.
    /// </summary>
    public const string Web = "web";

    /// <summary>The folder of a package's Rust, a crate, which the game's build links into the game's library.</summary>
    public const string Rust = "rust";

    /// <summary>
    /// The folder of a package's native libraries, a folder each by the runtime they are built for —
    /// <c>native/win-x64/box2d.dll</c>, <c>native/linux-x64/libbox2d.so</c> — which the game's build
    /// puts beside the game for the machine's own, and its C# calls by name; with the licenses of
    /// what they are built from, anywhere in it, which a built game's notices carry.
    /// </summary>
    public const string Native = "native";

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

        foreach (string top in Folders.Where(top => Directory.Exists(Path.Combine(folder, top))))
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

/// <summary>What an archive of a package says it is: its manifest, and the hashes of the files it holds.</summary>
/// <param name="Manifest">What its manifest says.</param>
/// <param name="Files">What it holds, each file's hash checked.</param>
public sealed record PackageInArchive(PackageManifest Manifest, PackageFiles Files);

/// <summary>
/// A package as one file, <c>acme.physics-1.2.0.abypackage</c>: a zip of what it carries
/// (<see cref="PackageFiles"/>) and <see cref="PackageFiles.FileName"/>, every file's hash, which is
/// what Export writes, the registry keeps and a store will send. Any zip tool opens it.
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
                zip.CreateEntryFromFile(Path.Combine(folder, path), path, CompressionLevel.Optimal);
            }

            ZipArchiveEntry hashes = zip.CreateEntry(PackageFiles.FileName, CompressionLevel.Optimal);
            using var write = new StreamWriter(hashes.Open(), new UTF8Encoding(false));
            write.Write(files.ToJson());
        }

        File.Move(writing, archive, overwrite: true);
        return files;
    }

    /// <summary>
    /// What the archive <paramref name="archive"/> holds, every file checked against the hash it gives:
    /// a manifest, a hash for each file and a file for each hash, each where a package keeps one.
    /// </summary>
    /// <exception cref="FormatException">It is not an archive of a package, or a file differs from its hash, saying which.</exception>
    public static PackageInArchive Read(string archive)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(archive);
            ZipArchiveEntry hashed = zip.GetEntry(PackageFiles.FileName) ?? throw new FormatException($"it holds no {PackageFiles.FileName}");
            PackageFiles files;
            using (var read = new StreamReader(hashed.Open()))
            {
                files = PackageFiles.Parse(read.ReadToEnd());
            }

            var held = new HashSet<string>(StringComparer.Ordinal);
            foreach (ZipArchiveEntry entry in zip.Entries.Where(entry => entry.FullName != PackageFiles.FileName && !entry.FullName.EndsWith('/')))
            {
                string path = entry.FullName;
                if (!IsCarried(path))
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
            return new PackageInArchive(PackageManifest.Parse(text.ReadToEnd()), files);
        }
        catch (Exception refused) when (refused is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new FormatException($"it cannot be read as an archive: {refused.Message}", refused);
        }
    }

    /// <summary>
    /// Writes what the archive holds into <paramref name="folder"/>, its hashes beside it as
    /// <see cref="PackageFiles.FileName"/>, having checked them; what it held.
    /// </summary>
    /// <exception cref="FormatException">As <see cref="Read"/>.</exception>
    public static PackageInArchive Extract(string archive, string folder)
    {
        PackageInArchive read = Read(archive);
        Directory.CreateDirectory(folder);
        using ZipArchive zip = ZipFile.OpenRead(archive);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(entry => !entry.FullName.EndsWith('/')))
        {
            string to = Path.Combine(folder, entry.FullName.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            entry.ExtractToFile(to, overwrite: true);

            // Written now, not when the archive was made: a file is known changed by its length and
            // when it was written, and two versions' files of one length can be made in one moment.
            File.SetLastWriteTimeUtc(to, DateTime.UtcNow);
        }

        return read;
    }

    /// <summary>Whether a path is one a package keeps a file at: its manifest or a note at its top, or inside one of its folders, with nothing that leaves it.</summary>
    internal static bool IsCarried(string path)
    {
        string[] parts = path.Split('/');
        if (parts.Any(part => part.Length == 0 || part is "." or ".." || part.StartsWith('.')) || path.Contains('\\', StringComparison.Ordinal) || Path.IsPathRooted(path))
        {
            return false;
        }

        return parts.Length == 1
            ? parts[0] == PackageManifest.FileName || new[] { "README", "CHANGELOG", "LICENSE", "LICENCE" }.Any(note => parts[0].StartsWith(note, StringComparison.OrdinalIgnoreCase))
            : PackageFiles.Folders.Contains(parts[0], StringComparer.Ordinal);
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
    /// Copies the archive <paramref name="archive"/> into the registry, having checked it is one and
    /// its files are as its hashes say; where it is now. One the registry has already, the same file,
    /// is where it was.
    /// </summary>
    /// <exception cref="FormatException">It is not a package's archive, saying why.</exception>
    /// <exception cref="InvalidOperationException">The registry has another file of that version.</exception>
    public string Add(string archive)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);

        PackageManifest manifest = PackageArchive.Read(archive).Manifest;
        string to = ArchiveOf(manifest.Id, manifest.Version);
        if (File.Exists(to))
        {
            if (PackageFiles.HashOf(to) == PackageFiles.HashOf(archive))
            {
                return to;
            }

            throw new InvalidOperationException($"the registry has another {manifest.Id} {manifest.Version}; a version, once made, stays as it was made");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(archive, to + ".adding", overwrite: true);
        File.Move(to + ".adding", to);
        return to;
    }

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
        if (File.Exists(to))
        {
            try
            {
                IReadOnlyDictionary<string, string> kept = PackageArchive.Read(to).Files.Hashes;
                IReadOnlyDictionary<string, string> now = PackageFiles.Of(folder).Hashes;
                if (kept.Count == now.Count && now.All(file => kept.TryGetValue(file.Key, out string? hash) && hash == file.Value))
                {
                    return (to, false);
                }
            }
            catch (FormatException)
            {
                // An archive that cannot be read is written over, as one of other files is.
            }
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
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(version);
        ArgumentException.ThrowIfNullOrEmpty(home);

        Dictionary<string, PackageManifest> installed = GamePackages.In(home).ToDictionary(package => package.Manifest.Id, package => package.Manifest, StringComparer.Ordinal);
        if (installed.ContainsKey(id))
        {
            throw new InvalidOperationException($"the game has {id} already");
        }

        // What is to be installed, worked out whole before anything is.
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
                PackageArchive.Extract(package.Archive, staging);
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
