using System.Numerics;
using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Ads;

/// <summary>How a full-screen test ad the game shows is answered.</summary>
internal enum TestAdAnswer
{
    /// <summary>Watched to its end: a rewarded ad's reward earned.</summary>
    Watched,

    /// <summary>Closed before its end: no reward.</summary>
    ClosedEarly,

    /// <summary>It could not be shown.</summary>
    Failed,
}

/// <summary>What the player answered the Test Ads consent form, kept from one Play to the next.</summary>
internal enum TestConsent
{
    /// <summary>Not asked yet, or forgotten.</summary>
    NotAsked,

    /// <summary>Consented.</summary>
    Consented,

    /// <summary>Did not consent.</summary>
    Refused,
}

/// <summary>A full-screen test ad the game shows, waiting for an answer.</summary>
internal sealed class TestShow(AdNetworkSlot slot)
{
    public AdNetworkSlot Slot { get; } = slot;

    // Let go of asynchronously, so the game goes on as the engine's posted code, not inside the draw
    // that answered it.
    public TaskCompletionSource<TestAdAnswer> Answered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>The test consent form shown, waiting for an answer: whether the player consented.</summary>
internal sealed class TestConsentForm
{
    public TaskCompletionSource<bool> Answered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>
/// The network the game's ads come from while it plays in the editor: every load answered at once,
/// every full-screen ad answered over the Game view or in its window, a banner drawn over the Game
/// view at about a real one's size, and a consent form asked where Consent Required says the player is
/// where the law needs it. What it is set to, and what the player answered, are kept in the project's
/// cache, so they outlive Stop and the editor.
/// </summary>
/// <remarks>
/// It does what a real network does that a game must handle: no ad to fill a slot, a full-screen ad
/// closed before its reward, one that fails to show, and consent asked once, then kept, with privacy
/// options to change it. Engine thread: its window and its drawing over the Game view draw there, and
/// the game asks it there.
/// </remarks>
internal sealed class TestAds : IAdNetwork
{
    /// <summary>Its window's path, under the package's name in the Window menu.</summary>
    internal const string WindowPath = "Test Ads";

    /// <summary>Its file, in the project's cache.</summary>
    internal const string FileName = "test-ads.json";

    private const string Source = "ads";

    private readonly Func<string?> _file;
    private readonly Action _show;
    private readonly HashSet<AdSlotKey> _loaded = [];
    private string? _read;
    private bool _noFill;
    private bool _showWithoutAsking;
    private bool _consentRequired;
    private TestConsent _consent;
    private IAdNetworkEvents? _events;
    private AdNetworkSetup? _setup;
    private SafeArea _told;

    /// <param name="file">Where it keeps what it is set to: in the project's cache; null for nowhere, as yet.</param>
    /// <param name="show">Shows its window, for an ad or a form to answer.</param>
    internal TestAds(Func<string?> file, Action show)
    {
        _file = file;
        _show = show;
    }

    /// <inheritdoc/>
    public string Name => "Test Ads";

    /// <inheritdoc/>
    public bool RunsHere => true;

    /// <inheritdoc/>
    public TimeSpan? LoadedAdLifetime => null;

    /// <inheritdoc/>
    public bool CanRequestAds => !Read()._consentRequired || _consent != TestConsent.NotAsked;

    /// <inheritdoc/>
    public bool PrivacyOptionsNeeded => Read()._consentRequired && _consent != TestConsent.NotAsked;

    /// <summary>Whether it has no ad to give: every load and banner fails as <see cref="AdError.NoFill"/>.</summary>
    internal bool NoFill
    {
        get => Read()._noFill;
        set => Change(() => _noFill = value);
    }

    /// <summary>Whether a full-screen ad the game shows is watched at once, without asking.</summary>
    internal bool ShowWithoutAsking
    {
        get => Read()._showWithoutAsking;
        set => Change(() => _showWithoutAsking = value);
    }

    /// <summary>Whether the player is where the law needs their consent, as in the EEA, the UK or Switzerland: a form asks it.</summary>
    internal bool ConsentRequired
    {
        get => Read()._consentRequired;
        set => Change(() => _consentRequired = value);
    }

    /// <summary>What the player answered the consent form.</summary>
    internal TestConsent Consent => Read()._consent;

