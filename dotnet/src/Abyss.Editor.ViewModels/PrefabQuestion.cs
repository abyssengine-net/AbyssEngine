namespace Abyss.Editor.ViewModels;

/// <summary>What an instance of a prefab dropped on a folder is made: a variant of its prefab, or an original.</summary>
public enum PrefabKind
{
    /// <summary>A variant of the prefab it is an instance of: its top an instance of that prefab, with what the instance changed, following it.</summary>
    Variant,

    /// <summary>A prefab on its own, of what the instance is now, following nothing.</summary>
    Original,
}

/// <summary>
/// The question asked as instances of prefabs are dropped on a folder of the Project panel to be made
/// prefabs: a variant of each one's prefab, or an original. What is not an instance is made an
/// original either way, and is never asked about alone.
/// </summary>
/// <remarks>Answered once, as <see cref="SaveQuestion"/> is: a click and the key it is taken as in one frame are one answer.</remarks>
public sealed class PrefabQuestion
{
    private readonly Action<PrefabKind?> _answered;

    /// <summary>Asks about what was dropped.</summary>
    /// <param name="question">What it says first: which of what was dropped are instances.</param>
    /// <param name="detail">What a variant and an original are, said of what was dropped.</param>
    /// <param name="answered">What to do with the answer, null for Cancel; called once.</param>
    public PrefabQuestion(string question, string detail, Action<PrefabKind?> answered)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(detail);
        ArgumentNullException.ThrowIfNull(answered);

        Question = question;
        Detail = detail;
        _answered = answered;
    }

    /// <summary>What it is headed.</summary>
    public string Title => "Make a Prefab";

    /// <summary>What it says first: <c>Red Chest is an instance of a prefab.</c></summary>
    public string Question { get; }

    /// <summary>What a variant and an original are.</summary>
    public string Detail { get; }

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered { get; private set; }

    /// <summary>Answers it, and does what the answer says; a second answer does nothing.</summary>
    /// <param name="kind">What to make, or null to make nothing.</param>
    public void Answer(PrefabKind? kind)
    {
        if (IsAnswered)
        {
            return;
        }

        IsAnswered = true;
        _answered(kind);
    }
}
