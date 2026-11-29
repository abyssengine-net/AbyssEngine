namespace Abyss.Editor.ViewModels;

/// <summary>
/// The question asked when a game build changes its Rust: restart the editor to load it, or keep the
/// engine the editor started with and restart later.
/// </summary>
/// <remarks>
/// A process runs the engine library it loaded first (the game's, with its own and its packages'
/// Rust), and a library cannot be soundly loaded a second time into the same process, so a build
/// whose Rust changed loads only in a restarted editor. Its C# still loads at once; only the Rust
/// waits. It is answered once, as <see cref="SaveQuestion"/> is: a click and the key it maps to in
/// one frame are one answer.
/// </remarks>
public sealed class RestartQuestion
{
    private readonly AnsweredOnce<bool> _answered;

    /// <summary>Asks about one game.</summary>
    /// <param name="game">What the game is called.</param>
    /// <param name="answered">What to do with the answer, true for Restart; called once.</param>
    public RestartQuestion(string game, Action<bool> answered)
    {
        ArgumentNullException.ThrowIfNull(game);

        Game = game;
        _answered = new(answered);
    }

    /// <summary>What the game is called.</summary>
    public string Game { get; }

    /// <summary>What it is headed.</summary>
    public string Title => "Restart the Editor";

    /// <summary>What it says: <c>Orbit's Rust has changed.</c></summary>
    public string Question => $"{Game}'s Rust has changed.";

    /// <summary>What restarting does, and what not doing it leaves.</summary>
    public string Detail =>
        "The editor runs the engine it started with, so the new Rust is loaded when it starts again. " +
        "Restarting asks about unsaved changes first, then opens this project and scene again.";

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered => _answered.IsAnswered;

    /// <summary>Answers it, and does what the answer says; a second answer does nothing.</summary>
    /// <param name="restart">True to restart the editor, false to go on and restart later.</param>
    public void Answer(bool restart) => _answered.Answer(restart);
}
