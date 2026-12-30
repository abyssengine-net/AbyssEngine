using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Looking at a world: what is in it, what each entity carries, and what is inside a component.
/// </summary>
/// <remarks>
/// This boundary is shaped for a person rather than a frame. Everything else crosses in bulk to avoid
/// an FFI call per entity; an inspector asks about one entity, a few components and a few dozen
/// fields once a frame, with questions no query answers (what is this called, where are its fields).
/// The last few tests matter most: a component's bytes come back, a field is decoded at the engine's
/// offset rather than one C# assumed, an edit reaches the world and propagates, and a component the
/// engine cannot vouch for is refused rather than corrupted.
/// </remarks>
public sealed class InspectionTests
{
    private static (World World, ComponentType<Transform> Transform, ulong Entity) WithOneEntity()
    {
        World world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        var node = world.CreateArchetype(transform.Id, global.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        return (world, transform, entity);
    }

    /// <summary>The row that carries an entity list is the size the ABI names.</summary>
    /// <remarks>
    /// Forty bytes: an opaque id, the parent's opaque id, the index and generation the engine
    /// unpacks - because Bevy promises no structure for the bits and an editor unpacking them
    /// itself would be guessing - the flags that say what kind of entity it is, the archetype that
    /// says what it carries, where it comes among its siblings, and which scene it is in. The
    /// archetype fit in what used to be tail padding; the order did not, nor did the scene, and the
    /// last four bytes are padding again.
    /// </remarks>
    [Fact]
    public unsafe void AnEntityRowIsTheSizeTheAbiNames()
    {
        Assert.Equal(48, sizeof(EntityRow));
        Assert.Equal(16, (int)Marshal.OffsetOf<EntityRow>(nameof(EntityRow.Scene)));
        Assert.Equal(40, (int)Marshal.OffsetOf<EntityRow>(nameof(EntityRow.Order)));
    }

    /// <summary>A row says who its parent is and what kind of entity it is.</summary>
    /// <remarks>
    /// Both travel in the call that listed the entity rather than in calls of their own, because a
    /// panel drawing a tree wants them for every row and asking per entity would put a crossing on
    /// each. The kinds are the engine's answer from upstream's own markers, not a guess made here:
    /// a world has resource-backing entities in it before a game spawns anything.
    /// </remarks>
    [Fact]
    public void ARowCarriesItsParentAndItsKind()
    {
        (World world, _, ulong entity) = WithOneEntity();
        using (world)
        {
            var page = new EntityRow[512];
            int written = world.Entities(0, page, out _);
            EntityRow[] rows = page[..written].ToArray();

            EntityRow mine = Assert.Single(rows, row => row.Id == entity);
            Assert.Equal(0uL, mine.Parent);
            Assert.Equal(EntityKind.Ordinary, mine.Flags);

            // A bare world is mostly bookkeeping, which is the whole reason the flag exists.
            Assert.Contains(rows, row => row.Flags.HasFlag(EntityKind.Engine));
        }
    }

    [Fact]
    public void TheWorldsEntitiesCanBePaged()
    {
        (World world, _, ulong entity) = WithOneEntity();
        using (world)
        {
            // A page smaller than the engine's own entities, which a bare world has dozens of: the one
            // spawned comes on a later page, each page beginning where the last ended.
            var page = new EntityRow[16];
            var rows = new List<EntityRow>();
            int total;
            do
            {
                int written = world.Entities(rows.Count, page, out total);
                Assert.True(written >= 1);
                rows.AddRange(page[..written].ToArray());
            }
            while (rows.Count < total);

            Assert.Equal(total, rows.Count);
            Assert.Equal(total, rows.Select(row => row.Id).Distinct().Count());
            Assert.Contains(rows, row => row.Id == entity);

            // Asking with an empty buffer is how a caller sizes its own.
            Assert.Equal(0, world.Entities(0, [], out int again));
            Assert.Equal(total, again);
        }
    }

    /// <summary>
    /// Entity indices are reported rather than unpacked from the id.
    /// </summary>
    /// <remarks>
    /// Bevy documents that the bits of an entity id have no guaranteed structure. They happen to
    /// be index-then-generation today; an editor that took the low half would work until it did
    /// not, and the failure would be a list of labels that no longer matched their rows.
    /// </remarks>
    [Fact]
    public void AnEntityReportsItsIndexRatherThanHidingItInItsBits()
    {
        (World world, _, _) = WithOneEntity();
        using (world)
        {
            var page = new EntityRow[16];
            int written = world.Entities(0, page, out _);

            Assert.True(written > 0);
            for (int i = 1; i < written; i++)
            {
                Assert.True(page[i].Index > page[i - 1].Index, "the page is ordered by index");
            }
        }
    }

    [Fact]
    public void AnEntityReportsTheComponentsItCarries()
    {
        (World world, ComponentType<Transform> transform, ulong entity) = WithOneEntity();
        using (world)
        {
            ComponentId[] components = world.ComponentsOf(entity);

            Assert.Contains(transform.Id, components);
            Assert.All(components, component => Assert.NotEmpty(world.NameOf(component)));
        }
    }

    /// <summary>A row names what its entity carries, and one question per archetype answers it.</summary>
    /// <remarks>
    /// <b>The second assertion is the point.</b> The number is free - it sits in what used to be
    /// the row's padding - and it is only worth carrying because asking the archetype gives the
    /// same answer as asking the entity. That is what turns "what does every row in this list
    /// carry" from a crossing per entity into a crossing per archetype.
    /// </remarks>
    [Fact]
    public void ARowNamesWhatItsEntityCarries()
    {
        (World world, ComponentType<Transform> transform, ulong entity) = WithOneEntity();
        using (world)
        {
            // A second entity carrying exactly what the first does.
            var commands = world.CreateCommandBuffer();
            var batch = commands.Spawn(world.CreateArchetype(transform.Id, world.GlobalTransform().Id), 1);
            batch.GetSpan<Transform>(0)[0] = Transform.Identity;
            ulong twin = batch.Entities[0];
            world.Apply(commands);

            var page = new EntityRow[512];
            int written = world.Entities(0, page, out _);
            EntityRow[] rows = page[..written].ToArray();

            EntityRow mine = Assert.Single(rows, row => row.Id == entity);
            EntityRow other = Assert.Single(rows, row => row.Id == twin);

            Assert.Equal(mine.Archetype, other.Archetype);
            Assert.Equal(world.ComponentsOf(entity), world.ArchetypeComponents(mine.Archetype));

            // A world's resources carry other things, so they are somewhere else.
            Assert.Contains(rows, row => row.Archetype != mine.Archetype);
        }
    }

    /// <summary>A number no archetype has is refused rather than answered with nothing.</summary>
    /// <remarks>
    /// "Carries nothing" is a real answer - the empty archetype exists in every world - so an
    /// unknown number returning it would be a wrong answer that looks like a right one.
    /// </remarks>
    [Fact]
    public void AnArchetypeNobodyBuiltIsRefused()
    {
        using World world = World.Create();

        AbyssException error = Assert.Throws<AbyssException>(
            () => world.ArchetypeComponents(uint.MaxValue));

        Assert.Equal(AbyssStatus.ArchetypeNotFound, error.Status);
        Assert.Empty(world.ArchetypeComponents(0));
    }

    /// <summary>
    /// Components know what they are called, which is a Bevy feature rather than a given.
    /// </summary>
    /// <remarks>
    /// Without <c>bevy_ecs</c>'s <c>debug</c> feature every component is named
    /// <c>&lt;Enable the debug feature to see the name&gt;</c> - not an error, just an inspector
    /// full of identical rows. Pinning the name here makes a dropped feature a test failure.
    /// </remarks>
    [Fact]
    public void ComponentsKnowWhatTheyAreCalled()
    {
        using World world = World.Create();
        var transform = world.Transform();

        Assert.Equal("Transform", world.NameOf(transform.Id));
        Assert.Equal("GlobalTransform", world.NameOf(world.GlobalTransform().Id));

        var declared = world.RegisterComponent<Velocity>();
        Assert.Equal(nameof(Velocity), world.NameOf(declared.Id));
    }

    [Fact]
    public void AComponentReportsItsSizeAndWhetherItExists()
    {
        using World world = World.Create();
        var transform = world.Transform();

        Assert.Equal(48, world.SizeOf(transform.Id));
        Assert.Null(world.SizeOf(new ComponentId(9_999_999)));
    }

    /// <summary>
    /// A component found on an entity can be described without knowing its name first.
    /// </summary>
    /// <remarks>
    /// The whole reason the by-id lookup exists: an inspector finds an id on an entity, not a name
    /// in its source. What comes back for <c>Transform</c> is the table the engine recovered by
    /// reflection - including the fact that <c>translation</c> is not at offset zero.
    /// </remarks>
    [Fact]
    public void AComponentCanBeDescribedByIdRatherThanByName()
    {
        using World world = World.Create();
        var transform = world.Transform();

        ComponentLayout? layout = world.LayoutOf(transform.Id);

        Assert.NotNull(layout);
        Assert.True(layout.Has("translation.x"));
        Assert.NotEqual(0, layout["translation.x"].Offset);
        Assert.Equal(FieldKind.F32, layout["translation.x"].Kind);
    }

    /// <summary>
    /// A component the engine cannot describe reports nothing rather than failing.
    /// </summary>
    /// <remarks>
    /// Most of what an entity carries is in this state, and an inspector listing it with "not
    /// described" beside it is right - one that refused to list it would be hiding what is on the
    /// entity.
    /// </remarks>
    [Fact]
    public void AComponentTheEngineCannotDescribeReportsNothing()
    {
        using World world = World.Create();
        var declared = world.RegisterComponent<Velocity>();

        Assert.Null(world.LayoutOf(declared.Id));
        Assert.Equal(8, world.SizeOf(declared.Id));
    }

    /// <summary>
    /// A component's bytes come back, and a field decodes at the offset the engine gave.
    /// </summary>
    [Fact]
    public void AComponentReadsBackAndItsFieldsDecodeWhereTheEngineSaidTheyAre()
    {
        (World world, ComponentType<Transform> transform, ulong entity) = WithOneEntity();
        using (world)
        {
            ComponentLayout layout = world.LayoutOf(transform.Id)!;
            ComponentField x = layout["translation.x"];

            var bytes = new byte[layout.Size];
            int read = world.ReadComponent(entity, transform.Id, bytes);

            Assert.Equal(layout.Size, read);
            Assert.Equal(0f, BitConverter.ToSingle(bytes, x.Offset));

            // And the scale the identity transform was spawned with, which is a different field
            // entirely and would read as 0 if the offsets were being guessed.
            Assert.Equal(1f, BitConverter.ToSingle(bytes, layout["scale.x"].Offset));
        }
    }

    /// <summary>
    /// A field written through the inspection path reaches the world and propagates.
    /// </summary>
    /// <remarks>
    /// Propagation is the half that matters. Bevy's is driven by change ticks, so a write that did
    /// not publish one would move nothing and say nothing - the same failure that made the
    /// sample's camera refuse to move. Going through Bevy's own accessor makes it automatic.
    /// </remarks>
    [Fact]
    public void AWrittenFieldReachesTheWorldAndPropagates()
    {
        (World world, ComponentType<Transform> transform, ulong entity) = WithOneEntity();
        using (world)
        {
            var global = world.GlobalTransform();
            ComponentField x = world.LayoutOf(transform.Id)!["translation.x"];

            Assert.True(world.RunBevyFrame());
            Assert.Equal(0f, WorldPositionX(world, global, entity));

            world.WriteComponent(entity, transform.Id, x.Offset, BitConverter.GetBytes(6.25f));

            Assert.True(world.RunBevyFrame());
            Assert.Equal(6.25f, WorldPositionX(world, global, entity));
        }
    }

    /// <summary>
    /// A component the engine will not vouch for cannot be written a byte at a time, and an entity
    /// in one it describes is read, never written: a parent's <c>ChildOf</c>, whose <c>0</c> is the
    /// parent as C# knows it, is refused a write over it and no system can ask to write it.
    /// </summary>
    /// <remarks>
    /// The rule is narrower than "has no destructor", deliberately: an <c>Entity</c> is a
    /// niche-optimized integer, so not every bit pattern is a valid value even though nothing
    /// needs dropping. Writing over one from a text box is undefined behavior with a user
    /// interface in front of it.
    /// </remarks>
    [Fact]
    public void AComponentTheEngineCannotVouchForIsNotWritable()
    {
        using World world = World.Create();
        var transform = world.Transform();
        var global = world.GlobalTransform();
        var node = world.CreateArchetype(transform.Id, global.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 2);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        batch.GetSpan<Transform>(0)[1] = Transform.Identity;
        ulong parent = batch.Entities[0];
        ulong child = batch.Entities[1];
        world.Apply(commands);

        // Parenting is what puts a component holding an `Entity` on the child - and an entity id
        // is a niche-optimized integer, so not every bit pattern in it is a valid value.
        commands.SetParent(child, parent);
        world.Apply(commands);

        ComponentLayout childOf = world.LayoutOf("ChildOf")!;
        ComponentField parentField = Assert.Single(childOf.Fields);
        Assert.Equal(("0", 0, FieldKind.Entity, 1), (parentField.Name, parentField.Offset, parentField.Kind, parentField.Count));

        AbyssException error = Assert.Throws<AbyssException>(
            () => world.WriteComponent(child, childOf.Id, 0, new byte[8]));
        Assert.Equal(AbyssStatus.ComponentNotWritable, error.Status);
        Assert.Throws<InvalidOperationException>(() => childOf.Write());
        Assert.Throws<InvalidOperationException>(() => FieldKind.Entity.Encode(FieldValue.Whole(parent), new byte[8]));
        Assert.Equal(FieldValue.Whole(parent), FieldKind.Entity.Roundtrip(FieldValue.Whole(parent)));

        // Reading it is still fine, and it is the parent, as C# knows it.
        var bytes = new byte[childOf.Size];
        Assert.Equal(bytes.Length, world.ReadComponent(child, childOf.Id, bytes));
        Assert.Equal(parent, FieldKind.Entity.Decode(bytes).ToUInt64());
        Assert.Equal(parent, world.ParentOf(child));
    }

    /// <summary>
    /// A system reads each entity's parent from <c>ChildOf</c>, a row at a time, as the number C#
    /// knows the parent by, through a read view of the field, a view to write it refused whatever the
    /// column was asked for, or as the column's eight bytes; an entity with no parent is not among them.
    /// </summary>
    [Fact]
    public void ASystemReadsEachEntitysParent()
    {
        using World world = World.Create();
        var transform = world.Transform();
        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(world.CreateArchetype(transform.Id), 3);
        ulong root = batch.Entities[0];
        ulong child = batch.Entities[1];
        ulong grandchild = batch.Entities[2];
        world.Apply(commands);
        commands.SetParent(child, root);
        commands.SetParent(grandchild, child);
        world.Apply(commands);

        ComponentLayout childOf = world.LayoutOf("ChildOf")!;
        ComponentField parentOf = childOf["0"];
        var viewed = new Dictionary<ulong, ulong>();
        var spanned = new Dictionary<ulong, ulong>();
        using var schedule = new Schedule(world);
        schedule.Add("Parents", [childOf.Read()], context =>
        {
            foreach (Chunk chunk in context.Chunks)
            {
                ReadOnlyFieldView<ulong> parents = chunk.GetReadOnlyFieldView<ulong>(0, parentOf);
                ReadOnlySpan<ulong> bits = chunk.GetReadOnlySpan<ulong>(0);
                for (int row = 0; row < chunk.Entities.Length; row++)
                {
                    viewed[chunk.Entities[row]] = parents[row];
                    spanned[chunk.Entities[row]] = bits[row];
                }
            }
        });
        schedule.Run(0f);

        var expected = new Dictionary<ulong, ulong> { [child] = root, [grandchild] = child };
        Assert.Equal(expected, viewed);
        Assert.Equal(expected, spanned);

        // Asked for to write past Write(), which refuses, a parent is still only read.
        using var held = world.CreateQuery(new QueryTerm(childOf.Id, ComponentAccess.Write, sizeof(ulong)));
        int rows = 0;
        foreach (Chunk chunk in held.Resolve())
        {
            InvalidOperationException? refused = null;
            try
            {
                chunk.GetFieldView<ulong>(0, parentOf);
            }
            catch (InvalidOperationException error)
            {
                refused = error;
            }

            Assert.NotNull(refused);
            Assert.Contains("names an entity", refused.Message);
            rows += chunk.GetReadOnlyFieldView<ulong>(0, parentOf).Length;
        }

        Assert.Equal(2, rows);
    }

    /// <summary>
    /// A component C# declared is plain data by contract, so all of it can be written.
    /// </summary>
    [Fact]
    public void ADeclaredComponentIsWritableThroughout()
    {
        using World world = World.Create();
        var velocity = world.RegisterComponent<Velocity>();
        var node = world.CreateArchetype(velocity.Id);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(node, 1);
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        world.WriteComponent(entity, velocity.Id, 0, BitConverter.GetBytes(3.5f));
        world.WriteComponent(entity, velocity.Id, 4, BitConverter.GetBytes(-1.25f));

        var bytes = new byte[8];
        world.ReadComponent(entity, velocity.Id, bytes);

        Assert.Equal(3.5f, BitConverter.ToSingle(bytes, 0));
        Assert.Equal(-1.25f, BitConverter.ToSingle(bytes, 4));
    }

    /// <summary>
    /// A write into a described component's padding is refused.
    /// </summary>
    /// <remarks>
    /// <c>Transform</c> is 48 bytes and its fields account for 40 of them; the other eight are
    /// tail padding the compiler chose. Writing there is not writing a field, so the engine says
    /// no rather than letting a caller scribble on something it was never told about.
    /// </remarks>
    [Fact]
    public void AWriteIntoADescribedComponentsPaddingIsRefused()
    {
        (World world, ComponentType<Transform> transform, ulong entity) = WithOneEntity();
        using (world)
        {
            ComponentLayout layout = world.LayoutOf(transform.Id)!;

            AbyssException error = Assert.Throws<AbyssException>(
                () => world.WriteComponent(entity, transform.Id, layout.Size - 4, new byte[4]));

            Assert.Equal(AbyssStatus.ComponentNotWritable, error.Status);
        }
    }

    /// <summary>An entity that is gone is an error rather than an empty answer, which names the native function that refused.</summary>
    [Fact]
    public void AMissingEntityIsReported()
    {
        (World world, ComponentType<Transform> transform, ulong entity) = WithOneEntity();
        using (world)
        {
            var commands = world.CreateCommandBuffer();
            commands.Despawn([entity]);
            world.Apply(commands);

            AbyssException error = Assert.Throws<AbyssException>(() => world.ComponentsOf(entity));
            Assert.Equal(AbyssStatus.EntityNotFound, error.Status);
            Assert.StartsWith("abyss_entity_components failed with status", error.Message, StringComparison.Ordinal);

            error = Assert.Throws<AbyssException>(
                () => world.ReadComponent(entity, transform.Id, new byte[48]));
            Assert.Equal(AbyssStatus.EntityNotFound, error.Status);
        }
    }

    private static float WorldPositionX(World world, ComponentType<GlobalTransform> global, ulong entity)
    {
        using var query = world.CreateQuery(global.Read());
        using var chunks = query.Resolve();

        foreach (var chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<GlobalTransform> values = chunk.GetReadOnlySpan<GlobalTransform>(0);

            for (int i = 0; i < entities.Length; i++)
            {
                if (entities[i] == entity)
                {
                    return values[i].Translation.GetElement(0);
                }
            }
        }

        throw new InvalidOperationException("the entity has no world transform");
    }

    /// <summary>A component the game declares, standing in for anything a mirror already covers.</summary>
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Velocity
    {
        public float X;
        public float Y;
    }
}
