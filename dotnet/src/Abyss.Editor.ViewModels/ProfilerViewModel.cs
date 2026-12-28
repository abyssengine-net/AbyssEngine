using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What a part of a frame's main-thread time is spent on, in the order the Profiler's graph stacks them.</summary>
public enum ProfileKind
{
    /// <summary>The game's C#: its systems, their commands, and the rest of its code each frame and fixed step.</summary>
    Scripts,

    /// <summary>The engine's physics packages' systems.</summary>
    Physics,

    /// <summary>Bevy's main schedules and their systems, the game's C# within them left out, and Bevy's extraction of what the render thread draws.</summary>
    Engine,

    /// <summary>The editor's own work each frame: its interface drawn, and the rest.</summary>
    Editor,

    /// <summary>Between the frame's schedules and the next frame's: the display, the render thread and the platform's events waited for.</summary>
    Waiting,
}

/// <summary>A line of the Profiler's table: a kind of work, or what it was spent on under it.</summary>
/// <param name="Key">What it is known by, which <see cref="ProfilerViewModel.Toggle"/> opens and closes.</param>
/// <param name="Name">What it says.</param>
/// <param name="Detail">What it says after its name, dimmed: the crate one of Bevy's systems is of; null for none.</param>
/// <param name="Path">What its tooltip says: the full path of one of Bevy's systems; null for none.</param>
/// <param name="Kind">The kind of work it is, or of; null for the render thread's.</param>
/// <param name="TotalMs">Its time, in milliseconds.</param>
/// <param name="SelfMs">Its time no line under it accounts for.</param>
/// <param name="Calls">How many times it ran, for a system, a flow or a section; zero for a part of a frame.</param>
/// <param name="Allocated">How many bytes of C#'s heap it allocated.</param>
/// <param name="Depth">How far in it is: 0 for a kind, 1 under it, and on.</param>
/// <param name="HasChildren">Whether there are lines under it.</param>
/// <param name="Open">Whether those lines are shown.</param>
/// <param name="Section">Whether it is a section of the game's code (<see cref="Profiler.Section"/>).</param>
public sealed record ProfileRow(
    string Key,
    string Name,
    string? Detail,
    string? Path,
    ProfileKind? Kind,
    double TotalMs,
    double SelfMs,
    int Calls,
    long Allocated,
    int Depth,
    bool HasChildren,
    bool Open,
    bool Section);

/// <summary>What was counted as a frame ended, beside its time: memory, entities, and C#'s collections so far.</summary>
/// <param name="HeapBytes">C#'s heap.</param>
/// <param name="ProcessBytes">The process's memory, as the platform counts it.</param>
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

/// <summary>What a frame's time was spent on, under a kind of work or another line: a system, a flow, a section, a schedule or a part.</summary>
internal sealed class ProfileLine(
    string key,
    string name,
    string? detail,
    string? path,
    ProfileKind? kind,
    double totalMs,
    double selfMs,
    int calls,
    long allocated,
    bool section,
    IReadOnlyList<ProfileLine> lines)
{
    /// <summary>What it is known by among the lines beside it.</summary>
    public string Key { get; } = key;

    public string Name { get; } = name;

    public string? Detail { get; } = detail;

    /// <summary>The full path of one of Bevy's systems, null for any other line.</summary>
    public string? Path { get; } = path;

    public ProfileKind? Kind { get; } = kind;

    public double TotalMs { get; } = totalMs;

    public double SelfMs { get; } = selfMs;

    public int Calls { get; } = calls;

    public long Allocated { get; } = allocated;

    public bool Section { get; } = section;

    /// <summary>The lines under it, the most first.</summary>
    public IReadOnlyList<ProfileLine> Lines { get; } = lines;
}

/// <summary>A frame as the Profiler shows it: its time by kind of work and the lines under each, the render thread's, the background threads', and the counters.</summary>
public sealed class ProfileFrame
{
    private readonly double[] _kinds;
    private double[]? _gpuWork;

