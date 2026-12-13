namespace Abyss.Core.Tests;

/// <summary>
/// How the editor plays a networked game (<c>settings/multiplayer.json</c>), and a built game started serving or joining
/// by its command line, as the editor's other players are.
/// </summary>
public sealed class MultiplayerSettingsTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-multiplayer-settings-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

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
        catch (DirectoryNotFoundException)
        {
            // Nothing was written.
        }
    }

    private World Game()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Application.Start(new PlayerSettings(), "Multiplayer Settings Tests", inEditor: false);
        return world;
    }

    /// <summary>A game with no file plays alone and connects by itself; what is written is read back, a number of players held to 1 to 4.</summary>
    [Fact]
    public void SettingsAreWrittenAndReadBack()
    {
        MultiplayerSettings none = MultiplayerSettings.Read(_game);
        Assert.Equal((1, true), (none.PlayersInPlay, none.ConnectAutomatically));

        Assert.False(none.ThroughRelay);
        new MultiplayerSettings { PlayersInPlay = 3, ConnectAutomatically = false, ThroughRelay = true, SimulatedPing = 150, SimulatedLoss = 5 }.Write(_game);
        MultiplayerSettings read = MultiplayerSettings.Read(_game);
        Assert.Equal((3, false, true, 150, 5), (read.PlayersInPlay, read.ConnectAutomatically, read.ThroughRelay, read.SimulatedPing, read.SimulatedLoss));
        MultiplayerSettings held = MultiplayerSettings.Parse("""{ "abyssMultiplayer": 1, "simulatedPing": 9000, "simulatedLoss": 90 }""");
        Assert.Equal((2000, 50), (held.SimulatedPing, held.SimulatedLoss));

        Assert.Equal(4, MultiplayerSettings.Parse("""{ "abyssMultiplayer": 1, "playersInPlay": 9 }""").PlayersInPlay);
        Assert.Equal(1, MultiplayerSettings.Parse("""{ "abyssMultiplayer": 1, "playersInPlay": 0 }""").PlayersInPlay);
        Assert.Throws<FormatException>(() => MultiplayerSettings.Parse("""{ "abyssMultiplayer": 1, "playersInPlay": "two" }"""));
        Assert.Throws<FormatException>(() => MultiplayerSettings.Parse("not json"));
    }

    /// <summary>A worse network made on purpose is from no time to twenty seconds a round trip, and loses none to all of it.</summary>
    [Fact]
    public void AWorseNetworkIsWithinReason()
    {
        World world = Game();
        world.Network.Simulate(0.2f, 0.1f);
        Assert.Equal((0.2f, 0.1f), (world.Network.SimulatedPing, world.Network.SimulatedLoss));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Network.Simulate(-1f, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Network.Simulate(30f, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Network.Simulate(0f, 1.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Network.Simulate(float.NaN, 0f));
        world.Network.Simulate(0f, 0f);
        Assert.Equal((0f, 0f), (world.Network.SimulatedPing, world.Network.SimulatedLoss));
    }

    /// <summary>
    /// A built game hosts, serves or joins as its command line says before its code runs, on the port it gives; one that
    /// cannot is said, and plays on with no network.
    /// </summary>
    [Fact]
    public void TheCommandLineStartsTheNetwork()
    {
        World host = Game();
        Player.StartNetwork(host, ["--host", "--port", "0"]);
        Assert.True(host.Network.IsHost);
        Assert.NotEqual(GameNetwork.DefaultPort, host.Network.Port);

        World server = Game();
        Player.StartNetwork(server, ["--serve", "--port", "0"]);
        Assert.True(server.Network.IsServer && !server.Network.IsClient);

        World player = Game();
        Player.StartNetwork(player, ["--join", $"127.0.0.1:{host.Network.Port}"]);
        Assert.True(player.Network.IsClient && !player.Network.IsServer);

        World alone = Game();
        Player.StartNetwork(alone, ["--pack", "game.abypack"]);
        Assert.False(alone.Network.IsActive);
        Assert.Equal((0f, 0f), (alone.Network.SimulatedPing, alone.Network.SimulatedLoss));
        Player.StartNetwork(alone, ["--ping", "120", "--loss", "5"]);
        Assert.Equal((0.12f, 0.05f), (alone.Network.SimulatedPing, alone.Network.SimulatedLoss));
        Assert.False(alone.Network.IsActive);
        Player.StartNetwork(alone, ["--join", "no such machine.invalid"]);
        Assert.False(alone.Network.IsActive);
    }
}
