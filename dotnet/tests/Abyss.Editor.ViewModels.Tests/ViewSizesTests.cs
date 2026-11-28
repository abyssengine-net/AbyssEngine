using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The sizes the Game view and screenshots are drawn at: the list's groups, each size's aspect
/// ratio as people say it, a choice turned between portrait and landscape, and the sizes a person
/// typed, kept.
/// </summary>
public sealed class ViewSizesTests
{
    /// <summary>The list is Desktop, Tablets and Mobiles, a tablet's and a phone's portrait, each size once.</summary>
    [Fact]
    public void TheListIsDesktopTabletsAndMobilesEachSizeOnce()
    {
        Assert.Equal(["Desktop", "Tablets", "Mobiles"], ViewSizes.Groups.Select(group => group.Name));
        Assert.All(ViewSizes.Groups[0].Sizes, size => Assert.True(size.Width > size.Height, $"{size} is not landscape"));
        Assert.All(ViewSizes.Groups.Skip(1).SelectMany(group => group.Sizes), size => Assert.True(size.Height > size.Width, $"{size} is not portrait"));

        ViewSize[] all = [.. ViewSizes.Groups.SelectMany(group => group.Sizes)];
        Assert.Equal(all.Length, all.Select(size => (size.Width, size.Height)).Distinct().Count());
        Assert.Equal("Full HD", ViewSizes.Find(1920, 1080)?.Name);
        Assert.Null(ViewSizes.Find(1000, 1000));
    }

    /// <summary>
    /// A ratio is said as people call it - 16:10, not 8:5 - exact where it is, with an approximately-equal sign where it is
    /// within 2.5% of a common one, reduced where that is short, and as a width over a height where not.
    /// </summary>
    [Theory]
    [InlineData(1920u, 1080u, "16:9")]
    [InlineData(1920u, 1200u, "16:10")]
    [InlineData(1024u, 768u, "4:3")]
    [InlineData(1080u, 1080u, "1:1")]
    [InlineData(1080u, 1920u, "9:16")]
    [InlineData(1600u, 2560u, "10:16")]
    [InlineData(2064u, 2752u, "3:4")]
    [InlineData(1080u, 2400u, "9:20")]
    [InlineData(3440u, 1440u, "≈ 21:9")]
    [InlineData(1179u, 2556u, "≈ 9:19.5")]
    [InlineData(2556u, 1179u, "≈ 19.5:9")]
    [InlineData(750u, 1334u, "≈ 9:16")]
    [InlineData(1640u, 2360u, "≈ 7:10")]
    [InlineData(1000u, 300u, "10:3")]
    [InlineData(1013u, 300u, "3.38:1")]
    [InlineData(300u, 1013u, "1:3.38")]
    public void ARatioIsSaidAsPeopleCallIt(uint width, uint height, string said) =>
        Assert.Equal(said, ViewSizes.RatioOf(width, height));

    /// <summary>A choice is Automatic until a size is picked, and turned swaps its width and height.</summary>
    [Fact]
    public void AChoiceTurnedSwapsItsWidthAndHeight()
    {
        var choice = new SizeChoice();
        Assert.True(choice.Automatic);
        Assert.Null(choice.Pixels);

        choice.Size = ViewSizes.Find(1179, 2556);
        Assert.Equal((1179u, 2556u), choice.Pixels);
        choice.Rotated = true;
        Assert.Equal((2556u, 1179u), choice.Pixels);
    }

    /// <summary>
    /// A size typed is kept, from 16 to 8192 a side, once, and the list's own where the list has it;
    /// the oldest let go of past eight; and forgotten when asked.
    /// </summary>
    [Fact]
    public void ASizeTypedIsKeptOnceAndTheOldestLetGoOf()
    {
        var custom = new CustomSizes();
        ViewSize kept = custom.Remember(320, 200);
        Assert.Same(kept, custom.Remember(320, 200));
        Assert.Equal("Full HD", custom.Remember(1920, 1080).Name);
        Assert.Equal([new ViewSize(320, 200)], custom.Sizes);

        Assert.Equal(new ViewSize(ViewSizes.LeastSide, ViewSizes.MostSide), custom.Remember(5, 99_999));

        for (uint each = 0; each < CustomSizes.Most; each++)
        {
            custom.Remember(500 + each, 500);
        }

        Assert.Equal(CustomSizes.Most, custom.Sizes.Count);
        Assert.DoesNotContain(custom.Sizes, size => size.Is(320, 200));

        Assert.True(custom.Forget(new ViewSize(500, 500)));
        Assert.False(custom.Forget(new ViewSize(500, 500)));
        Assert.Equal(CustomSizes.Most - 1, custom.Sizes.Count);
    }
}
