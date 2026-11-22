using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A scene is an entity: made with a name and a file, spawned into or not, moved into and out of,
/// renamed as it is saved, and unloaded with everything in it.
/// </summary>
public sealed class SceneTests
{
    private static ulong[] Spawn(World world, int count, SceneId scene = default)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), count, scene);
        batch.GetSpan<Transform>(0).Fill(Transform.Identity);
        ulong[] made = batch.Entities.ToArray();
        world.Apply(commands);
        return made;
    }

    /// <summary>A scene is called what it is called, knows its file, and is listed in the order it was made.</summary>
    [Fact]
    public void ASceneHasANameAFileAndAPlaceAmongTheScenes()
    {
        using World world = World.Create();

        SceneId orbit = world.CreateScene("orbit", "scenes/orbit.scene");
        SceneId untitled = world.CreateScene();

        Assert.Equal([orbit, untitled], world.Scenes());
        Assert.Equal(("orbit", "scenes/orbit.scene"), (world.SceneName(orbit), world.ScenePath(orbit)));
        Assert.Equal(("Untitled", string.Empty), (world.SceneName(untitled), world.ScenePath(untitled)));
        Assert.Empty(world.EntitiesIn(orbit));

        world.SceneSavedAs(untitled, "moons", "scenes/moons.scene");
        Assert.Equal(("moons", "scenes/moons.scene"), (world.SceneName(untitled), world.ScenePath(untitled)));
    }

    /// <summary>
    /// What is spawned with no scene is in none; what is spawned into one is in it from the frame it
    /// appears, and so is a child put under it.
    /// </summary>
    [Fact]
    public void WhatIsSpawnedIsInTheSceneItWasSpawnedIntoOrInNone()
    {
        using World world = World.Create();
        SceneId scene = world.CreateScene("orbit", string.Empty);

        ulong[] loose = Spawn(world, 1);
        ulong[] placed = Spawn(world, 2, scene);
        ulong[] child = Spawn(world, 1);

        CommandBuffer parenting = world.CreateCommandBuffer();
        parenting.SetParent(child[0], placed[0]);
        world.Apply(parenting);

        Assert.Equal(SceneId.None, world.SceneOf(loose[0]));
        Assert.Equal(scene, world.SceneOf(placed[1]));
        Assert.Equal(scene, world.SceneOf(child[0]));
        Assert.Equal(new[] { placed[0], placed[1], child[0] }.Order(), world.EntitiesIn(scene).Order());
    }

    /// <summary>
    /// An entity with no parent moves into a scene and out of every one, taking what is under it;
    /// a child is skipped, since it is in its parent's.
    /// </summary>
    [Fact]
    public void ARootMovesBetweenScenesAndAChildStaysWithItsParent()
    {
        using World world = World.Create();
        SceneId orbit = world.CreateScene("orbit", string.Empty);
        SceneId moons = world.CreateScene("moons", string.Empty);
        ulong[] made = Spawn(world, 2);
        (ulong root, ulong child) = (made[0], made[1]);

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.SetParent(child, root);
        commands.MoveToScene(root, orbit);
        world.Apply(commands);
        Assert.Equal((orbit, orbit), (world.SceneOf(root), world.SceneOf(child)));

        commands = world.CreateCommandBuffer();
        commands.MoveToScene(child, moons);
        world.Apply(commands);
        Assert.Equal(orbit, world.SceneOf(child));

        commands = world.CreateCommandBuffer();
        commands.LeaveScene(root);
        world.Apply(commands);
        Assert.Equal((SceneId.None, SceneId.None), (world.SceneOf(root), world.SceneOf(child)));
        Assert.Empty(world.EntitiesIn(orbit));
    }

    /// <summary>A system that did not say it puts entities in scenes cannot record it; one that did, can.</summary>
    [Fact]
    public void PuttingSomethingInASceneIsDeclared()
    {
        using World world = World.Create();
        SceneId scene = world.CreateScene("orbit", string.Empty);
        ComponentType<Transform> transform = world.Transform();
        Archetype node = world.CreateArchetype(transform.Id);
        Spawn(world, 1);

        InvalidOperationException? refused = null;
        ulong made = 0;
        using var schedule = new Schedule(world);
        schedule.Add(
            "Undeclared",
            [transform.Read()],
            context =>
            {
                try
                {
                    context.Commands.Spawn(node, 1, scene);
                }
                catch (InvalidOperationException error)
                {
                    refused = error;
                }
            },
            structural: StructuralAccess.Using(node));
        schedule.Add(
            "Declared",
            [transform.Read()],
            context => made = context.Commands.Spawn(node, 1, scene).Entities[0],
            structural: StructuralAccess.Using(node).AndSetScene);

        schedule.Run(1f / 60f);

        Assert.NotNull(refused);
        Assert.Contains("AndSetScene", refused.Message);
        Assert.Equal(scene, world.SceneOf(made));
    }

    /// <summary>
    /// Unloading a scene despawns it and everything in it, children too, and nothing else; then it
    /// is no scene to ask about.
    /// </summary>
    [Fact]
    public void UnloadingASceneTakesWhatIsInItAndNothingElse()
    {
        using World world = World.Create();
        SceneId orbit = world.CreateScene("orbit", string.Empty);
        SceneId moons = world.CreateScene("moons", string.Empty);
        ulong[] inOrbit = Spawn(world, 3, orbit);
        ulong[] inMoons = Spawn(world, 1, moons);
        ulong[] loose = Spawn(world, 1);

        CommandBuffer parenting = world.CreateCommandBuffer();
        parenting.SetParent(inOrbit[1], inOrbit[0]);
        world.Apply(parenting);

        Assert.Equal(3, world.UnloadScene(orbit));
        Assert.Equal([moons], world.Scenes());
        Assert.All(inOrbit, gone => Assert.Throws<AbyssException>(() => world.ComponentsOf(gone)));
        Assert.Equal(moons, world.SceneOf(inMoons[0]));
        Assert.Equal(SceneId.None, world.SceneOf(loose[0]));
        Assert.Equal(3, world.EntityCount); // moons, its moon, and the one in none

        AbyssException gone = Assert.Throws<AbyssException>(() => world.EntitiesIn(orbit));
        Assert.Equal(AbyssStatus.NotAScene, gone.Status);
        Assert.Equal(AbyssStatus.NotAScene, Assert.Throws<AbyssException>(() => world.UnloadScene(new SceneId(loose[0]))).Status);
    }

    /// <summary>The rows the hierarchy reads say each entity's scene, and a scene's own row says it is one.</summary>
    [Fact]
    public void EachRowSaysItsSceneAndASceneSaysItIsOne()
    {
        using World world = World.Create();
        SceneId scene = world.CreateScene("orbit", string.Empty);
        ulong placed = Spawn(world, 1, scene)[0];
        ulong loose = Spawn(world, 1)[0];

        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int written = world.Entities(0, rows, out _);
        EntityRow Row(ulong entity) => rows[..written].Single(row => row.Id == entity);

        Assert.Equal(scene, Row(placed).Scene);
        Assert.Equal(SceneId.None, Row(loose).Scene);
        Assert.Equal(EntityKind.Scene, Row(scene.Value).Flags & EntityKind.Scene);
        Assert.Equal(EntityKind.Ordinary, Row(placed).Flags);
    }

    /// <summary>
    /// A scene opened from a file is called what the file is called, and knows it; a file this
    /// build cannot apply leaves no empty scene behind; and one read alone, then built, is the same,
    /// a file refused at the reading, before anything is built.
    /// </summary>
    [Fact]
    public void ASceneOpenedFromAFileIsCalledWhatTheFileIs()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"abyss-scene-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);

        try
        {
            string path = Path.Combine(folder, "orbit.scene");
            File.WriteAllText(path, """{ "abyssScene": 14, "entities": [ { "name": "Main Camera", "transform": {} } ] }""");
            string future = Path.Combine(folder, "future.scene");
            File.WriteAllText(future, """{ "abyssScene": 999, "entities": [] }""");

            using World world = World.Create();
            SceneLoad loaded = SceneFile.Open(world, path);

            Assert.Equal(("orbit", path), (world.SceneName(loaded.Scene), world.ScenePath(loaded.Scene)));
            Assert.Single(world.EntitiesIn(loaded.Scene));

            Assert.Throws<SceneFormatException>(() => SceneFile.Open(world, future));
            Assert.Equal([loaded.Scene], world.Scenes());

            // Read alone, then built: the same, and a file refused is refused before anything is built.
            Assert.Throws<SceneFormatException>(() => SceneFile.Read(future));
            SceneDocument read = SceneFile.Read(path);
            SceneLoad built = SceneFile.Open(world, read, path, AssetDatabase.Empty, PrefabSource.None);
            Assert.Equal(("orbit", path), (world.SceneName(built.Scene), world.ScenePath(built.Scene)));
            Assert.Single(world.EntitiesIn(built.Scene));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A scene is called what its file is called, with its extension off; a file with no name, Untitled.</summary>
    [Theory]
    [InlineData("scenes/orbit.scene", "orbit")]
    [InlineData("/games/Orbit.SCENE", "Orbit")]
    [InlineData("prefabs/lamp.prefab", "lamp")]
    [InlineData(".scene", "Untitled")]
    public void ASceneIsCalledWhatItsFileIsCalled(string path, string name) =>
        Assert.Equal(name, SceneFile.NameOf(path));
}
