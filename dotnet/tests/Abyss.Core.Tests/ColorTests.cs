using System.Numerics;
using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>
/// A color is four numbers as a screen shows them: a hex code read as a paint program writes one, the same color
/// linear as Bevy works it out, and back.
/// </summary>
public sealed class ColorTests
{
    /// <summary>Each hex code a paint program writes is read, its alpha opaque unless written, its # optional.</summary>
    [Theory]
    [InlineData("#FF8000", 1f, 128f, 0f, 255f)]
    [InlineData("ff8000", 1f, 128f, 0f, 255f)]
    [InlineData("#FF800040", 1f, 128f, 0f, 64f)]
    [InlineData("#F80", 1f, 136f, 0f, 255f)]
    [InlineData("#F804", 1f, 136f, 0f, 68f)]
    [InlineData(" #000000 ", 0f, 0f, 0f, 255f)]
    public void AHexCodeIsReadAsAPaintProgramWritesIt(string hex, float red, float green, float blue, float alpha)
    {
        // Red as a whole 1, the others in 255ths, as the codes write them.
        Assert.Equal(new Color(red, green / 255f, blue / 255f, alpha / 255f), Color.Hex(hex));
    }

    /// <summary>What is no hex code is refused, saying what one is.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#FF")]
    [InlineData("#FF80001")]
    [InlineData("#FF80000000")]
    [InlineData("#GG8000")]
    [InlineData("#+F800")]
    [InlineData("red")]
    public void WhatIsNoHexCodeIsRefused(string hex)
    {
        FormatException refused = Assert.Throws<FormatException>(() => Color.Hex(hex));
        Assert.Contains("#RRGGBB", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A color linear is Bevy's numbers for it - its own test's mid grey - its alpha left as it is; 0 and 1 come
    /// back exactly, and light past 1 grows rather than stopping at 1.
    /// </summary>
    [Fact]
    public void LinearIsAsBevyWorksItOut()
    {
        Vector4 grey = new Color(0.5f, 0.5f, 0.5f, 0.25f).ToLinear();
        Assert.Equal(0.21404114f, grey.X, 6);
        Assert.Equal(grey.X, grey.Y);
        Assert.Equal(0.25f, grey.W);
        Assert.Equal(0.7353569f, Color.FromLinear(new Vector4(0.5f)).R, 6);

        Assert.Equal(Vector4.One, Color.White.ToLinear());
        Assert.Equal(Color.White, Color.FromLinear(Vector4.One));
        Assert.Equal(Color.Black, Color.FromLinear(Color.Black.ToLinear()));
        Assert.True(new Color(2f, 0f, 0f).ToLinear().X > 4f);

        Color bright = new(2f, 0.04f, -0.5f, 0.5f);
        Color back = Color.FromLinear(bright.ToLinear());
        Assert.Equal(bright.R, back.R, 5);
        Assert.Equal(bright.G, back.G, 5);
        Assert.Equal(-0.5f, back.B);
        Assert.Equal(0.5f, back.A);
    }

    /// <summary>Two colors are equal number for number, and one says its numbers red first.</summary>
    [Fact]
    public void AColorIsItsNumbers()
    {
        Assert.Equal(new Color(1f, 1f, 1f, 1f), Color.White);
        Assert.True(Color.Black == new Color(0f, 0f, 0f));
        Assert.True(Color.Black != Color.Transparent);
        Assert.Equal(Color.White.GetHashCode(), new Color(1f, 1f, 1f).GetHashCode());
        Assert.Equal("(1, 0.5, 0, 1)", new Color(1f, 0.5f, 0f).ToString());
    }
}
