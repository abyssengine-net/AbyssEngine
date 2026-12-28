using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What the GPU's time over a frame is spent on, in the order the Profiler's GPU graph stacks them.</summary>
public enum GpuWork
{
    /// <summary>The lights' shadow maps drawn.</summary>
    Shadows,

    /// <summary>The depth and normals drawn before the scene's colors, and the meshes made ready for every pass: culled and placed.</summary>
    Prepass,

    /// <summary>The opaque meshes and sprites drawn and lit, with what lights them: ambient occlusion, reflections and 2D lights.</summary>
    Opaque,

    /// <summary>The sky, the atmosphere, the clouds, the fog's light and the sun's shafts.</summary>
    Sky,

    /// <summary>The transparent and transmissive meshes and sprites drawn.</summary>
    Transparent,

    /// <summary>What is done to the picture once drawn: tonemapping, bloom, anti-aliasing and the rest, and its scaling to where it is shown.</summary>
    PostProcessing,

    /// <summary>The interface drawn: its nodes, its panels and the blur behind them.</summary>
    Interface,

    /// <summary>Everything else measured, and a camera's time none of its passes accounts for.</summary>
    Other,
}

/// <summary>A line of the Profiler's GPU table: a camera, a kind of work in it, or a pass of that kind.</summary>
/// <param name="Key">What it is known by, which <see cref="ProfilerViewModel.Toggle"/> opens and closes.</param>
/// <param name="Name">What it says: what a camera draws to, the kind's name (<see cref="ProfilerViewModel.NameOf"/>), or the pass's.</param>
/// <param name="Detail">What it says after its name, dimmed: a camera's name; null for none.</param>
/// <param name="Work">The kind of work it is, or is of; null for a camera.</param>
/// <param name="Ms">Its GPU time in milliseconds, the passes under it of another kind left out.</param>
/// <param name="Triangles">The triangles it drew, where the device counts them; null where none were counted.</param>
/// <param name="Depth">How far in it is: 0 for a camera, 1 for a kind, 2 for a pass and on.</param>
/// <param name="HasChildren">Whether there are lines under it.</param>
/// <param name="Open">Whether those lines are shown.</param>
public sealed record GpuRow(
    string Key,
    string Name,
    string? Detail,
    GpuWork? Work,
    double Ms,
    long? Triangles,
    int Depth,
    bool HasChildren,
    bool Open);

/// <summary>What the GPU spent a frame's time on: a camera, a kind of work in it, or a pass of that kind, with the lines under it.</summary>
internal sealed class GpuLine(string key, string name, string? detail, GpuWork? work, double ms, long? triangles, IReadOnlyList<GpuLine> lines)
{
    /// <summary>What it is known by: its parent's key and its own.</summary>
    public string Key { get; } = key;

    public string Name { get; } = name;

    public string? Detail { get; } = detail;

    public GpuWork? Work { get; } = work;

    public double Ms { get; } = ms;

    public long? Triangles { get; } = triangles;

    /// <summary>The lines under it, the most first, a camera's kinds in <see cref="GpuWork"/>'s order.</summary>
    public IReadOnlyList<GpuLine> Lines { get; } = lines;
}

/// <summary>The GPU's side of the Profiler: what the device can tell, its time by camera and pass, and the GPU button.</summary>
public sealed partial class ProfilerViewModel
{
    /// <summary>What the GPU's work that no camera drew is called in the table: the meshes made ready for every view, and what is drawn once for them all.</summary>
    public const string SharedGpuWork = "Shared";

    /// <summary>What a camera's GPU time that none of its passes accounts for is called in the table.</summary>
    private const string GpuRest = "The rest";

    private readonly bool[] _gpuHidden = new bool[Enum.GetValues<GpuWork>().Length];

    /// <summary>What <see cref="TimeGpu"/> last told the world; null before it told any.</summary>
    private bool? _gpuTold;

    /// <summary>Whether the GPU's time is recorded with the rest: the Profiler's GPU button.</summary>
    public bool GpuWanted { get; set; }

    /// <summary>The name of the backend the world draws with, such as Vulkan; null until a recording has told it.</summary>
    public string? GpuBackend { get; private set; }

