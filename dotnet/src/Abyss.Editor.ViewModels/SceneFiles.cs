namespace Abyss.Editor.ViewModels;

/// <summary>
/// Saving the open scene, and opening another, asked for outside the File menu - by an AI agent - and answered
/// by the editor, which holds the scene and its file: the request is done by the same code as the menu.
/// </summary>
public sealed class SceneFiles
{
    /// <summary>Raised with each save asked for, for the editor to do and answer; see <see cref="Save"/>.</summary>
    public event Action<SceneFileRequest>? SaveRequested;

    /// <summary>Raised with each opening asked for, for the editor to do and answer; see <see cref="Open"/>.</summary>
    public event Action<SceneFileRequest>? OpenRequested;

    /// <summary>
    /// Asks the editor to save what it has open - the open scene, or a prefab or UI document open on its own -
    /// to its own file, or the open scene to <paramref name="path"/>. Interface thread; answered once it is
    /// written, or refused.
    /// </summary>
    /// <param name="path">The scene file to save it as, whole; null for its own.</param>
    /// <returns>What was done, as the status line says it; faulted with an <see cref="InvalidOperationException"/> saying why not.</returns>
    public Task<string> Save(string? path) => Ask(SaveRequested, path);

    /// <summary>
    /// Asks the editor to open the scene file <paramref name="path"/> in place of the open scene. Interface
    /// thread; answered once it is open, or refused.
    /// </summary>
    /// <param name="path">The scene file, whole.</param>
    /// <returns>What was done, as the status line says it; faulted with an <see cref="InvalidOperationException"/> saying why not.</returns>
    public Task<string> Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return Ask(OpenRequested, path);
    }

    private static Task<string> Ask(Action<SceneFileRequest>? answerer, string? path)
    {
        var request = new SceneFileRequest(path);
        if (answerer is null)
        {
            request.Refuse("this editor has no scene to save or open");
        }
        else
        {
            answerer(request);
        }

        return request.Answer;
    }
}

/// <summary>A scene to save or open, asked of the editor, which answers it once: done, or refused saying why.</summary>
public sealed class SceneFileRequest
{
    private readonly TaskCompletionSource<string> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal SceneFileRequest(string? path) => Path = path;

    /// <summary>The scene file asked for, whole; null for a save to the open scene's own.</summary>
    public string? Path { get; }

    /// <summary>The answer: what was done, or faulted with why not.</summary>
    public Task<string> Answer => _answer.Task;

    /// <summary>Whether it was answered.</summary>
    public bool Answered => _answer.Task.IsCompleted;

    /// <summary>Answers that it was done, saying what; once, the first answer standing.</summary>
    public void Done(string said) => _answer.TrySetResult(said);

    /// <summary>Answers that it was not done, saying why; once, the first answer standing.</summary>
    public void Refuse(string why) => _answer.TrySetException(new InvalidOperationException(why));
}
