namespace Abyss.Core.Tests;

/// <summary>
/// A game's async code: what follows an await back on the engine thread between frames, waits for
/// frames, seconds and loads in the game's time, everything of it ended when the game stops; the
/// plugins' starts and stops in their order; and the services the game keeps beside the ECS.
/// </summary>
public sealed class GameAsyncTests
{
    private const float Frame = 0.1f;

    private static string Assets => Path.Combine(AppContext.BaseDirectory, "assets");

    private static void Step(World world, int frames = 1, bool paused = false)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            world.StepAsync(Frame, paused);
        }
    }

    /// <summary>
    /// What follows an await of work done elsewhere runs on the engine thread, as a step runs it, and
    /// not before: the work finished, nothing of the flow has moved until the next step.
    /// </summary>
    [Fact]
    public void AnAwaitComesBackToTheEngineThreadBetweenFrames()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        int engine = Environment.CurrentManagedThreadId;
        int? came = null;
        var elsewhere = new TaskCompletionSource();

        schedule.AddFlow("Fetch", async flow =>
        {
            await Task.Run(() => elsewhere.Task);
            came = Environment.CurrentManagedThreadId;
        });
        schedule.Started();

        var worker = new Thread(elsewhere.SetResult);
        worker.Start();
        worker.Join();
        Thread.Sleep(20);
        Assert.Null(came);

        // As many frames as it takes, up to ten seconds: the work awaited is the thread pool's, which a
        // machine running other tests at once can be slow to get to.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (came is null && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            Step(world);
            Thread.Sleep(1);
        }

        Assert.Equal(engine, came);
    }

    /// <summary>
    /// A flow waits for the next frame, and for seconds of the game's time, which stand still while it
    /// is paused; and until what it asks says so.
    /// </summary>
    [Fact]
    public void AFlowWaitsForTheGamesFramesAndSeconds()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        int reached = 0;
        bool open = false;

        schedule.AddFlow("Door", async flow =>
        {
            await flow.NextFrame();
            reached = 1;
            await flow.Seconds(0.45f);
            reached = 2;
            await flow.Until(() => open);
            reached = 3;
        });
        schedule.Started();
        Assert.Equal(0, reached);

        Step(world, paused: true);
        Assert.Equal(0, reached);
        Step(world);
        Assert.Equal(1, reached);

        Step(world, 3);
        Step(world, 10, paused: true);
        Assert.Equal(1, reached);
        Step(world, 2);
        Assert.Equal(2, reached);

        Step(world, 3);
        Assert.Equal(2, reached);
        open = true;
        Step(world, 2);
        Assert.Equal(3, reached);
    }

    /// <summary>
    /// Flows waiting every frame make no garbage, whatever they wait for: each wait is used again once it is
    /// awaited, and a step neither copies what waits nor makes anything to resume it.
    /// </summary>
    [Fact]
    public void FlowsWaitingEveryFrameMakeNoGarbage()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        Func<bool> always = static () => true;
        int laps = 0;
        for (int each = 0; each < 4; each++)
        {
            schedule.AddFlow($"Frames {each}", async flow =>
            {
                while (true)
                {
                    await flow.NextFrame();
                    laps++;
                }
            });
        }

        schedule.AddFlow("Seconds", static async flow =>
        {
            while (true)
            {
                await flow.Seconds(0f);
            }
        });
        schedule.AddFlow("Until", async flow =>
        {
            while (true)
            {
                await flow.Until(always);
            }
        });
        schedule.AddFlow("Unloaded", static async flow =>
        {
            while (true)
            {
                await flow.Unloaded(new SceneId(12345));
            }
        });
        schedule.Started();

        // Warmed up: every wait made once, and the lists and the queue grown to what they hold.
        Step(world, 50);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int lapsBefore = laps;
        Step(world, 500);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(4 * 500, laps - lapsBefore);
    }

    /// <summary>
    /// A wait is awaited once: started early and awaited later, it is over already and goes straight on; awaited a
    /// second time, it is refused rather than read as the wait that uses it now.
    /// </summary>
    [Fact]
    public void AWaitIsAwaitedOnce()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        int frame = 0;
        int? waitedLate = null;
        Exception? again = null;
        bool went = false;

        schedule.AddFlow("Twice", async flow =>
        {
            ValueTask early = flow.Seconds(0.15f);
            await flow.Seconds(0.45f);
            int at = frame;
            await early;
            waitedLate = frame - at;

#pragma warning disable CA2012 // Awaited twice on purpose, to see the second refused.
            ValueTask next = flow.NextFrame();
            await next;
            try
            {
                await next;
            }
            catch (InvalidOperationException refused)
            {
                again = refused;
            }
#pragma warning restore CA2012

            await flow.NextFrame();
            went = true;
        });
        schedule.Started();

        for (; frame < 10 && !went; frame++)
        {
            Step(world);
        }

        Assert.Equal(0, waitedLate);
        Assert.Contains("awaited once", again?.Message, StringComparison.Ordinal);
        Assert.True(went, "a wait refused leaves the flow's next waits as they were");
    }

    /// <summary>What an Until's function throws comes out of its await, where the flow can catch it and wait on.</summary>
    [Fact]
    public void WhatAnUntilsFunctionThrowsComesOutOfItsAwait()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        string? caught = null;
        bool went = false;

        schedule.AddFlow("Ask", async flow =>
        {
            try
            {
                await flow.Until(static () => throw new InvalidOperationException("No door here."));
            }
            catch (InvalidOperationException failed)
            {
                caught = failed.Message;
            }

            await flow.NextFrame();
            went = true;
        });
        schedule.Started();

        Step(world, 3);
        Assert.Equal("No door here.", caught);
        Assert.True(went);
    }

    /// <summary>A flow's wait comes back on the engine thread, as a step runs it, even awaited with ConfigureAwait(false).</summary>
    [Fact]
    public void AWaitComesBackOnTheEngineThreadPastConfigureAwait()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        int engine = Environment.CurrentManagedThreadId;
        int? came = null;

        schedule.AddFlow("Off", async flow =>
        {
            await flow.NextFrame().ConfigureAwait(false);
            came = Environment.CurrentManagedThreadId;
        });
        schedule.Started();

        Assert.Null(came);
        Step(world);
        Assert.Equal(engine, came);
    }

    /// <summary>A flow waits for a load to end, and is told how it ended.</summary>
    [Fact]
    public void AFlowWaitsForALoad()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        using var schedule = new Schedule(world);
        AssetState? ended = null;

        schedule.AddFlow("Load", async flow =>
        {
            ended = await flow.Loaded(flow.World.LoadImage("textures/checker.png"));
        });
        schedule.Started();

        for (int frame = 0; frame < 2_000 && ended is null; frame++)
        {
            world.RunBevyFrame();
            Step(world);
            Thread.Sleep(1);
        }

        Assert.Equal(AssetState.Loaded, ended);
    }

    /// <summary>
    /// A flow prepares what it will draw and waits until it is: the mesh drawn with its material for
    /// the frames a batch takes, where nobody sees it, and nothing of it left in the world after.
    /// </summary>
    [Fact]
    public void AFlowWaitsUntilWhatItWillDrawIsPrepared()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        using var schedule = new Schedule(world);
        MeshId mesh = world.CreateMesh(new MeshData
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 1f, 1f, 0f],
            Indices = [0, 1, 2],
        });
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);
        for (int frame = 0; frame < 3; frame++)
        {
            world.RunBevyFrame();
            Step(world);
        }

        int before = world.EntityCount;
        int most = before;
        bool prepared = false;

        schedule.AddFlow("Prepare", async flow =>
        {
            await flow.Prepare([(mesh, material)]);
            prepared = true;
        });
        schedule.Started();

        for (int frame = 0; frame < 100 && !prepared; frame++)
        {
            world.RunBevyFrame();
            Step(world);
            most = Math.Max(most, world.EntityCount);
        }

        Assert.True(prepared);
        Assert.Equal(before + 1, most);
        Assert.Equal(before, world.EntityCount);
    }

    /// <summary>
    /// Stopped, the game's code is over wherever it was waiting: its token canceled, a wait never let
    /// go of, and what its work brings back afterwards never run. Started again, a new schedule's
    /// code runs.
    /// </summary>
    [Fact]
    public void StopEndsTheGamesCodeWhereverItWaits()
    {
        using World world = World.Create();
        var schedule = new Schedule(world);
        var elsewhere = new TaskCompletionSource();
        bool waited = false;
        bool fetched = false;

        schedule.AddFlow("Wait", async flow =>
        {
            await flow.Seconds(0.2f);
            waited = true;
        });
        schedule.AddFlow("Fetch", async flow =>
        {
            await elsewhere.Task;
            fetched = true;
        });
        schedule.Started();
        CancellationToken stopping = schedule.Stopping;

        Step(world);
        schedule.Stop();
        Assert.True(stopping.IsCancellationRequested);

        elsewhere.SetResult();
        Step(world, 10);
        Assert.False(waited);
        Assert.False(fetched);

        // A flow added once it is stopped never starts; disposing stops it no more.
        bool late = false;
        schedule.AddFlow("Late", flow =>
        {
            late = true;
            return Task.CompletedTask;
        });
        schedule.Dispose();
        Assert.False(late);
    }

    /// <summary>A schedule disposed without being stopped stops its game: its plugins told, its token canceled - what the editor's own schedules are when a game is built again.</summary>
    [Fact]
    public void DisposingAScheduleStopsItsGame()
    {
        using World world = World.Create();
        var book = new Book();
        var schedule = new Schedule(world);
        schedule.AddPlugin(new Waiting(book, "Always", null));
        CancellationToken stopping = schedule.Stopping;
        schedule.Started();

        schedule.Dispose();

        Assert.True(stopping.IsCancellationRequested);
        Assert.Contains("Always stopping", book.Said);
    }

    /// <summary>A flow waits for a scene to come, told it is active, and for it to go.</summary>
    [Fact]
    public void AFlowWaitsForAScene()
    {
        string root = Path.Combine(Path.GetTempPath(), $"abyss-flow-scene-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var document = new Abyss.Core.Scenes.SceneDocument();
            document.Entities.Add(new Abyss.Core.Scenes.SceneEntity { Id = 1, Name = "Moon" });
            File.WriteAllText(Path.Combine(root, "moons.scene"), Abyss.Core.Scenes.SceneJson.ToJson(document));

            using World world = World.Create(new WorldSetup { Assets = new AssetSetup(root) });
            using var schedule = new Schedule(world);
            List<string> said = [];

            schedule.AddFlow("Moons", async flow =>
            {
                SceneId moons = flow.World.SceneLoader.Load("moons.scene", SceneMode.Additive);
                said.Add($"came {await flow.Loaded(moons)}");
                flow.World.SceneLoader.Unload(moons);
                await flow.Unloaded(moons);
                said.Add("went");
            });
            schedule.Started();

            for (int frame = 0; frame < 2_000 && said.Count < 2; frame++)
            {
                world.SceneLoader.Step();
                Step(world);
                Thread.Sleep(1);
            }

            Assert.Equal(["came Active", "went"], said);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>What a flow throws, before an await or after one, is said in the log under its name; the rest of the game goes on.</summary>
    [Fact]
    public void WhatAFlowThrowsIsSaid()
    {
        LogReader reader = LogReader.FromNow();
        using World world = World.Create();
        using var schedule = new Schedule(world);
        bool other = false;

        schedule.AddFlow("Early", _ => throw new InvalidOperationException("no door"));
        schedule.AddFlow("Late", async flow =>
        {
            await flow.NextFrame();
            throw new InvalidOperationException("no key");
        });
        schedule.AddFlow("Other", async flow =>
        {
            await flow.NextFrame();
            other = true;
        });
        schedule.Started();
        Step(world, 2);

        Assert.True(other);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "async" && entry.Severity == LogSeverity.Error && entry.Message.StartsWith("the flow Early failed", StringComparison.Ordinal) && entry.Message.Contains("no door", StringComparison.Ordinal));
        Assert.Contains(said, entry => entry.Source == "async" && entry.Message.StartsWith("the flow Late failed", StringComparison.Ordinal) && entry.Message.Contains("no key", StringComparison.Ordinal));
    }

    private sealed class Book
    {
        public List<string> Said { get; } = [];
    }

    /// <summary>A plugin that says when each of its parts runs, one of them awaiting a frame before it chooses the first scene.</summary>
    private sealed class Waiting(Book book, string name, string? chooses) : IPlugin
    {
        public void Build(Schedule schedule)
        {
            book.Said.Add($"{name} built");
            schedule.AddFlow(name, flow =>
            {
                book.Said.Add($"{name} flowed");
                return Task.CompletedTask;
            });
        }

        public async Task BeforeFirstScene(GameStart start)
        {
            book.Said.Add($"{name} starting from {start.FirstScene}");
            await start.NextFrame();
            if (chooses is not null)
            {
                start.FirstScene = new SceneAddress(chooses);
            }

            book.Said.Add($"{name} chose");
        }

        public void Started(World world) => book.Said.Add($"{name} started");

        public void Stopping(World world) => book.Said.Add($"{name} stopping");
    }

    /// <summary>A plugin with none of the parts but its build, whose start is over at once.</summary>
    private sealed class Plain : IPlugin
    {
        public void Build(Schedule schedule)
        {
        }
    }

    /// <summary>
    /// The game starts as its plugins say, in their order: each one's start awaited before the next,
    /// the last say on the first scene the scene it opens; started once those are over, its flows
    /// after; stopped once, before its code is ended.
    /// </summary>
    [Fact]
    public void PluginsStartInTurnAndStopOnce()
    {
        using World world = World.Create();
        var book = new Book();
        var schedule = new Schedule(world);
        schedule.AddPlugin(new Waiting(book, "Save", "scenes/saved.scene"));
        schedule.AddPlugin(new Plain());
        schedule.AddPlugin(new Waiting(book, "Lobby", null));

        Task starting = schedule.Begin(new SceneAddress("scenes/first.scene"), inEditor: false, out GameStart start);
        Assert.False(start.InEditor);
        Assert.False(starting.IsCompleted);

        Step(world);
        Assert.False(starting.IsCompleted);
        Step(world);
        Assert.True(starting.IsCompleted);
        Assert.Equal("scenes/saved.scene", start.FirstScene?.Address);

        schedule.Started();
        schedule.Started();
        schedule.Stop();
        schedule.Dispose();

        Assert.Equal(
            [
                "Save built", "Lobby built",
                "Save starting from scenes/first.scene", "Save chose",
                "Lobby starting from scenes/saved.scene", "Lobby chose",
                "Save started", "Lobby started",
                "Save flowed", "Lobby flowed",
                "Save stopping", "Lobby stopping",
            ],
            book.Said);
    }

    /// <summary>A plugin whose start throws is said, and the next starts all the same.</summary>
    [Fact]
    public void APluginWhoseStartThrowsIsSaid()
    {
        LogReader reader = LogReader.FromNow();
        using World world = World.Create();
        using var schedule = new Schedule(world);
        var book = new Book();
        schedule.AddPlugin(new Throwing());
        schedule.AddPlugin(new Waiting(book, "After", "scenes/after.scene"));

        Task starting = schedule.Begin(null, inEditor: true, out GameStart start);
        Step(world, 2);

        Assert.True(starting.IsCompletedSuccessfully);
        Assert.True(start.InEditor);
        Assert.Contains("After chose", book.Said);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == Schedule.LogSource && entry.Message.StartsWith("Throwing could not start", StringComparison.Ordinal));
    }

    private sealed class Throwing : IPlugin
    {
        public void Build(Schedule schedule)
        {
        }

        public Task BeforeFirstScene(GameStart start) => throw new InvalidOperationException("no save");
    }

    private sealed class Held(List<string> gone, string name) : IDisposable
    {
        public string Name { get; } = name;

        public void Dispose() => gone.Add(Name);
    }

    private sealed class Other;

    /// <summary>
    /// A service is found by its type, one of each; what was added since a mark goes, the last first,
    /// what is disposable disposed; a system finds them through its context.
    /// </summary>
    [Fact]
    public void ServicesAreFoundByTheirTypeAndGoBackToAMark()
    {
        using World world = World.Create();
        List<string> gone = [];
        world.Services.Add(new Held(gone, "kept"));
        long mark = world.Services.Mark();

        Assert.Equal("kept", world.Services.Get<Held>().Name);
        Assert.Throws<InvalidOperationException>(() => world.Services.Add(new Held(gone, "twice")));
        Assert.False(world.Services.TryGet(out Other? none));
        Assert.Null(none);
        InvalidOperationException missing = Assert.Throws<InvalidOperationException>(() => world.Services.Get<Other>());
        Assert.Contains("Other", missing.Message, StringComparison.Ordinal);

        Assert.True(world.Services.Remove<Held>());
        world.Services.Add(new Held(gone, "played"));
        world.Services.Add(new Other());
        Assert.Equal(2, world.Services.Count);

        string? seen = null;
        using var schedule = new Schedule(world);
        schedule.Add("Reads", [world.Transform().Read()], context => seen = context.Services.Get<Held>().Name);
        schedule.Run(Frame);
        Assert.Equal("played", seen);

        world.Services.RollBack(mark);
        Assert.Equal(0, world.Services.Count);
        Assert.Equal(["played"], gone);
    }
}
