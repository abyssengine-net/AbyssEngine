using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Add Component, Remove Component and Reset, as a model: what can be added, found by typing, what
/// taking a section off takes with it - or why it cannot - and what can be set back.
/// </summary>
public sealed class AddRemoveComponentTests
{
    private const ulong Entity = 1;

    private sealed class LanternEditor : ComponentEditor
    {
        public override string Title => "Lantern Light";

        public override IReadOnlyList<string> Components { get; } = ["Lantern"];
    }

    private static readonly AddableComponent[] Catalog =
    [
        new("DirectionalLight", "bevy_light"),
        new("Disabled", "bevy_ecs"),
        new("LightProbe", "bevy_light"),
        new("Name", "bevy_ecs"),
        new("PointLight", "bevy_light"),
        new("Spin", "game"),
        new("Transform", "bevy_transform"),
        new("Velocity", "game"),
    ];

    private static InspectionSnapshot Carrying(long sequence, IReadOnlyList<AddableComponent>? addable, params ComponentSnapshot[] components) =>
        Snapshots.Of(sequence, [Snapshots.Entity(1)], selected: Entity, components: components) with { Addable = addable };

    private static ComponentSnapshot Transform(params string[] requiredBy) =>
        Snapshots.Described(1, "Transform", 40, Snapshots.Field("translation.x", 16, 0)) with
        {
            Required = requiredBy.Length > 0,
            RequiredBy = requiredBy,
        };

    private static List<string> Titles(InspectorViewModel inspector) =>
        [.. inspector.AddComponent.Results.Select(entry => entry.Title)];

