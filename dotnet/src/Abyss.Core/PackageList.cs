using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>Where a game's package came from, as its list keeps it (<see cref="PackageList"/>).</summary>
public enum PackageSource
{
    /// <summary>
    /// The Abyss Registry: one of the engine's own packages, its id under <c>abyss.</c>
    /// (<see cref="PackageList.EnginePrefix"/>), put back from a registry wherever its folder is missing.
    /// </summary>
    Abyss,

    /// <summary>
    /// The person's own: a registry's package that is not the engine's, one they exported from a game
    /// or added from a file, and once there are accounts one they bought or uploaded. Always kept in git.
    /// </summary>
    Assets,

    /// <summary>Made in this game with New Package, and in no registry of its own. Always kept in git.</summary>
    Project,
}

/// <summary>One package a game's list names: its id, the version the game has, where it came from, and the builds it goes into.</summary>
/// <param name="Id">The package's id: <c>abyss.physics3d</c>.</param>
/// <param name="Version">The version the game has: <c>0.9.0</c>.</param>
/// <param name="From">Where it came from.</param>
public sealed record ListedPackage(string Id, string Version, PackageSource From)
{
    /// <summary>
    /// The ids of the Build Profiles whose builds it goes into, of those of the platforms it is for; null
    /// for every one, those made later among them, which a package is in until the game says otherwise.
    /// </summary>
    public IReadOnlyList<string>? Profiles { get; init; }

    /// <summary>Whether a build of the profile <paramref name="profile"/> takes it, as far as the list says.</summary>
    public bool IsIn(string profile) => Profiles is null || Profiles.Contains(profile, StringComparer.Ordinal);
}

/// <summary>
/// The packages a game has, as <c>settings/packages.json</c> lists them: the version of each and where
/// it came from. Kept in git with the game, so a copy of it that is missing a package's folder (one
/// git leaves out, as it is as the registry has it) has that folder put back from the registry by every
/// build, the editor's as it opens among them (<c>dotnet/build/AbyssRestorePackages.cs</c>).
/// </summary>
/// <remarks>
/// <para>
/// Written as the Package Manager changes a game's packages (installing, updating, removing, making
/// and exporting one), and by nothing else. A package the game has in its folder and the list has
/// not, copied in by hand or the game older than the list, is listed by <see cref="ListUnlisted"/>.
/// </para>
/// <para>
/// A package goes into every build of the platforms it is for, unless its entry names the Build Profiles
/// it goes into (<see cref="ListedPackage.Profiles"/>), as a game sold in two stores of one platform
/// puts each store's package into its own profile's builds.
/// </para>
/// <code>
/// {
///   "abyssPackages": 1,
///   "packages": {
///     "abyss.physics3d": { "version": "0.9.0", "from": "abyss" },
///     "abyss.purchases.googleplay": { "version": "0.1.1", "from": "abyss", "profiles": ["android"] },
///     "acme.demo": { "version": "0.1.0", "from": "project" }
///   }
/// }
/// </code>
/// </remarks>
public static class PackageList
{
    /// <summary>The file, under <see cref="BuildSettings.FolderName"/>.</summary>
    public const string FileName = "packages.json";

    /// <summary>What it is called in a game's folder: <c>settings/packages.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>What the ids of the engine's own packages start with, and no other's may.</summary>
    public const string EnginePrefix = "abyss.";

    /// <summary>The version of the list's file this build writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The list's file in the game <paramref name="game"/>.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>Where a package not listed yet came from: the engine's by its id, the person's own where a registry has it, else made in the game.</summary>
    /// <param name="id">The package's id.</param>
    /// <param name="registered">Whether a registry has a version of it.</param>
    public static PackageSource SourceOf(string id, bool registered) =>
        id.StartsWith(EnginePrefix, StringComparison.Ordinal) ? PackageSource.Abyss
        : registered ? PackageSource.Assets
        : PackageSource.Project;

