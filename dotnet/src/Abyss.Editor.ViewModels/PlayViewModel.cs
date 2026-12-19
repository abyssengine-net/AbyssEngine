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
/// advances it one frame.
/// </summary>
/// <remarks>
/// These are the buttons, not the game: pressing one raises a request, whatever plays the game
/// decides what it means and reports the result through <see cref="Report"/>, which the buttons show.
/// So a refused Play (a game that did not build) leaves the button up instead of showing a game that
/// is not running. Play stops a playing game, and Step from the scene plays the game paused on its
/// first frame.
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

    /// <summary>
    /// Raised with each change to the game's playing asked for outside the buttons - by an AI agent - for whatever
    /// plays the game to do as it does the buttons' requests, and answer; see <see cref="Ask"/>.
    /// </summary>
    public event Action<PlayRequest>? Asked;

    /// <summary>Asks for <paramref name="action"/>, as its button would. Any thread; answered once it is done, or refused.</summary>
    /// <returns>What was done, as the status line says it; faulted with an <see cref="InvalidOperationException"/> saying why not.</returns>
    public Task<string> Ask(PlayAction action)
    {
        var request = new PlayRequest(action);
        if (Asked is { } answerer)
        {
            answerer(request);
        }
        else
        {
            request.Refuse("this editor plays no game");
        }

        return request.Answer;
    }
}

/// <summary>What is asked of the game's playing: what each of Play, Pause and Step does.</summary>
public enum PlayAction
{
    /// <summary>Plays the game.</summary>
    Play,

    /// <summary>Stops the game, the scene put back.</summary>
    Stop,

    /// <summary>Holds the game on the frame it is on.</summary>
    Pause,

    /// <summary>Lets a held game go on.</summary>
    Resume,

    /// <summary>Moves the game on by one frame and holds it there, playing it first where it is not.</summary>
    Step,
}

/// <summary>A change to the game's playing, asked of the editor, which answers it once: done, or refused saying why.</summary>
public sealed class PlayRequest : EditorRequest
{
    internal PlayRequest(PlayAction action) => Action = action;

    /// <summary>What is asked.</summary>
    public PlayAction Action { get; }
}
