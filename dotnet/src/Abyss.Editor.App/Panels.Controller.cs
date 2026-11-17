using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// An animation controller's file in the Inspector: its states, layers, blend spaces and bone
/// masks.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// The state picked in the Animator panel, in the Inspector: its name, its condition — checked by
    /// the world as it is typed, the fields it can read suggested, Tab putting the first in — the clip
    /// it plays, when it may be left, its speed, and how it is faded into.
    /// </summary>
    private unsafe void DrawControllerState(ControllerStateViewModel view)
    {
        AnimatorViewModel animator = view.Animator;
        if (view.State is not { } state || animator.Shown is not { } layer)
        {
            Dim("The state is no longer there.");
            return;
        }

        int index = view.Index;
        string key = $"{view.Path}:{animator.Layer}:{index}";
        float end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.PushStyleColor(ImGuiCol.Text, ControllerColor);
        ImGui.TextUnformatted(Icons.PersonSimpleRun);
        ImGui.PopStyleColor();
        ImGui.SameLine();
        ImGui.TextUnformatted(state.Name);
        ImGui.SameLine();
        Dim($"row {index + 1} of {(layer.Name.Length > 0 ? layer.Name : "the layer")}");
        ImGui.SameLine(end - ImGui.GetFrameHeight());
        if (IconButton("state-more", Icons.DotsThreeVertical, new Vector2(ImGui.GetFrameHeight())))
        {
            ImGui.OpenPopup("##state-more-menu");
        }

        _inspectorPlaces["state-more"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.BeginPopup("##state-more-menu"))
        {
            StateMenu(animator, layer, index, inspector: true);
            ImGui.EndPopup();
        }

        ImGui.Separator();
        ImGui.BeginDisabled(animator.WhyNot is not null);

        // Its name, given as Enter is pressed or the box let go of.
        float width = Named("Name", "What fades and a game's code know it by: a name no other state of its layer has");
        ImGui.SetNextItemWidth(width);
        string name = _stateNameDraft is { } named && named.Key == key ? named.Text : state.Name;
        if (ImGui.InputText("##state-name", ref name, NameLimit))
        {
            _stateNameDraft = (key, name);
        }

        _inspectorPlaces["state-name"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.IsItemDeactivatedAfterEdit() && _stateNameDraft is { } typedName && typedName.Key == key)
        {
            _stateNameRefused = animator.WhyNotName(index, typedName.Text) is { } why ? (key, why) : null;
            animator.RenameState(index, typedName.Text);
            _stateNameDraft = null;
        }
        else if (!ImGui.IsItemActive() && _stateNameDraft is { } leftName && leftName.Key == key)
        {
            _stateNameDraft = null;
        }

        if (_stateNameRefused is { } refused && refused.Key == key)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            ImGui.TextUnformatted(refused.Why);
            ImGui.PopStyleColor();
        }

        // When it may play, checked as it is typed.
        width = Named("When", "Plays while this holds and no state above it does: a game's fields compared, as Movement.Speed > 0.1, joined with && and ||, turned round with !. Empty for always.", code: "Component.Field");
        (string? givenWhen, string when, bool typing) = FieldBox(key, "##when", "always", state.When, width);
        _inspectorPlaces["state-when"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (givenWhen is not null)
        {
            animator.SetWhen(index, givenWhen);
        }

        // What the world says of it.
        ConditionMistake? mistake = animator.MistakeOf(when.Trim(), out bool known);
        ImGui.PushTextWrapPos(0f);
        if (known && mistake is not null)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ErrorColor);
            ImGui.TextUnformatted($"{Icons.Warning} {mistake.Message}");
            ImGui.PopStyleColor();
        }
        else if (known && when.Trim().Length == 0)
        {
            Dim("Always holds");
        }
        else if (known)
        {
            StateRun? run = animator.Live is { } runs && animator.Layer < runs.Count && index < runs[animator.Layer].States.Count ? runs[animator.Layer].States[index] : null;
            Dim(run is { } running ? (running.Holds ? $"{Icons.Check} Holds now" : "Does not hold now") : $"{Icons.Check} No mistakes");
        }

        ImGui.PopTextWrapPos();
        _inspectorPlaces["state-verdict"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        // The fields it could go on with, while it is typed.
        FieldSuggestions(key, typing, when, typing ? animator.Suggestions(when, _typedCaret) : [], "suggestion", _inspectorPlaces["state-when"]);

        // What it plays: a clip, or a blend space.
        width = Named("Plays", "A clip, or a blend space: clips mixed by where a number of the game's falls among the places they are given, or two numbers on a plane");
        StateMotion motion = AnimatorViewModel.MotionOf(state);
        string[] motions = ["A clip", "Blend Space 1D", "Blend Space 2D"];
        ImGui.SetNextItemWidth(width);
        if (ImGui.BeginCombo("##plays", motions[(int)motion]))
        {
            for (int each = 0; each < motions.Length; each++)
            {
                if (Buttons.Selectable(motions[each], each == (int)motion))
                {
                    animator.SetMotion(index, (StateMotion)each);
                }

                _inspectorPlaces[$"plays:{each}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndCombo();
        }
        else
        {
            _inspectorPlaces["plays"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        if (state.Blend is { } blend)
        {
            DrawBlendSpace(animator, blend, index, key);
        }
        else
        {
            width = Named("Clip", "The clip it plays: a model's, by its name");
            string shown = state.Clip.Length == 0 ? "None (Clip)" : ClipLabel(state.Clip);
            IReadOnlyList<ClipChoice> clips = animator.Clips;
            (string[] grouped, Func<string, string> group) = ClipGroups(clips);
            if (AssetSlot("clip-slot", width, Icons.FilmStrip, null, shown, DraggedClip, grouped, empty: "None", named: ClipLabel, grouped: group, held: state.Clip) is { } picked)
            {
                animator.SetClip(index, picked.Length == 0 ? null : clips.FirstOrDefault(clip => clip.Path == picked));
            }
        }

        // When it may be left.
        width = Named("Leaves", "When it may be left for another state: as its condition stops holding, when its clip ends — at the end of a lap for one that loops — or once it has played at least so long");
        string[] ways = ["As its condition fails", "When its clip ends", "After at least"];
        bool after = state.Leaves == Leaving.After;
        ImGui.SetNextItemWidth(after ? width * 0.6f : width);
        if (ImGui.BeginCombo("##leaves", ways[(int)state.Leaves]))
        {
            for (int way = 0; way < ways.Length; way++)
            {
                if (Buttons.Selectable(ways[way], way == (int)state.Leaves))
                {
                    animator.SetLeaves(index, (Leaving)way, way == (int)Leaving.After ? (state.After > 0f ? state.After : 0.3f) : 0f);
                }

                _inspectorPlaces[$"leaves:{way}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndCombo();
        }
        else
        {
            _inspectorPlaces["leaves"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        if (after)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(width * 0.4f - ImGui.GetStyle().ItemSpacing.X);
            float? seconds = HeldNumber("##after", key, state.After, 0.01f, 0f, 60f, "%.2f s", ImGuiSliderFlags.AlwaysClamp);
            _inspectorPlaces["after"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (seconds is { } given)
            {
                animator.SetLeaves(index, Leaving.After, given);
            }
        }

        // How fast it plays.
        width = Named("Speed", "How fast it plays its clip, or its blend space's cycle: 1 as it was made, times the Animator's own Speed");
        ImGui.SetNextItemWidth(width);
        float? speed = HeldNumber("##speed", key, state.Speed, 0.01f, -10f, 10f, "%.2f");
        _inspectorPlaces["speed"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (speed is { } fast)
        {
            animator.SetSpeed(index, fast);
        }

        // How it is faded into.
        List<FadeRule> into = [.. layer.Fades.Where(rule => rule.To == state.Name)];
        string curve(FadeCurve each) => each == FadeCurve.Smooth ? "smooth" : "linear";
        string fades = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Faded into over the layer's {layer.Fade:0.##} s, {curve(layer.Curve)}");
        if (into.Count > 0)
        {
            fades += ", but " + string.Join(" and ", into.Select(rule => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{rule.Seconds:0.##} s from {rule.From ?? "any state"}")));
        }

        ImGui.PushTextWrapPos(0f);
        Dim(fades + ". The layer's fades are in its Inspector.");
        ImGui.PopTextWrapPos();
        ImGui.EndDisabled();
    }

    /// <summary>A point of a blend space being dragged in its picture: the state it is of, which, where it is now, and the picture's ranges as the drag began.</summary>
    private (string Key, int Point, Vector2 At, Vector2 Low, Vector2 High)? _draggedPoint;

    /// <summary>Where a blend space's fields are taken to be, to show its mix there before the game plays, by the state it is of.</summary>
    private (string Key, Vector2 At)? _blendPreview;

    /// <summary>
    /// A state's blend space in the Inspector: the fields it is placed along, each checked and the
    /// numbers it could go on with suggested as it is typed; its points, each a clip and its place,
    /// added and taken away; and its picture — the points on a line, or joined into triangles on a
    /// plane, where its fields are, and how much of each clip is drawn there. A point is dragged in
    /// it; before the game plays, a drag anywhere else shows the mix there.
    /// </summary>
    private void DrawBlendSpace(AnimatorViewModel animator, BlendSpace blend, int index, string key)
    {
        for (int axis = 0; axis < blend.Along.Count; axis++)
        {
            AlongInput(animator, blend, index, key, axis);
        }

        // Its points, each a clip and where it is.
        IReadOnlyList<ClipChoice> clips = animator.Clips;
        (string[] paths, Func<string, string> group) = ClipGroups(clips);
        for (int point = 0; point < blend.Points.Count; point++)
        {
            BlendPoint each = blend.Points[point];
            ImGui.PushID($"point-{point}");
            float width = Named($"Point {point + 1}", blend.OnPlane
                ? "A clip it mixes, and where it is: drawn all where its fields are there, less further away"
                : "A clip it mixes, and where it is along its field: drawn all where the field is there, less further away");
            float button = ImGui.GetFrameHeight();
            float gap = ImGui.GetStyle().ItemSpacing.X;
            float place = MathF.Max(48f, (width - button - gap) * (blend.OnPlane ? 0.45f : 0.3f));
            float slot = MathF.Max(1f, width - button - place - (2f * gap));
            string shown = each.Clip.Length == 0 ? "None (Clip)" : ClipLabel(each.Clip);
            if (AssetSlot($"point-clip:{point}", slot, Icons.FilmStrip, null, shown, DraggedClip, paths, empty: "None", named: ClipLabel, grouped: group, held: each.Clip) is { } picked)
            {
                animator.SetPointClip(index, point, picked.Length == 0 ? null : clips.FirstOrDefault(clip => clip.Path == picked));
            }

            ImGui.SameLine(0f, gap);
            string held = $"{key}:point:{point}";
            if (blend.OnPlane)
            {
                float half = (place - gap) / 2f;
                ImGui.SetNextItemWidth(half);
                float? x = HeldNumber("##x", held, each.X, 0.01f, 0f, 0f, "%.2f");
                _inspectorPlaces[$"point-x:{point}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                ImGui.SameLine(0f, gap);
                ImGui.SetNextItemWidth(half);
                float? y = HeldNumber("##y", held, each.Y, 0.01f, 0f, 0f, "%.2f");
                _inspectorPlaces[$"point-y:{point}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                if (x is not null || y is not null)
                {
                    animator.MovePoint(index, point, x ?? each.X, y ?? each.Y);
                }
            }
            else
            {
                ImGui.SetNextItemWidth(place);
                if (HeldNumber("##x", held, each.X, 0.01f, 0f, 0f, "%.2f") is { } x)
                {
                    animator.MovePoint(index, point, x, 0f);
                }

                _inspectorPlaces[$"point-x:{point}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.SameLine(0f, gap);
            if (IconButton($"point-remove:{point}", Icons.X, new Vector2(button)))
            {
                animator.RemovePoint(index, point);
            }

            _inspectorPlaces[$"point-remove:{point}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem("Take this point away");
            ImGui.PopID();
        }

        ImGui.BeginDisabled(blend.Points.Count >= BlendSpace.MostPoints);
        if (Buttons.Text($"{Icons.Plus} Point"))
        {
            animator.AddPoint(index);
        }

        _inspectorPlaces["add-point"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(blend.OnPlane ? "A point with no clip yet, at the middle or a side where none is" : "A point with no clip yet, one further on than the last");
        ImGui.EndDisabled();

        if (blend.Points.Count > 0)
        {
            DrawBlendPicture(animator, blend, index, key);
        }
    }

    /// <summary>One field a blend space is placed along: typed, checked, and the numbers it could go on with suggested under it.</summary>
    private void AlongInput(AnimatorViewModel animator, BlendSpace blend, int index, string key, int axis)
    {
        string box = $"{key}:along:{axis}";
        string label = !blend.OnPlane ? "Along" : axis == 0 ? "Along X" : "Along Y";
        float width = Named(label, blend.OnPlane
            ? $"The number its points are placed along {(axis == 0 ? "across" : "up")}: a field of one of the game's components, which its code writes"
            : "The number its points are placed along: a field of one of the game's components, which its code writes", code: "Component.Field");
        (string? given, string text, bool typing) = FieldBox(box, $"##along-{axis}", "Component.Field", blend.Along[axis], width);
        _inspectorPlaces[$"along:{axis}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (given is not null)
        {
            animator.SetAlong(index, axis, given);
        }

        if (animator.WhyNotAlong(text) is { } why)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.PushStyleColor(ImGuiCol.Text, text.Trim().Length == 0 ? FaintText : ErrorColor);
            ImGui.TextUnformatted(text.Trim().Length == 0 ? why : $"{Icons.Warning} {why}");
            ImGui.PopStyleColor();
            ImGui.PopTextWrapPos();
            _inspectorPlaces[$"along-why:{axis}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        // The numbers it could go on with, while it is typed.
        FieldSuggestions(box, typing, text, typing ? animator.Suggestions(text, _typedCaret, numbers: true) : [], "along-suggestion", _inspectorPlaces[$"along:{axis}"]);
    }

    /// <summary>
    /// A blend space's picture and its mix: its points on a line with its numbers under it, or on a
    /// plane joined into its triangles; where its fields are — as the game plays, else where a drag
    /// last put them — and under it, how much of each clip is drawn there.
    /// </summary>
    private unsafe void DrawBlendPicture(AnimatorViewModel animator, BlendSpace blend, int index, string key)
    {
        StateRun? live = animator.Live is { } runs && animator.Layer < runs.Count && index < runs[animator.Layer].States.Count ? runs[animator.Layer].States[index] : null;
        bool playing = live is not null;

        // The points where they are drawn: one being dragged where the pointer has it.
        BlendSpace drawn = blend;
        if (_draggedPoint is { } held && held.Key == key && held.Point < blend.Points.Count)
        {
            drawn = blend.Copy();
            drawn.Points[held.Point].X = held.At.X;
            drawn.Points[held.Point].Y = drawn.OnPlane ? held.At.Y : 0f;
        }

        // How far each way the picture goes: past the points by a tenth, a range of at least 2.
        (Vector2 low, Vector2 high) = _draggedPoint is { } frozen && frozen.Key == key ? (frozen.Low, frozen.High) : Ranges(blend);
        float wide = ImGui.GetContentRegionAvail().X;
        float tall = drawn.OnPlane ? MathF.Min(wide, 240f) : ImGui.GetTextLineHeight() * 4f;
        var size = new Vector2(MathF.Max(wide, 40f), MathF.Max(tall, 40f));
        ImGui.InvisibleButton("##blend-picture", size);
        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        _inspectorPlaces["blend-picture"] = (min, max);
        float inset = ImGui.GetTextLineHeight();
        var inner = (Min: min + new Vector2(inset, drawn.OnPlane ? inset * 0.5f : inset * 1.4f), Max: max - new Vector2(inset, drawn.OnPlane ? inset * 1.6f : inset * 1.6f));
        float lineY = inner.Min.Y + ((inner.Max.Y - inner.Min.Y) * 0.4f);
        Vector2 Screen(Vector2 value)
        {
            float x = inner.Min.X + ((value.X - low.X) / (high.X - low.X) * (inner.Max.X - inner.Min.X));
            float y = drawn.OnPlane ? inner.Max.Y - ((value.Y - low.Y) / (high.Y - low.Y) * (inner.Max.Y - inner.Min.Y)) : lineY;
            return new Vector2(x, y);
        }

        Vector2 Value(Vector2 screen) => new(
            low.X + ((screen.X - inner.Min.X) / (inner.Max.X - inner.Min.X) * (high.X - low.X)),
            drawn.OnPlane ? low.Y + ((inner.Max.Y - screen.Y) / (inner.Max.Y - inner.Min.Y) * (high.Y - low.Y)) : 0f);

        // A press on a point drags it; anywhere else, before the game plays, moves where the mix is shown.
        Vector2 mouse = ImGui.GetMousePos();
        if (ImGui.IsItemActivated())
        {
            int nearest = -1;
            float best = 9f * 9f;
            for (int point = 0; point < drawn.Points.Count; point++)
            {
                float away = Vector2.DistanceSquared(Screen(new Vector2(drawn.Points[point].X, drawn.Points[point].Y)), mouse);
                if (away <= best)
                {
                    (nearest, best) = (point, away);
                }
            }

            if (nearest >= 0 && animator.WhyNot is null)
            {
                _draggedPoint = (key, nearest, new Vector2(blend.Points[nearest].X, blend.Points[nearest].Y), low, high);
            }
        }

        if (ImGui.IsItemActive())
        {
            if (_draggedPoint is { } moving && moving.Key == key)
            {
                Vector2 at = Value(mouse);
                _draggedPoint = moving with { At = new Vector2(MathF.Round(at.X, 2), MathF.Round(at.Y, 2)) };
            }
            else if (!playing)
            {
                _blendPreview = (key, Value(mouse));
            }
        }
        else if (_draggedPoint is { } dropped && dropped.Key == key)
        {
            _draggedPoint = null;
            animator.MovePoint(index, dropped.Point, dropped.At.X, dropped.At.Y);
        }

        // Where its fields are, and how much of each clip is drawn there.
        Vector2 here = playing ? live!.Value.At : _blendPreview is { } preview && preview.Key == key ? preview.At : Vector2.Zero;
        IReadOnlyList<float> shares = playing && live!.Value.Shares.Count == drawn.Points.Count && _draggedPoint is null ? live.Value.Shares : drawn.Shares(here);

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        uint frame = ImGui.GetColorU32(ImGuiCol.FrameBg);
        uint line = ImGui.GetColorU32(ImGuiCol.Border);
        uint faint = ImGui.GetColorU32(FaintText);
        uint ink = ImGui.GetColorU32(ImGuiCol.Text);
        uint lilac = ImGui.GetColorU32(BlendPointColor);
        uint blue = ImGui.GetColorU32(PlayheadColor);
        draw.AddRectFilled(min, max, frame, ImGui.GetStyle().FrameRounding);
        if (drawn.OnPlane)
        {
            draw.AddRect(inner.Min, inner.Max, line);
            if (low.X < 0f && high.X > 0f)
            {
                float zero = Screen(Vector2.Zero).X;
                draw.AddLine(new Vector2(zero, inner.Min.Y), new Vector2(zero, inner.Max.Y), line);
            }

            if (low.Y < 0f && high.Y > 0f)
            {
                float zero = Screen(Vector2.Zero).Y;
                draw.AddLine(new Vector2(inner.Min.X, zero), new Vector2(inner.Max.X, zero), line);
            }

            foreach ((int a, int b, int c) in drawn.Triangles())
            {
                Vector2 Corner(int point) => Screen(new Vector2(drawn.Points[point].X, drawn.Points[point].Y));
                Dashed(draw, Corner(a), Corner(b), faint);
                Dashed(draw, Corner(b), Corner(c), faint);
                Dashed(draw, Corner(c), Corner(a), faint);
            }

            // Each field's range: across under the square, up at its left.
            string Number(float value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            float under = inner.Max.Y + 2f;
            draw.AddText(new Vector2(inner.Min.X, under), faint, Number(low.X));
            string right = Number(high.X);
            draw.AddText(new Vector2(inner.Max.X - ImGui.CalcTextSize(right).X, under), faint, right);
            string across = $"{AlongName(drawn, 0)} {Icons.ArrowRight}  {AlongName(drawn, 1)} up";
            draw.AddText(new Vector2(((inner.Min.X + inner.Max.X) - ImGui.CalcTextSize(across).X) / 2f, under), faint, across);
            draw.AddText(new Vector2(inner.Min.X + 3f, inner.Min.Y + 1f), faint, Number(high.Y));
        }
        else
        {
            draw.AddLine(new Vector2(inner.Min.X, lineY), new Vector2(inner.Max.X, lineY), line, 2f);
            float step = Step(high.X - low.X);
            for (float tick = MathF.Ceiling(low.X / step) * step; tick <= high.X + (step * 0.001f); tick += step)
            {
                float x = Screen(new Vector2(tick, 0f)).X;
                draw.AddLine(new Vector2(x, lineY - 3f), new Vector2(x, lineY + 3f), line);
                string number = MathF.Round(tick, 4).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                draw.AddText(new Vector2(x - (ImGui.CalcTextSize(number).X / 2f), lineY + 6f), faint, number);
            }
        }

        // The points, a diamond each with its clip's name.
        float radius = ImGui.GetTextLineHeight() * 0.32f;
        for (int point = 0; point < drawn.Points.Count; point++)
        {
            BlendPoint each = drawn.Points[point];
            Vector2 center = Screen(new Vector2(each.X, each.Y));
            bool dragged = _draggedPoint is { } moving && moving.Key == key && moving.Point == point;
            draw.AddQuadFilled(center + new Vector2(0f, -radius), center + new Vector2(radius, 0f), center + new Vector2(0f, radius), center + new Vector2(-radius, 0f), dragged ? ink : lilac);
            _inspectorPlaces[$"blend-point:{point}"] = (center - new Vector2(radius), center + new Vector2(radius));
            string name = ClipName(each.Clip);
            Vector2 text = ImGui.CalcTextSize(name);
            Vector2 label = drawn.OnPlane
                ? center + new Vector2(radius + 3f, -text.Y - 1f)
                : center - new Vector2(text.X / 2f, text.Y + radius + 2f);
            draw.AddText(label, each.Clip.Length == 0 ? faint : ink, name);
        }

        // Where its fields are: a line across the line, or a dot on the plane, held at the picture's edge.
        Vector2 marker = Vector2.Clamp(Screen(here), inner.Min, inner.Max);
        if (drawn.OnPlane)
        {
            draw.AddCircleFilled(marker, radius * 1.2f, blue);
        }
        else
        {
            draw.AddLine(new Vector2(marker.X, lineY - (radius * 2.6f)), new Vector2(marker.X, lineY + (radius * 2.6f)), blue, 2f);
        }

        // How much of each clip is drawn there.
        BlendSharesDrawn = shares;
        for (int point = 0; point < drawn.Points.Count && point < shares.Count; point++)
        {
            float width = Named(ClipName(drawn.Points[point].Clip), null);
            ImGui.PushStyleColor(ImGuiCol.PlotHistogram, PlayheadColor * new Vector4(0.8f, 0.8f, 0.8f, 1f));
            ImGui.ProgressBar(Math.Clamp(shares[point], 0f, 1f), new Vector2(width, ImGui.GetTextLineHeight()), Percent(shares[point]));
            ImGui.PopStyleColor();
            _inspectorPlaces[$"share:{point}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        ImGui.PushTextWrapPos(0f);
        Dim(playing
            ? "Where its fields are as the game plays. Drag a point to move it."
            : "Drag a point to move it, or anywhere else to see the mix there.");
        ImGui.PopTextWrapPos();
    }

    /// <summary>The share of each point of the blend space the Inspector drew last, as it showed them: for the tests.</summary>
    internal IReadOnlyList<float> BlendSharesDrawn { get; private set; } = [];

    /// <summary>The color a blend space's points are drawn in.</summary>
    private static readonly Vector4 BlendPointColor = new(201f / 255f, 166f / 255f, 240f / 255f, 1f);

    /// <summary>How far each way a blend space's picture goes: past its points by a tenth, a range of at least 2.</summary>
    private static (Vector2 Low, Vector2 High) Ranges(BlendSpace blend)
    {
        (float Low, float High) Span(IEnumerable<float> values)
        {
            float low = values.DefaultIfEmpty(0f).Min();
            float high = values.DefaultIfEmpty(0f).Max();
            if (high - low < 2f)
            {
                float middle = (low + high) / 2f;
                (low, high) = (middle - 1f, middle + 1f);
            }

            float pad = (high - low) * 0.1f;
            return (low - pad, high + pad);
        }

        (float lowX, float highX) = Span(blend.Points.Select(point => point.X));
        (float lowY, float highY) = blend.OnPlane ? Span(blend.Points.Select(point => point.Y)) : (-1f, 1f);
        return (new Vector2(lowX, lowY), new Vector2(highX, highY));
    }

    /// <summary>How far apart a line's numbers are: 1, 2 or 5 of a power of ten, for about five across <paramref name="range"/>.</summary>
    private static float Step(float range)
    {
        float rough = MathF.Max(range, 1e-3f) / 5f;
        float power = MathF.Pow(10f, MathF.Floor(MathF.Log10(rough)));
        return rough / power switch
        {
            < 1.5f => power,
            < 3.5f => power * 2f,
            < 7.5f => power * 5f,
            _ => power * 10f,
        };
    }

    /// <summary>A dashed line from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static void Dashed(ImDrawListPtr draw, Vector2 from, Vector2 to, uint color)
    {
        float length = Vector2.Distance(from, to);
        if (length < 1f)
        {
            return;
        }

        Vector2 along = (to - from) / length;
        for (float at = 0f; at < length; at += 7f)
        {
            draw.AddLine(from + (along * at), from + (along * MathF.Min(at + 4f, length)), color);
        }
    }

    /// <summary>A layer's name as it is typed in the Inspector, by the layer it is of, until it is given.</summary>
    private (string Key, string Text)? _layerNameDraft;

    /// <summary>
    /// The layer picked in the Animator panel, in the Inspector: its name, how long a change of its
    /// states fades and along what, and the fades it gives particular changes, each from a state or
    /// any to another, added and taken away.
    /// </summary>
    private void DrawControllerLayer(ControllerLayerViewModel view)
    {
        AnimatorViewModel animator = view.Animator;
        if (view.Layer is not { } layer)
        {
            Dim("The layer is no longer there.");
            return;
        }

        string key = $"{view.Path}:{animator.Layer}";
        ImGui.TextUnformatted($"{Icons.Stack} {(layer.Name.Length > 0 ? layer.Name : "Layer")}");
        ImGui.SameLine();
        Dim($"layer {animator.Layer + 1} of {animator.Document?.Layers.Count ?? 1}");
        ImGui.Separator();
        ImGui.BeginDisabled(animator.WhyNot is not null);

        float width = Named("Name", "What the layer is called");
        ImGui.SetNextItemWidth(width);
        string name = _layerNameDraft is { } named && named.Key == key ? named.Text : layer.Name;
        if (ImGui.InputText("##layer-name", ref name, NameLimit))
        {
            _layerNameDraft = (key, name);
        }

        _inspectorPlaces["layer-name"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.IsItemDeactivatedAfterEdit() && _layerNameDraft is { } typed && typed.Key == key)
        {
            animator.RenameLayer(typed.Text);
            _layerNameDraft = null;
        }
        else if (!ImGui.IsItemActive() && _layerNameDraft is { } left && left.Key == key)
        {
            _layerNameDraft = null;
        }

        if (animator.Layer > 0)
        {
            width = Named("Weight", "How much of it is laid over the layers under it, from 0 to 1, as it is all there; it fades in and out as its states hold or none does");
            ImGui.SetNextItemWidth(width);
            float? weight = HeldSlider("##layer-weight", key, layer.Weight, 0f, 1f, "%.2f");
            _inspectorPlaces["layer-weight"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (weight is { } given)
            {
                animator.SetLayerWeight(given);
            }

            width = Named("Blending", "Override: in place of what is under it, on the bones its mask ticks. Additive: its clips' movement away from their own first frames, on top of what is under it");
            string[] blendings = ["Override", "Additive"];
            ImGui.SetNextItemWidth(width);
            if (ImGui.BeginCombo("##blending", blendings[(int)layer.Blending]))
            {
                for (int each = 0; each < blendings.Length; each++)
                {
                    if (Buttons.Selectable(blendings[each], each == (int)layer.Blending))
                    {
                        animator.SetBlending((LayerBlending)each);
                    }

                    _inspectorPlaces[$"blending:{each}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                }

                ImGui.EndCombo();
            }
            else
            {
                _inspectorPlaces["blending"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }
        }

        string[] curves = ["Linear", "Smooth"];
        width = Named("Fade", "How long a change of its states fades, in seconds, and along what: Linear at one pace, Smooth easing in and out");
        ImGui.SetNextItemWidth(width * 0.5f);
        float? seconds = HeldNumber("##fade", key, layer.Fade, 0.01f, 0f, 60f, "%.2f s", ImGuiSliderFlags.AlwaysClamp);
        _inspectorPlaces["layer-fade"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (seconds is { } fade)
        {
            animator.SetFade(fade, layer.Curve);
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(width * 0.5f - ImGui.GetStyle().ItemSpacing.X);
        if (ImGui.BeginCombo("##curve", curves[(int)layer.Curve]))
        {
            for (int each = 0; each < curves.Length; each++)
            {
                if (Buttons.Selectable(curves[each], each == (int)layer.Curve))
                {
                    animator.SetFade(layer.Fade, (FadeCurve)each);
                }

                _inspectorPlaces[$"layer-curve:{each}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndCombo();
        }
        else
        {
            _inspectorPlaces["layer-curve"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        // The fades particular changes are given.
        ImGui.Spacing();
        ImGui.TextUnformatted("Fades");
        Tooltips.ForItem("A change of state fades over the layer's time unless one of these names it: one naming both states first, then one from any state");
        string[] states = [.. layer.States.Select(state => state.Name)];
        for (int at = 0; at < layer.Fades.Count; at++)
        {
            FadeRule rule = layer.Fades[at];
            ImGui.PushID(at);
            float across = ImGui.GetContentRegionAvail().X;
            float box = (across - (ImGui.GetFrameHeight() * 2f) - (ImGui.GetStyle().ItemSpacing.X * 5f)) / 4f;

            ImGui.SetNextItemWidth(box);
            if (ImGui.BeginCombo("##from", rule.From ?? "Any state"))
            {
                if (Buttons.Selectable("Any state", rule.From is null))
                {
                    animator.SetFadeRule(at, null, rule.To, rule.Seconds, rule.Curve);
                }

                foreach (string each in states)
                {
                    if (Buttons.Selectable($"{each}##from-{each}", rule.From == each))
                    {
                        animator.SetFadeRule(at, each, rule.To, rule.Seconds, rule.Curve);
                    }
                }

                ImGui.EndCombo();
            }

            _inspectorPlaces[$"fade-from:{at}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.SameLine();
            ImGui.TextUnformatted(Icons.ArrowRight);
            ImGui.SameLine();
            ImGui.SetNextItemWidth(box);
            if (ImGui.BeginCombo("##to", rule.To))
            {
                foreach (string each in states)
                {
                    if (Buttons.Selectable($"{each}##to-{each}", rule.To == each))
                    {
                        animator.SetFadeRule(at, rule.From, each, rule.Seconds, rule.Curve);
                    }
                }

                ImGui.EndCombo();
            }

            _inspectorPlaces[$"fade-to:{at}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.SameLine();
            ImGui.SetNextItemWidth(box);
            float? ruled = HeldNumber("##seconds", $"{key}:{at}", rule.Seconds, 0.01f, 0f, 60f, "%.2f s", ImGuiSliderFlags.AlwaysClamp);
            _inspectorPlaces[$"fade-seconds:{at}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (ruled is { } given)
            {
                animator.SetFadeRule(at, rule.From, rule.To, given, rule.Curve);
            }

            ImGui.SameLine();
            ImGui.SetNextItemWidth(box);
            if (ImGui.BeginCombo("##rule-curve", curves[(int)rule.Curve]))
            {
                for (int each = 0; each < curves.Length; each++)
                {
                    if (Buttons.Selectable(curves[each], each == (int)rule.Curve))
                    {
                        animator.SetFadeRule(at, rule.From, rule.To, rule.Seconds, (FadeCurve)each);
                    }
                }

                ImGui.EndCombo();
            }

            ImGui.SameLine();
            if (IconButton("fade-remove", Icons.X, new Vector2(ImGui.GetFrameHeight())))
            {
                animator.RemoveFade(at);
            }

            _inspectorPlaces[$"fade-remove:{at}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem("Takes this fade away: the change takes the layer's");
            ImGui.PopID();
        }

        ImGui.BeginDisabled(layer.States.Count == 0);
        if (Buttons.Text($"{Icons.Plus} Fade"))
        {
            animator.AddFade();
        }

        _inspectorPlaces["add-fade"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(layer.States.Count == 0 ? "A fade names a state, and the layer has none yet" : "A fade of its own for one change of state");
        ImGui.EndDisabled();

        ImGui.Spacing();
        ImGui.PushTextWrapPos(0f);
        if (animator.Layer == 0)
        {
            Dim("The first layer moves every bone, under every other layer.");
        }
        else if (layer.Blending == LayerBlending.Additive)
        {
            Dim("A layer that adds lays each clip's movement away from its own first frame on top of the layers under it, on every bone the clip moves.");
        }
        else
        {
            ImGui.PopTextWrapPos();
            DrawBoneMask(animator, layer);
            ImGui.PushTextWrapPos(0f);
        }

        ImGui.PopTextWrapPos();
        ImGui.EndDisabled();
    }

    /// <summary>
    /// The mask of a layer that overrides, in the Inspector: the model it is ticked on, picked from
    /// the project's, and that model's bones as a tree, each ticked where the layer moves it —
    /// ticking one ticks everything under it — with how many it moves.
    /// </summary>
    private void DrawBoneMask(AnimatorViewModel animator, ControllerLayer layer)
    {
        ImGui.SeparatorText("Mask");
        float width = Named("Bones from", "The model whose bones the mask is ticked on. The mask keeps their names, so any model whose bones are named alike moves alike. None for every bone");
        IReadOnlyList<ModelChoice> models = animator.Models;
        string shown = layer.Mask is { } chosen ? System.IO.Path.GetFileNameWithoutExtension(chosen.From) : "None (every bone)";
        if (AssetSlot("mask-model", width, Icons.Cube, null, shown, null, [.. models.Select(model => model.Path)], empty: "None", held: layer.Mask?.From) is { } picked)
        {
            animator.SetMaskModel(picked.Length == 0 ? null : picked, models.FirstOrDefault(model => model.Path == picked).Id);
        }

        ImGui.PushTextWrapPos(0f);
        if (layer.Mask is not { } mask)
        {
            Dim("It moves every bone. Pick a model to tick the bones it moves.");
            ImGui.PopTextWrapPos();
            return;
        }

        IReadOnlyList<MaskBone> bones = animator.BonesOf(mask.From);
        if (bones.Count == 0)
        {
            Dim($"{mask.From}'s bones are not known: it is not imported, or not in the project. The mask moves the {mask.Bones.Count} bones it names.");
            ImGui.PopTextWrapPos();
            return;
        }

        ImGui.PopTextWrapPos();
        float row = ImGui.GetFrameHeightWithSpacing();
        float indent = ImGui.GetTextLineHeight() * 0.9f;
        if (ImGui.BeginChild("##bones", new Vector2(0f, (MathF.Min(bones.Count, 14) * row) + (ImGui.GetStyle().WindowPadding.Y * 2f)), ImGuiChildFlags.Borders))
        {
            for (int at = 0; at < bones.Count; at++)
            {
                MaskBone bone = bones[at];
                ImGui.PushID(at);
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (bone.Depth * indent));
                bool ticked = mask.Bones.Contains(bone.Name);
                bool tick = ticked;
                if (ImGui.Checkbox("##tick", ref tick))
                {
                    animator.ToggleBone(at);
                }

                _inspectorPlaces[$"bone:{at}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                ImGui.SameLine();
                if (ticked)
                {
                    ImGui.TextUnformatted($"{Icons.Bone} {bone.Name}");
                }
                else
                {
                    Dim($"{Icons.Bone} {bone.Name}");
                }

                ImGui.PopID();
            }
        }

        ImGui.EndChild();
        int moved = bones.Count(bone => mask.Bones.Contains(bone.Name));
        ImGui.PushTextWrapPos(0f);
        Dim($"This layer moves {moved} of {bones.Count} bones; the rest come from the layers under it. Ticking a bone ticks everything under it.");
        ImGui.PopTextWrapPos();
        _inspectorPlaces["mask-count"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    /// <summary>An animator controller picked in the Project panel, in the Inspector: what it holds, and the Animator panel it is edited in.</summary>
    private void DrawControllerFile(ControllerFileViewModel file)
    {
        ImGui.PushTextWrapPos(0f);
        if (file.Problem is { } problem)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            ImGui.TextUnformatted($"It cannot be read: {problem}");
            ImGui.PopStyleColor();
        }
        else
        {
            ImGui.TextUnformatted(file.Summary);
        }

        if (Buttons.Text($"{Icons.PersonSimpleRun} Open in Animator"))
        {
            _editor.Animator.FollowFile(file.Path);
            Show(Animator);
        }

        _inspectorPlaces["open-animator"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Dim("Its states are edited in the Animator panel. Dropped on an Animator's Controller slot, it picks what the Animator plays as the game runs.");
        ImGui.PopTextWrapPos();
    }
}
