using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What separates a spreadsheet's cells.</summary>
public enum SheetSeparator
{
    /// <summary>A comma, as Google Sheets and Excel in English read a <c>.csv</c>.</summary>
    Comma,

    /// <summary>A semicolon, as Excel set to most of Europe's languages reads a <c>.csv</c>.</summary>
    Semicolon,

    /// <summary>A tab, a <c>.tsv</c>.</summary>
    Tab,
}

/// <summary>Which of a table's entries a spreadsheet has.</summary>
public enum SheetRows
{
    /// <summary>Every entry.</summary>
    All,

    /// <summary>The entries a language of the game is missing a text of: what is new to translate.</summary>
    Missing,
}

/// <summary>
/// What reading a spreadsheet into a string table would do: the table as it would be, and what
/// changed, what was left out and why; nothing is written until it is applied.
/// </summary>
/// <param name="Table">The table with the sheet's texts and notes in it.</param>
/// <param name="Texts">How many texts it sets, each language's by its code.</param>
/// <param name="Notes">How many notes it sets.</param>
/// <param name="Unmatched">The rows matching no entry, by their key or identity, each once.</param>
/// <param name="Unknown">The columns naming a language the game does not have, by their codes.</param>
public sealed record SheetImport(StringTable Table, IReadOnlyDictionary<string, int> Texts, int Notes, IReadOnlyList<string> Unmatched, IReadOnlyList<string> Unknown)
{
    /// <summary>Whether it changes anything.</summary>
    public bool Changes => Texts.Count > 0 || Notes > 0;
}

/// <summary>
/// A string table as a spreadsheet for translators, and one read back into it: what Window >
/// Localization's Export and Import do.
/// </summary>
/// <remarks>
/// <para>
/// <b>A row an entry, a column a language</b>, as the Localization window's sheet: <c>Id</c>,
/// <c>Key</c>, <c>Form</c>, the <c>Note</c> where notes are kept, then each language by its code. A
/// string with a count has a row for each plural form any of the game's languages takes, its
/// <c>Form</c> the form's name, <c>one</c>; a language that does not take it has the cell empty.
/// </para>
/// <para>
/// <b>Written as Excel reads it</b>: UTF-8 with its byte-order mark, lines ended as RFC 4180 ends
/// them, a cell quoted where it holds the separator, a quote or a line. Read back whatever separated
/// it - a comma, a semicolon or a tab, told from its first line - and a row is matched by its
/// identity, else its key; a cell with words sets the text, and an empty one leaves it as it is.
/// </para>
/// </remarks>
public static class StringTableSheet
{
    private const string IdColumn = "Id";
    private const string KeyColumn = "Key";
    private const string FormColumn = "Form";
    private const string NoteColumn = "Note";

    /// <summary>What a spreadsheet separated by <paramref name="separator"/> is called: <c>.csv</c>, or <c>.tsv</c> for tabs.</summary>
    public static string ExtensionOf(SheetSeparator separator) => separator == SheetSeparator.Tab ? ".tsv" : ".csv";

    /// <summary>A table as a spreadsheet's words: its header, then a row an entry, or a form of one.</summary>
    /// <param name="table">The table.</param>
    /// <param name="languages">The game's languages, a column each, in their order.</param>
    /// <param name="separator">What separates its cells.</param>
    /// <param name="rows">Every entry, or those a language is missing a text of.</param>
    /// <param name="notes">Whether it has a column of notes.</param>
    public static string Write(StringTable table, IReadOnlyList<string> languages, SheetSeparator separator, SheetRows rows, bool notes)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(languages);

        char split = Separating(separator);
        var text = new StringBuilder();
        void Line(IEnumerable<string> cells)
        {
            text.Append(string.Join(split, cells.Select(cell => Quoted(cell, split)))).Append("\r\n");
        }

        Line([IdColumn, KeyColumn, FormColumn, .. notes ? [NoteColumn] : Array.Empty<string>(), .. languages]);
        IReadOnlyList<PluralCategory> forms = [.. languages.Select(Language.Of).SelectMany(language => language.Plurals).Distinct().Order()];
        foreach (StringEntry entry in table.Entries)
        {
            if (rows == SheetRows.Missing && !languages.Any(language => LocalizationViewModel.IsMissing(entry, language)))
            {
                continue;
            }

            string id = entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string[] told = notes ? [entry.Note ?? string.Empty] : [];
            if (entry.Plural is null)
            {
                Line([id, entry.Key, string.Empty, .. told, .. languages.Select(language => entry.Texts.GetValueOrDefault(language) ?? string.Empty)]);
                continue;
            }

            foreach (PluralCategory form in forms)
            {
                Line([
                    id,
                    entry.Key,
                    FormName(form),
                    .. form == forms[0] ? told : notes ? [string.Empty] : Array.Empty<string>(),
                    .. languages.Select(language => entry.Forms.TryGetValue(language, out SortedDictionary<PluralCategory, string>? held) && held.TryGetValue(form, out string? said) ? said : string.Empty),
                ]);
            }
        }

