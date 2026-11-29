namespace Abyss.Editor.ViewModels;

/// <summary>What somebody says to saving a scene's changes before something that would lose them.</summary>
public enum SaveAnswer
{
    /// <summary>Save them, and then go on.</summary>
    Save,

    /// <summary>Go on, and lose them.</summary>
    DontSave,

    /// <summary>Do neither: the scene stays open as it is, unsaved.</summary>
    Cancel,
}

/// <summary>
/// The question asked before something that would lose the open scene's changes (opening another
/// scene, quitting): save them first, discard them, or cancel.
/// </summary>
/// <remarks>
/// Three answers, since "no" to saving is not "no" to quitting, and someone who did not mean to quit
/// needs a way back that discards nothing. It is answered once: the panel may hear the same answer
/// twice (a click and a key in one frame, or the close button and the Escape it maps to), and acting
/// twice would save twice or quit after a cancel.
/// </remarks>
public sealed class SaveQuestion
{
    private readonly AnsweredOnce<SaveAnswer> _answered;

    /// <summary>Asks about one scene's changes.</summary>
    /// <param name="scene">What the scene is called.</param>
    /// <param name="file">Where it was read from or last written, as it is shown; null for a scene never saved.</param>
    /// <param name="before">What would lose them, as the question ends: <c>before quitting</c>.</param>
    /// <param name="answered">What to do with the answer, called once.</param>
    public SaveQuestion(string scene, string? file, string before, Action<SaveAnswer> answered)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(before);

        Scene = scene;
        File = file;
        Before = before;
        _answered = new(answered);
    }

    /// <summary>What the scene is called.</summary>
    public string Scene { get; }

    /// <summary>Where it was read from or last written, as it is shown; null for a scene never saved.</summary>
    public string? File { get; }

    /// <summary>What would lose the changes, as the question ends: <c>before quitting</c>.</summary>
    public string Before { get; }

    /// <summary>What it asks: <c>Save the changes to orbit before quitting?</c></summary>
    public string Question => $"Save the changes to {Scene} {Before}?";

    /// <summary>Where Save writes them: the scene's file, or what Save does first when it has none.</summary>
    public string Where => File ?? "It has never been saved, so Save asks where to write it first.";

    /// <summary>What the other answer costs.</summary>
    public string Detail => "Your changes are lost if you don't save them.";

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered => _answered.IsAnswered;

    /// <summary>Answers it, and does what the answer says; a second answer does nothing.</summary>
    public void Answer(SaveAnswer answer) => _answered.Answer(answer);
}