    internal ProfileFrame(
        ulong number,
        double totalMs,
        double[] kinds,
        IReadOnlyList<ProfileLine> lines,
        IReadOnlyList<ProfileLine> background,
        long allocated,
        (int Young, int Middle, int Old) collected,
        ProfileCounters counters)
    {
        Number = number;
        TotalMs = totalMs;
        _kinds = kinds;
        Lines = lines;
        Background = background;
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

    /// <summary>What each kind was spent on, each kind's in order of their time, with the lines under them.</summary>
    internal IReadOnlyList<ProfileLine> Lines { get; }

    /// <summary>The sections of the game's code that ran on its own threads during it, the most first, with those opened in them under them: none of its time.</summary>
    internal IReadOnlyList<ProfileLine> Background { get; }

    /// <summary>How many bytes of C#'s heap the game's systems allocated.</summary>
    public long Allocated { get; }

    /// <summary>C#'s collections during it, by generation.</summary>
    public (int Young, int Middle, int Old) Collected { get; }

    /// <summary>Whether C# collected during it.</summary>
    public bool Collects => Collected.Young + Collected.Middle + Collected.Old > 0;

    /// <summary>What was counted as it ended.</summary>
    public ProfileCounters Counters { get; }

    /// <summary>How long the render thread worked drawing it, its wait for the display left out; null until the render thread has drawn it.</summary>
    public double? RenderMs { get; private set; }

    /// <summary>The render thread's parts, the wait for the display among them, each with the render world's systems that ran in it; empty until it has drawn it.</summary>
    internal IReadOnlyList<ProfileLine> RenderParts { get; private set; } = [];

    /// <summary>
    /// The GPU's time over drawing it, every pass measured together; null until it is measured, a
    /// few frames after it is drawn, and for a frame drawn while the GPU was not timed.
    /// </summary>
    public double? GpuMs { get; private set; }

    /// <summary>The GPU's time on <paramref name="work"/>, every camera's together; zero until it is measured.</summary>
    public double GpuWorkMs(GpuWork work) => _gpuWork is { } measured ? measured[(int)work] : 0;

    /// <summary>The GPU's time by camera, the most first, then what no camera drew, each with its kinds of work; empty until it is measured.</summary>
    internal IReadOnlyList<GpuLine> GpuLines { get; private set; } = [];

    internal void Rendered(double workMs, IReadOnlyList<ProfileLine> parts)
    {
        RenderMs = workMs;
        RenderParts = parts;
    }

    internal void Measured(double gpuMs, double[] work, IReadOnlyList<GpuLine> lines)
    {
        GpuMs = gpuMs;
        _gpuWork = work;
        GpuLines = lines;
    }
}

/// <summary>
/// The Profiler: where each frame's time went while the game plays or is edited in the editor (the
/// game's C# systems by name with the sections of its code, the physics packages', Bevy's schedules
/// with their systems, the editor's own work and the wait for the display), with the game's
/// allocations, C# garbage collections and the counters, for the last <see cref="Kept"/> frames,
/// the render thread beside them, part by part, the sections the game's own threads ran during
/// each, and the GPU's time by camera and pass while <see cref="GpuWanted"/>.
/// </summary>
/// <remarks>
/// <para>
/// What a frame was spent on is read from the profile's records (<see cref="Read"/>), the same
/// whether they are the editor's own engine's or a game's: the engine's record of the frame
/// (Bevy's schedules and systems and the host's calls inside them), which comes once the next frame
/// has started, and the host's (its C# systems, flows and sections, and what it counted), which it writes
/// as the frame ends (<see cref="HostFrameEnded"/>) and the engine passes on among its own. The
/// render thread's record comes later still, and the GPU's a few frames after that, once the GPU
/// has drawn the frame and its times are read back.
/// </para>
/// <para>
/// The records are the editor's own world's, or those a built game sends <see cref="Server"/> while
/// it is shown (<see cref="Target"/>), which its link to the editor takes from its world as the
/// editor does from its own.
/// </para>
/// <para>
/// The kinds add up to the frame. The game's C# is everything its frame and fixed steps took
/// (systems, commands and the rest, async code included), with the physics packages' systems
/// separate; the editor is the host's frame minus the game's, which in a built game is its link to
/// the Profiler, the engine's; the engine is Bevy's schedules minus the host calls, and its
/// extraction between frames; and waiting is the rest. The sections the game's own threads ran are
/// none of it: a thread's time is not the frame's, and several add up to more than the frame.
/// </para>
/// <para>Interface thread, except for <see cref="Timings"/>, which schedules tell from theirs.</para>
/// </remarks>
public sealed partial class ProfilerViewModel
{
    /// <summary>How many frames are kept: the most recent.</summary>
    public const int Kept = 300;

    /// <summary>What the render thread's work is called in the table.</summary>
    public const string RenderThread = "Render thread";

    /// <summary>What the sections the game's own threads ran are called in the table.</summary>
    public const string BackgroundThreads = "Background threads";

    /// <summary>What the time of the game's frame that no line names is called: what runs between them.</summary>
    private const string OtherCode = "The rest";
    private const string Interface = "Interface";
    private const string EditorRest = "The rest";
    private const string FixedSteps = "Fixed steps";
    private const string ProfilerOwn = "Profiler";

