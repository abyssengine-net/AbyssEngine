namespace Abyss.Core.Tests;

/// <summary>
/// The process's session on disk, as the editor and a built game begin it: what the log says written to a file of
/// its own, the sessions before that never ended found and said, and a session ended well leaving no marker behind.
/// </summary>
/// <remarks>
/// The session is the process's, and this is the only test that begins one. A session that never ended is made by
/// hand, a marker no process holds, as a crashed one leaves; the engine's own tests in <c>session/tests.rs</c> crash
/// nothing either.
/// </remarks>
public sealed class SessionLogTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("abyss-session-").FullName;

    public void Dispose()
    {
        SessionLog.End();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A session begun finds the one before that never ended, its log, version, beginning and freeze as its marker
    /// says them; writes what the log says to its own file; and, ended, deletes its marker, so the next finds none.
    /// </summary>
    [Fact]
    public void ASessionFindsTheOneThatNeverEndedAndEndsWell()
    {
        string crashed = Path.Combine(_folder, "player-2026-11-21-08-00-00.log");
        File.WriteAllText(crashed, "the last line before the crash\n");
        File.WriteAllText(
            Path.Combine(_folder, "player-2026-11-21-08-00-00.session"),
            "version=Space Race 1.2, AbyssEngine 0.6.1\nstarted=1795248000000\nlog=player-2026-11-21-08-00-00.log\nfroze=1\n");

        Assert.Null(SessionLog.Path);
        IReadOnlyList<EndedSession> ended = SessionLog.Begin(_folder, "player", "Space Race 1.3, AbyssEngine 0.6.2");

        EndedSession before = Assert.Single(ended);
        Assert.Equal(crashed, before.Log);
        Assert.Equal("Space Race 1.2, AbyssEngine 0.6.1", before.Version);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1795248000000), before.Started);
        Assert.True(before.Froze);
        Assert.Equal(ended, SessionLog.Ended);

        string path = Assert.IsType<string>(SessionLog.Path);
        Assert.Equal(_folder, Path.GetDirectoryName(path));
        Assert.StartsWith("player-", Path.GetFileName(path), StringComparison.Ordinal);
        string marker = Path.ChangeExtension(path, ".session");
        Assert.True(File.Exists(marker));

        string said = $"the hatch is open {Guid.NewGuid():N}";
        Log.Write(LogSeverity.Info, "hatch", said);
        SessionLog.Flush();
        string written = Read(path);
        Assert.StartsWith("Space Race 1.3, AbyssEngine 0.6.2 on ", written, StringComparison.Ordinal);
        Assert.Contains($"INFO  hatch: {said}", written, StringComparison.Ordinal);

        SessionLog.End();
        Assert.Null(SessionLog.Path);
        Assert.False(File.Exists(marker));
        Assert.True(File.Exists(path));
        Assert.Empty(SessionLog.Begin(_folder, "player", "Space Race 1.3, AbyssEngine 0.6.2"));
    }

    /// <summary>
    /// A built game's session is begun in <c>logs</c> of the player's data folder once there is one, its first line
    /// the game's name and version, with what was said before it; with no folder yet, none is.
    /// </summary>
    [Fact]
    public void AGamesSessionIsInThePlayersDataOnceThereIsSome()
    {
        using World world = World.Create();
        Player.BeginSession(world, "Space Race", "1.3");
        Assert.Null(SessionLog.Path);

        string said = $"the window opened {Guid.NewGuid():N}";
        Log.Write(LogSeverity.Info, "player", said);
        world.Preferences.UseFolder(_folder);
        Player.BeginSession(world, "Space Race", "1.3");

        string path = Assert.IsType<string>(SessionLog.Path);
        Assert.Equal(System.IO.Path.Combine(_folder, Player.LogsFolder), System.IO.Path.GetDirectoryName(path));
        string written = Read(path);
        Assert.StartsWith($"Space Race 1.3, AbyssEngine {EngineVersion.Current} on ", written, StringComparison.Ordinal);
        Assert.Contains($"INFO  player: {said}", written, StringComparison.Ordinal);
    }

    private static string Read(string path)
    {
        using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(read);
        return reader.ReadToEnd();
    }
}
