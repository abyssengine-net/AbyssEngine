using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The Inspector's fields: a component drawn field by field, each by its kind — numbers, sliders,
/// angles, choices, words, pairs, layers, gradients and the rest.
/// </summary>
internal sealed partial class Panels
{
    private void DrawComponent(ComponentViewModel component)
    {
        ImGui.PushID(unchecked((int)component.Id.Value));

        if (ImGui.CollapsingHeader(component.Name, ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (component.Missing)
            {
                MissingNote(component.Note);
            }
            else if (component.Note.Length > 0)
            {
                Said(component.Note);
            }

            PluginNote(component.Said);

            // Shown grayed and not editable, as a value that is not the person's to set: Bevy would
            // put an edit back on the next frame, and what is kept for a component nothing declares
            // is for when something does.
            ImGui.BeginDisabled(component.Computed || component.Missing);

            // Every field as a number, whatever its attributes said, and named as its code names it.
            foreach (FieldViewModel field in component.Fields)
            {
                DrawField(field, field.Name, raw: true);
            }

            foreach (ChoiceViewModel choice in component.Choices)
            {
                DrawChoice(choice, raw: true);
            }

            ImGui.EndDisabled();
        }

        ImGui.PopID();
    }

    /// <summary>
    /// A rotation as three angles in degrees, laid out as a vector row is: its name, then three
    /// boxes, each after its axis.
    /// </summary>
    /// <remarks>
    /// Half a degree for each pixel dragged, and two decimal places shown, as a number read out of a
    /// quaternion that went through an <c>f32</c> is 29.999998 and means 30. What is typed is kept
    /// as typed, to the precision it was typed; only the display rounds.
    /// </remarks>
    private static unsafe void DrawAngles(AnglesRow row)
    {
        ImGui.PushID(row.Label);

        float width = Named(row.Label, null, code: row.Code);
        Copies(row);
        float spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        float each = (width - (spacing * 2f)) / 3f;
        bool active = false;

        for (int axis = 0; axis < 3; axis++)
        {
            if (axis > 0)
            {
                ImGui.SameLine(0f, spacing);
            }

            ImGui.PushID(axis);
            ImGui.SetNextItemWidth(Axis(row.Labels[axis], each));

            double value = row[axis];
            if (ImGui.DragScalar("##angle", ImGuiDataType.Double, (IntPtr)(&value), 0.5f, IntPtr.Zero, IntPtr.Zero, row.IsMixed(axis) ? Mixed : "%.2f"))
            {
                row.Set(axis, value);
            }

            active |= ImGui.IsItemActive();
            Copies(row.Axis(axis));

            // Through Tooltips like every tooltip in the editor: this one, at the editor's right-hand
            // edge, was the one a person found stretched across a window of its own.
            Tooltips.ForItem($"{row.Labels[axis]}, degrees");

            ImGui.PopID();
        }

        row.Editing = active;
        ImGui.PopID();
    }

    /// <summary>
    /// A rotation in a plane as one angle, in degrees: half a degree for each pixel dragged, two
    /// decimal places shown, as <see cref="DrawAngles"/> shows each of its three; tinted as a field
    /// the Animation window's clip shows is, and marked with the stylesheet rule that sets it.
    /// </summary>
    private unsafe void DrawTurn(TurnRow row)
    {
        ImGui.PushID(row.Code);
        ImGui.BeginDisabled(row.Computed);
        bool animated = row.Animated;
        float from = Animated(animated);

        s_rowRule = RuleAt(row.Component, row.Code);
        float width = Named(row.Label, "Degrees, clockwise", code: row.Code);
        s_rowRule = null;
        Copies(row);
        ImGui.SetNextItemWidth(width);
        double value = row.Degrees;
        if (ImGui.DragScalar("##turn", ImGuiDataType.Double, (IntPtr)(&value), 0.5f, IntPtr.Zero, IntPtr.Zero, row.Mixed ? Mixed : "%.2f"))
        {
            row.Set(value);
        }

        row.Editing = ImGui.IsItemActive();
        _inspectorPlaces[$"turn:{row.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Copies(row);
        Tooltips.ForItem("Degrees, clockwise");

        Animated(animated, from);
        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>What the pointer resting on Projection says.</summary>
    private const string ProjectionTip =
        "Perspective draws what is further away smaller. Orthographic draws everything its own size, as a plan does.";

    /// <summary>What the pointer resting on Field of View says, below what the code calls it.</summary>
    private const string FieldOfViewTip = "How much the camera sees from top to bottom, in degrees. Bevy keeps it in radians.";

    /// <summary>What the pointer resting on Size says, below what the code keeps it as.</summary>
    private const string SizeTip =
        "Half the height the camera sees, in world units. Bevy keeps it as a height that stays whatever the view's size.";

    /// <summary>What the pointer resting on Clipping Planes says.</summary>
    private const string PlanesTip = "How near the camera drawing starts, and how far from it drawing stops, in world units.";

    /// <summary>
    /// A camera's projection: the list, then Field of View or Size, then Clipping Planes, Near above
    /// Far; see <see cref="ProjectionRow"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Field of View is a slider between the ends of <see cref="ProjectionRow.FieldOfViewRange"/>,
    /// and Size and the planes are numbers dragged as any other is. Near and Far are written in a
    /// column as wide as the wider of the two, so their boxes line up.
    /// </para>
    /// <para>
    /// The list open, or any of the numbers held, holds the projection against the world, as an
    /// enum's list does.
    /// </para>
    /// </remarks>
    private static unsafe void DrawProjection(ProjectionRow row)
    {
        ImGui.PushID(row.Code);
        ImGui.BeginDisabled(row.Computed);

        float width = Named(row.Label, ProjectionTip, code: row.Code);
        Copies(row.Projection);
        string? chosen = row.Mixed ? null : row.Variant;
        ImGui.SetNextItemWidth(width);
        bool held = ImGui.BeginCombo("##projection", chosen is null ? Mixed : Words.Of(chosen));

        if (!held)
        {
            Copies(row.Projection);
        }
        else
        {
            foreach (ChoiceVariant variant in row.Variants)
            {
                bool now = variant.Name == chosen;
                ImGuiSelectableFlags flags = ChoiceViewModel.CanChoose(variant) ? ImGuiSelectableFlags.None : ImGuiSelectableFlags.Disabled;

                if (Buttons.Selectable($"{Words.Of(variant.Name)}##{variant.Name}", now, flags))
                {
                    row.Choose(variant.Name);
                }

                if (now)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        // Neither while the cameras picked are different projections.
        if (!row.Mixed && row.FieldOfView is { } fov)
        {
            float room = Named("Field of View", FieldOfViewTip, code: "fov");
            Copies(row.FieldOfViewPart);
            ImGui.SetNextItemWidth(room);
            double degrees = fov;

            if (SliderAndNumber("##fov", FieldKind.F32, &degrees, ProjectionRow.FieldOfViewRange, row.FieldOfViewMixed, row.FieldOfViewPart, null, out bool sliding))
            {
                row.SetFieldOfView(degrees);
            }

            held |= sliding;
        }
        else if (!row.Mixed && row.Size is { } size)
        {
            float room = Named("Size", SizeTip, code: "scaling_mode");
            Copies(row.SizePart);
            ImGui.SetNextItemWidth(room);

            if (Drag("##size", ref size, row.SizeMixed))
            {
                row.SetSize(size);
            }

            held |= ImGui.IsItemActive();
            Copies(row.SizePart);
        }

        if (row.Near is { } near && row.Far is { } far)
        {
            float column = MathF.Max(ImGui.CalcTextSize("Near").X, ImGui.CalcTextSize("Far").X) + ImGui.GetStyle().ItemInnerSpacing.X;
            held |= Plane(Named("Clipping Planes", PlanesTip), "Near", column, near, row.NearMixed, row.SetNear, row.NearPart);
            held |= Plane(Named(string.Empty, null), "Far", column, far, row.FarMixed, row.SetFar, row.FarPart);
        }

        row.Editing = held;
        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>One clipping plane: its name in a column of its own, then its distance.</summary>
    /// <param name="width">What is left of the row past its name.</param>
    /// <param name="name">Near or Far.</param>
    /// <param name="column">How wide the column for the name is.</param>
    /// <param name="distance">The distance shown.</param>
    /// <param name="mixed">Whether the cameras picked differ in it, so it is a dash.</param>
    /// <param name="set">What a distance dragged or typed is given to.</param>
    /// <param name="copies">What Copy and Paste on its name or its box reach.</param>
    /// <returns>Whether its box is held.</returns>
    private static bool Plane(float width, string name, float column, double distance, bool mixed, Action<double> set, ICopyable copies)
    {
        float start = ImGui.GetCursorPosX();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(name);
        Copies(copies);
        ImGui.SameLine(start + column);
        ImGui.SetNextItemWidth(MathF.Max(1f, width - column));

        if (Drag($"##{name}", ref distance, mixed))
        {
            set(distance);
        }

        bool held = ImGui.IsItemActive();
        Copies(copies);
        Tooltips.ForItem(name);
        return held;
    }

    /// <summary>
    /// The column for a row's name: 45% of the row's width less 40 pixels, and never under 120.
    /// </summary>
    /// <remarks>
    /// Less than half the row, so the value has more of a narrow panel, and the inspector here is
    /// narrow by default.
    /// </remarks>
    /// <param name="width">The row's width, from the panel's left-hand edge to its right.</param>
    internal static float NameWidth(float width) => MathF.Max(MathF.Ceiling(width * 0.45f) - 40f, 120f);

    /// <summary>How far past the name column a row's value starts: two pixels.</summary>
    private const float NameGap = 2f;

    /// <summary>
    /// A row's name, in a column down the left of the inspector, and the rest of the row for what it
    /// holds; see <see cref="NameWidth"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>An indented row's name moves in and its value does not</b>, so the numbers under an enum's
    /// variant line up with every other row's.
    /// </para>
    /// <para>
    /// <b>A name longer than its column is cut at the column's edge</b>, and the pointer resting on
    /// it shows the whole of it above the field's tooltip. The name is a space of its own to the
    /// library, the width of the column, so its tooltip never comes up over the value beside it.
    /// </para>
    /// <para>
    /// <b>A name written as words says what the code calls it</b>, when the pointer rests on it:
    /// <i>Shadow Depth Bias</i> is <c>shadow_depth_bias</c> to a script. See <see cref="NameTip"/>.
    /// </para>
    /// </remarks>
    /// <param name="name">What the row is called.</param>
    /// <param name="tooltip">What the pointer resting on the name shows, or null for nothing.</param>
    /// <param name="text">
    /// Whether what it holds is a line of text rather than a box, so the row is a line of text
    /// high: a surface's texture slots, listed compactly.
    /// </param>
    /// <param name="code">What the code calls the row, where <paramref name="name"/> is written as words.</param>
    /// <returns>How wide the value is: the rest of the row, which the cursor is now at the start of.</returns>
    private static float Named(string name, string? tooltip, bool text = false, string? code = null)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        float left = ImGui.GetWindowPos().X + ImGui.GetCursorStartPos().X;
        float right = at.X + ImGui.GetContentRegionAvail().X - s_rowEnd;
        float value = left + NameWidth(right - left) + NameGap;
        float height = text ? ImGui.GetTextLineHeight() : ImGui.GetFrameHeight();
        float room = MathF.Max(0f, value - NameGap - at.X);

        // A row a stylesheet's rule sets is marked by a dot at the end of its name; one an instance
        // changed of its prefab, by a dot in the prefab's teal there.
        UiRule? ruled = s_rowRule;
        RowChange? changed = ruled is null ? s_rowChanged : null;
        const float Dot = 3f;
        float written = ruled is null && changed is null ? room : MathF.Max(0f, room - (4f * Dot));

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(at, new Vector2(at.X + written, at.Y + height), true);
        draw.AddText(new Vector2(at.X, at.Y + (text ? 0f : ImGui.GetStyle().FramePadding.Y)), ImGui.GetColorU32(ImGuiCol.Text), name);
        draw.PopClipRect();

        if (ruled is not null)
        {
            RuleDot(draw, new Vector2(at.X + room - (2f * Dot), at.Y + (height / 2f)), ruled);
        }
        else if (changed is not null)
        {
            draw.AddCircleFilled(new Vector2(at.X + room - (2f * Dot), at.Y + (height / 2f)), Dot, ImGui.ColorConvertFloat4ToU32(PrefabColor));
        }

        ImGui.Dummy(new Vector2(room, height));

        if (ruled is not null)
        {
            RuleMarked(ruled);
        }
        else if (changed is { } own)
        {
            // Called as the row is, which the row's menu reverts it as too.
            s_rowChanged = own with { Title = name };
            ChangedMarked(s_rowChanged.Value);
        }

        // Asked first, so a row nobody is pointing at writes nothing every frame.
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip))
        {
            string? tip = NameTip(name, code, tooltip, ImGui.CalcTextSize(name).X > written);
            string? marked = ruled is not null ? RuleTip(ruled) : changed is not null ? PrefabChangedTip : null;
            Tooltips.ForItem(marked is null ? tip : string.Join('\n', new[] { tip, marked }.Where(line => line is not null)));
        }

        ImGui.SameLine(0f, NameGap);
        return MathF.Max(1f, right - value);
    }

    /// <summary>What resting on a row an instance changed of its prefab says of the mark.</summary>
    private const string PrefabChangedTip = "Changed in this instance: its prefab says otherwise. Click to revert it to the prefab's";

    /// <summary>
    /// What a row's name does as the mark of a change of the prefab's: kept for a test to find, a
    /// hand over it, and clicked, Revert offered.
    /// </summary>
    private static void ChangedMarked(RowChange changed)
    {
        s_changedMarks[$"changed:{changed.Component}/{changed.Path}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
        {
            s_changedClicked = changed;
        }
    }

    /// <summary>
    /// What the item just drawn — a row's name, a pair's heading — does as the mark of a rule that
    /// sets what it names: noted as drawn, so the rule is not listed again after the sections; found
    /// by a test; a hand over it; and clicked, the rule opened.
    /// </summary>
    private static void RuleMarked(UiRule ruled)
    {
        s_ruledRows.Add(RuleKey(ruled.Component, ruled.Path));
        s_ruleMarks[$"rule:{ruled.ComponentName}.{ruled.Path}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
        {
            s_ruleClicked = (ruled, ImGui.GetIO().KeyCtrl);
        }
    }

    /// <summary>
    /// The mark of a rule setting a row: a violet dot, or, where the element sets the field over the
    /// rule, a violet ring — the rule is there and its own value is what is drawn.
    /// </summary>
    private static void RuleDot(ImDrawListPtr draw, Vector2 center, UiRule ruled)
    {
        const float Dot = 3f;
        uint color = ImGui.ColorConvertFloat4ToU32(RuleColor);
        if (ruled.Overridden)
        {
            draw.AddCircle(center, Dot, color, 0, 1.5f);
        }
        else
        {
            draw.AddCircleFilled(center, Dot, color);
        }
    }

    /// <summary>The rule of a stylesheet the row being drawn is set by, which its name marks; null while none is.</summary>
    private static UiRule? s_rowRule;

    /// <summary>
    /// What the row being drawn shows that the entity changed of its prefab, which its name is marked
    /// with; null while it shows nothing changed, or no row is being drawn.
    /// </summary>
    private static RowChange? s_rowChanged;

    /// <summary>A field an instance changed of its prefab, as a row shows it: the component's name, the field's path, and what the row is called.</summary>
    private readonly record struct RowChange(string Component, string Path, string Title);

    /// <summary>Where each row an instance changed was marked this frame, for a test to find: <c>changed:</c>, the component's name, a slash and the path.</summary>
    private static readonly Dictionary<string, (Vector2 Min, Vector2 Max)> s_changedMarks = new(StringComparer.Ordinal);

    /// <summary>The change whose mark was clicked this frame, or null.</summary>
    private static RowChange? s_changedClicked;

    /// <summary>The change a row's menu asked to revert this frame, or null.</summary>
    private static RowChange? s_revertAsked;

    /// <summary>What the prefab a change is reverted to is called, as Revert says it: <c>Revert to Chest</c>.</summary>
    private static string s_revertTo = "Prefab";

    /// <summary>The prefabs a change of the inspected entity's instance can be applied to, as Apply names them: its own, then each it is a variant of.</summary>
    private static IReadOnlyList<PrefabTarget> s_applyTargets = [];

    /// <summary>The change a menu asked to apply this frame, and where to, or null.</summary>
    private static (RowChange Change, PrefabTarget Into)? s_applyAsked;

    /// <summary>The instance the inspected entity is the top of or is in, or null for none.</summary>
    private EntityViewModel? InspectedInstance() =>
        _editor.Hierarchy.RowOf(_editor.Inspector.Entity) is { } row ? _editor.Hierarchy.InstanceOf(row) : null;

    /// <summary>
    /// Apply to each prefab a change of the inspected entity's instance can go to, under its Revert: the
    /// instance's own, then each it is a variant of; one grayed item, saying why, for a model's.
    /// </summary>
    private static void ApplyItems(RowChange changed, string place)
    {
        if (s_applyTargets.Count == 0)
        {
            Menus.Item($"Apply to {s_revertTo}", Icons.Plus, enabled: false);
            Tooltips.ForItem(NoApply);
            return;
        }

        foreach (PrefabTarget target in s_applyTargets)
        {
            if (Menus.Item($"Apply to {target.Name}", Icons.Plus))
            {
                s_applyAsked = (changed, target);
            }

            (place.StartsWith("changed", StringComparison.Ordinal) ? s_applyPlaces : s_copyItems)[$"{place}{target.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }
    }

    /// <summary>Where each Apply of a change's mark's menu was drawn this frame: <c>changed:apply:</c> and a prefab's name.</summary>
    private static readonly Dictionary<string, (Vector2 Min, Vector2 Max)> s_applyPlaces = new(StringComparer.Ordinal);

    /// <summary>What Revert names the prefab a change is taken back to as the last frame said it, for a test to read.</summary>
    internal static string RevertsTo => s_revertTo;

    /// <summary>The change each row with a menu shows, by what the menu copies and pastes.</summary>
    private static readonly Dictionary<ICopyable, RowChange> s_copyChanged = [];

    /// <summary>The change whose mark was clicked last, which its menu reverts.</summary>
    private RowChange? _reverting;

    /// <summary>
    /// What a row of <paramref name="component"/> at <paramref name="path"/> shows that the entity
    /// changed of its prefab, or null for nothing: what marks its name.
    /// </summary>
    private RowChange? ChangedAt(ComponentId component, string path) =>
        _editor.Inspector.ChangesPrefab(component, path) && _editor.Inspector.NameOfComponent(component) is { } name
            ? new RowChange(name, path, path)
            : null;

    /// <summary>What the prefab the inspected entity's changes are taken back to is called: its instance's, or Prefab while that is not known.</summary>
    private string RevertedTo() =>
        _editor.Hierarchy.RowOf(_editor.Inspector.Entity) is { } row
        && _editor.Hierarchy.InstanceOf(row) is { } instance
        && _editor.PrefabNamed(instance) is { } names
            ? names.Name
            : "Prefab";

    /// <summary>What the hierarchy calls an entity, for a field holding one; null for one it does not list.</summary>
    private static Func<ulong, string?>? s_entityNamed;

    /// <summary>An entity as a field holding one shows it: the hierarchy's name for it, or its index and generation where it lists none.</summary>
    private static string EntityShown(ulong entity) =>
        s_entityNamed?.Invoke(entity) ?? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Entity {entity & 0xFFFF_FFFF}v{entity >> 32}");

    /// <summary>The rules a row's name was marked with this frame, by <see cref="RuleKey"/>.</summary>
    private static readonly HashSet<string> s_ruledRows = new(StringComparer.Ordinal);

    /// <summary>Where each row a rule sets had its name this frame, for a test to find: <c>rule:</c>, the component's name, a dot and the path.</summary>
    private static readonly Dictionary<string, (Vector2 Min, Vector2 Max)> s_ruleMarks = new(StringComparer.Ordinal);

    /// <summary>The rule whose mark was clicked this frame, and whether Ctrl was held, to open its sheet; null for none.</summary>
    private static (UiRule Rule, bool Ctrl)? s_ruleClicked;

    /// <summary>The color a rule of a stylesheet is marked in: a violet none of the inspector's others is.</summary>
    private static readonly Vector4 RuleColor = new(0.77f, 0.61f, 0.94f, 1f);

    /// <summary>What resting on a row a rule sets says of the rule: which it is, where, what it gives, and that it wins.</summary>
    internal static string RuleTip(UiRule rule)
    {
        string which = rule.Selector is { } selector ? $"{selector} in {rule.Sheet}, line {rule.Line}" : $"a rule of {rule.Sheet}";
        return rule.Overridden
            ? $"Set on this element over {which}, which gives {rule.Value}: its own value is what is drawn. Click to revert to the rule or go to it; Ctrl+click to open the sheet at it."
            : $"Set by {which}, to {rule.Value}: the rule is what is drawn. Setting it here sets it over the rule, for this element. Click to edit the rule; Ctrl+click to open the sheet at it.";
    }

    /// <summary>What the pointer resting on a row's name shows, or null for nothing.</summary>
    /// <remarks>
    /// A line for each thing the name does not already say, in this order: the whole name, when it
    /// is cut; what the code calls it, when that is not what is written; and the field's tooltip.
    /// </remarks>
    /// <param name="name">What the row is called on screen.</param>
    /// <param name="code">What the code calls it, or null where the row is not a field of code.</param>
    /// <param name="tooltip">The field's own tooltip, or null.</param>
    /// <param name="cut">Whether the name is longer than its column.</param>
    internal static string? NameTip(string name, string? code, string? tooltip, bool cut)
    {
        string?[] lines = [cut ? name : null, code != name ? code : null, tooltip];
        string joined = string.Join('\n', lines.Where(line => !string.IsNullOrEmpty(line)));
        return joined.Length == 0 ? null : joined;
    }

    /// <summary>
    /// One box's axis before it, as X, Y and Z are written before a vector's boxes, and what is left
    /// of the box's share of the row for the box itself.
    /// </summary>
    /// <remarks>
    /// A one-letter axis is written in capitals; a longer name — a struct's <c>start</c> and
    /// <c>end</c> — as it is given, which is as words but in the Debug view.
    /// </remarks>
    /// <param name="axis">The box's own name.</param>
    /// <param name="share">The box's share of the row, its axis included.</param>
    /// <returns>The width the box has.</returns>
    private static float Axis(string axis, float share)
    {
        string shown = axis.Length == 1 ? axis.ToUpperInvariant() : axis;
        float spacing = ImGui.GetStyle().ItemInnerSpacing.X;

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(shown);
        ImGui.SameLine(0f, spacing);
        return MathF.Max(1f, share - ImGui.CalcTextSize(shown).X - spacing);
    }

    /// <summary>A switch, as a row: its name, then its box, a bar in it where the entities picked differ.</summary>
    /// <param name="copies">What Copy and Paste on its name or its box reach, or null for nothing.</param>
    /// <returns>Whether it was switched this frame.</returns>
    private static bool Switch(string name, ref bool value, string? tooltip = null, string? code = null, bool mixed = false, ICopyable? copies = null)
    {
        Named(name, tooltip, code: code);
        Copies(copies);
        bool switched = MixedCheckbox($"##{name}", ref value, mixed);
        Copies(copies);
        return switched;
    }

    /// <summary>
    /// What a value the entities picked differ in is shown as: a dash.
    /// </summary>
    /// <remarks>
    /// A number's box is given it as its format, which Dear ImGui writes as it is, holding no number;
    /// typed into, the box has the number, as a format with none in it gives way to the type's own
    /// (Dear ImGui at <c>v1.91.6-docking</c>, <c>imgui_widgets.cpp:3615-3617</c>).
    /// </remarks>
    internal const string Mixed = "—";

    /// <summary>What the pointer resting on a dash shows.</summary>
    private const string MixedTip = "Mixed Values";

    /// <summary>
    /// Dear ImGui's flag for a value that differs among what is edited, which its checkbox draws as
    /// a bar (Dear ImGui at <c>v1.91.6-docking</c>, <c>imgui_internal.h:857</c>, drawn at
    /// <c>imgui_widgets.cpp:1195-1200</c>).
    /// </summary>
    private const ImGuiItemFlags MixedValue = (ImGuiItemFlags)(1 << 12);

    /// <summary>
    /// A checkbox, a bar in it while the entities picked differ; clicked, it gives all of them the
    /// other of what the one drawn holds.
    /// </summary>
    /// <returns>Whether it was clicked this frame.</returns>
    private static bool MixedCheckbox(string id, ref bool value, bool mixed)
    {
        if (!mixed)
        {
            return ImGui.Checkbox(id, ref value);
        }

        ImGuiNative.igPushItemFlag(MixedValue, 1);
        bool clicked = ImGui.Checkbox(id, ref value);
        ImGuiNative.igPopItemFlag();
        return clicked;
    }

    /// <summary>How much text a component's text row takes.</summary>
    private const uint ChoiceTextLimit = 4096;

    /// <summary>The text being typed into a component's text row, by the row's id, until its box is let go of.</summary>
    private (uint Id, string Text)? _choiceTextDraft;

    /// <summary>
    /// A component's text, typed in a box: what is typed is held until the box is let go of, then
    /// given to every entity picked as one change. A tuple's lone text, its <c>0</c>, is called as
    /// its component is: an element's <i>Text</i>.
    /// </summary>
    private void DrawChoiceText(ChoiceViewModel choice, string text, bool raw, string? label)
    {
        string called = label ?? (raw ? choice.Name : Words.Of(choice.Name == "0" ? choice.ComponentName : choice.Name));
        float width = Named(called, choice.Tooltip, code: choice.Name);
        uint id = ImGui.GetID("##text");
        string typed = _choiceTextDraft is { } draft && draft.Id == id ? draft.Text : choice.Mixed ? string.Empty : text;
        ImGui.SetNextItemWidth(width);
        if (ImGui.InputTextWithHint("##text", choice.Mixed ? Mixed : string.Empty, ref typed, ChoiceTextLimit))
        {
            _choiceTextDraft = (id, typed);
        }
        else if (ImGui.IsItemActivated())
        {
            _choiceTextDraft = (id, typed);
        }

        _inspectorPlaces[$"text:{choice.ComponentName}.{choice.Path}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.IsItemDeactivatedAfterEdit() && _choiceTextDraft is { } done && done.Id == id)
        {
            choice.SetText(done.Text);
        }

        if (!ImGui.IsItemActive() && _choiceTextDraft is { } left && left.Id == id)
        {
            _choiceTextDraft = null;
        }
    }

    /// <summary>
    /// An enum, as a popup: the variant it holds, a list of all of them to choose from, and under
    /// it, indented, the numbers the variant holds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A variant the engine cannot make a value of from nothing — a field of it has no default —
    /// is in the list and grayed, so a person finds out it cannot be chosen rather than whether it
    /// exists. The list open is what holds the choice against the world, as a box being typed in
    /// holds a number.
    /// </para>
    /// <para>
    /// <b>The variants are written as words</b>, <c>WindowSize</c> as <i>Window Size</i>, and so is
    /// the row's name; <paramref name="raw"/>, the Debug view, writes both as the code does.
    /// </para>
    /// </remarks>
    /// <param name="choice">The enum.</param>
    /// <param name="raw">Whether it is the Debug view's, every name as the code writes it.</param>
    /// <param name="label">What the row is called, where an editor calls it something of its own.</param>
    /// <param name="named">What the row calls a variant, where an editor calls them something of its own.</param>
    private void DrawChoice(ChoiceViewModel choice, bool raw, string? label = null, Func<string, string>? named = null)
    {
        bool animated = choice.Animated;
        float from = Animated(animated);
        DrawChoiceRow(choice, raw, label, named);
        Animated(animated, from);
    }

    /// <summary>An enum's row, as <see cref="DrawChoice"/> draws it, tint aside.</summary>
    private void DrawChoiceRow(ChoiceViewModel choice, bool raw, string? label, Func<string, string>? named)
    {
        // By its name, which for an enum that is a component is the component's: a camera's MSAA,
        // Tonemapping and Deband Dither are three in one section, each at no path.
        ImGui.PushID(choice.Name);
        named ??= Words.Of;

        // Text alone — an element's Text, its classes, a text field's value — is typed where it is
        // shown, and changed as the box is let go of, one change for all of it.
        if (choice.Text is { } text && !choice.Computed)
        {
            DrawChoiceText(choice, text, raw, label);
            ImGui.PopID();
            return;
        }

        // A choice the engine keeps itself rather than an enum — a sprite's image — has no variants
        // to pick from: it is shown as what it names, and its editor's slot changes it.
        if (choice.Variants.Count == 0)
        {
            Named(label ?? (raw ? choice.Name : Words.Of(choice.Name)), choice.Tooltip, text: true, code: choice.Name);
            Said(choice.Mixed ? Mixed : choice.Value);
            ImGui.PopID();
            return;
        }

        // A color is one swatch, in the Normal view: Bevy's color spaces are how the engine keeps
        // it, which Debug still shows, and not something a person picks a color by.
        if (!raw && choice.IsColor && choice.Color is { } whole)
        {
            DrawColor(whole, label ?? (choice.Path == "0" ? "Color" : null));
            ImGui.PopID();
            return;
        }

        // What Bevy works out inside a component somebody sets is grayed as a computed component is.
        ImGui.BeginDisabled(choice.Computed);

        // A length is its number and its unit on one row — 320 px, 50 %, auto — in the Normal view.
        if (!raw && choice.Units is { } units)
        {
            DrawLength(choice, units, label);
            ImGui.EndDisabled();
            ImGui.PopID();
            return;
        }

        // And a UI element's few, short layout lists their words side by side, the one it holds lit.
        if (!raw && choice.AsWords)
        {
            DrawWords(choice, label, named);
            ImGui.EndDisabled();
            ImGui.PopID();
            return;
        }

        // On the name, as a number's is on its label.
        float width = raw ? Named(choice.Name, null) : Named(label ?? Words.Of(choice.Name), choice.Tooltip, code: choice.Name);
        Copies(choice);

        string? chosen = choice.Mixed ? null : choice.Variant;
        ImGui.SetNextItemWidth(width);
        bool open = ImGui.BeginCombo("##variant", chosen is null ? Mixed : raw ? chosen : named(chosen));
        _inspectorPlaces[$"choice:{choice.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ChoiceIds[choice.Name] = ImGui.GetItemID();

        if (!open)
        {
            Copies(choice);
        }
        else
        {
            foreach (ChoiceVariant variant in choice.Variants)
            {
                bool now = variant.Name == chosen;
                ImGuiSelectableFlags flags = ChoiceViewModel.CanChoose(variant) ? ImGuiSelectableFlags.None : ImGuiSelectableFlags.Disabled;

                if (Buttons.Selectable(raw ? variant.Name : $"{named(variant.Name)}##{variant.Name}", now, flags))
                {
                    choice.Choose(variant.Name);
                }

                if (now)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        choice.Editing = open;

        // Different variants on the entities picked hold different numbers, so none are shown.
        if (!choice.Mixed && !raw && choice.Color is { } held)
        {
            // A variant holding a color, a camera's Custom clear color: its swatch in place of its numbers.
            ImGui.Indent();
            DrawColor(held);
            ImGui.Unindent();
        }
        else if (!choice.Mixed && choice.Fields.Count > 0)
        {
            ImGui.Indent();

            foreach (FieldViewModel field in choice.Fields)
            {
                DrawField(field, raw ? field.Name : Words.Of(field.Name), raw);
            }

            ImGui.Unindent();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    private void DrawField(FieldViewModel field) => DrawField(field, Words.Of(field.Name));

    /// <summary>A number being typed into a length holding none — auto — by its box's id, until the box is let go of.</summary>
    private (uint Id, double Number)? _lengthDraft;

    /// <summary>A fixed list's size while it is typed, by its box's id; made the list's as the box is let go of.</summary>
    private (uint Id, int Size)? _listSizeDraft;

    /// <summary>What is typed into the search over a list's named items, a node's blend shapes, by the list's name.</summary>
    private readonly Dictionary<string, string> _listSearches = new(StringComparer.Ordinal);

    /// <summary>How many named items a list holds before it shows a search over them.</summary>
    private const int ListSearchFrom = 8;

    /// <summary>
    /// A length on one row: its number, then its unit in a short list, as a stylesheet's rule shows
    /// one. Its number's box is any number's — dragged, typed, held and copied as one is — and a
    /// unit holding no number, auto, leaves a box holding none, a number typed into which gives the
    /// first unit that holds one. Where those picked hold different units the list is a dash, and a
    /// number typed is given to each in its own. The name copies the whole length, <c>320px</c>.
    /// </summary>
    private void DrawLength(ChoiceViewModel choice, IReadOnlyList<UnitChoice> units, string? label)
    {
        float width = Named(label ?? Words.Of(choice.Name), choice.Tooltip, code: choice.Name);
        Copies(choice.LengthCopy);
        LengthBox(choice, units, width);
    }

    /// <summary>A length's number and its unit's list across <paramref name="width"/>, with no name: a row's, or a pair's half; see <see cref="DrawLength"/>.</summary>
    private unsafe void LengthBox(ChoiceViewModel choice, IReadOnlyList<UnitChoice> units, float width)
    {
        float unitWidth = UnitWidth(width);
        float spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(1f, width - unitWidth - spacing));

        if (!choice.Mixed && choice.Fields.FirstOrDefault()?.Shown.FirstOrDefault() is { } box)
        {
            ImGui.PushID("number");
            Number(string.Empty, box, raw: false);
            ImGui.PopID();
        }
        else
        {
            uint id = ImGui.GetID("##none");
            bool typing = _lengthDraft is { } draft && draft.Id == id;
            double typed = typing ? _lengthDraft!.Value.Number : 0d;
            string shown = typing ? "%g" : choice.Mixed ? Mixed : choice.Unit?.Label ?? Mixed;
            if (ImGui.DragScalar("##none", ImGuiDataType.Double, (IntPtr)(&typed), 0.5f, IntPtr.Zero, IntPtr.Zero, shown))
            {
                _lengthDraft = (id, typed);
            }

            if (ImGui.IsItemDeactivatedAfterEdit() && _lengthDraft is { } done && done.Id == id)
            {
                choice.SetNumber(done.Number);
            }

            if (!ImGui.IsItemActive() && _lengthDraft is { } left && left.Id == id)
            {
                _lengthDraft = null;
            }

            Copies(choice.LengthCopy);
        }

        _inspectorPlaces[$"length:{choice.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        ImGui.SameLine(0f, spacing);
        ImGui.SetNextItemWidth(unitWidth);
        string? unit = choice.Mixed ? null : choice.Unit?.Label;
        bool open = ImGui.BeginCombo("##unit", unit ?? Mixed);
        _inspectorPlaces[$"choice:{choice.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ChoiceIds[choice.Name] = ImGui.GetItemID();
        if (!open)
        {
            Copies(choice.LengthCopy);
        }
        else
        {
            foreach (UnitChoice each in units)
            {
                bool now = !choice.Mixed && each.Variant == choice.Variant;
                ImGuiSelectableFlags flags = choice.CanChooseUnit(each) ? ImGuiSelectableFlags.None : ImGuiSelectableFlags.Disabled;
                if (Buttons.Selectable($"{each.Label}##{each.Variant}", now, flags))
                {
                    choice.ChooseUnit(each.Variant);
                }

                _inspectorPlaces[$"unit:{choice.Name}.{each.Variant}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

                if (now)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        choice.Editing = open;
    }

    /// <summary>
    /// An enum as its variants' words side by side, a button each, the one it holds lit — none where
    /// those picked hold different ones — and clicked, chosen for all of them: a UI element's Display,
    /// Position Type, Overflow and Box Sizing. The name copies the variant, as a list's does.
    /// </summary>
    private void DrawWords(ChoiceViewModel choice, string? label, Func<string, string> named)
    {
        float width = Named(label ?? Words.Of(choice.Name), choice.Tooltip, code: choice.Name);
        Copies(choice);
        WordButtons(choice, width, named);
    }

    /// <summary>An enum's words side by side across <paramref name="width"/>, with no name: a row's, or a pair's half; see <see cref="DrawWords"/>.</summary>
    private void WordButtons(ChoiceViewModel choice, float width, Func<string, string> named)
    {
        const float Gap = 2f;
        int count = choice.Variants.Count;
        float each = MathF.Max(1f, (width - (Gap * (count - 1))) / count);
        Vector2 start = ImGui.GetCursorScreenPos();
        Vector4 lit = ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive];
        Vector4 unlit = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];

        for (int at = 0; at < count; at++)
        {
            ChoiceVariant variant = choice.Variants[at];
            if (at > 0)
            {
                ImGui.SameLine(0f, Gap);
            }

            bool held = !choice.Mixed && variant.Name == choice.Variant;
            ImGui.PushStyleColor(ImGuiCol.Button, held ? lit : unlit);
            if (Buttons.Text($"{named(variant.Name)}##{variant.Name}", new Vector2(each, 0f)) && !held)
            {
                choice.Choose(variant.Name);
            }

            ImGui.PopStyleColor();
            _inspectorPlaces[$"word:{choice.Name}.{variant.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Copies(choice);
        }

        _inspectorPlaces[$"choice:{choice.Name}"] = (start, ImGui.GetItemRectMax());
    }

    /// <summary>How wide a length's unit's list is in <paramref name="width"/>: wide enough for <c>vmin</c>, and under half of a narrow one.</summary>
    private static float UnitWidth(float width) => MathF.Min(ImGui.GetFontSize() * 3.8f, MathF.Max(1f, width * 0.45f));

    /// <summary>
    /// A heading of an editor's own that folds the rows after it away: one of Node's groups, its name
    /// over a line, or a fold inside one — Min - Max — written where a row's name is. Opened as the
    /// editor says the first time it is shown, then as somebody left it.
    /// </summary>
    /// <returns>Whether it is open, so the rows that are its are drawn.</returns>
    /// <param name="group">The heading.</param>
    /// <param name="layers">
    /// The layers among its rows — a background's color and image — which a + at the heading's right
    /// puts on the element, from a list of those it lacks.
    /// </param>
    private bool DrawGroup(GroupRow group, IReadOnlyList<LayerRow> layers)
    {
        ImGui.SetNextItemOpen(group.Open, ImGuiCond.Once);
        if (layers.Count > 0)
        {
            ImGui.SetNextItemAllowOverlap();
        }

        ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.NoTreePushOnOpen | (group.Inner ? ImGuiTreeNodeFlags.None : ImGuiTreeNodeFlags.SpanAvailWidth);
        Vector2 start = ImGui.GetCursorScreenPos();
        float right = start.X + ImGui.GetContentRegionAvail().X;
        bool open = Buttons.TreeNode($"{group.Label}##group", flags);
        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        _inspectorPlaces[$"group:{group.Label}"] = (min, max);
        if (!group.Inner)
        {
            ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, max.Y), max, ImGui.GetColorU32(ImGuiCol.Separator));
        }

        if (layers.Count > 0)
        {
            Vector2 after = ImGui.GetCursorScreenPos();
            float size = max.Y - min.Y;
            ImGui.SetCursorScreenPos(new Vector2(right - size, min.Y));
            ImGui.PushID(group.Label);
            if (IconButton("add", Icons.Plus, new Vector2(size, size)))
            {
                ImGui.OpenPopup("##layers");
            }

            _inspectorPlaces[$"add:{group.Label}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem($"Add to the {group.Label.ToLowerInvariant()}: {string.Join(", ", layers.Select(layer => layer.Label))}");
            if (ImGui.BeginPopup("##layers"))
            {
                foreach (LayerRow layer in layers)
                {
                    if (Buttons.MenuItem(layer.Label, string.Empty, false, !layer.Present || layer.Mixed))
                    {
                        layer.Add();
                    }

                    _inspectorPlaces[$"layer:{group.Label}.{layer.Label}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                }

                ImGui.EndPopup();
            }

            ImGui.PopID();
            ImGui.SetCursorScreenPos(after);
        }

        return open;
    }

    /// <summary>How much of a row's right the row leaves to what follows it on its line: a layer's ×, on its first row.</summary>
    private static float s_rowEnd;

    /// <summary>
    /// One of what an element is filled or edged with — its color, its image, its border's color —
    /// as its rows, a × at the right of the first taking it off; while only some of those picked
    /// carry it, its name and that, with the × taking it off those that do. Nothing while the
    /// element does not carry it: the group's + puts it on.
    /// </summary>
    private void DrawLayer(LayerRow layer)
    {
        if (!layer.Present && !layer.Mixed)
        {
            return;
        }

        ImGui.PushID($"layer:{layer.Code}");
        float size = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        Vector2 start = ImGui.GetCursorScreenPos();
        float right = start.X + ImGui.GetContentRegionAvail().X;

        // The cross first, at the right of the first line, and the rows from the line's start after it.
        ImGui.SetCursorScreenPos(new Vector2(right - size, start.Y));
        if (IconButton("remove", Icons.X, new Vector2(size, size)))
        {
            layer.Remove();
        }

        _inspectorPlaces[$"remove:{layer.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(layer.Mixed ? $"Take the {layer.Label.ToLowerInvariant()} off those that have it" : $"Take the {layer.Label.ToLowerInvariant()} away");
        ImGui.SetCursorScreenPos(start);

        if (layer.Mixed)
        {
            s_rowEnd = size + gap;
            Named(layer.Label, null, text: true);
            s_rowEnd = 0f;
            Said("on some of them; the + puts it on the rest");
        }
        else
        {
            for (int at = 0; at < layer.Rows.Count; at++)
            {
                s_rowEnd = at == 0 ? size + gap : 0f;
                DrawRow(layer.Rows[at]);
                s_rowEnd = 0f;
            }
        }

        ImGui.PopID();
    }

    /// <summary>
    /// A rectangle's four sides' colors as one swatch — a border's — the color all four hold or a
    /// dash where they differ, picked for all four as one change; the arrow before its name opens
    /// each side's own.
    /// </summary>
    private void DrawColorSides(ColorSidesRow row)
    {
        ImGui.PushID(row.Code);
        bool animated = row.Animated;
        float from = Animated(animated);

        bool open = Buttons.TreeNode("##sides", ImGuiTreeNodeFlags.NoTreePushOnOpen);
        _inspectorPlaces[$"fold:{row.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(open ? "Close the sides" : "Each side on its own");
        ImGui.SameLine(0f, 0f);

        UiRule?[] ruled = [.. row.Sides.Select(side => RuleAt(row.Component, side.Side.Path))];
        s_rowRule = ruled.FirstOrDefault(rule => rule is not null);
        DrawColor(row.All, row.Label);
        s_rowRule = null;
        if (!open)
        {
            foreach (UiRule rule in ruled.OfType<UiRule>())
            {
                s_ruledRows.Add(RuleKey(rule.Component, rule.Path));
            }
        }

        Animated(animated, from);

        if (open)
        {
            ImGui.Indent();
            for (int at = 0; at < row.Sides.Count; at++)
            {
                s_rowRule = ruled[at];
                DrawChoice(row.Sides[at].Side, raw: false, row.Sides[at].Label);
                s_rowRule = null;
            }

            ImGui.Unindent();
        }

        ImGui.PopID();
    }

    /// <summary>
    /// An enum as words in an order of the editor's, the one held lit, one the engine or the editor
    /// cannot start grayed; and the numbers of the variant held under it: an image's Mode.
    /// </summary>
    private void DrawWordsRow(WordsRow row)
    {
        ChoiceViewModel choice = row.Choice;
        ImGui.PushID(choice.Name);
        ImGui.BeginDisabled(choice.Computed);
        bool animated = choice.Animated;
        float from = Animated(animated);
        float width = Named(row.Label, choice.Tooltip, code: choice.Name);
        Copies(choice);

        const float Gap = 2f;
        int count = Math.Max(1, row.Words.Count);
        float each = MathF.Max(1f, (width - (Gap * (count - 1))) / count);
        Vector2 start = ImGui.GetCursorScreenPos();
        Vector4 lit = ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive];
        Vector4 unlit = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
        for (int at = 0; at < row.Words.Count; at++)
        {
            (string variant, string word, _) = row.Words[at];
            if (at > 0)
            {
                ImGui.SameLine(0f, Gap);
            }

            bool held = !choice.Mixed && variant == choice.Variant;
            ImGui.BeginDisabled(!row.CanChoose(variant));
            ImGui.PushStyleColor(ImGuiCol.Button, held ? lit : unlit);
            if (Buttons.Text($"{word}##{variant}", new Vector2(each, 0f)) && !held)
            {
                row.Choose(variant);
            }

            ImGui.PopStyleColor();
            ImGui.EndDisabled();
            _inspectorPlaces[$"word:{choice.Name}.{variant}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Copies(choice);
        }

        _inspectorPlaces[$"choice:{choice.Name}"] = (start, ImGui.GetItemRectMax());
        Animated(animated, from);

        // The numbers of the variant held: a tiling's switches, a 9-slice's insets.
        if (!choice.Mixed && choice.Fields.Count > 0)
        {
            ImGui.Indent();
            foreach (FieldViewModel field in choice.Fields)
            {
                DrawField(field, Words.Of(field.Name));
            }

            ImGui.Unindent();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>
    /// Two of a kind side by side under one name — Width and Height, Grow beside Shrink — each in half
    /// of the row's value, under its heading where it has one; a stylesheet's rule setting one marks
    /// its heading with its dot, or the row's name where there are no headings.
    /// </summary>
    private void DrawPair(PairRow pair)
    {
        ImGui.PushID(pair.Code);
        bool animated = pair.Animated;
        float from = Animated(animated);
        float gap = ImGui.GetStyle().ItemSpacing.X;
        UiRule? left = RuleAt(pair.Component, pair.Left.Path);
        UiRule? right = RuleAt(pair.Component, pair.Right.Path);

        if (pair.Left.Heading is not null || pair.Right.Heading is not null)
        {
            // The headings, a line of their own over the halves the values are in.
            Vector2 at = ImGui.GetCursorScreenPos();
            float start = ImGui.GetWindowPos().X + ImGui.GetCursorStartPos().X;
            float end = at.X + ImGui.GetContentRegionAvail().X;
            float value = start + NameWidth(end - start) + NameGap;
            float half = MathF.Max(1f, (end - value - gap) / 2f);
            Heading(pair.Left.Heading, left, new Vector2(value, at.Y), "left");
            Heading(pair.Right.Heading, right, new Vector2(value + half + gap, at.Y), "right");
            ImGui.SetCursorScreenPos(at);
            ImGui.Dummy(new Vector2(1f, ImGui.GetTextLineHeight()));
            left = null;
            right = null;
        }

        // Without headings the name's one dot stands for both.
        s_rowRule = left ?? right;
        float width = Named(pair.Label, null, code: pair.Code.Replace(",", ", ", StringComparison.Ordinal));
        s_rowRule = null;
        if (left is not null && right is not null)
        {
            s_ruledRows.Add(RuleKey(right.Component, right.Path));
        }

        float each = MathF.Max(1f, (width - gap) / 2f);
        PairValue(pair.Left, each);
        ImGui.SameLine(0f, gap);
        PairValue(pair.Right, each);
        Animated(animated, from);
        ImGui.PopID();
    }

    /// <summary>A pair's heading over its half, dim, and after it the dot of a stylesheet's rule setting what it heads.</summary>
    private static void Heading(string? heading, UiRule? ruled, Vector2 at, string id)
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        float x = at.X;
        if (heading is not null)
        {
            draw.AddText(at, ImGui.GetColorU32(ImGuiCol.TextDisabled), heading);
            x += ImGui.CalcTextSize(heading).X;
        }

        if (ruled is null)
        {
            return;
        }

        const float Dot = 3f;
        float height = ImGui.GetTextLineHeight();
        ImGui.SetCursorScreenPos(new Vector2(x + Dot, at.Y));
        ImGui.InvisibleButton($"##rule-{id}", new Vector2(4f * Dot, height));
        RuleDot(draw, new Vector2(x + (3f * Dot), at.Y + (height / 2f)), ruled);
        RuleMarked(ruled);
        Tooltips.ForItem(RuleTip(ruled));
    }

    /// <summary>One half of a pair, <paramref name="width"/> wide: a length, words, a list or a number, as a row of its own shows it.</summary>
    private void PairValue(PairSide side, float width)
    {
        ImGui.PushID(side.Path);
        if (side.Choice is { } choice)
        {
            ImGui.BeginDisabled(choice.Computed);
            if (choice.Units is { } units)
            {
                LengthBox(choice, units, width);
            }
            else if (choice.AsWords)
            {
                WordButtons(choice, width, Words.Of);
            }
            else
            {
                ChoiceList(choice, width);
            }

            ImGui.EndDisabled();
        }
        else if (side.Field is { } field && field.Shown.FirstOrDefault() is { } box)
        {
            ImGui.BeginDisabled(field.Computed);
            ImGui.SetNextItemWidth(width);
            Number(string.Empty, box, raw: false);
            _inspectorPlaces[$"number:{side.Path}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.EndDisabled();
        }

        ImGui.PopID();
    }

    /// <summary>An enum's list across <paramref name="width"/>, with no name and no numbers under it: a pair's half.</summary>
    private void ChoiceList(ChoiceViewModel choice, float width)
    {
        string? chosen = choice.Mixed ? null : choice.Variant;
        ImGui.SetNextItemWidth(width);
        bool open = ImGui.BeginCombo("##variant", chosen is null ? Mixed : Words.Of(chosen));
        _inspectorPlaces[$"choice:{choice.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (!open)
        {
            Copies(choice);
        }
        else
        {
            foreach (ChoiceVariant variant in choice.Variants)
            {
                ImGuiSelectableFlags flags = ChoiceViewModel.CanChoose(variant) ? ImGuiSelectableFlags.None : ImGuiSelectableFlags.Disabled;
                if (Buttons.Selectable($"{Words.Of(variant.Name)}##{variant.Name}", variant.Name == chosen, flags))
                {
                    choice.Choose(variant.Name);
                }
            }

            ImGui.EndCombo();
        }

        choice.Editing = open;
    }

    /// <summary>
    /// One of Node's layout lists as a row of buttons, each a picture of what its value does to the
    /// element — drawn along the element's own direction — or Auto as a word, the one it holds lit;
    /// the values seldom used behind a ⋯ at the end, lit while one of them is held, a list of them
    /// when clicked. Each button says its value's name when the pointer rests on it.
    /// </summary>
    private void DrawIcons(IconsRow row)
    {
        ChoiceViewModel choice = row.Choice;
        ImGui.PushID(choice.Name);
        ImGui.BeginDisabled(choice.Computed);
        bool animated = choice.Animated;
        float from = Animated(animated);
        float width = Named(row.Label, choice.Tooltip, code: choice.Name);
        Copies(choice);

        const float Gap = 2f;
        float height = ImGui.GetFrameHeight();
        float more = row.Rare.Count > 0 ? MathF.Round(height * 0.9f) : 0f;
        int count = row.Shown.Count;
        int gaps = count - 1 + (more > 0f ? 1 : 0);
        float each = MathF.Max(1f, (width - more - (Gap * gaps)) / Math.Max(1, count));
        Vector2 start = ImGui.GetCursorScreenPos();
        Vector4 lit = ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive];
        Vector4 unlit = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
        uint ink = ImGui.GetColorU32(ImGuiCol.Text);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        string? held = row.Held;

        for (int at = 0; at < count; at++)
        {
            string variant = row.Shown[at];
            if (at > 0)
            {
                ImGui.SameLine(0f, Gap);
            }

            bool on = variant == held;
            ImGui.PushStyleColor(ImGuiCol.Button, on ? lit : unlit);
            if (Buttons.Text($"##{variant}", new Vector2(each, height)) && !on)
            {
                row.Choose(variant);
            }

            ImGui.PopStyleColor();
            Vector2 min = ImGui.GetItemRectMin();
            Vector2 max = ImGui.GetItemRectMax();
            if (variant == row.Auto || !NodeIcons.Has(row.Kind, variant))
            {
                // Auto is no picture: what the element does by itself. Written small, as a word.
                string word = variant == row.Auto ? "AUTO" : Words.Of(variant);
                float size = ImGui.GetFontSize() * 0.72f;
                Vector2 measured = ImGui.CalcTextSize(word) * (size / ImGui.GetFontSize());
                draw.AddText(ImGui.GetFont(), size, ((min + max) / 2f) - (measured / 2f), ink, word);
            }
            else
            {
                NodeIcons.Draw(draw, row, variant, min, max, ink);
            }

            _inspectorPlaces[$"icon:{choice.Name}.{variant}"] = (min, max);
            Tooltips.ForItem(variant == row.Auto ? $"{Words.Of(variant)}: as the layout does by itself" : Words.Of(variant));
            Copies(choice);
        }

        bool listed = false;
        if (more > 0f)
        {
            ImGui.SameLine(0f, Gap);
            ImGui.PushStyleColor(ImGuiCol.Button, row.RareHeld ? lit : unlit);
            if (Buttons.Text("##more", new Vector2(more, height)))
            {
                ImGui.OpenPopup("##rare");
            }

            ImGui.PopStyleColor();
            NodeIcons.DrawMore(draw, ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), ink);
            _inspectorPlaces[$"more:{choice.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(row.RareHeld && held is not null
                ? $"{Words.Of(held)}, held: one of the values seldom used"
                : $"The values seldom used: {string.Join(", ", row.Rare.Select(Words.Of))}");
        }

        _inspectorPlaces[$"choice:{choice.Name}"] = (start, ImGui.GetItemRectMax());
        Animated(animated, from);

        if (ImGui.BeginPopup("##rare"))
        {
            listed = true;
            foreach (string variant in row.Rare)
            {
                ImGuiSelectableFlags flags = choice.Variants.FirstOrDefault(each => each.Name == variant) is { } found && ChoiceViewModel.CanChoose(found)
                    ? ImGuiSelectableFlags.None
                    : ImGuiSelectableFlags.Disabled;
                if (Buttons.Selectable($"{Words.Of(variant)}##{variant}", variant == held, flags) && variant != held)
                {
                    row.Choose(variant);
                }

                _inspectorPlaces[$"rare:{choice.Name}.{variant}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndPopup();
        }

        choice.Editing = listed;
        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>The stop picked on each gradient's bar, by its list's component and the gradient: the one its color row shows.</summary>
    private readonly Dictionary<(string Component, int Gradient), int> _pickedStops = [];

    /// <summary>A stop being dragged along a bar — its list's component, the gradient and the stop — and whether it is off the bar, to be taken away as it is let go of.</summary>
    private (string Component, int Gradient, int Stop, bool Off)? _draggedStop;

    /// <summary>What a gradient's color space is called on its row.</summary>
    private static string SpaceName(string space) => space switch
    {
        "Oklaba" => "Oklab",
        "Oklcha" => "Oklch",
        "OklchaLong" => "Oklch, the long way",
        "Srgba" => "sRGB",
        "LinearRgba" => "Linear",
        "Hsla" => "HSL",
        "HslaLong" => "HSL, the long way",
        "Hsva" => "HSV",
        "HsvaLong" => "HSV, the long way",
        _ => space,
    };

    /// <summary>
    /// An element's gradients, each as rows: its kind as words, a linear one's angle or a conic
    /// one's start, a radial one's shape, a radial or conic one's center, the space its stops mix in,
    /// its stops along a bar — clicked to add one, a stop dragged along it to move it or off it to take
    /// it away, and clicked to pick it — and the picked stop's color, with a × that takes it away. A
    /// gradient after the first has a × of its own; another is added under them. With those picked
    /// holding other gradients, a dash.
    /// </summary>
    private unsafe void DrawGradients(GradientsRow row)
    {
        string component = row.Choice.ComponentName;
        ImGui.PushID($"gradients:{component}");
        bool animated = row.Animated;
        float from = Animated(animated);
        UiRule? ruled = RuleAt(row.Choice.ComponentId, row.Choice.Path);

        if (row.Mixed)
        {
            s_rowRule = ruled;
            Named(row.Label, null, text: true, code: component);
            s_rowRule = null;
            Said(Mixed);
            Animated(animated, from);
            ImGui.PopID();
            return;
        }

        ImGui.BeginDisabled(row.Computed);
        IReadOnlyList<GradientShown> gradients = row.Gradients;
        bool editing = false;
        float size = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        for (int index = 0; index < gradients.Count; index++)
        {
            GradientShown gradient = gradients[index];
            ImGui.PushID(index);

            // A gradient after the first: its own × at the right of its first line.
            Vector2 start = ImGui.GetCursorScreenPos();
            if (index > 0)
            {
                float right = start.X + ImGui.GetContentRegionAvail().X;
                ImGui.SetCursorScreenPos(new Vector2(right - size, start.Y));
                if (IconButton("remove", Icons.X, new Vector2(size, size)))
                {
                    row.RemoveGradient(index);
                }

                _inspectorPlaces[$"gradient:{component}.{index}.remove"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                Tooltips.ForItem("Take this gradient away");
                ImGui.SetCursorScreenPos(start);
                s_rowEnd = size + gap;
            }

            // Its kind, as words.
            s_rowRule = index == 0 ? ruled : null;
            float width = Named(gradients.Count > 1 ? $"{row.Label} {index + 1}" : row.Label, "What it is drawn as: along a line, out from a center, or round one", code: component);
            s_rowRule = null;
            s_rowEnd = 0f;
            GradientKind[] kinds = [GradientKind.Linear, GradientKind.Radial, GradientKind.Conic];
            float each = MathF.Max(1f, (width - (2f * (kinds.Length - 1))) / kinds.Length);
            Vector4 lit = ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive];
            Vector4 unlit = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
            for (int at = 0; at < kinds.Length; at++)
            {
                if (at > 0)
                {
                    ImGui.SameLine(0f, 2f);
                }

                bool held = gradient.Kind == kinds[at];
                ImGui.PushStyleColor(ImGuiCol.Button, held ? lit : unlit);
                if (Buttons.Text($"{kinds[at]}##kind", new Vector2(each, 0f)) && !held)
                {
                    row.SetKind(index, kinds[at]);
                }

                ImGui.PopStyleColor();
                _inspectorPlaces[$"gradient:{component}.{index}.kind.{kinds[at]}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            // Its angle, or where it starts round its center.
            if (gradient.Kind != GradientKind.Radial)
            {
                bool linear = gradient.Kind == GradientKind.Linear;
                float angleWidth = Named(linear ? "Angle" : "Start", linear ? "Which way it runs, in degrees: zero up, turning clockwise" : "Where round its center it starts, in degrees: zero up, turning clockwise", code: linear ? "angle" : "start");
                ImGui.SetNextItemWidth(angleWidth);
                double degrees = gradient.Degrees;
                if (ImGui.DragScalar("##degrees", ImGuiDataType.Double, (IntPtr)(&degrees), 0.5f, IntPtr.Zero, IntPtr.Zero, "%.1f°"))
                {
                    row.SetDegrees(index, degrees);
                }

                editing |= ImGui.IsItemActive();
                _inspectorPlaces[$"gradient:{component}.{index}.degrees"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            // A radial one's shape.
            if (gradient.Kind == GradientKind.Radial)
            {
                float shapeWidth = Named("Shape", "How far out it reaches, and round what", code: "shape");
                ImGui.SetNextItemWidth(shapeWidth);
                if (ImGui.BeginCombo("##shape", Words.Of(gradient.Shape)))
                {
                    editing = true;
                    foreach (string shape in GradientsRow.Shapes)
                    {
                        if (Buttons.Selectable($"{Words.Of(shape)}##{shape}", shape == gradient.Shape) && shape != gradient.Shape)
                        {
                            row.SetShape(index, shape);
                        }
                    }

                    ImGui.EndCombo();
                }
            }

            // A radial or conic one's center, across and down the element.
            if (gradient.Kind != GradientKind.Linear)
            {
                float centerWidth = Named("Center", "Where its center is, across and down the element", code: "position");
                float half = MathF.Max(1f, (centerWidth - gap) / 2f);
                double across = gradient.CenterX * 100d;
                double down = gradient.CenterY * 100d;
                ImGui.SetNextItemWidth(half);
                if (ImGui.DragScalar("##across", ImGuiDataType.Double, (IntPtr)(&across), 0.5f, IntPtr.Zero, IntPtr.Zero, "X %.0f%%"))
                {
                    row.SetCenter(index, across / 100d, gradient.CenterY);
                }

                editing |= ImGui.IsItemActive();
                ImGui.SameLine(0f, gap);
                ImGui.SetNextItemWidth(half);
                if (ImGui.DragScalar("##down", ImGuiDataType.Double, (IntPtr)(&down), 0.5f, IntPtr.Zero, IntPtr.Zero, "Y %.0f%%"))
                {
                    row.SetCenter(index, gradient.CenterX, down / 100d);
                }

                editing |= ImGui.IsItemActive();
            }

            // The space its stops mix in.
            float spaceWidth = Named("Mix In", "The color space its stops are mixed in: Oklab mixes as the eye sees", code: "color_space");
            ImGui.SetNextItemWidth(spaceWidth);
            if (ImGui.BeginCombo("##space", SpaceName(gradient.Space)))
            {
                editing = true;
                foreach (string space in GradientsRow.Spaces)
                {
                    if (Buttons.Selectable($"{SpaceName(space)}##{space}", space == gradient.Space) && space != gradient.Space)
                    {
                        row.SetSpace(index, space);
                    }
                }

                ImGui.EndCombo();
            }

            editing |= DrawStops(row, component, index, gradient);

            // The picked stop's color, and a × at the right of its row taking it away: grayed while
            // the gradient holds the fewest stops it keeps.
            int picked = Math.Clamp(_pickedStops.GetValueOrDefault((component, index)), 0, Math.Max(0, gradient.Stops.Count - 1));
            if (row.StopColor(index, picked) is { } color)
            {
                Vector2 line = ImGui.GetCursorScreenPos();
                bool spare = gradient.Stops.Count > GradientsRow.FewestStops;
                ImGui.SetCursorScreenPos(new Vector2(line.X + ImGui.GetContentRegionAvail().X - size, line.Y));
                ImGui.BeginDisabled(!spare);
                if (IconButton("removeStop", Icons.X, new Vector2(size, size)))
                {
                    TakeStopAway(row, component, index, picked);
                }

                ImGui.EndDisabled();
                _inspectorPlaces[$"gradient:{component}.{index}.stop.remove"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled))
                {
                    Tooltips.Show(spare ? "Take this stop away (Delete)" : $"A gradient keeps {GradientsRow.FewestStops} stops at least: it is drawn between them");
                }

                ImGui.SetCursorScreenPos(line);
                s_rowEnd = size + gap;
                DrawColor(color, "Stop");
                s_rowEnd = 0f;
            }

            ImGui.PopID();
        }

        // Another, drawn over these.
        float more = Named(string.Empty, null);
        if (Buttons.Text($"{Icons.Plus} Another Gradient##another", new Vector2(more, 0f)))
        {
            row.AddGradient();
        }

        _inspectorPlaces[$"gradient:{component}.another"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        row.Editing = editing || _draggedStop is { } dragging && dragging.Component == component;
        Animated(animated, from);
        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>Takes a gradient's stop away, and picks the one before it.</summary>
    private void TakeStopAway(GradientsRow row, string component, int index, int stop)
    {
        if (row.RemoveStop(index, stop))
        {
            _pickedStops[(component, index)] = Math.Max(0, stop - 1);
        }
    }

    /// <summary>
    /// A gradient's stops along a bar drawn in its colors, each a handle under the bar in its own
    /// color: the bar clicked adds a stop where it is clicked; a handle clicked is picked, dragged
    /// along moves its stop, and dragged up or down off the bar is lifted off it — drawn under the
    /// pointer, crossed, and the bar drawn without it — and let go of there, taken away. With the bar
    /// or a handle last clicked, Delete or Backspace takes the picked stop away. A gradient holding the
    /// fewest stops it keeps lifts none.
    /// </summary>
    /// <returns>Whether a stop is being dragged.</returns>
    private bool DrawStops(GradientsRow row, string component, int index, GradientShown gradient)
    {
        float width = Named("Stops", "Click the bar to add a stop; drag a stop along it to move it, or up or down off it to take it away; click one to pick it, its color below, and Delete takes it away", code: "stops");
        Vector2 at = ImGui.GetCursorScreenPos();
        float height = ImGui.GetFrameHeight();
        float handle = MathF.Round(height * 0.5f);
        Vector2 barMin = at;
        Vector2 barMax = at + new Vector2(width, height);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        bool spare = gradient.Stops.Count > GradientsRow.FewestStops;
        int? lifted = _draggedStop is { Off: true } held && held.Component == component && held.Gradient == index ? held.Stop : null;

        // The bar, in its colors: each stop's to the next's, its first's before and its last's after;
        // a stop lifted off it left out, as it will be once it is let go of.
        GradientStop[] ordered = [.. gradient.Stops.Where((_, stop) => stop != lifted).OrderBy(stop => stop.At)];
        float X(double t) => barMin.X + ((float)Math.Clamp(t, 0d, 1d) * width);
        uint Color(GradientStop stop) => (Paint(ColorSpace.Shown(stop.Color)) & 0x00FFFFFFu) | ((uint)Math.Round(Math.Clamp(stop.Color.A, 0d, 1d) * 255d) << 24);
        if (ordered.Length > 0)
        {
            draw.AddRectFilled(barMin, new Vector2(X(ordered[0].At), barMax.Y), Color(ordered[0]));
            for (int next = 1; next < ordered.Length; next++)
            {
                draw.AddRectFilledMultiColor(
                    new Vector2(X(ordered[next - 1].At), barMin.Y),
                    new Vector2(X(ordered[next].At), barMax.Y),
                    Color(ordered[next - 1]),
                    Color(ordered[next]),
                    Color(ordered[next]),
                    Color(ordered[next - 1]));
            }

            draw.AddRectFilled(new Vector2(X(ordered[ordered.Length - 1].At), barMin.Y), barMax, Color(ordered[ordered.Length - 1]));
        }

        draw.AddRect(barMin, barMax, ImGui.GetColorU32(ImGuiCol.Border));

        // The bar itself: a click on it adds a stop there.
        ImGui.SetNextItemAllowOverlap();
        if (ImGui.InvisibleButton("##bar", barMax - barMin) && _draggedStop is null)
        {
            double t = (ImGui.GetIO().MousePos.X - barMin.X) / width;
            if (row.AddStop(index, t))
            {
                _pickedStops[(component, index)] = gradient.Stops.Count(stop => stop.At < t);
            }
        }

        bool focused = ImGui.IsItemFocused();
        _inspectorPlaces[$"gradient:{component}.{index}.bar"] = (barMin, barMax);

        // Each stop's handle, under the bar where the stop is; one lifted off it is drawn under the
        // pointer instead, crossed, over everything.
        int picked = _pickedStops.GetValueOrDefault((component, index));
        Vector2 mouse = ImGui.GetIO().MousePos;
        bool dragging = false;
        for (int stop = 0; stop < gradient.Stops.Count; stop++)
        {
            float x = X(gradient.Stops[stop].At);
            var min = new Vector2(x - (handle / 2f), barMax.Y + 2f);
            var max = min + new Vector2(handle, handle);
            if (stop == lifted)
            {
                ImDrawListPtr over = ImGui.GetForegroundDrawList();
                var box = new Vector2(handle, handle);
                Vector2 from = mouse - (box / 2f);
                over.AddRectFilled(from, from + box, Color(gradient.Stops[stop]) & 0x80FFFFFFu, 2f);
                over.AddRect(from, from + box, ImGui.GetColorU32(ImGuiCol.Border), 2f);
                over.AddLine(from, from + box, ImGui.GetColorU32(ImGuiCol.Text), 1.5f);
                over.AddLine(new Vector2(from.X + handle, from.Y), new Vector2(from.X, from.Y + handle), ImGui.GetColorU32(ImGuiCol.Text), 1.5f);
            }
            else
            {
                draw.AddTriangleFilled(new Vector2(x, barMax.Y - 1f), new Vector2(min.X, min.Y + 1f), new Vector2(max.X, min.Y + 1f), ImGui.GetColorU32(ImGuiCol.Text));
                draw.AddRectFilled(min, max, Color(gradient.Stops[stop]), 2f);
                draw.AddRect(min, max, stop == picked ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : ImGui.GetColorU32(ImGuiCol.Border), 2f, ImDrawFlags.None, stop == picked ? 2f : 1f);
            }

            ImGui.SetCursorScreenPos(min);
            ImGui.InvisibleButton($"##stop{stop}", max - min);
            focused |= ImGui.IsItemFocused();
            _inspectorPlaces[$"gradient:{component}.{index}.stop.{stop}"] = (min, max);
            if (ImGui.IsItemActivated())
            {
                _pickedStops[(component, index)] = stop;
                _draggedStop = (component, index, stop, false);
            }
        }

        // The stop dragged, followed by the pointer whichever handle the library thinks is held as
        // the stops are put in order again under it; lifted off the bar a row's height above it or
        // below its handles.
        if (_draggedStop is { } moving && moving.Component == component && moving.Gradient == index)
        {
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                dragging = true;
                bool off = spare && (mouse.Y < barMin.Y - height || mouse.Y > barMax.Y + 2f + handle + height);
                if (!off && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 1f) && row.MoveStop(index, moving.Stop, (mouse.X - barMin.X) / width) is { } now)
                {
                    _pickedStops[(component, index)] = now;
                    _draggedStop = moving with { Stop = now, Off = false };
                }
                else
                {
                    _draggedStop = moving with { Off = off };
                }
            }
            else
            {
                if (moving.Off)
                {
                    TakeStopAway(row, component, index, moving.Stop);
                }

                _draggedStop = null;
            }
        }
        else if (focused && _draggedStop is null && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && !ImGui.GetIO().WantTextInput
            && (ImGui.IsKeyPressed(ImGuiKey.Delete, false) || ImGui.IsKeyPressed(ImGuiKey.Backspace, false)))
        {
            TakeStopAway(row, component, index, Math.Clamp(picked, 0, Math.Max(0, gradient.Stops.Count - 1)));
        }

        ImGui.SetCursorScreenPos(new Vector2(at.X, barMax.Y + handle + 4f));
        ImGui.Dummy(new Vector2(width, 1f));
        return dragging;
    }

    /// <summary>A number being given to a rectangle's four sides, by its box's id, until the box is let go of.</summary>
    private (uint Id, double Number)? _sidesDraft;

    /// <summary>The box of four sides that holds them against the world while it is dragged, typed in or its list is open.</summary>
    private uint? _sidesHeld;

    /// <summary>
    /// A rectangle's four sides as one length — Margin, Padding, a border's width, the corners' radius
    /// — the number and the unit all four hold, or a dash where they differ, given to all four as one
    /// change; the arrow before its name opens each side as a length of its own.
    /// </summary>
    private unsafe void DrawSides(SidesRow row)
    {
        ImGui.PushID(row.Code);
        ImGui.BeginDisabled(row.Computed);
        bool animated = row.Animated;
        float from = Animated(animated);

        bool open = Buttons.TreeNode("##sides", ImGuiTreeNodeFlags.NoTreePushOnOpen);
        _inspectorPlaces[$"fold:{row.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(open ? "Close the sides" : "Each side on its own");
        ImGui.SameLine(0f, 0f);

        // Its rule, or the first of its sides'; folded, it stands for every side's.
        UiRule?[] ruled = [.. row.Sides.Select(side => RuleAt(row.Component, side.Side.Path))];
        s_rowRule = RuleAt(row.Component, row.Code) ?? ruled.FirstOrDefault(rule => rule is not null);
        float width = Named(row.Label, "One length for all four sides, a dash where they differ", code: row.Code);
        s_rowRule = null;
        if (!open)
        {
            foreach (UiRule rule in ruled.OfType<UiRule>())
            {
                s_ruledRows.Add(RuleKey(rule.Component, rule.Path));
            }
        }

        Copies(row);
        float spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        float unitWidth = UnitWidth(width);
        ImGui.SetNextItemWidth(MathF.Max(1f, width - unitWidth - spacing));
        uint id = ImGui.GetID("##all");
        bool typing = _sidesDraft is { } draft && draft.Id == id;
        double value = typing ? _sidesDraft!.Value.Number : row.Number ?? 0d;
        string shown = typing || row.Number is not null ? "%.7g" : row.Unit is { } unit ? unit.Label : Mixed;
        if (ImGui.DragScalar("##all", ImGuiDataType.Double, (IntPtr)(&value), (float)DragStep, IntPtr.Zero, IntPtr.Zero, shown))
        {
            ImGuiIOPtr io = ImGui.GetIO();
            double landed = io.WantTextInput ? value : OnStep(value, io.KeyAlt ? DragStep / 100 : DragStep);
            _sidesDraft = (id, landed);
            row.SetNumber(landed);
        }

        bool active = ImGui.IsItemActive();
        if (!active && typing)
        {
            _sidesDraft = null;
        }

        _inspectorPlaces[$"sides:{row.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Copies(row);

        ImGui.SameLine(0f, spacing);
        ImGui.SetNextItemWidth(unitWidth);
        bool list = ImGui.BeginCombo("##unit", row.Unit?.Label ?? Mixed);
        _inspectorPlaces[$"sides-unit:{row.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (!list)
        {
            Copies(row);
        }
        else
        {
            foreach (UnitChoice each in row.Units)
            {
                ImGuiSelectableFlags flags = row.CanChooseUnit(each) ? ImGuiSelectableFlags.None : ImGuiSelectableFlags.Disabled;
                if (Buttons.Selectable($"{each.Label}##{each.Variant}", row.Unit?.Variant == each.Variant, flags))
                {
                    row.ChooseUnit(each.Variant);
                }

                _inspectorPlaces[$"unit:{row.Code}.{each.Variant}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndCombo();
        }

        // Held while this box has it, let go once; a side opened below holds itself as any length does.
        if (active || list)
        {
            row.Editing = true;
            _sidesHeld = id;
        }
        else if (_sidesHeld == id)
        {
            row.Editing = false;
            _sidesHeld = null;
        }

        Animated(animated, from);

        if (open)
        {
            ImGui.Indent();
            for (int at = 0; at < row.Sides.Count; at++)
            {
                s_rowRule = ruled[at];
                DrawChoice(row.Sides[at].Side, raw: false, row.Sides[at].Label);
                s_rowRule = null;
            }

            ImGui.Unindent();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>Switches on one line, a sprite's Flip: the row's name, then each switch with what it is called after it.</summary>
    private void DrawTicks(TicksRow row)
    {
        ImGui.PushID(row.Code);
        Named(row.Label, null, code: row.Code);

        for (int at = 0; at < row.Ticks.Count; at++)
        {
            (string label, FieldViewModel field) = row.Ticks[at];
            if (field.Values is not [FieldValueViewModel only])
            {
                continue;
            }

            if (at > 0)
            {
                ImGui.SameLine(0f, ImGui.GetStyle().ItemSpacing.X * 3f);
            }

            bool flag = only.Flag;
            if (MixedCheckbox($"{label}##{field.Name}", ref flag, only.Mixed))
            {
                only.Flag = flag;
            }

            _inspectorPlaces[$"tick:{field.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(field.Name);
        }

        ImGui.PopID();
    }

    /// <summary>
    /// The image a sprite draws, as a slot: an image dropped on it, or one of the engine's shapes or
    /// the project's images picked with its button, or None.
    /// </summary>
    private void DrawSpriteImage(SpriteImageRow row)
    {
        float width = Named(row.Label, row.Tip, code: row.Code);
        string shown = row.Mixed ? Mixed
            : row.Key.Length == 0 ? row.Empty
            : SpriteImageRow.Shapes.Contains(row.Key) ? row.Key
            : row.Key == ParticleEmitterEditor.SameAsParticles ? SameAsParticles
            : SpriteKeyName(row.Key);

        if (row.Cubemaps)
        {
            if (AssetSlot($"{row.Code}-slot", width, Icons.Image, null, shown, DraggedCubemap, _editor.Project.Cubemaps, empty: row.Empty, held: row.Mixed ? null : row.Key) is { } cube)
            {
                row.Set(cube);
            }

            return;
        }

        // Each image, and each of its slices after it where it is cut into them; a trail's, the
        // particles' own first.
        AssetDatabase database = _editor.Project.Database;
        List<string> choices = row.OffersSame ? [ParticleEmitterEditor.SameAsParticles, .. SpriteImageRow.Shapes]
            : row.OffersShapes ? [.. SpriteImageRow.Shapes]
            : [];
        foreach (string image in _editor.Project.FlatImages)
        {
            choices.Add(image);
            if (row.Slices && database.SettingsOf(image).TextureType == ImportTextureType.Sprite && database.SpritesOf(image) is { Cut: true } sheet)
            {
                choices.AddRange(sheet.Slices.Select(slice => SpriteImageRow.KeyOf(image, slice.Id)));
            }
        }

        // And each localized image, whole, after them.
        choices.AddRange(_editor.Project.LocalizedOf(LocalizedKind.Image));

        string? dragged = DraggedImageOrLocalized ?? (row.Slices && DraggedSlice is var (sliced, slice) ? SpriteImageRow.KeyOf(sliced, slice.Id) : null);
        bool builtIn(string key) => SpriteImageRow.Shapes.Contains(key) || key == ParticleEmitterEditor.SameAsParticles;
        string named(string key) => key == ParticleEmitterEditor.SameAsParticles ? SameAsParticles : SpriteImageRow.Shapes.Contains(key) ? key : SpriteKeyName(key);
        bool localized = !row.Mixed && LocalizedAsset.Is(row.Key);
        if (AssetSlot(row.Slices ? "sprite-slot" : $"{row.Code}-slot", width, localized ? Icons.Globe : Icons.ImageSquare, localized ? LocalizedColor : null, shown, dragged, choices, empty: row.Empty, named, key => builtIn(key) ? "Built In" : LocalizedAsset.Is(key) ? "Localized" : "Images", held: row.Mixed ? null : row.Key) is { } picked)
        {
            row.Set(picked);
        }
    }

    /// <summary>
    /// What a sprite's image is called in its slot: an image file's name, and a slice of one as the
    /// image's name and the slice's — <c>coins ▸ coins_3</c> — or as missing where the image has no
    /// such slice now.
    /// </summary>
    private string SpriteKeyName(string key)
    {
        (string image, ulong? slice) = SpriteImageRow.Split(key);
        string name = System.IO.Path.GetFileNameWithoutExtension(image);
        if (slice is not { } id)
        {
            return name;
        }

        return _editor.Project.Database.SpritesOf(image).Slice(id) is { } found
            ? $"{name} {Icons.CaretRight} {found.Name}"
            : $"{name} {Icons.CaretRight} (missing)";
    }

    /// <summary>
    /// The size a sprite is drawn at: a width and a height, grayed while they are its image's own;
    /// typed or dragged, the sprite is given them, and the menu on either gives it its image's size back.
    /// </summary>
    private void DrawSpriteSize(SpriteSizeRow row)
    {
        ImGui.PushID(row.Code);
        float width = Named(row.Label, "What it is drawn at, in world units: its image's own size, grayed, until one is typed", code: row.Code);
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float column = MathF.Max(ImGui.CalcTextSize("W").X, ImGui.CalcTextSize("H").X) + ImGui.GetStyle().ItemInnerSpacing.X;
        float half = MathF.Max(1f, (width - spacing) / 2f);
        bool held = false;

        for (int axis = 0; axis < 2; axis++)
        {
            if (axis > 0)
            {
                ImGui.SameLine(0f, spacing);
            }

            float start = ImGui.GetCursorPosX();
            ImGui.AlignTextToFramePadding();
            Said(axis == 0 ? "W" : "H");
            ImGui.SameLine(start + column);
            ImGui.SetNextItemWidth(MathF.Max(1f, half - column));

            double value = axis == 0 ? row.Width : row.Height;
            if (!row.Custom)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
            }

            bool dragged = Drag(axis == 0 ? "##width" : "##height", ref value, axis == 0 ? row.WidthMixed : row.HeightMixed);
            if (!row.Custom)
            {
                ImGui.PopStyleColor();
            }

            if (dragged)
            {
                row.Set(axis, value);
            }

            held |= ImGui.IsItemActive();
            _inspectorPlaces[axis == 0 ? "sprite-width" : "sprite-height"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

            if (ImGui.BeginPopupContextItem())
            {
                if (Menus.Item("Use the Image's Size", Icons.ArrowCounterClockwise, enabled: row.Custom))
                {
                    row.UseImageSize();
                }

                _inspectorPlaces["sprite-image-size"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                ImGui.EndPopup();
            }
        }

        row.Editing = held;
        ImGui.PopID();
    }

    /// <summary>Where a sprite turns about: a list of the nine places, then its numbers, X and Y, as any field's.</summary>
    private void DrawPivot(PivotRow row)
    {
        ImGui.PushID(row.Code);
        ImGui.BeginDisabled(row.FromSlice);
        try
        {
            DrawPivotPlaces(row);
        }
        finally
        {
            ImGui.EndDisabled();
        }

        if (row.FromSlice)
        {
            Named(string.Empty, null);
            Dim("The slice's own pivot, set in the Sprite Editor");
        }

        ImGui.PopID();
    }

    /// <summary>The Pivot row's list of places and its numbers; see <see cref="DrawPivot"/>.</summary>
    private void DrawPivotPlaces(PivotRow row)
    {
        float width = Named(row.Label, "Where it turns about and is placed by: its middle, an edge or a corner, or anywhere, half its size to each side", code: "Anchor");
        ImGui.SetNextItemWidth(width);
        bool open = ImGui.BeginCombo("##place", row.Mixed ? Mixed : row.Place);
        _inspectorPlaces["pivot-place"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (open)
        {
            foreach ((string name, double _, double _) in PivotRow.Places)
            {
                if (Buttons.Selectable(name, !row.Mixed && name == row.Place))
                {
                    row.Use(name);
                }

                _inspectorPlaces[$"pivot:{name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndCombo();
        }

        DrawField(row.Numbers, string.Empty);
    }

    /// <summary>A field's row, under a name of the caller's choosing.</summary>
    /// <remarks>
    /// <para>
    /// <b>What the field's attributes said</b>: a number with a <c>[Range]</c> is a slider, the
    /// <c>[Tooltip]</c> is shown when the pointer rests on the row's name, and a box a
    /// <c>[HideInInspector]</c> left out is not drawn.
    /// </para>
    /// <para>
    /// <paramref name="raw"/> is the Debug view's: every box, as a number, and no tooltip but the
    /// box's own label, each named as the code names it. Otherwise a box's label is written as
    /// words, as the row's name is (<see cref="Words"/>), and the name says what the code calls
    /// the field when the pointer rests on it.
    /// </para>
    /// </remarks>
    private void DrawField(FieldViewModel field, string label, bool raw = false)
    {
        // A C# color is one swatch, in the Normal view, as a Bevy color is: its numbers in Debug.
        if (!raw && field.Color is { } color)
        {
            bool tinted = field.Animated;
            float started = Animated(tinted);
            DrawColor(color, label);
            Animated(tinted, started);
            return;
        }

        bool animated = field.Animated;
        float from = Animated(animated);
        DrawFieldRow(field, label, raw);
        Animated(animated, from);
    }

    /// <summary>
    /// Begins a row the Animation window's clip shows at the playhead, in place of the entity's own
    /// value: its boxes tinted red. Returns where the row starts, for <see cref="Animated(bool, float)"/>.
    /// </summary>
    private static float Animated(bool animated)
    {
        if (animated)
        {
            Vector4 frame = ImGui.GetStyle().Colors[(int)ImGuiCol.FrameBg];
            ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Lerp(frame, RecordColor, 0.35f) with { W = 1f });
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vector4.Lerp(frame, RecordColor, 0.45f) with { W = 1f });
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Vector4.Lerp(frame, RecordColor, 0.55f) with { W = 1f });
        }

        return ImGui.GetCursorScreenPos().Y;
    }

    /// <summary>Ends a row <see cref="Animated(bool)"/> began: a red bar down its left edge, as a color's swatch has no box to tint.</summary>
    private static void Animated(bool animated, float from)
    {
        if (!animated)
        {
            return;
        }

        ImGui.PopStyleColor(3);
        float left = ImGui.GetWindowPos().X + ImGui.GetStyle().WindowPadding.X - 5f;
        float to = MathF.Max(ImGui.GetItemRectMax().Y, from + ImGui.GetFrameHeight());
        ImGui.GetWindowDrawList().AddRectFilled(new Vector2(left, from), new Vector2(left + 3f, to), ImGui.ColorConvertFloat4ToU32(RecordColor), 1f);
    }

    /// <summary>A field's row, as <see cref="DrawField(FieldViewModel, string, bool)"/> draws it, tint aside.</summary>
    private static void DrawFieldRow(FieldViewModel field, string label, bool raw)
    {
        IReadOnlyList<FieldValueViewModel> boxes = raw ? field.Values : field.Shown;
        if (boxes.Count == 0)
        {
            return;
        }

        ImGui.PushID(field.Name);

        // What Bevy works out inside a component somebody sets — a camera's projection matrix — is
        // grayed as a computed component is, and its model refuses the edit anyway.
        ImGui.BeginDisabled(field.Computed);

        // The field's name first, with its tooltip on it.
        if (field.IsFlag)
        {
            FieldValueViewModel only = boxes[0];
            bool flag = only.Flag;

            if (Switch(label, ref flag, raw ? null : field.Tooltip, raw ? null : field.Name, only.Mixed, only))
            {
                only.Flag = flag;
            }

            only.Editing = ImGui.IsItemActive();

            ImGui.EndDisabled();
            ImGui.PopID();
            return;
        }

        // An entity, by the name the hierarchy gives it, and never set here: the engine's to set.
        if (field.IsEntity)
        {
            Named(label, raw ? null : field.Tooltip, code: raw ? null : field.Name);
            FieldValueViewModel held = boxes[0];
            ulong entity = held.Mixed ? 0 : held.Exact.ToUInt64();
            Said(held.Mixed ? "—" : EntityShown(entity));
            ImGui.EndDisabled();
            ImGui.PopID();
            return;
        }

        // A struct's numbers that are not a vector's — Color Grading's exposure, temperature and
        // the rest — fold out under its name, a row each: side by side, a wide struct left no room
        // to read or drag any of them.
        if (!raw && Stacks(boxes))
        {
            DrawStacked(field, label, boxes);
            ImGui.EndDisabled();
            ImGui.PopID();
            return;
        }

        // Then the rest of the row: three boxes for a vector, each after its axis, and one for a
        // number. The name copies the row, and each box its own number.
        float width = Named(label, raw ? null : field.Tooltip, code: raw ? null : field.Name);
        Copies(field.HasText ? field : null);
        int count = boxes.Count;
        float spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        float each = (width - (spacing * (count - 1))) / count;

        for (int at = 0; at < count; at++)
        {
            FieldValueViewModel box = boxes[at];

            if (at > 0)
            {
                ImGui.SameLine(0f, spacing);
            }

            string axis = raw ? box.Label : Words.Of(box.Label);
            ImGui.PushID(box.Label);
            ImGui.SetNextItemWidth(box.ShowLabel ? Axis(axis, each) : each);
            Number(box.ShowLabel ? axis : string.Empty, box, raw);
            ImGui.PopID();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>
    /// Whether a row's numbers fold out a row each rather than side by side: a struct's, named, and
    /// not a vector's, a color's or a range's, whose parts are read together
    /// (<see cref="FieldViewModel.ReadTogether"/>).
    /// </summary>
    private static bool Stacks(IReadOnlyList<FieldValueViewModel> boxes) =>
        boxes.Count > 1 && !FieldViewModel.ReadTogether(boxes);

    /// <summary>
    /// A struct's numbers under its name, folded, and opened a row each, named as words, indented
    /// under it; the name copies the struct, and each box its own number.
    /// </summary>
    private static void DrawStacked(FieldViewModel field, string label, IReadOnlyList<FieldValueViewModel> boxes)
    {
        bool open = Buttons.TreeNode($"{label}###fold", ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.FramePadding);
        Tooltips.ForItem(field.Tooltip ?? field.Name);
        Copies(field.HasText ? field : null);
        if (!open)
        {
            return;
        }

        foreach (FieldValueViewModel box in boxes)
        {
            ImGui.PushID(box.Label);
            float width = Named(Words.Of(box.Label), box.Tooltip, code: $"{field.Name}.{box.Label}");
            ImGui.SetNextItemWidth(width);
            Number(Words.Of(box.Label), box, raw: false);
            ImGui.PopID();
        }

        ImGui.TreePop();
    }

    /// <summary>One editable number.</summary>
    /// <remarks>
    /// <para>
    /// A drag rather than a text box, because that is what this kind of editor is for — and it
    /// takes typing on a click, which the editor's context asks of every drag.
    /// </para>
    /// <para>
    /// <c>Editing</c> is the one thing the view model cannot work out for itself: focus is a fact
    /// about a window, and that project has no toolkit in it. While it is true the world cannot
    /// overwrite the box, which is what stops a capture landing in the middle of somebody typing.
    /// </para>
    /// <para>
    /// A number with a <c>[Range]</c> is a slider and, beside it, the same number in a box to drag
    /// or type into; see <see cref="Ranged"/>.
    /// </para>
    /// <para>
    /// <b>Written to seven significant digits</b>, and no more of them than it needs — <c>4</c>,
    /// <c>0.02</c>, <c>10000</c>: six decimals on every number would not fit
    /// three boxes beside their names.
    /// </para>
    /// <para>
    /// <b>A drag lands on its step</b>: each step rounds the number to as many decimals as the step
    /// has, so dragged up to 0.2 and back it is 0 again, not what adding a hundredth forty times
    /// leaves in binary. Dear ImGui rounds a drag to what its format shows, which is seven
    /// significant digits and keeps all of that. A number typed is kept as it was typed.
    /// </para>
    /// <para>
    /// <b>A whole number is dragged in whole numbers</b>, and written without a point; see
    /// <see cref="DragWhole"/>.
    /// </para>
    /// </remarks>
    private static unsafe void Number(string label, FieldValueViewModel box, bool raw)
    {
        double value = box.Value;
        string shown = label.Length > 0 ? $"##{label}" : "##value";

        if (!raw && box.Range is { } range)
        {
            Ranged(shown, box, range);
            return;
        }

        if (box.IsWhole)
        {
            // Every digit of it, which a double does not hold past 2^53.
            FieldValue whole = box.Exact;
            if (DragWhole(shown, box.Kind, ref whole, box.Mixed))
            {
                box.Exact = whole;
            }
        }
        else if (Drag(shown, ref value, box.Mixed))
        {
            box.Value = value;
        }

        box.Editing = ImGui.IsItemActive();
        Copies(box);

        Tooltips.ForItem(!raw && box.Tooltip is { } tip ? tip : label);
    }

    /// <summary>
    /// A number dragged, or typed after a click, written to seven significant digits and
    /// landing on its step; see <see cref="Number"/>.
    /// </summary>
    /// <returns>Whether it changed this frame.</returns>
    private static unsafe bool Drag(string id, ref double value, bool mixed = false)
    {
        double dragged = value;

        // Infinity by its name, as a joint's Break Force is until one is typed, where printf says inf.
        string shown = mixed ? Mixed : double.IsPositiveInfinity(dragged) ? "Infinity" : double.IsNegativeInfinity(dragged) ? "-Infinity" : "%.7g";
        if (!ImGui.DragScalar(id, ImGuiDataType.Double, (IntPtr)(&dragged), (float)DragStep, IntPtr.Zero, IntPtr.Zero, shown))
        {
            return false;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        value = io.WantTextInput ? dragged : OnStep(dragged, io.KeyAlt ? DragStep / 100 : DragStep);
        return true;
    }

    /// <summary>
    /// A whole number dragged, or typed after a click, in whole numbers: a step for each
    /// pixel, and past 1,111 the number's square root times 0.03, so a big number moves faster.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The step is worked out from the number as it is: the step of the number the drag started at
    /// until the drag carries it past 1,111. What the field cannot store — a byte past 255 — its
    /// model holds it inside (<see cref="FieldValueViewModel.Exact"/>), so the drag stops there.
    /// </para>
    /// <para>
    /// <b>Every digit of it</b>, a 64-bit number's too: dragged and typed as the 64 bits it is, and
    /// a <c>u64</c> as one with no sign, so its top bit is a number and not a minus.
    /// </para>
    /// <para>
    /// <b>Bounded by its kind</b>, which the library takes as where to stop: given no bounds, it adds
    /// a 64-bit number's step as 64 bits, which past the largest one wraps round to the smallest.
    /// </para>
    /// </remarks>
    /// <returns>Whether it changed this frame.</returns>
    private static unsafe bool DragWhole(string id, FieldKind kind, ref FieldValue value, bool mixed = false)
    {
        float speed = (float)Math.Max(1, Math.Sqrt(Math.Abs(value.Number)) * 0.03);

        if (kind == FieldKind.U64)
        {
            ulong large = value.ToUInt64();
            ulong none = ulong.MinValue;
            ulong all = ulong.MaxValue;
            if (!ImGui.DragScalar(id, ImGuiDataType.U64, (IntPtr)(&large), speed, (IntPtr)(&none), (IntPtr)(&all), mixed ? Mixed : "%llu"))
            {
                return false;
            }

            value = FieldValue.Whole(large);
            return true;
        }

        long whole = value.ToInt64();
        long least = long.MinValue;
        long most = long.MaxValue;
        if (!ImGui.DragScalar(id, ImGuiDataType.S64, (IntPtr)(&whole), speed, (IntPtr)(&least), (IntPtr)(&most), mixed ? Mixed : "%lld"))
        {
            return false;
        }

        value = FieldValue.Whole(whole);
        return true;
    }

    /// <summary>How far a number moves for each pixel it is dragged.</summary>
    private const double DragStep = 0.01;

    /// <summary>
    /// A dragged number rounded to as many decimals as a step of the drag has, as a handle's drag is
    /// rounded; see <see cref="Steps.Round"/>.
    /// </summary>
    /// <param name="value">Where the drag has taken the number.</param>
    /// <param name="step">
    /// A pixel's worth of the drag: a hundredth as much with Alt, as Dear ImGui slows a drag down.
    /// Shift, which it speeds up tenfold, is left at a hundredth: rounding to tenths would move a
    /// number that did not start on one.
    /// </param>
    internal static double OnStep(double value, double step) => Steps.Round(value, step);

    /// <summary>How wide the number beside a slider is, in logical pixels.</summary>
    internal const float RangedNumberWidth = 64f;

    /// <summary>
    /// A number between two ends, what a field with <c>[Range]</c> is drawn as: a slider, and the
    /// number beside it in a box to drag or type into, both one value held while either is.
    /// </summary>
    private static unsafe void Ranged(string id, FieldValueViewModel box, FieldRange range)
    {
        double value = box.Value;
        if (SliderAndNumber(id, box.Kind, &value, range, box.Mixed, box, box.Tooltip ?? Words.Of(box.Label), out bool held))
        {
            box.Value = value;
        }

        box.Editing = held;
    }

    /// <summary>
    /// A slider as wide as the next item is to be, less the box beside it with the same number in it
    /// to drag or type into; each copied from and pasted into as <paramref name="copyable"/>.
    /// </summary>
    /// <param name="held">Whether either is being dragged or typed into.</param>
    /// <returns>Whether the number changed this frame.</returns>
    private static unsafe bool SliderAndNumber(string id, FieldKind kind, double* value, FieldRange range, bool mixed, ICopyable? copyable, string? tip, out bool held)
    {
        float width = ImGui.CalcItemWidth();
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float number = Math.Min(RangedNumberWidth, width * 0.4f);

        ImGui.SetNextItemWidth(Math.Max(width - number - spacing, 1f));
        bool slid = Slider(id, kind, value, range, mixed);
        held = ImGui.IsItemActive();
        Copies(copyable);
        if (tip is not null)
        {
            Tooltips.ForItem(tip);
        }

        ImGui.SameLine(0f, spacing);
        ImGui.SetNextItemWidth(number);
        bool typed = Bounded($"{id}#number", kind, value, range, mixed);
        held |= ImGui.IsItemActive();
        Copies(copyable);
        if (tip is not null)
        {
            Tooltips.ForItem(tip);
        }

        return slid || typed;
    }

    /// <summary>A slider between a range's ends, its number shown in the box beside it rather than on it.</summary>
    /// <remarks>
    /// <para>
    /// <b>A whole-number field slides in whole numbers</b>: a slider over doubles would rest between
    /// two of them and show a number the field cannot hold.
    /// </para>
    /// <para>
    /// <b>A fractional one lands on as many decimals as the slider tells apart</b> (<see cref="Decimals"/>),
    /// which the library would round it to were the number on it.
    /// </para>
    /// </remarks>
    private static unsafe bool Slider(string id, FieldKind kind, double* value, FieldRange range, bool mixed = false)
    {
        const ImGuiSliderFlags flags = ImGuiSliderFlags.AlwaysClamp;

        if (kind is FieldKind.F32 or FieldKind.F64)
        {
            double min = range.Min;
            double max = range.Max;
            double slid = *value;
            if (!ImGui.SliderScalar(id, ImGuiDataType.Double, (IntPtr)(&slid), (IntPtr)(&min), (IntPtr)(&max), mixed ? Mixed : string.Empty, flags))
            {
                return false;
            }

            *value = Math.Clamp(Math.Round(slid, Decimals(range)), min, max);
            return true;
        }

        long low = (long)Math.Clamp(range.Min, long.MinValue, long.MaxValue);
        long high = (long)Math.Clamp(range.Max, long.MinValue, long.MaxValue);
        long whole = (long)Math.Clamp(Math.Round(*value), long.MinValue, long.MaxValue);

        if (!ImGui.SliderScalar(id, ImGuiDataType.S64, (IntPtr)(&whole), (IntPtr)(&low), (IntPtr)(&high), mixed ? Mixed : string.Empty, flags))
        {
            return false;
        }

        *value = whole;
        return true;
    }

    /// <summary>
    /// The number beside a slider: dragged across the range in about as far as the slider is long,
    /// or typed after a click, held inside the range's ends.
    /// </summary>
    private static unsafe bool Bounded(string id, FieldKind kind, double* value, FieldRange range, bool mixed)
    {
        const ImGuiSliderFlags flags = ImGuiSliderFlags.AlwaysClamp;

        if (kind is FieldKind.F32 or FieldKind.F64)
        {
            double min = range.Min;
            double max = range.Max;
            double dragged = *value;
            float speed = (float)Math.Max((max - min) / 300, 1e-6);
            if (!ImGui.DragScalar(id, ImGuiDataType.Double, (IntPtr)(&dragged), speed, (IntPtr)(&min), (IntPtr)(&max), mixed ? Mixed : "%.7g", flags))
            {
                return false;
            }

            *value = ImGui.GetIO().WantTextInput ? dragged : Math.Clamp(Math.Round(dragged, Decimals(range)), min, max);
            return true;
        }

        long low = (long)Math.Clamp(range.Min, long.MinValue, long.MaxValue);
        long high = (long)Math.Clamp(range.Max, long.MinValue, long.MaxValue);
        long whole = (long)Math.Clamp(Math.Round(*value), long.MinValue, long.MaxValue);
        float step = (float)Math.Max((high - low) / 300.0, 0.05);

        if (!ImGui.DragScalar(id, ImGuiDataType.S64, (IntPtr)(&whole), step, (IntPtr)(&low), (IntPtr)(&high), mixed ? Mixed : "%lld", flags))
        {
            return false;
        }

        *value = whole;
        return true;
    }

    /// <summary>How many decimals a slider moves in: enough to tell a thousandth of its length apart.</summary>
    /// <remarks>
    /// A slider rounds what is dragged to what it shows, so this is also how finely it moves: one
    /// decimal from zero to 720, two from zero to ten, three from zero to one.
    /// </remarks>
    private static int Decimals(FieldRange range)
    {
        double span = range.Max - range.Min;
        return span > 0 ? Math.Clamp((int)Math.Ceiling(-Math.Log10(span / 1000)), 0, 8) : 3;
    }
}
