using System.Collections.Concurrent;

namespace Abyss.Core.Tests;

/// <summary>
/// Covers the schedule: that it runs systems, scopes their borrows, respects conflicts, and that
/// running in parallel produces the same result as running sequentially.
/// </summary>
/// <remarks>
/// The equivalence is the property that matters most. A parallel executor that can produce a
/// different answer from a sequential one makes every gameplay bug a question of whether the
/// scheduler caused it, which is a terrible position to debug from.
/// </remarks>
public sealed class ScheduleTests
{
    private const float Dt = 1f / 60f;

    [Fact]
    public void RunsSystemsInRegistrationOrder()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        var order = new List<string>();

        using var schedule = new Schedule(world);
        schedule.Add("First", [position.Write()], _ => order.Add("First"));
        schedule.Add("Second", [position.Write()], _ => order.Add("Second"));
        schedule.Add("Third", [position.Write()], _ => order.Add("Third"));

        schedule.Run(Dt);

        Assert.Equal(["First", "Second", "Third"], order);
        Assert.Equal(1, schedule.Frame);
    }

    [Fact]
    public void ASystemThatDeclaresNothingRunsOnceAFrameAndRecordsCommands()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var spark = world.CreateArchetype(position);
        world.Spawn(4, position);

        int runs = 0;
        int chunks = 0;
        using var schedule = new Schedule(world);
        schedule.Add("Move", [position.Write()], _ => { });
        schedule.Add("Listen", [], context =>
        {
            runs++;
            foreach (Chunk chunk in context.Chunks)
            {
                chunks++;
            }

            context.Commands.Spawn(spark, 1);
        }, structural: StructuralAccess.Using(spark));

        schedule.Run(Dt);
        schedule.Run(Dt);

        // Touching no component, it walks none of the world's entities, and meets no other system.
        Assert.Equal(2, runs);
        Assert.Equal(0, chunks);
        Assert.Equal(6, world.EntityCount);
        Assert.Empty(world.ComputeSystemConflicts());
    }

    [Fact]
    public void SystemsSeeResolvedChunksAndContext()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(100, position, velocity);

        int seen = 0;
        float dt = 0;
        long frame = -1;

        using var schedule = new Schedule(world);
        schedule.Add("Count", [position.Write(), velocity.Read()], context =>
        {
            dt = context.DeltaTime;
            frame = context.Frame;
            foreach (var chunk in context.Chunks)
            {
                seen += chunk.GetSpan<Position>(0).Length;
            }
        });

        schedule.Run(Dt);

        Assert.Equal(100, seen);
        Assert.Equal(Dt, dt);
        Assert.Equal(0, frame);
    }

    [Fact]
    public void SystemWritesLandInTheWorld()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(64, position, velocity);

        using var seed = world.CreateQuery(velocity.Write());
        using (var chunks = seed.Resolve())
        {
            foreach (var chunk in chunks)
            {
                chunk.GetSpan<Velocity>(0).Fill(new Velocity { X = 1f, Y = 2f, Z = 3f });
            }
        }

        using var schedule = new Schedule(world);
        schedule.Add("Integrate", [position.Write(), velocity.Read()], Integrate);

        const int Frames = 10;
        for (int i = 0; i < Frames; i++)
        {
            schedule.Run(Dt);
        }

        using var verify = world.CreateQuery(position.Read());
        using var verified = verify.Resolve();
        foreach (var chunk in verified)
        {
            foreach (var p in chunk.GetReadOnlySpan<Position>(0))
            {
                Assert.Equal(1f * Dt * Frames, p.X, 4);
                Assert.Equal(2f * Dt * Frames, p.Y, 4);
            }
        }
    }

    /// <summary>
    /// Borrows are supposed to be scoped to a system run, so a schedule must work with borrow
    /// checking on - including across many frames, where a leaked borrow would show up as a
    /// conflict on the second frame rather than the first.
    /// </summary>
    [Fact]
    public void BorrowsAreScopedToEachSystemRun()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(32, position, velocity);

        using var schedule = new Schedule(world);
        schedule.Add("A", [position.Write()], static _ => { });
        schedule.Add("B", [position.Write()], static _ => { });
        schedule.Add("C", [velocity.Write()], static _ => { });

        for (int frame = 0; frame < 5; frame++)
        {
            schedule.Run(Dt);
        }

        Assert.Equal(5, schedule.Frame);
    }

    // -----------------------------------------------------------------------------------------
    // Plan shape
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void IndependentSystemsHaveACriticalPathOfOne()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(8, position, velocity, health);

        using var schedule = new Schedule(world);
        schedule.Add("A", [position.Write()], static _ => { });
        schedule.Add("B", [velocity.Write()], static _ => { });
        schedule.Add("C", [health.Write()], static _ => { });
        schedule.Build();

        Assert.Equal(1, schedule.CriticalPathLength);
    }

    [Fact]
    public void MutuallyConflictingSystemsFormAChain()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        using var schedule = new Schedule(world);
        schedule.Add("A", [position.Write()], static _ => { });
        schedule.Add("B", [position.Write()], static _ => { });
        schedule.Add("C", [position.Write()], static _ => { });
        schedule.Build();

        Assert.Equal(3, schedule.CriticalPathLength);
    }

    [Fact]
    public void DisjointFiltersKeepWritersOffTheCriticalPath()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var player = world.RegisterComponent<AliasingTests.PlayerTag>();
        var enemy = world.RegisterComponent<AliasingTests.EnemyTag>();
        world.Spawn(8, position, player);
        world.Spawn(8, position, enemy);

        using var schedule = new Schedule(world);
        schedule.Add("Players", [position.Write()], [player.With(), enemy.Without()], static _ => { });
        schedule.Add("Enemies", [position.Write()], [enemy.With(), player.Without()], static _ => { });
        schedule.Build();

        Assert.Equal(
            1,
            schedule.CriticalPathLength);
    }

    // -----------------------------------------------------------------------------------------
    // Parallel execution
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void ParallelRunProducesTheSameResultAsSequential()
    {
        float[] sequential = RunIntegration(parallel: false);
        float[] parallel = RunIntegration(parallel: true);

        Assert.Equal(sequential, parallel);
    }

    private static float[] RunIntegration(bool parallel)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(500, position, velocity, health);

        using var seed = world.CreateQuery(velocity.Write());
        using (var chunks = seed.Resolve())
        {
            foreach (var chunk in chunks)
            {
                Span<Velocity> velocities = chunk.GetSpan<Velocity>(0);
                for (int i = 0; i < velocities.Length; i++)
                {
                    velocities[i] = new Velocity { X = i % 7, Y = i % 3, Z = 1f };
                }
            }
        }

        using var schedule = new Schedule(world);

        // Two systems that conflict on Position, plus an independent one on Health. The
        // conflicting pair must stay ordered; Health may overlap either.
        schedule.Add("Integrate", [position.Write(), velocity.Read()], Integrate);
        schedule.Add("Clamp", [position.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                Span<Position> positions = chunk.GetSpan<Position>(0);
                for (int i = 0; i < positions.Length; i++)
                {
                    positions[i].X = MathF.Min(positions[i].X, 0.05f);
                }
            }
        });
        schedule.Add("Regen", [health.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                Span<Health> healths = chunk.GetSpan<Health>(0);
                for (int i = 0; i < healths.Length; i++)
                {
                    healths[i].Current++;
                }
            }
        });

        for (int frame = 0; frame < 30; frame++)
        {
            if (parallel)
            {
                schedule.RunParallel(Dt);
            }
            else
            {
                schedule.Run(Dt);
            }
        }

        var results = new List<float>();
        using var verify = world.CreateQuery([position.Read(), health.Read()]);
        using var verified = verify.Resolve();
        foreach (var chunk in verified)
        {
            ReadOnlySpan<Position> positions = chunk.GetReadOnlySpan<Position>(0);
            ReadOnlySpan<Health> healths = chunk.GetReadOnlySpan<Health>(1);
            for (int i = 0; i < positions.Length; i++)
            {
                results.Add(positions[i].X);
                results.Add(positions[i].Y);
                results.Add(healths[i].Current);
            }
        }

        return [.. results];
    }

    /// <summary>
    /// Conflicting systems must never be in flight at the same time. Each body records the
    /// interval it occupied; overlapping intervals for a conflicting pair is the failure.
    /// </summary>
    [Fact]
    public void ConflictingSystemsNeverOverlap()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(8, position, health);

        var active = new ConcurrentDictionary<string, bool>();
        var violations = new ConcurrentBag<string>();

        SystemBody MakeBody(string name, string[] mustNotOverlap) => _ =>
        {
            active[name] = true;
            try
            {
                Thread.Sleep(5);
                foreach (string other in mustNotOverlap)
                {
                    if (active.TryGetValue(other, out bool running) && running)
                    {
                        violations.Add($"{name} overlapped {other}");
                    }
                }
            }
            finally
            {
                active[name] = false;
            }
        };

        using var schedule = new Schedule(world);
        schedule.Add("PosA", [position.Write()], MakeBody("PosA", ["PosB"]));
        schedule.Add("PosB", [position.Write()], MakeBody("PosB", ["PosA"]));
        schedule.Add("Health", [health.Write()], MakeBody("Health", []));

        for (int frame = 0; frame < 20; frame++)
        {
            schedule.RunParallel(Dt);
        }

        Assert.Empty(violations);
    }

    /// <summary>
    /// The converse: independent systems must actually overlap, or the executor is parallel in
    /// name only and every other test here would pass trivially.
    /// </summary>
    [Fact]
    public void IndependentSystemsDoOverlap()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(8, position, velocity, health);

        int active = 0;
        int peak = 0;

        SystemBody body = _ =>
        {
            int now = Interlocked.Increment(ref active);
            InterlockedMax(ref peak, now);
            Thread.Sleep(20);
            Interlocked.Decrement(ref active);
        };

        using var schedule = new Schedule(world);
        schedule.Add("A", [position.Write()], body);
        schedule.Add("B", [velocity.Write()], body);
        schedule.Add("C", [health.Write()], body);

        for (int frame = 0; frame < 5 && peak < 2; frame++)
        {
            schedule.RunParallel(Dt, maxDegreeOfParallelism: 3);
        }

        Assert.True(peak >= 2, $"expected independent systems to overlap, peak concurrency was {peak}");
    }

    // -----------------------------------------------------------------------------------------
    // Failing systems
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// A script throwing is a bug in that script, not a reason to stop simulating everything
    /// else. The engine logs it and keeps going - freezing the world on one bad component would
    /// leave a developer with a blank screen instead of a running game and an error message.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFailingSystemDoesNotAbortTheFrame(bool parallel)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(8, position, velocity, health);

        int before = 0;
        int after = 0;
        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;

        schedule.Add("Before", [velocity.Write()], _ => before++);
        schedule.Add("Broken", [position.Write()], static _ => throw new InvalidOperationException("boom"));
        schedule.Add("After", [health.Write()], _ => after++);

        for (int frame = 0; frame < 3; frame++)
        {
            Step(schedule, parallel);
        }

        Assert.Equal(3, before);
        Assert.Equal(3, after);
        Assert.Equal(3, schedule.Frame);
        Assert.Equal(3, schedule.FailureCount);
        Assert.All(failures, f => Assert.Contains("boom", f.Exception.Message, StringComparison.Ordinal));
    }

    [Fact]
    public void FailuresCarryContextAndCountConsecutively()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        bool shouldThrow = true;
        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;

        SystemId broken = schedule.Add("Flaky", [position.Write()], _ =>
        {
            if (shouldThrow)
            {
                throw new InvalidOperationException("nope");
            }
        });

        schedule.Run(Dt);
        schedule.Run(Dt);

        Assert.Equal(2, failures.Count);
        Assert.Equal(broken, failures[0].System);
        Assert.Equal("Flaky", failures[0].Name);
        Assert.Equal(0, failures[0].Frame);
        Assert.Equal(1, failures[0].ConsecutiveFailures);
        Assert.Equal(2, failures[1].ConsecutiveFailures);
        Assert.True(failures[0].Executed, "the body ran and threw, so this is not a resolve failure");

        // Recovering resets the streak, so a system that fails intermittently does not look like
        // one that is permanently broken.
        shouldThrow = false;
        schedule.Run(Dt);
        shouldThrow = true;
        schedule.Run(Dt);

        Assert.Equal(3, failures.Count);
        Assert.Equal(1, failures[2].ConsecutiveFailures);
    }

    /// <summary>
    /// A system that throws must still give its borrow back, or one bad frame would poison every
    /// frame after it.
    /// </summary>
    [Fact]
    public void AFailingSystemStillReleasesItsBorrow()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Broken", [position.Write()], static _ => throw new InvalidOperationException("boom"));
        schedule.Add("Follows", [position.Write()], static _ => { });

        for (int frame = 0; frame < 5; frame++)
        {
            schedule.Run(Dt);
        }

        // Five failures from the broken system, and nothing from the one after it: if the borrow
        // had leaked, "Follows" would have failed with a conflicting-borrow error.
        Assert.Equal(5, failures.Count);
        Assert.All(failures, f => Assert.Equal("Broken", f.Name));
    }

    // -----------------------------------------------------------------------------------------
    // Explicit ordering
    // -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExplicitOrderingConstrainsIndependentSystems(bool parallel)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(8, position, health);

        var order = new List<string>();
        var gate = new Lock();

        using var schedule = new Schedule(world);

        // These touch different components, so nothing forces an order on the data. The game
        // still wants one.
        SystemId input = schedule.Add("Input", [health.Write()], _ =>
        {
            Thread.Sleep(5);
            lock (gate) { order.Add("Input"); }
        });

        SystemId movement = schedule.Add("Movement", [position.Write()], _ =>
        {
            lock (gate) { order.Add("Movement"); }
        });

        schedule.RunBefore(input, movement);
        schedule.Build();

        Assert.Equal(2, schedule.CriticalPathLength);

        Step(schedule, parallel);

        Assert.Equal(["Input", "Movement"], order);
    }

    /// <summary>
    /// For a conflicting pair the schedule defaults to registration order, but an explicit
    /// constraint overrides it - otherwise a later-registered system could never be made to run
    /// first, and the only fix would be to reorder the registration calls.
    /// </summary>
    [Fact]
    public void ExplicitOrderingOverridesTheRegistrationOrderDefault()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        var order = new List<string>();

        using var schedule = new Schedule(world);
        SystemId first = schedule.Add("RegisteredFirst", [position.Write()], _ => order.Add("first"));
        SystemId second = schedule.Add("RegisteredSecond", [position.Write()], _ => order.Add("second"));

        schedule.RunBefore(second, first);
        schedule.Run(Dt);

        Assert.Equal(["second", "first"], order);
    }

    [Fact]
    public void RunAfterIsTheMirrorOfRunBefore()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(4, position, health);

        var order = new List<string>();

        using var schedule = new Schedule(world);
        SystemId a = schedule.Add("A", [position.Write()], _ => order.Add("A"));
        SystemId b = schedule.Add("B", [health.Write()], _ => order.Add("B"));

        schedule.RunAfter(a, b);
        schedule.Run(Dt);

        Assert.Equal(["B", "A"], order);
    }

    /// <summary>
    /// A system made to run alone overlaps nothing: three systems of components no two share, which
    /// could all run at once, take three steps, in the order they were added, over an explicit order
    /// that says otherwise, sequentially and in parallel alike.
    /// </summary>
    [Fact]
    public void ASystemMadeToRunAloneOverlapsNothing()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(4, position, velocity, health);

        var order = new ConcurrentQueue<string>();
        using var schedule = new Schedule(world);
        schedule.Add("Before", [position.Write()], _ => order.Enqueue("before"));
        SystemId alone = schedule.Add("Alone", [velocity.Write()], _ => order.Enqueue("alone"));
        SystemId after = schedule.Add("After", [health.Write()], _ => order.Enqueue("after"));
        schedule.Build();
        Assert.Equal(1, schedule.CriticalPathLength);

        schedule.RunBefore(after, alone);
        schedule.RunAlone(alone);
        schedule.Build();
        Assert.Equal(3, schedule.CriticalPathLength);

        schedule.Run(Dt);
        schedule.RunParallel(Dt);
        Assert.Equal(["before", "alone", "after", "before", "alone", "after"], order);
        Assert.Throws<ArgumentException>(() => schedule.RunAlone(new SystemId(uint.MaxValue)));
    }

    [Fact]
    public void ContradictoryOrderingIsReportedAsACycle()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(4, position, health);

        using var schedule = new Schedule(world);
        SystemId a = schedule.Add("Alpha", [position.Write()], static _ => { });
        SystemId b = schedule.Add("Beta", [health.Write()], static _ => { });

        schedule.RunBefore(a, b);
        schedule.RunBefore(b, a);

        var error = Assert.Throws<InvalidOperationException>(schedule.Build);
        Assert.Contains("cycle", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Alpha", error.Message, StringComparison.Ordinal);
        Assert.Contains("Beta", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OrderingRejectsUnknownAndSelfReferentialSystems()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        using var schedule = new Schedule(world);
        SystemId only = schedule.Add("Only", [position.Write()], static _ => { });

        Assert.Throws<ArgumentException>(() => schedule.RunBefore(only, only));
        Assert.Throws<ArgumentException>(() => schedule.RunBefore(only, new SystemId(99)));
    }

    /// <summary>
    /// Equivalence has to survive explicit ordering too - a constraint that reverses the plan is
    /// exactly where a sequential path following registration order would diverge from a parallel
    /// one following the DAG.
    /// </summary>
    [Fact]
    public void OrderedSystemsProduceTheSameResultInBothModes()
    {
        Assert.Equal(RunOrdered(parallel: false), RunOrdered(parallel: true));
    }

    private static int[] RunOrdered(bool parallel)
    {
        // A fresh world per mode, or the second run would simply continue from the first's state
        // and the comparison would prove nothing.
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(200, position, health);

        {
            using var schedule = new Schedule(world);
            SystemId regen = schedule.Add("Regen", [health.Write()], static context =>
            {
                foreach (var chunk in context.Chunks)
                {
                    Span<Health> healths = chunk.GetSpan<Health>(0);
                    for (int i = 0; i < healths.Length; i++)
                    {
                        healths[i].Current++;
                    }
                }
            });

            SystemId scale = schedule.Add("Scale", [position.Write()], static context =>
            {
                foreach (var chunk in context.Chunks)
                {
                    Span<Position> positions = chunk.GetSpan<Position>(0);
                    for (int i = 0; i < positions.Length; i++)
                    {
                        positions[i].X += 1f;
                    }
                }
            });

            schedule.RunBefore(scale, regen);

            for (int frame = 0; frame < 10; frame++)
            {
                if (parallel)
                {
                    schedule.RunParallel(Dt);
                }
                else
                {
                    schedule.Run(Dt);
                }
            }

            using var verify = world.CreateQuery([health.Read()]);
            using var chunks = verify.Resolve();
            var values = new List<int>();
            foreach (var chunk in chunks)
            {
                foreach (var h in chunk.GetReadOnlySpan<Health>(0))
                {
                    values.Add(h.Current);
                }
            }

            Assert.All(values, v => Assert.Equal(10, v));
            return [.. values];
        }
    }

    private static void Step(Schedule schedule, bool parallel)
    {
        if (parallel)
        {
            schedule.RunParallel(Dt);
        }
        else
        {
            schedule.Run(Dt);
        }
    }

    [Fact]
    public void ParallelRunWorksWithBorrowCheckingOn()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(64, position, velocity, health);

        using var schedule = new Schedule(world);
        schedule.Add("A", [position.Write(), velocity.Read()], static _ => { });
        schedule.Add("B", [position.Write()], static _ => { });
        schedule.Add("C", [health.Write()], static _ => { });

        for (int frame = 0; frame < 50; frame++)
        {
            schedule.RunParallel(Dt);
        }

        Assert.Equal(50, schedule.Frame);
    }

    /// <summary>
    /// Resource borrows have to survive systems actually overlapping, not just running in turn.
    /// </summary>
    /// <remarks>
    /// Three readers of one resource genuinely run at the same time - the conflict analysis says
    /// they may - so all three hold a shared borrow of it at once. That is the case a ledger
    /// tracking only exclusivity would reject, and the case a ledger with a racy counter would get
    /// wrong. The writer conflicts with all of them, so it is serialized against them and its
    /// exclusive borrow is never concurrent with theirs.
    /// </remarks>
    [Fact]
    public void ParallelReadersShareAResourceBorrow()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        var gravity = world.RegisterResource<Gravity>();

        world.Spawn(64, position, velocity, health);
        world.InsertResource(gravity);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("ReadsA", [position.Write()], default, [gravity.Read()], static _ => { });
        schedule.Add("ReadsB", [velocity.Write()], default, [gravity.Read()], static _ => { });
        schedule.Add("ReadsC", [health.Write()], default, [gravity.Read()], static _ => { });
        schedule.Add("Writes", [], default, [gravity.Write()], static _ => { });

        for (int frame = 0; frame < 50; frame++)
        {
            schedule.RunParallel(Dt);
        }

        Assert.Empty(failures);
        Assert.Equal(50, schedule.Frame);
    }

    /// <summary>
    /// The world's conflict list covers every system registered with it, not only the ones in this
    /// schedule, so planning has to skip the strangers rather than trip over them.
    /// </summary>
    [Fact]
    public void ConflictsNamingSystemsOutsideTheScheduleAreIgnored()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        // Registered with the world but never added to the schedule, and conflicting with the one
        // that is.
        world.RegisterSystem("Stranger", [position.Write()]);

        int runs = 0;

        using var schedule = new Schedule(world);
        schedule.Add("Member", [position.Write()], _ => runs++);
        schedule.Build();

        schedule.Run(Dt);

        Assert.Equal(1, runs);
        Assert.Equal(1, schedule.CriticalPathLength);
    }

    /// <summary>
    /// Correctness at the system counts the scaling benchmark measures - every system runs exactly
    /// once per frame, and a parallel run agrees with a sequential one.
    /// </summary>
    /// <remarks>
    /// Sixty-four independent systems is past the point where the executor stops being exercised by
    /// the four-system tests above: the ready stack, the countdown and the worker wake-ups all see
    /// real traffic here.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ManyIndependentSystemsEachRunOncePerFrame(bool parallel)
    {
        const int SystemCount = 64;
        const int Frames = 10;

        using var world = World.Create();
        var counts = new int[SystemCount];

        using var schedule = new Schedule(world);
        for (int i = 0; i < SystemCount; i++)
        {
            // Its own component and its own entities, so nothing conflicts and the whole schedule
            // is eligible to run at once.
            var own = world.RegisterComponent<Position>($"Owned{i}");
            world.Spawn(4, own.Id);

            int index = i;
            schedule.Add($"System{i}", [own.Write()], _ => Interlocked.Increment(ref counts[index]));
        }

        schedule.Build();
        Assert.Equal(1, schedule.CriticalPathLength);

        for (int frame = 0; frame < Frames; frame++)
        {
            if (parallel)
            {
                schedule.RunParallel(Dt);
            }
            else
            {
                schedule.Run(Dt);
            }
        }

        Assert.All(counts, count => Assert.Equal(Frames, count));
        Assert.Equal(Frames, schedule.Frame);
    }

    [Fact]
    public void ASingleSystemScheduleStillRuns()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        int runs = 0;

        using var schedule = new Schedule(world);
        schedule.Add("Only", [position.Write()], _ => runs++);

        schedule.RunParallel(Dt);
        schedule.RunParallel(Dt);

        Assert.Equal(2, runs);
    }

    [Fact]
    public void AddingASystemAfterBuildingRebuildsThePlan()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(4, position, health);

        using var schedule = new Schedule(world);
        schedule.Add("A", [position.Write()], static _ => { });
        schedule.Build();
        Assert.Equal(1, schedule.CriticalPathLength);

        schedule.Add("B", [position.Write()], static _ => { });
        schedule.Run(Dt);

        Assert.Equal(2, schedule.CriticalPathLength);
        Assert.Equal(2, schedule.Count);
    }

    [Fact]
    public void MarkChangedIsOptInAndSucceeds()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(16, position);

        using var schedule = new Schedule(world);
        schedule.Add("Tracked", [position.Write()], static _ => { }, markChanged: true);

        schedule.Run(Dt);
        schedule.Run(Dt);

        Assert.Equal(2, schedule.Frame);
    }

    private static void Integrate(SystemContext context)
    {
        foreach (var chunk in context.Chunks)
        {
            IntegrateChunk(chunk, context.DeltaTime);
        }
    }

    private static void IntegrateChunk(Chunk chunk, float dt)
    {
        Span<Position> positions = chunk.GetSpan<Position>(0);
        ReadOnlySpan<Velocity> velocities = chunk.GetReadOnlySpan<Velocity>(1);

        for (int i = 0; i < positions.Length; i++)
        {
            positions[i].X += velocities[i].X * dt;
            positions[i].Y += velocities[i].Y * dt;
            positions[i].Z += velocities[i].Z * dt;
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen = Volatile.Read(ref target);
        while (value > seen)
        {
            int previous = Interlocked.CompareExchange(ref target, value, seen);
            if (previous == seen)
            {
                return;
            }

            seen = previous;
        }
    }
}
