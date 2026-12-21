using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A name from code written as words, as the inspector writes a field's: one rule for a C# name and
/// a Rust one.
/// </summary>
public sealed class WordsTests
{
    /// <summary>
    /// A Rust name is split at its underscores and a C# one before its capitals, so the same field
    /// reads the same whichever language declares it.
    /// </summary>
    [Fact]
    public void ANameIsSplitIntoWordsCapitalized()
    {
        Assert.Equal("Shadow Depth Bias", Words.Of("shadow_depth_bias"));
        Assert.Equal("Shadow Depth Bias", Words.Of("shadowDepthBias"));
        Assert.Equal("Shadow Depth Bias", Words.Of("ShadowDepthBias"));
        Assert.Equal("Speed", Words.Of("speed"));
        Assert.Equal("X", Words.Of("x"));
    }

    /// <summary>
    /// <c>m_</c>, <c>_</c> and a <c>k</c> before a capital are left off the front, and nothing else
    /// is.
    /// </summary>
    [Fact]
    public void PrefixesAreLeftOffTheFront()
    {
        Assert.Equal("My Variable", Words.Of("MyVariable"));
        Assert.Equal("The Other Variable", Words.Of("m_TheOtherVariable"));
        Assert.Equal("Some Constant", Words.Of("kSomeConstant"));
        Assert.Equal("Speed", Words.Of("_speed"));
        Assert.Equal("Speed", Words.Of("m_speed"));
        Assert.Equal("Init", Words.Of("__init"));

        Assert.Equal("Kind", Words.Of("kind"));
        Assert.Equal("K", Words.Of("k"));
        Assert.Equal("Mass", Words.Of("mass"));
        Assert.Equal("My Speed", Words.Of("my_speed"));

        // A prefix and nothing after it is no words, and written as it is.
        Assert.Equal("m_", Words.Of("m_"));
    }

    /// <summary>
    /// Capitals in a row are one word until the last of them starts a word of its own, and a plural
    /// of them stays whole.
    /// </summary>
    [Fact]
    public void CapitalsInARowAreOneWord()
    {
        Assert.Equal("HDR Color", Words.Of("HDRColor"));
        Assert.Equal("Allow HDR", Words.Of("allowHDR"));
        Assert.Equal("Player IDs", Words.Of("playerIDs"));
        Assert.Equal("URLs To Load", Words.Of("URLsToLoad"));
        Assert.Equal("ABC Sort", Words.Of("ABCSort"));
    }

    /// <summary>A number is a word of its own, and keeps a capital it carries.</summary>
    [Fact]
    public void ANumberIsAWord()
    {
        Assert.Equal("Item 1", Words.Of("item1"));
        Assert.Equal("Item 12", Words.Of("item_12"));
        Assert.Equal("HDR 10", Words.Of("HDR10"));
        Assert.Equal("Size 2D", Words.Of("size2D"));
        Assert.Equal("Size 2D", Words.Of("size_2d"));
        Assert.Equal("Texture 2D Array", Words.Of("texture2DArray"));
        Assert.Equal("Vector 3 Int", Words.Of("Vector3Int"));
        Assert.Equal("3x", Words.Of("3x"));
    }

    /// <summary>
    /// An abbreviation is written as it is written, from lower case or from .NET's way of writing
    /// one, and only where it is a word of its own.
    /// </summary>
    [Fact]
    public void AnAbbreviationIsWrittenAsItIs()
    {
        Assert.Equal("FOV", Words.Of("fov"));
        Assert.Equal("UV Transform", Words.Of("uv_transform"));
        Assert.Equal("Deferred Lighting Pass ID", Words.Of("deferred_lighting_pass_id"));
        Assert.Equal("HDR Color", Words.Of("HdrColor"));
        Assert.Equal("Base Color sRGB", Words.Of("base_color_srgb"));
        Assert.Equal("DLC", Words.Of("Dlc"));
        Assert.Equal("Owned DLC", Words.Of("owned_dlc"));
        Assert.Equal("iOS App ID", Words.Of("IOSAppId"));
        Assert.Equal("iOS Ad Unit ID", Words.Of("IOSAdUnitId"));

        Assert.Equal("Idle", Words.Of("idle"));
        Assert.Equal("Guide", Words.Of("guide"));
    }

    /// <summary>
    /// Every word is capitalized, a small one inside a name as well: the <i>In</i> of
    /// <c>fade_in_time</c> belongs to the fading.
    /// </summary>
    [Fact]
    public void EveryWordIsCapitalized()
    {
        Assert.Equal("Fade In Time", Words.Of("fade_in_time"));
        Assert.Equal("Time Of Day", Words.Of("timeOfDay"));
        Assert.Equal("Alpha To Coverage", Words.Of("AlphaToCoverage"));
    }

    /// <summary>A dot is a break between words, for a row inside a struct.</summary>
    [Fact]
    public void ADotIsABreakBetweenWords()
    {
        Assert.Equal("Area Min", Words.Of("area.min"));
        Assert.Equal("Computed Clip From View X Axis", Words.Of("computed.clip_from_view.x_axis"));
    }

    /// <summary>A name in another alphabet is split and capitalized by that alphabet's cases.</summary>
    [Fact]
    public void ANameInAnotherAlphabetIsWrittenAsWords()
    {
        Assert.Equal("Скорость Поворота", Words.Of("скоростьПоворота"));
        Assert.Equal("Скорость Поворота", Words.Of("скорость_поворота"));
    }

    /// <summary>A name with no letters or digits in it is written as it is, rather than as nothing.</summary>
    [Fact]
    public void ANameWithNoWordsIsWrittenAsItIs()
    {
        Assert.Equal("_", Words.Of("_"));
        Assert.Equal("__", Words.Of("__"));
        Assert.Equal(string.Empty, Words.Of(string.Empty));
        Assert.Throws<ArgumentNullException>(() => Words.Of(null!));
    }

    /// <summary>What a name is written as is worked out once, and the same words given every time after.</summary>
    [Fact]
    public void ANameIsWrittenOnce()
    {
        string name = string.Concat("once", "_", "written");
        Assert.Same(Words.Of(name), Words.Of(name));
    }
}
