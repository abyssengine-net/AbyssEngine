using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Moon in the editor: offered to a directional light that is no sun, grayed elsewhere with
/// why, and the Sun grayed on a moon; and its section, its numbers as a scene keeps them, and its
/// own color, apart from the light's.
/// </summary>
public sealed class MoonEditingTests : IDisposable
{
    private static readonly AddableComponent[] Catalog = [new(MoonEditor.Component, "abyss_core"), new(SunEditor.Component, "abyss_core")];

    private const string Scene = """
        {
          "abyssScene": 1,
          "assets": [],
          "entities": [ { "name": "Light", "transform": {}, "components": { "DirectionalLight": {}, "Moon": { "disk_size": 1.5, "through_the_air": false } } } ]
        }
        """;

    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    /// <summary>A Moon is offered to a directional light, and grayed on a point light, on what is no light and on a sun, as a Sun is on a moon.</summary>
    [Fact]
    public void TheMoonIsOfferedToADirectionalLightThatIsNoSun()
    {
        InspectorViewModel light = Carrying("DirectionalLight");
        Assert.Null(WhyNot(light, MoonEditor.Component));
        Assert.Equal("Moon", Assert.Single(light.AddComponent.Results, entry => entry.Component == MoonEditor.Component).Title);
        Assert.Equal("Only a directional light is a moon", WhyNot(Carrying("PointLight"), MoonEditor.Component));
        Assert.Equal("Only a directional light is a moon", WhyNot(Carrying(), MoonEditor.Component));
        Assert.Equal("Already a sun", WhyNot(Carrying("DirectionalLight", SunEditor.Component), MoonEditor.Component));
        Assert.Equal("Already a moon", WhyNot(Carrying("DirectionalLight", MoonEditor.Component), SunEditor.Component));
    }

    /// <summary>
    /// A Moon a scene keeps is a section of its own, titled Moon: its disk's size and whether it goes
    /// through the air as the scene says, its brightness as the real moon's, and its own Color,
    /// white as it is made.
    /// </summary>
    [Fact]
    public void TheMoonSectionShowsItsDiskAndItsColor()
    {
        World world = Made(World.Create(new WorldSetup { Assets = new AssetSetup() }));
        ulong light = Loaded(world);
        EditorViewModel editor = Editing(world, light);

        InspectorSection moon = Section(editor);
        Assert.Equal(
            [("disk_size", 1.5), ("disk_brightness", 2.0), ("through_the_air", 0.0)],
            moon.Lead.Fields.Select(field => (field.Name, Math.Round(Assert.Single(field.Values).Value, 4))));
        ColorViewModel color = Assert.IsType<ColorViewModel>(ColorOf(editor, "Moon").Color);
        Assert.Equal(new LinearColor(1, 1, 1, 1), color.Value);
        Assert.False(color.ShowsAlpha);
        Assert.Equal(new LightMoon(1.5f, 2f, Color.White, false), world.MoonOf(light));
    }

    /// <summary>
    /// A moon's Color set in its section colors its disk alone: the light keeps its own color, which
    /// lights the scene; undone, the moon is white again.
    /// </summary>
    [Fact]
    public void AMoonsColorIsItsOwnNotTheLights()
    {
        World world = Made(World.Create(new WorldSetup { Assets = new AssetSetup() }));
        ulong light = Loaded(world);
        EditorViewModel editor = Editing(world, light);

        ColorOf(editor, "Moon").Color!.Set(new LinearColor(0.2, 0.4, 1, 1));
        Vector3 told = new((float)ColorSpace.ToSrgb(0.2), (float)ColorSpace.ToSrgb(0.4), 1f);
        Color moon = world.MoonOf(light)!.Value.Color;
        Assert.True(Vector3.Distance(told, new Vector3(moon.R, moon.G, moon.B)) < 1e-4f, $"{world.MoonOf(light)}");
        Shown(editor);
        Assert.Equal(new LinearColor(1, 1, 1, 1), ColorOf(editor, "DirectionalLight").Color!.Value);

        editor.History.Undo.Execute();
        Assert.Equal(Color.White, world.MoonOf(light)!.Value.Color);
    }

    private World Made(World world)
    {
        _worlds.Add(world);
        return world;
    }

    /// <summary>The scene's moon light, loaded into the world.</summary>
    private static ulong Loaded(World world)
    {
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse(Scene), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();
        return loaded.Entities[0];
    }

    /// <summary>An editor on the world, with the light picked and its sections shown.</summary>
    private static EditorViewModel Editing(World world, ulong light)
    {
        var editor = new EditorViewModel(new Immediately(world));
        Shown(editor);
        editor.Select(light);
        Shown(editor);
        return editor;
    }

    private static void Shown(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    /// <summary>The color component <paramref name="component"/> of the light holds, as its section shows it.</summary>
    private static ChoiceViewModel ColorOf(EditorViewModel editor, string component) =>
        editor.Inspector.Components.Single(shown => shown.Name == component).Choices.Single(choice => choice.Path == "color");

    private static InspectorSection Section(EditorViewModel editor) =>
        Assert.Single(editor.Inspector.Sections, section => section.Title == "Moon");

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

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
