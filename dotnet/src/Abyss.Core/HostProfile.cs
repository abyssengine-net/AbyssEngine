using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;

namespace Abyss.Core;

/// <summary>The kinds of the Profiler's records, as <c>abyss_core::profile::kind</c> numbers them, and their header.</summary>
internal static class ProfileRecord
{
    /// <summary>A session starts: what was told before is let go, names with it.</summary>
    internal const byte Started = 1;

    /// <summary>Names the engine's records give by number.</summary>
    internal const byte Names = 2;

    /// <summary>A frame of the main thread's.</summary>
    internal const byte Frame = 3;

    /// <summary>The render thread's drawing of a frame.</summary>
    internal const byte Render = 4;

    /// <summary>Names the host's records give by number.</summary>
    internal const byte HostNames = 5;

    /// <summary>The host's side of a frame; see <see cref="HostProfile"/>.</summary>
    internal const byte Host = 6;

    /// <summary>What the device the world draws with can tell of the GPU, at the start of each session.</summary>
    internal const byte GpuAbout = 7;

    /// <summary>The GPU's time over the drawing of a frame, by camera and by pass.</summary>
    internal const byte Gpu = 8;

    /// <summary>A GPU about record's flags: the GPU's time is read.</summary>
    internal const byte GpuTimes = 1;

    /// <summary>A GPU about record's flags: what each pass drew is counted.</summary>
    internal const byte GpuCounts = 2;

    /// <summary>A span's flags in a GPU record: the span is a camera's, its passes under it.</summary>
    internal const byte GpuCamera = 1;

    /// <summary>A span's flags in a GPU record: its triangles are counted.</summary>
    internal const byte GpuTriangles = 2;

    /// <summary>A record's kind (a byte) and its body's length (four), before its body.</summary>
    internal const int Header = 5;
}

/// <summary>What the host tells of a frame beside its lines: how long the game's frame and the editor's interface took of it, and what was counted as it ended.</summary>
/// <param name="GameNs">How long the game's frame took: its systems, their commands and the rest of its code.</param>
/// <param name="InterfaceNs">How long the editor's interface took to draw; none in a game.</param>
/// <param name="HeapBytes">C#'s heap.</param>
/// <param name="ProcessBytes">The process's memory, as the platform counts it.</param>
/// <param name="Entities">The entities in the world.</param>
/// <param name="Drawn">Those the cameras drew.</param>
/// <param name="Collections0">C#'s collections of its youngest generation so far.</param>
/// <param name="Collections1">Of its middle one.</param>
/// <param name="Collections2">Of its oldest.</param>
internal readonly record struct HostFrame(
    ulong GameNs,
    ulong InterfaceNs,
    long HeapBytes,
    long ProcessBytes,
    int Entities,
    int Drawn,
    int Collections0,
    int Collections1,
    int Collections2)
{
    /// <summary>Milliseconds as the record's whole nanoseconds, none for a negative.</summary>
    internal static ulong Ns(double ms) => (ulong)Math.Max(0, Math.Round(ms * 1e6));
}

/// <summary>What a line of the host's record times: code of the game's, by whose it is and how the engine ran it, or a part of the engine's own frame.</summary>
internal enum ProfileRole : byte
{
    /// <summary>One of the game's systems, as its schedule timed it.</summary>
    System = 0,

    /// <summary>A section of the game's code (<see cref="Profiler.Section"/>).</summary>
    Section = 1,

    /// <summary>A flow's code, wherever it ran.</summary>
    Flow = 2,

    /// <summary>A part of the engine's frame (<see cref="HostProfile.Part"/>).</summary>
    Engine = 3,

    /// <summary>A UI class told its document or template is shown.</summary>
    Shown = 4,

    /// <summary>A UI class told its document or template goes.</summary>
    Hidden = 5,

    /// <summary>A UI class hearing what its elements did, and their bindings writing what the player did.</summary>
    Heard = 6,

    /// <summary>The bindings of a UI class's elements reading what they are bound to.</summary>
    Bound = 7,

    /// <summary>What follows an await in code of the game's that is no flow, such as a UI class's.</summary>
    Async = 8,

    /// <summary>A plugin's <see cref="IPlugin.Started"/>.</summary>
    Started = 9,

    /// <summary>A plugin's <see cref="IPlugin.BeforeFirstScene"/>, and what follows each of its awaits.</summary>
    FirstScene = 10,

    /// <summary>A method of the game's the platform called: a <c>[JSExport]</c>, <c>[JavaExport]</c> or <c>[SwiftExport]</c> one.</summary>
    Export = 11,

    /// <summary>The game's handlers of an event the engine raised.</summary>
    Event = 12,
}

