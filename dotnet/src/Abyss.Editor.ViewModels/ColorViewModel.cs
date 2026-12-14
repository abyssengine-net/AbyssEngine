using System.Globalization;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A color as light adds up: linear red, green and blue, which an HDR color takes past 1, and
/// its alpha.
/// </summary>
/// <remarks>
/// What every color the inspector shows is turned into, whatever the engine keeps it as - Bevy's
/// <c>LinearRgba</c> is this already, and its <c>Srgba</c> is the same color through
/// <see cref="ColorSpace.ToSrgb"/> - so the swatch and the picker have one kind of color to
/// draw, and a color is written back in the space it was kept in.
/// </remarks>
/// <param name="R">Red.</param>
/// <param name="G">Green.</param>
/// <param name="B">Blue.</param>
/// <param name="A">Alpha: 0 is clear, 1 is opaque.</param>
public readonly record struct LinearColor(double R, double G, double B, double A)
{
    /// <summary>Its brightest channel of the three, which is past 1 for an HDR color.</summary>
    public double Brightest => Math.Max(R, Math.Max(G, B));
}

/// <summary>
/// The arithmetic between the colors a person sees and the colors light adds up in, as Bevy does
/// it, and the forms a person types a color in.
/// </summary>
public static class ColorSpace
{
    /// <summary>A channel as a person sees it, sRGB, made linear.</summary>
    /// <remarks>
    /// Bevy's own, to the constant (bevy_color 0.20.1, <c>src/srgba.rs:205-214</c>), so a color
    /// read here and written back is the color Bevy would have made of it: nothing at or below 0
    /// is changed, a straight line near black, and the 2.4 curve above it.
    /// </remarks>
    /// <param name="srgb">The channel as a person sees it.</param>
    public static double ToLinear(double srgb) =>
        srgb <= 0 ? srgb : srgb <= 0.04045 ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);

    /// <summary>A linear channel made sRGB, as a person sees it.</summary>
    /// <remarks>Bevy's own, the other way (<c>src/srgba.rs:215-225</c>); past 1 it keeps going up the curve.</remarks>
    /// <param name="linear">The channel as light adds up.</param>
    public static double ToSrgb(double linear) =>
        linear <= 0 ? linear : linear <= 0.0031308 ? linear * 12.92 : (1.055 * Math.Pow(linear, 1.0 / 2.4)) - 0.055;

    /// <summary>A color's hue, saturation and value, each from 0 to 1, from its red, green and blue.</summary>
    /// <remarks>The hue of a gray is 0, and so is the saturation of black: neither has one.</remarks>
    public static (double H, double S, double V) ToHsv(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double range = max - min;
        double hue = 0;

        if (range > 0)
        {
            hue = max == r ? (g - b) / range : max == g ? ((b - r) / range) + 2 : ((r - g) / range) + 4;
            hue /= 6;
            if (hue < 0)
            {
                hue += 1;
            }
        }

        return (hue, max > 0 ? range / max : 0, max);
    }

    /// <summary>A color's red, green and blue from its hue, saturation and value, each from 0 to 1.</summary>
    public static (double R, double G, double B) FromHsv(double h, double s, double v)
    {
        double sixth = (h - Math.Floor(h)) * 6;
        double Channel(double n)
        {
            double k = (n + sixth) % 6;
            return v - (v * s * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1))));
        }

        return (Channel(5), Channel(3), Channel(1));
    }

    /// <summary>A color as six hexadecimal digits, <c>RRGGBB</c>, as the picker writes it.</summary>
    /// <remarks>Each channel from 0 to 1, rounded to the nearest of 256 steps; past either end, the end.</remarks>
    public static string Hex(double r, double g, double b) =>
        string.Create(CultureInfo.InvariantCulture, $"{Byte(r):X2}{Byte(g):X2}{Byte(b):X2}");

    /// <summary>
    /// Reads a color typed in hexadecimal: <c>RRGGBB</c>, or <c>RRGGBBAA</c> with its alpha, with
    /// or without a <c>#</c> before it.
    /// </summary>
    /// <param name="text">What was typed.</param>
    /// <param name="color">Its channels, each from 0 to 1, and its alpha if it said one.</param>
    /// <returns>Whether it was a color.</returns>
    public static bool TryHex(string text, out (double R, double G, double B, double? A) color)
    {
        ArgumentNullException.ThrowIfNull(text);
        color = default;

        string digits = text.Trim().TrimStart('#');
        if ((digits.Length != 6 && digits.Length != 8)
            || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
        {
            return false;
        }

        // Six digits are the top three bytes of eight; the alpha is said only by eight.
        if (digits.Length == 6)
        {
            value <<= 8;
        }

        color = (
            (value >> 24) / 255.0,
            ((value >> 16) & 0xFF) / 255.0,
            ((value >> 8) & 0xFF) / 255.0,
            digits.Length == 8 ? (value & 0xFF) / 255.0 : null);
        return true;
    }

    /// <summary>
    /// An HDR color as an ordinary color and how many stops brighter it is: the color a person
    /// picks, and its intensity.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The brightest linear channel, if it is past 1, divides all three, so the color left has its
    /// brightest channel at 1, and the intensity is how many doublings that took. A color inside 1
    /// has an intensity of 0 and is itself, and a color a hair past 1 is a hair past 0.
    /// </para>
    /// <para>The alpha is not a channel of light and is kept as it is.</para>
    /// </remarks>
    /// <param name="color">The color.</param>
    /// <returns>The ordinary color, in sRGB, and the stops.</returns>
    public static (double R, double G, double B, double Intensity) Split(LinearColor color)
    {
        double scale = Math.Max(1, color.Brightest);
        return (ToSrgb(color.R / scale), ToSrgb(color.G / scale), ToSrgb(color.B / scale), Math.Log2(scale));
    }

    /// <summary>An ordinary color made that many stops brighter, or darker for fewer than none; see <see cref="Split"/>.</summary>
    /// <remarks>What <see cref="Split"/> does, the other way.</remarks>
    /// <param name="r">Red, as a person sees it.</param>
    /// <param name="g">Green.</param>
    /// <param name="b">Blue.</param>
    /// <param name="a">Alpha, kept as it is.</param>
    /// <param name="intensity">How many stops: each one doubles the light.</param>
    public static LinearColor Join(double r, double g, double b, double a, double intensity)
    {
        double scale = Math.Pow(2, intensity);
        return new LinearColor(ToLinear(r) * scale, ToLinear(g) * scale, ToLinear(b) * scale, a);
    }

    /// <summary>What a screen shows of a color: sRGB, each channel held between 0 and 1.</summary>
    /// <remarks>
    /// What a swatch is painted in. An HDR color past 1 is shown at 1.
    /// </remarks>
    public static (double R, double G, double B) Shown(LinearColor color) =>
        (Math.Clamp(ToSrgb(color.R), 0, 1), Math.Clamp(ToSrgb(color.G), 0, 1), Math.Clamp(ToSrgb(color.B), 0, 1));

    private static int Byte(double channel) => (int)Math.Round(Math.Clamp(channel, 0, 1) * 255, MidpointRounding.AwayFromZero);
}

