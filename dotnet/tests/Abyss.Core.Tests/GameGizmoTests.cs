using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// What a game's Rust draws with Bevy's gizmos, read across the boundary for the editor, and what the
/// editor says it has picked.
/// </summary>
public sealed class GameGizmoTests
{
    /// <summary>The row is as big as the engine's, its fields where the engine writes them.</summary>
    [Fact]
    public void TheRowIsTheEnginesSize()
    {
        Assert.Equal(60, Unsafe.SizeOf<GizmoSegment>());

        GizmoSegment[] segment =
        [
            new() { From = new(1, 2, 3), To = new(4, 5, 6), FromColor = new(7, 8, 9, 10), ToColor = new(11, 12, 13, 14), Width = 15 },
        ];
        Assert.Equal(Enumerable.Range(1, 15).Select(at => (float)at), MemoryMarshal.Cast<GizmoSegment, float>(segment).ToArray());
    }

    /// <summary>
    /// Bevy's own gizmos draw an entity's box when it carries Bevy's <c>ShowAabbGizmo</c>, which the
    /// engine's Bevy has: twelve lines, its edges, read as the engine kept them, in one color; and
    /// none when it no longer carries it.
    /// </summary>
    [Fact]
    public void WhatBevysGizmosDrewIsRead()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        GizmoSegment[]? buffer = null;
        Assert.Equal(0, world.GameGizmos(ref buffer));

        ulong boxed = Boxed(world, center: new Vector3(1f, 2f, 3f), half: new Vector3(0.5f, 1f, 2f));
        world.RunBevyFrame();
        world.RunBevyFrame();

        int count = world.GameGizmos(ref buffer);
        Assert.Equal(12, count);
        GizmoSegment[] lines = buffer![..count];

        var corners = lines.SelectMany(line => new[] { line.From, line.To }).Distinct().ToArray();
        Assert.Equal(8, corners.Length);
        Assert.All(corners, corner => Assert.Equal(new Vector3(0.5f, 1f, 2f), Vector3.Abs(corner - new Vector3(1f, 2f, 3f))));
        Assert.Single(lines.Select(line => line.FromColor).Distinct());
        Assert.All(lines, line => Assert.Equal(2f, line.Width));

        Assert.True(world.RemoveComponent(boxed, world.ComponentByName("ShowAabbGizmo")!.Value));
        world.RunBevyFrame();
        Assert.Equal(0, world.GameGizmos(ref buffer));
    }

    /// <summary>
    /// What the editor picks is said, and given back as the world holds it: what is in it, each once,
    /// in order; bits that are no entity's are refused, and somewhere too short to give it back is
    /// refused before anything crosses.
    /// </summary>
    [Fact]
    public void WhatIsPickedIsSaid()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        ulong entity = Spawned(world);
        ulong other = Spawned(world);
        ulong gone = Spawned(world);
        CommandBuffer despawn = world.CreateCommandBuffer();
        despawn.Despawn(gone);
        world.Apply(despawn);

        var kept = new ulong[4];
        Assert.Equal(2, world.Select([entity, gone, other, entity], kept));
        Assert.Equal([entity, other], kept[..2]);
        Assert.Equal(0, world.Select([], []));

        AbyssException refused = Assert.Throws<AbyssException>(() => world.Select([entity, 0UL], kept));
        Assert.Equal(AbyssStatus.MalformedEntityId, refused.Status);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Select([entity, other], new ulong[1]));
    }

    /// <summary>
    /// What the world was last told is picked is what its C# systems read: what is in the world, each
    /// once, in order, and nothing before anything is said or after nothing is; what was read before
    /// stays as it was read; and a refusal leaves it as it was.
    /// </summary>
    [Fact]
    public void WhatIsPickedIsReadBySystems()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        ulong entity = Spawned(world);
        ulong other = Spawned(world);
        ulong gone = Spawned(world);
        CommandBuffer despawn = world.CreateCommandBuffer();
        despawn.Despawn(gone);
        world.Apply(despawn);

        Assert.True(world.Selection.IsEmpty);
        Assert.Equal(0, world.Selection.Count);

        world.Select([other, gone, entity, other], new ulong[4]);
        Assert.Equal([other, entity], world.Selection.Selected.ToArray());
        Assert.Equal(2, world.Selection.Count);
        Assert.False(world.Selection.IsEmpty);
        Assert.True(world.Selection.IsSelected(entity));
        Assert.False(world.Selection.IsSelected(gone));

        using var schedule = new Schedule(world);
        ulong[]? read = null;
        bool? readsEntity = null;
        schedule.Add("Reading", [world.Transform().Read()], context =>
        {
            read = context.Selection.Selected.ToArray();
            readsEntity = context.Selection.IsSelected(entity);
        });
        schedule.Run(0.1f);
        Assert.Equal([other, entity], read!);
        Assert.True(readsEntity);

        ReadOnlySpan<ulong> before = world.Selection.Selected;
        world.Select([entity], new ulong[1]);
        Assert.Equal([other, entity], before.ToArray());
        Assert.False(world.Selection.IsSelected(other));

        Assert.Throws<AbyssException>(() => world.Select([0UL], new ulong[1]));
        Assert.Equal([entity], world.Selection.Selected.ToArray());

        world.Select([], []);
        Assert.True(world.Selection.IsEmpty);
        Assert.False(world.Selection.IsSelected(entity));
        schedule.Run(0.1f);
        Assert.Empty(read!);
    }

    /// <summary>
    /// An entity with Bevy's box for what it draws, seen, and asking for its box to be drawn: what a
    /// renderer would have worked out for a mesh, written by hand in a world with no renderer.
    /// </summary>
    private static ulong Boxed(World world, Vector3 center, Vector3 half)
    {
        ulong entity = Spawned(world);

        // Its ViewVisibility it has already, as every entity with a transform has a visibility.
        foreach (string component in new[] { "Aabb", "ShowAabbGizmo" })
        {
            Assert.True(world.AddComponent(entity, world.ComponentByName(component)!.Value), component);
        }

        ComponentLayout box = world.LayoutOf("Aabb");
        foreach ((string name, float value) in new[] { ("center.x", center.X), ("center.y", center.Y), ("center.z", center.Z), ("half_extents.x", half.X), ("half_extents.y", half.Y), ("half_extents.z", half.Z) })
        {
            world.WriteComponent(entity, box.Id, box[name].Offset, BitConverter.GetBytes(value));
        }

        ComponentLayout seen = world.LayoutOf("ViewVisibility");
        world.WriteComponent(entity, seen.Id, seen.Fields[0].Offset, [1]);
        return entity;
    }

    /// <summary>An entity with a transform and nothing else.</summary>
    private static ulong Spawned(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }
}
