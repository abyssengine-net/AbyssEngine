using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Covers the components the engine binds from Rust, and the propagation that gives them meaning.
/// </summary>
/// <remarks>
/// <para>
/// Everywhere else in the engine C# declares a component and Rust stores it. These go the other
/// way, which is the only way a subsystem written in Rust and a script written in C# can agree on
/// what a transform is. The tests here are mostly asking whether that agreement is real: the same
/// column, the same layout, one conflict graph.
/// </para>
/// <para>
/// The transforms are <b>Bevy's</b> types now, not twins the engine declared, so "the same layout"
/// is a claim with teeth for the first time: Bevy's are <c>#[repr(Rust)]</c> and the compiler
/// really does reorder them.
/// </para>
/// </remarks>
public sealed partial class EngineComponentTests
{
    private const float Dt = 1f / 60f;

    /// <summary>A generated system writing an engine-owned component.</summary>
    /// <remarks>
    /// Exists for <see cref="AGeneratedSystemWritingAnEngineComponentIsMarkedToo"/>. The generated
    /// registration helper has to leave <c>markChanged</c> unset so the schedule can decide,
    /// exactly as a hand-written <c>Add</c> does.
    /// </remarks>
    [AbyssSystem(Name = "EngineComponents.GeneratedSlide")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GeneratedSlide(ref Transform local)
    {
        local.RotationW = 1f;
        local.ScaleX = local.ScaleY = local.ScaleZ = 1f;
        local.TranslationX += 1f;
    }

    /// <summary>
    /// The sizes are Bevy's, and they are not what reading the Rust struct definitions suggests.
    /// </summary>
    /// <remarks>
    /// Ten floats would be 40 bytes. <c>glam::Quat</c> is a sixteen-byte SIMD register, so
    /// <see cref="Transform"/> is 48 with eight bytes of tail padding, and
    /// <see cref="GlobalTransform"/> is a 64-byte affine matrix rather than a second transform.
    /// </remarks>
    [Fact]
    public void EngineComponentsBindWithAMatchingLayout()
    {
        using var world = World.Create();

        var transform = world.Transform();
        var global = world.GlobalTransform();

        Assert.NotEqual(transform.Id, global.Id);
        Assert.Equal(48, ComponentType<Transform>.Size);
        Assert.Equal(64, ComponentType<GlobalTransform>.Size);
    }

    /// <summary>
    /// The check that makes binding to a Rust declaration safe rather than hopeful.
    /// </summary>
    /// <remarks>
    /// A field added on one side and not the other would otherwise be a silent misread of every
    /// entity — exactly the class of bug shared memory makes easy and hard to find.
    /// </remarks>
    [Fact]
    public void AMirrorOfTheWrongSizeIsRejected()
    {
        using var world = World.Create();

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => world.EngineComponent<WrongSizedTransform>("Transform"));

        Assert.Contains("48 bytes", error.Message);
        Assert.Contains(nameof(WrongSizedTransform), error.Message);
    }

    /// <summary>
    /// The size check is not enough on its own, and this is the case that proves it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="DeclarationOrderTransform"/> is what a mirror of Bevy's <c>Transform</c> looks
    /// like if you write it out in the order the Rust source declares the fields. It is 48 bytes
    /// aligned to 16 — <b>exactly the right size and alignment</b> — and it puts translation at
    /// byte 0, where the quaternion actually lives. Every read through it would be wrong, and
    /// nothing about its shape would say so.
    /// </para>
    /// <para>
    /// So the offsets are checked too, field by field, against the table the engine recovered from
    /// the Rust compiler. This is that check refusing the mirror the size check would have waved
    /// through.
    /// </para>
    /// </remarks>
    [Fact]
    public void AMirrorOfTheRightSizeWithTheFieldsInTheWrongPlaceIsAlsoRejected()
    {
        using var world = World.Create();

        // The shape really is indistinguishable from the correct mirror by size and alignment.
        Assert.Equal(
            Unsafe.SizeOf<Transform>(),
            Unsafe.SizeOf<DeclarationOrderTransform>());

        ComponentLayout layout = world.LayoutOf("Transform");
        DeclarationOrderTransform probe = default;
        ref byte origin = ref Unsafe.As<DeclarationOrderTransform, byte>(ref probe);
        int translation = EngineMirror.OffsetOf(
            ref origin,
            ref Unsafe.As<float, byte>(ref probe.TranslationX));

        Assert.Equal(0, translation);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => EngineMirror.Require(layout, "translation.x", translation));

