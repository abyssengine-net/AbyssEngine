using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The question asked as a project last opened with another version of the engine is opened: open
/// it with this one, which writes its files from now on, or quit and open it with that one.
/// </summary>
/// <remarks>
/// <para>
/// <b>Asked before anything is written.</b> The project is read behind it — its scenes, its
/// assets, its scripts built — but nothing of it is saved until the answer is Open, and the stamp
/// that says which engine opened it last is written then.
/// </para>
/// <para>
/// <b>Answered once</b>, as <see cref="SaveQuestion"/> is: a click and the key it is taken as in one
/// frame are one answer.
/// </para>
/// </remarks>
public sealed class VersionQuestion
{
    private readonly Action<bool> _answered;

    /// <summary>Asks about one project.</summary>
    /// <param name="project">What the project is called.</param>
    /// <param name="age">How it compares with this engine: <see cref="ProjectAge.Older"/> or <see cref="ProjectAge.Newer"/>.</param>
    /// <param name="made">The version it was last opened with, <c>0.1.0</c>.</param>
    /// <param name="engine">This engine's version.</param>
    /// <param name="answered">What to do with the answer, true for Open; called once.</param>
    public VersionQuestion(string project, ProjectAge age, string made, string engine, Action<bool> answered)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(made);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(answered);

        Project = project;
        Age = age;
        Made = made;
        Engine = engine;
        _answered = answered;
    }

    /// <summary>What the project is called.</summary>
    public string Project { get; }

    /// <summary>How it compares with this engine.</summary>
    public ProjectAge Age { get; }

    /// <summary>The version it was last opened with.</summary>
    public string Made { get; }

    /// <summary>This engine's version.</summary>
    public string Engine { get; }

    /// <summary>
    /// The version of the engine's SDK the project's files name, <c>AbyssEngine.Sdk/0.1.0</c>,
    /// which Open moves to this engine's; null for a project naming none, as one built from the
    /// engine's repository does. Given as the question is made.
    /// </summary>
    public string? Sdk { get; init; }

    /// <summary>What it is headed: <c>Opening a Project Made with an Older Engine</c>.</summary>
    public string Title => Age == ProjectAge.Newer
        ? "Opening a Project Made with a Newer Engine"
        : "Opening a Project Made with an Older Engine";

    /// <summary>What it says: <c>Orbit was last opened with AbyssEngine 0.1.0, and this editor is 0.2.0.</c></summary>
    public string Question => $"{Project} was last opened with AbyssEngine {Made}, and this editor is {Engine}.";

    /// <summary>What opening it with this engine does: its files, and the SDK its project names.</summary>
    public string Detail => (Age == ProjectAge.Newer
        ? $"What {Made} wrote that this version doesn't know may be lost when its files are saved here."
        : $"Its files are read as they are and written in this version's form as they are saved, after which {Made} may not read them.")
        + (Sdk is { } sdk && sdk != Engine ? $" Its project names {GameSdk.Name}/{sdk}, which becomes {GameSdk.Name}/{Engine}." : string.Empty);

    /// <summary>Where it says so: <c>settings/project.json · "engine": "0.1.0"</c>.</summary>
    public string Where => $"{ProjectStamp.PathName} · \"engine\": \"{Made}\"";

    /// <summary>What the answer that opens it says: <c>Open</c>, or <c>Open Anyway</c> for a project from a newer engine.</summary>
    public string Open => Age == ProjectAge.Newer ? "Open Anyway" : "Open";

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered { get; private set; }

    /// <summary>Answers it, and does what the answer says; a second answer does nothing.</summary>
    /// <param name="open">True to open the project with this engine, false to quit.</param>
    public void Answer(bool open)
    {
        if (IsAnswered)
        {
            return;
        }

        IsAnswered = true;
        _answered(open);
    }
}
