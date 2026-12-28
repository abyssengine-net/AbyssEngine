using System.Globalization;
using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// Window > Profiler: where each frame's time went, the kinds of work down the left with the picked
/// frame's time for each, and what the editor counted; a bar a frame on the right, and the picked
/// frame's work in a table under it.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The Profiler, as Dear ImGui knows its window.</summary>
    internal const string ProfilerPanel = "Profiler";

    /// <summary>The layout file's line for the Profiler while it is open.</summary>
    private const string ProfilerOpenKey = "ProfilerOpen";

    /// <summary>What the toolbar's list calls the editor, which the Profiler shows unless a built game is picked.</summary>
    private const string ProfilerEditorTarget = "Editor";

    /// <summary>How wide the toolbar's list of what is profiled is, in lines of text.</summary>
    private const float ProfilerTargetWidth = 11f;

    /// <summary>How wide the column down the left is, in logical pixels.</summary>
    private const float ProfilerSideWidth = 212f;

    /// <summary>How tall the graph is at most: under half of a shorter panel.</summary>
    private const float ProfilerGraphHeight = 150f;

    /// <summary>How wide a frame's bar is, the gap after it included.</summary>
    private const float ProfilerBarWidth = 5f;

    /// <summary>How many milliseconds the graph is tall: a frame of 30 a second, and some.</summary>
    private const double ProfilerGraphMs = 40.0;

    /// <summary>How tall the GPU's graph is beside the CPU's, and how many milliseconds it is tall: as many a pixel as on the CPU's.</summary>
    private const float ProfilerGpuScale = 0.6f;

    /// <summary>What each kind of the GPU's work is drawn in, in <see cref="GpuWork"/>'s order.</summary>
    private static readonly Vector4[] GpuWorkColors =
    [
        new(0.408f, 0.451f, 0.855f, 1f),
        new(0.788f, 0.635f, 0.153f, 1f),
        new(0.878f, 0.475f, 0.357f, 1f),
        new(0.294f, 0.639f, 0.780f, 1f),
        new(0.373f, 0.761f, 0.910f, 1f),
        new(0.839f, 0.420f, 0.627f, 1f),
        new(0.608f, 0.769f, 0.416f, 1f),
        new(0.443f, 0.467f, 0.525f, 1f),
    ];

    /// <summary>What each kind of work is drawn in, in <see cref="ProfileKind"/>'s order.</summary>
    private static readonly Vector4[] ProfileKindColors =
    [
        new(0.357f, 0.612f, 0.961f, 1f),
        new(0.706f, 0.549f, 0.941f, 1f),
        new(0.310f, 0.765f, 0.690f, 1f),
        new(0.553f, 0.604f, 0.690f, 1f),
        new(0.180f, 0.204f, 0.259f, 1f),
    ];

    /// <summary>What the render thread's line is drawn in.</summary>
    private static readonly Vector4 ProfileRenderColor = new(0.941f, 0.639f, 0.357f, 1f);

    /// <summary>What a section of the game's code is named in.</summary>
    private static readonly Vector4 ProfileSectionColor = new(0.902f, 0.784f, 0.373f, 1f);

    /// <summary>Where each item of the Profiler was drawn on the last frame, by what it is: for the tests.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _profilerPlaces = new(StringComparer.Ordinal);

    /// <summary>
    /// Where an item of the Profiler was drawn on the last frame: <c>target</c> (the list of what is
    /// profiled) and, while it is open, <c>target:editor</c> and <c>target:0</c> for each game, <c>record</c>, <c>gpu</c>,
    /// <c>clear</c>, <c>previous</c>, <c>next</c>, <c>latest</c>, <c>graph</c>, <c>bars</c> (the
    /// frames' bars together, a bar every <see cref="ProfilerBarWidth"/> from the left),
    /// <c>gpu-graph</c>, <c>gpu-bars</c>, <c>gpu-none</c> (the line saying the GPU is not timed),
    /// <c>kind:Scripts</c>, <c>work:Opaque</c>, <c>row:Scripts</c>, <c>gpu-row:</c> and a GPU line's key.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfProfilerItem(string key) =>
        _profilerPlaces.TryGetValue(key, out (Vector2 Min, Vector2 Max) place) ? place : null;

    /// <summary>Whether the Profiler is open: what it records while.</summary>
    internal bool ProfilerShown => IsOpen(ProfilerPanel);

    private void ProfilerPlace(string key) => Placed(_profilerPlaces, key);

    private void DrawProfiler()
    {
        ProfilerViewModel profiler = _editor.Profiler;
        _profilerPlaces.Clear();

        if (!IsOpen(ProfilerPanel))
        {
            return;
        }

        if (_logsDock != 0)
        {
            ImGui.SetNextWindowDockID(_logsDock, ImGuiCond.FirstUseEver);
        }

        if (!BeginPanel(ProfilerPanel))
        {
            ImGui.End();
            return;
        }

        DrawProfilerToolbar(profiler);
        ImGui.Separator();

        ProfileFrame? picked = profiler.Picked;
        if (ImGui.BeginChild("profiler-side", new Vector2(ProfilerSideWidth, 0f)))
        {
            DrawProfilerSide(profiler, picked);
        }

        ImGui.EndChild();
        ImGui.SameLine();
        if (ImGui.BeginChild("profiler-main", Vector2.Zero))
        {
            if (profiler.Frames.Count == 0)
            {
                Dim(profiler.Recording ? "No frames recorded yet." : "Nothing is being recorded.");
            }
            else
            {
                // Under half of a short panel, so the table has the rest; the GPU's graph shorter
                // under the CPU's, as many milliseconds a pixel.
                bool gpu = GpuShown(profiler);
                string? untimed = GpuUntimed(profiler);
                float height = Math.Clamp(ImGui.GetContentRegionAvail().Y * (gpu ? 0.3f : 0.45f), gpu ? 50f : 60f, ProfilerGraphHeight);
                DrawProfilerGraph(profiler, false, height);
                if (gpu)
                {
                    DrawProfilerGpuLabel(picked?.GpuMs);
                    DrawProfilerGraph(profiler, true, height * ProfilerGpuScale);
                }
                else if (untimed is not null)
                {
                    DrawProfilerGpuLabel(null);
                    Dim(untimed);
                    ProfilerPlace("gpu-none");
                }

                if (picked is not null && gpu)
                {
                    float half = MathF.Floor((ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) / 2f);
                    if (ImGui.BeginChild("profiler-cpu", new Vector2(half, 0f)))
                    {
                        DrawProfilerRows(profiler, picked, narrow: true);
                    }

                    ImGui.EndChild();
                    ImGui.SameLine();
                    if (ImGui.BeginChild("profiler-gpu", Vector2.Zero))
                    {
                        DrawProfilerGpuRows(profiler, picked);
                    }

                    ImGui.EndChild();
                }
                else if (picked is not null)
                {
                    DrawProfilerRows(profiler, picked, narrow: false);
                }
            }
        }

        ImGui.EndChild();
        ImGui.End();
    }

    /// <summary>Whether the GPU's part of the Profiler is shown: while its GPU button is on, on a device that can time it or not yet known not to.</summary>
    private static bool GpuShown(ProfilerViewModel profiler) => profiler.GpuWanted && GpuUntimed(profiler) is null;

    /// <summary>What is said in place of the GPU's times on a device that cannot time it, such as on Metal; null on any other.</summary>
    private static string? GpuUntimed(ProfilerViewModel profiler) =>
        profiler.GpuBackend is { } backend && !profiler.GpuTimes ? $"No GPU times on {backend}" : null;

    /// <summary>The line over the GPU's graph: its name, and the picked frame's GPU time at the right.</summary>
    private static void DrawProfilerGpuLabel(double? ms)
    {
        ImGui.TextUnformatted("GPU");
        if (ms is not { } time)
        {
            return;
        }

        string text = string.Create(CultureInfo.InvariantCulture, $"{time:F2} ms");
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X);
        Dim(text);
    }

    /// <summary>
    /// What the Profiler shows, first in its toolbar: the editor, or a built game connected to it,
    /// each its device and the game, the platform it was built for after it.
    /// </summary>
    private void DrawProfilerTarget(ProfilerViewModel profiler)
    {
        ProfiledGame? target = profiler.Target;
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * ProfilerTargetWidth);
        if (ImGui.BeginCombo("##profiler-target", target?.Label ?? ProfilerEditorTarget))
        {
            if (Buttons.MenuItem(ProfilerEditorTarget, null, target is null))
            {
                profiler.Watch(null);
            }

            ProfilerPlace("target:editor");
            IReadOnlyList<ProfiledGame> games = profiler.Games;
            if (games.Count > 0)
            {
                ImGui.Separator();
            }

            for (int at = 0; at < games.Count; at++)
            {
                ProfiledGame game = games[at];
                if (Buttons.MenuItem($"{game.Label}##profiled-{at}", game.Platform, game == target))
                {
                    profiler.Watch(game);
                }

                ProfilerPlace($"target:{at}");
            }

            ImGui.EndCombo();
        }

        ProfilerPlace("target");
        Tooltips.ForItem("What is profiled");
    }

    /// <summary>A toolbar button's size: square, as tall as the list of what is profiled beside it.</summary>
    private static Vector2 ProfilerTool() => new(ImGui.GetFrameHeight());

    /// <summary>Record, Clear, the frame picked moved back and on and to the newest, and the picked frame's time on the right.</summary>
    private void DrawProfilerToolbar(ProfilerViewModel profiler)
    {
        DrawProfilerTarget(profiler);
        ImGui.SameLine();
        bool recording = profiler.Recording;
        ImGui.PushStyleColor(ImGuiCol.Text, recording ? RecordColor : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        ImGui.PushStyleColor(ImGuiCol.Button, recording ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        if (IconButton("profiler-record", Icons.Record, ProfilerTool()))
        {
            profiler.Recording = !recording;
        }

        ImGui.PopStyleColor(2);
        ProfilerPlace("record");
        Tooltips.ForItem(recording ? "Recording each frame. Click to stop" : "Record each frame");

        // No button where the device is known to have no GPU times: there is nothing it could do.
        if (GpuUntimed(profiler) is null)
        {
            bool timing = profiler.GpuWanted;
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, timing ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
            if (IconButton("profiler-gpu", Icons.GraphicsCard, ProfilerTool()))
            {
                profiler.GpuWanted = !timing;
            }

            ImGui.PopStyleColor();
            ProfilerPlace("gpu");
            Tooltips.ForItem(timing ? "Timing the GPU. Click to stop" : "Time the GPU");
        }

        ImGui.SameLine();
        if (IconButton("profiler-clear", Icons.Trash, ProfilerTool()))
        {
            profiler.Clear();
        }

        ProfilerPlace("clear");
        Tooltips.ForItem("Clear the frames recorded");

        ImGui.SameLine(0f, ImGui.GetStyle().ItemSpacing.X * 3f);
        ImGui.BeginDisabled(profiler.Frames.Count == 0);
        if (IconButton("profiler-previous", Icons.CaretLeft, ProfilerTool()))
        {
            profiler.PickPrevious();
        }

        ProfilerPlace("previous");
        Tooltips.ForItem("The frame before");
        ImGui.SameLine();
        if (IconButton("profiler-next", Icons.CaretRight, ProfilerTool()))
        {
            profiler.PickNext();
        }

        ProfilerPlace("next");
        Tooltips.ForItem("The frame after");
        ImGui.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Button, profiler.Following ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        if (IconButton("profiler-latest", Icons.SkipForward, ProfilerTool()))
        {
            profiler.PickLatest();
        }

        ImGui.PopStyleColor();
        ProfilerPlace("latest");
        Tooltips.ForItem(profiler.Following ? "Following the newest frame" : "Follow the newest frame");
        ImGui.EndDisabled();

        ProfileFrame? picked = profiler.Picked;
        if (picked is null)
        {
            return;
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(string.Create(CultureInfo.InvariantCulture, $"Frame {picked.Number:N0}"));

        double fps = picked.TotalMs > 0 ? 1000.0 / picked.TotalMs : 0;
        string work = string.Create(CultureInfo.InvariantCulture, $"Work {picked.WorkMs:F2} ms");
        string frame = string.Create(CultureInfo.InvariantCulture, $"Frame {picked.TotalMs:F1} ms · {fps:F0} fps");
        string render = picked.RenderMs is { } renderMs
            ? string.Create(CultureInfo.InvariantCulture, $"Render thread {renderMs:F2} ms")
            : string.Empty;
        float gap = ImGui.GetStyle().ItemSpacing.X * 3f;
        float width = ImGui.CalcTextSize(work).X + gap + ImGui.CalcTextSize(frame).X + (render.Length > 0 ? gap + ImGui.CalcTextSize(render).X : 0f);
        ImGui.SameLine();
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - width;
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), right));
        Dim(work);
        ImGui.SameLine(0f, gap);
        Dim(frame);
        if (render.Length > 0)
        {
            ImGui.SameLine(0f, gap);
            Dim(render);
        }
    }

    /// <summary>
    /// The kinds of work, each ticked to be drawn and with the picked frame's time, the GPU's kinds
    /// the same way while it is timed, then what the editor counted.
    /// </summary>
    private void DrawProfilerSide(ProfilerViewModel profiler, ProfileFrame? picked)
    {
        Dim("CPU ms");
        foreach (ProfileKind kind in Enum.GetValues<ProfileKind>())
        {
            if (!profiler.Has(kind))
            {
                continue;
            }

            bool shown = profiler.IsShown(kind);
            if (ImGui.Checkbox($"##profile-{kind}", ref shown))
            {
                profiler.Show(kind, shown);
            }

            ProfilerPlace($"kind:{kind}");
            SideRow(kind.ToString(), ProfileKindColors[(int)kind], picked is null ? null : picked.KindMs(kind));
        }

        bool render = profiler.RenderShown;
        if (ImGui.Checkbox("##profile-render", ref render))
        {
            profiler.RenderShown = render;
        }

        ProfilerPlace("kind:render");
        SideRow(ProfilerViewModel.RenderThread, ProfileRenderColor, picked?.RenderMs);

        if (GpuShown(profiler))
        {
            ImGui.Spacing();
            Dim("GPU ms");
            bool measured = picked?.GpuMs is not null;
            foreach (GpuWork work in Enum.GetValues<GpuWork>())
            {
                bool shown = profiler.IsShown(work);
                if (ImGui.Checkbox($"##profile-gpu-{work}", ref shown))
                {
                    profiler.Show(work, shown);
                }

                ProfilerPlace($"work:{work}");
                SideRow(ProfilerViewModel.NameOf(work), GpuWorkColors[(int)work], measured ? picked!.GpuWorkMs(work) : null);
            }
        }
        else if (GpuUntimed(profiler) is { } untimed)
        {
            ImGui.Spacing();
            Dim("GPU ms");
            Dim(untimed);
        }

        ImGui.Spacing();
        Dim("This frame");
        if (picked is null)
        {
            return;
        }

        CounterRow("C# allocated", Bytes(picked.Allocated), picked.Allocated > 0 ? WarningColor : null);
        (int young, int middle, int old) = picked.Collected;
        CounterRow("Collections", string.Create(CultureInfo.InvariantCulture, $"{young} · {middle} · {old}"), picked.Collects ? WarningColor : null);
        CounterRow("Managed heap", Bytes(picked.Counters.HeapBytes), null);
        CounterRow("Process", Bytes(picked.Counters.ProcessBytes), null);
        CounterRow("Entities", picked.Counters.Entities.ToString("N0", CultureInfo.InvariantCulture), null);
        CounterRow("Drawn", picked.Counters.Drawn.ToString("N0", CultureInfo.InvariantCulture), null);

        // A row of the column: its swatch, its name and its time at the right.
        static void SideRow(string name, Vector4 color, double? ms)
        {
            ImGui.SameLine();
            Vector2 at = ImGui.GetCursorScreenPos();
            float size = ImGui.GetFontSize() * 0.7f;
            float y = at.Y + ((ImGui.GetFrameHeight() - size) / 2f);
            ImGui.GetWindowDrawList().AddRectFilled(new Vector2(at.X, y), new Vector2(at.X + size, y + size), ImGui.GetColorU32(color), 2f);
            ImGui.Dummy(new Vector2(size, ImGui.GetFrameHeight()));
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(name);
            if (ms is { } time)
            {
                string text = time.ToString("F2", CultureInfo.InvariantCulture);
                ImGui.SameLine();
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X);
                ImGui.TextUnformatted(text);
            }
        }

        // A counter: its name dim, its value at the right.
        static void CounterRow(string name, string value, Vector4? color)
        {
            Dim(name);
            ImGui.SameLine();
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(value).X);
            if (color is { } tint)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, tint);
                ImGui.TextUnformatted(value);
                ImGui.PopStyleColor();
            }
            else
            {
                ImGui.TextUnformatted(value);
            }
        }
    }

    /// <summary>
    /// A bar a frame, the kinds shown stacked from the bottom, the newest at the right, and the frame
    /// picked outlined: on the CPU's, 16.7 and 33.3 ms lines, C#'s collections marked over their frame
    /// and the render thread's line; on the GPU's, the GPU's kinds of work, with 8.3 and 16.7 ms
    /// lines, the same frames under the CPU's. Clicked or dragged over, it picks the frame under the
    /// pointer.
    /// </summary>
    private void DrawProfilerGraph(ProfilerViewModel profiler, bool gpu, float tall)
    {
        IReadOnlyList<ProfileFrame> frames = profiler.Frames;
        Vector2 origin = ImGui.GetCursorScreenPos();
        float width = MathF.Max(ImGui.GetContentRegionAvail().X, 40f);

        Vector2 size = new(width, tall);
        ImGui.InvisibleButton(gpu ? "profiler-gpu-graph" : "profiler-graph", size);
        ProfilerPlace(gpu ? "gpu-graph" : "graph");
        bool pressed = ImGui.IsItemActive();

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin, origin + size, ImGui.GetColorU32(ImGuiCol.FrameBg) & 0x80FFFFFFu, 3f);

        // Both graphs leave room for the CPU's widest label, so their bars line up.
        string top = "33.3 ms";
        float labels = ImGui.CalcTextSize(top).X + 8f;
        float left = origin.X + labels;
        float bottom = origin.Y + size.Y - 2f;
        float height = size.Y - 4f;
        double range = gpu ? ProfilerGraphMs * ProfilerGpuScale : ProfilerGraphMs;
        float Y(double ms) => bottom - (float)(Math.Min(ms, range) / range * height);

        // Which frames fit: the newest, or as far back as the frame picked.
        int fit = Math.Max(1, (int)((origin.X + size.X - left) / ProfilerBarWidth));
        int first = Math.Max(0, frames.Count - fit);
        if (profiler.PickedIndex >= 0 && profiler.PickedIndex < first)
        {
            first = profiler.PickedIndex;
        }

        int last = Math.Min(frames.Count, first + fit);
        _profilerPlaces[gpu ? "gpu-bars" : "bars"] = (new Vector2(left, origin.Y), new Vector2(left + ((last - first) * ProfilerBarWidth), bottom));
        for (int at = first; at < last; at++)
        {
            ProfileFrame frame = frames[at];
            float x = left + ((at - first) * ProfilerBarWidth);
            double stacked = 0;
            if (gpu)
            {
                // A frame the GPU was not measured for has no bar.
                if (frame.GpuMs is null)
                {
                    continue;
                }

                foreach (GpuWork work in Enum.GetValues<GpuWork>())
                {
                    if (profiler.IsShown(work))
                    {
                        stacked = Stack(x, stacked, frame.GpuWorkMs(work), GpuWorkColors[(int)work]);
                    }
                }

                continue;
            }

            foreach (ProfileKind kind in Enum.GetValues<ProfileKind>())
            {
                if (profiler.IsShown(kind))
                {
                    stacked = Stack(x, stacked, frame.KindMs(kind), ProfileKindColors[(int)kind]);
                }
            }

            if (frame.Collects)
            {
                draw.AddTriangleFilled(
                    new Vector2(x - 2f, origin.Y + 2f),
                    new Vector2(x + ProfilerBarWidth + 1f, origin.Y + 2f),
                    new Vector2(x + (ProfilerBarWidth / 2f), origin.Y + 7f),
                    ImGui.GetColorU32(WarningColor));
            }
        }

        // The render thread, a line through the frames it has drawn.
        if (!gpu && profiler.RenderShown)
        {
            uint color = ImGui.GetColorU32(ProfileRenderColor);
            Vector2? before = null;
            for (int at = first; at < last; at++)
            {
                if (frames[at].RenderMs is not { } ms)
                {
                    before = null;
                    continue;
                }

                Vector2 point = new(left + ((at - first) * ProfilerBarWidth) + (ProfilerBarWidth / 2f), Y(ms));
                if (before is { } from)
                {
                    draw.AddLine(from, point, color, 1.5f);
                }

                before = point;
            }
        }

        // 60 and 30 frames a second; on the GPU's, 120 and 60.
        uint guide = ImGui.GetColorU32(ImGuiCol.Text) & 0x59FFFFFFu;
        ReadOnlySpan<(double, string)> guides = gpu
            ? [(1000.0 / 120.0, "8.3 ms"), (1000.0 / 60.0, "16.7 ms")]
            : [(1000.0 / 60.0, "16.7 ms"), (1000.0 / 30.0, top)];
        foreach ((double ms, string label) in guides)
        {
            float y = Y(ms);
            for (float x = left; x < origin.X + size.X; x += 7f)
            {
                draw.AddLine(new Vector2(x, y), new Vector2(MathF.Min(x + 4f, origin.X + size.X), y), guide);
            }

            draw.AddText(new Vector2(origin.X + 2f, y - (ImGui.GetFontSize() / 2f)), ImGui.GetColorU32(ImGuiCol.TextDisabled), label);
        }

        // The frame picked.
        if (profiler.PickedIndex >= first && profiler.PickedIndex < last)
        {
            float x = left + ((profiler.PickedIndex - first) * ProfilerBarWidth);
            draw.AddRect(new Vector2(x - 1.5f, origin.Y + 1f), new Vector2(x + ProfilerBarWidth + 0.5f, bottom + 1f), ImGui.GetColorU32(ImGuiCol.SeparatorActive), 1f, 1.5f, ImDrawFlags.None);
        }

        if (pressed)
        {
            int under = first + (int)((ImGui.GetIO().MousePos.X - left) / ProfilerBarWidth);
            if (under >= first && under < last && under != profiler.PickedIndex)
            {
                profiler.Pick(under);
            }
        }

        // A kind's part of a frame's bar, over those under it; how high the bar is with it.
        double Stack(float x, double stacked, double ms, Vector4 color)
        {
            if (ms <= 0)
            {
                return stacked;
            }

            draw.AddRectFilled(
                new Vector2(x, Y(stacked + ms)),
                new Vector2(x + ProfilerBarWidth - 1f, Y(stacked)),
                ImGui.GetColorU32(color));
            return stacked + ms;
        }
    }

    /// <summary>
    /// The frame picked's work: each kind, what it was spent on under the open ones, then the render
    /// thread's; <paramref name="narrow"/> beside the GPU's table, with its time and self time alone.
    /// </summary>
    private void DrawProfilerRows(ProfilerViewModel profiler, ProfileFrame frame, bool narrow)
    {
        const ImGuiTableFlags flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.PadOuterX;
        if (!ImGui.BeginTable("profiler-rows", narrow ? 3 : 5, flags, ImGui.GetContentRegionAvail()))
        {
            return;
        }

        float number = ImGui.CalcTextSize("000.00 ms").X;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Total", ImGuiTableColumnFlags.WidthFixed, number);
        ImGui.TableSetupColumn("Self", ImGuiTableColumnFlags.WidthFixed, number);
        if (!narrow)
        {
            ImGui.TableSetupColumn("Calls", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Calls").X + 8f);
            ImGui.TableSetupColumn("C# allocated", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("C# allocated").X + 8f);
        }

        ImGui.TableHeadersRow();

        foreach (ProfileRow row in profiler.RowsOf(frame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            Vector4? swatch = row.Depth > 0 ? null : row.Kind is { } kind ? ProfileKindColors[(int)kind] : ProfileRenderColor;
            if (ProfilerNameCell(row.Key, row.Name, row.Detail, row.Depth, row.HasChildren, row.Open, swatch, row.Section ? ProfileSectionColor : null))
            {
                profiler.Toggle(row.Key);
            }

            ProfilerPlace($"row:{row.Key}");
            if (row.Path is { } path && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip))
            {
                Tooltips.Show(path);
            }

            ProfilerNumberCell(string.Create(CultureInfo.InvariantCulture, $"{row.TotalMs:F2} ms"), null);
            ProfilerNumberCell(string.Create(CultureInfo.InvariantCulture, $"{row.SelfMs:F2} ms"), ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            if (narrow)
            {
                continue;
            }

            // What C# allocated is the game's C#'s alone.
            bool managed = row.Kind is ProfileKind.Scripts or ProfileKind.Physics;
            ProfilerNumberCell(row.Calls > 0 ? row.Calls.ToString(CultureInfo.InvariantCulture) : string.Empty, null);
            ProfilerNumberCell(managed ? Bytes(row.Allocated) : string.Empty, row.Allocated > 0 ? WarningColor : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        }

        ImGui.EndTable();
    }

    /// <summary>
    /// The frame picked's GPU time: each camera, the most first, then the work no camera drew; under
    /// the open ones their kinds of work, and under those their passes; the triangles each drew where
    /// the device counts them.
    /// </summary>
    private void DrawProfilerGpuRows(ProfilerViewModel profiler, ProfileFrame frame)
    {
        const ImGuiTableFlags flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.PadOuterX;
        bool counts = profiler.GpuCounts;
        if (!ImGui.BeginTable("profiler-gpu-rows", counts ? 3 : 2, flags, ImGui.GetContentRegionAvail()))
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Pass", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("GPU ms", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("000.00 ms").X);
        if (counts)
        {
            ImGui.TableSetupColumn("Triangles", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("00,000,000").X);
        }

        ImGui.TableHeadersRow();

        foreach (GpuRow row in profiler.GpuRowsOf(frame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();

            // A kind's swatch on its own line, as the column on the left has it; a pass is of the kind it is under.
            Vector4? swatch = row.Depth == 1 && row.Work is { } work ? GpuWorkColors[(int)work] : null;
            if (ProfilerNameCell(row.Key, row.Name, row.Detail, row.Depth, row.HasChildren, row.Open, swatch, null))
            {
                profiler.Toggle(row.Key);
            }

            ProfilerPlace($"gpu-row:{row.Key}");
            ProfilerNumberCell(string.Create(CultureInfo.InvariantCulture, $"{row.Ms:F2} ms"), null);
            if (counts)
            {
                ProfilerNumberCell(row.Triangles is { } triangles ? triangles.ToString("N0", CultureInfo.InvariantCulture) : string.Empty, null);
            }
        }

        ImGui.EndTable();
    }

    /// <summary>
    /// A line's first cell: the line the whole width, clicked where it has lines under it; then on it
    /// at fixed places the caret, a swatch after where the caret is, as the column on the left has
    /// it, and the name a space's room clear of it, so every line's name lines up, a caret or not;
    /// its detail dim after its name. Whether it was clicked with lines under it.
    /// </summary>
    private static bool ProfilerNameCell(string key, string name, string? detail, int depth, bool hasChildren, bool open, Vector4? swatch, Vector4? nameColor)
    {
        float indent = ImGui.GetFontSize() * 1.6f * depth;
        if (indent > 0f)
        {
            ImGui.Indent(indent);
        }

        // Where its text starts, indented under the line it is in: the line itself spans the columns.
        float start = ImGui.GetCursorScreenPos().X;
        bool clicked = Buttons.TreeRow($"##{key}", false, ImGuiSelectableFlags.SpanAllColumns) && hasChildren;

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 min = ImGui.GetItemRectMin();
        float height = ImGui.GetItemRectSize().Y;
        float space = ImGui.CalcTextSize(" ").X;
        float textY = min.Y + ((height - ImGui.GetFontSize()) / 2f);
        uint text = ImGui.GetColorU32(ImGuiCol.Text);
        float x = start;
        if (hasChildren)
        {
            draw.AddText(new Vector2(x, textY), text, open ? Icons.CaretDown : Icons.CaretRight);
        }

        x += ImGui.CalcTextSize(Icons.CaretRight).X + space;
        if (swatch is { } color)
        {
            float size = ImGui.GetFontSize() * 0.55f;
            float y = min.Y + ((height - size) / 2f);
            draw.AddRectFilled(new Vector2(x, y), new Vector2(x + size, y + size), ImGui.GetColorU32(color), 2f);
            x += size + (space * 1.5f);
        }

        draw.AddText(new Vector2(x, textY), nameColor is { } tint ? ImGui.GetColorU32(tint) : text, name);
        if (detail is not null)
        {
            x += ImGui.CalcTextSize(name).X + (space * 2f);
            draw.AddText(new Vector2(x, textY), ImGui.GetColorU32(ImGuiCol.TextDisabled), detail);
        }

        if (indent > 0f)
        {
            ImGui.Unindent(indent);
        }

        return clicked;
    }

    /// <summary>A cell's text against its right edge, in its color if it has one.</summary>
    private static void ProfilerNumberCell(string text, Vector4? color)
    {
        ImGui.TableNextColumn();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(text).X);
        if (color is { } tint)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, tint);
            ImGui.TextUnformatted(text);
            ImGui.PopStyleColor();
        }
        else
        {
            ImGui.TextUnformatted(text);
        }
    }

    /// <summary>A number of bytes as people read it: B, KB, MB or GB, one decimal past bytes.</summary>
    internal static string Bytes(long bytes) => bytes switch
    {
        < 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes} B"),
        < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:F1} KB"),
        < 1024L * 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024):F1} MB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024 * 1024):F1} GB"),
    };
}