    /// <summary>What the engine names the systems it ran between the frame's schedules (<c>abyss_core::profile::EXTRACT</c>).</summary>
    private const string Extract = "Extract";

    /// <summary>Which of the render thread's parts is its wait for the display (<c>abyss_core::profile::RENDER_PARTS</c>).</summary>
    private const int WaitPart = 1;

    private readonly ProfileRecorder _recorder = new();
    private readonly ProfileRecords _read;
    private readonly List<string> _names = [];
    private readonly List<string> _hostNames = [];
    private readonly Dictionary<ulong, HostTold> _pending = [];
    private readonly List<ProfileFrame> _frames = [];
    private readonly HashSet<string> _open = new(StringComparer.Ordinal) { nameof(ProfileKind.Scripts) };
    private readonly bool[] _hidden = new bool[Enum.GetValues<ProfileKind>().Length];
    private ProfileCounters? _lastCounters;

    /// <summary>A Profiler showing nothing yet.</summary>
    public ProfilerViewModel() => _read = Read;

    /// <summary>Whether the Profiler records while it is open: its Record button.</summary>
    public bool Recording { get; set; } = true;

    /// <summary>What a schedule is told each of the game's systems' runs, while the Profiler records; see <see cref="Schedule.Timings"/>.</summary>
    public ISystemTimings Timings => _recorder.Timings;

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

    /// <summary>
    /// Starts recording <paramref name="world"/>'s frames, the engine's side and the game's systems
    /// and sections, or stops: what was being put together is let go; the frames kept stay.
    /// </summary>
    public void Record(World world, bool recording)
    {
        ArgumentNullException.ThrowIfNull(world);
        _recorder.Record(world, recording);
        _pending.Clear();
        _lastCounters = null;
    }

    /// <summary>
    /// The host's frame of <paramref name="world"/> ended: how long the game's frame took of it and
    /// the editor's interface, and what it counted, told with the game's systems and sections timed
    /// since the last frame ended; then what the engine finished of the frames before is read.
    /// </summary>
    /// <param name="world">The world recording.</param>
    /// <param name="gameMs">How long the game's frame took: its systems, commands and the rest of its code.</param>
    /// <param name="interfaceMs">How long the editor's interface took to draw.</param>
    /// <param name="counters">What the editor counted.</param>
    public void HostFrameEnded(World world, double gameMs, double interfaceMs, ProfileCounters counters)
    {
        ArgumentNullException.ThrowIfNull(world);
        _recorder.Ended(world, Told(gameMs, interfaceMs, counters), _read);
    }

    /// <summary>
    /// The host's records of frame <paramref name="frame"/> of <paramref name="session"/>, which the
    /// engine passes on: the game's systems and sections timed since the last; null while the
    /// engine times no frame, and what was timed is let go.
    /// </summary>
    internal byte[]? EndHostFrame(ulong? frame, uint session, double gameMs, double interfaceMs, ProfileCounters counters) =>
        _recorder.EndHost(frame, session, Told(gameMs, interfaceMs, counters));

    /// <summary>What the host tells of a frame, from what the editor took of it and counted.</summary>
    private static HostFrame Told(double gameMs, double interfaceMs, ProfileCounters counters) => new(
        HostFrame.Ns(gameMs),
        HostFrame.Ns(interfaceMs),
        counters.HeapBytes,
        counters.ProcessBytes,
        counters.Entities,
        counters.Drawn,
        counters.Collections0,
        counters.Collections1,
        counters.Collections2);

    /// <summary>
    /// Reads profile records as the engine gives them, each a frame's, a drawing's, the host's or
    /// what they name: frames put together and kept, the newest picked while it is followed. A
    /// record cut short, or one that names what was never told, is passed over.
    /// </summary>
    public void Read(ReadOnlySpan<byte> records)
    {
        while (records.Length >= ProfileRecord.Header)
        {
            byte kind = records[0];
            int length = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(records[1..]), int.MaxValue);
            if (records.Length - ProfileRecord.Header < length)
            {
                return;
            }

            var body = new Body(records.Slice(ProfileRecord.Header, length));
            records = records[(ProfileRecord.Header + length)..];
            switch (kind)
            {
                case ProfileRecord.Started:
                    Started();
                    break;
                case ProfileRecord.Names:
                    ReadNames(ref body, _names);
                    break;
                case ProfileRecord.HostNames:
                    ReadNames(ref body, _hostNames);
                    break;
                case ProfileRecord.Host:
                    ReadHost(ref body);
                    break;
                case ProfileRecord.Frame:
                    ReadFrame(ref body);
                    break;
                case ProfileRecord.Render:
                    ReadRender(ref body);
                    break;
                case ProfileRecord.GpuAbout:
                    ReadGpuAbout(ref body);
                    break;
                case ProfileRecord.Gpu:
                    ReadGpu(ref body);
                    break;
            }
        }
    }

