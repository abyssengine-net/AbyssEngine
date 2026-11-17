using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The arithmetic between the colors a person sees and the colors light adds up in, and a picker
/// from the moment it opens to the moment it closes.
/// </summary>
public sealed class ColorPickerTests
{
    private const double Close = 1e-9;

    /// <summary>A color to pick, which remembers every color it was asked to be.</summary>
    private static (ColorViewModel Color, List<LinearColor> Set) Picking(LinearColor value, bool alpha = true, bool hdr = false)
    {
        List<LinearColor> set = [];
        var color = new ColorViewModel("color", value, set.Add, alpha, hdr);
        return (color, set);
    }

    private static void Near(double expected, double actual, double within = Close) =>
        Assert.InRange(actual, expected - within, expected + within);

    /// <summary>
    /// Bevy's own curve, to its constants: nothing at or below 0 changed, a straight line to
    /// 0.04045, the 2.4 curve above it and past 1; and back again.
    /// </summary>
    [Fact]
    public void AChannelIsMadeLinearAndBackAsBevyMakesIt()
    {
        Assert.Equal(-0.5, ColorSpace.ToLinear(-0.5));
        Assert.Equal(0.0, ColorSpace.ToLinear(0));
        Near(0.04 / 12.92, ColorSpace.ToLinear(0.04));
        Near(Math.Pow((0.5 + 0.055) / 1.055, 2.4), ColorSpace.ToLinear(0.5));
        Near(1.0, ColorSpace.ToLinear(1));
        Assert.True(ColorSpace.ToLinear(1.5) > 1.5, "past 1 it keeps going up the curve");

        Assert.Equal(-0.5, ColorSpace.ToSrgb(-0.5));
        Near(0.003 * 12.92, ColorSpace.ToSrgb(0.003));
        Near((1.055 * Math.Pow(0.2, 1 / 2.4)) - 0.055, ColorSpace.ToSrgb(0.2));

        foreach (double channel in new[] { 0.01, 0.2, 0.5, 0.9, 1.0, 3.0 })
        {
            Near(channel, ColorSpace.ToSrgb(ColorSpace.ToLinear(channel)), 1e-12);
        }
    }

    /// <summary>Hue, saturation and value, both ways, and a gray's hue and black's saturation none.</summary>
    [Fact]
    public void AColorIsItsHueSaturationAndValue()
    {
        (double h, double s, double v) = ColorSpace.ToHsv(1, 0.5, 0);
        Near(30.0 / 360, h);
        Near(1, s);
        Near(1, v);

        (h, s, v) = ColorSpace.ToHsv(0.2, 0.4, 0.8);
        (double r, double g, double b) = ColorSpace.FromHsv(h, s, v);
        Near(0.2, r);
        Near(0.4, g);
        Near(0.8, b);

        // Red leaning to blue is most of the way round, not below none.
        (h, _, _) = ColorSpace.ToHsv(1, 0, 0.5);
        Near(330.0 / 360, h);

        // And a hue given below none is as far round the other way: yellow.
        (r, g, b) = ColorSpace.FromHsv(-5.0 / 6, 1, 1);
        Near(1, r);
        Near(1, g);
        Near(0, b);

        Assert.Equal((0.0, 0.0, 0.5), ColorSpace.ToHsv(0.5, 0.5, 0.5));
        Assert.Equal((0.0, 0.0, 0.0), ColorSpace.ToHsv(0, 0, 0));

        // Round the wheel: blue, magenta, and red again at a full turn.
        Assert.Equal((0.0, 0.0, 1.0), ColorSpace.FromHsv(4.0 / 6, 1, 1));
        Assert.Equal((1.0, 0.0, 1.0), ColorSpace.FromHsv(5.0 / 6, 1, 1));
        Assert.Equal((1.0, 0.0, 0.0), ColorSpace.FromHsv(1, 1, 1));
    }

