using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What a part of a frame's main-thread time is spent on, in the order the Profiler's graph stacks them.</summary>
public enum ProfileKind
{
    /// <summary>The game's C#: its systems, their commands, and the rest of its code each frame and fixed step.</summary>
    Scripts,

    /// <summary>The engine's physics packages' systems.</summary>
    Physics,

    /// <summary>Bevy's main schedules, the game's C# within them left out.</summary>
    Engine,

    /// <summary>The editor's own work each frame: its interface drawn, and the rest.</summary>
    Editor,

    /// <summary>Between the frame's schedules and the next frame's: the display, the render thread and the platform's events waited for.</summary>
    Waiting,
}

/// <summary>A line of the Profiler's table: a kind of work, or what it was spent on under it.</summary>
/// <param name="Key">What it is known by, which <see cref="ProfilerViewModel.Toggle"/> opens and closes.</param>
/// <param name="Name">What it says.</param>
/// <param name="Kind">The kind of work it is, or of; null for the render thread's.</param>
/// <param name="TotalMs">Its time, in milliseconds.</param>
/// <param name="SelfMs">Its time no line under it accounts for.</param>
/// <param name="Calls">How many times it ran, for a system; zero for a part of a frame.</param>
/// <param name="Allocated">How many bytes of C#'s heap it allocated.</param>
/// <param name="Depth">How far in it is: 0 for a kind, 1 under it.</param>
/// <param name="HasChildren">Whether there are lines under it.</param>
/// <param name="Open">Whether those lines are shown.</param>
public sealed record ProfileRow(
    string Key,
    string Name,
    ProfileKind? Kind,
    double TotalMs,
    double SelfMs,
    int Calls,
    long Allocated,
    int Depth,
    bool HasChildren,
    bool Open);

/// <summary>What the editor counted as a frame ended, beside its time: memory, entities, and C#'s collections so far.</summary>
/// <param name="HeapBytes">C#'s heap.</param>
/// <param name="ProcessBytes">The editor's memory, as the platform counts it.</param>
/// <param name="Entities">Every entity in the world, the engine's own among them.</param>
/// <param name="Drawn">Those the cameras drew.</param>
/// <param name="Collections0">C#'s collections of its youngest generation so far.</param>
/// <param name="Collections1">Of its middle one.</param>
/// <param name="Collections2">Of its oldest: a full collection.</param>
public readonly record struct ProfileCounters(
    long HeapBytes,
    long ProcessBytes,
    int Entities,
    int Drawn,
    int Collections0,
    int Collections1,
    int Collections2);

/// <summary>A frame as the Profiler shows it: its time by kind of work and the lines under each, the render thread's, and the counters.</summary>
public sealed class ProfileFrame
{
    private readonly double[] _kinds;

    internal ProfileFrame(
        ulong number,
        double totalMs,
        double[] kinds,
        IReadOnlyList<ProfileRow> lines,
        long allocated,
        (int Young, int Middle, int Old) collected,
        ProfileCounters counters)
    {
        Number = number;
        TotalMs = totalMs;
        _kinds = kinds;
        Lines = lines;
        Allocated = allocated;
        Collected = collected;
        Counters = counters;
    }

    /// <summary>Its number: Bevy's frame count as it started.</summary>
    public ulong Number { get; }

    /// <summary>How long it took, to the next frame's start.</summary>
    public double TotalMs { get; }

    /// <summary>How long it spent on everything but waiting.</summary>
    public double WorkMs => TotalMs - KindMs(ProfileKind.Waiting);

    /// <summary>How long it spent on <paramref name="kind"/>.</summary>
    public double KindMs(ProfileKind kind) => _kinds[(int)kind];

    /// <summary>What each kind was spent on, depth 1, each kind's in order of their time.</summary>
    internal IReadOnlyList<ProfileRow> Lines { get; }

    /// <summary>How many bytes of C#'s heap the game's systems allocated.</summary>
    public long Allocated { get; }

    /// <summary>C#'s collections during it, by generation.</summary>
    public (int Young, int Middle, int Old) Collected { get; }

