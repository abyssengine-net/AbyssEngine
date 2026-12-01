namespace Abyss.Core.Tests;

/// <summary>
/// The engine's log: what a script, the scheduler and Bevy itself say, read back from C#.
/// </summary>
/// <remarks>
/// The log is the process's, and every other test in the run is writing to it too. So each test
/// here starts a reader where the log is now and marks what it says with something nobody else
/// would write, then looks for that - which is also the property a second reader relies on.
/// </remarks>
public sealed class LogTests
{
    private static string Marker() => Guid.NewGuid().ToString("N");

    /// <summary>Everything the reader has not read yet, of what carries the marker.</summary>
    private static List<LogEntry> Said(LogReader reader, string marker)
    {
        var read = new List<LogEntry>();
        reader.Read(read);
        return [.. read.Where(entry => entry.Message.Contains(marker, StringComparison.Ordinal))];
    }

    /// <summary>A script's message comes back with how serious it was and who said it, in order.</summary>
    [Fact]
    public void AScriptsMessagesComeBackAsTheyWereSaid()
    {
        LogReader reader = LogReader.FromNow();
        string marker = Marker();

        Log.Warning($"the door is locked {marker}");
        Log.Error($"the key is gone {marker}");
        Log.Write(LogSeverity.Info, "inventory", $"picked up a lamp {marker}");

        List<LogEntry> said = Said(reader, marker);

        Assert.Equal(
            [
                (LogSeverity.Warning, Log.Game, $"the door is locked {marker}"),
                (LogSeverity.Error, Log.Game, $"the key is gone {marker}"),
                (LogSeverity.Info, "inventory", $"picked up a lamp {marker}"),
            ],
            said.Select(entry => (entry.Severity, entry.Source, entry.Message)));

        Assert.True(said[0].Sequence < said[1].Sequence && said[1].Sequence < said[2].Sequence);
        Assert.InRange(said[0].Time, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Equal(said[2].Sequence, reader.Position);
    }

    /// <summary>
    /// An interpolated message arrives as the string it would have made, formats, alignment and
    /// text longer than its buffer starts with and all; and saying one every frame makes no garbage.
    /// </summary>
    [Fact]
    public void AnInterpolatedMessageArrivesAsItsStringWouldAndMakesNoGarbage()
    {
        LogReader reader = LogReader.FromNow();
        string marker = Marker();
        int score = 1250;
        double seconds = 3.25;
        string longer = new('x', 3000);

        Log.Info($"{marker} [{score,6}|{"left",-6}|{'é'}] in {seconds:F1} s");
        Log.Error($"{marker} {longer}{score}");
        Log.Write(LogSeverity.Warning, "inventory", $"{marker} {score:N0}");

        Assert.Equal(
            [
                (LogSeverity.Info, Log.Game, $"{marker} [  1250|left  |é] in {seconds:F1} s"),
                (LogSeverity.Error, Log.Game, $"{marker} {longer}1250"),
                (LogSeverity.Warning, "inventory", $"{marker} {score:N0}"),
            ],
            Said(reader, marker).Select(entry => (entry.Severity, entry.Source, entry.Message)));

        for (int frame = 0; frame < 3; frame++)
        {
            Log.Info($"{marker} frame {frame} in {seconds:F1} s");
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 50; frame++)
        {
            Log.Info($"{marker} frame {frame} in {seconds:F1} s");
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal($"{marker} frame 49 in {seconds:F1} s", Said(reader, marker)[^1].Message);
    }

    /// <summary>
    /// A message longer than the reader's buffer arrives whole, lines and all.
    /// </summary>
    /// <remarks>
    /// The engine says how long an entry is and copies it only if it fits, so a reader that did not
    /// grow and ask again would lose exactly the messages worth reading - the ones with a stack
    /// trace in them.
    /// </remarks>
    [Fact]
    public void AMessageLongerThanTheBufferArrivesWhole()
    {
        LogReader reader = LogReader.FromNow();
        string marker = Marker();
        string message = marker + string.Concat(Enumerable.Range(0, 400).Select(line => $"\n   at Frame{line}()"));

        Log.Error(message);

        Assert.Equal(message, Assert.Single(Said(reader, marker)).Message);
    }

    /// <summary>Text in any script survives the trip, and a broken string does not break the log.</summary>
    [Fact]
    public void TextInAnyScriptSurvives()
    {
        LogReader reader = LogReader.FromNow();
        string marker = Marker();

        Log.Info($"Привет, 世界, 🎮 {marker}");

        // A lone surrogate is not text; it arrives as the replacement character rather than as
        // bytes the engine would refuse.
        Log.Info($"half a pair: \ud83c {marker}");

        Assert.Equal(
            [$"Привет, 世界, 🎮 {marker}", $"half a pair: {(char)0xFFFD} {marker}"],
            Said(reader, marker).Select(entry => entry.Message));
    }

    /// <summary>Two readers each read everything; neither takes anything from the other.</summary>
    [Fact]
    public void TwoReadersDoNotTakeFromEachOther()
    {
        LogReader first = LogReader.FromNow();
        LogReader second = LogReader.FromNow();
        string marker = Marker();

        Log.Info(marker);

        Assert.Single(Said(first, marker));
        Assert.Single(Said(second, marker));
        Assert.Empty(Said(first, marker));
    }

    /// <summary>A reader made with no position reads what was said before it existed.</summary>
    /// <remarks>What a log panel opened after the engine started wants.</remarks>
    [Fact]
    public void AReaderFromTheStartReadsWhatCameBeforeIt()
    {
        string marker = Marker();
        Log.Info(marker);

        Assert.Single(Said(new LogReader(), marker));
    }

    /// <summary>
    /// A system that throws, with nothing handling it, is an error in the log from the scheduler.
    /// </summary>
    /// <remarks>
    /// Not on standard error alone, which an editor cannot show.
    /// </remarks>
    [Fact]
    public void AFailingSystemNobodyHandlesIsAnErrorInTheLog()
    {
        using World world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(1, position);

        LogReader reader = LogReader.FromNow();
        string marker = Marker();

        using var schedule = new Schedule(world);
        schedule.Add($"Explodes{marker}", [position.Write()], _ => throw new InvalidOperationException("boom"));
        schedule.Run(1f / 60f);

        LogEntry failure = Assert.Single(Said(reader, marker));
        Assert.Equal(LogSeverity.Error, failure.Severity);
        Assert.Equal(Schedule.LogSource, failure.Source);
        Assert.Contains("boom", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// What Bevy says reaches C#: an asset that is not there is an error from its asset server.
    /// </summary>
    /// <remarks>
    /// Before the engine kept a log this went nowhere - Bevy's messages are dropped when nothing is
    /// listening - and a missing texture was a state to poll for and nothing else.
    /// </remarks>
    [Fact]
    public void BevysOwnErrorsReachTheLog()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(AppContext.BaseDirectory, "assets")) });

        LogReader reader = LogReader.FromNow();
        string marker = Marker();
        ImageId image = world.LoadImage($"textures/{marker}.png");

        var said = new List<LogEntry>();
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        // Both, because they are not the same moment: the loader says so as it fails, and the
        // state follows at the next frame's asset events.
        while ((said.Count == 0 || world.StateOf(image) != AssetState.Failed) && DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();
            said.AddRange(Said(reader, marker));
            Thread.Sleep(2);
        }

        LogEntry missing = Assert.Single(said);
        Assert.Equal(LogSeverity.Error, missing.Severity);
        Assert.Equal("bevy_asset::server", missing.Source);
        Assert.Contains("Path not found", missing.Message, StringComparison.Ordinal);
        Assert.Equal(AssetState.Failed, world.StateOf(image));
    }

    /// <summary>A severity the log does not have is refused before it reaches the engine.</summary>
    [Fact]
    public void ASeverityTheLogDoesNotHaveIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Log.Write((LogSeverity)7, "game", "?"));
        Assert.Throws<ArgumentOutOfRangeException>(() => Log.Write((LogSeverity)1, "game", "?"));
    }
}