    /// <summary>
    /// Six digits, as the picker writes them, each channel rounded to the nearest of 256 steps
    /// and held at the ends; read back with or without a hash, and with an alpha from eight.
    /// </summary>
    [Fact]
    public void AColorIsWrittenAndReadInHexadecimal()
    {
        Assert.Equal("FF8000", ColorSpace.Hex(1, 128 / 255.0, 0));
        Assert.Equal("FF0000", ColorSpace.Hex(1.7, -0.2, 0.001));
        Assert.Equal("808080", ColorSpace.Hex(0.5, 0.5, 0.5));

        Assert.True(ColorSpace.TryHex("#FF8000", out (double R, double G, double B, double? A) read));
        Assert.Equal((1.0, 128 / 255.0, 0.0, (double?)null), read);

        Assert.True(ColorSpace.TryHex(" 00ff0080 ", out read));
        Assert.Equal((0.0, 1.0, 0.0, (double?)(128 / 255.0)), read);

        Assert.False(ColorSpace.TryHex("FF80", out _));
        Assert.False(ColorSpace.TryHex("GG0000", out _));
        Assert.False(ColorSpace.TryHex("FF00000", out _));
    }

    /// <summary>
    /// An HDR color is an ordinary color, its brightest channel at 1, and how many doublings take
    /// it there; a color inside 1 is itself at none; and the two put together again are the
    /// color.
    /// </summary>
    [Fact]
    public void AnHdrColorIsAnOrdinaryColorAndAnIntensity()
    {
        var bright = new LinearColor(4, 2, 1, 0.5);
        (double r, double g, double b, double intensity) = ColorSpace.Split(bright);
        Near(1, r);
        Near(ColorSpace.ToSrgb(0.5), g);
        Near(ColorSpace.ToSrgb(0.25), b);
        Near(2, intensity);

        LinearColor back = ColorSpace.Join(r, g, b, 0.5, intensity);
        Near(4, back.R, 1e-12);
        Near(2, back.G, 1e-12);
        Near(1, back.B, 1e-12);
        Assert.Equal(0.5, back.A);

        (r, g, b, intensity) = ColorSpace.Split(new LinearColor(0.25, 0.5, 1, 1));
        Assert.Equal(0, intensity);
        Near(ColorSpace.ToSrgb(0.25), r);
        Near(1, b);

        // One darker than white too: nothing divides it.
        (r, g, b, intensity) = ColorSpace.Split(new LinearColor(0.2, 0.1, 0, 1));
        Assert.Equal(0, intensity);
        Near(ColorSpace.ToSrgb(0.2), r);
        Near(ColorSpace.ToSrgb(0.1), g);

        // Fewer than none is darker, as the intensity slider goes both ways.
        Near(0.5, ColorSpace.Join(1, 1, 1, 1, -1).R);

        // What a swatch shows is clipped to what a screen can.
        (double sr, double sg, double sb) = ColorSpace.Shown(bright);
        Near(1, sr);
        Near(1, sg);
        Near(1, sb);
        Assert.Equal((0.0, 0.0, 0.0), ColorSpace.Shown(new LinearColor(-1, 0, -0.1, 1)));
    }

    /// <summary>
    /// A picker opens on the color as it is, holds it against the world until it closes, and
    /// writes every change at once, in linear.
    /// </summary>
    [Fact]
    public void APickerWritesEveryChangeAsItIsMade()
    {
        (ColorViewModel color, List<LinearColor> set) = Picking(new LinearColor(1, 0, 0, 1));
        var picker = new ColorPickerViewModel(color);

        Assert.True(color.Editing);
        Assert.True(picker.Open);
        Near(1, picker.Red);
        Assert.Equal((0.0, 0.0, 1.0), (picker.Green, picker.Blue, picker.Alpha));
        Assert.Equal("FF0000", picker.Hex);

        picker.SetRgb(1, 0.5, 0);
        LinearColor written = Assert.Single(set);
        Near(ColorSpace.ToLinear(0.5), written.G);
        Assert.Equal(written, color.Value);

        picker.Close();
        Assert.False(color.Editing);
        Assert.False(picker.Open);

        picker.SetRgb(0, 0, 1);
        Assert.Single(set);
    }

