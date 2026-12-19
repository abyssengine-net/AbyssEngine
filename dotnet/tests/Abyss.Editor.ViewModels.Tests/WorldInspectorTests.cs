using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The engine half of the Inspector, against a real world.
/// </summary>
/// <remarks>
/// The rest of this project tests against hand-written captures, which keeps those tests fast and
/// complete; these check that the captures are true: what the engine says an entity carries reaches
/// the panel, at the offsets the Rust compiler chose. <c>Transform</c> is the useful example, since it
/// would catch a mirror: it declares translation, rotation and scale in that order and stores them at
/// 16, 0 and 28, because rustc put the SIMD quaternion first.
/// </remarks>
public sealed class WorldInspectorTests
{
    private static (World World, ulong Entity) WithOneEntity(float x = 0)
    {
        World world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        var node = world.CreateArchetype(transform.Id, global.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 1);
        Transform placed = Transform.Identity;
        placed.TranslationX = x;
        batch.GetSpan<Transform>(0)[0] = placed;
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        return (world, entity);
    }

    private static ComponentSnapshot Component(InspectionSnapshot snapshot, string name)
    {
        foreach (ComponentSnapshot component in snapshot.Components)
        {
            if (component.Name == name)
            {
                return component;
            }
        }

        throw new Xunit.Sdk.XunitException($"the entity does not carry {name}");
    }

    private static FieldSnapshot Field(ComponentSnapshot component, string name)
    {
        foreach (FieldSnapshot field in component.Fields)
        {
            if (field.Name == name)
            {
                return field;
            }
        }

        throw new Xunit.Sdk.XunitException($"{component.Name} has no field called {name}");
    }

    /// <summary>A capture names what an entity carries, without being told what that is.</summary>
    [Fact]
    public void ACaptureNamesWhatAnEntityCarries()
    {
        (World world, ulong entity) = WithOneEntity(x: 2.5f);
        using (world)
        {
            var inspector = new WorldInspector { Selected = entity };
            InspectionSnapshot snapshot = inspector.Capture(world);

            Assert.Equal(entity, snapshot.Selected);
            ComponentSnapshot transform = Component(snapshot, "Transform");

            Assert.True(transform.Described);
            Assert.Equal(16, Field(transform, "translation.x").Offset);
            Assert.Equal(2.5, Field(transform, "translation.x").Values[0]);
            Assert.Equal(1, Field(transform, "rotation.w").Values[0]);
        }
    }

    /// <summary>What Bevy works out is captured as such, and what a person sets is not.</summary>
    /// <remarks>
    /// The world transform is propagation's; the local one is the person's. The panel is told which
    /// is which by the engine rather than by a list of names in the editor.
    /// </remarks>
    [Fact]
    public void WhatBevyWorksOutIsCapturedAsComputed()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var inspector = new WorldInspector { Selected = entity };
            InspectionSnapshot snapshot = inspector.Capture(world);