    /// <summary>Whether the device the world draws with can time the GPU; false until a recording has told it.</summary>
    public bool GpuTimes { get; private set; }

    /// <summary>Whether that device counts the triangles each pass drew.</summary>
    public bool GpuCounts { get; private set; }

    /// <summary>Whether a kind of the GPU's work is drawn on the GPU graph.</summary>
    public bool IsShown(GpuWork work) => !_gpuHidden[(int)work];

    /// <summary>Draws a kind of the GPU's work on the GPU graph, or leaves it off.</summary>
    public void Show(GpuWork work, bool shown) => _gpuHidden[(int)work] = !shown;

    /// <summary>
    /// Has <paramref name="world"/> time the GPU while it records, or not, as <see cref="GpuWanted"/>
    /// says: called every frame, it tells the world only what changed.
    /// </summary>
    public void TimeGpu(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (_gpuTold == GpuWanted)
        {
            return;
        }

        world.TimeGpu(GpuWanted);
        _gpuTold = GpuWanted;
    }

    /// <summary>What a kind of the GPU's work is called.</summary>
    public static string NameOf(GpuWork work) => work switch
    {
        GpuWork.Sky => "Sky and clouds",
        GpuWork.PostProcessing => "Post-processing",
        GpuWork.Interface => "UI",
        _ => work.ToString(),
    };

    /// <summary>
    /// The GPU table's lines for <paramref name="frame"/>: each camera, the most first, then the work
    /// no camera drew; under each that is open, as cameras are until closed, its kinds of work; and
    /// under those that are open, their passes and the passes in them.
    /// </summary>
    public IReadOnlyList<GpuRow> GpuRowsOf(ProfileFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var rows = new List<GpuRow>();
        foreach (GpuLine line in frame.GpuLines)
        {
            AddGpuRows(rows, line, 0);
        }

        return rows;
    }

    /// <summary>
    /// The kind of work one of the GPU's passes is, by the name the engine or Bevy measures it by;
    /// null for one of no kind, which the kind of a pass it is in decides, or else is
    /// <see cref="GpuWork.Other"/>.
    /// </summary>
    internal static GpuWork? WorkOf(string pass)
    {
        ArgumentNullException.ThrowIfNull(pass);
        switch (pass)
        {
            case "shadows" or "per_view_shadow_pass":
                return GpuWork.Shadows;
            case "early_mesh_preprocessing" or "late_mesh_preprocessing" or "bin_unpacking" or "meshlet_visibility_buffer_raster":
                return GpuWork.Prepass;
            case "main_opaque_pass_3d" or "main_opaque_pass_2d" or "meshlet_material_opaque_3d_pass"
                or "deferred_lighting" or "copy_deferred_lighting_id" or "ssao" or "ssr" or "abyss_lights_2d":
                return GpuWork.Opaque;
            case "render_sky" or "volumetric_lighting" or "abyss_sky" or "abyss_clouds" or "abyss_cloud_noise" or "abyss_shafts":
                return GpuWork.Sky;
            case "main_transparent_pass_3d" or "main_transparent_pass_2d" or "main_transmissive_pass_3d"
                or "oit_resolve" or "abyss_lit_runs_2d":
                return GpuWork.Transparent;
            case "tonemapping" or "bloom" or "fxaa" or "smaa" or "taa" or "contrast_adaptive_sharpening"
                or "depth_of_field" or "motion_blur" or "auto_exposure" or "postprocessing" or "upscaling" or "msaa_writeback":
                return GpuWork.PostProcessing;
            case "ui" or "abyss_backdrop":
                return GpuWork.Interface;
        }

        // Bevy's prepasses are named for when they run ("early prepass", "late deferred prepass"),
        // and its depth pyramid for occlusion culling "mip_generation::early_downsample_depth".
        if (pass.Contains("prepass", StringComparison.Ordinal) || pass.StartsWith("mip_generation::", StringComparison.Ordinal))
        {
            return GpuWork.Prepass;
        }

        if (pass.StartsWith("atmosphere_", StringComparison.Ordinal))
        {
            return GpuWork.Sky;
        }

        if (pass.StartsWith("dlss_", StringComparison.Ordinal))
        {
            return GpuWork.PostProcessing;
        }

        if (pass.StartsWith("abyss_ui_", StringComparison.Ordinal))
        {
            return GpuWork.Interface;
        }

        return null;
    }

