namespace Abyss.Orbit;

/// <summary>
/// A level of the Settings list, an instance of <c>level-button.ui</c> placed in <c>settings.ui</c>
/// six times, each named in that file: its own class for each, hearing its own clicks.
/// </summary>
partial class LevelButtonView
{
    /// <summary>Which level it is, from one; zero until the settings say.</summary>
    internal int Number { get; set; }

    /// <summary>It was clicked.</summary>
    internal event Action<LevelButtonView>? Chosen;

    /// <summary>Lights it as it is picked, and puts it out as another is.</summary>
    internal void Light(bool on) => Level.ToggleClass("picked", on);

    partial void OnLevelClicked() => Chosen?.Invoke(this);
}
