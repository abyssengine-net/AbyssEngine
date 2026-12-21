using System.Globalization;
using System.Numerics;
using Abyss.DearImGui;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// A Terrain's brushes: chosen in its Inspector, with how the one chosen works, and stroked over its
/// ground in the Scene panel, their outline drawn on it. See <see cref="TerrainPainting"/>.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>Each brush: what it is, its icon, its name, and what its tooltip says.</summary>
    private static readonly (TerrainTool Tool, string Icon, string Name, string Tip)[] TerrainTools =
    [
        (TerrainTool.Raise, Icons.ArrowsDownUp, "Raise", "Raise the ground; Shift lowers it"),
        (TerrainTool.Smooth, Icons.Waves, "Smooth", "Smooth the ground"),
        (TerrainTool.Flatten, Icons.ArrowsInLineVertical, "Flatten", "Level the ground where the stroke starts"),
        (TerrainTool.SetHeight, Icons.Ruler, "SetHeight", "Level the ground at a height"),
        (TerrainTool.Paint, Icons.PaintBrush, "Paint", "Paint a layer"),
    ];

    /// <summary>
    /// A Terrain's brushes, a button each, lit while chosen, for the one Terrain picked; and, with one
    /// chosen, how it works.
    /// </summary>
    private void DrawTerrainBrush(TerrainBrushRow row)
    {
        TerrainPainting painting = _editor.TerrainPainting;
        ImGui.PushID("terrain-brush");
        float width = Named("Brush", "Sculpt its ground or paint its layers in the Scene panel", code: row.Code);
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        var each = new Vector2(MathF.Max(1f, (width - (gap * (TerrainTools.Length - 1))) / TerrainTools.Length), ImGui.GetFrameHeight());
        ImGui.BeginDisabled(painting.Target == 0 || painting.Painting);
        for (int at = 0; at < TerrainTools.Length; at++)
        {
            (TerrainTool tool, string icon, string name, string tip) = TerrainTools[at];
            if (at > 0)
            {
                ImGui.SameLine(0f, gap);
            }

            ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(painting.Tool == tool ? ImGuiCol.ButtonActive : ImGuiCol.Button));
            if (IconButton($"terrain-{name}", icon, each))
            {
                painting.Choose(tool);
            }

            ImGui.PopStyleColor();
            Placed(_inspectorPlaces, $"terrain:brush:{name}");
            Tooltips.ForItem(tip);
        }

        ImGui.EndDisabled();
        if (painting.Tool != TerrainTool.None)
        {
            DrawTerrainBrushSettings(painting, row.Layers);
        }

        ImGui.PopID();
    }

    /// <summary>How the brush chosen works: its Size, Strength and Falloff, and Set Height's Height or Paint's Layer.</summary>
    private void DrawTerrainBrushSettings(TerrainPainting painting, int layers)
    {
        float size = painting.Size;
        ImGui.SetNextItemWidth(Named("Size", "How wide the brush is, in the world's units"));
        if (Drags.Float("##size", ref size, Speed(size), 0f, 0f, "%.2f"))
        {
            painting.SetSize(size);
        }

        Placed(_inspectorPlaces, "terrain:brush:size");
        float strength = painting.Strength;
        ImGui.SetNextItemWidth(Named("Strength", "How hard the brush works"));
        if (Drags.Float("##strength", ref strength, 0.01f, 0f, 1f, "%.2f", ImGuiSliderFlags.AlwaysClamp))
        {
            painting.SetStrength(strength);
        }

        Placed(_inspectorPlaces, "terrain:brush:strength");
        float falloff = painting.Falloff;
        ImGui.SetNextItemWidth(Named("Falloff", "How much of the brush fades toward its edge"));
        if (Drags.Float("##falloff", ref falloff, 0.01f, 0f, 1f, "%.2f", ImGuiSliderFlags.AlwaysClamp))
        {
            painting.SetFalloff(falloff);
        }

        Placed(_inspectorPlaces, "terrain:brush:falloff");
        if (painting.Tool == TerrainTool.SetHeight)
        {
            float height = painting.Height;
            ImGui.SetNextItemWidth(Named("Height", "The height it levels the ground at, above the terrain's lowest"));
            if (Drags.Float("##height", ref height, Speed(height), 0f, 0f, "%.2f"))
            {
                painting.SetHeight(height);
            }

            Placed(_inspectorPlaces, "terrain:brush:height");
        }
        else if (painting.Tool == TerrainTool.Paint)
        {
            // A layer taken away since it was picked: the last there is.
            if (painting.Layer >= layers)
            {
                painting.SetLayer(layers - 1);
            }

            ImGui.SetNextItemWidth(Named("Layer", "The layer it paints"));
            if (ImGui.BeginCombo("##layer", LayerName(painting.Layer)))
            {
                for (int layer = 0; layer < layers; layer++)
                {
                    if (Buttons.Selectable(LayerName(layer), layer == painting.Layer))
                    {
                        painting.SetLayer(layer);
                    }

                    Placed(_inspectorPlaces, $"terrain:brush:layer:{layer}");
                }

                ImGui.EndCombo();
            }

            Placed(_inspectorPlaces, "terrain:brush:layer");
        }

        static string LayerName(int layer) => string.Create(CultureInfo.InvariantCulture, $"Layer {layer + 1}");
    }

    /// <summary>
    /// The pointer over the Scene panel told to the Terrain's brush chosen, as a ray into the world,
    /// while nothing else holds it and no stroke is under way; off the panel, no outline.
    /// </summary>
    private void PointTerrain(Vector2 at, Vector2 size, bool pointing)
    {
        TerrainPainting painting = _editor.TerrainPainting;
        if (!painting.Active || painting.Painting)
        {
            return;
        }

        if (pointing)
        {
            (Vector3 origin, Vector3 direction) = SceneLens.Ray(_editor.Scene.Camera, at, size);
            painting.Point(origin, direction);
        }
        else
        {
            painting.Leave();
        }
    }

    /// <summary>
    /// A press over the view with a brush chosen for the picked Terrain: a stroke begun where the
    /// pointer is over its ground, Shift lowering where the brush raises. False where none is chosen or
    /// the pointer is off the ground.
    /// </summary>
    private bool PressTerrain(Vector2 at, Vector2 size)
    {
        TerrainPainting painting = _editor.TerrainPainting;
        if (!painting.Active)
        {
            return false;
        }

        (Vector3 origin, Vector3 direction) = SceneLens.Ray(_editor.Scene.Camera, at, size);
        ImGuiIOPtr io = ImGui.GetIO();
        return painting.Begin(origin, direction, io.KeyShift, io.DeltaTime);
    }

    /// <summary>
    /// A stroke held on: moved to the pointer for the frame's time, Escape giving it up, and the
    /// button let go of making it one step of the undo.
    /// </summary>
    private void DragTerrain(Vector2 at, Vector2 size)
    {
        TerrainPainting painting = _editor.TerrainPainting;
        if (!painting.Painting)
        {
            return;
        }

        if (Popups.Escaped())
        {
            painting.Cancel();
        }
        else if (!ImGui.IsItemActive())
        {
            painting.End();
        }
        else
        {
            (Vector3 origin, Vector3 direction) = SceneLens.Ray(_editor.Scene.Camera, at, size);
            painting.Drag(origin, direction, ImGui.GetIO().DeltaTime);
        }
    }

    /// <summary>The brush's outline on the ground under the pointer, over the scene and under the handles.</summary>
    private void DrawTerrainOutline(Vector2 min, Vector2 size)
    {
        TerrainPainting painting = _editor.TerrainPainting;
        IReadOnlyList<Vector3> outline = painting.Outline;
        if (!painting.Active || outline.Count == 0)
        {
            return;
        }

        FlyCamera camera = _editor.Scene.Camera;
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        uint color = ImGui.ColorConvertFloat4ToU32(new Vector4(1f, 1f, 1f, 0.9f));
        for (int at = 0; at < outline.Count; at++)
        {
            if (SceneLens.Segment(camera, outline[at], outline[(at + 1) % outline.Count], size) is { } seen)
            {
                draw.AddLine(min + seen.From, min + seen.To, color, 2f);
            }
        }
    }
}
