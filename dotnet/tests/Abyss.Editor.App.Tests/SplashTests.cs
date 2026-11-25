namespace Abyss.Editor.App.Tests;

/// <summary>
/// The splash the editor shows while it opens: how it is painted at a scale — its square, shadow,
/// logo, bar and close button — where its text goes, its window on Windows, made unseen, its
/// picture on a Mac, its text drawn by Core Text, and on Linux both, its text drawn by Pango.
/// </summary>
public sealed class SplashTests
{
    private static readonly PngPicture? Logo = Splash.Logo(1f);

    private static (uint[] Pixels, SplashLook Look) Painted(float scale = 1f, PngPicture? logo = null, double seconds = 0, bool lit = false)
    {
        var look = new SplashLook(scale, logo ?? Logo);
        uint[] pixels = new uint[look.Size * look.Size];
        look.PaintStill(pixels);
        look.PaintMoving(pixels, seconds, lit);
        return (pixels, look);
    }

    private static uint At(uint[] pixels, SplashLook look, float x, float y) =>
        pixels[((int)((y + SplashLook.Margin) * look.Scale) * look.Size) + (int)((x + SplashLook.Margin) * look.Scale)];

    private static (int Red, int Green, int Blue, int Alpha) Channels(uint pixel) =>
        ((int)((pixel >> 16) & 0xFF), (int)((pixel >> 8) & 0xFF), (int)(pixel & 0xFF), (int)(pixel >> 24));

    /// <summary>The logo is never drawn bigger than it was made: the 128 pixel one at a scale of one or less, the 256 pixel one above.</summary>
    [Fact]
    public void TheLogoIsTheOneTheScaleAsksFor()
    {
        Assert.Equal(128, Splash.Logo(1f)?.Width);
        Assert.Equal(128, Splash.Logo(0.75f)?.Width);
        Assert.Equal(256, Splash.Logo(1.25f)?.Width);
        Assert.Equal(256, Splash.Logo(2f)?.Width);
    }

    /// <summary>
    /// The window is the square and the shadow's room round it, at the screen's scale: 392 pixels at
    /// one, 588 at one and a half; a scale that is none is taken as one.
    /// </summary>
    [Fact]
    public void ItIsSizedForTheScreensScale()
    {
        Assert.Equal(392, new SplashLook(1f, null).Size);
        Assert.Equal(588, new SplashLook(1.5f, null).Size);
        Assert.Equal(392, new SplashLook(float.NaN, null).Size);
        Assert.Equal(392, new SplashLook(0f, null).Size);
    }

    /// <summary>
    /// Clear past the shadow, the shadow a soft dark under the square, the square opaque in its dark
    /// ground, its rounded corner clear, and the logo in the middle at the top, its eye violet, a
    /// violet ring round it.
    /// </summary>
    [Fact]
    public void TheSquareTheShadowAndTheLogoArePainted()
    {
        (uint[] pixels, SplashLook look) = Painted();

        Assert.Equal(0, Channels(pixels[0]).Alpha);
        (_, _, _, int shadow) = Channels(At(pixels, look, 180f, SplashLook.Side + 6f));
        Assert.InRange(shadow, 1, 200);
        Assert.Equal((0x11, 0x13, 0x18, 255), Channels(At(pixels, look, 60f, 300f)));
        Assert.True(Channels(At(pixels, look, 0.5f, 0.5f)).Alpha < 255, "the corner is rounded");

        (int red, _, int blue, int alpha) = Channels(At(pixels, look, 180f, 104f));
        Assert.Equal(255, alpha);
        Assert.True(blue > red + 20, $"the eye: red {red}, blue {blue}");

        (int ringRed, _, int ringBlue, _) = Channels(At(pixels, look, 180f + 65f, 104f));
        Assert.True(ringBlue > ringRed + 40, $"the ring: red {ringRed}, blue {ringBlue}");
        Assert.InRange(ringBlue, 140, 200);

        // Without a logo, the ring and the ground where it would be.
        (uint[] bare, SplashLook plain) = (new uint[look.Size * look.Size], new SplashLook(1f, null));
        plain.PaintStill(bare);
        Assert.Equal(Channels(At(pixels, look, 60f, 300f)), Channels(At(bare, plain, 60f, 300f)));
        Assert.NotEqual(Channels(At(pixels, look, 180f, 104f)), Channels(At(bare, plain, 180f, 104f)));
    }

