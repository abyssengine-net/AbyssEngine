using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// Window ▸ Localization: the game's string tables down the left, and the one open on the right as
/// a sheet, an entry a row and a language a column, a string with a count a row for each plural form
/// under it. What a language is missing is marked; a cell is typed into where it is, and kept as it is
/// let go of.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The Localization window, as Dear ImGui knows it.</summary>
    internal const string LocalizationPanel = "Localization";

    /// <summary>The layout file's line for the Localization window while it is open.</summary>
    private const string LocalizationOpenKey = "LocalizationOpen";

    /// <summary>How wide the list of tables is, in logical pixels.</summary>
    private const float LocalizationTablesWidth = 180f;

    /// <summary>How wide an entry's name column starts, in logical pixels.</summary>
    private const float LocalizationKeyWidth = 170f;

    /// <summary>The least a language's column is, in logical pixels, before the sheet scrolls sideways.</summary>
    private const float LocalizationCellWidth = 220f;

    /// <summary>The most a cell holds, in bytes of UTF-8.</summary>
    private const uint LocalizationTextLimit = 16384;

    /// <summary>What a cell a language is missing is tinted with.</summary>
    private static readonly Vector4 LocalizationMissingColor = new(0.898f, 0.710f, 0.227f, 0.16f);

    /// <summary>What a form a language has none of is tinted with.</summary>
    private static readonly Vector4 LocalizationNoFormColor = new(1f, 1f, 1f, 0.03f);

    /// <summary>Where each item of the window was drawn on the last frame, by what it is: for the tests.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _localizationPlaces = new(StringComparer.Ordinal);

    /// <summary>What the search box holds.</summary>
    private string _localizationSearch = string.Empty;

    /// <summary>The entry picked in the sheet, by its identity.</summary>
    private uint? _localizationPicked;

    /// <summary>The entry being renamed, by its identity, and its name as typed so far.</summary>
    private (uint Id, string Name)? _localizationRenaming;

    /// <summary>A cell being typed into, by its widget, and what it holds so far, given to the table as it is let go of.</summary>
    private (uint Id, string Text)? _localizationDraft;

    /// <summary>Why the last rename was refused, said until another is begun.</summary>
    private string? _localizationRefused;

    /// <summary>How wide the Note column starts, in logical pixels.</summary>
    private const float LocalizationNoteWidth = 200f;

    /// <summary>The spreadsheet Export was told to write, from the dialog's thread, taken on the next frame.</summary>
    private string? _chosenSheet;

    /// <summary>The folder Export was told to write every table into, from the dialog's thread, taken on the next frame.</summary>
    private string? _chosenSheetFolder;

    /// <summary>The spreadsheets Import was given, from the dialog's thread, taken on the next frame.</summary>
    private string[]? _chosenSheets;

    /// <summary>What importing the spreadsheets given would do, shown until it is applied or canceled.</summary>
    private LocalizationImport? _localizationImport;

    /// <summary>What the last export or import said: what it wrote, or why it could not.</summary>
    private (string Text, bool Warning)? _localizationSaid;

    /// <summary>What separates the cells of a spreadsheet exported, kept with the layout: this computer's.</summary>
    internal SheetSeparator SheetSeparator { get; set; }

    /// <summary>Which entries a spreadsheet exported has, kept with the layout: this computer's.</summary>
    internal SheetRows SheetRows { get; set; }

    /// <summary>
    /// Where an item of the window was drawn on the last frame: <c>new-table</c>, <c>add-entry</c>,
    /// <c>search</c>, <c>localize</c>, <c>table:Menu</c>, <c>key:Play</c>, <c>cell:Play:ru</c>,
    /// <c>cell:Coins:ru:few</c>.
    /// </summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfLocalizationItem(string key) =>
        _localizationPlaces.TryGetValue(key, out (Vector2 Min, Vector2 Max) place) ? place : null;

    private void LocalizationPlace(string key) => _localizationPlaces[key] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    private void DrawLocalization()
    {
        _localizationPlaces.Clear();
        if (!IsOpen(LocalizationPanel))
        {
            return;
        }

        if (_logsDock != 0)
        {
            ImGui.SetNextWindowDockID(_logsDock, ImGuiCond.FirstUseEver);
        }

        if (!BeginPanel(LocalizationPanel))
        {
            ImGui.End();
            return;
        }

        LocalizationViewModel localization = _editor.Localization;
        if (!localization.HasGame)
        {
            Dim("No game is open.");
        }
        else if (!localization.Enabled)
        {
            Dim("The game is not localized.");
            if (Buttons.Text($"{Icons.Translate}  Localize This Game"))
            {
                localization.SetEnabled(true);
            }

            LocalizationPlace("localize");
        }
        else
        {
            if (ImGui.BeginChild("localization-tables", new Vector2(LocalizationTablesWidth, 0f)))
            {
                DrawLocalizationTables(localization);
            }

            ImGui.EndChild();
            ImGui.SameLine();
            if (ImGui.BeginChild("localization-sheet", Vector2.Zero))
            {
                DrawLocalizationSheet(localization);
            }

            ImGui.EndChild();
        }

        ImGui.End();
    }

    /// <summary>The project's tables, each with how many strings its languages are missing, and New Table.</summary>
    private void DrawLocalizationTables(LocalizationViewModel localization)
    {
        IReadOnlyList<StringTableRow> tables = localization.Tables;
        if (localization.OpenPath is null && tables.Count > 0)
        {
            localization.OpenTable(tables[0].Path);
        }

        ImGui.AlignTextToFramePadding();
        Dim("Tables");
        ImGui.SameLine(ImGui.GetContentRegionAvail().X - ImGui.GetFrameHeight() + ImGui.GetCursorPosX());
        if (Buttons.Icon("localization-new-table", Icons.Plus, new Vector2(ImGui.GetFrameHeight())))
        {
            localization.NewTable();
        }

        LocalizationPlace("new-table");
        Tooltips.ForItem("New String Table");

        foreach (StringTableRow table in tables)
        {
            string marked = table.Problem is not null ? $"  {Icons.Warning}" : table.Missing > 0 ? $"  ({table.Missing})" : string.Empty;
            if (Buttons.PaneRow($"{table.Name}{marked}##{table.Path}", table.Path == localization.OpenPath))
            {
                localization.OpenTable(table.Path);
                _localizationPicked = null;
                _localizationRenaming = null;
            }

            LocalizationPlace($"table:{table.Name}");
            Tooltips.ForItem(table.Problem is { } problem ? $"{table.Path}: {problem}" : table.Missing > 0 ? $"{table.Path}: {table.Missing} missing" : table.Path);
        }
    }

    /// <summary>The open table as a sheet: search and Add Entry over it, an entry a row and a language a column.</summary>
    private void DrawLocalizationSheet(LocalizationViewModel localization)
    {
        if (localization.OpenPath is null)
        {
            Dim("No string tables yet.");
            if (Buttons.Text($"{Icons.Plus}  New String Table"))
            {
                localization.NewTable();
            }

            LocalizationPlace("new-table");
            return;
        }

        if (localization.Table is not { } table)
        {
            Dim($"{localization.OpenPath} cannot be read: {localization.TableProblem}");
            return;
        }

        TakeSheets(localization);
        ImGuiStylePtr style = ImGui.GetStyle();
        float Wide(string label) => ImGui.CalcTextSize(label).X + (style.FramePadding.X * 2f);
        string exportLabel = $"Export  {Icons.CaretDown}";
        string importLabel = "Import...";
        string addLabel = $"{Icons.Plus}  Entry";
        float buttons = Wide(exportLabel) + Wide(importLabel) + Wide(addLabel) + (style.ItemSpacing.X * 3f);
        ImGui.SetNextItemWidth(MathF.Max(80f, ImGui.GetContentRegionAvail().X - buttons));
        ImGui.InputTextWithHint("##localization-search", $"{Icons.MagnifyingGlass}  Search keys and text", ref _localizationSearch, 256);
        LocalizationPlace("search");

        ImGui.SameLine();
        ImGui.BeginDisabled(Files.Busy);
        if (Buttons.Text(exportLabel))
        {
            ImGui.OpenPopup("##localization-export");
        }

        LocalizationPlace("export");
        Tooltips.ForItem("Write the table as a spreadsheet for translators, a column a language");
        ImGui.SameLine();
        if (Buttons.Text(importLabel))
        {
            Files.AskForSheets(SheetsChosen);
        }

        LocalizationPlace("import");
        Tooltips.ForItem("Read spreadsheets back into their tables: what they change is shown before it is");
        ImGui.EndDisabled();
        DrawLocalizationExport(localization);
        DrawLocalizationImport(localization);

        ImGui.SameLine();
        if (Buttons.Text(addLabel) && localization.AddEntry() is { } added)
        {
            _localizationPicked = added.Id;
            _localizationRenaming = (added.Id, added.Key);
            _localizationSearch = string.Empty;
        }

        LocalizationPlace("add-entry");
        if (_localizationRefused is { } refused)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(refused);
            ImGui.PopStyleColor();
        }

        if (_localizationSaid is { } said)
        {
            if (said.Warning)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
                SaidWrapped(said.Text);
                ImGui.PopStyleColor();
            }
            else
            {
                Dim(said.Text);
            }
        }

        IReadOnlyList<Language> languages = localization.Languages;
        IReadOnlyList<PluralCategory> forms = [.. languages.SelectMany(language => language.Plurals).Distinct().Order()];
        ImGuiTableFlags flags = ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX | ImGuiTableFlags.Resizable | ImGuiTableFlags.SizingFixedFit;
        // The languages share what room there is (no width given: the window's, never scrolled),
        // each at least as wide as a cell is typed in, and the sheet scrolls sideways once they are
        // wider than the window.
        bool notes = localization.Notes;
        int before = notes ? 2 : 1;
        float needed = LocalizationKeyWidth + (notes ? LocalizationNoteWidth : 0f) + (languages.Count * LocalizationCellWidth);
        float inner = ImGui.GetContentRegionAvail().X >= needed ? 0f : needed;
        if (!ImGui.BeginTable("localization-grid", before + languages.Count, flags, Vector2.Zero, inner))
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(1, 1);
        ImGui.TableSetupColumn("Key", ImGuiTableColumnFlags.WidthFixed, LocalizationKeyWidth);
        if (notes)
        {
            ImGui.TableSetupColumn("Note", ImGuiTableColumnFlags.WidthFixed, LocalizationNoteWidth);
        }

        Language? first = localization.Default;
        foreach (Language language in languages)
        {
            string head = language == first ? $"{language.EnglishName} ({language.Code}), default" : $"{language.EnglishName} ({language.Code})";
            ImGui.TableSetupColumn(head, ImGuiTableColumnFlags.WidthStretch, 1f);
        }

        ImGui.TableHeadersRow();
        foreach (StringEntry entry in localization.Shown(_localizationSearch))
        {
            ImGui.PushID((int)entry.Id);
            DrawLocalizationEntry(localization, entry, languages, forms, before);
            ImGui.PopID();
        }

        ImGui.EndTable();

        bool typing = ImGui.GetIO().WantTextInput;
        if (_localizationPicked is { } picked && !typing && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && ImGui.IsKeyPressed(ImGuiKey.Delete, false))
        {
            localization.Remove(picked);
            _localizationPicked = null;
        }
    }

    /// <summary>One entry: its name and a text a language, or for a string with a count, its name then a row a form.</summary>
    private void DrawLocalizationEntry(LocalizationViewModel localization, StringEntry entry, IReadOnlyList<Language> languages, IReadOnlyList<PluralCategory> forms, int before)
    {
        ImGui.TableNextRow();
        ImGui.TableSetColumnIndex(0);
        DrawLocalizationKey(localization, entry);

        // Its note for translators, where notes are shown: on its first row, a string with a count's too.
        if (before > 1)
        {
            ImGui.TableSetColumnIndex(1);
            string note = entry.Note ?? string.Empty;
            uint id = ImGui.GetID("##note");
            string typed = _localizationDraft is { } draft && draft.Id == id ? draft.Text : note;
            ImGui.SetNextItemWidth(-1f);
            bool covered = ShownText.BeginBox("##note", typed);
            bool edited = ImGui.InputText("##note", ref typed, LocalizationTextLimit);
            ShownText.EndBox(covered, typed);
            if (edited || ImGui.IsItemActivated())
            {
                _localizationDraft = (id, typed);
            }

            if (ImGui.IsItemDeactivatedAfterEdit() && _localizationDraft is { } finished && finished.Id == id)
            {
                localization.SetNote(entry.Id, finished.Text);
            }

            if (!ImGui.IsItemActive() && _localizationDraft is { } left && left.Id == id)
            {
                _localizationDraft = null;
            }

            LocalizationPlace($"note:{entry.Key}");
        }

        if (entry.Plural is null)
        {
            for (int at = 0; at < languages.Count; at++)
            {
                ImGui.TableSetColumnIndex(at + before);
                string code = languages[at].Code;
                string text = entry.Texts.GetValueOrDefault(code) ?? string.Empty;
                if (text.Length == 0)
                {
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, ImGui.GetColorU32(LocalizationMissingColor));
                }

                if (DrawLocalizationCell($"##{code}", text, languages[at].RightToLeft) is { } typed)
                {
                    localization.SetText(entry.Id, code, typed);
                }

                LocalizationPlace($"cell:{entry.Key}:{code}");
            }

            return;
        }

        for (int at = 0; at < languages.Count; at++)
        {
            ImGui.TableSetColumnIndex(at + before);
            if (LocalizationViewModel.IsMissing(entry, languages[at].Code))
            {
                ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, ImGui.GetColorU32(LocalizationMissingColor));
            }
        }

        foreach (PluralCategory category in forms)
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.Indent();
            ImGui.AlignTextToFramePadding();
            Dim(category.ToString().ToLowerInvariant());
            ImGui.Unindent();
            string form = category.ToString().ToLowerInvariant();
            for (int at = 0; at < languages.Count; at++)
            {
                ImGui.TableSetColumnIndex(at + before);
                Language language = languages[at];
                if (!language.Plurals.Contains(category))
                {
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, ImGui.GetColorU32(LocalizationNoFormColor));
                    continue;
                }

                string text = entry.Forms.TryGetValue(language.Code, out SortedDictionary<PluralCategory, string>? held) && held.TryGetValue(category, out string? said) ? said : string.Empty;
                if (text.Length == 0)
                {
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg, ImGui.GetColorU32(LocalizationMissingColor));
                }

                if (DrawLocalizationCell($"##{language.Code}:{form}", text, language.RightToLeft) is { } typed)
                {
                    localization.SetForm(entry.Id, language.Code, category, typed);
                }

                LocalizationPlace($"cell:{entry.Key}:{language.Code}:{form}");
            }
        }
    }

    /// <summary>An entry's name: picked on a click, renamed on a double click, and its menu on a right click.</summary>
    private void DrawLocalizationKey(LocalizationViewModel localization, StringEntry entry)
    {
        if (_localizationRenaming is { } renaming && renaming.Id == entry.Id)
        {
            string name = renaming.Name;
            ImGui.SetNextItemWidth(-1f);
            if (ImGui.IsWindowAppearing() || !ImGui.IsAnyItemActive())
            {
                ImGui.SetKeyboardFocusHere();
            }

            bool done = ImGui.InputText("##rename", ref name, 128, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
            _localizationRenaming = (entry.Id, name);
            LocalizationPlace($"key:{entry.Key}");
            if (done || ImGui.IsItemDeactivated())
            {
                if (!ImGui.IsKeyPressed(ImGuiKey.Escape))
                {
                    _localizationRefused = localization.Rename(entry.Id, name);
                }

                _localizationRenaming = null;
            }

            return;
        }

        string shown = entry.Plural is null ? entry.Key : $"{entry.Key}  ({entry.Plural})";

        // Level with the text of the cells beside it.
        ImGui.AlignTextToFramePadding();
        if (Buttons.Selectable($"{shown}##key", _localizationPicked == entry.Id, ImGuiSelectableFlags.AllowDoubleClick))
        {
            _localizationPicked = entry.Id;
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                _localizationRenaming = (entry.Id, entry.Key);
                _localizationRefused = null;
            }
        }

        LocalizationPlace($"key:{entry.Key}");
        Tooltips.ForItem(localization.CodeOf(entry));
        if (ImGui.BeginPopupContextItem("##entry-menu"))
        {
            _localizationPicked = entry.Id;
            if (Buttons.MenuItem($"{Icons.PencilSimple}  Rename"))
            {
                _localizationRenaming = (entry.Id, entry.Key);
                _localizationRefused = null;
            }

            if (Buttons.MenuItem($"{Icons.Copy}  Copy Code"))
            {
                ImGui.SetClipboardText(localization.CodeOf(entry));
            }

            if (Buttons.MenuItem(entry.Plural is null ? $"{Icons.ListNumbers}  Make Plural" : $"{Icons.TextT}  Make Plain"))
            {
                localization.SetPlural(entry.Id, entry.Plural is null);
            }

            if (Buttons.MenuItem($"{Icons.Trash}  Delete", "Delete"))
            {
                localization.Remove(entry.Id);
                _localizationPicked = null;
            }

            ImGui.EndPopup();
        }
    }

    /// <summary>
    /// Export's menu: what separates the cells, which entries go, each kept on this computer, then the
    /// open table to a file, or every table into a folder, each written once the dialog says where.
    /// </summary>
    private void DrawLocalizationExport(LocalizationViewModel localization)
    {
        if (!ImGui.BeginPopup("##localization-export"))
        {
            return;
        }

        float em = ImGui.GetFontSize();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Separator");
        ImGui.SameLine(em * 6f);
        string[] separators = ["Comma", "Semicolon", "Tab"];
        int separator = (int)SheetSeparator;
        ImGui.SetNextItemWidth(em * 9f);
        if (ImGui.Combo("##sheet-separator", ref separator, separators, separators.Length))
        {
            SheetSeparator = (SheetSeparator)separator;
            Layout.Changed();
        }

        LocalizationPlace("export-separator");
        Tooltips.ForItem("A comma for Google Sheets and Excel in English; a semicolon for Excel in most of Europe; a tab for a .tsv");
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Rows");
        ImGui.SameLine(em * 6f);
        string[] rows = ["All", "Missing a Translation"];
        int row = (int)SheetRows;
        ImGui.SetNextItemWidth(em * 9f);
        if (ImGui.Combo("##sheet-rows", ref row, rows, rows.Length))
        {
            SheetRows = (SheetRows)row;
            Layout.Changed();
        }

        LocalizationPlace("export-rows");
        ImGui.Separator();
        string file = $"{localization.TableName}{StringTableSheet.ExtensionOf(SheetSeparator)}";
        if (Buttons.MenuItem($"{file}..."))
        {
            Files.AskToSaveSheet(file, chosen => Volatile.Write(ref _chosenSheet, chosen));
        }

        LocalizationPlace("export-table");
        if (Buttons.MenuItem("All Tables to a Folder..."))
        {
            Files.AskForFolder(null, chosen => Volatile.Write(ref _chosenSheetFolder, chosen));
        }

        LocalizationPlace("export-all");
        ImGui.EndPopup();
    }

    /// <summary>What importing spreadsheets would do, a line each, warnings in amber, and Import or Cancel.</summary>
    private void DrawLocalizationImport(LocalizationViewModel localization)
    {
        if (_localizationImport is not { } import)
        {
            return;
        }

        if (!ImGui.IsPopupOpen("Import Spreadsheets"))
        {
            ImGui.OpenPopup("Import Spreadsheets");
        }

        bool open = true;
        ImGui.SetNextWindowSizeConstraints(new Vector2(ImGui.GetFontSize() * 24f, 0f), new Vector2(ImGui.GetFontSize() * 48f, float.MaxValue));
        if (!ImGui.BeginPopupModal("Import Spreadsheets", ref open, ImGuiWindowFlags.AlwaysAutoResize))
        {
            if (!open)
            {
                _localizationImport = null;
            }

            return;
        }

        foreach ((string text, bool warning) in import.Said)
        {
            if (warning)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
                SaidWrapped(text);
                ImGui.PopStyleColor();
            }
            else
            {
                SaidWrapped(text);
            }
        }

        ImGui.Spacing();
        ImGui.BeginDisabled(!import.Changes);
        if (Buttons.Text("Import"))
        {
            localization.Import(import);
            _localizationSaid = ($"Imported {string.Join(", ", import.Files.Where(file => file.Plan is { Changes: true }).Select(file => Path.GetFileName(file.File)))}", false);
            _localizationImport = null;
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndDisabled();
        LocalizationPlace("import-apply");
        ImGui.SameLine();
        if (Buttons.Text("Cancel") || !open)
        {
            _localizationImport = null;
            ImGui.CloseCurrentPopup();
        }

        LocalizationPlace("import-cancel");
        ImGui.EndPopup();
    }

    /// <summary>The spreadsheets Import's dialog answered with, from its thread: read on the next frame, and what they would do shown.</summary>
    internal void SheetsChosen(IReadOnlyList<string> files) => Volatile.Write(ref _chosenSheets, [.. files]);

    /// <summary>Takes what the dialogs answered since the last frame: a spreadsheet to write, a folder to write every table into, or spreadsheets to read.</summary>
    private void TakeSheets(LocalizationViewModel localization)
    {
        if (Interlocked.Exchange(ref _chosenSheet, null) is { } file)
        {
            _localizationSaid = localization.Export(file, SheetSeparator, SheetRows) is { } refused
                ? (refused, true)
                : ($"Exported {Path.GetFileName(file)}", false);
        }

        if (Interlocked.Exchange(ref _chosenSheetFolder, null) is { } folder)
        {
            _localizationSaid = localization.ExportAll(folder, SheetSeparator, SheetRows) is { } refused
                ? (refused, true)
                : ($"Exported every table to {folder}", false);
        }

        if (Interlocked.Exchange(ref _chosenSheets, null) is { Length: > 0 } files)
        {
            _localizationImport = localization.ReadSheets(files);
        }
    }

    /// <summary>A cell typed into, full width, shown as its language reads: what was typed once it is let go of, else null.</summary>
    private string? DrawLocalizationCell(string label, string text, bool rightToLeft)
    {
        uint id = ImGui.GetID(label);
        string typed = _localizationDraft is { } draft && draft.Id == id ? draft.Text : text;
        ImGui.SetNextItemWidth(-1f);
        bool covered = ShownText.BeginBox(label, typed);
        bool edited = ImGui.InputTextWithHint(label, text.Length == 0 ? "missing" : string.Empty, ref typed, LocalizationTextLimit);
        ShownText.EndBox(covered, typed, rightToLeft);
        if (edited)
        {
            _localizationDraft = (id, typed);
        }
        else if (ImGui.IsItemActivated())
        {
            _localizationDraft = (id, typed);
        }

        string? done = null;
        if (ImGui.IsItemDeactivatedAfterEdit() && _localizationDraft is { } finished && finished.Id == id)
        {
            done = finished.Text;
        }

        if (!ImGui.IsItemActive() && _localizationDraft is { } left && left.Id == id)
        {
            _localizationDraft = null;
        }

        return done;
    }
}
