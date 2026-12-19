using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Making an entity in the hierarchy: from the menu a right-click opens on a row or on empty space,
/// or Ctrl+Shift+N for an empty one.
/// </summary>
public sealed class HierarchyCreateTests
{
    private static readonly string[] Instanced = ["PrefabInstance", "Transform"];

    /// <summary>Light and Grid with nothing above them, two entities under Grid, and an instance of a prefab.</summary>
    private static HierarchyViewModel Scene()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1,
        [
            Snapshots.Named(1, "Point Light"),
            Snapshots.Named(2, "Grid"),
            Snapshots.Child(3, 2, "Entity"),
            Snapshots.Child(4, 2, "Entity (1)"),
            Snapshots.Carrying(5, "Lamp", Instanced),
            Snapshots.Child(6, 5, "Shade"),
        ]));
        return hierarchy;
    }

    private static EntityViewModel Row(HierarchyViewModel hierarchy, ulong id) =>
        hierarchy.Entities.Single(row => row.Id == id);

    /// <summary>
    /// A menu on a row makes the new entity its last child and opens it; one on nothing makes it
    /// last at the top. Each is one change to post and remember.
    /// </summary>
    [Fact]
    public void AMenuOnARowMakesItsChildAndOneOnNothingMakesItAtTheTop()
    {
        HierarchyViewModel hierarchy = Scene();
        EntityViewModel grid = Row(hierarchy, 2);
        grid.IsExpanded = false;
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        Assert.True(hierarchy.Edits.Create(NewEntity.Empty, grid));
        CreateChange under = Assert.IsType<CreateChange>(Assert.Single(changes));
        Assert.Equal((new Placement(2, 0), NewEntity.Empty, 0UL), (under.To, under.What, under.Made.Entity));
        Assert.True(grid.IsExpanded, "the row it goes under is opened");

        Assert.True(hierarchy.Edits.Create(NewEntity.SpotLight, null));
        CreateChange top = Assert.IsType<CreateChange>(changes[^1]);
        Assert.Equal((new Placement(0, 0), "Spot Light", "create Spot Light"), (top.To, top.Called, top.Name));
    }

    /// <summary>
    /// A name something beside it already has is given the first number nothing beside it has, in
    /// brackets after it; under another parent it is free.
    /// </summary>
    [Fact]
    public void ANameIsItsOwnAmongTheEntitiesBesideIt()
    {
        HierarchyViewModel hierarchy = Scene();
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        hierarchy.Edits.Create(NewEntity.Empty, Row(hierarchy, 2));
        hierarchy.Edits.Create(NewEntity.PointLight, null);
        hierarchy.Edits.Create(NewEntity.PointLight, Row(hierarchy, 2));
        hierarchy.Edits.Create(NewEntity.Empty, null);

        Assert.Equal(
            ["Entity (2)", "Point Light (1)", "Point Light", "Entity"],
            changes.Cast<CreateChange>().Select(change => change.Called));
    }

    /// <summary>
    /// Nothing is made under the engine's own, and the menu says why; under an instance of a prefab
    /// it is, since a scene can say it added an entity there.
    /// </summary>
    [Fact]
    public void NothingIsMadeUnderTheEnginesOwn()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.ShowEngineEntities = true;
        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Engine(9), Snapshots.Carrying(5, "Lamp", Instanced), Snapshots.Child(6, 5, "Shade")]));
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        EntityViewModel engine = Row(hierarchy, 9);
        Assert.Contains("engine", hierarchy.Edits.WhyNotMadeUnder(engine), StringComparison.Ordinal);
        Assert.False(hierarchy.Edits.Create(NewEntity.Empty, engine));
        Assert.Empty(changes);

        Assert.Null(hierarchy.Edits.WhyNotMadeUnder(Row(hierarchy, 6)));
        Assert.Null(hierarchy.Edits.WhyNotMadeUnder(null));
        Assert.True(hierarchy.Edits.Create(NewEntity.Empty, Row(hierarchy, 6)));
        Assert.Equal(new Placement(6, 0), Assert.IsType<CreateChange>(Assert.Single(changes)).To);
    }

    /// <summary>Create Empty Child goes under what is picked, and at the top when nothing is.</summary>
    [Fact]
    public void CreateEmptyChildGoesUnderWhatIsPicked()
    {
        HierarchyViewModel hierarchy = Scene();
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        hierarchy.Edits.CreateChild(NewEntity.Empty);
        hierarchy.Selected = Row(hierarchy, 1);
        hierarchy.Edits.CreateChild(NewEntity.Empty);

        Assert.Equal([new Placement(0, 0), new Placement(1, 0)], changes.Cast<CreateChange>().Select(change => change.To));
    }

    /// <summary>
    /// What a menu makes at the top is put where the editor says the Scene panel looks; under a
    /// parent it is where its parent is, and dropped, where it was dropped.
    /// </summary>
    [Fact]
    public void WhatAMenuMakesAtTheTopIsPutWhereTheSceneLooks()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.Edits.MadeAt = () => new Vector3(1f, 2f, 3f);
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        hierarchy.Edits.Create(NewEntity.Cube, null);
        hierarchy.Edits.Create(NewEntity.Cube, Row(hierarchy, 2));
        hierarchy.Edits.Create(NewEntity.Drawing("Sprites/hero.png"), null);

        Assert.Equal(new Vector3?[] { new Vector3(1f, 2f, 3f), null, null }, changes.Cast<CreateChange>().Select(change => change.At));
    }

    /// <summary>
    /// Against a world: what a menu makes at the top is made in the middle of the Scene panel's view,
    /// to a step the zoom does not show, and made there again by a redo wherever the view has gone
    /// since; in the 2D view on the XY plane; under a parent, where its parent is.
    /// </summary>
    [Fact]
    public void WhatAMenuMakesAtTheTopIsMadeInTheMiddleOfTheSceneView()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        (EditorViewModel editor, _) = Editor(world);
        FlyCamera camera = editor.Scene.Camera;
        camera.LookAt(new Vector3(4.2f, 0.5f, -3f), FlyCamera.FromFrontRight, 10f, instant: true);

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Cube, null));
        ulong cube = Picked(editor);
        Assert.Equal(new Vector3(4.2f, 0.5f, -3f), Moved(world, cube));

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sphere, Row(editor.Hierarchy, cube)));
        ulong sphere = Picked(editor);
        Assert.Equal((cube, Vector3.Zero), (world.ParentOf(sphere)!.Value, Moved(world, sphere)));

        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        camera.LookAt(new Vector3(-8f, 1f, 2f), FlyCamera.FromFrontRight, 10f, instant: true);
        editor.History.Redo.Execute();
        Assert.Equal(new Vector3(4.2f, 0.5f, -3f), Moved(world, Picked(editor)));

        // A view a thousand units across: to the whole unit.
        camera.LookAt(new Vector3(123.4f, 5.6f, -7.8f), FlyCamera.FromFrontRight, 1000f, instant: true);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.PointLight, null));
        Assert.Equal(new Vector3(123f, 6f, -8f), Moved(world, Picked(editor)));

        camera.LookAt(new Vector3(-8f, 1f, 2f), FlyCamera.FromFrontRight, 10f, instant: true);
        camera.SetTwoD(true, instant: true);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], null));
        Assert.Equal(new Vector3(-8f, 1f, 0f), Moved(world, Picked(editor)));
    }

    /// <summary>
    /// What is made is what a file would say of it: a transform, turned at the top and not under a
    /// parent, a light casting shadows for the directional one, and the engine's Audio Source as it
    /// starts, which the Audio menu lists alone.
    /// </summary>
    [Fact]
    public void WhatIsMadeIsWrittenAsAFileWouldSayIt()
    {
        SceneEntity sun = NewEntity.DirectionalLight.Written("Sun", atTop: true);
        Assert.Equal("Sun", sun.Name);
        Assert.Equal(["Transform", "DirectionalLight"], sun.Components.Select(component => component.Name));
        Assert.Equal([1d], Assert.Single(sun.Components[1].Fields, field => field.Name == "shadow_maps_enabled").Values);

        // Turned 50 degrees down and 30 to the left, in a world whose forward is -Z: it shines down,
        // away and to the left.
        Quaternion turned = Rotation(sun);
        Vector3 shines = Vector3.Transform(-Vector3.UnitZ, turned);
        Assert.Equal(-MathF.Sin(50f * MathF.PI / 180f), shines.Y, 5);
        Assert.True(shines is { X: < 0f, Z: < 0f }, $"it shines along {shines}");
        (double x, double y, double z) = EulerAngles.FromQuaternion(turned.X, turned.Y, turned.Z, turned.W);
        Assert.Equal((-50d, 30d, 0d), (Math.Round(x, 3), Math.Round(y, 3), Math.Round(z, 3) + 0d));

        Assert.Empty(NewEntity.DirectionalLight.Written("Sun", atTop: false).Components[0].Fields);
        Assert.Equal(-1f, Vector3.Transform(-Vector3.UnitZ, Rotation(NewEntity.SpotLight.Written("Spot", atTop: true))).Y, 5);

        SceneEntity empty = NewEntity.Empty.Written("Entity", atTop: true);
        Assert.Empty(Assert.Single(empty.Components).Fields);
        Assert.Empty(Assert.Single(NewEntity.PointLight.Written("Lamp", atTop: true).Components, component => component.Name == "PointLight").Fields);

        SceneEntity source = NewEntity.AudioSource.Written("Audio Source", atTop: true);
        Assert.Equal(["Transform", "AudioSource"], source.Components.Select(component => component.Name));
        Assert.All(source.Components, component => Assert.Empty(component.Fields));
        Assert.Equal(("Audio Source", "AudioSource"), (NewEntity.AudioSource.Name, NewEntity.AudioSource.Component));
        Assert.Equal([NewEntity.AudioSource], NewEntity.Audio);
        Assert.Null(source.Mesh);

        // A Particle Emitter as the engine starts one, and one drawn flat, sized for a 2D camera; a
        // Particle Plane and a Particle Force Field as the engine starts them; a Trail, and one drawn
        // flat, narrower and shorter; a Line, and one drawn flat, narrower; and a Fog Volume ten units
        // across, made at the top or under a parent.
        Assert.Equal([NewEntity.ParticleEmitter, NewEntity.ParticleEmitter2D, NewEntity.ParticlePlane, NewEntity.ParticleForceField, NewEntity.Trail, NewEntity.Trail2D, NewEntity.Line, NewEntity.Line2D, NewEntity.FogVolume], NewEntity.Effects);
        foreach (bool atTop in new[] { true, false })
        {
            SceneEntity mist = NewEntity.FogVolume.Written("Fog Volume", atTop);
            Assert.Equal(["Transform", "FogVolume"], mist.Components.Select(component => component.Name));
            Assert.Equal(["scale.x", "scale.y", "scale.z"], mist.Components[0].Fields.Select(field => field.Name));
            Assert.All(mist.Components[0].Fields, field => Assert.Equal(10d, field.Values[0].Number));
            Assert.Empty(mist.Components[1].Fields);
        }

        SceneEntity field = NewEntity.ParticleForceField.Written("Particle Force Field", atTop: true);
        Assert.Equal(["Transform", "ParticleForceField"], field.Components.Select(component => component.Name));
        Assert.All(field.Components, component => Assert.Empty(component.Fields));
        SceneEntity drawnLine = NewEntity.Line.Written("Line", atTop: true);
        Assert.Equal(["Transform", "Line"], drawnLine.Components.Select(component => component.Name));
        Assert.All(drawnLine.Components, component => Assert.Empty(component.Fields));
        SceneComponent flatLine = Assert.Single(NewEntity.Line2D.Written("Line", atTop: true).Components, component => component.Name == "Line");
        Assert.Equal(["flat", "width"], flatLine.Fields.Select(field => field.Name));
        Assert.Equal([1d, 0.1d], flatLine.Fields.Select(field => field.Values[0].Number));
        SceneEntity trail = NewEntity.Trail.Written("Trail", atTop: true);
        Assert.Equal(["Transform", "Trail"], trail.Components.Select(component => component.Name));
        Assert.All(trail.Components, component => Assert.Empty(component.Fields));
        SceneComponent flatTrail = Assert.Single(NewEntity.Trail2D.Written("Trail", atTop: true).Components, component => component.Name == "Trail");
        Assert.Equal(["flat", "width", "time", "minimum_vertex_distance"], flatTrail.Fields.Select(field => field.Name));
        Assert.Equal([1d, 0.25d], flatTrail.Fields.Take(2).Select(field => field.Values[0].Number));
        SceneEntity plane = NewEntity.ParticlePlane.Written("Particle Plane", atTop: true);
        Assert.Equal(["Transform", "ParticlePlane"], plane.Components.Select(component => component.Name));
        Assert.All(plane.Components, component => Assert.Empty(component.Fields));
        Assert.Empty(Assert.Single(NewEntity.ParticleEmitter.Written("Sparks", atTop: true).Components, component => component.Name == "ParticleEmitter").Fields);
        SceneComponent flat = Assert.Single(NewEntity.ParticleEmitter2D.Written("Sparks", atTop: true).Components, component => component.Name == "ParticleEmitter");
        Assert.Equal(["flat", "start_lifetime", "start_speed", "start_size", "shape"], flat.Fields.Select(field => field.Name));
        Assert.Equal(1d, flat.Fields[0].Values[0].Number);
    }

    /// <summary>
    /// A sub-emitter Sub Emitters' Add makes is made under its emitter, fired at what its menu said, as
    /// such a one starts, and the engine finds it there; one under a flat emitter is flat too.
    /// </summary>
    [Fact]
    public void ASubEmitterIsMadeUnderItsEmitterFiredAsItsMenuSaid()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        (EditorViewModel editor, _) = Editor(world);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.ParticleEmitter, null));
        editor.Refresh();
        editor.Show();
        ulong emitter = editor.Hierarchy.SelectedId;

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.SubEmitter(SubEmitterTrigger.Collision, flat: false), editor.Hierarchy.RowOf(emitter)));
        editor.Refresh();
        editor.Show();
        ulong sub = editor.Hierarchy.SelectedId;
        Assert.Equal(((ulong?)emitter, "Sub Emitter"), (world.ParentOf(sub), world.EntityName(sub)));
        Assert.Equal([new ParticleSubEmitter(sub, SubEmitterTrigger.Collision)], world.Particles.SubEmitters(emitter));

        // The Inspector's list, as the capture finds it: the emitter's, and none of the one under it.
        Assert.Empty(editor.Inspector.SubEmitters);
        editor.Hierarchy.PickInScene([emitter]);
        editor.Refresh();
        editor.Show();
        Assert.Equal([new SubEmitterSnapshot(sub, "Sub Emitter", SubEmitterTrigger.Collision)], editor.Inspector.SubEmitters);

        SceneComponent flat = Assert.Single(
            NewEntity.SubEmitter(SubEmitterTrigger.Birth, flat: true).Written("Trail", atTop: false).Components,
            component => component.Name == "ParticleEmitter");
        Assert.Equal(1d, flat.Fields.Single(field => field.Name == "flat").Values[0].Number);
        Assert.Contains("\"trigger\":\"Birth\"", flat.Fields.Single(field => field.Name == "sub_emitter").Choice, StringComparison.Ordinal);
    }

    /// <summary>
    /// The Spline menu, after Effects: a Spline lying on the ground, three Auto knots curving toward -Z
    /// between its ends, and a Spline 2D on its XY plane as the engine starts one; each made in the
    /// scene, and its knots what the engine reads.
    /// </summary>
    [Fact]
    public void TheSplineMenuMakesOneOnTheGroundAndOneFlat()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        (EditorViewModel editor, _) = Editor(world);
        Assert.Equal([NewEntity.Spline, NewEntity.Spline2D], NewEntity.Splines);
        Assert.Equal(["3D Object", "2D Object", "Light", "Audio", "Effects", "Spline", "UI", "Camera"], NewEntity.Menus.Select(menu => menu.Menu));

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Spline, null));
        editor.Refresh();
        editor.Show();
        ulong ground = editor.Hierarchy.SelectedId;
        Assert.Equal("Spline", world.EntityName(ground));
        Assert.Equal([new SplineKnot(Vector3.Zero), new SplineKnot(new Vector3(2f, 0f, -1f)), new SplineKnot(new Vector3(4f, 0f, 0f))], world.Splines.Knots(ground));

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Spline2D, null));
        editor.Refresh();
        editor.Show();
        ulong flat = editor.Hierarchy.SelectedId;
        Assert.Equal("Spline 2D", world.EntityName(flat));
        Assert.Equal([Vector3.Zero, new Vector3(2f, 1f, 0f), new Vector3(4f, 0f, 0f)], world.Splines.Knots(flat).Select(knot => knot.Position));
    }

    /// <summary>
    /// Against a world: what is made is in the scene, called what the menu said, carrying what it
    /// was made with, and picked once a capture has it; an undo takes it out of the world, and the
    /// pick with it.
    /// </summary>
    [Fact]
    public void AnEntityIsMadeInTheSceneAndPicked()
    {
        using World world = World.Create();
        (EditorViewModel editor, SceneId scene) = Editor(world);

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.DirectionalLight, null));
        editor.Refresh();
        editor.Show();

        ulong made = editor.Hierarchy.SelectedId;
        Assert.NotEqual(0UL, made);
        Assert.Equal("Directional Light", world.EntityName(made));
        Assert.Contains(made, SceneFile.EntitiesIn(world, scene));
        Assert.Null(world.ParentOf(made));

        ComponentLayout light = world.LayoutOf("DirectionalLight");
        Assert.Contains(light.Id, world.ComponentsOf(made));
        Assert.Equal(1, Read<byte>(world, made, light, "shadow_maps_enabled"));
        Assert.Equal(-0.766f, Vector3.Transform(-Vector3.UnitZ, Turned(world, made)).Y, 3);
        Assert.Equal("Undo create Directional Light", editor.History.UndoName);

        editor.History.Undo.Execute();
        editor.Refresh();
        editor.Show();
        Assert.False(Exists(world, made));
        Assert.Equal(0UL, editor.Hierarchy.SelectedId);
    }

    /// <summary>
    /// Made under a parent it is where its parent is and turned as it is; and done again after an
    /// undo it is another entity, which what was done to it afterwards finds: a child made under
    /// it is made again under it, something moved under it is moved under it, and it moved is
    /// moved, and picked, as the entity it is now.
    /// </summary>
    [Fact]
    public void AnEntityMadeAgainIsFoundByWhatWasDoneToItAfter()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        ulong parent = Spawned(world);
        ulong other = Spawned(world);
        editor.Refresh();
        editor.Show();

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.DirectionalLight, Row(editor.Hierarchy, parent)));
        ulong made = Picked(editor);
        Assert.Equal(parent, world.ParentOf(made));
        Assert.Equal(Quaternion.Identity, Turned(world, made));

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, Row(editor.Hierarchy, made)));
        ulong child = Picked(editor);
        Assert.Equal(made, world.ParentOf(child));

        Assert.True(editor.Hierarchy.Edits.Drop(editor.Hierarchy.Edits.DropAt(Row(editor.Hierarchy, other), Row(editor.Hierarchy, made), DropSide.Onto)!));
        Assert.Equal(made, world.ParentOf(other));
        editor.Refresh();
        editor.Show();

        Assert.True(editor.Hierarchy.Edits.Drop(editor.Hierarchy.Edits.DropAtEnd(Row(editor.Hierarchy, made))!));
        Assert.Null(world.ParentOf(made));

        for (int step = 0; step < 4; step++)
        {
            editor.History.Undo.Execute();
        }

        Assert.False(Exists(world, made));
        Assert.False(Exists(world, child));
        Assert.Null(world.ParentOf(other));

        editor.History.Redo.Execute();
        ulong again = Picked(editor);
        Assert.NotEqual(made, again);
        Assert.Equal(parent, world.ParentOf(again));

        editor.History.Redo.Execute();
        ulong childAgain = Picked(editor);
        Assert.Equal(again, world.ParentOf(childAgain));

        editor.History.Redo.Execute();
        Assert.Equal(again, world.ParentOf(other));

        editor.History.Redo.Execute();
        editor.Refresh();
        editor.Show();
        Assert.Null(world.ParentOf(again));
        Assert.Equal(again, editor.Hierarchy.SelectedId);

        editor.History.Undo.Execute();
        Assert.Equal(parent, world.ParentOf(again));
    }

    /// <summary>
    /// Renamed and switched off from the inspector's header after it was made, and all of it undone
    /// and done again, the entity it is now is renamed and switched off.
    /// </summary>
    [Fact]
    public void WhatTheInspectorDidToAnEntityMadeAgainIsDoneToIt()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.PointLight, null));
        ulong made = Picked(editor);
        editor.Inspector.EntityHeader.Name = "Lamp";
        editor.Inspector.EntityHeader.Active = false;
        Assert.Equal("Lamp", world.EntityName(made));

        for (int step = 0; step < 3; step++)
        {
            editor.History.Undo.Execute();
        }

        for (int step = 0; step < 3; step++)
        {
            editor.History.Redo.Execute();
        }

        ulong again = Picked(editor);
        Assert.NotEqual(made, again);
        Assert.Equal("Lamp", world.EntityName(again));
        Assert.False(world.IsActiveSelf(again));
    }

    /// <summary>An editor with no scene to make anything in makes nothing, and says nothing wrong.</summary>
    [Fact]
    public void WithNoSceneNothingIsMade()
    {
        using World world = World.Create();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Refresh();
        editor.Show();
        int before = editor.Hierarchy.Total;

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        editor.Refresh();
        editor.Show();

        Assert.Equal(before, editor.Hierarchy.Total);
        Assert.Equal(0UL, editor.Hierarchy.SelectedId);
    }

    /// <summary>An editor on a world, making what it makes in a scene of that world.</summary>
    private static (EditorViewModel Editor, SceneId Scene) Editor(World world)
    {
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        editor.Refresh();
        editor.Show();
        return (editor, scene);
    }

    /// <summary>What is picked once the capture after a creation has shown.</summary>
    private static ulong Picked(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
        return editor.Hierarchy.SelectedId;
    }

    private static bool Exists(World world, ulong entity)
    {
        try
        {
            world.ComponentsOf(entity);
            return true;
        }
        catch (AbyssException gone) when (gone.Status == AbyssStatus.EntityNotFound)
        {
            return false;
        }
    }

    private static Quaternion Turned(World world, ulong entity)
    {
        Transform transform = world.ReadTransform(entity)!.Value;
        return transform.Rotation;
    }

    private static Vector3 Moved(World world, ulong entity)
    {
        Transform transform = world.ReadTransform(entity)!.Value;
        return new Vector3(transform.TranslationX, transform.TranslationY, transform.TranslationZ);
    }

    private static Quaternion Rotation(SceneEntity entity)
    {
        List<SceneField> fields = entity.Components.Single(component => component.Name == "Transform").Fields;
        float At(string name) => (float)fields.Single(field => field.Name == name).Values[0];
        return new Quaternion(At("rotation.x"), At("rotation.y"), At("rotation.z"), At("rotation.w"));
    }

    private static T Read<T>(World world, ulong entity, ComponentLayout layout, string field)
        where T : unmanaged
    {
        var bytes = new byte[layout.Size];
        world.ReadComponent(entity, layout.Id, bytes);
        return MemoryMarshal.Read<T>(bytes.AsSpan(layout[field].Offset));
    }

    private static ulong Spawned(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>
    /// The UI menu makes a UI Document and a UI Panel, each naming no document, the panel carrying
    /// the UI Document it needs; the panel's section says how many pixels its picture is, and says
    /// it again as its pixels per unit change.
    /// </summary>
    [Fact]
    public void TheUiMenuMakesADocumentAndAPanelWhosePictureIsSaid()
    {
        Assert.Equal([NewEntity.UiDocument, NewEntity.UiPanel], NewEntity.Interfaces);
        Assert.Equal(("UI Document", "UiDocument"), (NewEntity.UiDocument.Name, NewEntity.UiDocument.Component));
        Assert.Equal(["Transform", "UiPanel"], NewEntity.UiPanel.Written("UI Panel", atTop: true).Components.Select(component => component.Name));

        string root = Path.Combine(Path.GetTempPath(), $"abyss-ui-panel-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            using World world = World.Create(new WorldSetup { Assets = new AssetSetup(root) });
            (EditorViewModel editor, _) = Editor(world);
            Assert.True(editor.Hierarchy.Edits.Create(NewEntity.UiPanel, null));
            ulong made = Picked(editor);
            Assert.Equal("UI Panel", world.EntityName(made));

            InspectorSection panel = editor.Inspector.Sections.Single(section => section.Title == "UI Panel");
            Assert.Equal("640 × 360 px", panel.Detail);
            Assert.Contains(editor.Inspector.Sections, section => section.Header == "UI Document");

            FieldViewModel per = panel.Components[0].Fields.Single(field => field.Name == "pixels_per_unit");
            per.Values[0].Value = 10_000;
            editor.Refresh();
            editor.Show();
            Assert.Equal("4096 × 4096 px", editor.Inspector.Sections.Single(section => section.Title == "UI Panel").Detail);

            // Another, picked with it at another pixels per unit: the two pictures differ, so neither is said.
            Assert.True(editor.Hierarchy.Edits.Create(NewEntity.UiPanel, null));
            Picked(editor);
            Assert.Equal("640 × 360 px", editor.Inspector.Sections.Single(section => section.Title == "UI Panel").Detail);
            editor.Hierarchy.PickInScene([made], add: true);
            editor.Refresh();
            editor.Show();
            Assert.Null(editor.Inspector.Sections.Single(section => section.Title == "UI Panel").Detail);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A test that cannot tidy up is not a test that failed.
            }
        }
    }
}