    /// <summary>What the device the world draws with can tell of the GPU.</summary>
    private void ReadGpuAbout(ref Body body)
    {
        byte flags = body.U8();
        string? backend = Named(_names, body.U32());
        if (!body.Whole || backend is null)
        {
            return;
        }

        GpuBackend = backend;
        GpuTimes = (flags & ProfileRecord.GpuTimes) != 0;
        GpuCounts = (flags & ProfileRecord.GpuCounts) != 0;
    }

    /// <summary>The GPU's time over drawing a frame, measured a few frames after: put in lines by camera and kind of work, and told to the frame, where it is kept.</summary>
    private void ReadGpu(ref Body body)
    {
        ulong drawing = body.U64();
        var spans = new List<GpuSpan>();
        for (int at = body.U16(); at > 0 && body.Whole; at--)
        {
            int parent = body.U16();
            string? name = Named(_names, body.U32());
            uint detail = body.U32();
            string? detailName = detail == uint.MaxValue ? null : Named(_names, detail);
            byte flags = body.U8();
            double ms = body.U64() / 1e6;
            long triangles = (long)Math.Min(body.U64(), long.MaxValue);
            if (name is null || (detail != uint.MaxValue && detailName is null))
            {
                return;
            }

            // A span is told after the one it is in, so a place not before its own is in none.
            spans.Add(new GpuSpan(
                parent < spans.Count ? parent : -1,
                name,
                detailName,
                (flags & ProfileRecord.GpuCamera) != 0,
                ms,
                (flags & ProfileRecord.GpuTriangles) != 0 ? triangles : null));
        }

        // Drawn as the frame after it starts, as the render thread's record is.
        if (!body.Whole || drawing == 0 || FrameNumbered(drawing - 1) is not { } frame)
        {
            return;
        }

        var children = new List<int>[spans.Count];
        var cameras = new List<int>();
        var shared = new List<int>();
        for (int at = 0; at < spans.Count; at++)
        {
            children[at] = [];
            int parent = spans[at].Parent;
            if (parent >= 0)
            {
                children[parent].Add(at);
            }
            else if (spans[at].Camera)
            {
                cameras.Add(at);
            }
            else
            {
                shared.Add(at);
            }
        }

        // Each span's kind: the kind of the outermost span it is in that has one, or else its own,
        // so only a span of no kind has spans of other kinds in it.
        var works = new GpuWork[spans.Count];
        foreach (int top in cameras)
        {
            foreach (int child in children[top])
            {
                Classify(child, null);
            }
        }

        foreach (int top in shared)
        {
            Classify(top, null);
        }

        double[] workMs = new double[_gpuHidden.Length];
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var lines = new List<GpuLine>();
        foreach (int camera in cameras)
        {
            GpuSpan span = spans[camera];
            string key = Unique(keys, span.Detail is { } named ? $"gpu:{span.Name}/{named}" : $"gpu:{span.Name}");
            double rest = span.Ms - children[camera].Sum(child => spans[child].Ms);
            List<GpuLine> kinds = Kinds(key, children[camera], rest);
            lines.Add(new GpuLine(key, span.Name, span.Detail, null, span.Ms, Counted(kinds), kinds));
        }

        lines.Sort((a, b) => b.Ms.CompareTo(a.Ms));
        if (shared.Count > 0)
        {
            string key = Unique(keys, $"gpu:{SharedGpuWork}");
            List<GpuLine> kinds = Kinds(key, shared, 0);
            lines.Add(new GpuLine(key, SharedGpuWork, null, null, shared.Sum(top => spans[top].Ms), Counted(kinds), kinds));
        }

        frame.Measured(cameras.Concat(shared).Sum(top => spans[top].Ms), workMs, lines);
        if (Following)
        {
            FollowNewest();
        }

        void Classify(int at, GpuWork? outer)
        {
            GpuWork? known = outer ?? WorkOf(spans[at].Name);
            works[at] = known ?? GpuWork.Other;
            foreach (int child in children[at])
            {
                Classify(child, known);
            }
        }

        // A camera's kinds of work, or that of the work no camera drew: each kind's passes that are
        // in none of its kind, and the camera's time no pass accounts for among the rest.
        List<GpuLine> Kinds(string parent, List<int> tops, double rest)
        {
            var kinds = new List<GpuLine>();
            foreach (GpuWork work in Enum.GetValues<GpuWork>())
            {
                string key = $"{parent}/{work}";
                var passes = new List<GpuLine>();
                var used = new HashSet<string>(StringComparer.Ordinal);
                foreach (int top in tops)
                {
                    Gather(top, work, key, used, passes);
                }

                if (work == GpuWork.Other && rest > 0.0005)
                {
                    passes.Add(new GpuLine(Unique(used, $"{key}/{GpuRest}"), GpuRest, null, work, rest, null, []));
                }

                if (passes.Count == 0)
                {
                    continue;
                }

                passes.Sort((a, b) => b.Ms.CompareTo(a.Ms));
                double ms = passes.Sum(pass => pass.Ms);
                workMs[(int)work] += ms;
                kinds.Add(new GpuLine(key, NameOf(work), null, work, ms, Counted(passes), passes));
            }

            return kinds;
        }

        // The passes of a kind at or in a span that are in none of that kind.
        void Gather(int at, GpuWork work, string parent, HashSet<string> used, List<GpuLine> passes)
        {
            if (works[at] == work)
            {
                passes.Add(Pass(at, parent, used));
                return;
            }

            foreach (int child in children[at])
            {
                Gather(child, work, parent, used, passes);
            }
        }

        // A pass with the passes of its kind in it, its time without those of other kinds in it.
        GpuLine Pass(int at, string parent, HashSet<string> used)
        {
            GpuSpan span = spans[at];
            string key = Unique(used, $"{parent}/{span.Name}");
            var under = new List<GpuLine>();
            var inner = new HashSet<string>(StringComparer.Ordinal);
            foreach (int child in children[at])
            {
                if (works[child] == works[at])
                {
                    under.Add(Pass(child, key, inner));
                }
            }

            under.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            return new GpuLine(key, span.Name, null, works[at], Math.Max(0, span.Ms - Others(at)), span.Triangles ?? Counted(under), under);
        }

        // The time of the outermost spans in a span that are of another kind than it, however far in.
        double Others(int at)
        {
            double others = 0;
            foreach (int child in children[at])
            {
                others += works[child] == works[at] ? Others(child) : spans[child].Ms;
            }

            return others;
        }
    }

