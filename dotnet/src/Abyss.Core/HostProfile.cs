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
/// <see cref="Schedule.Timings"/> tells them, and the sections of the game's code
/// (<see cref="Profiler.Section"/>), each under the system or section it ran in; written once a
/// frame as the host's records, which the engine passes on among its own.
/// </summary>
/// <remarks>
/// <para>
/// A host record (<see cref="ProfileRecord.Host"/>) is little-endian: the frame's number (u64), the
/// game's and the interface's nanoseconds (u64 each), the heap and the process's bytes (u64 each),
/// the entities and those drawn (u32 each), C#'s collections so far by generation (u32 each); then
/// its lines (u32 count), each its number, its parent's number plus one or 0 for none, its name's
/// number (u32 each), its kind (u8: <see cref="Scripts"/> or <see cref="Physics"/>), its flags (u8:
/// <see cref="SectionFlag"/>), its nanoseconds (u64), its runs (u32) and the bytes of C#'s heap it
/// allocated (u64). A line's number stays its own for as long as the profile lives. Names are told
/// once a session in a <see cref="ProfileRecord.HostNames"/> record before the first that uses
/// them, as the engine tells its own: the first one's number and how many (u32 each), then each as
/// its length (u16) and its UTF-8.
/// </para>
/// <para>Runs are told from every thread a schedule runs systems on; a frame is written on the thread it ends on.</para>
/// </remarks>
internal sealed class HostProfile : ISystemTimings
{
    /// <summary>A line of the game's scripts, as the Profiler's first kind of work.</summary>
    internal const byte Scripts = 0;

    /// <summary>A line of a physics package's, as the Profiler's second kind of work.</summary>
    internal const byte Physics = 1;

    /// <summary>A line that is a section of code rather than a system.</summary>
    internal const byte SectionFlag = 1;

    private static readonly double NsPerTick = 1e9 / Stopwatch.Frequency;

    /// <summary>What sections are timed into: the profile recording, if one is.</summary>
    private static HostProfile? s_active;

    /// <summary>The system running on this thread, which the sections opened in it are under.</summary>
    [ThreadStatic]
    private static string? s_system;

    [ThreadStatic]
    private static Type? s_plugin;

    /// <summary>The sections open on this thread, innermost last: each one's line and the number it was opened as.</summary>
    [ThreadStatic]
    private static List<(int Line, int Opened)>? s_open;

    /// <summary>How many of <see cref="s_open"/> were open before the system running started: none of its.</summary>
    [ThreadStatic]
    private static int s_openBefore;

    [ThreadStatic]
    private static int s_opened;

    private readonly Lock _lock = new();
    private readonly Dictionary<(int Parent, string Name, byte Kind, bool Section), int> _lineOf = [];
    private readonly List<Line> _lines = [];
    private readonly Dictionary<string, uint> _names = new(StringComparer.Ordinal);
    private readonly List<string> _fresh = [];
    private uint? _session;

    /// <summary>The profile sections are timed into while it records; null while none does.</summary>
    internal static HostProfile? Active => Volatile.Read(ref s_active);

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

    /// <summary>Starts timing sections into this, and lets go of everything timed before.</summary>
    internal void Start()
    {
        LetGo();
        Volatile.Write(ref s_active, this);
    }

    /// <summary>Stops timing sections into this.</summary>
    internal void Stop() => Interlocked.CompareExchange(ref s_active, null, this);

    /// <summary>Lets go of what was timed since the last frame was written: the lines of a frame the engine did not time.</summary>
    internal void LetGo()
    {
        lock (_lock)
        {
            foreach (Line line in _lines)
            {
                line.Clear();
            }
        }
    }

    /// <inheritdoc/>
    public void Ran(in SystemTiming timing)
    {
        lock (_lock)
        {
            _lines[LineOf(-1, timing.System, KindOf(timing.Plugin), section: false)].Add(timing.Ticks, timing.Allocated);
        }
    }

    /// <summary>Opens a section on this thread, under the section open in the system running here, or under that system, or under none.</summary>
    internal ProfilerSection Open(string name)
    {
        List<(int Line, int Opened)> open = s_open ??= [];
        int line;
        lock (_lock)
        {
            int parent = -1;
            byte kind = Scripts;
            if (open.Count > s_openBefore)
            {
                parent = open[^1].Line;
                kind = _lines[parent].Kind;
            }
            else if (s_system is { } system)
            {
                kind = KindOf(s_plugin);
                parent = LineOf(-1, system, kind, section: false);
            }

            line = LineOf(parent, name, kind, section: true);
        }

        int opened = ++s_opened;
        open.Add((line, opened));
        return new ProfilerSection(this, line, opened, Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());
    }

    /// <summary>Closes the section opened as <paramref name="opened"/>, and those opened in it and left open; nothing for one already closed.</summary>
    internal void Close(int line, int opened, long started, long allocated)
    {
        long ticks = Stopwatch.GetTimestamp() - started;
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

        open.RemoveRange(at, open.Count - at);
        lock (_lock)
        {
            _lines[line].Add(ticks, bytes);
        }
    }

    /// <summary>
    /// Writes the host's records of frame <paramref name="frame"/> of session
    /// <paramref name="session"/>: the names it gives that were not told yet this session, and the
    /// frame, with each line timed since the last was written; those are let go.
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

            int lines = 0;
            foreach (Line line in _lines)
            {
                if (line.Calls > 0)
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
                if (line.Calls == 0)
                {
                    continue;
                }

                records.U32((uint)at);
                records.U32((uint)(line.Parent + 1));
                records.U32(_names[line.Name]);
                records.U8(line.Kind);
                records.U8(line.Section ? SectionFlag : (byte)0);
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

    /// <summary>The line of <paramref name="name"/> under <paramref name="parent"/>, made the first time. Under the lock.</summary>
    private int LineOf(int parent, string name, byte kind, bool section)
    {
        if (!_lineOf.TryGetValue((parent, name, kind, section), out int line))
        {
            line = _lines.Count;
            _lines.Add(new Line(parent, name, kind, section));
            _lineOf.Add((parent, name, kind, section), line);
        }

        return line;
    }

    /// <summary>A system or section: what it is under and called, and what was timed of it since the last frame was written.</summary>
    private sealed class Line(int parent, string name, byte kind, bool section)
    {
        public int Parent { get; } = parent;

        public string Name { get; } = name;

        public byte Kind { get; } = kind;

        public bool Section { get; } = section;

        public long Ticks { get; private set; }

        public int Calls { get; private set; }

        public long Allocated { get; private set; }

        public void Add(long ticks, long allocated)
        {
            Ticks += ticks;
            Calls++;
            Allocated += allocated;
        }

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
