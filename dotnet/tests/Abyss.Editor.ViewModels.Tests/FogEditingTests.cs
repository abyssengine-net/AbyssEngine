using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Volumetric fog in the editor: Volumetric Fog offered to a 3D camera alone, grayed elsewhere with
/// why; a light's Volumetric switch in its section; and a Fog Volume's section, its density texture
/// a slot that takes a 3D texture alone.
/// </summary>
public sealed class FogEditingTests
{
    private const ulong Entity = 1;

    private static readonly AddableComponent[] Catalog =
    [
        new(VolumetricFogEditor.Component, "bevy_light"),
        new(FogVolumeEditor.Component, "bevy_light"),
        new(LightEditor.Volumetric, "bevy_light"),
        new(LightEditor.Point, "bevy_light"),
    ];

    /// <summary>
    /// Volumetric Fog is offered to a 3D camera and grayed on a 2D one and on what is no camera; a Fog
    /// Volume to anything.
    /// </summary>
    [Fact]
    public void FogIsOfferedWhereItIsDrawn()
    {
        InspectorViewModel camera = Carrying("Camera", "Camera3d");
        Assert.Null(WhyNot(camera, VolumetricFogEditor.Component));
        Assert.Equal("Volumetric Fog", Assert.Single(camera.AddComponent.Results, entry => entry.Component == VolumetricFogEditor.Component).Title);
        Assert.Equal("Only a 3D camera draws volumetric fog", WhyNot(Carrying("Camera", "Camera2d"), VolumetricFogEditor.Component));
        Assert.Equal("Only a 3D camera draws volumetric fog", WhyNot(Carrying(), VolumetricFogEditor.Component));

        Assert.Null(WhyNot(Carrying(), FogVolumeEditor.Component));
        Assert.Equal("Fog Volume", Assert.Single(Carrying().AddComponent.Results, entry => entry.Component == FogVolumeEditor.Component).Title);
    }

    /// <summary>
    /// Each light's section is headed as that light and ends in Volumetric, a switch on while it carries
    /// Bevy's marker: switched, the marker is put on or taken off, and it is no section of its own nor
    /// offered by Add Component. A light of another kind is grayed in Add Component, as one entity is
    /// one light.
    /// </summary>
    [Fact]
    public void ALightsVolumetricIsASwitchInItsSection()
    {
        foreach ((string light, string title) in new[] { ("DirectionalLight", "Directional Light"), ("PointLight", "Point Light"), ("SpotLight", "Spot Light") })
        {
            InspectorViewModel lit = Carrying(light);
            InspectorSection section = Assert.Single(lit.Sections);
            Assert.Equal(title, section.Title);
            MarkerSwitchRow volumetric = Assert.IsType<MarkerSwitchRow>(section.Rows![^1]);
            Assert.Equal(("Volumetric", false), (volumetric.Label, volumetric.On));
            Assert.DoesNotContain(lit.AddComponent.Results, entry => entry.Component == LightEditor.Volumetric);
        }

        InspectorViewModel shining = Carrying("DirectionalLight", "VolumetricLight");
        Assert.Equal(["Directional Light"], shining.Sections.Select(section => section.Title));
        MarkerSwitchRow on = Assert.IsType<MarkerSwitchRow>(shining.Sections[0].Rows![^1]);
        Assert.True(on.On);
        var changes = new List<Change>();
        shining.Changed += changes.Add;
        on.Set(false);
        Assert.Equal([Snapshots.Component(4)], Assert.IsType<RemoveComponentChange>(Assert.Single(changes)).Components);

        var off = Carrying("DirectionalLight");
        off.Changed += changes.Add;
        Assert.IsType<MarkerSwitchRow>(off.Sections[0].Rows![^1]).Set(true);
        Assert.Equal(LightEditor.Volumetric, Assert.IsType<AddComponentChange>(changes[^1]).Component);

        Assert.Equal("It is a Directional Light already: remove it first", WhyNot(Carrying("DirectionalLight"), LightEditor.Point));
        Assert.Null(WhyNot(Carrying(), LightEditor.Point));
        Assert.Equal("Point Light", Assert.Single(Carrying().AddComponent.Results, entry => entry.Component == LightEditor.Point).Title);
    }

    /// <summary>
    /// A Fog Volume captured as the editor captures it is one section: its color and density, then its
    /// Density Texture, a slot that offers and takes an image imported as a 3D texture alone and none of
    /// the engine's shapes, then the texture's offset, its absorption, scattering and light.
    /// </summary>
    [Fact]
    public void AFogVolumesSectionTakesA3DTexture()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 14,
              "assets": [],
              "entities": [ { "name": "Mist", "transform": {}, "components": { "FogVolume": { "density_factor": 0.4 } } } ]
            }
            """), world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        world.RunBevyFrame();

        var capture = new WorldInspector { Selected = loaded.Entities[0] };
        var inspector = new InspectorViewModel();
        inspector.Apply(capture.Capture(world));
        IReadOnlyList<InspectorRow> rows = inspector.Sections.Single(section => section.Title == "Fog Volume").Rows!;
        Assert.Equal(3, rows.Count);

        FieldsRow thick = Assert.IsType<FieldsRow>(rows[0]);
        Assert.True(thick.Shows("fog_color") && thick.Shows("density_factor"));
        SpriteImageRow texture = Assert.IsType<SpriteImageRow>(rows[1]);
        Assert.Equal(("Density Texture", FogVolumeEditor.DensityTexture, "None"), (texture.Label, texture.Code, texture.Empty));
        Assert.True(texture.Volumes);
        Assert.False(texture.Cubemaps || texture.OffersShapes || texture.Slices);

        FieldsRow light = Assert.IsType<FieldsRow>(rows[2]);
        foreach (string shown in new[] { "density_texture_offset", "absorption", "scattering", "scattering_asymmetry", "light_tint", "light_intensity" })
        {
            Assert.True(light.Shows(shown), shown);
        }

        Assert.False(thick.Shows("density_texture") || light.Shows("density_texture"));
    }

    private static InspectorViewModel Carrying(params string[] components)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: [.. components.Select((name, at) => Snapshots.Undescribed((uint)(3 + at), name, 8))]) with
        {
            Addable = Catalog,
        });
        return inspector;
    }

    private static string? WhyNot(InspectorViewModel inspector, string component) =>
        Assert.Single(inspector.AddComponent.Results, entry => entry.Component == component).WhyNot;
}