    /// <summary>
    /// The bar's light runs across every 1.6 seconds, a third of the bar wide, slow at either end:
    /// at its start just in from the left, halfway through in the middle; violet where it is, the
    /// track elsewhere.
    /// </summary>
    [Fact]
    public void TheBarsLightRunsAcross()
    {
        Assert.Equal((-0.34f, 0f), SplashLook.Light(0));
        (float from, float to) = SplashLook.Light(SplashLook.BarSeconds / 2);
        Assert.Equal(0.33f, from, 3);
        Assert.Equal(0.67f, to, 3);
        Assert.Equal(SplashLook.Light(0.4), SplashLook.Light(0.4 + SplashLook.BarSeconds));
        Assert.True(SplashLook.Light(0.1).From - SplashLook.Light(0).From < SplashLook.Light(0.9).From - SplashLook.Light(0.8).From, "slow at its start");

        (uint[] pixels, SplashLook look) = Painted(seconds: SplashLook.BarSeconds / 2);
        float bar = SplashLook.Side - 1.5f;
        Assert.Equal((0x6F, 0x6A, 0xE6, 255), Channels(At(pixels, look, 180f, bar)));
        Assert.Equal((0x1D, 0x20, 0x28, 255), Channels(At(pixels, look, 40f, bar)));
        Assert.Equal((0x1D, 0x20, 0x28, 255), Channels(At(pixels, look, 320f, bar)));
    }

    /// <summary>The close button is in the top right corner: its mark brighter and its ground lit under the pointer, and a point on it said to be on it.</summary>
    [Fact]
    public void TheCloseButtonIsLitAndFound()
    {
        (uint[] pixels, SplashLook look) = Painted();
        (uint[] lit, _) = Painted(lit: true);

        // The middle of its ×, and a point of its ground off the mark.
        float middle = SplashLook.Side - 10f - 13f;
        Assert.True(Channels(At(lit, look, middle, 23f)).Red > Channels(At(pixels, look, middle, 23f)).Red + 60, "the mark lit");
        Assert.Equal((0x11, 0x13, 0x18, 255), Channels(At(pixels, look, middle - 10f, 23f)));
        Assert.Equal((0x2A, 0x2E, 0x39, 255), Channels(At(lit, look, middle - 10f, 23f)));

        float Pixel(float design) => (design + SplashLook.Margin) * look.Scale;
        Assert.True(look.OnClose(Pixel(middle), Pixel(23f)));
        Assert.True(look.OnClose(Pixel(SplashLook.Side - 11f), Pixel(11f)));
        Assert.False(look.OnClose(Pixel(SplashLook.Side - 9f), Pixel(23f)));
        Assert.False(look.OnClose(Pixel(180f), Pixel(23f)));
        Assert.False(look.OnClose(Pixel(middle), Pixel(37f)));

        var scaled = new SplashLook(2f, null);
        Assert.True(scaled.OnClose((middle + SplashLook.Margin) * 2f, (23f + SplashLook.Margin) * 2f));
    }

