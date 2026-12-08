using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Edit > Player Data: the player's data the game keeps as it plays in the editor, its preferences told from the rest
/// by what each file says it is, cleared after a question, and its folder shown.
/// </summary>
public sealed class PlayerDataTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("abyss-player-data-").FullName;

    public PlayerDataTests()
    {
        Directory.CreateDirectory(Path.Combine(_home, "assets"));
    }

    private string Folder => Preferences.InProject(_home);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_home, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// The preferences are each settings class's file, wherever its name puts it, the rebound keys and the language
    /// picked; a save, a file of the game's own called as an engine's is but in a folder of its own, one that cannot be
    /// read and one that is not JSON are not.
    /// </summary>
    [Fact]
    public void ThePreferencesAreTheSettingsTheKeysAndTheLanguage()
    {
        Player();

        Assert.Equal(
            ["graphics.json", "input-bindings.json", "language.json", Path.Combine("profiles", "audio.json")],
            PlayerData.PreferencesIn(Folder).Select(file => Path.GetRelativePath(Folder, file)));
        Assert.Empty(PlayerData.PreferencesIn(Path.Combine(_home, "nowhere")));
    }

    /// <summary>
    /// Each protected class's file is a preference, wherever its name puts it, and so is the key they are kept with,
    /// which Clear Preferences deletes with them; a file of that name in a folder of the game's own is not the key.
    /// </summary>
    [Fact]
    public void ProtectedClassesAndTheirKeyArePreferences()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "accounts"));
        File.WriteAllBytes(Path.Combine(Folder, "auth" + Preferences.ProtectedExtension), [1, 2]);
        File.WriteAllBytes(Path.Combine(Folder, "accounts", "main" + Preferences.ProtectedExtension), [1, 2]);
        File.WriteAllBytes(Path.Combine(Folder, Preferences.ProtectedKeyName), [0, 1]);
        File.WriteAllBytes(Path.Combine(Folder, "accounts", Preferences.ProtectedKeyName), [0, 1]);
        File.WriteAllBytes(Path.Combine(Folder, "save1.dat"), [1]);

        Assert.Equal(
            [Preferences.ProtectedKeyName, Path.Combine("accounts", "main.protected"), "auth.protected"],
            PlayerData.PreferencesIn(Folder).Select(file => Path.GetRelativePath(Folder, file)));
        Assert.Equal((3, 0), Counted(PlayerData.Clear(Folder, PlayerDataClear.Preferences)));
        Assert.Equal([Path.Combine("accounts", Preferences.ProtectedKeyName), "save1.dat"], Remaining());
    }

    /// <summary>Clear Preferences deletes those alone; Clear All deletes everything, the folders under it too, and keeps the folder.</summary>
    [Fact]
    public void ClearPreferencesKeepsTheRest_ClearAllKeepsNothing()
    {
        Player();

        Assert.Equal((4, 0), Counted(PlayerData.Clear(Folder, PlayerDataClear.Preferences)));
        Assert.Equal(
            ["broken.json", "save1.dat", "save1.json", Path.Combine("slots", "language.json")],
            Remaining());

        Assert.Equal((4, 0), Counted(PlayerData.Clear(Folder, PlayerDataClear.All)));
        Assert.True(Directory.Exists(Folder));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Folder));
        Assert.Equal((0, 0), Counted(PlayerData.Clear(Path.Combine(_home, "nowhere"), PlayerDataClear.All)));
    }

    /// <summary>
    /// The editor asks before it clears: Cancel deletes nothing, Clear deletes and says how much; it is not asked twice
    /// at once, nor while the game plays, nor with no project open.
    /// </summary>
    [Fact]
    public void TheEditorAsksBeforeItClears()
    {
        Player();
        var editor = new EditorViewModel(new Nowhere());
        Assert.Null(editor.PlayerDataFolder);
        Assert.False(editor.Questions.AskClearPlayerData(PlayerDataClear.All));

        editor.Project.Scan(Path.Combine(_home, "assets"), AssetDatabase.Open(Path.Combine(_home, "assets")));
        Assert.Equal(Folder, editor.PlayerDataFolder);

        Assert.True(editor.Questions.AskClearPlayerData(PlayerDataClear.Preferences));
        PlayerDataQuestion question = Assert.IsType<PlayerDataQuestion>(editor.Questions.PlayerDataQuestion);
        Assert.Equal(("Clear Preferences", $"Clear {Path.GetFileName(_home)}'s preferences?"), (question.Title, question.Question));
        Assert.False(editor.Questions.AskClearPlayerData(PlayerDataClear.All));
        question.Answer(false);
        Assert.Null(editor.Questions.PlayerDataQuestion);
        Assert.Equal(8, Remaining().Count);

        Assert.True(editor.Questions.AskClearPlayerData(PlayerDataClear.Preferences));
        editor.Questions.PlayerDataQuestion!.Answer(true);
        Assert.Equal(4, Remaining().Count);
        Assert.Equal($"cleared {Path.GetFileName(_home)}'s preferences: 4 files", editor.Status);

        editor.Play.Report(PlayState.Playing);
        Assert.False(editor.CanClearPlayerData);
        Assert.False(editor.Questions.AskClearPlayerData(PlayerDataClear.All));
        editor.Play.Report(PlayState.Editing);

        Assert.True(editor.Questions.AskClearPlayerData(PlayerDataClear.All));
        editor.Questions.PlayerDataQuestion!.Answer(true);
        Assert.Empty(Remaining());
        Assert.Equal($"cleared {Path.GetFileName(_home)}'s player data: 4 files", editor.Status);
    }

    /// <summary>Show Folder asks for the folder to be opened, made where a game has written nothing yet.</summary>
    [Fact]
    public void ShowFolderOpensTheFolder_MadeWhereItIsNot()
    {
        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(Path.Combine(_home, "assets"), AssetDatabase.Open(Path.Combine(_home, "assets")));
        List<string> opened = [];
        editor.PlayerDataFolderRequested += opened.Add;

        editor.ShowPlayerData();
        Assert.Equal([Folder], opened);
        Assert.True(Directory.Exists(Folder));
    }

    /// <summary>A player's folder as a game leaves it: preferences of each kind, and files of the game's own.</summary>
    private void Player()
    {
        Directory.CreateDirectory(Path.Combine(Folder, "profiles"));
        Directory.CreateDirectory(Path.Combine(Folder, "slots"));
        File.WriteAllText(Path.Combine(Folder, "graphics.json"), """{ "abyssPreferences": 1, "Brightness": 1.2 }""");
        File.WriteAllText(Path.Combine(Folder, "profiles", "audio.json"), """{ "abyssPreferences": 1, "Volume": 0.8 }""");
        File.WriteAllText(Path.Combine(Folder, "input-bindings.json"), """{ "abyssInputBindings": 1, "actions": {} }""");
        File.WriteAllText(Path.Combine(Folder, "language.json"), """{ "language": "fr" }""");
        File.WriteAllText(Path.Combine(Folder, "save1.json"), """{ "level": 3, "abyssPreferences": 1 }""");
        File.WriteAllText(Path.Combine(Folder, "slots", "language.json"), """{ "language": "the save's own" }""");
        File.WriteAllText(Path.Combine(Folder, "broken.json"), "{ nope");
        File.WriteAllBytes(Path.Combine(Folder, "save1.dat"), [1, 2, 3]);
    }

    private List<string> Remaining() =>
        Directory.Exists(Folder)
            ? [.. Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(Folder, file)).Order(StringComparer.Ordinal)]
            : [];

    private static (int Deleted, int Problems) Counted((int Deleted, IReadOnlyList<string> Problems) cleared) =>
        (cleared.Deleted, cleared.Problems.Count);

    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }
}
