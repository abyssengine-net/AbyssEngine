using System.Diagnostics;
using System.Numerics;
using System.Text;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// The game's clock: Time settings written, read and refused; a frame loop running a schedule's
/// fixed systems on the game's fixed clock, with the step, after the game's first frame, each step numbered; a time
/// scale of zero holding the game's time; a fixed step that throws; a schedule's fixed systems as
/// a schedule of their own; and a game playing with the settings its pack or its folders hold.
/// </summary>
public sealed class GameTimeTests : IDisposable
{
    private static readonly Vector4 Red = new(1f, 0f, 0f, 1f);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-time-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A game starts at sixty steps a second, frames of a third of a second at most, at the speed
    /// time passes; its settings are written and read back, and numbers no clock can be given refused.
    /// </summary>
    [Fact]
    public void TimeSettingsAreWrittenReadAndHeldToWhatAClockCanBeGiven()
    {
        var made = new TimeSettings();
        Assert.Equal((1.0 / 60.0, 1.0 / 3.0, 1.0), (made.FixedTimestep, made.MaximumAllowedTimestep, made.TimeScale));
        Assert.Equal(60.0, made.FixedRate, 9);
        Assert.Null(made.WhyNot());

        var given = new TimeSettings { FixedTimestep = 0.02, MaximumAllowedTimestep = 0.1, TimeScale = 0.5 };
        TimeSettings read = TimeSettings.Parse(given.ToJson());
        Assert.Equal((0.02, 0.1, 0.5), (read.FixedTimestep, read.MaximumAllowedTimestep, read.TimeScale));
        Assert.Contains("\"abyssTime\": 1", given.ToJson(), StringComparison.Ordinal);

        string home = Path.Combine(_root, "game");
        Assert.Equal(1.0 / 60.0, TimeSettings.Read(home).FixedTimestep);
        given.Write(home);
        Assert.Equal(0.02, TimeSettings.Read(home).FixedTimestep);
        Assert.True(File.Exists(Path.Combine(home, "settings", "time.json")));

        Assert.Equal(1.0, TimeSettings.Parse("""{"abyssTime": 1}""").TimeScale);
        Assert.Throws<FormatException>(() => TimeSettings.Parse("""{"abyssTime": 2}"""));
        Assert.Throws<FormatException>(() => TimeSettings.Parse("""{"fixedTimestep": 0.02}"""));
        Assert.Throws<FormatException>(() => TimeSettings.Parse("""{"abyssTime": 1, "fixedTimestep": 0}"""));
        Assert.Throws<FormatException>(() => TimeSettings.Parse("""{"abyssTime": 1, "fixedTimestep": 0.1, "maximumAllowedTimestep": 0.05}"""));
        Assert.Throws<FormatException>(() => TimeSettings.Parse("""{"abyssTime": 1, "timeScale": -1}"""));
        Assert.Throws<FormatException>(() => TimeSettings.Parse("""{"abyssTime": 1, "timeScale": "fast"}"""));
        Assert.Contains("maximum allowed timestep", new TimeSettings { MaximumAllowedTimestep = 2 }.WhyNot(), StringComparison.Ordinal);
        Assert.Contains("time scale", new TimeSettings { TimeScale = 101 }.WhyNot(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A world is given its settings, its clock read from them before a frame says more, and its time
    /// scale set from code; what no clock can be given is refused, and the world keeps what it had.
    /// </summary>
    [Fact]
    public void AWorldIsGivenItsSettingsAndRefusesWhatNoClockCanBe()
    {
        using World world = World.Create();
        Assert.False(world.Time.HasClock);
        Assert.Equal(1f, world.Time.Scale);

        world.UseTimeSettings(new TimeSettings { FixedTimestep = 0.02, TimeScale = 0.5 });
        Assert.Equal((0.02f, 0.5f), (world.Time.FixedDeltaTime, world.Time.Scale));

        world.Time.Scale = 2f;
        Assert.Equal(2f, world.Time.Scale);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Time.Scale = -1f);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Time.Scale = float.NaN);
        Assert.Throws<ArgumentException>(() => world.UseTimeSettings(new TimeSettings { FixedTimestep = 5 }));
        Assert.Equal((0.02f, 2f), (world.Time.FixedDeltaTime, world.Time.Scale));
    }

    /// <summary>
    /// A world whose loop the engine runs has a clock, the game's time read from it each frame; its
    /// fixed systems run on the fixed clock, each step given the step, and read the step from the
    /// world's time while it runs - none of them before the game's first frame.
    /// </summary>
    [Fact]
    public void AFrameLoopRunsTheFixedSystemsOnTheGamesClock()
    {
        using World world = World.Create();
        world.UseTimeSettings(new TimeSettings { FixedTimestep = 0.01 });
        using var schedule = new Schedule(world);
        var ran = new List<string>();
        var steps = new List<(float Given, float Read, bool Stepping)>();
        schedule.Add("Frame", [world.Transform().Read()], _ => ran.Add("frame"));
        schedule.Fixed.Add("Step", [world.Transform().Read()], context =>
        {
            ran.Add("step");
            steps.Add((context.DeltaTime, world.Time.DeltaTime, world.Time.InFixedStep));
        });

        bool clocked = true;
        float largest = 0f;
        var clock = Stopwatch.StartNew();
        world.RunFrameLoop(
            _ =>
            {
                clocked &= world.Time.HasClock && !world.Time.InFixedStep && world.Time.FixedDeltaTime == 0.01f;
                largest = Math.Max(largest, world.Time.DeltaTime);
                schedule.Run(world.Time.DeltaTime);
                return steps.Count >= 10 || clock.Elapsed > TimeSpan.FromSeconds(10);
            },
            schedule.RunFixed);

        Assert.True(steps.Count >= 10, $"{steps.Count} steps in ten seconds");
        Assert.All(steps, step => Assert.Equal((0.01f, 0.01f, true), step));
        Assert.Equal("frame", ran[0]);
        Assert.True(clocked);
        Assert.InRange(largest, 0f, (1f / 3f) + 1e-6f);
    }

    /// <summary>
    /// At a time scale of zero the game's time stands still, whether the project's settings say it
    /// or the game's code: no fixed step is taken, and no frame moves it on.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATimeScaleOfNoughtHoldsTheGamesTime(bool bySettings)
    {
        using World world = World.Create();
        world.UseTimeSettings(new TimeSettings { FixedTimestep = 0.005, TimeScale = bySettings ? 0 : 1 });
        if (!bySettings)
        {
            world.Time.Scale = 0f;
        }

        using var schedule = new Schedule(world);
        int steps = 0;
        float moved = 0f;
        float passed = 0f;
        schedule.Fixed.Add("Step", [world.Transform().Read()], _ => steps++);

        var clock = Stopwatch.StartNew();
        world.RunFrameLoop(
            _ =>
            {
                schedule.Run(world.Time.DeltaTime);
                moved += world.Time.DeltaTime;
                passed += world.Time.UnscaledDeltaTime;
                return clock.ElapsedMilliseconds > 100;
            },
            schedule.RunFixed);

        Assert.Equal((0, 0f), (steps, moved));
        Assert.True(passed > 0.05f, $"{passed} s really passed");
    }

    /// <summary>A fixed step that throws stops the loop, as a frame that throws does, and the exception comes back out.</summary>
    [Fact]
    public void AnExceptionInAFixedStepStopsTheLoopAndIsRethrown()
    {
        using World world = World.Create();
        var clock = Stopwatch.StartNew();

        var error = Assert.Throws<InvalidOperationException>(() => world.RunFrameLoop(
            _ => clock.Elapsed > TimeSpan.FromSeconds(10),
            _ => throw new NotSupportedException("the step failed")));

        Assert.IsType<NotSupportedException>(error.InnerException);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "stopped by the step, not by the frame");
    }

