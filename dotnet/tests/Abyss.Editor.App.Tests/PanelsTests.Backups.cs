using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Scene backups: the question asked as a scene opens with one, and Preferences' Backups.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A backup found as a scene opens is asked about over the editor: Escape answers nothing, Enter and
    /// Restore restore, Open Saved goes on without it, each taking the question down; one about a scene
    /// no file held declines with Discard.
    /// </summary>
    [Fact]
    public void TheBackupQuestionIsAskedOverTheEditor()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        var panels = new Panels(editor);
        int restored = 0;
        int declined = 0;

        Assert.True(editor.Questions.AskBackup("Level 1", DateTime.UtcNow, () => restored++, () => declined++));
        Settle(gui, panels);
        Assert.True(panels.BackupShown);
        Assert.NotNull(panels.PlaceOfBackupButton("decline"));

        Press(gui, panels, Key.Escape);
        Settle(gui, panels);
        Assert.Equal((0, 0), (restored, declined));
        Assert.True(panels.BackupShown);

        Click(gui, panels, Middle(panels.PlaceOfBackupButton("decline")));
        Assert.Equal((0, 1), (restored, declined));
        Settle(gui, panels);
        Assert.False(panels.BackupShown);

        editor.Questions.AskBackup("Level 1", DateTime.UtcNow, () => restored++, () => declined++);
        Settle(gui, panels);
        Press(gui, panels, Key.Enter);
        Assert.Equal((1, 1), (restored, declined));

        editor.Questions.AskBackup(null, DateTime.UtcNow, () => restored++, () => declined++);
        Settle(gui, panels);
        Assert.Equal("Discard", editor.Questions.BackupQuestion!.Decline);
        Click(gui, panels, Middle(panels.PlaceOfBackupButton("restore")));
        Assert.Equal((2, 1), (restored, declined));
        Settle(gui, panels);
        Assert.False(panels.BackupShown);
        Assert.Null(editor.Questions.BackupQuestion);
    }

    /// <summary>
    /// The open scene's file written by something else is asked about over the editor: Enter and
    /// Escape keep what is open, as Keep Mine does, and only a click on Reload opens it again.
    /// </summary>
    [Fact]
    public void TheSceneChangedQuestionIsAskedOverTheEditor()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        var panels = new Panels(editor);
        int reloaded = 0;
        int kept = 0;

        foreach (Key key in (Key[])[Key.Enter, Key.Escape])
        {
            Assert.True(editor.Questions.AskSceneChanged("Level 1", () => reloaded++, () => kept++));
            Settle(gui, panels);
            Assert.True(panels.SceneChangedShown);
            Press(gui, panels, key);
        }

        Assert.Equal((0, 2), (reloaded, kept));

        editor.Questions.AskSceneChanged("Level 1", () => reloaded++, () => kept++);
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.PlaceOfSceneChangedButton("keep")));
        Assert.Equal((0, 3), (reloaded, kept));

        editor.Questions.AskSceneChanged("Level 1", () => reloaded++, () => kept++);
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.PlaceOfSceneChangedButton("reload")));
        Assert.Equal((1, 3), (reloaded, kept));
        Settle(gui, panels);
        Assert.False(panels.SceneChangedShown);
        Assert.Null(editor.Questions.SceneChangedQuestion);
    }

    /// <summary>
    /// Preferences' Scenes > Backups says when scenes are backed up, Every 10 Minutes and at Play to
    /// begin with; a choice from its list is written to the preferences' file at once.
    /// </summary>
    [Fact]
    public void PreferencesBackupsSaysWhenScenesAreBackedUp()
    {
        string folder = Directory.CreateTempSubdirectory("abyss-panels-backups-").FullName;
        try
        {
            using World world = Painting();
            using GuiRuntime gui = Start(world);
            EditorViewModel editor = Editor();
            editor.Preferences = new EditorPreferences(Path.Combine(folder, "editor.json"));
            var panels = new Panels(editor);
            Assert.Equal(["Off", "Every 10 Minutes", "Every 10 Minutes and at Play"], Panels.BackupNames);

            panels.OpenPreferences();
            Settle(gui, panels);
            Click(gui, panels, Middle(panels.PreferencesPlaces["backups"]));
            Settle(gui, panels);
            Click(gui, panels, Middle(panels.PreferencesPlaces["backups:0"]));
            Settle(gui, panels);
            Assert.Equal(SceneBackupMode.Off, editor.Preferences.Backups);
            Assert.Equal(SceneBackupMode.Off, new EditorPreferences(editor.Preferences.File).Backups);

            Click(gui, panels, Middle(panels.PreferencesPlaces["backups"]));
            Settle(gui, panels);
            Click(gui, panels, Middle(panels.PreferencesPlaces["backups:2"]));
            Settle(gui, panels);
            Assert.Equal(SceneBackupMode.EveryTenMinutesAndAtPlay, new EditorPreferences(editor.Preferences.File).Backups);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
