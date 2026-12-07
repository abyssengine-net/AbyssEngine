using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A scene loaded while a game plays: told back at once, read off the frame, built a slice at a
/// time with nothing of it seen until all of it is there, shown at once or a few entities at a time -
/// or held until the game lets it be - and unloaded hidden at once and despawned over frames, or
/// only despawned over frames.
/// </summary>
public sealed class SceneLoaderTests : IDisposable
{
    private readonly string _assets =
        Path.Combine(Path.GetTempPath(), $"abyss-loader-{Guid.NewGuid():N}");

    public SceneLoaderTests() => Directory.CreateDirectory(Path.Combine(_assets, "scenes"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_assets, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A world reading from this test's assets, with the component its scenes carry.</summary>
    private World Target()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_assets) });
        Thrust.Register(world);
        return world;
    }

    /// <summary>
    /// Writes <c>scenes/{name}.scene</c>: <paramref name="count"/> entities that thrust, the first
    /// <paramref name="off"/> of them switched off.
    /// </summary>
    private void Write(string name, int count, int off = 0)
    {
        using World source = World.Create();
        ComponentType<Transform> transform = source.Transform();
        ComponentType<Thrust> thrust = Thrust.Register(source);

        CommandBuffer commands = source.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(source.CreateArchetype(transform.Id, thrust.Id), count);
        Span<Transform> transforms = batch.GetSpan<Transform>(0);
        Span<Thrust> thrusts = batch.GetSpan<Thrust>(1);
        for (int i = 0; i < count; i++)
        {
            transforms[i] = Transform.Identity;
            transforms[i].TranslationX = i;
            thrusts[i] = new Thrust { Speed = i + 1, Enabled = true };
        }

        ulong[] entities = batch.Entities.ToArray();
        source.Apply(commands);

        foreach (ulong entity in entities.AsSpan(0, off))
        {
            source.SetActive(entity, false);
        }

        SceneFile.Save(source, entities, Path.Combine(_assets, "scenes", $"{name}.scene"));
    }

    /// <summary>How many entities that thrust a game's system would see.</summary>
    private static int Seen(World world)
    {
        using Query query = world.CreateQuery(world.Component<Thrust>().Read());
        return query.Resolve().EntityCount;
    }

    /// <summary>Steps the loader until the scene is in <paramref name="wanted"/>, waiting for its file as a frame would.</summary>
    /// <returns>How many steps it took.</returns>
    private static int Until(World world, SceneId scene, SceneState wanted, Action? each = null)
    {
        // By the clock rather than a count of steps: the scene's file is read on the engine's IO
        // threads, which take longer while every other test runs beside them.
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        for (int step = 1; DateTime.UtcNow < deadline; step++)
        {
            world.SceneLoader.Step();
            each?.Invoke();

            if (world.SceneLoader.StateOf(scene) == wanted)
            {
                return step;
            }

            Thread.Sleep(0);
        }

        Assert.Fail($"the scene never came to {wanted}: it is {world.SceneLoader.StateOf(scene)}");
        return 0;
    }

    /// <summary>
    /// A scene is told back as it is asked for, before any of it is read; built a slice at a time,
    /// nothing of it is seen until all of it is there, and its progress only goes up; then all of it
    /// is seen at once.
    /// </summary>
    [Fact]
    public void NothingOfASceneIsSeenUntilAllOfItIs()
    {
        Write("level", 300);
        using World world = Target();
        world.SceneLoader.Budget = TimeSpan.Zero;

        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        Assert.NotEqual(SceneId.None, level);
        Assert.Equal(SceneState.Loading, world.SceneLoader.StateOf(level));
        Assert.Equal(0f, world.SceneLoader.ProgressOf(level));

        var progress = new List<float>();
        int steps = Until(world, level, SceneState.Active, () =>
        {
            if (world.SceneLoader.StateOf(level) == SceneState.Loading)
            {
                Assert.Equal(0, Seen(world));
                progress.Add(world.SceneLoader.ProgressOf(level));
            }
        });

        Assert.True(steps > 300, $"a piece a step, and it took {steps}");
        Assert.Equal(progress.Order(), progress);
        Assert.All(progress, far => Assert.True(far < 1f, "not all of it until it is shown"));
        Assert.True(progress[^1] > 0.9f);
        Assert.Equal(300, Seen(world));
        Assert.Equal(300, world.EntitiesIn(level).Length);
        Assert.False(world.IsSceneLoading(level));
        Assert.Equal(1f, world.SceneLoader.ProgressOf(level));
        Assert.Equal("level", world.SceneName(level));
        Assert.Equal("scenes/level.scene", world.ScenePath(level));
    }

    /// <summary>
    /// A step with nothing to load or unload makes no garbage - with no scene, with scenes shown, and with
    /// prefabs asked for - as it runs every frame of a game and of the editor; nor does asking where a scene is.
    /// </summary>
    [Fact]
    public void AStepWithNothingToDoMakesNoGarbage()
    {
        Write("level", 3);
        Write("hills", 2);
        using World world = Target();
        Assert.Equal(0, Garbage(world));

        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        SceneId hills = world.SceneLoader.Load("scenes/hills.scene", SceneMode.Additive);
        Until(world, level, SceneState.Active);
        Until(world, hills, SceneState.Active);
        Assert.Equal(0, Garbage(world));

        // A prefab asked for keeps the prefab loads stepping every frame after, loaded or not.
        world.LoadPrefab("prefabs/none.prefab");
        Assert.Equal(0, Garbage(world));

        static long Garbage(World world)
        {
            for (int step = 0; step < 20; step++)
            {
                world.SceneLoader.Step();
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int step = 0; step < 200; step++)
            {
                world.SceneLoader.Step();
                _ = world.SceneLoader.StateOf(new SceneId(12345));
                _ = world.SceneLoader.ProgressOf(new SceneId(12345));
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    /// <summary>
    /// A scene shown is placed: Bevy's frames ran while it loaded and passed over everything in it, and
    /// the frame after it is shown puts each entity where its parent says.
    /// </summary>
    [Fact]
    public void ASceneShownIsPlacedByTheNextFrame()
    {
        File.WriteAllText(Path.Combine(_assets, "scenes", "family.scene"), """
            {
              "abyssScene": 1,
              "entities": [
                { "name": "Parent", "transform": { "translation.y": 2 } },
                { "name": "Child", "parent": 0, "transform": { "translation.x": 1 } }
              ]
            }
            """);
        using World world = Target();
        world.SceneLoader.Budget = TimeSpan.Zero;

        SceneId family = world.SceneLoader.Load("scenes/family.scene", SceneMode.Additive);
        Until(world, family, SceneState.Active, () => Assert.True(world.RunBevyFrame()));
        Assert.True(world.RunBevyFrame());

        ulong child = world.EntitiesIn(family).Single(entity => world.EntityName(entity) == "Child");
        using Query query = world.CreateQuery(world.GlobalTransform().Read());
        using ChunkCollection chunks = query.Resolve();
        GlobalTransform placed = default;
        foreach (Chunk chunk in chunks)
        {
            int at = chunk.Entities.IndexOf(child);
            if (at >= 0)
            {
                placed = chunk.GetReadOnlySpan<GlobalTransform>(0)[at];
            }
        }

        Assert.Equal((1f, 2f), (placed.TranslationX, placed.TranslationY));
    }

    /// <summary>
    /// Writes <c>scenes/{name}.scene</c>: an environment with <paramref name="rocks"/> rocks under it
    /// and a moss under each rock - the moss another kind of entity, which a load spawns after every
    /// rock, so that the order the scene is spawned in is not its file's.
    /// </summary>
    private void WriteEnvironment(string name, int rocks)
    {
        using World source = World.Create();
        ComponentType<Transform> transform = source.Transform();
        ComponentType<Thrust> thrust = Thrust.Register(source);

        CommandBuffer commands = source.CreateCommandBuffer();
        SpawnBatch plain = commands.Spawn(source.CreateArchetype(transform.Id), rocks + 1);
        SpawnBatch moss = commands.Spawn(source.CreateArchetype(transform.Id, thrust.Id), rocks);
        plain.GetSpan<Transform>(0).Fill(Transform.Identity);
        moss.GetSpan<Transform>(0).Fill(Transform.Identity);
        ulong[] plains = plain.Entities.ToArray();
        ulong[] mosses = moss.Entities.ToArray();

        for (int rock = 0; rock < rocks; rock++)
        {
            commands.SetParent(plains[rock + 1], plains[0]);
            commands.SetParent(mosses[rock], plains[rock + 1]);
        }

        source.Apply(commands);

        source.SetEntityName(plains[0], "Environment");
        for (int rock = 0; rock < rocks; rock++)
        {
            source.SetEntityName(plains[rock + 1], $"Rock {rock}");
            source.SetEntityName(mosses[rock], $"Moss {rock}");
        }

        ulong[] all = [.. plains, .. mosses];
        source.SortAsHierarchy(all);
        SceneFile.Save(source, all, Path.Combine(_assets, "scenes", $"{name}.scene"));
    }

    /// <summary>Every entity with a transform a game's system would see.</summary>
    private static HashSet<ulong> Placed(World world)
    {
        using Query query = world.CreateQuery(world.Transform().Read());
        using ChunkCollection chunks = query.Resolve();
        var seen = new HashSet<ulong>();
        foreach (Chunk chunk in chunks)
        {
            foreach (ulong entity in chunk.Entities)
            {
                seen.Add(entity);
            }
        }

        return seen;
    }

    /// <summary>
    /// A scene shown gradually comes in <see cref="SceneLoader.ShownAtOnce"/> entities a step at a
    /// budget of zero, after a step that takes its list - one big tree too, a few of its branches at
    /// a time - in the order its file has it rather than the order it was spawned in, and never a
    /// child before its parent; it is loading until all of it is shown, its progress going up all the
    /// way to all of it.
    /// </summary>
    [Fact]
    public void AGradualSceneComesInAFewEntitiesAtATime()
    {
        WriteEnvironment("forest", 100);
        using World world = Target();
        world.SceneLoader.Budget = TimeSpan.Zero;

        SceneId forest = world.SceneLoader.Load("scenes/forest.scene", SceneMode.Additive, pace: ScenePace.Gradual);
        var counts = new List<int>();
        var progress = new List<float>();
        string[]? first = null;

        Until(world, forest, SceneState.Active, () =>
        {
            HashSet<ulong> seen = Placed(world);
            Assert.All(seen, entity => Assert.True(
                world.ParentOf(entity) is not { } parent || seen.Contains(parent),
                "a child is never seen before its parent"));

            if (world.SceneLoader.StateOf(forest) == SceneState.Loading)
            {
                counts.Add(seen.Count);
                progress.Add(world.SceneLoader.ProgressOf(forest));
                if (seen.Count > 0)
                {
                    first ??= [.. seen.Select(entity => world.EntityName(entity)!).Order(StringComparer.Ordinal)];
                }
            }
        });

        int[] partly = [.. counts.Where(count => count is > 0 and < 201).Distinct()];
        Assert.Equal([64, 128, 192], partly);
        string[] inFileOrder =
        [
            "Environment",
            .. Enumerable.Range(0, 32).Select(rock => $"Rock {rock}"),
            .. Enumerable.Range(0, 31).Select(rock => $"Moss {rock}"),
        ];
        Assert.Equal(inFileOrder.Order(StringComparer.Ordinal), first);

        Assert.Equal(progress.Order(), progress);
        float firstPiece = progress[counts.FindIndex(count => count > 0)];
        Assert.True(progress[^1] > firstPiece, "the pieces shown count toward it");
        Assert.True(progress[^1] > 0.9f);
        Assert.Equal(201, Placed(world).Count);
        Assert.False(world.IsSceneLoading(forest));
    }

    /// <summary>
    /// A single scene shown gradually unloads the others only once all of it is shown, and at its
    /// own pace: nothing of them hidden, despawned from the step after.
    /// </summary>
    [Fact]
    public void AGradualSingleSceneUnloadsTheOthersGraduallyOnceAllOfItIsShown()
    {
        Write("first", 4);
        WriteEnvironment("forest", 10);
        using World world = Target();

        SceneId first = world.SceneLoader.Load("scenes/first.scene", SceneMode.Additive);
        Until(world, first, SceneState.Active);

        world.SceneLoader.Budget = TimeSpan.Zero;
        SceneId forest = world.SceneLoader.Load("scenes/forest.scene", pace: ScenePace.Gradual);
        Until(world, forest, SceneState.Active, () =>
        {
            if (world.SceneLoader.StateOf(forest) == SceneState.Loading)
            {
                Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(first));
            }
        });

        Assert.Equal(SceneState.Unloading, world.SceneLoader.StateOf(first));
        Assert.Equal(14, Seen(world)); // the first's four, not hidden, and the forest's ten mosses

        Until(world, first, SceneState.None);
        Assert.Equal(10, Seen(world));
        Assert.Equal(21, Placed(world).Count);
    }

    /// <summary>
    /// A scene held to be shown gradually waits, ready and a little short of all of it, and once let
    /// go comes in a piece at a time, after the step that takes its list.
    /// </summary>
    [Fact]
    public void AHeldGradualSceneComesInOnceLetGo()
    {
        WriteEnvironment("forest", 40);
        using World world = Target();

        SceneId forest = world.SceneLoader.Load("scenes/forest.scene", SceneMode.Additive, hold: true, pace: ScenePace.Gradual);
        Until(world, forest, SceneState.Ready);
        Assert.InRange(world.SceneLoader.ProgressOf(forest), 0.5f, 0.999f);
        Assert.Empty(Placed(world));

        world.SceneLoader.Budget = TimeSpan.Zero;
        world.SceneLoader.Activate(forest);
        world.SceneLoader.Step();
        Assert.Equal(SceneState.Loading, world.SceneLoader.StateOf(forest));
        Assert.Empty(Placed(world));

        world.SceneLoader.Step();
        Assert.Equal(SceneState.Loading, world.SceneLoader.StateOf(forest));
        Assert.Equal(64, Placed(world).Count);

        Assert.Equal(1, Until(world, forest, SceneState.Active));
        Assert.Equal(81, Placed(world).Count);
        Assert.Equal(1f, world.SceneLoader.ProgressOf(forest));
    }

    /// <summary>
    /// A scene unloaded gradually is never hidden: it is despawned
    /// <see cref="SceneLoader.DespawnedAtOnce"/> a step at a budget of zero, everything under an
    /// entity before it - so no despawn takes a branch with it - what is left seen until it goes; and
    /// asked again at once, it keeps the pace it was asked first.
    /// </summary>
    [Fact]
    public void AGradualUnloadHidesNothingAndDespawnsFromTheLeaves()
    {
        WriteEnvironment("forest", 100);
        using World world = Target();
        SceneId forest = world.SceneLoader.Load("scenes/forest.scene", SceneMode.Additive);
        Until(world, forest, SceneState.Active);
        Assert.Equal(201, Placed(world).Count);

        world.SceneLoader.Budget = TimeSpan.Zero;
        world.SceneLoader.Unload(forest, ScenePace.Gradual);
        world.SceneLoader.Unload(forest);

        var counts = new List<int>();
        string[]? left = null;
        Until(world, forest, SceneState.None, () =>
        {
            HashSet<ulong> seen = Placed(world);
            Assert.All(seen, entity => Assert.True(
                world.ParentOf(entity) is not { } parent || seen.Contains(parent),
                "nothing is left under something gone"));
            counts.Add(seen.Count);
            left ??= [.. seen.Select(entity => world.EntityName(entity)!).Order(StringComparer.Ordinal)];
        });

        Assert.Equal([137, 73, 9, 0, 0], counts); // and the scene itself, last, a step of its own
        string[] firstInTheFile =
        [
            "Environment",
            .. Enumerable.Range(0, 68).Select(rock => $"Rock {rock}"),
            .. Enumerable.Range(0, 68).Select(rock => $"Moss {rock}"),
        ];
        Assert.Equal(firstInTheFile.Order(StringComparer.Ordinal), left);
        Assert.DoesNotContain(forest, world.Scenes());
    }

    /// <summary>
    /// What a build's fill asks for - a parent, a mesh - lands every
    /// <see cref="SceneFile.SpawnedAtOnce"/> entities, inside the budget, rather than all of a step's
    /// at its end: watched after every piece of a step that is never told to stop.
    /// </summary>
    [Fact]
    public void ABuildPutsWhatItFillsInPlaceAsItGoes()
    {
        WriteEnvironment("forest", 100);
        using World world = Target();
        SceneId forest = world.CreateScene("forest", string.Empty);
        var building = new SceneFile.Building(world, Read("forest"), forest, AssetDatabase.Empty, PrefabSource.None);
        var parented = new HashSet<int>();

        Assert.True(building.Step(() =>
        {
            parented.Add(world.EntitiesIn(forest).Count(entity => world.ParentOf(entity) is not null));
            return false;
        }));

        // The environment first, with no parent, and then sixty-four at a time.
        Assert.Equal([0, 63, 127, 191], parented.Order());
        Assert.Equal(200, world.EntitiesIn(forest).Count(entity => world.ParentOf(entity) is not null));
    }

    /// <summary>
    /// A build counts its pieces right from its first on: the count stays the same until it is done,
    /// and the last is the one left, so its progress goes up evenly and is all of it only when done.
    /// </summary>
    [Fact]
    public void ABuildCountsItsPiecesRight()
    {
        WriteEnvironment("forest", 100);
        using World world = Target();
        SceneId forest = world.CreateScene("forest", string.Empty);
        var building = new SceneFile.Building(world, Read("forest"), forest, AssetDatabase.Empty, PrefabSource.None);
        var counted = new List<(int Done, int Pieces)>();

        while (!building.Step(static () => true))
        {
            counted.Add((building.Done, building.Pieces));
        }

        Assert.Single(counted.Select(each => each.Pieces).Distinct());
        Assert.Equal(counted[^1].Pieces - 1, counted[^1].Done);
        Assert.Equal(counted[^1].Pieces, building.Done);
    }

    /// <summary>Reads <c>scenes/{name}.scene</c> as a load does.</summary>
    private SceneDocument Read(string name)
    {
        using FileStream file = File.OpenRead(Path.Combine(_assets, "scenes", $"{name}.scene"));
        return SceneJson.Read(file);
    }

    /// <summary>A gradual scene is shown as many pieces a step as the budget allows: all of a small one in one.</summary>
    [Fact]
    public void AGradualSceneIsShownAsFastAsTheBudgetAllows()
    {
        WriteEnvironment("forest", 40);
        using World world = Target();
        SceneId forest = world.SceneLoader.Load("scenes/forest.scene", SceneMode.Additive, hold: true, pace: ScenePace.Gradual);
        Until(world, forest, SceneState.Ready);

        world.SceneLoader.Budget = TimeSpan.FromSeconds(10);
        world.SceneLoader.Activate(forest);
        world.SceneLoader.Step();

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(forest));
        Assert.Equal(81, Placed(world).Count);
    }

    /// <summary>A gradual unload waits for the budget, as building does: two take turns, the first asked first.</summary>
    [Fact]
    public void GradualUnloadsWaitForTheBudget()
    {
        Write("east", 100);
        Write("west", 100);
        using World world = Target();
        SceneId east = world.SceneLoader.Load("scenes/east.scene", SceneMode.Additive);
        SceneId west = world.SceneLoader.Load("scenes/west.scene", SceneMode.Additive);
        Until(world, west, SceneState.Active);
        Until(world, east, SceneState.Active);

        world.SceneLoader.Budget = TimeSpan.Zero;
        world.SceneLoader.Unload(east, ScenePace.Gradual);
        world.SceneLoader.Unload(west, ScenePace.Gradual);
        world.SceneLoader.Step();

        Assert.Equal(200 - SceneLoader.DespawnedAtOnce, Seen(world));
        Assert.Equal(100, world.EntitiesIn(west).Length);
    }

    /// <summary>A gradual scene taken away some other way before it is shown is forgotten, and nothing of it is seen.</summary>
    [Fact]
    public void AGradualSceneTakenAwayBeforeItIsShownIsForgotten()
    {
        WriteEnvironment("forest", 10);
        using World world = Target();
        SceneId forest = world.SceneLoader.Load("scenes/forest.scene", SceneMode.Additive, hold: true, pace: ScenePace.Gradual);
        Until(world, forest, SceneState.Ready);

        world.UnloadScene(forest);
        world.SceneLoader.Activate(forest);
        world.SceneLoader.Step();

        Assert.False(world.SceneLoader.IsBusy);
        Assert.Equal(SceneState.None, world.SceneLoader.StateOf(forest));
        Assert.Empty(Placed(world));
    }

    /// <summary>What the scene switched off itself stays off when it is shown: only the loader's marker comes off.</summary>
    [Fact]
    public void WhatTheSceneSwitchedOffStaysOff()
    {
        Write("level", 5, off: 2);
        using World world = Target();

        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        Until(world, level, SceneState.Active);

        Assert.Equal(3, Seen(world));
        Assert.Equal(2, world.EntitiesIn(level).Count(entity => !world.IsActiveSelf(entity)));
    }

    /// <summary>A scene held is built and waits, ready and unseen, until the game lets it be shown.</summary>
    [Fact]
    public void AHeldSceneWaitsUntilItIsLetGo()
    {
        Write("level", 10);
        using World world = Target();

        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive, hold: true);
        Until(world, level, SceneState.Ready);

        for (int step = 0; step < 5; step++)
        {
            world.SceneLoader.Step();
        }

        Assert.Equal(SceneState.Ready, world.SceneLoader.StateOf(level));
        Assert.Equal(1f, world.SceneLoader.ProgressOf(level));
        Assert.Equal(0, Seen(world));

        world.SceneLoader.Activate(level);
        world.SceneLoader.Step();

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(level));
        Assert.Equal(10, Seen(world));
    }

    /// <summary>A scene held ready can be unloaded instead of shown, and then it is gone, not held.</summary>
    [Fact]
    public void AHeldSceneUnloadedIsGone()
    {
        Write("level", 10);
        using World world = Target();

        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive, hold: true);
        Until(world, level, SceneState.Ready);
        world.SceneLoader.Unload(level);
        Until(world, level, SceneState.None);

        for (int step = 0; step < 3; step++)
        {
            world.SceneLoader.Step();
        }

        Assert.Equal(SceneState.None, world.SceneLoader.StateOf(level));
        Assert.False(world.SceneLoader.IsBusy);
        Assert.Equal(0, Seen(world));
        Assert.Empty(world.Scenes());
    }

    /// <summary>
    /// A single scene unloads every other once it is shown - hidden in the frame it is shown and
    /// despawned over the frames after - and what is in no scene stays.
    /// </summary>
    [Fact]
    public void ASingleSceneUnloadsTheOthersWhenItIsShown()
    {
        Write("first", 4);
        Write("second", 6);
        using World world = Target();

        SceneId first = world.SceneLoader.Load("scenes/first.scene", SceneMode.Additive);
        Until(world, first, SceneState.Active);

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Spawn(world.CreateArchetype(world.Component<Thrust>().Id), 1);
        world.Apply(commands);

        SceneId second = world.SceneLoader.Load("scenes/second.scene");
        Until(world, second, SceneState.Active);

        Assert.Equal(SceneState.Unloading, world.SceneLoader.StateOf(first));
        Assert.Equal(7, Seen(world));

        Until(world, first, SceneState.None);
        Assert.DoesNotContain(first, world.Scenes());
        Assert.Contains(second, world.Scenes());
        Assert.Equal(7, Seen(world)); // the six of the second, and the one in no scene
    }

    /// <summary>An unload hides a scene at once, despawns it over the frames after, and takes it away last.</summary>
    [Fact]
    public void AnUnloadHidesASceneAtOnceAndDespawnsItOverFrames()
    {
        Write("level", 300);
        using World world = Target();
        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        Until(world, level, SceneState.Active);
        int before = world.EntityCount;

        world.SceneLoader.Budget = TimeSpan.Zero;
        world.SceneLoader.Unload(level);
        Assert.Equal(SceneState.Unloading, world.SceneLoader.StateOf(level));
        world.SceneLoader.Step();

        Assert.Equal(0, Seen(world));
        Assert.InRange(world.EntityCount, before - 299, before - 1);

        int steps = Until(world, level, SceneState.None);
        Assert.True(steps > 1, "a slice a step");
        Assert.Equal(before - 301, world.EntityCount);
        Assert.DoesNotContain(level, world.Scenes());
    }

    /// <summary>A scene unloaded while it loads stops loading, and nothing of it is ever seen.</summary>
    [Fact]
    public void AnUnloadWhileLoadingStopsIt()
    {
        Write("level", 300);
        using World world = Target();
        world.SceneLoader.Budget = TimeSpan.Zero;

        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        Until(world, level, SceneState.Loading, () => { });
        for (int step = 0; step < 400 && world.EntityCount < 50; step++)
        {
            world.SceneLoader.Step();
            Thread.Sleep(0);
        }

        world.SceneLoader.Unload(level);
        Until(world, level, SceneState.None, () => Assert.Equal(0, Seen(world)));

        Assert.DoesNotContain(level, world.Scenes());
        Assert.False(world.SceneLoader.IsBusy);
    }

    /// <summary>A scene taken away some other way while it loads stops loading, and nothing of it is built outside it.</summary>
    [Fact]
    public void ASceneTakenAwayWhileItLoadsStopsLoading()
    {
        Write("level", 300);
        using World world = Target();
        world.SceneLoader.Budget = TimeSpan.Zero;

        // By the clock, not a count of steps: the file is read on a thread of its own, which other
        // tests running beside this one can hold up.
        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && world.EntityCount < 50)
        {
            world.SceneLoader.Step();
            Thread.Sleep(0);
        }

        int before = world.EntityCount;
        world.UnloadScene(level);
        for (int step = 0; step < 50; step++)
        {
            world.SceneLoader.Step();
        }

        Assert.False(world.SceneLoader.IsBusy);
        Assert.Equal(SceneState.None, world.SceneLoader.StateOf(level));
        Assert.Equal(0, Seen(world));
        Assert.True(world.EntityCount < before, "what it had built went with it, and nothing more was");
    }

    /// <summary>A scene asked for and unloaded before a step is never made at all.</summary>
    [Fact]
    public void ASceneUnloadedBeforeItStartsIsNeverMade()
    {
        Write("level", 3);
        using World world = Target();

        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        world.SceneLoader.Unload(level);
        world.SceneLoader.Step();

        Assert.Equal(SceneState.None, world.SceneLoader.StateOf(level));
        Assert.Empty(world.Scenes());
    }

    /// <summary>A file that is not there, and a path out of the assets, are said in the log and leave no scene.</summary>
    [Fact]
    public void WhatCannotBeLoadedIsSaidAndLeavesNothing()
    {
        using World world = Target();
        LogReader reader = LogReader.FromNow();

        SceneId missing = world.SceneLoader.Load("scenes/missing.scene", SceneMode.Additive);
        SceneId outside = world.SceneLoader.Load("../elsewhere.scene", SceneMode.Additive);
        Until(world, missing, SceneState.None);
        Until(world, outside, SceneState.None);

        Assert.Empty(world.Scenes());

        var read = new List<LogEntry>();
        reader.Read(read);
        Assert.Contains(read, entry => entry is { Severity: LogSeverity.Error, Source: SceneLoader.LogSource }
            && entry.Message.StartsWith("scenes/missing.scene could not be loaded", StringComparison.Ordinal));
        Assert.Contains(read, entry => entry.Message == "../elsewhere.scene could not be loaded: it is not under the assets");
    }

    /// <summary>A system asks for a scene from inside the frame and is told which it is; it is built between frames.</summary>
    [Fact]
    public void ASystemLoadsASceneAndFollowsIt()
    {
        Write("level", 8);
        using World world = Target();
        SceneId asked = SceneId.None;
        SceneState seen = SceneState.None;

        using var schedule = new Schedule(world);
        schedule.Add("Load", [world.Transform().Read()], context =>
        {
            if (asked == SceneId.None)
            {
                asked = context.Scenes.Load(new SceneAddress("scenes/level.scene"), SceneMode.Additive);
            }

            seen = context.Scenes.StateOf(asked);
        });

        schedule.Run(0f);
        Assert.NotEqual(SceneId.None, asked);
        Assert.Equal(SceneState.Loading, seen);

        Until(world, asked, SceneState.Active);
        schedule.Run(0f);

        Assert.Equal(SceneState.Active, seen);
        Assert.Equal(8, Seen(world));
    }

    /// <summary>A scene made another way is shown from the first step after; forgetting drops every load as it is.</summary>
    [Fact]
    public void ASceneMadeAnotherWayIsShownAndForgettingDropsTheRest()
    {
        Write("level", 300);
        using World world = Target();
        SceneId made = world.CreateScene("made", string.Empty);
        Assert.Equal(SceneState.None, world.SceneLoader.StateOf(made));

        world.SceneLoader.Budget = TimeSpan.Zero;
        SceneId level = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        world.SceneLoader.Step();
        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(made));
        Assert.Equal(1f, world.SceneLoader.ProgressOf(made));

        world.SceneLoader.Forget();
        Assert.False(world.SceneLoader.IsBusy);
        Assert.Equal(SceneState.None, world.SceneLoader.StateOf(level));
        Assert.Equal(SceneState.None, world.SceneLoader.StateOf(made)); // until the next step looks again
    }
}
