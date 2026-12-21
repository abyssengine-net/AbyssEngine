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
    /// Applied, a cap is the engine's, read back, and holds the frames to it - ten frames at fifty a
    /// second take most of a fifth of a second - and the frames are counted; a cap of none is taken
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

        // Counted as the clock saw them: a cap keeps frames from coming faster, and a busy machine may draw them slower.
        double seen = 10 / watch.Elapsed.TotalSeconds;
        Assert.InRange(world.Display.FrameRate, (float)(seen * 0.6), 70f);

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
    /// A game that holds no quit ends when asked, as its window's close does; one that holds it is
    /// asked instead, and answers by playing on or quitting; a new start holds nothing.
    /// </summary>
    [Fact]
    public void AGameThatHoldsItsQuitIsAskedFirst()
    {
        using World world = World.Create();
        var player = new PlayerSettings { Product = "AbyssCraft" };
        GameApplication application = world.Application;
        application.Start(player, "AbyssCraft", inEditor: false);

        Assert.False(application.HoldQuit);
        application.AskToQuit();
        Assert.True(application.Quitting, "nothing held, asking quits");
        Assert.False(application.QuitAsked);
        Assert.True(application.TakeQuit());

        application.HoldQuit = true;
        application.AskToQuit();
        Assert.True(application.QuitAsked);
        Assert.False(application.Quitting, "held, asking only asks");
        application.AskToQuit();
        Assert.True(application.QuitAsked);

        application.KeepPlaying();
        Assert.False(application.QuitAsked);
        Assert.False(application.Quitting);

        application.AskToQuit();
        application.Quit();
        Assert.True(application.Quitting);
        Assert.False(application.QuitAsked, "answered");

        application.AskToQuit();
        application.Start(player, "AbyssCraft", inEditor: true);
        Assert.False(application.HoldQuit, "a new start holds nothing");
        Assert.False(application.QuitAsked);
        Assert.False(application.Quitting);
    }

    /// <summary>
    /// Going to the background and coming back are each told once, as they happen, and a world with
    /// no window, which no platform says is anywhere, is in front; a new start is in front too.
    /// </summary>
    [Fact]
    public void GoingToTheBackgroundAndComingBackAreToldOnce()
    {
        using World world = World.Create();
        GameApplication application = world.Application;
        application.Start(new PlayerSettings(), "AbyssCraft", inEditor: false);
        var told = new List<bool>();
        application.InBackgroundChanged += () => told.Add(application.InBackground);

        world.FollowBackground();
        Assert.False(application.InBackground);
        Assert.Empty(told);

        application.Follow(true);
        application.Follow(true);
        application.Follow(false);
        application.Follow(false);
        Assert.Equal([true, false], told);

        application.Follow(true);
        application.Start(new PlayerSettings(), "AbyssCraft", inEditor: false);
        Assert.False(application.InBackground, "a new start is in front");
    }

    /// <summary>
    /// A link that is no web page's is refused, saying why, and nothing is opened - the opening of one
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
    /// in a world nothing covers, as a desktop's and one with no window, which shows no on-screen
    /// keyboard either; how they are measured on a phone is the engine's own test's
    /// (<c>abyss_core::display</c>, <c>abyss_core::ui::keyboard</c>).
    /// </summary>
    [Fact]
    public void TheSafeAreaIsNoneWhereNothingCoversTheScreen()
    {
        using World world = World.Create();
        world.RunBevyFrame();
        Assert.Equal(SafeArea.None, world.Display.SafeArea);
        Assert.Equal(new SafeArea(0f, 0f, 0f, 0f), world.Display.SafeArea);
        Assert.Equal(0f, world.Display.OnScreenKeyboard);
    }

    /// <summary>
    /// What a view of the game's own covers grows the safe area side for side, each view by its own
    /// name, and leaves the device's as it is; covering nothing again lets it go, and a view with no
    /// name is refused before it reaches the engine.
    /// </summary>
    [Fact]
    public void WhatTheGamesViewsCoverGrowsTheSafeArea()
    {
        using World world = World.Create();
        world.RunBevyFrame();
        world.Display.SetCovered("ads", new SafeArea(0f, 0f, 61f, 0f));
        world.Display.SetCovered("badge", new SafeArea(40f, 0f, 20f, 0f));
        Assert.Equal(new SafeArea(40f, 0f, 61f, 0f), world.Display.SafeArea);
        Assert.Equal(SafeArea.None, world.Display.DeviceSafeArea);
        world.Display.SetCovered("ads", SafeArea.None);
        Assert.Equal(new SafeArea(40f, 0f, 20f, 0f), world.Display.SafeArea);
        world.Display.SetCovered("badge", SafeArea.None);
        Assert.Equal(SafeArea.None, world.Display.SafeArea);
        Assert.Throws<ArgumentException>(() => world.Display.SetCovered("", new SafeArea(1f, 1f, 1f, 1f)));
    }

    /// <summary>
    /// A display that cannot be shown is refused by the engine too, with InvalidDisplay; and the records C# and the
    /// engine exchange are the size the engine's are (<c>abyss_core::display</c>, a test of its own there).
    /// </summary>
    [Fact]
    public void TheEngineRefusesADisplayItCannotShow()
    {
        using World world = World.Create();
        var refused = new DisplayRecord { Mode = 3, VSync = 1, FrameCap = 0 };
        Assert.Equal(AbyssStatus.InvalidDisplay, Assert.Throws<AbyssException>(() => world.ApplyDisplay(refused)).Status);
        Assert.Equal((36, 12, 20), (System.Runtime.InteropServices.Marshal.SizeOf<DisplayRecord>(), System.Runtime.InteropServices.Marshal.SizeOf<ScreenModeRecord>(), System.Runtime.InteropServices.Marshal.SizeOf<ScreenRecord>()));
    }

    /// <summary>
    /// The window's size and the screen's resolution are kept and read back in the editor, not applied, with exclusive
    /// fullscreen; a side of none or less and a refresh rate below none are refused, what was set left as it was; and
    /// none of either is the size the window has and the resolution the desktop shows.
    /// </summary>
    [Fact]
    public void TheWindowsSizeAndTheScreensResolutionAreKept()
    {
        using World world = World.Create();
        world.Display.Start(FullscreenMode.Windowed, vsync: true, applies: false);
        world.Display.WindowSize = new WindowSize(1024, 768);
        world.Display.Resolution = new Resolution(1920, 1080, 144f);
        world.Display.Screen = 2;
        world.Display.Mode = FullscreenMode.Exclusive;

        Assert.Equal((new WindowSize(1024, 768), new Resolution(1920, 1080, 144f), 2, FullscreenMode.Exclusive), (world.Display.WindowSize, world.Display.Resolution, world.Display.Screen, world.Display.Mode));
        DisplayRecord shown = world.Display.ShownRecord();
        Assert.Equal((0u, 0u, 0u, 0u), (shown.Mode, shown.ScreenWidth, shown.WindowWidth, shown.OnScreen));

        Assert.Throws<ArgumentOutOfRangeException>(() => world.Display.WindowSize = new WindowSize(0, 768));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Display.Resolution = new Resolution(1920, -1, 60f));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Display.Resolution = new Resolution(1920, 1080, -60f));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Display.Screen = -1);
        Assert.Equal((new Resolution(1920, 1080, 144f), 2), (world.Display.Resolution, world.Display.Screen));

        world.Display.WindowSize = null;
        world.Display.Resolution = null;
        world.Display.Screen = null;
        Assert.Equal((null, null, null), (world.Display.WindowSize, world.Display.Resolution, world.Display.Screen));
    }

    /// <summary>
    /// Applied in a world with no window, exclusive fullscreen at a resolution is kept and nothing is refused, as there
    /// is no screen to ask; and the screen's resolutions are none. There are no screens, it is shown on none, and one
    /// asked for is refused by the engine, the screen left as it was. A screen's own modes and the screens' order are
    /// the engine's own tests' (<c>abyss_core::display</c>).
    /// </summary>
    [Fact]
    public void AWorldWithNoWindowHasNoResolutionsAndNoScreens()
    {
        using World world = World.Create();
        world.Display.Start(FullscreenMode.Windowed, vsync: true, applies: true);
        world.Display.Resolution = new Resolution(1920, 1080, 0f);
        world.Display.Mode = FullscreenMode.Exclusive;

        Assert.Empty(world.Display.Resolutions);
        Assert.Equal(FullscreenMode.Exclusive, world.Display.Mode);

        Assert.Empty(world.Display.Screens);
        Assert.Null(world.Display.Screen);
        AbyssException refused = Assert.Throws<AbyssException>(() => world.Display.Screen = 0);
        Assert.Equal(AbyssStatus.InvalidDisplay, refused.Status);
        Assert.Contains("there is no screen 0", refused.Message, StringComparison.Ordinal);
        Assert.Null(world.Display.Screen);
    }
}
