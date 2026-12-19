using System.IO.Compression;
using Abyss.Core;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels;

/// <summary>A package as Window > Package Manager lists it.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">What a person reads it as.</param>
/// <param name="Version">Its version: the game's, or the registry's newest.</param>
/// <param name="Newer">A newer version the registry has of one the game has; null for none.</param>
/// <param name="Installed">Whether the game has it.</param>
/// <param name="Changed">Whether the game's copy differs from what it was installed as.</param>
/// <param name="Has">In a registry's list, the version the game has of it; null where it has none.</param>
/// <param name="Online">Whether the registry has none of it yet, and it is the website's, the account's own: got from there.</param>
public sealed record PackageRow(string Id, string Name, string Version, string? Newer, bool Installed, bool Changed = false, string? Has = null, bool Online = false);

/// <summary>Where Window > Package Manager lists packages from: its column of sources.</summary>
public enum PackageView
{
    /// <summary>The game's packages, by where each came from, and those its list names that it is missing.</summary>
    InProject,

    /// <summary>The game's packages that the registry has a newer version of.</summary>
    Updates,

    /// <summary>Every package of the engine's the registry has, each the game has marked.</summary>
    AbyssRegistry,

    /// <summary>Every other package the registry has, and every one the account owns on the website, each the game has marked.</summary>
    MyAssets,

    /// <summary>The Abyss Engine website's packages, searched, got from there into the registry and the game.</summary>
    Store,
}

/// <summary>The game's packages from one source, as In Project groups them.</summary>
/// <param name="Heading">The source: Abyss Registry, My Assets, Made Here.</param>
/// <param name="Rows">Its packages.</param>
public sealed record PackageGroup(string Heading, IReadOnlyList<PackageRow> Rows);

/// <summary>A package another needs, as its details list it.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Range">The versions that will do.</param>
/// <param name="Installed">The version the game has; null where it has none.</param>
/// <param name="Fits">Whether the game's takes the range.</param>
public sealed record PackageNeed(string Id, string Range, string? Installed, bool Fits);

/// <summary>
/// Window > Package Manager: the game's packages and the registry's, a package picked shown with what its
/// manifest says; a registry's package installed, with what it needs; a game's package exported into
/// the registry as a version, or removed, with what uses it said first; a new package made; and a
/// package's file added to the registry.
/// </summary>
/// <remarks>
/// What is listed is read as the window is opened and after each change, not each frame: the
/// registry is a folder of archives. Each change says what it did, or why it did not, in
/// <see cref="Note"/>, and in the log.
/// </remarks>
public sealed class PackagesViewModel
{
    private const string Source = "packages";

    private readonly Func<PackageRegistry> _registry;
    private readonly ProjectViewModel _project;
    private IReadOnlyList<RegisteredPackage> _registered = [];

    /// <summary>
    /// The window, on the registry <paramref name="registry"/> gives each time it is read and the game
    /// <paramref name="project"/> has open; its Store browsed as the sign-in <paramref name="account"/> gives, or
    /// signed out where none does.
    /// </summary>
    public PackagesViewModel(Func<PackageRegistry> registry, ProjectViewModel project, Func<AccountViewModel>? account = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(project);
        _registry = registry;
        _project = project;
        AccountViewModel? signedOut = null;
        Store = new StoreViewModel(
            account ?? (() => signedOut ??= new AccountViewModel(AbyssSite.FromEnvironment(), SecretStores.ForThisComputer(), "Computer")),
            registry,
            () => _registered,
            Install,
            id => Installed.FirstOrDefault(row => row.Id == id)?.Version);
    }

    /// <summary>Window > Package Manager's Store: the website's packages; see <see cref="StoreViewModel"/>.</summary>
    public StoreViewModel Store { get; }

    /// <summary>The game's packages, by id.</summary>
    public IReadOnlyList<PackageRow> Installed { get; private set; } = [];

    /// <summary>The registry's packages the game has not, by id, each at its newest.</summary>
    public IReadOnlyList<PackageRow> Available { get; private set; } = [];

    /// <summary>Which source the window lists packages from; another one leaves what My Assets picked of the website.</summary>
    public PackageView View
    {
        get => _view;
        set
        {
            if (value != _view)
            {
                _view = value;
                PickedOnline = null;
            }
        }
    }

    private PackageView _view = PackageView.InProject;

    /// <summary>
    /// The game's packages by where each came from, as <c>settings/packages.json</c> says, or as it
    /// would where it does not list one: the engine's, the person's own, then those made here; a
    /// source the game has none from left out.
    /// </summary>
    public IReadOnlyList<PackageGroup> Groups
    {
        get
        {
            var registered = _registered.Select(package => package.Id).ToHashSet(StringComparer.Ordinal);
            PackageSource SourceOf(PackageRow row) =>
                _listed.TryGetValue(row.Id, out ListedPackage? listed) ? listed.From : PackageList.SourceOf(row.Id, registered.Contains(row.Id));

            (string Heading, PackageSource From)[] sources = [("Abyss Registry", PackageSource.Abyss), ("My Assets", PackageSource.Assets), ("Made Here", PackageSource.Project)];
            PackageRow[] shown = [.. Game.Where(Matches)];
            return [.. sources
                .Select(source => new PackageGroup(source.Heading, [.. shown.Where(row => SourceOf(row) == source.From)]))
                .Where(group => group.Rows.Count > 0)];
        }
    }

    /// <summary>The game's packages the registry or the website has a newer version of, as the search finds them.</summary>
    public IReadOnlyList<PackageRow> Updates => [.. Game.Where(row => row.Newer is not null && Matches(row))];

    /// <summary>The game's packages, each a newer version the website lists said where the registry has none as new.</summary>
    private IEnumerable<PackageRow> Game => Installed.Select(row =>
        Store.LatestOf(row.Id) is { } online && Newer(online, row.Newer ?? row.Version) ? row with { Newer = online } : row);

    /// <summary>Whether <paramref name="version"/> comes after <paramref name="than"/>.</summary>
    private static bool Newer(string version, string than) =>
        PackageVersion.Parse(version) is { } at && PackageVersion.Parse(than) is { } other && at.CompareTo(other) > 0;

    /// <summary>What is typed to search the game's and the registry's packages for, by name, id and keywords; empty for every one.</summary>
    public string Search { get; set; } = string.Empty;

    /// <summary>Whether a search is typed, which lists only what it finds.</summary>
    public bool Searching => Search.Trim().Length > 0;

    /// <summary>Whether a row is one the search finds: each of its words in the package's name, id or keywords.</summary>
    private bool Matches(PackageRow row)
    {
        string[] words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            return true;
        }