    /// <summary>The full-screen ad the game shows, waiting for an answer; null for none.</summary>
    internal TestShow? Showing { get; private set; }

    /// <summary>The consent form shown, waiting for an answer; null for none.</summary>
    internal TestConsentForm? Form { get; private set; }

    /// <summary>The banner shown; null for none.</summary>
    internal AdNetworkSlot? Banner { get; private set; }

    /// <summary>Whether the game playing is made for children, as Project Settings > Ads said as it started.</summary>
    internal bool MadeForChildren => _setup?.MadeForChildren ?? false;

    /// <summary>The slots a full-screen ad is loaded for, as the game plays.</summary>
    internal IReadOnlyCollection<AdSlotKey> Loaded => _loaded;

    /// <summary>Whether the game is playing, and showing its ads here.</summary>
    internal bool Playing => _events is not null;

    /// <inheritdoc/>
    public Task<AdFailure?> Start(AdNetworkSetup setup, IAdNetworkEvents events, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(events);
        Read();
        (_setup, _events, Banner, _told) = (setup, events, null, SafeArea.None);
        _loaded.Clear();
        stopping.Register(() =>
        {
            // What the game showed goes with it; what it waits on lets go of itself.
            if (_events == events)
            {
                (_setup, _events, Banner, _told) = (null, null, null, SafeArea.None);
                _loaded.Clear();
            }
        });
        return Task.FromResult<AdFailure?>(null);
    }

    /// <inheritdoc/>
    public async Task<AdConsent> AskConsent(CancellationToken stopping)
    {
        if (!Read()._consentRequired)
        {
            return AdConsent.NotNeeded;
        }

        if (_consent == TestConsent.NotAsked)
        {
            await Asked(stopping);
        }

        return AdConsent.Answered;
    }

    /// <inheritdoc/>
    public async Task ShowPrivacyOptions(CancellationToken stopping)
    {
        if (Read()._consentRequired)
        {
            await Asked(stopping);
        }
    }

    /// <inheritdoc/>
    public Task<AdFailure?> Load(AdNetworkSlot slot, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (Read()._noFill)
        {
            return Task.FromResult<AdFailure?>(Unfilled);
        }

        _loaded.Add(slot.Key);
        return Task.FromResult<AdFailure?>(null);
    }

    /// <inheritdoc/>
    public async Task<AdResult> Show(AdNetworkSlot slot, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (!_loaded.Remove(slot.Key))
        {
            return new AdResult(AdOutcome.NotReady);
        }

        TestAdAnswer answer = Read()._showWithoutAsking ? TestAdAnswer.Watched : await Asked(slot, stopping);
        return answer switch
        {
            TestAdAnswer.Watched => new AdResult(slot.Kind == AdKind.Rewarded ? AdOutcome.Rewarded : AdOutcome.Shown),
            TestAdAnswer.ClosedEarly => new AdResult(AdOutcome.Shown),
            _ => new AdResult(AdOutcome.Failed, new AdFailure(AdError.ShowFailed, "Test Ads failed to show it, as it was answered.")),
        };
    }

    /// <inheritdoc/>
    public Task<AdFailure?> ShowBanner(AdNetworkSlot slot, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(slot);
        if (Read()._noFill)
        {
            return Task.FromResult<AdFailure?>(Unfilled);
        }

        // Its place is told as the Game view draws it, on a screen of the size it is drawn at.
        Banner = slot;
        return Task.FromResult<AdFailure?>(null);
    }

    /// <inheritdoc/>
    public void HideBanner()
    {
        Banner = null;
        Tell(SafeArea.None);
    }

    /// <summary>Answers the full-screen ad shown, as it was pressed.</summary>
    internal static void Answer(TestShow showing, TestAdAnswer answer) => showing.Answered.TrySetResult(answer);

    /// <summary>Answers the consent form shown, as it was pressed.</summary>
    internal static void Answer(TestConsentForm form, bool consented) => form.Answered.TrySetResult(consented);

    /// <summary>Forgets what the player answered, so the form is asked again, as a new install would.</summary>
    internal void ForgetConsent() => Change(() => _consent = TestConsent.NotAsked);