/// <summary>
/// A color in the Inspector: its name, and a swatch that opens a picker.
/// </summary>
/// <remarks>
/// <para>
/// One row for the color instead of one per channel: a swatch that opens
/// <see cref="ColorPickerViewModel"/> when clicked.
/// </para>
/// <para>
/// It is HDR when declared so or when it holds light past 1. A field is declared HDR by its
/// <c>ColorUsage</c> (in Rust, <c>#[reflect(@ColorUsage(true, true))]</c>), and a surface's emission
/// is HDR without alpha, being light the surface gives off. A color with a channel past 1 is HDR
/// regardless, so opening its picker cannot clamp it to 1.
/// </para>
/// <para>
/// The color's owner (a Bevy enum, a surface) writes it back in the color space it stores, and holds
/// it on screen while it is picked, as a dragged number is held.
/// </para>
/// </remarks>
public sealed class ColorViewModel : ICopyable
{
    private readonly Action<LinearColor> _set;
    private readonly Action<bool>? _held;
    private readonly Func<bool>? _animated;
    private readonly bool _hdr;
    private LinearColor _value;
    private bool _editing;
    private bool _mixed;

    internal ColorViewModel(
        string name,
        LinearColor value,
        Action<LinearColor> set,
        bool alpha = true,
        bool hdr = false,
        bool computed = false,
        string? tooltip = null,
        Action<bool>? held = null,
        Func<bool>? animated = null)
    {
        Name = name;
        _value = value;
        _set = set;
        ShowsAlpha = alpha;
        _hdr = hdr;
        Computed = computed;
        Tooltip = tooltip;
        _held = held;
        _animated = animated;
    }