    /// <summary>The game's list, by id; empty where it has none.</summary>
    /// <exception cref="FormatException">The file is not a list this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static IReadOnlyDictionary<string, ListedPackage> Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        var listed = new SortedDictionary<string, ListedPackage>(StringComparer.Ordinal);
        string file = FileIn(game);
        if (!File.Exists(file))
        {
            return listed;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("abyssPackages", out JsonElement version) || !version.TryGetInt32(out int number) || number < 1)
            {
                throw new FormatException($"{PathName} does not say which version of a package list it is (\"abyssPackages\")");
            }

            if (number > CurrentVersion)
            {
                throw new FormatException($"{PathName} is a package list of version {number}, which a later editor wrote; this one reads {CurrentVersion}");
            }

            if (!root.TryGetProperty("packages", out JsonElement packages) || packages.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"{PathName} has no \"packages\" object");
            }

            foreach (JsonProperty package in packages.EnumerateObject())
            {
                if (!PackagePath.IsId(package.Name))
                {
                    throw new FormatException($"{PathName} lists \"{package.Name}\", which is not a package's id");
                }

                string? at = package.Value.ValueKind == JsonValueKind.Object && package.Value.TryGetProperty("version", out JsonElement named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null;
                if (!PackageManifest.IsVersion(at))
                {
                    throw new FormatException($"{PathName} gives {package.Name} no version it can be put back at");
                }

                string? from = package.Value.TryGetProperty("from", out JsonElement source) && source.ValueKind == JsonValueKind.String ? source.GetString() : null;
                PackageSource kind = from switch
                {
                    "abyss" => PackageSource.Abyss,
                    "assets" => PackageSource.Assets,
                    "project" => PackageSource.Project,
                    _ => throw new FormatException($"{PathName} says {package.Name} came from \"{from}\", which is none of abyss, assets and project"),
                };

                List<string>? profiles = null;
                if (package.Value.TryGetProperty("profiles", out JsonElement into) && into.ValueKind != JsonValueKind.Null)
                {
                    profiles = into.ValueKind == JsonValueKind.Array
                        ? [.. into.EnumerateArray().Select(profile => profile.ValueKind == JsonValueKind.String ? profile.GetString() : null).OfType<string>()]
                        : throw new FormatException($"{PathName} gives {package.Name} profiles that are not a list of their ids");
                    if (profiles.Find(profile => !BuildProfile.IsId(profile)) is { } wrong)
                    {
                        throw new FormatException($"{PathName} puts {package.Name} into a profile '{wrong}', which is no profile's id");
                    }
                }

                listed[package.Name] = new ListedPackage(package.Name, at!, kind) { Profiles = profiles };
            }
        }
        catch (JsonException unread)
        {
            throw new FormatException($"{PathName} is not JSON: {unread.Message}", unread);
        }

        return listed;
    }

    /// <summary>
    /// The list, read before a change to the game's packages is made, so one that cannot be read
    /// stops the change before anything of it is done.
    /// </summary>
    /// <exception cref="InvalidOperationException">The list cannot be read, saying why.</exception>
    internal static IReadOnlyDictionary<string, ListedPackage> ReadToChange(string game)
    {
        try
        {
            return Read(game);
        }
        catch (FormatException unread)
        {
            throw new InvalidOperationException($"{unread.Message}; mend it, or delete it to have the editor list the packages the game has", unread);
        }
    }

    /// <summary>Writes the game's list whole, by id, the folder made where it has none.</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    public static void Write(string game, IEnumerable<ListedPackage> packages)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);
        ArgumentNullException.ThrowIfNull(packages);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssPackages", CurrentVersion);
            writer.WriteStartObject("packages");
            foreach (ListedPackage package in packages.OrderBy(package => package.Id, StringComparer.Ordinal))
            {
                writer.WriteStartObject(package.Id);
                writer.WriteString("version", package.Version);
                writer.WriteString("from", NameOf(package.From));
                if (package.Profiles is { } profiles)
                {
                    writer.WriteStartArray("profiles");
                    foreach (string profile in profiles)
                    {
                        writer.WriteStringValue(profile);
                    }

                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        File.WriteAllText(file, Encoding.UTF8.GetString(buffer.ToArray()) + "\n");
    }

    /// <summary>
    /// Lists one package at <paramref name="version"/>, as having come from <paramref name="from"/>, in place of
    /// what the list said of it, but for the builds it goes into, which an update keeps.
    /// </summary>
    /// <exception cref="FormatException">As <see cref="Read"/>.</exception>
    public static void Note(string game, string id, string version, PackageSource from)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(version);

        var listed = new Dictionary<string, ListedPackage>(Read(game), StringComparer.Ordinal);
        listed[id] = new ListedPackage(id, version, from) { Profiles = listed.GetValueOrDefault(id)?.Profiles };
        Write(game, listed.Values);
    }

    /// <summary>
    /// Says which Build Profiles' builds a listed package goes into, by their ids, or null for every one;
    /// nothing where it is not listed.
    /// </summary>
    /// <exception cref="FormatException">As <see cref="Read"/>.</exception>
    public static void PutInto(string game, string id, IReadOnlyList<string>? profiles)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        var listed = new Dictionary<string, ListedPackage>(Read(game), StringComparer.Ordinal);
        if (listed.TryGetValue(id, out ListedPackage? package))
        {
            listed[id] = package with { Profiles = profiles is null ? null : [.. profiles.Distinct(StringComparer.Ordinal)] };
            Write(game, listed.Values);
        }
    }

    /// <summary>
    /// Follows a Build Profile's id changing from <paramref name="was"/> to <paramref name="now"/>, or the profile
    /// deleted where <paramref name="now"/> is null: each package put into it is put into it by its new id, or
    /// no longer. Nothing is written where no package names it.
    /// </summary>
    /// <exception cref="FormatException">As <see cref="Read"/>.</exception>
    public static void RenameProfile(string game, string was, string? now)
    {
        ArgumentException.ThrowIfNullOrEmpty(was);

        IReadOnlyDictionary<string, ListedPackage> read = Read(game);
        if (!read.Values.Any(package => package.Profiles?.Contains(was, StringComparer.Ordinal) == true))
        {
            return;
        }

        Write(game, read.Values.Select(package => package.Profiles?.Contains(was, StringComparer.Ordinal) == true
            ? package with { Profiles = [.. package.Profiles.SelectMany(profile => profile == was ? now is null ? [] : (string[])[now] : [profile]).Distinct(StringComparer.Ordinal)] }
            : package));
    }

    /// <summary>Takes one package off the list; nothing where it is not on it, or there is no list.</summary>
    /// <exception cref="FormatException">As <see cref="Read"/>.</exception>
    public static void Forget(string game, string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);

        var listed = new Dictionary<string, ListedPackage>(Read(game), StringComparer.Ordinal);
        if (listed.Remove(id))
        {
            Write(game, listed.Values);
        }
    }

    /// <summary>
    /// Lists each package the game has in its <c>packages</c> folder that its list has not - copied in
    /// by hand, or every one of a game older than the list - at the version it is, where it came from
    /// worked out (<see cref="SourceOf"/>); none already listed is changed. Those it listed.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="registered">Whether a registry has a version of the package with an id.</param>
    /// <exception cref="FormatException">As <see cref="Read"/>.</exception>
    public static IReadOnlyList<ListedPackage> ListUnlisted(string game, Func<string, bool> registered)
    {
        ArgumentNullException.ThrowIfNull(registered);

        var listed = new Dictionary<string, ListedPackage>(Read(game), StringComparer.Ordinal);
        List<ListedPackage> added = [];
        foreach (InstalledPackage package in GamePackages.In(game).Where(package => !listed.ContainsKey(package.Manifest.Id)))
        {
            var noted = new ListedPackage(package.Manifest.Id, package.Manifest.Version, SourceOf(package.Manifest.Id, registered(package.Manifest.Id)));
            listed[noted.Id] = noted;
            added.Add(noted);
        }

        if (added.Count > 0)
        {
            Write(game, listed.Values);
        }

        return added;
    }

    /// <summary>What <paramref name="from"/> is written as.</summary>
    public static string NameOf(PackageSource from) => from switch
    {
        PackageSource.Abyss => "abyss",
        PackageSource.Assets => "assets",
        _ => "project",
    };
}