    /// <summary>Forgets every frame kept and every one being put together.</summary>
    public void Clear()
    {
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
    /// what it was spent on, the most first, and under those that are open what they were; then the
    /// render thread's, its parts under it and their systems under them; then the background
    /// threads', the sections they ran under it, as the game's C#.
    /// </summary>
    public IReadOnlyList<ProfileRow> RowsOf(ProfileFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var rows = new List<ProfileRow>();
        foreach (ProfileKind kind in Enum.GetValues<ProfileKind>())
        {
            List<ProfileLine> under = [.. frame.Lines.Where(line => line.Kind == kind)];
            double total = frame.KindMs(kind);
            double accounted = under.Sum(line => line.TotalMs);
            string key = kind.ToString();
            bool open = _open.Contains(key) && under.Count > 0;
            rows.Add(new ProfileRow(key, kind.ToString(), null, null, kind, total, Math.Max(0, total - accounted), 0, under.Sum(line => line.Allocated), 0, under.Count > 0, open, false));
            if (open)
            {
                AddRows(rows, under, key, 1);
            }
        }

        if (frame.RenderParts.Count > 0)
        {
            double total = frame.RenderParts.Sum(part => part.TotalMs);
            bool open = _open.Contains(RenderThread);
            rows.Add(new ProfileRow(RenderThread, RenderThread, null, null, null, total, 0, 0, 0, 0, true, open, false));
            if (open)
            {
                AddRows(rows, frame.RenderParts, RenderThread, 1);
            }
        }

        if (frame.Background.Count > 0)
        {
            double total = frame.Background.Sum(line => line.TotalMs);
            bool open = _open.Contains(BackgroundThreads);
            rows.Add(new ProfileRow(BackgroundThreads, BackgroundThreads, null, null, ProfileKind.Scripts, total, 0, 0, frame.Background.Sum(line => line.Allocated), 0, true, open, false));
            if (open)
            {
                AddRows(rows, frame.Background, BackgroundThreads, 1);
            }
        }

        return rows;
    }

    /// <summary>
    /// What one of Bevy's systems is called in the table, and the crate it is of: its function with
    /// the type it is of and the types it is made for, without their paths,
    /// <c>bevy_render::extract_resource::extract_resource&lt;bevy_core_pipeline::tonemapping::TonemappingLuts&gt;</c>
    /// as <c>extract_resource&lt;TonemappingLuts&gt;</c> of <c>bevy_render</c>.
    /// </summary>
    internal static (string Name, string? Crate) SystemName(string full)
    {
        ArgumentNullException.ThrowIfNull(full);
        int generic = full.IndexOf('<', StringComparison.Ordinal);
        string path = generic < 0 ? full : full[..generic];
        string[] segments = path.Split("::");
        string? crate = segments.Length > 1 ? segments[0] : null;

        // A closure is said as the function it is in; a method with its type.
        int last = segments.Length - 1;
        int closures = 0;
        while (last > 0 && segments[last] == "{{closure}}")
        {
            closures++;
            last--;
        }

        string name = segments[last];
        if (last > 0 && segments[last - 1].Length > 0 && char.IsUpper(segments[last - 1][0]))
        {
            name = $"{segments[last - 1]}::{name}";
        }

        var said = new StringBuilder(name);
        if (generic >= 0)
        {
            said.Append(WithoutPaths(full.AsSpan(generic)));
        }

        for (int at = 0; at < closures; at++)
        {
            said.Append("::{{closure}}");
        }

        return (said.ToString(), crate);
    }

    /// <summary>Type names with each path cut to its last part: <c>&lt;a::B, c::D&lt;e::F&gt;&gt;</c> as <c>&lt;B, D&lt;F&gt;&gt;</c>.</summary>
    private static string WithoutPaths(ReadOnlySpan<char> types)
    {
        var said = new StringBuilder(types.Length);
        int word = 0;
        for (int at = 0; at <= types.Length; at++)
        {
            bool part = at < types.Length && (char.IsLetterOrDigit(types[at]) || types[at] == '_' || types[at] == ':');
            if (part)
            {
                continue;
            }

            // A path after a closing '>' is a method of the type before it, its "::" kept: Assets<Mesh>::track_assets.
            ReadOnlySpan<char> path = types[word..at];
            int cut = path.LastIndexOf("::", StringComparison.Ordinal);
            if (path.StartsWith("::", StringComparison.Ordinal))
            {
                said.Append("::");
            }

            said.Append(cut < 0 ? path : path[(cut + 2)..]);
            if (at < types.Length)
            {
                said.Append(types[at]);
            }

            word = at + 1;
        }

        return said.ToString();
    }

    private void AddRows(List<ProfileRow> rows, IReadOnlyList<ProfileLine> lines, string parent, int depth)
    {
        foreach (ProfileLine line in lines)
        {
            string key = $"{parent}/{line.Key}";
            bool hasChildren = line.Lines.Count > 0;
            bool open = hasChildren && _open.Contains(key);
            rows.Add(new ProfileRow(key, line.Name, line.Detail, line.Path, line.Kind, line.TotalMs, line.SelfMs, line.Calls, line.Allocated, depth, hasChildren, open, line.Section));
            if (open)
            {
                AddRows(rows, line.Lines, key, depth + 1);
            }
        }
    }

    /// <summary>A session started: the names and what was being put together are let go, as the engine let go of its side.</summary>
    private void Started()
    {
        _names.Clear();
        _hostNames.Clear();
        _pending.Clear();
        _lastCounters = null;
    }

    private static void ReadNames(ref Body body, List<string> names)
    {
        uint first = body.U32();
        uint count = body.U32();
        if (first != names.Count)
        {
            return;
        }

        var told = new List<string>();
        for (uint at = 0; at < count && body.Whole; at++)
        {
            told.Add(body.Text());
        }

        if (body.Whole)
        {
            names.AddRange(told);
        }
    }

    /// <summary>The host's side of a frame: what it took and counted, and its systems, flows and sections, kept until the engine's record of the frame comes.</summary>
    private void ReadHost(ref Body body)
    {
        ulong frame = body.U64();
        double gameMs = body.U64() / 1e6;
        double interfaceMs = body.U64() / 1e6;
        var counters = new ProfileCounters(
            (long)Math.Min(body.U64(), long.MaxValue),
            (long)Math.Min(body.U64(), long.MaxValue),
            (int)Math.Min(body.U32(), int.MaxValue),
            (int)Math.Min(body.U32(), int.MaxValue),
            (int)Math.Min(body.U32(), int.MaxValue),
            (int)Math.Min(body.U32(), int.MaxValue),
            (int)Math.Min(body.U32(), int.MaxValue));
        uint count = body.U32();
        var lines = new List<HostLine>();
        for (uint at = 0; at < count && body.Whole; at++)
        {
            int line = (int)Math.Min(body.U32(), int.MaxValue);
            int parent = (int)Math.Min(body.U32(), int.MaxValue) - 1;
            string? name = Named(_hostNames, body.U32());
            ProfileKind kind = body.U8() == HostProfile.Physics ? ProfileKind.Physics : ProfileKind.Scripts;
            var role = (ProfileRole)body.U8();
            byte flags = body.U8();
            double ms = body.U64() / 1e6;
            int calls = (int)Math.Min(body.U32(), int.MaxValue);
            long allocated = (long)Math.Min(body.U64(), long.MaxValue);
            if (name is null)
            {
                return;
            }

            lines.Add(new HostLine(
                line,
                parent,
                name,
                kind,
                role,
                (flags & HostProfile.BackgroundFlag) != 0,
                ms,
                calls,
                allocated));
        }

        if (!body.Whole)
        {
            return;
        }

        ProfileCounters before = _lastCounters ?? counters;
        _lastCounters = counters;
        (int, int, int) collected = (
            Math.Max(0, counters.Collections0 - before.Collections0),
            Math.Max(0, counters.Collections1 - before.Collections1),
            Math.Max(0, counters.Collections2 - before.Collections2));
        _pending[frame] = new HostTold(gameMs, interfaceMs, counters, collected, lines);

        // The engine's record of a frame comes a frame or two later; one that never came is let go.
        foreach (ulong stale in _pending.Keys.Where(key => key + 8 < frame).ToList())
        {
            _pending.Remove(stale);
        }
    }

    /// <summary>The engine's record of a frame: put together with what the host told of it, and kept.</summary>
    private void ReadFrame(ref Body body)
    {
        ulong number = body.U64();
        _ = body.U64();
        double totalMs = body.U64() / 1e6;
        double hostMs = body.U64() / 1e6;
        double fixedMs = body.U64() / 1e6;
        _ = body.U32();

        var stages = new List<(string Name, double Ms)>();
        for (int at = body.U16(); at > 0 && body.Whole; at--)
        {
            string? name = Named(_names, body.U32());
            double ms = body.U64() / 1e6;
            if (name is null)
            {
                return;
            }

            stages.Add((name, ms));
        }

        List<EngineSystem>? systems = ReadSystems(ref body, part: false);
        if (systems is null || !body.Whole)
        {
            return;
        }

        _pending.Remove(number, out HostTold? host);
        double gameMs = host?.GameMs ?? 0;
        var lines = new List<ProfileLine>();
        long allocated = 0;

        // The game's systems, flows and sections, under the kind of the plugin that added them; those
        // its own threads ran apart, none of the frame's time.
        IReadOnlyList<HostLine> told = host?.Lines ?? [];
        List<ProfileLine> background = HostLines([.. told.Where(line => line.Background)]);
        double[] systemsMs = new double[_hidden.Length];
        foreach (ProfileLine line in HostLines([.. told.Where(line => !line.Background)]))
        {
            systemsMs[(int)line.Kind!.Value] += line.TotalMs;
            allocated += line.Allocated;
            lines.Add(line);
        }

        // All of the game's code is its frame and fixed steps; what its systems do not account for is the rest of it.
        double codeMs = gameMs + fixedMs;
        double physicsMs = systemsMs[(int)ProfileKind.Physics];
        double scriptsMs = Math.Max(0, codeMs - physicsMs);
        double restOfCode = scriptsMs - systemsMs[(int)ProfileKind.Scripts];
        if (restOfCode > 0.0005)
        {
            lines.Add(Plain(OtherCode, ProfileKind.Scripts, restOfCode));
        }

        // The engine's schedules, the host's calls within them taken out of the ones they are in,
        // each with Bevy's systems that ran in it; and its extraction between frames.
        double engineMs = 0;
        double stagesMs = 0;
        foreach ((string stage, double stageMs) in stages)
        {
            stagesMs += stageMs;
            double ms = stageMs;
            string name = stage;
            if (stage == "Update")
            {
                ms -= hostMs;
            }
            else if (stage == "RunFixedMainLoop")
            {
                ms -= fixedMs;
                name = FixedSteps;
            }

            ms = Math.Max(0, ms);
            engineMs += ms;
            List<ProfileLine> under = SystemLines(systems, stage, ProfileKind.Engine);
            if (ms > 0.0005 || under.Count > 0)
            {
                lines.Add(Grouping(name, ProfileKind.Engine, ms, under));
            }
        }

        List<ProfileLine> extracted = SystemLines(systems, Extract, ProfileKind.Engine);
        double extractMs = extracted.Sum(line => line.TotalMs);
        if (extracted.Count > 0)
        {
            engineMs += extractMs;
            lines.Add(Grouping(Extract, ProfileKind.Engine, extractMs, extracted));
        }

        // The editor: the host's frame without the game's, its interface apart. In a built game,
        // whose frame is all the game's but for its link to the Profiler, that is the Profiler's
        // own: what sends the frames, which is the engine's.
        double editorMs = Math.Max(0, hostMs - gameMs);
        if (Target is not null)
        {
            if (editorMs > 0.0005)
            {
                lines.Add(Plain(ProfilerOwn, ProfileKind.Engine, editorMs));
                engineMs += editorMs;
            }

            editorMs = 0;
        }

        double interfaceMs = host is null ? 0 : Math.Min(host.InterfaceMs, editorMs);
        if (interfaceMs > 0)
        {
            lines.Add(Plain(Interface, ProfileKind.Editor, interfaceMs));
        }

        if (editorMs - interfaceMs > 0.0005)
        {
            lines.Add(Plain(EditorRest, ProfileKind.Editor, editorMs - interfaceMs));
        }

        double[] kinds = new double[_hidden.Length];
        kinds[(int)ProfileKind.Scripts] = scriptsMs;
        kinds[(int)ProfileKind.Physics] = physicsMs;
        kinds[(int)ProfileKind.Engine] = engineMs;
        kinds[(int)ProfileKind.Editor] = editorMs;
        kinds[(int)ProfileKind.Waiting] = Math.Max(0, totalMs - stagesMs - extractMs);

        Keep(new ProfileFrame(
            number,
            totalMs,
            kinds,
            [.. lines.OrderBy(line => line.Kind).ThenByDescending(line => line.TotalMs)],
            background,
            allocated,
            host?.Collected ?? default,
            host?.Counters ?? _lastCounters ?? default));
    }

    /// <summary>The render thread's record of drawing a frame: told to the frame it drew, where it is kept.</summary>
    private void ReadRender(ref Body body)
    {
        ulong drawing = body.U64();
        _ = body.U64();
        _ = body.U64();
        var parts = new List<(string Name, double Ms)>();
        for (int at = body.U8(); at > 0 && body.Whole; at--)
        {
            string? name = Named(_names, body.U32());
            double ms = body.U64() / 1e6;
            if (name is null)
            {
                return;
            }

            parts.Add((name, ms));
        }

        List<EngineSystem>? systems = ReadSystems(ref body, part: true);
        if (systems is null || !body.Whole)
        {
            return;
        }

        // Drawn as the frame after it starts: its state, the frame count moved on past it.
        if (drawing == 0 || FrameNumbered(drawing - 1) is not { } frame)
        {
            return;
        }

        var lines = new List<ProfileLine>(parts.Count);
        double workMs = 0;
        for (int at = 0; at < parts.Count; at++)
        {
            List<ProfileLine> under = SystemLines(systems, at.ToString(CultureInfo.InvariantCulture), null);
            lines.Add(Grouping(parts[at].Name, null, parts[at].Ms, under));
            if (at != WaitPart)
            {
                workMs += parts[at].Ms;
            }
        }

        frame.Rendered(workMs, lines);
        if (Following)
        {
            FollowNewest();
        }
    }

    /// <summary>Bevy's systems in a record, each under its schedule's name, or its part's place in the drawing as text; null where one names what was never told.</summary>
    private List<EngineSystem>? ReadSystems(ref Body body, bool part)
    {
        var systems = new List<EngineSystem>();
        for (uint at = body.U32(); at > 0 && body.Whole; at--)
        {
            string? name = Named(_names, body.U32());
            string? under = part
                ? body.U8().ToString(CultureInfo.InvariantCulture)
                : Named(_names, body.U32());
            double ms = body.U64() / 1e6;
            double ownMs = body.U64() / 1e6;
            int calls = (int)Math.Min(body.U32(), int.MaxValue);
            if (name is null || under is null)
            {
                return null;
            }

            systems.Add(new EngineSystem(name, under, ms, ownMs, calls));
        }

        return systems;
    }

    /// <summary>The frame kept that is numbered <paramref name="number"/>, if one is; the newest are looked at first.</summary>
    private ProfileFrame? FrameNumbered(ulong number)
    {
        for (int at = _frames.Count - 1; at >= 0; at--)
        {
            if (_frames[at].Number == number)
            {
                return _frames[at];
            }
        }

        return null;
    }

    /// <summary>What <paramref name="number"/> names, or null for a number never told.</summary>
    private static string? Named(List<string> names, uint number) =>
        number < names.Count ? names[(int)number] : null;

    /// <summary>The lines of the systems in <paramref name="systems"/> under <paramref name="under"/>, the most first.</summary>
    private static List<ProfileLine> SystemLines(List<EngineSystem> systems, string under, ProfileKind? kind)
    {
        var lines = new List<ProfileLine>();
        foreach (EngineSystem system in systems)
        {
            if (system.Under != under)
            {
                continue;
            }

            (string name, string? crate) = SystemName(system.Name);
            lines.Add(new ProfileLine(system.Name, name, crate, system.Name, kind, system.Ms, system.OwnMs, system.Calls, 0, false, []));
        }

        lines.Sort((a, b) => b.TotalMs.CompareTo(a.TotalMs));
        return lines;
    }

    /// <summary>The host's systems, flows, the engine's parts and sections as lines, each under what it ran in.</summary>
    private static List<ProfileLine> HostLines(IReadOnlyList<HostLine> told)
    {
        var present = new HashSet<int>(told.Select(line => line.Line));
        var children = new Dictionary<int, List<HostLine>>();
        var top = new List<HostLine>();
        foreach (HostLine line in told)
        {
            // A line's parent is always made before it, so a number not below its own is no parent.
            if (line.Parent >= 0 && line.Parent < line.Line && present.Contains(line.Parent))
            {
                if (!children.TryGetValue(line.Parent, out List<HostLine>? under))
                {
                    children[line.Parent] = under = [];
                }

                under.Add(line);
            }
            else
            {
                top.Add(line);
            }
        }

        return [.. top.Select(Made).OrderByDescending(line => line.TotalMs)];

        ProfileLine Made(HostLine line)
        {
            List<ProfileLine> under = children.TryGetValue(line.Line, out List<HostLine>? lines)
                ? [.. lines.Select(Made).OrderByDescending(child => child.TotalMs)]
                : [];
            double selfMs = Math.Max(0, line.Ms - under.Sum(child => child.TotalMs));
            (string key, string? detail) = Told(line.Role) is { } told ? ($"{told.Key}:{line.Name}", told.Detail) : (line.Name, null);
            return new ProfileLine(key, line.Name, detail, null, line.Kind, line.Ms, selfMs, line.Calls, line.Allocated, line.Role == ProfileRole.Section, under);
        }
    }

    /// <summary>
    /// How a host line of <paramref name="role"/> is told: what its key starts with, so lines of one
    /// name and different roles are apart, and what it says after its name, dimmed, as one of Bevy's
    /// systems says its crate; none for a system, known by its name alone.
    /// </summary>
    private static (string Key, string? Detail)? Told(ProfileRole role) => role switch
    {
        ProfileRole.Section => ("section", null),
        ProfileRole.Flow => ("flow", "flow"),
        ProfileRole.Engine => ("engine", "engine"),
        ProfileRole.Shown => ("shown", "shown"),
        ProfileRole.Hidden => ("hidden", "hidden"),
        ProfileRole.Heard => ("heard", "heard"),
        ProfileRole.Bound => ("bound", "bound"),
        ProfileRole.Async => ("async", "async"),
        ProfileRole.Started => ("started", "started"),
        ProfileRole.FirstScene => ("start", "before first scene"),
        ProfileRole.Export => ("export", "export"),
        ProfileRole.Event => ("event", "event"),
        _ => null,
    };

    /// <summary>A line with nothing under it, of time no part of which is told apart.</summary>
    private static ProfileLine Plain(string name, ProfileKind kind, double ms) =>
        new(name, name, null, null, kind, ms, ms, 0, 0, false, []);

    /// <summary>A schedule's or a part's line, its systems under it, its own time what none of theirs accounts for.</summary>
    private static ProfileLine Grouping(string name, ProfileKind? kind, double ms, List<ProfileLine> under) =>
        new(name, name, null, null, kind, ms, Math.Max(0, ms - under.Sum(line => line.SelfMs)), 0, 0, false, under);

    /// <summary>
    /// Picks the newest frame the render thread has drawn, so the render thread's time is there to
    /// read: one of the last few, as it draws a frame or two behind; the newest where it drew none
    /// of them, a world that draws nothing. While the GPU is timed, the newest it was measured for,
    /// a few frames further behind as its times are read back once it has drawn.
    /// </summary>
    private void FollowNewest()
    {
        PickedIndex = _frames.Count - 1;
        if (GpuWanted && GpuTimes)
        {
            for (int at = _frames.Count - 1; at >= Math.Max(0, _frames.Count - 8); at--)
            {
                if (_frames[at].GpuMs is not null)
                {
                    PickedIndex = at;
                    return;
                }
            }
        }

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

    /// <summary>A line of the host's record: its number, its parent's or -1, whether a background thread ran it, and what it timed.</summary>
    private sealed record HostLine(int Line, int Parent, string Name, ProfileKind Kind, ProfileRole Role, bool Background, double Ms, int Calls, long Allocated);

    /// <summary>What the host told of a frame, kept until the engine's record of it comes.</summary>
    private sealed record HostTold(double GameMs, double InterfaceMs, ProfileCounters Counters, (int, int, int) Collected, IReadOnlyList<HostLine> Lines);

    /// <summary>One of Bevy's systems in a record: its name, what it ran under, its time and own time, and its runs.</summary>
    private sealed record EngineSystem(string Name, string Under, double Ms, double OwnMs, int Calls);

    /// <summary>A record's body read in order, numbers little-endian; past its end every number is zero and it is no longer whole.</summary>
    private ref struct Body
    {
        private ReadOnlySpan<byte> _bytes;

        public Body(ReadOnlySpan<byte> bytes)
        {
            _bytes = bytes;
            Whole = true;
        }

        /// <summary>Whether everything read so far was there.</summary>
        public bool Whole { get; private set; }

        public byte U8()
        {
            ReadOnlySpan<byte> bytes = Take(1);
            return bytes.Length == 1 ? bytes[0] : (byte)0;
        }

        public ushort U16()
        {
            ReadOnlySpan<byte> bytes = Take(2);
            return bytes.Length == 2 ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : (ushort)0;
        }

        public uint U32()
        {
            ReadOnlySpan<byte> bytes = Take(4);
            return bytes.Length == 4 ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : 0u;
        }

        public ulong U64()
        {
            ReadOnlySpan<byte> bytes = Take(8);
            return bytes.Length == 8 ? BinaryPrimitives.ReadUInt64LittleEndian(bytes) : 0ul;
        }

        /// <summary>A name: its length in bytes (u16) and its UTF-8.</summary>
        public string Text()
        {
            ReadOnlySpan<byte> bytes = Take(U16());
            return Whole ? Encoding.UTF8.GetString(bytes) : string.Empty;
        }

        private ReadOnlySpan<byte> Take(int count)
        {
            if (_bytes.Length < count)
            {
                Whole = false;
                _bytes = [];
                return [];
            }

            ReadOnlySpan<byte> taken = _bytes[..count];
            _bytes = _bytes[count..];
            return taken;
        }
    }
}
