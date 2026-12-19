using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>A Spline's knots in its Inspector section, a line each, as a Line's points are.</summary>
internal sealed partial class Panels
{
    /// <summary>The ways a spline turns at a knot, in the order its list shows them.</summary>
    private static readonly KnotMode[] KnotModes = [KnotMode.Auto, KnotMode.Mirrored, KnotMode.Broken, KnotMode.Corner];

    /// <summary>
    /// A Spline's knots, a line each - its X, its Y, its Z and how the spline turns there - with an x to
    /// take one away, two staying, and a + to add one after the last.
    /// </summary>
    private void DrawSplineKnots(SplineKnotsRow row)
    {
        ImGui.PushID("knots");
        _particleDrawn.Add(row.Choice);
        float size = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        IReadOnlyList<SplineKnot> knots = row.Knots;
        Vector2 line = ImGui.GetCursorScreenPos();
        float right = line.X + ImGui.GetContentRegionAvail().X;
        s_rowEnd = size + gap;
        Named(row.Label, "Where the spline goes, in its entity's space, and how it turns at each knot. Edit Spline places them and their handles in the Scene view", code: row.Code);
        s_rowEnd = 0f;
        ImGui.AlignTextToFramePadding();
        if (row.Mixed)
        {
            Said(Mixed);
        }
        else
        {
            Dim($"{knots.Count} · X · Y · Z · Mode");
        }

        ImGui.SetCursorScreenPos(new Vector2(right - size, line.Y));
        if (IconButton("add", Icons.Plus, new Vector2(size, size)))
        {
            row.Add();
        }

        Placed(_inspectorPlaces, "spline:knots.add");
        Tooltips.ForItem("Add a knot after the last");

        for (int index = 0; index < knots.Count && !row.Mixed; index++)
        {
            ImGui.PushID(index);
            SplineKnot knot = knots[index];
            s_rowEnd = size + gap;
            float width = Named(string.Empty, null);
            s_rowEnd = 0f;
            float each = MathF.Max(1f, (width - (3f * gap)) / 4f);
            Vector2 start = ImGui.GetCursorScreenPos();

            for (int axis = 0; axis < 3; axis++)
            {
                if (axis > 0)
                {
                    ImGui.SameLine(0f, gap);
                }

                float value = knot.Position[axis];
                ImGui.SetNextItemWidth(each);
                if (Drags.Float($"##{"xyz"[axis]}", ref value, 0.01f, 0f, 0f, $"{"XYZ"[axis]} %.3f"))
                {
                    Vector3 moved = knot.Position;
                    moved[axis] = value;
                    row.Set(index, moved);
                }

                Held(row.Choice);
            }

            ImGui.SameLine(0f, gap);
            ImGui.SetNextItemWidth(each);
            if (ImGui.BeginCombo("##mode", knot.Mode.ToString()))
            {
                foreach (KnotMode mode in KnotModes)
                {
                    if (Buttons.Selectable($"{mode}##{mode}", mode == knot.Mode) && mode != knot.Mode)
                    {
                        row.SetMode(index, mode);
                    }

                    Placed(_inspectorPlaces, $"spline:knots.{index}.mode.{mode}");
                }

                ImGui.EndCombo();
            }

            Placed(_inspectorPlaces, $"spline:knots.{index}.mode");
            Tooltips.ForItem("Auto: smooth, no handles. Mirrored: two handles in line, as long. Broken: each handle on its own. Corner: straight to each neighbor");

            ImGui.SetCursorScreenPos(new Vector2(start.X + width + gap, start.Y));
            ImGui.BeginDisabled(!row.Removable);
            if (IconButton("remove", Icons.X, new Vector2(size, size)))
            {
                row.Remove(index);
            }

            ImGui.EndDisabled();
            Placed(_inspectorPlaces, $"spline:knots.{index}.remove");
            Tooltips.ForItem(row.Removable ? "Take this knot away" : "A spline has two knots at least");
            ImGui.PopID();
        }

        ImGui.PopID();
    }
}
