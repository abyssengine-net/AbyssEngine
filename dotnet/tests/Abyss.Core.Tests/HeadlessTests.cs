using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Abyss.Core.Tests;

/// <summary>
/// A game played with no window, renderer or sound - a built game started with <c>--headless</c>, as a dedicated server
/// is run - and a game on a computer stopped by its terminal or its system.
/// </summary>
public sealed class HeadlessTests
{
    /// <summary>The option is the argument itself, wherever it is among the others.</summary>
    [Fact]
    public void TheCommandLineSaysWhetherItIsHeadless()
    {
        Assert.True(Player.IsHeadless(["--pack", "game.abypack", "--headless"]));
        Assert.True(Player.IsHeadless(["--headless"]));
        Assert.False(Player.IsHeadless(["--pack", "--headless.abypack"]));
        Assert.False(Player.IsHeadless([]));
    }

    /// <summary>With no window there is no renderer to present into it and no sound to hear: the game's assets alone.</summary>
    [Fact]
    public void AGameWithNoWindowHasItsAssetsAlone()
    {
        string home = Path.Combine(Path.GetTempPath(), "headless-game");
        var start = new PlayerStart(home, null, new BuildSettings(), new PlayerSettings());

        WorldSetup headless = Player.SetupFor(null, start);
        Assert.Null(headless.Window);
        Assert.Null(headless.Rendering);
        Assert.False(headless.Audio);
        Assert.Equal(Path.Combine(home, "assets"), headless.Assets?.Root);

        WorldSetup windowed = Player.SetupFor(new WindowSetup("Game"), start);
        Assert.NotNull(windowed.Window);
        Assert.NotNull(windowed.Rendering);
        Assert.True(windowed.Audio);
    }

    /// <summary>Its frames are capped at its fixed rate, each about one step, within what a cap can say.</summary>
    [Theory]
    [InlineData(1.0 / 60.0, 60)]
    [InlineData(0.02, 50)]
    [InlineData(1.0 / 59.94, 60)]
    [InlineData(1.0, 1)]
    [InlineData(TimeSettings.ShortestStep, GameDisplay.MostFrames)]
    public void ItsFramesAreCappedAtItsFixedRate(double step, int cap) =>
        Assert.Equal(cap, Player.HeadlessFrameCap(new TimeSettings { FixedTimestep = step }));

    /// <summary>
    /// A world with no window is held to its cap as one with a window is, so a game with no display to pace it does not
    /// take a whole core: 26 frames at 50 a second are 25 fiftieths of a second apart.
    /// </summary>
    [Fact]
    public void AWorldWithNoWindowKeepsToItsCap()
    {
        using World world = World.Create(new WorldSetup());
        world.Display.Start(FullscreenMode.Windowed, vsync: false, applies: true, 50);

        int frames = 0;
        var clock = Stopwatch.StartNew();
        world.RunFrameLoop(_ => ++frames == 26);

        Assert.Equal(26, frames);
        Assert.InRange(clock.Elapsed.TotalSeconds, 0.45, 10);
    }

    /// <summary>The game knows it plays headless, from its start, and a game started again with a window knows it does not.</summary>
    [Fact]
    public void TheGameKnowsItPlaysHeadless()
    {
        using World world = World.Create(new WorldSetup());

        world.Application.Start(new PlayerSettings(), "Server", inEditor: false, headless: true);
        Assert.True(world.Application.IsHeadless);

        world.Application.Start(new PlayerSettings(), "Game", inEditor: false);
        Assert.False(world.Application.IsHeadless);
    }

    /// <summary>
    /// A stop - Ctrl+C, SIGTERM - is held for the game to answer on its frame, and taken once; a second is let through,
    /// ending the process, so a game that holds its quit can still be stopped.
    /// </summary>
    [Fact]
    public void AStopIsAskedOnceAndASecondEndsTheProcess()
    {
        using var signals = new StopSignals();
        Assert.False(signals.TakeAsked());

        var first = new PosixSignalContext(PosixSignal.SIGTERM);
        signals.Signaled(first);
        Assert.True(first.Cancel);
        Assert.True(signals.TakeAsked());
        Assert.False(signals.TakeAsked());

        var second = new PosixSignalContext(PosixSignal.SIGINT);
        signals.Signaled(second);
        Assert.False(second.Cancel);
    }
}
