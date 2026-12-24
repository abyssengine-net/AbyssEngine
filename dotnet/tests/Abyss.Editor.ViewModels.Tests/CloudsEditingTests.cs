using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Clouds in the editor: offered to a 3D camera alone, grayed elsewhere with why; and their section,
/// their fields in groups with a slot for each texture beside its size, the shape's and the
/// detail's taking a 3D texture alone.
/// </summary>
public sealed class CloudsEditingTests
{
    private static readonly AddableComponent[] Catalog = [new(CloudsEditor.Component, "abyss_core")];

    /// <summary>Clouds are offered to a 3D camera and grayed on a 2D one and on what is no camera.</summary>
    [Fact]
    public void CloudsAreOfferedWhereTheyAreDrawn()
    {
        InspectorViewModel camera = Carrying("Camera", "Camera3d");
        Assert.Null(WhyNot(camera, CloudsEditor.Component));
        Assert.Equal("Clouds", Assert.Single(camera.AddComponent.Results, entry => entry.Component == CloudsEditor.Component).Title);
        Assert.Equal("Only a 3D camera draws clouds", WhyNot(Carrying("Camera", "Camera2d"), CloudsEditor.Component));
        Assert.Equal("Only a 3D camera draws clouds", WhyNot(Carrying(), CloudsEditor.Component));
    }

    /// <summary>
    /// Clouds captured as the editor captures them are one section: how much and how thick, the band and
    /// the wind; the shape's size and its texture; the detail's size and erosion and its texture; the
    /// weather's size and its texture; then their look and quality. Each texture is the engine's own until
    /// one is chosen; the shape's and the detail's take an image imported as a 3D texture alone, the
    /// weather's any flat one, and none offers the engine's shapes.
    /// </summary>
    [Fact]
    public void TheCloudsSectionHasASlotForEachTexture()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [ { "name": "Camera", "transform": {}, "components": { "Camera3d": {}, "Clouds": { "coverage": 0.6 } } } ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();

        var capture = new WorldInspector { Selected = loaded.Entities[0] };
        var inspector = new InspectorViewModel();
        inspector.Apply(capture.Capture(world));
        IReadOnlyList<InspectorRow> rows = inspector.Sections.Single(section => section.Title == "Clouds").Rows!;
        Assert.Equal(8, rows.Count);

        void Shows(InspectorRow row, params string[] fields)
        {
            FieldsRow part = Assert.IsType<FieldsRow>(row);
            foreach (string field in fields)
            {
                Assert.True(part.Shows(field), field);
            }

            Assert.False(part.Shows(CloudsEditor.ShapeTexture) || part.Shows(CloudsEditor.WeatherTexture));
        }

        SpriteImageRow Slot(InspectorRow row, string label, string code, bool volumes)
        {
            SpriteImageRow slot = Assert.IsType<SpriteImageRow>(row);
            Assert.Equal((label, code, "Built-in"), (slot.Label, slot.Code, slot.Empty));
            Assert.Equal(volumes, slot.Volumes);
            Assert.False(slot.Cubemaps || slot.OffersShapes || slot.Slices);
            return slot;
        }

        Shows(rows[0], "coverage", "density", "cloud_type", "bottom", "top", "wind");
        Shows(rows[1], "shape_size");
        Slot(rows[2], "Shape Texture", CloudsEditor.ShapeTexture, volumes: true);
        Shows(rows[3], "detail_size", "erosion");
        Slot(rows[4], "Detail Texture", CloudsEditor.DetailTexture, volumes: true);
        Shows(rows[5], "weather_size");
        Slot(rows[6], "Weather Texture", CloudsEditor.WeatherTexture, volumes: false);
        Shows(rows[7], "color", "silver_lining", "shadow_strength", "fade_distance", "quality");
    }

    private static InspectorViewModel Carrying(params string[] components)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: 1, components: [.. components.Select((name, at) => Snapshots.Undescribed((uint)(3 + at), name, 8))]) with
        {
            Addable = Catalog,
        });
        return inspector;
    }

    private static string? WhyNot(InspectorViewModel inspector, string component) =>
        Assert.Single(inspector.AddComponent.Results, entry => entry.Component == component).WhyNot;
}