        Assert.Contains("translation.x", error.Message);
        Assert.Contains("misread every entity", error.Message);
    }

    /// <summary>The mirror the engine actually ships passes the same check.</summary>
    /// <remarks>
    /// <see cref="World.Transform"/> runs this itself, so a broken mirror would fail every test in
    /// this file. Asserting it directly is what makes the failure say which field moved.
    /// </remarks>
    [Fact]
    public void TheShippedMirrorsMatchTheEnginesFieldTables()
    {
        using var world = World.Create();

        Transform.CheckMirror(world.LayoutOf("Transform"));
        GlobalTransform.CheckMirror(world.LayoutOf("GlobalTransform"));

        // And the layout really is the surprising one, so the check above is not vacuous.
        Assert.Equal(0, world.LayoutOf("Transform")["rotation.x"].Offset);
        Assert.Equal(16, world.LayoutOf("Transform")["translation.x"].Offset);
    }

    [Fact]
    public void AnUnknownEngineComponentIsRejectedWithTheNameInIt()
    {
        using var world = World.Create();

        AbyssException error = Assert.Throws<AbyssException>(
            () => world.EngineComponent<Transform>("NoSuchComponent"));

        Assert.Equal(AbyssStatus.EngineComponentNotFound, error.Status);
        Assert.Contains("NoSuchComponent", error.Message);
    }

    /// <summary>
    /// A spawned transform is zeroed, and for a transform zero is degenerate rather than neutral.
    /// This pins the sharp edge so it stays documented behavior rather than a surprise.
    /// </summary>
    [Fact]
    public void ASpawnedTransformIsZeroedNotTheIdentity()
    {
        using var world = World.Create();
        var transform = world.Transform();
        world.Spawn(1, transform.Id);

        using var query = world.CreateQuery(transform.Read());
        using var chunks = query.Resolve();
        Transform spawned = chunks[0].GetReadOnlySpan<Transform>(0)[0];

        Assert.Equal(0f, spawned.ScaleX);
        Assert.Equal(0f, spawned.RotationW);
        Assert.NotEqual(Transform.Identity.ScaleX, spawned.ScaleX);
    }

    /// <summary>
    /// World space is an affine matrix, so a world rotation is not something anyone can read.
    /// </summary>
    /// <remarks>
    /// The honest consequence of adopting Bevy's <c>GlobalTransform</c>, pinned here rather than
    /// left to be discovered. Position is a field; rotation and scale are a decomposition the
    /// engine does not yet do.
    /// </remarks>
    [Fact]
    public void GlobalTransformDescribesAMatrixAndNoRotation()
    {
        using var world = World.Create();
        world.GlobalTransform();

        ComponentLayout layout = world.LayoutOf("GlobalTransform");

        Assert.True(layout.Has("0.translation.x"));
        Assert.True(layout.Has("0.matrix3.x_axis.x"));
        Assert.DoesNotContain(layout.Fields, f => f.Name.StartsWith("0.rotation"));
    }

    // -----------------------------------------------------------------------------------------
    // Propagation, which is what a Bevy frame does
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// The whole point: a hierarchy built from C#, composed by Bevy's own propagation, read back
    /// through the same chunk path every other component uses.
    /// </summary>
    /// <remarks>
    /// Note what runs it. Propagation is in Bevy's <c>PostUpdate</c>, so
    /// <see cref="World.RunBevyFrame"/> is what resolves the world transforms — the managed
    /// schedule does not.
    /// </remarks>
    [Fact]
    public void PropagationComposesAHierarchyBuiltFromCSharp()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        var node = world.CreateArchetype(transform.Id, global.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 2);
        Span<Transform> locals = batch.GetSpan<Transform>(0);

        locals[0] = Transform.Identity;
        locals[0].TranslationX = 10f;
        locals[0].ScaleX = locals[0].ScaleY = locals[0].ScaleZ = 2f;

        locals[1] = Transform.Identity;
        locals[1].TranslationX = 1f;

        ulong parent = batch.Entities[0];
        ulong child = batch.Entities[1];
        world.Apply(commands);

        commands.SetParent(child, parent);
        world.Apply(commands);

        Assert.True(world.RunBevyFrame());

        Dictionary<ulong, GlobalTransform> globals = ReadGlobals(world, global);

        Assert.Equal(10f, globals[parent].TranslationX);

        // The child's one unit is scaled by the parent's two, then offset by the parent's ten.
        Assert.Equal(12f, globals[child].TranslationX);

        // Scale reaches world space through the matrix's basis vectors rather than a field: the
        // x axis is two units long because the parent doubled it.
        Assert.Equal(2f, globals[child].AxisX.GetElement(0));
    }

    /// <summary>Detaching a child makes its world transform its own again.</summary>
    [Fact]
    public void ClearingAParentDetachesTheChild()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        var node = world.CreateArchetype(transform.Id, global.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 2);
        Span<Transform> locals = batch.GetSpan<Transform>(0);
        locals[0] = Transform.Identity;
        locals[0].TranslationX = 100f;
        locals[1] = Transform.Identity;
        locals[1].TranslationX = 1f;

        ulong parent = batch.Entities[0];
        ulong child = batch.Entities[1];
        world.Apply(commands);

        commands.SetParent(child, parent);
        world.Apply(commands);

        world.RunBevyFrame();
        Assert.Equal(101f, ReadGlobals(world, global)[child].TranslationX);

        commands.ClearParent(child);
        world.Apply(commands);
        world.RunBevyFrame();

        Assert.Equal(1f, ReadGlobals(world, global)[child].TranslationX);
    }

    /// <summary>
    /// A managed frame is the schedule followed by a Bevy frame, and that is what puts a C#
    /// system's writes in front of propagation.
    /// </summary>
    [Fact]
    public void ACSharpSystemsWritesReachPropagationInTheSameFrame()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        world.Spawn(4, transform.Id, global.Id);

        using var schedule = new Schedule(world);
        schedule.Add("Animate", [transform.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Transform local in chunk.GetSpan<Transform>(0))
                {
                    local = Transform.Identity;
                    local.TranslationY = 5f;
                }
            }
        });

        schedule.Run(Dt);
        world.RunBevyFrame();

        Assert.All(
            ReadGlobals(world, global).Values,
            g => Assert.Equal(5f, g.TranslationY));
    }

    /// <summary>
    /// A C# system's writes to an engine component keep reaching propagation after the first
    /// frame, which is the frame where change detection actually starts mattering.
    /// </summary>
    /// <remarks>
    /// On frame one everything is newly added and recomputed regardless, so a test that ran once
    /// would pass whether or not the writes were published through Bevy's change ticks. This one
    /// runs several frames, which is where a system without <c>markChanged</c> would quietly stop
    /// moving its entities.
    /// </remarks>
    [Fact]
    public void ACSharpWriteKeepsReachingPropagationAfterTheFirstFrame()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        world.Spawn(4, transform.Id, global.Id);

        using var schedule = new Schedule(world);
        schedule.Add("Slide", [transform.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Transform local in chunk.GetSpan<Transform>(0))
                {
                    local.RotationW = 1f;
                    local.ScaleX = local.ScaleY = local.ScaleZ = 1f;
                    local.TranslationX += 1f;
                }
            }
        });

        for (int frame = 0; frame < 5; frame++)
        {
            schedule.Run(Dt);
            world.RunBevyFrame();
        }

        Assert.All(ReadGlobals(world, global).Values, g => Assert.Equal(5f, g.TranslationX));
    }

    /// <summary>
    /// The generated registration helper has to reach the same conclusion as a hand-written one.
    /// </summary>
    /// <remarks>
    /// It did not. The helper took <c>bool markChanged = false</c> and passed it through, so every
    /// generated system writing an engine-owned component had its writes suppressed — the exact
    /// footgun the automatic decision was added to close, still open on the path most people would
    /// use. The symptom is the entity moving on frame one and never again.
    /// </remarks>
    [Fact]
    public void AGeneratedSystemWritingAnEngineComponentIsMarkedToo()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        world.Spawn(4, transform.Id, global.Id);

        using var schedule = new Schedule(world);
        AddGeneratedSlide(schedule, transform);

        for (int frame = 0; frame < 5; frame++)
        {
            schedule.Run(Dt);
            world.RunBevyFrame();
        }

        Assert.All(ReadGlobals(world, global).Values, g => Assert.Equal(5f, g.TranslationX));
    }

    /// <summary>
    /// The failure mode that automatic marking exists to prevent, pinned so it stays a deliberate
    /// choice rather than a surprise.
    /// </summary>
    /// <remarks>
    /// Turning <c>markChanged</c> off on a system that writes an engine component makes its writes
    /// invisible to change detection: the entity simply stops moving after the first frame, with
    /// nothing to indicate why. The engine decides this for the caller precisely because the
    /// symptom is so far from the cause.
    /// </remarks>
    [Fact]
    public void SuppressingChangeTicksMakesAWriteInvisibleToPropagation()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        world.Spawn(4, transform.Id, global.Id);

        using var schedule = new Schedule(world);
        schedule.Add("Slide", [transform.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Transform local in chunk.GetSpan<Transform>(0))
                {
                    local.RotationW = 1f;
                    local.ScaleX = local.ScaleY = local.ScaleZ = 1f;
                    local.TranslationX += 1f;
                }
            }
        }, markChanged: false);

        for (int frame = 0; frame < 5; frame++)
        {
            schedule.Run(Dt);
            world.RunBevyFrame();
        }

        // Only the first frame lands, because on that one the components were newly added and
        // recomputed regardless. Every later write is lost.
        Assert.All(ReadGlobals(world, global).Values, g => Assert.Equal(1f, g.TranslationX));
    }

    // -----------------------------------------------------------------------------------------
    // Resolving transforms inside the schedule, which is a different question
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// A C# system can read a world transform its neighbor just caused, without waiting for the
    /// frame's own propagation.
    /// </summary>
    /// <remarks>
    /// This is the one thing a <c>PostUpdate</c> pass cannot do, and the reason
    /// <see cref="EngineSystems.ResolveTransforms"/> exists. Nothing calls
    /// <see cref="World.RunBevyFrame"/> here: the values being read were computed inside the
    /// managed schedule.
    /// </remarks>
    [Fact]
    public void ResolvingInTheScheduleLetsALaterSystemReadWorldSpace()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        world.Spawn(4, transform.Id, global.Id);

        float seen = 0f;
        using var schedule = new Schedule(world);
        schedule.Add("Animate", [transform.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Transform local in chunk.GetSpan<Transform>(0))
                {
                    local = Transform.Identity;
                    local.TranslationX = 3f;
                }
            }
        });
        schedule.AddHosted(EngineSystems.ResolveTransforms);
        schedule.Add("Observe", [global.Read()], context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref readonly GlobalTransform g in chunk.GetReadOnlySpan<GlobalTransform>(0))
                {
                    seen = g.TranslationX;
                }
            }
        });

        schedule.Run(Dt);

        Assert.Equal(0, schedule.FailureCount);
        Assert.Equal(3f, seen);
    }

    /// <summary>
    /// A hosted system is a barrier: running it takes the world exclusively, which no access
    /// declaration can express, so nothing overlaps it even when nothing conflicts with it.
    /// </summary>
    [Fact]
    public void AHostedSystemIsABarrierEvenForSystemsItDoesNotConflictWith()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var health = world.RegisterComponent<Health>();
        world.Spawn(4, transform.Id, health.Id);

        using var schedule = new Schedule(world);
        schedule.Add("Regen", [health.Write()], static _ => { });
        schedule.AddHosted(EngineSystems.ResolveTransforms);
        schedule.Add("Decay", [health.Read()], static _ => { });

        schedule.Build();

        // Nothing in the access declarations forces three steps: Regen and Decay conflict on
        // Health, but neither touches a transform. The barrier is what makes the path three long.
        Assert.Equal(3, schedule.CriticalPathLength);
    }

    [Fact]
    public void AnUnknownHostedSystemIsRejected()
    {
        using var world = World.Create();
        using var schedule = new Schedule(world);

        AbyssException error = Assert.Throws<AbyssException>(() => schedule.AddHosted("Nope"));

        Assert.Equal(AbyssStatus.EngineSystemNotFound, error.Status);
    }

    [Fact]
    public void SetParentRejectsMismatchedSpans()
    {
        using var world = World.Create();
        var commands = world.CreateCommandBuffer();

        ulong[] children = [1, 2, 3];
        ulong[] parents = [1];

        Assert.Throws<ArgumentException>(() => commands.SetParent(children, parents));
    }

    /// <summary>
    /// Parenting to an entity that died earlier in the same buffer is skipped, not half-applied:
    /// the alternative is a child pointing at nothing.
    /// </summary>
    [Fact]
    public void ParentingToAnEntityThatDiedThisFrameIsSkipped()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var node = world.CreateArchetype(transform.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 2);
        batch.GetSpan<Transform>(0).Fill(Transform.Identity);
        ulong parent = batch.Entities[0];
        ulong child = batch.Entities[1];
        world.Apply(commands);

        commands.Despawn(parent);
        commands.SetParent(child, parent);
        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(1, outcome.Despawned);
        Assert.Equal(0, outcome.Added);
        Assert.Equal(1, world.EntityCount);
    }

    /// <summary>
    /// A transform written through an ad-hoc query still moves the entity.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Writing through a span bypasses Bevy's change ticks, and Bevy's propagation is driven by
    /// them — so a write nobody publishes is a transform nothing propagates. The entity stays
    /// exactly where it was, and there is no error anywhere to suggest why.
    /// </para>
    /// <para>
    /// The schedule publishes what its systems write; an ad-hoc query decides for itself, on the
    /// same rule and for the same reason.
    /// </para>
    /// </remarks>
    [Fact]
    public void ATransformWrittenThroughAnAdHocQueryPropagates()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        var node = world.CreateArchetype(transform.Id, global.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        Assert.True(world.RunBevyFrame());
        Assert.Equal(0f, ReadGlobals(world, global)[entity].TranslationX);

        // No schedule, no system: a bare query, resolved and written to, exactly as a tool or a
        // sample's camera control does it.
        using (var query = world.CreateQuery(transform.Write()))
        {
            using var chunks = query.Resolve();
            foreach (var chunk in chunks)
            {
                chunk.GetSpan<Transform>(0)[0].TranslationX = 7f;
            }
        }

        Assert.True(world.RunBevyFrame());
        Assert.Equal(7f, ReadGlobals(world, global)[entity].TranslationX);
    }

    /// <summary>
    /// A read-only query publishes nothing, because there is nothing to publish.
    /// </summary>
    /// <remarks>
    /// Marking is a pass over the change-tick arrays of every matched column, and a reader that
    /// paid for one would be paying for a guarantee it does not need. Reading world transforms is
    /// one of the most common things an editor does.
    /// </remarks>
    [Fact]
    public void AReadOnlyQueryOfAnEngineComponentPublishesNothing()
    {
        using var world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        var node = world.CreateArchetype(transform.Id, global.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        world.Apply(commands);
        Assert.True(world.RunBevyFrame());

        // Nothing to assert but that it is harmless: the observable behavior of publishing and
        // not publishing a read is identical, which is the point. What this pins is that reading
        // does not throw, and that the decision is made from the terms rather than from the call.
        for (int i = 0; i < 3; i++)
        {
            Assert.Single(ReadGlobals(world, global));
        }
    }

    private static Dictionary<ulong, GlobalTransform> ReadGlobals(
        World world,
        ComponentType<GlobalTransform> global)
    {
        using var query = world.CreateQuery(global.Read());
        using var chunks = query.Resolve();

        Dictionary<ulong, GlobalTransform> result = [];
        foreach (var chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<GlobalTransform> values = chunk.GetReadOnlySpan<GlobalTransform>(0);

            for (int i = 0; i < entities.Length; i++)
            {
                result[entities[i]] = values[i];
            }
        }

        return result;
    }

    /// <summary>A mirror that has lost a field, standing in for one that drifted from Rust.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct WrongSizedTransform
    {
        public float TranslationX;
        public float TranslationY;
        public float TranslationZ;
    }

    /// <summary>
    /// A mirror of Bevy's <c>Transform</c> written in the order its Rust source declares the
    /// fields — the same size, the same alignment, and wrong about every one of them.
    /// </summary>
    /// <remarks>
    /// The three leading floats push the quaternion to byte 16, so this lands at 48 bytes aligned
    /// to 16 exactly as the real mirror does. It exists to be rejected.
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    private struct DeclarationOrderTransform
    {
#pragma warning disable CS0649 // Never assigned: only the layout matters.
        public float TranslationX;
        public float TranslationY;
        public float TranslationZ;
        public Vector128<float> Rotation;
        public float ScaleX;
        public float ScaleY;
        public float ScaleZ;
#pragma warning restore CS0649
    }
}
