using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>What a download of an add-on is doing.</summary>
public enum AddOnDownloadState
{
    /// <summary>Its bytes are arriving.</summary>
    Downloading,

    /// <summary>All of it arrived, and its length and SHA-256 are being checked.</summary>
    Checking,

    /// <summary>It is the add-on its list names, and attached: what is in it is found from now on.</summary>
    Attached,

    /// <summary>It stopped, and <see cref="AddOnDownload.Problem"/> says why; what arrived is kept for the next download to go on from.</summary>
    Failed,

    /// <summary>The game canceled it; what arrived is kept for the next download to go on from.</summary>
    Cancelled,
}

/// <summary>
/// A download of an add-on from the game's content address into the player's folder
/// (<see cref="PackAccess.Download"/>): how far it has got, read each frame, and awaited, which ends
/// once it is attached, has failed or was canceled. A group's add-on with string tables comes with
/// its strings in the language in use, an add-on of their own: one download of both, its size and
/// progress theirs together, attached once both are.
/// </summary>
/// <example>
/// <code>
/// AddOnDownload bonus = flow.Packs.Download(addOn);
/// bar.Value = bonus.Progress;
/// if (await bonus == AddOnDownloadState.Attached) { ... }
/// </code>
/// </example>
public sealed class AddOnDownload
{
    private readonly TaskCompletionSource<AddOnDownloadState> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _cancel = new();
    private long _received;
    private int _state;
    private string? _problem;

    internal AddOnDownload(AddOn addOn) => AddOn = addOn;

    /// <summary>A download of an add-on and its strings together, as its parts go.</summary>
    internal AddOnDownload(AddOn addOn, IReadOnlyList<AddOnDownload> parts)
        : this(addOn) => Parts = parts;

    /// <summary>The add-on, as its list names it.</summary>
    public AddOn AddOn { get; }

    /// <summary>What it is doing: downloading while a part is, then checking.</summary>
    public AddOnDownloadState State =>
        Parts.Count > 0 && !_done.Task.IsCompleted
            ? Parts.Any(part => part.State == AddOnDownloadState.Downloading) ? AddOnDownloadState.Downloading : AddOnDownloadState.Checking
            : (AddOnDownloadState)Volatile.Read(ref _state);

    /// <summary>How many of its bytes are on the computer, what an earlier download left included.</summary>
    public long Received => Parts.Count > 0 ? Parts.Sum(part => part.Received) : Interlocked.Read(ref _received);

    /// <summary>How many bytes it is, as its list says: with its strings, theirs too.</summary>
    public long Size => Parts.Count > 0 ? Parts.Sum(part => part.Size) : AddOn.Size;

    /// <summary>The downloads it is made of: the add-on's own and its strings'; none for one alone.</summary>
    internal IReadOnlyList<AddOnDownload> Parts { get; } = [];

    /// <summary>How far it has got, from 0 to 1.</summary>
    public float Progress =>
        State == AddOnDownloadState.Attached ? 1f
        : Size <= 0 ? 0f
        : Math.Clamp(Received / (float)Size, 0f, 1f);

    /// <summary>Why it failed; null while it has not.</summary>
    public string? Problem => Volatile.Read(ref _problem);

    /// <summary>Whether it has ended: attached, failed or canceled.</summary>
    public bool IsDone => State is AddOnDownloadState.Attached or AddOnDownloadState.Failed or AddOnDownloadState.Cancelled;

    /// <summary>What it ends as, once it has.</summary>
    public Task<AddOnDownloadState> Ended => _done.Task;

    /// <summary>Stops it; what arrived is kept for the next download of the add-on to go on from.</summary>
    public void Cancel()
    {
        _cancel.Cancel();
        foreach (AddOnDownload part in Parts)
        {
            part.Cancel();
        }
    }

    /// <summary>Waits for it to end, and gives what it ended as.</summary>
    public TaskAwaiter<AddOnDownloadState> GetAwaiter() => _done.Task.GetAwaiter();

