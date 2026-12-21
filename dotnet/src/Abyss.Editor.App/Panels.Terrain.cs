using System.Globalization;
using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// The Terrain's Inspector: its Resolution and its heights to and from another tool's file, then its
/// Layers, each folded under its name with an x taking it away, and a + adding one. See
/// <see cref="TerrainEditor"/>.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>A heights file Import Heights' dialog answered with, from its thread, and the Terrains it was asked for: taken on the next frame.</summary>
    private HeightsChosen? _heightsToImport;

    /// <summary>Where Export Heights' dialog answered to write, from its thread, and the Terrain it was asked for: taken on the next frame.</summary>
    private HeightsChosen? _heightsToExport;

    /// <summary>A file a heights dialog answered with, and the Terrains it was asked for.</summary>
    private sealed record HeightsChosen(string File, ulong[] Entities);

    /// <summary>Does what the heights dialogs answered since the last frame.</summary>
    private void TakeHeights()
    {
        if (Interlocked.Exchange(ref _heightsToImport, null) is { } import)
        {
            _editor.Terrains.ImportHeights(import.Entities, import.File);
        }

        if (Interlocked.Exchange(ref _heightsToExport, null) is { Entities: [ulong entity, ..] } export)
        {
            _editor.Terrains.ExportHeights(entity, export.File);
        }
    }

    /// <summary>
    /// A Terrain's Resolution, the samples a side of its ground, picked from those a terrain may have;
    /// and its Heights, put in from another tool's file and taken out to one.
    /// </summary>
    private void DrawTerrainHeights(TerrainHeightsRow row)
    {
        ImGui.PushID("terrain-heights");
        int? resolution = row.File is { } file ? _editor.Terrains.ResolutionOf(row.Entity, file) : null;
        float width = Named("Resolution", "How many heights its ground has along each side: more holds finer shapes, in a larger file", code: row.Code);
        ImGui.SetNextItemWidth(width);
        string shown = resolution is { } held ? Sides(held) : Mixed;
        if (ImGui.BeginCombo("##resolution", shown))
        {
            foreach (int each in TerrainEditing.Resolutions)
            {
                if (Buttons.Selectable(Sides(each), each == resolution) && each != resolution)
                {
                    _editor.Terrains.SetResolution(_editor.Hierarchy.PickedIds, each);
                }

                Placed(_inspectorPlaces, $"terrain:resolution:{each}");
            }

            ImGui.EndCombo();
        }

        Placed(_inspectorPlaces, "terrain:resolution");

        width = Named("Heights", "Its ground's heights from another tool's file, or to one: a 16-bit grayscale PNG, or raw 16-bit heights");
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        var each2 = new Vector2(MathF.Max(1f, (width - gap) / 2f), 0f);
        ImGui.BeginDisabled(Files.Busy);
        if (Buttons.Text("Import...", each2))
        {
            ulong[] entities = [.. _editor.Hierarchy.PickedIds];
            Files.AskForHeights(chosen => Volatile.Write(ref _heightsToImport, chosen is null ? null : new HeightsChosen(chosen, entities)));
        }

        Placed(_inspectorPlaces, "terrain:import");
        Tooltips.ForItem("Give it the heights in another tool's file");
        ImGui.SameLine(0f, gap);
        if (Buttons.Text("Export...", each2))
        {
            ulong[] entity = [row.Entity];
            string name = _editor.Inspector.EntityHeader.Name is { Length: > 0 } called ? called : "Terrain";
            Files.AskToSaveHeights($"{name}.png", chosen => Volatile.Write(ref _heightsToExport, chosen is null ? null : new HeightsChosen(chosen, entity)));
        }

        Placed(_inspectorPlaces, "terrain:export");
        Tooltips.ForItem("Write its heights to a file for another tool");
        ImGui.EndDisabled();
        ImGui.PopID();

        static string Sides(int samples) => string.Create(CultureInfo.InvariantCulture, $"{samples} x {samples}");
    }

    /// <summary>
    /// A Terrain's layers under their heading, a + on it adding one; each folded under its name, an x
    /// on it taking it away, the last kept.
    /// </summary>
    private void DrawTerrainLayers(TerrainLayersRow row)
    {
        ImGui.PushID("terrain-layers");
        ImGui.SetNextItemOpen(true, ImGuiCond.Once);
        ImGui.SetNextItemAllowOverlap();
        Vector2 start = ImGui.GetCursorScreenPos();
        float right = start.X + ImGui.GetContentRegionAvail().X;
        bool open = Buttons.TreeNode("Layers##layers", ImGuiTreeNodeFlags.NoTreePushOnOpen | ImGuiTreeNodeFlags.SpanAvailWidth);
        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        _inspectorPlaces["terrain:layers"] = (min, max);
        ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, max.Y), max, ImGui.GetColorU32(ImGuiCol.Separator));
        Vector2 after = ImGui.GetCursorScreenPos();

        float size = max.Y - min.Y;
        ImGui.SetCursorScreenPos(new Vector2(right - size, min.Y));
        ImGui.BeginDisabled(!row.CanAdd);
        if (IconButton("add", Icons.Plus, new Vector2(size, size)))
        {
            row.Add();
        }

        ImGui.EndDisabled();
        Placed(_inspectorPlaces, "terrain:add");
        Tooltips.ForItem(row.CanAdd ? "Add a layer" : $"A terrain blends up to {TerrainLayersRow.MostLayers} layers");
        ImGui.SetCursorScreenPos(after);

        if (open)
        {
            foreach (TerrainLayerRow layer in row.Layers)
            {
                DrawTerrainLayer(layer, row.Layers.Count > 1);
            }
        }

        ImGui.PopID();
    }

    /// <summary>One of a Terrain's layers, folded under its name, an x at its right taking it away where it is not the last.</summary>
    private void DrawTerrainLayer(TerrainLayerRow layer, bool removable)
    {
        ImGui.PushID(layer.Code);
        ImGui.SetNextItemOpen(true, ImGuiCond.Once);
        ImGui.SetNextItemAllowOverlap();
        Vector2 start = ImGui.GetCursorScreenPos();
        float right = start.X + ImGui.GetContentRegionAvail().X;
        bool open = Buttons.TreeNode($"{layer.Label}##layer", ImGuiTreeNodeFlags.NoTreePushOnOpen);
        _inspectorPlaces[$"terrain:{layer.Code}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Vector2 after = ImGui.GetCursorScreenPos();

        float size = ImGui.GetFrameHeight();
        ImGui.SetCursorScreenPos(new Vector2(right - size, start.Y));
        ImGui.BeginDisabled(!removable);
        if (IconButton("remove", Icons.X, new Vector2(size, size)))
        {
            _editor.Terrains.RemoveLayer(_editor.Hierarchy.PickedIds, layer.Index);
        }

        ImGui.EndDisabled();
        Placed(_inspectorPlaces, $"terrain:remove:{layer.Index}");
        Tooltips.ForItem(removable ? "Take the layer away, its paint with it" : "A terrain keeps one layer at least");
        ImGui.SetCursorScreenPos(after);

        if (open)
        {
            foreach (InspectorRow inside in layer.Rows)
            {
                DrawRow(inside);
            }
        }

        ImGui.PopID();
    }

    /// <summary>Numbers side by side inside one of a component's values, each after its axis: a Terrain layer's Tile Size.</summary>
    private void DrawPartVector(PartVectorRow row)
    {
        if (!row.There)
        {
            return;
        }

        _particleDrawn.Add(row.Part.Choice);
        ImGui.PushID($"part:{row.Code}");
        float width = Named(row.Label, null, code: row.Code);
        float spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        float each = (width - (spacing * (row.Axes.Count - 1))) / row.Axes.Count;
        for (int at = 0; at < row.Axes.Count; at++)
        {
            if (at > 0)
            {
                ImGui.SameLine(0f, spacing);
            }

            ImGui.PushID(at);
            ImGui.SetNextItemWidth(Axis(row.Axes[at], each));
            float value = row.Value(at);
            if (Drags.Float("##value", ref value, Speed(value), float.IsFinite(row.Least) ? row.Least : 0f, 0f, row.Format))
            {
                row.Set(at, value);
            }

            Held(row.Part.Choice);
            ImGui.PopID();
        }

        Placed(_inspectorPlaces, $"part:{row.Code}");
        ImGui.PopID();
    }
}
