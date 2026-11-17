using System.Text.Json;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>A string table the Localization window lists: its path under the assets, its class in code, and how many of its strings a language is missing.</summary>
/// <param name="Path">Its path under the assets.</param>
/// <param name="Name">Its class in code: <c>Menu</c> in <c>Strings.Menu.Play</c>.</param>
/// <param name="Missing">How many of its strings the game's languages are missing, all told; none where it cannot be read.</param>
/// <param name="Problem">Why it cannot be read; null where it can.</param>
public sealed record StringTableRow(string Path, string Name, int Missing, string? Problem);

/// <summary>
/// A project's localization: its Localization settings, which Project Settings' Localization page
/// lays out, and its string tables, which the Localization window edits. Every edit writes its file
/// whole, is one entry in the editor's history, and is told to the world, which shows the game's
/// strings in its default language, or the one the Game panel picks (<see cref="PlayIn"/>), until a
/// game playing picks the language it starts in.
/// </summary>
public sealed class LocalizationViewModel
{
    private const string Source = "localization";

    /// <summary>The game's folder its tables are in.</summary>
    private const string Assets = "assets";

    private readonly IEngineGateway _engine;
    private LocalizationSettings _settings = new();
    private string _home = string.Empty;
    private bool _opened;
    private bool _playing;
    private bool _starting;
    private string _localizedSaid = string.Empty;
    private string? _playIn;
    private volatile string? _inUse;
    private Localization? _heard;
    private string? _openPath;
    private StringTable? _table;
    private string? _tableText;
    private readonly Dictionary<string, (string Text, StringTable? Table, string? Problem)> _read = new(StringComparer.Ordinal);

    /// <summary>A view model for the engine.</summary>
    public LocalizationViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>The project's string tables, by their paths under the assets.</summary>
    public Func<IReadOnlyList<string>> TablesOf { get; set; } = () => [];

    /// <summary>The project's localized assets, each by its path and identity, as their files say now; see <see cref="LocalizedAsset"/>.</summary>
    public Func<IReadOnlyList<(string Path, AssetGuid Id, LocalizedAsset Asset)>> LocalizedOf { get; set; } = () => [];

    /// <summary>A file's asset identity, by its path under the assets.</summary>
    public Func<string, AssetGuid> IdOf { get; set; } = _ => AssetGuid.None;

    /// <summary>Makes a new string table where the Project panel is, and says its path under the assets; null where none can be made.</summary>
    public Func<string?> MakeTable { get; set; } = () => null;

    /// <summary>An edit made, to be done in the world and kept in the history.</summary>
    public event Action<LocalizationChange>? Changed;

    /// <summary>Whether a game is open, whose localization this would be.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>Why the settings cannot be edited, or null.</summary>
    public string? WhyNot => !HasGame ? "There is no game open, whose languages these would be" : Problem;

    /// <summary>Why the settings file could not be read, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>Whether the game is localized.</summary>
    public bool Enabled => _settings.Enabled;

    /// <summary>The game's languages, in the order a menu lists them.</summary>
    public IReadOnlyList<Language> Languages => [.. _settings.Languages.Select(Language.Of)];

    /// <summary>The language the game is written in; null with no languages.</summary>
    public Language? Default => _settings.Languages.Count > 0 ? Language.Of(_settings.Default) : null;

    /// <summary>Whether a game starts in the language its player last chose.</summary>
    public bool SavedChoiceFirst => _settings.SavedChoiceFirst;

    /// <summary>Whether a game starts in the system's language where it has it.</summary>
    public bool SystemLanguage => _settings.SystemLanguage;

    /// <summary>What a string missing from the language in use shows.</summary>
    public MissingStrings Missing => _settings.Missing;

    /// <summary>The settings as they are, for a build to carry; a copy.</summary>
    public LocalizationSettings Settings => _settings.Copy();

    /// <summary>The file in the project's cache folder that keeps <see cref="PlayIn"/>.</summary>
    public const string PlayInFile = "play-language.json";

    /// <summary>
    /// The language the editor plays the game in, and shows its strings in while it is stopped: one
    /// of the game's, or null for the game's own choice, the language its settings pick at Play and
    /// the default while stopped. Picked in the Game panel, so a language is tried without its
    /// settings or the player's choice changed. This computer's, kept in the project's cache folder;
    /// a language the game no longer has is the game's choice.
    /// </summary>
    public Language? PlayIn => Enabled && _playIn is { } code && _settings.Languages.Contains(code) ? Language.Of(code) : null;

    /// <summary>
    /// The language the world shows the game's strings in, as it last said: while the game plays, the
    /// one it uses, switched by its own code too; null where it is not localized.
    /// </summary>
    public Language? InUse => _inUse is { } code ? Language.Of(code) : null;

