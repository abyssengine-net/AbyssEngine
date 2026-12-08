using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What Edit > Player Data clears.</summary>
public enum PlayerDataClear
{
    /// <summary>The player's preferences alone: each settings class's file, the rebound keys and the language picked.</summary>
    Preferences,

    /// <summary>Everything the game keeps in the player's folder: preferences, saves, add-ons it downloaded.</summary>
    All,
}

/// <summary>
/// The player's data of the game the editor plays: the folder of the project's cache it keeps it in
/// (<see cref="Preferences.InProject"/>), apart from a built game's, and what Edit > Player Data clears of it.
/// </summary>
public static class PlayerData
{
    // What a settings class's file says it is first (Preferences.ToJson); the rebound keys' and the language's files
    // are the engine's own, by their names.
    private const string PreferencesKey = "abyssPreferences";

    /// <summary>
    /// The files of the player's preferences in <paramref name="folder"/>, whole paths: each settings class's, told by
    /// what it says it is, wherever under the folder its name puts it; each protected class's, and their key; the rebound
    /// keys; and the language picked. What else a game writes there, a save or a file of its own, is not among them.
    /// </summary>
    public static IReadOnlyList<string> PreferencesIn(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        string[] engines = [Preferences.InputBindingsName + ".json", Localization.ChoiceName + ".json"];
        List<string> found = [];
        foreach (string file in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
        {
            bool engine = Path.GetDirectoryName(file) == Path.TrimEndingDirectorySeparator(folder) && engines.Contains(Path.GetFileName(file));
            if (engine || IsSettings(file))
            {
                found.Add(file);
            }
        }

        // And each protected class's, which can be told by its name alone, with the key they are kept with.
        found.AddRange(Directory.EnumerateFiles(folder, "*" + Preferences.ProtectedExtension, SearchOption.AllDirectories));
        string key = Path.Combine(folder, Preferences.ProtectedKeyName);
        if (File.Exists(key))
        {
            found.Add(key);
        }

        found.Sort(StringComparer.Ordinal);
        return found;
    }

    /// <summary>
    /// Clears the player's data in <paramref name="folder"/> as <paramref name="what"/> says, the folder itself kept: the
    /// files deleted, and the problems of those that could not be, each a line.
    /// </summary>
    public static (int Deleted, IReadOnlyList<string> Problems) Clear(string folder, PlayerDataClear what)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (!Directory.Exists(folder))
        {
            return (0, []);
        }

        IEnumerable<string> files = what == PlayerDataClear.Preferences
            ? PreferencesIn(folder)
            : Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList();
        int deleted = 0;
        List<string> problems = [];
        foreach (string file in files)
        {
            try
            {
                File.Delete(file);
                deleted++;
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                problems.Add($"{Path.GetRelativePath(folder, file)}: {refused.Message}");
            }
        }

        // And the folders left empty, deepest first, so Clear All leaves the folder as a game never played finds it.
        foreach (string empty in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories).OrderByDescending(path => path.Length))
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(empty).Any())
                {
                    Directory.Delete(empty);
                }
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                problems.Add($"{Path.GetRelativePath(folder, empty)}: {refused.Message}");
            }
        }

        return (deleted, problems);
    }

    /// <summary>Whether a file is a settings class's: a JSON object whose first member says it is.</summary>
    private static bool IsSettings(string file)
    {
        try
        {
            using FileStream read = File.OpenRead(file);
            using JsonDocument document = JsonDocument.Parse(read);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            JsonElement.ObjectEnumerator members = document.RootElement.EnumerateObject();
            return members.MoveNext() && members.Current.NameEquals(PreferencesKey);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }
}

/// <summary>The question asked before Edit > Player Data clears what it says: Clear or Cancel, answered once.</summary>
public sealed class PlayerDataQuestion
{
    private readonly AnsweredOnce<bool> _answered;

    /// <summary>Asks about clearing <paramref name="what"/> of <paramref name="game"/>'s player data.</summary>
    /// <param name="what">What would be cleared.</param>
    /// <param name="game">What the game is called.</param>
    /// <param name="answered">What to do with the answer, true for Clear; called once.</param>
    public PlayerDataQuestion(PlayerDataClear what, string game, Action<bool> answered)
    {
        ArgumentNullException.ThrowIfNull(game);
        What = what;
        Game = game;
        _answered = new(answered);
    }

    /// <summary>What would be cleared.</summary>
    public PlayerDataClear What { get; }

    /// <summary>What the game is called.</summary>
    public string Game { get; }

    /// <summary>What it is headed.</summary>
    public string Title => What == PlayerDataClear.Preferences ? "Clear Preferences" : "Clear Player Data";

    /// <summary>What it asks.</summary>
    public string Question => What == PlayerDataClear.Preferences
        ? $"Clear {Game}'s preferences?"
        : $"Clear all of {Game}'s player data?";

    /// <summary>What clearing deletes, and what it leaves.</summary>
    public string Detail => What == PlayerDataClear.Preferences
        ? "Its settings, rebound keys and language are deleted. Its saves and other files stay."
        : "Everything it wrote while playing in the editor is deleted, saves and downloaded add-ons too.";

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered => _answered.IsAnswered;

    /// <summary>Answers it, and does what the answer says; a second answer does nothing.</summary>
    /// <param name="clear">True to clear, false to leave it as it is.</param>
    public void Answer(bool clear) => _answered.Answer(clear);
}
