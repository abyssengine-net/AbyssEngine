namespace Abyss.Editor.ViewModels;

/// <summary>What the editor's taskbar button, Dock tile or launcher shows of a build.</summary>
public enum TaskbarState
{
    /// <summary>Nothing: no build is under way.</summary>
    None,

    /// <summary>A build under way that cannot say how far it is, such as while the player is compiled.</summary>
    Working,

    /// <summary>A build under way, <see cref="TaskbarProgress.Fraction"/> of the way through.</summary>
    Progress,

    /// <summary>A build that failed while the editor was not in front, until it is again.</summary>
    Failed,
}

/// <summary>What the taskbar shows: its state and, while it is <see cref="TaskbarState.Progress"/>, how far, 0 to 1.</summary>
/// <param name="State">What it shows.</param>
/// <param name="Fraction">How far the build is, 0 to 1; 0 for any other state.</param>
public readonly record struct TaskbarProgress(TaskbarState State, float Fraction)
{
    /// <summary>Nothing shown.</summary>
    public static TaskbarProgress None => new(TaskbarState.None, 0f);
}

/// <summary>
/// Follows the editor's builds for its taskbar button, so that a minimized editor still says whether it is building:
/// the same build the Build window's bar follows, the one on this computer, else a cloud build's files being sent or
/// its game fetched. A build that fails while the editor is not in front is shown failed until the editor is in front
/// again, as the Build window that says why could not be seen; one that fails in front of the person shows nothing.
/// </summary>
public sealed class BuildTaskbar
{
    private bool _building;
    private bool _failedUnseen;

    /// <summary>What the taskbar shows this frame, from the builds and whether the editor's window has focus.</summary>
    public TaskbarProgress Show(BuildSettingsViewModel build, CloudBuildViewModel cloud, bool focused)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(cloud);
        bool failed = build.Outcome is not null && !build.Succeeded && !build.Stopped;
        return Show(build.Working, build.Fraction, failed, cloud.Working, cloud.Fraction, focused);
    }

    /// <summary>
    /// What the taskbar shows this frame: <paramref name="working"/> and <paramref name="fraction"/> say the build on
    /// this computer, <paramref name="failed"/> whether the last one ended with errors, <paramref name="sending"/> and
    /// <paramref name="sent"/> the cloud's, and <paramref name="focused"/> whether the editor's window has focus.
    /// </summary>
    public TaskbarProgress Show(string? working, float? fraction, bool failed, string? sending, float? sent, bool focused)
    {
        // Failed only as a build ends: the outcome stays said until the next build, and a failure already seen is done.
        if (_building && working is null && failed && !focused)
        {
            _failedUnseen = true;
        }

        _building = working is not null;
        if (focused || _building)
        {
            _failedUnseen = false;
        }

        if (working is not null)
        {
            return Of(fraction);
        }

        if (sending is not null)
        {
            return Of(sent);
        }

        return _failedUnseen ? new TaskbarProgress(TaskbarState.Failed, 0f) : TaskbarProgress.None;
    }

    private static TaskbarProgress Of(float? fraction) =>
        fraction is { } known && float.IsFinite(known)
            ? new TaskbarProgress(TaskbarState.Progress, Math.Clamp(known, 0f, 1f))
            : new TaskbarProgress(TaskbarState.Working, 0f);
}