    /// <summary>
    /// A schedule's fixed systems are a schedule of their own, which is its own fixed systems: run by
    /// <see cref="Schedule.RunFixed"/> with the step, and only once the schedule has run a frame; and
    /// with no engine's clock, the world's time says it is in the step while they run, its fixed clock
    /// moved on by each step, as the engine's would.
    /// </summary>
    [Fact]
    public void AScheduleKeepsItsFixedSystemsAsAScheduleOfTheirOwn()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        Schedule stepped = schedule.Fixed;
        Assert.Same(stepped, schedule.Fixed);
        Assert.Same(stepped, stepped.Fixed);
        Assert.True(stepped.IsFixed);
        Assert.False(schedule.IsFixed);

        var deltas = new List<float>();
        var read = new List<(bool, float, double)>();
        stepped.Add("Step", [world.Transform().Read()], context =>
        {
            deltas.Add(context.DeltaTime);
            read.Add((world.Time.InFixedStep, world.Time.DeltaTime, Math.Round(world.Time.ElapsedTime, 4)));
        });

        schedule.RunFixed(0.02f);
        Assert.Empty(deltas);
        schedule.Run(0.1f);
        Assert.Empty(deltas);

        schedule.RunFixed(0.02f);
        schedule.RunFixed(0.02f);
        stepped.RunFixed(0.5f);
        Assert.Equal([0.02f, 0.02f, 0.5f], deltas);
        Assert.Equal(3, stepped.Frame);
        Assert.Equal([(true, 0.02f, 0.02), (true, 0.02f, 0.04), (true, 0.5f, 0.54)], read);
        Assert.False(world.Time.InFixedStep);
        Assert.Equal(0f, world.Time.DeltaTime);
    }

    /// <summary>
    /// Each fixed step the engine takes reads its own number from the world's time, counting from 1, and a frame reads
    /// how many were taken before it: a whole number a server and its players name a step by.
    /// </summary>
    [Fact]
    public void EachFixedStepReadsItsOwnNumber()
    {
        using World world = World.Create();
        world.UseTimeSettings(new TimeSettings { FixedTimestep = 0.01 });
        using var schedule = new Schedule(world);
        var numbers = new List<long>();
        var frames = new List<(long Read, int Taken)>();
        schedule.Add("Frame", [world.Transform().Read()], _ => frames.Add((world.Time.FixedSteps, numbers.Count)));
        schedule.Fixed.Add("Step", [world.Transform().Read()], _ => numbers.Add(world.Time.FixedSteps));

        var clock = Stopwatch.StartNew();
        world.RunFrameLoop(
            _ =>
            {
                schedule.Run(world.Time.DeltaTime);
                return numbers.Count >= 10 || clock.Elapsed > TimeSpan.FromSeconds(10);
            },
            schedule.RunFixed);

        Assert.True(numbers.Count >= 10, $"{numbers.Count} steps in ten seconds");
        Assert.Equal(Enumerable.Range(1, numbers.Count).Select(number => (long)number), numbers);
        Assert.All(frames, frame => Assert.Equal(frame.Taken, frame.Read));
    }

    /// <summary>Fixed steps taken with no engine's clock - a test's own - are numbered as the engine numbers them.</summary>
    [Fact]
    public void FixedStepsTakenWithNoClockAreNumberedToo()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        var numbers = new List<long>();
        schedule.Fixed.Add("Step", [world.Transform().Read()], _ => numbers.Add(world.Time.FixedSteps));

        schedule.Run(0.1f);
        schedule.RunFixed(0.02f);
        schedule.RunFixed(0.02f);
        schedule.RunFixed(0.02f);

        Assert.Equal([1L, 2L, 3L], numbers);
    }

    /// <summary>The clock crosses as a record laid out as the engine writes it (<c>time.rs</c>'s own test): the count last, after the flag.</summary>
    [Fact]
    public unsafe void TheClockIsLaidOutAsTheEngineWritesIt()
    {
        NativeFrameTime time = default;
        byte* start = (byte*)&time;

        Assert.Equal(28, (byte*)&time.Clocked - start);
        Assert.Equal(32, (byte*)&time.FixedSteps - start);
        Assert.Equal(40, sizeof(NativeFrameTime));
    }

    /// <summary>
    /// What is given to a schedule's fixed systems that is the schedule's is the schedule's: a plugin
    /// built into it, which it stops once, and a fixed system's failure, told where its own are; what
    /// they draw is drawn with what it does; and they go with it.
    /// </summary>
    [Fact]
    public void WhatTheFixedSystemsAreGivenIsTheSchedules()
    {
        using World world = World.Create();
        var schedule = new Schedule(world) { DrawsGizmos = true };
        var plugin = new Counting();
        Assert.Same(schedule, schedule.Fixed.AddPlugin(plugin));
        Assert.Same(schedule, plugin.Into);

        var failures = new List<SystemFailure>();
        schedule.SystemFailed = failures.Add;
        schedule.Fixed.Add("Throws", [world.Transform().Read()], _ => throw new InvalidOperationException("no"));
        schedule.Fixed.Add("Draws", [world.Transform().Read()], context => context.Gizmos.Line(Vector3.Zero, Vector3.UnitX, Red));
        schedule.Run(0f);
        schedule.RunFixed(0.01f);
        Assert.Equal("no", Assert.Single(failures).Exception.Message);

        List<GizmoSegment> lines = [];
        Assert.Equal(1, schedule.Drawn(lines));
        schedule.DrawsGizmos = false;
        Assert.False(schedule.Fixed.DrawsGizmos);

        Schedule stepped = schedule.Fixed;
        schedule.Dispose();
        Assert.Equal(1, plugin.Stopped);
        Assert.Throws<ObjectDisposedException>(() => stepped.Run(0.01f));
    }

    /// <summary>
    /// A game plays with the clock its pack or its folders hold; one with none at sixty steps a
    /// second, and one that cannot be read at that too, saying why as it starts.
    /// </summary>
    [Fact]
    public void AGamePlaysWithTheClockItsPackOrItsFoldersHold()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);
        Assert.Equal(1.0 / 60.0, Player.Plan(home, []).Time.FixedTimestep);

        new TimeSettings { FixedTimestep = 0.02 }.Write(home);
        PlayerStart folders = Player.Plan(home, []);
        Assert.Equal((0.02, (string?)null), (folders.Time.FixedTimestep, folders.TimeProblem));

        string beside = Path.Combine(home, Pack.Main);
        Packed(beside, new TimeSettings { TimeScale = 0.5 }.ToJson());
        Assert.Equal(0.5, Player.Plan(home, []).Time.TimeScale);

        string broken = Path.Combine(_root, "broken.abypack");
        Packed(broken, """{"abyssTime": 9}""");
        PlayerStart refused = Player.Plan(home, ["--pack", broken]);
        Assert.Equal(1.0, refused.Time.TimeScale);
        Assert.Contains("version 9", refused.TimeProblem, StringComparison.Ordinal);

        File.Delete(beside);
        File.WriteAllText(TimeSettings.FileIn(home), "not json");
        PlayerStart unread = Player.Plan(home, []);
        Assert.NotNull(unread.TimeProblem);

        using World world = World.Create();
        LogReader reader = LogReader.FromNow();
        Player.UseTime(world, folders);
        Assert.Equal(0.02f, world.Time.FixedDeltaTime);
        Player.UseTime(world, unread);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("settings/time.json could not be read, so the game takes sixty fixed steps a second", StringComparison.Ordinal));
        Assert.Equal(1f / 60f, world.Time.FixedDeltaTime);
    }

    private static void Packed(string path, string time)
    {
        using PackWriter writer = PackWriter.Create(path, AssetGuid.Parse("00112233445566778899aabbccddeeff"));
        writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(new BuildSettings().ToJson()));
        writer.Add(AssetGuid.None, 7, PackEntryKind.Settings, TimeSettings.PathName, Encoding.UTF8.GetBytes(time));
        writer.Finish();
    }

    /// <summary>A plugin that says where it was built and how often it was stopped.</summary>
    private sealed class Counting : IPlugin
    {
        public Schedule? Into { get; private set; }

        public int Stopped { get; private set; }

        public void Build(Schedule schedule) => Into = schedule;

        public void Stopping(World world) => Stopped++;
    }
}