/// <summary>
/// Code of the game's that the Profiler names by whose it is, wherever it runs: a flow, a UI class, a
/// plugin, an export. What follows an await of its is a line of its own, as <see cref="Resumed"/> says.
/// </summary>
/// <param name="name">What the Profiler calls it.</param>
/// <param name="plugin">The plugin it is of, or its own class, whose kind of work it is (<see cref="HostProfile.KindOf"/>).</param>
/// <param name="resumed">What its code after an await is.</param>
internal sealed class ProfiledCode(string name, Type? plugin, ProfileRole resumed)
{
    /// <summary>What the Profiler calls it.</summary>
    public string Name { get; } = name;

    /// <summary>The plugin it is of, or its own class; null for none.</summary>
    public Type? Plugin { get; } = plugin;

    /// <summary>What its code after an await is, as a line of its own.</summary>
    public ProfileRole Resumed { get; } = resumed;
}

/// <summary>
/// The host's side of the Profiler's frames: the C# systems' runs as a schedule's
/// <see cref="Schedule.Timings"/> tells them, the code of the game's the engine runs, by whose it is,
/// the sections of the game's code (<see cref="Profiler.Section"/>), each under what it ran in, and
/// the parts of the engine's own frame; written once a frame as the host's records, which the
/// engine passes on among its own.
/// </summary>
/// <remarks>
/// <para>
/// A host record (<see cref="ProfileRecord.Host"/>) is little-endian: the frame's number (u64), the
/// game's and the interface's nanoseconds (u64 each), the heap and the process's bytes (u64 each),
/// the entities and those drawn (u32 each), C#'s collections so far by generation (u32 each); then
/// its lines (u32 count), each its number, its parent's number plus one or 0 for none, its name's
/// number (u32 each), its kind (u8: <see cref="Scripts"/> or <see cref="Physics"/>), its role (u8:
/// <see cref="ProfileRole"/>), its flags (u8: <see cref="BackgroundFlag"/>), its nanoseconds (u64),
/// its runs (u32) and the bytes of C#'s heap it allocated (u64). A line's number stays its own for
/// as long as the profile lives. Names are told once a session in a
/// <see cref="ProfileRecord.HostNames"/> record before the first that uses them, as the engine
/// tells its own: the first one's number and how many (u32 each), then each as its length (u16)
/// and its UTF-8.
/// </para>
/// <para>
/// A section opened on a thread that runs neither the frame nor a system, such as a task's, is a
/// background one, as is each opened in it: its time is that thread's, not the frame's, so it is
/// told apart. One still open as a frame is written is counted up to then and on from there, its
/// run told in the frame it ends in, so a job longer than a frame shows as the work it did in each
/// rather than all of it in the frame it ended in, which never took that long.
/// </para>
/// <para>
/// What runs on the frame's thread is a stack of runs: parts of the engine's frame (<see cref="Part"/>)
/// and code of the game's the engine called (<see cref="Call"/>), each under what it ran in and in
/// its time; and what follows the awaits of the game's code, a line of its own at the top named by
/// whose code it is, wherever it ran, and none of the time of what it ran in. Where an await of one
/// comes back inside another's code, as a task one finished goes on at once, the other's time waits
/// while it runs. Its runs are its starts and the times its awaits came back.
/// </para>
/// <para>
/// Whose code follows an await is known by an <see cref="AsyncLocal{T}"/> that every await carries
/// on to what follows it: set as a flow or a plugin's start begins, whether or not a profile
/// records, and as the engine calls a UI class or a plugin while one does. As the frame's thread
/// changes to and from a context that holds one, that code starts and stops running there. What
/// setting it for a call allocates is the Profiler's own, taken out of every line it would fall in.
/// </para>
/// <para>
/// Runs are told from every thread a schedule runs systems on; a frame is written on the thread it
/// ends on, the thread that started the profile.
/// </para>
/// </remarks>
internal sealed class HostProfile : ISystemTimings
{
    /// <summary>A line of the game's scripts, as the Profiler's first kind of work.</summary>
    internal const byte Scripts = 0;

    /// <summary>A line of a physics package's, as the Profiler's second kind of work.</summary>
    internal const byte Physics = 1;

    /// <summary>A line of a section on a background thread, counted apart from the frame.</summary>
    internal const byte BackgroundFlag = 1;

    private static readonly double NsPerTick = 1e9 / Stopwatch.Frequency;

    /// <summary>Whose code runs here: set as a flow starts and as the engine calls the game's, and carried by its awaits to what follows each.</summary>
    private static readonly AsyncLocal<ProfiledCode?> s_code = new(CodeChanged);