        return text.ToString();
    }

    /// <summary>Writes a spreadsheet's words to <paramref name="file"/>, with the mark Excel reads UTF-8 by.</summary>
    /// <exception cref="IOException">It cannot be written.</exception>
    public static void Save(string file, string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        ArgumentNullException.ThrowIfNull(text);
        File.WriteAllText(file, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    /// <summary>
    /// A spreadsheet's rows, each its cells, separated by a comma, a semicolon or a tab, whichever its
    /// first line has most of outside quotes: a quoted cell may hold the separator, a doubled quote
    /// and lines; the byte-order mark and a last empty line are left out.
    /// </summary>
    public static IReadOnlyList<string[]> Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        text = text.TrimStart('﻿');
        char split = Told(text);
        List<string[]> rows = [];
        List<string> cells = [];
        var cell = new StringBuilder();
        bool quoted = false;
        for (int at = 0; at < text.Length; at++)
        {
            char c = text[at];
            if (quoted)
            {
                if (c == '"' && at + 1 < text.Length && text[at + 1] == '"')
                {
                    cell.Append('"');
                    at++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else if (c != '\r' || at + 1 >= text.Length || text[at + 1] != '\n')
                {
                    cell.Append(c);
                }

                continue;
            }

            if (c == '"' && cell.Length == 0)
            {
                quoted = true;
            }
            else if (c == split)
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && at + 1 < text.Length && text[at + 1] == '\n')
                {
                    at++;
                }

                cells.Add(cell.ToString());
                cell.Clear();
                rows.Add([.. cells]);
                cells.Clear();
            }
            else
            {
                cell.Append(c);
            }
        }

        if (cell.Length > 0 || cells.Count > 0)
        {
            cells.Add(cell.ToString());
            rows.Add([.. cells]);
        }

        return rows;
    }

    /// <summary>
    /// What reading a spreadsheet's rows into <paramref name="table"/> would do: each row matched by
    /// its <c>Id</c>, else its <c>Key</c>; each cell of a language the game has with words in it its
    /// text, an empty one left as it is; the notes as the texts, where it has them. No entry is made
    /// or taken away.
    /// </summary>
    /// <exception cref="FormatException">It has no rows, or neither an Id nor a Key column.</exception>
    public static SheetImport Plan(StringTable table, IReadOnlyList<string[]> rows, IReadOnlyList<string> languages)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(languages);

        if (rows.Count == 0)
        {
            throw new FormatException("it is empty");
        }

        string[] header = rows[0];
        int Column(string name) => Array.FindIndex(header, head => string.Equals(head.Trim(), name, StringComparison.OrdinalIgnoreCase));
        int idAt = Column(IdColumn);
        int keyAt = Column(KeyColumn);
        int formAt = Column(FormColumn);
        int noteAt = Column(NoteColumn);
        if (idAt < 0 && keyAt < 0)
        {
            throw new FormatException("it has neither an Id nor a Key column to find each entry by");
        }

        // Each column a language of the game's heads, by its code; one naming another language is said.
        var columns = new List<(int At, string Language)>();
        var unknown = new List<string>();
        for (int at = 0; at < header.Length; at++)
        {
            if (at == idAt || at == keyAt || at == formAt || at == noteAt || Language.Canonical(header[at].Trim()) is not { } code)
            {
                continue;
            }

            if (languages.FirstOrDefault(language => string.Equals(language, code, StringComparison.OrdinalIgnoreCase)) is { } known)
            {
                columns.Add((at, known));
            }
            else
            {
                unknown.Add(code);
            }
        }

        StringTable edited = StringTable.Parse(table.ToJson());
        var texts = new Dictionary<string, int>(StringComparer.Ordinal);
        var unmatched = new List<string>();
        int notes = 0;
        string Cell(string[] row, int at) => at >= 0 && at < row.Length ? row[at] : string.Empty;
        foreach (string[] row in rows.Skip(1))
        {
            if (row.All(cell => cell.Length == 0))
            {
                continue;
            }

            string key = Cell(row, keyAt).Trim();
            StringEntry? entry = uint.TryParse(Cell(row, idAt).Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out uint id) && edited.FindId(id) is { } byId
                ? byId
                : key.Length > 0 ? edited.Find(key) : null;
            string form = Cell(row, formAt).Trim();
            PluralCategory? category = form.Length == 0 ? null : Enum.TryParse(form, ignoreCase: true, out PluralCategory parsed) ? parsed : null;
            if (entry is null || (entry.Plural is null) != (form.Length == 0) || (form.Length > 0 && category is null))
            {
                string named = key.Length > 0 ? key : Cell(row, idAt).Trim();
                named = form.Length > 0 && entry is not null ? $"{named} ({form})" : named;
                if (!unmatched.Contains(named))
                {
                    unmatched.Add(named);
                }

                continue;
            }

            if (noteAt >= 0 && Cell(row, noteAt) is { Length: > 0 } note && note != entry.Note)
            {
                entry.Note = note;
                notes++;
            }

            foreach ((int at, string language) in columns)
            {
                string text = Cell(row, at);
                if (text.Length == 0)
                {
                    continue;
                }

                if (category is { } plural)
                {
                    if (!Language.Of(language).Plurals.Contains(plural))
                    {
                        continue;
                    }

                    if (!entry.Forms.TryGetValue(language, out SortedDictionary<PluralCategory, string>? held))
                    {
                        entry.Forms[language] = held = [];
                    }

                    if (held.GetValueOrDefault(plural) == text)
                    {
                        continue;
                    }

                    held[plural] = text;
                }
                else
                {
                    if (entry.Texts.GetValueOrDefault(language) == text)
                    {
                        continue;
                    }

                    entry.Texts[language] = text;
                }

                texts[language] = texts.GetValueOrDefault(language) + 1;
            }
        }

        return new SheetImport(edited, texts, notes, unmatched, unknown);
    }

    /// <summary>
    /// A string as Pseudo RTL shows it: read right to left, as a language written so is, its letters
    /// mirrored, so a text that is not localized stands out, still reading left to right, and one that
    /// is shows where a right-to-left language's would go. Its text marked so: a right-to-left mark,
    /// then an override of its letters' direction, ended round each argument's place, <c>{count}</c>,
    /// so a number filled in reads as it is, and after it.
    /// </summary>
    public static string PseudoRightToLeft(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Written as numbers: they mark the game's text, which the editor never draws.
        const char Mark = (char)0x200F;
        const char Override = (char)0x202E;
        const char End = (char)0x202C;
        var said = new StringBuilder(text.Length + 8);
        said.Append(Mark).Append(Override);
        int depth = 0;
        for (int at = 0; at < text.Length; at++)
        {
            char c = text[at];
            if (depth == 0 && (c == '{' || c == '}') && at + 1 < text.Length && text[at + 1] == c)
            {
                said.Append(c).Append(c);
                at++;
                continue;
            }

            if (c == '{')
            {
                if (depth == 0)
                {
                    said.Append(End);
                }

                said.Append(c);
                depth++;
            }
            else if (c == '}' && depth > 0)
            {
                depth--;
                said.Append(c);
                if (depth == 0)
                {
                    said.Append(Override);
                }
            }
            else
            {
                said.Append(c);
            }
        }

        return said.Append(End).ToString();
    }

    /// <summary>
    /// A string as pseudo-localization shows it: its letters accented, a third as long again in
    /// dots, in brackets - <c>Settings</c> as <c>[Šéţţîñĝš···]</c> - so a string not localized stands out
    /// plain, one cut short loses its last bracket, and a layout is tried with the longer words most
    /// languages need. An argument, <c>{count}</c>, is kept as it is.
    /// </summary>
    public static string Pseudo(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var said = new StringBuilder(text.Length + 8);
        said.Append('[');
        int letters = 0;
        int depth = 0;
        foreach (char c in text)
        {
            if (c == '{')
            {
                depth++;
            }
            else if (c == '}' && depth > 0)
            {
                depth--;
                said.Append(c);
                continue;
            }

            if (depth > 0)
            {
                said.Append(c);
                continue;
            }

            int mapped = Plain.IndexOf(c, StringComparison.Ordinal);
            said.Append(mapped >= 0 ? Accented[mapped] : c);
            letters += char.IsLetterOrDigit(c) ? 1 : 0;
        }

        return said.Append('·', Math.Max(1, (letters + 2) / 3)).Append(']').ToString();
    }

    /// <summary>The letters pseudo-localization accents, each with its accented one at the same place in <see cref="Accented"/>: Latin-1 and Latin Extended-A alone, which most fonts have.</summary>
    private const string Plain = "acdeghijklnorstuwyzACDEGHIJKLNORSTUWYZ";

    private const string Accented = "åçďéĝĥîĵķļñöŕšţûŵýžÅÇĎÉĜĤÎĴĶĻÑÖŔŠŢÛŴÝŽ";

    private static string FormName(PluralCategory form) => form.ToString().ToLowerInvariant();

    private static char Separating(SheetSeparator separator) => separator switch
    {
        SheetSeparator.Semicolon => ';',
        SheetSeparator.Tab => '\t',
        _ => ',',
    };

    /// <summary>A cell as a spreadsheet holds it: quoted, its quotes doubled, where it holds the separator, a quote, a line or a space at an end.</summary>
    private static string Quoted(string cell, char split) =>
        cell.Contains(split) || cell.Contains('"') || cell.Contains('\n') || cell.Contains('\r') || (cell.Length > 0 && (char.IsWhiteSpace(cell[0]) || char.IsWhiteSpace(cell[^1])))
            ? $"\"{cell.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : cell;

    /// <summary>What separates a spreadsheet's cells: whichever of a tab, a semicolon and a comma its first line has most of outside quotes, a comma for none.</summary>
    private static char Told(string text)
    {
        int tabs = 0;
        int semicolons = 0;
        int commas = 0;
        bool quoted = false;
        foreach (char c in text)
        {
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && c is '\r' or '\n')
            {
                break;
            }
            else if (!quoted)
            {
                tabs += c == '\t' ? 1 : 0;
                semicolons += c == ';' ? 1 : 0;
                commas += c == ',' ? 1 : 0;
            }
        }

        return tabs > semicolons && tabs > commas ? '\t' : semicolons > commas ? ';' : ',';
    }
}

