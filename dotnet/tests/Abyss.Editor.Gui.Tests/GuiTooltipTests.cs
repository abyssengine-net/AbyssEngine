using System.Numerics;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// Where a tooltip goes: beside the pointer, and always wholly inside the window it belongs to.
/// </summary>
/// <remarks>
/// <para>
/// A tooltip hanging past its window's edge is given an OS window of its own by the library,
/// every time it appears.
/// </para>
/// <para>
/// Tested as geometry because a headless world cannot show the fault: with no monitors it describes
/// the main window as the one monitor there is, and the library keeps a tooltip on a monitor, so
/// one never hangs past the window here whatever this does. The editor on a real desktop is where
/// it is seen.
/// </para>
/// </remarks>
public sealed class GuiTooltipTests
{
    private static readonly Vector2 Min = new(8f, 8f);

    private static readonly Vector2 Max = new(1272f, 712f);

    private static readonly Vector2 Size = new(300f, 60f);

    private static bool Inside(Vector2 at, Vector2 size) =>
        at.X >= Min.X && at.Y >= Min.Y && at.X + size.X <= Max.X && at.Y + size.Y <= Max.Y;

    /// <summary>With room, below and to the right of the pointer, where the library puts its own.</summary>
    [Fact]
    public void WithRoomItIsBesideThePointer()
    {
        Assert.Equal(new Vector2(416f, 310f), Tooltips.Place(new Vector2(400f, 300f), Size, Min, Max));
    }

    /// <summary>At the right-hand edge it is pulled back inside, and stays below the pointer.</summary>
    [Fact]
    public void AtTheRightHandEdgeItIsPulledBackInside()
    {
        Vector2 at = Tooltips.Place(new Vector2(1250f, 300f), Size, Min, Max);

        Assert.True(Inside(at, Size));
        Assert.Equal(Max.X - Size.X, at.X);
        Assert.True(at.Y > 300f);
    }

    /// <summary>At the bottom it goes above the pointer rather than over what is pointed at.</summary>
    [Fact]
    public void AtTheBottomItGoesAboveThePointer()
    {
        Vector2 at = Tooltips.Place(new Vector2(400f, 700f), Size, Min, Max);

        Assert.True(Inside(at, Size));
        Assert.True(at.Y + Size.Y < 700f);
    }

    /// <summary>In the bottom right-hand corner, both at once.</summary>
    [Fact]
    public void InTheCornerItIsPulledBackAndAbove()
    {
        Vector2 at = Tooltips.Place(new Vector2(1270f, 710f), Size, Min, Max);

        Assert.True(Inside(at, Size));
    }

    /// <summary>In a window too small to hold it, it starts at the top-left corner rather than off it.</summary>
    [Fact]
    public void InAWindowTooSmallItStartsAtTheCorner()
    {
        Vector2 at = Tooltips.Place(new Vector2(50f, 20f), new Vector2(2000f, 1000f), Min, Max);

        Assert.Equal(Min, at);
    }
}
