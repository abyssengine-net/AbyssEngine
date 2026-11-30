namespace Abyss.Core;

/// <summary>
/// Shows a number field as a slider between two values, and keeps what is typed into it between
/// them.
/// </summary>
/// <remarks>
/// <para>
/// <b>It bounds the Inspector, not the field:</b> a system can write any value, and only what is
/// dragged or typed is held inside the range.
/// </para>
/// <para>
/// For a number only; elsewhere the generator warns and it does nothing. On a whole-number field the
/// slider moves between the whole numbers inside the range.
/// </para>
/// <example>
/// <code>
/// [AbyssComponent]
/// public partial struct Spin
/// {
///     [Range(0f, 10f)]
///     public float Speed;
/// }
/// </code>
/// </example>
/// </remarks>
/// <param name="min">The smallest value the slider reaches.</param>
/// <param name="max">The largest value the slider reaches.</param>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class RangeAttribute(double min, double max) : Attribute
{
    /// <summary>The smallest value the slider reaches.</summary>
    public double Min { get; } = min;

    /// <summary>The largest value the slider reaches.</summary>
    public double Max { get; } = max;
}

/// <summary>
/// What the inspector says about a field when the pointer rests on its name.
/// </summary>
/// <remarks>
/// On a field holding a struct it is the row's; a field inside that struct can have its own, which
/// is shown on its own box.
/// </remarks>
/// <param name="tooltip">The words to show.</param>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class TooltipAttribute(string tooltip) : Attribute
{
    /// <summary>The words to show.</summary>
    public string Tooltip { get; } = tooltip;
}

/// <summary>
/// Leaves a field out of the inspector's normal view.
/// </summary>
/// <remarks>
/// The field is still stored, saved in a scene and read by systems, and the Debug view still lists
/// it - Debug is everything the entity carries. On a field holding a struct it hides everything
/// inside it.
/// </remarks>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class HideInInspectorAttribute : Attribute
{
}

/// <summary>
/// Shows a <see cref="System.Numerics.Vector4"/> or <see cref="System.Numerics.Vector3"/> field as
/// a color: a swatch that opens the editor's picker, rather than its numbers. The field holds the
/// color as a screen shows it - red, green and blue from 0 to 1, <c>#FF8000</c> as (1, 0.5, 0) -
/// and a Vector4 its alpha last, 1 opaque; past 1 for an HDR color's light.
/// </summary>
/// <remarks>The Debug view still shows the numbers.</remarks>
/// <param name="showAlpha">Whether its alpha is shown and picked: a Vector4's only, and true unless said not.</param>
/// <param name="hdr">Whether it is an HDR color, picked with an intensity past 1.</param>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = true)]
public sealed class ColorUsageAttribute(bool showAlpha = true, bool hdr = false) : Attribute
{
    /// <summary>Whether its alpha is shown and picked.</summary>
    public bool ShowAlpha { get; } = showAlpha;

    /// <summary>Whether it is an HDR color.</summary>
    public bool Hdr { get; } = hdr;
}