    /// <summary>Whether C# collected during it.</summary>
    public bool Collects => Collected.Young + Collected.Middle + Collected.Old > 0;

    /// <summary>What the editor counted as it ended.</summary>
    public ProfileCounters Counters { get; }

    /// <summary>How long the render thread worked drawing it, its wait for the display left out; null until the render thread has drawn it.</summary>
    public double? RenderMs { get; private set; }

    /// <summary>The render thread's parts, the wait for the display among them; empty until it has drawn it.</summary>
    public IReadOnlyList<(string Name, double Ms)> RenderParts { get; private set; } = [];

    internal void Rendered(double workMs, IReadOnlyList<(string Name, double Ms)> parts)
    {
        RenderMs = workMs;
        RenderParts = parts;
    }
}

/// <summary>
/// The Profiler: where each frame's time went while the game plays in the editor, or while it is
/// edited - the game's C# systems by name, the physics packages', Bevy's schedules, the editor's
/// own work and the wait for the display - with what the game allocated, C#'s collections and the
/// counters, for the last <see cref="Kept"/> frames, and the render thread beside them.
/// </summary>
/// <remarks>
/// <para>
/// <b>A frame is put together from three sides.</b> The game's systems are timed as the schedule
/// runs them (<see cref="Schedule.Timings"/>, this), from whatever thread; what the editor's frame
/// took of it is said as the frame ends (<see cref="HostFrameEnded"/>); and the engine's record of
/// the frame, Bevy's schedules and the host's calls within them, comes a frame later, once the next
/// one has started (<see cref="EngineFrame"/>). The render thread's comes later still.
/// </para>
/// <para>
/// <b>The kinds add up to the frame.</b> The game's C# is everything its frame and fixed steps took -
/// systems, commands, and the rest, its async code among it - the physics packages' systems told
/// apart; the editor is the host's frame without the game's; the engine is Bevy's schedules without
/// the host's calls; and waiting is the rest of the frame, between its schedules and the next
/// frame's.
/// </para>
/// <para>Interface thread, but for <see cref="Ran"/>.</para>
/// </remarks>
public sealed class ProfilerViewModel : ISystemTimings
{
    /// <summary>How many frames are kept: the most recent.</summary>
    public const int Kept = 300;

    /// <summary>What the render thread's work is called in the table.</summary>
    public const string RenderThread = "Render thread";

    private const string OtherCode = "The rest of the game's code";
    private const string Interface = "Interface";
    private const string EditorRest = "The rest";

    private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;

    private readonly Lock _lock = new();
    private readonly List<SystemTiming> _timings = [];
    private readonly Dictionary<ulong, (SystemTiming[] Timings, double GameMs, double InterfaceMs, ProfileCounters Counters, (int, int, int) Collected)> _pending = [];
    private readonly List<ProfileFrame> _frames = [];
    private readonly HashSet<string> _open = new(StringComparer.Ordinal) { nameof(ProfileKind.Scripts) };
    private readonly bool[] _hidden = new bool[Enum.GetValues<ProfileKind>().Length];
    private ProfileCounters? _lastCounters;

    /// <summary>Whether the Profiler records while it is open: its Record button.</summary>
    public bool Recording { get; set; } = true;

    /// <summary>The frames kept, oldest first.</summary>
    public IReadOnlyList<ProfileFrame> Frames => _frames;

    /// <summary>The frame picked, by its place in <see cref="Frames"/>; -1 for none.</summary>
    public int PickedIndex { get; private set; } = -1;

    /// <summary>The frame picked, if any.</summary>
    public ProfileFrame? Picked => PickedIndex >= 0 && PickedIndex < _frames.Count ? _frames[PickedIndex] : null;

    /// <summary>Whether the newest frame is picked as each comes: until another is picked, and again from <see cref="PickLatest"/>.</summary>
    public bool Following { get; private set; } = true;

    /// <summary>Whether the render thread's line is drawn on the graph.</summary>
    public bool RenderShown { get; set; } = true;

