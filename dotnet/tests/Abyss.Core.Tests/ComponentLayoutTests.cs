using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Covers reading a component whose layout C# must not assume.
/// </summary>
/// <remarks>
/// Bevy plugins' components are <c>#[repr(Rust)]</c>: the compiler may reorder and pad fields freely,
/// so a managed struct that looks like the Rust one works only by accident. The engine reports where
/// the fields are, every offset from the compiler, and C# reads them there. <c>LayoutProbe</c> exists
/// in the engine for these tests: its fields are declared byte, double, byte, float, which Rust
/// reorders to avoid padding, so every passing test here would fail against a mirror written in
/// declaration order.
/// </remarks>
public sealed class ComponentLayoutTests
{
    /// <summary>
    /// What a C# author would write if mirroring were allowed. It is wrong, and the test below
    /// proves it is wrong rather than leaving it as an assertion in prose.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct NaiveProbeMirror
    {
        public byte Flag;
        public double Scale;
        public byte Tag;
        public float Weight;
    }

    [Fact]
    public void AComponentReportsWhereItsFieldsActuallyAre()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("LayoutProbe");

        Assert.Equal(4, layout.Fields.Count);
        Assert.True(layout.Has("scale"));
        Assert.Equal(FieldKind.F64, layout["scale"].Kind);
        Assert.Equal(1, layout["scale"].Count);
        Assert.Equal(8, layout["scale"].Size);
    }

    /// <summary>
    /// The failure the whole mechanism exists to prevent, demonstrated rather than asserted.
    /// </summary>
    [Fact]
    public void TheLayoutDoesNotMatchWhatAMirrorWouldHaveAssumed()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("LayoutProbe");

        int naiveScaleOffset = (int)Marshal.OffsetOf<NaiveProbeMirror>(nameof(NaiveProbeMirror.Scale));

        Assert.NotEqual(naiveScaleOffset, layout["scale"].Offset);
        Assert.Equal(0, layout["scale"].Offset % 8);
        Assert.NotEqual(0, layout["flag"].Offset);
    }

    [Fact]
    public void AnUnknownFieldIsNamedAlongWithTheOnesThatExist()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("LayoutProbe");

        ArgumentException error = Assert.Throws<ArgumentException>(() => layout["nope"]);
        Assert.Contains("scale", error.Message);
    }

    [Fact]
    public void AnUnknownComponentIsRejected()
    {
        using var world = World.Create();

        var error = Assert.Throws<AbyssException>(() => world.LayoutOf("NotAComponent"));
        Assert.Equal(AbyssStatus.ComponentNotFound, error.Status);
        Assert.Contains("NotAComponent", error.Message);
    }

    // -----------------------------------------------------------------------------------------
    // Reading and writing through the reported offsets
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// The end-to-end claim: values written through reported offsets come back, on a component no
    /// managed struct describes.
    /// </summary>
    [Fact]
    public void FieldsRoundTripThroughTheReportedOffsets()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("LayoutProbe");
        world.Spawn(4, layout.Id);

        using var query = world.CreateQuery(layout.Write());
        using (var chunks = query.Resolve())
        {
            var scale = chunks[0].GetFieldView<double>(0, layout["scale"]);
            var weight = chunks[0].GetFieldView<float>(0, layout["weight"]);
            var flag = chunks[0].GetFieldView<byte>(0, layout["flag"]);

            for (int row = 0; row < scale.Length; row++)
            {
                scale[row] = row * 1.5;
                weight[row] = row;
                flag[row] = (byte)(row + 1);
            }
        }

        using var reread = query.Resolve();
        var storedScale = reread[0].GetReadOnlyFieldView<double>(0, layout["scale"]);
        var storedFlag = reread[0].GetReadOnlyFieldView<byte>(0, layout["flag"]);

        for (int row = 0; row < storedScale.Length; row++)
        {
            Assert.Equal(row * 1.5, storedScale[row]);
            Assert.Equal((byte)(row + 1), storedFlag[row]);
        }
    }

    /// <summary>
    /// An array field is addressed per element, and the elements within one row are contiguous
    /// even though the rows are not.
    /// </summary>
    /// <remarks>
    /// <c>ReflectProbe.channels</c> is the array the engine ships for this: Bevy's transforms are
    /// walked by reflection, which flattens a <c>Vec3</c> into three named scalars, so they have no
    /// array field.
    /// </remarks>
    [Fact]
    public void ArrayFieldsAreAddressedPerElement()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("ReflectProbe");
        ReflectProbes.Spawn(world, 3);

        Assert.Equal(2, layout["channels"].Count);

        using var query = world.CreateQuery(layout.Write());
        using (var chunks = query.Resolve())
        {
            var channels = chunks[0].GetFieldView<uint>(0, layout["channels"]);
            Assert.Equal(2, channels.Elements);

            for (int row = 0; row < channels.Length; row++)
            {
                channels.CopyRowFrom(row, [(uint)row, (uint)(row * 2)]);
            }
        }

        using var reread = query.Resolve();
        var stored = reread[0].GetReadOnlyFieldView<uint>(0, layout["channels"]);

        for (int row = 0; row < stored.Length; row++)
        {
            Assert.Equal((uint)row, stored[row, 0]);
            Assert.Equal((uint)(row * 2), stored[row, 1]);
        }
    }

    /// <summary>
    /// The two ways of reaching the same bytes agree, on a component whose layout nobody wrote down.
    /// </summary>
    /// <remarks>
    /// Values are written through the offsets the engine reported and read back through the managed
    /// mirror; their agreement shows the field table describes the memory the mirror sits on, not
    /// something next to it. Bevy's <c>Transform</c> is <c>#[repr(Rust)]</c> and its fields really were
    /// moved by the compiler, which makes the check meaningful.
    /// </remarks>
    [Fact]
    public void FieldViewsAndTheMirrorDescribeTheSameBytes()
    {
        using var world = World.Create();
        var transform = world.Transform();
        ComponentLayout layout = world.LayoutOf("Transform");

        world.Spawn(3, transform.Id);

        using var query = world.CreateQuery(transform.Write());
        using (var chunks = query.Resolve())
        {
            var x = chunks[0].GetFieldView<float>(0, layout["translation.x"]);
            var y = chunks[0].GetFieldView<float>(0, layout["translation.y"]);
            var w = chunks[0].GetFieldView<float>(0, layout["rotation.w"]);

            for (int row = 0; row < x.Length; row++)
            {
                x[row] = row;
                y[row] = row * 2;
                w[row] = 1f;
            }
        }

        using var chunksAgain = query.Resolve();
        ReadOnlySpan<Transform> transforms = chunksAgain[0].GetReadOnlySpan<Transform>(0);

        for (int row = 0; row < transforms.Length; row++)
        {
            Assert.Equal(row, transforms[row].TranslationX);
            Assert.Equal(row * 2, transforms[row].TranslationY);
            Assert.Equal(1f, transforms[row].RotationW);
        }
    }

    [Fact]
    public void ScalarIndexingIsRejectedOnAnArrayField()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("ReflectProbe");
        ReflectProbes.Spawn(world, 2);

        using var query = world.CreateQuery(layout.Write());
        using var chunks = query.Resolve();
        var channels = chunks[0].GetFieldView<uint>(0, layout["channels"]);

        // A ref struct cannot be captured in a lambda, so the assertion is written out.
        InvalidOperationException? caught = null;
        try
        {
            _ = channels[0];
        }
        catch (InvalidOperationException error)
        {
            caught = error;
        }

        Assert.NotNull(caught);
        Assert.Contains("2 values per row", caught.Message);
    }

    /// <summary>
    /// Reading a field as the wrong type would reinterpret native memory, so the kind is checked
    /// rather than trusted - the same rule whole-component access already follows.
    /// </summary>
    [Fact]
    public void ReadingAFieldAsTheWrongTypeIsRejected()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("LayoutProbe");
        world.Spawn(1, layout.Id);

        using var query = world.CreateQuery(layout.Read());
        using var chunks = query.Resolve();

        InvalidOperationException? caught = null;
        try
        {
            chunks[0].GetReadOnlyFieldView<float>(0, layout["scale"]);
        }
        catch (InvalidOperationException error)
        {
            caught = error;
        }

        Assert.NotNull(caught);
        Assert.Contains("F64", caught.Message);
    }

    /// <summary>
    /// A layout belonging to a different component would point outside the column, which is a
    /// misread waiting to happen rather than an out-of-range index.
    /// </summary>
    [Fact]
    public void AFieldFromAnotherComponentIsRejected()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        ComponentLayout probeLayout = world.LayoutOf("LayoutProbe");
        world.Spawn(2, position);

        using var query = world.CreateQuery(position.Write());
        using var chunks = query.Resolve();

        // Position is 12 bytes; the probe's f64 sits beyond that.
        InvalidOperationException? caught = null;
        try
        {
            chunks[0].GetFieldView<double>(0, probeLayout["scale"]);
        }
        catch (InvalidOperationException error)
        {
            caught = error;
        }

        Assert.NotNull(caught);
        Assert.Contains("does not belong to this column", caught.Message);
    }

    /// <summary>
    /// A column asked for to read has no view to write through: the one it has gives its values
    /// <c>ref readonly</c>, so a write does not compile.
    /// </summary>
    [Fact]
    public void AReadColumnIsViewedOnlyToRead()
    {
        using var world = World.Create();
        var transform = world.Transform();
        ComponentLayout layout = world.LayoutOf("Transform");
        world.Spawn(2, transform.Id);

        using (var written = world.CreateQuery(transform.Write()))
        {
            using var chunks = written.Resolve();
            chunks[0].GetFieldView<float>(0, layout["translation.x"])[1] = 4f;
        }

        using var query = world.CreateQuery(transform.Read());
        using var read = query.Resolve();

        InvalidOperationException? caught = null;
        try
        {
            read[0].GetFieldView<float>(0, layout["translation.x"]);
        }
        catch (InvalidOperationException error)
        {
            caught = error;
        }

        Assert.NotNull(caught);
        Assert.Contains("GetReadOnlyFieldView", caught.Message);

        ReadOnlyFieldView<float> translation = read[0].GetReadOnlyFieldView<float>(0, layout["translation.x"]);
        Assert.Equal(0f, translation[0]);
        Assert.Equal(4f, translation[1]);
    }
}