    /// <summary>The names of the UI classes and plugins whose code the engine calls, made once a class and let go with it.</summary>
    private static readonly ConditionalWeakTable<Type, ProfiledCode> s_classes = new();

    /// <summary>The names of the plugins' starts (<see cref="IPlugin.BeforeFirstScene"/>), made once a plugin and let go with it.</summary>
    private static readonly ConditionalWeakTable<Type, ProfiledCode> s_starts = new();

    /// <summary>The names of code known by its name alone, such as an export's.</summary>
    private static readonly Dictionary<string, ProfiledCode> s_named = new(StringComparer.Ordinal);

    /// <summary>What sections are timed into: the profile recording, if one is.</summary>
    private static HostProfile? s_active;

    /// <summary>The system running on this thread, which the sections opened in it are under.</summary>
    [ThreadStatic]
    private static string? s_system;

    [ThreadStatic]
    private static Type? s_plugin;

    /// <summary>How many runs the frame's thread had as the system running here started: those started since are inside it.</summary>
    [ThreadStatic]
    private static int s_runsBefore;

    /// <summary>
    /// The sections open on this thread, innermost last: each one's line, the number it was opened
    /// as, and its slot among the background sections running, or -1 for one of the frame's.
    /// </summary>
    [ThreadStatic]
    private static List<(int Line, int Opened, int Slot)>? s_open;

    /// <summary>How many of <see cref="s_open"/> were open before the system or the run innermost here started: none of its.</summary>
    [ThreadStatic]
    private static int s_openBefore;

    [ThreadStatic]
    private static int s_opened;

    /// <summary>Whether whose code runs here is being set for a call, which times itself, so the change starts and stops nothing.</summary>
    [ThreadStatic]
    private static bool s_quiet;

    /// <summary>The bytes of C#'s heap the Profiler's own marks allocated on this thread so far, which every time measured here takes out.</summary>
    [ThreadStatic]
    private static long s_ownBytes;

    private readonly Lock _lock = new();
    private readonly Dictionary<(int Parent, string Name, byte Kind, ProfileRole Role, byte Flags), int> _lineOf = [];
    private readonly List<Line> _lines = [];
    private readonly Dictionary<string, uint> _names = new(StringComparer.Ordinal);
    private readonly List<string> _fresh = [];

    /// <summary>
    /// The background sections open now, by slot: each one's line and the timestamp its time is
    /// counted from, which each frame written moves on; a free slot's line is -1.
    /// </summary>
    private readonly List<(int Line, long Since)> _running = [];
    private readonly Stack<int> _free = new();

    /// <summary>What runs on the frame's thread now, innermost last; see <see cref="Run"/>. Frame thread, under the lock.</summary>
    private readonly List<Run> _runs = [];
    private uint? _session;

    /// <summary>The thread the frames are written on, which started the profile: a section on any other outside a system is a background one.</summary>
    private int _frameThread;

    /// <summary>The profile sections are timed into while it records; null while none does.</summary>
    internal static HostProfile? Active => Volatile.Read(ref s_active);

    /// <summary>Whether a profile records and this is the thread its frames are written on, where parts and calls are timed.</summary>
    internal static bool Timing => Active is { } profile && Environment.CurrentManagedThreadId == profile._frameThread;

    /// <summary>The system running on this thread and its plugin, as <see cref="Running"/> was told; none outside one, or while nothing times systems.</summary>
    internal static (string? System, Type? Plugin) RunningHere => (s_system, s_plugin);

    /// <summary>Whose code runs here, as what follows an await of its says: a flow's or a plugin's start, or, while a profile records, what the engine called; none for the engine's own.</summary>
    internal static ProfiledCode? CodeHere => s_code.Value;

    /// <summary>The bytes of C#'s heap the Profiler's own marks allocated on this thread so far, which a time measured here takes out of its own.</summary>
    internal static long OwnBytes => s_ownBytes;

    /// <summary>The kind a plugin's systems are of: the engine's physics packages' are physics, the rest the game's scripts.</summary>
    internal static byte KindOf(Type? plugin) =>
        plugin?.Namespace?.StartsWith("Abyss.Physics", StringComparison.Ordinal) == true ? Physics : Scripts;

    /// <summary>What the Profiler calls the code of a UI class or a plugin: by its class's name, what follows its awaits <see cref="ProfileRole.Async"/>.</summary>
    internal static ProfiledCode CodeOf(Type type) =>
        s_classes.GetValue(type, static type => new ProfiledCode(type.Name, type, ProfileRole.Async));

