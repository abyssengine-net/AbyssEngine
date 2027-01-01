using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Import settings changed and not applied, asked about as the Inspector stops showing them, as the
/// open scene's changes are before another is opened: Apply writes them, Revert lets them go, Cancel
/// shows the file again with them as they were left; never for a file gone since, nor for a part of
/// the same model; and before quitting.
/// </summary>
public sealed partial class ModelPartsTests
{
    /// <summary>The door picked and its Scale Factor made 2, not applied.</summary>
    private static ImportViewModel DoorChanged(EditorViewModel editor)
    {
        ImportViewModel door = Inspector(editor, DoorModel);
        door.ScaleFactor = 2f;
        Assert.True(door.Changed);
        return door;
    }

    /// <summary>
    /// The door changed and the clip file picked: the clip file is shown, and the question names the
    /// door; Apply writes the door's Scale Factor and leaves the clip file shown.
    /// </summary>
    [Fact]
    public void AFileLeftWithSettingsNotAppliedIsAskedAboutAndApplied()
    {
        (World _, EditorViewModel editor) = Project();
        ImportViewModel door = DoorChanged(editor);
        Assert.Null(editor.Questions.ApplyQuestion);

        editor.Project.Picked = Entry(editor, Walk);
        ApplyQuestion question = Assert.IsType<ApplyQuestion>(editor.Questions.ApplyQuestion);
        Assert.Equal("Unapplied import settings for 'models/door.gltf'.", question.Said);
        Assert.Equal("Apply them?", question.Question);
        Assert.Equal(Walk, Assert.IsType<ImportViewModel>(editor.Inspector.File).Path);

        question.Answer(ApplyAnswer.Apply);
        Assert.Null(editor.Questions.ApplyQuestion);
        Assert.Equal(2f, AssetDatabase.Open(Assets).SettingsOf(DoorModel).ScaleFactor);
        Assert.False(door.Changed);
        Assert.Equal(Walk, Assert.IsType<ImportViewModel>(editor.Inspector.File).Path);
    }

    /// <summary>Revert lets them go: nothing written, the clip file shown still, and nothing asked again.</summary>
    [Fact]
    public void RevertLetsSettingsNotAppliedGo()
    {
        (World _, EditorViewModel editor) = Project();
        DoorChanged(editor);
        editor.Project.Picked = Entry(editor, Walk);

        Assert.IsType<ApplyQuestion>(editor.Questions.ApplyQuestion).Answer(ApplyAnswer.Revert);
        Assert.Null(editor.Questions.ApplyQuestion);
        Assert.Equal(1f, AssetDatabase.Open(Assets).SettingsOf(DoorModel).ScaleFactor);
        Assert.Equal(Walk, Assert.IsType<ImportViewModel>(editor.Inspector.File).Path);

        editor.Project.Picked = Entry(editor, Rig);
        Assert.Null(editor.Questions.ApplyQuestion);
    }

    /// <summary>
    /// Cancel shows the door again, the same settings as they were left and the door picked; and so for
    /// the door left by nothing picked, as an entity picked in the hierarchy puts files down.
    /// </summary>
    [Fact]
    public void CancelShowsTheFileAgainAsItWasLeft()
    {
        (World _, EditorViewModel editor) = Project();
        ImportViewModel door = DoorChanged(editor);
        editor.Project.Picked = Entry(editor, Walk);

        Assert.IsType<ApplyQuestion>(editor.Questions.ApplyQuestion).Answer(ApplyAnswer.Cancel);
        Assert.Null(editor.Questions.ApplyQuestion);
        Assert.Same(door, editor.Inspector.File);
        Assert.Equal(2f, door.ScaleFactor);
        Assert.True(door.Changed);
        Assert.Equal("assets/" + DoorModel, editor.Project.Picked?.Path);

        editor.Project.Deselect();
        Assert.Null(editor.Inspector.File);
        Assert.IsType<ApplyQuestion>(editor.Questions.ApplyQuestion).Answer(ApplyAnswer.Cancel);
        Assert.Same(door, editor.Inspector.File);
        Assert.Equal("assets/" + DoorModel, editor.Project.Picked?.Path);
    }

    /// <summary>
    /// Nothing asked for a file left unchanged, for one deleted since it was changed, nor as a part of
    /// the same model is picked, which shows the same settings still.
    /// </summary>
    [Fact]
    public void NothingIsAskedWhereNothingWouldBeLost()
    {
        (World _, EditorViewModel editor) = Project();
        Inspector(editor, DoorModel);
        editor.Project.Picked = Entry(editor, Walk);
        Assert.Null(editor.Questions.ApplyQuestion);

        ImportViewModel door = DoorChanged(editor);
        AssetEntryViewModel entry = Entry(editor, DoorModel);
        editor.Project.Unfold(entry, true);
        editor.Project.Picked = editor.Project.PartsOf(entry)[3];
        Assert.Null(editor.Questions.ApplyQuestion);
        Assert.Same(door, editor.Inspector.File);
        Assert.Equal((ModelPartKind.Material, "Materials/Wood"), door.Focused);
        editor.Project.Picked = entry;
        Assert.Same(door, editor.Inspector.File);
        Assert.Null(door.Focused);

        File.Delete(Path.Combine(Assets, "models", "door.gltf"));
        Assert.False(door.Present);
        editor.Project.Picked = Entry(editor, Walk);
        Assert.Null(editor.Questions.ApplyQuestion);
    }

    /// <summary>
    /// Several models changed and left are asked about by how many; before quitting, what the Inspector
    /// shows is asked about with what is to come, Cancel staying and Apply going on once written.
    /// </summary>
    [Fact]
    public void SeveralAreAskedAboutByHowManyAndQuittingAsksFirst()
    {
        (World _, EditorViewModel editor) = Project();
        ModelImportsViewModel several = Several(editor, DoorModel, Walk);
        several.ScaleFactor = 3f;
        editor.Project.Picked = Entry(editor, Rig);
        ApplyQuestion question = Assert.IsType<ApplyQuestion>(editor.Questions.ApplyQuestion);
        Assert.Equal("Unapplied import settings for 2 models.", question.Said);
        question.Answer(ApplyAnswer.Revert);

        DoorChanged(editor);
        bool quit = false;
        Assert.True(editor.Questions.ApplyThen("before quitting", () => quit = true));
        question = Assert.IsType<ApplyQuestion>(editor.Questions.ApplyQuestion);
        Assert.Equal("Apply them before quitting?", question.Question);
        Assert.False(editor.Questions.ApplyThen("before quitting", () => quit = true), "one question at a time");
        question.Answer(ApplyAnswer.Cancel);
        Assert.False(quit);

        Assert.True(editor.Questions.ApplyThen("before quitting", () => quit = true));
        Assert.IsType<ApplyQuestion>(editor.Questions.ApplyQuestion).Answer(ApplyAnswer.Apply);
        Assert.True(quit);
        Assert.Equal(2f, AssetDatabase.Open(Assets).SettingsOf(DoorModel).ScaleFactor);

        quit = false;
        Assert.True(editor.Questions.ApplyThen("before quitting", () => quit = true));
        Assert.True(quit, "nothing to ask, so at once");
        Assert.Null(editor.Questions.ApplyQuestion);
    }
}
