namespace Abyss.Core.Tests;

/// <summary>
/// Whether an entity is drawn, set with <c>SetVisibility</c>: Bevy's <c>Visibility</c> given to an
/// entity that has none, set Hidden, Visible or Inherited, and taken off; and what above an entity
/// hides it.
/// </summary>
public sealed class VisibilityTests
{
    /// <summary>
    /// An entity with a transform has a Visibility, Inherited, from the start; set again to what it
    /// is, nothing changes; set to null, it is taken off, and it has none to say until it is given
    /// one again as it is set. Hidden is not switched off.
    /// </summary>
    [Fact]
    public void AnEntityIsGivenItsVisibilityAsItIsSet()
    {
        using World world = World.Create();
        ulong entity = Spawned(world);
        Assert.Equal(EntityVisibility.Inherited, world.VisibilityOf(entity));
        Assert.False(world.SetVisibility(entity, EntityVisibility.Inherited), "as it is");

        Assert.True(world.SetVisibility(entity, null));
        Assert.Null(world.VisibilityOf(entity));

        Assert.True(world.SetVisibility(entity, EntityVisibility.Hidden));
        Assert.Equal(EntityVisibility.Hidden, world.VisibilityOf(entity));
        Assert.True(world.IsActiveSelf(entity), "hidden, not switched off");
        Assert.False(world.SetVisibility(entity, EntityVisibility.Hidden), "as it is");

        Assert.True(world.SetVisibility(entity, EntityVisibility.Visible));
        Assert.Equal(EntityVisibility.Visible, world.VisibilityOf(entity));
        Assert.True(world.SetVisibility(entity, EntityVisibility.Inherited));
        Assert.Equal(EntityVisibility.Inherited, world.VisibilityOf(entity));

        Assert.True(world.SetVisibility(entity, null));
        Assert.Null(world.VisibilityOf(entity));
        Assert.False(world.SetVisibility(entity, null), "none to take off");
    }

    /// <summary>
    /// What hides an entity is the nearest above it set Hidden, past those with no Visibility or set
    /// Inherited, unless one set Visible comes first; whatever the entity itself is set to.
    /// </summary>
    [Fact]
    public void WhatHidesAnEntityIsTheNearestAboveItSetHidden()
    {
        using World world = World.Create();
        ulong top = Spawned(world);
        ulong middle = Spawned(world);
        ulong entity = Spawned(world);
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.SetParent(middle, top);
        commands.SetParent(entity, middle);
        world.Apply(commands);

        Assert.Null(world.HiddenBy(entity));
        world.SetVisibility(top, EntityVisibility.Hidden);
        Assert.Equal(top, world.HiddenBy(entity));
        Assert.Equal(top, world.HiddenBy(middle));
        Assert.Null(world.HiddenBy(top)); // Nothing above it.

        world.SetVisibility(middle, EntityVisibility.Inherited);
        Assert.Equal(top, world.HiddenBy(entity));
        world.SetVisibility(middle, EntityVisibility.Hidden);
        Assert.Equal(middle, world.HiddenBy(entity));
        world.SetVisibility(middle, EntityVisibility.Visible);
        Assert.Null(world.HiddenBy(entity));

        world.SetVisibility(entity, EntityVisibility.Hidden);
        world.SetVisibility(middle, null);
        Assert.Equal(top, world.HiddenBy(entity)); // Whatever it is set to itself.
    }

    /// <summary>One entity carrying a transform.</summary>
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
