using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A value of a UI element a clip animates, as the Animation window's Add Property lists it: one
/// thing on the screen, and the curves it is keyed as - a color's four parts, a pair's two numbers.
/// </summary>
/// <param name="Name">What the list calls it: <c>Background Color</c>.</param>
/// <param name="Component">The component an element carries for it to be offered.</param>
/// <param name="Fields">The curves it is, each a field the engine writes: <c>BackgroundColor.r</c>.</param>
public sealed record UiProperty(string Name, string Component, IReadOnlyList<string> Fields)
{
    /// <summary>Whether it is a color: its four parts red, green, blue and alpha, or a material's three with no alpha, as an emissive color is.</summary>
    public bool IsColor => (Fields.Count == 4 && Fields[3].EndsWith(".a", StringComparison.Ordinal))
        || (Component == MaterialAnimation.Component && Fields.Count == 3 && Fields[2].EndsWith(".b", StringComparison.Ordinal));

    /// <summary>Whether two say the same: the same name, component and fields.</summary>
    public bool Equals(UiProperty? other) =>
        other is not null && Name == other.Name && Component == other.Component && Fields.SequenceEqual(other.Fields);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Name, Component, Fields.Count);
}

/// <summary>An element under an animator, as the Animation window offers its values: where it is, what it is called, and what it carries.</summary>
/// <param name="Entity">The element.</param>
/// <param name="Path">The names from the animator down to it with a <c>/</c> between them; empty for the animator itself.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Carries">The components it carries, by the engine's names.</param>
public sealed record UiAnimated(ulong Entity, string Path, string Name, IReadOnlyList<string> Carries)
{
    /// <summary>Whether two say the same, its components alike.</summary>
    public bool Equals(UiAnimated? other) =>
        other is not null && Entity == other.Entity && Path == other.Path && Name == other.Name && Carries.SequenceEqual(other.Carries);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Entity, Path, Name, Carries.Count);
}

/// <summary>One key a recorded edit makes: the curve's field and the unit of a length, the value before the edit and after it.</summary>
/// <param name="Field">The field the engine writes: <c>Node.width</c>.</param>
/// <param name="Unit">The unit of a length.</param>
/// <param name="Before">Its value before the edit, which a curve made for it starts from.</param>
/// <param name="After">Its value after, keyed at the playhead.</param>
public readonly record struct RecordedKey(string Field, LengthUnit Unit, float Before, float After);

/// <summary>
/// What a UI element's values a clip animates are: the Animation window's Add Property list, and
/// what an edit made with Record on keys of it.
/// </summary>
public static class UiAnimation
{
    internal static readonly string[] Parts = ["r", "g", "b", "a"];

    /// <summary>
    /// Every value of an element a clip animates, in the order Add Property lists them: its move,
    /// scale and turn after layout and how see-through it is, which push nothing, its colors, and its
    /// layout's lengths, which lay the document out again as they change.
    /// </summary>
    public static IReadOnlyList<UiProperty> All { get; } =
    [
        new("Position", "UiTransform", ["UiTransform.translation.x", "UiTransform.translation.y"]),
        new("Scale", "UiTransform", ["UiTransform.scale.x", "UiTransform.scale.y"]),
        new("Rotation", "UiTransform", ["UiTransform.rotation"]),
        new("Opacity", "UiOpacity", ["UiOpacity.opacity"]),
        new("Background Color", "BackgroundColor", Color("BackgroundColor")),
        new("Border Color", "BorderColor", Color("BorderColor")),
        new("Text Color", "TextColor", Color("TextColor")),
        new("Image Color", "ImageNode", Color("ImageNode.color")),
        new("Left", "Node", ["Node.left"]),
        new("Top", "Node", ["Node.top"]),
        new("Width", "Node", ["Node.width"]),
        new("Height", "Node", ["Node.height"]),
    ];

    /// <summary>The values an element carrying <paramref name="carries"/> offers, in the order of <see cref="All"/>.</summary>
    public static IReadOnlyList<UiProperty> Of(IReadOnlyList<string> carries)
    {
        ArgumentNullException.ThrowIfNull(carries);
        return [.. All.Where(property => carries.Contains(property.Component, StringComparer.Ordinal))];
    }

