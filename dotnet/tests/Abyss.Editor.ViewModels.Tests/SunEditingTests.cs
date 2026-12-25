using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Sun in the editor: offered to a directional light alone, grayed elsewhere with why; and its
/// section, its numbers as a scene keeps them.
/// </summary>
public sealed class SunEditingTests
{
    private static readonly AddableComponent[] Catalog = [new(SunEditor.Component, "abyss_core")];

    /// <summary>A Sun is offered to a directional light, and grayed on a point light and on what is no light.</summary>
    [Fact]
    public void TheSunIsOfferedToADirectionalLight()
    {
        InspectorViewModel light = Carrying("DirectionalLight");
        Assert.Null(WhyNot(light, SunEditor.Component));
        Assert.Equal("Sun", Assert.Single(light.AddComponent.Results, entry => entry.Component == SunEditor.Component).Title);
        Assert.Equal("Only a directional light is a sun", WhyNot(Carrying("PointLight"), SunEditor.Component));
        Assert.Equal("Only a directional light is a sun", WhyNot(Carrying(), SunEditor.Component));
    }

    /// <summary>
    /// A Sun a scene keeps is a section of its own, titled Sun, showing its disk's size and whether it
    /// goes through the air as the scene says, and its brightness, glare and shafts as the real sun's.
    /// </summary>
    [Fact]
    public void TheSunSectionShowsItsDisk()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [ { "name": "Light", "transform": {}, "components": { "DirectionalLight": {}, "Sun": { "disk_size": 1.5, "through_the_air": false } } } ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();

        var capture = new WorldInspector { Selected = loaded.Entities[0] };
        var inspector = new InspectorViewModel();
        inspector.Apply(capture.Capture(world));
        InspectorSection sun = inspector.Sections.Single(section => section.Title == "Sun");
        Assert.Equal(
            [("disk_size", 1.5), ("disk_brightness", 1.0), ("glare", 1.0), ("through_the_air", 0.0), ("shafts", 1.0)],
            sun.Lead.Fields.Select(field => (field.Name, Math.Round(Assert.Single(field.Values).Value, 4))));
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
