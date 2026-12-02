using Abyss.Core;

namespace Abyss.Orbit;

/// <summary>
/// The code of the UI document ui/settings.ui: its music, volume and name bound to the player's
/// <see cref="GameSettings"/>, kept between runs, and what each says in the log; and its levels, six
/// instances of ui/level-button.ui placed in it, each its own class, one picked at a time.
/// </summary>
partial class SettingsView
{
    private LevelButtonView? _picked;
    private GameSettings _settings = null!;

    partial void OnShown()
    {
        // The one copy the game shares, saved as each control is let go of.
        _settings = World.Preferences.Use<GameSettings>();
        Music.Bind(() => _settings.Music, on => _settings.Music = on);
        Volume.Bind(() => _settings.Volume, value => _settings.Volume = value);
        PlayerName.Bind(() => _settings.PlayerName, name => _settings.PlayerName = name);
        Log.Info($"Settings shown: music {_settings.Music}, volume {_settings.Volume:F2}, name {_settings.PlayerName}");

        LevelButtonView[] levels = [Level1, Level2, Level3, Level4, Level5, Level6];
        for (int at = 0; at < levels.Length; at++)
        {
            levels[at].Number = at + 1;
            levels[at].Chosen += Pick;
        }
    }

    /// <summary>Lights the level clicked, and puts out the one picked before.</summary>
    private void Pick(LevelButtonView level)
    {
        _picked?.Light(false);
        level.Light(true);
        _picked = level;
        Log.Info($"Level {level.Number} picked: {level.Name.Text}");
    }

    partial void OnMusicToggled(bool on) => Log.Info($"Music toggled: {on}");

    partial void OnVolumeChangeEnded(float value) => Log.Info($"Volume set to {value:F2}, and saved");

    partial void OnPlayerNameSubmitted(string text) => Log.Info($"Name submitted: {text}");

    partial void OnResumeClicked() => Log.Info("Resume clicked");

    partial void OnQuitClicked()
    {
        // The settings set from code: the controls bound to them follow in the next frame, and
        // what changed is saved as the game stops.
        _settings.Music = false;
        _settings.Volume = 1f;
        _settings.PlayerName = "Reset";
        Log.Info("Quit clicked: music off, volume 1, name Reset, set from code");
    }

    partial void OnCancel() => Log.Info("Cancel");
}

/// <summary>The player's settings, kept as <c>settings.json</c> in their folder between runs.</summary>
[Preferences("settings")]
public sealed partial class GameSettings
{
    public bool Music = true;

    public float Volume = 0.8f;

    public string PlayerName = "Wanderer";
}
