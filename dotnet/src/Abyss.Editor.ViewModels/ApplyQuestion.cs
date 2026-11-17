namespace Abyss.Editor.ViewModels;

/// <summary>What is said to the question about import settings not applied.</summary>
public enum ApplyAnswer
{
    /// <summary>Apply them, and go on.</summary>
    Apply,

    /// <summary>Go on, and lose them.</summary>
    Revert,

    /// <summary>Do neither: what they are of is shown again, as they were left.</summary>
    Cancel,
}

/// <summary>
/// The question asked as the Inspector stops showing a file whose import settings were changed and
/// not applied — another file or an entity picked — or before quitting: apply them, lose them, or go
/// back to them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Asked once the Inspector has moved on</b>, so what was picked is shown behind it; Cancel picks
/// the file again and shows it with its settings as they were left. A change applied and not written
/// is gone back to as well, so what went wrong can be read under them.
/// </para>
/// <para><b>Answered once</b>, as <see cref="SaveQuestion"/> is.</para>
/// </remarks>
public sealed class ApplyQuestion
{
    private readonly Action<ApplyAnswer> _answered;

    /// <summary>Asks about one file's settings, or several files' edited together.</summary>
    /// <param name="what">What they are of: <c>'models/door.gltf'</c>, or <c>3 models</c>.</param>
    /// <param name="before">What would lose them, as the question ends — <c>before quitting</c> — or null where they are left behind already.</param>
    /// <param name="answered">What to do with the answer, called once.</param>
    public ApplyQuestion(string what, string? before, Action<ApplyAnswer> answered)
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(answered);

        What = what;
        Before = before;
        _answered = answered;
    }

    /// <summary>What the settings are of: <c>'models/door.gltf'</c>, or <c>3 models</c>.</summary>
    public string What { get; }

    /// <summary>What would lose them, as the question ends: <c>before quitting</c>; null where the Inspector has moved on.</summary>
    public string? Before { get; }

    /// <summary>What it says first: <c>Unapplied import settings for 'models/door.gltf'.</c></summary>
    public string Said => $"Unapplied import settings for {What}.";

    /// <summary>What it asks: <c>Apply them?</c>, or <c>Apply them before quitting?</c></summary>
    public string Question => Before is null ? "Apply them?" : $"Apply them {Before}?";

    /// <summary>What the other answer costs.</summary>
    public string Detail => "They are lost if you revert them.";

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered { get; private set; }

    /// <summary>Answers it, and does what the answer says; a second answer does nothing.</summary>
    public void Answer(ApplyAnswer answer)
    {
        if (IsAnswered)
        {
            return;
        }

        IsAnswered = true;
        _answered(answer);
    }
}
