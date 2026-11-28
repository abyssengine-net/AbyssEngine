using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>A component a game might declare: two numbers and a switch.</summary>
[AbyssComponent]
public partial struct Thrust
{
    /// <summary>How fast.</summary>
    public float Speed;

    /// <summary>Whether it is moving at all.</summary>
    public bool Enabled;
}

/// <summary>Two axes, to be flattened into the component that holds them.</summary>
public struct Axes
{
    /// <summary>Along x.</summary>
    public float X;

    /// <summary>Along y.</summary>
    public float Y;
}

/// <summary>A component with a nested value and a hole in it.</summary>
/// <remarks>
/// The <c>byte</c> before the <c>double</c> is the point: the runtime puts seven bytes of padding
/// between them, so a table anybody wrote by hand from the declaration would put <c>Scale</c> at
/// offset 1 and be wrong about every entity.
/// </remarks>
[AbyssComponent(Name = "Motion")]
public partial struct Padded
{
    /// <summary>One byte, followed by a hole.</summary>
    public byte Flag;

    /// <summary>Eight bytes, which have to be aligned.</summary>
    public double Scale;

    /// <summary>A nested pair, flattened on the way out.</summary>
    public Axes Linear;
}

/// <summary>
/// A component C# declares, described to the engine well enough to inspect and edit.
/// </summary>
/// <remarks>
/// <para>
/// The engine has always been able to <i>store</i> these. What it could not do was say anything
/// about them: an inspector saw a size and an alignment, so a game's own components were the one
/// thing its editor could not show. These check the other half - that the table crosses, that the
/// engine keeps it, and that it is good enough to read and write a field through.
/// </para>
/// <para>
/// The offsets are the interesting part, and none of them is written down anywhere. They are
/// measured from the addresses of the fields inside a real value, which is the same rule the
/// engine applies to its own components from the other side.
/// </para>
/// </remarks>
public sealed class DescribedComponentTests
{
    /// <summary>A declared component reports its fields, by name and kind.</summary>
    [Fact]
    public void ADeclaredComponentDescribesItself()
    {
        using World world = World.Create();
        ComponentType<Thrust> velocity = Thrust.Register(world);

        ComponentLayout layout = world.LayoutOf(velocity.Id)
            ?? throw new Xunit.Sdk.XunitException("a described component must have a layout");

        Assert.Equal(2, layout.Fields.Count);
        Assert.True(layout.Has("Speed"));
        Assert.Equal(FieldKind.F32, layout["Speed"].Kind);
        Assert.Equal(FieldKind.Bool, layout["Enabled"].Kind);
    }

    /// <summary>
    /// Every offset is the runtime's, including the padding nobody declared.
    /// </summary>
    /// <remarks>
    /// This is the test that would fail if the generator ever wrote a number instead of measuring
    /// one. A <c>byte</c> followed by a <c>double</c> has seven bytes of padding between them, and
    /// a table built from the declaration order alone would say 1 where the truth is 8.
    /// </remarks>
    [Fact]
    public void OffsetsComeFromTheRuntimeRatherThanTheDeclaration()
    {
        using World world = World.Create();
        ComponentType<Padded> padded = Padded.Register(world);

        ComponentLayout layout = world.LayoutOf(padded.Id)
            ?? throw new Xunit.Sdk.XunitException("a described component must have a layout");

        Assert.Equal(0, layout["Flag"].Offset);
        Assert.Equal(8, layout["Scale"].Offset);
        Assert.NotEqual(1, layout["Scale"].Offset);
    }

    /// <summary>A nested value is flattened with dotted names, as the engine's own components are.</summary>
    [Fact]
    public void ANestedValueIsFlattened()
    {
        using World world = World.Create();
        ComponentType<Padded> padded = Padded.Register(world);
        ComponentLayout layout = world.LayoutOf(padded.Id)!;

        Assert.True(layout.Has("Linear.X"));
        Assert.True(layout.Has("Linear.Y"));
        Assert.Equal(4, layout["Linear.Y"].Offset - layout["Linear.X"].Offset);
    }

    /// <summary>The engine calls it whatever the attribute said.</summary>
    [Fact]
    public void TheComponentNameIsTheOneThatWasChosen()
    {
        using World world = World.Create();
        ComponentType<Padded> padded = Padded.Register(world);

        Assert.Equal("Motion", world.NameOf(padded.Id));
    }

