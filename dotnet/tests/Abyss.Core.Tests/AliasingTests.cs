using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Covers the guard rail against aliasing: query filters, the borrow ledger, and the
/// system-level conflict analysis.
/// </summary>
/// <remarks>
/// The problem these close is that a chunk hands C# a raw pointer into Bevy's storage with
/// nothing between it and the memory. Two queries can both take a writable span over the same
/// column — wrong single-threaded, a data race in parallel — and nothing in the type system
/// stops it. These tests pin the three answers: declare access up front, analyze it with Bevy's
/// own rules, and check the remainder at runtime during development.
/// </remarks>
public sealed class AliasingTests
{
    // -----------------------------------------------------------------------------------------
    // Filters
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void WithAndWithoutNarrowTheMatch()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var player = world.RegisterComponent<PlayerTag>();

        world.Spawn(6, position, player);
        world.Spawn(10, position);

        using var players = world.CreateQuery([position.Read()], [player.With()]);
        Assert.Equal(6, players.Resolve().EntityCount);

        using var others = world.CreateQuery([position.Read()], [player.Without()]);
        Assert.Equal(10, others.Resolve().EntityCount);
    }

    [Fact]
    public void FiltersDoNotShiftColumnIndices()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var player = world.RegisterComponent<PlayerTag>();

        world.Spawn(4, position, velocity, player);

        using var query = world.CreateQuery(
            [position.Write(), velocity.Read()],
            [player.With()]);

        Assert.Equal(2, query.ColumnCount);

        var chunk = query.Resolve()[0];
        Assert.Equal(4, chunk.GetSpan<Position>(0).Length);
        Assert.Equal(4, chunk.GetReadOnlySpan<Velocity>(1).Length);
    }

    [Fact]
    public void ContradictoryFiltersAreRejected()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        var error = Assert.Throws<AbyssException>(
            () => world.CreateQuery([position.Read()], [position.Without()]));

        Assert.Equal(AbyssStatus.ContradictoryFilter, error.Status);
    }

    // -----------------------------------------------------------------------------------------
    // Borrow ledger
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void BorrowCheckingIsOffByDefault()
    {
        using var world = World.Create();
        Assert.False(world.BorrowChecking);
    }

    [Fact]
    public void TwoLiveWritersOfTheSameColumnAreRejected()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        using var first = world.CreateQuery(position.Write());
        using var second = world.CreateQuery(position.Write());

        first.Resolve();

        var error = Assert.Throws<AbyssException>(() => second.Resolve());
        Assert.Equal(AbyssStatus.ConflictingBorrow, error.Status);
        Assert.Contains("write", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConcurrentReadersAreAllowed()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        using var first = world.CreateQuery(position.Read());
        using var second = world.CreateQuery(position.Read());

        first.Resolve();
        Assert.Equal(8, second.Resolve().EntityCount);
    }

    [Fact]
    public void AWriterExcludesAReader()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        using var writer = world.CreateQuery(position.Write());
        using var reader = world.CreateQuery(position.Read());

        writer.Resolve();
        Assert.Throws<AbyssException>(() => reader.Resolve());
    }

    /// <summary>
    /// The <c>using</c> pattern is the documented way to bound a borrow, so it has to actually
    /// work: disposing the chunk view must hand the column back.
    /// </summary>
    [Fact]
    public void DisposingTheChunkViewReleasesTheBorrow()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        using var first = world.CreateQuery(position.Write());
        using var second = world.CreateQuery(position.Write());

        using (var chunks = first.Resolve())
        {
            Assert.Equal(8, chunks.EntityCount);
            Assert.Throws<AbyssException>(() => second.Resolve());
        }

        // First's borrow ended with the scope, so second may now take the column.
        Assert.Equal(8, second.Resolve().EntityCount);
    }

    [Fact]
    public void ResolvingTheSameQueryRepeatedlyDoesNotSelfConflict()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        using var query = world.CreateQuery(position.Write());

        for (int frame = 0; frame < 5; frame++)
        {
            Assert.Equal(8, query.Resolve().EntityCount);
        }
    }

    /// <summary>
    /// A borrow is of a column, not of a component: the same component in two different tables is
    /// two different pieces of memory and cannot alias.
    /// </summary>
    /// <remarks>
    /// The ad-hoc counterpart of <see cref="ProvablyDisjointWritersAlsoRunTogether"/>. Filters
    /// keep each query to one table, so both may hold a writable span at once — and the overlap
    /// case below still fails, which is what says the check was narrowed rather than removed.
    /// </remarks>
    [Fact]
    public void WritersOfOneComponentInDifferentTablesCoexist()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        var player = world.RegisterComponent<PlayerTag>();
        var enemy = world.RegisterComponent<EnemyTag>();

        world.Spawn(8, position, player);
        world.Spawn(8, position, enemy);

        using var players = world.CreateQuery([position.Write()], [player.With()]);
        using var enemies = world.CreateQuery([position.Write()], [enemy.With()]);
        using var everything = world.CreateQuery(position.Write());

        Assert.Equal(8, players.Resolve().EntityCount);
        Assert.Equal(8, enemies.Resolve().EntityCount);

        // But a query spanning both tables overlaps each of them, so it is still refused.
        var error = Assert.Throws<AbyssException>(() => everything.Resolve());
        Assert.Equal(AbyssStatus.ConflictingBorrow, error.Status);
    }

    [Fact]
    public void DisjointComponentsNeverConflict()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(8, position, velocity);

        using var movers = world.CreateQuery(position.Write());
        using var readers = world.CreateQuery(velocity.Write());

        movers.Resolve();
        Assert.Equal(8, readers.Resolve().EntityCount);
    }

    [Fact]
    public void DisablingBorrowCheckingClearsOutstandingBorrows()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        using var first = world.CreateQuery(position.Write());
        using var second = world.CreateQuery(position.Write());

        first.Resolve();
        Assert.Throws<AbyssException>(() => second.Resolve());

        world.BorrowChecking = false;
        Assert.Equal(8, second.Resolve().EntityCount);
    }

    // -----------------------------------------------------------------------------------------
    // Resource borrows
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void TwoAdHocResourceBorrowsConflict()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var gravity = world.RegisterResource<Gravity>();
        world.InsertResource(gravity);

        using var held = world.BorrowResource(gravity);
        held.Value.Strength = 9.81f;

        var error = Assert.Throws<AbyssException>(() => world.BorrowResource(gravity));
        Assert.Equal(AbyssStatus.ConflictingResourceBorrow, error.Status);
    }

    /// <summary>
    /// The resource counterpart of <see cref="DisposingTheChunkViewReleasesTheBorrow"/>: the
    /// <c>using</c> pattern is what bounds the borrow, so it has to actually end it.
    /// </summary>
    [Fact]
    public void DisposingAResourceBorrowReleasesIt()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var gravity = world.RegisterResource<Gravity>();
        world.InsertResource(gravity);

        using (var first = world.BorrowResource(gravity))
        {
            first.Value.Strength = 3f;
            Assert.Throws<AbyssException>(() => world.BorrowResource(gravity));
        }

        using var second = world.BorrowResource(gravity);
        Assert.Equal(3f, second.Value.Strength);
    }

    /// <summary>
    /// The gap this closes. A system declaring <c>ResMut</c> holds the resource for its whole run,
    /// so ad-hoc code reaching for the same value while it runs is refused — where before it was
    /// handed a second reference to the same memory and nothing said so.
    /// </summary>
    [Fact]
    public void AnAdHocResourceReadIsRefusedWhileASystemHoldsIt()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var clock = world.RegisterResource<FrameClock>();
        world.InsertResource(clock);

        Exception? caught = null;

        using var schedule = new Schedule(world);
        schedule.Add(
            "Holder",
            [],
            default,
            [clock.Write()],
            context => caught = Record.Exception(() => _ = world.ResourceValue(clock).Ticks));

        schedule.Run(0.5f);

        var error = Assert.IsType<AbyssException>(caught);
        Assert.Equal(AbyssStatus.ConflictingResourceBorrow, error.Status);
    }

    /// <summary>
    /// What <see cref="World.ResourceValue{T}"/> checks, and what it does not.
    /// </summary>
    /// <remarks>
    /// It takes the borrow and gives it straight back, because the <c>ref</c> it returns can
    /// outlive any scope the world could impose. So two calls in a row both succeed even though
    /// the first reference is still usable. That is the documented limit, pinned here as
    /// behavior rather than left as prose — <see cref="World.BorrowResource{T}"/> is the API for
    /// when the borrow must last as long as the reference.
    /// </remarks>
    [Fact]
    public void ResourceValueChecksAtTheMomentOfTheCallAndNoLonger()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var gravity = world.RegisterResource<Gravity>();
        world.InsertResource(gravity);

        world.ResourceValue(gravity).Strength = 1f;
        Assert.Equal(1f, world.ResourceValue(gravity).Strength);
    }

    /// <summary>
    /// A system's resource borrows are scoped to its run, exactly as its component borrows are,
    /// so a schedule that touches the same resource every frame never collides with itself.
    /// </summary>
    [Fact]
    public void SystemResourceBorrowsAreScopedToTheRun()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var velocity = world.RegisterComponent<Velocity>();
        var gravity = world.RegisterResource<Gravity>();
        world.Spawn(8, velocity);
        world.InsertResource(gravity);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("First", [velocity.Write()], default, [gravity.Write()], static _ => { });
        schedule.Add("Second", [velocity.Write()], default, [gravity.Write()], static _ => { });

        for (int frame = 0; frame < 3; frame++)
        {
            schedule.Run(0.5f);
        }

        Assert.Empty(failures);
    }

    /// <summary>
    /// A system whose resources cannot be fetched must not strand the borrows its query already
    /// took — the two are acquired in sequence, and only the caller knows to unwind the first.
    /// </summary>
    /// <remarks>
    /// Without this, one system naming a resource nobody inserted would fail every other system
    /// touching its components, for the rest of the session rather than for one frame. The cause
    /// would be a long way from the symptom.
    /// </remarks>
    [Fact]
    public void AFailedResourceFetchDoesNotStrandTheQueryBorrow()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();

        // Registered so the system may declare it, never inserted so the fetch fails.
        var gravity = world.RegisterResource<Gravity>();
        world.Spawn(8, position);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("NeedsMissingResource", [position.Write()], default, [gravity.Write()], static _ => { });
        schedule.Add("Follows", [position.Write()], static _ => { });

        for (int frame = 0; frame < 3; frame++)
        {
            schedule.Run(0.5f);
        }

        Assert.Equal(3, failures.Count);
        Assert.All(failures, failure => Assert.Equal("NeedsMissingResource", failure.Name));
        Assert.All(failures, failure => Assert.False(failure.Executed));
    }

    // -----------------------------------------------------------------------------------------
    // System conflict analysis
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void SystemsTouchingDifferentComponentsDoNotConflict()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();

        var movement = world.RegisterSystem("Movement", [position.Write()]);
        var damage = world.RegisterSystem("Damage", [health.Write()]);

        // Three, not two: the engine registers transform propagation into every world before any
        // caller's system. It touches neither component here, so it conflicts with neither.
        Assert.Equal(3, world.SystemCount);
        Assert.True(world.AreCompatible(movement, damage));
        Assert.Empty(world.ComputeSystemConflicts());
    }

    [Fact]
    public void AWriterAndAReaderConflictAndTheComponentIsNamed()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();

        var movement = world.RegisterSystem("Movement", [position.Write(), velocity.Read()]);
        var render = world.RegisterSystem("Render", [position.Read()]);

        Assert.False(world.AreCompatible(movement, render));

        var conflicts = world.ComputeSystemConflicts();
        var conflict = Assert.Single(conflicts);

        Assert.Equal(movement, conflict.First);
        Assert.Equal(render, conflict.Second);
        Assert.False(conflict.IsTotal);
        Assert.Equal([position.Id], conflict.Components);

        // The diagnostic has to be readable, not just correct.
        Assert.Contains("conflict", conflict.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void MultipleReadersOfTheSameComponentAreCompatible()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        world.RegisterSystem("Render", [position.Read()]);
        world.RegisterSystem("Audio", [position.Read()]);
        world.RegisterSystem("Culling", [position.Read()]);

        Assert.Empty(world.ComputeSystemConflicts());
    }

    /// <summary>
    /// The payoff for supporting filters: two systems that both write <c>Position</c> are
    /// compatible when their filters prove they can never touch the same entity. A conflict
    /// check comparing only component sets would serialize these for no reason.
    /// </summary>
    [Fact]
    public void ProvablyDisjointWritersAreCompatible()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var player = world.RegisterComponent<PlayerTag>();
        var enemy = world.RegisterComponent<EnemyTag>();

        var players = world.RegisterSystem(
            "MovePlayers",
            [position.Write()],
            [player.With(), enemy.Without()]);

        var enemies = world.RegisterSystem(
            "MoveEnemies",
            [position.Write()],
            [enemy.With(), player.Without()]);

        Assert.True(
            world.AreCompatible(players, enemies),
            "writers over provably disjoint entities must not be reported as conflicting");
        Assert.Empty(world.ComputeSystemConflicts());
    }

    /// <summary>
    /// Being called compatible is worth nothing if the checker then refuses to let it happen.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the companion to <see cref="ProvablyDisjointWritersAreCompatible"/>, which only
    /// asked the analysis a question. Here the two systems actually run at the same time with the
    /// development-time ledger on — and before borrows were keyed by <c>(table, component)</c>,
    /// this failed: the checker rejected the exact case the engine advertises.
    /// </para>
    /// <para>
    /// The bodies linger so that the two really are in flight together. A sequential run would
    /// pass either way, because each system releases before the next resolves, which is why the
    /// gap survived as long as it did.
    /// </para>
    /// </remarks>
    [Fact]
    public void ProvablyDisjointWritersAlsoRunTogether()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        var player = world.RegisterComponent<PlayerTag>();
        var enemy = world.RegisterComponent<EnemyTag>();

        world.Spawn(8, position, player);
        world.Spawn(8, position, enemy);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        // Bodies that linger, so the two really are in flight at the same time rather than
        // merely permitted to be.
        static void Linger(SystemContext context) => Thread.Sleep(5);

        schedule.Add("MovePlayers", [position.Write()], [player.With(), enemy.Without()], Linger);
        schedule.Add("MoveEnemies", [position.Write()], [enemy.With(), player.Without()], Linger);

        for (int frame = 0; frame < 10; frame++)
        {
            schedule.RunParallel(0.5f);
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void OverlappingWritersStillConflict()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var player = world.RegisterComponent<PlayerTag>();
        var enemy = world.RegisterComponent<EnemyTag>();

        // Both could match an entity that is tagged as both, so the conflict stands.
        world.RegisterSystem("A", [position.Write()], [player.With()]);
        world.RegisterSystem("B", [position.Write()], [enemy.With()]);

        Assert.Single(world.ComputeSystemConflicts());
    }

    [Fact]
    public void EveryConflictingPairIsReportedExactlyOnce()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        world.RegisterSystem("A", [position.Write()]);
        world.RegisterSystem("B", [position.Write()]);
        world.RegisterSystem("C", [position.Write()]);

        var conflicts = world.ComputeSystemConflicts();

        Assert.Equal(3, conflicts.Count);
        Assert.All(conflicts, c => Assert.True(c.First.Value < c.Second.Value));
        Assert.Equal(3, conflicts.Select(c => (c.First, c.Second)).Distinct().Count());
    }

    [Fact]
    public void RegistrationRejectsWhatAQueryWouldReject()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        Assert.Throws<ArgumentException>(() => world.RegisterSystem("Empty", []));

        var duplicate = Assert.Throws<AbyssException>(
            () => world.RegisterSystem("Duplicate", [position.Read(), position.Write()]));
        Assert.Equal(AbyssStatus.DuplicateQueryTerm, duplicate.Status);

        var contradictory = Assert.Throws<AbyssException>(
            () => world.RegisterSystem("Contradictory", [position.Read()], [position.Without()]));
        Assert.Equal(AbyssStatus.ContradictoryFilter, contradictory.Status);
    }

    /// <summary>
    /// Clearing removes every system the caller registered, and keeps the engine's own.
    /// </summary>
    /// <remarks>
    /// Hot reload rebuilds the registry rather than editing it, but transform propagation is not
    /// the caller's to lose: a reload that silently dropped it would leave a world that looks fine
    /// until something moves.
    /// </remarks>
    [Fact]
    public void ClearingRemovesTheCallersSystemsAndKeepsTheEngines()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        int engineSystems = world.SystemCount;

        world.RegisterSystem("A", [position.Write()]);
        world.RegisterSystem("B", [position.Write()]);
        Assert.Single(world.ComputeSystemConflicts());

        world.ClearSystems();

        Assert.Equal(engineSystems, world.SystemCount);
        Assert.Empty(world.ComputeSystemConflicts());
    }

    [Fact]
    public void UnknownSystemIdsAreReported()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var known = world.RegisterSystem("Known", [position.Write()]);

        var error = Assert.Throws<AbyssException>(
            () => world.AreCompatible(known, new SystemId(99)));
        Assert.Equal(AbyssStatus.SystemNotRegistered, error.Status);
    }

    /// <summary>Marker component; C# has no zero-sized struct, so this is one byte.</summary>
    public struct PlayerTag
    {
        public byte Value;
    }

    /// <summary>Marker component.</summary>
    public struct EnemyTag
    {
        public byte Value;
    }
}
