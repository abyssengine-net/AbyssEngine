using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// Switching an entity off with <c>SetActive</c>: it and everything under it leave every query,
/// and come back with it, except what was switched off itself.
/// </summary>
/// <remarks>
/// Bevy's <c>Disabled</c> is the switch, and on its own it switches off only the one entity. The
/// engine keeps <c>DisabledByParent</c> on what is under it; see <c>abyss_core::active</c>.
/// </remarks>
public sealed class ActiveTests
{
    /// <summary>
    /// A parent switched off takes its child with it, the child's own switch stays on, and a C#
    /// query no longer sees either of them.
    /// </summary>
    [Fact]
    public void SwitchingAParentOffTakesItsChildOutOfEveryQuery()
    {
        using World world = World.Create();
        (ulong parent, ulong child) = Family(world);
        Spawned(world);

        using Query query = world.CreateQuery(world.Transform().Read());
        Assert.Equal(3, query.Resolve().EntityCount);

        Assert.True(world.SetActive(parent, false));

        Assert.False(world.IsActiveSelf(parent));
        Assert.True(world.IsActiveSelf(child), "the child was not switched off itself");
        Assert.False(world.IsActiveInHierarchy(child));
        Assert.Equal(1, query.Resolve().EntityCount);

        Assert.False(world.SetActive(parent, false), "already off");
        Assert.True(world.SetActive(parent, true));

        Assert.True(world.IsActiveInHierarchy(child));
        Assert.Equal(3, query.Resolve().EntityCount);
    }

    /// <summary>
    /// A child switched off itself stays off when its parent comes back -
    /// <see cref="World.IsActiveSelf"/> against <see cref="World.IsActiveInHierarchy"/>.
    /// </summary>
    [Fact]
    public void AChildSwitchedOffItselfStaysOffWhenItsParentComesBack()
    {
        using World world = World.Create();
        (ulong parent, ulong child) = Family(world);

        world.SetActive(child, false);
        world.SetActive(parent, false);
        world.SetActive(parent, true);

        Assert.True(world.IsActiveInHierarchy(parent));
        Assert.False(world.IsActiveSelf(child));
        Assert.False(world.IsActiveInHierarchy(child));
    }

    /// <summary>A component taken off is gone, and taking it off again says there was nothing.</summary>
    [Fact]
    public void AComponentTakenOffIsGone()
    {
        using World world = World.Create();
        ulong entity = Spawned(world);
        ComponentId marker = world.LayoutOf("NotShadowCaster").Id;

        Assert.True(world.AddComponent(entity, marker));
        Assert.True(world.RemoveComponent(entity, marker));
        Assert.DoesNotContain(marker, world.ComponentsOf(entity));
        Assert.False(world.RemoveComponent(entity, marker));
    }

    /// <summary>
    /// A scene keeps what was switched off, and not what followed from it: the file names the
    /// switch, and the load works out the rest again.
    /// </summary>
    [Fact]
    public void ASceneKeepsTheSwitchAndWorksOutTheRest()
    {
        string json;

        using (World source = World.Create())
        {
            (ulong parent, ulong child) = Family(source);
            source.SetActive(parent, false);

            SceneCapture captured = SceneFile.Capture(source, [parent, child]);
            json = SceneJson.ToJson(captured.Document);
        }

        Assert.Contains("\"Disabled\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("DisabledByParent", json, StringComparison.Ordinal);

        using World target = World.Create();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json));

        Assert.False(target.IsActiveSelf(load.Entities[0]));
        Assert.True(target.IsActiveSelf(load.Entities[1]));
        Assert.False(target.IsActiveInHierarchy(load.Entities[1]));
    }

    /// <summary>A parent and one child, both with transforms.</summary>
    private static (ulong Parent, ulong Child) Family(World world)
    {
        ulong parent = Spawned(world);
        ulong child = Spawned(world);

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.SetParent(child, parent);
        world.Apply(commands);
        return (parent, child);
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