    /// <summary>What the Profiler calls a plugin's <see cref="IPlugin.BeforeFirstScene"/> and what follows its awaits.</summary>
    internal static ProfiledCode StartOf(Type plugin) =>
        s_starts.GetValue(plugin, static type => new ProfiledCode(type.Name, type, ProfileRole.FirstScene));

    /// <summary>What the Profiler calls code known by its name alone, such as an export the platform calls: made once a name.</summary>
    internal static ProfiledCode CodeNamed(string name)
    {
        lock (s_named)
        {
            if (!s_named.TryGetValue(name, out ProfiledCode? code))
            {
                s_named[name] = code = new ProfiledCode(name, null, ProfileRole.Async);
            }

            return code;
        }
    }

    /// <summary>
    /// A system starts running on this thread (<paramref name="system"/> its name), or it ended
    /// (null): what a schedule tells while it times its systems, so the sections opened in one are
    /// under it. Those it left open are let go as it ends.
    /// </summary>
    internal static void Running(string? system, Type? plugin)
    {
        s_system = system;
        s_plugin = plugin;
        if (system is not null)
        {
            s_openBefore = s_open?.Count ?? 0;

            // Only the frame's thread changes its runs, so it reads them as they are.
            s_runsBefore = Active is { } profile && Environment.CurrentManagedThreadId == profile._frameThread ? profile._runs.Count : 0;
        }
        else
        {
            if (s_open is { } open && open.Count > s_openBefore)
            {
                open.RemoveRange(s_openBefore, open.Count - s_openBefore);
            }

            s_openBefore = 0;
        }
    }

    /// <summary>
    /// Runs <paramref name="start"/> as <paramref name="code"/>'s: it, and what follows each await of
    /// what it starts, is timed as that code's while a profile records. What starts a flow, and a
    /// plugin's start.
    /// </summary>
    internal static T RunAs<T>(ProfiledCode code, Func<T> start)
    {
        // Set whether or not a profile records now, as one may start while the code goes on.
        ProfiledCode? outer = s_code.Value;
        s_code.Value = code;
        try
        {
            return start();
        }
        finally
        {
            s_code.Value = outer;
        }
    }

    /// <summary>
    /// Starts timing a part of the engine's frame, <paramref name="name"/> under what runs here,
    /// ended as what it returns is disposed: its time but that of what followed the awaits of the
    /// game's code in it, which is that code's. Nothing on a thread other than the frame's, or while
    /// no profile records.
    /// </summary>
    internal static HostRun Part(string name) =>
        Active is { } profile && Environment.CurrentManagedThreadId == profile._frameThread ? profile.Begin(name, null, ProfileRole.Engine, awaits: false) : default;

    /// <summary>
    /// Starts timing code of the game's the engine calls, <paramref name="code"/>'s as
    /// <paramref name="role"/> says, under what runs here; ended as what it returns is disposed.
    /// What follows an await of its is that code's, unless <paramref name="awaits"/> says it never
    /// awaits. Nothing on a thread other than the frame's, or while no profile records.
    /// </summary>
    internal static HostRun Call(ProfiledCode code, ProfileRole role, bool awaits = true) =>
        Active is { } profile && Environment.CurrentManagedThreadId == profile._frameThread ? profile.Begin(code.Name, code, role, awaits) : default;

    /// <summary>
    /// Asks <paramref name="until"/>, which <paramref name="code"/> awaits, as that code's: its time
    /// that code's after an await, not that of the engine's step that asks it.
    /// </summary>
    internal static bool Asks(ProfiledCode? code, Func<bool> until)
    {
        if (code is null || Active is not { } profile || Environment.CurrentManagedThreadId != profile._frameThread)
        {
            return until();
        }

        using HostRun run = profile.Resumes(code);
        return until();
    }

    /// <summary>
    /// Told as the code of the context this thread runs in changes, whatever thread: one that a
    /// flow's task runs on too, of which only the frame's runs the flow's own code. An exception
    /// thrown here ends the process (.NET's <c>ExecutionContext.OnValuesChanged</c>), and none is.
    /// </summary>
    private static void CodeChanged(AsyncLocalValueChangedArgs<ProfiledCode?> change)
    {
        if (!s_quiet && Active is { } profile && Environment.CurrentManagedThreadId == profile._frameThread)
        {
            profile.CodeRuns(change.CurrentValue);
        }
    }

    /// <summary>
    /// Sets whose code runs here for a call or back after it, quietly, as the call times itself:
    /// what the setting allocates counted as the Profiler's own.
    /// </summary>
    private static void Mark(ProfiledCode? code)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        s_quiet = true;
        try
        {
            s_code.Value = code;
        }
        finally
        {
            s_quiet = false;
        }

