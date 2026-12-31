using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace Abyss.Core.Tests;

/// <summary>
/// The host's side of the Profiler's frames: the C# systems' runs and the sections of the game's
/// code, each under the system or section it ran in, those of the game's own threads apart, written
/// as the host's records once a frame, with the names they give told once a session.
/// </summary>
[Collection(ProfilerCollection.Name)]
public sealed partial class ProfilerTests
{
    private const float Dt = 1f / 60f;

    /// <summary>A line of a host record, read back.</summary>
    private sealed record Line(int Number, int Parent, string Name, byte Kind, ProfileRole Role, bool Background, ulong Ns, int Calls, long Allocated)
    {
        public bool Section => Role == ProfileRole.Section;

        public bool Flow => Role == ProfileRole.Flow;

        public bool Engine => Role == ProfileRole.Engine;
    }

    /// <summary>What a host record told: its frame, what it counted and its lines.</summary>
    private sealed record Told(ulong Frame, ulong GameNs, ulong InterfaceNs, int Entities, int Collections0, IReadOnlyList<Line> Lines);

    /// <summary>The host's records, read as the editor reads them: names kept from one read to the next.</summary>
    private sealed class Reader
    {
        public List<string> Names { get; } = [];

        public int NameRecords { get; private set; }

        public Told Read(byte[] records)
        {
            Told? told = null;
            ReadOnlySpan<byte> rest = records;
            while (!rest.IsEmpty)
            {
                byte kind = rest[0];
                int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(rest[1..]);
                ReadOnlySpan<byte> body = rest.Slice(ProfileRecord.Header, length);
                rest = rest[(ProfileRecord.Header + length)..];
                if (kind == ProfileRecord.HostNames)
                {
                    Assert.Equal((uint)Names.Count, BinaryPrimitives.ReadUInt32LittleEndian(body));
                    uint count = BinaryPrimitives.ReadUInt32LittleEndian(body[4..]);
                    body = body[8..];
                    for (uint at = 0; at < count; at++)
                    {
                        int size = BinaryPrimitives.ReadUInt16LittleEndian(body);
                        Names.Add(Encoding.UTF8.GetString(body.Slice(2, size)));
                        body = body[(2 + size)..];
                    }

                    NameRecords++;
                    Assert.True(body.IsEmpty);
                    continue;
                }

                Assert.Equal(ProfileRecord.Host, kind);
                told = Host(body);
            }

            return Assert.IsType<Told>(told);
        }

        private Told Host(ReadOnlySpan<byte> body)
        {
            ulong frame = BinaryPrimitives.ReadUInt64LittleEndian(body);
            ulong game = BinaryPrimitives.ReadUInt64LittleEndian(body[8..]);
            ulong face = BinaryPrimitives.ReadUInt64LittleEndian(body[16..]);
            int entities = (int)BinaryPrimitives.ReadUInt32LittleEndian(body[40..]);
            int young = (int)BinaryPrimitives.ReadUInt32LittleEndian(body[48..]);
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(body[60..]);
            body = body[64..];
            var lines = new List<Line>();
            for (uint at = 0; at < count; at++)
            {
                lines.Add(new Line(
                    (int)BinaryPrimitives.ReadUInt32LittleEndian(body),
                    (int)BinaryPrimitives.ReadUInt32LittleEndian(body[4..]) - 1,
                    Names[(int)BinaryPrimitives.ReadUInt32LittleEndian(body[8..])],
                    body[12],
                    (ProfileRole)body[13],
                    (body[14] & HostProfile.BackgroundFlag) != 0,
                    BinaryPrimitives.ReadUInt64LittleEndian(body[15..]),
                    (int)BinaryPrimitives.ReadUInt32LittleEndian(body[23..]),
                    (long)BinaryPrimitives.ReadUInt64LittleEndian(body[27..])));
                body = body[35..];
            }

            Assert.True(body.IsEmpty, "read to its end");
            return new Told(frame, game, face, entities, young, lines);
        }
    }

    private static HostFrame Counted(int young = 0) => new(3_000_000, 4_000_000, 1 << 20, 1 << 28, 12, 5, young, 0, 0);

