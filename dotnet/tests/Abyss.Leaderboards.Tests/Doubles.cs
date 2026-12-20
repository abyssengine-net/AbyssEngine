using Abyss.Core;

namespace Abyss.Leaderboards.Tests;

/// <summary>A service a test scripts: whether it runs, how it answers a load, and what it was told.</summary>
internal sealed class FakeService(string name = "Fake") : ILeaderboardService
{
    public string Name => name;

    public bool RunsHere { get; set; } = true;

    public bool CanShow { get; set; } = true;

    /// <summary>What it was told, in order: <c>submit ID score</c>, <c>load ID scope count span</c>, <c>show ID span</c> or <c>show all</c>.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The thread's context each load was asked on, in order.</summary>
    public List<SynchronizationContext?> LoadedOn { get; } = [];

    /// <summary>How it answers a load: by default with one score of 7, the player's, ranked first.</summary>
    public Func<CancellationToken, Task<LeaderboardResult>> Answer { get; set; } =
        _ => Task.FromResult(new LeaderboardResult([new LeaderboardEntry(1, "Player", 7, IsPlayer: true)], null, 1));

    public void Submit(LeaderboardDefinition board, long score) => Calls.Add($"submit {board.Id} {score}");

    public Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, LeaderboardSpan span, CancellationToken stopping)
    {
        Calls.Add($"load {board.Id} {scope} {count} {span}");
        LoadedOn.Add(SynchronizationContext.Current);
        return Answer(stopping);
    }

    public void Show(LeaderboardDefinition? board, LeaderboardSpan span) => Calls.Add(board is null ? "show all" : $"show {board.Id} {span}");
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
}

/// <summary>A window's draw, as a list of what it was asked for, pressing the one button named.</summary>
internal sealed class Pressing(string? pressed = null) : EditorUi
{
    public List<string> Said { get; } = [];

    public override bool Fields<T>(ref T state) => Done($"fields {typeof(T).Name}");

    public override bool Number(string label, ref float value) => Done($"number {label}");

    public override bool Number(string label, ref int value) => Done($"number {label}");

    public override bool Toggle(string label, ref bool value) => Done($"toggle {label} {value}");

    public override bool Text(string label, ref string value) => Done($"text {label}");

    public override bool Button(string label)
    {
        Said.Add($"button {label}");
        return label == pressed;
    }

    public override void Command(string label, Action<World> run) => Done($"command {label}");

    public override void Heading(string text) => Done($"heading {text}");

    public override void Label(string text) => Done($"label {text}");

    public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0) => Done($"row {text}");

    public override void Separator() => Done("separator");

    private bool Done(string what)
    {
        Said.Add(what);
        return false;
    }
}

/// <summary>
/// The tests that read the package's log, one at a time: the log is the process's, so one test's lines would be
/// read by another running beside it.
/// </summary>
[CollectionDefinition(Name)]
public sealed class LeaderboardsLog
{
    public const string Name = "Leaderboards' log";

    /// <summary>The package's lines of <paramref name="severity"/> since <paramref name="log"/> began.</summary>
    public static List<string> Said(LogReader log, LogSeverity severity)
    {
        List<LogEntry> read = [];
        log.Read(read);
        return [.. read.Where(entry => entry.Source == "leaderboards" && entry.Severity == severity).Select(entry => entry.Message)];
    }
}