        s_ownBytes += GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>
    /// The code that runs on the frame's thread is now <paramref name="now"/>'s, or none: where a run
    /// there is in it, what runs above the innermost such has ended, an await having come back out of
    /// it; otherwise what follows an await of its starts, inside what runs.
    /// </summary>
    private void CodeRuns(ProfiledCode? now)
    {
        long ticks = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        lock (_lock)
        {
            int at = _runs.Count - 1;
            while (at >= 0 && !ReferenceEquals(_runs[at].Code, now))
            {
                at--;
            }

            if (at >= 0 || now is null)
            {
                StopInside(at, ticks, bytes);
                return;
            }

            Push(now, now, resumed: true, ticks, bytes);
        }
    }

    /// <summary>Starts a run of what follows <paramref name="code"/>'s await on the frame's thread, inside what runs, ended as what it returns is disposed.</summary>
    private HostRun Resumes(ProfiledCode code)
    {
        long ticks = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        lock (_lock)
        {
            // Found by the context it runs in, which is not the code's: the step's that asks it.
            int line = Push(code, s_code.Value, resumed: true, ticks, bytes);
            return new HostRun(this, _runs.Count - 1, line, marked: false, null);
        }
    }

    /// <summary>
    /// Starts a part (<paramref name="code"/> null) or a call on the frame's thread, under what runs
    /// here; for a call that may await, whose code runs set to its first.
    /// </summary>
    private HostRun Begin(string name, ProfiledCode? code, ProfileRole role, bool awaits)
    {
        ProfiledCode? outer = s_code.Value;
        bool marked = code is not null && awaits && !ReferenceEquals(outer, code);
        if (marked)
        {
            Mark(code);
        }

        long ticks = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        lock (_lock)
        {
            int parent = Here(s_open, out byte kind, out _);
            if (parent < 0)
            {
                kind = KindOf(code?.Plugin);
            }

            int line = LineOf(parent, name, kind, role, 0);
            _runs.Add(new Run(marked ? code : outer, false, line, ticks, bytes, s_ownBytes, 0, 0, s_open?.Count ?? 0, s_openBefore));
            s_openBefore = s_open?.Count ?? 0;
            return new HostRun(this, _runs.Count - 1, line, marked, outer);
        }
    }

    /// <summary>
    /// Starts what follows an await of <paramref name="code"/>'s, a line of its own at the top, found
    /// by <paramref name="context"/>; its line. Under the lock.
    /// </summary>
    private int Push(ProfiledCode code, ProfiledCode? context, bool resumed, long ticks, long bytes)
    {
        int line = LineOf(-1, code.Name, KindOf(code.Plugin), code.Resumed, 0);
        _lines[line].Called();
        _runs.Add(new Run(context, resumed, line, ticks, bytes, s_ownBytes, 0, 0, s_open?.Count ?? 0, s_openBefore));
        s_openBefore = s_open?.Count ?? 0;
        return line;
    }

    /// <summary>
    /// Ends the run at <paramref name="depth"/> among what runs, begun as line <paramref name="line"/>,
    /// with what still runs inside it; nothing for one let go already. Whose code runs is set back
    /// to <paramref name="outer"/> where the run <paramref name="marked"/> it.
    /// </summary>
    internal void End(int depth, int line, bool marked, ProfiledCode? outer)
    {
        long ticks = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        lock (_lock)
        {
            if (depth < _runs.Count && _runs[depth].Line == line)
            {
                StopInside(depth - 1, ticks, bytes);
            }
        }

        if (marked)
        {
            Mark(outer);
        }
    }

    /// <summary>
    /// Stops what runs inside the run at <paramref name="back"/>, or everything for -1, innermost
    /// first: each counts its time but what it left out, and leaves out of the run it ran in what
    /// that leaves out too (all of it, for what followed an await); the sections each opened and left
    /// open let go, as a system's are, and those open before each are those before what it ran in
    /// again. Under the lock.
    /// </summary>
    private void StopInside(int back, long ticks, long bytes)
    {
        for (int inside = _runs.Count - 1; inside > back; inside--)
        {
            Run stopped = _runs[inside];
            long ranTicks = ticks - stopped.Since;
            long ranBytes = bytes - stopped.Allocated - (s_ownBytes - stopped.Own);
            if (stopped.Resumed)
            {
                _lines[stopped.Line].Count(ranTicks - stopped.OutTicks, ranBytes - stopped.OutBytes);
            }
            else
            {
                _lines[stopped.Line].Add(ranTicks - stopped.OutTicks, ranBytes - stopped.OutBytes);
            }

            if (inside > 0)
            {
                Run under = _runs[inside - 1];
                (long outTicks, long outBytes) = stopped.Resumed ? (ranTicks, ranBytes) : (stopped.OutTicks, stopped.OutBytes);
                _runs[inside - 1] = under with { OutTicks = under.OutTicks + outTicks, OutBytes = under.OutBytes + outBytes };
            }

            if (s_open is { } open && open.Count > stopped.OpenBefore)
            {
                for (int at = stopped.OpenBefore; at < open.Count; at++)
                {
                    Release(open[at].Slot);
                }

                open.RemoveRange(stopped.OpenBefore, open.Count - stopped.OpenBefore);
            }

            s_openBefore = stopped.Found;
        }

        _runs.RemoveRange(back + 1, _runs.Count - back - 1);
    }

