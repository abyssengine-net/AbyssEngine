namespace Abyss.Editor.ViewModels;

/// <summary>
/// The question asked as the open scene's file is written by something else — a pull, a merge,
/// another program — while the scene has unsaved changes: open the file again, or keep what is open.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keep Mine</b> keeps the scene as it is, so a save writes it over the file; <b>Reload</b> opens
/// the file as it is now, and the changes are lost. A scene with no unsaved changes is not asked
/// about: it is opened again.
/// </para>
/// <para><b>Answered once</b>, as <see cref="SaveQuestion"/> is.</para>
/// </remarks>
public sealed class SceneChangedQuestion
{
    private readonly Action<bool> _answered;

    /// <summary>Asks about one scene.</summary>
    /// <param name="scene">What the scene is called.</param>
    /// <param name="answered">What to do with the answer, true for Reload; called once.</param>
    public SceneChangedQuestion(string scene, Action<bool> answered)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(answered);

        Scene = scene;
        _answered = answered;
    }

    /// <summary>What the scene is called.</summary>
    public string Scene { get; }

    /// <summary>What it is headed.</summary>
    public string Title => "Scene Changed on Disk";

    /// <summary>What it says: <c>Level 1 was changed by another program.</c></summary>
    public string Question => $"{Scene} was changed by another program.";

    /// <summary>What each answer does.</summary>
    public string Detail => "Keep Mine keeps the scene as it is open, and saving it writes over the file. Reload opens the file as it is now, and your unsaved changes are lost.";

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered { get; private set; }

    /// <summary>Answers it, and does what the answer says; a second answer does nothing.</summary>
    /// <param name="reload">True to open the file again, false to keep what is open.</param>
    public void Answer(bool reload)
    {
        if (IsAnswered)
        {
            return;
        }

        IsAnswered = true;
        _answered(reload);
    }
}
