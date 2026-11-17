using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The Animator panel: an animator's states and the one playing, and its parameters.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>Where each item of the Animator panel was drawn on the last frame, by what it is: for the tests.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _animatorPlaces = new(StringComparer.Ordinal);

    /// <summary>Where an item of the Animator panel was drawn on the last frame: <c>state:2</c>, <c>layer:0</c>, <c>add-state</c>, <c>state-up:2</c>.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfAnimatorItem(string key) =>
        _animatorPlaces.TryGetValue(key, out (Vector2 Min, Vector2 Max) place) ? place : null;

    private void AnimatorPlace(string key) => _animatorPlaces[key] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    /// <summary>The state being dragged within the Animator panel's list, by its place; null while none is.</summary>
    private int? _draggingState;

    /// <summary>A state let go of on another row this frame, moved there once the rows are drawn: never a list changed while it is drawn.</summary>
    private (int From, int To)? _droppedState;

    /// <summary>What a state dragged within the Animator panel's list is called to Dear ImGui.</summary>
    private const string StatePayload = "ABYSS_STATE";

    /// <summary>
    /// The Animator panel: the controller it follows, its layers along the top, and the layer shown's
    /// states in order, the first whose condition holds playing — each a row of its grip, a dot lit
    /// while its condition holds, its name, the clip it plays, its condition, and how much of what is
    /// drawn it is while the game plays. A row is picked for the Inspector, dragged to another place,
    /// and offers Duplicate, Move Up, Move Down and Delete from a right click; + State adds one at the
    /// end. A state under one that always holds is never reached, and is grayed, saying why.
    /// </summary>
    private unsafe void DrawAnimator()
    {
        AnimatorViewModel animator = _editor.Animator;
        _animatorPlaces.Clear();

        if (!IsOpen(Animator))
        {
            return;
        }

        if (_logsDock != 0)
        {
            ImGui.SetNextWindowDockID(_logsDock, ImGuiCond.FirstUseEver);
        }

        if (!BeginPanel(Animator))
        {
            ImGui.End();
            return;
        }

        animator.Listen();
        animator.Advance();

        // A drag of a state let go of anywhere but on its list is over.
        if (ImGui.GetDragDropPayload().NativePtr == null)
        {
            _draggingState = null;
        }

        if (animator.Path is not { } path)
        {
            ImGui.PushTextWrapPos(0f);
            Dim("Pick an entity whose Animator names a controller in the hierarchy, or an animator controller in the Project panel, to edit what it plays.");
            ImGui.PopTextWrapPos();
            ImGui.End();
            return;
        }

        // What it follows: the controller, and the animator shown live.
        ImGui.PushStyleColor(ImGuiCol.Text, ControllerColor);
        ImGui.TextUnformatted(Icons.PersonSimpleRun);
        ImGui.PopStyleColor();
        ImGui.SameLine();
        ImGui.TextUnformatted(System.IO.Path.GetFileNameWithoutExtension(path));
        AnimatorPlace("controller");
        Tooltips.ForItem(path);
        if (animator.Entity != 0)
        {
            ImGui.SameLine();
            Dim(_editor.Play.IsPlaying ? $"on {animator.EntityName}, as the game plays" : $"on {animator.EntityName}, lit while the game plays");
        }

        if (animator.Problem is { } problem || animator.Document is not { } document)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(animator.Problem ?? string.Empty);
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
            ImGui.End();
            return;
        }

        // Its layers along the top, the one shown lit; a click shows it, and picks it for the Inspector.
        Vector4 lit = *ImGui.GetStyleColorVec4(ImGuiCol.HeaderActive);
        Vector4 text = *ImGui.GetStyleColorVec4(ImGuiCol.Text);
        for (int at = 0; at < document.Layers.Count; at++)
        {
            if (at > 0)
            {
                ImGui.SameLine();
            }

            ControllerLayer each = document.Layers[at];
            string name = each.Name.Length > 0 ? each.Name : "Layer";
            string adds = at > 0 && each.Blending == LayerBlending.Additive ? "  ·  Additive" : string.Empty;
            string laid = animator.Live is { } running && at < running.Count ? $" Laid over now: {Percent(running[at].Weight)}." : string.Empty;
            string tip = at == 0
                ? "The first layer, under every other: its fade, and the fades between its states, in the Inspector"
                : $"Its weight, blending, mask and fades in the Inspector; Move and Delete from a right click.{laid}";
            if (Lit($"{Icons.Stack} {name}{adds}##layer-{at}", at == animator.Layer, lit, text, Vector2.Zero, tip))
            {
                animator.PickLayer(at);
            }

            AnimatorPlace($"layer:{at}");
            if (at > 0 && animator.WhyNot is null && ImGui.BeginPopupContextItem($"##layer-menu-{at}"))
            {
                if (Buttons.MenuItem("Move Left", string.Empty, false, at > 1))
                {
                    animator.MoveLayer(at, at - 1);
                }

                AnimatorPlace($"layer-left:{at}");
                if (Buttons.MenuItem("Move Right", string.Empty, false, at < document.Layers.Count - 1))
                {
                    animator.MoveLayer(at, at + 1);
                }

                AnimatorPlace($"layer-right:{at}");
                ImGui.Separator();
                if (Buttons.MenuItem("Delete"))
                {
                    animator.RemoveLayer(at);
                }

                AnimatorPlace($"layer-delete:{at}");
                ImGui.EndPopup();
            }
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(animator.WhyNot is not null || document.Layers.Count >= 64);
        if (IconButton("add-layer", Icons.Plus, new Vector2(ImGui.GetFrameHeight())))
        {
            animator.AddLayer();
        }

        AnimatorPlace("add-layer");
        Tooltips.ForItem("A layer over the others, moving every bone until its mask is ticked");
        ImGui.EndDisabled();

        // The layer shown as it is now: one added or moved from the tabs above is shown at once.
        if (animator.Shown is not { } layer)
        {
            ImGui.End();
            return;
        }

        LayerRun? live = animator.Live is { } runs && animator.Layer < runs.Count ? runs[animator.Layer] : null;
        Vector2 room = ImGui.GetContentRegionAvail() - new Vector2(0f, ImGui.GetFrameHeightWithSpacing());
        const ImGuiTableFlags table = ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY | ImGuiTableFlags.PadOuterX;
        if (ImGui.BeginTable("##states", 4, table, new Vector2(0f, MathF.Max(room.Y, ImGui.GetFrameHeight() * 3f))))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthStretch, 1.3f);
            ImGui.TableSetupColumn("Plays", ImGuiTableColumnFlags.WidthStretch, 1.3f);
            ImGui.TableSetupColumn("When", ImGuiTableColumnFlags.WidthStretch, 2.6f);
            ImGui.TableSetupColumn("Weight", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("Weight").X + ImGui.GetStyle().CellPadding.X * 2f);
            ImGui.TableHeadersRow();

            // A clip played from code over the list, while it plays.
            if (live is { Action.IsNone: false } over)
            {
                ImGui.TableNextRow(ImGuiTableRowFlags.None, ImGui.GetFrameHeight());
                ImGui.TableSetColumnIndex(0);
                ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
                ImGui.TextUnformatted($"{Icons.Play} From code");
                ImGui.PopStyleColor();
                AnimatorPlace("action");
                Tooltips.ForItem("A clip a game's code played over the list, which takes over again once it is done");
                ImGui.TableSetColumnIndex(1);
                ImGui.TextUnformatted(animator.LiveActions.ElementAtOrDefault(animator.Layer) ?? string.Empty);
                ImGui.TableSetColumnIndex(2);
                Said($"Priority {over.ActionPriority}");
                AnimatorPlace("action-priority");
                Tooltips.ForItem("Another clip played on this layer from code takes its place only at this priority or higher");
                ImGui.TableSetColumnIndex(3);
                ImGui.TextUnformatted(Percent(over.ActionWeight));
            }

            for (int at = 0; at < layer.States.Count; at++)
            {
                DrawStateRow(animator, layer, at, live);
            }

            ImGui.EndTable();
        }

        if (_droppedState is { } dropped)
        {
            _droppedState = null;
            animator.MoveState(dropped.From, dropped.To);
        }

        ImGui.BeginDisabled(animator.WhyNot is not null);
        if (Buttons.Text($"{Icons.Plus} State"))
        {
            animator.AddState();
        }

        AnimatorPlace("add-state");
        Tooltips.ForItem("A state at the end of the list, which plays where no state above it holds");
        ImGui.EndDisabled();
        if (animator.Layer > 0)
        {
            ImGui.SameLine();
            Dim("Where no state holds, this layer lets go, and the layers under it show through.");
            AnimatorPlace("lets-go");
        }

        ImGui.End();
    }

    /// <summary>How much of what is drawn something is, as a row reads it: <c>62%</c>.</summary>
    private static string Percent(float weight) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{MathF.Round(Math.Clamp(weight, 0f, 1f) * 100f):0}%");

    /// <summary>A clip's own name, from its path: <c>Walk</c>; <c>None</c> for none.</summary>
    private static string ClipName(string clip)
    {
        int at = clip.IndexOf('#', StringComparison.Ordinal);
        return clip.Length == 0 ? "None" : at < 0 ? System.IO.Path.GetFileNameWithoutExtension(clip) : clip[(at + 1)..];
    }

    /// <summary>The field a blend space is placed along, by its place, or what says none is yet.</summary>
    private static string AlongName(BlendSpace blend, int axis) =>
        axis < blend.Along.Count && blend.Along[axis].Length > 0 ? blend.Along[axis] : "no field yet";

    /// <summary>
    /// The clips a picker offers, by their paths, under the model each is for — its file's Skeleton,
    /// or its own file, by its name — each model's together, and clip files of their own last: and
    /// the heading each path is under.
    /// </summary>
    private static (string[] Paths, Func<string, string> Group) ClipGroups(IReadOnlyList<ClipChoice> clips)
    {
        const string ClipFiles = "Clip Files";
        var groups = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ClipChoice clip in clips)
        {
            groups[clip.Path] = clip.For.Length > 0 ? System.IO.Path.GetFileNameWithoutExtension(clip.For) : ClipFiles;
        }

        string[] paths = [.. clips
            .OrderBy(clip => groups[clip.Path] == ClipFiles ? 1 : 0)
            .ThenBy(clip => groups[clip.Path], StringComparer.OrdinalIgnoreCase)
            .ThenBy(clip => clip.For == clip.ModelPath ? 0 : 1)
            .ThenBy(clip => clip.Path, StringComparer.OrdinalIgnoreCase)
            .Select(clip => clip.Path)];
        return (paths, path => groups.GetValueOrDefault(path, ClipFiles));
    }

    /// <summary>A clip's path as a state's row and its slot read it: <c>fox › Walk</c>.</summary>
    private static string ClipLabel(string clip)
    {
        int at = clip.IndexOf('#', StringComparison.Ordinal);
        return at < 0 ? System.IO.Path.GetFileNameWithoutExtension(clip) : $"{System.IO.Path.GetFileNameWithoutExtension(clip[..at])} › {clip[(at + 1)..]}";
    }

    /// <summary>One state of the Animator panel's list; see <see cref="DrawAnimator"/>.</summary>
    private unsafe void DrawStateRow(AnimatorViewModel animator, ControllerLayer layer, int at, LayerRun? live)
    {
        ControllerState state = layer.States[at];
        StateRun? run = live is { } shown && at < shown.States.Count ? shown.States[at] : null;
        float row = ImGui.GetFrameHeight();
        ImGui.PushID(at);
        ImGui.TableNextRow(ImGuiTableRowFlags.None, row);
        if (run is { Plays: true })
        {
            ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg1, ImGui.GetColorU32(PlayingRow));
        }

        ImGui.TableSetColumnIndex(0);
        Vector2 start = ImGui.GetCursorScreenPos();
        bool picked = animator.Picked == at && !animator.LayerPicked;
        if (Buttons.Selectable("##state", picked, ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowOverlap, new Vector2(0f, row)))
        {
            animator.PickState(at);
        }

        AnimatorPlace($"state:{at}");
        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (animator.WhyNot is null && ImGui.BeginDragDropSource())
        {
            _draggingState = at;
            ImGui.SetDragDropPayload(StatePayload, IntPtr.Zero, 0);
            ImGui.TextUnformatted($"{Icons.PersonSimpleRun} {state.Name}");
            ImGui.EndDragDropSource();
        }

        if (_draggingState is { } dragged && ImGui.BeginDragDropTarget())
        {
            // A line where it would go: below this one when it comes from above, above it otherwise.
            float line = dragged < at ? max.Y : min.Y;
            ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, line), new Vector2(max.X, line), ImGui.GetColorU32(ImGuiCol.DragDropTarget), 2f);
            if (ImGui.AcceptDragDropPayload(StatePayload).NativePtr != null)
            {
                _droppedState = (dragged, at);
                _draggingState = null;
            }

            ImGui.EndDragDropTarget();
        }

        if (ImGui.BeginPopupContextItem("##state-menu"))
        {
            StateMenu(animator, layer, at);
            ImGui.EndPopup();
        }

        // Over the row: the grip, the dot and the name.
        ConditionMistake? mistake = animator.MistakeOf(state.When, out bool known);
        bool broken = run is { Broken: true } || (known && mistake is not null);
        // Of the list as drawn, which a change made from a row's menu while it is drawn does not touch.
        bool reached = at == 0 || layer.States.Take(at).All(each => each.When.Trim() is not ("" or "true"));
        ImGui.SetCursorScreenPos(start + new Vector2(2f, (row - ImGui.GetTextLineHeight()) / 2f));
        Dim(Icons.DotsSixVertical);
        ImGui.SameLine();
        Vector2 dot = ImGui.GetCursorScreenPos() + new Vector2(4f, ImGui.GetTextLineHeight() / 2f);
        Vector4 lit = broken ? ErrorColor : run is { Holds: true } ? HoldsColor : FaintText * new Vector4(1f, 1f, 1f, 0.5f);
        ImGui.GetWindowDrawList().AddCircleFilled(dot, 3.5f, ImGui.GetColorU32(lit));
        ImGui.Dummy(new Vector2(9f, ImGui.GetTextLineHeight()));
        ImGui.SameLine();
        if (reached)
        {
            ImGui.TextUnformatted(state.Name);
        }
        else
        {
            Dim(state.Name);
            string above = layer.States.Take(at).First(each => each.When.Trim() is "" or "true").Name;
            Tooltips.ForItem($"Never reached: {above}, above it, always holds");
        }

        // What it plays: a clip, or a blend space's clips, with their shares while the game plays.
        ImGui.TableSetColumnIndex(1);
        if (state.Blend is { } space)
        {
            IReadOnlyList<float>? shares = run is { } mixing && mixing.Shares.Count == space.Points.Count ? mixing.Shares : null;
            string mix = shares is null
                ? string.Join(" · ", space.Points.Select(point => ClipName(point.Clip)))
                : string.Join(" · ", space.Points.Select((point, at) => (Name: ClipName(point.Clip), Share: shares[at])).Where(each => each.Share > 0.005f).Select(each => $"{each.Name} {Percent(each.Share)}"));
            ImGui.TextUnformatted($"{(space.OnPlane ? Icons.ChartScatter : Icons.ArrowsHorizontal)} {(mix.Length > 0 ? mix : "no points")}");
            Tooltips.ForItem(space.OnPlane
                ? $"A blend space along {AlongName(space, 0)} and {AlongName(space, 1)}"
                : $"A blend space along {AlongName(space, 0)}");
        }
        else if (state.Clip.Length > 0)
        {
            ImGui.TextUnformatted($"{Icons.FilmStrip} {ClipLabel(state.Clip)}");
        }
        else
        {
            Dim("nothing");
        }

        // When it may play, and how it leaves when not as its condition fails.
        ImGui.TableSetColumnIndex(2);
        string leaving = state.Leaves switch
        {
            Leaving.End => "  · to its end",
            Leaving.After => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"  · at least {state.After:0.##} s"),
            _ => string.Empty,
        };
        if (state.When.Length == 0)
        {
            Dim($"always{leaving}");
        }
        else if (broken)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ErrorColor);
            ImGui.TextUnformatted(state.When);
            ImGui.PopStyleColor();
            Tooltips.ForItem($"Never plays: {mistake?.Message ?? "it reads a field the game does not have"}");
        }
        else
        {
            ImGui.TextUnformatted(state.When);
            if (leaving.Length > 0)
            {
                ImGui.SameLine(0f, 0f);
                Dim(leaving);
            }
        }

        // How much of what is drawn it is, while the game plays.
        ImGui.TableSetColumnIndex(3);
        if (run is { } running && (running.Weight > 0.005f || running.Plays))
        {
            ImGui.TextUnformatted(running.Waits ? "waits" : Percent(running.Weight));
            if (running.Waits)
            {
                Tooltips.ForItem("Another state is wanted, and this one may not be left yet: see its Leaves");
            }

            float across = (max.X - min.X) * Math.Clamp(running.Weight, 0f, 1f);
            ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, max.Y - 1f), new Vector2(min.X + across, max.Y - 1f), ImGui.GetColorU32(ImGuiCol.PlotHistogram), 2f);
        }

        ImGui.PopID();
    }

    /// <summary>What a state offers from its right-click menu and its Inspector's: Duplicate, Move Up, Move Down, Delete.</summary>
    private void StateMenu(AnimatorViewModel animator, ControllerLayer layer, int at, bool inspector = false)
    {
        void Place(string key)
        {
            if (inspector)
            {
                _inspectorPlaces[key] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }
            else
            {
                AnimatorPlace($"{key}:{at}");
            }
        }

        if (Buttons.MenuItem("Duplicate"))
        {
            animator.DuplicateState(at);
        }

        Place("state-duplicate");
        if (Buttons.MenuItem("Move Up", string.Empty, false, at > 0))
        {
            animator.MoveState(at, at - 1);
        }

        Place("state-up");
        if (Buttons.MenuItem("Move Down", string.Empty, false, at < layer.States.Count - 1))
        {
            animator.MoveState(at, at + 1);
        }

        Place("state-down");
        ImGui.Separator();
        if (Buttons.MenuItem("Delete"))
        {
            animator.RemoveState(at);
        }

        Place("state-delete");
    }

    /// <summary>A state's name as it is typed in the Inspector, by the state it is of, until it is given.</summary>
    private (string Key, string Text)? _stateNameDraft;

    /// <summary>Why the last name typed for a state was refused, by the state it is of.</summary>
    private (string Key, string Why)? _stateNameRefused;

    /// <summary>A UI document's class as it is typed in the Inspector, by the document, until it is given.</summary>
    private (string Key, string Text)? _uiClassDraft;

    /// <summary>Why the last class typed for a UI document was refused, by the document.</summary>
    private (string Key, string Why)? _uiClassRefused;

    /// <summary>
    /// A field's name as it is typed in the Inspector — a state's condition, or a field a blend space
    /// is placed along — by the box it is in, until it is given. One box is typed in at a time.
    /// </summary>
    private (string Key, string Text)? _fieldDraft;

    /// <summary>The box to have the keyboard again, a suggestion having been put in, until it has.</summary>
    private string? _refocusBox;

    /// <summary>How many frames the box to have the keyboard again has waited for it.</summary>
    private int _refocusWaited;

    /// <summary>The box whose suggestions were drawn on the last frame, those suggestions, and where each was.</summary>
    private string? _suggestingBox;

    /// <summary>See <see cref="_suggestingBox"/>.</summary>
    private IReadOnlyList<(string Text, string Says)> _suggested = [];

    /// <summary>See <see cref="_suggestingBox"/>.</summary>
    private readonly List<(Vector2 Min, Vector2 Max)> _suggestedPlaces = [];

    /// <summary>The suggestion lit, by its place, which Tab and Enter put in.</summary>
    private int _suggestionLit;

    /// <summary>The text the suggestions were last made for: a change lights the first again.</summary>
    private string _suggestedFor = string.Empty;

    /// <summary>Where the caret is in the box being typed in, in characters: what its suggestions go on from.</summary>
    private static int _typedCaret;

    /// <summary>Up and Down pressed in the box being typed in since its suggestions were last drawn: one back for each Up, on for each Down.</summary>
    private static int _typedMoves;

    /// <summary>The suggestion lit in the box being typed in, which Tab puts in.</summary>
    private static string? _typedLit;

    /// <summary>Where the caret goes, in bytes, as the box has the keyboard again: after a suggestion put in, not the whole text picked.</summary>
    private static int? _typedCaretTo;

    /// <summary>
    /// The box being typed in: Tab puts the suggestion lit in place of the name being typed, Up and
    /// Down are counted for the list to light another, the caret is put back after a suggestion, and
    /// where it is kept.
    /// </summary>
    private static readonly unsafe ImGuiInputTextCallback FieldTyped = data =>
    {
        if (data->EventFlag == ImGuiInputTextFlags.CallbackCompletion && _typedLit is { } lit)
        {
            int caret = data->CursorPos;
            int start = caret;
            while (start > 0 && (char.IsAsciiLetterOrDigit((char)data->Buf[start - 1]) || data->Buf[start - 1] is (byte)'_' or (byte)'.'))
            {
                start--;
            }

            var typed = new ImGuiInputTextCallbackDataPtr(data);
            typed.DeleteChars(start, caret - start);
            typed.InsertChars(start, lit);
        }
        else if (data->EventFlag == ImGuiInputTextFlags.CallbackHistory)
        {
            _typedMoves += data->EventKey == ImGuiKey.UpArrow ? -1 : 1;
        }

        if (_typedCaretTo is { } to)
        {
            int at = Math.Clamp(to, 0, data->BufTextLen);
            data->CursorPos = at;
            data->SelectionStart = at;
            data->SelectionEnd = at;
            _typedCaretTo = null;
        }

        _typedCaret = System.Text.Encoding.UTF8.GetCharCount(new ReadOnlySpan<byte>(data->Buf, data->CursorPos));
        return 0;
    };

    /// <summary>
    /// A box a condition or a field's name is typed in, kept as typed by <paramref name="box"/> until it
    /// is given: by Enter, or by the box let go of. With suggestions under it (<see
    /// cref="FieldSuggestions"/>), Tab or Enter puts the one lit in, and a click on one puts that one
    /// in; either way the box keeps the keyboard, the caret after it.
    /// </summary>
    /// <returns>The text given on this frame, or null; the text the box shows; and whether it is typed in.</returns>
    private (string? Given, string Shown, bool Typing) FieldBox(string box, string id, string hint, string value, float width)
    {
        string text = _fieldDraft is { } draft && draft.Key == box ? draft.Text : value;
        if (_refocusBox == box)
        {
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(width);
        bool enter = ImGui.InputTextWithHint(
            id,
            hint,
            ref text,
            1024,
            ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.CallbackAlways | ImGuiInputTextFlags.CallbackCompletion | ImGuiInputTextFlags.CallbackHistory,
            FieldTyped);
        bool typing = ImGui.IsItemActive();
        bool left = ImGui.IsItemDeactivated();
        if (_refocusBox == box && (typing || ++_refocusWaited > 3))
        {
            _refocusBox = null;
            _refocusWaited = 0;
        }

        if (typing || enter)
        {
            _fieldDraft = (box, text);
        }

        // A suggestion put in: the one lit by Enter, or one clicked, which let go of the box as it was
        // pressed, by where it was drawn.
        string? chosen = null;
        if (_suggestingBox == box && _suggested.Count > 0)
        {
            if (enter)
            {
                chosen = _suggested[Math.Clamp(_suggestionLit, 0, _suggested.Count - 1)].Text;
            }
            else if (left && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                Vector2 mouse = ImGui.GetMousePos();
                int hit = _suggestedPlaces.FindIndex(place => mouse.X >= place.Min.X && mouse.X < place.Max.X && mouse.Y >= place.Min.Y && mouse.Y < place.Max.Y);
                chosen = hit >= 0 && hit < _suggested.Count ? _suggested[hit].Text : null;
            }
        }

        if (chosen is not null && _fieldDraft is { } edited && edited.Key == box)
        {
            int caret = Math.Clamp(_typedCaret, 0, edited.Text.Length);
            int start = caret;
            while (start > 0 && (char.IsAsciiLetterOrDigit(edited.Text[start - 1]) || edited.Text[start - 1] is '_' or '.'))
            {
                start--;
            }

            string put = edited.Text[..start] + chosen + edited.Text[caret..];
            _fieldDraft = (box, put);
            _refocusBox = box;
            _refocusWaited = 0;
            _typedCaretTo = System.Text.Encoding.UTF8.GetByteCount(put.AsSpan(0, start + chosen.Length));
            return (null, put, false);
        }

        if ((enter || ImGui.IsItemDeactivatedAfterEdit()) && _fieldDraft is { } given && given.Key == box)
        {
            _fieldDraft = null;
            return (given.Text, given.Text, false);
        }

        // Let go of as it was, or put back with Escape.
        if (!typing && _refocusBox != box && _fieldDraft is { } stale && stale.Key == box)
        {
            _fieldDraft = null;
            text = value;
        }

        return (null, text, typing);
    }

    /// <summary>
    /// The fields a box being typed in could go on with, in a list over the panel just under the box
    /// <paramref name="under"/> while it is typed in, so nothing under it moves: Up and Down light
    /// another, the one lit saying Tab. The list never takes the keyboard from the box. Each is placed
    /// for the tests as <paramref name="places"/> and its place, <c>suggestion:0</c>.
    /// </summary>
    private void FieldSuggestions(string box, bool typing, string text, IReadOnlyList<(string Text, string Says)> suggestions, string places, (Vector2 Min, Vector2 Max) under)
    {
        if (!typing)
        {
            if (_suggestingBox == box)
            {
                _suggestingBox = null;
                _suggested = [];
                _suggestedPlaces.Clear();
                _typedLit = null;
            }

            return;
        }

        if (_suggestingBox != box || text != _suggestedFor)
        {
            _suggestionLit = 0;
        }

        if (suggestions.Count > 0)
        {
            _suggestionLit = (((_suggestionLit + _typedMoves) % suggestions.Count) + suggestions.Count) % suggestions.Count;
        }

        _typedMoves = 0;
        _suggestingBox = box;
        _suggestedFor = text;
        _suggested = suggestions;
        _suggestedPlaces.Clear();
        _typedLit = suggestions.Count > 0 ? suggestions[_suggestionLit].Text : null;
        if (suggestions.Count == 0)
        {
            return;
        }

        // Over everything, as a tooltip is, so the panel it is over does not come in front of it.
        const ImGuiWindowFlags floating = ImGuiWindowFlags.Tooltip | ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.AlwaysAutoResize
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking;
        ImGui.SetNextWindowPos(new Vector2(under.Min.X, under.Max.Y + 1f));
        ImGui.SetNextWindowSizeConstraints(new Vector2(under.Max.X - under.Min.X, 0f), new Vector2(float.MaxValue, float.MaxValue));
        if (ImGui.Begin($"##{places}-list", floating))
        {
            for (int at = 0; at < suggestions.Count; at++)
            {
                (string suggested, string says) = suggestions[at];
                ImGui.PushID(at);
                Buttons.Selectable($"{suggested}  ##{places}", at == _suggestionLit);
                _suggestedPlaces.Add((ImGui.GetItemRectMin(), ImGui.GetItemRectMax()));
                _inspectorPlaces[$"{places}:{at}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                ImGui.SameLine();
                Dim(at == _suggestionLit ? $"{says}, Tab" : says);
                ImGui.PopID();
            }
        }

        ImGui.End();
    }

    /// <summary>Each number of the Animator panel's Inspector as it is dragged or typed, by what it is, until it is let go of.</summary>
    private readonly Dictionary<string, float> _heldNumbers = new(StringComparer.Ordinal);

    /// <summary>
    /// A number of the Inspector dragged or typed, kept as it goes and given once it is let go of, as
    /// one change: the value given, or null on a frame it is not. Read afresh from the file each frame,
    /// a number would move only by each frame's drag.
    /// </summary>
    private float? HeldNumber(string id, string key, float value, float speed, float min, float max, string format, ImGuiSliderFlags flags = ImGuiSliderFlags.None) =>
        Held(id, key, value, (string each, ref float shown) => ImGui.DragFloat(each, ref shown, speed, min, max, format, flags));

    /// <summary>As <see cref="HeldNumber"/>, a number from <paramref name="min"/> to <paramref name="max"/> on a slider.</summary>
    private float? HeldSlider(string id, string key, float value, float min, float max, string format) =>
        Held(id, key, value, (string each, ref float shown) => ImGui.SliderFloat(each, ref shown, min, max, format, ImGuiSliderFlags.AlwaysClamp));

    /// <summary>A box that changes a number, drawn by <paramref name="box"/>.</summary>
    private delegate bool NumberBox(string id, ref float shown);

    private float? Held(string id, string key, float value, NumberBox box)
    {
        string held = key + id;
        float shown = _heldNumbers.TryGetValue(held, out float kept) ? kept : value;
        box(id, ref shown);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            _heldNumbers.Remove(held);
            return shown;
        }

        if (ImGui.IsItemActive())
        {
            _heldNumbers[held] = shown;
        }
        else
        {
            _heldNumbers.Remove(held);
        }

        return null;
    }
}
