using System.Globalization;
using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The Particle Emitter's Inspector: its modules' headings with their boxes, and its numbers and
/// colors as their kinds draw them — a field, two, a curve or two, a color, two, a gradient or two —
/// the curves and gradients edited in a window of their own under the row. See
/// <see cref="ParticleEmitterEditor"/>.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>How big the curve editor's grid and the gradient editor's strips are across, and the grid down, in pixels.</summary>
    private static readonly Vector2 CurveEditorSize = new(360f, 200f);

    /// <summary>How tall a gradient editor's strip is: the gradient, and the marks under it.</summary>
    private const float GradientStripHeight = 26f + 2f + MarkHeight;

    /// <summary>How tall a gradient's marks are.</summary>
    private const float MarkHeight = 18f;

    /// <summary>How wide the curve editor's Top and Bottom are.</summary>
    private const float CurveBoundWidth = 120f;

    /// <summary>How far a key or a handle pressed must be dragged before it moves, in pixels; less is a click, which picks it.</summary>
    private const float CurveDragFrom = 4f;

    /// <summary>The times a key held with Ctrl keeps to: twentieths of the way along.</summary>
    private const float CurveTimeSnap = 0.05f;

    /// <summary>How near the pointer must be to a key to take it, in pixels.</summary>
    private const float KeyReach = 7f;

    /// <summary>What the curves held a value being dragged this frame, against the world.</summary>
    private readonly HashSet<ChoiceViewModel> _particleHolding = [];

    /// <summary>What the curves' rows were drawn of this frame, which let go of what nobody drags now.</summary>
    private readonly HashSet<ChoiceViewModel> _particleDrawn = [];

    /// <summary>The key of the curve or gradient being edited that is picked, by the row and which of two.</summary>
    private (string Row, bool Second, int Key)? _particleKey;

    /// <summary>The key being dragged, by the row and which of two.</summary>
    private (string Row, bool Second, int Key)? _particleDragged;

    /// <summary>The handle of a curve's key being dragged: by the row, which of two, the key, and whether it is the handle out.</summary>
    private (string Row, bool Second, int Key, bool Out)? _particleHandle;

    /// <summary>Each open curve editor's grid, bottom to top, by its row: fitted to the curve as it opens, and kept until it closes.</summary>
    private readonly Dictionary<string, (float Bottom, float Top)> _curveRanges = [];

    /// <summary>
    /// Where the key or the handle being dragged was pressed, how far it was from the pointer then, so it
    /// moves with the pointer and not to it, and whether it has been dragged far enough to move.
    /// </summary>
    private (Vector2 Pressed, Vector2 Offset, bool Moved) _curveGrab;

    /// <summary>The grid's top or bottom being typed or dragged, by the row: written to the curve once it is let go.</summary>
    private (string Row, bool Top, float Value)? _curveBound;

    /// <summary>How far along the curve editor's grid was right-clicked, for Add Key.</summary>
    private float _curveMenuTime;

    /// <summary>Where a gradient's mark was pressed, which a click opens and a drag moves.</summary>
    private Vector2 _particlePressed;

    /// <summary>The swatch to open the picker of as it is drawn: a gradient's key just clicked.</summary>
    private string? _particleOpen;

    /// <summary>How big each kind of the particle editors' windows was when last drawn, to place it on the screen before it is drawn again.</summary>
    private readonly Dictionary<string, Vector2> _particlePopups = [];

    /// <summary>Where the parts of the Scene panel's particle overlay were; see <see cref="PlaceOfSceneItem"/>.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _scenePlaces = new(StringComparer.Ordinal);

    /// <summary>
    /// Where a part of the Scene panel's particle overlay was during the last frame drawn, or null:
    /// <c>particles</c>, the overlay, and its buttons <c>particles:play</c>, <c>particles:restart</c>
    /// and <c>particles:stop</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfSceneItem(string key) =>
        _scenePlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>
    /// The particle overlay, over the view's bottom right corner while what is picked plays
    /// particles as the game is edited: Play or Pause, Restart and Stop, how long they have played
    /// and how many are out. A window of its own over the view, so a click on it goes to it and not
    /// to what is under it in the scene. Not drawn where the view is too small to hold it. Drawn as the
    /// view is about to be, the cursor put back where it goes: Dear ImGui refuses a cursor moved past
    /// what a window holds with nothing put there after it.
    /// </summary>
    private void DrawParticleOverlay(Vector2 min, Vector2 size)
    {
        _scenePlaces.Clear();
        ParticlePreview preview = _editor.Particles;
        if (!preview.Shown)
        {
            return;
        }

        ImGuiStylePtr style = ImGui.GetStyle();
        float button = ImGui.GetFrameHeight();
        float line = ImGui.GetTextLineHeight();
        float label = ImGui.CalcTextSize("Playback Time").X;
        float value = ImGui.CalcTextSize("00000.00 s").X;
        float inside = MathF.Max(label + value + (style.ItemSpacing.X * 2f), (button * 3f) + (style.ItemSpacing.X * 2f));
        var box = new Vector2(
            inside + (style.WindowPadding.X * 2f),
            button + (line * 2f) + (style.ItemSpacing.Y * 2f) + (style.WindowPadding.Y * 2f));
        float margin = ImGui.GetFontSize() * 0.5f;
        Vector2 at = min + size - box - new Vector2(margin);
        if (at.X < min.X || at.Y < min.Y)
        {
            return;
        }

        ParticlePreviewState state = preview.State;
        Vector2 cursor = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(at);
        Vector4 ground = style.Colors[(int)ImGuiCol.WindowBg];
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ground with { W = 0.92f });
        if (ImGui.BeginChild("##particle-overlay", box, ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            var square = new Vector2(button);
            bool going = !preview.Paused && !preview.Ended;
            if (Buttons.Icon("##play", going ? Icons.Pause : Icons.Play, square))
            {
                preview.PlayOrPause();
            }

            _scenePlaces["particles:play"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(going ? "Pause" : "Play");
            ImGui.SameLine();
            if (Buttons.Icon("##restart", Icons.ArrowCounterClockwise, square))
            {
                preview.Restart();
            }

            _scenePlaces["particles:restart"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem("Restart");
            ImGui.SameLine();
            if (Buttons.Icon("##stop", Icons.Stop, square))
            {
                preview.Stop();
            }

            _scenePlaces["particles:stop"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem("Stop");

            OverlayLine("Playback Time", $"{state.Seconds.ToString("0.00", CultureInfo.InvariantCulture)} s");
            OverlayLine("Particles", state.Count.ToString("N0", CultureInfo.InvariantCulture));
        }

        _scenePlaces["particles"] = (at, at + box);
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.SetCursorScreenPos(cursor);
    }

    /// <summary>A line of the particle overlay: what it says at its left, its number at its right.</summary>
    private static void OverlayLine(string label, string value)
    {
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(label);
        ImGui.SameLine(right - ImGui.CalcTextSize(value).X);
        ImGui.TextUnformatted(value);
    }

    /// <summary>
    /// A module's heading: its box, which puts it on the emitter or takes it away, and its name, which
    /// folds its rows. Whether its rows are drawn: open, and on.
    /// </summary>
    private bool DrawParticleModule(ParticleModuleRow module)
    {
        ImGui.PushID($"module:{module.Code}");
        bool on = module.On;
        bool box = on;
        if (ImGui.Checkbox("##on", ref box))
        {
            module.SetOn(box);
        }

        _inspectorPlaces[$"module:{module.Code}.on"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(module.Mixed ? $"{module.Label} is on for some of those picked: a click puts it on them all" : on ? $"Take {module.Label} off" : $"Put {module.Label} on");
        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);

        ImGui.SetNextItemOpen(true, ImGuiCond.Once);
        ImGui.BeginDisabled(!on);
        bool open = Buttons.TreeNode($"{module.Label}##fold", ImGuiTreeNodeFlags.NoTreePushOnOpen | ImGuiTreeNodeFlags.SpanAvailWidth);
        ImGui.EndDisabled();
        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        _inspectorPlaces[$"group:{module.Label}"] = (min, max);
        ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, max.Y), max, ImGui.GetColorU32(ImGuiCol.Separator));
        ImGui.PopID();
        return open && on && !module.Mixed;
    }

    /// <summary>A number a particle is given, as its kind draws it, with a button at its right choosing the kind.</summary>
    private void DrawParticleNumber(ParticleNumberRow row)
    {
        if (!row.There)
        {
            return;
        }

        ChoiceViewModel choice = row.Part.Choice;
        _particleDrawn.Add(choice);
        ImGui.PushID($"number:{row.Code}");
        float size = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        s_rowEnd = size + gap;
        float width = Named(row.Label, null, code: row.Code);
        s_rowEnd = 0f;

        if (row.Mixed)
        {
            Said(Mixed);
        }
        else
        {
            Vector2 start = ImGui.GetCursorScreenPos();
            switch (row.Mode)
            {
                case "Constant":
                {
                    float value = row.Constant;
                    ImGui.SetNextItemWidth(width);
                    if (ImGui.DragFloat("##constant", ref value, Speed(value), 0f, 0f, row.Format))
                    {
                        row.SetConstant(value);
                    }

                    Held(choice);
                    _inspectorPlaces[$"particle:{row.Code}.constant"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                    break;
                }

                case "RandomBetween":
                {
                    (float least, float most) = row.Range;
                    float half = MathF.Max(1f, (width - gap) / 2f);
                    ImGui.SetNextItemWidth(half);
                    if (ImGui.DragFloat("##min", ref least, Speed(least), 0f, 0f, row.Format))
                    {
                        row.SetRange(least, most);
                    }

                    Held(choice);
                    _inspectorPlaces[$"particle:{row.Code}.min"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                    Tooltips.ForItem("The least it is");
                    ImGui.SameLine(0f, gap);
                    ImGui.SetNextItemWidth(half);
                    if (ImGui.DragFloat("##max", ref most, Speed(most), 0f, 0f, row.Format))
                    {
                        row.SetRange(least, most);
                    }

                    Held(choice);
                    _inspectorPlaces[$"particle:{row.Code}.max"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                    Tooltips.ForItem("The most it is");
                    break;
                }

                default:
                    DrawCurveRow(row, new Vector2(width, size));
                    break;
            }

            ImGui.SetCursorScreenPos(new Vector2(start.X + width + gap, start.Y));
            DrawKindButton(row.Code, row.Mode, ParticleNumberRow.Modes, row.SetMode);
        }

        ImGui.PopID();
    }

    /// <summary>A color a particle is given, as its kind draws it, with a button at its right choosing the kind.</summary>
    private void DrawParticleColor(ParticleColorRow row)
    {
        if (!row.There)
        {
            return;
        }

        ChoiceViewModel choice = row.Part.Choice;
        _particleDrawn.Add(choice);
        ImGui.PushID($"color:{row.Code}");
        float size = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        s_rowEnd = size + gap;
        float width = Named(row.Label, null, code: row.Code);
        s_rowEnd = 0f;

        if (row.Mixed)
        {
            Said(Mixed);
        }
        else
        {
            Vector2 start = ImGui.GetCursorScreenPos();
            switch (row.Mode)
            {
                case "Constant":
                    DrawParticleSwatch(row.Swatch("constant"), new Vector2(width, size), $"particle:{row.Code}.constant");
                    break;

                case "RandomBetween":
                {
                    float half = MathF.Max(1f, (width - gap) / 2f);
                    DrawParticleSwatch(row.Swatch("a"), new Vector2(half, size), $"particle:{row.Code}.a");
                    ImGui.SameLine(0f, gap);
                    DrawParticleSwatch(row.Swatch("b"), new Vector2(half, size), $"particle:{row.Code}.b");
                    break;
                }

                default:
                    DrawGradientRow(row, new Vector2(width, size));
                    break;
            }

            ImGui.SetCursorScreenPos(new Vector2(start.X + width + gap, start.Y));
            DrawKindButton(row.Code, row.Mode, ParticleColorRow.Modes, row.SetMode);
        }

        ImGui.PopID();
    }

    /// <summary>The emitter's bursts, a line each — when, how many, how many times, how far apart — with an × and a + to add one.</summary>
    private void DrawParticleBursts(ParticleBurstsRow row)
    {
        ImGui.PushID("bursts");
        _particleDrawn.Add(row.Choice);
        float size = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        IReadOnlyList<BurstShown> bursts = row.Bursts;
        Vector2 line = ImGui.GetCursorScreenPos();
        float right = line.X + ImGui.GetContentRegionAvail().X;
        s_rowEnd = size + gap;
        Named(row.Label, "Particles sent out at once: when, from the cycle's start; how many; how many times, 0 for as long as the cycle goes on; and how far apart", code: row.Code);
        s_rowEnd = 0f;
        ImGui.AlignTextToFramePadding();
        if (row.Mixed)
        {
            Said(Mixed);
        }
        else
        {
            Dim(bursts.Count == 0 ? "None" : "Time · Count · Cycles · Interval");
        }

        ImGui.SetCursorScreenPos(new Vector2(right - size, line.Y));
        if (IconButton("add", Icons.Plus, new Vector2(size, size)))
        {
            row.Add();
        }

        _inspectorPlaces["particle:bursts.add"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Add a burst");

        for (int index = 0; index < bursts.Count && !row.Mixed; index++)
        {
            ImGui.PushID(index);
            BurstShown burst = bursts[index];
            s_rowEnd = size + gap;
            float width = Named(string.Empty, null);
            s_rowEnd = 0f;
            float each = MathF.Max(1f, (width - (3f * gap)) / 4f);
            Vector2 start = ImGui.GetCursorScreenPos();

            float time = burst.Time;
            ImGui.SetNextItemWidth(each);
            if (ImGui.DragFloat("##time", ref time, 0.01f, 0f, 3600f, "%.2f s"))
            {
                row.Set(index, burst with { Time = time });
            }

            Held(row.Choice);
            Tooltips.ForItem("When, in seconds from the cycle's start");
            ImGui.SameLine(0f, gap);
            int count = burst.Count;
            ImGui.SetNextItemWidth(each);
            if (ImGui.DragInt("##count", ref count, 0.2f, 0, 100_000))
            {
                row.Set(index, burst with { Count = count });
            }

            Held(row.Choice);
            Tooltips.ForItem("How many each time");
            ImGui.SameLine(0f, gap);
            int cycles = burst.Cycles;
            ImGui.SetNextItemWidth(each);
            if (ImGui.DragInt("##cycles", ref cycles, 0.05f, 0, 10_000, cycles == 0 ? "∞" : "%d×"))
            {
                row.Set(index, burst with { Cycles = cycles });
            }

            Held(row.Choice);
            Tooltips.ForItem("How many times in all: 1 once, 0 for as long as the cycle goes on");
            ImGui.SameLine(0f, gap);
            float interval = burst.Interval;
            ImGui.BeginDisabled(burst.Cycles == 1);
            ImGui.SetNextItemWidth(each);
            if (ImGui.DragFloat("##interval", ref interval, 0.01f, 0.001f, 3600f, "%.2f s"))
            {
                row.Set(index, burst with { Interval = interval });
            }

            ImGui.EndDisabled();
            Held(row.Choice);
            Tooltips.ForItem("How long between them, in seconds");

            ImGui.SetCursorScreenPos(new Vector2(start.X + width + gap, start.Y));
            if (IconButton("remove", Icons.X, new Vector2(size, size)))
            {
                row.Remove(index);
            }

            _inspectorPlaces[$"particle:bursts.{index}.remove"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem("Take this burst away");
            ImGui.PopID();
        }

        ImGui.PopID();
    }

    /// <summary>A number inside one of the emitter's values: Noise's strength.</summary>
    private void DrawPartNumber(PartNumberRow row)
    {
        if (!row.There)
        {
            return;
        }

        _particleDrawn.Add(row.Part.Choice);
        ImGui.PushID($"part:{row.Code}");
        float width = Named(row.Label, null, code: row.Code);
        ImGui.SetNextItemWidth(width);
        if (row.Whole)
        {
            int whole = (int)MathF.Round(row.Value);
            int least = float.IsFinite(row.Least) ? (int)row.Least : int.MinValue;
            if (ImGui.DragInt("##value", ref whole, 0.1f, least, int.MaxValue, row.Format, ImGuiSliderFlags.AlwaysClamp))
            {
                row.Set(whole);
            }
        }
        else
        {
            float value = row.Value;
            if (ImGui.DragFloat("##value", ref value, Speed(value), float.IsFinite(row.Least) ? row.Least : 0f, 0f, row.Format))
            {
                row.Set(value);
            }
        }

        Held(row.Part.Choice);
        _inspectorPlaces[$"particle:{row.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.PopID();
    }

    /// <summary>
    /// The material file an emitter's particles are drawn with in 3D, as a slot: a material file
    /// dropped on it from the Project panel or picked from its list, or None for its texture.
    /// </summary>
    private void DrawParticleMaterial(ParticleMaterialRow row)
    {
        float width = Named(
            row.Label,
            row.OffersSame
                ? "What its trails are drawn with in 3D: drop a material file here, or pick one or the particles' own with the button. None draws them with the trail texture below"
                : "What its particles are drawn with in 3D: drop a material file here, or pick one with the button. None draws them with the texture and blending below",
            code: row.Code);
        bool same = row.Key == ParticleEmitterEditor.SameAsParticles;
        string shown = row.Mixed ? "—" : row.Key.Length == 0 ? "None" : same ? SameAsParticles : MaterialShown(row.Key);
        IEnumerable<string> files = _editor.Project.Materials.Except(_editor.Project.UiMaterials);
        IReadOnlyList<string> listed = row.OffersSame ? [ParticleEmitterEditor.SameAsParticles, .. files] : [.. files];
        string slot = row.OffersSame ? "trail-material-slot" : "particle-material-slot";
        string? named(string key) => key == ParticleEmitterEditor.SameAsParticles ? SameAsParticles : null;
        if (AssetSlot(slot, width, Icons.Sphere, row.Key.Length > 0 && !same ? MaterialColor : null, shown, DraggedMaterial, listed, empty: "None", row.OffersSame ? key => named(key) ?? MaterialShown(key) : null, held: row.Mixed || same ? null : row.Key) is { } picked)
        {
            row.Set(picked);
        }
    }

    /// <summary>What a trail's texture or material slot shows where it holds the particles' own.</summary>
    private const string SameAsParticles = "Same as Particles";

    /// <summary>
    /// The mesh an emitter's particles are drawn as, as a slot: a model dropped on it is its first
    /// mesh, or one is picked with the button, built in or a model's; None draws nothing.
    /// </summary>
    private void DrawParticleMesh(ParticleMeshRow row)
    {
        float width = Named(row.Label, "The mesh each particle is drawn as: drop a model here for its first mesh, or pick a built-in one or a model's with the button. None draws nothing", code: row.Code);
        string shown = row.Mixed ? "—" : _editor.MeshShown(row.Key);
        IReadOnlyList<MeshChoice> choices = _editor.MeshChoices();
        var names = new Dictionary<string, string>(choices.Count, StringComparer.Ordinal);
        foreach (MeshChoice choice in choices)
        {
            names[choice.Key] = choice.Shown;
        }

        if (AssetSlot("particle-mesh-slot", width, Icons.CubeTransparent, null, shown, DraggedModel, [.. names.Keys], empty: "None", key => names.GetValueOrDefault(key, key), key => key.Contains('#', StringComparison.Ordinal) ? "Models" : "Built In", held: row.Mixed ? null : row.Key) is { } picked)
        {
            // A model dropped is its first mesh; a built-in one's name has no extension, a model's path has.
            bool mesh = picked.Length == 0 || picked.Contains('#', StringComparison.Ordinal) || !picked.Contains('.', StringComparison.Ordinal);
            row.Set(mesh ? picked : _editor.FirstMeshOf(picked));
        }
    }

    /// <summary>
    /// The physics package an emitter's particles meet in World mode: Auto, and each the world has
    /// registered by its name; one named that is not registered shown as not installed.
    /// </summary>
    private void DrawParticleCollider(ParticleColliderRow row)
    {
        if (!row.There)
        {
            return;
        }

        IReadOnlyList<ParticleColliderProvider> providers = _editor.ParticleColliders();
        ImGui.PushID($"collider:{row.Code}");
        float width = Named(row.Label, "The physics package whose colliders the particles meet: Auto is Physics 2D for an emitter drawn flat and Physics 3D for one that is not", code: row.Code);
        ImGui.SetNextItemWidth(width);
        bool open = ImGui.BeginCombo("##collider", row.Mixed ? "—" : row.Shown(providers));
        _inspectorPlaces[$"collider:{row.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (open)
        {
            if (Buttons.Selectable("Auto##auto", row.Id.Length == 0) && row.Id.Length != 0)
            {
                row.Set(string.Empty);
            }

            _inspectorPlaces[$"collider:{row.Code}:"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            foreach (ParticleColliderProvider provider in providers)
            {
                if (Buttons.Selectable($"{provider.Name}##{provider.Id}", provider.Id == row.Id) && provider.Id != row.Id)
                {
                    row.Set(provider.Id);
                }

                _inspectorPlaces[$"collider:{row.Code}:{provider.Id}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndCombo();
        }

        ImGui.PopID();
    }

    /// <summary>Switches on one line inside one of the emitter's values, a sub-emitter's Inherit: the row's name, then each switch with what it is called after it.</summary>
    private void DrawPartTicks(PartTicksRow row)
    {
        if (!row.There)
        {
            return;
        }

        ImGui.PushID($"ticks:{row.Code}");
        Named(row.Label, null, code: row.Code);
        for (int at = 0; at < row.Ticks.Count; at++)
        {
            if (at > 0)
            {
                ImGui.SameLine(0f, ImGui.GetStyle().ItemSpacing.X * 3f);
            }

            bool on = row.On(at);
            if (MixedCheckbox($"{row.Ticks[at].Label}##{at}", ref on, row.Mixed(at)))
            {
                row.Set(at, on);
            }

            _inspectorPlaces[$"tick:{row.Code}:{row.Ticks[at].Label}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        ImGui.PopID();
    }

    /// <summary>
    /// The emitter's sub-emitters, a line each — what fires it, then its name, which picks it — and
    /// Add Sub Emitter, a menu of the three triggers, which makes one under the emitter as such a one
    /// usually starts. Nothing while several are picked: the list is one emitter's.
    /// </summary>
    private void DrawSubEmitters(SubEmittersRow row)
    {
        if (!row.Single)
        {
            return;
        }

        ImGui.PushID("subemitters");
        foreach (SubEmitterSnapshot sub in row.SubEmitters)
        {
            string code = $"sub:{sub.Entity}";
            float width = Named(Words.Of(sub.Trigger.ToString()), "What the emitter's particles do that fires it: Birth, as each is sent out; Collision, as one meets something; Death, as one's life ends", code: code);
            if (Buttons.Selectable($"{sub.Name}##{sub.Entity}", false, ImGuiSelectableFlags.None, new Vector2(width, 0f)))
            {
                _editor.Hierarchy.PickInScene([sub.Entity]);
            }

            _inspectorPlaces[code] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        if (Buttons.Text("Add Sub Emitter"))
        {
            ImGui.OpenPopup("add");
        }

        _inspectorPlaces["sub:add"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.BeginPopup("add"))
        {
            foreach (SubEmitterTrigger trigger in Enum.GetValues<SubEmitterTrigger>())
            {
                if (Buttons.MenuItem(trigger.ToString()))
                {
                    _editor.Hierarchy.Create(NewEntity.SubEmitter(trigger, row.Flat), _editor.Hierarchy.RowOf(row.Emitter));
                }

                _inspectorPlaces[$"sub:add:{trigger}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndPopup();
        }

        ImGui.PopID();
    }

    /// <summary>One of a few words inside one of the emitter's values: a module's Space.</summary>
    private void DrawPartChoice(PartChoiceRow row)
    {
        if (!row.There)
        {
            return;
        }

        ImGui.PushID($"part:{row.Code}");
        float width = Named(row.Label, null, code: row.Code);
        ImGui.SetNextItemWidth(width);
        if (ImGui.BeginCombo("##choice", row.NameOf(row.Variant)))
        {
            foreach (string variant in row.Variants)
            {
                if (Buttons.Selectable($"{row.NameOf(variant)}##{variant}", variant == row.Variant) && variant != row.Variant)
                {
                    row.Choose(variant);
                }
            }

            ImGui.EndCombo();
        }

        _inspectorPlaces[$"particle:{row.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.PopID();
    }

    /// <summary>Lets go of what the particle rows held last frame and nobody holds now; called once the Inspector is drawn.</summary>
    private void SettleParticleHolds()
    {
        foreach (ChoiceViewModel choice in _particleDrawn)
        {
            choice.Editing = _particleHolding.Contains(choice);
        }

        _particleDrawn.Clear();
        _particleHolding.Clear();
    }

    /// <summary>Holds <paramref name="choice"/> against the world while the item just drawn is being changed.</summary>
    private void Held(ChoiceViewModel choice)
    {
        if (ImGui.IsItemActive())
        {
            _particleHolding.Add(choice);
        }
    }

    /// <summary>How fast a drag changes a number: a hundredth of it, and never less than a hundredth.</summary>
    private static float Speed(float value) => MathF.Max(0.01f, MathF.Abs(value) * 0.01f);

    /// <summary>The ▾ at a row's right choosing which kind it is, as a menu of them.</summary>
    private void DrawKindButton(string code, string mode, IReadOnlyList<(string Mode, string Label)> modes, Action<string> choose)
    {
        float size = ImGui.GetFrameHeight();
        if (IconButton("kind", Icons.CaretDown, new Vector2(size, size)))
        {
            ImGui.OpenPopup("##kinds");
        }

        _inspectorPlaces[$"particle:{code}.kind"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(modes.FirstOrDefault(each => each.Mode == mode).Label);
        if (ImGui.BeginPopup("##kinds"))
        {
            foreach ((string each, string label) in modes)
            {
                if (Buttons.MenuItem(label, null, each == mode) && each != mode)
                {
                    choose(each);
                }

                _inspectorPlaces[$"particle:{code}.kind.{each}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndPopup();
        }
    }

    /// <summary>A curve, or two, drawn small in the row; a click opens its editor under the row, its grid fitted to the curve.</summary>
    private void DrawCurveRow(ParticleNumberRow row, Vector2 size)
    {
        IReadOnlyList<ParticleKey> curve = row.Curve;
        IReadOnlyList<ParticleKey> most = row.MaxCurve;
        bool two = row.Mode == "RandomBetweenCurves";
        Vector2 min = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton("##preview", size))
        {
            ImGui.OpenPopup("##curve");
            _particleKey = null;
            _curveRanges[row.Code] = Fitted(curve, most);
        }

        _inspectorPlaces[$"particle:{row.Code}.curve"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Edit the curve");
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(ImGui.IsItemHovered() ? ImGuiCol.FrameBgHovered : ImGuiCol.FrameBg), ImGui.GetStyle().FrameRounding);
        (float low, float high) = Fitted(curve, most);
        DrawCurveLine(draw, min, size, curve, low, high, CurveColor, two ? most : null);
        if (two)
        {
            DrawCurveLine(draw, min, size, most, low, high, CurveColor, null);
        }

        PlaceParticlePopup("curve", min, min + size);
        if (ImGui.BeginPopup("##curve"))
        {
            DrawCurveEditor(row, curve, most, two);
            _particlePopups["curve"] = ImGui.GetWindowSize();
            ImGui.EndPopup();
        }
        else
        {
            _curveRanges.Remove(row.Code);
        }
    }

    /// <summary>
    /// The curve editor, every line of it drawn whether a key is picked or not so it never changes size
    /// under the pointer: the grid's top, which of two curves is edited, and Fit; the curve, or two, over
    /// a grid whose lines say what they are; the grid's bottom and shapes to start from; and the key
    /// picked — its time, its value, how its handles are worked out, and Delete. A key pressed is picked,
    /// and moves with the pointer once it is dragged a few pixels, kept between the keys either side and
    /// within the grid; the key picked shows its handles, each dragged to tilt the curve as it leaves or
    /// reaches the key and to say how far it keeps to that; Ctrl keeps a key to the grid. A double click
    /// adds a key, a right click on one offers its modes and Delete Key, a right click elsewhere Add Key,
    /// and Delete deletes the key picked. The top or the bottom typed makes the grid taller or shorter,
    /// the curve keeping its shape on it and its values following.
    /// </summary>
    private void DrawCurveEditor(ParticleNumberRow row, IReadOnlyList<ParticleKey> curve, IReadOnlyList<ParticleKey> most, bool two)
    {
        _particleDrawn.Add(row.Part.Choice);
        ImGuiStylePtr style = ImGui.GetStyle();
        float frame = ImGui.GetFrameHeight();
        float gap = style.ItemSpacing.X;
        bool second = two && _particleKey is { } current && current.Row == row.Code && current.Second;
        IReadOnlyList<ParticleKey> editing = second ? most : curve;
        IReadOnlyList<ParticleKey> other = two ? (second ? curve : most) : [];
        if (!_curveRanges.TryGetValue(row.Code, out (float Bottom, float Top) range))
        {
            range = Fitted(curve, most);
            _curveRanges[row.Code] = range;
        }

        float Wide(string label) => ImGui.CalcTextSize(label).X + (style.FramePadding.X * 2f);

        // The grid's top; at the right, Fit, and which of two curves is edited.
        Vector2 line = ImGui.GetCursorScreenPos();
        float right = line.X + CurveEditorSize.X;
        DrawCurveBound(row, curve, most, range, top: true);
        float x = right - Wide("Fit");
        ImGui.SetCursorScreenPos(new Vector2(x, line.Y));
        if (Buttons.Text("Fit##fit"))
        {
            range = Fitted(curve, most);
            _curveRanges[row.Code] = range;
        }

        _inspectorPlaces[$"particle:{row.Code}.fit"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Fit the grid to the curve, which stays as it is");
        if (two)
        {
            foreach ((string label, bool isMost) in new[] { ("Most", true), ("Least", false) })
            {
                x -= gap + Wide(label);
                ImGui.SetCursorScreenPos(new Vector2(x, line.Y));
                bool shown = second == isMost;
                if (shown)
                {
                    ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
                }

                if (Buttons.Text($"{label}##{label}") && !shown)
                {
                    second = isMost;
                    _particleKey = (row.Code, second, -1);
                    (editing, other) = (other, editing);
                }

                if (shown)
                {
                    ImGui.PopStyleColor();
                }

                _inspectorPlaces[$"particle:{row.Code}.{label.ToLowerInvariant()}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                Tooltips.ForItem(isMost ? "Edit the curve it is at most" : "Edit the curve it is at least");
            }
        }

        // The grid: the area reaches a key's grasp past its edges, so a key at either end is taken whole.
        ImGui.SetCursorScreenPos(new Vector2(line.X, line.Y + frame + style.ItemSpacing.Y));
        var grasp = new Vector2(KeyReach);
        Vector2 corner = ImGui.GetCursorScreenPos();
        Vector2 min = corner + grasp;
        Vector2 size = CurveEditorSize - (grasp * 2f);
        ImGui.InvisibleButton("##area", CurveEditorSize, ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
        _inspectorPlaces[$"particle:{row.Code}.editor"] = (min, min + size);
        bool hovered = ImGui.IsItemHovered();
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        float height = range.Top - range.Bottom;
        Vector2 PointOf(float time, float value) => new(min.X + (time * size.X), min.Y + ((range.Top - value) / height * size.Y));
        (float Time, float Value) Curve(Vector2 at) => ((at.X - min.X) / size.X, range.Top - ((at.Y - min.Y) / size.Y * height));
        float valueStep = CurveStep(height);
        DrawCurveGrid(draw, min, size, range, valueStep);

        if (two)
        {
            DrawCurveLine(draw, min, size, other, range.Bottom, range.Top, CurveColor with { W = 0.35f }, null);
        }

        DrawCurveLine(draw, min, size, editing, range.Bottom, range.Top, CurveColor, two ? other : null);

        // The key picked, its handles: out toward the key after, in toward the one before, each as far
        // as its weight says, along its slope; none past an end, nor out of a key held to the next.
        int chosen = _particleKey is { } key && key.Row == row.Code && key.Second == second && key.Key < editing.Count ? key.Key : -1;
        Vector2? handleOut = null;
        Vector2? handleIn = null;
        if (chosen >= 0)
        {
            ParticleKey picked = editing[chosen];
            Vector2 at = PointOf(picked.Time, picked.Value);
            if (chosen + 1 < editing.Count && picked.Mode != ParticleKeyMode.Constant)
            {
                float reach = ParticleCurves.WeightOut(editing, chosen) * (editing[chosen + 1].Time - picked.Time);
                handleOut = PointOf(picked.Time + reach, picked.Value + (ParticleCurves.SlopeOut(editing, chosen) * reach));
            }

            if (chosen > 0 && editing[chosen - 1].Mode != ParticleKeyMode.Constant)
            {
                float reach = ParticleCurves.WeightIn(editing, chosen) * (picked.Time - editing[chosen - 1].Time);
                handleIn = PointOf(picked.Time - reach, picked.Value - (ParticleCurves.SlopeIn(editing, chosen) * reach));
            }

            uint handleColor = ImGui.GetColorU32(new Vector4(0.85f, 0.85f, 0.85f, 1f));
            foreach ((Vector2? handle, string side) in new[] { (handleOut, "out"), (handleIn, "in") })
            {
                if (handle is { } shown)
                {
                    draw.AddLine(at, shown, handleColor, 1f);
                    draw.AddCircle(shown, 4f, handleColor, 12, 1.5f);
                    _inspectorPlaces[$"particle:{row.Code}.handle.{side}"] = (shown - new Vector2(2f), shown + new Vector2(2f));
                }
            }
        }

        Vector2 mouse = ImGui.GetIO().MousePos;
        bool? nearHandle = handleOut is { } outward && Vector2.Distance(outward, mouse) <= KeyReach ? true
            : handleIn is { } inward && Vector2.Distance(inward, mouse) <= KeyReach ? false
            : null;
        int near = -1;
        float nearest = KeyReach;
        for (int index = 0; index < editing.Count; index++)
        {
            float away = Vector2.Distance(PointOf(editing[index].Time, editing[index].Value), mouse);
            if (away <= nearest)
            {
                near = index;
                nearest = away;
            }
        }

        for (int index = 0; index < editing.Count; index++)
        {
            bool lit = index == chosen || (index == near && nearHandle is null && hovered);
            Vector2 point = PointOf(editing[index].Time, editing[index].Value);
            draw.AddCircleFilled(point, lit ? 5f : 4f, ImGui.GetColorU32(lit ? Vector4.One : CurveColor));
            _inspectorPlaces[$"particle:{row.Code}.key{index}"] = (point - new Vector2(2f), point + new Vector2(2f));
        }

        if (hovered && (near >= 0 || nearHandle is not null))
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        // Pressed on a handle or a key, it is held, to move once it is dragged; on a key, it is picked;
        // elsewhere, nothing is.
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (nearHandle is { } outSide && (outSide ? handleOut : handleIn) is { } grabbed)
            {
                _particleHandle = (row.Code, second, chosen, outSide);
                _curveGrab = (mouse, grabbed - mouse, false);
            }
            else if (near >= 0)
            {
                _particleKey = (row.Code, second, near);
                _particleDragged = (row.Code, second, near);
                _curveGrab = (mouse, PointOf(editing[near].Time, editing[near].Value) - mouse, false);
            }
            else
            {
                _particleKey = (row.Code, second, -1);
            }
        }

        bool snapping = ImGui.GetIO().KeyCtrl;
        if (_particleDragged is { } dragged && dragged.Row == row.Code && dragged.Second == second)
        {
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && dragged.Key < editing.Count)
            {
                if (CurveDragged(mouse))
                {
                    (float time, float value) = Curve(mouse + _curveGrab.Offset);
                    if (snapping)
                    {
                        time = MathF.Round(time / CurveTimeSnap) * CurveTimeSnap;
                        value = MathF.Round(value / valueStep * 2f) * valueStep / 2f;
                    }

                    float earliest = dragged.Key > 0 ? editing[dragged.Key - 1].Time + 0.001f : 0f;
                    float latest = dragged.Key < editing.Count - 1 ? editing[dragged.Key + 1].Time - 0.001f : 1f;
                    ParticleKey moved = editing[dragged.Key] with { Time = Math.Clamp(time, earliest, latest), Value = Math.Clamp(value, range.Bottom, range.Top) };
                    row.SetCurve([.. editing.Select((each, at) => at == dragged.Key ? moved : each)], second);
                    _particleHolding.Add(row.Part.Choice);
                    DrawKeyLabel(draw, PointOf(moved.Time, moved.Value), min, size, moved);
                }
            }
            else
            {
                _particleDragged = null;
            }
        }

        if (_particleHandle is { } held && held.Row == row.Code && held.Second == second)
        {
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && held.Key >= 0 && held.Key < editing.Count)
            {
                if (CurveDragged(mouse))
                {
                    row.SetCurve(Tilted(editing, held.Key, held.Out, Curve(mouse + _curveGrab.Offset)), second);
                    _particleHolding.Add(row.Part.Choice);
                }
            }
            else
            {
                _particleHandle = null;
            }
        }

        // A double click where no key is adds one there, within the grid.
        if (hovered && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && near < 0 && nearHandle is null)
        {
            (float time, float value) = Curve(mouse);
            time = Math.Clamp(time, 0f, 1f);
            row.SetCurve([.. editing, new ParticleKey(time, Math.Clamp(value, range.Bottom, range.Top))], second);
            _particleKey = (row.Code, second, editing.Count(each => each.Time < time));
        }

        // A right click on a key: how its handles are worked out, or deleting it; elsewhere, adding one.
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            if (near >= 0)
            {
                _particleKey = (row.Code, second, near);
                ImGui.OpenPopup("##key");
            }
            else
            {
                _curveMenuTime = Math.Clamp(Curve(mouse).Time, 0f, 1f);
                ImGui.OpenPopup("##grid");
            }
        }

        if (ImGui.BeginPopup("##key"))
        {
            if (_particleKey is { } menu && menu.Row == row.Code && menu.Key >= 0 && menu.Key < editing.Count)
            {
                DrawKeyMenu(row, editing, menu.Key, second);
            }

            ImGui.EndPopup();
        }

        if (ImGui.BeginPopup("##grid"))
        {
            if (Buttons.MenuItem("Add Key"))
            {
                float time = _curveMenuTime;
                row.SetCurve([.. editing, new ParticleKey(time, ParticleCurves.At(editing, time))], second);
                _particleKey = (row.Code, second, editing.Count(each => each.Time < time));
            }

            _inspectorPlaces[$"particle:{row.Code}.grid.Add"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.EndPopup();
        }

        // Delete deletes the key picked, while nothing is being typed.
        if (chosen >= 0 && editing.Count > 1 && ImGui.IsWindowFocused() && !ImGui.IsAnyItemActive() && ImGui.IsKeyPressed(ImGuiKey.Delete, false))
        {
            row.SetCurve([.. editing.Where((_, index) => index != chosen)], second);
            _particleKey = (row.Code, second, -1);
            chosen = -1;
        }

        // The grid's bottom; at the right, shapes to start from, made between the bottom and the top.
        ImGui.SetCursorScreenPos(new Vector2(line.X, corner.Y + CurveEditorSize.Y + style.ItemSpacing.Y));
        line = ImGui.GetCursorScreenPos();
        DrawCurveBound(row, curve, most, range, top: false);
        (float bottom, float top) = range;
        (string Name, string Tip, ParticleKey[] Keys)[] shapes =
        [
            ("Flat", "Level, at the grid's top", [new(0f, top), new(1f, top)]),
            ("Rise", "Straight up from the grid's bottom to its top", [new(0f, bottom) { Mode = ParticleKeyMode.Linear }, new(1f, top) { Mode = ParticleKeyMode.Linear }]),
            ("Fall", "Straight down from the grid's top to its bottom", [new(0f, top) { Mode = ParticleKeyMode.Linear }, new(1f, bottom) { Mode = ParticleKeyMode.Linear }]),
            ("Ease", "Up from the grid's bottom to its top, slow at either end", [new(0f, bottom), new(1f, top)]),
            ("Hump", "Up from the grid's bottom to its top and back", [new(0f, bottom), new(0.5f, top), new(1f, bottom)]),
        ];
        x = right;
        for (int index = shapes.Length - 1; index >= 0; index--)
        {
            x -= Wide(shapes[index].Name) + (index < shapes.Length - 1 ? style.ItemInnerSpacing.X : 0f);
            ImGui.SetCursorScreenPos(new Vector2(x, line.Y));
            if (Buttons.Text($"{shapes[index].Name}##shape"))
            {
                row.SetCurve(shapes[index].Keys, second);
                _particleKey = (row.Code, second, -1);
            }

            _inspectorPlaces[$"particle:{row.Code}.shape.{shapes[index].Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(shapes[index].Tip);
        }

        // The key picked: its time, its value, its mode and Delete; there while none is, to keep the
        // editor's size, with nothing to edit.
        ImGui.SetCursorScreenPos(new Vector2(line.X, line.Y + frame + style.ItemSpacing.Y));
        DrawCurveKeyRow(row, editing, chosen, second, range);
    }

    /// <summary>
    /// The curve editor's top or bottom, a number typed or dragged; let go, the grid goes from the new
    /// bottom to the top or from the bottom to the new top, the curves on it keeping their shape and
    /// their values following. A bottom put above the top, or a top below the bottom, moves the grid
    /// there as tall as it was.
    /// </summary>
    private void DrawCurveBound(ParticleNumberRow row, IReadOnlyList<ParticleKey> curve, IReadOnlyList<ParticleKey> most, (float Bottom, float Top) range, bool top)
    {
        float now = top ? range.Top : range.Bottom;
        float value = _curveBound is { } held && held.Row == row.Code && held.Top == top ? held.Value : now;
        float height = range.Top - range.Bottom;
        ImGui.SetNextItemWidth(CurveBoundWidth);
        ImGui.DragFloat(top ? "##top" : "##bottom", ref value, MathF.Max(height * 0.005f, 0.001f), 0f, 0f, $"{(top ? "Top" : "Bottom")} {row.Format}");
        string side = top ? "top" : "bottom";
        _inspectorPlaces[$"particle:{row.Code}.{side}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem($"The grid's {side}: the curve keeps its shape on the grid, and its values follow");
        if (ImGui.IsItemActive())
        {
            _curveBound = (row.Code, top, value);
            return;
        }

        if (_curveBound is not { } done || done.Row != row.Code || done.Top != top)
        {
            return;
        }

        _curveBound = null;
        if (value == now || !float.IsFinite(value))
        {
            return;
        }

        (float Bottom, float Top) to = top
            ? (value > range.Bottom ? (range.Bottom, value) : (value - height, value))
            : (value < range.Top ? (value, range.Top) : (value, value + height));
        row.SetCurves(ParticleCurves.Rescaled(curve, range, to), ParticleCurves.Rescaled(most, range, to));
        _curveRanges[row.Code] = to;
    }

    /// <summary>
    /// The curve editor's line for the key picked: its time, kept between the keys either side; its
    /// value, the grid made taller to hold it where it is past the top or the bottom; how its handles
    /// are worked out; and Delete, while it is not the only key.
    /// </summary>
    private void DrawCurveKeyRow(ParticleNumberRow row, IReadOnlyList<ParticleKey> editing, int chosen, bool second, (float Bottom, float Top) range)
    {
        float frame = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemSpacing.X;
        float each = (CurveEditorSize.X - frame - (3f * gap)) / 3f;
        bool none = chosen < 0;
        ParticleKey picked = none ? new ParticleKey(0f, 0f) : editing[chosen];
        ImGui.BeginDisabled(none);

        float time = picked.Time;
        ImGui.SetNextItemWidth(each);
        if (ImGui.DragFloat("##time", ref time, 0.005f, 0f, 1f, none ? "Time" : "Time %.3f") && !none)
        {
            float earliest = chosen > 0 ? editing[chosen - 1].Time + 0.001f : 0f;
            float latest = chosen < editing.Count - 1 ? editing[chosen + 1].Time - 0.001f : 1f;
            row.SetCurve([.. editing.Select((key, at) => at == chosen ? picked with { Time = Math.Clamp(time, earliest, latest) } : key)], second);
        }

        Held(row.Part.Choice);
        _inspectorPlaces[$"particle:{row.Code}.time"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine(0f, gap);

        float value = picked.Value;
        ImGui.SetNextItemWidth(each);
        if (ImGui.DragFloat("##value", ref value, MathF.Max((range.Top - range.Bottom) * 0.005f, 0.001f), 0f, 0f, none ? "Value" : $"Value {row.Format}") && !none && float.IsFinite(value))
        {
            row.SetCurve([.. editing.Select((key, at) => at == chosen ? picked with { Value = value } : key)], second);
            _curveRanges[row.Code] = (MathF.Min(range.Bottom, value), MathF.Max(range.Top, value));
        }

        Held(row.Part.Choice);
        _inspectorPlaces[$"particle:{row.Code}.value"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine(0f, gap);

        ImGui.SetNextItemWidth(each);
        if (ImGui.BeginCombo("##mode", none ? "Mode" : KeyModeName(picked)))
        {
            foreach ((string label, ParticleKey made, bool on) in KeyModes(editing, chosen))
            {
                if (Buttons.Selectable($"{label}##{label}", on))
                {
                    row.SetCurve([.. editing.Select((key, at) => at == chosen ? made : key)], second);
                }

                _inspectorPlaces[$"particle:{row.Code}.mode.{label}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndCombo();
        }

        _inspectorPlaces[$"particle:{row.Code}.mode"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("How the curve leaves and reaches the key");
        ImGui.SameLine(0f, gap);

        ImGui.BeginDisabled(editing.Count <= 1);
        if (IconButton("delete", Icons.Trash, new Vector2(frame, frame)) && !none)
        {
            row.SetCurve([.. editing.Where((_, at) => at != chosen)], second);
            _particleKey = (row.Code, second, -1);
        }

        ImGui.EndDisabled();
        _inspectorPlaces[$"particle:{row.Code}.delete"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Delete the key");
        ImGui.EndDisabled();
    }

    /// <summary>Whether the key or the handle held has been dragged far enough from where it was pressed to move; once it has, until it is let go.</summary>
    private bool CurveDragged(Vector2 mouse)
    {
        if (!_curveGrab.Moved && Vector2.Distance(mouse, _curveGrab.Pressed) > CurveDragFrom)
        {
            _curveGrab.Moved = true;
        }

        return _curveGrab.Moved;
    }

    /// <summary>
    /// The curve editor's grid: a line down at each quarter of the way along, and a line across at each
    /// round value between the bottom and the top, <paramref name="step"/> apart, each saying what it is;
    /// nought brighter where it is in view.
    /// </summary>
    private static void DrawCurveGrid(ImDrawListPtr draw, Vector2 min, Vector2 size, (float Bottom, float Top) range, float step)
    {
        float height = range.Top - range.Bottom;
        uint lines = ImGui.GetColorU32(ImGuiCol.Border, 0.4f);
        uint words = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        float tall = ImGui.GetTextLineHeight();
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(ImGuiCol.FrameBg), ImGui.GetStyle().FrameRounding);
        for (int quarter = 1; quarter < 4; quarter++)
        {
            float x = min.X + (size.X * quarter / 4f);
            draw.AddLine(new Vector2(x, min.Y), new Vector2(x, min.Y + size.Y), lines);
            draw.AddText(new Vector2(x + 3f, min.Y + size.Y - tall - 1f), words, CurveNumber(quarter / 4f));
        }

        for (float value = MathF.Ceiling(range.Bottom / step) * step; value < range.Top; value += step)
        {
            float y = min.Y + ((range.Top - value) / height * size.Y);
            if (y < min.Y + tall || y > min.Y + size.Y - 2f)
            {
                continue;
            }

            bool zero = MathF.Abs(value) < step * 1e-3f;
            draw.AddLine(new Vector2(min.X, y), new Vector2(min.X + size.X, y), zero ? ImGui.GetColorU32(ImGuiCol.Border, 0.9f) : lines);
            draw.AddText(new Vector2(min.X + 3f, y - tall - 1f), words, CurveNumber(zero ? 0f : value));
        }
    }

    /// <summary>The time and the value of the key being dragged, written beside it inside the grid.</summary>
    private static void DrawKeyLabel(ImDrawListPtr draw, Vector2 at, Vector2 min, Vector2 size, ParticleKey key)
    {
        string said = $"{CurveNumber(key.Time)}, {CurveNumber(key.Value)}";
        Vector2 wide = ImGui.CalcTextSize(said);
        var place = new Vector2(
            Math.Clamp(at.X + 8f, min.X + 2f, min.X + size.X - wide.X - 2f),
            Math.Clamp(at.Y - wide.Y - 6f, min.Y + 2f, min.Y + size.Y - wide.Y - 2f));
        draw.AddRectFilled(place - new Vector2(3f, 1f), place + wide + new Vector2(3f, 1f), ImGui.GetColorU32(ImGuiCol.PopupBg), 3f);
        draw.AddText(place, ImGui.GetColorU32(ImGuiCol.Text), said);
    }

    /// <summary>A number on the curve editor's grid, as short as it can be said: up to three places.</summary>
    private static string CurveNumber(float value) =>
        value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// How far apart the lines across a grid <paramref name="height"/> tall are: a round number — one,
    /// two or five of a power of ten — about a quarter of it.
    /// </summary>
    internal static float CurveStep(float height)
    {
        float rough = MathF.Max(MathF.Abs(height) / 4f, 1e-6f);
        float power = MathF.Pow(10f, MathF.Floor(MathF.Log10(rough)));
        float share = rough / power;
        return power * (share < 1.5f ? 1f : share < 3.5f ? 2f : share < 7.5f ? 5f : 10f);
    }

    /// <summary>What a key's mode is called in its menu.</summary>
    private static string KeyModeName(ParticleKey key) => key.Mode switch
    {
        ParticleKeyMode.Free => key.InSlope == 0f && key.OutSlope == 0f ? "Flat" : "Free Smooth",
        _ => key.Mode.ToString(),
    };

    /// <summary>
    /// The modes a curve's key <paramref name="at"/> can be — Auto, Free Smooth, Flat, Broken, Linear,
    /// Constant — each as the key would be made, from the slopes it has now, and whether it is that now.
    /// </summary>
    private static IEnumerable<(string Label, ParticleKey Made, bool On)> KeyModes(IReadOnlyList<ParticleKey> editing, int at)
    {
        if (at < 0 || at >= editing.Count)
        {
            yield break;
        }

        ParticleKey key = editing[at];
        float slopeIn = ParticleCurves.SlopeIn(editing, at);
        float slopeOut = ParticleCurves.SlopeOut(editing, at);
        ParticleKey Held(ParticleKeyMode mode, float into, float outOf) => key with
        {
            Mode = mode,
            InSlope = into,
            OutSlope = outOf,
            InWeight = ParticleCurves.WeightIn(editing, at),
            OutWeight = ParticleCurves.WeightOut(editing, at),
        };

        float smooth = (slopeIn + slopeOut) / 2f;
        string now = KeyModeName(key);
        yield return ("Auto", key with { Mode = ParticleKeyMode.Auto }, now == "Auto");
        yield return ("Free Smooth", Held(ParticleKeyMode.Free, smooth, smooth), now == "Free Smooth");
        yield return ("Flat", Held(ParticleKeyMode.Free, 0f, 0f), now == "Flat");
        yield return ("Broken", Held(ParticleKeyMode.Broken, slopeIn, slopeOut), now == "Broken");
        yield return ("Linear", key with { Mode = ParticleKeyMode.Linear }, now == "Linear");
        yield return ("Constant", key with { Mode = ParticleKeyMode.Constant }, now == "Constant");
    }

    /// <summary>The menu a right click on a curve's key opens: its modes, and Delete Key.</summary>
    private void DrawKeyMenu(ParticleNumberRow row, IReadOnlyList<ParticleKey> editing, int at, bool second)
    {
        foreach ((string label, ParticleKey made, bool on) in KeyModes(editing, at))
        {
            if (Buttons.MenuItem(label, null, on))
            {
                row.SetCurve([.. editing.Select((each, index) => index == at ? made : each)], second);
            }

            _inspectorPlaces[$"particle:{row.Code}.key.{label}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        ImGui.Separator();
        if (Buttons.MenuItem("Delete Key", null, false, editing.Count > 1))
        {
            row.SetCurve([.. editing.Where((_, index) => index != at)], second);
            _particleKey = (row.Code, second, -1);
        }

        _inspectorPlaces[$"particle:{row.Code}.key.Delete"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    /// <summary>
    /// The curve's keys with key <paramref name="at"/>'s handle — out, or in — dragged to <paramref name="to"/>:
    /// its slope the way to there, and its weight how far toward the key that side it is; the other
    /// handle tilted with it, unless the key is Broken.
    /// </summary>
    internal static IReadOnlyList<ParticleKey> Tilted(IReadOnlyList<ParticleKey> keys, int at, bool outSide, (float Time, float Value) to)
    {
        ParticleKey key = keys[at];
        float span = outSide ? (at + 1 < keys.Count ? keys[at + 1].Time - key.Time : 1f) : (at > 0 ? key.Time - keys[at - 1].Time : 1f);
        span = MathF.Max(span, 1e-4f);
        float reach = MathF.Max(outSide ? to.Time - key.Time : key.Time - to.Time, ParticleCurves.LeastWeight * span);
        float weight = Math.Clamp(reach / span, ParticleCurves.LeastWeight, 1f);
        float slope = outSide ? (to.Value - key.Value) / reach : (key.Value - to.Value) / reach;

        bool broken = key.Mode == ParticleKeyMode.Broken;
        ParticleKey made = key with
        {
            Mode = broken ? ParticleKeyMode.Broken : ParticleKeyMode.Free,
            InSlope = outSide && broken ? ParticleCurves.SlopeIn(keys, at) : slope,
            OutSlope = !outSide && broken ? ParticleCurves.SlopeOut(keys, at) : slope,
            InWeight = outSide ? ParticleCurves.WeightIn(keys, at) : weight,
            OutWeight = outSide ? weight : ParticleCurves.WeightOut(keys, at),
        };
        return [.. keys.Select((each, index) => index == at ? made : each)];
    }

    /// <summary>
    /// The grid two curves fit: from the lowest they reach, along them and at their keys, to the
    /// highest; a flat curve from nought to it, and nought to one for none or a flat nought.
    /// </summary>
    internal static (float Bottom, float Top) Fitted(IReadOnlyList<ParticleKey> curve, IReadOnlyList<ParticleKey> other)
    {
        List<float> values = [.. curve.Concat(other).Select(key => key.Value)];
        foreach (IReadOnlyList<ParticleKey> each in new[] { curve, other }.Where(keys => keys.Count > 0))
        {
            for (int step = 0; step <= 64; step++)
            {
                values.Add(ParticleCurves.At(each, step / 64f));
            }
        }

        if (values.Count == 0)
        {
            return (0f, 1f);
        }

        float low = values.Min();
        float high = values.Max();
        if (high - low > 1e-4f * MathF.Max(1f, MathF.Abs(high)))
        {
            return (low, high);
        }

        return high > 0f ? (0f, high) : high < 0f ? (high, 0f) : (0f, 1f);
    }

    /// <summary>A curve drawn across a box from <paramref name="low"/> at its bottom to <paramref name="high"/> at its top; the space between it and <paramref name="other"/> shaded.</summary>
    private static void DrawCurveLine(ImDrawListPtr draw, Vector2 min, Vector2 size, IReadOnlyList<ParticleKey> keys, float low, float high, Vector4 color, IReadOnlyList<ParticleKey>? other)
    {
        const int Steps = 48;
        float span = high - low < 1e-6f ? 1f : high - low;
        Vector2 At(IReadOnlyList<ParticleKey> curve, float t) =>
            new(min.X + (t * size.X), min.Y + Math.Clamp((high - ParticleCurves.At(curve, t)) / span, 0f, 1f) * size.Y);

        if (other is not null)
        {
            for (int step = 0; step < Steps; step++)
            {
                float t0 = step / (float)Steps;
                float t1 = (step + 1) / (float)Steps;
                draw.AddQuadFilled(At(keys, t0), At(keys, t1), At(other, t1), At(other, t0), ImGui.GetColorU32(color with { W = 0.2f }));
            }
        }

        for (int step = 0; step < Steps; step++)
        {
            draw.AddLine(At(keys, step / (float)Steps), At(keys, (step + 1) / (float)Steps), ImGui.GetColorU32(color), 1.5f);
        }
    }

    /// <summary>A gradient, or two, drawn in the row; a click opens its editor under the row.</summary>
    private void DrawGradientRow(ParticleColorRow row, Vector2 size)
    {
        bool two = row.Mode == "RandomBetweenGradients";
        Vector2 min = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton("##preview", size))
        {
            ImGui.OpenPopup("##gradient");
            _particleKey = null;
        }

        _inspectorPlaces[$"particle:{row.Code}.gradient"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Edit the gradient");
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        if (two)
        {
            float half = size.Y / 2f;
            DrawGradientBar(draw, min, new Vector2(size.X, half), row.Gradient);
            DrawGradientBar(draw, min with { Y = min.Y + half }, new Vector2(size.X, half), row.OtherGradient);
        }
        else
        {
            DrawGradientBar(draw, min, size, row.Gradient);
        }

        PlaceParticlePopup(two ? "gradients" : "gradient", min, min + size);
        if (ImGui.BeginPopup("##gradient"))
        {
            DrawGradientEditor(row, two);
            _particlePopups[two ? "gradients" : "gradient"] = ImGui.GetWindowSize();
            ImGui.EndPopup();
        }
    }

    /// <summary>
    /// The gradient editor: the gradient, or two, with a mark under each key; a click on a mark opening
    /// its color in the Inspector's picker, and a drag moving it; a click on the gradient adding a key of
    /// the color there and opening it; a right click on a mark taking it away; the key picked shown
    /// beside its time.
    /// </summary>
    private void DrawGradientEditor(ParticleColorRow row, bool two)
    {
        _particleDrawn.Add(row.Part.Choice);
        for (int which = 0; which < (two ? 2 : 1); which++)
        {
            bool second = which == 1;
            IReadOnlyList<GradientKey> keys = second ? row.OtherGradient : row.Gradient;
            ImGui.PushID(which);
            // The strip reaches a mark's width past the gradient's ends, so a mark at either end is taken whole.
            const float MarkHalf = 6f;
            Vector2 min = ImGui.GetCursorScreenPos() + new Vector2(MarkHalf, 0f);
            var size = new Vector2(CurveEditorSize.X - (2f * MarkHalf), 26f);
            ImGui.InvisibleButton("##strip", new Vector2(CurveEditorSize.X, GradientStripHeight), ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
            bool hovered = ImGui.IsItemHovered();
            _inspectorPlaces[$"particle:{row.Code}.bar{which}"] = (min, min + size);
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            DrawGradientBar(draw, min, size, keys);

            // A mark under each key, which the whole of takes it.
            float markTop = min.Y + size.Y + 2f;
            Vector2 mouse = ImGui.GetIO().MousePos;
            bool onBar = mouse.Y >= min.Y && mouse.Y < min.Y + size.Y;
            int near = -1;
            float nearest = KeyReach;
            for (int index = 0; index < keys.Count; index++)
            {
                float away = MathF.Abs(mouse.X - (min.X + (keys[index].Time * size.X)));
                if (away <= nearest && mouse.Y >= markTop - 2f && mouse.Y <= markTop + MarkHeight)
                {
                    near = index;
                    nearest = away;
                }
            }

            int chosen = _particleKey is { } key && key.Row == row.Code && key.Second == second && key.Key < keys.Count ? key.Key : -1;
            for (int index = 0; index < keys.Count; index++)
            {
                float x = min.X + (keys[index].Time * size.X);
                bool lit = index == chosen || index == near;
                draw.AddTriangleFilled(new Vector2(x, markTop), new Vector2(x - 6f, markTop + 8f), new Vector2(x + 6f, markTop + 8f), ImGui.GetColorU32(lit ? Vector4.One : new Vector4(0.6f, 0.6f, 0.6f, 1f)));
                draw.AddRectFilled(new Vector2(x - 6f, markTop + 8f), new Vector2(x + 6f, markTop + MarkHeight), ImGui.GetColorU32(keys[index].Color with { W = 1f }));
                draw.AddRect(new Vector2(x - 6f, markTop + 8f), new Vector2(x + 6f, markTop + MarkHeight), ImGui.GetColorU32(lit ? Vector4.One : new Vector4(0.6f, 0.6f, 0.6f, 1f)));
                _inspectorPlaces[$"particle:{row.Code}.mark{which}.{index}"] = (new Vector2(x - 2f, markTop + 10f), new Vector2(x + 2f, markTop + 14f));
            }

            string slot = $"key{which}";
            if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                if (near >= 0)
                {
                    _particleKey = (row.Code, second, near);
                    _particleDragged = (row.Code, second, near);
                    _particlePressed = mouse;
                }
                else if (onBar)
                {
                    float time = Math.Clamp((mouse.X - min.X) / size.X, 0f, 1f);
                    row.SetGradient([.. keys, new GradientKey(time, ParticleCurves.At(keys, time))], second);
                    _particleKey = (row.Code, second, keys.Count(each => each.Time < time));
                    _particleOpen = $"particle:{row.Code}.{slot}";
                }
            }

            if (_particleDragged is { } dragged && dragged.Row == row.Code && dragged.Second == second)
            {
                if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && dragged.Key < keys.Count)
                {
                    // A drag once it has gone a few pixels; until then it is a click.
                    if (Vector2.Distance(mouse, _particlePressed) > 3f)
                    {
                        float earliest = dragged.Key > 0 ? keys[dragged.Key - 1].Time + 0.001f : 0f;
                        float latest = dragged.Key < keys.Count - 1 ? keys[dragged.Key + 1].Time - 0.001f : 1f;
                        float time = Math.Clamp((mouse.X - min.X) / size.X, earliest, latest);
                        row.SetGradient([.. keys.Select((each, at) => at == dragged.Key ? each with { Time = time } : each)], second);
                        _particleHolding.Add(row.Part.Choice);
                    }
                }
                else
                {
                    if (Vector2.Distance(mouse, _particlePressed) <= 3f)
                    {
                        _particleOpen = $"particle:{row.Code}.{slot}";
                    }

                    _particleDragged = null;
                }
            }

            if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right) && near >= 0 && keys.Count > 1)
            {
                row.SetGradient([.. keys.Where((_, at) => at != near)], second);
                _particleKey = null;
            }

            ImGui.PopID();
        }

        DrawGradientKeyRow(row);
    }

    /// <summary>
    /// The gradient editor's line for the key picked, of either gradient: its color, as every color in
    /// the Inspector is picked; its time, kept between the keys either side; and Delete, while it is not
    /// the only key. There while none is, to keep the editor's size, with nothing to edit; Delete
    /// deletes the key picked too.
    /// </summary>
    private void DrawGradientKeyRow(ParticleColorRow row)
    {
        bool second = _particleKey is { } key && key.Row == row.Code && key.Second;
        IReadOnlyList<GradientKey> keys = second ? row.OtherGradient : row.Gradient;
        int chosen = _particleKey is { } picked && picked.Row == row.Code && picked.Key >= 0 && picked.Key < keys.Count ? picked.Key : -1;
        float frame = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemSpacing.X;
        float half = (CurveEditorSize.X - frame - (2f * gap)) / 2f;
        string slot = $"key{(second ? 1 : 0)}";
        string place = $"particle:{row.Code}.{slot}";
        if (chosen >= 0)
        {
            DrawParticleSwatch(row.Swatch($"{slot}:{chosen}"), new Vector2(half, frame), place, open: _particleOpen == place);
        }
        else
        {
            Vector2 empty = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(half, frame));
            ImGui.GetWindowDrawList().AddRectFilled(empty, empty + new Vector2(half, frame), ImGui.GetColorU32(ImGuiCol.FrameBg, ImGui.GetStyle().DisabledAlpha), ImGui.GetStyle().FrameRounding);
        }

        if (_particleOpen == place)
        {
            _particleOpen = null;
        }

        ImGui.SameLine(0f, gap);
        ImGui.BeginDisabled(chosen < 0);
        float when = chosen >= 0 ? keys[chosen].Time : 0f;
        ImGui.SetNextItemWidth(half);
        if (ImGui.DragFloat("##time", ref when, 0.005f, 0f, 1f, chosen >= 0 ? "Time %.3f" : "Time") && chosen >= 0)
        {
            float earliest = chosen > 0 ? keys[chosen - 1].Time + 0.001f : 0f;
            float latest = chosen < keys.Count - 1 ? keys[chosen + 1].Time - 0.001f : 1f;
            row.SetGradient([.. keys.Select((each, at) => at == chosen ? each with { Time = Math.Clamp(when, earliest, latest) } : each)], second);
        }

        Held(row.Part.Choice);
        _inspectorPlaces[$"particle:{row.Code}.time"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine(0f, gap);
        ImGui.BeginDisabled(keys.Count <= 1);
        bool deleting = IconButton("delete", Icons.Trash, new Vector2(frame, frame));
        ImGui.EndDisabled();
        _inspectorPlaces[$"particle:{row.Code}.delete"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Delete the key");
        ImGui.EndDisabled();

        deleting |= chosen >= 0 && ImGui.IsWindowFocused() && !ImGui.IsAnyItemActive() && ImGui.IsKeyPressed(ImGuiKey.Delete, false);
        if (deleting && chosen >= 0 && keys.Count > 1)
        {
            row.SetGradient([.. keys.Where((_, at) => at != chosen)], second);
            _particleKey = null;
        }
    }

    /// <summary>
    /// A swatch of a particle color, <paramref name="size"/> big, as every color in the Inspector is
    /// shown, a click opening the Inspector's picker beside it.
    /// </summary>
    private void DrawParticleSwatch(ColorViewModel color, Vector2 size, string place, bool open = false)
    {
        ImGui.PushID(color.Name);
        Vector2 min = ImGui.GetCursorScreenPos();
        Vector2 max = min + size;
        bool clicked = ImGui.InvisibleButton("##swatch", size);
        _inspectorPlaces[place] = (min, max);
        Swatch(ImGui.GetWindowDrawList(), min, max, color.Value, color.ShowsAlpha, color.Hdr, color.Mixed);
        Tooltips.ForItem(color.Mixed ? MixedTip : Described(color.Value, color.ShowsAlpha, color.Hdr));
        if (clicked || open)
        {
            _picker?.Close();
            _picker = new ColorPickerViewModel(color, _sliders);
            ImGui.OpenPopup(PickerPopup);
        }

        if (_picker is { } picker && ReferenceEquals(picker.Color, color))
        {
            DrawPicker(picker, (min, max));
        }

        ImGui.PopID();
    }

    /// <summary>
    /// Puts the particle editor of <paramref name="kind"/> where it is opened, as the Inspector's color
    /// picker is put: under the row from <paramref name="min"/> to <paramref name="max"/> where it fits
    /// on the window's screen, above it where it does not, and moved in from the side it would run off.
    /// As big as it was last drawn; the first time, as big as it is likely to be.
    /// </summary>
    private void PlaceParticlePopup(string kind, Vector2 min, Vector2 max)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        float line = ImGui.GetFrameHeight() + style.ItemSpacing.Y;
        Vector2 size = _particlePopups.TryGetValue(kind, out Vector2 drawn)
            ? drawn
            : (style.WindowPadding * 2f) + new Vector2(CurveEditorSize.X, kind switch
            {
                "curve" => CurveEditorSize.Y + style.ItemSpacing.Y + (3f * line),
                "gradients" => (2f * (GradientStripHeight + style.ItemSpacing.Y)) + line,
                _ => GradientStripHeight + style.ItemSpacing.Y + line,
            });
        ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
        ImGui.SetNextWindowPos(OnScreen(min, max, size, viewport.WorkPos, viewport.WorkSize));
    }

    /// <summary>
    /// Where a window <paramref name="size"/> big opened from the row from <paramref name="min"/> to
    /// <paramref name="max"/> goes, on a screen whose room is <paramref name="room"/> from
    /// <paramref name="corner"/>: under the row where it fits, above it where it does not, and moved in
    /// from the side it would run off, a margin from every edge.
    /// </summary>
    internal static Vector2 OnScreen(Vector2 min, Vector2 max, Vector2 size, Vector2 corner, Vector2 room)
    {
        const float Margin = 8f;
        float bottom = corner.Y + room.Y - Margin;
        float right = corner.X + room.X - Margin;
        float below = max.Y + 2f;
        float top = below + size.Y <= bottom ? below : MathF.Max(corner.Y + Margin, min.Y - 2f - size.Y);
        float left = MathF.Max(corner.X + Margin, MathF.Min(min.X, right - size.X));
        return new Vector2(left, top);
    }

    /// <summary>A gradient across a box, over a checker where it can be seen through.</summary>
    private static void DrawGradientBar(ImDrawListPtr draw, Vector2 min, Vector2 size, IReadOnlyList<GradientKey> keys)
    {
        const int Steps = 32;
        Checker(draw, min, min + size);
        for (int step = 0; step < Steps; step++)
        {
            float t0 = step / (float)Steps;
            float t1 = (step + 1) / (float)Steps;
            uint left = ImGui.GetColorU32(ParticleCurves.At(keys, t0));
            uint right = ImGui.GetColorU32(ParticleCurves.At(keys, t1));
            draw.AddRectFilledMultiColor(new Vector2(min.X + (t0 * size.X), min.Y), new Vector2(min.X + (t1 * size.X), min.Y + size.Y), left, right, right, left);
        }

        draw.AddRect(min, min + size, ImGui.GetColorU32(ImGuiCol.Border));
    }
}
