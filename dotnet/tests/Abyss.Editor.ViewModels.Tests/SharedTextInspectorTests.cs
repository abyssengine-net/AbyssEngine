using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A shared text in the Inspector, against a real world: a box saying its string, with no room to
/// run out of; typed in, the engine makes the text and the component holds it, one change, undone
/// to the string it said; in a list's item as in a component; and on several entities, each given it.
/// </summary>
public sealed class SharedTextInspectorTests
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Sign
    {
        public float Size;
        public SharedText Caption;
    }

    private struct Line
    {
        public int Speaker;
        public SharedText Said;
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    private static ComponentType<Sign> Signs(World world) =>
        world.RegisterComponent<Sign>(
            [
                new ComponentFieldSpec("Size", (int)Marshal.OffsetOf<Sign>(nameof(Sign.Size)), FieldKind.F32, 1),
                new ComponentFieldSpec("Caption", (int)Marshal.OffsetOf<Sign>(nameof(Sign.Caption)), FieldKind.Text, 1),
            ],
            [],
            "Sign");

    private static ulong[] Signed(World world, ComponentType<Sign> sign, params string[] captions)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(sign.Id), captions.Length);
        Span<Sign> signs = batch.GetSpan<Sign>(0);
        for (int at = 0; at < captions.Length; at++)
        {
            signs[at] = new Sign { Size = 1f, Caption = world.Text(captions[at]) };
        }

        ulong[] made = batch.Entities.ToArray();
        world.Apply(commands);
        return made;
    }

    private static string Caption(World world, ComponentType<Sign> sign, ulong entity)
    {
        Sign read = default;
        world.ReadComponent(entity, sign.Id, MemoryMarshal.AsBytes(new Span<Sign>(ref read)));
        return world.TextOf(read.Caption);
    }

    /// <summary>Frames, each a tick, until texts made have been swept twice: what nothing holds is gone.</summary>
    private static void Sweep(World world)
    {
        for (int round = 0; round < 2; round++)
        {
            world.Text($"made in round {round}");
            for (int frame = 0; frame < 60; frame++)
            {
                world.Tick();
            }
        }
    }

    /// <summary>The Inspector over a world, its first entity picked and the others with it.</summary>
    private static (EditorViewModel Editor, WorldInspector Capture) Inspecting(World world, ulong[] entities)
    {
        var editor = new EditorViewModel(new Immediately(world));
        var capture = new WorldInspector { Selected = entities[0], Also = [.. entities.Skip(1)] };
        editor.Inspector.Inspect(entities[0], [.. entities.Skip(1)]);
        editor.Apply(capture.Capture(world));
        return (editor, capture);
    }

    private static FieldViewModel Row(EditorViewModel editor, string component, string row) =>
        editor.Inspector.Components.Single(each => each.Name == component).Fields.Single(field => field.Name == row);

    /// <summary>
    /// A shared text is a box saying its string; typed in, the component holds the text it says,
    /// one change, and undone it says what it said, redone what it was given, each though the
    /// text it put back had been let go of.
    /// </summary>
    [Fact]
    public void ASharedTextIsABoxTypedInAndUndone()
    {
        using World world = World.Create();
        ComponentType<Sign> sign = Signs(world);
        ulong[] entities = Signed(world, sign, "Exit");
        (EditorViewModel editor, WorldInspector capture) = Inspecting(world, entities);

        FieldViewModel caption = Row(editor, "Sign", "Caption");
        Assert.True(caption.IsText);
        Assert.True(caption.IsSharedText);
        Assert.False(Row(editor, "Sign", "Size").IsSharedText);
        Assert.Equal(("Exit", 16384), (caption.TextValue, caption.TextRoom));
        Assert.Null(caption.WhyNotText(new string('x', 16384)));
        Assert.NotNull(caption.WhyNotText(new string('x', 16385)));
        Assert.NotNull(caption.WhyNotText("a\0b"));

        Assert.True(caption.UseText("Way out"));
        Assert.Equal("Way out", Caption(world, sign, entities[0]));
        Assert.Equal("Way out", caption.TextValue);
        editor.Apply(capture.Capture(world));
        Assert.Equal("Way out", Row(editor, "Sign", "Caption").TextValue);

        Sweep(world);
        editor.History.Undo.Execute(null);
        Assert.Equal("Exit", Caption(world, sign, entities[0]));
        editor.Apply(capture.Capture(world));
        Assert.Equal("Exit", Row(editor, "Sign", "Caption").TextValue);

        Sweep(world);
        editor.History.Redo.Execute(null);
        Assert.Equal("Way out", Caption(world, sign, entities[0]));

        Assert.True(caption.UseText(string.Empty));
        Assert.Equal(string.Empty, Caption(world, sign, entities[0]));
    }

    /// <summary>Copy puts a shared text's string on the clipboard, never its handle, and Paste says what the clipboard holds.</summary>
    [Fact]
    public void ASharedTextIsCopiedAndPastedAsItsString()
    {
        using World world = World.Create();
        ComponentType<Sign> sign = Signs(world);
        ulong[] entities = Signed(world, sign, "Exit");
        (EditorViewModel editor, _) = Inspecting(world, entities);

        FieldViewModel caption = Row(editor, "Sign", "Caption");
        Assert.Equal("Exit", caption.Copied);
        Assert.Null(caption.WhyNotPasted("Way out"));
        Assert.NotNull(caption.WhyNotPasted(new string('x', 16385)));
        Assert.True(caption.Paste("Way out"));
        Assert.Equal("Way out", Caption(world, sign, entities[0]));
        Assert.Equal("Way out", caption.Copied);
    }

    /// <summary>
    /// Picked together, two signs saying one string say it; saying others, the box says nothing;
    /// typed in, each is given the text, one change undone to what each said.
    /// </summary>
    [Fact]
    public void SeveralPickedAreEachGivenTheText()
    {
        using World world = World.Create();
        ComponentType<Sign> sign = Signs(world);
        ulong[] same = Signed(world, sign, "Exit", "Exit");
        Assert.Equal("Exit", Row(Inspecting(world, same).Editor, "Sign", "Caption").TextValue);

        ulong[] entities = Signed(world, sign, "North", "South");
        (EditorViewModel editor, WorldInspector capture) = Inspecting(world, entities);
        FieldViewModel caption = Row(editor, "Sign", "Caption");
        Assert.Null(caption.TextValue);

        Assert.True(caption.UseText("Closed"));
        Assert.Equal(["Closed", "Closed"], entities.Select(entity => Caption(world, sign, entity)));
        editor.Apply(capture.Capture(world));
        Assert.Equal("Closed", Row(editor, "Sign", "Caption").TextValue);

        Sweep(world);
        editor.History.Undo.Execute(null);
        Assert.Equal(["North", "South"], entities.Select(entity => Caption(world, sign, entity)));
    }

    /// <summary>A list's item's shared text is a box as a component's is, typed into its item and undone.</summary>
    [Fact]
    public void AnItemsSharedTextIsTypedIntoItsItem()
    {
        using World world = World.Create();
        Line probe = default;
        int At<T>(ref T field) => (int)Unsafe.ByteOffset(ref Unsafe.As<Line, byte>(ref probe), ref Unsafe.As<T, byte>(ref field));
        ListType<Line> lines = world.RegisterList<Line>(
            [new ComponentFieldSpec("Speaker", At(ref probe.Speaker), FieldKind.I32, 1), new ComponentFieldSpec("Said", At(ref probe.Said), FieldKind.Text, 1)],
            [],
            "Lines",
            default);

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(lines.Id), 1).Entities[0];
        world.Apply(commands);
        world.SetList(entity, lines, [new Line { Speaker = 1, Said = world.Text("Hi") }, new Line { Speaker = 2, Said = world.Text("Bye") }]);
        string[] Said() => [.. world.ListOf<Line>(entity).ToArray().Select(line => world.TextOf(line.Said))];

        (EditorViewModel editor, WorldInspector capture) = Inspecting(world, [entity]);
        FieldListViewModel items = Assert.Single(editor.Inspector.Components.Single(component => component.Name == "Lines").Lists);
        FieldViewModel[] parts = [.. items.PartsOf(1)];
        Assert.Equal(["Items[1]", "Items[1].Said"], parts.Select(part => part.Name));
        Assert.Equal(["Speaker"], parts[0].Values.Select(value => value.Label));
        FieldViewModel row = parts[1];
        Assert.True(row.IsSharedText);
        Assert.Equal("Bye", row.TextValue);
        Assert.Equal("[1].Said", items.PathOf(row.Name));

        Assert.True(row.UseText("See you"));
        Assert.Equal(["Hi", "See you"], Said());
        editor.Apply(capture.Capture(world));

        Sweep(world);
        editor.History.Undo.Execute(null);
        Assert.Equal(["Hi", "Bye"], Said());
    }
}
