using System.Collections.Concurrent;
using System.Globalization;
using Abyss.Core;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels;

/// <summary>A package as the Package Manager's Store lists it.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Name">What a person reads it as.</param>
/// <param name="Publisher">Who publishes it.</param>
/// <param name="Version">Its newest version listed.</param>
/// <param name="Price">What it costs, said as a person reads it, or <c>Free</c>; <c>Owned</c> once the account has it.</param>
/// <param name="Has">The version the game has of it; null where it has none.</param>
public sealed record StoreRow(string Id, string Name, string Publisher, string? Version, string Price, string? Has);

/// <summary>
/// The Package Manager's Store: the Abyss Engine website's packages, most downloaded first, filtered
/// by the search text; a chosen one is shown with its versions and dependencies, and Get or Install
/// adds it to the game.
/// </summary>
/// <remarks>
/// <para>
/// Packages come through the registry, the editor's cache of downloads. The version and each
/// dependency the registry lacks are downloaded, checked against the size and SHA-256 the website
/// signed, added to the registry as Add from File adds one, and installed from there with their
/// dependencies, as the Abyss Registry's packages are. A free package the account does not own yet,
/// or a free dependency, is added to its My Assets first; a paid one is bought on the website.
/// </para>
/// <para>
/// Signed out, the store shows what anyone sees and the engine's packages install as they are;
/// anything else asks to sign in. Signed in, it shows the account's view, as the website does.
/// </para>
/// <para>
/// Interface thread, except for the website; its answers reach the interface at <see cref="Pump"/>.
/// </para>
/// </remarks>
public sealed class StoreViewModel
{
    /// <summary>What <see cref="WhyNot"/> says of a package only an account gets.</summary>
    public const string SignInFirst = "Sign in to get it.";

    private const string Source = "packages";

    /// <summary>How long typing rests before the store is searched for it.</summary>
    private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(350);

    private readonly Func<AccountViewModel> _account;
    private readonly Func<PackageRegistry> _registry;
    private readonly Func<IReadOnlyList<RegisteredPackage>> _registered;
    private readonly Func<string, string, bool> _install;
    private readonly Func<string, string?> _has;
    private readonly ConcurrentQueue<Action> _landed = new();
    private readonly List<StoreItem> _items = [];
    private string _search = string.Empty;
    private string? _searched;
    private long _typedAt;
    private long _asked;
    private int _page;
    private int _pages;
    private string? _picked;
    private long _pickAsked;
    private readonly Dictionary<string, StoreItem> _online = new(StringComparer.Ordinal);
    private readonly List<StoreItem> _assets = [];
    private long _assetsAsked;
    private string? _readAs;
    private readonly Dictionary<string, IconPicture?> _icons = new(StringComparer.Ordinal);
    private readonly HashSet<string> _iconsAsked = new(StringComparer.Ordinal);
    private int _iconsRead;