    /// <summary>The triangles the lines drew together; null where none of them were counted.</summary>
    private static long? Counted(IReadOnlyList<GpuLine> lines)
    {
        long? counted = null;
        foreach (GpuLine line in lines)
        {
            if (line.Triangles is { } triangles)
            {
                counted = (counted ?? 0) + triangles;
            }
        }

        return counted;
    }

    /// <summary><paramref name="key"/>, or with a number after it where a line beside it has it already.</summary>
    private static string Unique(HashSet<string> used, string key)
    {
        string made = key;
        for (int at = 2; !used.Add(made); at++)
        {
            made = $"{key}#{at}";
        }

        return made;
    }

    private void AddGpuRows(List<GpuRow> rows, GpuLine line, int depth)
    {
        // A camera is open until it is closed, the lines under it closed until they are opened.
        bool hasChildren = line.Lines.Count > 0;
        bool open = hasChildren && (depth == 0 ? !_open.Contains(line.Key) : _open.Contains(line.Key));
        rows.Add(new GpuRow(line.Key, line.Name, line.Detail, line.Work, line.Ms, line.Triangles, depth, hasChildren, open));
        if (!open)
        {
            return;
        }

        foreach (GpuLine under in line.Lines)
        {
            AddGpuRows(rows, under, depth + 1);
        }
    }

    /// <summary>One of the spans of a GPU record: the span it is in, or -1, its name and detail, whether it is a camera's, its time and the triangles counted in it.</summary>
    private sealed record GpuSpan(int Parent, string Name, string? Detail, bool Camera, double Ms, long? Triangles);
}
