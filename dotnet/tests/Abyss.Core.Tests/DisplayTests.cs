using System.Diagnostics;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// How a game is shown, as its settings screen sets it, and the game as an application: the frames
/// capped and counted, what is set kept and not applied in the editor, Quit asked once, and a link
/// opened only where it is a web page's.
/// </summary>
public sealed class DisplayTests
{
    /// <summary>
    /// Applied, a cap is the engine's, read back, and holds the frames to it — ten frames at fifty a
    /// second take most of a fifth of a second — and the frames are counted; a cap of none is taken
    /// off; and a cap below none or above the most is refused, the cap left as it was.
    /// </summary>
    [Fact]
    public void AGamesFramesAreCappedAndCounted()
    {
        using World world = World.Create();
        world.Display.Start(FullscreenMode.Windowed, vsync: true, applies: true);
        Assert.True(world.Display.Applies);

        world.Display.FrameRateCap = 50;
        Assert.Equal((FullscreenMode.Windowed, true, 50), world.Display.Shown());

        world.RunBevyFrame();
        var watch = Stopwatch.StartNew();
        for (int frame = 0; frame < 10; frame++)
        {
            world.RunBevyFrame();
        }

        Assert.True(watch.Elapsed >= TimeSpan.FromMilliseconds(170), $"ten frames took {watch.Elapsed.TotalMilliseconds:F0} ms");
        Assert.InRange(world.Display.FrameRate, 30f, 70f);

        Assert.Throws<ArgumentOutOfRangeException>(() => world.Display.FrameRateCap = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Display.FrameRateCap = GameDisplay.MostFrames + 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Display.Mode = (FullscreenMode)7);
        Assert.Equal(50, world.Display.FrameRateCap);

        world.Display.FrameRateCap = 0;
        Assert.Equal(0, world.Display.Shown().FrameRateCap);
    }

    /// <summary>
    /// A game on a desktop starts with no cap, and one on a phone at the phone's cap, applied as it
    /// starts, before its code sets anything.
    /// </summary>
    [Fact]
    public void AGameOnAPhoneStartsCapped()
    {
        using World world = World.Create();
        world.Display.Start(FullscreenMode.Windowed, vsync: true, applies: true);
        Assert.Equal((0, 0), (world.Display.FrameRateCap, world.Display.Shown().FrameRateCap));

        world.Display.Start(FullscreenMode.Borderless, vsync: true, applies: true, GameDisplay.PhoneFrameRateCap);
        Assert.Equal(60, world.Display.FrameRateCap);
        Assert.Equal(60, world.Display.Shown().FrameRateCap);
    }

    /// <summary>
    /// In the editor what is set is kept and read back, and not applied: the editor's window and its
    /// pace are its own.
    /// </summary>
    [Fact]
    public void InTheEditorWhatIsSetIsKeptAndNotApplied()
    {
        using World world = World.Create();
        world.Display.Start(FullscreenMode.Windowed, vsync: true, applies: false);
        world.Display.Mode = FullscreenMode.Borderless;
        world.Display.VSync = false;
        world.Display.FrameRateCap = 30;

        Assert.Equal((FullscreenMode.Borderless, false, 30), (world.Display.Mode, world.Display.VSync, world.Display.FrameRateCap));
        Assert.Equal(0, world.Display.Shown().FrameRateCap);
    }

    /// <summary>
    /// The game knows what Player calls it, who makes it and its version, and whether it is in the
    /// editor; Quit is asked once, and a new start asks nothing.
    /// </summary>
    [Fact]
    public void TheGameKnowsWhatItIsAndQuitIsAskedOnce()
    {
        using World world = World.Create();
        var player = new PlayerSettings { Company = "Null Software", Product = "AbyssCraft", Version = "0.4.0" };
        world.Application.Start(player, player.ProductOr("Game"), inEditor: true);
        Assert.Equal(("AbyssCraft", "Null Software", "0.4.0", true), (world.Application.Product, world.Application.Company, world.Application.Version, world.Application.InEditor));

        Assert.False(world.Application.Quitting);
        world.Application.Quit();
        Assert.True(world.Application.Quitting);
        Assert.True(world.Application.TakeQuit());
        Assert.False(world.Application.TakeQuit(), "once");

        world.Application.Quit();
        world.Application.Start(player, "AbyssCraft", inEditor: false);
        Assert.False(world.Application.Quitting, "a new start asks nothing");
        Assert.False(world.Application.InEditor);
    }

    /// <summary>
    /// A link that is no web page's is refused, saying why, and nothing is opened — the opening of one
    /// that is, which would start the browser of whoever runs the tests, is the engine's own test's
    /// (<c>abyss_core::link</c>); and a game on its own can quit, which one in a browser cannot.
    /// </summary>
    [Fact]
    public void ALinkThatIsNoWebPagesIsRefused()
    {
        using World world = World.Create();
        foreach (string link in (string[])["", "file:///C:/Windows/notepad.exe", "javascript:alert(1)", "abyssengine.net", "https://", "https://abyss engine.net"])
        {
            AbyssException refused = Assert.Throws<AbyssException>(() => world.Application.OpenLink(link));
            Assert.Equal(AbyssStatus.InvalidLink, refused.Status);
        }

        Assert.Contains("only http and https", Assert.Throws<AbyssException>(() => world.Application.OpenLink("steam://run/10")).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => world.Application.OpenLink(null!));
        Assert.True(world.Application.CanQuit);
    }

    /// <summary>
    /// A world with no window has no display to read: no refresh rates, and none shown now; the
    /// monitors' rates themselves are the engine's own test's (<c>abyss_core::display</c>).
    /// </summary>
    [Fact]
    public void AWorldWithNoWindowHasNoRefreshRates()
    {
        using World world = World.Create();
        Assert.Empty(world.Display.RefreshRates);
        Assert.Equal(0f, world.Display.RefreshRate);
    }

    /// <summary>
    /// The safe area is what the engine measured, side for side, through its own layout of it: none
    /// in a world nothing covers, as a desktop's and one with no window; how it is measured on an
    /// iPhone is the engine's own test's (<c>abyss_core::display</c>).
    /// </summary>
    [Fact]
    public void TheSafeAreaIsNoneWhereNothingCoversTheScreen()
    {
        using World world = World.Create();
        world.RunBevyFrame();
        Assert.Equal(SafeArea.None, world.Display.SafeArea);
        Assert.Equal(new SafeArea(0f, 0f, 0f, 0f), world.Display.SafeArea);
    }

    /// <summary>A display that cannot be shown is refused by the engine too, with InvalidDisplay.</summary>
    [Fact]
    public void TheEngineRefusesADisplayItCannotShow()
    {
        using World world = World.Create();
        var refused = new DisplayRecord { Mode = 2, VSync = 1, FrameCap = 0 };
        Assert.Equal(AbyssStatus.InvalidDisplay, Assert.Throws<AbyssException>(() => world.ApplyDisplay(refused)).Status);
    }
}
