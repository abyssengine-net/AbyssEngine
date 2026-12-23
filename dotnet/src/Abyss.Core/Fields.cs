using System.ComponentModel;
using System.Numerics;

namespace Abyss.Core;

/// <summary>
/// The engine's components' fields a tween moves (<see cref="World.Tween{T}(ulong, Field{T}, T, float, Ease, float, int, bool, bool, T?)"/>), each typed by what it holds. A game's
/// build writes the game's own <c>Fields</c>, with these, the game's components' fields and those of the packages it
/// uses beside them, each a package's under its full name: <c>Fields.Transform.Translation</c>, <c>Fields.Wobble.Offset</c>,
/// <c>Fields.Abyss.Physics2D.Rigidbody2D.LinearVelocity</c>.
/// </summary>
public static class Fields
{
    /// <summary>Where an entity is, how it is turned, and how big it is.</summary>
    public static class Transform
    {
        /// <summary>Where it is, from its parent's place.</summary>
        public static Field<Vector3> Translation { get; } = Field<Vector3>.Of("Transform.translation.x\nTransform.translation.y\nTransform.translation.z");

        /// <summary>How it is turned, turned whole, the shorter way round.</summary>
        public static Field<Quaternion> Rotation { get; } = Field<Quaternion>.Of("Transform.rotation");

        /// <summary>How big it is, on each axis.</summary>
        public static Field<Vector3> Scale { get; } = Field<Vector3>.Of("Transform.scale.x\nTransform.scale.y\nTransform.scale.z");
    }

    /// <summary>What moves an entity along a spline while the game plays.</summary>
    public static class SplineFollower
    {
        /// <summary>How fast it goes along the spline, in units a second.</summary>
        public static Field<float> Speed { get; } = Field<float>.Of("SplineFollower.speed");

        /// <summary>How far along the spline it is, in units from the first knot.</summary>
        public static Field<float> Distance { get; } = Field<float>.Of("SplineFollower.distance");
    }

    /// <summary>A sprite.</summary>
    public static class Sprite
    {
        /// <summary>What its picture is tinted by, in sRGB from 0 to 1, how see-through last.</summary>
        public static Field<Vector4> Color { get; } = Field<Vector4>.Of(ColorOf("Sprite.color"));
    }

    /// <summary>A light shining every way from a point.</summary>
    public static class PointLight
    {
        /// <summary>Its color, in sRGB from 0 to 1.</summary>
        public static Field<Vector3> Color { get; } = Field<Vector3>.Of("PointLight.color.r\nPointLight.color.g\nPointLight.color.b");

        /// <summary>How bright it is, in lumens.</summary>
        public static Field<float> Intensity { get; } = Field<float>.Of("PointLight.intensity");

        /// <summary>How far it reaches.</summary>
        public static Field<float> Range { get; } = Field<float>.Of("PointLight.range");
    }

    /// <summary>A light shining in a cone.</summary>
    public static class SpotLight
    {
        /// <summary>Its color, in sRGB from 0 to 1.</summary>
        public static Field<Vector3> Color { get; } = Field<Vector3>.Of("SpotLight.color.r\nSpotLight.color.g\nSpotLight.color.b");

        /// <summary>How bright it is, in lumens.</summary>
        public static Field<float> Intensity { get; } = Field<float>.Of("SpotLight.intensity");

        /// <summary>How far it reaches.</summary>
        public static Field<float> Range { get; } = Field<float>.Of("SpotLight.range");
    }

    /// <summary>A light shining one way everywhere, as the sun does.</summary>
    public static class DirectionalLight
    {
        /// <summary>Its color, in sRGB from 0 to 1.</summary>
        public static Field<Vector3> Color { get; } = Field<Vector3>.Of("DirectionalLight.color.r\nDirectionalLight.color.g\nDirectionalLight.color.b");

        /// <summary>How bright it is, in lux.</summary>
        public static Field<float> Illuminance { get; } = Field<float>.Of("DirectionalLight.illuminance");
    }

    /// <summary>How a UI element is moved, scaled and turned once laid out, pushing nothing else.</summary>
    public static class UiTransform
    {
        /// <summary>How far it is moved, in pixels.</summary>
        public static Field<Vector2> Translation { get; } = Field<Vector2>.Of("UiTransform.translation.x\nUiTransform.translation.y");

        /// <summary>How big it is drawn, on each axis.</summary>
        public static Field<Vector2> Scale { get; } = Field<Vector2>.Of("UiTransform.scale.x\nUiTransform.scale.y");

        /// <summary>How far it is turned, in degrees.</summary>
        public static Field<float> Rotation { get; } = Field<float>.Of("UiTransform.rotation");
    }

    /// <summary>How see-through a UI element is, everything in it too.</summary>
    public static class UiOpacity
    {
        /// <summary>From 0, unseen, to 1.</summary>
        public static Field<float> Opacity { get; } = Field<float>.Of("UiOpacity.opacity");
    }