    /// <summary>
    /// Where the banner shown is on a screen <paramref name="screen"/> big whose safe area is
    /// <paramref name="safe"/>, in its logical pixels: across the safe area's width, at its edge; null
    /// for none. What it covers is told to the game where that changed.
    /// </summary>
    internal (Vector2 At, Vector2 Size)? BannerPlace(Vector2 screen, SafeArea safe)
    {
        if (Banner is not { } banner)
        {
            return null;
        }

        float wide = MathF.Max(0f, screen.X - safe.Left - safe.Right);
        float tall = BannerHeight(wide, screen.Y);
        bool top = banner.Edge == BannerEdge.Top;
        Tell(top ? new SafeArea(safe.Top + tall, 0f, 0f, 0f) : new SafeArea(0f, 0f, safe.Bottom + tall, 0f));
        return (new Vector2(safe.Left, top ? safe.Top : screen.Y - safe.Bottom - tall), new Vector2(wide, tall));
    }

    /// <summary>
    /// About as tall as an adaptive banner <paramref name="wide"/> logical pixels across is: as a
    /// 320 by 50 banner is to its width, from 50 to 90, and no more than 15% of the screen's height
    /// <paramref name="high"/> where that is more than 50.
    /// </summary>
    internal static float BannerHeight(float wide, float high) =>
        MathF.Min(Math.Clamp(MathF.Round(wide * 50f / 320f), 50f, 90f), MathF.Max(50f, MathF.Round(high * 0.15f)));

    private static AdFailure Unfilled => new(AdError.NoFill, "Test Ads has no ad to give, as No Fill says.");

    private async Task Asked(CancellationToken stopping)
    {
        var form = new TestConsentForm();
        Form = form;
        _show();
        try
        {
            using CancellationTokenRegistration stopped = stopping.Register(() => form.Answered.TrySetCanceled(stopping));
            bool consented = await form.Answered.Task;
            Change(() => _consent = consented ? TestConsent.Consented : TestConsent.Refused);
        }
        finally
        {
            if (Form == form)
            {
                Form = null;
            }
        }
    }

    private async Task<TestAdAnswer> Asked(AdNetworkSlot slot, CancellationToken stopping)
    {
        var showing = new TestShow(slot);
        Showing = showing;
        _show();
        try
        {
            using CancellationTokenRegistration stopped = stopping.Register(() => showing.Answered.TrySetCanceled(stopping));
            return await showing.Answered.Task;
        }
        finally
        {
            if (Showing == showing)
            {
                Showing = null;
            }
        }
    }

    /// <summary>Tells the game what the banner covers, where that changed, while it plays.</summary>
    private void Tell(SafeArea covered)
    {
        if (covered == _told)
        {
            return;
        }

        _told = covered;
        _events?.BannerMoved(covered);
    }

    private void Change(Action change)
    {
        Read();
        change();
        Save();
    }

    /// <summary>Reads its file once there is one to read; this, for chaining.</summary>
    private TestAds Read()
    {
        if (_read is not null || _file() is not { } file)
        {
            return this;
        }

        _read = file;
        if (!File.Exists(file))
        {
            return this;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            JsonElement root = document.RootElement;
            _noFill = Flag(root, "noFill");
            _showWithoutAsking = Flag(root, "showWithoutAsking");
            _consentRequired = Flag(root, "consentRequired");
            _consent = root.TryGetProperty("consent", out JsonElement consent)
                && consent.ValueKind == JsonValueKind.String
                && Enum.TryParse(consent.GetString(), out TestConsent answered)
                    ? answered
                    : TestConsent.NotAsked;
        }
        catch (Exception failed) when (failed is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Write(LogSeverity.Warning, Source, $"What Test Ads is set to could not be read from {file}, so it starts as new: {failed.Message}");
        }

        return this;
    }

    private static bool Flag(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement flag) && flag.ValueKind == JsonValueKind.True;

    private void Save()
    {
        if (_read is not { } file)
        {
            return;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssTestAds", 1);
            writer.WriteBoolean("noFill", _noFill);
            writer.WriteBoolean("showWithoutAsking", _showWithoutAsking);
            writer.WriteBoolean("consentRequired", _consentRequired);
            writer.WriteString("consent", _consent.ToString());
            writer.WriteEndObject();
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, Encoding.UTF8.GetString(buffer.ToArray()));
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"What Test Ads is set to could not be written to {file}: {failed.Message}");
        }
    }
}
