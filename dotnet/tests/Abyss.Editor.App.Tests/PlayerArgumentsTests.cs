using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// What a build tells MSBuild of what its profile makes of Player that the build reads from <c>player.json</c> itself:
/// Optimize For and Culture Data, each where the profile sets it, over the file's.
/// </summary>
public sealed class PlayerArgumentsTests
{
    /// <summary>A profile that sets neither tells nothing, and the file says; one that sets one tells it, either way.</summary>
    [Fact]
    public void AProfilesOptimizeAndCultureDataGoOverPlayersFile()
    {
        var profile = new BuildProfile("win64", "Windows", "Windows");
        Assert.Empty(GameProject.PlayerArguments(profile));

        profile.Player.Set(PlayerField.Optimize, "size");
        profile.Player.Set(PlayerField.CultureData, false);
        Assert.Equal(["-p:AbyssPlayerOptimize=size", "-p:AbyssPlayerCultureData=false"], GameProject.PlayerArguments(profile));

        profile.Player.Set(PlayerField.Optimize, "speed");
        profile.Player.Remove(PlayerField.CultureData);
        Assert.Equal(["-p:AbyssPlayerOptimize=speed"], GameProject.PlayerArguments(profile));
    }
}
