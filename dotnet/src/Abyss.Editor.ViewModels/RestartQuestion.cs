namespace Abyss.Editor.ViewModels;

/// <summary>
/// The question asked as a build of the game changes its Rust: restart the editor, which loads it,
/// or go on with the engine the editor started with and restart later.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why it is asked.</b> The engine a process runs is the library it loaded first — the game's,
/// with its Rust and its packages' in it — and a library cannot be loaded a second time into the
/// same process soundly, so a build whose Rust changed is loaded only by an editor started again.
/// Its C# is loaded at once as ever; only the Rust waits.
/// </para>
/// <para>
/// <b>Answered once</b>, as <see cref="SaveQuestion"/> is: a click and the key it is taken as in one
/// frame are one answer.
/// </para>
/// </remarks>
public sealed class RestartQuestion
{
    private readonly Action<bool> _answered;

    /// <summary>Asks about one game.</summary>
    /// <param name="game">What the game is called.</param>
    /// <param name="answered">What to do with the answer, true for Restart; called once.</param>
    public RestartQuestion(string game, Action<bool> answered)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(answered);

        Game = game;
        _answered = answered;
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
    public bool IsAnswered { get; private set; }

    /// <summary>Answers it, and does what the answer says; a second answer does nothing.</summary>
    /// <param name="restart">True to restart the editor, false to go on and restart later.</param>
    public void Answer(bool restart)
    {
        if (IsAnswered)
        {
            return;
        }

        IsAnswered = true;
        _answered(restart);
    }
}