        IReadOnlyList<string> keywords = ManifestOf(row.Id)?.Keywords ?? [];
        return words.All(word =>
            row.Name.Contains(word, StringComparison.OrdinalIgnoreCase)
            || row.Id.Contains(word, StringComparison.OrdinalIgnoreCase)
            || keywords.Any(keyword => keyword.Contains(word, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>A package's manifest: the game's copy's, or the registry's newest; null for one neither has.</summary>
    private PackageManifest? ManifestOf(string id) =>
        _project.Packages.FirstOrDefault(package => package.Manifest.Id == id)?.Manifest
        ?? _registered.FirstOrDefault(package => package.Id == id)?.Newest.Manifest;

    /// <summary>Every package of the engine's the registry has, at its newest, each the game has marked with the version it has.</summary>
    public IReadOnlyList<PackageRow> AbyssRegistry => Catalog(engine: true);

    /// <summary>
    /// Every other package the registry has, the person's own, at its newest, and every one the account owns on the
    /// website that the registry has none of yet, each the game has marked with the version it has.
    /// </summary>
    public IReadOnlyList<PackageRow> MyAssets
    {
        get
        {
            PackageRow[] kept = Catalog(engine: false);
            var has = Installed.ToDictionary(row => row.Id, row => row.Version, StringComparer.Ordinal);
            var registered = _registered.Select(package => package.Id).ToHashSet(StringComparer.Ordinal);
            IEnumerable<PackageRow> online = Store.Assets
                .Where(asset => !registered.Contains(asset.Id) && !asset.ByEngine && asset.LatestVersion is not null)
                .Select(asset => new PackageRow(asset.Id, asset.Name, asset.LatestVersion!, null, has.ContainsKey(asset.Id), Has: has.GetValueOrDefault(asset.Id), Online: true))
                .Where(Matches);
            return [.. kept.Concat(online).OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>The registry's packages that are the engine's, or not, as rows.</summary>
    private PackageRow[] Catalog(bool engine)
    {
        var has = Installed.ToDictionary(row => row.Id, row => row.Version, StringComparer.Ordinal);
        return [.. _registered
            .Where(package => package.Id.StartsWith(PackageList.EnginePrefix, StringComparison.Ordinal) == engine)
            .Select(package => new PackageRow(
                package.Id,
                package.Newest.Manifest.DisplayName,
                package.Newest.Version,
                null,
                has.ContainsKey(package.Id),
                Has: has.GetValueOrDefault(package.Id)))
            .Where(Matches)];
    }

    /// <summary>Where the registry is.</summary>
    public string RegistryFolder => _registry().Folder;

    /// <summary>The package picked, by id; null for none.</summary>
    public string? Picked
    {
        get => _picked;
        set
        {
            _picked = value;
            PickedChanges = ChangesOf(value);
            _pickedSignature = SignatureOf(value);
            PickedReadme = ReadmeOf(value);
            if (value is not null)
            {
                PickedOnline = null;
            }
        }
    }

    /// <summary>
    /// The package picked of those the account owns on the website that the registry has none of, by id, shown as
    /// the Store shows it; null where none is.
    /// </summary>
    public string? PickedOnline { get; private set; }

    /// <summary>Raised with a page a package's README links to, to open in the browser.</summary>
    public event Action<Uri>? Browse;

    /// <summary>Opens a page a package's README links to in the browser: a web or mail address, and nothing else.</summary>
    public void Visit(Uri page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.Scheme is "http" or "https" or "mailto")
        {
            Browse?.Invoke(page);
        }
    }

    /// <summary>Picks one of My Assets the registry has none of yet: shown, and got, as the Store shows and gets it.</summary>
    public void PickOnline(string id)
    {
        Picked = null;
        PickedOnline = id;
        Store.Picked = id;
    }

    /// <summary>
    /// Asks the website, in the background, what it has of the game's packages, for Updates, and what the account
    /// owns, for My Assets; as the window opens.
    /// </summary>
    /// <returns>Done once both answers are taken in, at <see cref="StoreViewModel.Pump"/>.</returns>
    public Task AskWebsite() => Task.WhenAll(Store.Watch(Installed.Select(row => row.Id)), Store.ReadAssets());

    private string? _picked;

    /// <summary>
    /// What the game's copy of the picked package has changed of what it was installed as; null where
    /// it is not the game's, or keeps no original - one made here. Read as it is picked, and again
    /// with <see cref="RefreshChanges"/>.
    /// </summary>
    public PackageChanges? PickedChanges { get; private set; }

    /// <summary>The game's packages changed since they were installed, by id.</summary>
    public IReadOnlySet<string> ChangedIds => Installed.Where(row => row.Changed).Select(row => row.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>What the last change did, or why it did not; null before one.</summary>
    public string? Note { get; private set; }

    /// <summary>Whether <see cref="Note"/> says why something was not done.</summary>
    public bool Refused { get; private set; }

    /// <summary>The version of the picked package Export writes, as typed; set by <see cref="BeginExport"/>.</summary>
    public string ExportVersion { get; set; } = string.Empty;

    /// <summary>The new package's id, as typed.</summary>
    public string NewId { get; set; } = string.Empty;

    /// <summary>The new package's name, as typed; its id where it is left empty.</summary>
    public string NewName { get; set; } = string.Empty;

    /// <summary>The new package's description, one line as typed; none where it is left empty.</summary>
    public string NewDescription { get; set; } = string.Empty;

    /// <summary>The new package's store category, one of <see cref="StoreCategories"/>'; null for none.</summary>
    public string? NewCategory { get; set; }

    /// <summary>Reads the game's packages and the registry's again.</summary>
    public void Refresh()
    {
        PackageRegistry registry = _registry();
        _registered = registry.Packages(refused => Log.Write(LogSeverity.Warning, Source, refused));
        var registered = _registered.ToDictionary(package => package.Id, StringComparer.Ordinal);

        Installed = [.. _project.Packages.Select(package =>
        {
            string? newer = registered.TryGetValue(package.Manifest.Id, out RegisteredPackage? found)
                && PackageVersion.Parse(found.Newest.Version) is { } newest && PackageVersion.Parse(package.Manifest.Version) is { } has && newest.CompareTo(has) > 0
                    ? found.Newest.Version
                    : null;
            return new PackageRow(package.Manifest.Id, package.Manifest.DisplayName, package.Manifest.Version, newer, true, PackageFiles.ChangesOf(package.Folder)?.Any == true);
        })];
        var installed = Installed.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        Available = [.. _registered.Where(package => !installed.Contains(package.Id)).Select(package => new PackageRow(package.Id, package.Newest.Manifest.DisplayName, package.Newest.Version, null, false))];

        // The game's list: one it has not listed yet listed, and what it lists that no build could put back.
        _listed = new Dictionary<string, ListedPackage>(StringComparer.Ordinal);
        if (_project.Home.Length > 0)
        {
            try
            {
                foreach (ListedPackage added in PackageList.ListUnlisted(_project.Home, registered.ContainsKey))
                {
                    Log.Write(LogSeverity.Info, Source, $"Listed {added.Id} {added.Version} in {PackageList.PathName}, which did not list it");
                }

                _listed = PackageList.Read(_project.Home);
            }
            catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
            {
                Log.Write(LogSeverity.Warning, Source, $"{PackageList.PathName} cannot be read: {unread.Message}");
            }
        }

        Missing = [.. _listed.Values.Where(listed => !installed.Contains(listed.Id))];

        if (Picked is not null && !installed.Contains(Picked) && !registered.ContainsKey(Picked) && !_listed.ContainsKey(Picked))
        {
            Picked = null;
        }

        PickedChanges = ChangesOf(Picked);
        _pickedSignature = SignatureOf(Picked);
        PickedReadme = ReadmeOf(Picked);
    }

    /// <summary>
    /// Reads again what the game's packages have changed since they were installed, without the
    /// registry: as a list of them is shown, a file of one hashed again only where it was written.
    /// </summary>
    public void RefreshChanges()
    {
        Installed = [.. Installed.Select(row => row with { Changed = _project.Packages.FirstOrDefault(package => package.Manifest.Id == row.Id) is { } package && PackageFiles.ChangesOf(package.Folder)?.Any == true })];
        PickedChanges = ChangesOf(Picked);
    }

    /// <summary>
    /// Who signed the registry's archive of the picked package at the version shown: the trusted key's name, the
    /// editor where it carries that version itself, or nobody the editor trusts, said as a warning unless
    /// <see cref="AllowsUnsigned"/>; one whose signature does not hold is a warning always. Null where the registry
    /// has no archive of that version. Read as it is picked, and again with <see cref="Refresh"/>.
    /// </summary>
    public (string Said, bool Warn)? PickedSignature =>
        _pickedSignature is { } read ? (read.Said, !read.Holds || (!read.Trusted && !AllowsUnsigned)) : null;

    private (string Said, bool Trusted, bool Holds)? _pickedSignature;

    /// <summary>The editor's preferences, read each time they are needed; null for none, where nothing is allowed unasked.</summary>
    public Func<EditorPreferences?> Preferences { get; set; } = static () => null;

    /// <summary>
    /// Whether a package's file no trusted key signed is added without asking, and is no warning in its
    /// Signature: as Edit > Preferences says.
    /// </summary>
    public bool AllowsUnsigned => Preferences()?.AllowUnsignedPackages == true;

    /// <summary>
    /// The folder the editor carries the engine's own packages in, each at the version it offered to the registry
    /// as it started (<see cref="EnginePackages"/>): unsigned, as its native libraries are built on each machine.
    /// </summary>
    public string EnginePackagesFolder { get; set; } = Path.Combine(AppContext.BaseDirectory, EnginePackages.FolderName);

    /// <summary>Who signed the registry's archive of the package <paramref name="id"/>, at the version shown; see <see cref="PickedSignature"/>.</summary>
    private (string Said, bool Trusted, bool Holds)? SignatureOf(string? id) =>
        id is not null && ManifestOf(id) is { } manifest ? SignatureOf(id, manifest.Version) : null;

    /// <summary>
    /// Who the editor trusts that signed the registry's archive of <paramref name="version"/> of the package
    /// <paramref name="id"/>: the trusted key's name, or <c>the editor</c> for the engine's own package at a
    /// version it carries itself; null where nobody it trusts did, the signature does not hold, or the
    /// registry has no such archive.
    /// </summary>
    public string? TrustedSigner(string id, string version)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(version);
        return SignatureOf(id, version) is { Trusted: true, Holds: true } signed
            ? signed.Said == ComesWithTheEditor ? "the editor" : signed.Said
            : null;
    }

    /// <summary>What a package the editor carries itself is said to be signed by.</summary>
    private const string ComesWithTheEditor = "Comes with the editor";

    /// <summary>
    /// What installing <paramref name="version"/> of the registry's package <paramref name="id"/> would add to the
    /// game, nothing written: it, and each package it needs that the game has not, those needed first.
    /// </summary>
    /// <exception cref="InvalidOperationException">It, or a package it needs, cannot be installed, saying why.</exception>
    public IReadOnlyList<RegisteredVersion> PlanInstall(string id, string version) => _registry().PlanInstall(id, version, _project.Home);

    /// <summary>Who signed the registry's archive of the package <paramref name="id"/> at <paramref name="version"/>; see <see cref="PickedSignature"/>.</summary>
    private (string Said, bool Trusted, bool Holds)? SignatureOf(string id, string version)
    {
        PackageRegistry registry = _registry();
        string archive = registry.ArchiveOf(id, version);
        if (!File.Exists(archive))
        {
            return null;
        }

        try
        {
            PackageSignature signature = PackageSignature.Of(archive, registry.Signers);
            if (signature.Signer is { } signer)
            {
                return (signer.Name, true, true);
            }

            if (id.StartsWith(PackageList.EnginePrefix, StringComparison.Ordinal) && Carries(id, version))
            {
                return (ComesWithTheEditor, true, true);
            }

            return (signature.Key is null ? "None" : "Key not trusted", false, true);
        }
        catch (FormatException)
        {
            // Refused as it is installed from, saying why.
            return ("Does not hold", false, false);
        }
    }

    /// <summary>Whether the editor carries the engine's package <paramref name="id"/> at <paramref name="version"/>.</summary>
    private bool Carries(string id, string version)
    {
        try
        {
            string folder = Path.Combine(EnginePackagesFolder, id);
            return File.Exists(Path.Combine(folder, PackageManifest.FileName)) && PackageManifest.Read(folder).Version == version;
        }
        catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The picked package's README, with its pictures: the game's copy's, its pictures from its docs folder or, as an
    /// installed copy has none, from the registry's archive of its version; or the registry's newest's. Null where it
    /// has none. Read as it is picked, and again with <see cref="Refresh"/>.
    /// </summary>
    public ShownReadme? PickedReadme { get; private set; }

    /// <summary>The most bytes of a README the window reads; the store takes far fewer (<see cref="StoreRules.ReadmeMaxBytes"/>).</summary>
    private const long ReadmeMostBytes = 1_000_000;

    /// <summary>The README of the package <paramref name="id"/>; see <see cref="PickedReadme"/>.</summary>
    private ShownReadme? ReadmeOf(string? id)
    {
        if (id is null)
        {
            return null;
        }

        try
        {
            if (_project.Packages.FirstOrDefault(package => package.Manifest.Id == id) is { } package)
            {
                if (StoreRules.ReadmeIn(package.Folder) is not { } readme || new FileInfo(readme).Length > ReadmeMostBytes)
                {
                    return null;
                }

                string docs = Path.Combine(package.Folder, PackagePath.Docs);
                string archive = _registry().ArchiveOf(id, package.Manifest.Version);
                IReadOnlyDictionary<string, PictureSource> pictures = Directory.Exists(docs) ? PicturesIn(package.Folder)
                    : File.Exists(archive) ? PicturesInArchive(archive)
                    : new Dictionary<string, PictureSource>();
                return new ShownReadme(ReadmeDocument.Read(File.ReadAllText(readme)), pictures);
            }

            if (_registered.FirstOrDefault(package => package.Id == id) is { } registered && File.Exists(registered.Newest.Archive))
            {
                string archive = registered.Newest.Archive;
                using ZipArchive zip = ZipFile.OpenRead(archive);
                if (zip.Entries.FirstOrDefault(entry => string.Equals(entry.FullName, StoreRules.ReadmeName, StringComparison.OrdinalIgnoreCase)) is not { Length: <= ReadmeMostBytes } entry)
                {
                    return null;
                }

                using var reader = new StreamReader(entry.Open());
                return new ShownReadme(ReadmeDocument.Read(reader.ReadToEnd()), PicturesInArchive(archive));
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Write(LogSeverity.Info, Source, $"{id}'s README is not shown: {unread.Message}");
        }

        return null;
    }

    /// <summary>The pictures of a package's docs folder, by their paths in it: each named by when it was written, so one written again is read again.</summary>
    private static Dictionary<string, PictureSource> PicturesIn(string folder)
    {
        Dictionary<string, PictureSource> pictures = new(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(folder, PackagePath.Docs), "*", SearchOption.AllDirectories))
        {
            string path = Path.GetRelativePath(folder, file).Replace('\\', '/');
            pictures[path] = new PictureSource($"file:{file}:{File.GetLastWriteTimeUtc(file).Ticks}", File: file);
        }

        return pictures;
    }

    /// <summary>The pictures of a package's docs folder in its archive, by their paths in it: an archive, once made, never changes.</summary>
    private static Dictionary<string, PictureSource> PicturesInArchive(string archive)
    {
        using ZipArchive zip = ZipFile.OpenRead(archive);
        Dictionary<string, PictureSource> pictures = new(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(entry => PackagePath.IsDocs(entry.FullName) && !entry.FullName.EndsWith('/')))
        {
            pictures[entry.FullName] = new PictureSource($"zip:{archive}:{entry.FullName}", File: archive, Entry: entry.FullName);
        }

        return pictures;
    }

    /// <summary>What the game's copy of the package <paramref name="id"/> has changed; null where it is not the game's, or keeps no original.</summary>
    private PackageChanges? ChangesOf(string? id) =>
        id is not null && _project.Packages.FirstOrDefault(package => package.Manifest.Id == id) is { } package ? PackageFiles.ChangesOf(package.Folder) : null;

    /// <summary>The picked package's manifest: the game's copy's, or the registry's newest; null for none.</summary>
    public PackageManifest? Manifest =>
        _project.Packages.FirstOrDefault(package => package.Manifest.Id == Picked)?.Manifest
        ?? _registered.FirstOrDefault(package => package.Id == Picked)?.Newest.Manifest;

    /// <summary>Whether the game has the picked package.</summary>
    public bool PickedInstalled => _project.Packages.Any(package => package.Manifest.Id == Picked);

    /// <summary>
    /// The packages <c>settings/packages.json</c> lists that the game's packages folder has not, as of
    /// the last <see cref="Refresh"/>: what no build could put back, as no registry has its version.
    /// </summary>
    public IReadOnlyList<ListedPackage> Missing { get; private set; } = [];

    private IReadOnlyDictionary<string, ListedPackage> _listed = new Dictionary<string, ListedPackage>(StringComparer.Ordinal);

    /// <summary>What <see cref="Missing"/> lists that the search finds, by id.</summary>
    public IReadOnlyList<ListedPackage> MissingFound =>
        [.. Missing.Where(listed => Search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(word => listed.Id.Contains(word, StringComparison.OrdinalIgnoreCase)))];

    /// <summary>Whether the picked package is listed and missing: <see cref="Missing"/>.</summary>
    public bool PickedMissing => Missing.Any(listed => listed.Id == Picked);

    /// <summary>
    /// The version <c>settings/packages.json</c> lists the game's picked package at, where its copy is
    /// another: a teammate's update the copy was not moved to, as it is changed or no registry has
    /// that version. Null where they agree, or it is not listed.
    /// </summary>
    public string? ListedVersion =>
        Picked is not null && _listed.TryGetValue(Picked, out ListedPackage? listed)
        && _project.Packages.FirstOrDefault(package => package.Manifest.Id == Picked) is { } package
        && package.Manifest.Version != listed.Version
            ? listed.Version
            : null;

    /// <summary>The game's Build Profiles, as Build Settings lists them: the editor's to say; none until it does.</summary>
    public Func<IReadOnlyList<BuildProfile>> Profiles { get; set; } = static () => [];

    /// <summary>The game's profiles of the platforms the picked package is for: those whose builds it can go into.</summary>
    public IReadOnlyList<BuildProfile> PickedProfiles => Manifest is { } manifest
        ? [.. Profiles().Where(profile => BuildProfiles.PlatformOf(profile) is not { } platform || manifest.IsFor(BuildPackages.NameOf(platform)))]
        : [];

    /// <summary>The ids of the profiles whose builds the picked package goes into, as the game's list says; null for every one's.</summary>
    public IReadOnlyList<string>? PickedInto => Picked is not null && _listed.TryGetValue(Picked, out ListedPackage? listed) ? listed.Profiles : null;

    /// <summary>
    /// Puts the picked package into the builds of the profiles <paramref name="profiles"/> names - none for no build,
    /// null for every profile's, those made later among them - written to the game's list at once; why not, in
    /// <see cref="Note"/>.
    /// </summary>
    public void PutPickedInto(IReadOnlyList<string>? profiles)
    {
        if (Picked is not { } id || _project.Home.Length == 0 || !PickedInstalled)
        {
            return;
        }

        try
        {
            if (!_listed.ContainsKey(id) && Manifest is { } manifest)
            {
                PackageList.Note(_project.Home, id, manifest.Version, PackageList.SourceOf(id, _registered.Any(package => package.Id == id)));
            }

            PackageList.PutInto(_project.Home, id, profiles);
            _listed = PackageList.Read(_project.Home);

            // What the picked profile leaves out may have changed: a code editor reads it from the cache at once.
            BuildProfiles.KeepPicked(_project.Home);
        }
        catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
        {
            Note = $"{id} could not be put into those builds: {refused.Message}";
        }
    }

    /// <summary>Takes the picked package off <c>settings/packages.json</c>, where it is <see cref="Missing"/>; said in <see cref="Note"/>.</summary>
    public bool Forget()
    {
        if (Missing.FirstOrDefault(listed => listed.Id == Picked) is not { } missing)
        {
            return false;
        }

        try
        {
            PackageList.Forget(_project.Home, missing.Id);
        }
        catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
        {
            Say($"{missing.Id} was not taken off {PackageList.PathName}: {refused.Message}", refused: true);
            return false;
        }

        Say($"Took {missing.Id} {missing.Version} off {PackageList.PathName}", refused: false);
        Picked = null;
        Refresh();
        return true;
    }

    /// <summary>The versions the registry has of the picked package, newest first.</summary>
    public IReadOnlyList<string> Versions =>
        [.. (_registered.FirstOrDefault(package => package.Id == Picked)?.Versions ?? []).Select(version => version.Version).Reverse()];

    /// <summary>Whether the picked package is made for this editor's engine, as its manifest's <c>engine</c> says; true where it says nothing.</summary>
    public bool EngineFits => Manifest?.Engine is not { } range || (PackageVersion.Parse(EngineVersion.Current) is { } current && current.Satisfies(range));

    /// <summary>What the picked package needs, each with the version the game has.</summary>
    public IReadOnlyList<PackageNeed> Needs =>
        [.. (Manifest?.Dependencies ?? new Dictionary<string, string>()).OrderBy(need => need.Key, StringComparer.Ordinal).Select(need =>
        {
            string? has = _project.Packages.FirstOrDefault(package => package.Manifest.Id == need.Key)?.Manifest.Version;
            return new PackageNeed(need.Key, need.Value, has, has is not null && PackageVersion.Parse(has) is { } at && at.Satisfies(need.Value));
        })];

    /// <summary>Installs <paramref name="version"/> of the picked package, with what it needs; said in <see cref="Note"/>.</summary>
    public bool Install(string version) => Picked is { } id && Install(id, version);

    /// <summary>
    /// Installs <paramref name="version"/> of the registry's package <paramref name="id"/>, with what it needs, whoever
    /// signed it and whatever engine it is made for, as the window does once the person has seen both; said in
    /// <see cref="Note"/>. The window's pick stays as it was.
    /// </summary>
    public bool Install(string id, string version)
    {
        try
        {
            IReadOnlyList<string> installed = _registry().Install(id, version, _project.Home);
            IEnumerable<string> with = installed.Where(other => other != id);
            Say($"Installed {id} {version}{(with.Any() ? $", with {string.Join(", ", with)}" : string.Empty)}", refused: false);
            _project.Rescan();
            Refresh();
            Changed?.Invoke();
            return true;
        }
        catch (Exception refused) when (refused is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Say($"{id} {version} was not installed: {refused.Message}", refused: true);
            return false;
        }
    }

    /// <summary>Starts exporting the picked package: <see cref="ExportVersion"/> its next patch, or its own where the registry has not that.</summary>
    public void BeginExport()
    {
        if (Manifest is not { } manifest)
        {
            return;
        }

        bool registered = _registered.Any(package => package.Id == manifest.Id && package.Versions.Any(version => version.Version == manifest.Version));
        ExportVersion = registered && PackageVersion.Parse(manifest.Version) is { } current ? current.Next(PackageBump.Patch).ToString() : manifest.Version;
        try
        {
            ExportStoreProblems = _project.Packages.FirstOrDefault(package => package.Manifest.Id == manifest.Id) is { } package
                ? StoreRules.ProblemsOf(package.Folder, manifest)
                : [];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            ExportStoreProblems = [$"Its files could not all be read to check them for the store: {unread.Message}"];
        }
    }

    /// <summary>Sets <see cref="ExportVersion"/> to the picked package's version raised as <paramref name="bump"/> says.</summary>
    public void Bump(PackageBump bump)
    {
        if (Manifest is { } manifest && PackageVersion.Parse(manifest.Version) is { } current)
        {
            ExportVersion = current.Next(bump).ToString();
        }
    }

    /// <summary>Why <see cref="ExportVersion"/> cannot be exported; null where it can.</summary>
    public string? ExportProblem =>
        Manifest is not { } manifest ? "Nothing is picked"
        : !PickedInstalled ? "Only a package the game has is exported"
        : manifest.Id.StartsWith(PackageList.EnginePrefix, StringComparison.Ordinal) ? "The engine's own packages come with the engine; a copy changed here stays in the game, kept in git"
        : !PackageManifest.IsVersion(ExportVersion) ? "A version is three numbers, major.minor.patch: 1.2.0"
        : _registered.Any(package => package.Id == manifest.Id && package.Versions.Any(version => version.Version == ExportVersion)) ? $"The registry has {manifest.Id} {ExportVersion} already; a version, once made, stays as it was made"
        : null;

    /// <summary>
    /// What the website's store would refuse of the picked package as Export writes it, a line each, which Export does
    /// not stop at: it is the registry's. Read from its files by <see cref="BeginExport"/>.
    /// </summary>
    public IReadOnlyList<string> ExportStoreProblems { get; private set; } = [];

    /// <summary>Writes the picked package into the registry as <see cref="ExportVersion"/>; said in <see cref="Note"/>.</summary>
    public bool Export()
    {
        if (ExportProblem is { } why || _project.Packages.FirstOrDefault(package => package.Manifest.Id == Picked) is not { } package)
        {
            return false;
        }

        try
        {
            // Read first, so a list that cannot be read stops the export before anything is written.
            IReadOnlyDictionary<string, ListedPackage> listed = PackageList.Read(_project.Home);
            string archive = _registry().Export(package.Folder, ExportVersion);
            string id = package.Manifest.Id;
            PackageList.Note(_project.Home, id, ExportVersion, listed.TryGetValue(id, out ListedPackage? was) ? was.From : PackageList.SourceOf(id, registered: true));
            Say($"Exported {id} {ExportVersion} into the registry, {archive}", refused: false);
            _project.Rescan();
            Refresh();
            return true;
        }
        catch (Exception refused) when (refused is InvalidOperationException or IOException or UnauthorizedAccessException or FormatException)
        {
            Say($"{package.Manifest.Id} was not exported: {refused.Message}", refused: true);
            return false;
        }
    }

    /// <summary>
    /// Why <see cref="NewId"/> cannot be made a package; null where it can. One word alone is told
    /// what it lacks - its maker's name before it, so two makers' packages of one name never meet in
    /// a registry or a namespace - with the word it has.
    /// </summary>
    public string? NewProblem =>
        !PackagePath.IsId(NewId)
            ? PackagePath.IsId("maker." + NewId)
                ? $"An id names its maker first, then the package, joined by a dot: yourname.{NewId}"
                : "An id is lowercase words joined by dots, its maker's first, each starting with a letter: acme.physics"
        : NewId.StartsWith(PackageList.EnginePrefix, StringComparison.Ordinal)
            ? $"{PackageList.EnginePrefix} names the engine's own packages, which git may leave out as every build puts them back: name it yours, yourname.{NewId[PackageList.EnginePrefix.Length..]}"
        : Directory.Exists(Path.Combine(_project.Home, GamePackages.FolderName, NewId)) ? $"The game has a folder {GamePackages.FolderName}/{NewId} already"
        : StoreRules.DescriptionProblemOf(NewDescription.Trim() is { Length: > 0 } description ? description : null)
            ?? StoreRules.CategoryProblemOf(NewCategory);

    /// <summary>
    /// Makes a package in the game's <c>packages</c>, <see cref="NewId"/>: its manifest at 0.1.0 with its
    /// description and category, a README.md with its name and description, which the store shows, and its three
    /// folders empty; and picks it. Said in <see cref="Note"/>.
    /// </summary>
    public bool CreatePackage()
    {
        if (_project.Home.Length == 0 || NewProblem is not null)
        {
            return false;
        }

        string id = NewId;
        string folder = Path.Combine(_project.Home, GamePackages.FolderName, id);
        try
        {
            // Read first, so a list that cannot be read stops it before anything is made.
            PackageList.Read(_project.Home);

            // Its Rust's folder made when it has a crate to hold, its native libraries' when it has one built,
            // its scripts' for a web game's page and its Android and iOS code's when it has some, a folder
            // alone being none of them.
            foreach (string top in PackagePath.Folders.Where(top => top is not (PackagePath.Rust or PackagePath.Native or PackagePath.Web or PackagePath.Android or PackagePath.IOS)))
            {
                Directory.CreateDirectory(Path.Combine(folder, top));
            }

            // Made for this editor's engine, to its minor.
            string name = NewName.Trim().Length > 0 ? NewName.Trim() : id;
            string? description = NewDescription.Trim() is { Length: > 0 } typed ? typed : null;
            string engine = PackageVersion.Parse(EngineVersion.Current) is { } current ? $"^{current.Major}.{current.Minor}" : "^0.1";
            using (var manifest = new MemoryStream())
            {
                using (var write = new System.Text.Json.Utf8JsonWriter(manifest, new System.Text.Json.JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                {
                    write.WriteStartObject();
                    write.WriteNumber("abyssPackage", PackageManifest.CurrentVersion);
                    write.WriteString("id", id);
                    write.WriteString("displayName", name);
                    write.WriteString("version", "0.1.0");
                    if (description is not null)
                    {
                        write.WriteString("description", description);
                    }

                    if (NewCategory is { } category)
                    {
                        write.WriteString("category", category);
                    }

                    write.WriteString("engine", engine);
                    write.WriteEndObject();
                }

                File.WriteAllText(Path.Combine(folder, PackageManifest.FileName), System.Text.Encoding.UTF8.GetString(manifest.ToArray()).ReplaceLineEndings("\n") + "\n", new System.Text.UTF8Encoding(false));
            }

            File.WriteAllText(Path.Combine(folder, "README.md"), description is null ? $"# {name}\n" : $"# {name}\n\n{description}\n", new System.Text.UTF8Encoding(false));
            PackageList.Note(_project.Home, id, "0.1.0", PackageSource.Project);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException or FormatException)
        {
            Say($"{id} was not made: {refused.Message}", refused: true);
            return false;
        }

        Say($"Made {id} in {GamePackages.FolderName}/{id}", refused: false);
        NewId = string.Empty;
        NewName = string.Empty;
        NewDescription = string.Empty;
        NewCategory = null;
        _project.Rescan();
        Picked = id;
        Refresh();
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// The programs that have a file open, by name, which a package that would not be removed is
    /// said with; none where the platform cannot say. The editor gives it the platform's own.
    /// </summary>
    public Func<string, IReadOnlyList<string>>? Holders { get; set; }

    /// <summary>
    /// Said once a package has come into the project, gone from it or changed in it - installed,
    /// made, updated, put back or removed - and not when that was refused: the game's code, which
    /// its packages are part of, has changed, so the editor builds it at once, as it does when it
    /// is come back to, rather than the next time it is.
    /// </summary>
    public event Action? Changed;

    /// <summary>What uses the package being removed, read by <see cref="BeginRemove"/>; null before.</summary>
    public PackageUsers? RemoveUsers { get; private set; }

    /// <summary>What removing the picked package loses that the registry cannot give back, read by <see cref="BeginRemove"/>; null for nothing.</summary>
    public string? RemoveLoses { get; private set; }

    /// <summary>
    /// Starts removing the picked package: what uses it, and whether the registry has it as it is
    /// here - not where it was made here and never exported, or changed since it was installed.
    /// </summary>
    public void BeginRemove()
    {
        RemoveUsers = null;
        RemoveLoses = null;
        if (Picked is not { } id || LookOverRemoval(id) is not { } removal)
        {
            return;
        }

        (RemoveUsers, RemoveLoses) = removal;
    }

    /// <summary>
    /// What removing the game's package <paramref name="id"/> would take from it: what uses it, none where that
    /// cannot be read, and what is lost that the registry cannot give back - where it was made here and never
    /// exported, or changed since it was installed - null for nothing; null where the game has no such package.
    /// </summary>
    public (PackageUsers Users, string? Loses)? LookOverRemoval(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        if (_project.Packages.FirstOrDefault(package => package.Manifest.Id == id) is not { } package)
        {
            return null;
        }

        string version = package.Manifest.Version;
        PackageUsers users;
        try
        {
            users = PackageRemoval.UsersOf(_project.Home, id);
        }
        catch (Exception unread) when (unread is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            users = new PackageUsers([], [], []);
        }

        bool registered = _registered.Any(found => found.Id == id && found.Versions.Any(each => each.Version == version));
        string? loses = !registered ? $"The registry has no {id} {version}, so nothing can install it again: Export it first to keep it"
            : ChangedHere(package.Folder) ? $"It has been changed here since it was installed, and the registry's {version} has none of the changes"
            : null;
        return (users, loses);
    }

    /// <summary>Whether a game's copy of a package differs from what it was installed as, as its hashes say; true where it keeps none.</summary>
    private static bool ChangedHere(string folder) => PackageFiles.ChangesOf(folder) is not { } changes || changes.Any;

    /// <summary>
    /// Takes the picked package out of the game, into the platform's trash; said in
    /// <see cref="Note"/>. One the registry has stays picked, to install again.
    /// </summary>
    public bool Remove() => Picked is { } id && Remove(id);

    /// <summary>
    /// Takes the game's package <paramref name="id"/> out of it, into the platform's trash, whatever uses it, as
    /// the window does once the person has seen that; said in <see cref="Note"/>. The window's pick stays as it was.
    /// </summary>
    public bool Remove(string id)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        if (_project.Packages.FirstOrDefault(package => package.Manifest.Id == id) is not { } package)
        {
            return false;
        }

        string version = package.Manifest.Version;
        if (_project.PutInTrash is not { } trash)
        {
            Say($"{id} was not removed: nothing here can delete a file", refused: true);
            return false;
        }

        try
        {
            PackageRemoval.Remove(_project.Home, id, trash);
        }
        catch (PackageHeldException held)
        {
            string what = Path.GetRelativePath(_project.Home, held.Path).Replace('\\', '/');
            IReadOnlyList<string> holders = Holders?.Invoke(held.Path) ?? [];
            Say(
                holders.Count > 0
                    ? $"{id} was not removed, and is as it was: {string.Join(", ", holders)} {(holders.Count == 1 ? "has" : "have")} {what} open; close it there, then remove it again"
                    : $"{id} was not removed, and is as it was: {what} would not be let go of ({held.Message.TrimEnd('.')}); close what has it open, then remove it again",
                refused: true);
            return false;
        }
        catch (Exception refused) when (refused is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Say($"{id} was not removed, and is as it was: {refused.Message}", refused: true);
            return false;
        }

        Say($"Removed {id} {version}, into the {_project.TrashName}", refused: false);
        RemoveUsers = null;
        RemoveLoses = null;
        _project.Rescan();
        Refresh();
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Why the picked package cannot be put back as it was installed; null where it can: one of the
    /// registry's, one made here with no original, one as it was, one whose version the registry
    /// has not.
    /// </summary>
    public string? RevertProblem =>
        _project.Packages.FirstOrDefault(package => package.Manifest.Id == Picked) is not { } package ? "Only a package the game has is put back"
        : PickedChanges is not { } changes ? "It was made here, so it has no original to put back"
        : !changes.Any ? "It is as it was installed"
        : !_registered.Any(found => found.Id == package.Manifest.Id && found.Versions.Any(each => each.Version == package.Manifest.Version)) ? $"The registry has no {package.Manifest.Id} {package.Manifest.Version} to put it back as"
        : null;

    /// <summary>
    /// Puts the picked package back as the registry has its version, the game's own versions of
    /// what that changes going to the platform's trash; said in <see cref="Note"/>.
    /// </summary>
    public bool Revert()
    {
        if (RevertProblem is not null || _project.Packages.FirstOrDefault(package => package.Manifest.Id == Picked) is not { } package)
        {
            return false;
        }

        (string id, string version) = (package.Manifest.Id, package.Manifest.Version);
        if (_project.PutInTrash is not { } trash)
        {
            Say($"{id} was not put back: nothing here can delete a file", refused: true);
            return false;
        }

        try
        {
            PackageChanges put = _registry().Revert(id, _project.Home, trash);
            string yours = put.Changed.Count + put.Added.Count > 0 ? $", your versions in the {_project.TrashName}" : string.Empty;
            Say($"Put {id} back as the registry's {version}: {put.Count} {(put.Count == 1 ? "file" : "files")}{yours}", refused: false);
        }
        catch (PackageHeldException held)
        {
            string what = Path.GetRelativePath(_project.Home, held.Path).Replace('\\', '/');
            IReadOnlyList<string> holders = Holders?.Invoke(held.Path) ?? [];
            Say(
                holders.Count > 0
                    ? $"{id} was not put back, and is as it was: {string.Join(", ", holders)} {(holders.Count == 1 ? "has" : "have")} {what} open; close it there, then put it back again"
                    : $"{id} was not put back, and is as it was: {what} would not be let go of ({held.Message.TrimEnd('.')}); close what has it open, then put it back again",
                refused: true);
            return false;
        }
        catch (Exception refused) when (refused is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Say($"{id} was not put back, and is as it was: {refused.Message}", refused: true);
            return false;
        }

        _project.Rescan();
        Refresh();
        Changed?.Invoke();
        return true;
    }

    /// <summary>The versions the registry has of the picked package of the game's other than the one it has, newest first: what Update changes it to, newer or older.</summary>
    public IReadOnlyList<string> UpdateVersions =>
        _project.Packages.FirstOrDefault(package => package.Manifest.Id == Picked) is { } package
            ? [.. Versions.Union(Store.VersionsOf(package.Manifest.Id), StringComparer.Ordinal)
                .Where(version => version != package.Manifest.Version)
                .OrderByDescending(version => PackageVersion.Parse(version) ?? default)]
            : [];

    /// <summary>
    /// Every version the picked package of the game's could be, newest first: <see cref="UpdateVersions"/>
    /// and the one it has among them, which is what the Package Manager shows picked where it is the
    /// newest, with nothing to change to. Empty for a package the game has not.
    /// </summary>
    public IReadOnlyList<string> PickedVersions =>
        _project.Packages.FirstOrDefault(package => package.Manifest.Id == Picked) is { } package
            ? [.. UpdateVersions.Append(package.Manifest.Version).OrderByDescending(version => PackageVersion.Parse(version) ?? default)]
            : [];

    /// <summary>Whether a version of the picked package is the website's alone, downloaded into the registry before the game's copy changes to it.</summary>
    public bool NeedsDownload(string version) =>
        Picked is { } id && !Registered(id, version) && Store.VersionsOf(id).Contains(version);

    /// <summary>Whether the registry has <paramref name="version"/> of the package <paramref name="id"/>, to install with no download.</summary>
    public bool Registered(string id, string version) =>
        _registered.FirstOrDefault(package => package.Id == id)?.Versions.Any(had => had.Version == version) ?? false;

    /// <summary>What changing the picked package to the version <see cref="BeginUpdate"/> was given would do; null before, or where it cannot be read.</summary>
    public PackageUpdate? UpdatePlan { get; private set; }

    /// <summary>The files of <see cref="UpdatePlan"/> ticked, by path: taken from the version; every other kept as the game has it.</summary>
    public IReadOnlySet<string> Ticked => _ticked;

    private readonly HashSet<string> _ticked = new(StringComparer.Ordinal);

    /// <summary>
    /// Starts changing the picked package to <paramref name="version"/>: what it would do, each file
    /// only the version changed ticked, each the person changed too not, the manifest always;
    /// said in <see cref="Note"/> where the version cannot be read.
    /// </summary>
    public void BeginUpdate(string version)
    {
        ArgumentException.ThrowIfNullOrEmpty(version);
        _ticked.Clear();
        UpdatePlan = null;
        if (Picked is not { } id)
        {
            return;
        }

        try
        {
            UpdatePlan = _registry().PlanUpdate(id, version, _project.Home);
            _ticked.UnionWith(UpdatePlan.Files.Where(file => file.Locked || !file.Conflict).Select(file => file.Path));
        }
        catch (Exception refused) when (refused is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Say($"{id} cannot be changed to {version}: {refused.Message}", refused: true);
        }
    }

    /// <summary>Ticks or unticks each file of <see cref="UpdatePlan"/> whose path is <paramref name="path"/> or under it, the manifest staying ticked.</summary>
    /// <param name="path">A file's path, a folder's ending in <c>/</c>, or empty for every file.</param>
    /// <param name="take">Whether to take the version's.</param>
    public void Tick(string path, bool take)
    {
        ArgumentNullException.ThrowIfNull(path);
        foreach (UpdateFile file in UpdatePlan?.Files ?? [])
        {
            if (file.Locked || !(file.Path == path || ((path.Length == 0 || path.EndsWith('/')) && file.Path.StartsWith(path, StringComparison.Ordinal))))
            {
                continue;
            }

            if (take)
            {
                _ticked.Add(file.Path);
            }
            else
            {
                _ticked.Remove(file.Path);
            }
        }
    }

    /// <summary>Why <see cref="UpdatePlan"/> cannot be done; null where it can.</summary>
    public string? UpdateProblem =>
        UpdatePlan is not { } plan ? "Nothing is being updated"
        : plan.Problems.Count > 0 ? plan.Problems[0]
        : null;

    /// <summary>
    /// Whether <see cref="UpdatePlan"/> is the person's to look over before it is done: where it would
    /// take a file they changed too, leave another package outside the versions it needs or the engine
    /// outside those it is made for, or cannot be done. One that changes only files left as they were
    /// installed, keeping the person's own that it leaves alone, is done at once.
    /// </summary>
    public bool UpdateAsks =>
        UpdatePlan is { } plan && (plan.Files.Any(file => file.Conflict) || plan.Warnings.Count > 0 || plan.Problems.Count > 0);

    /// <summary>
    /// Changes the picked package to the version of <see cref="UpdatePlan"/>, taking the files ticked
    /// and keeping every other, the person's versions of those taken over their own changes going
    /// to the platform's trash; said in <see cref="Note"/>.
    /// </summary>
    public bool Update()
    {
        if (UpdatePlan is not { } plan || UpdateProblem is not null || !Change(plan, _ticked))
        {
            return false;
        }

        UpdatePlan = null;
        _ticked.Clear();
        return true;
    }

    /// <summary>
    /// Changes the game's package <paramref name="id"/> to <paramref name="version"/> where nothing of it is the
    /// person's to look over first (<see cref="UpdateAsks"/>): every file it takes is one the game has left as it
    /// was installed, it breaks no other package, and it is made for this engine; said in <see cref="Note"/>,
    /// with why where it asks. The window's pick, and an update it is looking over, stay as they were.
    /// </summary>
    public bool Update(string id, string version)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(version);
        PackageUpdate plan;
        try
        {
            plan = _registry().PlanUpdate(id, version, _project.Home);
        }
        catch (Exception refused) when (refused is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Say($"{id} cannot be changed to {version}: {refused.Message}", refused: true);
            return false;
        }

        UpdateFile[] yours = [.. plan.Files.Where(file => file.Conflict)];
        string? asks = plan.Problems.Count > 0 ? plan.Problems[0]
            : plan.Warnings.Count > 0 ? plan.Warnings[0]
            : yours.Length > 0 ? $"it would take {yours.Length} {(yours.Length == 1 ? "file" : "files")} changed here too, such as {yours[0].Path}"
            : null;
        if (asks is not null)
        {
            Say($"{id} was not changed to {version}, and is as it was: {asks}; update it in the Package Manager to look it over", refused: true);
            return false;
        }

        return Change(plan, plan.Files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>Changes a game's package as <paramref name="plan"/> says, taking the files <paramref name="ticked"/>; said in <see cref="Note"/>.</summary>
    private bool Change(PackageUpdate plan, IReadOnlySet<string> ticked)
    {
        if (_project.PutInTrash is not { } trash)
        {
            Say($"{plan.Id} was not changed to {plan.To}: nothing here can delete a file", refused: true);
            return false;
        }

        string verb = PackageVersion.Parse(plan.To) is { } to && PackageVersion.Parse(plan.From) is { } from && to.CompareTo(from) < 0 ? "Went back with" : "Updated";
        try
        {
            UpdateDone done = _registry().Update(plan.Id, plan.To, _project.Home, ticked, trash);
            string kept = done.Kept > 0 ? $", {done.Kept} of yours kept" : string.Empty;
            string yours = done.Trashed > 0 ? $", your versions of {done.Trashed} in the {_project.TrashName}" : string.Empty;
            Say($"{verb} {plan.Id} {plan.From} to {plan.To}: {done.Taken} {(done.Taken == 1 ? "file" : "files")} taken{kept}{yours}", refused: false);
        }
        catch (PackageHeldException held)
        {
            string what = Path.GetRelativePath(_project.Home, held.Path).Replace('\\', '/');
            IReadOnlyList<string> holders = Holders?.Invoke(held.Path) ?? [];
            Say(
                holders.Count > 0
                    ? $"{plan.Id} was not changed to {plan.To}, and is as it was: {string.Join(", ", holders)} {(holders.Count == 1 ? "has" : "have")} {what} open; close it there, then update it again"
                    : $"{plan.Id} was not changed to {plan.To}, and is as it was: {what} would not be let go of ({held.Message.TrimEnd('.')}); close what has it open, then update it again",
                refused: true);
            return false;
        }
        catch (Exception refused) when (refused is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Say($"{plan.Id} was not changed to {plan.To}, and is as it was: {refused.Message}", refused: true);
            return false;
        }

        _project.Rescan();
        Refresh();
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// A package's file given to <see cref="Add"/> that no key the registry trusts signed, waiting for the person to
    /// add it anyway (<see cref="AddUnsigned"/>) or not (<see cref="KeepOut"/>); null where none waits.
    /// </summary>
    public string? Unsigned { get; private set; }

    /// <summary>Whether <see cref="Unsigned"/> is signed, by a key the registry does not trust; else it is not signed at all.</summary>
    public bool UnsignedHasKey { get; private set; }

    /// <summary>
    /// Adds a package's file to the registry, checked; said in <see cref="Note"/>, and the package picked. One no
    /// trusted key signed waits in <see cref="Unsigned"/> instead, unless <see cref="AllowsUnsigned"/>.
    /// </summary>
    public bool Add(string archive) => AddArchive(archive, ask: !AllowsUnsigned);

    /// <summary>
    /// Adds <see cref="Unsigned"/> to the registry as it is; <paramref name="always"/>, every later one too without
    /// asking, as Edit > Preferences says from then on.
    /// </summary>
    /// <returns>Whether it was added: false where none waits, or it was refused, said in <see cref="Note"/>.</returns>
    public bool AddUnsigned(bool always)
    {
        if (Unsigned is not { } archive)
        {
            return false;
        }

        if (always && Preferences() is { } preferences)
        {
            try
            {
                preferences.SetAllowUnsignedPackages(true);
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                // The file is still added: what the person asked for now does not wait on the preferences.
                Log.Write(LogSeverity.Warning, Source, $"the preferences could not be written to {preferences.File}: {refused.Message}");
            }
        }

        return AddArchive(archive, ask: false);
    }

    /// <summary>Adds a package's file to the registry; one no trusted key signed waits instead where it <paramref name="ask"/>s.</summary>
    private bool AddArchive(string archive, bool ask)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);
        Unsigned = null;
        try
        {
            PackageRegistry registry = _registry();
            if (ask && PackageSignature.Of(archive, registry.Signers) is { IsTrusted: false } signature)
            {
                Unsigned = archive;
                UnsignedHasKey = signature.Key is not null;
                return false;
            }

            string kept = registry.Add(archive);
            PackageManifest manifest = PackageArchive.Read(kept, registry.Signers).Manifest;
            Say($"Added {manifest.Id} {manifest.Version} to the registry", refused: false);
            Picked = manifest.Id;
            Refresh();
            return true;
        }
        catch (Exception refused) when (refused is FormatException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Say($"{Path.GetFileName(archive)} was not added to the registry: {refused.Message}", refused: true);
            return false;
        }
    }

    /// <summary>Leaves <see cref="Unsigned"/> out of the registry.</summary>
    public void KeepOut() => Unsigned = null;

    private void Say(string note, bool refused)
    {
        Store.ForgetNote();
        Note = note;
        Refused = refused;
        Log.Write(refused ? LogSeverity.Warning : LogSeverity.Info, Source, note);
    }
}
