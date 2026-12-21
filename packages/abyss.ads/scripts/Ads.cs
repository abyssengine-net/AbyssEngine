using Abyss.Core;

namespace Abyss.Ads;

/// <summary>What <see cref="Ads"/> needs of the game besides its network: the clock it waits by, and the game's sound.</summary>
internal interface IAdsHost
{
    /// <summary>Now, by the wall's clock.</summary>
    DateTimeOffset Now { get; }

    /// <summary>Waits <paramref name="time"/> by the wall's clock; cancelled by <paramref name="stopping"/>.</summary>
    Task Wait(TimeSpan time, CancellationToken stopping);

    /// <summary>Whether every sound the game plays is muted.</summary>
    bool Muted { get; set; }

    /// <summary>Tells the display what the banner covers, which the safe area keeps clear of; <see cref="SafeArea.None"/> for nothing.</summary>
    void Cover(SafeArea covered);
}

/// <summary>
/// The game's ads, a world service: full-screen ads shown by their slots, a banner, and the player's
/// consent. Got with <c>world.Services.Get&lt;Ads&gt;()</c>, where the Ads package is in the game.
/// </summary>
/// <remarks>
/// <para>
/// <b>Loading ahead.</b> Each full-screen slot of Project Settings > Ads has an ad loaded for it from
/// the game's start, and again once it was shown or ran out, so <see cref="Show"/> shows one at once:
/// <see cref="IsReady"/> says whether one is loaded, to offer a Watch Ad button only then. A load that
/// failed is tried again after 2 seconds, then after twice as long each time, up to about a minute.
/// </para>
/// <para>
/// <b>Consent.</b> Nothing is loaded before the network says ads may be asked of it: where the law
/// needs the player's consent, once they answered its form, which <see cref="AskConsent"/> shows, as
/// the game starts unless Project Settings > Ads says otherwise. <see cref="PrivacyOptionsNeeded"/>
/// says when the game must offer a button that opens it again.
/// </para>
/// <para>
/// <b>While a full-screen ad shows</b>, <see cref="FullScreen"/> is true, and the game's sound is
/// muted and put back as it was once the ad closes. The game goes on beneath it: one that should stop
/// pauses itself.
/// </para>
/// <para>
/// The network is picked as the game starts: Test Ads in the editor, else the one a network's package
/// added for where the game runs. Where none runs, as on a desktop, nothing is shown:
/// <see cref="Show"/> fails as <see cref="AdError.NoNetwork"/>, and <see cref="IsReady"/> is false.
/// <see cref="Show"/>, <see cref="AskConsent"/> and <see cref="ShowPrivacyOptions"/> can be called
/// from any of the game's code, and run on the engine thread; the rest is read and called on the
/// engine thread, as a system's or a flow's code is.
/// </para>
/// </remarks>
public sealed class Ads
{
    /// <summary>How long a load, or a banner, that failed waits before it is tried again the first time.</summary>
    internal static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(2);

    /// <summary>The longest a load, or a banner, that failed waits before it is tried again; each wait is twice the last up to it.</summary>
    internal static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(64);

    private const string Source = "ads";

    private static readonly AdFailure NoNetworkHere =
        new(AdError.NoNetwork, "No ad network runs where the game does: no network's package in the game is for this platform.");

    private readonly IReadOnlyList<AdNetworkSlot> _slots;
    private readonly bool _askAtStart;
    private readonly bool _forChildren;
    private readonly IAdsHost _host;
    private readonly List<IAdNetwork> _networks = [];
    private readonly Dictionary<AdSlotKey, Loaded> _loaded = [];

    // Slots a banner was asked of wrongly, said once each.
    private readonly HashSet<AdSlotKey> _saidWrong = [];

    // The network picked, or none, as the game starts; and once it started, or couldn't.
    private readonly TaskCompletionSource _picked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Open once the network may be asked for ads, and from then on.
    private readonly TaskCompletionSource _mayRequest = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly Events _events;
    private SynchronizationContext? _engine;
    private CancellationToken _stopping;
    private IAdNetwork? _network;
    private AdFailure? _unstarted;
    private Task<AdConsent>? _asking;
    private AdNetworkSlot? _banner;
    private CancellationTokenSource? _bannerWanted;

