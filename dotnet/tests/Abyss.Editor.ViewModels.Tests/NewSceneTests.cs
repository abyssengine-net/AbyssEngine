using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>File > New Scene: the templates, the window's pick, and what Create asks before it makes one.</summary>
public sealed class NewSceneTests
{
    /// <summary>
    /// Basic, a Main Camera and a Directional Light as the Project panel's new scene holds, then 2D,
    /// a Main Camera that is a 2D camera, then Empty, holding nothing; each a new document every time.
    /// </summary>
    [Fact]
    public void TheTemplatesAreBasicTwoDThenEmpty()
    {
        Assert.Equal(["Basic", "2D", "Empty"], SceneTemplate.All.Select(template => template.Name));
        Assert.Equal("A Main Camera and a Directional Light.", SceneTemplate.Basic.Description);
        Assert.Equal("A Main Camera that is a 2D camera, for sprites.", SceneTemplate.TwoDimensional.Description);
        Assert.Equal("Nothing in it.", SceneTemplate.Empty.Description);
        Assert.Equal([false, true, false], SceneTemplate.All.Select(template => template.TwoD));

        Assert.Equal(SceneJson.ToJson(NewEntity.NewScene()), SceneJson.ToJson(SceneTemplate.Basic.Document()));
        Assert.Equal(SceneJson.ToJson(NewEntity.NewScene2D()), SceneJson.ToJson(SceneTemplate.TwoDimensional.Document()));
        Assert.Empty(SceneTemplate.Empty.Document().Entities);
        Assert.NotSame(SceneTemplate.Basic.Document(), SceneTemplate.Basic.Document());
    }

    /// <summary>
    /// The window picks the first template, moves a row at a time and stops at either end, and
    /// picks only what it lists.
    /// </summary>
    [Fact]
    public void TheWindowPicksWithinItsList()
    {
        var choice = new NewSceneChoice(SceneTemplate.All, _ => { });
        Assert.Same(SceneTemplate.Basic, choice.Picked);

        choice.Move(1);
        Assert.Same(SceneTemplate.TwoDimensional, choice.Picked);
        choice.Move(1);
        Assert.Same(SceneTemplate.Empty, choice.Picked);
        choice.Move(5);
        Assert.Same(SceneTemplate.Empty, choice.Picked);
        choice.Move(-9);
        Assert.Same(SceneTemplate.Basic, choice.Picked);

        choice.Picked = SceneTemplate.Empty;
        Assert.Same(SceneTemplate.Empty, choice.Picked);

        var only = new NewSceneChoice([SceneTemplate.Basic], _ => { });
        Assert.Throws<ArgumentException>(() => only.Picked = SceneTemplate.Empty);
        Assert.Throws<ArgumentOutOfRangeException>(() => new NewSceneChoice([], _ => { }));
    }

    /// <summary>
    /// With nothing unsaved, Create makes the scene from the picked template at once and the window
    /// goes; it is answered once; Cancel makes none; and the window is not put up twice.
    /// </summary>
    [Fact]
    public void CreateMakesTheSceneWhenNothingIsUnsaved()
    {
        using World world = World.Create();
        var editor = new EditorViewModel(new Immediately(world));
        List<SceneTemplate> made = [];
        editor.Questions.MakeScene = made.Add;

        Assert.True(editor.Questions.AskNewScene());
        Assert.False(editor.Questions.AskNewScene());
        NewSceneChoice choice = Assert.IsType<NewSceneChoice>(editor.Questions.NewSceneChoice);
        choice.Move(2);
        choice.Create();

        Assert.Null(editor.Questions.NewSceneChoice);
        Assert.Null(editor.Questions.SaveQuestion);
        Assert.Equal([SceneTemplate.Empty], made);
        Assert.True(choice.IsAnswered);
        choice.Create();
        Assert.Single(made);

        Assert.True(editor.Questions.AskNewScene());
        editor.Questions.NewSceneChoice!.Cancel();
        Assert.Null(editor.Questions.NewSceneChoice);
        Assert.Single(made);
    }

    /// <summary>
    /// With the open scene's changes unsaved, Create asks about them first - before making a new
    /// scene - and makes it on Don't Save, and on Save once saved, never on Cancel; and no window
    /// goes up while that question is up.
    /// </summary>
    [Fact]
    public void CreateAsksAboutTheOpenScenesChangesFirst()
    {
        using World world = World.Create();
        var editor = new EditorViewModel(new Immediately(world)) { SceneUnsaved = true };
        List<SceneTemplate> made = [];
        int saved = 0;
        editor.Questions.MakeScene = made.Add;
        editor.Questions.SaveThen = then =>
        {
            saved++;
            then();
        };

        SaveQuestion Asked()
        {
            Assert.True(editor.Questions.AskNewScene());
            editor.Questions.NewSceneChoice!.Create();
            Assert.Null(editor.Questions.NewSceneChoice);
            return Assert.IsType<SaveQuestion>(editor.Questions.SaveQuestion);
        }

        SaveQuestion question = Asked();
        Assert.Equal("Save the changes to Untitled before making a new scene?", question.Question);
        Assert.False(editor.Questions.AskNewScene());
        question.Answer(SaveAnswer.Cancel);
        Assert.Empty(made);

        Asked().Answer(SaveAnswer.DontSave);
        Assert.Equal([SceneTemplate.Basic], made);
        Assert.Equal(0, saved);

        Asked().Answer(SaveAnswer.Save);
        Assert.Equal([SceneTemplate.Basic, SceneTemplate.Basic], made);
        Assert.Equal(1, saved);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
