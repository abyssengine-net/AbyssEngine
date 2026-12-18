using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's languages and strings: the languages the engine knows, string tables read and written,
/// a project's settings, and the strings a game is shown in its player's language.
/// </summary>
public sealed class LocalizationTests : IDisposable
{
    private static readonly AssetGuid Menu = new(Guid.Parse("0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b"));
    private static readonly AssetGuid Hud = new(Guid.Parse("1a2b3c4d5e6f47a8b9c0d1e2f3a4b5c6"));

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-localization-{Guid.NewGuid():N}");
    private readonly World _world = World.Create();

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was written.
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private const string MenuTable = """
        {
          "abyssStrings": 1,
          "nextId": 5,
          "entries": {
            "Play": { "id": 1, "text": { "en": "Play", "ru": "Играть", "pt": "Jogar", "id": "Main" } },
            "Settings": { "id": 2, "text": { "en": "Settings", "pt": "Definições", "pt-BR": "Configurações" } },
            "Quit": { "id": 4, "text": { "en": "Quit" } }
          }
        }
        """;

    private const string HudTable = """
        {
          "abyssStrings": 1,
          "nextId": 3,
          "entries": {
            "Coins": {
              "id": 1,
              "plural": "count",
              "text": {
                "en": { "one": "{count} coin", "other": "{count} coins" },
                "ru": { "one": "{count} монета", "few": "{count} монеты", "many": "{count} монет", "other": "{count} монеты" }
              }
            },
            "Score": { "id": 2, "text": { "en": "Score: {score}", "ru": "Очки: {score}" } }
          }
        }
        """;

    private static StringKey Key(AssetGuid table, string name, uint entry) => new(table, entry, name);

    /// <summary>
    /// An entry's arguments are what its text in the default language names in braces, each once, in
    /// their order - up to a style, not braces written twice - its plural's first where no text names
    /// it, and every language's, by code, where the default has no text of it; code names it by its
    /// method, each argument a parameter's word, or by its key where it has none or more than a method takes.
    /// </summary>
    [Fact]
    public void AnEntrysArgumentsAreWhatItsDefaultTextNames()
    {
        StringTable table = StringTable.Parse("""
            { "abyssStrings": 1, "entries": {
              "Gold": { "id": 1, "text": { "en": "{gold} gold, {price:0.00} each, {{each}}, {gold} {a{b}", "ru": "{cuont}" } },
              "Left": { "id": 2, "plural": "count", "text": { "en": { "one": "Last one", "other": "{name}: some left" } } },
              "Hello": { "id": 3, "text": { "ru": "{Player Name}, {HP}", "de": "{XMLFile} {class} {0} {count} {Count}" } },
              "Play": { "id": 4, "text": { "en": "Play" } },
              "Many": { "id": 5, "text": { "en": "{a}{b}{c}{d}{e}{f}{g}{h}{i}" } }
            } }
            """);
        StringEntry Entry(string key) => table.Find(key)!;

        Assert.Equal(["gold", "price", "b"], Entry("Gold").Arguments("en"));
        Assert.Equal(["cuont"], Entry("Gold").Arguments("ru"));
        Assert.Equal(["gold", "price", "b", "cuont"], Entry("Gold").Arguments(null));
        Assert.Equal(["count", "name"], Entry("Left").Arguments("en"));
        Assert.Equal(["XMLFile", "class", "0", "count", "Count", "Player Name", "HP"], Entry("Hello").Arguments("en"));
        Assert.Empty(Entry("Play").Arguments("en"));

        Assert.Equal("Strings.Shop.Gold(gold, price, b)", StringTable.CodeOf("Shop", Entry("Gold"), "en"));
        Assert.Equal("Strings.Shop.Left(count, name)", StringTable.CodeOf("Shop", Entry("Left"), "en"));
        Assert.Equal("Strings.Shop.Hello(xmlFile, @class, _0, count, count2, playerName, hp)", StringTable.CodeOf("Shop", Entry("Hello"), "en"));
        Assert.Equal("Strings.Shop.Play", StringTable.CodeOf("Shop", Entry("Play"), "en"));
        Assert.Equal("Strings.Shop.Many", StringTable.CodeOf("Shop", Entry("Many"), "en"));
    }

