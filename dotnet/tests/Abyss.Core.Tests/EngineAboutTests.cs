namespace Abyss.Core.Tests;

/// <summary>What the editor's Help ▸ About says of the engine a world runs, read across the boundary.</summary>
public sealed class EngineAboutTests
{
    /// <summary>A world that draws nothing names the Bevy it is built on and no graphics adapter.</summary>
    [Fact]
    public void AWorldThatDrawsNothingNamesItsBevyAlone()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });

        EngineAbout about = world.About();
        Assert.Equal("0.20.1", about.Bevy);
        Assert.Null(about.Adapter);
        Assert.Null(about.Backend);
    }
}
