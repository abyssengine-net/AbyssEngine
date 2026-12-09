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
