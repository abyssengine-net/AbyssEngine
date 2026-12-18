namespace Abyss.Steam.Tests;

/// <summary>
/// Valve's library as the package ships it for this platform: it loads from beside the game, and has
/// every entry the package calls, found without connecting to the Steam client.
/// </summary>
public sealed class NativeSteamTests
{
    /// <summary>The library loads, and each entry of SDK 1.65 the package calls is in it.</summary>
    [Fact]
    public void ValvesLibraryHasEveryEntryThePackageCalls()
    {
        var steam = new NativeSteam();

        Assert.True(steam.Load(), steam.Missing);
        Assert.Null(steam.Missing);
        Assert.True(steam.Load());
    }
}