    /// <summary>Whether a kind of work is drawn on the graph.</summary>
    public bool IsShown(ProfileKind kind) => !_hidden[(int)kind];

    /// <summary>Draws a kind of work on the graph, or leaves it off.</summary>
    public void Show(ProfileKind kind, bool shown) => _hidden[(int)kind] = !shown;

    /// <summary>The kind a plugin's systems are of: the engine's physics packages' are physics, the rest the game's scripts.</summary>
    public static ProfileKind KindOf(Type? plugin) =>
        plugin?.Namespace?.StartsWith("Abyss.Physics", StringComparison.Ordinal) == true ? ProfileKind.Physics : ProfileKind.Scripts;

    /// <inheritdoc/>
    public void Ran(in SystemTiming timing)
    {
        lock (_lock)
        {
            _timings.Add(timing);
        }
    }

    /// <summary>
    /// The host's frame <paramref name="frame"/> ended: how long the game's frame took of it and the
    /// editor's interface, and what it counted. The game's systems timed since the last frame ended,
    /// its fixed steps' among them, are this frame's.
    /// </summary>
    /// <param name="frame">The engine's number for it; null while the engine times none, and what was timed is let go.</param>
    /// <param name="gameMs">How long the game's frame took: its systems, commands and the rest of its code.</param>
    /// <param name="interfaceMs">How long the editor's interface took to draw.</param>
    /// <param name="counters">What the editor counted.</param>
    public void HostFrameEnded(ulong? frame, double gameMs, double interfaceMs, ProfileCounters counters)
    {
        SystemTiming[] timings;
        lock (_lock)
        {
            timings = [.. _timings];
            _timings.Clear();
        }

        ProfileCounters before = _lastCounters ?? counters;
        _lastCounters = counters;
        if (frame is not { } number)
        {
            return;
        }

        (int, int, int) collected = (
            Math.Max(0, counters.Collections0 - before.Collections0),
            Math.Max(0, counters.Collections1 - before.Collections1),
            Math.Max(0, counters.Collections2 - before.Collections2));
        _pending[number] = (timings, gameMs, interfaceMs, counters, collected);

        // The engine's record of a frame comes a frame or two later; one that never came is let go.
        foreach (ulong stale in _pending.Keys.Where(key => key + 8 < number).ToList())
        {
            _pending.Remove(stale);
        }
    }

