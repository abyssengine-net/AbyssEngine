using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>How a body moves, as a test component holds it: an enum with a number of its own past the others.</summary>
public enum TestBodyKind
{
    /// <summary>Never moves.</summary>
    Static,

    /// <summary>Moved by code.</summary>
    Kinematic,

    /// <summary>Moved by forces.</summary>
    Dynamic = 4,
}

/// <summary>What a test body touches: bits, one of them two together.</summary>
[Flags]
public enum TestContact : byte
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The ground.</summary>
    Ground = 1,

    /// <summary>A wall.</summary>
    Wall = 2,

    /// <summary>A ceiling.</summary>
    Ceiling = 4,

    /// <summary>A wall or a ceiling.</summary>
    Sides = Wall | Ceiling,
}

/// <summary>A test component with everything a C# component can now hold: enums, defaults and fixed lists.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct TestBody
{
    /// <summary>How it moves.</summary>
    public TestBodyKind Kind = TestBodyKind.Dynamic;

    /// <summary>What it touches.</summary>
    public TestContact Touching;

    /// <summary>How much gravity pulls it.</summary>
    public float GravityScale = 1f;

    /// <summary>Its own gravity.</summary>
    public Vector2 Gravity = new(0f, -9.81f);

    /// <summary>Its outline.</summary>
    public FixedList8<Vector2> Points = [new(0f, 0f), new(1f, 0f)];

    /// <summary>A kind for each of its parts.</summary>
    public FixedList8<TestBodyKind> Kinds;

    /// <summary>A weight for each of its parts.</summary>
    public FixedList16<float> Weights;
}

