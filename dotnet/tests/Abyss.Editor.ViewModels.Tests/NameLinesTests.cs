using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A name under an icon: broken where a person would break it, and cut with an ellipsis on its
/// last line when there is more of it than room.
/// </summary>
/// <remarks>Measured with a ruler of this test's own, one unit for each character.</remarks>
public sealed class NameLinesTests
{
    private static float Ruler(string text) => text.Length;

    private static IReadOnlyList<string> Lines(string name, float width, int most = 2) =>
        NameLines.Of(name, width, Ruler, most);

    /// <summary>A name that fits is one line, untouched.</summary>
    [Fact]
    public void ANameThatFitsIsOneLine()
    {
        Assert.Equal(["checker.png"], Lines("checker.png", 11));
        Assert.Equal(["a"], Lines("a", 0.5f));
    }

    /// <summary>
    /// It breaks after an underscore, a dash or a space, and before the extension — never between
    /// two letters when there is anywhere else.
    /// </summary>
    [Fact]
    public void ANameBreaksWhereAPersonWould()
    {
        Assert.Equal(["abyss_128", ".png"], Lines("abyss_128.png", 9));
        Assert.Equal(["abyss_", "128.png"], Lines("abyss_128.png", 8));
        Assert.Equal(["stone-", "wall.png"], Lines("stone-wall.png", 9));
        Assert.Equal(["old stone", "wall.png"], Lines("old stone wall.png", 10));
        Assert.Equal(["orbit", ".scene.abyss"], Lines("orbit.scene.abyss", 12));
    }

    /// <summary>A dot at the start is part of the name, not an extension to break before.</summary>
    [Fact]
    public void ALeadingDotIsNotAnExtension()
    {
        Assert.Equal([".gitign", "ore"], Lines(".gitignore", 7));

        // And the extension is found after it.
        Assert.Equal([".config", ".json"], Lines(".config.json", 8));
    }

    /// <summary>A piece too wide for a line on its own is broken between letters.</summary>
    [Fact]
    public void APieceTooWideIsBrokenBetweenLetters()
    {
        Assert.Equal(["abcde", "fgh"], Lines("abcdefgh", 5));
    }

    /// <summary>
    /// More than the lines there are is cut on the last, with an ellipsis, and all that did not fit
    /// goes into it rather than only the next piece.
    /// </summary>
    [Fact]
    public void MoreThanFitsIsCutWithAnEllipsis()
    {
        Assert.Equal(
            ["Roboto-", "VariableF…"],
            Lines("Roboto-VariableFont_wdth,wght.ttf", 10));

        Assert.Equal(["abcde", "fghi…"], Lines("abcdefghijklmn", 5));
    }

    /// <summary>One line is the whole name, cut to fit, as the bottom of the panel shows a path.</summary>
    [Fact]
    public void OneLineIsTheWholeNameCut()
    {
        Assert.Equal(["icons/lo…"], Lines("icons/logo/abyss_128.png", 9, most: 1));

        // Nothing but the ellipsis where there is no room for a letter as well.
        Assert.Equal(["…"], Lines("abc", 1, most: 1));
    }

    /// <summary>A character outside the basic plane is never split in half.</summary>
    [Fact]
    public void ASurrogatePairStaysWhole()
    {
        // Two chars each, as the ruler measures them.
        const string star = "\U0001F31F";

        Assert.Equal(["a" + star, "b"], Lines("a" + star + "b", 3));
        Assert.Equal(["a…"], Lines("a" + star + "b", 3, most: 1));

        // A line too narrow for the pair and the letter before it ends before the pair.
        Assert.Equal(["a", star, "b"], Lines("a" + star + "b", 2, most: 3));
    }

    /// <summary>No lines is not a thing a name can have.</summary>
    [Fact]
    public void AtLeastOneLineIsAskedFor()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Lines("a", 5, most: 0));
    }
}
