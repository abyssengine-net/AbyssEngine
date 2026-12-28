using System.Buffers.Binary;
using System.Text;

namespace Abyss.Core.Tests;

/// <summary>
/// The host's side of the Profiler's frames: the C# systems' runs and the sections of the game's
/// code, each under the system or section it ran in, written as the host's records once a frame,
/// with the names they give told once a session.
/// </summary>
public sealed class ProfilerTests
{
    private const float Dt = 1f / 60f;

    /// <summary>A line of a host record, read back.</summary>
    private sealed record Line(int Number, int Parent, string Name, byte Kind, bool Section, ulong Ns, int Calls, long Allocated);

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
                    (body[13] & HostProfile.SectionFlag) != 0,
                    BinaryPrimitives.ReadUInt64LittleEndian(body[14..]),
                    (int)BinaryPrimitives.ReadUInt32LittleEndian(body[22..]),
                    (long)BinaryPrimitives.ReadUInt64LittleEndian(body[26..])));
                body = body[34..];
            }

            Assert.True(body.IsEmpty, "read to its end");
            return new Told(frame, game, face, entities, young, lines);
        }
    }

    private static HostFrame Counted(int young = 0) => new(3_000_000, 4_000_000, 1 << 20, 1 << 28, 12, 5, young, 0, 0);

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

    /// <summary>The physics packages' plugins' systems are physics; everything else of the game's, scripts.</summary>
    [Fact]
    public void ThePhysicsPackagesSystemsArePhysics()
    {
        Assert.Equal(HostProfile.Physics, HostProfile.KindOf(typeof(Abyss.Physics2D.ProfilerTests.StepPlugin)));
        Assert.Equal(HostProfile.Scripts, HostProfile.KindOf(typeof(ProfilerTests)));
        Assert.Equal(HostProfile.Scripts, HostProfile.KindOf(null));
    }
}