    /// <summary>
    /// Its text: the engine's name, the editor's version, the copyright, what is happening and the
    /// game, each centered across the square in that order down it; no game, no line for it; at a
    /// scale, each line and its letters that much bigger.
    /// </summary>
    [Fact]
    public void ItsTextIsPlaced()
    {
        IReadOnlyList<SplashLine> lines = new SplashLook(1f, null).Lines("0.1.0", "Starting the engine…", "Abyss.Orbit");
        Assert.Equal(["AbyssEngine", "Editor 0.1.0", "© Null Software LLC, 2026", "Starting the engine…", "Abyss.Orbit"], lines.Select(line => line.Text));
        Assert.All(lines, line => Assert.Equal((32, 328), (line.Left, line.Width)));
        Assert.Equal([206, 242, 261, 308, 330], lines.Select(line => line.Top));
        Assert.True(lines[0].Bold && lines.Skip(1).All(line => !line.Bold));
        Assert.Equal((24, 0xECECF2u), (lines[0].Size, lines[0].Color));

        Assert.Equal(4, new SplashLook(1f, null).Lines("0.1.0", "Starting the engine…", null).Count);
        Assert.Equal(4, new SplashLook(1f, null).Lines("0.1.0", "Starting the engine…", string.Empty).Count);

        SplashLine scaled = new SplashLook(2f, null).Lines("0.1.0", "Starting the engine…", null)[0];
        Assert.Equal((64, 412, 656, 48), (scaled.Left, scaled.Top, scaled.Width, scaled.Size));
    }

    /// <summary>Sealed, the square's inside is opaque again where text left it clear, and its rounded corner and the shadow are as they were.</summary>
    [Fact]
    public void SealingMakesTheInsideOpaque()
    {
        (uint[] pixels, SplashLook look) = Painted();
        int inside = ((int)((250f + SplashLook.Margin) * look.Scale) * look.Size) + (int)((180f + SplashLook.Margin) * look.Scale);
        uint corner = pixels[0];
        uint edge = At(pixels, look, 0.5f, 0.5f);

        // Half a pixel out from its left side, in the shadow.
        int beside = (200 * look.Size) + (SplashLook.Margin - 1);
        uint shadow = pixels[beside];
        Assert.True(shadow >> 24 < 255, "in the shadow");
        pixels[inside] &= 0x00FFFFFF;

        look.Seal(pixels);

        Assert.Equal(255u, pixels[inside] >> 24);
        Assert.Equal(corner, pixels[0]);
        Assert.Equal(edge, At(pixels, look, 0.5f, 0.5f));
        Assert.Equal(shadow, pixels[beside]);
    }

    /// <summary>
    /// On Windows, its window is made — unseen here — painted with its text, and said to again as
    /// what the editor is doing changes; a second is not made while it is up; stopped, its stop is
    /// called once; and closed, its thread ends, handing the front to a window or not.
    /// </summary>
    [Fact]
    public void ItsWindowIsMadePaintedAndStopped()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        int stops = 0;
        using var stopped = new ManualResetEventSlim();
        WindowsSplash splash = Assert.IsType<WindowsSplash>(WindowsSplash.Open("Building Abyss.Orbit's scripts…", "Abyss.Orbit", Splash.Logo, () =>
        {
            Interlocked.Increment(ref stops);
            stopped.Set();
        }, visible: false));

        try
        {
            Assert.True(splash.Running);
            Assert.Null(WindowsSplash.Open("again", null, Splash.Logo, () => { }, visible: false));
            uint[] first = Presented(splash, _ => true);
            Assert.Equal(splash.Size * splash.Size, first.Length);

            // Its name drawn: a box of the ground with letters in it.
            var look = new SplashLook(splash.Size / (float)(SplashLook.Side + (2 * SplashLook.Margin)), null);
            SplashLine name = look.Lines("0.1.0", "x", null)[0];
            Assert.Contains(Box(first, splash.Size, name), pixel => Channels(pixel).Red > 0x80);
            Assert.All(Box(first, splash.Size, name), pixel => Assert.Equal(255, Channels(pixel).Alpha));

            // Said to again, its status line changes.
            SplashLine status = look.Lines("0.1.0", "x", null)[3];
            splash.Say("Starting the engine…", null);
            int size = splash.Size;
            uint[] said = Box(first, size, status);
            uint[] second = Presented(splash, now => !Same(Box(now, size, status), said));
            Assert.NotEqual(said, Box(second, size, status));

            splash.Stop();
            Assert.True(stopped.Wait(TimeSpan.FromSeconds(5)));
            splash.Stop();
            Thread.Sleep(100);
            Assert.Equal(1, stops);
        }
        finally
        {
            splash.Dispose();
        }

