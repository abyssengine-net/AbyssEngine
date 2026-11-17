namespace Abyss.Editor.ViewModels;

/// <summary>
/// The New Scene window, while it is up: the templates it lists, the one picked, and its answer —
/// Create, or Cancel. See <see cref="EditorViewModel.AskNewScene"/>.
/// </summary>
public sealed class NewSceneChoice
{
    private readonly Action<SceneTemplate?> _answered;
    private SceneTemplate _picked;

    /// <summary>Lists <paramref name="templates"/>, the first picked.</summary>
    /// <param name="templates">What can be made, in the order they are listed.</param>
    /// <param name="answered">What to do with the template chosen, or with null for Cancel; called once.</param>
    public NewSceneChoice(IReadOnlyList<SceneTemplate> templates, Action<SceneTemplate?> answered)
    {
        ArgumentNullException.ThrowIfNull(templates);
        ArgumentNullException.ThrowIfNull(answered);
        ArgumentOutOfRangeException.ThrowIfZero(templates.Count);

        Templates = templates;
        _picked = templates[0];
        _answered = answered;
    }

    /// <summary>What can be made, in the order they are listed.</summary>
    public IReadOnlyList<SceneTemplate> Templates { get; }

    /// <summary>The template Create makes; one of <see cref="Templates"/>.</summary>
    public SceneTemplate Picked
    {
        get => _picked;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!Templates.Contains(value))
            {
                throw new ArgumentException($"{value.Name} is not among the templates listed.", nameof(value));
            }

            _picked = value;
        }
    }

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered { get; private set; }

    /// <summary>Picks the template <paramref name="step"/> rows down the list, or up for a negative step, stopping at either end.</summary>
    public void Move(int step)
    {
        int at = Math.Clamp(IndexOf(_picked) + step, 0, Templates.Count - 1);
        _picked = Templates[at];
    }

    /// <summary>Makes a scene from the picked template; see <see cref="EditorViewModel.AskNewScene"/>.</summary>
    public void Create() => Answer(_picked);

    /// <summary>Makes nothing.</summary>
    public void Cancel() => Answer(null);

    private void Answer(SceneTemplate? chosen)
    {
        if (IsAnswered)
        {
            return;
        }

        IsAnswered = true;
        _answered(chosen);
    }

    private int IndexOf(SceneTemplate template)
    {
        for (int at = 0; at < Templates.Count; at++)
        {
            if (ReferenceEquals(Templates[at], template))
            {
                return at;
            }
        }

        return 0;
    }
}
