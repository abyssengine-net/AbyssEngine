using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Project Settings' Multiplayer in the editor: read as a game opens, written as each setting changes, the players held
/// to what Play plays with, and left alone where the file cannot be read.
/// </summary>
public sealed class MultiplayerSettingsViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-multiplayer-vm-{Guid.NewGuid():N}");

    public MultiplayerSettingsViewModelTests() => Directory.CreateDirectory(_game);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// With no game nothing changes; a game opened plays alone until set otherwise, each change written, the players held
    /// to 1 to 4, and Play given a copy that the page's changes do not reach.
    /// </summary>
    [Fact]
    public void AGameOpenedIsItsSettingsAndEachChangeWritten()
    {
        var multiplayer = new MultiplayerSettingsViewModel();
        Assert.Equal("There is no game open, whose players these would be", multiplayer.WhyNot);
        multiplayer.SetPlayersInPlay(3);
        Assert.Equal(1, multiplayer.PlayersInPlay);

        multiplayer.Open(_game);
        Assert.Null(multiplayer.WhyNot);
        Assert.Equal((1, true), (multiplayer.PlayersInPlay, multiplayer.ConnectAutomatically));
        Assert.False(File.Exists(MultiplayerSettings.FileIn(_game)));

        multiplayer.SetPlayersInPlay(3);
        multiplayer.SetConnectAutomatically(false);
        multiplayer.SetThroughRelay(true);
        MultiplayerSettings written = MultiplayerSettings.Read(_game);
        Assert.Equal((3, false, true), (written.PlayersInPlay, written.ConnectAutomatically, written.ThroughRelay));
        Assert.True(multiplayer.ThroughRelay);

        multiplayer.SetSimulatedPing(5000);
        multiplayer.SetSimulatedLoss(-3);
        Assert.Equal((2000, 0), (multiplayer.SimulatedPing, multiplayer.SimulatedLoss));
        multiplayer.SetSimulatedLoss(10);
        Assert.Equal(10, MultiplayerSettings.Read(_game).SimulatedLoss);

        MultiplayerSettings played = multiplayer.Current;
        multiplayer.SetPlayersInPlay(9);
        Assert.Equal(4, multiplayer.PlayersInPlay);
        multiplayer.SetPlayersInPlay(-1);
        Assert.Equal(1, multiplayer.PlayersInPlay);
        Assert.Equal(3, played.PlayersInPlay);
    }

    /// <summary>A file that cannot be read is said, left as it is, and changes nothing.</summary>
    [Fact]
    public void AFileThatCannotBeReadIsLeftAlone()
    {
        string file = MultiplayerSettings.FileIn(_game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "not json");

        var multiplayer = new MultiplayerSettingsViewModel();
        multiplayer.Open(_game);
        Assert.StartsWith("settings/multiplayer.json could not be read", multiplayer.Problem, StringComparison.Ordinal);
        multiplayer.SetPlayersInPlay(2);
        Assert.Equal(1, multiplayer.PlayersInPlay);
        Assert.Equal("not json", File.ReadAllText(file));
    }
}
