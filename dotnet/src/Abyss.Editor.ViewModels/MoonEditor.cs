namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's <c>Moon</c>, which makes a directional light the moon: a disk where its light comes
/// from, lit by the brightest sun, in the sky of every 3D camera with a Sky. Its fields shown as the
/// generic editor shows them; offered only to a directional light that is no sun.
/// </summary>
public sealed class MoonEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Moon";

    /// <inheritdoc/>
    public override string Title => "Moon";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override string? WhyNotAdd(string component, IReadOnlySet<string> carried) =>
        !carried.Contains(LightEditor.Directional) ? "Only a directional light is a moon"
        : carried.Contains(SunEditor.Component) ? "Already a sun"
        : null;
}