    internal CancellationToken Cancelling => _cancel.Token;

    internal void Got(long bytes) => Interlocked.Exchange(ref _received, bytes);

    internal void Now(AddOnDownloadState state) => Volatile.Write(ref _state, (int)state);

    /// <summary>Ends it, on the engine thread, so what awaits it finds the game as it left it.</summary>
    internal void End(AddOnDownloadState state, string? problem = null)
    {
        Volatile.Write(ref _problem, problem);
        Now(state);
        _done.TrySetResult(state);
    }

    /// <summary>Ends one made of parts once every part has: attached where all are, else as the first that failed or was canceled says. Says whether it ended.</summary>
    internal bool Settle()
    {
        if (_done.Task.IsCompleted || !Parts.All(part => part.IsDone))
        {
            return _done.Task.IsCompleted;
        }

        AddOnDownload? stopped = Parts.FirstOrDefault(part => part.State == AddOnDownloadState.Failed)
            ?? Parts.FirstOrDefault(part => part.State != AddOnDownloadState.Attached);
        End(stopped?.State ?? AddOnDownloadState.Attached, stopped?.Problem);
        return true;
    }
}

/// <summary>
/// A built game's downloads of its add-ons: the list at its content address read as it starts and
/// kept in the player's folder, each download made there and checked before it is attached in place
/// of an older build, and what it downloaded that no list names any more taken away.
/// </summary>
/// <remarks>
/// <para>
/// What arrives off the engine thread is landed on it, as the game's async code steps
/// (<see cref="World.StepAsync"/>): the list gone by, a pack attached, a download ended.
/// </para>
/// <para>
/// <b>In a browser the page fetches</b>, as .NET has no sockets there: the engine's own calls to it
/// (<see cref="EngineScript"/>, in <c>abyss-web.js</c>) read the list, and fetch an add-on into the
/// page's disk at the same path as a desktop's, under <c>/data</c>, which the page keeps in the
/// browser's IndexedDB; the page works out its SHA-256, and says how far it has got each frame.
/// </para>
/// </remarks>
internal sealed class AddOnDownloads
{
    private const string Source = "add-ons";

    /// <summary>What the page calls the engine's own functions by, which no script of a game's can be called.</summary>
    private const string EngineScript = "#engine";

    /// <summary>What the folder of a game's downloads keeps of which files it downloaded.</summary>
    private const string RecordName = "downloads.json";

    /// <summary>How long a download may wait for its next bytes before it is said to have stopped.</summary>
    internal static TimeSpan Stall { get; set; } = TimeSpan.FromSeconds(30);

    private static HttpClient? s_http;

    private readonly World _world;
    private readonly ConcurrentQueue<Action> _landed = new();
    private readonly Dictionary<string, AddOnDownload> _going = new(StringComparer.Ordinal);

    /// <summary>The downloads of a group's add-on with its strings, ended as their parts end.</summary>
    private readonly List<AddOnDownload> _together = [];

    /// <summary>The downloads a browser's page is fetching, by the number it knows each by.</summary>
    private readonly Dictionary<uint, AddOnDownload> _inPage = [];

    /// <summary>The downloads the editor plays as the game plays with the project's add-ons, each with how long it has gone.</summary>
    private readonly Dictionary<AddOnDownload, System.Diagnostics.Stopwatch> _played = [];

    /// <summary>How many bytes a second a download the editor plays arrives at, 0 at once; null while it plays none.</summary>
    private long? _playedSpeed;
    private uint _fetched;
    private Uri? _address;
    private string _list = AddOnList.FileName;
    private string? _folder;
    private Task<bool> _checked = Task.FromResult(false);

    internal AddOnDownloads(World world) => _world = world;

    /// <summary>The folder add-ons are downloaded into: <c>addons</c> in the player's; null where the game has none.</summary>
    public string? Folder => _folder;

