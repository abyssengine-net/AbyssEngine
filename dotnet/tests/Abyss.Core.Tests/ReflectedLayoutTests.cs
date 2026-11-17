namespace Abyss.Core.Tests;

/// <summary>
/// Covers reading a component <i>nobody described by hand</i>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ComponentLayoutTests"/> proves the boundary carries a field table correctly, using a
/// component whose table was written in the engine's own repository. That cannot be the answer for
/// Bevy's ecosystem: a plugin's components have no such table and their authors are never going to
/// add one.
/// </para>
/// <para>
/// <c>ReflectProbe</c> is the stand-in. It carries only what a plugin author already writes —
/// <c>#[derive(Component, Reflect)]</c> and <c>#[reflect(Component, Default)]</c> — it is on no
/// list the engine keeps, so its name is found through Bevy's type registry, and its offsets were
/// recovered in Rust by taking a value and subtracting addresses. It owns a string, so it reaches
/// an entity through <see cref="World.AddComponent"/> rather than out of zeroes; see
/// <see cref="ReflectProbes"/>. Everything below goes through the same <see cref="World.LayoutOf"/>,
/// the same <see cref="ComponentLayout"/> and the same <see cref="FieldView{T}"/> as a hand-written
/// table would, which is the point: <b>not one line of managed code knows the difference.</b> If
/// any test here needed an API the other file does not use, the seam would have been drawn in the
/// wrong place.
/// </para>
/// </remarks>
public sealed class ReflectedLayoutTests
{
    [Fact]
    public void AComponentWithNoHandWrittenTableIsStillDescribed()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("ReflectProbe");