    /// <summary>
    /// An entry's note for translators is read and written with its table, none written for none, and
    /// one that is not words refused; a project's notes are off until its settings say, written only on.
    /// </summary>
    [Fact]
    public void NotesForTranslatorsAreKept()
    {
        StringTable table = StringTable.Parse("""{ "abyssStrings": 1, "nextId": 3, "entries": { "Play": { "id": 1, "note": "A button", "text": { "en": "Play" } }, "Quit": { "id": 2, "text": { "en": "Quit" } } } }""");
        Assert.Equal(("A button", null), (table.Find("Play")!.Note, table.Find("Quit")!.Note));
        string written = table.ToJson();
        Assert.Contains("\"note\": \"A button\"", written, StringComparison.Ordinal);
        Assert.Equal(1, written.Split("\"note\"").Length - 1);
        Assert.Equal(written, StringTable.Parse(written).ToJson());
        Assert.Throws<FormatException>(() => StringTable.Parse("""{ "abyssStrings": 1, "nextId": 2, "entries": { "Play": { "id": 1, "note": 5, "text": {} } } }"""));

        LocalizationSettings settings = Settings("en");
        Assert.False(settings.Notes);
        Assert.DoesNotContain("notes", settings.ToJson(), StringComparison.Ordinal);
        settings.Notes = true;
        Assert.True(LocalizationSettings.Parse(settings.ToJson()).Notes);
        Assert.True(settings.Copy().Notes);
    }

    private static IReadOnlyList<(AssetGuid, StringTable)> Tables() =>
        [(Menu, StringTable.Parse(MenuTable)), (Hud, StringTable.Parse(HudTable))];

    private static LocalizationSettings Settings(params string[] languages) =>
        new() { Enabled = true, Languages = [.. languages], Default = languages[0] };

    /// <summary>A world localized in English, Russian, Portuguese and Brazil's, its strings in.</summary>
    private Localization Localized(MissingStrings missing = MissingStrings.FallBack)
    {
        Localization localization = _world.Localization;
        LocalizationSettings settings = Settings("en", "ru", "pt", "pt-BR");
        settings.Missing = missing;
        localization.Use(settings);
        localization.UseTables(Tables());
        return localization;
    }

    /// <summary>
    /// The engine knows languages by their English names and their own, by their codes written as
    /// BCP 47 writes them; a code it does not know is still a language, known by its code; and each
    /// language has its plural categories, which a number written one way or another falls in.
    /// </summary>
    [Fact]
    public void TheEngineKnowsLanguagesByName()
    {
        Assert.Contains(new Language("ru", "Russian", "Русский"), Language.Known);
        Assert.Equal(Language.Known.OrderBy(language => language.EnglishName, StringComparer.Ordinal), Language.Known);
        Assert.Equal(new Language("pt-BR", "Portuguese (Brazil)", "Português (Brasil)"), Language.Of("pt_br"));
        Assert.Equal(new Language("tlh", "tlh", "tlh"), Language.Of("TLH"));
        Assert.Throws<ArgumentException>(() => Language.Of("english"));

        Assert.Equal("zh-Hans-CN", Language.Canonical("ZH_hans_cn"));
        Assert.Null(Language.Canonical("e"));
        Assert.Null(Language.Canonical("en\0"));

        Language russian = Language.Of("ru");
        Assert.Equal([PluralCategory.One, PluralCategory.Few, PluralCategory.Many, PluralCategory.Other], russian.Plurals);
        Assert.Equal(PluralCategory.Few, russian.PluralOf("23"));
        Assert.Equal(PluralCategory.Many, russian.PluralOf("11"));
        Assert.Equal(PluralCategory.Other, russian.PluralOf("1.5"));
        Assert.Equal(PluralCategory.Other, russian.PluralOf("many"));
        Assert.Equal([PluralCategory.Other], Language.Of("ja").Plurals);
        Assert.Equal("ru", russian.ToString());
    }