    /// <summary>
    /// The keys an edit with Record on makes of what it changed: an enum of a component's - a length
    /// in the length's own unit, a color as its four parts in sRGB - set from <paramref name="before"/>
    /// to <paramref name="after"/>, as Bevy's reflection writes each. None for what a clip does not
    /// animate, which the edit changes as it would without Record.
    /// </summary>
    /// <param name="component">The component, by the engine's name.</param>
    /// <param name="path">Where the enum is in it, empty for a component that is one: <c>width</c>, <c>0</c>.</param>
    /// <param name="before">Its value before, as JSON.</param>
    /// <param name="after">Its value after, as JSON.</param>
    public static IReadOnlyList<RecordedKey> KeysOf(string component, string path, string before, string after)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(path);
        if (UiLength.Read(before) is { } was && UiLength.Read(after) is { } now)
        {
            // A length becomes one the layout works out: nothing a key holds.
            if (now.Unit == UiUnit.Auto || !(component is "Node" or "UiTransform"))
            {
                return [];
            }

            LengthUnit unit = UnitOf(now.Unit);
            float from = was.Unit == now.Unit ? was.Value : 0f;
            return [new RecordedKey($"{component}.{path}", unit, from, now.Value)];
        }

        if (Srgba(before) is { } colorBefore && Srgba(after) is { } colorAfter)
        {
            string? field = (component, path) switch
            {
                ("BackgroundColor", "0" or "") => "BackgroundColor",
                ("TextColor", "0" or "") => "TextColor",
                ("ImageNode", "color") => "ImageNode.color",
                ("BorderColor", "top" or "right" or "bottom" or "left") => $"BorderColor.{path}",
                _ => null,
            };
            return field is null
                ? []
                : [.. Parts.Select((part, at) => new RecordedKey($"{field}.{part}", LengthUnit.Px, colorBefore[at], colorAfter[at]))];
        }

