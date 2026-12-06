using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The editor's localization: Project Settings' Localization page and the Localization window, each
/// edit one change of the history, written as its file whole and told to the world, undone the same
/// way; the world shown the default language while stopped, and starting in its own as it plays.
/// </summary>
public sealed class LocalizationViewModelTests : IDisposable
{
    private static readonly AssetGuid MenuId = new(Guid.Parse("0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b"));

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-localization-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];
    private readonly List<string> _tables = [];

    public LocalizationViewModelTests() => Directory.CreateDirectory(Path.Combine(_game, "assets", "localization"));

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Project()
    {
        World world = World.Create();
        _worlds.Add(world);
        return world;
    }

    /// <summary>A table at a path under the assets, holding what it is written as.</summary>
    private void Table(string path, string text)
    {
        File.WriteAllText(Path.Combine(_game, "assets", path.Replace('/', Path.DirectorySeparatorChar)), text);
        _tables.Add(path);
    }

    private const string Menu = """
        { "abyssStrings": 1, "nextId": 3, "entries": {
          "Play": { "id": 1, "text": { "en": "Play", "ru": "Играть" } },
          "Coins": { "id": 2, "plural": "count", "text": { "en": { "one": "{count} coin", "other": "{count} coins" } } }
        } }
        """;

    /// <summary>A localization view model of the game, its edits done and kept as the editor does, with the world they are told to.</summary>
    private (LocalizationViewModel Localization, World World, List<LocalizationChange> Changes) Opened()
    {
        World world = Project();
        var localization = new LocalizationViewModel(new Running(world))
        {
            TablesOf = () => _tables,
            IdOf = path => path == "localization/menu.strings" ? MenuId : AssetGuid.None,
        };
        var changes = new List<LocalizationChange>();
        localization.Changed += change =>
        {
            changes.Add(change);
            localization.Apply(change, forward: true);
        };
        localization.Open(_game);
        return (localization, world, changes);
    }

    private static StringKey Play => new(MenuId, 1, "Menu.Play");

    /// <summary>
    /// A game is not localized until it is ticked, which writes its settings, in English the first
    /// time; a language is added by its code, as BCP 47 writes it, once; taken away, the default is
    /// the first left; moved and made the default; each a change undone by writing the file it was,
    /// or taking it away where there was none.
    /// </summary>
    [Fact]
    public void TheGamesLanguagesAreEditedAndUndone()
    {
        (LocalizationViewModel localization, World world, List<LocalizationChange> changes) = Opened();
        Assert.False(localization.Enabled);
        Assert.False(File.Exists(LocalizationSettings.FileIn(_game)));
        Assert.False(world.Localization.Enabled);

        localization.SetEnabled(true);
        Assert.True(localization.Enabled);
        Assert.Equal(["en"], localization.Languages.Select(language => language.Code));
        Assert.True(LocalizationSettings.Read(_game).Localized);
        Assert.True(world.Localization.Enabled);
        Assert.Null(changes[^1].Before);

        Assert.Null(localization.AddLanguage("RU"));
        Assert.Null(localization.AddLanguage("pt_br"));
        Assert.Equal(["en", "ru", "pt-BR"], LocalizationSettings.Read(_game).Languages);
        Assert.Contains("already", localization.AddLanguage("ru"), StringComparison.Ordinal);
        Assert.Contains("no language's code", localization.AddLanguage("english"), StringComparison.Ordinal);
        Assert.DoesNotContain(localization.Addable("rus"), language => language.Code == "ru");
        Assert.Contains(localization.Addable("Deutsch"), language => language.Code == "de");
        Assert.Contains(localization.Addable("ja"), language => language.Code == "ja");

        localization.MoveLanguage(2, 0);
        localization.SetDefault("ru");
        Assert.Equal(["pt-BR", "en", "ru"], localization.Languages.Select(language => language.Code));
        Assert.Equal("ru", localization.Default?.Code);
        localization.RemoveLanguage("ru");
        Assert.Equal("pt-BR", localization.Default?.Code);
        localization.SetSavedChoiceFirst(false);
        localization.SetSystemLanguage(false);
        localization.SetMissing(MissingStrings.ShowName);
        LocalizationSettings read = LocalizationSettings.Read(_game);
        Assert.Equal((false, false, MissingStrings.ShowName), (read.SavedChoiceFirst, read.SystemLanguage, read.Missing));

        int edits = changes.Count;
        localization.SetDefault("de");
        localization.MoveLanguage(0, 7);
        Assert.Equal(edits, changes.Count);

        for (int at = changes.Count - 1; at >= 0; at--)
        {
            localization.Apply(changes[at], forward: false);
        }

        Assert.False(File.Exists(LocalizationSettings.FileIn(_game)));
        Assert.False(localization.Enabled);
        Assert.False(world.Localization.Enabled);
    }

    /// <summary>
    /// The window lists each table by its class in code and what its languages are missing; a table is
    /// opened, its entries searched by name or text, an entry added, renamed while its identity stays,
    /// written in a language, given plural forms and back, taken out; each a change of the table's file
    /// undone by writing what it was; and the world shown each table's strings in the default language.
    /// </summary>
    [Fact]
    public void ATableIsEditedEntryByEntryAndUndone()
    {
        Table("localization/menu.strings", Menu);
        (LocalizationViewModel localization, World world, List<LocalizationChange> changes) = Opened();
        localization.SetEnabled(true);
        localization.AddLanguage("ru");

        StringTableRow row = Assert.Single(localization.Tables);
        Assert.Equal(("localization/menu.strings", "Menu", 1), (row.Path, row.Name, row.Missing));
        Assert.Equal("Play", world.Localization.Text(Play));

        localization.OpenTable(row.Path);
        Assert.Equal("Menu", localization.TableName);
        Assert.Equal(["Play", "Coins"], localization.Shown(string.Empty).Select(entry => entry.Key));
        Assert.Equal(["Play"], localization.Shown("играть").Select(entry => entry.Key));
        Assert.Equal(["Coins"], localization.Shown("coins").Select(entry => entry.Key));
        Assert.Equal("Strings.Menu.Play", localization.CodeOf(localization.Table!.Find("Play")!));
        Assert.Equal("Strings.Menu.Coins(count)", localization.CodeOf(localization.Table!.Find("Coins")!));
        Assert.False(LocalizationViewModel.IsMissing(localization.Table!.Find("Play")!, "ru"));
        Assert.True(LocalizationViewModel.IsMissing(localization.Table!.Find("Coins")!, "ru"));

        StringEntry added = localization.AddEntry()!;
        Assert.Equal(("NewEntry", 3u), (added.Key, added.Id));
        Assert.Equal("NewEntry2", localization.AddEntry()!.Key);
        Assert.Null(localization.Rename(3, "Quit"));
        Assert.Contains("already", localization.Rename(4, "Quit"), StringComparison.Ordinal);
        Assert.Contains("letter", localization.Rename(4, "Quit Now"), StringComparison.Ordinal);
        Assert.Equal(3u, localization.Table!.Find("Quit")!.Id);

        localization.SetText(3, "en", "Quit");
        localization.SetText(3, "ru", "Выйти");
        localization.SetText(1, "ru", "Начать");
        Assert.Equal("Начать", StringTable.Parse(File.ReadAllText(Path.Combine(_game, "assets", "localization", "menu.strings"))).Find("Play")!.Texts["ru"]);
        world.Localization.Preview(Language.Of("ru"));
        Assert.Equal("Начать", world.Localization.Text(Play));

        localization.SetForm(2, "ru", PluralCategory.Few, "{count} монеты");
        Assert.Equal("{count} монеты", localization.Table!.FindId(2)!.Forms["ru"][PluralCategory.Few]);
        localization.SetPlural(3, plural: true);
        Assert.Equal("Выйти", localization.Table!.FindId(3)!.Forms["ru"][PluralCategory.Other]);
        localization.SetPlural(3, plural: false);
        Assert.Equal("Выйти", localization.Table!.FindId(3)!.Texts["ru"]);
        Assert.Null(localization.SetPluralArgument(2, "coins"));
        Assert.Equal("coins", localization.Table!.FindId(2)!.Plural);
        Assert.NotNull(localization.SetPluralArgument(2, "two words"));
        localization.Move(3, 0);
        Assert.Equal("Quit", localization.Table!.Entries[0].Key);
        localization.Remove(4);
        Assert.Null(localization.Table!.FindId(4));
        Assert.Equal(5u, localization.Table!.NextId);
        Assert.All(changes.Where(change => change.Table is not null), change => Assert.EndsWith("(Menu)", change.Name, StringComparison.Ordinal));

        for (int at = changes.Count - 1; at >= 0 && changes[at].Table is not null; at--)
        {
            localization.Apply(changes[at], forward: false);
        }

        Assert.Equal(Menu, File.ReadAllText(Path.Combine(_game, "assets", "localization", "menu.strings")));
        Assert.Equal(["Play", "Coins"], localization.Table!.Entries.Select(entry => entry.Key));

        // Each edit told shows the default again, as stopped; Russian is what it was before them.
        Assert.Equal("Play", world.Localization.Text(Play));
        world.Localization.Preview(Language.Of("ru"));
        Assert.Equal("Играть", world.Localization.Text(Play));
    }

    /// <summary>
    /// A table changed or made on disk by something else is read again as the project is; one that
    /// cannot be read is listed saying why, and nothing of it is edited; and with no table open none
    /// is edited.
    /// </summary>
    [Fact]
    public void TablesAreReadAgainAsTheProjectIs()
    {
        (LocalizationViewModel localization, World world, _) = Opened();
        localization.SetEnabled(true);
        Assert.Null(localization.AddEntry());
        Assert.Empty(localization.Tables);

        Table("localization/menu.strings", Menu);
        Table("localization/broken.strings", "not a table");
        localization.Refresh();
        Assert.Equal(["Broken", "Menu"], localization.Tables.Select(table => table.Name));
        Assert.NotNull(localization.Tables[0].Problem);
        Assert.Equal("Play", world.Localization.Text(Play));

        localization.OpenTable("localization/broken.strings");
        Assert.Null(localization.Table);
        Assert.NotNull(localization.TableProblem);
        Assert.Null(localization.AddEntry());

        localization.OpenTable("localization/menu.strings");
        File.WriteAllText(Path.Combine(_game, "assets", "localization", "menu.strings"), Menu.Replace("\"Play\" }", "\"Go\" }", StringComparison.Ordinal).Replace("\"en\": \"Play\"", "\"en\": \"Go\"", StringComparison.Ordinal));
        localization.Refresh();
        Assert.Equal("Go", localization.Table!.Find("Play")!.Texts["en"]);
        Assert.Equal("Go", world.Localization.Text(Play));

        _tables.Clear();
        localization.Refresh();
        Assert.Null(localization.OpenPath);
        Assert.Equal("Menu.Play", world.Localization.Text(Play));
    }

    /// <summary>
    /// Playing, the game starts in its player's last choice where its settings say; stopped, the
    /// default is shown again, and no choice of the player's is written.
    /// </summary>
    [Fact]
    public void PlayStartsInThePlayersChoiceAndStopShowsTheDefault()
    {
        Table("localization/menu.strings", Menu);
        (LocalizationViewModel localization, World world, _) = Opened();
        localization.SetEnabled(true);
        localization.AddLanguage("ru");
        localization.SetSystemLanguage(false);
        string folder = Path.Combine(_game, "cache", "preferences");
        world.Preferences.UseFolder(folder);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "language.json"), """{ "language": "ru" }""");

        localization.Retell(playing: true);
        Assert.Equal("ru", world.Localization.Language.Code);
        Assert.Equal("Играть", world.Localization.Text(Play));

        // A table edited as the game plays keeps the language it is in.
        localization.OpenTable("localization/menu.strings");
        localization.SetText(1, "ru", "Начать");
        Assert.Equal("ru", world.Localization.Language.Code);
        Assert.Equal("Начать", world.Localization.Text(Play));

        File.Delete(Path.Combine(folder, "language.json"));
        localization.Retell(playing: false);
        Assert.Equal("en", world.Localization.Language.Code);
        Assert.False(File.Exists(Path.Combine(folder, "language.json")));
    }

    /// <summary>
    /// The Game panel's language: shown while stopped, played in rather than the game's own choice,
    /// switched at once as the game plays, the language in use followed as the game's code switches
    /// it, no choice of the player's written; kept in the cache folder for the next time the project
    /// opens; the game's own choice again once its language is taken out.
    /// </summary>
    [Fact]
    public void TheGamePlaysInTheLanguageTheEditorPicks()
    {
        Table("localization/menu.strings", Menu);
        (LocalizationViewModel localization, World world, _) = Opened();
        localization.SetEnabled(true);
        localization.AddLanguage("ru");
        localization.SetSavedChoiceFirst(false);
        localization.SetSystemLanguage(false);
        string folder = Path.Combine(_game, "cache", "preferences");
        world.Preferences.UseFolder(folder);
        Assert.Null(localization.PlayIn);
        Assert.Equal("en", localization.InUse?.Code);

        localization.SetPlayIn(Language.Of("ru"));
        Assert.Equal(("ru", "ru", "Играть"), (localization.PlayIn?.Code, localization.InUse?.Code, world.Localization.Text(Play)));
        Assert.Throws<ArgumentException>(() => localization.SetPlayIn(Language.Of("de")));

        localization.Retell(playing: true);
        Assert.Equal("ru", world.Localization.Language.Code);
        localization.SetPlayIn(Language.Of("en"));
        Assert.Equal(("en", "en"), (world.Localization.Language.Code, localization.InUse?.Code));
        world.Localization.Language = Language.Of("ru");
        Assert.Equal("ru", localization.InUse?.Code);
        File.Delete(Path.Combine(folder, "language.json"));

        // The game's own choice as it plays is the language it would have started in.
        localization.SetPlayIn(null);
        Assert.Equal(("en", (string?)null), (world.Localization.Language.Code, localization.PlayIn?.Code));
        localization.SetPlayIn(Language.Of("ru"));
        localization.Retell(playing: false);
        Assert.Equal("ru", world.Localization.Language.Code);
        Assert.False(File.Exists(Path.Combine(folder, "language.json")));

        (LocalizationViewModel again, World reopened, _) = Opened();
        Assert.Equal(("ru", "ru"), (again.PlayIn?.Code, reopened.Localization.Language.Code));
        again.RemoveLanguage("ru");
        Assert.Null(again.PlayIn);
        Assert.Equal("en", reopened.Localization.Language.Code);
    }

    /// <summary>With no game open, nothing of a game's languages is edited.</summary>
    [Fact]
    public void WithNoGameNothingIsEdited()
    {
        var localization = new LocalizationViewModel(new Running(Project()));
        var changes = new List<LocalizationChange>();
        localization.Changed += changes.Add;
        localization.Open(string.Empty);
        Assert.False(localization.HasGame);
        Assert.Equal("There is no game open, whose languages these would be", localization.WhyNot);
        localization.SetEnabled(true);
        Assert.Null(localization.AddLanguage("ru"));
        Assert.Empty(changes);
        Assert.Empty(localization.Tables);
    }

    /// <summary>An engine thread that runs what is posted at once.</summary>
    /// <summary>
    /// Notes for translators are the project's, off until turned on, each entry's set and taken
    /// away; a table is exported as a spreadsheet, its notes where shown, every table into a folder;
    /// spreadsheets read back are said before they are applied, one table's a change, several tables'
    /// one change together, a file naming no table refused; and nothing changed applies nothing.
    /// </summary>
    [Fact]
    public void SpreadsheetsAreExportedAndImported()
    {
        Table("localization/menu.strings", Menu);
        Table("localization/hud.strings", """{ "abyssStrings": 1, "nextId": 2, "entries": { "Score": { "id": 1, "text": { "en": "Score" } } } }""");
        (LocalizationViewModel localization, _, List<LocalizationChange> changes) = Opened();
        var together = new List<(IReadOnlyList<LocalizationChange> Changes, string Name)>();
        localization.ChangedTogether += (made, name) =>
        {
            together.Add((made, name));
            foreach (LocalizationChange change in made)
            {
                localization.Apply(change, forward: true);
            }
        };
        localization.SetEnabled(true);
        localization.AddLanguage("ru");
        Assert.False(localization.Notes);
        localization.SetNotes(true);
        Assert.True(LocalizationSettings.Read(_game).Notes);
        localization.OpenTable("localization/menu.strings");
        localization.SetNote(1, "Main menu button");
        Assert.Equal("Main menu button", localization.Table!.FindId(1)!.Note);

        string sheets = Path.Combine(_game, "sheets");
        Directory.CreateDirectory(sheets);
        Assert.Null(localization.Export(Path.Combine(sheets, "menu.csv"), SheetSeparator.Semicolon, SheetRows.All));
        Assert.StartsWith("Id;Key;Form;Note;en;ru\r\n1;Play;;Main menu button;Play;Играть\r\n", File.ReadAllText(Path.Combine(sheets, "menu.csv"), new System.Text.UTF8Encoding(false)), StringComparison.Ordinal);
        Assert.Null(localization.ExportAll(sheets, SheetSeparator.Tab, SheetRows.Missing));
        Assert.Equal("Id\tKey\tForm\tNote\ten\tru\r\n1\tScore\t\t\tScore\t\r\n", File.ReadAllText(Path.Combine(sheets, "hud.tsv")));
        Assert.True(File.Exists(Path.Combine(sheets, "menu.tsv")));

        localization.SetNotes(false);
        localization.SetNote(1, " ");
        Assert.Null(localization.Table!.FindId(1)!.Note);
        Assert.Null(localization.Export(Path.Combine(sheets, "plain.csv"), SheetSeparator.Comma, SheetRows.All));
        Assert.StartsWith("Id,Key,Form,en,ru\r\n", File.ReadAllText(Path.Combine(sheets, "plain.csv"), new System.Text.UTF8Encoding(false)), StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(sheets, "menu.csv"), "Id,Key,ru\n1,Play,Начать\n,Gone,Нет\n");
        LocalizationImport one = localization.ReadSheets([Path.Combine(sheets, "menu.csv")]);
        Assert.Equal(
            [("menu.csv into menu: 1 text changed, in ru", false), ("1 row matches no entry of menu, so it is left out: Gone", true)],
            one.Said);
        int before = changes.Count;
        localization.Import(one);
        Assert.Equal(before + 1, changes.Count);
        Assert.Equal("Начать", localization.Table!.FindId(1)!.Texts["ru"]);
        localization.Import(localization.ReadSheets([Path.Combine(sheets, "menu.csv")]));
        Assert.Equal(before + 1, changes.Count);

        File.WriteAllText(Path.Combine(sheets, "hud.csv"), "Id,Key,ru\n1,Score,Очки\n");
        File.WriteAllText(Path.Combine(sheets, "menu.csv"), "Id,Key,ru\n1,Play,Играть\n");
        File.WriteAllText(Path.Combine(sheets, "nowhere.txt"), "Id,Key,ru\n");
        localization.Import(localization.ReadSheets([Path.Combine(sheets, "hud.csv"), Path.Combine(sheets, "menu.csv")]));
        (IReadOnlyList<LocalizationChange> both, string named) = Assert.Single(together);
        Assert.Equal(["localization/hud.strings", "localization/menu.strings"], both.Select(change => change.Table));
        Assert.Equal("Import 2 Spreadsheets", named);
        Assert.Contains("\"ru\": \"Очки\"", File.ReadAllText(Path.Combine(_game, "assets", "localization", "hud.strings")), StringComparison.Ordinal);

        var none = new LocalizationViewModel(new Running(Project())) { TablesOf = () => [] };
        none.Open(_game);
        Assert.Equal([("nowhere.txt names no table, and none is open to read it into", true)], none.ReadSheets([Path.Combine(sheets, "nowhere.txt")]).Said);
    }

    /// <summary>
    /// Pseudo-localization, picked in the Game panel, shows the default language's strings accented
    /// and lengthened, kept for the next time the project opens; a language picked after shows its
    /// own again.
    /// </summary>
    [Fact]
    public void PseudoLocalizationShowsTheDefaultsStringsAccented()
    {
        Table("localization/menu.strings", Menu);
        (LocalizationViewModel localization, World world, _) = Opened();
        localization.SetEnabled(true);
        localization.AddLanguage("ru");
        localization.SetPseudo();
        Assert.True(localization.PlayPseudo);
        Assert.Null(localization.PlayIn);
        Assert.Equal("[Pļåý··]", world.Localization.Text(Play));
        Assert.Equal("en", world.Localization.Language.Code);

        var again = new LocalizationViewModel(new Running(Project())) { TablesOf = () => _tables, IdOf = path => path == "localization/menu.strings" ? MenuId : AssetGuid.None };
        again.Open(_game);
        Assert.True(again.PlayPseudo);

        // Played, it starts in pseudo-localization, not in the language its player chose last.
        world.Preferences.UseFolder(Path.Combine(_game, "player"));
        world.Localization.Language = Language.Of("ru");
        localization.Retell(playing: true);
        Assert.Equal("[Pļåý··]", world.Localization.Text(Play));
        localization.Retell(playing: false);

        localization.SetPlayIn(Language.Of("ru"));
        Assert.False(localization.PlayPseudo);
        Assert.Equal("Играть", world.Localization.Text(Play));
        localization.SetPlayIn(null);
        Assert.Equal("Play", world.Localization.Text(Play));
    }

    /// <summary>
    /// Pseudo RTL, picked in the Game panel, shows the default language's strings marked right to left
    /// and the game shown so, kept for the next time the project opens; Pseudo after it is not right to
    /// left, nor a language picked after.
    /// </summary>
    [Fact]
    public void PseudoRightToLeftShowsTheGameMirrored()
    {
        Table("localization/menu.strings", Menu);
        (LocalizationViewModel localization, World world, _) = Opened();
        localization.SetEnabled(true);
        localization.AddLanguage("ru");
        localization.SetPseudoRightToLeft();
        Assert.True(localization.PlayPseudoRightToLeft);
        Assert.False(localization.PlayPseudo);
        Assert.Null(localization.PlayIn);
        Assert.Equal("‏‮Play‬", world.Localization.Text(Play));
        Assert.True(world.Localization.PseudoRightToLeft && world.Localization.RightToLeft);

        var again = new LocalizationViewModel(new Running(Project())) { TablesOf = () => _tables, IdOf = path => path == "localization/menu.strings" ? MenuId : AssetGuid.None };
        again.Open(_game);
        Assert.True(again.PlayPseudoRightToLeft);

        localization.SetPseudo();
        Assert.False(world.Localization.RightToLeft);
        Assert.Equal("[Pļåý··]", world.Localization.Text(Play));
        localization.SetPseudoRightToLeft();
        localization.SetPlayIn(Language.Of("ru"));
        Assert.False(localization.PlayPseudoRightToLeft || world.Localization.RightToLeft);
        Assert.Equal("Играть", world.Localization.Text(Play));
    }

    /// <summary>The digits a game writes its numbers in are its settings', set as one change undone as any setting is, and written only where they are not each language's.</summary>
    [Fact]
    public void TheDigitsAreASettingOfTheGames()
    {
        (LocalizationViewModel localization, World world, List<LocalizationChange> changes) = Opened();
        localization.SetEnabled(true);
        localization.AddLanguage("ar");
        Assert.Equal(NumberDigits.Language, localization.Digits);
        localization.SetDigits(NumberDigits.Native);
        Assert.Equal(NumberDigits.Native, localization.Digits);
        Assert.Contains("\"digits\": \"native\"", File.ReadAllText(LocalizationSettings.FileIn(_game)), StringComparison.Ordinal);
        Assert.Equal("Digits", changes[^1].Name);
        localization.SetPlayIn(Language.Of("ar"));
        Assert.Equal("١٬٢٣٤", world.Localization.FormatNumber(1234));
    }

    private sealed class Running(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