/// <summary>A spreadsheet read for import: the table it goes into and what it would do there, or why it cannot be read.</summary>
/// <param name="File">The spreadsheet.</param>
/// <param name="Table">The table it goes into, by its path under the assets; null for none.</param>
/// <param name="Plan">What it would do there; null where it cannot be read.</param>
/// <param name="Problem">Why it cannot be read, or null.</param>
public sealed record SheetFile(string File, string? Table, SheetImport? Plan, string? Problem);

/// <summary>Spreadsheets read for import, nothing written yet: what each would do, said line by line before it is applied.</summary>
/// <param name="Files">Each spreadsheet read.</param>
public sealed record LocalizationImport(IReadOnlyList<SheetFile> Files)
{
    /// <summary>Whether applying it changes anything.</summary>
    public bool Changes => Files.Any(file => file.Plan is { Changes: true });

    /// <summary>What it would do, a line each, and whether the line is a warning: what changes in each table, then what is left out, and why.</summary>
    public IReadOnlyList<(string Text, bool Warning)> Said
    {
        get
        {
            List<(string, bool)> said = [];
            foreach (SheetFile file in Files)
            {
                string name = Path.GetFileName(file.File);
                if (file.Problem is { } problem)
                {
                    said.Add((problem, true));
                    continue;
                }

                SheetImport plan = file.Plan!;
                string into = Path.GetFileNameWithoutExtension(file.Table!);
                List<string> parts = [];
                if (plan.Texts.Count > 0)
                {
                    int texts = plan.Texts.Values.Sum();
                    parts.Add($"{texts} {(texts == 1 ? "text" : "texts")} changed, in {string.Join(", ", plan.Texts.Keys.Order(StringComparer.Ordinal))}");
                }

                if (plan.Notes > 0)
                {
                    parts.Add($"{plan.Notes} {(plan.Notes == 1 ? "note" : "notes")} changed");
                }

                said.Add(($"{name} into {into}: {(parts.Count == 0 ? "nothing to change" : string.Join("; ", parts))}", false));
                if (plan.Unmatched.Count > 0)
                {
                    said.Add(($"{plan.Unmatched.Count} {(plan.Unmatched.Count == 1 ? "row matches" : "rows match")} no entry of {into}, so {(plan.Unmatched.Count == 1 ? "it is" : "they are")} left out: {string.Join(", ", plan.Unmatched)}", true));
                }

                foreach (string language in plan.Unknown)
                {
                    said.Add(($"Column {language} is not one of the game's languages, so it is left out", true));
                }
            }

            return said;
        }
    }
}