    /// <summary>
    /// The list is what the engine can add, less what the entity carries and the entity's own
    /// parts, and says nothing until the engine has said.
    /// </summary>
    [Fact]
    public void TheListIsWhatCanBeAddedLessWhatIsThere()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Carrying(1, null, Transform(), Snapshots.Described(2, "Spin", 4, Snapshots.Field("speed", 0, 1))));

        Assert.False(inspector.AddComponent.Loaded);
        Assert.Empty(inspector.AddComponent.Results);

        inspector.Apply(Carrying(2, Catalog, Transform(), Snapshots.Described(2, "Spin", 4, Snapshots.Field("speed", 0, 1))));

        Assert.True(inspector.AddComponent.Loaded);
        Assert.Equal(["Directional Light", "Light Probe", "Point Light", "Velocity"], Titles(inspector));
    }

    /// <summary>
    /// The entity's link to the renderer is never shown, offered or taken, even once nothing that
    /// brought it is left to require it.
    /// </summary>
    /// <remarks>Bevy says it should last as long as the entity does.</remarks>
    [Fact]
    public void TheLinkToTheRendererIsTheEntitysOwn()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Carrying(
            1,
            [.. Catalog, new(InspectorViewModel.RendererLink, "bevy_extract")],
            Transform(),
            Snapshots.Described(9, InspectorViewModel.RendererLink, 0)));

        Assert.DoesNotContain(InspectorViewModel.RendererLink, inspector.Sections.Select(section => section.Title));
        Assert.DoesNotContain(InspectorViewModel.RendererLink, Titles(inspector));
    }

    /// <summary>
    /// A component that comes back - an undo of a removal - takes its place in the engine's order,
    /// not the end.
    /// </summary>
    [Fact]
    public void AComponentThatComesBackTakesItsPlace()
    {
        var inspector = new InspectorViewModel();
        ComponentSnapshot light = Snapshots.Described(2, "DirectionalLight", 32, Snapshots.Field("illuminance", 0, 10000));
        ComponentSnapshot config = Snapshots.Described(3, "CascadeShadowConfig", 12, Snapshots.Field("overlap_proportion", 0, 0.2));

        inspector.Apply(Carrying(1, null, Transform(), light, config));
        inspector.Apply(Carrying(2, null, Transform(), config));
        inspector.Apply(Carrying(3, null, Transform(), light, config));

        Assert.Equal(["Transform", "Directional Light", "CascadeShadowConfig"], inspector.Sections.Select(section => section.Title));
        Assert.Equal(["Transform", "DirectionalLight", "CascadeShadowConfig"], inspector.Components.Select(component => component.Name));
    }

    /// <summary>
    /// Typing narrows the list, and what starts with what was typed comes first; each line reads in
    /// words, as the section it makes is headed, and is found by the code's name too.
    /// </summary>
    [Fact]
    public void TypingNarrowsTheListAndWhatStartsWithItComesFirst()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Carrying(1, Catalog, Transform()));

        inspector.AddComponent.Search = "light";
        Assert.Equal(["Light Probe", "Directional Light", "Point Light"], Titles(inspector));

        inspector.AddComponent.Search = "LIGHT point";
        Assert.Equal(["Point Light"], Titles(inspector));

        inspector.AddComponent.Search = "directionallight";
        Assert.Equal(["Directional Light"], Titles(inspector));

        inspector.AddComponent.Search = "nothing like it";
        Assert.Empty(inspector.AddComponent.Results);
    }

    /// <summary>
    /// A game's component is named in full: its line reads its own name in words and says its
    /// namespace where the module is said, and it is found by its namespace too.
    /// </summary>
    [Fact]
    public void AComponentNamedInFullReadsByItsOwnNameUnderItsNamespace()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Carrying(1, [.. Catalog, new("Abyss.Orbit.KiteLine", "game")], Transform()));

        AddableEntry kite = Assert.Single(inspector.AddComponent.Results, entry => entry.Component == "Abyss.Orbit.KiteLine");
        Assert.Equal(("Kite Line", "Abyss.Orbit"), (kite.Title, kite.Module));
        Assert.Equal("game", Assert.Single(inspector.AddComponent.Results, entry => entry.Component == "Spin").Module);

        inspector.AddComponent.Search = "orbit";
        Assert.Equal(["Kite Line"], Titles(inspector));
        inspector.AddComponent.Search = "kite";
        Assert.Equal(["Kite Line"], Titles(inspector));
    }

    /// <summary>A component an editor is for is listed under the editor's title.</summary>
    [Fact]
    public void AnEditorsComponentIsListedUnderItsTitle()
    {
        var inspector = new InspectorViewModel();
        inspector.Editors.Register(new LanternEditor());
        inspector.Apply(Carrying(1, [.. Catalog, new("Lantern", "game")], Transform()));

        AddableEntry light = Assert.Single(inspector.AddComponent.Results, entry => entry.Component == "Lantern");
        Assert.Equal("Lantern Light", light.Title);
        Assert.IsType<LanternEditor>(light.Editor);
    }

    /// <summary>Opening the list asks for it; picking a line asks for that component to be added.</summary>
    [Fact]
    public void OpeningAsksForTheListAndPickingAddsTheComponent()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        int asked = 0;
        inspector.AddComponent.CatalogWanted += () => asked++;
        inspector.Apply(Carrying(1, Catalog, Transform()));

        inspector.AddComponent.Open();
        Assert.Equal(1, asked);

        inspector.AddComponent.Add(inspector.AddComponent.Results.Single(entry => entry.Component == "PointLight"));

        AddComponentChange added = Assert.IsType<AddComponentChange>(Assert.Single(changes));
        Assert.Equal((Entity, "PointLight"), (added.Entity, added.Component));
        Assert.Equal("add PointLight", added.Name);
    }

    /// <summary>
    /// Something else on the entity that requires a component stops it being taken off, and the
    /// menu says what.
    /// </summary>
    [Fact]
    public void WhatDependsOnAComponentStopsItBeingRemoved()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(Carrying(
            1,
            null,
            Transform("Mesh3d", "MeshMaterial3d<StandardMaterial>", "GlobalTransform"),
            Snapshots.Described(2, "GlobalTransform", 48) with { Computed = true },
            Snapshots.Undescribed(3, "Mesh3d", 24),
            Snapshots.Undescribed(4, "MeshMaterial3d<StandardMaterial>", 24)));

        InspectorSection transform = inspector.Sections.Single(section => section.Title == "Transform");
        Removal removal = inspector.RemovalOf(transform);

        Assert.False(removal.Allowed);
        Assert.Equal("Mesh3d and MeshMaterial3d<StandardMaterial> depend on it.", removal.Reason);
        Assert.False(inspector.Remove(transform));
        Assert.Empty(changes);
    }

    /// <summary>
    /// Taking a component off takes what Bevy works out for it that nothing staying needs - and
    /// leaves what somebody can see, and the markers that came along, which Bevy wants kept.
    /// </summary>
    [Fact]
    public void RemovingTakesWhatCameAlongThatNothingElseNeeds()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(Carrying(
            1,
            null,
            Transform("DirectionalLight", "Mesh3d"),
            Snapshots.Described(2, "DirectionalLight", 32, Snapshots.Field("illuminance", 0, 10000)),
            Snapshots.Described(3, "CascadesFrusta", 64) with { Computed = true, Required = true, RequiredBy = ["DirectionalLight"] },
            Snapshots.Described(4, InspectorViewModel.RendererLink, 0) with { Required = true, RequiredBy = ["DirectionalLight"] },
            Snapshots.Described(5, "CascadeShadowConfig", 12, Snapshots.Field("overlap_proportion", 0, 0.2)) with { Required = true, RequiredBy = ["DirectionalLight"] },
            Snapshots.Undescribed(6, "Mesh3d", 24)));

        InspectorSection light = inspector.Sections.Single(section => section.Title == "Directional Light");
        Removal removal = inspector.RemovalOf(light);

        Assert.True(removal.Allowed);
        Assert.Equal(["DirectionalLight"], removal.Components.Select(component => component.Name));
        Assert.Equal(["CascadesFrusta"], removal.Along.Select(component => component.Name));

        Assert.True(inspector.Remove(light));
        RemoveComponentChange removed = Assert.IsType<RemoveComponentChange>(Assert.Single(changes));
        Assert.Equal([2u], removed.Components.Select(component => component.Value));
        Assert.Equal([3u], removed.Along.Select(component => component.Value));
        Assert.Equal("remove Directional Light", removed.Name);
        Assert.NotEqual(0ul, removed.Token);
    }

    /// <summary>
    /// Reset sets a section back as one change, even one that others depend on, which cannot be
    /// removed: the transform a mesh needs is reset where it is.
    /// </summary>
    [Fact]
    public void ResetSetsASectionBackAsOneChange()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(Carrying(
            1,
            null,
            Transform("Mesh3d") with { HasDefault = true },
            Snapshots.Undescribed(3, "Mesh3d", 24) with { HasDefault = true }));

        InspectorSection transform = inspector.Sections.Single(section => section.Title == "Transform");
        Assert.False(inspector.RemovalOf(transform).Allowed);
        Assert.True(inspector.CanReset(transform));

        Assert.True(inspector.Reset(transform));
        ResetComponentChange reset = Assert.IsType<ResetComponentChange>(Assert.Single(changes));
        Assert.Equal((Entity, "reset Transform"), (reset.Entity, reset.Name));
        Assert.Equal([1u], reset.Components.Select(component => component.Value));
        Assert.NotEqual(0ul, reset.Token);
    }

    /// <summary>
    /// A component nothing says how to start - a type Bevy's registry cannot make - is not reset, and
    /// neither is one whose code is gone, which is kept as it was until code declares it again.
    /// </summary>
    [Fact]
    public void WhatNothingStartsOrNoCodeDeclaresIsNotReset()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(Carrying(
            1,
            null,
            Snapshots.Described(2, "Spin", 4, Snapshots.Field("speed", 0, 1)),
            Snapshots.Described(3, "Velocity", 4, Snapshots.Field("x", 0, 1)) with { HasDefault = true, Missing = true }));

        foreach (InspectorSection section in inspector.Sections)
        {
            Assert.False(inspector.CanReset(section), section.Title);
            Assert.False(inspector.Reset(section), section.Title);
        }

        Assert.Empty(changes);
    }
}
