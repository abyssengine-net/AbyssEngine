using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The open scene's file written by something else while it has unsaved changes asks whether to open it
/// again: Reload and Keep Mine each do theirs once, and a second question is not asked over the first.
/// </summary>
public sealed class SceneChangedQuestionTests
{
    /// <summary>The question names the scene; Reload calls what reloads and Keep Mine what keeps, each once, taking it down.</summary>
    [Fact]
    public void ASceneChangedOnDiskIsAskedAboutAndAnsweredOnce()
    {
        var editor = new EditorViewModel(new Nowhere());
        int reloaded = 0;
        int kept = 0;

        Assert.True(editor.Questions.AskSceneChanged("Level 1", () => reloaded++, () => kept++));
        SceneChangedQuestion question = Assert.IsType<SceneChangedQuestion>(editor.Questions.SceneChangedQuestion);
        Assert.Equal(("Scene Changed on Disk", "Level 1 was changed by another program."), (question.Title, question.Question));
        Assert.Contains("your unsaved changes are lost", question.Detail, StringComparison.Ordinal);
        Assert.False(editor.Questions.AskSceneChanged("Level 1", () => reloaded++, () => kept++));

        question.Answer(false);
        question.Answer(true);
        Assert.Equal((0, 1), (reloaded, kept));
        Assert.Null(editor.Questions.SceneChangedQuestion);

        Assert.True(editor.Questions.AskSceneChanged("Level 1", () => reloaded++, () => kept++));
        editor.Questions.SceneChangedQuestion!.Answer(true);
        Assert.Equal((1, 1), (reloaded, kept));
    }

    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }
}
