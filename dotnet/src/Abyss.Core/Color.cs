using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// A color as a screen shows it and a person picks it: red, green and blue in sRGB from 0 to 1, <c>#FF8000</c> as
/// (1, 0.5, 0), and alpha last, 1 opaque. Past 1 is an HDR color's light. Every color the engine takes or gives is one.
/// </summary>
/// <remarks>
/// A component's <see cref="Color"/> field is shown in the Inspector as a swatch that opens the color picker;
/// <see cref="ColorUsageAttribute"/> says whether its alpha is picked and whether it is HDR.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct Color : IEquatable<Color>
{
    /// <summary>Red, sRGB, 0 to 1.</summary>
    public float R;

    /// <summary>Green, sRGB, 0 to 1.</summary>
    public float G;

    /// <summary>Blue, sRGB, 0 to 1.</summary>
    public float B;

    /// <summary>Alpha: 0 see-through, 1 opaque.</summary>
    public float A;

    /// <summary>A color of red, green and blue in sRGB from 0 to 1, and alpha, opaque unless said.</summary>
    public Color(float r, float g, float b, float a = 1f)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    /// <summary>Opaque white.</summary>
    public static Color White { get; } = new(1f, 1f, 1f);

    /// <summary>Opaque black.</summary>
    public static Color Black { get; } = new(0f, 0f, 0f);

    /// <summary>Black with no alpha: nothing shows.</summary>
    public static Color Transparent { get; } = new(0f, 0f, 0f, 0f);

    /// <summary>
    /// The color a hex code writes: <c>#RGB</c>, <c>#RGBA</c>, <c>#RRGGBB</c> or <c>#RRGGBBAA</c>, the <c>#</c>
    /// optional, as a paint program or a stylesheet writes it.
    /// </summary>
    /// <exception cref="FormatException"><paramref name="hex"/> is none of those.</exception>
    public static Color Hex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);
        ReadOnlySpan<char> digits = hex.AsSpan().Trim();
        if (digits.StartsWith("#"))
        {
            digits = digits[1..];
        }

        bool doubled = digits.Length is 6 or 8;
        if (!(doubled || digits.Length is 3 or 4)
            || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint written))
        {
            throw new FormatException($"\"{hex}\" is no hex color: #RGB, #RGBA, #RRGGBB or #RRGGBBAA.");
        }

        // Each part is one or two digits from the left; an alpha not written is opaque.
        int width = doubled ? 2 : 1;
        int parts = digits.Length / width;
        float Part(int index)
        {
            if (index >= parts)
            {
                return 1f;
            }

            uint part = (written >> ((parts - 1 - index) * width * 4)) & (doubled ? 0xFFu : 0xFu);
            return (doubled ? part : part * 17) / 255f;
        }

        return new Color(Part(0), Part(1), Part(2), Part(3));
    }

    /// <summary>
    /// Its red, green and blue as light adds them up, linear, alpha unchanged: what a shader's own color values
    /// hold. Bevy's conversion, so the engine reaches the same numbers.
    /// </summary>
    public readonly Vector4 ToLinear() => new(Linear(R), Linear(G), Linear(B), A);

    /// <summary>The color whose linear red, green and blue are <paramref name="linear"/>'s X, Y and Z, its W alpha.</summary>
    public static Color FromLinear(Vector4 linear) => new(Srgb(linear.X), Srgb(linear.Y), Srgb(linear.Z), linear.W);

    /// <inheritdoc/>
    public readonly bool Equals(Color other) => R.Equals(other.R) && G.Equals(other.G) && B.Equals(other.B) && A.Equals(other.A);

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is Color other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode() => HashCode.Combine(R, G, B, A);

    /// <summary>Its four numbers, red first: <c>(1, 0.5, 0, 1)</c>.</summary>
    public override readonly string ToString() => string.Create(CultureInfo.InvariantCulture, $"({R}, {G}, {B}, {A})");

    /// <summary>Whether the two are the same color, number for number.</summary>
    public static bool operator ==(Color left, Color right) => left.Equals(right);

    /// <summary>Whether the two differ in any number.</summary>
    public static bool operator !=(Color left, Color right) => !left.Equals(right);

    // bevy_color 0.20.1 srgba.rs:205 gamma_function and :217 its inverse: 0 and below left as they are, and parts
    // past 1, an HDR color's, keep growing rather than clamping. In doubles, so 1 comes back 1 both ways.
    private static float Linear(float value) =>
        value <= 0f ? value : value <= 0.04045f ? value / 12.92f : (float)Math.Pow((value + 0.055) / 1.055, 2.4);

    private static float Srgb(float value) =>
        value <= 0f ? value : value <= 0.0031308f ? value * 12.92f : (float)((1.055 * Math.Pow(value, 1.0 / 2.4)) - 0.055);
}