    /// <summary>
    /// A color dragged to gray or to black keeps the hue it had, and black the saturation, as the
    /// picker keeps them apart from the channels; the hue bar's bottom stays just short of red.
    /// </summary>
    [Fact]
    public void AGrayKeepsTheHueItHad()
    {
        (ColorViewModel color, _) = Picking(new LinearColor(0, 1, 0, 1));
        var picker = new ColorPickerViewModel(color, ColorSliders.Hsv);
        Near(1.0 / 3, picker.Hue);

        picker.SetRgb(0.4, 0.4, 0.4);
        Near(1.0 / 3, picker.Hue);
        Assert.Equal(0, picker.Saturation);

        picker.SetHsv(picker.Hue, 0, 0.5);
        Near(1.0 / 3, picker.Hue);
        Assert.Equal(0, picker.Saturation);

        picker.SetHsv(picker.Hue, 0.8, 0);
        picker.SetRgb(0, 0, 0);
        Near(1.0 / 3, picker.Hue);
        Near(0.8, picker.Saturation);

        picker.SetHsv(picker.Hue, 1, 1);
        Assert.Equal((0.0, 1.0, 0.0), (picker.Red, picker.Green, picker.Blue));

        picker.SetChannel(0, 360);
        Assert.True(picker.Hue < 1, "a full turn is kept just short of red again");
        Near(1, picker.Red);
        Near(0, picker.Blue, 1e-6);
    }

    /// <summary>
    /// The sliders come three ways: 0 to 255, 0 to 1, and hue in degrees with saturation, value
    /// and alpha in hundredths; each reads, paints and sets in its own units, held at its ends.
    /// </summary>
    [Fact]
    public void TheSlidersReadAndSetInTheirOwnUnits()
    {
        (ColorViewModel color, _) = Picking(new LinearColor(1, ColorSpace.ToLinear(0.5), 0, 0.25));
        var picker = new ColorPickerViewModel(color);

        Assert.Equal(["R", "G", "B", "A"], picker.Channels);
        Assert.Equal(255, picker.Most(0));
        Near(127.5, picker.Channel(1), 1e-9);
        Near(63.75, picker.Channel(3));

        picker.SetChannel(2, 51);
        Near(0.2, picker.Blue);
        (double left, double green, double blue) = picker.Along(0, 0);
        Assert.Equal(0, left);
        Near(0.5, green);
        Near(0.2, blue);
        picker.SetChannel(0, 400);
        Assert.Equal(1, picker.Red);

        picker.Sliders = ColorSliders.Rgb1;
        Assert.Equal(1, picker.Most(2));
        Near(0.2, picker.Channel(2));

        picker.Sliders = ColorSliders.Hsv;
        Assert.Equal(["H", "S", "V", "A"], picker.Channels);
        (double least, _, double leastBlue) = picker.Along(1, 0);
        Near(picker.Value, least);
        Near(picker.Value, leastBlue);
        Assert.Equal((360.0, 100.0, 100.0, 100.0), (picker.Most(0), picker.Most(1), picker.Most(2), picker.Most(3)));
        Near(25, picker.Channel(3));
        picker.SetChannel(1, 0);
        Assert.Equal(picker.Red, picker.Green);
        Assert.Equal(picker.Green, picker.Blue);

        (double r, double g, double b) = picker.Along(2, 0);
        Assert.Equal((0.0, 0.0, 0.0), (r, g, b));

        picker.SetChannel(3, 50);
        Near(0.5, color.Value.A);
        picker.SetChannel(3, double.NaN);
        Near(0.5, color.Value.A);
    }

    /// <summary>
    /// Hexadecimal sets the ordinary color, and the alpha too from eight digits where the alpha is
    /// shown; anything else changes nothing.
    /// </summary>
    [Fact]
    public void HexadecimalSetsTheColorAndItsAlpha()
    {
        (ColorViewModel color, List<LinearColor> set) = Picking(new LinearColor(0, 0, 0, 1));
        var picker = new ColorPickerViewModel(color);

        Assert.True(picker.SetHex("#80FF00"));
        Assert.Equal("80FF00", picker.Hex);
        Near(ColorSpace.ToLinear(128 / 255.0), color.Value.R);

        Assert.True(picker.SetHex("00000080"));
        Near(128 / 255.0, color.Value.A);

        Assert.False(picker.SetHex("red"));
        Assert.Equal(2, set.Count);

        // With no alpha shown, eight digits leave the alpha as it was.
        (ColorViewModel opaque, _) = Picking(new LinearColor(0, 0, 0, 0.75), alpha: false);
        var solid = new ColorPickerViewModel(opaque);
        solid.SetHex("FFFFFF00");
        Assert.Equal(0.75, opaque.Value.A);
        Assert.Equal(0.75, solid.Alpha);

        // And one past 1, which no slider could show, is kept as it was rather than held at 1.
        (ColorViewModel odd, _) = Picking(new LinearColor(0, 0, 0, 1.5), alpha: false);
        var past = new ColorPickerViewModel(odd);
        past.SetRgb(1, 1, 1);
        Assert.Equal(1.5, odd.Value.A);
    }

