namespace Abyss.Editor.ViewModels;

/// <summary>Where the editor is between editing a game and playing it.</summary>
public enum PlayState
{
    /// <summary>The game is open and nothing of it runs: what is changed is the scene.</summary>
    Editing,

    /// <summary>The game runs, and what changes in the scene now is put back on Stop; a material file changed stays changed.</summary>
    Playing,

    /// <summary>Playing, with the game held on one frame until it is resumed or stepped.</summary>
    Paused,
}

/// <summary>
/// Play, Pause and Step: Play switches the editor to playing the game, Pause holds it, and Step
/// moves it on by one frame.
/// </summary>
/// <remarks>
/// <para>
/// <b>The buttons, not the game.</b> Pressing one raises a request; whatever plays the game decides
/// what it means and says where it got to with <see cref="Report"/>, which is what the buttons show.
/// A Play the editor refuses - a game that did not build - therefore leaves the button up rather
/// than showing a game that is not running.
/// </para>
/// <para>
/// Play stops the game when it is playing, and Step from the scene plays the game held on its first
/// frame.
/// </para>
/// </remarks>
public sealed class PlayViewModel
{
    private PlayState _state;

    /// <summary>Creates the controls, with the game not playing.</summary>
    public PlayViewModel()
    {
        Play = new RelayCommand(() => (_state == PlayState.Editing ? PlayRequested : StopRequested)?.Invoke());
        Pause = new RelayCommand(() => PauseRequested?.Invoke(_state != PlayState.Paused), () => IsPlaying);
        Step = new RelayCommand(() => StepRequested?.Invoke());
    }

    /// <summary>Raised when somebody asks for the game to play.</summary>
    public event Action? PlayRequested;

    /// <summary>Raised when somebody asks for it to stop, and the scene to be put back.</summary>
    public event Action? StopRequested;

    /// <summary>Raised when somebody asks for it to be held, or let go: true to hold it.</summary>
    public event Action<bool>? PauseRequested;

    /// <summary>Raised when somebody asks for one frame of it.</summary>
    public event Action? StepRequested;

    /// <summary>Plays the game, or stops it if it is playing.</summary>
    public RelayCommand Play { get; }

    /// <summary>Holds the game on the frame it is on, or lets it go.</summary>
    public RelayCommand Pause { get; }

    /// <summary>Moves the game on by one frame, and holds it there.</summary>
    public RelayCommand Step { get; }

    /// <summary>Where the editor is.</summary>
    public PlayState State => _state;

    /// <summary>Whether the game is playing, held or not: what Play shows pressed.</summary>
    public bool IsPlaying => _state != PlayState.Editing;

    /// <summary>Whether the game is held: what Pause shows pressed.</summary>
    public bool IsPaused => _state == PlayState.Paused;

    /// <summary>Says where the editor got to, which is what the buttons show.</summary>
    public void Report(PlayState state)
    {
        bool playing = IsPlaying;
        _state = state;
        if (IsPlaying != playing)
        {
            PlayingChanged?.Invoke();
        }
    }

    /// <summary>Raised when <see cref="IsPlaying"/> changes: the game started or stopped.</summary>
    public event Action? PlayingChanged;
}