/// <summary>
/// What a C# component can hold beyond numbers and flags: an enum, shown by its values' names and
/// stored as its number; field initializers, which every new one starts as — asked for, added,
/// spawned and given by a command buffer — rather than zero; and a fixed list, its count and each
/// item of its room described, under a hint saying how many it has room for.
/// </summary>
public sealed class ComponentDeclarationTests
{
    /// <summary>
    /// An enum is a field of its underlying type with its members by name and number, a [Flags] one
    /// said so; a fixed list is its count and every item of its room, a struct's flattened, with
    /// its capacity on the list's own name, and an item that is an enum has its members too.
    /// </summary>
    [Fact]
    public void EnumsAndListsAreDescribedByTheirMembersAndRoom()
    {
        ComponentFieldSpec[] fields = [.. TestBody.AbyssFields];
        FieldHint[] hints = [.. TestBody.AbyssHints];

        Assert.Equal(FieldKind.I32, fields.Single(field => field.Name == "Kind").Kind);
        Assert.Equal(FieldKind.U8, fields.Single(field => field.Name == "Touching").Kind);
        Assert.Equal([new FieldChoice("Static", 0), new FieldChoice("Kinematic", 1), new FieldChoice("Dynamic", 4)], hints.Single(hint => hint.Field == "Kind").Choices);
        FieldHint touching = hints.Single(hint => hint.Field == "Touching");
        Assert.True(touching.Flags);
        Assert.Contains(new FieldChoice("Sides", 6), touching.Choices);

        Assert.Equal(FieldKind.I32, fields.Single(field => field.Name == "Points.Count").Kind);
        Assert.Equal(16, fields.Count(field => field.Name.StartsWith("Points[", StringComparison.Ordinal)));
        Assert.Contains(fields, field => field.Name == "Points[7].Y" && field.Kind == FieldKind.F32);
        Assert.Equal(8, hints.Single(hint => hint.Field == "Points").List);
        Assert.Equal(16, hints.Single(hint => hint.Field == "Weights").List);
        Assert.Contains(fields, field => field.Name == "Weights[15]" && field.Kind == FieldKind.F32);
        Assert.Equal(3, hints.Single(hint => hint.Field == "Kinds[5]").Choices.Count);

        // Every offset lands where the struct holds it.
        TestBody probe = default;
        probe.Points.CountSlot = 3;
        probe.Points.Slot(7).Y = 42f;
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<TestBody>(in probe));
        Assert.Equal(3, BitConverter.ToInt32(bytes[fields.Single(field => field.Name == "Points.Count").Offset..]));
        Assert.Equal(42f, BitConverter.ToSingle(bytes[fields.Single(field => field.Name == "Points[7].Y").Offset..]));
    }

    /// <summary>
    /// A new one starts as its field initializers say wherever it is made — asked for, added to an
    /// entity, spawned, into a scene too, and added by a command buffer — and a component that says
    /// nothing starts at zero.
    /// </summary>
    [Fact]
    public void ANewComponentStartsAsItsInitialisersSay()
    {
        using World world = World.Create();
        ComponentType<TestBody> body = TestBody.Register(world);
        ComponentType<Position> position = world.RegisterComponent<Position>();
        TestBody expected = new();
        Assert.Equal(TestBodyKind.Dynamic, expected.Kind);
        Assert.Equal(2, expected.Points.Count);

        Assert.Equal(Bytes(expected), world.StartOf(body.Id));
        Assert.All(world.StartOf(position.Id), value => Assert.Equal(0, value));

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch spawned = commands.Spawn(world.CreateArchetype(body.Id, position.Id), 2);
        Assert.Equal(1f, spawned.GetSpan<TestBody>(0)[1].GravityScale);
        ulong[] made = spawned.Entities.ToArray();
        SpawnBatch bare = commands.Spawn(world.CreateArchetype(position.Id), 1);
        ulong plain = bare.Entities[0];
        ulong placed = commands.Spawn(world.CreateArchetype(body.Id), 1, world.CreateScene()).Entities[0];
        world.Apply(commands);

        foreach (ulong entity in (ulong[])[.. made, placed])
        {
            Assert.Equal(Bytes(expected), Read(world, entity, body.Id));
        }

        Assert.True(world.AddComponent(plain, body.Id));
        Assert.Equal(Bytes(expected), Read(world, plain, body.Id));

        CommandBuffer adding = world.CreateCommandBuffer();
        SpawnBatch another = adding.Spawn(world.CreateArchetype(position.Id), 1);
        ulong later = another.Entities[0];
        world.Apply(adding);
        CommandBuffer added = world.CreateCommandBuffer();
        added.AddComponents(world.CreateArchetype(body.Id), [later]);
        world.Apply(added);
        Assert.Equal(Bytes(expected), Read(world, later, body.Id));
    }

    /// <summary>
    /// A scene leaves out each field holding what the component starts as, and writes the one that
    /// differs from it; a load gives the rest back as the initializers say, not as zero.
    /// </summary>
    [Fact]
    public void ASceneWritesWhatDiffersFromTheInitializers()
    {
        string json;
        using (World source = World.Create())
        {
            ComponentType<TestBody> body = TestBody.Register(source);
            CommandBuffer commands = source.CreateCommandBuffer();
            SpawnBatch batch = commands.Spawn(source.CreateArchetype(source.Transform().Id, body.Id), 1);
            batch.GetSpan<Transform>(0)[0] = Transform.Identity;
            batch.GetSpan<TestBody>(1)[0].GravityScale = 2f;
            ulong entity = batch.Entities[0];
            source.Apply(commands);

            SceneDocument document = SceneFile.Capture(source, [entity]).Document;
            SceneComponent written = Assert.Single(Assert.Single(document.Entities).Components, component => component.Name == "TestBody");
            Assert.Equal(["GravityScale"], written.Fields.Select(field => field.Name));
            json = SceneJson.ToJson(document);
        }

        using World target = World.Create();
        ComponentType<TestBody> arrived = TestBody.Register(target);
        ulong back = Assert.Single(SceneFile.Apply(target, SceneJson.Parse(json)).Entities);
        Assert.Equal(Bytes(new TestBody { GravityScale = 2f }), Read(target, back, arrived.Id));
    }

    /// <summary>
    /// A fixed list holds as many as it is given, in order, read and written in place, and refuses
    /// what is past its count or its room; an item taken out leaves zero behind it, as clearing does.
    /// </summary>
    [Fact]
    public void AFixedListHoldsItsItemsInOrderAndLeavesZeroBehind()
    {
        FixedList8<int> list = [1, 2, 3];
        Assert.Equal((3, 8), (list.Count, FixedList8<int>.Capacity));
        Assert.Equal([1, 2, 3], list.AsReadOnlySpan().ToArray());

        list[1] = 20;
        list.Insert(0, 0);
        list.Add(4);
        Assert.Equal([0, 1, 20, 3, 4], list.AsSpan().ToArray());

        list.RemoveAt(2);
        Assert.Equal([0, 1, 3, 4], list.AsSpan().ToArray());
        Assert.Equal(0, list.Slot(4));

        int total = 0;
        foreach (ref int item in list)
        {
            item *= 2;
            total += item;
        }

        Assert.Equal(16, total);
        Assert.Throws<ArgumentOutOfRangeException>(() => list[4]);
        Assert.Throws<ArgumentOutOfRangeException>(() => list.RemoveAt(-1));

        while (list.TryAdd(9))
        {
        }

        Assert.True(list.IsFull);
        Assert.Throws<InvalidOperationException>(() => list.Add(10));
        Assert.Throws<ArgumentException>(() => FixedList8.Create<int>([1, 2, 3, 4, 5, 6, 7, 8, 9]));

        list.Clear();
        Assert.True(list.IsEmpty);
        for (int at = 0; at < FixedList8<int>.Capacity; at++)
        {
            Assert.Equal(0, list.Slot(at));
        }
    }

    /// <summary>A hand-written table is held to what an enum and a list say, as one with a range is.</summary>
    [Fact]
    public void AHintOfChoicesOrAListMustFitItsField()
    {
        using World world = World.Create();
        ComponentFieldSpec[] fields = [new("Speed", 0, FieldKind.F32, 1), new("Kind", 4, FieldKind.I32, 1)];

        Assert.Throws<ArgumentException>(() => world.RegisterComponent<Position>(fields, [new FieldHint("Speed") { Choices = [new FieldChoice("Fast", 1)] }]));
        Assert.Throws<ArgumentException>(() => world.RegisterComponent<Position>(fields, [new FieldHint("Kind") { Choices = [new FieldChoice(string.Empty, 1)] }]));
        Assert.Throws<ArgumentException>(() => world.RegisterComponent<Position>(fields, [new FieldHint("Kind") { List = 4 }]));
        world.RegisterComponent<Position>(fields, [new FieldHint("Kind") { Choices = [new FieldChoice("Slow", 0), new FieldChoice("Fast", 1)] }]);
    }

    private static byte[] Bytes(TestBody body) => MemoryMarshal.AsBytes(new ReadOnlySpan<TestBody>(in body)).ToArray();

    private static byte[] Read(World world, ulong entity, ComponentId component)
    {
        var bytes = new byte[Marshal.SizeOf<TestBody>()];
        world.ReadComponent(entity, component, bytes);
        return bytes;
    }
}