    /// <summary>
    /// A string table is read and written as it was: its entries in order with their identities, each
    /// language's text, Indonesian's beside its entries' identity, and a string with a count's forms.
    /// </summary>
    [Fact]
    public void AStringTableIsWrittenAsItWasRead()
    {
        StringTable menu = StringTable.Parse(MenuTable);
        Assert.Equal(["Play", "Settings", "Quit"], menu.Entries.Select(entry => entry.Key));
        Assert.Equal([1u, 2u, 4u], menu.Entries.Select(entry => entry.Id));
        Assert.Equal("Main", menu.Find("Play")!.Texts["id"]);
        Assert.Equal(5u, menu.NextId);
        Assert.Equal(menu.ToJson(), StringTable.Parse(menu.ToJson()).ToJson());

        StringTable hud = StringTable.Parse(HudTable);
        StringEntry coins = hud.FindId(1)!;
        Assert.Equal(StringTable.Count, coins.Plural);
        Assert.Equal("{count} монет", coins.Forms["ru"][PluralCategory.Many]);
        Assert.True(coins.Has("ru"));
        Assert.False(coins.Has("pt"));
        Assert.Empty(coins.Texts);
        Assert.Contains("\"many\": \"{count} монет\"", hud.ToJson(), StringComparison.Ordinal);
        Assert.Equal(hud.ToJson(), StringTable.Parse(hud.ToJson()).ToJson());

        Assert.Equal("""
            {
              "abyssStrings": 1,
              "nextId": 1,
              "entries": {}
            }

            """.ReplaceLineEndings("\n"), StringTable.New());
    }

    /// <summary>
    /// An entry made is given the next identity, one taken away never gives its identity to another,
    /// and an entry's name is a letter or underscore then letters, digits and underscores, once.
    /// </summary>
    [Fact]
    public void AnEntrysIdentityIsNeverGivenTwice()
    {
        StringTable menu = StringTable.Parse(MenuTable);
        StringEntry credits = menu.Add("Credits");
        Assert.Equal(5u, credits.Id);
        menu.Entries.Remove(credits);
        Assert.Equal(6u, menu.Add("Credits").Id);
        Assert.Equal(7u, StringTable.Parse(menu.ToJson()).NextId);

        Assert.True(StringTable.IsKey("_Тест2"));
        foreach (string wrong in new[] { "", "2Play", "Play Now", "Play-Now", "Play.Now" })
        {
            Assert.False(StringTable.IsKey(wrong), wrong);
            Assert.Throws<ArgumentException>(() => menu.Add(wrong));
        }

        Assert.Throws<ArgumentException>(() => menu.Add("Play"));

        // A table that says a lower next identity than one it holds starts past it.
        Assert.Equal(5u, StringTable.Parse(MenuTable.Replace("\"nextId\": 5", "\"nextId\": 2", StringComparison.Ordinal)).NextId);
    }

    /// <summary>What no string table is is refused, saying why.</summary>
    [Fact]
    public void WhatIsNoStringTableIsRefused()
    {
        string Refused(string json) => Assert.Throws<FormatException>(() => StringTable.Parse(json)).Message;

        Assert.Contains("which version", Refused("{}"), StringComparison.Ordinal);
        Assert.Contains("version 2", Refused("""{ "abyssStrings": 2 }"""), StringComparison.Ordinal);
        Assert.Contains("no entry's name", Refused("""{ "abyssStrings": 1, "entries": { "Play Now": { "id": 1 } } }"""), StringComparison.Ordinal);
        Assert.Contains("no identity", Refused("""{ "abyssStrings": 1, "entries": { "Play": { "text": {} } } }"""), StringComparison.Ordinal);
        Assert.Contains("no identity", Refused("""{ "abyssStrings": 1, "entries": { "Play": { "id": 0 } } }"""), StringComparison.Ordinal);
        Assert.Contains("one identity 1", Refused("""{ "abyssStrings": 1, "entries": { "A": { "id": 1 }, "B": { "id": 1 } } }"""), StringComparison.Ordinal);
        Assert.Contains("\"lots\"", Refused("""{ "abyssStrings": 1, "entries": { "A": { "id": 1, "text": { "en": { "lots": "x" } } } } }"""), StringComparison.Ordinal);
        Assert.Contains("\"One\"", Refused("""{ "abyssStrings": 1, "entries": { "A": { "id": 1, "text": { "en": { "One": "x" } } } } }"""), StringComparison.Ordinal);
        Assert.Contains("not a string table", Refused("not json"), StringComparison.Ordinal);

        // A text given for an entry with forms is its Other form, before or after the forms.
        StringTable mixed = StringTable.Parse("""{ "abyssStrings": 1, "entries": { "A": { "id": 1, "text": { "en": "some", "ru": { "one": "один" } } } } }""");
        Assert.Equal("some", mixed.Entries[0].Forms["en"][PluralCategory.Other]);
        Assert.Equal(StringTable.Count, mixed.Entries[0].Plural);
    }