    /// <summary>
    /// A field of a game's component can be read and written through the inspection path.
    /// </summary>
    /// <remarks>
    /// The whole point, end to end: an editor that has never heard of <c>Thrust</c> finds the
    /// field by the name the engine gave it, writes four bytes at the offset the engine gave it,
    /// and the value is there on the next read.
    /// </remarks>
    [Fact]
    public void AFieldOfADeclaredComponentCanBeEdited()
    {
        using World world = World.Create();
        ComponentType<Thrust> velocity = Thrust.Register(world);
        Archetype archetype = world.CreateArchetype(velocity.Id);

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(archetype, 1);
        batch.GetSpan<Thrust>(0)[0] = new Thrust { Speed = 1, Enabled = false };
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        ComponentLayout layout = world.LayoutOf(velocity.Id)!;
        ComponentField speed = layout["Speed"];

        world.WriteComponent(entity, velocity.Id, speed.Offset, BitConverter.GetBytes(42f));

        var bytes = new byte[world.SizeOf(velocity.Id) ?? 0];
        world.ReadComponent(entity, velocity.Id, bytes);

        Assert.Equal(42f, BitConverter.ToSingle(bytes.AsSpan(speed.Offset, 4)));
    }

    /// <summary>
    /// One entity's transform written a number at a time, as the editor places its Scene camera:
    /// the rotation's four from the start, the translation's three after them, each where the
    /// transform keeps it, and the entity beside it left as it was.
    /// </summary>
    [Fact]
    public void AnEntitysTransformIsWrittenANumberAtATime()
    {
        using World world = World.Create();
        ComponentType<Transform> transform = world.Transform();
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(transform.Id), 2);
        batch.GetSpan<Transform>(0).Fill(Transform.Identity);
        (ulong placed, ulong beside) = (batch.Entities[0], batch.Entities[1]);
        world.Apply(commands);

        ReadOnlySpan<float> values = [0.1f, 0.2f, 0.3f, 0.9f, 4f, 5f, 6f];
        for (int at = 0; at < values.Length; at++)
        {
            world.WriteComponent(placed, transform.Id, at * sizeof(float), System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.Slice(at, 1)));
        }

        Transform Read(ulong entity)
        {
            Span<byte> bytes = stackalloc byte[System.Runtime.CompilerServices.Unsafe.SizeOf<Transform>()];
            world.ReadComponent(entity, transform.Id, bytes);
            return System.Runtime.InteropServices.MemoryMarshal.Read<Transform>(bytes);
        }

        Transform read = Read(placed);
        Assert.Equal((0.1f, 0.2f, 0.3f, 0.9f), (read.RotationX, read.RotationY, read.RotationZ, read.RotationW));
        Assert.Equal((4f, 5f, 6f), (read.TranslationX, read.TranslationY, read.TranslationZ));
        Assert.Equal((1f, 1f, 1f), (read.ScaleX, read.ScaleY, read.ScaleZ));
        Assert.Equal(Transform.Identity, Read(beside));
    }

    /// <summary>A table that does not fit its component is refused, with a message that says why.</summary>
    /// <remarks>
    /// The generator cannot produce one of these, which is the point of the generator. What can is
    /// a hand-written table, and the engine refuses it at registration rather than silently
    /// reading a neighboring field's bytes forever afterwards.
    /// </remarks>
    [Fact]
    public void AFieldTableThatDoesNotFitIsRefused()
    {
        using World world = World.Create();

        ComponentFieldSpec[] wrong =
        [
            new("Speed", 0, FieldKind.F32, 1),
            new("Beyond", 12, FieldKind.F32, 1),
        ];

        AbyssException error = Assert.Throws<AbyssException>(
            () => world.RegisterComponent<Thrust>(wrong, "Wrong"));

        Assert.Contains("Beyond", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Two fields over the same bytes are refused.</summary>
    [Fact]
    public void OverlappingFieldsAreRefused()
    {
        using World world = World.Create();

        ComponentFieldSpec[] overlapping =
        [
            new("First", 0, FieldKind.F32, 1),
            new("Second", 2, FieldKind.F32, 1),
        ];

        Assert.Throws<AbyssException>(() => world.RegisterComponent<Thrust>(overlapping, "Overlapping"));
    }

    /// <summary>Registering with no table is still allowed, and describes nothing.</summary>
    /// <remarks>
    /// The undescribed case did not go away; it is what a component without the attribute still
    /// gets, and it is a perfectly valid thing to be.
    /// </remarks>
    [Fact]
    public void AComponentWithoutATableIsStillUndescribed()
    {
        using World world = World.Create();
        ComponentType<Thrust> plain = world.RegisterComponent<Thrust>("Plain");

        Assert.Null(world.LayoutOf(plain.Id));
    }
}