    /// <summary>
    /// The engine's record of a frame: put together with what the editor said of it and kept, the
    /// newest picked while it is followed.
    /// </summary>
    /// <param name="engine">The engine's record.</param>
    /// <param name="stages">Bevy's main schedules' names, in its order.</param>
    public void EngineFrame(in ProfiledFrame engine, IReadOnlyList<string> stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        double totalMs = engine.TotalNs / 1e6;
        double hostMs = engine.HostNs / 1e6;
        double fixedMs = engine.FixedHostNs / 1e6;
        double stagesMs = 0;
        int count = (int)Math.Min(engine.StageCount, ProfiledFrame.MaxStages);
        for (int at = 0; at < count; at++)
        {
            stagesMs += engine.StagesNs[at] / 1e6;
        }

        bool told = _pending.Remove(engine.Frame, out var editor);
        SystemTiming[] timings = told ? editor.Timings : [];
        double gameMs = told ? editor.GameMs : 0;

        var lines = new List<ProfileRow>();
        long allocated = 0;

        // The game's systems, each once however many times it ran: in fixed steps, as many as they took.
        double[] systemsMs = new double[_hidden.Length];
        foreach (var group in timings.GroupBy(timing => (timing.System, Kind: KindOf(timing.Plugin))))
        {
            double ms = group.Sum(timing => timing.Ticks) * TicksToMs;
            long bytes = group.Sum(timing => timing.Allocated);
            systemsMs[(int)group.Key.Kind] += ms;
            allocated += bytes;
            lines.Add(new ProfileRow($"{group.Key.Kind}/{group.Key.System}", group.Key.System, group.Key.Kind, ms, ms, group.Count(), bytes, 1, false, false));
        }

        // All of the game's code is its frame and fixed steps; what its systems do not account for is the rest of it.
        double codeMs = gameMs + fixedMs;
        double physicsMs = systemsMs[(int)ProfileKind.Physics];
        double scriptsMs = Math.Max(0, codeMs - physicsMs);
        double restOfCode = scriptsMs - systemsMs[(int)ProfileKind.Scripts];
        if (restOfCode > 0.0005)
        {
            lines.Add(new ProfileRow($"{ProfileKind.Scripts}/{OtherCode}", OtherCode, ProfileKind.Scripts, restOfCode, restOfCode, 0, 0, 1, false, false));
        }

        // The engine's schedules, the host's calls within them taken out of the ones they are in.
        double engineMs = 0;
        for (int at = 0; at < count; at++)
        {
            string stage = at < stages.Count ? stages[at] : $"Schedule {at + 1}";
            double ms = engine.StagesNs[at] / 1e6;
            if (stage == "Update")
            {
                ms -= hostMs;
            }
            else if (stage == "RunFixedMainLoop")
            {
                ms -= fixedMs;
                stage = "Fixed steps";
            }

            ms = Math.Max(0, ms);
            engineMs += ms;
            if (ms > 0.0005)
            {
                lines.Add(new ProfileRow($"{ProfileKind.Engine}/{stage}", stage, ProfileKind.Engine, ms, ms, 0, 0, 1, false, false));
            }
        }

        // The editor: the host's frame without the game's, its interface apart.
        double editorMs = Math.Max(0, hostMs - gameMs);
        double interfaceMs = told ? Math.Min(editor.InterfaceMs, editorMs) : 0;
        if (interfaceMs > 0)
        {
            lines.Add(new ProfileRow($"{ProfileKind.Editor}/{Interface}", Interface, ProfileKind.Editor, interfaceMs, interfaceMs, 0, 0, 1, false, false));
        }

        if (editorMs - interfaceMs > 0.0005)
        {
            double rest = editorMs - interfaceMs;
            lines.Add(new ProfileRow($"{ProfileKind.Editor}/{EditorRest}", EditorRest, ProfileKind.Editor, rest, rest, 0, 0, 1, false, false));
        }

        double waitingMs = Math.Max(0, totalMs - stagesMs);
        double[] kinds = new double[_hidden.Length];
        kinds[(int)ProfileKind.Scripts] = scriptsMs;
        kinds[(int)ProfileKind.Physics] = physicsMs;
        kinds[(int)ProfileKind.Engine] = engineMs;
        kinds[(int)ProfileKind.Editor] = editorMs;
        kinds[(int)ProfileKind.Waiting] = waitingMs;

        var frame = new ProfileFrame(
            engine.Frame,
            totalMs,
            kinds,
            [.. lines.OrderBy(line => line.Kind).ThenByDescending(line => line.TotalMs)],
            allocated,
            told ? editor.Collected : default,
            told ? editor.Counters : _lastCounters ?? default);
        Keep(frame);
    }

    /// <summary>The render thread's record of drawing a frame: told to the frame it drew, where it is kept.</summary>
    /// <param name="render">The engine's record.</param>
    /// <param name="parts">Its parts' names, in its order.</param>
    public void RenderFrame(in ProfiledRender render, IReadOnlyList<string> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        // Drawn as the frame after it starts: its state, the frame count moved on past it.
        ulong drawn = render.Frame - 1;
        ProfileFrame? frame = null;
        for (int at = _frames.Count - 1; at >= 0; at--)
        {
            if (_frames[at].Number == drawn)
            {
                frame = _frames[at];
                break;
            }
        }

        if (frame is null)
        {
            return;
        }

        var named = new List<(string, double)>(ProfiledRender.PartCount);
        double workMs = 0;
        for (int at = 0; at < ProfiledRender.PartCount; at++)
        {
            double ms = render.PartsNs[at] / 1e6;
            named.Add((at < parts.Count ? parts[at] : $"Part {at + 1}", ms));
            if (at != ProfiledRender.WaitPart)
            {
                workMs += ms;
            }
        }

        frame.Rendered(workMs, named);
        if (Following)
        {
            FollowNewest();
        }
    }

