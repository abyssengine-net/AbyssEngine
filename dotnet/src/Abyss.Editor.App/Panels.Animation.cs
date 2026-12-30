using System.Globalization;
using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The Animation window: a clip's properties as lanes of keys, as a dope sheet and as curves, and
/// its sprite frames.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>Where each thing in the Animation window was drawn on the last frame, by what it is: for the tests.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _animationPlaces = new(StringComparer.Ordinal);

    /// <summary>Whether the Animation window had the focus on the last frame drawn.</summary>
    private bool _animationFocused;

    /// <summary>How wide the Animation window's column of names was dragged to be; null for its first width.</summary>
    private float? _animationNames;

    /// <summary>What the Animation window's dopesheet is dragging along its lanes, while it is.</summary>
    private DopeDrag? _dopeDrag;

    /// <summary>Where a rectangle picking along the dopesheet's lanes was started, while it is dragged.</summary>
    private Vector2? _dopeBox;

    /// <summary>The row and time the dopesheet's last click without Shift was on, which a Shift click picks from.</summary>
    private (int Row, float Time)? _dopeAnchor;

    /// <summary>The row the dopesheet's open menu is for, and, for a lane's, the time it was opened at.</summary>
    private (string Row, float? At)? _dopeMenu;

    /// <summary>A key being dragged in the Animation window's Curves view, while it is.</summary>
    private CurveDrag? _curveDrag;

    /// <summary>Where a rectangle picking keys in the Curves view was started, while it is dragged.</summary>
    private Vector2? _curveBox;

    /// <summary>A key's slope handle being dragged in the Curves view, while it is.</summary>
    private SlopeDrag? _slopeDrag;

    /// <summary>A drag of a key's slope handle in the Curves view: where the pointer was pressed, the key, which side (in or out), and whether Escape let it go.</summary>
    private readonly record struct SlopeDrag(Vector2 From, SheetMark Mark, bool Coming, bool Escaped);

    /// <summary>
    /// A drag of a key in the Curves view: where the pointer was pressed, whether it copies (Alt), the
    /// key pressed, whether the press added to what was picked, and whether Escape let it go.
    /// </summary>
    private readonly record struct CurveDrag(Vector2 From, bool Copy, SheetMark Mark, bool Added, bool Escaped);

    /// <summary>How tall what is picked was drawn under the dopesheet's rows the last frame, which the rows leave room for.</summary>
    private float _animationBelow;

    /// <summary>
    /// A drag along the dopesheet's lanes: where the pointer was pressed, whether it copies (Alt),
    /// what the thing pressed stands for, whether the press added to what was picked (Ctrl or
    /// Shift), and whether Escape let it go.
    /// </summary>
    private readonly record struct DopeDrag(float FromX, bool Copy, IReadOnlyList<SheetMark> Marks, bool Added, bool Escaped);

    /// <summary>The paint texture each image of the Animation window's clip is shown in, by its path.</summary>
    private readonly Dictionary<string, uint> _animationTextures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The picture each of the Animation window's paint textures was given last.</summary>
    private readonly Dictionary<uint, SourcePicture> _animationUploaded = [];

    /// <summary>Where an item of the Animation window was drawn on the last frame: <c>ruler</c>, <c>sprite-lane</c>, <c>frame:0</c>, <c>play</c>, <c>samples</c>.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfAnimationItem(string key) =>
        _animationPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>The Animation window's lanes as last drawn: their left edge, their width, and what of the clip they show; null where they were not.</summary>
    internal (float Left, float Width, float Start, float Length)? AnimationAxis { get; private set; }

    /// <summary>Whether the event mark held down has been dragged, so letting go moves it rather than only picking it.</summary>
    private bool _eventDragged;

    /// <summary>Whether the curve key held down has been dragged, so letting go moves it rather than only picking it.</summary>
    private bool _keyDragged;

    /// <summary>Whether the sync marker held down has been dragged, so letting go moves it rather than only picking it.</summary>
    private bool _markerDragged;

    /// <summary>The name typed in "+ Sync"'s list for a new marker.</summary>
    private string _markerName = string.Empty;

    /// <summary>The picked sync marker's name as it is typed, while its box has the keyboard; see <see cref="_markerEditing"/>.</summary>
    private string _markerDraft = string.Empty;

    /// <summary>Whether the picked sync marker's name box has the keyboard, so what is typed is shown rather than the name.</summary>
    private bool _markerEditing;

    /// <summary>
    /// The Animation window: the selected entity's clips, or a clip file opened on its own, and the chosen
    /// clip's timeline (frames as pictures on a Sprite lane, with events, sync markers and curves below)
    /// on a ruler of seconds and frames, zoomed by the wheel, panned by the middle button, F fitting the
    /// clip; see <see cref="AnimationWindowViewModel"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Its row: the clip list; to start, back a frame, Play, forward a frame, to end; the playhead's
    /// frame; Samples and Loop; and Event, Sync and Curve, as on a model's timeline.
    /// </para>
    /// <para>
    /// On the Sprite lane a click selects a frame, Ctrl toggles one, a rectangle dragged from empty space
    /// selects what it covers, dragging a selected frame moves all selected by whole frames with a
    /// preview of the drop, and Delete removes them. Slices and images dropped on it go in at the drop
    /// point. While the window is shown, the followed sprite draws the playhead's frame.
    /// </para>
    /// <para>
    /// The name column left of the lanes says what each row animates, as component and field
    /// (<c>Sprite.Image</c>), or Events, Sync, or a curve's field; its edge can be dragged.
    /// </para>
    /// </remarks>
    private void DrawAnimationWindow()
    {
        AnimationWindowViewModel window = _editor.AnimationWindow;
        _animationPlaces.Clear();
        _animationFocused = false;

        if (!IsOpen(AnimationPanel))
        {
            window.Tick(ImGui.GetIO().DeltaTime, shown: false);
            return;
        }

        if (_logsDock != 0)
        {
            ImGui.SetNextWindowDockID(_logsDock, ImGuiCond.FirstUseEver);
        }

        bool visible = BeginPanel(AnimationPanel);
        window.Tick(ImGui.GetIO().DeltaTime, shown: visible && !_editor.Play.IsPlaying);
        if (!visible)
        {
            ImGui.End();
            return;
        }

        _animationFocused = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        DrawAnimationRow(window);

        if (window.Clip is not { } clip)
        {
            DimWrapped(window.Empty ?? string.Empty);
            if (window.Entity != 0)
            {
                ImGui.BeginDisabled(window.WhyNotCreate is not null);
                if (Buttons.Text("Create"))
                {
                    window.Create();
                }

                ImGui.EndDisabled();
                Placed(_animationPlaces, "create");
                Tooltips.ForItem(window.WhyNotCreate ?? "Make a clip named after it, in the scene's folder, played by its Animator");
            }

            ImGui.End();
            return;
        }

        if (!clip.Editable)
        {
            DimWrapped($"{clip.Name} is a clip of {clip.File}, which its import settings edit: its events, sync markers and curves are in its inspector.");
            if (Buttons.Text("Show Model"))
            {
                _editor.Project.ShowFile(clip.File);
            }

            Placed(_animationPlaces, "show-model");
            ImGui.End();
            return;
        }

        if (window.Problem is { } problem)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(problem);
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
        }

        if (window.Document is null)
        {
            ImGui.End();
            return;
        }

        UploadAnimationPictures(window);
        DrawAnimationLanes(window);
        ImGui.End();
    }

    /// <summary>The Animation window's row: the clip list, the playback buttons and the frame, Samples, Loop, and the lanes' + buttons.</summary>
    private void DrawAnimationRow(AnimationWindowViewModel window)
    {
        ClipTimeline timeline = window.Timeline;
        ImGui.SetNextItemWidth(MathF.Round(ImGui.GetFontSize() * 11f));
        string shown = window.Clip is { } picked ? $"{Icons.FilmStrip} {picked.Name}" : "No clip";
        if (ImGui.BeginCombo("##clips", shown))
        {
            foreach (AnimationWindowClip each in window.Clips)
            {
                ImGui.PushID(each.Path);
                if (!each.Editable)
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
                }

                if (Buttons.Selectable($"{Icons.FilmStrip} {each.Name}", each == window.Clip))
                {
                    window.Pick(each);
                }

                if (!each.Editable)
                {
                    ImGui.PopStyleColor();
                }

                Placed(_animationPlaces, $"clip:{each.Name}");
                Tooltips.ForItem(each.Editable ? each.Path : $"{each.Path}: edited in its model's inspector");
                ImGui.PopID();
            }

            if (window.Entity != 0)
            {
                ImGui.Separator();
                ImGui.BeginDisabled(window.WhyNotCreate is not null);
                if (Buttons.Selectable($"{Icons.Plus} Create New Clip"))
                {
                    window.Create();
                }

                ImGui.EndDisabled();
                Placed(_animationPlaces, "create-clip");
            }

            ImGui.EndCombo();
        }

        Placed(_animationPlaces, "clips");
        if (window.Document is not { } document)
        {
            return;
        }

        if (window.IsElement)
        {
            ImGui.SameLine();
            DrawRecordButton(window);
        }

        ImGui.SameLine();
        DrawCurvesButton(window);

        ImGui.SameLine();
        if (IconButton("animation-start", Icons.SkipBack, SmallIcon(Icons.SkipBack)))
        {
            timeline.ToStart();
        }

        Placed(_animationPlaces, "start");
        Tooltips.ForItem("Back to its start");
        ImGui.SameLine();
        if (IconButton("animation-back", Icons.CaretLeft, SmallIcon(Icons.CaretLeft)))
        {
            window.StepFrame(-1);
        }

        Placed(_animationPlaces, "back");
        Tooltips.ForItem("A frame back");
        ImGui.SameLine();
        PlayButton(timeline, "animation-play");
        Placed(_animationPlaces, "play");
        ImGui.SameLine();
        if (IconButton("animation-on", Icons.CaretRight, SmallIcon(Icons.CaretRight)))
        {
            window.StepFrame(1);
        }

        Placed(_animationPlaces, "on");
        Tooltips.ForItem("A frame on");
        ImGui.SameLine();
        if (IconButton("animation-end", Icons.SkipForward, SmallIcon(Icons.SkipForward)))
        {
            window.ToEnd();
        }

        Placed(_animationPlaces, "end");
        Tooltips.ForItem("To its last frame");
        ImGui.SameLine();
        int frame = window.FrameNumber;
        ImGui.SetNextItemWidth(MathF.Round(ImGui.GetFontSize() * 3.5f));
        if (Drags.Int("##frame", ref frame, 0.2f, 0, 100_000))
        {
            window.SeekFrame(frame / window.Samples);
        }

        Placed(_animationPlaces, "frame");
        Tooltips.ForItem("The frame the playhead is on, from 0");

        SameLineIfFits(ImGui.CalcTextSize("Samples").X + (ImGui.GetFontSize() * 4f));
        Said("Samples");
        ImGui.SameLine();
        float samples = document.Samples;
        ImGui.SetNextItemWidth(MathF.Round(ImGui.GetFontSize() * 3f));
        ImGui.InputFloat("##samples", ref samples, 0f, 0f, "%.0f");
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            window.SetSamples(samples);
        }

        Placed(_animationPlaces, "samples");
        Tooltips.ForItem("How many frames a second its keys are placed at");
        SameLineIfFits(ImGui.GetFrameHeight() + ImGui.CalcTextSize("Loop").X + ImGui.GetStyle().ItemInnerSpacing.X);
        bool loop = document.Loop;
        if (ImGui.Checkbox("Loop", ref loop))
        {
            window.SetLoop(loop);
        }

        Placed(_animationPlaces, "loop");
        Tooltips.ForItem("Plays round and round when nothing says otherwise");
        SameLineIfFits($"{Icons.Lightning} Event");
        DrawAddEvent(window.Lanes, _animationPlaces);
        SameLineIfFits($"{Icons.FlagPennant} Sync");
        DrawAddMarker(window.Lanes, _animationPlaces);
        DrawPickedKey(window, document);
    }

    /// <summary>
    /// The one key picked's time and value at the end of the row, so picking a key moves nothing on
    /// the lanes: dragged or typed, the key is moved there. Its curve's ease, Add Key, Remove Property
    /// and Delete are its menus' and the rows'.
    /// </summary>
    private void DrawPickedKey(AnimationWindowViewModel window, AnimationClipDocument document)
    {
        ClipTimeline timeline = window.Timeline;
        if (timeline.PickedCurve is not int c || c >= document.Curves.Count || timeline.PickedKey is not int k || k >= document.Curves[c].Keys.Count)
        {
            return;
        }

        ClipCurve curve = document.Curves[c];
        CurveKey key = curve.Keys[k];
        float box = MathF.Round(ImGui.GetTextLineHeight() * 5f);
        float wanted = (box * 2f) + ImGui.GetStyle().ItemSpacing.X;
        SameLineIfFits(wanted);

        // At the row's end where it fits there; on a line of its own otherwise.
        float room = ImGui.GetContentRegionAvail().X;
        if (room > wanted)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + room - wanted);
        }

        ImGui.PushID("picked-key");
        float time = key.Time;
        float value = key.Value;
        ImGui.SetNextItemWidth(box);
        if (Drags.Float("##key-time", ref time, 0.005f, 0f, timeline.Duration, "%.2f s"))
        {
            window.Lanes.MoveKey(c, k, time, value);
        }

        Placed(_animationPlaces, "key-time");
        Tooltips.ForItem("The picked key's time, in seconds from the clip's start");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(box);
        if (Drags.Float("##key-value", ref value, 0.01f))
        {
            window.Lanes.MoveKey(c, k, time, value);
        }

        Placed(_animationPlaces, "key-value");
        Tooltips.ForItem($"{curve.Field} at the picked key");
        ImGui.PopID();
    }

    /// <summary>
    /// Record: on, every value the Inspector, the canvas or a handle changes of what the Animator moves is
    /// keyed at the playhead, a curve made where the clip has none, the button and the ruler red while it is.
    /// </summary>
    private void DrawRecordButton(AnimationWindowViewModel window)
    {
        bool on = window.Recording;
        ImGui.BeginDisabled(!on && window.WhyNotRecord is not null);
        ImGui.PushStyleColor(ImGuiCol.Text, on ? RecordColor : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
        ImGui.PushStyleColor(ImGuiCol.Button, on ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        if (IconButton("animation-record", Icons.Record, SmallIcon(Icons.Record)))
        {
            window.SetRecording(!on);
        }

        ImGui.PopStyleColor(2);
        ImGui.EndDisabled();
        Placed(_animationPlaces, "record");
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled))
        {
            Tooltips.Show(window.WhyNotRecord ?? (on
                ? "Recording: every value you change is keyed at the playhead. Click to stop"
                : "Record: key every value you change, not only those the clip animates"));
        }
    }

    /// <summary>Curves: the Curves view in place of the dopesheet's lanes, lit while it is shown; again for the dopesheet.</summary>
    private void DrawCurvesButton(AnimationWindowViewModel window)
    {
        bool on = window.ShowsCurves;
        ImGui.PushStyleColor(ImGuiCol.Button, on ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        if (IconButton("animation-curves", Icons.ChartLine, SmallIcon(Icons.ChartLine)))
        {
            window.ShowCurves(!on);
        }

        ImGui.PopStyleColor();
        Placed(_animationPlaces, "curves-view");
        Tooltips.ForItem(on
            ? "Curves: the picked rows' curves on a value axis, their keys dragged up and down. Click for the dopesheet"
            : "Curves: draw the picked rows' curves together on a value axis, to shape their keys");
    }

    /// <summary>
    /// Add Property: each element or object the Animator moves, and the values of it a clip animates,
    /// a curve each - a color's parts, a pair's numbers and a turn's angles each one - keyed at the
    /// playhead from what is shown. For a scene's objects, the game's own fields of the Animator's and
    /// the blend shapes of the meshes under it besides.
    /// </summary>
    private void DrawAddProperty(AnimationWindowViewModel window)
    {
        if (Buttons.Small($"{Icons.Plus} Add Property##add-property"))
        {
            ImGui.OpenPopup("##choices");
        }

        (Vector2 Min, Vector2 Max) button = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Placed(_animationPlaces, "add-property");
        Tooltips.ForItem(window.IsElement
            ? "Animate a value of an element the Animator moves: keyed at the playhead from what the canvas shows"
            : "Animate a value of an object the Animator moves: keyed at the playhead from what the scene shows");

        // The list the Pick buttons open: a search first, each element or object a heading over its
        // values, each value's component dimmed beside it.
        IReadOnlyList<PropertyChoice> choices = [];
        string? picked = DrawPicker(
            "add-property",
            button,
            Icons.ChartLine,
            list =>
            {
                choices = window.PropertyChoices();
                list.SearchesGroups = true;
                list.Update([.. choices.Select(choice => new SlotChoice(
                    choice.Key,
                    choice.Name,
                    choice.Component[(choice.Component.LastIndexOf('.') + 1)..],
                    choice.Of.Path.Length == 0 ? choice.Of.Name : choice.Of.Path,
                    null,
                    0))]);
            },
            empty: null,
            held: null,
            nested: false,
            nothing: "Nothing here has a value a clip animates");
        if (picked is not null && choices.FirstOrDefault(choice => choice.Key == picked) is { } chosen)
        {
            window.Add(chosen);
        }
    }

    /// <summary>
    /// The Animation window's dopesheet: the ruler, fixed, over the rows - every key, the sprite's
    /// frames, events, sync markers, then each element the clip animates, its properties and their
    /// parts - which the wheel scrolls, each named in a column left of its lane with its value at the
    /// playhead; Ctrl with the wheel zooms about the pointer and Shift with it pans; the playhead over
    /// all of them; and the picked event, marker or curve under them.
    /// </summary>
    private void DrawAnimationLanes(AnimationWindowViewModel window)
    {
        ClipTimeline timeline = window.Timeline;
        ImGuiIOPtr io = ImGui.GetIO();

        // The column of names, as wide as its edge was dragged, leaving the lanes some room; the lanes
        // as wide as is left beside it but a scrollbar, so the ruler lines up with them whether the
        // rows scroll or not.
        float font = ImGui.GetFontSize();
        Vector2 left = ImGui.GetCursorScreenPos();
        float scrollbar = ImGui.GetStyle().ScrollbarSize;
        float least = MathF.Round(font * 6f);
        float column = Math.Clamp(_animationNames ?? MathF.Round(font * 16f), least, MathF.Max(least, ImGui.GetContentRegionAvail().X - scrollbar - (font * 8f)));
        float width = MathF.Max(ImGui.GetContentRegionAvail().X - column - scrollbar, 1f);
        float line = ImGui.GetTextLineHeight();
        Vector2 top = new(left.X + column, left.Y);
        var axis = new TimeAxis(window.ViewStart, window.ViewLength);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();

        // The ruler: a mark a frame where there is room, labeled in seconds and frames; a click or a
        // drag moves the playhead, on a whole frame.
        float rulerHeight = MathF.Round(line * 1.6f);
        ImGui.SetCursorScreenPos(top);
        ImGui.InvisibleButton("##animation-ruler", new Vector2(width, rulerHeight));
        Placed(_animationPlaces, "ruler");
        if (ImGui.IsItemActive())
        {
            window.SeekFrame(axis.Time(top.X, width, io.MousePos.X));
        }

        draw.AddRectFilled(top, top + new Vector2(width, rulerHeight), ImGui.GetColorU32(ImGuiCol.FrameBg), 3f);
        if (window.Recording)
        {
            draw.AddRectFilled(top, top + new Vector2(width, rulerHeight), ImGui.GetColorU32(RecordColor with { W = 0.35f }), 3f);
        }

        draw.PushClipRect(top, top + new Vector2(width, rulerHeight), true);
        uint marks = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        float samples = window.Samples;
        float perFrame = width / axis.Length / samples;
        int every = LabelEvery(perFrame, (int)MathF.Round(samples), ImGui.CalcTextSize("00:00").X + 8f);
        int first = Math.Max(0, (int)MathF.Floor(axis.Start * samples));
        int last = (int)MathF.Ceiling((axis.Start + axis.Length) * samples);
        for (int at = first; at <= last; at++)
        {
            float x = axis.X(top.X, width, at / samples);
            bool labeled = at % every == 0;
            if (perFrame >= 4f || labeled)
            {
                draw.AddLine(new Vector2(x, top.Y + rulerHeight - (labeled ? 6f : 3f)), new Vector2(x, top.Y + rulerHeight), marks);
            }

            if (labeled)
            {
                draw.AddText(new Vector2(x + 3f, top.Y + 1f), marks, window.Stamp(at / samples));
            }
        }

        draw.PopClipRect();

        // The rows under the ruler, as tall as they are or as there is room for, leaving what the
        // picked event, marker or curve took under them the last frame; eight lines at least, so
        // picking one in a short window does not shrink them under the pointer: the window scrolls.
        IReadOnlyList<SheetRow> rows = window.Rows;
        float rowsTop = top.Y + rulerHeight + 2f;
        float content = rows.Sum(SheetRowHeight) + 2f;
        ImGui.SetCursorScreenPos(new Vector2(left.X, rowsTop));
        float room = ImGui.GetContentRegionAvail().Y - _animationBelow - ImGui.GetFrameHeight() - 6f;
        bool curves = window.ShowsCurves;
        float height = curves
            ? MathF.Max(room, line * 8f)
            : MathF.Max(MathF.Min(content, room), MathF.Min(content, line * 8f));
        bool overRows = false;
        if (ImGui.BeginChild("##sheet", new Vector2(curves ? column : column + width + scrollbar, height)))
        {
            overRows = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
            if (curves)
            {
                DrawSheetNames(window, rows, column);
            }
            else
            {
                DrawSheetRows(window, rows, column, width, axis);
            }
        }

        ImGui.EndChild();
        float bottom = rowsTop + height;
        if (curves)
        {
            DrawCurvesView(window, axis, new Vector2(top.X, rowsTop), new Vector2(width, height));
        }

        // The wheel over the lanes: with Ctrl it zooms about the pointer, with Shift it pans; on its own
        // it scrolls the rows. The middle button pans; F fits what is picked, or the clip.
        Vector2 lanesMin = top;
        Vector2 lanesMax = new(top.X + width, bottom);
        bool over = ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && ImGui.IsMouseHoveringRect(lanesMin, lanesMax);
        float wheel = io.MouseWheel != 0f ? io.MouseWheel : io.MouseWheelH;
        if (over && wheel != 0f && io.KeyCtrl)
        {
            window.Zoom(axis.Time(top.X, width, io.MousePos.X), MathF.Pow(1.2f, wheel));
        }
        else if (over && wheel != 0f && io.KeyShift)
        {
            window.Pan(-wheel * axis.Length * 0.1f);
        }

        if (over && ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f))
        {
            window.Pan(-io.MouseDelta.X / width * axis.Length);
        }

        if ((over || overRows || _animationFocused) && !io.WantTextInput)
        {
            SheetKeys(window, rows);
        }

        // The playhead, over the ruler; the rows draw it over themselves.
        float head = axis.X(top.X, width, timeline.Time);
        if (head >= top.X - 1f && head <= top.X + width + 1f)
        {
            uint color = ImGui.ColorConvertFloat4ToU32(PlayheadColor);
            draw.AddLine(new Vector2(head, top.Y), new Vector2(head, rowsTop), color, 2f);
            draw.AddTriangleFilled(new Vector2(head - 5f, top.Y), new Vector2(head + 5f, top.Y), new Vector2(head, top.Y + 6f), color);
        }

        _animationPlaces["playhead"] = (new Vector2(head - 3f, top.Y), new Vector2(head + 3f, bottom));
        _animationPlaces["lanes"] = (lanesMin, lanesMax);
        AnimationAxis = (top.X, width, axis.Start, axis.Length);

        // The column's edge, beside the ruler, dragged; its line down past the rows.
        float edge = left.X + column;
        ImGui.SetCursorScreenPos(new Vector2(edge - 6f, top.Y));
        ImGui.InvisibleButton("##names-edge", new Vector2(6f, rulerHeight));
        Placed(_animationPlaces, "names-edge");
        bool dragged = ImGui.IsItemActive();
        if (dragged)
        {
            _animationNames = column + io.MouseDelta.X;
        }

        if (dragged || ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEW);
        }

        draw.AddLine(new Vector2(edge - 4f, top.Y), new Vector2(edge - 4f, bottom), ImGui.GetColorU32(dragged || ImGui.IsItemHovered() ? ImGuiCol.SeparatorHovered : ImGuiCol.Separator));

        // Add Property under the rows, in the column of names, where it is seen however they scroll;
        // then what is picked alone, and how tall that was, for the rows to leave room for.
        ImGui.SetCursorScreenPos(new Vector2(left.X + 4f, bottom + 3f));
        if (window.HasAnimator && window.Entity != 0)
        {
            DrawAddProperty(window);
        }
        else
        {
            DrawAddCurve(window.Lanes, _animationPlaces);
        }

        float below = ImGui.GetCursorScreenPos().Y;
        DrawPickedEvent(window.Lanes, _animationPlaces);
        DrawPickedMarker(window.Lanes, _animationPlaces);
        _animationBelow = ImGui.GetCursorScreenPos().Y - below + 8f;
    }

    /// <summary>
    /// How many frames apart the ruler's labels are: the fewest that leave <paramref name="room"/>
    /// between two, of a frame, a few, or whole seconds at the clip's <paramref name="samples"/>.
    /// </summary>
    internal static int LabelEvery(float perFrame, int samples, float room)
    {
        samples = Math.Max(1, samples);
        if (!(perFrame > 0f))
        {
            return samples;
        }

        foreach (int each in new[] { 1, 2, 3, 4, 6 })
        {
            if (each < samples && samples % each == 0 && each * perFrame >= room)
            {
                return each;
            }
        }

        int seconds = Math.Max(1, (int)MathF.Ceiling(room / (perFrame * samples)));
        return seconds * samples;
    }

    /// <summary>How tall a dopesheet row is: the Sprite row's room for a frame's picture, any other a field's.</summary>
    private static float SheetRowHeight(SheetRow row) =>
        row.Kind == SheetRowKind.Sprite ? MathF.Round(ImGui.GetTextLineHeight() * 2.8f) : MathF.Round(ImGui.GetFrameHeight() + 4f);

    /// <summary>
    /// The dopesheet's rows, inside the part of the window that scrolls: each named beside its lane,
    /// and on the lane what it has - a diamond for each time its keys are at, the frames' pictures,
    /// the events' and the markers' marks - picked, dragged along and copied as
    /// <see cref="SheetPress"/> says; a rectangle dragged from where there is nothing picks what it
    /// covers, a double-click there keys the row; frames dropped on the Sprite row are put in where
    /// they are let go of.
    /// </summary>
    private void DrawSheetRows(AnimationWindowViewModel window, IReadOnlyList<SheetRow> rows, float column, float width, TimeAxis axis)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 origin = ImGui.GetCursorScreenPos();
        float lanesX = origin.X + column;
        float samples = window.Samples;
        float perSample = MathF.Max(width / axis.Length / samples, 1e-3f);
        IReadOnlySet<string>? moved = window.PathsMoved;
        float[] tops = new float[rows.Count + 1];
        tops[0] = origin.Y;
        for (int r = 0; r < rows.Count; r++)
        {
            tops[r + 1] = tops[r] + SheetRowHeight(rows[r]);
        }

        int? RowAt(float y)
        {
            for (int r = 0; r < rows.Count; r++)
            {
                if (y >= tops[r] && y < tops[r + 1])
                {
                    return r;
                }
            }

            return null;
        }

        // The lanes under every row's marks: a press where there is none starts a rectangle, and a
        // double-click keys the row there.
        ImGui.SetCursorScreenPos(new Vector2(lanesX, origin.Y));
        ImGui.SetNextItemAllowOverlap();
        ImGui.InvisibleButton("##sheet-lanes", new Vector2(width, MathF.Max(tops[^1] - origin.Y, 1f)));
        bool laneActivated = ImGui.IsItemActivated();
        bool laneActive = ImGui.IsItemActive();
        bool laneLetGo = ImGui.IsItemDeactivated();
        bool laneDoubled = laneActivated && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        bool laneMenu = ImGui.IsItemClicked(ImGuiMouseButton.Right);

        int sprite = Enumerable.Range(0, rows.Count).FirstOrDefault(r => rows[r].Kind == SheetRowKind.Sprite, -1);
        if (sprite >= 0 && DraggedAsFrames is { } dropping && io.MousePos.Y >= tops[sprite] && io.MousePos.Y < tops[sprite + 1] && ImGui.BeginDragDropTarget())
        {
            float at = axis.Time(lanesX, width, io.MousePos.X);
            float ghost = axis.X(lanesX, width, MathF.Round(at * samples) / samples);
            draw.AddRect(new Vector2(ghost, tops[sprite] + 2f), new Vector2(ghost + MathF.Max(8f, perSample * dropping.Count), tops[sprite + 1] - 2f), ImGui.GetColorU32(ImGuiCol.DragDropTarget), 2f, 2f, ImDrawFlags.None);
            if (Dropped(AssetPayload))
            {
                window.DropFrames(dropping, at);
            }

            ImGui.EndDragDropTarget();
        }

        // What is picked being dragged shown where letting go puts it, on whole samples, and what it
        // would replace faded.
        int drag = _dopeDrag is { Escaped: false } dragging ? window.MoveBy((int)MathF.Round((io.MousePos.X - dragging.FromX) / perSample)) : 0;
        IReadOnlySet<SheetMark> replaced = drag != 0 ? window.Replaced(drag, _dopeDrag!.Value.Copy) : new HashSet<SheetMark>();
        bool pressed = false;
        bool rowMenu = false;
        for (int r = 0; r < rows.Count; r++)
        {
            SheetRow row = rows[r];
            (float y0, float y1) = (tops[r], tops[r + 1]);
            bool faint = moved is not null && row.Kind is SheetRowKind.Element or SheetRowKind.Property or SheetRowKind.Part && !moved.Contains(row.Path);
            ImGui.PushID(row.Key);
            float shade = row.Kind == SheetRowKind.Summary ? 0.85f : window.IsPicked(row) ? 0.8f : 0.5f;
            draw.AddRectFilled(new Vector2(lanesX, y0 + 1f), new Vector2(lanesX + width, y1 - 1f), ImGui.GetColorU32(ImGuiCol.FrameBg, shade), 2f);
            _animationPlaces[row.Key] = (new Vector2(lanesX, y0), new Vector2(lanesX + width, y1));
            rowMenu |= DrawSheetName(window, row, origin.X, column, y0, y1, faint);
            // A lane scrolled out of sight draws nothing, but while a drag goes on, whose keys must stay
            // with ImGui to be let go of.
            if (_dopeDrag is not null || ImGui.IsRectVisible(new Vector2(lanesX, y0), new Vector2(lanesX + width, y1)))
            {
                draw.PushClipRect(new Vector2(lanesX, y0), new Vector2(lanesX + width, y1), true);
                pressed |= DrawSheetLane(window, rows, r, lanesX, width, (y0, y1), axis, drag, replaced, faint);
                draw.PopClipRect();
            }
            ImGui.PopID();
        }

        // A rectangle dragged from where there is nothing picks what it covers of the rows it spans,
        // each thing as it is drawn; a click there picks nothing, but with Ctrl or Shift.
        if (laneActivated && !pressed)
        {
            if (laneDoubled && RowAt(io.MousePos.Y) is int keyed)
            {
                window.KeyRow(rows[keyed], axis.Time(lanesX, width, io.MousePos.X));
            }
            else
            {
                _dopeBox = io.MousePos;
            }
        }

        if (_dopeBox is { } from && laneActive)
        {
            Vector2 to = Vector2.Clamp(io.MousePos, new Vector2(lanesX, origin.Y), new Vector2(lanesX + width, tops[^1]));
            draw.AddRectFilled(Vector2.Min(from, to), Vector2.Max(from, to), ImGui.GetColorU32(ImGuiCol.DragDropTarget, 0.15f));
            draw.AddRect(Vector2.Min(from, to), Vector2.Max(from, to), ImGui.GetColorU32(ImGuiCol.DragDropTarget, 0.85f));
        }

        if (_dopeBox is { } started && laneLetGo)
        {
            _dopeBox = null;
            bool add = io.KeyCtrl || io.KeyShift;
            if (Vector2.Distance(started, io.MousePos) < 3f)
            {
                if (!add)
                {
                    window.PickNone();
                }
            }
            else
            {
                (Vector2 low, Vector2 high) = (Vector2.Min(started, io.MousePos), Vector2.Max(started, io.MousePos));
                List<SheetRow> spanned = [.. Enumerable.Range(0, rows.Count).Where(r => tops[r] < high.Y && tops[r + 1] > low.Y).Select(r => rows[r])];
                if (!add)
                {
                    window.PickNone();
                }

                // What each covers as drawn: a frame's picture right of its time, anything else about it.
                foreach (SheetRow row in spanned)
                {
                    (float before, float after) = SheetReach(row, SheetRowHeight(row), perSample);
                    window.PickBetween([row], axis.Time(lanesX, width, low.X - after), axis.Time(lanesX, width, high.X + before), add: true);
                }
            }
        }

        // A right-click on a lane or a name: what can be done there.
        if (laneMenu && !pressed && RowAt(io.MousePos.Y) is int menuRow)
        {
            _dopeMenu = (rows[menuRow].Key, axis.Time(lanesX, width, io.MousePos.X));
            ImGui.OpenPopup("##lane-menu");
        }

        if (rowMenu)
        {
            ImGui.OpenPopup("##row-menu");
        }

        DrawSheetMenus(window, rows);

        // The playhead over the rows.
        float head = axis.X(lanesX, width, window.Timeline.Time);
        if (head >= lanesX - 1f && head <= lanesX + width + 1f)
        {
            draw.AddLine(new Vector2(head, origin.Y), new Vector2(head, MathF.Max(tops[^1], ImGui.GetWindowPos().Y + ImGui.GetWindowHeight())), ImGui.ColorConvertFloat4ToU32(PlayheadColor), 2f);
        }

        ImGui.SetCursorScreenPos(new Vector2(origin.X, tops[^1]));
        ImGui.Dummy(new Vector2(1f, 1f));
    }

    /// <summary>The dopesheet's names alone, as the Curves view has them beside its graph: picked, folded and keyed as the dopesheet's are.</summary>
    private void DrawSheetNames(AnimationWindowViewModel window, IReadOnlyList<SheetRow> rows, float column)
    {
        Vector2 origin = ImGui.GetCursorScreenPos();
        IReadOnlySet<string>? moved = window.PathsMoved;
        float y = origin.Y;
        bool rowMenu = false;
        foreach (SheetRow row in rows)
        {
            float height = SheetRowHeight(row);
            bool faint = moved is not null && row.Kind is SheetRowKind.Element or SheetRowKind.Property or SheetRowKind.Part && !moved.Contains(row.Path);
            ImGui.PushID(row.Key);
            rowMenu |= DrawSheetName(window, row, origin.X, column, y, y + height, faint);
            ImGui.PopID();
            y += height;
        }

        if (rowMenu)
        {
            ImGui.OpenPopup("##row-menu");
        }

        DrawSheetMenus(window, rows);
        ImGui.SetCursorScreenPos(new Vector2(origin.X, y));
        ImGui.Dummy(new Vector2(1f, 1f));
    }

    /// <summary>
    /// The Curves view: the curves shown - those of the rows picked by name, or every one - drawn
    /// together on a value axis, each in its color, with lines at round values; each key on its curve,
    /// a square where it holds its value, picked as the dopesheet's are, dragged along the clip and up
    /// and down (Shift keeping to the way it went most, Alt leaving a copy, Escape letting go), and a
    /// right-click's menu saying how it goes on and how its slopes are set; a picked key's handles on
    /// the smooth sides of it set its slopes, together unless it is Broken; a rectangle picks the keys
    /// it covers, a double-click
    /// keys the curve nearest there - none of it letting go of the rows picked, which say what it
    /// draws; the wheel zooms the values about the pointer and the middle button pans them, as Ctrl
    /// and Shift with the wheel zoom and pan the clip.
    /// </summary>
    private void DrawCurvesView(AnimationWindowViewModel window, TimeAxis axis, Vector2 corner, Vector2 size)
    {
        if (window.Document is not { } document || size.X < 4f || size.Y < 16f)
        {
            return;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 end = corner + size;
        (float low, float high) = window.Values;
        float Y(float value) => end.Y - 6f - ((value - low) / (high - low) * (size.Y - 12f));
        float ValueAt(float y) => low + ((end.Y - 6f - y) / (size.Y - 12f) * (high - low));
        float X(float time) => axis.X(corner.X, size.X, time);
        float samples = window.Samples;
        float perSample = MathF.Max(size.X / axis.Length / samples, 1e-3f);
        float perSecond = MathF.Max(size.X / axis.Length, 1e-3f);
        float perValue = (size.Y - 12f) / (high - low);

        // The graph under its keys: a press where there is none starts a rectangle, a double-click keys
        // the curve nearest there.
        ImGui.SetCursorScreenPos(corner);
        ImGui.SetNextItemAllowOverlap();
        ImGui.InvisibleButton("##curves", size);
        bool graphActivated = ImGui.IsItemActivated();
        bool graphActive = ImGui.IsItemActive();
        bool graphLetGo = ImGui.IsItemDeactivated();
        bool graphDoubled = graphActivated && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        bool over = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && ImGui.IsMouseHoveringRect(corner, end);
        _animationPlaces["curves"] = (corner, end);

        draw.AddRectFilled(corner, end, ImGui.GetColorU32(ImGuiCol.FrameBg, 0.5f), 2f);
        draw.PushClipRect(corner, end, true);
        float step = RoundStep((high - low) / MathF.Max(1f, size.Y / 36f));
        uint grid = ImGui.GetColorU32(ImGuiCol.Separator, 0.5f);
        uint label = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        for (float value = MathF.Ceiling(low / step) * step; value <= high; value += step)
        {
            float y = Y(value);
            draw.AddLine(new Vector2(corner.X, y), new Vector2(end.X, y), grid);
            draw.AddText(new Vector2(corner.X + 3f, y - ImGui.GetTextLineHeight()), label, value.ToString("0.###", CultureInfo.InvariantCulture));
        }

        // What is picked being dragged: drawn where letting go puts it, the curves through it.
        int dragSamples = 0;
        float dragValue = 0f;
        if (_curveDrag is { Escaped: false } dragging)
        {
            Vector2 moved = io.MousePos - dragging.From;
            bool along = io.KeyShift && MathF.Abs(moved.X) >= MathF.Abs(moved.Y);
            bool upDown = io.KeyShift && !along;
            dragSamples = upDown ? 0 : window.MoveBy((int)MathF.Round(moved.X / perSample));
            dragValue = along ? 0f : ValueAt(io.MousePos.Y) - ValueAt(dragging.From.Y);
        }

        bool dragged = dragSamples != 0 || dragValue != 0f;
        AnimationClipDocument drawn = dragged && window.Previewed(dragSamples, dragValue) is { } previewed ? previewed : document;
        if (_slopeDrag is { Escaped: false } handled && SlopeAt(handled) is { } handledSlope && window.PreviewedSlope(handled.Mark, handled.Coming, handledSlope) is { } sloped)
        {
            drawn = sloped;
        }

        // The slope a handle dragged gives its key, in its value a second: the pointer's way from the
        // key, kept on the handle's side of it.
        float? SlopeAt(SlopeDrag held)
        {
            if (held.Mark.Curve >= document.Curves.Count || !document.Curves[held.Mark.Curve].Keys.Any(each => each.Time == held.Mark.Time))
            {
                return null;
            }

            CurveKey keyed = document.Curves[held.Mark.Curve].Keys.First(each => each.Time == held.Mark.Time);
            Vector2 way = io.MousePos - new Vector2(X(keyed.Time), Y(keyed.Value));
            float across = held.Coming ? MathF.Min(way.X, -1f) : MathF.Max(way.X, 1f);
            return -way.Y / perValue / (across / perSecond);
        }

        IReadOnlyList<int> shown = window.CurvesShown;
        for (int at = 0; at < shown.Count; at++)
        {
            ClipCurve curve = drawn.Curves[shown[at]];
            uint color = ImGui.ColorConvertFloat4ToU32(CurveTint(curve.Field, at));
            for (float x = 0f; x < size.X; x += 2f)
            {
                float a = axis.Time(corner.X, size.X, corner.X + x);
                float b = axis.Time(corner.X, size.X, corner.X + x + 2f);
                draw.AddLine(new Vector2(corner.X + x, Y(curve.Sample(a))), new Vector2(corner.X + x + 2f, Y(curve.Sample(b))), color, 1.5f);
            }
        }

        // The keys, on the curves as they are, so each is the same control while it is dragged.
        bool pressed = false;
        bool easeMenu = false;
        const float Half = 5f;
        for (int at = 0; at < shown.Count; at++)
        {
            int c = shown[at];
            ClipCurve curve = document.Curves[c];
            Vector4 tint = CurveTint(curve.Field, at);
            for (int k = 0; k < curve.Keys.Count; k++)
            {
                CurveKey key = curve.Keys[k];
                var mark = new SheetMark(MarkKind.Key, c, key.Time);
                bool picked = window.IsPicked(mark);
                float time = picked && dragSamples != 0 ? AnimationSheet.Moved(key.Time, dragSamples, samples) : key.Time;
                Vector2 middle = new(X(time), Y(key.Value + (picked ? dragValue : 0f)));
                if ((middle.X < corner.X - Half || middle.X > end.X + Half || middle.Y < corner.Y - Half || middle.Y > end.Y + Half) && !(picked && _curveDrag is not null))
                {
                    continue;
                }

                ImGui.PushID($"key{c}:{k}");
                ImGui.SetCursorScreenPos(middle - new Vector2(Half, Half));
                ImGui.InvisibleButton("##curve-key", new Vector2(Half * 2f, Half * 2f));
                if (ImGui.IsItemActivated())
                {
                    pressed = true;
                    if (io.KeyCtrl)
                    {
                        window.PickMarks([mark], toggle: true);
                    }
                    else if (!picked)
                    {
                        window.PickMarks([mark], add: io.KeyShift, keepRows: true);
                    }

                    _curveDrag = new CurveDrag(io.MousePos, io.KeyAlt, mark, io.KeyCtrl || io.KeyShift, false);
                }

                if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                {
                    if (!picked)
                    {
                        window.PickMarks([mark], keepRows: true);
                    }

                    easeMenu = true;
                }

                if (ImGui.IsItemActive() && _curveDrag is { Escaped: false } held && Popups.Escaped())
                {
                    _curveDrag = held with { Escaped = true };
                }

                if (ImGui.IsItemDeactivated() && _curveDrag is { } let)
                {
                    if (!let.Escaped && (dragSamples != 0 || dragValue != 0f))
                    {
                        window.MovePicked(dragSamples, let.Copy, dragValue);
                    }
                    else if (!let.Escaped && !let.Added && !dragged)
                    {
                        window.PickMarks([let.Mark], keepRows: true);
                    }

                    _curveDrag = null;
                }

                if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip))
                {
                    Tooltips.Show(FormattableString.Invariant($"{curve.Field} {key.Value:0.###} at {window.Stamp(key.Time)}, {Words.Of(curve.EaseOf(key).ToString())}"));
                }

                // A picked key ringed in white, as its fill alone is lost on a curve of the same blue.
                uint fill = picked ? ImGui.ColorConvertFloat4ToU32(PlayheadColor) : ImGui.ColorConvertFloat4ToU32(tint);
                uint edge = picked ? ImGui.ColorConvertFloat4ToU32(Vector4.One) : ImGui.GetColorU32(ImGuiCol.WindowBg);
                float ring = picked ? 2f : 1f;
                if (curve.EaseOf(key) == KeyEase.Constant)
                {
                    draw.AddRectFilled(middle - new Vector2(Half - 1f, Half - 1f), middle + new Vector2(Half - 1f, Half - 1f), fill);
                    draw.AddRect(middle - new Vector2(Half - 1f, Half - 1f), middle + new Vector2(Half - 1f, Half - 1f), edge, 0f, ring, ImDrawFlags.None);
                }
                else
                {
                    Diamond(draw, middle, Half, fill);
                    draw.AddQuad(middle + new Vector2(0f, -Half), middle + new Vector2(Half, 0f), middle + new Vector2(0f, Half), middle + new Vector2(-Half, 0f), edge, ring);
                }

                _animationPlaces[$"curve-key:{c}:{k}"] = (middle - new Vector2(Half, Half), middle + new Vector2(Half, Half));
                ImGui.PopID();
            }
        }

        // A picked key's handles, on the sides of it its curve is smooth, at the slopes the curve has
        // there as it is drawn.
        const float Reach = 36f;
        for (int at = 0; at < shown.Count && _curveDrag is null; at++)
        {
            int c = shown[at];
            ClipCurve curve = drawn.Curves[c];
            for (int k = 0; k < curve.Keys.Count; k++)
            {
                CurveKey key = curve.Keys[k];
                var mark = new SheetMark(MarkKind.Key, c, key.Time);
                if (!window.IsPicked(mark))
                {
                    continue;
                }

                (float slopeIn, float slopeOut) = curve.SlopesOf(k);
                Vector2 middle = new(X(key.Time), Y(key.Value));
                foreach ((bool coming, float slope, bool smooth) in new[]
                {
                    (true, slopeIn, k > 0 && curve.EaseOf(curve.Keys[k - 1]) == KeyEase.Smooth),
                    (false, slopeOut, k + 1 < curve.Keys.Count && curve.EaseOf(key) == KeyEase.Smooth),
                })
                {
                    if (!smooth)
                    {
                        continue;
                    }

                    Vector2 way = Vector2.Normalize(new Vector2(perSecond, -slope * perValue)) * (coming ? -Reach : Reach);
                    Vector2 handle = middle + way;
                    bool held = _slopeDrag is { } turning && turning.Mark == mark && turning.Coming == coming;
                    uint color = ImGui.ColorConvertFloat4ToU32(held ? PlayheadColor : CurveTint(curve.Field, at));
                    draw.AddLine(middle, handle, color, 1f);
                    draw.AddCircleFilled(handle, 3.5f, color);
                    string side = coming ? "in" : "out";
                    ImGui.PushID($"slope{c}:{k}:{side}");
                    ImGui.SetCursorScreenPos(handle - new Vector2(Half, Half));
                    ImGui.InvisibleButton("##slope", new Vector2(Half * 2f, Half * 2f));
                    if (ImGui.IsItemActivated())
                    {
                        pressed = true;
                        _slopeDrag = new SlopeDrag(io.MousePos, mark, coming, false);
                    }

                    if (ImGui.IsItemActive() && _slopeDrag is { Escaped: false } going && Popups.Escaped())
                    {
                        _slopeDrag = going with { Escaped = true };
                    }

                    if (ImGui.IsItemDeactivated() && _slopeDrag is { } let)
                    {
                        if (!let.Escaped && Vector2.Distance(let.From, io.MousePos) >= 3f && SlopeAt(let) is { } set)
                        {
                            window.SetSlope(let.Mark, let.Coming, set);
                        }

                        _slopeDrag = null;
                    }

                    _animationPlaces[$"slope-{side}:{c}:{k}"] = (handle - new Vector2(Half, Half), handle + new Vector2(Half, Half));
                    ImGui.PopID();
                }
            }
        }

        // A rectangle dragged from where there is no key picks the keys it covers; a click there picks
        // nothing, but with Ctrl or Shift; a double-click keys the curve nearest it there.
        if (graphActivated && !pressed)
        {
            float time = axis.Time(corner.X, size.X, io.MousePos.X);
            if (graphDoubled)
            {
                int nearest = shown.OrderBy(c => MathF.Abs(Y(document.Curves[c].Sample(time)) - io.MousePos.Y)).FirstOrDefault(-1);
                if (nearest >= 0 && MathF.Abs(Y(document.Curves[nearest].Sample(time)) - io.MousePos.Y) <= 10f)
                {
                    window.KeyCurve(nearest, time);
                }
            }
            else
            {
                _curveBox = io.MousePos;
            }
        }

        if (_curveBox is { } from && graphActive)
        {
            draw.AddRectFilled(Vector2.Min(from, io.MousePos), Vector2.Max(from, io.MousePos), ImGui.GetColorU32(ImGuiCol.DragDropTarget, 0.15f));
            draw.AddRect(Vector2.Min(from, io.MousePos), Vector2.Max(from, io.MousePos), ImGui.GetColorU32(ImGuiCol.DragDropTarget, 0.85f));
        }

        if (_curveBox is { } started && graphLetGo)
        {
            _curveBox = null;
            bool add = io.KeyCtrl || io.KeyShift;
            (Vector2 boxMin, Vector2 boxMax) = (Vector2.Min(started, io.MousePos), Vector2.Max(started, io.MousePos));
            List<SheetMark> covered = Vector2.Distance(started, io.MousePos) < 3f ? [] :
                [.. shown.SelectMany(c => document.Curves[c].Keys.Select(key => (Mark: new SheetMark(MarkKind.Key, c, key.Time), At: new Vector2(X(key.Time), Y(key.Value)))))
                    .Where(each => each.At.X >= boxMin.X - Half && each.At.X <= boxMax.X + Half && each.At.Y >= boxMin.Y - Half && each.At.Y <= boxMax.Y + Half)
                    .Select(each => each.Mark)];
            if (covered.Count > 0 || !add)
            {
                window.PickMarks(covered, add: add, keepRows: true);
            }
        }

        // The playhead over the graph.
        float head = X(window.Timeline.Time);
        if (head >= corner.X - 1f && head <= end.X + 1f)
        {
            draw.AddLine(new Vector2(head, corner.Y), new Vector2(head, end.Y), ImGui.ColorConvertFloat4ToU32(PlayheadColor), 2f);
        }

        draw.PopClipRect();

        // The wheel zooms the values, the middle button pans them.
        if (over && io.MouseWheel != 0f && !io.KeyCtrl && !io.KeyShift)
        {
            window.ZoomValues(ValueAt(io.MousePos.Y), MathF.Pow(1.2f, io.MouseWheel));
        }

        if (over && ImGui.IsMouseDragging(ImGuiMouseButton.Middle, 0f))
        {
            window.PanValues(io.MouseDelta.Y / (size.Y - 12f) * (high - low));
        }

        if (easeMenu)
        {
            ImGui.OpenPopup("##key-ease");
        }

        DrawEaseMenu(window);
    }

    /// <summary>
    /// How the keys picked go on, as a right-click on a key's menu says it - Smooth, Linear or
    /// Constant, the one they all go on as ticked - how their slopes are set, and Delete.
    /// </summary>
    private void DrawEaseMenu(AnimationWindowViewModel window)
    {
        if (!ImGui.BeginPopup("##key-ease"))
        {
            return;
        }

        DrawEaseItems(window);
        ImGui.Separator();
        DrawTangentItems(window);
        ImGui.Separator();
        if (Buttons.MenuItem("Delete", "Del", false, window.Marks.Count > 0))
        {
            window.RemovePicked();
        }

        Placed(_animationPlaces, "ease:delete");
        ImGui.EndPopup();
    }

    /// <summary>Auto, Flat, Free and Broken for the keys picked's slopes, the one they all have as ticked.</summary>
    private void DrawTangentItems(AnimationWindowViewModel window)
    {
        KeyTangent? now = window.PickedTangent;
        bool keys = window.Marks.Any(mark => mark.Kind == MarkKind.Key);
        foreach (KeyTangent tangent in Enum.GetValues<KeyTangent>())
        {
            if (Buttons.MenuItem(tangent.ToString(), null, now == tangent, keys))
            {
                window.SetTangent(tangent);
            }

            Placed(_animationPlaces, $"tangent:{tangent.ToString().ToLowerInvariant()}");
        }
    }

    /// <summary>Smooth, Linear and Constant for the keys picked, the one they all go on as ticked.</summary>
    private void DrawEaseItems(AnimationWindowViewModel window)
    {
        KeyEase? now = window.PickedEase;
        bool keys = window.Marks.Any(mark => mark.Kind is MarkKind.Key or MarkKind.Orientation);
        foreach (KeyEase ease in new[] { KeyEase.Smooth, KeyEase.Linear, KeyEase.Constant })
        {
            if (Buttons.MenuItem(ease.ToString(), null, now == ease, keys))
            {
                window.SetEase(ease);
            }

            Placed(_animationPlaces, $"ease:{KeyEases.NameOf(ease)}");
        }
    }

    /// <summary>
    /// The color a curve is drawn in, in the Curves view: a color's red, green, blue and alpha, and a
    /// pair's x and y, in their own; any other by its place among those drawn.
    /// </summary>
    private static Vector4 CurveTint(string field, int at)
    {
        string part = field[(field.LastIndexOf('.') + 1)..];
        Vector4[] others = [CurveColor, EventColor, SyncColor, ClipColor, new Vector4(0.78f, 0.55f, 0.95f, 1f)];
        return part switch
        {
            "r" or "x" => new Vector4(0.93f, 0.36f, 0.36f, 1f),
            "g" or "y" => new Vector4(0.45f, 0.82f, 0.45f, 1f),
            "b" or "z" => new Vector4(0.42f, 0.62f, 1f, 1f),
            "a" or "w" => new Vector4(0.78f, 0.78f, 0.78f, 1f),
            _ => others[at % others.Length],
        };
    }

    /// <summary>The round step - 1, 2 or 5 of a power of ten - at least as big as <paramref name="least"/>, which the Curves view's lines are drawn at.</summary>
    internal static float RoundStep(float least)
    {
        if (!(least > 0f) || !float.IsFinite(least))
        {
            return 1f;
        }

        float power = MathF.Pow(10f, MathF.Floor(MathF.Log10(least)));
        foreach (float each in new[] { 1f, 2f, 5f, 10f })
        {
            if (each * power >= least)
            {
                return each * power;
            }
        }

        return 10f * power;
    }

    /// <summary>How far a row's things reach either side of their times as drawn: a frame's picture to its right, a mark about it.</summary>
    private static (float Before, float After) SheetReach(SheetRow row, float height, float perSample)
    {
        if (row.Kind == SheetRowKind.Sprite && SheetPicture(height, perSample) is float picture)
        {
            return (0f, picture + 1f);
        }

        float half = SheetMarkSize(row, height) / 2f;
        return (half, half);
    }

    /// <summary>How big a frame's picture is drawn on a row this tall, its samples this far apart; null where there is no room for one.</summary>
    private static float? SheetPicture(float height, float perSample)
    {
        float picture = MathF.Min(height - 6f, perSample - 3f);
        return picture >= 14f ? picture : null;
    }

    /// <summary>How big a row's marks are: a key's diamond, a frame's where it has no picture, an event's or a marker's square.</summary>
    private static float SheetMarkSize(SheetRow row, float height) => row.Kind switch
    {
        SheetRowKind.Events or SheetRowKind.Sync => height - 6f,
        SheetRowKind.Sprite => 10f,
        _ => MathF.Round(height * 0.55f),
    };

    /// <summary>
    /// A row's name, in the column left of its lane: picked by a click, with Ctrl added or taken out;
    /// its fold; and, for a curve's row, its value at the playhead to drag or type, or a color's
    /// swatch to pick, which keys it there. A row of an element the Animator does not move is faint.
    /// </summary>
    /// <returns>Whether it was right-clicked, for its menu.</returns>
    private bool DrawSheetName(AnimationWindowViewModel window, SheetRow row, float x, float column, float y0, float y1, bool faint)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        float font = ImGui.GetFontSize();
        float textY = y0 + MathF.Round((y1 - y0 - ImGui.GetTextLineHeight()) / 2f);
        float end = x + column - 8f;
        if (window.IsPicked(row))
        {
            draw.AddRectFilled(new Vector2(x, y0 + 1f), new Vector2(end, y1 - 1f), ImGui.GetColorU32(ImGuiCol.Header), 2f);
        }

        float at = x + 2f + (row.Depth * font);
        if (row.Foldable)
        {
            ImGui.SetCursorScreenPos(new Vector2(at, y0));
            if (ImGui.InvisibleButton("##fold", new Vector2(font, y1 - y0)))
            {
                window.Fold(row);
            }

            Placed(_animationPlaces, $"fold:{row.Key}");
            draw.AddText(new Vector2(at, textY), ImGui.GetColorU32(ImGuiCol.TextDisabled), row.Folded ? Icons.CaretRight : Icons.CaretDown);
        }

        at += font;
        bool color = row.Property is { IsColor: true } property && row.Curves.Count == property.Fields.Count;
        float box = row.IsCurve || row.IsAngle ? MathF.Round(font * 4.5f) : color ? ImGui.GetFrameHeight() * 1.6f : 0f;
        float named = box > 0f ? end - box - 4f : end;
        ImGui.SetCursorScreenPos(new Vector2(at, y0));
        ImGui.InvisibleButton("##name", new Vector2(MathF.Max(1f, named - at), y1 - y0));
        if (ImGui.IsItemClicked())
        {
            window.PickRow(row, toggle: io.KeyCtrl);
        }

        bool menu = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        if (menu)
        {
            _dopeMenu = (row.Key, null);
        }

        Placed(_animationPlaces, $"name:{row.Key}");
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip))
        {
            Tooltips.Show(SheetTip(window, row, faint));
        }

        string icon = row.Kind switch
        {
            SheetRowKind.Summary => Icons.SelectionAll,
            SheetRowKind.Sprite => Icons.ImageSquare,
            SheetRowKind.Events => Icons.Lightning,
            SheetRowKind.Sync => Icons.FlagPennant,
            SheetRowKind.Element => Icons.Square,
            SheetRowKind.Property when row.Orientations.Count > 0 => Icons.Sphere,
            SheetRowKind.Property => Icons.ChartLine,
            _ => string.Empty,
        };
        Vector4 tint = row.Kind switch
        {
            SheetRowKind.Events => EventColor,
            SheetRowKind.Sync => SyncColor,
            SheetRowKind.Property => CurveColor,
            _ => ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled],
        };
        draw.PushClipRect(new Vector2(at, y0), new Vector2(named, y1), true);
        float written = at;
        if (icon.Length > 0)
        {
            draw.AddText(new Vector2(at, textY), ImGui.ColorConvertFloat4ToU32(tint with { W = tint.W * (faint ? 0.45f : 1f) }), icon);
            written += ImGui.CalcTextSize(icon).X + ImGui.GetStyle().ItemInnerSpacing.X;
        }

        draw.AddText(new Vector2(written, textY), ImGui.GetColorU32(ImGuiCol.Text, faint ? 0.45f : 1f), row.Label);
        draw.PopClipRect();
        if (box > 0f)
        {
            ImGui.SetCursorScreenPos(new Vector2(end - box, y0 + MathF.Round((y1 - y0 - ImGui.GetFrameHeight()) / 2f)));
            DrawSheetValue(window, row, box, color);
        }

        return menu;
    }

    /// <summary>What resting on a row's name says: what it animates, and how.</summary>
    private static string SheetTip(AnimationWindowViewModel window, SheetRow row, bool faint)
    {
        string tip = row.Kind switch
        {
            SheetRowKind.Summary => "Every key of the clip: a diamond picks everything at its time",
            SheetRowKind.Sprite => "The Sprite's Image: the image or slice each frame shows, from its key until the next",
            SheetRowKind.Events => "What the game's code is told as the clip plays past each",
            SheetRowKind.Sync => "Sync markers, which line this clip up with another as they fade",
            SheetRowKind.Element => row.Path.Length == 0 ? $"What the clip moves of {row.Label}, the Animator's own" : $"What the clip moves of {row.Path}, under the Animator",
            SheetRowKind.Property when row.Orientations.Count > 0 => "Transform.rotation, keyed as quaternions: each key goes to the next the shortest way",
            SheetRowKind.Part when row.IsAngle => $"The angle about {row.Label.ToUpperInvariant()} of the rotation at the playhead: typed or dragged, the rotation is keyed there",
            _ when window.Document is { } document && row.Curves.Count > 0 && row.Curves[0] < document.Curves.Count =>
                $"{string.Join(", ", row.Curves.Where(at => at < document.Curves.Count).Select(at => document.Curves[at].Field))}, written by the clip as it plays; its value at the playhead beside it",
            _ => row.Label,
        };
        return faint ? $"{tip}. Nothing under the Animator is called {row.Path}, so these keys write nothing" : tip;
    }

    /// <summary>A curve's value at the playhead, dragged or typed, or a color's four, picked: keyed at the playhead as it changes.</summary>
    private void DrawSheetValue(AnimationWindowViewModel window, SheetRow row, float box, bool color)
    {
        if (color)
        {
            // A material's color is keyed linear and may hold light past 1, as the material does; shown
            // and picked as a screen shows a color, as a sprite's is keyed.
            bool linear = row.Property?.Component == MaterialAnimation.Component;
            bool alpha = row.Curves.Count == 4;
            float Shown(int at) => linear && at < 3 ? (float)ColorSpace.ToSrgb(window.ValueOf(row.Curves[at])) : window.ValueOf(row.Curves[at]);
            float Kept(float channel) => linear ? (float)ColorSpace.ToLinear(channel) : channel;
            var value = new Vector4(Shown(0), Shown(1), Shown(2), alpha ? Shown(3) : 1f);
            ImGuiColorEditFlags flags = ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel
                | (alpha ? ImGuiColorEditFlags.AlphaBar | ImGuiColorEditFlags.AlphaPreviewHalf : ImGuiColorEditFlags.NoAlpha);
            if (ImGui.ColorEdit4("##color", ref value, linear ? flags | ImGuiColorEditFlags.HDR : flags))
            {
                List<(int Curve, float Value)> keyed = [(row.Curves[0], Kept(value.X)), (row.Curves[1], Kept(value.Y)), (row.Curves[2], Kept(value.Z))];
                if (alpha)
                {
                    keyed.Add((row.Curves[3], value.W));
                }

                window.SetValues(keyed);
            }

            Placed(_animationPlaces, $"value:{row.Key}");
            Tooltips.ForItem(alpha ? "Its color at the playhead: picked, its four parts are keyed there" : "Its color at the playhead: picked, its three parts are keyed there");
            return;
        }

        if (row.IsAngle)
        {
            float angle = window.AngleOf(row);
            ImGui.SetNextItemWidth(box);
            if (Drags.Float("##value", ref angle, 0.5f, 0f, 0f, "%.2f"))
            {
                window.SetAngle(row, angle);
            }

            Placed(_animationPlaces, $"value:{row.Key}");
            Tooltips.ForItem("Its angle at the playhead, in degrees: dragged or typed, the rotation is keyed there");
            return;
        }

        float number = window.ValueOf(row.Curves[0]);
        ImGui.SetNextItemWidth(box);
        if (Drags.Float("##value", ref number, MathF.Max(0.01f, MathF.Abs(number) * 0.01f), 0f, 0f, "%.2f"))
        {
            window.SetValues([(row.Curves[0], number)]);
        }

        Placed(_animationPlaces, $"value:{row.Key}");
        Tooltips.ForItem("Its value at the playhead: dragged or typed, it is keyed there");
    }

    /// <summary>
    /// One thing a lane draws: what it is and its number among them, its time, what it picks, its place in
    /// its list, and whether it is keys that hold their values.
    /// </summary>
    private readonly record struct SheetItem(string Of, int Number, float Time, IReadOnlyList<SheetMark> Marks, int Index, bool Held = false)
    {
        /// <summary>Where the tests find it, <c>frame:2</c>, <c>mark:curve:3:12</c>: made only for what is drawn.</summary>
        public string Place => $"{Of}:{Number}";
    }

    /// <summary>
    /// What a row's lane has: a diamond for each time its keys are at - every key's, an element's, a
    /// property's or a part's - a frame's picture or diamond, an event's mark, a marker's flag and
    /// name; each picked and dragged as <see cref="SheetPress"/> says, what moves drawn where it
    /// lands, what it would replace faded.
    /// </summary>
    /// <returns>Whether one was pressed.</returns>
    private bool DrawSheetLane(AnimationWindowViewModel window, IReadOnlyList<SheetRow> rows, int r, float lanesX, float width, (float Top, float Bottom) span, TimeAxis axis, int drag, IReadOnlySet<SheetMark> replaced, bool faint)
    {
        SheetRow row = rows[r];
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        // As they are now: a drag let go of below changes the clip before the rest are drawn.
        AnimationClipDocument? document = window.Document;
        float samples = window.Samples;
        float perSample = MathF.Max(width / axis.Length / samples, 1e-3f);
        float height = span.Bottom - span.Top;
        IReadOnlyList<ClipFrame> frames = window.Frames;
        float middle = (span.Top + span.Bottom) / 2f;
        float size = SheetMarkSize(row, height);
        float? picture = row.Kind == SheetRowKind.Sprite ? SheetPicture(height, perSample) : null;
        string keys = $"mark:{row.Key}";
        List<SheetItem> items = row.Kind switch
        {
            SheetRowKind.Sprite => [.. frames.Select((frame, at) => new SheetItem("frame", at, frame.Time, [new SheetMark(MarkKind.Frame, -1, frame.Time)], at))],
            SheetRowKind.Events => [.. (document?.Events ?? []).Select((placed, at) => new SheetItem("event", at, placed.Time, [new SheetMark(MarkKind.Event, -1, placed.Time)], at))],
            SheetRowKind.Sync => [.. (document?.Markers ?? []).Select((marker, at) => new SheetItem("marker", at, marker.Time, [new SheetMark(MarkKind.Marker, -1, marker.Time)], at))],
            _ => [.. window.DiamondsOf(row).Select(diamond => new SheetItem(keys, diamond.Sample, diamond.Time, diamond.Marks, -1, diamond.Held))],
        };

        bool pressed = false;
        foreach (SheetItem item in items)
        {
            bool picked = item.Marks.All(window.IsPicked);
            float time = picked && drag != 0 ? AnimationSheet.Moved(item.Time, drag, samples) : item.Time;
            float shown = (drag != 0 && item.Marks.Any(replaced.Contains) ? 0.3f : 1f) * (faint ? 0.4f : 1f);
            float x = axis.X(lanesX, width, time);
            if ((x < lanesX - (height * 2f) || x > lanesX + width + (height * 2f)) && !(picked && _dopeDrag is not null))
            {
                continue;
            }

            Vector2 min = picture is not null ? new Vector2(x + 1f, span.Top + 3f) : new Vector2(x - (size / 2f), middle - (size / 2f));
            Vector2 extent = picture is float square ? new Vector2(square, square) : new Vector2(size, size);
            ImGui.PushID(item.Place);
            pressed |= SheetPress(window, rows, r, item.Time, item.Marks, min, extent, perSample);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip))
            {
                Tooltips.Show(SheetItemTip(window, row, item));
            }

            uint edge = picked ? ImGui.GetColorU32(ImGuiCol.Text) : ImGui.GetColorU32(ImGuiCol.Border, shown);
            Vector2 center = min + (extent / 2f);
            switch (row.Kind)
            {
                case SheetRowKind.Sprite when picture is not null && frames[item.Index] is var frame && window.ImageOf(frame) is var image
                    && _animationTextures.TryGetValue(image, out uint texture) && window.PictureOf(image) is { } source && window.PartOf(frame) is (var u0, var v0, var u1, var v1):
                    draw.AddRectFilled(min, min + extent, ImGui.GetColorU32(ImGuiCol.WindowBg, shown), 2f);
                    (Vector2 fitFrom, Vector2 fitTo) = Fitted(min, extent, (u1 - u0) * source.SourceWidth, (v1 - v0) * source.SourceHeight);
                    draw.AddImage((IntPtr)texture, fitFrom, fitTo, new Vector2(u0, v0), new Vector2(u1, v1), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, shown)));
                    draw.AddRect(min, min + extent, edge, 2f, picked ? 2f : 1f, ImDrawFlags.None);
                    break;
                case SheetRowKind.Sprite:
                    Diamond(draw, center, extent.X / 2f, picked ? ImGui.ColorConvertFloat4ToU32(PlayheadColor) : ImGui.ColorConvertFloat4ToU32(ClipColor with { W = ClipColor.W * shown }));
                    break;
                case SheetRowKind.Events:
                    uint amber = ImGui.ColorConvertFloat4ToU32(EventColor with { W = shown });
                    draw.AddRectFilled(min, min + extent, ImGui.ColorConvertFloat4ToU32(new Vector4(0.29f, 0.24f, 0.09f, shown)), 3f);
                    draw.AddRect(min, min + extent, picked ? ImGui.GetColorU32(ImGuiCol.Text) : amber, 3f, picked ? 2f : 1f, ImDrawFlags.None);
                    GuiRuntime.DrawTextIcon(draw, Icons.Lightning, center, amber);
                    break;
                case SheetRowKind.Sync:
                    uint blue = ImGui.ColorConvertFloat4ToU32(SyncColor with { W = shown });
                    draw.AddRectFilled(min, min + extent, ImGui.ColorConvertFloat4ToU32(new Vector4(0.11f, 0.17f, 0.27f, shown)), 3f);
                    draw.AddRect(min, min + extent, picked ? ImGui.GetColorU32(ImGuiCol.Text) : ImGui.ColorConvertFloat4ToU32(new Vector4(0.21f, 0.33f, 0.49f, shown)), 3f, picked ? 2f : 1f, ImDrawFlags.None);
                    GuiRuntime.DrawTextIcon(draw, Icons.FlagPennant, center, blue);
                    if (document is not null && item.Index < document.Markers.Count)
                    {
                        draw.AddText(new Vector2(min.X + extent.X + 3f, middle - (ImGui.GetTextLineHeight() / 2f)), ImGui.GetColorU32(ImGuiCol.TextDisabled, shown), document.Markers[item.Index].Name);
                    }

                    break;
                default:
                    // A key's diamond: brighter the fewer rows it stands for, blue picked, a square where
                    // every key it stands for holds its value.
                    float strength = row.Kind is SheetRowKind.Summary or SheetRowKind.Element ? 0.6f : 0.9f;
                    uint fill = picked ? ImGui.ColorConvertFloat4ToU32(PlayheadColor) : ImGui.GetColorU32(ImGuiCol.Text, strength * shown);
                    uint rim = ImGui.GetColorU32(ImGuiCol.WindowBg, 0.8f * shown);
                    if (item.Held)
                    {
                        float side = (extent.X / 2f) - 1f;
                        draw.AddRectFilled(center - new Vector2(side, side), center + new Vector2(side, side), fill);
                        draw.AddRect(center - new Vector2(side, side), center + new Vector2(side, side), rim);
                    }
                    else
                    {
                        Diamond(draw, center, extent.X / 2f, fill);
                        draw.AddQuad(center + new Vector2(0f, -extent.X / 2f), center + new Vector2(extent.X / 2f, 0f), center + new Vector2(0f, extent.X / 2f), center + new Vector2(-extent.X / 2f, 0f), rim, 1f);
                    }

                    break;
            }

            _animationPlaces[item.Place] = (min, min + extent);
            ImGui.PopID();
        }

        return pressed;
    }

    /// <summary>A diamond about a point.</summary>
    private static void Diamond(ImDrawListPtr draw, Vector2 center, float half, uint color) =>
        draw.AddQuadFilled(center + new Vector2(0f, -half), center + new Vector2(half, 0f), center + new Vector2(0f, half), center + new Vector2(-half, 0f), color);

    /// <summary>What resting on a thing on a lane says: what it is and when.</summary>
    private string SheetItemTip(AnimationWindowViewModel window, SheetRow row, SheetItem item)
    {
        string when = window.Stamp(item.Time);
        AnimationClipDocument? document = window.Document;
        switch (row.Kind)
        {
            case SheetRowKind.Sprite when item.Index < window.Frames.Count:
                ClipFrame frame = window.Frames[item.Index];
                string slice = frame.Slice is ulong id && _editor.Project.SheetOf(window.ImageOf(frame)).Slice(id) is { } named ? $": {named.Name}" : string.Empty;
                return $"{System.IO.Path.GetFileNameWithoutExtension(frame.Image)}{slice} at {when}";
            case SheetRowKind.Events when document is not null && item.Index < document.Events.Count:
                return $"{window.Lanes.EventLabel(document.Events[item.Index].Type)} at {when}";
            case SheetRowKind.Sync when document is not null && item.Index < document.Markers.Count:
                return $"{document.Markers[item.Index].Name} at {when}";
        }

        if (item.Marks is [{ Kind: MarkKind.Key } only] && document is not null && only.Curve < document.Curves.Count
            && document.Curves[only.Curve].Keys.FirstOrDefault(key => key.Time == only.Time) is var key)
        {
            return FormattableString.Invariant($"{document.Curves[only.Curve].Field} {key.Value:0.###} at {when}");
        }

        if (item.Marks is [{ Kind: MarkKind.Orientation } turn] && document is not null && turn.Curve < document.Orientations.Count
            && document.Orientations[turn.Curve].Keys.Any(key => key.Time == turn.Time))
        {
            Quaternion rotation = document.Orientations[turn.Curve].Keys.First(key => key.Time == turn.Time).Rotation;
            (double x, double y, double z) = EulerAngles.FromQuaternion(rotation.X, rotation.Y, rotation.Z, rotation.W);
            return FormattableString.Invariant($"Rotation {x:0.##}, {y:0.##}, {z:0.##} at {when}");
        }

        return $"{item.Marks.Count} keys at {when}: a click picks them all";
    }

    /// <summary>
    /// One thing on a lane the pointer picks and drags: a key's diamond, a frame, an event or a
    /// marker. A click picks what it stands for alone; Ctrl adds it or takes it out; Shift picks
    /// everything from the last clicked to it, across the rows between; a drag moves what is picked
    /// along on whole samples, or, with Alt, copies it there; Escape lets the drag go.
    /// </summary>
    /// <returns>Whether it was pressed this frame.</returns>
    private bool SheetPress(AnimationWindowViewModel window, IReadOnlyList<SheetRow> rows, int row, float time, IReadOnlyList<SheetMark> marks, Vector2 min, Vector2 size, float perSample)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton("##mark", size);
        bool pressed = ImGui.IsItemActivated();
        if (pressed)
        {
            bool picked = marks.All(window.IsPicked);
            if (io.KeyCtrl)
            {
                window.PickMarks(marks, toggle: true);
            }
            else if (io.KeyShift && _dopeAnchor is { } anchor && anchor.Row < rows.Count)
            {
                int from = Math.Min(anchor.Row, row);
                window.PickBetween(rows.Skip(from).Take(Math.Max(anchor.Row, row) - from + 1), anchor.Time, time, add: true);
            }
            else if (!picked)
            {
                window.PickMarks(marks);
            }

            if (!io.KeyShift)
            {
                _dopeAnchor = (row, time);
            }

            _dopeDrag = new DopeDrag(io.MousePos.X, io.KeyAlt, marks, io.KeyCtrl || io.KeyShift, false);
        }

        if (ImGui.IsItemActive() && _dopeDrag is { Escaped: false } held && Popups.Escaped())
        {
            _dopeDrag = held with { Escaped = true };
        }

        if (ImGui.IsItemDeactivated() && _dopeDrag is { } drag)
        {
            int by = (int)MathF.Round((io.MousePos.X - drag.FromX) / perSample);
            if (!drag.Escaped && by != 0)
            {
                window.MovePicked(by, drag.Copy);
            }
            else if (!drag.Escaped && !drag.Added)
            {
                window.PickMarks(drag.Marks);
            }

            _dopeDrag = null;
        }

        return pressed;
    }

    /// <summary>
    /// The menus a right-click opens: on a name, Add Key at the playhead and Remove Property; on a
    /// lane, Add Key where it was clicked, and Delete, Copy and Paste for what is picked.
    /// </summary>
    private void DrawSheetMenus(AnimationWindowViewModel window, IReadOnlyList<SheetRow> rows)
    {
        SheetRow? row = _dopeMenu is { } menu ? rows.FirstOrDefault(each => each.Key == menu.Row) : null;
        if (ImGui.BeginPopup("##row-menu"))
        {
            if (row is not null)
            {
                if (Buttons.MenuItem("Add Key", "K", false, row.Keyable))
                {
                    window.KeyRow(row, window.Timeline.Time);
                }

                Placed(_animationPlaces, "menu:add-key");
                if (row.Kind is SheetRowKind.Element or SheetRowKind.Property or SheetRowKind.Part)
                {
                    if (Buttons.MenuItem("Remove Property"))
                    {
                        window.RemoveRow(row);
                    }

                    Placed(_animationPlaces, "menu:remove-property");
                }

                if (window.RotationOf(row) is { } keying)
                {
                    ImGui.Separator();
                    if (Buttons.MenuItem("Euler Angles", null, keying == RotationKeying.EulerAngles))
                    {
                        window.KeyRotationAs(row, RotationKeying.EulerAngles);
                    }

                    Placed(_animationPlaces, "menu:euler-angles");
                    if (Buttons.MenuItem("Quaternion", null, keying == RotationKeying.Quaternion))
                    {
                        window.KeyRotationAs(row, RotationKeying.Quaternion);
                    }

                    Placed(_animationPlaces, "menu:quaternion");
                }
            }

            ImGui.EndPopup();
        }

        if (ImGui.BeginPopup("##lane-menu"))
        {
            if (row is not null && _dopeMenu is { At: float at })
            {
                if (Buttons.MenuItem("Add Key", null, false, row.Keyable))
                {
                    window.KeyRow(row, at);
                }

                Placed(_animationPlaces, "menu:lane-add-key");
            }

            if (Buttons.MenuItem("Delete", "Del", false, window.Marks.Count > 0))
            {
                window.RemovePicked();
            }

            Placed(_animationPlaces, "menu:delete");
            if (Buttons.MenuItem("Copy", "Ctrl+C", false, window.Marks.Count > 0))
            {
                window.CopyPicked();
            }

            Placed(_animationPlaces, "menu:copy");
            if (Buttons.MenuItem("Paste", "Ctrl+V", false, window.CanPaste))
            {
                window.Paste();
            }

            Placed(_animationPlaces, "menu:paste");
            if (window.Marks.Any(mark => mark.Kind is MarkKind.Key or MarkKind.Orientation))
            {
                ImGui.Separator();
                DrawEaseItems(window);
            }

            if (window.Marks.Any(mark => mark.Kind == MarkKind.Key))
            {
                ImGui.Separator();
                DrawTangentItems(window);
            }

            ImGui.EndPopup();
        }
    }

    /// <summary>
    /// The dopesheet's keys, while the window has the keyboard or the pointer: Delete takes out what
    /// is picked, Ctrl+C and Ctrl+V copy and paste it at the playhead, Ctrl+A picks everything, K keys
    /// the rows picked or every curve, comma and full stop step a frame and with Alt to the next key,
    /// Home and End go to the start and the last frame, Space plays, F fits what is picked, Escape
    /// picks nothing.
    /// </summary>
    private void SheetKeys(AnimationWindowViewModel window, IReadOnlyList<SheetRow> rows)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        if (ImGui.IsKeyPressed(ImGuiKey.Delete, false) || ImGui.IsKeyPressed(ImGuiKey.Backspace, false))
        {
            window.RemovePicked();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.C))
        {
            window.CopyPicked();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.V))
        {
            window.Paste();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.A) && rows.Count > 0)
        {
            window.PickMarks(window.MarksOf(rows[0]));
        }
        else if (!io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.K, false))
        {
            window.KeyPicked();
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Comma))
        {
            if (io.KeyAlt)
            {
                window.StepKey(-1);
            }
            else
            {
                window.StepFrame(-1);
            }
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Period))
        {
            if (io.KeyAlt)
            {
                window.StepKey(1);
            }
            else
            {
                window.StepFrame(1);
            }
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Home, false))
        {
            window.Timeline.ToStart();
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.End, false))
        {
            window.ToEnd();
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Space, false))
        {
            window.Timeline.TogglePlay();
        }
        else if (!io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.F, false))
        {
            window.FitPicked();
        }
        else if (_dopeDrag is null && _dopeBox is null && _curveDrag is null && _curveBox is null && _slopeDrag is null && Popups.Escaped())
        {
            window.PickNone();
        }
    }

    /// <summary>Where a picture <paramref name="width"/> by <paramref name="height"/> goes inside a square, kept in its proportions, in its middle.</summary>
    private static (Vector2 From, Vector2 To) Fitted(Vector2 min, Vector2 size, float width, float height)
    {
        if (!(width > 0f) || !(height > 0f))
        {
            return (min, min + size);
        }

        float scale = MathF.Min(size.X / width, size.Y / height);
        Vector2 drawn = new(width * scale, height * scale);
        Vector2 from = min + ((size - drawn) / 2f);
        return (from, from + drawn);
    }

    /// <summary>
    /// Gives each image the picked clip's frames show its paint texture, from <see cref="AnimationTextures"/>
    /// on, once for each picture: drawn as squares where its Filter Mode is Point.
    /// </summary>
    private void UploadAnimationPictures(AnimationWindowViewModel window)
    {
        IReadOnlyList<string> images = window.Images;
        for (int at = 0; at < images.Count; at++)
        {
            string image = images[at];
            uint texture = AnimationTextures + (uint)at;
            if (window.PictureOf(image) is not { } picture)
            {
                _animationTextures.Remove(image);
                continue;
            }

            if (_animationUploaded.TryGetValue(texture, out SourcePicture? shown) && ReferenceEquals(shown, picture) && _animationTextures.TryGetValue(image, out uint kept) && kept == texture)
            {
                continue;
            }

            foreach (string other in _animationTextures.Where(pair => pair.Value == texture).Select(pair => pair.Key).ToList())
            {
                _animationTextures.Remove(other);
            }

            bool point = _editor.Project.Database.SettingsOf(image).Filter == ImportFilter.Point;
            Action<uint, uint, uint, byte[]>? upload = point ? UploadNearestTexture ?? UploadTexture : UploadTexture;
            try
            {
                upload?.Invoke(texture, picture.Width, picture.Height, picture.Pixels);
                if (upload is not null)
                {
                    _animationUploaded[texture] = picture;
                    _animationTextures[image] = texture;
                }
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "animation", $"{image} could not be shown: {refused.Message}");
            }
        }
    }

    /// <summary>
    /// What the Project panel is dragging as frames: images and slices together, or one slice or image;
    /// null for anything else.
    /// </summary>
    private List<DraggedFrame>? DraggedAsFrames =>
        DraggedFrames ?? (DraggedSlice is var (sliced, slice) ? [new DraggedFrame(sliced, slice)]
            : DraggedImage is { } image ? [new DraggedFrame(image, null)]
            : null);
}
