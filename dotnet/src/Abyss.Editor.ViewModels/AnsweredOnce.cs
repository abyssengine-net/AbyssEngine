namespace Abyss.Editor.ViewModels;

/// <summary>What a dialog's question does with its answer, the first time only.</summary>
/// <remarks>
/// A panel may hear the same answer twice — a click and a key in one frame, or a close button and the
/// Escape it is taken as — and an answer acted on twice is a save written twice or a quit after a
/// cancel.
/// </remarks>
/// <typeparam name="T">What the question is answered with.</typeparam>
internal sealed class AnsweredOnce<T>
{
    private readonly Action<T> _answered;

    /// <summary>Acts on an answer with <paramref name="answered"/>, once.</summary>
    /// <param name="answered">What to do with the answer.</param>
    public AnsweredOnce(Action<T> answered)
    {
        ArgumentNullException.ThrowIfNull(answered);
        _answered = answered;
    }

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered { get; private set; }

    /// <summary>Does what the answer says; a second answer does nothing.</summary>
    /// <param name="answer">The answer.</param>
    public void Answer(T answer)
    {
        if (IsAnswered)
        {
            return;
        }

        IsAnswered = true;
        _answered(answer);
    }
}