    /// <summary>Keeps the thread busy for <paramref name="ms"/> milliseconds, which a sleep on Windows may overrun many times over.</summary>
    private static void Spin(double ms)
    {
        long until = Stopwatch.GetTimestamp() + (long)(ms * Stopwatch.Frequency / 1000);
        while (Stopwatch.GetTimestamp() < until)
        {
            Thread.SpinWait(20);
        }
    }

    /// <summary>
    /// A section opened in a system is under it, one opened in that section under the section; one
    /// opened outside every system is on its own; each counts its runs, its time and what it
    /// allocated, inside the time of what it is under.
    /// </summary>
    [Fact]
    public void ASectionIsUnderTheSystemThatRanIt()
    {
        using var world = World.Create();
        var profile = new HostProfile();
        using var schedule = new Schedule(world) { Timings = profile };
        schedule.Add("Think", [], _ =>
        {
            for (int path = 0; path < 2; path++)
            {
                using (Profiler.Section("Pathfinding"))
                {
                    using (Profiler.Section("Open list"))
                    {
                        Thread.Sleep(2);
                        GC.KeepAlive(new byte[4096]);
                    }
                }
            }
        });

        Told told;
        profile.Start();
        try
        {
            schedule.Run(Dt);
            using (Profiler.Section("Saving"))
            {
                Thread.Sleep(1);
            }

            told = new Reader().Read(profile.Finish(7, 1, Counted()));
        }
        finally
        {
            profile.Stop();
        }

        Assert.Equal((7ul, 3_000_000ul, 4_000_000ul, 12), (told.Frame, told.GameNs, told.InterfaceNs, told.Entities));
        Line think = Assert.Single(told.Lines, line => line.Name == "Think");
        Line path = Assert.Single(told.Lines, line => line.Name == "Pathfinding");
        Line open = Assert.Single(told.Lines, line => line.Name == "Open list");
        Line saving = Assert.Single(told.Lines, line => line.Name == "Saving");
        Assert.Equal((-1, false, 1), (think.Parent, think.Section, think.Calls));
        Assert.Equal((think.Number, true, 2), (path.Parent, path.Section, path.Calls));
        Assert.Equal((path.Number, true, 2), (open.Parent, open.Section, open.Calls));
        Assert.Equal((-1, true, 1), (saving.Parent, saving.Section, saving.Calls));

        Assert.True(open.Ns >= 4_000_000, $"slept 2 ms twice: {open}");
        Assert.True(path.Ns >= open.Ns && think.Ns >= path.Ns, "each inside what it is under");
        Assert.True(open.Allocated >= 8192, $"allocated 4 KB twice: {open}");
        Assert.True(think.Allocated >= open.Allocated);
        Assert.All(told.Lines, line => Assert.Equal(HostProfile.Scripts, line.Kind));
    }

    /// <summary>
    /// A section left open as its system ends is let go, and the next system's are under that
    /// system; a section disposed twice counts once; while nothing records, a section is nothing.
    /// </summary>
    [Fact]
    public void ASectionLeftOpenIsLetGoWithItsSystem()
    {
        using var world = World.Create();
        var profile = new HostProfile();
        using var schedule = new Schedule(world) { Timings = profile };
        SystemId leaks = schedule.Add("Leaks", [], _ => Profiler.Section("Forgotten"));
        SystemId next = schedule.Add("After", [], _ =>
        {
            ProfilerSection twice = Profiler.Section("Twice");
            ProfilerSection copy = twice;
            twice.Dispose();
            copy.Dispose();
        });
        schedule.RunBefore(leaks, next);

        ProfilerSection nothing = Profiler.Section("Before");
        nothing.Dispose();

        Told told;
        profile.Start();
        try
        {
            schedule.Run(Dt);
            told = new Reader().Read(profile.Finish(1, 1, Counted()));
        }
        finally
        {
            profile.Stop();
        }

        Assert.DoesNotContain(told.Lines, line => line.Name is "Forgotten" or "Before");
        Line after = Assert.Single(told.Lines, line => line.Name == "After");
        Line twiceLine = Assert.Single(told.Lines, line => line.Name == "Twice");
        Assert.Equal((after.Number, 1), (twiceLine.Parent, twiceLine.Calls));
        Assert.Null(HostProfile.Active);
        Assert.Throws<ArgumentNullException>(() => Profiler.Section(null!));
    }