    /// <summary>What a UI element does to the picture behind it: its backdrop filter.</summary>
    public static class BackdropFilter
    {
        /// <summary>How far the picture behind is blurred, in the interface's pixels, as far as a browser's <c>blur()</c> of the same length: 0 not at all.</summary>
        public static Field<float> Blur { get; } = Field<float>.Of("BackdropFilter.blur");

        /// <summary>How colorful the picture behind is: 1 as it is, 0 gray.</summary>
        public static Field<float> Saturation { get; } = Field<float>.Of("BackdropFilter.saturation");

        /// <summary>How bright the picture behind is: 1 as it is, less darker.</summary>
        public static Field<float> Brightness { get; } = Field<float>.Of("BackdropFilter.brightness");

        /// <summary>How wide the rounded rim of liquid glass is, in the interface's pixels: 0 flat.</summary>
        public static Field<float> Liquid { get; } = Field<float>.Of("BackdropFilter.liquid");
    }

    /// <summary>A UI element's background.</summary>
    public static class BackgroundColor
    {
        /// <summary>Its color, in sRGB from 0 to 1, how see-through last.</summary>
        public static Field<Vector4> Color { get; } = Field<Vector4>.Of(ColorOf("BackgroundColor"));
    }

    /// <summary>A UI element's border.</summary>
    public static class BorderColor
    {
        /// <summary>Its color, every side's, in sRGB from 0 to 1, how see-through last.</summary>
        public static Field<Vector4> Color { get; } = Field<Vector4>.Of(ColorOf("BorderColor"));
    }

    /// <summary>A UI text's color.</summary>
    public static class TextColor
    {
        /// <summary>Its color, in sRGB from 0 to 1, how see-through last.</summary>
        public static Field<Vector4> Color { get; } = Field<Vector4>.Of(ColorOf("TextColor"));
    }

    /// <summary>A UI element's picture.</summary>
    public static class ImageNode
    {
        /// <summary>What it is tinted by, in sRGB from 0 to 1, how see-through last.</summary>
        public static Field<Vector4> Color { get; } = Field<Vector4>.Of(ColorOf("ImageNode.color"));
    }

    /// <summary>How a UI element is laid out.</summary>
    public static class Node
    {
        /// <summary>How far it is from its parent's left.</summary>
        public static Field<UiLength> Left { get; } = Field<UiLength>.Of("Node.left");

        /// <summary>How far it is from its parent's top.</summary>
        public static Field<UiLength> Top { get; } = Field<UiLength>.Of("Node.top");

        /// <summary>How wide it is laid out.</summary>
        public static Field<UiLength> Width { get; } = Field<UiLength>.Of("Node.width");

        /// <summary>How tall it is laid out.</summary>
        public static Field<UiLength> Height { get; } = Field<UiLength>.Of("Node.height");
    }

    /// <summary>A camera's clouds.</summary>
    public static class Clouds
    {
        /// <summary>How much of the sky is cloud, from 0 (clear) to 1 (overcast).</summary>
        public static Field<float> Coverage { get; } = Field<float>.Of("Clouds.coverage");

        /// <summary>How thick each cloud is.</summary>
        public static Field<float> Density { get; } = Field<float>.Of("Clouds.density");

        /// <summary>What the clouds are like, from 0 (flat sheets) to 1 (towering heaps).</summary>
        public static Field<float> CloudType { get; } = Field<float>.Of("Clouds.cloud_type");

        /// <summary>Where the wind blows them, in meters a second along X and Z.</summary>
        public static Field<Vector2> Wind { get; } = Field<Vector2>.Of("Clouds.wind.x\nClouds.wind.y");

        /// <summary>Their color, in sRGB from 0 to 1, its alpha unused.</summary>
        public static Field<Vector4> Color { get; } = Field<Vector4>.Of(ColorOf("Clouds.color"));
    }

    /// <summary>A color's four parts as a clip's curves name them: red, green, blue and how see-through.</summary>
    private static string ColorOf(string field) => $"{field}.r\n{field}.g\n{field}.b\n{field}.a";
}

/// <summary>
/// What a package's build says of one field of its components a tween moves, for the build of a game using the package
/// to write its key into the game's <c>Fields</c>: written by the source generator. Not for a game's own code.
/// </summary>
/// <param name="component">The component.</param>
/// <param name="field">The field's name, which its key in <c>Fields</c> is called.</param>
/// <param name="value">What the field holds, which a tween moves it to.</param>
/// <param name="names">The field's numbers' names, as a clip's curves name them, one a line.</param>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class PackageFieldAttribute(Type component, string field, Type value, string names) : Attribute
{
    /// <summary>The component.</summary>
    public Type Component { get; } = component;

    /// <summary>The field's name, which its key in <c>Fields</c> is called.</summary>
    public string Field { get; } = field;

    /// <summary>What the field holds, which a tween moves it to.</summary>
    public Type Value { get; } = value;

    /// <summary>The field's numbers' names, as a clip's curves name them, one a line.</summary>
    public string Names { get; } = names;
}
