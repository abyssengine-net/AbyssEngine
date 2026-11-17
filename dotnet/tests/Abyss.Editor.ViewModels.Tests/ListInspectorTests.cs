using System.Runtime.CompilerServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A list component in the Inspector, against a real world: one list of its items, its size and
/// each item's fields, written into the items; made bigger, each new item a copy of the last, and
/// smaller, each change one undo, the items it let go of back as they were; and on several
/// entities, each sized as the one drawn is.
/// </summary>
public sealed class ListInspectorTests
{
    private struct Stop
    {
        public float Wait;
        public int Steps;
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    private static (World World, ListType<Stop> List, ulong[] Entities) Stops(int entities, params Stop[] items)
    {
        World world = World.Create();
        Stop probe = default;
        int At<T>(ref T field) => (int)Unsafe.ByteOffset(ref Unsafe.As<Stop, byte>(ref probe), ref Unsafe.As<T, byte>(ref field));
        ListType<Stop> list = world.RegisterList<Stop>(
            [new ComponentFieldSpec("Wait", At(ref probe.Wait), FieldKind.F32, 1), new ComponentFieldSpec("Steps", At(ref probe.Steps), FieldKind.I32, 1)],
            [new FieldHint("Wait") { Tooltip = "How long." }],
            "Stops",
            new Stop { Wait = 0.5f, Steps = 0 });

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] made = commands.Spawn(world.CreateArchetype(list.Id), entities).Entities.ToArray();
        world.Apply(commands);
        foreach (ulong entity in made)
        {
            world.SetList(entity, list, items);
        }

        return (world, list, made);
    }

    private static (float Wait, int Steps)[] Held(World world, ulong entity) =>
        [.. world.ListOf<Stop>(entity).ToArray().Select(stop => (stop.Wait, stop.Steps))];

    /// <summary>The Inspector over a world, its first entity picked and the others with it.</summary>
    private static (EditorViewModel Editor, WorldInspector Capture) Inspecting(World world, ulong[] entities)
    {
        var editor = new EditorViewModel(new Immediately(world));
        var capture = new WorldInspector { Selected = entities[0], Also = [.. entities.Skip(1)] };
        editor.Inspector.Inspect(entities[0], [.. entities.Skip(1)]);
        editor.Apply(capture.Capture(world));
        return (editor, capture);
    }

    private static FieldListViewModel Items(EditorViewModel editor) =>
        Assert.Single(editor.Inspector.Components.Single(component => component.Name == "Stops").Lists);

    /// <summary>
    /// A list's items are one list, Items, of a list component's, its size what the list holds and
    /// each item's fields its rows, named as a scene names them for a prefab's changes; one written
    /// is written into its item; and the rows of an item it no longer holds go.
    /// </summary>
    [Fact]
    public void AListIsOneListOfItsItemsWrittenWhereTheyAre()
    {
        (World world, ListType<Stop> list, ulong[] entities) = Stops(1, new Stop { Wait = 1f, Steps = 2 }, new Stop { Wait = 3f, Steps = 4 });
        using (world)
        {
            (EditorViewModel editor, WorldInspector capture) = Inspecting(world, entities);
            FieldListViewModel items = Items(editor);

            Assert.True(items.OfList);
            Assert.Equal(("Items", 2), (items.Name, items.Count));
            Assert.Equal("[1].Wait", items.PathOf("Items[1].Wait"));
            Assert.Equal("Count", items.PathOf("Items.Count"));
            FieldViewModel second = Assert.Single(items.PartsOf(1));
            Assert.Equal(["Wait", "Steps"], second.Values.Select(value => value.Label));
            Assert.Equal("How long.", second.Values[0].Tooltip);

            second.Labeled("Steps")!.Value = 9;
            Assert.Equal([(1f, 2), (3f, 9)], Held(world, entities[0]));

            world.SetList(entities[0], list, [new Stop { Wait = 1f, Steps = 2 }]);
            editor.Apply(capture.Capture(world));
            Assert.Equal(1, items.Count);
            Assert.Empty(items.PartsOf(1));
        }
    }