    /// <summary>Starts timing sections and runs into this, on the thread its frames are written on, and lets go of everything timed before.</summary>
    internal void Start()
    {
        _frameThread = Environment.CurrentManagedThreadId;
        lock (_lock)
        {
            _runs.Clear();
        }

        LetGo();
        Volatile.Write(ref s_active, this);
    }

    /// <summary>Stops timing sections into this.</summary>
    internal void Stop() => Interlocked.CompareExchange(ref s_active, null, this);

    /// <summary>
    /// Lets go of what was timed since the last frame was written: the lines of a frame the engine
    /// did not time, and what the background sections still open ran until now.
    /// </summary>
    internal void LetGo()
    {
        lock (_lock)
        {
            foreach (Line line in _lines)
            {
                line.Clear();
            }

            long now = Stopwatch.GetTimestamp();
            for (int slot = 0; slot < _running.Count; slot++)
            {
                if (_running[slot].Line >= 0)
                {
                    _running[slot] = (_running[slot].Line, now);
                }
            }
        }
    }

    /// <inheritdoc/>
    public void Ran(in SystemTiming timing)
    {
        lock (_lock)
        {
            _lines[LineOf(-1, timing.System, KindOf(timing.Plugin), ProfileRole.System, 0)].Add(timing.Ticks, timing.Allocated);
        }
    }

    /// <summary>
    /// Opens a section on this thread, under what runs here (<see cref="Here"/>); a background one
    /// on a thread that runs neither the frame nor a system, as is one opened in a background one.
    /// </summary>
    internal ProfilerSection Open(string name)
    {
        List<(int Line, int Opened, int Slot)> open = s_open ??= [];
        int line;
        int slot = -1;
        long started;
        lock (_lock)
        {
            int parent = Here(open, out byte kind, out bool background);
            line = LineOf(parent, name, kind, ProfileRole.Section, background ? BackgroundFlag : (byte)0);
            started = Stopwatch.GetTimestamp();
            if (background)
            {
                slot = Keep(line, started);
            }
        }

        int opened = ++s_opened;
        open.Add((line, opened, slot));
        return new ProfilerSection(this, line, opened, slot, started, GC.GetAllocatedBytesForCurrentThread(), s_ownBytes);
    }

    /// <summary>
    /// The line what starts here goes under: the innermost section open in what runs here; else the
    /// system running here, unless the frame's thread started a run inside it; else the innermost
    /// run of the frame's thread; else none. Its kind is that line's, and whether it is of a
    /// background thread's: one that runs neither the frame nor a system. Under the lock.
    /// </summary>
    private int Here(List<(int Line, int Opened, int Slot)>? open, out byte kind, out bool background)
    {
        if (open is not null && open.Count > s_openBefore)
        {
            int section = open[^1].Line;
            kind = _lines[section].Kind;
            background = _lines[section].Background;
            return section;
        }

        bool frame = Environment.CurrentManagedThreadId == _frameThread;
        if (s_system is { } system && !(frame && _runs.Count > s_runsBefore))
        {
            kind = KindOf(s_plugin);
            background = false;
            return LineOf(-1, system, kind, ProfileRole.System, 0);
        }

        background = !frame;
        if (frame && _runs.Count > 0)
        {
            int run = _runs[^1].Line;
            kind = _lines[run].Kind;
            return run;
        }

        kind = Scripts;
        return -1;
    }

    /// <summary>
    /// Closes the section opened as <paramref name="opened"/>, and those opened in it and left open,
    /// which count no further; nothing for one already closed. A background one counts what it ran
    /// since the last frame was written, which counted the rest.
    /// </summary>
    internal void Close(int line, int opened, int slot, long started, long allocated, long own)
    {
        long now = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated - (s_ownBytes - own);
        if (s_open is not { } open)
        {
            return;
        }

        int at = open.Count - 1;
        while (at >= 0 && open[at].Opened != opened)
        {
            at--;
        }

        if (at < 0)
        {
            return;
        }

        lock (_lock)
        {
            for (int left = at + 1; left < open.Count; left++)
            {
                Release(open[left].Slot);
            }

            long ticks = now - started;
            if (slot >= 0 && slot < _running.Count && _running[slot].Line == line)
            {
                ticks = now - _running[slot].Since;
                Release(slot);
            }

            _lines[line].Add(ticks, bytes);
        }

        open.RemoveRange(at, open.Count - at);
    }

