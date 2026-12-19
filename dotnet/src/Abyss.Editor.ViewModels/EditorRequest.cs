namespace Abyss.Editor.ViewModels;

/// <summary>
/// Something asked of the editor outside its menus and buttons - by an AI agent - which the editor answers once,
/// as the menu or button would have done it: done, saying what, or refused, saying why.
/// </summary>
public class EditorRequest
{
    private readonly TaskCompletionSource<string> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Made by what asks the editor, which raises it to whatever answers.</summary>
    internal EditorRequest()
    {
    }

    /// <summary>The answer: what was done, or faulted with an <see cref="InvalidOperationException"/> saying why not.</summary>
    public Task<string> Answer => _answer.Task;

    /// <summary>Whether it was answered.</summary>
    public bool Answered => _answer.Task.IsCompleted;

    /// <summary>Answers that it was done, saying what; once, the first answer standing.</summary>
    public void Done(string said) => _answer.TrySetResult(said);

    /// <summary>Answers that it was not done, saying why; once, the first answer standing.</summary>
    public void Refuse(string why) => _answer.TrySetException(new InvalidOperationException(why));
}
