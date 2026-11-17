using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>A test component holding one of every number type C# has, and a flag, as a game might declare them.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct TestEveryNumber
{
    /// <summary>A byte.</summary>
    public byte Value0;

    /// <summary>An sbyte.</summary>
    public sbyte Value1;

    /// <summary>A flag.</summary>
    public bool Value2;

    /// <summary>A short.</summary>
    public short Value3;

    /// <summary>A ushort.</summary>
    public ushort Value4;

    /// <summary>An int.</summary>
    public int Value5;

    /// <summary>A uint.</summary>
    public uint Value6;

    /// <summary>A long.</summary>
    public long Value7;

    /// <summary>A ulong.</summary>
    public ulong Value8;

    /// <summary>A float.</summary>
    public float Value9;

    /// <summary>A double.</summary>
    public double Value10;
}

/// <summary>
/// An sbyte, a short and a ushort in a game's component: described, registered with the engine,
/// read back from it as the kinds they are, and kept by a scene's file and its image.
/// </summary>
public sealed class SmallNumberFieldTests
{
    private static readonly TestEveryNumber Held = new()
    {
        Value0 = 200,
        Value1 = -5,
        Value2 = true,
        Value3 = short.MinValue,
        Value4 = 60000,
        Value5 = -7,
        Value6 = 8,
        Value7 = -9,
        Value8 = 10,
        Value9 = 1.5f,
        Value10 = 2.25,
    };

    /// <summary>
    /// Every field is described, in order, at the offset the struct holds it, and the engine reports
    /// each back as the kind it was given.
    /// </summary>
    [Fact]
    public void EveryNumberTypeIsDescribedAndRegistered()
    {
        FieldKind[] kinds = [FieldKind.U8, FieldKind.I8, FieldKind.Bool, FieldKind.I16, FieldKind.U16, FieldKind.I32, FieldKind.U32, FieldKind.I64, FieldKind.U64, FieldKind.F32, FieldKind.F64];
        ComponentFieldSpec[] fields = [.. TestEveryNumber.AbyssFields];
        Assert.Equal(kinds, fields.Select(field => field.Kind));
        Assert.Equal(Enumerable.Range(0, kinds.Length).Select(at => $"Value{at}"), fields.Select(field => field.Name));

        TestEveryNumber probe = default;
        probe.Value1 = -5;
        probe.Value3 = -1234;
        probe.Value4 = 60000;
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<TestEveryNumber>(in probe));
        Assert.Equal(-5, FieldKind.I8.Decode(bytes[fields[1].Offset..]).ToInt64());
        Assert.Equal(-1234, FieldKind.I16.Decode(bytes[fields[3].Offset..]).ToInt64());
        Assert.Equal(60000UL, FieldKind.U16.Decode(bytes[fields[4].Offset..]).ToUInt64());

        using World world = World.Create();
        ComponentType<TestEveryNumber> every = TestEveryNumber.Register(world);
        ComponentLayout layout = world.LayoutOf(every.Id)!;
        Assert.Equal(kinds, layout.Fields.Select(field => field.Kind));
        Assert.Equal(fields.Select(field => field.Offset), layout.Fields.Select(field => field.Offset));
    }

    /// <summary>
    /// A scene keeps each of them, the negative ones and those past what a smaller kind holds
    /// included, from its file and from its image alike.
    /// </summary>
    [Fact]
    public void ASceneKeepsEveryNumberType()
    {
        SceneDocument document;
        using (World source = World.Create())
        {
            ComponentType<TestEveryNumber> every = TestEveryNumber.Register(source);
            CommandBuffer commands = source.CreateCommandBuffer();
            SpawnBatch batch = commands.Spawn(source.CreateArchetype(every.Id), 1);
            batch.GetSpan<TestEveryNumber>(0)[0] = Held;
            ulong entity = batch.Entities[0];
            source.Apply(commands);

            document = SceneJson.Parse(SceneJson.ToJson(SceneFile.Capture(source, [entity]).Document));
        }

        SceneComponent written = Assert.Single(Assert.Single(document.Entities).Components, component => component.Name == "TestEveryNumber");
        Assert.Equal(11, written.Fields.Count);

        using (World fromFile = World.Create())
        {
            ComponentType<TestEveryNumber> every = TestEveryNumber.Register(fromFile);
            SceneLoad load = SceneFile.Apply(fromFile, document);
            Assert.Empty(load.Notes);
            Assert.Equal(Bytes(Held), Read(fromFile, Assert.Single(load.Entities), every.Id));
        }

        using World laying = World.Create();
        TestEveryNumber.Register(laying);
        using var image = new MemoryStream();
        SceneImageWritten made = SceneImage.Write(laying, document, new NoPrefabs(), image);
        Assert.Empty(made.Notes);

        using World fromImage = World.Create();
        ComponentType<TestEveryNumber> arrived = TestEveryNumber.Register(fromImage);
        SceneLoad built = SceneFile.Apply(fromImage, SceneImage.Read(image.ToArray()), fromImage.CreateScene(), AssetDatabase.Empty);
        Assert.Empty(built.Notes);
        Assert.Equal(Bytes(Held), Read(fromImage, Assert.Single(built.Entities), arrived.Id));
    }

    private static byte[] Bytes(TestEveryNumber value) => MemoryMarshal.AsBytes(new ReadOnlySpan<TestEveryNumber>(in value)).ToArray();

    private static byte[] Read(World world, ulong entity, ComponentId component)
    {
        var bytes = new byte[System.Runtime.CompilerServices.Unsafe.SizeOf<TestEveryNumber>()];
        world.ReadComponent(entity, component, bytes);
        return bytes;
    }

    /// <summary>No prefabs: the scene instances none.</summary>
    private sealed class NoPrefabs : IPrefabSource
    {
        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            why = "no prefabs here";
            return null;
        }
    }
}
