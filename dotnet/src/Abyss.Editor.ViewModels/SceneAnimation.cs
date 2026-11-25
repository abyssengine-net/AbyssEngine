namespace Abyss.Editor.ViewModels;

/// <summary>
/// What of a scene's objects a clip animates, as the Animation window's Add Property lists it for an
/// object under an Animator that is no UI element: its place, turn and size, a sprite's color, and a
/// light's color and strength — each a value of Bevy's the engine writes through its reflection.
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
}