    /// <param name="settings">Project Settings > Ads.</param>
    /// <param name="host">The clock and the game's sound.</param>
    internal Ads(AdsSettings settings, IAdsHost host)
    {
        _slots = SlotsOf(settings);
        _askAtStart = settings.AskConsentAtStart;
        _forChildren = settings.MadeForChildren;
        _host = host;
        _events = new Events(this);
    }

    /// <summary>The network ads come from, from the game's start - its plugins' BeforeFirstScene - on: <c>Test Ads</c> in the editor; null where none runs.</summary>
    public string? Network => _network?.Name;

    /// <summary>Whether a full-screen ad shows now, over the game, its sound muted. Engine thread.</summary>
    public bool FullScreen { get; private set; }

    /// <summary>
    /// What the banner shown covers of the screen: how far in from each edge it reaches, in the
    /// screen's logical pixels, the device's safe area beside it included, so each side's inset is the
    /// larger of the two. A banner at the bottom is how far up from the bottom edge its top is.
    /// <see cref="GameDisplay.SafeArea"/>, and the stylesheets' safe area variables, keep clear of it
    /// already, so an interface that keeps to the safe area keeps clear of the banner by itself.
    /// <see cref="SafeArea.None"/> while none shows, and until one has loaded. Engine thread.
    /// </summary>
    public SafeArea BannerArea { get; private set; }

