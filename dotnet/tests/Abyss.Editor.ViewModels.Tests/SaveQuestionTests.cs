using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What would lose the open scene's changes - opening another, quitting - asks first whether to
/// save them: Save saves and goes on, Don't Save goes on, Cancel does neither.
/// </summary>
public sealed class SaveQuestionTests : IDisposable
{
    private static readonly SceneId Orbit = new(100);

    private readonly string _assets =
        Path.Combine(Path.GetTempPath(), $"abyss-save-question-{Guid.NewGuid():N}", "assets");

    public SaveQuestionTests() => Directory.CreateDirectory(Path.Combine(_assets, "scenes"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_assets)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private sealed class RecordingEngine : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }

    /// <summary>An editor with the project's folder, and orbit open from <paramref name="file"/>, changed or not.</summary>
    private EditorViewModel Editor(string file, bool unsaved = true)
    {
        var editor = new EditorViewModel(new RecordingEngine());
        editor.Project.Scan(_assets, AssetDatabase.Open(_assets));
        editor.Apply(Snapshots.Of(1, [Snapshots.Named(1, "Cube")]) with { Scenes = [new SceneSnapshot(Orbit, "orbit", file)] });
        editor.OpenScene = Orbit;
        editor.SceneUnsaved = unsaved;
        return editor;
    }

    private string Saved => Path.Combine(_assets, "scenes", "orbit.scene");

    /// <summary>With nothing unsaved, it goes on at once and asks nothing.</summary>
    [Fact]
    public void NothingUnsavedGoesOnAtOnce()
    {
        EditorViewModel editor = Editor(Saved, unsaved: false);
        int went = 0;

        Assert.True(editor.Questions.Leave("before quitting", () => went++));

        Assert.Equal(1, went);
        Assert.Null(editor.Questions.SaveQuestion);
    }

    /// <summary>
    /// Unsaved, it asks about the scene by name, with its file under the project as it is shown and
    /// what not saving costs; and goes on only once it is answered.
    /// </summary>
    [Fact]
    public void UnsavedItAsksFirst()
    {
        EditorViewModel editor = Editor(Saved);
        int went = 0;

        Assert.True(editor.Questions.Leave("before quitting", () => went++));

        SaveQuestion question = Assert.IsType<SaveQuestion>(editor.Questions.SaveQuestion);
        Assert.Equal(0, went);
        Assert.Equal("Save the changes to orbit before quitting?", question.Question);
        Assert.Equal("assets/scenes/orbit.scene", question.Where);
        Assert.Equal("Your changes are lost if you don't save them.", question.Detail);
    }

    /// <summary>Don't Save goes on, losing the changes, and the question is gone.</summary>
    [Fact]
    public void DontSaveGoesOn()
    {
        EditorViewModel editor = Editor(Saved);
        int went = 0;
        int saved = 0;
        editor.Questions.SaveThen = _ => saved++;
        editor.Questions.Leave("before quitting", () => went++);

        editor.Questions.SaveQuestion!.Answer(SaveAnswer.DontSave);

        Assert.Equal((1, 0), (went, saved));
        Assert.Null(editor.Questions.SaveQuestion);
    }

    /// <summary>Save saves, and goes on only once the save says it is done, which a canceled or failed one never does.</summary>
    [Fact]
    public void SaveSavesAndThenGoesOn()
    {
        EditorViewModel editor = Editor(Saved);
        int went = 0;
        Action? afterSave = null;
        editor.Questions.SaveThen = then => afterSave = then;
        editor.Questions.Leave("before opening moons.scene", () => went++);

        editor.Questions.SaveQuestion!.Answer(SaveAnswer.Save);

        Assert.NotNull(afterSave);
        Assert.Equal(0, went);
        Assert.Null(editor.Questions.SaveQuestion);

        afterSave();
        Assert.Equal(1, went);
    }

    /// <summary>Cancel does neither: nothing is saved and nothing goes on.</summary>
    [Fact]
    public void CancelDoesNeither()
    {
        EditorViewModel editor = Editor(Saved);
        int went = 0;
        int saved = 0;
        editor.Questions.SaveThen = _ => saved++;
        editor.Questions.Leave("before quitting", () => went++);

        editor.Questions.SaveQuestion!.Answer(SaveAnswer.Cancel);

        Assert.Equal((0, 0), (went, saved));
        Assert.Null(editor.Questions.SaveQuestion);
    }

    /// <summary>
    /// One question at a time: asked again while one is up, the second does nothing; and a question
    /// answered twice is acted on once.
    /// </summary>
    [Fact]
    public void OneQuestionAndOneAnswer()
    {
        EditorViewModel editor = Editor(Saved);
        int first = 0;
        int second = 0;
        editor.Questions.Leave("before quitting", () => first++);
        SaveQuestion question = editor.Questions.SaveQuestion!;

        Assert.False(editor.Questions.Leave("before quitting", () => second++));
        Assert.Same(question, editor.Questions.SaveQuestion);

        question.Answer(SaveAnswer.DontSave);
        question.Answer(SaveAnswer.DontSave);

        Assert.Equal((1, 0), (first, second));
        Assert.True(question.IsAnswered);
    }

    /// <summary>A scene never saved is said to be, since Save asks where first; a file outside the project is shown whole.</summary>
    [Fact]
    public void WhereItIsSavedIsSaid()
    {
        EditorViewModel never = Editor(string.Empty);
        never.Questions.Leave("before quitting", () => { });
        Assert.Equal("It has never been saved, so Save asks where to write it first.", never.Questions.SaveQuestion!.Where);

        string elsewhere = Path.Combine(Path.GetTempPath(), "elsewhere.scene");
        EditorViewModel outside = Editor(elsewhere);
        outside.Questions.Leave("before quitting", () => { });
        Assert.Equal(elsewhere, outside.Questions.SaveQuestion!.Where);
    }

    /// <summary>The open scene is called what its heading reads, and Untitled before a capture has listed it.</summary>
    [Fact]
    public void TheOpenSceneIsCalledWhatItsHeadingReads()
    {
        var editor = new EditorViewModel(new RecordingEngine());
        Assert.Equal("Untitled", editor.OpenSceneName);

        Assert.Equal("orbit", Editor(Saved).OpenSceneName);
    }
}
