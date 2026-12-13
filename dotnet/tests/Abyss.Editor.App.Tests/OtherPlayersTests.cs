using Abyss.Core;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The players Play plays with besides the editor's: none for one player, and none, said, where the game has not been
/// built into a program; each the program built beside the game's assembly.
/// </summary>
public sealed class OtherPlayersTests
{
    /// <summary>One player is the editor's alone: nothing started, nothing hosted, nothing said.</summary>
    [Fact]
    public void OnePlayerIsTheEditorsAlone()
    {
        using World world = World.Create();
        var notes = new List<string>();
        OtherPlayers.Start(world, new MultiplayerSettings(), Path.Combine(Path.GetTempPath(), "Game.dll"), Path.GetTempPath(), notes);
        Assert.Empty(notes);
        Assert.False(world.Network.IsActive);
    }

    /// <summary>A game with no program built plays alone, which is said, and hosts nothing.</summary>
    [Fact]
    public void AGameNotBuiltPlaysAloneAndSaysSo()
    {
        using World world = World.Create();
        var notes = new List<string>();
        var three = new MultiplayerSettings { PlayersInPlay = 3 };

        OtherPlayers.Start(world, three, built: null, Path.GetTempPath(), notes);
        OtherPlayers.Start(world, three, Path.Combine(Path.GetTempPath(), $"no-such-game-{Guid.NewGuid():N}.dll"), Path.GetTempPath(), notes);

        Assert.Equal(2, notes.Count);
        Assert.All(notes, note => Assert.StartsWith("the game has not been built into a program yet", note, StringComparison.Ordinal));
        Assert.False(world.Network.IsActive);
        OtherPlayers.Stop();
    }

    /// <summary>
    /// A line of another player's log is said by its level: an error as an error, a warning as a warning, the rest as
    /// information, without its time; a line of another shape whole, and a blank one not at all.
    /// </summary>
    [Fact]
    public void AnotherPlayersLogIsSaidByItsLevel()
    {
        Assert.Equal((LogSeverity.Error, "abyss_core::net: the network stopped"), OtherPlayers.Read("2026-12-09T10:00:00.123456Z ERROR abyss_core::net: the network stopped"));
        Assert.Equal((LogSeverity.Warning, "game: low on ammo"), OtherPlayers.Read("2026-12-09T10:00:00Z  WARN game: low on ammo"));
        Assert.Equal((LogSeverity.Info, "abyss_net::link: joined the server as player 2"), OtherPlayers.Read("2026-12-09T10:00:00Z  INFO abyss_net::link: joined the server as player 2"));
        Assert.Equal((LogSeverity.Info, "Unhandled exception. System.Exception: boom"), OtherPlayers.Read("Unhandled exception. System.Exception: boom"));
        Assert.Null(OtherPlayers.Read("   "));
    }

    /// <summary>
    /// Players joining a host through the relay wait while the relay opens its game, join by the code once the relay gave
    /// it, and join on this computer once the relay will not have the game.
    /// </summary>
    [Fact]
    public void PlayersThroughTheRelayJoinByItsCodeOrOnThisComputer()
    {
        Assert.Null(OtherPlayers.Joining(NetRelayStatus.Opening, null, 7777));
        Assert.Null(OtherPlayers.Joining(NetRelayStatus.Open, null, 7777));
        Assert.Equal(["--code", "K7Q2MX"], OtherPlayers.Joining(NetRelayStatus.Open, "K7Q2MX", 7777) ?? []);
        NetRelayStatus[] refused = [NetRelayStatus.None, NetRelayStatus.Busy, NetRelayStatus.Unreachable, NetRelayStatus.Lost, NetRelayStatus.OtherVersion, NetRelayStatus.UnknownProject, NetRelayStatus.OverAllowance];
        Assert.All(refused, status => Assert.Equal(["--join", "127.0.0.1:7777"], OtherPlayers.Joining(status, null, 7777) ?? []));
    }

    /// <summary>The program is the assembly's name: an executable beside it on Windows, a file of no extension elsewhere.</summary>
    [Fact]
    public void TheProgramIsBesideTheAssembly()
    {
        string built = Path.Combine("bin", "Debug", "net10.0", "Space Race.dll");
        string expected = OperatingSystem.IsWindows()
            ? Path.Combine("bin", "Debug", "net10.0", "Space Race.exe")
            : Path.Combine("bin", "Debug", "net10.0", "Space Race");
        Assert.Equal(expected, OtherPlayers.ProgramOf(built));
    }
}