    /// <summary>
    /// Each frame's lines are what ran since the last was written; the names are told once a
    /// session, and again once another starts; what was timed of a frame the engine did not time
    /// is let go.
    /// </summary>
    [Fact]
    public void NamesAreToldOnceASession()
    {
        var profile = new HostProfile();
        var reader = new Reader();
        ISystemTimings timings = profile;
        timings.Ran(new SystemTiming("Move", null, false, 100, 0));
        Told first = reader.Read(profile.Finish(1, 1, Counted(young: 2)));
        timings.Ran(new SystemTiming("Move", null, true, 100, 0));
        timings.Ran(new SystemTiming("Move", null, false, 100, 0));
        Told second = reader.Read(profile.Finish(2, 1, Counted()));

        Assert.Equal(1, reader.NameRecords);
        Assert.Equal(1, Assert.Single(first.Lines).Calls);
        Assert.Equal(2, first.Collections0);
        Assert.Equal(2, Assert.Single(second.Lines).Calls);

        timings.Ran(new SystemTiming("Move", null, false, 100, 0));
        profile.LetGo();
        Assert.Empty(reader.Read(profile.Finish(3, 1, Counted())).Lines);

        var again = new Reader();
        timings.Ran(new SystemTiming("Move", null, false, 100, 0));
        Assert.Equal("Move", Assert.Single(again.Read(profile.Finish(1, 2, Counted())).Lines).Name);
    }

    /// <summary>
    /// A section opened on a thread of the game's own is a background one, as is one opened in it,
    /// and one on the frame's thread outside every system is not. One still open as a frame is
    /// written is counted up to then with no run, and in the frame it ends in only for what it ran
    /// since, its run counted there.
    /// </summary>
    [Fact]
    public void ASectionOnABackgroundThreadIsCountedApartFromTheFrame()
    {
        var profile = new HostProfile();
        var reader = new Reader();
        using var inside = new ManualResetEventSlim();
        using var written = new ManualResetEventSlim();
        Told first;
        Told second;
        long before;
        long after;
        profile.Start();
        try
        {
            var worker = new Thread(() =>
            {
                using (Profiler.Section("Generating"))
                {
                    using (Profiler.Section("Noise"))
                    {
                        Thread.Sleep(2);
                    }

                    inside.Set();
                    written.Wait();
                    Thread.Sleep(2);
                }
            });
            worker.Start();
            Assert.True(inside.Wait(TimeSpan.FromSeconds(10)));
            using (Profiler.Section("Saving"))
            {
                Thread.Sleep(1);
            }

            before = Stopwatch.GetTimestamp();
            first = reader.Read(profile.Finish(1, 1, Counted()));
            written.Set();
            Assert.True(worker.Join(TimeSpan.FromSeconds(10)));
            after = Stopwatch.GetTimestamp();
            second = reader.Read(profile.Finish(2, 1, Counted()));
        }
        finally
        {
            profile.Stop();
        }

        Line generating = Assert.Single(first.Lines, line => line.Name == "Generating");
        Line noise = Assert.Single(first.Lines, line => line.Name == "Noise");
        Line saving = Assert.Single(first.Lines, line => line.Name == "Saving");
        Assert.Equal((-1, true, true, 0), (generating.Parent, generating.Section, generating.Background, generating.Calls));
        Assert.Equal((generating.Number, true, 1), (noise.Parent, noise.Background, noise.Calls));
        Assert.Equal((-1, false, 1), (saving.Parent, saving.Background, saving.Calls));
        Assert.True(generating.Ns >= noise.Ns && noise.Ns >= 2_000_000, $"running up to the frame: {generating}");

        Line rest = Assert.Single(second.Lines);
        ulong since = (ulong)((after - before) * 1e9 / Stopwatch.Frequency);
        Assert.Equal((generating.Number, 1), (rest.Number, rest.Calls));
        Assert.InRange(rest.Ns, 2_000_000ul, since);
    }