    /// <summary>
    /// A project's Localization settings are written and read as they were; a project without them is
    /// not localized; and languages no game can have are refused, saying why.
    /// </summary>
    [Fact]
    public void LocalizationSettingsAreKeptAsTheyWereWritten()
    {
        Assert.False(LocalizationSettings.Read(_root).Localized);

        LocalizationSettings settings = Settings("en", "ru", "pt-BR");
        settings.SystemLanguage = false;
        settings.Missing = MissingStrings.ShowName;
        settings.Write(_root);
        LocalizationSettings read = LocalizationSettings.Read(_root);
        Assert.Equal(settings.ToJson(), read.ToJson());
        Assert.True(read.Localized);
        Assert.Equal(["en", "ru", "pt-BR"], read.Languages);
        Assert.False(read.SystemLanguage);
        Assert.True(read.SavedChoiceFirst);
        Assert.Equal(MissingStrings.ShowName, read.Missing);

        read.Enabled = false;
        Assert.False(read.Localized);
        LocalizationSettings copy = settings.Copy();
        copy.Languages.Add("de");
        Assert.Equal(3, settings.Languages.Count);

        string? Why(LocalizationSettings wrong) => wrong.WhyNot();
        Assert.Contains("written \"pt-BR\"", Why(Settings("en", "pt_br")), StringComparison.Ordinal);
        Assert.Contains("written \"pt-BR\"", Why(Settings("en", "pt-br")), StringComparison.Ordinal);
        Assert.Contains("no language's code", Why(Settings("en", "english")), StringComparison.Ordinal);
        Assert.Contains("twice", Why(Settings("en", "ru", "en")), StringComparison.Ordinal);
        Assert.Contains("not among", Why(new LocalizationSettings { Languages = ["en"], Default = "ru" }), StringComparison.Ordinal);
        Assert.Contains("no default", Why(new LocalizationSettings { Languages = ["en"] }), StringComparison.Ordinal);
        Assert.Null(Why(new LocalizationSettings()));
        Assert.Throws<FormatException>(() => LocalizationSettings.Parse("""{ "abyssLocalization": 1, "missing": "hide" }"""));
        Assert.Throws<FormatException>(() => LocalizationSettings.Parse("""{ "abyssLocalization": 1, "languages": ["en"], "default": "fr" }"""));
    }

    /// <summary>
    /// A game that is not localized has no languages and shows every string's name; one that is shows
    /// each string in its default language until another is chosen, then in that one, its arguments
    /// and its plural forms filled in by the language's rules.
    /// </summary>
    [Fact]
    public void AGameIsShownItsStringsInThePlayersLanguage()
    {
        Localization localization = _world.Localization;
        Assert.False(localization.Enabled);
        Assert.Empty(localization.Languages);
        Assert.Equal("Menu.Play", localization.Text(Key(Menu, "Menu.Play", 1)));
        Assert.Throws<InvalidOperationException>(() => localization.Language);
        Assert.Throws<InvalidOperationException>(() => localization.Language = Language.Of("en"));

        Localized();
        Assert.True(localization.Enabled);
        Assert.Equal(["en", "ru", "pt", "pt-BR"], localization.Languages.Select(language => language.Code));
        Assert.Equal("Русский", localization.Languages[1].NativeName);
        Assert.Equal(Language.Of("en"), localization.Default);
        Assert.Equal(Language.Of("en"), localization.Language);
        Assert.Equal("Play", localization.Text(Key(Menu, "Menu.Play", 1)));

        var heard = new List<string>();
        localization.Changed += language => heard.Add(language.Code);
        localization.Language = Language.Of("ru");
        Assert.Equal(["ru"], heard);
        Assert.Equal("Играть", localization.Text(Key(Menu, "Menu.Play", 1)));
        Assert.Equal("Очки: 120", localization.Format(Key(Hud, "Hud.Score", 2), ("score", 120)));
        Assert.Equal("1 монета", localization.Format(Key(Hud, "Hud.Coins", 1), ("count", 1)));
        Assert.Equal("3 монеты", localization.Format(Key(Hud, "Hud.Coins", 1), ("count", 3L)));
        Assert.Equal("11 монет", localization.Format(Key(Hud, "Hud.Coins", 1), ("count", 11)));
        Assert.Equal("2,5 монеты", localization.Format(Key(Hud, "Hud.Coins", 1), ("count", 2.5)));
        Assert.Equal("many монеты", localization.Format(Key(Hud, "Hud.Coins", 1), ("count", "many")));

        localization.Language = Language.Of("ru");
        Assert.Equal(["ru"], heard);
        Assert.Throws<ArgumentException>(() => localization.Language = Language.Of("de"));
    }