        return [];
    }

    /// <summary>
    /// A UI element's component as a clip shows it at a time: each length, color, scale and turn a
    /// curve of <paramref name="values"/> writes given the curve's value - a length in the curve's
    /// unit, a color from its parts in sRGB, those with no curve kept, a turn from its degrees -
    /// and each so given named, <c>Node/width</c>, for the Inspector to mark as the clip's.
    /// </summary>
    /// <param name="component">The component as the capture read it.</param>
    /// <param name="values">Each curve's value and unit, by the field it writes: <c>Node.width</c>.</param>
    public static (ComponentSnapshot Shown, IReadOnlyList<string> Animated) Shown(ComponentSnapshot component, IReadOnlyDictionary<string, (float Value, LengthUnit Unit)> values)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(values);
        string name = component.Name;
        List<string> animated = [];
        List<ChoiceSnapshot>? choices = component.Choices is { } held ? [.. held] : null;
        for (int at = 0; at < (choices?.Count ?? 0); at++)
        {
            ChoiceSnapshot choice = choices![at];
            string path = choice.Choice.Path;
            string? shown = null;
            if ((name, path) is ("Node", "left" or "top" or "width" or "height") or ("UiTransform", "translation.x" or "translation.y")
                && values.TryGetValue($"{name}.{path}", out (float Value, LengthUnit Unit) length))
            {
                shown = new UiLength(UnitOf(length.Unit), length.Value).Json;
            }
            else if (ColorOf(name, path) is { } fields && fields.Any(field => Parts.Any(part => values.ContainsKey($"{field}.{part}"))))
            {
                float[] parts = Srgba(choice.Value ?? string.Empty) ?? [1f, 1f, 1f, 1f];
                for (int part = 0; part < Parts.Length; part++)
                {
                    // The side's own curve before the one every side is written by.
                    foreach (string field in fields)
                    {
                        if (values.TryGetValue($"{field}.{Parts[part]}", out (float Value, LengthUnit Unit) written))
                        {
                            parts[part] = written.Value;
                            break;
                        }
                    }
                }

                shown = SrgbaJson(parts);
            }

            if (shown is not null)
            {
                choices[at] = choice with { Value = shown };
                animated.Add($"{name}/{path}");
            }
        }

        // A transform's numbers as the capture flattens them, one a field: `scale.x`, `rotation.cos`;
        // marked by the row they are shown on, `scale`. An opacity is one number, its own row.
        bool turned = values.TryGetValue("UiTransform.rotation", out (float Value, LengthUnit Unit) turn);
        double radians = turn.Value * Math.PI / 180.0;
        List<FieldSnapshot> numbers = [.. component.Fields];
        for (int at = 0; name is "UiTransform" or "UiOpacity" && at < numbers.Count; at++)
        {
            FieldSnapshot field = numbers[at];
            double? number = (name, field.Name) switch
            {
                ("UiTransform", "scale.x" or "scale.y") when values.TryGetValue($"UiTransform.{field.Name}", out (float Value, LengthUnit Unit) scale) => scale.Value,
                ("UiTransform", "rotation.cos") when turned => Math.Cos(radians),
                ("UiTransform", "rotation.sin") when turned => Math.Sin(radians),
                ("UiOpacity", "opacity") when values.TryGetValue("UiOpacity.opacity", out (float Value, LengthUnit Unit) faded) => faded.Value,
                _ => null,
            };
            if (number is not double shown || field.Values.Count != 1)
            {
                continue;
            }

            numbers[at] = field with { Values = [FieldValue.Of(shown)] };
            int dot = field.Name.LastIndexOf('.');
            string row = $"{name}/{(dot < 0 ? field.Name : field.Name[..dot])}";
            if (!animated.Contains(row))
            {
                animated.Add(row);
            }
        }

        return animated.Count == 0 ? (component, animated) : (component with { Choices = choices, Fields = numbers }, animated);
    }

    /// <summary>
    /// The curves that write a color an enum of a component holds, the nearer first: a side of a
    /// border's own, then the one every side is; null for an enum that is no color a clip animates.
    /// </summary>
    private static string[]? ColorOf(string component, string path) => (component, path) switch
    {
        ("BackgroundColor", "0" or "") => ["BackgroundColor"],
        ("TextColor", "0" or "") => ["TextColor"],
        ("ImageNode", "color") => ["ImageNode.color"],
        ("BorderColor", "top" or "right" or "bottom" or "left") => [$"BorderColor.{path}", "BorderColor"],
        _ => null,
    };

    /// <summary>A color's four parts in sRGB as Bevy's reflection writes them: <c>{"Srgba": {"red": .., ..}}</c>.</summary>
    internal static string SrgbaJson(float[] parts)
    {
        string Number(float value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        return $"{{\"Srgba\":{{\"red\":{Number(parts[0])},\"green\":{Number(parts[1])},\"blue\":{Number(parts[2])},\"alpha\":{Number(parts[3])}}}}}";
    }

    /// <summary>The length a curve's unit measures in.</summary>
    private static UiUnit UnitOf(LengthUnit unit) => unit switch
    {
        LengthUnit.Percent => UiUnit.Percent,
        LengthUnit.Vw => UiUnit.Vw,
        LengthUnit.Vh => UiUnit.Vh,
        LengthUnit.VMin => UiUnit.VMin,
        LengthUnit.VMax => UiUnit.VMax,
        _ => UiUnit.Px,
    };

    /// <summary>The curves a color is, a part each: <c>{field}.r</c> to <c>{field}.a</c>.</summary>
    private static string[] Color(string field) => [.. Parts.Select(part => $"{field}.{part}")];

    /// <summary>The unit a curve writes a length of <paramref name="unit"/> in.</summary>
    private static LengthUnit UnitOf(UiUnit unit) => unit switch
    {
        UiUnit.Percent => LengthUnit.Percent,
        UiUnit.Vw => LengthUnit.Vw,
        UiUnit.Vh => LengthUnit.Vh,
        UiUnit.VMin => LengthUnit.VMin,
        UiUnit.VMax => LengthUnit.VMax,
        _ => LengthUnit.Px,
    };

    /// <summary>
    /// A color as Bevy's reflection writes one - <c>{"Srgba": {"red": .., ..}}</c>, or
    /// <c>LinearRgba</c> - as its four sRGB parts, as CSS writes a color; null for anything else, which
    /// names its channels otherwise: <c>Hsla</c>'s hue, saturation and lightness.
    /// </summary>
    internal static float[]? Srgba(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().ToList() is not [JsonProperty space]
                || space.Value.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            float Channel(string name) =>
                space.Value.TryGetProperty(name, out JsonElement channel) && channel.ValueKind == JsonValueKind.Number
                    ? channel.GetSingle()
                    : float.NaN;
            float[] parts = [Channel("red"), Channel("green"), Channel("blue"), Channel("alpha")];
            if (parts.Any(float.IsNaN))
            {
                return null;
            }

            if (space.Name == "LinearRgba")
            {
                for (int at = 0; at < 3; at++)
                {
                    parts[at] = (float)ColorSpace.ToSrgb(parts[at]);
                }
            }

            return parts;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