        Assert.False(splash.Running);
        // Closed handing the front to a window that took its place, which it has not here to give.
        WindowsSplash again = Assert.IsType<WindowsSplash>(WindowsSplash.Open("again", null, Splash.Logo, () => { }, visible: false));
        again.Close(0x10010);
        Assert.False(again.Running);
        again.Dispose();
    }

    /// <summary>
    /// On a Mac, its picture is painted with its text drawn by Core Text, opaque under it, a status said again drawn
    /// again, a line too long cut short inside its box, and the close button lit; its window is not made off the main
    /// thread, which a test's is not, and work done meanwhile is done here and now there.
    /// </summary>
    [Fact]
    public void OnAMacItsTextIsDrawnAndItsWindowIsTheMainThreads()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var look = new SplashLook(2f, Logo);
        uint[] shapes = new uint[look.Size * look.Size];
        look.PaintStill(shapes);

        uint[] first = MacSplash.Painted(look, shapes, "Building Abyss.Orbit's scripts…", "Abyss.Orbit", lit: false);
        SplashLine name = look.Lines("0.1.0", "x", null)[0];
        Assert.Contains(Box(first, look.Size, name), pixel => Channels(pixel).Red > 0x80);
        Assert.All(Box(first, look.Size, name), pixel => Assert.Equal(255, Channels(pixel).Alpha));

        SplashLine status = look.Lines("0.1.0", "x", null)[3];
        uint[] second = MacSplash.Painted(look, shapes, "Starting the engine…", null, lit: false);
        Assert.NotEqual(Box(first, look.Size, status), Box(second, look.Size, status));

        // A status wider than its box is cut short in it: nothing drawn either side of the box on its rows.
        uint[] longer = MacSplash.Painted(look, shapes, string.Concat(Enumerable.Repeat("Building a game with a long name ", 6)), null, lit: false);
        uint[] blank = MacSplash.Painted(look, shapes, "", null, lit: false);
        for (int y = status.Top; y < status.Top + status.Height; y++)
        {
            Assert.Equal(blank.AsSpan((y * look.Size) + status.Left - 4, 4).ToArray(), longer.AsSpan((y * look.Size) + status.Left - 4, 4).ToArray());
            Assert.Equal(blank.AsSpan((y * look.Size) + status.Left + status.Width, 4).ToArray(), longer.AsSpan((y * look.Size) + status.Left + status.Width, 4).ToArray());
        }

        Assert.NotEqual(first, MacSplash.Painted(look, shapes, "Building Abyss.Orbit's scripts…", "Abyss.Orbit", lit: true));

        Assert.Null(MacSplash.Open("Opening…", null, Splash.Logo, () => { }));
        Assert.Equal(Environment.CurrentManagedThreadId, Splash.Meanwhile(null, () => Environment.CurrentManagedThreadId));
    }

    /// <summary>
    /// On Linux, its picture is painted with its text drawn by Pango, opaque under it, a status said again drawn again,
    /// a line too long cut short inside its box, and a game's name in another script drawn; its X11 window is made —
    /// unseen — painted, said to again, stopped once, and closed, asking for the front for a window or not.
    /// </summary>
    [Fact]
    public void OnLinuxItsTextIsDrawnAndItsWindowIsMadeAndStopped()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var look = new SplashLook(1f, Logo);
        uint[] shapes = new uint[look.Size * look.Size];
        look.PaintStill(shapes);

        uint[] first = X11Splash.Painted(look, shapes, "Building Abyss.Orbit's scripts…", "Abyss.Orbit", lit: false);
        SplashLine name = look.Lines("0.1.0", "x", null)[0];
        Assert.Contains(Box(first, look.Size, name), pixel => Channels(pixel).Red > 0x80);
        Assert.All(Box(first, look.Size, name), pixel => Assert.Equal(255, Channels(pixel).Alpha));

        SplashLine status = look.Lines("0.1.0", "x", null)[3];
        uint[] second = X11Splash.Painted(look, shapes, "Starting the engine…", null, lit: false);
        Assert.NotEqual(Box(first, look.Size, status), Box(second, look.Size, status));

        // A status wider than its box is cut short in it: nothing drawn either side of the box on its rows.
        uint[] longer = X11Splash.Painted(look, shapes, string.Concat(Enumerable.Repeat("Building a game with a long name ", 6)), null, lit: false);
        uint[] blank = X11Splash.Painted(look, shapes, "", null, lit: false);
        for (int y = status.Top; y < status.Top + status.Height; y++)
        {
            Assert.Equal(blank.AsSpan((y * look.Size) + status.Left - 4, 4).ToArray(), longer.AsSpan((y * look.Size) + status.Left - 4, 4).ToArray());
            Assert.Equal(blank.AsSpan((y * look.Size) + status.Left + status.Width, 4).ToArray(), longer.AsSpan((y * look.Size) + status.Left + status.Width, 4).ToArray());
        }

        SplashLine game = look.Lines("0.1.0", "x", "Abyss.Orbit")[4];
        Assert.NotEqual(Box(blank, look.Size, game), Box(X11Splash.Painted(look, shapes, "", "Игра", lit: false), look.Size, game));

        int stops = 0;
        using var stopped = new ManualResetEventSlim();
        X11Splash splash = Assert.IsType<X11Splash>(X11Splash.Open("Building Abyss.Orbit's scripts…", "Abyss.Orbit", Splash.Logo, () =>
        {
            Interlocked.Increment(ref stops);
            stopped.Set();
        }, visible: false));

        try
        {
            Assert.True(splash.Running);
            Assert.Null(X11Splash.Open("again", null, Splash.Logo, () => { }, visible: false));
            uint[] shown = Presented(splash, _ => true);
            Assert.Equal(splash.Size * splash.Size, shown.Length);
            Assert.Contains(Box(shown, splash.Size, name), pixel => Channels(pixel).Red > 0x80);

            splash.Say("Starting the engine…", null);
            int size = splash.Size;
            uint[] said = Box(shown, size, status);
            Assert.NotEqual(said, Box(Presented(splash, now => !Same(Box(now, size, status), said)), size, status));

            splash.Stop();
            Assert.True(stopped.Wait(TimeSpan.FromSeconds(5)));
            splash.Stop();
            Thread.Sleep(100);
            Assert.Equal(1, stops);
        }
        finally
        {
            splash.Dispose();
        }

        Assert.False(splash.Running);
        X11Splash again = Assert.IsType<X11Splash>(X11Splash.Open("again", null, Splash.Logo, () => { }, visible: false));
        again.Close(0x10010);
        Assert.False(again.Running);
        again.Dispose();
    }

    /// <summary>
    /// The first frame the window presents that is <paramref name="wanted"/>, waiting five seconds at
    /// the most. Its bar moves in every frame, so a frame painted before what the test changed is not
    /// one after it.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static uint[] Presented(WindowsSplash splash, Func<uint[], bool> wanted) => Presented(() => splash.Presented, wanted);

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private static uint[] Presented(X11Splash splash, Func<uint[], bool> wanted) => Presented(() => splash.Presented, wanted);

    /// <summary>As the one above, of what <paramref name="presented"/> says the window presented last.</summary>
    private static uint[] Presented(Func<uint[]> presented, Func<uint[], bool> wanted)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(5))
        {
            uint[] now = presented();
            if (now.Length > 0 && wanted(now))
            {
                return now;
            }

            Thread.Sleep(10);
        }

        return presented();
    }

    private static bool Same(uint[] one, uint[] other) => one.AsSpan().SequenceEqual(other);

    private static uint[] Box(uint[] pixels, int size, SplashLine line) =>
        [.. Enumerable.Range(line.Top, line.Height).SelectMany(y => Enumerable.Range(line.Left, line.Width).Select(x => pixels[(y * size) + x]))];
}