    /// <summary>
    /// A section in a parallel system's slices is under the system whichever thread ran the slice:
    /// the pool's threads run a slice as its system, as the system's own thread does.
    /// </summary>
    [Fact]
    public void ASectionInAParallelSystemsSlicesIsUnderTheSystem()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(64, position);
        var threads = new ConcurrentDictionary<int, bool>();
        using var another = new ManualResetEventSlim(false);
        int started = 0;
        var profile = new HostProfile();
        using var schedule = new Schedule(world) { Timings = profile };
        schedule.SystemFailed = failure => throw failure.Exception;
        schedule.Add("Flock", [position.Write()], context =>
            context.ForEachChunkParallel(
                (Chunk _, in SystemContext _) =>
                {
                    using (Profiler.Section("Neighbors"))
                    {
                        threads.TryAdd(Environment.CurrentManagedThreadId, true);
                        if (threads.Count > 1)
                        {
                            another.Set();
                        }

                        // The first slice keeps its thread until another thread takes a slice: the system's
                        // own thread takes slices too, and with the pool busy, as when test projects run
                        // side by side, it could run them all before a queued helper starts.
                        if (Interlocked.Exchange(ref started, 1) == 0)
                        {
                            another.Wait(TimeSpan.FromSeconds(30));
                        }

                        Thread.Sleep(1);
                    }
                },
                minimumSlice: 1));

        Told told;
        profile.Start();
        try
        {
            schedule.Run(Dt);
            told = new Reader().Read(profile.Finish(1, 1, Counted()));
        }
        finally
        {
            profile.Stop();
        }

