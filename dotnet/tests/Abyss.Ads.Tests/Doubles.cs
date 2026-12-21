using System.Numerics;
using Abyss.Core;

namespace Abyss.Ads.Tests;

/// <summary>A network a test scripts: whether it runs, how it answers each call, and what it was asked, in order.</summary>
internal sealed class FakeNetwork(string name = "Fake") : IAdNetwork
{
    public string Name => name;

    public bool RunsHere { get; set; } = true;

    public TimeSpan? LoadedAdLifetime { get; set; }

    public bool CanRequestAds { get; set; } = true;

    public bool PrivacyOptionsNeeded { get; set; }

    /// <summary>What it was asked, in order: <c>start</c>, <c>consent</c>, <c>privacy</c>, <c>load Slot</c>, <c>show Slot</c>, <c>banner Slot</c>, <c>hide</c>.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The thread's context each call was made on, in order.</summary>
    public List<SynchronizationContext?> CalledOn { get; } = [];

    /// <summary>What it was started with.</summary>
    public AdNetworkSetup? Setup { get; private set; }

    /// <summary>What it tells the game with, once started.</summary>
    public IAdNetworkEvents? Events { get; private set; }

    /// <summary>What the last banner asked of it was wanted until.</summary>
    public CancellationToken BannerWanted { get; private set; }

    public AdFailure? StartFailure { get; set; }

    public Func<Task<AdConsent>> ConsentAnswer { get; set; } = () => Task.FromResult(AdConsent.NotNeeded);

    public Func<AdNetworkSlot, Task<AdFailure?>> LoadAnswer { get; set; } = _ => Task.FromResult<AdFailure?>(null);

    /// <summary>How it answers a show: by default watched, and rewarded where the slot is.</summary>
    public Func<AdNetworkSlot, Task<AdResult>> ShowAnswer { get; set; } =
        slot => Task.FromResult(new AdResult(slot.Kind == AdKind.Rewarded ? AdOutcome.Rewarded : AdOutcome.Shown));

    public Func<AdNetworkSlot, Task<AdFailure?>> BannerAnswer { get; set; } = _ => Task.FromResult<AdFailure?>(null);

    public Task<AdFailure?> Start(AdNetworkSetup setup, IAdNetworkEvents events, CancellationToken stopping)
    {
        Called("start");
        (Setup, Events) = (setup, events);
        return Task.FromResult(StartFailure);
    }

    public Task<AdConsent> AskConsent(CancellationToken stopping)
    {
        Called("consent");
        return ConsentAnswer();
    }

    public Task ShowPrivacyOptions(CancellationToken stopping)
    {
        Called("privacy");
        return Task.CompletedTask;
    }

    public Task<AdFailure?> Load(AdNetworkSlot slot, CancellationToken stopping)
    {
        Called($"load {slot.Key}");
        return LoadAnswer(slot);
    }

    public Task<AdResult> Show(AdNetworkSlot slot, CancellationToken stopping)
    {
        Called($"show {slot.Key}");
        return ShowAnswer(slot);
    }

    public Task<AdFailure?> ShowBanner(AdNetworkSlot slot, CancellationToken stopping)
    {
        Called($"banner {slot.Key}");
        BannerWanted = stopping;
        return BannerAnswer(slot);
    }

    public void HideBanner() => Called("hide");

    /// <summary>How many times it was asked <paramref name="call"/>.</summary>
    public int Count(string call) => Calls.Count(made => made == call);

    private void Called(string call)
    {
        Calls.Add(call);
        CalledOn.Add(SynchronizationContext.Current);
    }
}

/// <summary>
/// The clock and the game's sound, as a test moves the one by hand and reads the other: each wait is held until the
/// clock is moved past its end.
/// </summary>
internal sealed class FakeHost : IAdsHost
{
    private readonly List<(DateTimeOffset Until, TaskCompletionSource Done)> _waits = [];
    private bool _muted;

    public DateTimeOffset Now { get; private set; } = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Every wait asked for, in order.</summary>
    public List<TimeSpan> Waited { get; } = [];

    /// <summary>Every mute and unmute, in order.</summary>
    public List<bool> Mutes { get; } = [];

    /// <summary>What the display was told the banner covers, in order.</summary>
    public List<SafeArea> Covers { get; } = [];

    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            Mutes.Add(value);
        }
    }

    /// <summary>How many waits are held now.</summary>
    public int Waiting => _waits.Count(wait => !wait.Done.Task.IsCompleted);

    public void Cover(SafeArea covered) => Covers.Add(covered);

    public Task Wait(TimeSpan time, CancellationToken stopping)
    {
        Waited.Add(time);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stopping.Register(() => done.TrySetCanceled(stopping));
        _waits.Add((Now + time, done));
        return done.Task;
    }

    /// <summary>Moves the clock on by <paramref name="time"/>, letting go of each wait that ends by then.</summary>
    public void Pass(TimeSpan time)
    {
        Now += time;
        foreach ((DateTimeOffset until, TaskCompletionSource done) in _waits.ToList())
        {
            if (until <= Now)
            {
                done.TrySetResult();
            }
        }

        _waits.RemoveAll(wait => wait.Done.Task.IsCompleted);
    }
}

/// <summary>
/// The engine thread, as a test stands in for it: what is posted to it waits until the test pumps it, on the
/// test's own thread, as a game's posted code waits for the next frame.
/// </summary>
internal sealed class Pump : SynchronizationContext
{
    private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = new();

