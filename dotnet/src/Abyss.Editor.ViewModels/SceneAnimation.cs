using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What of a scene's objects a clip animates, as the Animation window's Add Property lists it for an
/// object under an Animator that is no UI element: its place, turn and size, a sprite's color, and a
/// light's color and strength - each a value of Bevy's the engine writes through its reflection.
/// </summary>
/// <remarks>
/// <b>A turn is keyed as its angles</b>, in degrees, the Inspector's: three for an object in 3D, and
/// one, about Z, for a sprite, which turns in the plane it is drawn in. The engine makes them one
/// rotation as it plays, and mixes clips' turns as rotations.
/// </remarks>
public static class SceneAnimation
{
    /// <summary>A sprite's turn: about Z alone.</summary>
    private static readonly UiProperty FlatRotation = new("Rotation", "Transform", ["Transform.rotation.z"]);

    /// <summary>
    /// A turn in 3D, keyed as its three angles; or, where a clip keys it as whole rotations, its
    /// orientations (<see cref="RotationKeys"/>).
    /// </summary>
    public static UiProperty Rotation { get; } = new("Rotation", "Transform", ["Transform.rotation.x", "Transform.rotation.y", "Transform.rotation.z"]);

    /// <summary>Every value of a scene's object a clip animates, in the order Add Property lists them.</summary>
    public static IReadOnlyList<UiProperty> All { get; } =
    [
        new("Position", "Transform", ["Transform.translation.x", "Transform.translation.y", "Transform.translation.z"]),
        Rotation,
        new("Scale", "Transform", ["Transform.scale.x", "Transform.scale.y", "Transform.scale.z"]),
        new("Color", "Sprite", ["Sprite.color.r", "Sprite.color.g", "Sprite.color.b", "Sprite.color.a"]),
        new("Light Color", "PointLight", ["PointLight.color.r", "PointLight.color.g", "PointLight.color.b"]),
        new("Intensity", "PointLight", ["PointLight.intensity"]),
        new("Range", "PointLight", ["PointLight.range"]),
        new("Light Color", "SpotLight", ["SpotLight.color.r", "SpotLight.color.g", "SpotLight.color.b"]),
        new("Intensity", "SpotLight", ["SpotLight.intensity"]),
        new("Range", "SpotLight", ["SpotLight.range"]),
        new("Light Color", "DirectionalLight", ["DirectionalLight.color.r", "DirectionalLight.color.g", "DirectionalLight.color.b"]),
        new("Illuminance", "DirectionalLight", ["DirectionalLight.illuminance"]),
    ];

    /// <summary>
    /// The values an object carrying <paramref name="carries"/> offers, in the order of
    /// <see cref="All"/>: a sprite's turn about Z alone.
    /// </summary>
    public static IReadOnlyList<UiProperty> Of(IReadOnlyList<string> carries)
    {
        ArgumentNullException.ThrowIfNull(carries);
        bool flat = carries.Contains("Sprite", StringComparer.Ordinal);
        return [.. All
            .Where(property => carries.Contains(property.Component, StringComparer.Ordinal))
            .Select(property => flat && property.Name == "Rotation" && property.Component == "Transform" ? FlatRotation : property)];
    }

    /// <summary>
    /// Every value a clip's curves are grouped by in the dopesheet: a UI element's and a scene
    /// object's. A sprite's turn about Z is the turn's one part.
    /// </summary>
    internal static IReadOnlyList<UiProperty> Grouped { get; } = [.. UiAnimation.All, .. All];

    /// <summary>Each field of <see cref="Grouped"/>, by its place: properties in their order, each's parts in theirs.</summary>
    private static readonly Dictionary<string, int> Ranks = Grouped
        .SelectMany(property => property.Fields)
        .Select((field, at) => (field, at))
        .GroupBy(each => each.field, StringComparer.Ordinal)
        .ToDictionary(group => group.Key, group => group.First().at, StringComparer.Ordinal);

    /// <summary>
    /// Where a clip's curve of <paramref name="field"/> goes among one object's, as Add Property and the
    /// dopesheet list them (<see cref="AnimationClipDocument.Order(Func{string, int})"/>): a UI element's
    /// and a scene object's values in their order, Position before Rotation before Scale, each by its
    /// parts, x before y; then a game's own fields; then blend shapes' weights; then the values of
    /// the material it is drawn with (<see cref="MaterialAnimation"/>).
    /// </summary>
    public static int Rank(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return Ranks.TryGetValue(field, out int at) ? at
            : MaterialAnimation.Split(field) is not null ? Ranks.Count + 2
            : BlendShapes.ShapeOf(field) is null ? Ranks.Count
            : Ranks.Count + 1;
    }