    /// <summary>
    /// Whether the editor plays and shows the game in pseudo-localization, picked in the Game panel:
    /// the default language's strings as <see cref="StringTableSheet.Pseudo"/> makes them, so a string
    /// not localized stands out; in the editor alone, never in a build. Kept as <see cref="PlayIn"/> is.
    /// </summary>
    public bool PlayPseudo => Enabled && _playIn == PseudoChoice;

    /// <summary>What <see cref="PlayInFile"/> keeps for <see cref="PlayPseudo"/>: a word no language's code is.</summary>
    private const string PseudoChoice = "pseudo";

    /// <summary>
    /// Whether the editor plays and shows the game right to left before it has a translation, picked in
    /// the Game panel: the default language's strings mirrored as <see cref="StringTableSheet.PseudoRightToLeft"/>
    /// makes them, and every UI document laid out right to left, as Arabic would be. In the editor
    /// alone; kept as <see cref="PlayIn"/> is.
    /// </summary>
    public bool PlayPseudoRightToLeft => Enabled && _playIn == PseudoRightToLeftChoice;

    /// <summary>What <see cref="PlayInFile"/> keeps for <see cref="PlayPseudoRightToLeft"/>.</summary>
    private const string PseudoRightToLeftChoice = "pseudo-rtl";

    /// <summary>Whether the Localization window shows each entry's note for translators, as the project's settings say: off unless turned on.</summary>
    public bool Notes => _settings.Notes;

    /// <summary>Raised with the edits of several tables made together, an import's, and what they are called: one step of the history.</summary>
    public event Action<IReadOnlyList<LocalizationChange>, string>? ChangedTogether;

    /// <summary>Plays and shows the game in pseudo-localization from now on, kept for the next time the project opens; see <see cref="PlayPseudo"/>.</summary>
    public void SetPseudo() => SetPseudo(PseudoChoice);

    /// <summary>Plays and shows the game right to left before it has a translation from now on, kept for the next time the project opens; see <see cref="PlayPseudoRightToLeft"/>.</summary>
    public void SetPseudoRightToLeft() => SetPseudo(PseudoRightToLeftChoice);

    private void SetPseudo(string choice)
    {
        if (!Enabled)
        {
            return;
        }

        _playIn = choice;
        WritePlayIn();
        Tell();
    }

    /// <summary>
    /// Plays and shows the game in <paramref name="language"/>, one of its own, or in its own choice
    /// for null, and keeps that for the next time the project opens. While the game plays it is
    /// switched at once, keeping no choice of the player's.
    /// </summary>
    /// <exception cref="ArgumentException">A language the game does not have.</exception>
    public void SetPlayIn(Language? language)
    {
        if (language is { } wanted && !_settings.Languages.Contains(wanted.Code))
        {
            throw new ArgumentException($"The game has no language {wanted.Code}.", nameof(language));
        }

        bool pseudo = PlayPseudo || PlayPseudoRightToLeft;
        _playIn = language?.Code;
        WritePlayIn();
        if (pseudo)
        {
            Tell();
        }

        bool playing = _playing;
        Language? shown = language ?? Default;
        _engine.Post(world =>
        {
            try
            {
                if (!world.Localization.Enabled)
                {
                    return;
                }

                // Back to the game's own choice while it plays is the language it would have
                // started in; a language picked is shown as the editor shows one, kept nowhere.
                if (playing && language is null)
                {
                    world.Localization.Start();
                }
                else if (shown is { } showing)
                {
                    world.Localization.Preview(showing);
                }

                Heard(world);
            }
            catch (Exception refused) when (refused is ArgumentException or AbyssException or InvalidOperationException)
            {
                Log.Write(LogSeverity.Warning, Source, $"the game could not be shown in {shown?.EnglishName}: {refused.Message}");
            }
        });
    }

    /// <summary>Opens a project's localization, or none for the empty home, and tells the world.</summary>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);
        if (_opened && home == _home)
        {
            return;
        }

