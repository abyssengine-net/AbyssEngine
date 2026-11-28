namespace Abyss.Core.Tests;

/// <summary>
/// What can be put on an entity, and taking components off in a way that can be put back - the
/// engine's half of the inspector's Add Component and Remove Component.
/// </summary>
public sealed class AddableComponentTests
{
    /// <summary>
    /// The list has Bevy's components with the crate each comes from and a game's own, and not
    /// what Bevy works out for itself.
    /// </summary>
    [Fact]
    public void WhatCanBeAddedIsListedWithWhereItComesFrom()
    {
        using World world = World.Create();
        world.RegisterComponent<Position>();

        IReadOnlyList<AddableComponent> addable = world.AddableComponents();

        Assert.Contains(new AddableComponent("DirectionalLight", "bevy_light"), addable);
        Assert.Contains(addable, component => component.Name == "Position" && component.Module == "game");
        Assert.DoesNotContain(addable, component => component.Name == "GlobalTransform");
        Assert.All(addable, component => Assert.NotNull(world.ComponentByName(component.Name)));
    }

    /// <summary>
    /// A light taken off comes back with what it was set to, and comes back again after being
    /// taken a second time - an undo, a redo, and an undo.
    /// </summary>
    [Fact]
    public void AComponentTakenOffComesBackAsItWas()
    {
        using World world = World.Create();
        ulong entity = Spawned(world);
        ComponentLayout light = world.LayoutOf("DirectionalLight");

        Assert.True(world.AddComponent(entity, light.Id));
        world.WriteComponent(entity, light.Id, light["illuminance"].Offset, BitConverter.GetBytes(1234f));

        for (int round = 0; round < 2; round++)
        {
            Assert.Equal(1, world.TakeComponents(entity, [light.Id], token: 11));
            Assert.DoesNotContain(light.Id, world.ComponentsOf(entity));

            Assert.Equal(1, world.PutBackComponents(entity, token: 11));
            var bytes = new byte[light.Size];
            world.ReadComponent(entity, light.Id, bytes);
            Assert.Equal(1234f, BitConverter.ToSingle(bytes, light["illuminance"].Offset));
        }

        Assert.Equal(0, world.PutBackComponents(entity, token: 12));
    }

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