    /// <summary>
    /// Recording started or stopped: what was being put together is let go, as the engine forgets
    /// its side; the frames kept stay.
    /// </summary>
    public void Restarted()
    {
        lock (_lock)
        {
            _timings.Clear();
        }

        _pending.Clear();
        _lastCounters = null;
    }

    /// <summary>Forgets every frame kept and every one being put together.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _timings.Clear();
        }

        _pending.Clear();
        _frames.Clear();
        PickedIndex = -1;
        Following = true;
    }

    /// <summary>Picks a frame by its place in <see cref="Frames"/>, the newest no longer followed.</summary>
    public void Pick(int index)
    {
        if (_frames.Count == 0)
        {
            return;
        }

        PickedIndex = Math.Clamp(index, 0, _frames.Count - 1);
        Following = false;
    }

    /// <summary>Picks the frame before the one picked.</summary>
    public void PickPrevious() => Pick(PickedIndex < 0 ? _frames.Count - 1 : PickedIndex - 1);

    /// <summary>Picks the frame after the one picked.</summary>
    public void PickNext() => Pick(PickedIndex + 1);

    /// <summary>Picks the newest frame, and each newer one as it comes.</summary>
    public void PickLatest()
    {
        Following = true;
        FollowNewest();
    }

    /// <summary>Opens a line of the table, or closes it.</summary>
    public void Toggle(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!_open.Remove(key))
        {
            _open.Add(key);
        }
    }

    /// <summary>
    /// The table's lines for <paramref name="frame"/>: each kind of work, and under the open ones
    /// what it was spent on, the most first; then the render thread's, its parts under it.
    /// </summary>
    public IReadOnlyList<ProfileRow> RowsOf(ProfileFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var rows = new List<ProfileRow>();
        foreach (ProfileKind kind in Enum.GetValues<ProfileKind>())
        {
            List<ProfileRow> under = [.. frame.Lines.Where(line => line.Kind == kind)];
            double total = frame.KindMs(kind);
            double accounted = under.Sum(line => line.TotalMs);
            string key = kind.ToString();
            bool open = _open.Contains(key) && under.Count > 0;
            rows.Add(new ProfileRow(key, kind.ToString(), kind, total, Math.Max(0, total - accounted), 0, under.Sum(line => line.Allocated), 0, under.Count > 0, open));
            if (open)
            {
                rows.AddRange(under);
            }
        }

        if (frame.RenderParts.Count > 0)
        {
            double total = frame.RenderParts.Sum(part => part.Ms);
            bool open = _open.Contains(RenderThread);
            rows.Add(new ProfileRow(RenderThread, RenderThread, null, total, 0, 0, 0, 0, true, open));
            if (open)
            {
                rows.AddRange(frame.RenderParts.Select(part =>
                    new ProfileRow($"{RenderThread}/{part.Name}", part.Name, null, part.Ms, part.Ms, 0, 0, 1, false, false)));
            }
        }

        return rows;
    }

    /// <summary>
    /// Picks the newest frame the render thread has drawn, so the render thread's time is there to
    /// read: one of the last few, as it draws a frame or two behind; the newest where it drew none
    /// of them, a world that draws nothing.
    /// </summary>
    private void FollowNewest()
    {
        PickedIndex = _frames.Count - 1;
        for (int at = _frames.Count - 1; at >= Math.Max(0, _frames.Count - 4); at--)
        {
            if (_frames[at].RenderMs is not null)
            {
                PickedIndex = at;
                return;
            }
        }
    }

    private void Keep(ProfileFrame frame)
    {
        bool full = _frames.Count == Kept;
        if (full)
        {
            _frames.RemoveAt(0);
        }

        _frames.Add(frame);
        if (Following)
        {
            FollowNewest();
        }
        else if (full && PickedIndex > 0)
        {
            // The frame picked stays picked as the oldest goes; once it goes too, the oldest is.
            PickedIndex--;
        }
    }
}