    /// <summary>
    /// Made bigger, each new item is a copy of the last; made smaller, the items let go of go; each
    /// one change, and undone, the list holds what it held, the items let go of as they were.
    /// </summary>
    [Fact]
    public void AListIsSizedAndEachSizingUndone()
    {
        (World world, _, ulong[] entities) = Stops(1, new Stop { Wait = 1f, Steps = 2 }, new Stop { Wait = 3f, Steps = 4 }, new Stop { Wait = 5f, Steps = 6 });
        using (world)
        {
            (EditorViewModel editor, WorldInspector capture) = Inspecting(world, entities);

            Assert.True(Items(editor).Resize(5));
            Assert.Equal([(1f, 2), (3f, 4), (5f, 6), (5f, 6), (5f, 6)], Held(world, entities[0]));
            editor.Apply(capture.Capture(world));

            Assert.True(Items(editor).Resize(1));
            Assert.Equal([(1f, 2)], Held(world, entities[0]));
            editor.Apply(capture.Capture(world));

            editor.History.Undo.Execute(null);
            Assert.Equal([(1f, 2), (3f, 4), (5f, 6), (5f, 6), (5f, 6)], Held(world, entities[0]));
            editor.Apply(capture.Capture(world));

            editor.History.Undo.Execute(null);
            Assert.Equal([(1f, 2), (3f, 4), (5f, 6)], Held(world, entities[0]));
            editor.Apply(capture.Capture(world));

            editor.History.Redo.Execute(null);
            editor.History.Redo.Execute(null);
            Assert.Equal([(1f, 2)], Held(world, entities[0]));
            editor.Apply(capture.Capture(world));

            Assert.True(Items(editor).Resize(0));
            Assert.Empty(Held(world, entities[0]));
            editor.Apply(capture.Capture(world));
            Assert.True(Items(editor).Add());
            Assert.Equal([(0.5f, 0)], Held(world, entities[0]));
        }
    }

    /// <summary>
    /// Taking out an item moves those after it back, one change, and undone, puts it back where it was.
    /// </summary>
    [Fact]
    public void AnItemTakenOutIsPutBackByAnUndo()
    {
        (World world, _, ulong[] entities) = Stops(1, new Stop { Wait = 1f, Steps = 2 }, new Stop { Wait = 3f, Steps = 4 }, new Stop { Wait = 5f, Steps = 6 });
        using (world)
        {
            (EditorViewModel editor, WorldInspector capture) = Inspecting(world, entities);

            Assert.True(Items(editor).RemoveAt(0));
            Assert.Equal([(3f, 4), (5f, 6)], Held(world, entities[0]));
            editor.Apply(capture.Capture(world));

            editor.History.Undo.Execute(null);
            Assert.Equal([(1f, 2), (3f, 4), (5f, 6)], Held(world, entities[0]));
        }
    }

    /// <summary>
    /// Picked together, lists of one size are sized together, each new item the drawn one's; lists
    /// of different sizes show none and are not sized.
    /// </summary>
    [Fact]
    public void SeveralPickedAreSizedTogetherWhereTheyHoldAsMany()
    {
        (World world, ListType<Stop> list, ulong[] entities) = Stops(2, new Stop { Wait = 1f, Steps = 2 });
        using (world)
        {
            world.SetList(entities[1], list, [new Stop { Wait = 7f, Steps = 8 }]);
            (EditorViewModel editor, WorldInspector capture) = Inspecting(world, entities);

            Assert.True(Items(editor).Add());
            Assert.Equal([(1f, 2), (1f, 2)], Held(world, entities[0]));
            Assert.Equal(2, world.ListCount(entities[1], list.Id));
            editor.Apply(capture.Capture(world));

            world.SetList(entities[1], list, [new Stop { Wait = 7f, Steps = 8 }]);
            editor.Apply(capture.Capture(world));
            Assert.Null(Items(editor).Count);
            Assert.False(Items(editor).Add());
        }
    }

    /// <summary>
    /// A node's blend shape's row slides as far as its shape's frames reach, and holds a number
    /// typed there: -1 to 1 for a shape with in-betweens out to -1, and 0 to 1, as its field's
    /// <c>[Range]</c> says, for one of its own.
    /// </summary>
    [Fact]
    public void ABlendShapesRowSlidesAsFarAsItsShapesFramesReach()
    {
        using World world = World.Create();
        ListType<BlendShapeWeight> list = world.List<BlendShapeWeight>();
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong face = commands.Spawn(world.CreateArchetype(list.Id), 1).Entities.ToArray()[0];
        world.Apply(commands);
        world.SetList(face, list, [new BlendShapeWeight { Weight = -0.5f }, new BlendShapeWeight { Weight = 0.25f }]);
        Assert.Empty(world.BlendShapeRanges(face));

        var editor = new EditorViewModel(new Immediately(world));
        var capture = new WorldInspector { Selected = face };
        editor.Inspector.Inspect(face, []);
        editor.Apply(capture.Capture(world) with { BlendShapeNames = ["Smile", "Blink"], BlendShapeRanges = [(-1f, 1f), (0f, 1f)] });
        FieldListViewModel shapes = Assert.Single(editor.Inspector.Components.Single(component => component.Name == BlendShapes.List).Lists);
        FieldValueViewModel smile = Assert.Single(Assert.Single(shapes.PartsOf(0)).Values);
        FieldValueViewModel blink = Assert.Single(Assert.Single(shapes.PartsOf(1)).Values);
        Assert.Equal(("Smile", new FieldRange(-1, 1)), (shapes.LabelOf(0), smile.Range));
        Assert.Equal(("Blink", new FieldRange(0, 1)), (shapes.LabelOf(1), blink.Range));

        smile.Value = -0.75;
        blink.Value = -0.75;
        Assert.Equal([-0.75f, 0f], world.ListOf<BlendShapeWeight>(face).ToArray().Select(shape => shape.Weight));
    }
}