    /// <summary>Where they are downloaded from, as this platform reads the content address; null for none.</summary>
    public Uri? Address => _address;

    /// <summary>The last reading of the list at the content address: true where it was read, false where it could not be, or none was asked for.</summary>
    public Task<bool> Checked => _checked;

    private static HttpClient Http => s_http ??= Made();

    /// <summary>
    /// Goes by a game's settings, its version and its player's folder: the list kept from its
    /// content address gone by where it is newer than its main pack's, and read again there - its
    /// version's own, where the settings say so - where they say to check as it starts. An address
    /// the game was told, <paramref name="told"/>, stands in for its settings' - the editor's add-on
    /// server, as Build And Run starts it - and is read whether the settings check on start or not.
    /// </summary>
    public void Start(AddOnSettings settings, string version, string? folder, string? told = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(version);

        _address = told is { Length: > 0 }
            ? Uri.TryCreate(told.EndsWith('/') ? told : told + "/", UriKind.Absolute, out Uri? given) && given.Scheme is "http" or "https" ? given : null
            : settings.AddressFor(AddOnSettings.Platform, version);
        if (told is { Length: > 0 })
        {
            Log.Write(LogSeverity.Info, Source, _address is null
                ? $"the game was told to download its add-ons from {told}, which is not a whole http or https address, so it downloads none"
                : $"the game was told to download its add-ons from {_address} in place of its settings' address");
        }

        _list = settings.ListFor(version);
        _folder = folder;
        if (_folder is not null && File.Exists(Path.Combine(_folder, AddOnList.FileName)))
        {
            try
            {
                AddOnList kept = AddOnList.Parse(File.ReadAllText(Path.Combine(_folder, AddOnList.FileName)));
                if (kept.Game == _world.GameIdentity && kept.Built > _world.AddOns.Built)
                {
                    _world.ListAddOns(kept);
                }
            }
            catch (Exception unread) when (unread is FormatException or IOException)
            {
                Log.Write(LogSeverity.Warning, Source, $"the list of add-ons kept in {_folder} could not be read, so the main pack's is gone by: {unread.Message}");
            }
        }

        if (_address is not null && (settings.CheckOnStart || told is { Length: > 0 }))
        {
            Check();
        }
    }

    /// <summary>Lands what arrived since the last step, and how far the page's fetches have got: on the engine thread, between frames.</summary>
    public void Step()
    {
        for (int left = _landed.Count; left > 0 && _landed.TryDequeue(out Action? landed); left--)
        {
            landed();
        }

        foreach ((uint id, AddOnDownload download) in _inPage)
        {
            if (long.TryParse(JSCalls.Call(EngineScript, "fetched", $"[{id}]"), System.Globalization.CultureInfo.InvariantCulture, out long received) && received >= 0)
            {
                download.Got(received);
            }
        }

        _together.RemoveAll(download => download.Settle());

        foreach ((AddOnDownload download, System.Diagnostics.Stopwatch clock) in _played.ToArray())
        {
            if (download.Cancelling.IsCancellationRequested)
            {
                _played.Remove(download);
                download.End(AddOnDownloadState.Cancelled);
                continue;
            }

            long speed = _playedSpeed ?? 0;
            long received = speed == 0 ? download.Size : Math.Min(download.Size, (long)(clock.Elapsed.TotalSeconds * speed));
            download.Got(received);
            if (received >= download.Size)
            {
                _played.Remove(download);
                _world.AttachSimulated(download.AddOn.Name);
                Log.Write(LogSeverity.Info, Source, $"attached the add-on {download.AddOn.Name} from the project, downloaded as the game plays");
                download.End(AddOnDownloadState.Attached);
            }
        }
    }