    /// <summary>
    /// A string missing from the player's language is found in its shorter code's language, then the
    /// default, or shows its name where none has it; and with missing strings showing their names, a
    /// gap in the language in use shows.
    /// </summary>
    [Fact]
    public void AMissingStringFallsBackOrShowsItsName()
    {
        Localization localization = Localized();
        localization.Language = Language.Of("pt-BR");
        Assert.Equal("Configurações", localization.Text(Key(Menu, "Menu.Settings", 2)));
        Assert.Equal("Jogar", localization.Text(Key(Menu, "Menu.Play", 1)));
        Assert.Equal("Quit", localization.Text(Key(Menu, "Menu.Quit", 4)));
        Assert.Equal("1 coin", localization.Format(Key(Hud, "Hud.Coins", 1), ("count", 1)));
        Assert.Equal("Menu.Gone", localization.Text(Key(Menu, "Menu.Gone", 99)));

        Localized(MissingStrings.ShowName);
        localization.Language = Language.Of("pt-BR");
        Assert.Equal("Configurações", localization.Text(Key(Menu, "Menu.Settings", 2)));
        Assert.Equal("Menu.Play", localization.Text(Key(Menu, "Menu.Play", 1)));
    }

    /// <summary>
    /// The language in use is kept while the game still has it, the default otherwise; the strings
    /// shown follow strings put in again, which is told as the language changing is; and a game no
    /// longer localized shows names.
    /// </summary>
    [Fact]
    public void TheLanguageInUseFollowsTheSettings()
    {
        Localization localization = Localized();
        localization.Language = Language.Of("ru");
        var heard = new List<string>();
        localization.Changed += language => heard.Add(language.Code);

        localization.Use(Settings("en", "ru"));
        Assert.Equal("ru", localization.Language.Code);
        Assert.Equal("Играть", localization.Text(Key(Menu, "Menu.Play", 1)));

        StringTable menu = StringTable.Parse(MenuTable);
        menu.Find("Play")!.Texts["ru"] = "Начать";
        localization.UseTables([(Menu, menu)]);
        Assert.Equal("Начать", localization.Text(Key(Menu, "Menu.Play", 1)));

        localization.Use(Settings("pt", "en"));
        Assert.Equal(["ru", "pt"], heard);
        Assert.Equal(Language.Of("pt"), localization.Language);

        localization.Use(new LocalizationSettings());
        Assert.False(localization.Enabled);
        Assert.Equal("Menu.Play", localization.Text(Key(Menu, "Menu.Play", 1)));
        Assert.Throws<ArgumentException>(() => localization.Use(Settings("en", "en")));
        Assert.Equal(AbyssStatus.InvalidStrings, Assert.Throws<AbyssException>(() => localization.UseStrings("en", [1, 2, 3])).Status);
    }

    /// <summary>
    /// Systems ask their context for strings, several at once on as many threads, each given its own
    /// right; and a system sets the language the next frame's are in, which is told.
    /// </summary>
    [Fact]
    public void SystemsAskTheirContextForStrings()
    {
        Localization localization = Localized();
        var heard = new List<string>();
        localization.Changed += language => heard.Add(language.Code);
        StringKey coins = Key(Hud, "Hud.Coins", 1);
        StringKey play = Key(Menu, "Menu.Play", 1);

        const int Systems = 8;
        var said = new string[Systems][];
        using var schedule = new Schedule(_world);
        for (int system = 0; system < Systems; system++)
        {
            int index = system;
            schedule.Add($"Counter {index}", [_world.Transform().Read()], context =>
            {
                var mine = new string[200];
                for (int count = 0; count < mine.Length; count++)
                {
                    // Each its own numbers, and a text the cache keeps, asked from every thread at once.
                    int number = (index * mine.Length) + count;
                    mine[count] = $"{context.Localization.Text(play)} {context.Localization.Format(coins, ("count", number))}";
                }

                said[index] = mine;
            });
        }

        schedule.Run(1f / 60f);
        for (int system = 0; system < Systems; system++)
        {
            for (int count = 0; count < 200; count++)
            {
                int number = (system * 200) + count;
                string written = number.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
                Assert.Equal($"Play {written} {(number == 1 ? "coin" : "coins")}", said[system][count]);
            }
        }

        using var choosing = new Schedule(_world);
        string? before = null;
        choosing.Add("Chooses", [_world.Transform().Read()], context =>
        {
            before = context.Localization.Language.Code;
            context.Localization.Language = Language.Of("ru");
        });
        choosing.Run(1f / 60f);
        Assert.Equal(("en", "ru"), (before, localization.Language.Code));
        Assert.Equal(["ru"], heard);
        Assert.Equal("5 монет", localization.Format(coins, ("count", 5)));
    }

