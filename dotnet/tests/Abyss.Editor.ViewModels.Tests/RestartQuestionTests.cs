using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A build that changed the game's Rust asks whether to restart the editor: Restart restarts, Later
/// goes on, each once, and a second question is not asked over the first.
/// </summary>
public sealed class RestartQuestionTests
{
    /// <summary>
    /// The question names the game; Restart calls what restarts and Later what goes on, and either
    /// takes the question down; a second answer, or a second question while one is up, does nothing.
    /// </summary>
    [Fact]
    public void ARestartIsAskedAndAnsweredOnce()
    {
        var editor = new EditorViewModel(new Nowhere());
        int restarted = 0;
        int later = 0;

        Assert.True(editor.Questions.AskRestart("Orbit", () => restarted++, () => later++));
        RestartQuestion question = Assert.IsType<RestartQuestion>(editor.Questions.RestartQuestion);
        Assert.Equal(("Restart the Editor", "Orbit's Rust has changed."), (question.Title, question.Question));
        Assert.Contains("loaded when it starts again", question.Detail, StringComparison.Ordinal);
        Assert.False(editor.Questions.AskRestart("Orbit", () => restarted++, () => later++));
        Assert.Same(question, editor.Questions.RestartQuestion);

        question.Answer(false);
        Assert.Equal((0, 1), (restarted, later));
        Assert.Null(editor.Questions.RestartQuestion);
        Assert.True(question.IsAnswered);
        question.Answer(true);
        Assert.Equal((0, 1), (restarted, later));

        Assert.True(editor.Questions.AskRestart("Orbit", () => restarted++, () => later++));
        editor.Questions.RestartQuestion!.Answer(true);
        Assert.Equal((1, 1), (restarted, later));
        Assert.Null(editor.Questions.RestartQuestion);
    }

    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }
}