        _opened = true;
        _home = home;
        _openPath = null;
        _table = null;
        _read.Clear();
        Load(ReadSettings());
        _playIn = ReadPlayIn();
        Tell();
    }

    /// <summary>
    /// The project's files were read again: a table come, gone or changed on disk is read again, the
    /// open one too where nothing of the editor's wrote it, and the world is told.
    /// </summary>
    public void Refresh()
    {
        if (!HasGame)
        {
            return;
        }

        bool changed = false;
        HashSet<string> tables = [.. TablesOf()];
        foreach (string gone in _read.Keys.Where(path => !tables.Contains(path)).ToArray())
        {
            _read.Remove(gone);
            changed = true;
        }

        foreach (string path in tables)
        {
            string? text = ReadText(path);
            if (text is not null && (!_read.TryGetValue(path, out var had) || had.Text != text))
            {
                _read[path] = Parse(text);
                changed = true;
            }
        }

        // A localized asset come, gone or changed, the file each shows chosen again.
        if (Said(LocalizedOf()) != _localizedSaid)
        {
            changed = true;
        }

        if (_openPath is not null && !tables.Contains(_openPath))
        {
            _openPath = null;
            _table = null;
        }
        else if (_openPath is not null && _read.TryGetValue(_openPath, out var open) && open.Text != _tableText)
        {
            (_tableText, _table) = (open.Text, open.Table);
        }

        if (changed)
        {
            Tell();
        }
    }

    /// <summary>Tells the world the settings and every table again: what Play and Stop do. Playing, the game starts in <see cref="PlayIn"/> or the language it picks; stopped, <see cref="PlayIn"/> or the default is shown.</summary>
    public void Retell(bool playing)
    {
        _playing = playing;
        _starting = playing;
        Tell();
    }

    // -----------------------------------------------------------------------------------------
    // The settings
    // -----------------------------------------------------------------------------------------

    /// <summary>Localizes the game or not; the first time, in English.</summary>
    public void SetEnabled(bool enabled) => EditSettings("Localize this game", settings =>
    {
        settings.Enabled = enabled;
        if (enabled && settings.Languages.Count == 0)
        {
            settings.Languages.Add("en");
            settings.Default = "en";
        }
    });

    /// <summary>The engine's known languages the game has not, whose English name, own name or code has <paramref name="filter"/> in it, by English name.</summary>
    public IReadOnlyList<Language> Addable(string filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return [.. Language.Known.Where(language =>
            !_settings.Languages.Contains(language.Code, StringComparer.Ordinal)
            && (language.EnglishName.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || language.NativeName.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || language.Code.Contains(filter, StringComparison.OrdinalIgnoreCase)))];
    }

    /// <summary>Adds a language by its code, at the end; why not where it cannot be: no code, or one the game has.</summary>
    public string? AddLanguage(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (Language.Canonical(code) is not { } written)
        {
            return $"\"{code}\" is no language's code: a language like en, a script like zh-Hans, a region like pt-BR";
        }

        if (_settings.Languages.Contains(written, StringComparer.Ordinal))
        {
            return $"The game has {Language.Of(written).EnglishName} already";
        }

        EditSettings("Add Language", settings =>
        {
            settings.Languages.Add(written);
            if (settings.Languages.Count == 1)
            {
                settings.Default = written;
            }
        });
        return null;
    }

    /// <summary>Takes a language away; the default with others left, the first of them is the default.</summary>
    public void RemoveLanguage(string code) => EditSettings("Remove Language", settings =>
    {
        if (settings.Languages.Remove(code) && settings.Default == code)
        {
            settings.Default = settings.Languages.Count > 0 ? settings.Languages[0] : string.Empty;
        }
    });

    /// <summary>Moves a language to another place in the list.</summary>
    public void MoveLanguage(int from, int to) => EditSettings("Move Language", settings =>
    {
        if (from < 0 || from >= settings.Languages.Count || to < 0 || to >= settings.Languages.Count || from == to)
        {
            return;
        }

        string moved = settings.Languages[from];
        settings.Languages.RemoveAt(from);
        settings.Languages.Insert(to, moved);
    });

    /// <summary>Makes a language of the game's its default.</summary>
    public void SetDefault(string code) => EditSettings("Default Language", settings =>
    {
        if (settings.Languages.Contains(code, StringComparer.Ordinal))
        {
            settings.Default = code;
        }
    });

    /// <summary>Starts a game in its player's last choice or not.</summary>
    public void SetSavedChoiceFirst(bool first) => EditSettings("Saved Choice First", settings => settings.SavedChoiceFirst = first);

    /// <summary>Starts a game in the system's language where it has it, or not.</summary>
    public void SetSystemLanguage(bool system) => EditSettings("System Language", settings => settings.SystemLanguage = system);

    /// <summary>What a missing string shows.</summary>
    public void SetMissing(MissingStrings missing) => EditSettings("Missing Strings", settings => settings.Missing = missing);

    /// <summary>Which digits the game writes its numbers in, as its settings say.</summary>
    public NumberDigits Digits => _settings.Digits;

    /// <summary>Has the game write its numbers in <paramref name="digits"/>, one undoable edit of its settings.</summary>
    public void SetDigits(NumberDigits digits) => EditSettings("Digits", settings => settings.Digits = digits);

    // -----------------------------------------------------------------------------------------
    // The tables
    // -----------------------------------------------------------------------------------------

    /// <summary>The project's string tables, by path, each with its class in code and what is missing of it.</summary>
    public IReadOnlyList<StringTableRow> Tables
    {
        get
        {
            IReadOnlyList<string> paths = TablesOf();
            IReadOnlyDictionary<string, string> names = StringTable.ClassNames(paths);
            return [.. paths.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).Select(path =>
            {
                (_, StringTable? table, string? problem) = Read(path);
                return new StringTableRow(path, names[path], table is null ? 0 : MissingIn(table), problem);
            })];
        }
    }

    /// <summary>The table open in the window, by its path; null for none.</summary>
    public string? OpenPath => _openPath;

    /// <summary>The table open, as read; null for none, or one that cannot be read.</summary>
    public StringTable? Table => _table;

    /// <summary>Why the open table cannot be read, or null.</summary>
    public string? TableProblem => _openPath is null ? null : Read(_openPath).Problem;

    /// <summary>The open table's class in code: <c>Menu</c>.</summary>
    public string? TableName => _openPath is null ? null : StringTable.ClassNames(TablesOf())[_openPath];

    /// <summary>Opens a table in the window.</summary>
    public void OpenTable(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        (string text, StringTable? table, _) = Read(path);
        _openPath = path;
        (_tableText, _table) = (text, table);
    }

    /// <summary>Makes a new table where the Project panel is and opens it; its path, or null where none was made.</summary>
    public string? NewTable()
    {
        if (MakeTable() is not { } made)
        {
            return null;
        }

        OpenTable(made);
        return made;
    }

    /// <summary>The entries of the table at <paramref name="path"/>, as read; none for one that cannot be read.</summary>
    public IReadOnlyList<StringEntry> EntriesOf(string path) => Read(path).Table?.Entries ?? [];

    /// <summary>The table whose asset identity is <paramref name="table"/>, by its path; null where the project has none.</summary>
    public string? PathOf(AssetGuid table) => table.Known ? TablesOf().FirstOrDefault(path => IdOf(path) == table) : null;

    /// <summary>
    /// The key of the entry <paramref name="entry"/> of the table at <paramref name="path"/>, as code
    /// and a localized text name it: <c>Menu.Play</c>. Null for a table with no identity yet.
    /// </summary>
    public StringKey? KeyOf(string path, StringEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return KeyOf(path, entry.Key, entry.Id);
    }

    /// <summary>The key of the string a field names, with its name as its table has it now; null for none, or where no table of the project has it.</summary>
    public StringKey? KeyOf(LocalizedString said) =>
        !said.IsNone && PathOf(said.Table) is { } path && Read(path).Table?.FindId(said.Entry) is { } entry
            ? KeyOf(path, entry)
            : null;

    /// <summary>The key of the entry named <paramref name="name"/>, of identity <paramref name="id"/>, of the table at <paramref name="path"/>; see <see cref="KeyOf(string, StringEntry)"/>.</summary>
    public StringKey? KeyOf(string path, string name, uint id) =>
        IdOf(path) is { Known: true } table
            ? new StringKey(table, id, $"{StringTable.ClassNames(TablesOf()).GetValueOrDefault(path, "Strings")}.{name}")
            : null;

    /// <summary>
    /// What the entry <paramref name="key"/> says in the language the editor shows the game in,
    /// <see cref="PlayIn"/> or the default, else in the default: for a string with a count, its Other
    /// form. Null where no table has the entry, or neither language says anything.
    /// </summary>
    public string? Says(StringKey key)
    {
        if (PathOf(key.Table) is not { } path || Read(path).Table?.FindId(key.Entry) is not { } entry)
        {
            return null;
        }

        foreach (Language language in new[] { PlayIn ?? Default, Default }.OfType<Language>())
        {
            string? said = entry.Plural is null
                ? entry.Texts.GetValueOrDefault(language.Code)
                : entry.Forms.GetValueOrDefault(language.Code)?.GetValueOrDefault(PluralCategory.Other);
            if (!string.IsNullOrEmpty(said))
            {
                return said;
            }
        }

        return null;
    }

    /// <summary>
    /// The change that makes an entry named <paramref name="name"/> at the end of the table at
    /// <paramref name="path"/>, saying <paramref name="text"/> in the default language, and the
    /// identity it is given: what Localize does with an element's text. Not done: the caller does it
    /// with what goes with it. Null where the table cannot be read, has the name already, or the name
    /// is none code can say, or there is a text and the game has no default language to say it in.
    /// </summary>
    public (LocalizationChange Change, uint Id)? EntryMade(string path, string name, string text)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(text);
        (string before, StringTable? table, _) = Read(path);
        Language? language = Default;
        if (table is null || !StringTable.IsKey(name) || table.Find(name) is not null || (text.Length > 0 && language is null))
        {
            return null;
        }

        StringTable edited = StringTable.Parse(before);
        StringEntry made = edited.Add(name);
        if (text.Length > 0)
        {
            made.Texts[language!.Value.Code] = text;
        }

        string named = StringTable.ClassNames(TablesOf()).GetValueOrDefault(path, path);
        return (new LocalizationChange(path, before, edited.ToJson(), $"Add Entry ({named})"), made.Id);
    }

    /// <summary>The open table's entries whose name, or text in any language, has <paramref name="search"/> in it; every one for none.</summary>
    public IReadOnlyList<StringEntry> Shown(string search)
    {
        ArgumentNullException.ThrowIfNull(search);
        if (_table is null)
        {
            return [];
        }

        return search.Length == 0
            ? _table.Entries
            : [.. _table.Entries.Where(entry =>
                entry.Key.Contains(search, StringComparison.OrdinalIgnoreCase)
                || entry.Texts.Values.Any(text => text.Contains(search, StringComparison.OrdinalIgnoreCase))
                || entry.Forms.Values.SelectMany(forms => forms.Values).Any(text => text.Contains(search, StringComparison.OrdinalIgnoreCase)))];
    }

    /// <summary>How code names an entry of the open table: <c>Strings.Menu.Play</c>.</summary>
    public string CodeOf(StringEntry entry) => StringTable.CodeOf(TableName ?? string.Empty, entry.Key);

    /// <summary>The plural forms a language has, Other last: the rows a string with a count has for it.</summary>
    public static IReadOnlyList<PluralCategory> FormsOf(Language language) => language.Plurals;

    /// <summary>Whether an entry says nothing in a language: no text, or for a string with a count, no form of those the language has.</summary>
    public static bool IsMissing(StringEntry entry, string language)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Plural is null)
        {
            return !entry.Texts.TryGetValue(language, out string? text) || text.Length == 0;
        }

        return !entry.Forms.TryGetValue(language, out SortedDictionary<PluralCategory, string>? forms)
            || Language.Of(language).Plurals.Any(category => !forms.TryGetValue(category, out string? form) || form.Length == 0);
    }

    /// <summary>Adds an entry at the open table's end, named NewEntry or NewEntry and a number; null with no table open.</summary>
    public StringEntry? AddEntry()
    {
        if (_table is null)
        {
            return null;
        }

        string key = "NewEntry";
        for (int number = 2; _table.Find(key) is not null; number++)
        {
            key = "NewEntry" + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        uint id = 0;
        EditTable("Add Entry", table => id = table.Add(key).Id);
        return _table?.FindId(id);
    }

    /// <summary>Renames an entry, its identity kept so nothing naming it breaks; why not where it cannot be.</summary>
    public string? Rename(uint id, string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_table?.FindId(id) is not { } entry)
        {
            return "There is no such entry";
        }

        if (!StringTable.IsKey(key))
        {
            return "A name is a letter or _, then letters, digits and _";
        }

        if (_table.Find(key) is { } other && other.Id != id)
        {
            return $"The table has an entry {key} already";
        }

        if (entry.Key != key)
        {
            EditTable("Rename Entry", table => table.FindId(id)!.Key = key);
        }

        return null;
    }

    /// <summary>Takes an entry out of the open table; its identity is never given another.</summary>
    public void Remove(uint id) => EditTable("Remove Entry", table => table.Entries.RemoveAll(entry => entry.Id == id));

    /// <summary>Moves an entry to another place in the open table.</summary>
    public void Move(uint id, int to) => EditTable("Move Entry", table =>
    {
        int from = table.Entries.FindIndex(entry => entry.Id == id);
        if (from < 0 || to < 0 || to >= table.Entries.Count || from == to)
        {
            return;
        }

        StringEntry moved = table.Entries[from];
        table.Entries.RemoveAt(from);
        table.Entries.Insert(to, moved);
    });

    /// <summary>Shows each entry's note for translators in the Localization window, and in a spreadsheet exported, or not: the project's, for everyone on it.</summary>
    public void SetNotes(bool shown) => EditSettings(shown ? "Show Notes" : "Hide Notes", settings => settings.Notes = shown);

    /// <summary>Sets what an entry tells a translator; none for empty.</summary>
    public void SetNote(uint id, string note) => EditTable("Edit Note", table =>
    {
        if (table.FindId(id) is { } entry)
        {
            entry.Note = note.Trim().Length == 0 ? null : note;
        }
    });

    /// <summary>
    /// Writes the open table as a spreadsheet at <paramref name="file"/>, a column a language of the
    /// game's and its notes where they are shown or it has any; says why it could not, or null.
    /// </summary>
    public string? Export(string file, SheetSeparator separator, SheetRows rows)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        return _openPath is null ? "No table is open." : ExportTable(_openPath, file, separator, rows);
    }

    /// <summary>Writes every table as a spreadsheet into <paramref name="folder"/>, each named as its file, <c>General.csv</c>; says what could not be, or null.</summary>
    public string? ExportAll(string folder, SheetSeparator separator, SheetRows rows)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        List<string> refused = [];
        foreach (string path in TablesOf())
        {
            string file = Path.Combine(folder, Path.GetFileNameWithoutExtension(path) + StringTableSheet.ExtensionOf(separator));
            if (ExportTable(path, file, separator, rows) is { } why)
            {
                refused.Add(why);
            }
        }

        return refused.Count == 0 ? null : string.Join(" ", refused);
    }

    /// <summary>
    /// What reading spreadsheets would do, nothing written yet: each into the table its file is named
    /// as, <c>General.csv</c> into <c>General.strings</c>, else the one open; see
    /// <see cref="StringTableSheet.Plan"/>.
    /// </summary>
    public LocalizationImport ReadSheets(IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        List<SheetFile> read = [];
        IReadOnlyList<string> languages = _settings.Languages;
        foreach (string file in files)
        {
            string name = Path.GetFileName(file);
            string stem = Path.GetFileNameWithoutExtension(file);
            string? path = TablesOf().FirstOrDefault(table => string.Equals(Path.GetFileNameWithoutExtension(table), stem, StringComparison.OrdinalIgnoreCase)) ?? _openPath;
            if (path is null)
            {
                read.Add(new SheetFile(file, null, null, $"{name} names no table, and none is open to read it into"));
                continue;
            }

            if (Read(path) is not { Table: { } table })
            {
                read.Add(new SheetFile(file, path, null, $"{path} cannot be read, so {name} is not read into it"));
                continue;
            }

            try
            {
                read.Add(new SheetFile(file, path, StringTableSheet.Plan(table, StringTableSheet.Read(File.ReadAllText(file)), languages), null));
            }
            catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
            {
                read.Add(new SheetFile(file, path, null, $"{name} could not be read: {refused.Message}"));
            }
        }

        return new LocalizationImport(read);
    }

    /// <summary>Writes what reading spreadsheets changes into their tables: one step of the history, however many tables it is.</summary>
    public void Import(LocalizationImport import)
    {
        ArgumentNullException.ThrowIfNull(import);
        if (WhyNot is not null)
        {
            return;
        }

        List<LocalizationChange> changes = [];
        foreach (SheetFile file in import.Files)
        {
            if (file is not { Table: { } path, Plan: { Changes: true } plan } || Read(path) is not { Table: not null } read)
            {
                continue;
            }

            string after = plan.Table.ToJson();
            if (after != read.Text && changes.TrueForAll(change => change.Table != path))
            {
                changes.Add(new LocalizationChange(path, read.Text, after, $"Import {Path.GetFileName(file.File)}"));
            }
        }

        if (changes.Count == 1)
        {
            Changed?.Invoke(changes[0]);
        }
        else if (changes.Count > 1)
        {
            ChangedTogether?.Invoke(changes, $"Import {changes.Count} Spreadsheets");
        }
    }

    /// <summary>Writes a table as a spreadsheet; says why it could not, or null.</summary>
    private string? ExportTable(string path, string file, SheetSeparator separator, SheetRows rows)
    {
        if (Read(path) is not { Table: { } table })
        {
            return $"{path} cannot be read, so it is not exported.";
        }

        try
        {
            bool notes = _settings.Notes || table.Entries.Exists(entry => entry.Note is not null);
            StringTableSheet.Save(file, StringTableSheet.Write(table, _settings.Languages, separator, rows, notes));
            return null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return $"{Path.GetFileName(file)} could not be written: {refused.Message}";
        }
    }

    /// <summary>Sets what an entry with one text a language says in a language; nothing takes the text away.</summary>
    public void SetText(uint id, string language, string text) => EditTable($"Edit {language}", table =>
    {
        if (table.FindId(id) is not { Plural: null } entry)
        {
            return;
        }

        if (text.Length == 0)
        {
            entry.Texts.Remove(language);
        }
        else
        {
            entry.Texts[language] = text;
        }
    });

    /// <summary>Sets one plural form of an entry with a count in a language; nothing takes the form away.</summary>
    public void SetForm(uint id, string language, PluralCategory category, string text) => EditTable($"Edit {language}", table =>
    {
        if (table.FindId(id) is not { Plural: not null } entry)
        {
            return;
        }

        if (!entry.Forms.TryGetValue(language, out SortedDictionary<PluralCategory, string>? forms))
        {
            entry.Forms[language] = forms = [];
        }

        if (text.Length == 0)
        {
            forms.Remove(category);
            if (forms.Count == 0)
            {
                entry.Forms.Remove(language);
            }
        }
        else
        {
            forms[category] = text;
        }
    });

    /// <summary>
    /// Gives an entry plural forms, picked by <c>count</c>, each language's text its Other form; or
    /// takes them away, each language's Other form, or its first, its text.
    /// </summary>
    public void SetPlural(uint id, bool plural) => EditTable(plural ? "Make Plural" : "Make Plain", table =>
    {
        if (table.FindId(id) is not { } entry || (entry.Plural is not null) == plural)
        {
            return;
        }

        if (plural)
        {
            entry.Plural = StringTable.Count;
            foreach ((string language, string text) in entry.Texts)
            {
                entry.Forms[language] = new() { [PluralCategory.Other] = text };
            }

            entry.Texts.Clear();
            return;
        }

        entry.Plural = null;
        foreach ((string language, SortedDictionary<PluralCategory, string> forms) in entry.Forms)
        {
            string? text = forms.TryGetValue(PluralCategory.Other, out string? other) ? other : forms.Values.FirstOrDefault();
            if (text is not null)
            {
                entry.Texts[language] = text;
            }
        }

        entry.Forms.Clear();
    });

    /// <summary>Picks an entry's plural forms by another argument; why not where the name is none.</summary>
    public string? SetPluralArgument(uint id, string argument)
    {
        ArgumentNullException.ThrowIfNull(argument);
        if (!StringTable.IsKey(argument))
        {
            return "An argument's name is a letter or _, then letters, digits and _";
        }

        EditTable("Plural Argument", table =>
        {
            if (table.FindId(id) is { Plural: not null } entry)
            {
                entry.Plural = argument;
            }
        });
        return null;
    }

    /// <summary>Does or undoes an edit: its file written whole, or taken away where there was none, read again, and the world told.</summary>
    public void Apply(LocalizationChange change, bool forward)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (!HasGame)
        {
            return;
        }

        string? text = forward ? change.After : change.Before;
        string file = change.Table is null ? LocalizationSettings.FileIn(_home) : OnDisk(change.Table);
        try
        {
            if (text is null)
            {
                File.Delete(file);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, text);
            }
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{(change.Table ?? LocalizationSettings.PathName)} could not be written: {refused.Message}");
        }

        if (change.Table is null)
        {
            Load(text);
        }
        else
        {
            _read.Remove(change.Table);
            if (change.Table == _openPath)
            {
                OpenTable(change.Table);
            }
        }

        Tell();
    }

    // -----------------------------------------------------------------------------------------

    /// <summary>An edit of the settings: made on a copy, its file\'s text before and after, one entry in the history.</summary>
    private void EditSettings(string what, Action<LocalizationSettings> edit)
    {
        if (WhyNot is not null)
        {
            return;
        }

        string? before = File.Exists(LocalizationSettings.FileIn(_home)) ? _settings.ToJson() : null;
        LocalizationSettings edited = _settings.Copy();
        edit(edited);
        if (edited.WhyNot() is not null)
        {
            return;
        }

        string after = edited.ToJson();
        if (after != before)
        {
            Changed?.Invoke(new LocalizationChange(null, before, after, what));
        }
    }

    /// <summary>An edit of the open table: made on a copy read from its text, its text before and after, one entry in the history.</summary>
    private void EditTable(string what, Action<StringTable> edit)
    {
        if (_openPath is null || _table is null || _tableText is null)
        {
            return;
        }

        StringTable edited = StringTable.Parse(_tableText);
        edit(edited);
        string after = edited.ToJson();
        if (after != _tableText)
        {
            Changed?.Invoke(new LocalizationChange(_openPath, _tableText, after, $"{what} ({TableName})"));
        }
    }

    /// <summary>How many strings of a table the game's languages are missing, all told.</summary>
    private int MissingIn(StringTable table) =>
        _settings.Localized ? table.Entries.Sum(entry => _settings.Languages.Count(language => IsMissing(entry, language))) : 0;

    private void Load(string? text)
    {
        Problem = null;
        try
        {
            _settings = text is null ? new LocalizationSettings() : LocalizationSettings.Parse(text);
        }
        catch (FormatException refused)
        {
            _settings = new LocalizationSettings();
            Problem = $"{LocalizationSettings.PathName} could not be read, so it is left as it is and the game is not localized: {refused.Message}";
        }
    }

    private string? ReadSettings()
    {
        if (!HasGame)
        {
            return null;
        }

        string file = LocalizationSettings.FileIn(_home);
        try
        {
            return File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{LocalizationSettings.PathName} could not be read: {refused.Message}");
            return null;
        }
    }

    /// <summary>A table as last read, read now where it was not.</summary>
    private (string Text, StringTable? Table, string? Problem) Read(string path)
    {
        if (!_read.TryGetValue(path, out var read))
        {
            read = Parse(ReadText(path) ?? string.Empty);
            _read[path] = read;
        }

        return read;
    }

    private static (string Text, StringTable? Table, string? Problem) Parse(string text)
    {
        try
        {
            return (text, StringTable.Parse(text), null);
        }
        catch (FormatException refused)
        {
            return (text, null, refused.Message);
        }
    }

    private string? ReadText(string path)
    {
        try
        {
            string file = OnDisk(path);
            return File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{path} could not be read: {refused.Message}");
            return null;
        }
    }

    private string OnDisk(string path) => Path.Combine(_home, Assets, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The localized assets as they were told, written out: what tells one told apart from one changed.</summary>
    private static string Said(IReadOnlyList<(string Path, AssetGuid Id, LocalizedAsset Asset)> localized) =>
        string.Join('\n', localized.Select(each => $"{each.Path}\t{each.Id}\t{each.Asset.ToJson()}"));

    /// <summary>A copy of a table with its strings in <paramref name="language"/> as <paramref name="made"/> makes them: pseudo-localization's, or Pseudo RTL's.</summary>
    private static StringTable Pseudo(StringTable table, string language, Func<string, string> made)
    {
        StringTable copy = StringTable.Parse(table.ToJson());
        foreach (StringEntry entry in copy.Entries)
        {
            if (entry.Texts.TryGetValue(language, out string? text))
            {
                entry.Texts[language] = made(text);
            }

            if (entry.Forms.TryGetValue(language, out SortedDictionary<PluralCategory, string>? forms))
            {
                foreach (PluralCategory form in forms.Keys.ToArray())
                {
                    forms[form] = made(forms[form]);
                }
            }
        }

        return copy;
    }

    /// <summary>
    /// Tells the world the settings and every table that can be read, each with its identity. As a game
    /// starts playing it picks its language as its settings say, or plays in <see cref="PlayIn"/>, and
    /// keeps the one it is in as it plays; stopped, <see cref="PlayIn"/> or the default is shown, no
    /// player's choice kept.
    /// </summary>
    private void Tell()
    {
        LocalizationSettings told = _settings.Copy();
        List<(AssetGuid, StringTable)> tables = [];
        foreach (string path in TablesOf())
        {
            if (Read(path).Table is { } table && IdOf(path) is { Known: true } id)
            {
                tables.Add((id, table));
            }
        }

        IReadOnlyList<(string Path, AssetGuid Id, LocalizedAsset Asset)> localized = LocalizedOf();
        _localizedSaid = Said(localized);

        bool playing = _playing;
        bool starting = _starting;
        _starting = false;
        bool mirrored = PlayPseudoRightToLeft;
        bool pseudo = PlayPseudo || mirrored;
        Language? playIn = pseudo ? Default : PlayIn;
        if (pseudo && Default is { } written)
        {
            Func<string, string> made = mirrored ? StringTableSheet.PseudoRightToLeft : StringTableSheet.Pseudo;
            tables = [.. tables.Select(table => (table.Item1, Pseudo(table.Item2, written.Code, made)))];
        }

        _engine.Post(world =>
        {
            try
            {
                world.UseLocalized(localized);
                world.Localization.Use(told.WhyNot() is null ? told : new LocalizationSettings());
                world.Localization.PseudoRightToLeft = mirrored;
                world.Localization.UseTables(tables);
                if (starting && playIn is { } picked)
                {
                    world.Localization.Preview(picked);
                }
                else if (starting)
                {
                    world.Localization.Start();
                }
                else if ((!playing || pseudo) && world.Localization.Enabled)
                {
                    world.Localization.Preview(playIn ?? world.Localization.Default);
                }

                Heard(world);
            }
            catch (Exception refused) when (refused is ArgumentException or AbyssException or InvalidOperationException)
            {
                Log.Write(LogSeverity.Warning, Source, $"the world could not use the game's strings: {refused.Message}");
            }
        });
    }

    /// <summary>
    /// Keeps the language the world shows its strings in as <see cref="InUse"/>, now and as it
    /// changes, the game's own code switching it included. Engine thread.
    /// </summary>
    private void Heard(World world)
    {
        Localization localization = world.Localization;
        if (!ReferenceEquals(_heard, localization))
        {
            _heard = localization;
            localization.Changed += language => _inUse = language.Code;
        }

        _inUse = localization.Enabled ? localization.Language.Code : null;
    }

    /// <summary>The language <see cref="PlayIn"/> was last given, from the project's cache folder; null where none was, or it cannot be read.</summary>
    private string? ReadPlayIn()
    {
        if (!HasGame || TextureCache.MakeFolder(_home, out _) is not { } cache)
        {
            return null;
        }

        string file = Path.Combine(cache, PlayInFile);
        try
        {
            if (!File.Exists(file))
            {
                return null;
            }

            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(file));
            return read.RootElement is { ValueKind: JsonValueKind.Object } root
                && root.TryGetProperty("language", out JsonElement code)
                && code.ValueKind == JsonValueKind.String
                ? code.GetString()
                : null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{PlayInFile} could not be read, so the game plays in its own choice: {refused.Message}");
            return null;
        }
    }

    /// <summary>Keeps <see cref="PlayIn"/> in the project's cache folder, none written for the game's own choice.</summary>
    private void WritePlayIn()
    {
        if (!HasGame || TextureCache.MakeFolder(_home, out _) is not { } cache)
        {
            return;
        }

        string file = Path.Combine(cache, PlayInFile);
        try
        {
            if (_playIn is null)
            {
                File.Delete(file);
                return;
            }

            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteString("language", _playIn);
                writer.WriteEndObject();
            }

            File.WriteAllBytes(file, stream.ToArray());
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{PlayInFile} could not be written, so the next start plays in the game's own choice: {refused.Message}");
        }
    }
}