    /// <param name="account">The editor's sign-in, whose website and token the store is asked with.</param>
    /// <param name="registry">The registry downloads go into, as it is each time.</param>
    /// <param name="registered">What the registry has, as last read, which needs no download.</param>
    /// <param name="install">Installs a version the registry has of a package into the game, with what it needs; whether it did.</param>
    /// <param name="has">The version the game has of a package; null where it has none.</param>
    /// <param name="downloads">The folder files are downloaded into before the registry takes them.</param>
    public StoreViewModel(
        Func<AccountViewModel> account,
        Func<PackageRegistry> registry,
        Func<IReadOnlyList<RegisteredPackage>> registered,
        Func<string, string, bool> install,
        Func<string, string?> has,
        string? downloads = null)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(registered);
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(has);
        _account = account;
        _registry = registry;
        _registered = registered;
        _install = install;
        _has = has;
        Downloads = downloads ?? Path.Combine(Path.GetTempPath(), "AbyssEngine", "Downloads");
    }

    /// <summary>The folder files are downloaded into before the registry takes them.</summary>
    internal string Downloads { get; set; }

    /// <summary>The files of store pages' media, downloaded as they are shown or played, kept in <c>media</c> in <see cref="Downloads"/>.</summary>
    public StoreMediaFiles MediaFiles => _mediaFiles ??= new StoreMediaFiles(
        Path.Combine(Downloads, "media"),
        (url, file, most, cancellationToken) => Account.Site.MediaAsync(url, file, most, cancellationToken));

    private StoreMediaFiles? _mediaFiles;

    /// <summary>The pictures of packages' READMEs and store pages, read as they are shown; those of the web in <see cref="MediaFiles"/>.</summary>
    public MediaPictures Pictures => _pictures ??= new MediaPictures(MediaFiles);

    private MediaPictures? _pictures;

    /// <summary>What is typed to search the store for: its packages' names, ids, descriptions and keywords.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (value == _search)
            {
                return;
            }

            _search = value;
            _typedAt = Environment.TickCount64;
        }
    }

    /// <summary>The packages listed, as far as the pages read so far go.</summary>
    public IReadOnlyList<StoreRow> Rows => [.. _items.Select(Row)];

    /// <summary>How many packages match, all pages counted.</summary>
    public int Count { get; private set; }

    /// <summary>Whether a page of packages is being asked for.</summary>
    public bool Loading { get; private set; }

    /// <summary>Whether there are more pages to list, with <see cref="More"/>.</summary>
    public bool HasMore => _page < _pages;

    /// <summary>Why the store could not be listed; null when it was.</summary>
    public string? Problem { get; private set; }

    /// <summary>The package picked, by id; null for none.</summary>
    public string? Picked
    {
        get => _picked;
        set
        {
            if (value == _picked)
            {
                return;
            }

            _picked = value;
            Item = value is null ? null : _items.FirstOrDefault(item => item.Id == value);
            ItemProblem = null;
            if (value is not null)
            {
                ReadPicked(value);
            }
        }
    }

    /// <summary>The package picked, with its versions and what it needs once they are read.</summary>
    public StoreItem? Item { get; private set; }

    /// <summary>Why the package picked could not be read; null when it was.</summary>
    public string? ItemProblem { get; private set; }

    /// <summary>The package being got, by id, while it downloads; null while none is.</summary>
    public string? Getting { get; private set; }

    /// <summary>What the last Get did, or why it did not; null before one.</summary>
    public string? Note { get; private set; }

    /// <summary>Whether <see cref="Note"/> says why something was not done.</summary>
    public bool Refused { get; private set; }

    /// <summary>The account the store is browsed as, and its website.</summary>
    public AccountViewModel Account => _account();

    /// <summary>
    /// What Get says for the package picked: <c>Install</c> for one the account may download - the engine's, its
    /// own, one it owns - <c>Get</c> for a free one it does not own yet, and null for one it can do neither with,
    /// as <see cref="WhyNot"/> says.
    /// </summary>
    public string? Action => Item is not { } item || WhyNot is not null ? null : item.ByEngine || item.Owned ? "Install" : "Get";

    /// <summary>Why the package picked cannot be got from here; null where it can.</summary>
    public string? WhyNot
    {
        get
        {
            if (Item is not { } item)
            {
                return null;
            }

            if (item.Blocked)
            {
                return "It is blocked: nobody downloads it.";
            }

            if (item.LatestVersion is null)
            {
                return "It has no version listed yet.";
            }

            if (item.Price is { } price && !item.Owned)
            {
                return $"It costs {PriceOf(price, item.Currency)}: buy it on the website, then install it here.";
            }

            if (_has(item.Id) is { } has)
            {
                return $"The game has it, at {has}: In Project changes its version.";
            }

            return !item.ByEngine && !item.Owned && Account.State is not AccountState.SignedIn ? SignInFirst : null;
        }
    }

    /// <summary>The version the game has of a package; null where it has none.</summary>
    public string? HasOf(string id) => _has(id);

    /// <summary>Whether the package picked is made for this editor's engine, as the store says; true where it says nothing.</summary>
    public bool EngineFits => Item?.EngineRange is not { } range || (PackageVersion.Parse(EngineVersion.Current) is { } current && current.Satisfies(range));

    /// <summary>The website's page of the package picked.</summary>
    public Uri? Page => Item is { } item ? Account.Site.Page(PagePathOf(item.Id)) : null;

    /// <summary>Opens the website's page of the package picked in the browser.</summary>
    public void OpenPage()
    {
        if (Item is { } item)
        {
            Account.OpenPage(PagePathOf(item.Id));
        }
    }

    private static string PagePathOf(string id) => $"/store/packages/{Uri.EscapeDataString(id)}";

    /// <summary>Lists the store from its first page, as it is opened, and again where a search failed.</summary>
    public void Open()
    {
        if (!Loading && (_searched is null || Problem is not null || _searched != _search))
        {
            List(1);
        }
    }

    /// <summary>Lists the next page of what matches, under what is listed.</summary>
    public void More()
    {
        if (!Loading && HasMore)
        {
            List(_page + 1);
        }
    }

    /// <summary>Forgets what the last Get said, once the Package Manager says something since.</summary>
    public void ForgetNote()
    {
        if (Getting is null)
        {
            Note = null;
            Refused = false;
        }
    }

    /// <summary>
    /// Takes in what the website said since the last frame, and searches for what was typed once typing rests; what
    /// the account owns read again once it signs in or out.
    /// </summary>
    public void Pump()
    {
        while (_landed.TryDequeue(out Action? landed))
        {
            landed();
        }

        string? token = Account.Token;
        if (token != _readAs)
        {
            _readAs = token;
            if (_assetsAsked > 0)
            {
                ReadAssets();
            }
        }

        if (_searched is not null && _search != _searched && Environment.TickCount64 - _typedAt >= Rest.TotalMilliseconds)
        {
            List(1);
        }
    }

    /// <summary>
    /// Gets <paramref name="version"/> of the package picked into the game, in the background: added to My Assets
    /// where it is free and not owned yet, downloaded with what it needs into the registry, and installed from
    /// there; said in <see cref="Note"/>.
    /// </summary>
    public void Get(string version)
    {
        if (Item is not { } item || Getting is not null || Action is null)
        {
            return;
        }

        bool acquire = Account.Token is not null && !item.ByEngine && !item.Owned;
        Run(item.Id, item.Name, version, acquire, acquiresNeeded: true, got =>
        {
            if (!got)
            {
                return;
            }

            // The install says what it did, or why not, in the Package Manager's own note.
            Note = null;
            _install(item.Id, version);

            // The account owns it now, where it was got free.
            if (!item.ByEngine)
            {
                int at = _items.FindIndex(listed => listed.Id == item.Id);
                if (at >= 0)
                {
                    _items[at] = _items[at] with { Owned = true };
                }

                if (Item?.Id == item.Id)
                {
                    Item = Item with { Owned = true };
                }

                if (acquire)
                {
                    ReadAssets();
                }
            }
        });
    }

    /// <summary>
    /// Downloads <paramref name="version"/> of the game's package <paramref name="id"/>, with what it needs, into the
    /// registry, in the background, to update the game's copy to from there; <paramref name="then"/> is told whether
    /// it was, on the interface thread.
    /// </summary>
    /// <param name="id">The package.</param>
    /// <param name="version">Its version.</param>
    /// <param name="then">Told whether it was downloaded.</param>
    /// <param name="acquires">
    /// Whether a free package it needs that the account does not own yet is added to its My Assets; else the
    /// download stops there, saying so.
    /// </param>
    public void Download(string id, string version, Action<bool> then, bool acquires = true)
    {
        ArgumentNullException.ThrowIfNull(then);
        if (Getting is not null)
        {
            return;
        }

        Run(id, _online.TryGetValue(id, out StoreItem? known) ? known.Name : id, version, acquire: false, acquiresNeeded: acquires, got =>
        {
            Note = got ? null : Note;
            then(got);
        });
    }

    /// <summary>The newest version the website lists of a package it was asked of; null where it lists none, or has not said.</summary>
    public string? LatestOf(string id) =>
        _online.TryGetValue(id, out StoreItem? item) ? item.Versions.FirstOrDefault() ?? item.LatestVersion : null;

    /// <summary>The versions the website lists of a package it was asked of, newest first; none where it has not said.</summary>
    public IReadOnlyList<string> VersionsOf(string id) => _online.TryGetValue(id, out StoreItem? item) ? item.Versions : [];

    /// <summary>
    /// Asks the website, in the background, of each of the game's packages: the versions it lists, for Updates.
    /// Signed out, it says of the engine's and the other Public ones; a package it has not is left out.
    /// </summary>
    /// <returns>Done once the website has answered of each, and what it said is taken in at <see cref="Pump"/>.</returns>
    public Task Watch(IEnumerable<string> ids)
    {
        AbyssSite site = Account.Site;
        string? token = Account.Token;
        List<Task> answered = [];
        foreach (string id in ids.Distinct(StringComparer.Ordinal))
        {
            var taken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            answered.Add(taken.Task);
            _ = Task.Run(async () =>
            {
                try
                {
                    StoreItem read = await site.PackageAsync(id, token, CancellationToken.None).ConfigureAwait(false);
                    _landed.Enqueue(() =>
                    {
                        _online[id] = read;
                        taken.TrySetResult();
                    });
                }
                catch (SiteException unread)
                {
                    Log.Write(LogSeverity.Info, Source, $"{site.Address.Host} said nothing of {id}'s versions: {unread.Message}");
                    taken.TrySetResult();
                }
            });
        }

        return Task.WhenAll(answered);
    }

    /// <summary>How large a package's icon is read, in pixels a side: as large as the window draws one.</summary>
    public const int IconSize = 64;

    /// <summary>
    /// A package's icon, the store's, its pixels once read: asked of the website the first time it is wanted, in the
    /// background; null while it is read, and for a package with none.
    /// </summary>
    public IconPicture? IconOf(string id)
    {
        if (_icons.TryGetValue(id, out IconPicture? icon))
        {
            return icon;
        }

        if (_iconsAsked.Add(id))
        {
            ReadIcon(id);
        }

        return null;
    }

    /// <summary>Downloads a package's icon and reads its pixels, in the background; kept beside the downloads.</summary>
    private void ReadIcon(string id)
    {
        AbyssSite site = Account.Site;
        string folder = Path.Combine(Downloads, "icons");
        _ = Task.Run(async () =>
        {
            byte[]? pixels = null;
            try
            {
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, id);
                if (await site.IconAsync(id, file, CancellationToken.None).ConfigureAwait(false))
                {
                    pixels = WindowsIcon.Pixels(file, IconSize);
                }
            }
            catch (Exception unread) when (unread is SiteException or AbyssException or IOException or UnauthorizedAccessException)
            {
                Log.Write(LogSeverity.Info, Source, $"{id}'s icon is not shown: {unread.Message}");
            }

            _landed.Enqueue(() => _icons[id] = pixels is null ? null : new IconPicture(IconSize, pixels, null, ++_iconsRead));
        });
    }

    /// <summary>The packages the account owns on the website, as last read; none signed out.</summary>
    public IReadOnlyList<StoreItem> Assets => Account.Token is null ? [] : _assets;

    /// <summary>Whether what the account owns is being read.</summary>
    public bool AssetsLoading { get; private set; }

    /// <summary>Why what the account owns could not be read; null when it was.</summary>
    public string? AssetsProblem { get; private set; }

    /// <summary>Reads, in the background, every package the account owns, for My Assets; nothing signed out.</summary>
    /// <returns>Done once what the website said is taken in at <see cref="Pump"/>, or was not to be asked.</returns>
    public Task ReadAssets()
    {
        long asked = ++_assetsAsked;
        if (Account.Token is not { } token)
        {
            _assets.Clear();
            AssetsLoading = false;
            AssetsProblem = null;
            return Task.CompletedTask;
        }

        AbyssSite site = Account.Site;
        AssetsLoading = true;
        AssetsProblem = null;
        var taken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Run(async () =>
        {
            try
            {
                var owned = new List<StoreItem>();
                for (int page = 1, pages = 1; page <= pages && page <= 20; page++)
                {
                    StoreListing listed = await site.AssetsAsync(page, token, CancellationToken.None).ConfigureAwait(false);
                    owned.AddRange(listed.Items);
                    pages = listed.Pages;
                }

                _landed.Enqueue(() =>
                {
                    if (asked == _assetsAsked)
                    {
                        _assets.Clear();
                        _assets.AddRange(owned);
                        AssetsLoading = false;
                    }

                    taken.TrySetResult();
                });
            }
            catch (SiteException unread)
            {
                _landed.Enqueue(() =>
                {
                    if (asked == _assetsAsked)
                    {
                        AssetsLoading = false;
                        AssetsProblem = unread.Message;
                    }

                    taken.TrySetResult();
                });
            }
        });

        return taken.Task;
    }

    /// <summary>
    /// A package got in the background: added to My Assets first where <paramref name="acquire"/> says, downloaded
    /// with what it needs - each free one the account does not own added too where
    /// <paramref name="acquiresNeeded"/> says, else refused - and put into the registry on the interface thread; said in <see cref="Note"/>, and
    /// <paramref name="after"/> told whether it was.
    /// </summary>
    private void Run(string id, string name, string version, bool acquire, bool acquiresNeeded, Action<bool> after)
    {
        Getting = id;
        Note = $"Getting {name} {version}…";
        Refused = false;
        string? token = Account.Token;
        AbyssSite site = Account.Site;
        Dictionary<string, IReadOnlyList<RegisteredVersion>> registered = _registered().ToDictionary(package => package.Id, package => package.Versions, StringComparer.Ordinal);
        IReadOnlyList<PackageSigner> signers = _registry().Signers;
        _ = Task.Run(async () =>
        {
            try
            {
                if (acquire && token is not null)
                {
                    await site.AcquireAsync(id, token, CancellationToken.None).ConfigureAwait(false);
                }

                IReadOnlyList<Fetched> fetched = await FetchAsync(site, token, id, version, registered, signers, acquiresNeeded).ConfigureAwait(false);
                _landed.Enqueue(() =>
                {
                    bool added = AddAll(name, version, fetched);
                    Getting = null;
                    after(added);
                });
            }
            catch (Exception failed) when (failed is SiteException or StoreRefusedException or FormatException or IOException or UnauthorizedAccessException)
            {
                _landed.Enqueue(() =>
                {
                    Fail(name, version, failed.Message);
                    after(false);
                });
            }
        });
    }

    /// <summary>The package a person reads a row as, the game's version of it marked.</summary>
    private StoreRow Row(StoreItem item) =>
        new(item.Id, item.Name, item.Publisher, item.LatestVersion, item.Owned ? "Owned" : item.Price is { } price ? PriceOf(price, item.Currency) : "Free", _has(item.Id));

    private static string PriceOf(decimal price, string? currency) =>
        currency is null or "USD" ? string.Create(CultureInfo.InvariantCulture, $"${price:0.00}") : string.Create(CultureInfo.InvariantCulture, $"{price:0.00} {currency}");

    private void List(int page)
    {
        long asked = ++_asked;
        string search = _search;
        _searched = search;
        Loading = true;
        Problem = null;
        if (page == 1)
        {
            _items.Clear();
            _page = 0;
            _pages = 0;
        }

        AbyssSite site = Account.Site;
        string? token = Account.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                StoreListing listed = await site.PackagesAsync(search.Trim(), page, token, CancellationToken.None).ConfigureAwait(false);
                _landed.Enqueue(() =>
                {
                    if (asked != _asked)
                    {
                        return;
                    }

                    _items.AddRange(listed.Items.Where(item => _items.All(had => had.Id != item.Id)));
                    _page = listed.Page;
                    _pages = listed.Pages;
                    Count = listed.Count;
                    Loading = false;
                    if (_picked is not null && Item is null)
                    {
                        Item = _items.FirstOrDefault(item => item.Id == _picked);
                    }
                });
            }
            catch (SiteException unlisted)
            {
                _landed.Enqueue(() =>
                {
                    if (asked == _asked)
                    {
                        Loading = false;
                        Problem = unlisted.Message;
                    }
                });
            }
        });
    }

    /// <summary>Reads the package picked whole, its versions and what it needs, in the background.</summary>
    private void ReadPicked(string id)
    {
        long asked = ++_pickAsked;
        AbyssSite site = Account.Site;
        string? token = Account.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                StoreItem read = await site.PackageAsync(id, token, CancellationToken.None).ConfigureAwait(false);
                _landed.Enqueue(() =>
                {
                    if (asked == _pickAsked && _picked == id)
                    {
                        Item = read;
                    }
                });
            }
            catch (SiteException unread)
            {
                _landed.Enqueue(() =>
                {
                    if (asked == _pickAsked && _picked == id)
                    {
                        ItemProblem = unread.Message;
                    }
                });
            }
        });
    }

    /// <summary>
    /// A version of a package, and each package it needs, that the registry has no version of to do, downloaded:
    /// the website resolves each to a version and signs its file's link; a free one the account does not own yet,
    /// needed, is added to its My Assets.
    /// </summary>
    private async Task<IReadOnlyList<Fetched>> FetchAsync(AbyssSite site, string? token, string id, string version, Dictionary<string, IReadOnlyList<RegisteredVersion>> registered, IReadOnlyList<PackageSigner> signers, bool acquires)
    {
        Directory.CreateDirectory(Downloads);
        var fetched = new List<Fetched>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var wanted = new Queue<(string Id, string? Version, string? Range)>([(id, version, null)]);
        while (wanted.TryDequeue(out (string Id, string? Version, string? Range) next))
        {
            if (!seen.Add(next.Id))
            {
                continue;
            }

            // What the registry has already, the version itself or one in the range, is installed from there.
            if (registered.TryGetValue(next.Id, out IReadOnlyList<RegisteredVersion>? versions)
                && versions.LastOrDefault(had => next.Version is { } exact ? had.Version == exact : PackageVersion.Parse(had.Version) is { } at && at.Satisfies(next.Range!)) is { } kept)
            {
                Want(wanted, kept.Manifest);
                continue;
            }

            ResolvedDownload resolved = await site.ResolveAsync(next.Id, next.Version, next.Range, token, CancellationToken.None).ConfigureAwait(false);
            if (resolved.Refusal == "NotOwned" && token is not null && next.Id != id)
            {
                if (!acquires)
                {
                    throw new StoreRefusedException($"{id} needs {next.Id}, which the account does not own: get it in the Package Manager first.");
                }

                StoreItem needed = await site.PackageAsync(next.Id, token, CancellationToken.None).ConfigureAwait(false);
                if (needed.Price is { } price)
                {
                    throw new StoreRefusedException($"{id} needs {needed.Name}, which costs {PriceOf(price, needed.Currency)}: buy it on the website first.");
                }

                await site.AcquireAsync(next.Id, token, CancellationToken.None).ConfigureAwait(false);
                resolved = await site.ResolveAsync(next.Id, next.Version, next.Range, token, CancellationToken.None).ConfigureAwait(false);
            }

            if (resolved is not { Download: { } ticket, Version: { } chosen })
            {
                throw new StoreRefusedException(resolved.Refusal == "SignInNeeded"
                    ? $"Sign in to get {next.Id}."
                    : resolved.Why ?? $"{next.Id} cannot be had.");
            }

            string file = Path.Combine(Downloads, $"{next.Id}-{chosen}-{Guid.NewGuid():N}{PackageArchive.Extension}");
            await site.DownloadAsync(ticket, file, CancellationToken.None).ConfigureAwait(false);
            PackageInArchive read;
            try
            {
                read = PackageArchive.Read(file, signers);
            }
            catch (FormatException)
            {
                File.Delete(file);
                throw;
            }

            // Kept only where the website signed it: the file comes from where files are kept, not from the website.
            if (!read.Signature.IsTrusted)
            {
                File.Delete(file);
                throw new StoreRefusedException(read.Signature.Key is { } key
                    ? $"The file the website gave for {next.Id} {chosen} is signed with a key this editor does not trust ({key})."
                    : $"The file the website gave for {next.Id} {chosen} is not signed by the website.");
            }

            PackageManifest manifest = read.Manifest;
            if (manifest.Id != next.Id || manifest.Version != chosen)
            {
                File.Delete(file);
                throw new StoreRefusedException($"The file the website gave for {next.Id} {chosen} is {manifest.Id} {manifest.Version}.");
            }

            fetched.Add(new Fetched(next.Id, chosen, file));
            Want(wanted, manifest);
        }

        return fetched;

        static void Want(Queue<(string, string?, string?)> wanted, PackageManifest manifest)
        {
            foreach ((string need, string range) in manifest.Dependencies)
            {
                wanted.Enqueue((need, null, range));
            }
        }
    }

    /// <summary>What was downloaded, into the registry, the downloads emptied; whether it all went in.</summary>
    private bool AddAll(string name, string version, IReadOnlyList<Fetched> fetched)
    {
        try
        {
            PackageRegistry registry = _registry();
            foreach (Fetched one in fetched)
            {
                registry.Add(one.File);
                Log.Write(LogSeverity.Info, Source, $"Downloaded {one.Id} {one.Version} into the registry");
            }
        }
        catch (Exception refused) when (refused is FormatException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Fail(name, version, refused.Message);
            return false;
        }
        finally
        {
            foreach (Fetched one in fetched)
            {
                try
                {
                    File.Delete(one.File);
                }
                catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
                {
                    Log.Write(LogSeverity.Info, Source, $"{one.File} was left behind: {kept.Message}");
                }
            }
        }

        return true;
    }

    private void Fail(string name, string version, string why)
    {
        Getting = null;
        Note = $"{name} {version} was not got: {why}";
        Refused = true;
        Log.Write(LogSeverity.Warning, Source, Note);
    }

    private sealed record Fetched(string Id, string Version, string File);
}

/// <summary>The store would not give what was asked, saying why: a package paid for, one only signed in.</summary>
public sealed class StoreRefusedException : Exception
{
    /// <summary>Says why.</summary>
    public StoreRefusedException(string message)
        : base(message)
    {
    }
}