    public override void Post(SendOrPostCallback d, object? state)
    {
        lock (_posted)
        {
            _posted.Enqueue((d, state));
        }
    }

    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Runs <paramref name="code"/> as the engine thread's: what it awaits comes back here.</summary>
    public T Within<T>(Func<T> code)
    {
        SynchronizationContext? before = Current;
        SetSynchronizationContext(this);
        try
        {
            return code();
        }
        finally
        {
            SetSynchronizationContext(before);
        }
    }

    /// <summary>Runs <paramref name="code"/> as the engine thread's.</summary>
    public void Within(Action code) =>
        Within(() =>
        {
            code();
            return 0;
        });

    /// <summary>Runs what was posted, and what that posts, until nothing is.</summary>
    public void Drain() =>
        Within(() =>
        {
            for (int ran = 0; ran < 10_000; ran++)
            {
                (SendOrPostCallback Callback, object? State) posted;
                lock (_posted)
                {
                    if (!_posted.TryDequeue(out posted))
                    {
                        return;
                    }
                }

                posted.Callback(posted.State);
            }

            throw new InvalidOperationException("Code kept posting more.");
        });

    /// <summary>Pumps until <paramref name="task"/> is done, for at most two seconds of code on other threads.</summary>
    public async Task<T> Until<T>(Task<T> task)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(2);
        Drain();
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(1);
            Drain();
        }

        Assert.True(task.IsCompleted, "it never finished");
        return await task;
    }

    /// <summary>Pumps until <paramref name="task"/> is done, for at most two seconds of code on other threads.</summary>
    public Task Until(Task task) => Until(Done(task));

    /// <summary>
    /// Pumps until <paramref name="holds"/>, for at most two seconds: what a task let go of comes back by way of
    /// the thread pool, so it is posted a moment later.
    /// </summary>
    public void Until(Func<bool> holds)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(2);
        Drain();
        while (!holds() && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(1);
            Drain();
        }

        Assert.True(holds(), "it never came to hold");
    }

    /// <summary>Pumps for a twentieth of a second, for what is on its way by the thread pool to arrive, before a test says nothing more came.</summary>
    public void Settle()
    {
        DateTime until = DateTime.UtcNow.AddMilliseconds(50);
        do
        {
            Drain();
            Thread.Sleep(1);
        }
        while (DateTime.UtcNow < until);

        Drain();
    }

    private static async Task<bool> Done(Task task)
    {
        await task;
        return true;
    }
}

/// <summary>A window's draw, as a list of what it was asked for, pressing the one button or toggle named.</summary>
internal sealed class Pressing(string? pressed = null) : EditorUi
{
    public List<string> Said { get; } = [];

    public override bool Fields<T>(ref T state) => Done($"fields {typeof(T).Name}");

    public override bool Number(string label, ref float value) => Done($"number {label}");

    public override bool Number(string label, ref int value) => Done($"number {label}");

    public override bool Toggle(string label, ref bool value)
    {
        Said.Add($"toggle {label} {value}");
        if (label != pressed)
        {
            return false;
        }

        value = !value;
        return true;
    }

    public override bool Text(string label, ref string value) => Done($"text {label}");

    public override bool Button(string label)
    {
        Said.Add($"button {label}");
        return label == pressed;
    }

    public override void Command(string label, Action<World> run) => Done($"command {label}");

    public override void Heading(string text) => Done($"heading {text}");

    public override void Label(string text) => Done($"label {text}");

    public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0) => Done($"row {text} {icon}");

    public override void Separator() => Done("separator");

    private bool Done(string what)
    {
        Said.Add(what);
        return false;
    }
}

/// <summary>A drawing over the Game view, as a list of what it drew on a screen of a size, pressing the one button named.</summary>
internal sealed class Drawing(Vector2 screen, string? pressed = null) : GameViewUi
{
    public List<string> Drew { get; } = [];

    /// <summary>Each rectangle drawn: where, how big, and its color.</summary>
    public List<(Vector2 At, Vector2 Size, Vector4 Color)> Rects { get; } = [];

    /// <summary>Each button drawn, by its label: where and how big.</summary>
    public Dictionary<string, (Vector2 At, Vector2 Size)> Buttons { get; } = [];

    public bool Covered { get; private set; }

    public override Vector2 Screen => screen;

    public override void Rect(Vector2 at, Vector2 size, Vector4 color)
    {
        Rects.Add((at, size, color));
        Drew.Add("rect");
    }

    public override void Text(Vector2 at, Vector2 size, string text, Vector4 color) => Drew.Add($"text {text}");

    public override bool Button(Vector2 at, Vector2 size, string label)
    {
        Buttons[label] = (at, size);
        Drew.Add($"button {label}");
        return label == pressed;
    }

    public override void CoverGame() => Covered = true;
}

/// <summary>
/// The tests that read the package's log, one at a time: the log is the process's, so one test's lines would be
/// read by another running beside it.
/// </summary>
[CollectionDefinition(Name)]
public sealed class AdsLog
{
    public const string Name = "Ads' log";

    /// <summary>The package's lines of <paramref name="severity"/> said since <paramref name="log"/> last read, or began.</summary>
    public static List<string> Said(LogReader log, LogSeverity severity)
    {
        List<LogEntry> read = [];
        log.Read(read);
        return [.. read.Where(entry => entry.Source == "ads" && entry.Severity == severity).Select(entry => entry.Message)];
    }
}
