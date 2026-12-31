using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A value of the material a scene's object is drawn with, as a clip keys it: <c>Material.speed</c>,
/// by the name game code sets it by - a game's shader's own, or one of Bevy's own surface's as
/// <c>Shaders.Standard</c> names it - and a part of a color or a vector after another dot,
/// <c>Material.color.r</c>, <c>Material.tiling.x</c>.
/// </summary>
/// <remarks>
/// A number is keyed as the material holds it, and a color in sRGB, as a component's color is. As the game
/// plays, the clip gives the object a copy of the material of its own, so what it keys is the
/// object's alone, as the Animation window's playhead shows it; a matrix is not keyed.
/// </remarks>
public static class MaterialAnimation
{
    /// <summary>What a curve's field keying a material's value starts with, and what Add Property lists the values under.</summary>
    public const string Component = "Material";

    /// <summary>The most numbers a value keyed has: a color's or a vector's four. A matrix has sixteen.</summary>
    private const int MostParts = 4;

    /// <summary>What a color's numbers are called, in order.</summary>
    private static readonly string[] Channels = ["r", "g", "b", "a"];

    /// <summary>What a vector's numbers are called, in order.</summary>
    private static readonly string[] Axes = ["x", "y", "z", "w"];

    /// <summary>
    /// The values of Bevy's own surface a clip keys, in the order <c>Shaders.Standard</c> lists them:
    /// each by its name, the Inspector's row of <see cref="MaterialSpec.Fields"/> it is, how many of
    /// its numbers are keyed - an emission's fourth is Bevy's own - and whether it is a color.
    /// </summary>
    private static readonly (string Name, string Row, int Count, bool Color)[] Surface =
    [
        ("color", "base_color", 4, true),
        ("emissive", "emissive", 3, true),
        ("metallic", "metallic", 1, false),
        ("roughness", "perceptual_roughness", 1, false),
        ("reflectance", "reflectance", 1, false),
        ("alpha_cutoff", "alpha_cutoff", 1, false),
        ("tiling", "tiling", 2, false),
        ("offset", "offset", 2, false),
    ];

    /// <summary>
    /// The field a curve keys one number of a value by: <c>Material.speed</c> for a value of one,
    /// <c>Material.color.r</c> for a color's first, <c>Material.tiling.y</c> for a vector's second.
    /// </summary>
    /// <param name="value">The value's name, as game code sets it by.</param>
    /// <param name="count">How many numbers it has, one to four.</param>
    /// <param name="color">Whether it is a color, whose numbers are r, g, b and a rather than x, y, z and w.</param>
    /// <param name="part">Which of its numbers, from 0.</param>
    public static string FieldOf(string value, int count, bool color, int part)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MostParts);
        ArgumentOutOfRangeException.ThrowIfNegative(part);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(part, count);
        return count == 1 ? $"{Component}.{value}" : $"{Component}.{value}.{(color ? Channels : Axes)[part]}";
    }

    /// <summary>The fields a value is keyed by, a number each, in order; see <see cref="FieldOf"/>.</summary>
    public static IReadOnlyList<string> FieldsOf(string value, int count, bool color) =>
        [.. Enumerable.Range(0, count).Select(part => FieldOf(value, count, color, part))];

    /// <summary>
    /// The value a curve's field keys of a material and which of its numbers - <c>color</c> and 1 for
    /// <c>Material.color.g</c>, <c>speed</c> and none for <c>Material.speed</c> - or null for a field
    /// of anything else, as the engine reads one.
    /// </summary>
    public static (string Value, int? Part)? Split(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (!field.StartsWith(Component + ".", StringComparison.Ordinal))
        {
            return null;
        }

        string rest = field[(Component.Length + 1)..];
        int dot = rest.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            return rest.Length > 0 ? (rest, null) : null;
        }

        string part = rest[(dot + 1)..];
        int at = Array.IndexOf(Channels, part) is var channel and >= 0 ? channel : Array.IndexOf(Axes, part);
        return dot > 0 && at >= 0 ? (rest[..dot], at) : null;
    }

    /// <summary>What Add Property calls a value: its name as words, <c>Glow Color</c>.</summary>
    internal static UiProperty PropertyOf(string value, int count, bool color) =>
        new(Words.Of(value), Component, FieldsOf(value, count, color));

    /// <summary>
    /// The values of Bevy's own surface Add Property lists: its colors, numbers and where its textures
    /// are laid; where it cuts out, drawn under <paramref name="transparency"/> Mask, where it cuts.
    /// </summary>
    public static IReadOnlyList<UiProperty> Standard(AlphaKind transparency) =>
        [.. Surface
            .Where(value => value.Name != "alpha_cutoff" || transparency == AlphaKind.Mask)
            .Select(value => PropertyOf(value.Name, value.Count, value.Color))];

    /// <summary>The values of a game's shader Add Property lists, in the order it declares them: none of a matrix.</summary>
    public static IReadOnlyList<UiProperty> Shaded(IReadOnlyList<ShaderValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return [.. values.Where(Keys).Select(value => PropertyOf(value.Name, value.Count, value.IsColor))];
    }

    /// <summary>Whether a clip keys a value of a game's shader: a number, a vector or a color, not a matrix.</summary>
    internal static bool Keys(ShaderValue value) => value.Count <= MostParts;

    /// <summary>What the dopesheet calls a value's row, as it is on the object among its other values: <c>Material Glow Color</c>.</summary>
    internal static string Label(string value) => $"{Component} {Words.Of(value)}";

    /// <summary>
    /// The values of Bevy's own surface a clip keys, by their names, each with the Inspector's row of
    /// <see cref="MaterialSpec.Fields"/> it is and how many of its numbers are keyed.
    /// </summary>
    internal static IEnumerable<(string Value, MaterialField Field, int Count, bool Color)> SurfaceValues =>
        Surface.Select(value => (value.Name, MaterialSpec.Fields.First(each => each.Name == value.Row), value.Count, value.Color));
}
