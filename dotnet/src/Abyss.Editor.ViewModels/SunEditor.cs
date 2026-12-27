namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's <c>Sun</c>, which makes a directional light the sun: a disk where its light comes
/// from, in the sky of every 3D camera with a Sky. Shown as its fields are; offered only to a
/// directional light that is no moon.
/// </summary>
public sealed class SunEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Sun";

    /// <inheritdoc/>
    public override string Title => "Sun";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override string? WhyNotAdd(string component, IReadOnlySet<string> carried) =>
        !carried.Contains(LightEditor.Directional) ? "Only a directional light is a sun"
        : carried.Contains(MoonEditor.Component) ? "Already a moon"
        : null;
}
