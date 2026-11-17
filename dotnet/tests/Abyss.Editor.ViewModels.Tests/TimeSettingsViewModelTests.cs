using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Project Settings' Time in the editor: read as a game opens and told to the world, written as
/// each number is let go of, held to what a clock can be given, told again at Play and Stop, and
/// left alone where it cannot be read.
/// </summary>
public sealed class TimeSettingsViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-time-settings-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public TimeSettingsViewModelTests() => Directory.CreateDirectory(Path.Combine(_game, "assets"));

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Project()
    {
        World world = World.Create();
        _worlds.Add(world);
        return world;
    }

    /// <summary>
    /// A game opened is its settings, told to the world; one with none has sixty steps a second and
    /// writes nothing until they change; each change is written and told, held to what a clock can be
    /// given; with no game, nothing changes.
    /// </summary>
    [Fact]
    public void AGameOpenedIsItsClockToldAndEachChangeWritten()
    {
        World world = Project();
        var engine = new Counting(world);
        var time = new TimeSettingsViewModel(engine);
        Assert.Equal("There is no game open, whose clock this would be", time.WhyNot);
        time.SetFixedTimestep(0.02);
        Assert.Equal(1.0 / 60.0, time.FixedTimestep);

        time.Open(_game);
        Assert.Equal(1, engine.Posted);
        Assert.Null(time.WhyNot);
        Assert.Equal((1.0 / 60.0, 1.0 / 3.0, 1.0), (time.FixedTimestep, time.MaximumAllowedTimestep, time.TimeScale));
        Assert.Equal(60.0, time.FixedRate, 9);
        Assert.False(File.Exists(TimeSettings.FileIn(_game)));
        time.Open(_game);
        Assert.Equal(1, engine.Posted);

        time.SetFixedTimestep(0.02);
        Assert.Equal(2, engine.Posted);
        Assert.Equal(0.02, TimeSettings.Read(_game).FixedTimestep);
        Assert.Equal(0.02f, world.Time.FixedDeltaTime);
        Assert.Equal(50.0, time.FixedRate, 9);

        // Held: a step from a ten-thousandth of a second to a second, a largest frame no shorter than
        // a step, made as long as a longer step, and a scale from 0 to 100.
        time.SetFixedTimestep(5.0);
        Assert.Equal((1.0, 1.0), (time.FixedTimestep, time.MaximumAllowedTimestep));
        time.SetFixedTimestep(0.0);
        Assert.Equal(0.0001, time.FixedTimestep);
        time.SetMaximumAllowedTimestep(0.00001);
        Assert.Equal(0.0001, time.MaximumAllowedTimestep);
        time.SetMaximumAllowedTimestep(0.25);
        time.SetTimeScale(-3.0);
        Assert.Equal(0.0, time.TimeScale);
        time.SetTimeScale(500.0);
        Assert.Equal(100.0, time.TimeScale);
        time.SetTimeScale(0.5);

        int posted = engine.Posted;
        time.SetTimeScale(0.5);
        time.SetFixedTimestep(double.NaN);
        Assert.Equal(posted, engine.Posted);

        TimeSettings written = TimeSettings.Read(_game);
        Assert.Equal((0.0001, 0.25, 0.5), (written.FixedTimestep, written.MaximumAllowedTimestep, written.TimeScale));
        Assert.Equal(0.5f, world.Time.Scale);

        // A game's code changes its time scale as it plays; Play and Stop put the project's back.
        world.Time.Scale = 3f;
        time.Retell();
        Assert.Equal(0.5f, world.Time.Scale);
    }

    /// <summary>A file that cannot be read is left as it is: the page says why and changes nothing, and the world has sixty steps a second.</summary>
    [Fact]
    public void AnUnreadableFileIsLeftAlone()
    {
        World world = Project();
        string file = TimeSettings.FileIn(_game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{"abyssTime": 7}""");

        var time = new TimeSettingsViewModel(new Counting(world));
        time.Open(_game);
        Assert.Contains("could not be read", time.Problem, StringComparison.Ordinal);
        Assert.Equal(time.Problem, time.WhyNot);

        time.SetTimeScale(0.25);
        Assert.Equal(1.0, time.TimeScale);
        Assert.Equal("""{"abyssTime": 7}""", File.ReadAllText(file));
        Assert.Equal(1f / 60f, world.Time.FixedDeltaTime);
    }

    private sealed class Counting(World world) : IEngineGateway
    {
        public int Posted { get; private set; }

        public void Post(Action<World> work)
        {
            Posted++;
            work(world);
        }
    }
}