    /// <summary>
    /// Fields grouped as Add Property and the dopesheet show a game's own: a vector's axes - a run of
    /// <c>.X</c>, <c>.Y</c>, and on to <c>.W</c>, after one name, <c>Acme.Game.Stride.Velocity</c> -
    /// as one, by that name; any other field alone, by its own. In the order the fields come.
    /// </summary>
    internal static IReadOnlyList<(string Name, IReadOnlyList<string> Fields)> Vectors(IReadOnlyList<string> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        string[] axes = ["X", "Y", "Z", "W"];
        List<(string, IReadOnlyList<string>)> grouped = [];
        HashSet<string> taken = new(StringComparer.Ordinal);
        foreach (string field in fields)
        {
            if (taken.Contains(field))
            {
                continue;
            }

            int dot = field.LastIndexOf('.');
            string last = dot > 0 ? field[(dot + 1)..] : string.Empty;
            if (last is "X" or "x")
            {
                string stem = field[..dot];
                bool upper = last == "X";
                List<string> run = [field];
                for (int axis = 1; axis < axes.Length; axis++)
                {
                    string next = $"{stem}.{(upper ? axes[axis] : axes[axis].ToLowerInvariant())}";
                    if (!fields.Contains(next, StringComparer.Ordinal) || taken.Contains(next))
                    {
                        break;
                    }

                    run.Add(next);
                }

                if (run.Count >= 2)
                {
                    grouped.Add((stem, run));
                    taken.UnionWith(run);
                    continue;
                }
            }

            grouped.Add((field, [field]));
            taken.Add(field);
        }

        return grouped;
    }

    /// <summary>
    /// The curves that write the color an enum of a scene object's component holds, a channel each -
    /// a sprite's four, a light's three - or null for an enum that is no color a clip animates.
    /// </summary>
    internal static string[]? ColorFields(string component, string path) => (component, path) switch
    {
        ("Sprite", "color") => ["Sprite.color.r", "Sprite.color.g", "Sprite.color.b", "Sprite.color.a"],
        ("PointLight" or "SpotLight" or "DirectionalLight", "color") => [$"{component}.color.r", $"{component}.color.g", $"{component}.color.b"],
        _ => null,
    };

    /// <summary>
    /// The keys an edit of a scene object's color makes, a channel each, from <paramref name="before"/>
    /// to <paramref name="after"/>, each as Bevy's reflection writes a color, in sRGB as the engine
    /// keys one: a color is one value, keyed whole where any channel changed. None where none did, or
    /// it is no color a clip animates.
    /// </summary>
    internal static IReadOnlyList<RecordedKey> KeysOf(string component, string path, string before, string after)
    {
        if (ColorFields(component, path) is not { } fields || UiAnimation.Srgba(before) is not { } was || UiAnimation.Srgba(after) is not { } now
            || Enumerable.Range(0, fields.Length).All(at => was[at] == now[at]))
        {
            return [];
        }

        return [.. fields.Select((field, at) => new RecordedKey(field, LengthUnit.Px, was[at], now[at]))];
    }

    /// <summary>
    /// A scene object's component as a clip shows it at a time: each number a curve of
    /// <paramref name="values"/> writes - <c>PointLight.intensity</c>, a game's <c>Footing.Plant</c> -
    /// given the curve's value, a flag on from 0.5 and a whole number rounded as the engine writes
    /// them, and a color the channels its curves write, in sRGB; each so given named by the row it is
    /// shown on, <c>PointLight/intensity</c>, a vector's axis by its vector's, <c>Footing/Drift</c>,
    /// for the Inspector to tint. A transform is shown by its pose.
    /// </summary>
    /// <param name="component">The component as the capture read it.</param>
    /// <param name="values">Each curve's value at the time, by the field it writes.</param>
    internal static (ComponentSnapshot Shown, IReadOnlyList<string> Animated) Shown(ComponentSnapshot component, IReadOnlyDictionary<string, float> values)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(values);
        string name = component.Name;
        List<string> animated = [];
        List<ChoiceSnapshot>? choices = component.Choices is { } held ? [.. held] : null;
        for (int at = 0; at < (choices?.Count ?? 0); at++)
        {
            ChoiceSnapshot choice = choices![at];
            if (ColorFields(name, choice.Choice.Path) is not { } fields || !fields.Any(values.ContainsKey))
            {
                continue;
            }

            float[] parts = UiAnimation.Srgba(choice.Value ?? string.Empty) ?? [1f, 1f, 1f, 1f];
            for (int part = 0; part < fields.Length; part++)
            {
                if (values.TryGetValue(fields[part], out float written))
                {
                    parts[part] = written;
                }
            }

            choices[at] = choice with { Value = UiAnimation.SrgbaJson(parts) };
            animated.Add($"{name}/{choice.Choice.Path}");
        }

        List<FieldSnapshot> numbers = [.. component.Fields];
        for (int at = 0; name != "Transform" && at < numbers.Count; at++)
        {
            FieldSnapshot field = numbers[at];
            if (field.Values.Count != 1 || !values.TryGetValue($"{name}.{field.Name}", out float written))
            {
                continue;
            }

            FieldValue shown = field.Kind switch
            {
                FieldKind.F32 or FieldKind.F64 => FieldValue.Of(written),
                FieldKind.Bool => FieldValue.Whole(written >= 0.5f ? 1L : 0L),
                _ => FieldValue.Whole((long)Math.Round(written)),
            };
            numbers[at] = field with { Values = [shown] };

            // Marked by the row it is shown on: a vector's axis, Drift.X, by its vector's, Drift.
            int dot = field.Name.LastIndexOf('.');
            string row = $"{name}/{(dot > 0 ? field.Name[..dot] : field.Name)}";
            if (!animated.Contains(row))
            {
                animated.Add(row);
            }
        }

        return animated.Count == 0 ? (component, animated) : (component with { Choices = choices, Fields = numbers }, animated);
    }
}