    /// <summary>
    /// An HDR color opens as its ordinary color and its intensity; the intensity alone takes it
    /// past 1, stepped by the swatches under it and typed past the slider's ten, which the slider
    /// grows to reach; an ordinary color has none to set.
    /// </summary>
    [Fact]
    public void AnHdrColorsIntensityTakesItsLightPastOne()
    {
        (ColorViewModel color, _) = Picking(new LinearColor(8, 4, 0, 1), alpha: false, hdr: true);
        var picker = new ColorPickerViewModel(color);

        Assert.True(picker.Hdr);
        Near(3, picker.Intensity);
        Assert.Equal("FFBC00", picker.Hex);
        Assert.Equal(ColorPickerViewModel.IntensityReach, picker.Reach);

        picker.SetIntensity(1);
        Near(2, color.Value.R, 1e-12);

        picker.Step(-2);
        Near(0.5, color.Value.R, 1e-12);
        Near(2, picker.Stop(2).R, 1e-12);

        picker.SetIntensity(12);
        Assert.Equal(12, picker.Reach);
        picker.SetIntensity(1000);
        Assert.Equal(ColorPickerViewModel.IntensityLimit, picker.Intensity);

        // The alpha it does not show is the one it opened with.
        Assert.Equal(1, color.Value.A);

        (ColorViewModel plain, List<LinearColor> set) = Picking(new LinearColor(0.5, 0.5, 0.5, 1));
        var ordinary = new ColorPickerViewModel(plain);
        Assert.False(ordinary.Hdr);
        ordinary.SetIntensity(2);
        Assert.Equal(0, ordinary.Intensity);
        Assert.Empty(set);
    }

    /// <summary>
    /// A color holding light past 1 is picked as HDR whatever its field said, so opening it cuts
    /// nothing; and the reach opens wide enough for an intensity past ten.
    /// </summary>
    [Fact]
    public void AColorPastOneIsPickedAsHdrWhateverWasSaid()
    {
        (ColorViewModel color, _) = Picking(new LinearColor(4096, 0, 0, 1));
        Assert.True(color.Hdr);

        var picker = new ColorPickerViewModel(color);
        Assert.True(picker.Hdr);
        Near(12, picker.Intensity);
        Assert.Equal(12, picker.Reach, 9);
    }

    /// <summary>
    /// The swatch of the color it opened with, and Escape, put back that color to the last digit;
    /// Escape closes it too, and Enter or a click elsewhere keeps what was picked.
    /// </summary>
    [Fact]
    public void EscapePutsBackTheColorItOpenedWith()
    {
        var original = new LinearColor(0.123456789, 0.5, 0.987654321, 0.3);
        (ColorViewModel color, List<LinearColor> set) = Picking(original);
        var picker = new ColorPickerViewModel(color);

        picker.SetRgb(0, 1, 0);
        picker.Reset();
        Assert.Equal(original, set[^1]);
        Assert.True(picker.Open);

        picker.SetHsv(0.5, 1, 1);
        picker.Close(keep: false);
        Assert.Equal(original, color.Value);
        Assert.False(picker.Open);

        var again = new ColorPickerViewModel(color);
        again.SetRgb(1, 1, 1);
        again.Close();
        Assert.Equal(new LinearColor(1, 1, 1, 0.3), color.Value);
    }

    /// <summary>A computed color is shown and not picked; a color that is no number is not written.</summary>
    [Fact]
    public void WhatCannotBeSetIsNotWritten()
    {
        List<LinearColor> set = [];
        var computed = new ColorViewModel("color", new LinearColor(1, 1, 1, 1), set.Add, computed: true);
        computed.Set(new LinearColor(0, 0, 0, 1));
        Assert.Empty(set);

        var color = new ColorViewModel("color", new LinearColor(1, 1, 1, 1), set.Add);
        color.Set(new LinearColor(double.NaN, 0, 0, 1));
        color.Set(new LinearColor(1, 1, 1, 1));
        Assert.Empty(set);
    }
}
