using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// What the editor's move, rotate and scale handles read of what is picked, and write back, across
/// the boundary: every field of a row where the engine wrote it, and a transform written at once.
/// </summary>
public sealed class HandlePlacementTests
{
    /// <summary>The rows are as big as the engine's.</summary>
    [Fact]
    public void TheRowsAreTheEnginesSize()
    {
        Assert.Equal(224, Unsafe.SizeOf<HandlePlacement>());
        Assert.Equal(48, Unsafe.SizeOf<Placed>());
        Assert.Equal(48, Unsafe.SizeOf<Affine>());
    }

    /// <summary>
    /// A picked entity is placed as it is: its own transform, where it is in the world, the world's
    /// own axes for the parent it does not have, and the box round the triangle it draws.
    /// </summary>
    [Fact]
    public void APickedEntityIsPlacedAsItIs()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        ulong entity = Spawned(world, Transform.Identity with { TranslationX = 2f, ScaleX = 2f, ScaleY = 2f, ScaleZ = 2f });
        Draw(world, entity);
        world.RunBevyFrame();

        HandlePlacement row = Assert.Single(world.Placements([entity]));

        Assert.Equal(entity, row.Entity);
        Assert.False(row.UnderPicked);
        Assert.Equal(new Vector3(2f, 0f, 0f), row.Translation);
        Assert.Equal(Quaternion.Identity, row.Rotation);
        Assert.Equal(new Vector3(2f), row.Scale);
        Assert.Equal(new Affine(new Vector3(2f, 0f, 0f), new Vector3(0f, 2f, 0f), new Vector3(0f, 0f, 2f), new Vector3(2f, 0f, 0f)), row.World);
        Assert.Equal(Affine.Identity, row.Parent);

        // The triangle from the origin to one along X and one up Y, twice as big and two along.
        Assert.True(row.Bounded);
        Assert.Equal(new Vector3(2f, 0f, 0f), row.Low);
        Assert.Equal(new Vector3(4f, 2f, 0f), row.High);

        // And in its own space, as it draws itself: no sprite.
        Assert.True(row.DrawsItself);
        Assert.Equal(new Vector3(0.5f, 0.5f, 0f), row.OwnCenter);
        Assert.Equal(new Vector3(0.5f, 0.5f, 0f), row.OwnHalf);
        Assert.Equal(PlacedSprite.None, row.Sprite);
        Assert.Equal((Vector2.Zero, Vector2.Zero), (row.Anchor, row.SpriteSize));
    }

    /// <summary>
    /// A child picked with its parent is under something picked, and is placed from where its
    /// parent is; the parent's box takes in what the child draws; and what is not there is not placed.
    /// </summary>
    [Fact]
    public void AChildPickedWithItsParentIsUnderIt()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        ulong parent = Spawned(world, Transform.Identity with { TranslationY = 3f });
        ulong child = Spawned(world, Transform.Identity with { TranslationX = 1f });
        world.Place(child, parent, 0, keepWorld: false);
        Draw(world, child);
        world.RunBevyFrame();

        HandlePlacement[] rows = world.Placements([child, parent, 0xDEAD_BEEF_0000_0001]);

        Assert.Equal([child, parent], rows.Select(row => row.Entity));
        Assert.True(rows[0].UnderPicked);
        Assert.False(rows[1].UnderPicked);
        Assert.Equal(new Vector3(0f, 3f, 0f), rows[0].Parent.Translation);
        Assert.Equal(new Vector3(1f, 3f, 0f), rows[0].World.Translation);

        Assert.True(rows[1].Bounded);
        Assert.Equal(new Vector3(1f, 3f, 0f), rows[1].Low);
        Assert.Equal(new Vector3(2f, 4f, 0f), rows[1].High);
    }

    /// <summary>
    /// A transform written is the entity's at once, and where it and what is under it are in the
    /// world is worked out at once too, before a frame has run.
    /// </summary>
    [Fact]
    public void ATransformWrittenMovesWhatIsUnderItAtOnce()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        ulong parent = Spawned(world, Transform.Identity);
        ulong child = Spawned(world, Transform.Identity with { TranslationX = 1f });
        world.Place(child, parent, 0, keepWorld: false);
        world.RunBevyFrame();

        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        world.SetTransforms([new Placed(parent, new Vector3(5f, 0f, 0f), turned, new Vector3(2f))]);

        Transform written = world.ReadTransform(parent)!.Value;
        Assert.Equal((5f, 0f, 0f), (written.TranslationX, written.TranslationY, written.TranslationZ));
        Assert.Equal((turned.Y, turned.W), (written.RotationY, written.RotationW));
        Assert.Equal(2f, written.ScaleX);

        // A quarter turn about the vertical takes the child's +X to -Z, twice as far.
        GlobalTransform under = Global(world, child);
        Assert.True(MathF.Abs(under.TranslationX - 5f) < 1e-5f, $"{under.TranslationX}");
        Assert.True(MathF.Abs(under.TranslationZ + 2f) < 1e-5f, $"{under.TranslationZ}");
    }

    /// <summary>Nothing is written when one transform cannot be: one that is not numbers, or one of an entity that is not there.</summary>
    [Fact]
    public void NothingIsWrittenWhenOneCannotBe()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        ulong entity = Spawned(world, Transform.Identity);
        world.RunBevyFrame();

        var moved = new Placed(entity, new Vector3(1f, 0f, 0f), Quaternion.Identity, Vector3.One);

        AbyssException unnumbered = Assert.Throws<AbyssException>(
            () => world.SetTransforms([moved, moved with { Translation = new Vector3(float.NaN, 0f, 0f) }]));
        Assert.Equal(AbyssStatus.InvalidPlacement, unnumbered.Status);

        AbyssException gone = Assert.Throws<AbyssException>(
            () => world.SetTransforms([moved, moved with { Entity = 0xDEAD_BEEF_0000_0001 }]));
        Assert.Equal(AbyssStatus.EntityNotFound, gone.Status);

        Assert.Equal(0f, world.ReadTransform(entity)!.Value.TranslationX);
    }

    private static ulong Spawned(World world, Transform transform)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = transform;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    /// <summary>Gives an entity a triangle to draw: from its origin to one along its X and one up its Y.</summary>
    private static void Draw(World world, ulong entity)
    {
        MeshId mesh = world.CreateMesh(new MeshData
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Indices = [0, 1, 2],
        });

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.SetMesh(entity, mesh, world.CreateMaterial(MaterialSpec.Default));
        world.Apply(commands);
    }

    private static GlobalTransform Global(World world, ulong entity)
    {
        var read = default(GlobalTransform);
        world.ReadComponent(entity, world.GlobalTransform().Id, MemoryMarshal.AsBytes(new Span<GlobalTransform>(ref read)));
        return read;
    }
}