    /// <summary>
    /// Plays downloads as the editor plays the game with the project's add-ons: each takes as long as
    /// the add-on's size at <paramref name="speed"/> bytes a second, at once for 0, and attaches it
    /// from the project; the list is the project's, read at once. Null stops, every download forgotten.
    /// </summary>
    internal void Simulate(long? speed)
    {
        _playedSpeed = speed;
        _played.Clear();
        _going.Clear();
        _together.Clear();
        _checked = Task.FromResult(speed is not null);
    }

    /// <summary>Reads the list at the content address again; ends true once it is gone by, false where it could not be read.</summary>
    public Task<bool> Check()
    {
        if (_world.Simulating)
        {
            return _checked = Task.FromResult(true);
        }

        if (_address is null)
        {
            return _checked = Task.FromResult(false);
        }

        var checking = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _checked = checking.Task;
        Uri list = new(_address, Uri.EscapeDataString(_list));
        if (Browser.IsHost)
        {
            _ = CheckInPage(checking, list);
            return _checked;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, list);
                request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
                using var waiting = new CancellationTokenSource(Stall);
                using HttpResponseMessage response = await Http.SendAsync(request, waiting.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                string json = await response.Content.ReadAsStringAsync(waiting.Token).ConfigureAwait(false);
                AddOnList read = AddOnList.Parse(json);
                _landed.Enqueue(() => checking.TrySetResult(Listed(read, json, list)));
            }
            catch (Exception failed) when (failed is HttpRequestException or OperationCanceledException or FormatException or IOException)
            {
                _landed.Enqueue(() =>
                {
                    Log.Write(LogSeverity.Warning, Source, $"the list of add-ons at {list} could not be read, so the one the game has is gone by: {failed.Message}");
                    checking.TrySetResult(false);
                });
            }
        });

        return _checked;
    }

    /// <summary>
    /// Downloads an add-on into the player's folder, or gives the download of it under way: one
    /// attached as the list names it ends at once, and one on the computer as it names it is
    /// attached from there. A group's add-on comes with its strings in the language in use, where
    /// they are not attached, as one download.
    /// </summary>
    public AddOnDownload Download(AddOn addOn)
    {
        ArgumentNullException.ThrowIfNull(addOn);

        AddOnDownload own = DownloadOne(addOn);
        if (_world.Localization.StringsOf(addOn) is not { } strings || _world.IsCurrent(strings))
        {
            return own;
        }

        AddOnDownload theirs = DownloadOne(strings);
        if (_together.Find(going => going.Parts[0] == own && going.Parts[1] == theirs) is { } together)
        {
            return together;
        }

        together = new AddOnDownload(addOn, [own, theirs]);
        if (!together.Settle())
        {
            _together.Add(together);
        }

        return together;
    }

    /// <summary>Downloads one add-on alone, or gives the download of it under way.</summary>
    private AddOnDownload DownloadOne(AddOn addOn)
    {
        if (_going.TryGetValue(addOn.Name, out AddOnDownload? going) && !going.IsDone && going.AddOn.Pack == addOn.Pack)
        {
            return going;
        }

        var download = new AddOnDownload(addOn);
        _going[addOn.Name] = download;
        if (_world.Simulating && !_world.IsAttached(addOn))
        {
            _played[download] = System.Diagnostics.Stopwatch.StartNew();
            return download;
        }

        if (_world.IsCurrent(addOn))
        {
            download.Got(addOn.Size);
            download.End(AddOnDownloadState.Attached);
            return download;
        }

        if (_folder is null)
        {
            download.End(AddOnDownloadState.Failed, $"the game has no player's folder to keep the add-on {addOn.Name} in");
            return download;
        }

        string file = Path.Combine(_folder, addOn.File);
        if (File.Exists(file) && StampOf(file)?.Pack == addOn.Pack && !_world.AttachedFrom(addOn).Contains(Path.GetFullPath(file), StringComparer.OrdinalIgnoreCase))
        {
            download.Got(addOn.Size);
            Attach(download, file);
            return download;
        }

        if (_address is null)
        {
            download.End(AddOnDownloadState.Failed, $"the game has no content address to download the add-on {addOn.Name} from");
            return download;
        }

        Uri from = new(_address, Uri.EscapeDataString(addOn.HostedFile));
        _ = Browser.IsHost ? FetchInPage(download, from, file) : Task.Run(() => Fetch(download, from, file));
        return download;
    }

    /// <summary>
    /// Takes an add-on away: detached, and the file the game downloaded of it deleted, with what a
    /// download left of it; one a store put beside the game is only detached. A group's add-on goes
    /// with its strings in every language. Says whether there was anything to take away.
    /// </summary>
    public bool Remove(AddOn addOn)
    {
        ArgumentNullException.ThrowIfNull(addOn);

        bool any = RemoveOne(addOn);
        if (addOn.Language is null)
        {
            foreach (AddOn strings in _world.AddOns.AddOns.Where(each => each.Language is not null && each.Group == addOn.Name))
            {
                any |= RemoveOne(strings);
            }
        }

        return any;
    }

    private bool RemoveOne(AddOn addOn)
    {
        if (_going.TryGetValue(addOn.Name, out AddOnDownload? going) && !going.IsDone)
        {
            going.Cancel();
        }

        if (_world.Simulating)
        {
            return _world.DetachSimulated(addOn.Name);
        }

        bool any = false;
        foreach (string path in _world.AttachedFrom(addOn))
        {
            any |= _world.UnmountPack(path);
        }

        if (_folder is not null)
        {
            string file = Path.Combine(_folder, addOn.File);
            any |= Deleted(file) | Deleted(file + ".part");
            Recorded(addOn.File, kept: false);
        }

        return any;
    }

    /// <summary>
    /// The bytes still to download of some add-ons, a group's with its strings in the language in
    /// use: none of one attached as its list names it or on the computer so, less what a download
    /// left of another.
    /// </summary>
    public long SizeToDownload(IEnumerable<AddOn> addOns)
    {
        ArgumentNullException.ThrowIfNull(addOns);

        long size = 0;
        foreach (AddOn addOn in addOns.SelectMany(addOn => _world.Localization.StringsOf(addOn) is { } strings ? [addOn, strings] : new[] { addOn }).Distinct())
        {
            if (_world.IsCurrent(addOn))
            {
                continue;
            }

            if (_world.Simulating)
            {
                size += addOn.Size;
                continue;
            }

            string? file = _folder is null ? null : Path.Combine(_folder, addOn.File);
            if (file is not null && File.Exists(file) && StampOf(file)?.Pack == addOn.Pack)
            {
                continue;
            }

            long left = file is not null && File.Exists(file + ".part") ? new FileInfo(file + ".part").Length : 0;
            size += Math.Max(0, addOn.Size - left);
        }

        return size;
    }

    /// <summary>The add-ons attached as another build than their list names: a newer one is there to download.</summary>
    public IReadOnlyList<AddOn> Updates => [.. _world.AddOns.AddOns.Where(addOn => _world.IsAttached(addOn) && !_world.IsCurrent(addOn))];

    /// <summary>Goes by a list read at the content address, keeps it, and takes away what the game downloaded that it no longer names; says whether it was gone by.</summary>
    private bool Listed(AddOnList read, string json, Uri list)
    {
        if (read.Game != _world.GameIdentity)
        {
            Log.Write(LogSeverity.Warning, Source, $"the list of add-ons at {list} is another game's, so the one the game has is gone by");
            return false;
        }

        _world.ListAddOns(read);
        if (_folder is not null)
        {
            try
            {
                Directory.CreateDirectory(_folder);
                File.WriteAllText(Path.Combine(_folder, AddOnList.FileName), json);
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                Log.Write(LogSeverity.Warning, Source, $"the list of add-ons could not be kept in {_folder}: {refused.Message}");
            }

            Tidy(read);
        }

        int updates = Updates.Count;
        Log.Write(LogSeverity.Info, Source, $"read the list of add-ons at {list}: {read.AddOns.Count} {(read.AddOns.Count == 1 ? "add-on" : "add-ons")}{(updates > 0 ? $", {updates} with a newer build to download" : string.Empty)}");
        return true;
    }

    /// <summary>Takes away what the game downloaded that a list it read no longer names, and what a download left of one, unless it is attached.</summary>
    private void Tidy(AddOnList read)
    {
        var named = new HashSet<string>(read.AddOns.Select(addOn => addOn.File), StringComparer.OrdinalIgnoreCase);
        var attached = new HashSet<string>(_world.Packs.Select(pack => pack.Path), StringComparer.OrdinalIgnoreCase);
        foreach (string file in Record())
        {
            string path = Path.GetFullPath(Path.Combine(_folder!, file));
            if (named.Contains(file) || attached.Contains(path))
            {
                continue;
            }

            Deleted(path);
            Recorded(file, kept: false);
            Log.Write(LogSeverity.Info, Source, $"took away {path}: the game downloaded it, and its add-ons no longer name it");
        }

        foreach (string part in Directory.EnumerateFiles(_folder!, "*" + Pack.Extension + ".part"))
        {
            if (!named.Contains(Path.GetFileNameWithoutExtension(part)))
            {
                Deleted(part);
            }
        }
    }

    /// <summary>Fetches an add-on into its file's <c>.part</c>, going on from what is there where the host can, checks it whole, and lands it.</summary>
    private async Task Fetch(AddOnDownload download, Uri from, string file)
    {
        AddOn addOn = download.AddOn;
        string part = file + ".part";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            long have = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (have > addOn.Size)
            {
                File.Delete(part);
                have = 0;
            }

            download.Got(have);
            if (have < addOn.Size || addOn.Size == 0)
            {
                using var stalled = CancellationTokenSource.CreateLinkedTokenSource(download.Cancelling);
                stalled.CancelAfter(Stall);
                using var request = new HttpRequestMessage(HttpMethod.Get, from);
                if (have > 0)
                {
                    request.Headers.Range = new RangeHeaderValue(have, null);
                }

                using HttpResponseMessage response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stalled.Token).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                bool resumed = have > 0 && response.StatusCode == HttpStatusCode.PartialContent;
                if (!resumed)
                {
                    have = 0;
                    download.Got(0);
                }

                await using Stream input = await response.Content.ReadAsStreamAsync(stalled.Token).ConfigureAwait(false);
                await using var output = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None);
                byte[] buffer = new byte[81920];
                int read;
                stalled.CancelAfter(Stall);
                while ((read = await input.ReadAsync(buffer, stalled.Token).ConfigureAwait(false)) > 0)
                {
                    have += read;
                    if (have > addOn.Size)
                    {
                        throw new InvalidDataException($"{from} is longer than the {addOn.Size:N0} bytes its list says");
                    }

                    await output.WriteAsync(buffer.AsMemory(0, read), stalled.Token).ConfigureAwait(false);
                    download.Got(have);
                    stalled.CancelAfter(Stall);
                }
            }

            download.Now(AddOnDownloadState.Checking);
            if (!AddOnList.Matches(addOn, part))
            {
                File.Delete(part);
                _landed.Enqueue(() => download.End(AddOnDownloadState.Failed, $"{from} is not the add-on {addOn.Name} its list names: its length or SHA-256 is another"));
                return;
            }

            _landed.Enqueue(() => Install(download, part, file));
        }
        catch (OperationCanceledException) when (download.Cancelling.IsCancellationRequested)
        {
            _landed.Enqueue(() => download.End(AddOnDownloadState.Cancelled));
        }
        catch (OperationCanceledException)
        {
            _landed.Enqueue(() => download.End(AddOnDownloadState.Failed, $"{from} stopped arriving for {Stall.TotalSeconds:0.#} s"));
        }
        catch (Exception failed) when (failed is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _landed.Enqueue(() => download.End(AddOnDownloadState.Failed, $"{from} could not be downloaded: {failed.Message}"));
        }
    }

    /// <summary>Reads the list at the content address through the page's fetch, in a browser; lands it, or why it could not be read.</summary>
    private async Task CheckInPage(TaskCompletionSource<bool> checking, Uri list)
    {
        try
        {
            string json = JSCalls.Read(
                await JSCalls.CallAsync(EngineScript, "fetchText", JSCalls.Write(writer => { writer.WriteStartArray(); writer.WriteStringValue(list.ToString()); writer.WriteEndArray(); })),
                JSCalls.ReadString) ?? string.Empty;
            AddOnList read = AddOnList.Parse(json);
            checking.TrySetResult(Listed(read, json, list));
        }
        catch (Exception failed) when (failed is JSException or FormatException)
        {
            Log.Write(LogSeverity.Warning, Source, $"the list of add-ons at {list} could not be read, so the one the game has is gone by: {failed.Message}");
            checking.TrySetResult(false);
        }
    }

    /// <summary>
    /// Fetches an add-on through the page's fetch, in a browser: into its file's <c>.part</c> on the
    /// page's disk, going on from what is there where the host can, its length and SHA-256 said by the
    /// page, then put in place as a desktop's is.
    /// </summary>
    private async Task FetchInPage(AddOnDownload download, Uri from, string file)
    {
        AddOn addOn = download.AddOn;
        string part = file + ".part";
        uint id = ++_fetched;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            long have = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (have > addOn.Size)
            {
                File.Delete(part);
                have = 0;
            }

            download.Got(have);
            _inPage[id] = download;
            using CancellationTokenRegistration stopping = download.Cancelling.Register(() => JSCalls.Call(EngineScript, "stopFetch", $"[{id}]"));
            string answer = await JSCalls.CallAsync(EngineScript, "fetchInto", JSCalls.Write(writer =>
            {
                writer.WriteStartArray();
                writer.WriteNumberValue(id);
                writer.WriteStringValue(from.ToString());
                writer.WriteStringValue(Path.GetFullPath(part).Replace('\\', '/'));
                writer.WriteNumberValue(have);
                writer.WriteNumberValue((long)Stall.TotalMilliseconds);
                writer.WriteEndArray();
            }));
            _inPage.Remove(id);
            (long size, string? sha256) = JSCalls.Read(answer, static (ref Utf8JsonReader reader) =>
            {
                long length = 0;
                string? hash = null;
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    string? name = reader.GetString();
                    reader.Read();
                    if (name == "size")
                    {
                        length = JSCalls.ReadLong(ref reader);
                    }
                    else if (name == "sha256")
                    {
                        hash = JSCalls.ReadString(ref reader);
                    }
                }

                return (length, hash);
            });

            download.Got(size);
            download.Now(AddOnDownloadState.Checking);
            bool matches = sha256 is null ? AddOnList.Matches(addOn, part) : size == addOn.Size && string.Equals(sha256, addOn.Sha256, StringComparison.OrdinalIgnoreCase);
            if (!matches)
            {
                File.Delete(part);
                download.End(AddOnDownloadState.Failed, $"{from} is not the add-on {addOn.Name} its list names: its length or SHA-256 is another");
                return;
            }

            Install(download, part, file);
        }
        catch (Exception failed) when (failed is JSException or IOException or UnauthorizedAccessException)
        {
            _inPage.Remove(id);
            if (download.Cancelling.IsCancellationRequested)
            {
                download.End(AddOnDownloadState.Cancelled);
            }
            else
            {
                download.End(AddOnDownloadState.Failed, failed.Message.Contains(from.ToString(), StringComparison.Ordinal) ? failed.Message : $"{from} could not be downloaded: {failed.Message}");
            }
        }
    }

    /// <summary>Puts a download checked in its file's place - the build attached from there let go of first - and attaches it.</summary>
    private void Install(AddOnDownload download, string part, string file)
    {
        string whole = Path.GetFullPath(file);
        try
        {
            if (_world.Packs.Any(pack => string.Equals(pack.Path, whole, StringComparison.OrdinalIgnoreCase)))
            {
                _world.UnmountPack(whole);
            }

            File.Move(part, file, overwrite: true);
            Recorded(download.AddOn.File, kept: true);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            download.End(AddOnDownloadState.Failed, $"the add-on {download.AddOn.Name} could not be put in {Path.GetDirectoryName(whole)}: {refused.Message}");
            return;
        }

        Attach(download, file);
    }

    /// <summary>Attaches an add-on's file of the game's, and ends its download as that went.</summary>
    private void Attach(AddOnDownload download, string file)
    {
        try
        {
            if (_world.WhyNotAttached(file) is { } why)
            {
                download.End(AddOnDownloadState.Failed, $"{why}, so it is not attached");
                return;
            }

            int entries = _world.MountPack(file);
            Log.Write(LogSeverity.Info, Source, $"attached the add-on {download.AddOn.Name} from {file}: {entries:N0} entries");
            download.End(AddOnDownloadState.Attached);
        }
        catch (Abyss.Native.AbyssException refused)
        {
            download.End(AddOnDownloadState.Failed, $"the add-on {download.AddOn.Name} could not be attached: {refused.Message}");
        }
    }

    /// <summary>The files the game downloaded into its folder, by name.</summary>
    private List<string> Record()
    {
        string record = Path.Combine(_folder!, RecordName);
        try
        {
            return File.Exists(record) && JsonDocument.Parse(File.ReadAllText(record)).RootElement is { ValueKind: JsonValueKind.Object } root
                && root.TryGetProperty("files", out JsonElement files) && files.ValueKind == JsonValueKind.Array
                ? [.. files.EnumerateArray().Where(file => file.ValueKind == JsonValueKind.String).Select(file => file.GetString()!)]
                : [];
        }
        catch (Exception unread) when (unread is JsonException or IOException)
        {
            return [];
        }
    }

    /// <summary>Keeps that the game downloaded a file, or forgets it.</summary>
    private void Recorded(string file, bool kept)
    {
        List<string> files = Record();
        files.RemoveAll(held => string.Equals(held, file, StringComparison.OrdinalIgnoreCase));
        if (kept)
        {
            files.Add(file);
        }

        try
        {
            Directory.CreateDirectory(_folder!);
            using var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("abyssDownloads", 1);
                writer.WriteStartArray("files");
                foreach (string held in files.Order(StringComparer.OrdinalIgnoreCase))
                {
                    writer.WriteStringValue(held);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            File.WriteAllBytes(Path.Combine(_folder!, RecordName), buffer.ToArray());
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"which add-ons were downloaded could not be kept in {_folder}: {refused.Message}");
        }
    }

    private static bool Deleted(string file)
    {
        try
        {
            if (!File.Exists(file))
            {
                return false;
            }

            File.Delete(file);
            return true;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{file} could not be taken away: {refused.Message}");
            return false;
        }
    }

    private static PackStamp? StampOf(string file)
    {
        try
        {
            using Pack pack = Pack.Open(file);
            return PackStamp.Of(pack);
        }
        catch (Abyss.Native.AbyssException)
        {
            return null;
        }
    }

    private static HttpClient Made()
    {
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AbyssEngine", EngineVersion.Current));
        return http;
    }
}

public sealed partial class World
{
    private AddOnDownloads? _downloads;

    /// <summary>The game's downloads of its add-ons; see <see cref="PackAccess.Download"/>.</summary>
    internal AddOnDownloads Downloads => _downloads ??= new AddOnDownloads(this);
}