            Assert.True(Component(snapshot, "GlobalTransform").Computed);
            Assert.False(Component(snapshot, "Transform").Computed);
        }
    }

    /// <summary>
    /// A capture says which components came along with another - the world transform, with the
    /// local one - and what the selected entity is called.
    /// </summary>
    [Fact]
    public void ACaptureSaysWhatCameAlongAndWhatTheEntityIsCalled()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            world.SetEntityName(entity, "Lamp");
            var inspector = new WorldInspector { Selected = entity };
            InspectionSnapshot snapshot = inspector.Capture(world);

            Assert.True(Component(snapshot, "GlobalTransform").Required);
            Assert.False(Component(snapshot, "Transform").Required);
            Assert.Equal("Lamp", snapshot.SelectedName);
        }
    }

    /// <summary>A game's component: a speed, and a byte nobody should see.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Tuned
    {
        public float Speed;
        public byte Secret;
    }

    /// <summary>
    /// What a game's component says about its fields reaches the capture and the panel's model,
    /// though the engine never hears of it.
    /// </summary>
    [Fact]
    public void WhatAGamesComponentSaysAboutItsFieldsIsCaptured()
    {
        using World world = World.Create();
        ComponentType<Tuned> tuned = world.RegisterComponent<Tuned>(
            [new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Secret", 4, FieldKind.U8, 1)],
            [new FieldHint("Speed") { Range = new FieldRange(0, 10), Tooltip = "How fast." }, new FieldHint("Secret") { Hidden = true }],
            "Tuned");

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(tuned.Id), 1);
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        var inspector = new WorldInspector { Selected = entity };
        InspectionSnapshot snapshot = inspector.Capture(world);
        Assert.Equal(["Speed", "Secret"], Component(snapshot, "Tuned").Hints!.Select(hint => hint.Field));

        var model = new InspectorViewModel();
        model.Apply(snapshot);
        ComponentViewModel shown = model.Components.Single(component => component.Name == "Tuned");

        Assert.Equal(new FieldRange(0, 10), shown.Fields[0].Values[0].Range);
        Assert.Equal("How fast.", shown.Fields[0].Tooltip);
        Assert.True(shown.Fields[1].Hidden);
    }

    /// <summary>
    /// A component no code declares any more is captured as missing, with what it holds; its model
    /// says so, above its fields; and an edit to it reaches nothing, since what is kept is for when
    /// the code declares it again.
    /// </summary>
    /// <remarks>
    /// The same component, under the same id, captured before and after it goes missing: what a
    /// rebuilt game that stopped declaring it does to an entity somebody has selected.
    /// </remarks>
    [Fact]
    public void AComponentNoCodeDeclaresIsShownAsMissingAndNotEdited()
    {
        using World world = World.Create();
        ComponentType<Tuned> tuned = world.RegisterComponent<Tuned>(
            [new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Secret", 4, FieldKind.U8, 1)],
            [],
            "Tuned");

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(tuned.Id), 1).Entities[0];
        world.Apply(commands);
        world.WriteComponent(entity, tuned.Id, 0, BitConverter.GetBytes(2.5f));

        var editor = new EditorViewModel(new Immediately(world));
        var capture = new WorldInspector { Selected = entity };
        editor.Inspector.Inspect(entity);
        editor.Apply(capture.Capture(world));

        ComponentViewModel shown = editor.Inspector.Components.Single(component => component.Name == "Tuned");
        Assert.False(shown.Missing);
        Assert.Empty(shown.Note);

        world.KeepMissing(tuned.Id);
        InspectionSnapshot snapshot = capture.Capture(world);
        Assert.True(Component(snapshot, "Tuned").Missing);
        Assert.Equal([2.5], Field(Component(snapshot, "Tuned"), "Speed").Values);

        editor.Apply(snapshot);
        shown = editor.Inspector.Components.Single(component => component.Name == "Tuned");

        Assert.True(shown.Missing);
        Assert.Equal("No code declares Tuned any more. What it holds is kept, and is its again once something does.", shown.Note);

        shown.Fields[0].Values[0].Value = 7;

        var bytes = new byte[8];
        world.ReadComponent(entity, tuned.Id, bytes);
        Assert.Equal(2.5f, BitConverter.ToSingle(bytes, 0));
        Assert.False(editor.History.Undo.CanExecute(), "nothing was changed to take back");

        // Taken off as any component is, which is how somebody lets go of what is kept, and put
        // back by an undo with what it held.
        InspectorSection section = editor.Inspector.Sections.Single(found => found.Title == "Tuned");
        Assert.True(editor.Inspector.RemovalOf(section).Allowed);
        Assert.True(editor.Inspector.Remove(section));
        Assert.DoesNotContain(tuned.Id, world.ComponentsOf(entity));

        editor.History.Undo.Execute();
        world.ReadComponent(entity, tuned.Id, bytes);
        Assert.Equal(2.5f, BitConverter.ToSingle(bytes, 0));
    }

    /// <summary>
    /// Reset from a section's menu sets a moved transform back to the identity in the world, undo
    /// puts it where it was, and redo sets it back again.
    /// </summary>
    [Fact]
    public void ResetSetsATransformBackAndUndoPutsItWhereItWas()
    {
        (World world, ulong entity) = WithOneEntity(x: 2.5f);
        using (world)
        {
            var editor = new EditorViewModel(new Immediately(world));
            var capture = new WorldInspector { Selected = entity };
            editor.Inspector.Inspect(entity);
            editor.Apply(capture.Capture(world));

            Assert.True(Component(capture.Capture(world), "Transform").HasDefault);
            InspectorSection transform = editor.Inspector.Sections.Single(found => found.Title == "Transform");
            Assert.True(editor.Inspector.Reset(transform));
            Assert.Equal(Transform.Identity, world.ReadTransform(entity));

            editor.History.Undo.Execute();
            Assert.Equal(2.5f, world.ReadTransform(entity)?.TranslationX);

            editor.History.Redo.Execute();
            Assert.Equal(Transform.Identity, world.ReadTransform(entity));
        }
    }

    /// <summary>
    /// A rename and a switch-off from the header reach the world, and undo takes them back - the
    /// name all the way off an entity that had none.
    /// </summary>
    [Fact]
    public void TheHeaderRenamesAndSwitchesTheEntityAndUndoTakesItBack()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var editor = new EditorViewModel(new Immediately(world));
            var capture = new WorldInspector { Selected = entity };
            editor.Inspector.Inspect(entity);
            editor.Apply(capture.Capture(world));

            editor.Inspector.EntityHeader.Name = "Crate";
            editor.Inspector.EntityHeader.Active = false;

            Assert.Equal("Crate", world.EntityName(entity));
            Assert.False(world.IsActiveSelf(entity));

            editor.History.Undo.Execute();
            editor.History.Undo.Execute();

            Assert.True(world.IsActiveSelf(entity));
            Assert.Null(world.EntityName(entity));
        }
    }

    /// <summary>
    /// An entity hidden and a light's color changed through the inspector reach the world by name,
    /// and undo puts both back - enums, chosen from the panel's model. Visibility is the header's
    /// eye, with no section of its own.
    /// </summary>
    [Fact]
    public void AnEnumChosenReachesTheWorldAndUndoPutsItBack()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            ComponentId visibility = world.ComponentByName("Visibility")!.Value;
            ComponentId light = world.ComponentByName("DirectionalLight")!.Value;
            world.AddComponent(entity, visibility);
            world.AddComponent(entity, light);

            var editor = new EditorViewModel(new Immediately(world));
            var capture = new WorldInspector { Selected = entity };
            editor.Inspector.Inspect(entity);
            editor.Apply(capture.Capture(world));

            ComponentViewModel shown = editor.Inspector.Components.Single(component => component.Name == "Visibility");
            ChoiceViewModel hidden = Assert.Single(shown.Choices);
            Assert.DoesNotContain(editor.Inspector.Sections, section => section.Title == "Visibility");
            Assert.DoesNotContain("Visibility", editor.Inspector.Unshown);

            Assert.True(hidden.Choose("Hidden"));
            Assert.Equal("\"Hidden\"", world.ChoicesIn(entity, visibility)[string.Empty]);

            ChoiceViewModel color = editor.Inspector.Components.Single(component => component.Name == "DirectionalLight")
                .Choices.Single(choice => choice.Path == "color");
            Assert.Equal("LinearRgba", color.Variant);

            FieldViewModel green = color.Fields.Single(field => field.Name == "green");
            green.Values[0].Value = 0.25;
            Assert.Contains("\"green\":0.25", world.ChoicesIn(entity, light)["color"]);

            editor.History.Undo.Execute();
            editor.History.Undo.Execute();

            Assert.Equal("\"Inherited\"", world.ChoicesIn(entity, visibility)[string.Empty]);
            Assert.Contains("\"green\":1.0", world.ChoicesIn(entity, light)["color"]);
        }
    }

    /// <summary>
    /// A camera made orthographic from its section, and given a size, is that in the world: Bevy
    /// takes what the section writes, a scene writes it as what differs from Bevy's own orthographic
    /// projection and opens it at that size, and undo makes the camera perspective again.
    /// </summary>
    [Fact]
    public void ACameraMadeOrthographicInItsSectionIsThatInTheWorldAndInAScene()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            Assert.True(world.AddComponent(entity, world.ComponentByName("Camera3d")!.Value));
            ComponentId projection = world.ComponentByName("Projection")!.Value;

            var editor = new EditorViewModel(new Immediately(world));
            var capture = new WorldInspector { Selected = entity };
            editor.Inspector.Inspect(entity);
            editor.Apply(capture.Capture(world));

            InspectorSection camera = editor.Inspector.Sections.Single(section => section.Title == "Camera");
            Assert.Equal(["Camera3d", "Camera", "Projection", "CullingMask"], camera.Components.Select(component => component.Name));
            ProjectionRow row = Assert.IsType<ProjectionRow>(camera.Rows?[0]);
            Assert.Equal("Perspective", row.Variant);
            Assert.Equal(45, row.FieldOfView!.Value, 3);
            Assert.Equal((0.1, 1000.0), (Math.Round(row.Near!.Value, 6), row.Far!.Value));

            Assert.True(row.Choose("Orthographic"));
            editor.Apply(capture.Capture(world));
            Assert.Equal("Orthographic", ComponentChoice.VariantOf(world.ChoicesIn(entity, projection)[string.Empty]));
            Assert.Equal(5, row.Size);

            row.SetSize(2);
            editor.Apply(capture.Capture(world));
            string held = world.ChoicesIn(entity, projection)[string.Empty];
            Assert.Contains("\"scaling_mode\":{\"FixedVertical\":{\"viewport_height\":4.0}}", held, StringComparison.Ordinal);
            Assert.Contains("\"near\":0.1,", held, StringComparison.Ordinal);
            Assert.Equal(2, row.Size);

            SceneCapture captured = SceneFile.Capture(world, [entity]);
            SceneField field = Assert.Single(captured.Document.Entities[0].Components.Single(component => component.Name == "Projection").Fields);
            Assert.Equal("""{"Orthographic":{"near":0.1,"scaling_mode":{"FixedVertical":{"viewport_height":4.0}}}}""", field.Choice);

            using (World opened = World.Create())
            {
                SceneLoad load = SceneFile.Apply(opened, SceneJson.Parse(SceneJson.ToJson(captured.Document)));
                string back = opened.ChoicesIn(Assert.Single(load.Entities), opened.ComponentByName("Projection")!.Value)[string.Empty];

                Assert.Empty(load.Notes);
                Assert.Contains("\"scaling_mode\":{\"FixedVertical\":{\"viewport_height\":4.0}}", back, StringComparison.Ordinal);
                Assert.Contains("\"near\":0.1,", back, StringComparison.Ordinal);
            }

            editor.History.Undo.Execute();
            editor.History.Undo.Execute();
            Assert.Equal("Perspective", ComponentChoice.VariantOf(world.ChoicesIn(entity, projection)[string.Empty]));
        }
    }

    /// <summary>
    /// A camera's section is taken off whole - <c>Camera3d</c>, <c>Camera</c> and <c>Projection</c>
    /// together, the one section they are shown as - and undo puts all three back.
    /// </summary>
    [Fact]
    public void ACamerasSectionIsTakenOffWholeAndPutBack()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            Assert.True(world.AddComponent(entity, world.ComponentByName("Camera3d")!.Value));
            ComponentId[] camera = [.. new[] { "Camera3d", "Camera", "Projection" }.Select(name => world.ComponentByName(name)!.Value)];

            var editor = new EditorViewModel(new Immediately(world));
            var capture = new WorldInspector { Selected = entity };
            editor.Inspector.Inspect(entity);
            editor.Apply(capture.Capture(world));

            InspectorSection section = editor.Inspector.Sections.Single(found => found.Title == "Camera");
            Assert.True(editor.Inspector.RemovalOf(section).Allowed, editor.Inspector.RemovalOf(section).Reason);
            Assert.True(editor.Inspector.Remove(section));
            Assert.All(camera, id => Assert.DoesNotContain(id, world.ComponentsOf(entity)));

            editor.History.Undo.Execute();
            Assert.All(camera, id => Assert.Contains(id, world.ComponentsOf(entity)));
        }
    }

    /// <summary>
    /// A rotation typed as angles reaches the world as the quaternion they make, and one undo puts
    /// all four numbers back.
    /// </summary>
    [Fact]
    public void AnAngleTypedTurnsTheEntityAndUndoTurnsItBack()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var editor = new EditorViewModel(new Immediately(world));
            var capture = new WorldInspector { Selected = entity };
            editor.Inspector.Inspect(entity);
            editor.Apply(capture.Capture(world));

            AnglesRow rotation = Assert.IsType<AnglesRow>(editor.Inspector.Sections[0].Rows?[1]);
            rotation.Set(1, 90);

            ComponentLayout layout = world.LayoutOf("Transform");
            float Rotation(string axis)
            {
                var bytes = new byte[layout.Size];
                world.ReadComponent(entity, layout.Id, bytes);
                return BitConverter.ToSingle(bytes, layout[$"rotation.{axis}"].Offset);
            }

            Assert.Equal((float)Math.Sqrt(0.5), Rotation("y"), 5);
            Assert.Equal((float)Math.Sqrt(0.5), Rotation("w"), 5);

            editor.History.Undo.Execute();

            Assert.Equal(0f, Rotation("y"));
            Assert.Equal(1f, Rotation("w"));
        }
    }

    /// <summary>A component a test's plugin fills as the editor adds it.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Charge
    {
        public int Amount;
    }

    /// <summary>
    /// What the plugins have the Inspector say under a component follows what it holds, a line each,
    /// one that throws saying nothing; and what a schedule asked is let go of with it.
    /// </summary>
    [Fact]
    public void ThePluginsSayLinesUnderAComponentThatFollowIt()
    {
        (World world, ulong _) = WithOneEntity();
        using (world)
        {
            ComponentType<Charge> charge = world.RegisterComponent<Charge>([new ComponentFieldSpec("Amount", 0, FieldKind.I32, 1)], [], "Charge");
            CommandBuffer commands = world.CreateCommandBuffer();
            ulong entity = commands.Spawn(world.CreateArchetype(charge.Id), 1).Entities[0];
            world.Apply(commands);
            var plugins = new Schedule(world);
            plugins.NoteInEditor(static (World _, ulong _, in Charge held) => held.Amount > 3 ? $"Charged to {held.Amount}." : null);
            plugins.NoteInEditor(static (World _, ulong _, in Charge _) => throw new InvalidOperationException("never said"));
            plugins.NoteInEditor(static (World _, ulong _, in Charge held) => held.Amount > 6 ? "Full." : "");

            var editor = new EditorViewModel(new Immediately(world));
            var capture = new WorldInspector { Selected = entity };
            editor.Inspector.Inspect(entity);
            string Said()
            {
                editor.Apply(capture.Capture(world));
                return editor.Inspector.Components.Single(component => component.Name == "Charge").Said;
            }

            Assert.Equal("", Said());
            world.WriteComponent(entity, charge.Id, 0, BitConverter.GetBytes(5));
            Assert.Equal("Charged to 5.", Said());
            world.WriteComponent(entity, charge.Id, 0, BitConverter.GetBytes(9));
            Assert.Equal("Charged to 9.\nFull.", Said());

            plugins.Dispose();
            Assert.Equal("", Said());
        }
    }

    /// <summary>
    /// A component the editor adds is filled as the plugins ask, in the step of the undo that put it
    /// on: undone, it goes; done again, it is filled again.
    /// </summary>
    [Fact]
    public void AComponentTheEditorAddsIsFilledAsThePluginsAsk()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            ComponentType<Charge> charge = world.RegisterComponent<Charge>([new ComponentFieldSpec("Amount", 0, FieldKind.I32, 1)], [], "Charge");
            using var plugins = new Schedule(world);
            plugins.WhenAddedInEditor(static (World _, ulong _, ref Charge added) => added.Amount = 7);

            var editor = new EditorViewModel(new Immediately(world));
            editor.Select(entity);
            editor.Show();
            editor.Inspector.AddComponent.Open();
            editor.Show();
            editor.Inspector.AddComponent.Search = "Charge";
            editor.Inspector.AddComponent.Add(Assert.Single(editor.Inspector.AddComponent.Results));

            int Amount()
            {
                var bytes = new byte[sizeof(int)];
                world.ReadComponent(entity, charge.Id, bytes);
                return BitConverter.ToInt32(bytes);
            }

            Assert.Equal(7, Amount());
            int made = editor.History.Count;
            editor.History.Undo.Execute();
            Assert.DoesNotContain(charge.Id, world.ComponentsOf(entity));
            editor.History.Redo.Execute();
            Assert.Equal(7, Amount());
            Assert.Equal(made, editor.History.Count);
        }
    }

    /// <summary>
    /// A light picked from the Add Component list is put on with what Bevy brings with it, and one
    /// undo takes off exactly what the add put on.
    /// </summary>
    [Fact]
    public void AddingALightAndUndoingItLeavesTheEntityAsItWas()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var editor = new EditorViewModel(new Immediately(world));
            editor.Select(entity);
            editor.Show();

            HashSet<uint> before = [.. world.ComponentsOf(entity).Select(id => id.Value)];

            editor.Inspector.AddComponent.Open();
            editor.Show();
            editor.Inspector.AddComponent.Search = "DirectionalLight";
            editor.Inspector.AddComponent.Add(Assert.Single(editor.Inspector.AddComponent.Results));

            ComponentId light = world.LayoutOf("DirectionalLight").Id;
            Assert.Contains(light, world.ComponentsOf(entity));
            Assert.True(world.ComponentsOf(entity).Length > before.Count + 1, "a light brings what it requires");

            editor.History.Undo.Execute();

            Assert.Equal(before.Order(), world.ComponentsOf(entity).Select(id => id.Value).Order());
        }
    }

    /// <summary>
    /// Undoing an add also takes off what Bevy worked out after it and that was not there before -
    /// a point light's bounding sphere, which Bevy puts on a frame after the light.
    /// </summary>
    /// <remarks>
    /// Left on, it would be a section called <c>bevy_camera::primitives::Sphere</c> after the undo
    /// (bevy_light 0.20.1, <c>src/point_light.rs:192-207</c>). Lights only run with a renderer, which
    /// needs a window, so this puts the sphere on the way that system does, after the add.
    /// </remarks>
    [Fact]
    public void UndoingAnAddTakesOffWhatBevyWorkedOutAfterIt()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var editor = new EditorViewModel(new Immediately(world));
            editor.Select(entity);
            editor.Show();
            HashSet<uint> before = [.. world.ComponentsOf(entity).Select(id => id.Value)];

            editor.Inspector.AddComponent.Open();
            editor.Show();
            editor.Inspector.AddComponent.Search = "PointLight";
            editor.Inspector.AddComponent.Add(editor.Inspector.AddComponent.Results.First(entry => entry.Component == "PointLight"));

            ComponentId sphere = world.LayoutOf("bevy_camera::primitives::Sphere").Id;
            Assert.NotEqual(ComponentTraits.None, world.TraitsOf(sphere) & ComponentTraits.Computed);
            Assert.True(world.AddComponent(entity, sphere));

            editor.History.Undo.Execute();

            Assert.Equal(before.Order(), world.ComponentsOf(entity).Select(id => id.Value).Order());
        }
    }

    /// <summary>
    /// A light taken off goes with what Bevy works out for it and leaves its transform; one undo
    /// puts it back as bright as it was.
    /// </summary>
    [Fact]
    public void RemovingALightKeepsItForTheUndo()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            ComponentLayout light = world.LayoutOf("DirectionalLight");
            world.AddComponent(entity, light.Id);
            world.WriteComponent(entity, light.Id, light["illuminance"].Offset, BitConverter.GetBytes(1234f));
            ComponentId cascades = world.LayoutOf("Cascades").Id;
            Assert.Contains(cascades, world.ComponentsOf(entity));

            var editor = new EditorViewModel(new Immediately(world));
            editor.Select(entity);
            editor.Show();

            InspectorSection section = editor.Inspector.Sections.Single(found => found.Title == "Directional Light");
            Assert.True(editor.Inspector.Remove(section));

            Assert.DoesNotContain(light.Id, world.ComponentsOf(entity));
            Assert.DoesNotContain(cascades, world.ComponentsOf(entity));
            Assert.Contains(world.Transform().Id, world.ComponentsOf(entity));

            editor.History.Undo.Execute();

            var bytes = new byte[light.Size];
            world.ReadComponent(entity, light.Id, bytes);
            Assert.Equal(1234f, BitConverter.ToSingle(bytes, light["illuminance"].Offset));
            Assert.Contains(cascades, world.ComponentsOf(entity));
        }
    }

    private struct EveryNumber
    {
        public byte Value0;
        public sbyte Value1;
        public bool Value2;
        public short Value3;
        public ushort Value4;
        public int Value5;
        public uint Value6;
        public long Value7;
        public ulong Value8;
        public float Value9;
        public double Value10;
    }

    /// <summary>
    /// A game's component of every number type is a row for each, in order, each whole number shown
    /// as the one it holds, a negative sbyte and short and a ushort past a short's top among them;
    /// and a short or an sbyte typed past its end is written as its end.
    /// </summary>
    [Fact]
    public void EveryNumberTypeOfAGamesComponentIsARow()
    {
        EveryNumber probe = default;
        int At<T>(ref T field) => (int)System.Runtime.CompilerServices.Unsafe.ByteOffset(
            ref System.Runtime.CompilerServices.Unsafe.As<EveryNumber, byte>(ref probe),
            ref System.Runtime.CompilerServices.Unsafe.As<T, byte>(ref field));

        using World world = World.Create();
        ComponentType<EveryNumber> every = world.RegisterComponent<EveryNumber>(
            [
                new ComponentFieldSpec("Value0", At(ref probe.Value0), FieldKind.U8, 1),
                new ComponentFieldSpec("Value1", At(ref probe.Value1), FieldKind.I8, 1),
                new ComponentFieldSpec("Value2", At(ref probe.Value2), FieldKind.Bool, 1),
                new ComponentFieldSpec("Value3", At(ref probe.Value3), FieldKind.I16, 1),
                new ComponentFieldSpec("Value4", At(ref probe.Value4), FieldKind.U16, 1),
                new ComponentFieldSpec("Value5", At(ref probe.Value5), FieldKind.I32, 1),
                new ComponentFieldSpec("Value6", At(ref probe.Value6), FieldKind.U32, 1),
                new ComponentFieldSpec("Value7", At(ref probe.Value7), FieldKind.I64, 1),
                new ComponentFieldSpec("Value8", At(ref probe.Value8), FieldKind.U64, 1),
                new ComponentFieldSpec("Value9", At(ref probe.Value9), FieldKind.F32, 1),
                new ComponentFieldSpec("Value10", At(ref probe.Value10), FieldKind.F64, 1),
            ],
            [],
            "EveryNumber");

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(every.Id), 1);
        batch.GetSpan<EveryNumber>(0)[0] = new EveryNumber { Value0 = 200, Value1 = -5, Value2 = true, Value3 = -1234, Value4 = 60000, Value5 = -7, Value9 = 1.5f };
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        var editor = new EditorViewModel(new Immediately(world));
        var capture = new WorldInspector { Selected = entity };
        editor.Inspector.Inspect(entity);
        editor.Apply(capture.Capture(world));

        ComponentViewModel shown = editor.Inspector.Components.Single(component => component.Name == "EveryNumber");
        Assert.Equal(Enumerable.Range(0, 11).Select(at => $"Value{at}"), shown.Fields.Select(field => field.Name));
        Assert.Equal(["200", "-5", "1", "-1234", "60000", "-7", "0", "0", "0", "1.5", "0"], shown.Fields.Select(field => field.Values[0].Text));
        Assert.All(shown.Fields.Where((_, at) => at is not (2 or 9 or 10)), field => Assert.True(field.Values[0].IsWhole, $"{field.Name} is whole"));
        Assert.True(shown.Fields[2].Values[0].IsFlag);

        shown.Fields[3].Values[0].Value = 40000;
        shown.Fields[1].Values[0].Value = -200;
        shown.Fields[4].Values[0].Value = -1;

        EveryNumber held = default;
        world.ReadComponent(entity, every.Id, System.Runtime.InteropServices.MemoryMarshal.AsBytes(new Span<EveryNumber>(ref held)));
        Assert.Equal((short.MaxValue, sbyte.MinValue, (ushort)0), (held.Value3, held.Value1, held.Value4));
        Assert.Equal((200, true, -7, 1.5f), (held.Value0, held.Value2, held.Value5, held.Value9));
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>
    /// A child's parent is shown as the entity it is and never set: its row is read-only, Paste
    /// refuses it, no number is read as an entity, and an edit of it is not taken.
    /// </summary>
    [Fact]
    public void AParentIsShownAndNeverSet()
    {
        (World world, ulong parent) = WithOneEntity();
        using (world)
        {
            CommandBuffer commands = world.CreateCommandBuffer();
            ulong child = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
            world.Apply(commands);
            commands = world.CreateCommandBuffer();
            commands.SetParent(child, parent);
            world.Apply(commands);

            var inspector = new WorldInspector { Selected = child };
            InspectionSnapshot snapshot = inspector.Capture(world);
            ComponentSnapshot childOf = Component(snapshot, "ChildOf");
            FieldSnapshot field = Field(childOf, "0");
            Assert.Equal(FieldKind.Entity, field.Kind);
            Assert.Equal(parent, field.Values[0].ToUInt64());

            var shown = new InspectorViewModel();
            shown.Apply(snapshot);
            FieldViewModel row = Assert.Single(shown.Components.Single(component => component.Name == "ChildOf").Fields);
            Assert.True(row.IsEntity);
            Assert.True(row.ReadOnly);
            Assert.NotNull(row.Values[0].WhyNotPasted("5"));
            Assert.False(row.Values[0].Paste("5"));
            Assert.False(CopiedText.TryNumber("5", FieldKind.Entity, out _));

            Assert.False(inspector.Apply(world, new FieldEdit(child, childOf.Id, 0, FieldKind.Entity, FieldValue.Whole(child))));
            Assert.Equal(parent, world.ParentOf(child));
        }
    }

    /// <summary>Every entity in the world reaches the page, and the total is the truth.</summary>
    [Fact]
    public void TheWorldsEntitiesArePaged()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var inspector = new WorldInspector();
            InspectionSnapshot snapshot = inspector.Capture(world);

            Assert.Equal(snapshot.Entities.Count, snapshot.Total);
            Assert.Contains(snapshot.Entities, row => row.Id == entity);
        }
    }

    /// <summary>
    /// Every row says what its entity carries, and rows carrying the same things share one answer.
    /// </summary>
    /// <remarks>
    /// <b>The sharing is the claim, not a detail.</b> The same list object for every entity in an
    /// archetype is what lets the engine be asked once per archetype and the search ask once per
    /// list - and handing over the same object on the next capture is the evidence that nothing
    /// was asked twice.
    /// </remarks>
    [Fact]
    public void EveryRowSaysWhatItCarries()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var commands = world.CreateCommandBuffer();
            var batch = commands.Spawn(
                world.CreateArchetype(world.Transform().Id, world.GlobalTransform().Id),
                1);
            batch.GetSpan<Transform>(0)[0] = Transform.Identity;
            ulong twin = batch.Entities[0];
            world.Apply(commands);

            var inspector = new WorldInspector();
            InspectionSnapshot snapshot = inspector.Capture(world);

            IReadOnlyList<string>? carries =
                Assert.Single(snapshot.Entities, row => row.Id == entity).Carries;

            Assert.NotNull(carries);
            Assert.Contains("Transform", carries);
            Assert.Contains("GlobalTransform", carries);
            Assert.Same(carries, Assert.Single(snapshot.Entities, row => row.Id == twin).Carries);

            InspectionSnapshot again = inspector.Capture(world);
            Assert.Same(carries, Assert.Single(again.Entities, row => row.Id == entity).Carries);
        }
    }

    /// <summary>An entity that gains a component says so on the next capture.</summary>
    /// <remarks>
    /// Which is what keeps an answer kept per archetype honest: the entity moves to another
    /// archetype and so to another answer, and the old answer is still true of the entities left
    /// behind.
    /// </remarks>
    [Fact]
    public void GainingAComponentShowsOnTheNextCapture()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var inspector = new WorldInspector();
            IReadOnlyList<string>? before =
                Assert.Single(inspector.Capture(world).Entities, row => row.Id == entity).Carries;

            Assert.DoesNotContain("SceneEntityId", before!);

            var type = Abyss.Core.Scenes.SceneEntityId.Register(world);
            var commands = world.CreateCommandBuffer();
            commands.AddComponents(world.CreateArchetype([type.Id]), [entity])
                .GetSpan<Abyss.Core.Scenes.SceneEntityId>(0)[0] = new(7);
            world.Apply(commands);

            IReadOnlyList<string>? after =
                Assert.Single(inspector.Capture(world).Entities, row => row.Id == entity).Carries;

            Assert.Contains("SceneEntityId", after!);
            Assert.DoesNotContain("SceneEntityId", before!);
        }
    }

    /// <summary>A page smaller than the world says so rather than pretending.</summary>
    [Fact]
    public void ASmallPageStillReportsTheTotal()
    {
        (World world, _) = WithOneEntity();
        using (world)
        {
            var inspector = new WorldInspector { Take = 1 };
            InspectionSnapshot snapshot = inspector.Capture(world);

            Assert.Single(snapshot.Entities);
            Assert.True(snapshot.Total >= 1);
        }
    }

    /// <summary>An edit made in a panel reaches the component it names.</summary>
    /// <remarks>
    /// The whole path, in one test: a number at an offset the engine reported, written back
    /// through the gate that decides whether a component may be written at all, then read out
    /// again by the next capture.
    /// </remarks>
    [Fact]
    public void AnEditReachesTheWorld()
    {
        (World world, ulong entity) = WithOneEntity(x: 1);
        using (world)
        {
            var inspector = new WorldInspector { Selected = entity };
            InspectionSnapshot before = inspector.Capture(world);
            ComponentSnapshot transform = Component(before, "Transform");
            FieldSnapshot x = Field(transform, "translation.x");

            bool taken = inspector.Apply(
                world,
                new FieldEdit(entity, transform.Id, x.Offset, x.Kind, 7.5));

            Assert.True(taken);
            Assert.Equal(7.5, Field(Component(inspector.Capture(world), "Transform"), "translation.x").Values[0]);
        }
    }

    /// <summary>
    /// A write the engine will not vouch for is refused, and refusing is not an error.
    /// </summary>
    /// <remarks>
    /// Padding is the case that matters. A <c>Transform</c> is forty-eight bytes of which not all
    /// are described, and a write landing outside a described field is one the engine cannot
    /// promise is a valid bit pattern - so it says no, and the panel reads the old value back on
    /// its next capture rather than having to undo anything.
    /// </remarks>
    [Fact]
    public void AWriteTheEngineCannotVouchForIsRefused()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var inspector = new WorldInspector { Selected = entity };
            ComponentSnapshot transform = Component(inspector.Capture(world), "Transform");

            bool taken = inspector.Apply(
                world,
                new FieldEdit(entity, transform.Id, transform.Size - 1, FieldKind.F32, 1));

            Assert.False(taken);
        }
    }

    /// <summary>Despawning the inspected entity clears the selection instead of throwing.</summary>
    /// <remarks>
    /// Ordinary rather than exceptional: something else in the frame did its job. The panel finds
    /// out because the next capture says nothing is selected.
    /// </remarks>
    [Fact]
    public void ADespawnedSelectionClearsItself()
    {
        (World world, ulong entity) = WithOneEntity();
        using (world)
        {
            var inspector = new WorldInspector { Selected = entity };
            Assert.NotEmpty(inspector.Capture(world).Components);

            var commands = world.CreateCommandBuffer();
            commands.Despawn(entity);
            world.Apply(commands);

            InspectionSnapshot after = inspector.Capture(world);

            Assert.Equal(0ul, after.Selected);
            Assert.Equal(0ul, inspector.Selected);
            Assert.Empty(after.Components);
        }
    }

    /// <summary>
    /// The others picked with the selected one are each captured as it is, with their own values
    /// and names; one that has gone is left out, and nothing else is cleared.
    /// </summary>
    [Fact]
    public void TheOthersPickedAreCapturedEachAsItIs()
    {
        (World world, ulong first) = WithOneEntity(x: 1);
        using (world)
        {
            var commands = world.CreateCommandBuffer();
            SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 2);
            batch.GetSpan<Transform>(0)[0] = Transform.Identity with { TranslationX = 2 };
            batch.GetSpan<Transform>(0)[1] = Transform.Identity with { TranslationX = 3 };
            (ulong second, ulong third) = (batch.Entities[0], batch.Entities[1]);
            world.Apply(commands);
            world.SetEntityName(second, "Second");

            // Time enough to read both however busy the machine is: the budget is the next test's.
            var inspector = new WorldInspector { Selected = first, Also = [second, third], OthersBudget = TimeSpan.FromSeconds(10) };
            InspectionSnapshot both = inspector.Capture(world);

            Assert.Equal([second, third], both.Also!.Select(other => other.Selected));
            Assert.Equal(
                [2.0, 3.0],
                both.Also!.Select(other => Field(Component(other, "Transform"), "translation.x").Values[0]));
            Assert.Equal("Second", both.Also![0].SelectedName);
            Assert.Equal(both.Sequence, both.Also![0].Sequence);

            commands = world.CreateCommandBuffer();
            commands.Despawn(third);
            world.Apply(commands);

            InspectionSnapshot after = inspector.Capture(world);
            Assert.Equal([second], after.Also!.Select(other => other.Selected));
            Assert.Equal(first, after.Selected);
        }
    }

    /// <summary>
    /// A capture reads the others picked for as long as it may, at least one, and leaves the rest to
    /// the next, which reads on from there; the inspector shows what they share once each has been
    /// read, and keeps what it has of one a capture left out.
    /// </summary>
    [Fact]
    public void ManyPickedAreReadAFewAtATime()
    {
        (World world, ulong first) = WithOneEntity();
        using (world)
        {
            var commands = world.CreateCommandBuffer();
            SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 2);
            batch.GetSpan<Transform>(0)[0] = Transform.Identity;
            batch.GetSpan<Transform>(0)[1] = Transform.Identity;
            (ulong second, ulong third) = (batch.Entities[0], batch.Entities[1]);
            world.Apply(commands);

            var capture = new WorldInspector { Selected = first, Also = [second, third], OthersBudget = TimeSpan.Zero };
            var inspector = new InspectorViewModel();
            inspector.Inspect(first, [second, third]);

            InspectionSnapshot one = capture.Capture(world);
            Assert.Equal([second], one.Also!.Select(other => other.Selected));
            inspector.Apply(one);
            Assert.Empty(inspector.Sections);

            InspectionSnapshot two = capture.Capture(world);
            Assert.Equal([third], two.Also!.Select(other => other.Selected));
            inspector.Apply(two);
            Assert.Equal(["Transform"], inspector.Sections.Select(section => section.Title));

            inspector.Apply(capture.Capture(world));
            Assert.Equal(["Transform"], inspector.Sections.Select(section => section.Title));
            Assert.Equal([second], capture.Latest.Also!.Select(other => other.Selected));
        }
    }

    /// <summary>Every capture is numbered, so a panel can tell a new one from the last.</summary>
    [Fact]
    public void CapturesAreNumbered()
    {
        (World world, _) = WithOneEntity();
        using (world)
        {
            var inspector = new WorldInspector();

            Assert.Equal(1, inspector.Capture(world).Sequence);
            Assert.Equal(2, inspector.Capture(world).Sequence);
            Assert.Same(inspector.Latest, inspector.Latest);
        }
    }
}