    /// <summary>
    /// A game starts in the language the player chose last, kept in their folder as they chose it,
    /// where its settings say to; else in its default where it asks for no system's language; and a
    /// choice of a language the game no longer has, or a file that cannot be read, is passed over.
    /// </summary>
    [Fact]
    public void AGameStartsInThePlayersLastChoice()
    {
        _world.Preferences.UseFolder(_root);
        Localization localization = Localized();
        LocalizationSettings settings = Settings("en", "ru", "pt", "pt-BR");
        settings.SystemLanguage = false;
        localization.Use(settings);

        localization.Start();
        Assert.Equal("en", localization.Language.Code);

        localization.Language = Language.Of("pt-BR");
        Assert.Contains("pt-BR", File.ReadAllText(Path.Combine(_root, "language.json")), StringComparison.Ordinal);
        localization.Language = Language.Of("en");
        File.WriteAllText(Path.Combine(_root, "language.json"), """{ "language": "pt-BR" }""");
        localization.Start();
        Assert.Equal("pt-BR", localization.Language.Code);

        // A choice of the same language, written otherwise, is the game's nearest.
        File.WriteAllText(Path.Combine(_root, "language.json"), """{ "language": "ru-RU" }""");
        localization.Start();
        Assert.Equal("ru", localization.Language.Code);

        settings.SavedChoiceFirst = false;
        localization.Use(settings);
        localization.Start();
        Assert.Equal("en", localization.Language.Code);

        settings.SavedChoiceFirst = true;
        localization.Use(settings);
        foreach (string unread in new[] { """{ "language": "de" }""", "not json", "[1]" })
        {
            File.WriteAllText(Path.Combine(_root, "language.json"), unread);
            localization.Start();
            Assert.Equal("en", localization.Language.Code);
        }

        // With the system's language asked for, it is the game's nearest to it, or the default.
        settings.SavedChoiceFirst = false;
        settings.SystemLanguage = true;
        localization.Use(settings);
        localization.Start();
        string? system = Localization.System();
        string expected = system is null ? "en" : localization.Languages.FirstOrDefault(language => system.StartsWith(language.Code.Split('-')[0], StringComparison.Ordinal)).Code ?? "en";
        Assert.Equal(expected.Split('-')[0], localization.Language.Code.Split('-')[0]);
    }

    /// <summary>
    /// A store's language for the game, such as Steam's, is shown where the player chose none in the game,
    /// or the game's nearest to it, and is never kept as their choice; the player's choice comes first where
    /// the settings keep it, and a language the game has none of changes nothing.
    /// </summary>
    [Fact]
    public void AStoresLanguageIsShownWhereThePlayerChoseNone()
    {
        _world.Preferences.UseFolder(_root);
        Localization localization = Localized();
        LocalizationSettings settings = Settings("en", "ru", "pt", "pt-BR");
        settings.SystemLanguage = false;
        localization.Use(settings);
        localization.Start();

        localization.StartIn("pt-BR");
        Assert.Equal("pt-BR", localization.Language.Code);
        Assert.False(File.Exists(Path.Combine(_root, "language.json")));

        localization.StartIn("ru-RU");
        Assert.Equal("ru", localization.Language.Code);

        localization.StartIn("de");
        Assert.Equal("ru", localization.Language.Code);

        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "language.json"), """{ "language": "en" }""");
        localization.Start();
        localization.StartIn("pt-BR");
        Assert.Equal("en", localization.Language.Code);

        settings.SavedChoiceFirst = false;
        localization.Use(settings);
        localization.StartIn("pt-BR");
        Assert.Equal("pt-BR", localization.Language.Code);
    }
}