    /// <summary>What the row is called.</summary>
    public string Name { get; }

    /// <summary>Whether it shows the Animation window's clip at the playhead, not its owner's own color; see <see cref="InspectorViewModel.Animated"/>.</summary>
    public bool Animated => _animated?.Invoke() ?? false;

    /// <summary>What to say when the pointer rests on its name, as a number's <see cref="FieldViewModel.Tooltip"/>.</summary>
    public string? Tooltip { get; }

    /// <summary>Whether Bevy works it out, so it is shown and not picked, as a computed number is.</summary>
    public bool Computed { get; }

    /// <summary>Whether its alpha is shown and picked, which is true unless the field says not.</summary>
    public bool ShowsAlpha { get; }

    /// <summary>Whether it is an HDR color: said to be, or holding light past 1. See the remarks on the class.</summary>
    public bool Hdr => _hdr || _value.Brightest > 1;

    /// <summary>The color, as light adds up.</summary>
    public LinearColor Value => _value;

    /// <summary>Whether its picker is open; set by the panel.</summary>
    /// <remarks>
    /// While it is, what the world says does not move the color under the person picking it; closing
    /// puts back whatever the world said meanwhile.
    /// </remarks>
    public bool Editing
    {
        get => _editing;
        set
        {
            if (Assignment.Changed(ref _editing, value))
            {
                _held?.Invoke(value);
            }
        }
    }

    /// <summary>
    /// Whether the others picked hold another color here, which the panel shows as a dash on the
    /// swatch; false while one is picked.
    /// </summary>
    public bool Mixed
    {
        get => _mixed;
        private set => _mixed = value;
    }

    /// <summary>Says whether any of <paramref name="peers"/>, the same color on the others picked, is another.</summary>
    internal void Compare(IEnumerable<ColorViewModel> peers) => Mixed = peers.Any(peer => peer._value != _value);

    /// <summary>Says whether what it stands for differs, where that is more than one color of its own: a border's four sides.</summary>
    internal void Differs(bool mixed) => Mixed = mixed;

    /// <summary>Asks for the color to be this one, which the holder writes in the space it keeps it in.</summary>
    /// <param name="value">The color, as light adds up.</param>
    /// <remarks>Asked for even when it is this one's, while the others picked hold another.</remarks>
    public void Set(LinearColor value)
    {
        if (Computed || (value == _value && !_mixed) || !Finite(value))
        {
            return;
        }

        _value = value;
        _set(value);
    }

    /// <summary>
    /// What Copy puts on the clipboard: the color as text, <c>#RRGGBB</c> and the like; see
    /// <see cref="CopiedText.Color"/>. Null while the entities picked hold different ones.
    /// </summary>
    public string? Copied => _mixed ? null : CopiedText.Color(_value);

    /// <summary>Why Paste cannot take <paramref name="text"/> as a color, or null when it can; see <see cref="CopiedText.TryColor"/>.</summary>
    public string? WhyNotPasted(string? text) =>
        Computed ? Copying.Unsettable
        : text is null ? Copying.NoText
        : CopiedText.TryColor(text, out _) ? null
        : "The clipboard holds no color: it takes one as #RRGGBB, #RRGGBBAA or Color(r,g,b,a).";

    /// <summary>
    /// Sets the color from <paramref name="text"/>, on every entity picked. One that shows no alpha
    /// keeps its own, since nothing a person can see of it would say it changed.
    /// </summary>
    public bool Paste(string text)
    {
        if (WhyNotPasted(text) is not null || !CopiedText.TryColor(text, out LinearColor pasted))
        {
            return false;
        }

        Set(ShowsAlpha ? pasted : pasted with { A = _value.A });
        return true;
    }

    /// <summary>Shows what the holder says the color is now. Interface thread.</summary>
    internal void Update(LinearColor value)
    {
        if (value == _value)
        {
            return;
        }

        _value = value;
    }

    private static bool Finite(LinearColor value) =>
        double.IsFinite(value.R) && double.IsFinite(value.G) && double.IsFinite(value.B) && double.IsFinite(value.A);
}
