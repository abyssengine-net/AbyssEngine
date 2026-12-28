using System.Buffers.Binary;
using System.Diagnostics;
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

/// <summary>
/// The host's side of the Profiler's frames: the C# systems' runs as a schedule's
/// <see cref="Schedule.Timings"/> tells them, the flows' code (<see cref="Schedule.AddFlow"/>), and
/// the sections of the game's code (<see cref="Profiler.Section"/>), each under the system, flow or
/// section it ran in; written once a frame as the host's records, which the engine passes on among
/// its own.
/// </summary>
/// <remarks>
/// <para>
/// A host record (<see cref="ProfileRecord.Host"/>) is little-endian: the frame's number (u64), the
/// game's and the interface's nanoseconds (u64 each), the heap and the process's bytes (u64 each),
/// the entities and those drawn (u32 each), C#'s collections so far by generation (u32 each); then
/// its lines (u32 count), each its number, its parent's number plus one or 0 for none, its name's
/// number (u32 each), its kind (u8: <see cref="Scripts"/> or <see cref="Physics"/>), its flags (u8:
/// <see cref="SectionFlag"/>, <see cref="BackgroundFlag"/>, <see cref="FlowFlag"/>), its nanoseconds
/// (u64), its runs (u32) and the bytes of C#'s heap it allocated (u64). A line's number stays its
/// own for as long as the profile lives. Names are told once a session in a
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
/// A flow's code is known by an <see cref="AsyncLocal{T}"/> set as it starts, which every await of
/// its carries on to what follows: as the frame's thread changes to and from a context that holds
/// it, the flow's code starts and stops running there. What a flow runs is its own alone: where an
/// await of one comes back inside another's code, as a task one finished goes on at once, the
/// other's time waits while it runs. Its runs are its starts and the times its awaits came back.
/// </para>
/// <para>
/// The engine's own C# in the frame is timed in parts (<see cref="Part"/>, <see cref="EngineFlag"/>):
/// the interface's step and the async code's, each with the parts inside it, so no time of the
/// game's frame is left unnamed but what goes between them. A part's time is the time it ran,
/// those inside it included, but not the flows whose code ran in it, which is theirs.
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

    /// <summary>A line that is a section of code rather than a system.</summary>
    internal const byte SectionFlag = 1;

    /// <summary>A line of a section on a background thread, counted apart from the frame.</summary>
    internal const byte BackgroundFlag = 2;

    /// <summary>A line that is a flow's code rather than a system.</summary>
    internal const byte FlowFlag = 4;

    /// <summary>A line that is a part of the engine's frame (<see cref="Part"/>) rather than a system.</summary>
    internal const byte EngineFlag = 8;

    private static readonly double NsPerTick = 1e9 / Stopwatch.Frequency;

    /// <summary>The flow whose code runs here: set as it starts, and carried by its awaits to what follows each.</summary>
    private static readonly AsyncLocal<Flow?> s_flow = new(FlowChanged);

    /// <summary>What sections are timed into: the profile recording, if one is.</summary>
    private static HostProfile? s_active;

    /// <summary>The system running on this thread, which the sections opened in it are under.</summary>
    [ThreadStatic]
    private static string? s_system;

    [ThreadStatic]
    private static Type? s_plugin;

    /// <summary>
    /// The sections open on this thread, innermost last: each one's line, the number it was opened
    /// as, and its slot among the background sections running, or -1 for one of the frame's.
    /// </summary>
    [ThreadStatic]
    private static List<(int Line, int Opened, int Slot)>? s_open;

    /// <summary>How many of <see cref="s_open"/> were open before the system running started: none of its.</summary>
    [ThreadStatic]
    private static int s_openBefore;

    [ThreadStatic]
    private static int s_opened;

    private readonly Lock _lock = new();
    private readonly Dictionary<(int Parent, string Name, byte Kind, byte Flags), int> _lineOf = [];
    private readonly List<Line> _lines = [];
    private readonly Dictionary<string, uint> _names = new(StringComparer.Ordinal);
    private readonly List<string> _fresh = [];

    /// <summary>
    /// The background sections open now, by slot: each one's line and the timestamp its time is
    /// counted from, which each frame written moves on; a free slot's line is -1.
    /// </summary>
    private readonly List<(int Line, long Since)> _running = [];
    private readonly Stack<int> _free = new();

    /// <summary>
    /// What runs on the frame's thread now, innermost last: flows' code, and parts of the engine's
    /// frame (<see cref="Part"/>); more than one flow where an await of one came back inside
    /// another's code. Frame thread, under the lock.
    /// </summary>
    private readonly List<Run> _runs = [];

    /// <summary>The time the frame's thread spent in flows' code so far, in ticks: what a part they ran in takes out of its own.</summary>
    private long _flowTicks;

    /// <summary>The bytes of C#'s heap flows' code allocated on the frame's thread so far.</summary>
    private long _flowBytes;
    private uint? _session;

    /// <summary>The thread the frames are written on, which started the profile: a section on any other outside a system is a background one.</summary>
    private int _frameThread;

    /// <summary>The profile sections are timed into while it records; null while none does.</summary>
    internal static HostProfile? Active => Volatile.Read(ref s_active);

    /// <summary>The system running on this thread and its plugin, as <see cref="Running"/> was told; none outside one, or while nothing times systems.</summary>
    internal static (string? System, Type? Plugin) RunningHere => (s_system, s_plugin);

    /// <summary>The kind a plugin's systems are of: the engine's physics packages' are physics, the rest the game's scripts.</summary>
    internal static byte KindOf(Type? plugin) =>
        plugin?.Namespace?.StartsWith("Abyss.Physics", StringComparison.Ordinal) == true ? Physics : Scripts;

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
    /// Runs <paramref name="start"/>, which starts <paramref name="flow"/>, as that flow's code: it,
    /// and what follows each await of the flow's, is timed as the flow's while a profile records.
    /// </summary>
    internal static void StartFlow(Flow flow, Action start)
    {
        // Set whether or not a profile records now, as one may start while the flow goes on.
        Flow? outer = s_flow.Value;
        s_flow.Value = flow;
        try
        {
            start();
        }
        finally
        {
            s_flow.Value = outer;
        }
    }

    /// <summary>
    /// Told as the flow of the context this thread runs in changes, whatever thread: one that a
    /// flow's task runs on too, of which only the frame's runs the flow's own code. An exception
    /// thrown here ends the process (.NET's <c>ExecutionContext.OnValuesChanged</c>), and none is.
    /// </summary>
    private static void FlowChanged(AsyncLocalValueChangedArgs<Flow?> change)
    {
        if (Active is { } profile && Environment.CurrentManagedThreadId == profile._frameThread)
        {
            profile.FlowRuns(change.CurrentValue);
        }
    }

    /// <summary>
    /// The flow whose code runs on the frame's thread is now <paramref name="now"/>, or none: what
    /// ran until now is counted to the flow that was running, if one was. One that was running
    /// already, an await of another's having come back inside it, goes on, those inside it stopped;
    /// none goes back to the part the flows ran in, if any; any other flow starts, inside what runs.
    /// </summary>
    private void FlowRuns(Flow? now)
    {
        long ticks = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        lock (_lock)
        {
            Paused(ticks, bytes);
            int back = _runs.Count - 1;
            while (back >= 0 && (now is null ? !_runs[back].Part : !ReferenceEquals(_runs[back].Flow, now)))
            {
                back--;
            }

            if (back >= 0 || now is null)
            {
                StopInside(back);
                GoOn(ticks, bytes);
                return;
            }

            int line = LineOf(-1, now.Name, KindOf(now.Plugin), FlowFlag);
            _lines[line].Called();
            Push(new Run(now, line, ticks, bytes, 0, 0, s_open?.Count ?? 0, s_openBefore));
        }
    }

    /// <summary>
    /// Starts timing a part of the engine's frame, <paramref name="name"/> under the part it runs
    /// in if any, ended as what it returns is disposed: its time but that of the flows whose code
    /// ran in it, which is theirs. Nothing on a thread other than the frame's, or while no profile
    /// records.
    /// </summary>
    internal static EnginePart Part(string name) =>
        Active is { } profile && Environment.CurrentManagedThreadId == profile._frameThread ? profile.Begin(name) : default;

    /// <summary>Starts timing a part on the frame's thread; see <see cref="Part"/>.</summary>
    private EnginePart Begin(string name)
    {
        long ticks = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        lock (_lock)
        {
            Paused(ticks, bytes);
            int parent = _runs.Count > 0 && _runs[^1].Part ? _runs[^1].Line : -1;
            int line = LineOf(parent, name, Scripts, EngineFlag);
            Push(new Run(null, line, ticks, bytes, _flowTicks, _flowBytes, s_open?.Count ?? 0, s_openBefore));
            return new EnginePart(this, _runs.Count - 1, line);
        }
    }

    /// <summary>Ends the part at <paramref name="depth"/> among what runs, begun as line <paramref name="line"/>, with what still runs inside it; nothing for one let go already.</summary>
    internal void End(int depth, int line)
    {
        long ticks = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        lock (_lock)
        {
            if (depth >= _runs.Count || _runs[depth] is not { Part: true } part || part.Line != line)
            {
                return;
            }

            Paused(ticks, bytes);
            StopInside(depth - 1);
            _lines[line].Add(
                ticks - part.Since - (_flowTicks - part.FlowTicks),
                bytes - part.Allocated - (_flowBytes - part.FlowBytes));
            GoOn(ticks, bytes);
        }
    }

    /// <summary>The flow running innermost, if one is, counts what it ran until now. Under the lock.</summary>
    private void Paused(long ticks, long bytes)
    {
        if (_runs.Count > 0 && _runs[^1].Flow is not null)
        {
            Run running = _runs[^1];
            _lines[running.Line].Count(ticks - running.Since, bytes - running.Allocated);
            _flowTicks += ticks - running.Since;
            _flowBytes += bytes - running.Allocated;
        }
    }

    /// <summary>The flow running innermost, if one is, goes on from now. Under the lock.</summary>
    private void GoOn(long ticks, long bytes)
    {
        if (_runs.Count > 0 && _runs[^1].Flow is not null)
        {
            _runs[^1] = _runs[^1] with { Since = ticks, Allocated = bytes };
        }
    }

    /// <summary>Starts <paramref name="run"/> inside what runs: the sections opened in it are its own. Under the lock.</summary>
    private void Push(Run run)
    {
        _runs.Add(run);
        s_openBefore = run.OpenBefore;
    }

    /// <summary>
    /// Stops what runs inside the run at <paramref name="back"/>, or everything for -1: the sections
    /// each opened and left open let go, as a system's are, and those open before each are those
    /// before what it ran in again. Under the lock.
    /// </summary>
    private void StopInside(int back)
    {
        for (int inside = _runs.Count - 1; inside > back; inside--)
        {
            Run stopped = _runs[inside];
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

    /// <summary>Starts timing sections and flows into this, on the thread its frames are written on, and lets go of everything timed before.</summary>
    internal void Start()
    {
        _frameThread = Environment.CurrentManagedThreadId;
        lock (_lock)
        {
            _runs.Clear();
            (_flowTicks, _flowBytes) = (0, 0);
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
            _lines[LineOf(-1, timing.System, KindOf(timing.Plugin), 0)].Add(timing.Ticks, timing.Allocated);
        }
    }

    /// <summary>
    /// Opens a section on this thread, under the section open in the system or flow running here,
    /// or under that system or flow, or under none; a background one on a thread that runs neither
    /// the frame nor a system, as is one opened in a background one.
    /// </summary>
    internal ProfilerSection Open(string name)
    {
        List<(int Line, int Opened, int Slot)> open = s_open ??= [];
        int line;
        int slot = -1;
        long started;
        lock (_lock)
        {
            int parent = -1;
            byte kind = Scripts;
            bool background;
            if (open.Count > s_openBefore)
            {
                parent = open[^1].Line;
                kind = _lines[parent].Kind;
                background = _lines[parent].Background;
            }
            else if (s_system is { } system)
            {
                kind = KindOf(s_plugin);
                parent = LineOf(-1, system, kind, 0);
                background = false;
            }
            else if (Environment.CurrentManagedThreadId != _frameThread)
            {
                background = true;
            }
            else
            {
                if (_runs.Count > 0)
                {
                    parent = _runs[^1].Line;
                    kind = _lines[parent].Kind;
                }

                background = false;
            }

            line = LineOf(parent, name, kind, (byte)(SectionFlag | (background ? BackgroundFlag : 0)));
            started = Stopwatch.GetTimestamp();
            if (background)
            {
                slot = Keep(line, started);
            }
        }

        int opened = ++s_opened;
        open.Add((line, opened, slot));
        return new ProfilerSection(this, line, opened, slot, started, GC.GetAllocatedBytesForCurrentThread());
    }

    /// <summary>
    /// Closes the section opened as <paramref name="opened"/>, and those opened in it and left open,
    /// which count no further; nothing for one already closed. A background one counts what it ran
    /// since the last frame was written, which counted the rest.
    /// </summary>
    internal void Close(int line, int opened, int slot, long started, long allocated)
    {
        long now = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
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
    /// The line of <paramref name="name"/> under <paramref name="parent"/>, made the first time, its
    /// <paramref name="flags"/> those of a section, a background one and a flow, none for a system.
    /// Under the lock.
    /// </summary>
    private int LineOf(int parent, string name, byte kind, byte flags)
    {
        if (!_lineOf.TryGetValue((parent, name, kind, flags), out int line))
        {
            line = _lines.Count;
            _lines.Add(new Line(parent, name, kind, flags));
            _lineOf.Add((parent, name, kind, flags), line);
        }

        return line;
    }

    /// <summary>
    /// A flow's code or a part of the engine's frame running on the frame's thread: its flow, none
    /// for a part; its line; the timestamp and the thread's allocated bytes its time counts from, a
    /// flow's from where it last went on and a part's from its start; for a part, the flows' time
    /// and bytes as it started; how many sections were open there as it started; and the
    /// <see cref="s_openBefore"/> it found, given back as it stops.
    /// </summary>
    private readonly record struct Run(Flow? Flow, int Line, long Since, long Allocated, long FlowTicks, long FlowBytes, int OpenBefore, int Found)
    {
        public bool Part => Flow is null;
    }

    /// <summary>A system, flow, part or section: what it is under and called, and what was timed of it since the last frame was written.</summary>
    private sealed class Line(int parent, string name, byte kind, byte flags)
    {
        public int Parent { get; } = parent;

        public string Name { get; } = name;

        public byte Kind { get; } = kind;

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
        /// over yet, its run counted once it is, or of a flow's run, which counted it as it started.
        /// </summary>
        public void Count(long ticks, long allocated = 0)
        {
            Ticks += ticks;
            Allocated += allocated;
        }

        /// <summary>A flow's run started, its time counted as it goes.</summary>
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

/// <summary>A part of the engine's frame being timed for the Profiler, ended as it is disposed; see <see cref="HostProfile.Part"/>.</summary>
internal readonly struct EnginePart : IDisposable
{
    private readonly HostProfile? _profile;
    private readonly int _depth;
    private readonly int _line;

    internal EnginePart(HostProfile profile, int depth, int line)
    {
        _profile = profile;
        _depth = depth;
        _line = line;
    }

    /// <summary>Ends the part, what ran in it but flows' code counted to it.</summary>
    public void Dispose() => _profile?.End(_depth, _line);
}