    /// <summary>A slot among the background sections running, for one of line <paramref name="line"/> timed from <paramref name="since"/>. Under the lock.</summary>
    private int Keep(int line, long since)
    {
        if (_free.TryPop(out int slot))
        {
            _running[slot] = (line, since);
            return slot;
        }

        _running.Add((line, since));
        return _running.Count - 1;
    }

    /// <summary>Frees a slot <see cref="Keep"/> gave; nothing for -1, one of the frame's. Under the lock.</summary>
    private void Release(int slot)
    {
        if (slot >= 0 && slot < _running.Count && _running[slot].Line >= 0)
        {
            _running[slot] = (-1, 0);
            _free.Push(slot);
        }
    }

    /// <summary>
    /// Writes the host's records of frame <paramref name="frame"/> of session
    /// <paramref name="session"/>: the names it gives that were not told yet this session, and the
    /// frame, with each line timed since the last was written, the background sections still open
    /// up to now; those are let go.
    /// </summary>
    internal byte[] Finish(ulong frame, uint session, in HostFrame told)
    {
        var records = new RecordWriter();
        lock (_lock)
        {
            if (_session != session)
            {
                _session = session;
                _names.Clear();
                _fresh.Clear();
            }

            long now = Stopwatch.GetTimestamp();
            for (int slot = 0; slot < _running.Count; slot++)
            {
                (int running, long since) = _running[slot];
                if (running >= 0)
                {
                    _lines[running].Count(now - since);
                    _running[slot] = (running, now);
                }
            }

            int lines = 0;
            foreach (Line line in _lines)
            {
                if (line.Told)
                {
                    lines++;
                    NameOf(line.Name);
                }
            }

            if (_fresh.Count > 0)
            {
                int start = records.Begin(ProfileRecord.HostNames);
                records.U32((uint)(_names.Count - _fresh.Count));
                records.U32((uint)_fresh.Count);
                foreach (string name in _fresh)
                {
                    records.Text(name);
                }

                records.End(start);
                _fresh.Clear();
            }

            int body = records.Begin(ProfileRecord.Host);
            records.U64(frame);
            records.U64(told.GameNs);
            records.U64(told.InterfaceNs);
            records.U64((ulong)Math.Max(0, told.HeapBytes));
            records.U64((ulong)Math.Max(0, told.ProcessBytes));
            records.U32((uint)Math.Max(0, told.Entities));
            records.U32((uint)Math.Max(0, told.Drawn));
            records.U32((uint)Math.Max(0, told.Collections0));
            records.U32((uint)Math.Max(0, told.Collections1));
            records.U32((uint)Math.Max(0, told.Collections2));
            records.U32((uint)lines);
            for (int at = 0; at < _lines.Count; at++)
            {
                Line line = _lines[at];
                if (!line.Told)
                {
                    continue;
                }

                records.U32((uint)at);
                records.U32((uint)(line.Parent + 1));
                records.U32(_names[line.Name]);
                records.U8(line.Kind);
                records.U8((byte)line.Role);
                records.U8(line.Flags);
                records.U64((ulong)Math.Round(Math.Max(0, line.Ticks) * NsPerTick));
                records.U32((uint)line.Calls);
                records.U64((ulong)Math.Max(0, line.Allocated));
                line.Clear();
            }

            records.End(body);
        }

        return records.ToArray();
    }

    /// <summary><paramref name="name"/>'s number this session, given it the first time; told before the next record.</summary>
    private uint NameOf(string name)
    {
        if (!_names.TryGetValue(name, out uint number))
        {
            number = (uint)_names.Count;
            _names.Add(name, number);
            _fresh.Add(name);
        }

        return number;
    }

    /// <summary>
    /// The line of <paramref name="name"/> under <paramref name="parent"/>, made the first time, as
    /// <paramref name="role"/> says, with <paramref name="flags"/>: a background section's or none.
    /// Under the lock.
    /// </summary>
    private int LineOf(int parent, string name, byte kind, ProfileRole role, byte flags)
    {
        if (!_lineOf.TryGetValue((parent, name, kind, role, flags), out int line))
        {
            line = _lines.Count;
            _lines.Add(new Line(parent, name, kind, role, flags));
            _lineOf.Add((parent, name, kind, role, flags), line);
        }

        return line;
    }