        Assert.True(layout.Has("enabled"));
        Assert.True(layout.Has("weight"));
        Assert.Equal(FieldKind.Bool, layout["enabled"].Kind);
        Assert.Equal(FieldKind.F64, layout["weight"].Kind);
        Assert.Equal(0, layout["weight"].Offset % 8);
    }

    /// <summary>
    /// The shape that matters for real Bevy components: a position is a <c>Vec3</c> inside the
    /// component, not three loose floats, and the walk has to reach through it to a true offset.
    /// </summary>
    [Fact]
    public void ANestedStructIsReachableByItsDottedName()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("ReflectProbe");

        Assert.True(layout.Has("offset.x"));
        Assert.Equal(FieldKind.F32, layout["offset.x"].Kind);
        Assert.Equal(1, layout["offset.x"].Count);

        // Consecutive, which is the only thing that says the offsets are the real ones rather
        // than three copies of wherever the nested value happened to be asked about.
        Assert.Equal(layout["offset.x"].Offset + 4, layout["offset.y"].Offset);
        Assert.Equal(layout["offset.y"].Offset + 4, layout["offset.z"].Offset);
    }

    [Fact]
    public void AnArrayKeepsItsCount()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("ReflectProbe");

        Assert.Equal(FieldKind.U32, layout["channels"].Kind);
        Assert.Equal(2, layout["channels"].Count);
        Assert.Equal(8, layout["channels"].Size);
    }

    /// <summary>
    /// A partial table is the intended outcome. The probe's <c>mode</c> is a Rust enum, whose
    /// discriminant encoding is the compiler's business, and its <c>label</c> is a string on the
    /// heap, so there is no offset and kind that would describe either honestly — and the six
    /// fields that can be described still are.
    /// </summary>
    [Fact]
    public void AFieldTheBoundaryCannotCarryIsAbsentRatherThanWrong()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("ReflectProbe");

        Assert.False(layout.Has("mode"));
        Assert.False(layout.Has("label"));
        Assert.Equal(6, layout.Fields.Count);
    }

    /// <summary>
    /// The end-to-end claim: values written at recovered offsets come back, on a component whose
    /// layout neither side of the boundary ever wrote down.
    /// </summary>
    [Fact]
    public void FieldsRoundTripOnAComponentNothingMirrors()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("ReflectProbe");
        ReflectProbes.Spawn(world, 4);

        using var query = world.CreateQuery(layout.Write());
        using (var chunks = query.Resolve())
        {
            var weight = chunks[0].GetFieldView<double>(0, layout["weight"]);
            var x = chunks[0].GetFieldView<float>(0, layout["offset.x"]);
            var channels = chunks[0].GetFieldView<uint>(0, layout["channels"]);

            for (int row = 0; row < weight.Length; row++)
            {
                weight[row] = row * 0.25;
                x[row] = row + 0.5f;
                channels.CopyRowFrom(row, [(uint)row, (uint)(row * 10)]);
            }
        }

        using var reread = query.Resolve();
        var storedWeight = reread[0].GetFieldView<double>(0, layout["weight"]);
        var storedX = reread[0].GetFieldView<float>(0, layout["offset.x"]);
        var storedChannels = reread[0].GetFieldView<uint>(0, layout["channels"]);

        for (int row = 0; row < storedWeight.Length; row++)
        {
            Assert.Equal(row * 0.25, storedWeight[row]);
            Assert.Equal(row + 0.5f, storedX[row]);
            Assert.Equal((uint)row, storedChannels[row, 0]);
            Assert.Equal((uint)(row * 10), storedChannels[row, 1]);
        }
    }

    /// <summary>
    /// Writing one field must not disturb its neighbors.
    /// </summary>
    /// <remarks>
    /// Worth its own test here rather than trusting the round trip above. A recovered offset that
    /// was slightly wrong would still round-trip — the read would come back from wherever the
    /// write went — and would only show up as a value appearing where a different field is meant
    /// to be. This writes every describable field of one row and checks each one separately.
    /// </remarks>
    [Fact]
    public void AdjacentFieldsDoNotOverlap()
    {
        using var world = World.Create();
        ComponentLayout layout = world.LayoutOf("ReflectProbe");
        ReflectProbes.Spawn(world, 1);

        using var query = world.CreateQuery(layout.Write());
        using (var chunks = query.Resolve())
        {
            chunks[0].GetFieldView<bool>(0, layout["enabled"])[0] = true;
            chunks[0].GetFieldView<float>(0, layout["offset.x"])[0] = 1f;
            chunks[0].GetFieldView<float>(0, layout["offset.y"])[0] = 2f;
            chunks[0].GetFieldView<float>(0, layout["offset.z"])[0] = 3f;
            chunks[0].GetFieldView<double>(0, layout["weight"])[0] = 4.0;
            chunks[0].GetFieldView<uint>(0, layout["channels"]).CopyRowFrom(0, [5u, 6u]);
        }

        using var chunksAgain = query.Resolve();
        Assert.True(chunksAgain[0].GetFieldView<bool>(0, layout["enabled"])[0]);
        Assert.Equal(1f, chunksAgain[0].GetFieldView<float>(0, layout["offset.x"])[0]);
        Assert.Equal(2f, chunksAgain[0].GetFieldView<float>(0, layout["offset.y"])[0]);
        Assert.Equal(3f, chunksAgain[0].GetFieldView<float>(0, layout["offset.z"])[0]);
        Assert.Equal(4.0, chunksAgain[0].GetFieldView<double>(0, layout["weight"])[0]);
        Assert.Equal(5u, chunksAgain[0].GetFieldView<uint>(0, layout["channels"])[0, 0]);
        Assert.Equal(6u, chunksAgain[0].GetFieldView<uint>(0, layout["channels"])[0, 1]);
    }

    /// <summary>
    /// Every guard rail the hand-written path has applies here too, because it is the same path.
    /// </summary>
    [Fact]
    public void TheSameChecksApplyToAReflectedTable()
    {
        using var world = World.Create();
        ComponentLayout reflected = world.LayoutOf("ReflectProbe");
        ComponentLayout declared = world.LayoutOf("LayoutProbe");
        ReflectProbes.Spawn(world, 1);

        using var query = world.CreateQuery(reflected.Read());
        using var chunks = query.Resolve();

        // The wrong element type.
        InvalidOperationException? wrongType = null;
        try
        {
            chunks[0].GetFieldView<float>(0, reflected["weight"]);
        }
        catch (InvalidOperationException error)
        {
            wrongType = error;
        }

        Assert.NotNull(wrongType);
        Assert.Contains("F64", wrongType.Message);

        // A field of the other probe, which is a different component however plausible its offset.
        InvalidOperationException? wrongComponent = null;
        try
        {
            chunks[0].GetFieldView<double>(0, declared["scale"]);
        }
        catch (InvalidOperationException error)
        {
            wrongComponent = error;
        }

        Assert.NotNull(wrongComponent);
        Assert.Contains("does not belong to this column", wrongComponent.Message);
    }
}
