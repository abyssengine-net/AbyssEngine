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

    /// <summary>How wide the column down the left is, in logical pixels.</summary>
    private const float ProfilerSideWidth = 212f;

    /// <summary>How tall the graph is at most: under half of a shorter panel.</summary>
    private const float ProfilerGraphHeight = 150f;

    /// <summary>How wide a frame's bar is, the gap after it included.</summary>
    private const float ProfilerBarWidth = 5f;

    /// <summary>How many milliseconds the graph is tall: a frame of 30 a second, and some.</summary>
    private const double ProfilerGraphMs = 40.0;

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
    /// Where an item of the Profiler was drawn on the last frame: <c>record</c>, <c>clear</c>,
    /// <c>previous</c>, <c>next</c>, <c>latest</c>, <c>graph</c>, <c>bars</c> (the frames' bars
    /// together, a bar every <see cref="ProfilerBarWidth"/> from the left), <c>kind:Scripts</c>,
    /// <c>row:Scripts</c>.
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
                DrawProfilerGraph(profiler);
                if (picked is not null)
                {
                    DrawProfilerRows(profiler, picked);
                }
            }
        }

        ImGui.EndChild();
        ImGui.End();
    }

    /// <summary>Record, Clear, the frame picked moved back and on and to the newest, and the picked frame's time on the right.</summary>
    private void DrawProfilerToolbar(ProfilerViewModel profiler)
    {
        bool recording = profiler.Recording;
        ImGui.PushStyleColor(ImGuiCol.Text, recording ? RecordColor : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        ImGui.PushStyleColor(ImGuiCol.Button, recording ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        if (IconButton("profiler-record", Icons.Record, SmallIcon(Icons.Record)))
        {
            profiler.Recording = !recording;
        }

        ImGui.PopStyleColor(2);
        ProfilerPlace("record");
        Tooltips.ForItem(recording ? "Recording each frame. Click to stop" : "Record each frame");

        ImGui.SameLine();
        if (IconButton("profiler-clear", Icons.Trash, SmallIcon(Icons.Trash)))
        {
            profiler.Clear();
        }

        ProfilerPlace("clear");
        Tooltips.ForItem("Clear the frames recorded");

        ImGui.SameLine(0f, ImGui.GetStyle().ItemSpacing.X * 3f);
        ImGui.BeginDisabled(profiler.Frames.Count == 0);
        if (IconButton("profiler-previous", Icons.CaretLeft, SmallIcon(Icons.CaretLeft)))
        {
            profiler.PickPrevious();
        }

        ProfilerPlace("previous");
        Tooltips.ForItem("The frame before");
        ImGui.SameLine();
        if (IconButton("profiler-next", Icons.CaretRight, SmallIcon(Icons.CaretRight)))
        {
            profiler.PickNext();
        }

        ProfilerPlace("next");
        Tooltips.ForItem("The frame after");
        ImGui.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Button, profiler.Following ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        if (IconButton("profiler-latest", Icons.SkipForward, SmallIcon(Icons.SkipForward)))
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

    /// <summary>The kinds of work, each ticked to be drawn and with the picked frame's time, then what the editor counted.</summary>
    private void DrawProfilerSide(ProfilerViewModel profiler, ProfileFrame? picked)
    {
        Dim(picked is null ? "Milliseconds" : string.Create(CultureInfo.InvariantCulture, $"Frame {picked.Number:N0} · ms"));
        foreach (ProfileKind kind in Enum.GetValues<ProfileKind>())
        {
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
    /// A bar a frame, the kinds shown stacked from the bottom, the newest at the right: 16.7 and 33.3
    /// ms lines, C#'s collections marked over their frame, the render thread's line, and the frame
    /// picked outlined. Clicked or dragged over, it picks the frame under the pointer.
    /// </summary>
    private void DrawProfilerGraph(ProfilerViewModel profiler)
    {
        IReadOnlyList<ProfileFrame> frames = profiler.Frames;
        Vector2 origin = ImGui.GetCursorScreenPos();
        float width = MathF.Max(ImGui.GetContentRegionAvail().X, 40f);

        // Under half of a short panel, so the table has the rest.
        Vector2 size = new(width, Math.Clamp(ImGui.GetContentRegionAvail().Y * 0.45f, 60f, ProfilerGraphHeight));
        ImGui.InvisibleButton("profiler-graph", size);
        ProfilerPlace("graph");
        bool pressed = ImGui.IsItemActive();

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin, origin + size, ImGui.GetColorU32(ImGuiCol.FrameBg) & 0x80FFFFFFu, 3f);

        string top = "33.3 ms";
        float labels = ImGui.CalcTextSize(top).X + 8f;
        float left = origin.X + labels;
        float bottom = origin.Y + size.Y - 2f;
        float height = size.Y - 4f;
        float Y(double ms) => bottom - (float)(Math.Min(ms, ProfilerGraphMs) / ProfilerGraphMs * height);

        // Which frames fit: the newest, or as far back as the frame picked.
        int fit = Math.Max(1, (int)((origin.X + size.X - left) / ProfilerBarWidth));
        int first = Math.Max(0, frames.Count - fit);
        if (profiler.PickedIndex >= 0 && profiler.PickedIndex < first)
        {
            first = profiler.PickedIndex;
        }

        int last = Math.Min(frames.Count, first + fit);
        _profilerPlaces["bars"] = (new Vector2(left, origin.Y), new Vector2(left + ((last - first) * ProfilerBarWidth), bottom));
        for (int at = first; at < last; at++)
        {
            ProfileFrame frame = frames[at];
            float x = left + ((at - first) * ProfilerBarWidth);
            double stacked = 0;
            foreach (ProfileKind kind in Enum.GetValues<ProfileKind>())
            {
                if (!profiler.IsShown(kind))
                {
                    continue;
                }

                double ms = frame.KindMs(kind);
                if (ms <= 0)
                {
                    continue;
                }

                draw.AddRectFilled(
                    new Vector2(x, Y(stacked + ms)),
                    new Vector2(x + ProfilerBarWidth - 1f, Y(stacked)),
                    ImGui.GetColorU32(ProfileKindColors[(int)kind]));
                stacked += ms;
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
        if (profiler.RenderShown)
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

        // 60 and 30 frames a second.
        uint guide = ImGui.GetColorU32(ImGuiCol.Text) & 0x59FFFFFFu;
        foreach ((double ms, string label) in (ReadOnlySpan<(double, string)>)[(1000.0 / 60.0, "16.7 ms"), (1000.0 / 30.0, top)])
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
    }

    /// <summary>The frame picked's work: each kind, what it was spent on under the open ones, then the render thread's.</summary>
    private void DrawProfilerRows(ProfilerViewModel profiler, ProfileFrame frame)
    {
        const ImGuiTableFlags flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.PadOuterX;
        if (!ImGui.BeginTable("profiler-rows", 5, flags, ImGui.GetContentRegionAvail()))
        {
            return;
        }

        float number = ImGui.CalcTextSize("000.00 ms").X;
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Total", ImGuiTableColumnFlags.WidthFixed, number);
        ImGui.TableSetupColumn("Self", ImGuiTableColumnFlags.WidthFixed, number);
        ImGui.TableSetupColumn("Calls", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Calls").X + 8f);
        ImGui.TableSetupColumn("C# allocated", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("C# allocated").X + 8f);
        ImGui.TableHeadersRow();

        foreach (ProfileRow row in profiler.RowsOf(frame))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            float indent = ImGui.GetFontSize() * 1.6f * row.Depth;
            if (indent > 0f)
            {
                ImGui.Indent(indent);
            }

            // The row the whole width, then on it at fixed places: the caret where it has lines under
            // it, a kind's swatch after where the caret is, as the column on the left has it, and the
            // name a space's room clear of it; so every row's name lines up, a caret or not.
            // Where its text starts, indented under its kind: the row itself spans the columns.
            float start = ImGui.GetCursorScreenPos().X;
            if (Buttons.TreeRow($"##{row.Key}", false, ImGuiSelectableFlags.SpanAllColumns) && row.HasChildren)
            {
                profiler.Toggle(row.Key);
            }

            ProfilerPlace($"row:{row.Key}");
            if (row.Path is { } path && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip))
            {
                Tooltips.Show(path);
            }

            {
                ImDrawListPtr draw = ImGui.GetWindowDrawList();
                Vector2 min = ImGui.GetItemRectMin();
                float height = ImGui.GetItemRectSize().Y;
                float space = ImGui.CalcTextSize(" ").X;
                float textY = min.Y + ((height - ImGui.GetFontSize()) / 2f);
                uint text = ImGui.GetColorU32(ImGuiCol.Text);
                float x = start;
                if (row.HasChildren)
                {
                    draw.AddText(new Vector2(x, textY), text, row.Open ? Icons.CaretDown : Icons.CaretRight);
                }

                x += ImGui.CalcTextSize(Icons.CaretRight).X + space;
                if (row.Depth == 0)
                {
                    float swatch = ImGui.GetFontSize() * 0.55f;
                    float y = min.Y + ((height - swatch) / 2f);
                    Vector4 color = row.Kind is { } kind ? ProfileKindColors[(int)kind] : ProfileRenderColor;
                    draw.AddRectFilled(new Vector2(x, y), new Vector2(x + swatch, y + swatch), ImGui.GetColorU32(color), 2f);
                    x += swatch + (space * 1.5f);
                }

                draw.AddText(new Vector2(x, textY), row.Section ? ImGui.GetColorU32(ProfileSectionColor) : text, row.Name);

                // One of Bevy's systems: the crate it is of, dim after its name.
                if (row.Detail is { } detail)
                {
                    x += ImGui.CalcTextSize(row.Name).X + (space * 2f);
                    draw.AddText(new Vector2(x, textY), ImGui.GetColorU32(ImGuiCol.TextDisabled), detail);
                }
            }

            if (indent > 0f)
            {
                ImGui.Unindent(indent);
            }

            // What C# allocated is the game's C#'s alone.
            bool managed = row.Kind is ProfileKind.Scripts or ProfileKind.Physics;
            RightAligned(string.Create(CultureInfo.InvariantCulture, $"{row.TotalMs:F2} ms"), null);
            RightAligned(string.Create(CultureInfo.InvariantCulture, $"{row.SelfMs:F2} ms"), ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            RightAligned(row.Calls > 0 ? row.Calls.ToString(CultureInfo.InvariantCulture) : string.Empty, null);
            RightAligned(managed ? Bytes(row.Allocated) : string.Empty, row.Allocated > 0 ? WarningColor : ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        }

        ImGui.EndTable();

        // A cell's text against its right edge, in its color if it has one.
        static void RightAligned(string text, Vector4? color)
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