    /// <summary>
    /// A run on the frame's thread: whose code its context holds, by which the thread changing back
    /// to one finds it; whether it is what followed an await, a line of its own at the top, rather
    /// than a part or a call inside what it ran in; its line; the timestamp, the thread's allocated
    /// bytes and the Profiler's own it started at; the time and bytes inside it that are not its own,
    /// of what followed an await in it; how many sections were open there as it started; and the
    /// <see cref="s_openBefore"/> it found, given back as it stops.
    /// </summary>
    private readonly record struct Run(ProfiledCode? Code, bool Resumed, int Line, long Since, long Allocated, long Own, long OutTicks, long OutBytes, int OpenBefore, int Found);

    /// <summary>A system, run or section: what it is under, called and is, and what was timed of it since the last frame was written.</summary>
    private sealed class Line(int parent, string name, byte kind, ProfileRole role, byte flags)
    {
        public int Parent { get; } = parent;

        public string Name { get; } = name;

        public byte Kind { get; } = kind;

        public ProfileRole Role { get; } = role;

        public byte Flags { get; } = flags;

        public bool Background => (Flags & BackgroundFlag) != 0;

        public long Ticks { get; private set; }

        public int Calls { get; private set; }

        public long Allocated { get; private set; }

        /// <summary>Whether it is written in the next frame: it ran, or a background section of it is running.</summary>
        public bool Told => Calls > 0 || Ticks > 0;

        public void Add(long ticks, long allocated)
        {
            Ticks += ticks;
            Calls++;
            Allocated += allocated;
        }

        /// <summary>
        /// Time it ran, and bytes it allocated, that are not a whole run: of a background section not
        /// over yet, its run counted once it is, or of what followed an await, which counted its run
        /// as it started.
        /// </summary>
        public void Count(long ticks, long allocated = 0)
        {
            Ticks += ticks;
            Allocated += allocated;
        }

        /// <summary>What follows an await started, its time counted as it stops.</summary>
        public void Called() => Calls++;

        public void Clear()
        {
            Ticks = 0;
            Calls = 0;
            Allocated = 0;
        }
    }

    /// <summary>Records as they are written: each its kind, its body's length and its body, numbers little-endian.</summary>
    private sealed class RecordWriter
    {
        private byte[] _bytes = new byte[256];
        private int _length;

        /// <summary>Starts a record of <paramref name="kind"/>; where it starts, for <see cref="End"/>.</summary>
        public int Begin(byte kind)
        {
            int start = _length;
            U8(kind);
            U32(0);
            return start;
        }

        /// <summary>Ends the record started at <paramref name="start"/>: its body's length written into its header.</summary>
        public void End(int start) =>
            BinaryPrimitives.WriteUInt32LittleEndian(_bytes.AsSpan(start + 1), (uint)(_length - start - ProfileRecord.Header));

        public void U8(byte value) => Room(1)[0] = value;

        public void U32(uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Room(4), value);

        public void U64(ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Room(8), value);

        /// <summary>A name: its length in bytes (u16) and its UTF-8, cut at a character's edge past what a u16 counts.</summary>
        public void Text(string text)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            int length = Math.Min(utf8.Length, ushort.MaxValue);
            while (length < utf8.Length && length > 0 && (utf8[length] & 0xC0) == 0x80)
            {
                length--;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(Room(2), (ushort)length);
            utf8.AsSpan(0, length).CopyTo(Room(length));
        }

        public byte[] ToArray() => _bytes.AsSpan(0, _length).ToArray();

        private Span<byte> Room(int count)
        {
            if (_length + count > _bytes.Length)
            {
                Array.Resize(ref _bytes, Math.Max(_bytes.Length * 2, _length + count));
            }

            Span<byte> room = _bytes.AsSpan(_length, count);
            _length += count;
            return room;
        }
    }
}

/// <summary>A part of the engine's frame or a call of the game's code being timed for the Profiler, ended as it is disposed; see <see cref="HostProfile.Part"/> and <see cref="HostProfile.Call"/>.</summary>
internal readonly struct HostRun : IDisposable
{
    private readonly HostProfile? _profile;
    private readonly ProfiledCode? _outer;
    private readonly int _depth;
    private readonly int _line;
    private readonly bool _marked;

    internal HostRun(HostProfile profile, int depth, int line, bool marked, ProfiledCode? outer)
    {
        _profile = profile;
        _depth = depth;
        _line = line;
        _marked = marked;
        _outer = outer;
    }

    /// <summary>Ends the run, what ran in it but what followed the awaits of the game's code counted to it.</summary>
    public void Dispose() => _profile?.End(_depth, _line, _marked, _outer);
}