        // A slice at least a row, and about four a core.
        int size = Math.Max(1, (64 + (Environment.ProcessorCount * 4) - 1) / (Environment.ProcessorCount * 4));
        Assert.True(threads.Count > 1, "the slices ran on more than one thread");
        Line flock = Assert.Single(told.Lines, line => line.Name == "Flock");
        Line neighbors = Assert.Single(told.Lines, line => line.Name == "Neighbors");
        Assert.Equal((flock.Number, false, (64 + size - 1) / size), (neighbors.Parent, neighbors.Background, neighbors.Calls));
    }

    /// <summary>
    /// A flow's code is a line of its own under its name, from a profile started while it goes on:
    /// each frame what it ran as its awaits came back, a section opened in it under it. One whose
    /// await comes back inside another's code is that time alone, out of the other's; a section in
    /// a task a flow started is a background one; a section a flow left open is let go as it waits.
    /// </summary>
    [Fact]
    public void AFlowsCodeIsALineOfItsOwn()
    {
        using var world = World.Create();
        var profile = new HostProfile();
        using var schedule = new Schedule(world);
        var opened = new TaskCompletionSource();
        using var baked = new ManualResetEventSlim();
        Task? baking = null;
        schedule.AddFlow("Waves", async flow =>
        {
            while (true)
            {
                await flow.NextFrame();
                using (Profiler.Section("Spawning"))
                {
                    Spin(2);
                }

                // The door's await comes back in here, on this thread, before this goes on.
                opened.TrySetResult();
                baking ??= Task.Run(() =>
                {
                    using (Profiler.Section("Baking"))
                    {
                        Spin(1);
                    }

                    baked.Set();
                });
                _ = Profiler.Section("Forgotten");
            }
        });
        schedule.AddFlow("Door", async flow =>
        {
            await opened.Task;
            Spin(20);
        });
        schedule.Started();

        Told first;
        Told second;
        var reader = new Reader();
        profile.Start();
        try
        {
            world.StepAsync(Dt);
            Assert.True(baked.Wait(TimeSpan.FromSeconds(10)));
            using (Profiler.Section("Saving"))
            {
                Spin(1);
            }

            first = reader.Read(profile.Finish(1, 1, Counted()));
            world.StepAsync(Dt);
            second = reader.Read(profile.Finish(2, 1, Counted()));
        }
        finally
        {
            profile.Stop();
        }

        Line waves = Assert.Single(first.Lines, line => line.Name == "Waves");
        Line door = Assert.Single(first.Lines, line => line.Name == "Door");
        Line spawning = Assert.Single(first.Lines, line => line.Name == "Spawning");
        Assert.Equal((-1, HostProfile.Scripts, true, false, 1), (waves.Parent, waves.Kind, waves.Flow, waves.Section, waves.Calls));
        Assert.Equal((-1, true, 1), (door.Parent, door.Flow, door.Calls));
        Assert.Equal((waves.Number, true, false, false), (spawning.Parent, spawning.Section, spawning.Flow, spawning.Background));
        Assert.True(door.Ns >= 20_000_000, $"spun 20 ms: {door.Ns}");
        Assert.True(waves.Ns >= spawning.Ns && spawning.Ns >= 2_000_000, $"spun 2 ms: {spawning.Ns} of {waves.Ns}");
        Assert.True(waves.Ns < 20_000_000, $"the door's 20 ms are its own: {waves.Ns}");

        Assert.NotNull(baking);
        Line bakingLine = Assert.Single(first.Lines, line => line.Name == "Baking");
        Assert.Equal((-1, true), (bakingLine.Parent, bakingLine.Background));
        Assert.Equal(-1, Assert.Single(first.Lines, line => line.Name == "Saving").Parent);
        Assert.DoesNotContain(first.Lines, line => line.Name == "Forgotten");

        Assert.Equal(1, Assert.Single(second.Lines, line => line.Name == "Waves").Calls);
        Assert.DoesNotContain(second.Lines, line => line.Name == "Door");
    }

    /// <summary>
    /// The engine's own steps of the game's frame are parts of their own: the interface's and the
    /// async code's, the latter without the time of the flows whose code it ran. A part opened in
    /// another is under it, and in its time; a section opened in a part is under it.
    /// </summary>
    [Fact]
    public void TheEnginesStepsArePartsOfTheirOwn()
    {
        using var world = World.Create();
        var profile = new HostProfile();
        using var schedule = new Schedule(world);
        schedule.AddFlow("Waves", async flow =>
        {
            while (true)
            {
                await flow.NextFrame();
                Spin(20);
            }
        });
        schedule.Started();

        Told told;
        profile.Start();
        try
        {
            world.StepAsync(Dt);
            using (HostProfile.Part("Outer"))
            {
                Spin(1);
                using (HostProfile.Part("Inner"))
                {
                    using (Profiler.Section("Inside"))
                    {
                        Spin(2);
                    }
                }
            }

            told = new Reader().Read(profile.Finish(1, 1, Counted()));
        }
        finally
        {
            profile.Stop();
        }

        Line ui = Assert.Single(told.Lines, line => line.Name == "UI");
        Line async = Assert.Single(told.Lines, line => line.Name == "Async code");
        Line waves = Assert.Single(told.Lines, line => line.Name == "Waves");
        Assert.Equal((-1, true, false, 1), (ui.Parent, ui.Engine, ui.Section, ui.Calls));
        Assert.Equal((-1, true, 1), (async.Parent, async.Engine, async.Calls));
        Assert.Equal((-1, true, false), (waves.Parent, waves.Flow, waves.Engine));
        Assert.True(waves.Ns >= 20_000_000, $"spun 20 ms: {waves.Ns}");
        Assert.True(async.Ns < 20_000_000, $"the flow's 20 ms are its own: {async.Ns}");

        Line outer = Assert.Single(told.Lines, line => line.Name == "Outer");
        Line inner = Assert.Single(told.Lines, line => line.Name == "Inner");
        Line inside = Assert.Single(told.Lines, line => line.Name == "Inside");
        Assert.Equal((-1, true, inner.Number, true), (outer.Parent, outer.Engine, inside.Parent, inside.Section));
        Assert.Equal((outer.Number, true, 1), (inner.Parent, inner.Engine, inner.Calls));
        Assert.True(inner.Ns >= inside.Ns && inside.Ns >= 2_000_000, $"spun 2 ms: {inside.Ns} of {inner.Ns}");
        Assert.True(outer.Ns >= inner.Ns + 1_000_000, $"spun 1 ms more: {outer.Ns} of {inner.Ns}");
    }

    /// <summary>The physics packages' plugins' systems are physics; everything else of the game's, scripts.</summary>
    [Fact]
    public void ThePhysicsPackagesSystemsArePhysics()
    {
        Assert.Equal(HostProfile.Physics, HostProfile.KindOf(typeof(Abyss.Physics2D.ProfilerTests.StepPlugin)));
        Assert.Equal(HostProfile.Scripts, HostProfile.KindOf(typeof(ProfilerTests)));
        Assert.Equal(HostProfile.Scripts, HostProfile.KindOf(null));
    }
}
