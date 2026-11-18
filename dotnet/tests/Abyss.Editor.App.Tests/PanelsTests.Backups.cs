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

        Assert.True(editor.AskBackup("Level 1", DateTime.UtcNow, () => restored++, () => declined++));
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

        editor.AskBackup("Level 1", DateTime.UtcNow, () => restored++, () => declined++);
        Settle(gui, panels);
        Press(gui, panels, Key.Enter);
        Assert.Equal((1, 1), (restored, declined));

        editor.AskBackup(null, DateTime.UtcNow, () => restored++, () => declined++);
        Settle(gui, panels);
        Assert.Equal("Discard", editor.BackupQuestion!.Decline);
        Click(gui, panels, Middle(panels.PlaceOfBackupButton("restore")));
        Assert.Equal((2, 1), (restored, declined));
        Settle(gui, panels);
        Assert.False(panels.BackupShown);
        Assert.Null(editor.BackupQuestion);
    }

    /// <summary>
    /// Preferences' Scenes ▸ Backups says when scenes are backed up, Every 10 Minutes and at Play to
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
