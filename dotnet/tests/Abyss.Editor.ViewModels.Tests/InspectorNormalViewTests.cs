using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The inspector's normal view - what a person edits - its Debug view, the editors that take on
/// components, and the entity's header: its name, and whether it is switched on.
/// </summary>
public sealed class InspectorNormalViewTests
{
    private const ulong Entity = 1;

    /// <summary>An editor that takes on a lantern and a second component that goes with it.</summary>
    private sealed class LanternEditor : ComponentEditor
    {
        public override string Title => "Lantern Light";

        public override IReadOnlyList<string> Components { get; } = ["Lantern", "LanternExtras"];
    }

    /// <summary>An editor whose title is not how the words would write it.</summary>
    private sealed class WindEditor : ComponentEditor
    {
        public override string Title => "Wind zone";

        public override IReadOnlyList<string> Components { get; } = ["WindZone"];
    }

    /// <summary>A cube as the editor's scene has one, and then some.</summary>
    /// <remarks>
    /// In the engine's order, where the transform is not first. Each name stands for what the
    /// engine would say about it - computed, required by something else here, a marker, or not
    /// describable.
    /// </remarks>
    private static InspectionSnapshot Cube(string? name = null, params ComponentSnapshot[] extra) =>
        Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(1, "GlobalTransform", 48, Snapshots.Field("translation.x", 36, 0)) with { Computed = true },
                Snapshots.Undescribed(2, "ChildOf", 8),
                Snapshots.Described(3, "Transform", 48, Snapshots.Field("translation.x", 16, 0)),
                Snapshots.Described(4, "TransformTreeChanged", 0) with { Computed = true, Required = true },
                Snapshots.Undescribed(5, "InScene", 8),
                Snapshots.Undescribed(6, "Stance", 1) with { Required = true },
                Snapshots.Undescribed(7, "Mesh3d", 24),
                Snapshots.Described(8, InspectorViewModel.RendererLink, 0) with { Required = true },
                Snapshots.Described(9, "TransmittedShadowReceiver", 0),
                Snapshots.Described(10, "Spin", 4, Snapshots.Field("speed", 0, 1)),
                .. extra,
            ]) with { SelectedName = name };

    private static List<string> Titles(InspectorViewModel inspector) =>
        [.. inspector.Sections.Select(section => section.Title)];

    /// <summary>
    /// The normal view leaves out what Bevy works out, the entity's own parts and the markers that
    /// came along with something; it keeps a marker somebody put there, puts the transform first,
    /// and names at the bottom what it cannot show. Debug has everything.
    /// </summary>
    [Fact]
    public void TheNormalViewShowsWhatAPersonEdits()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Cube());

        Assert.Equal(["Transform", "Mesh 3D", "TransmittedShadowReceiver", "Spin"], Titles(inspector));
        Assert.Equal(["Stance"], inspector.Unshown);

        // Debug is the view there always was: every component, in the engine's order.
        Assert.Equal(10, inspector.Components.Count);
        Assert.Equal("GlobalTransform", inspector.Components[0].Name);
    }

    /// <summary>
    /// An element's classes come before the rest, and its preview classes right after them, whatever order
    /// the engine lists them in: the classes its sheets select it by, then those the editor shows it with.
    /// </summary>
    [Fact]
    public void PreviewClassesFollowAnElementsClasses()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(1, "Spin", 4, Snapshots.Field("speed", 0, 1)),
                Snapshots.Described(2, "UiPreviewClasses", 4, Snapshots.Field("0", 0, 0)),
                Snapshots.Described(3, "UiClasses", 4, Snapshots.Field("0", 0, 0)),
            ]));

        Assert.Equal(["UiClasses", "UiPreviewClasses", "Spin"], Titles(inspector));
    }

    /// <summary>
    /// A mesh and a material, which hold only an asset each, have sections of their own, a slot
    /// each naming it as a scene does, the material's header saying which kind it is; where the
    /// others picked hold another, the slot says so.
    /// </summary>
    [Fact]
    public void AMeshAndAMaterialHaveSlotsOfTheirOwn()
    {
        InspectionSnapshot Drawn(ulong entity, string mesh, string material, string kind) =>
            Snapshots.Of(
                1,
                [Snapshots.Entity(1), Snapshots.Entity(2)],
                selected: entity,
                components:
                [
                    Snapshots.Undescribed(7, "Mesh3d", 24),
                    Snapshots.Undescribed(8, kind, 24),
                ],
                material: Snapshots.Surface(path: material)) with { Mesh = new MeshSnapshot(new MeshId((1UL << 56) | 3), mesh) };

        var inspector = new InspectorViewModel();
        inspector.Apply(Drawn(Entity, "Cube", "materials/Red.mat", MeshMaterialEditor.Standard));
        Assert.Equal(["Mesh 3D", "Mesh Material 3D"], Titles(inspector));
        Assert.Empty(inspector.Unshown);

        InspectorSection meshed = inspector.Sections[0];
        AssetSlotRow mesh = Assert.IsType<AssetSlotRow>(meshed.Rows![0]);
        Assert.Equal((AssetSlotKind.Mesh, "Mesh", "Cube", false), (mesh.Kind, mesh.Label, mesh.Key, mesh.Mixed));
        Assert.Null(meshed.Detail);

        InspectorSection drawn = inspector.Sections[1];
        AssetSlotRow material = Assert.IsType<AssetSlotRow>(Assert.Single(drawn.Rows!));
        Assert.Equal((AssetSlotKind.Material, "materials/Red.mat"), (material.Kind, material.Key));
        Assert.Equal("Standard Material", drawn.Detail);

        var shaded = new InspectorViewModel();
        shaded.Apply(Drawn(Entity, "Cube", "materials/Glow.mat", MeshMaterialEditor.Shaded));
        Assert.Equal("Shader Material", shaded.Sections[1].Detail);

        // Another picked, drawn as a sphere with the same material.
        var several = new InspectorViewModel();
        several.Inspect(Entity, [2]);
        InspectionSnapshot other = Drawn(2, "Sphere", "materials/Red.mat", MeshMaterialEditor.Standard);
        several.Apply(Drawn(Entity, "Cube", "materials/Red.mat", MeshMaterialEditor.Standard) with { Also = [other] });
        Assert.True(Assert.IsType<AssetSlotRow>(several.Sections[0].Rows![0]).Mixed, "a cube and a sphere");
        Assert.False(Assert.IsType<AssetSlotRow>(several.Sections[1].Rows![0]).Mixed, "the same material");
    }

    /// <summary>
    /// A mesh's Cast Shadows and Receive Shadows are switches in its section, on while it carries
    /// neither of Bevy's markers; switched, the marker is put on or taken off, as Add Component and
    /// Remove Component would, the markers no section of their own nor offered by Add Component; and
    /// where the others picked are switched otherwise, the switch says so.
    /// </summary>
    [Fact]
    public void AMeshsShadowsAreSwitchesInItsSection()
    {
        static InspectionSnapshot Meshed(ulong entity, params ComponentSnapshot[] markers) =>
            Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: entity, components: [Snapshots.Undescribed(7, "Mesh3d", 24), .. markers]) with
            {
                Addable = [new("NotShadowCaster", "bevy_light"), new("NotShadowReceiver", "bevy_light"), new("TransmittedShadowReceiver", "bevy_light")],
            };

        var inspector = new InspectorViewModel();
        var changes = new List<Change>();
        inspector.Changed += changes.Add;
        inspector.Apply(Meshed(Entity, Snapshots.Described(9, "NotShadowCaster", 0)));

        Assert.Equal(["Mesh 3D"], Titles(inspector));
        IReadOnlyList<InspectorRow> rows = inspector.Sections[0].Rows!;
        MarkerSwitchRow cast = Assert.IsType<MarkerSwitchRow>(rows[1]);
        MarkerSwitchRow receive = Assert.IsType<MarkerSwitchRow>(rows[2]);
        Assert.Equal(("Cast Shadows", false), (cast.Label, cast.On));
        Assert.Equal(("Receive Shadows", true), (receive.Label, receive.On));

        cast.Set(true);
        RemoveComponentChange removed = Assert.IsType<RemoveComponentChange>(Assert.Single(changes));
        Assert.Equal([Snapshots.Component(9)], removed.Components);
        receive.Set(false);
        Assert.Equal("NotShadowReceiver", Assert.IsType<AddComponentChange>(changes[1]).Component);
        cast.Set(false);
        Assert.Equal(2, changes.Count);

        inspector.AddComponent.Search = "shadow";
        Assert.Equal(["Transmitted Shadow Receiver"], inspector.AddComponent.Results.Select(entry => entry.Title));

        var several = new InspectorViewModel();
        several.Inspect(Entity, [2]);
        several.Apply(Meshed(Entity, Snapshots.Described(9, "NotShadowCaster", 0)) with { Also = [Meshed(2, Snapshots.Described(10, "NotShadowReceiver", 0))] });
        Assert.True(Assert.IsType<MarkerSwitchRow>(several.Sections[0].Rows![1]).Mixed, "one casts, one does not");
        Assert.True(Assert.IsType<MarkerSwitchRow>(several.Sections[0].Rows![2]).Mixed, "one receives, one does not");
    }

    /// <summary>
    /// The marks a scene file keeps its bookkeeping with - the name it gave an entity, and which
    /// prefab an instance came from - are numbers nobody reads, so the normal view leaves them out
    /// and Debug has them.
    /// </summary>
    [Fact]
    public void TheNormalViewLeavesOutTheSceneFilesMarks()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Cube(
            null,
            Snapshots.Described(11, "SceneEntityId", 8, Snapshots.Field("Low", 0, 287364587, FieldKind.U32), Snapshots.Field("High", 4, 55749, FieldKind.U32)),
            Snapshots.Described(12, "PrefabInstance", 16, Snapshots.Field("A", 0, 1, FieldKind.U32))));

        Assert.Equal(["Transform", "Mesh 3D", "TransmittedShadowReceiver", "Spin"], Titles(inspector));
        Assert.DoesNotContain("SceneEntityId", inspector.Unshown);
        Assert.Contains(inspector.Components, component => component.Name == "SceneEntityId");
        Assert.Contains(inspector.Components, component => component.Name == "PrefabInstance");
    }

    /// <summary>
    /// A section is headed by what it shows: an editor's by its title, and a component's by its
    /// name in words, a game's as much as the engine's - a component is data, and no script; what the
    /// code calls it is still the section's title.
    /// </summary>
    [Fact]
    public void ASectionIsHeadedInWords()
    {
        // An editor's title is its own, even where the game declares the name.
        var inspector = new InspectorViewModel { Declared = name => name is "Spin" or "Lantern Light" };
        inspector.Editors.Register(new LanternEditor());
        inspector.Editors.Register(new WindEditor());
        inspector.Apply(Cube(
            null,
            Snapshots.Described(11, "Lantern", 8, Snapshots.Field("intensity", 0, 800)),
            Snapshots.Described(12, "SpotLight3d", 4, Snapshots.Field("range", 0, 5)),
            Snapshots.Described(13, "WindZone", 4, Snapshots.Field("strength", 0, 1))));

        Assert.Equal(["Transform", "Mesh 3D", "TransmittedShadowReceiver", "Spin", "Lantern Light", "SpotLight3d", "Wind zone"], Titles(inspector));
        Assert.Equal(
            ["Transform", "Mesh 3D", "Transmitted Shadow Receiver", "Spin", "Lantern Light", "Spot Light 3D", "Wind zone"],
            inspector.Sections.Select(section => section.Header));

        Assert.Equal("Mesh 3D", inspector.HeaderOf("Mesh3d"));
        Assert.Equal("Spin", inspector.HeaderOf("Spin"));

        var none = new InspectorViewModel();
        none.Apply(Cube());
        Assert.Equal("Spin", Assert.Single(none.Sections, section => section.Title == "Spin").Header);
        Assert.Equal("Spot", new InspectorSection("Spot", [], null).Header);
    }

    /// <summary>
    /// A game's component is named in full, <c>Abyss.Orbit.KiteLine</c>: its section is headed by its
    /// own name in words and says its namespace on the right; a game's with no namespace, and one the
    /// game does not declare, say none.
    /// </summary>
    [Fact]
    public void AGamesComponentNamedInFullIsHeadedByItsOwnNameAndSaysItsNamespace()
    {
        var inspector = new InspectorViewModel { Declared = name => name is "Abyss.Orbit.KiteLine" or "Spin" };
        inspector.Apply(Cube(
            null,
            Snapshots.Described(11, "Abyss.Orbit.KiteLine", 4, Snapshots.Field("pull", 0, 1)),
            Snapshots.Described(12, "Bevy.Like", 4, Snapshots.Field("pull", 0, 1))));

        InspectorSection kite = Assert.Single(inspector.Sections, section => section.Title == "Abyss.Orbit.KiteLine");
        Assert.Equal(("Kite Line", "Abyss.Orbit", "Abyss.Orbit"), (kite.Header, kite.Namespace, kite.Detail));
        Assert.Equal("Kite Line", inspector.HeaderOf("Abyss.Orbit.KiteLine"));
        InspectorSection spin = Assert.Single(inspector.Sections, section => section.Title == "Spin");
        Assert.Equal(("Spin", null), (spin.Header, spin.Namespace));
        Assert.Null(Assert.Single(inspector.Sections, section => section.Title == "Bevy.Like").Namespace);
    }

    /// <summary>
    /// Edit Script is offered for a component the game's C# or a package's declares, whatever it is
    /// named, and for none of the engine's, nor for any where there is no game.
    /// </summary>
    [Fact]
    public void EditScriptIsOfferedForAScriptsComponentAlone()
    {
        var inspector = new InspectorViewModel { Declared = name => name is "Abyss.Orbit.KiteLine" or "Spin" };
        inspector.Apply(Cube(
            null,
            Snapshots.Described(11, "Abyss.Orbit.KiteLine", 4, Snapshots.Field("pull", 0, 1)),
            Snapshots.Described(12, "Bevy.Like", 4, Snapshots.Field("pull", 0, 1))));

        InspectorSection Of(string title) => Assert.Single(inspector.Sections, section => section.Title == title);
        Assert.Equal("Abyss.Orbit.KiteLine", inspector.ScriptedOf(Of("Abyss.Orbit.KiteLine")));
        Assert.Equal("Spin", inspector.ScriptedOf(Of("Spin")));
        Assert.Null(inspector.ScriptedOf(Of("Bevy.Like")));
        Assert.Null(inspector.ScriptedOf(Of("Transform")));

        var none = new InspectorViewModel();
        none.Apply(Cube());
        Assert.Null(none.ScriptedOf(Assert.Single(none.Sections, section => section.Title == "Spin")));
    }

    /// <summary>
    /// An editor takes on its components under its own title, the one it is for first, and
    /// registering one while an entity is shown regroups it straight away.
    /// </summary>
    [Fact]
    public void AnEditorGathersWhatItTakesOnUnderItsTitle()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Cube(
            null,
            Snapshots.Described(11, "LanternExtras", 4, Snapshots.Field("range", 0, 5)),
            Snapshots.Described(12, "Lantern", 8, Snapshots.Field("intensity", 0, 800))));

        Assert.Contains("Lantern", Titles(inspector));

        inspector.Editors.Register(new LanternEditor());

        InspectorSection light = Assert.Single(inspector.Sections, section => section.Title == "Lantern Light");
        Assert.IsType<LanternEditor>(light.Editor);
        Assert.Equal(["Lantern", "LanternExtras"], light.Components.Select(component => component.Name));
        Assert.DoesNotContain("Lantern", Titles(inspector));
        Assert.DoesNotContain("LanternExtras", Titles(inspector));
    }

    /// <summary>
    /// A second editor for a component already taken is refused, rather than which one shows
    /// depending on which was registered last.
    /// </summary>
    [Fact]
    public void ASecondEditorForTheSameComponentIsRefused()
    {
        var editors = new ComponentEditors();
        editors.Register(new LanternEditor());

        Assert.Throws<InvalidOperationException>(() => editors.Register(new LanternEditor()));
        Assert.Single(editors.All);
    }

    /// <summary>
    /// The name field shows the entity's name; typing another renames it, and emptying it takes the
    /// name away rather than leaving an empty one. The name stays on screen until the world has it.
    /// </summary>
    [Fact]
    public void TypingANameRenamesAndEmptyingItTakesTheNameAway()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(Cube("Lamp"));
        EntityHeaderViewModel header = inspector.EntityHeader;

        Assert.Equal("Lamp", header.Name);

        header.Name = "Torch";
        Assert.Equal(new NameChange(Entity, "Lamp", "Torch"), Assert.Single(changes));

        // A capture from before the write landed does not take it back off the screen.
        inspector.Apply(Cube("Lamp") with { Sequence = 2 });
        Assert.Equal("Torch", header.Name);

        inspector.Apply(Cube("Torch") with { Sequence = 3 });
        header.Name = string.Empty;
        Assert.Equal(new NameChange(Entity, "Torch", null), changes[^1]);
    }

    /// <summary>
    /// An entity with no name shows an empty field, with the number the hierarchy lists it by as
    /// a hint; typing names it.
    /// </summary>
    [Fact]
    public void AnEntityWithNoNameShowsAnEmptyField()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(Cube());

        Assert.Equal(string.Empty, inspector.EntityHeader.Name);
        Assert.Equal("#1", inspector.EntityHeader.Placeholder);

        inspector.EntityHeader.Name = "Crate";
        Assert.Equal(new NameChange(Entity, null, "Crate"), Assert.Single(changes));
    }

    /// <summary>Nothing a capture says changes the name while somebody is typing it.</summary>
    [Fact]
    public void NothingACaptureSaysChangesTheNameWhileSomebodyTypes()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Cube("Lamp"));
        EntityHeaderViewModel header = inspector.EntityHeader;

        header.NameEditing = true;
        inspector.Apply(Cube("Renamed by a script") with { Sequence = 2 });
        Assert.Equal("Lamp", header.Name);

        header.NameEditing = false;
        Assert.Equal("Renamed by a script", header.Name);
    }

    /// <summary>
    /// The checkbox is Bevy's <c>Disabled</c>: ticked while it is absent, and unticking it asks for
    /// it. Switched off by something above, it stays ticked and says so.
    /// </summary>
    [Fact]
    public void TheCheckboxSwitchesTheEntityAndSaysWhenSomethingAboveHas()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(Cube());
        EntityHeaderViewModel header = inspector.EntityHeader;

        Assert.True(header.Active && header.ActiveInHierarchy && !header.SwitchedOffAbove);

        header.Active = false;
        Assert.Equal(new ActiveChange(Entity, true, false), Assert.Single(changes));

        inspector.Apply(Cube(null, Snapshots.Described(20, "Disabled", 0)) with { Sequence = 2 });
        Assert.False(header.Active);
        Assert.DoesNotContain("Disabled", Titles(inspector));

        inspector.Apply(Cube(null, Snapshots.Described(21, "DisabledByParent", 0) with { Computed = true }) with { Sequence = 3 });
        Assert.True(header.Active);
        Assert.False(header.ActiveInHierarchy);
        Assert.True(header.SwitchedOffAbove);
    }
}
