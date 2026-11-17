using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>A Line's points in its Inspector section, a line each, as an emitter's bursts are.</summary>
internal sealed partial class Panels
{
    /// <summary>A Line's points, a line each — its X, its Y and its Z — with an × to take one away, two staying, and a + to add one after the last.</summary>
    private void DrawLinePoints(LinePointsRow row)
    {
        ImGui.PushID("points");
        _particleDrawn.Add(row.Choice);
        float size = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        IReadOnlyList<Vector3> points = row.Points;
        Vector2 line = ImGui.GetCursorScreenPos();
        float right = line.X + ImGui.GetContentRegionAvail().X;
        s_rowEnd = size + gap;
        Named(row.Label, "Where the line goes, in its entity's space, or the world's with World Space. Edit Points places them in the Scene view", code: row.Code);
        s_rowEnd = 0f;
        ImGui.AlignTextToFramePadding();
        if (row.Mixed)
        {
            Said(Mixed);
        }
        else
        {
            Dim($"{points.Count} · X · Y · Z");
        }

        ImGui.SetCursorScreenPos(new Vector2(right - size, line.Y));
        if (IconButton("add", Icons.Plus, new Vector2(size, size)))
        {
            row.Add();
        }

        _inspectorPlaces["line:points.add"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Add a point after the last");

        for (int index = 0; index < points.Count && !row.Mixed; index++)
        {
            ImGui.PushID(index);
            Vector3 point = points[index];
            s_rowEnd = size + gap;
            float width = Named(string.Empty, null);
            s_rowEnd = 0f;
            float each = MathF.Max(1f, (width - (2f * gap)) / 3f);
            Vector2 start = ImGui.GetCursorScreenPos();

            for (int axis = 0; axis < 3; axis++)
            {
                if (axis > 0)
                {
                    ImGui.SameLine(0f, gap);
                }

                float value = point[axis];
                ImGui.SetNextItemWidth(each);
                if (ImGui.DragFloat($"##{"xyz"[axis]}", ref value, 0.01f, 0f, 0f, $"{"XYZ"[axis]} %.3f"))
                {
                    Vector3 moved = point;
                    moved[axis] = value;
                    row.Set(index, moved);
                }

                Held(row.Choice);
            }

            ImGui.SetCursorScreenPos(new Vector2(start.X + width + gap, start.Y));
            ImGui.BeginDisabled(!row.Removable);
            if (IconButton("remove", Icons.X, new Vector2(size, size)))
            {
                row.Remove(index);
            }

            ImGui.EndDisabled();
            _inspectorPlaces[$"line:points.{index}.remove"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(row.Removable ? "Take this point away" : "A line has two points at least");
            ImGui.PopID();
        }

        ImGui.PopID();
    }
}