    /// <summary>
    /// Whether the player must be able to change what they answered about consent, where the law asks
    /// it: show a Privacy Options button in the game's settings then, which calls
    /// <see cref="ShowPrivacyOptions"/>. Engine thread.
    /// </summary>
    public bool PrivacyOptionsNeeded
    {
        get
        {
            if (_network is not { } network || !_ready.Task.IsCompleted || _unstarted is not null)
            {
                return false;
            }

            try
            {
                return network.PrivacyOptionsNeeded;
            }
            catch (Exception thrown) when (thrown is not OutOfMemoryException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Gives a network to serve ads where it <see cref="IAdNetwork.RunsHere"/>: what a network's package
    /// does as its plugin builds, before the game starts.
    /// </summary>
    /// <exception cref="InvalidOperationException">The game has started, and its network was picked.</exception>
    public void AddNetwork(IAdNetwork network)
    {
        ArgumentNullException.ThrowIfNull(network);
        if (_engine is not null)
        {
            throw new InvalidOperationException($"{network.Name} was added after the game started, when the network ads come from was picked: add it as the plugin builds.");
        }

        _networks.Add(network);
    }

    /// <summary>
    /// Whether a full-screen ad is loaded for <paramref name="slot"/>, which <see cref="Show"/> shows at
    /// once: to offer a Watch Ad button only then. False for a slot that isn't full-screen. Engine thread.
    /// </summary>
    public bool IsReady(AdSlotKey slot) => _loaded.TryGetValue(slot, out Loaded? loaded) && loaded.IsReady(_host.Now);

    /// <summary>
    /// Shows the full-screen ad loaded for <paramref name="slot"/> over the game, the game's sound muted
    /// meanwhile, and another loaded after; at once <see cref="AdOutcome.NotReady"/> where none is
    /// loaded, never a wait in front of the player.
    /// </summary>
    /// <returns>
    /// How it ended, once the ad closed: <see cref="AdOutcome.Rewarded"/> where a rewarded ad's reward was
    /// earned, which is the game's to give then.
    /// </returns>
    public Task<AdResult> Show(AdSlotKey slot) => OnEngine(() => Showing(slot));

    /// <summary>
    /// Shows a banner of <paramref name="slot"/> at its edge, over the game, in place of any other
    /// shown, until <see cref="HideBanner"/>; its place is told by <see cref="BannerArea"/> once it has
    /// loaded. The banner shown already is no change, so a game can say it at every frame it should
    /// show; a slot that isn't a banner is said in the log. Engine thread.
    /// </summary>
    public void ShowBanner(AdSlotKey slot)
    {
        if (_banner?.Key == slot)
        {
            return;
        }

        if (Slot(slot) is not { Kind: AdKind.Banner } banner)
        {
            if (_saidWrong.Add(slot))
            {
                Log.Write(
                    LogSeverity.Warning,
                    Source,
                    Slot(slot) is null
                        ? $"No slot in Project Settings > Ads is called {slot}, so no banner is shown."
                        : $"{slot} isn't a banner, so ShowBanner shows nothing for it: Show shows it.");
            }

            return;
        }

        HideBanner();
        _banner = banner;
        if (_network is { } network && _ready.Task.IsCompleted && _unstarted is null)
        {
            _ = KeepBanner(network, banner, BannerWanted());
        }
    }

    /// <summary>Takes the banner away; nothing where none shows. Engine thread.</summary>
    public void HideBanner()
    {
        if (_banner is null)
        {
            return;
        }

        _banner = null;
        _bannerWanted?.Cancel();
        _bannerWanted?.Dispose();
        _bannerWanted = null;
        Covered(SafeArea.None);
        if (_network is { } network && _ready.Task.IsCompleted && _unstarted is null)
        {
            try
            {
                network.HideBanner();
            }
            catch (Exception thrown) when (thrown is not OutOfMemoryException)
            {
                Log.Write(LogSeverity.Warning, Source, $"{network.Name} could not take its banner away: {thrown.Message}");
            }
        }
    }

    /// <summary>
    /// Asks the player for consent where the law needs it, with the network's own form over the game,
    /// and loads ads from then on as they answered; nothing is shown where they answered before, or
    /// where it isn't needed. Asked as the game starts, unless Project Settings > Ads says otherwise: a
    /// game that turned that off asks it here, at a moment of its own choosing.
    /// </summary>
    /// <returns>What it came to.</returns>
    public Task<AdConsent> AskConsent() => OnEngine(async () =>
    {
        if (_network is not { } network)
        {
            return AdConsent.NotNeeded;
        }

        await _ready.Task;
        return _unstarted is null ? await AskingConsent(network) : AdConsent.NotAsked;
    });

    /// <summary>
    /// Opens the network's form of what the player answered about consent, for them to change it: what
    /// a Privacy Options button does, offered while <see cref="PrivacyOptionsNeeded"/>.
    /// </summary>
    /// <returns>Done once the form closes.</returns>
    public Task ShowPrivacyOptions() => OnEngine(async () =>
    {
        if (_network is not { } network)
        {
            return true;
        }

        await _ready.Task;
        if (_unstarted is not null)
        {
            return true;
        }

        try
        {
            await network.ShowPrivacyOptions(_stopping);
        }
        catch (Exception thrown) when (thrown is not OperationCanceledException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{network.Name} could not show its privacy options: {thrown.Message}");
        }

        OpenIfAllowed(network);
        return true;
    });

    /// <summary>The slots as a network is handed them: those with a name, the first of each name.</summary>
    internal static IReadOnlyList<AdNetworkSlot> SlotsOf(AdsSettings settings) =>
        [.. settings.Slots
            .Where(slot => slot.Name.Length > 0)
            .DistinctBy(slot => slot.Name, StringComparer.Ordinal)
            .Select(slot => new AdNetworkSlot(new AdSlotKey(slot.Name), slot.Kind, slot.Edge))];

    /// <summary>The network to show ads from: <paramref name="editorNetwork"/> in the editor, else the first given that runs here.</summary>
    internal IAdNetwork? Pick(bool inEditor, IAdNetwork? editorNetwork) =>
        inEditor ? editorNetwork : _networks.FirstOrDefault(network => network.RunsHere);

    /// <summary>
    /// Starts showing ads from <paramref name="network"/>: from the game's code on the engine thread,
    /// which every call comes back to, until <paramref name="stopping"/>. The network started, an ad
    /// kept loaded for each full-screen slot, the banner the game asked for shown, and consent asked
    /// where Project Settings > Ads says so; what waits for consent starts once it is answered.
    /// </summary>
    internal async Task Start(IAdNetwork? network, CancellationToken stopping)
    {
        _engine = SynchronizationContext.Current
            ?? throw new InvalidOperationException("Ads start from the game's code, on the engine thread.");
        _stopping = stopping;

        // A banner the game showed goes with it, and so does what it covered.
        stopping.Register(() => _host.Cover(SafeArea.None));
        _network = network;
        _picked.TrySetResult();
        if (network is null)
        {
            _ready.TrySetResult();
            if (_slots.Count > 0)
            {
                Log.Write(LogSeverity.Info, Source, $"{NoNetworkHere.Message} No ad is shown.");
            }

            return;
        }

        AdFailure? failed;
        try
        {
            failed = await network.Start(new AdNetworkSetup(_slots, _forChildren), _events, stopping);
        }
        catch (Exception thrown) when (thrown is not OperationCanceledException)
        {
            failed = Thrown(network, thrown);
        }

        _unstarted = failed;
        _ready.TrySetResult();
        if (failed is not null)
        {
            Log.Write(LogSeverity.Warning, Source, $"{network.Name} could not be started, so no ad is shown as the game runs: {failed}");
            return;
        }

        foreach (AdNetworkSlot slot in _slots.Where(slot => slot.Kind != AdKind.Banner))
        {
            var loaded = new Loaded();
            _loaded[slot.Key] = loaded;
            _ = KeepLoaded(network, slot, loaded);
        }

        if (_banner is { } banner)
        {
            _ = KeepBanner(network, banner, BannerWanted());
        }

        if (_askAtStart)
        {
            await AskingConsent(network);
        }
        else
        {
            OpenIfAllowed(network);
        }
    }

    private AdNetworkSlot? Slot(AdSlotKey key) => _slots.FirstOrDefault(slot => slot.Key == key);

    private async Task<AdResult> Showing(AdSlotKey key)
    {
        if (_network is not { } network)
        {
            return Failed(NoNetworkHere);
        }

        if (Slot(key) is not { } slot)
        {
            return Failed(new AdFailure(AdError.UnknownSlot, $"No slot in Project Settings > Ads is called {key}."));
        }

        if (slot.Kind == AdKind.Banner)
        {
            return Failed(new AdFailure(AdError.UnknownSlot, $"{key} is a banner, which ShowBanner shows."));
        }

        if (_unstarted is { } unstarted)
        {
            return Failed(unstarted);
        }

        if (FullScreen)
        {
            return Failed(new AdFailure(AdError.Busy, "Another full-screen ad is showing."));
        }

        if (!_loaded.TryGetValue(key, out Loaded? loaded) || !loaded.IsReady(_host.Now))
        {
            return new AdResult(AdOutcome.NotReady);
        }

        Action closed = loaded.Show();
        bool muted = _host.Muted;
        FullScreen = true;
        _host.Muted = true;
        AdResult shown;
        try
        {
            shown = await network.Show(slot, _stopping);
        }
        catch (Exception thrown) when (thrown is not OperationCanceledException)
        {
            shown = Failed(Thrown(network, thrown));
        }
        finally
        {
            FullScreen = false;
            _host.Muted = muted;
            closed();
        }

        // Only a rewarded slot's ad has a reward to earn.
        return shown.Outcome == AdOutcome.Rewarded && slot.Kind != AdKind.Rewarded ? new AdResult(AdOutcome.Shown) : shown;

        static AdResult Failed(AdFailure failure) => new(AdOutcome.Failed, failure);
    }

    /// <summary>
    /// Keeps an ad loaded for a full-screen slot as the game runs: once ads may be asked for, loaded,
    /// held until it was shown or ran out, and loaded again. A load that failed is tried again after
    /// <see cref="FirstWait"/>, twice as long each time after up to <see cref="LongestWait"/>, and said
    /// in the log once until one loads.
    /// </summary>
    private async Task KeepLoaded(IAdNetwork network, AdNetworkSlot slot, Loaded loaded)
    {
        try
        {
            await _mayRequest.Task.WaitAsync(_stopping);
            TimeSpan wait = FirstWait;
            bool said = false;
            while (true)
            {
                AdFailure? failed;
                try
                {
                    failed = await network.Load(slot, _stopping);
                }
                catch (Exception thrown) when (thrown is not OperationCanceledException)
                {
                    failed = Thrown(network, thrown);
                }

                _stopping.ThrowIfCancellationRequested();
                if (failed is null)
                {
                    (wait, said) = (FirstWait, false);
                    await Held(network, loaded);
                    continue;
                }

                if (!said)
                {
                    said = true;
                    Log.Write(LogSeverity.Warning, Source, $"No ad could be loaded for {slot.Key} from {network.Name}, so it isn't ready, and is tried again: {failed}");
                }

                await _host.Wait(wait, _stopping);
                wait = Longer(wait);
            }
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            // The game stopped, and nothing more is loaded.
        }
    }

    /// <summary>Holds an ad loaded until it was shown and closed, or ran out while it wasn't being shown.</summary>
    private async Task Held(IAdNetwork network, Loaded loaded)
    {
        TimeSpan? lifetime;
        try
        {
            lifetime = network.LoadedAdLifetime;
        }
        catch (Exception thrown) when (thrown is not OutOfMemoryException)
        {
            lifetime = null;
        }

        Task closed = loaded.Hold(lifetime is { } life ? _host.Now + life : null);
        if (lifetime is not { } span)
        {
            await closed.WaitAsync(_stopping);
            return;
        }

        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(_stopping);
        Task ranOut = _host.Wait(span, waiting.Token);
        Task first = await Task.WhenAny(closed, ranOut);
        await waiting.CancelAsync();
        _stopping.ThrowIfCancellationRequested();
        if (first == closed)
        {
            return;
        }

        // Run out while it shows, it closes before another is loaded.
        if (loaded.Showing)
        {
            await closed.WaitAsync(_stopping);
            return;
        }

        loaded.RunOut();
    }

    /// <summary>
    /// Shows the banner of <paramref name="slot"/> once ads may be asked for, tried again as a load is
    /// where it couldn't be shown, until <paramref name="wanted"/> says it no longer is.
    /// </summary>
    private async Task KeepBanner(IAdNetwork network, AdNetworkSlot slot, CancellationToken wanted)
    {
        try
        {
            await _mayRequest.Task.WaitAsync(wanted);
            TimeSpan wait = FirstWait;
            bool said = false;
            while (true)
            {
                AdFailure? failed;
                try
                {
                    failed = await network.ShowBanner(slot, wanted);
                }
                catch (Exception thrown) when (thrown is not OperationCanceledException)
                {
                    failed = Thrown(network, thrown);
                }

                wanted.ThrowIfCancellationRequested();
                if (failed is null)
                {
                    return;
                }

                if (!said)
                {
                    said = true;
                    Log.Write(LogSeverity.Warning, Source, $"No banner could be shown for {slot.Key} from {network.Name}, and it is tried again: {failed}");
                }

                await _host.Wait(wait, wanted);
                wait = Longer(wait);
            }
        }
        catch (OperationCanceledException) when (wanted.IsCancellationRequested)
        {
            // Hidden, another shown in its place, or the game stopped.
        }
    }

    /// <summary>What the banner now wanted is shown until: hidden, another shown in its place, or the game stopping.</summary>
    private CancellationToken BannerWanted()
    {
        _bannerWanted?.Dispose();
        _bannerWanted = CancellationTokenSource.CreateLinkedTokenSource(_stopping);
        return _bannerWanted.Token;
    }

    private Task<AdConsent> AskingConsent(IAdNetwork network)
    {
        if (_asking is { IsCompleted: false } under)
        {
            return under;
        }

        return _asking = Asked(network);
    }

    private async Task<AdConsent> Asked(IAdNetwork network)
    {
        AdConsent consent;
        try
        {
            consent = await network.AskConsent(_stopping);
        }
        catch (Exception thrown) when (thrown is not OperationCanceledException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{network.Name} could not ask for the player's consent, so where the law needs it no ad is loaded until it is asked again: {thrown.Message}");
            consent = AdConsent.NotAsked;
        }

        OpenIfAllowed(network);
        return consent;
    }

    /// <summary>Lets loading start where the network says ads may be asked of it now.</summary>
    private void OpenIfAllowed(IAdNetwork network)
    {
        bool may;
        try
        {
            may = network.CanRequestAds;
        }
        catch (Exception thrown) when (thrown is not OutOfMemoryException)
        {
            may = false;
        }

        if (may)
        {
            _mayRequest.TrySetResult();
        }
    }

    private static TimeSpan Longer(TimeSpan wait) => wait * 2 < LongestWait ? wait * 2 : LongestWait;

    private static AdFailure Thrown(IAdNetwork network, Exception thrown) =>
        new(AdError.Other, $"{network.Name} failed: {thrown.Message}");

    private void Moved(SafeArea covered)
    {
        // Told after the game hid it, it covers nothing.
        if (_banner is not null)
        {
            Covered(covered);
        }
    }

    /// <summary>What the banner covers now, told the display where it changed.</summary>
    private void Covered(SafeArea covered)
    {
        if (BannerArea == covered)
        {
            return;
        }

        BannerArea = covered;
        _host.Cover(covered);
    }

    private void Post(Action action) => _engine!.Post(static state => ((Action)state!)(), action);

    /// <summary>
    /// Runs <paramref name="work"/> on the engine thread - at once where this is it, else as the next
    /// frame's posted code - once the game has started and its network was picked.
    /// </summary>
    private async Task<T> OnEngine<T>(Func<Task<T>> work)
    {
        await _picked.Task.ConfigureAwait(false);
        SynchronizationContext engine = _engine!;
        if (SynchronizationContext.Current == engine)
        {
            return await work();
        }

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration stopped = _stopping.Register(() => done.TrySetCanceled(_stopping));
        engine.Post(static state => _ = ((Func<Task>)state!)(), (Func<Task>)Run);
        return await done.Task.ConfigureAwait(false);

        async Task Run()
        {
            try
            {
                done.TrySetResult(await work());
            }
            catch (OperationCanceledException)
            {
                done.TrySetCanceled();
            }
            catch (Exception thrown)
            {
                done.TrySetException(thrown);
            }
        }
    }

    /// <summary>The ad loaded for a full-screen slot, where one is: held until it is shown, or runs out.</summary>
    private sealed class Loaded
    {
        private TaskCompletionSource? _closed;

        /// <summary>Whether the one loaded is being shown.</summary>
        public bool Showing { get; private set; }

        private bool Holds { get; set; }

        private DateTimeOffset? Expires { get; set; }

        /// <summary>Whether one is loaded, and not yet shown or run out.</summary>
        public bool IsReady(DateTimeOffset now) => Holds && !(Expires <= now);

        /// <summary>One is loaded, which runs out at <paramref name="expires"/>; the task finishes once it was shown and closed.</summary>
        public Task Hold(DateTimeOffset? expires)
        {
            (Holds, Expires, Showing) = (true, expires, false);
            _closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return _closed.Task;
        }

        /// <summary>The one loaded is shown, and no longer held; what is returned says it closed.</summary>
        public Action Show()
        {
            (Holds, Showing) = (false, true);
            TaskCompletionSource? closed = _closed;
            return () =>
            {
                Showing = false;
                closed?.TrySetResult();
            };
        }

        /// <summary>The one loaded ran out, and is no longer held.</summary>
        public void RunOut() => Holds = false;
    }

    /// <summary>What the network is told to tell, taken to the engine thread.</summary>
    private sealed class Events(Ads ads) : IAdNetworkEvents
    {
        public void BannerMoved(SafeArea covered) => ads.Post(() => ads.Moved(covered));
    }
}
