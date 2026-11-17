using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// A UI element's Text in the Inspector: its own words typed in a box, and where the game is
/// localized, Localize at the row's right, lit while the element says a string of the game's. Then
/// the box shows what the string says in the language shown, and a row under it names the string.
/// Localize opens what picks the string: a table, and an entry of it found by its name or its text,
/// or made with the element's words as the default language's.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The table the Localize popup has picked, by its path.</summary>
    private string? _localizeTable;

    /// <summary>The entry's name typed in the Localize popup.</summary>
    private string _localizeName = string.Empty;

    /// <summary>Why the last Localize was refused, said in the popup; null for none.</summary>
    private string? _localizeRefused;

    /// <summary>An element's Text, and the string it says where it is localized; see <see cref="LocalizedTextRow"/>.</summary>
    private void DrawLocalizedText(LocalizedTextRow row)
    {
        LocalizationViewModel localization = _editor.Localization;
        StringKey? key = row.Key;
        ChoiceViewModel text = row.Text;
        ImGui.PushID("localized-text");

        // Localize first at the right of the line, and the row from the line's start after it.
        if (localization.Enabled || key is not null)
        {
            float size = ImGui.GetFrameHeight();
            Vector2 start = ImGui.GetCursorScreenPos();
            float right = start.X + ImGui.GetContentRegionAvail().X;
            ImGui.SetCursorScreenPos(new Vector2(right - size, start.Y));
            bool lit = key is not null && !row.Mixed;
            if (lit)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive]);
            }

            bool pressed = IconButton("localize", Icons.Translate, new Vector2(size));
            if (lit)
            {
                ImGui.PopStyleColor();
            }

            _inspectorPlaces["localize"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(key is { } named ? $"Localized as {named.Name}: pick another string, or stop" : "Localize: make it a string of the game's, said in each language");
            if (pressed)
            {
                OpenLocalize(row.Key, EntryNameFrom(_editor.Inspector.EntityHeader.Name, row.Text.Text));
            }

            ImGui.SetCursorScreenPos(start);
            s_rowEnd = size + ImGui.GetStyle().ItemInnerSpacing.X;
        }

        s_rowRule = RuleAt(text.ComponentId, text.Path);
        s_rowChanged = ChangedAt(text.ComponentId, text.Path);
        if (key is { } said && !row.Mixed)
        {
            // What the string says in the language shown, which the engine fills; its words are its table's.
            float width = Named("Text", "What the string says in the language shown: its words are its table's, in the Localization window", code: "0");
            string shown = localization.Says(said) ?? said.Name;
            ImGui.SetNextItemWidth(width);
            ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            bool covered = ShownText.BeginBox("##says", shown);
            ImGui.InputText("##says", ref shown, (uint)Math.Max(shown.Length + 1, 256), ImGuiInputTextFlags.ReadOnly);
            ShownText.EndBox(covered, shown);
            ImGui.PopStyleColor();
            _inspectorPlaces["text:Text.0"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }
        else
        {
            DrawChoiceRow(text, raw: false, label: null, named: null);
        }

        (s_rowRule, s_rowChanged, s_rowEnd) = (null, null, 0f);

        // The string it says, named as code names it; a click picks another.
        if (key is { } shownKey || row.Mixed)
        {
            float width = Named("String", "The string of the game's it says, an entry of a string table");
            string label = row.Mixed ? "—" : $"{Icons.Translate}  {row.Key!.Value.Name.Replace(".", " ▸ ", StringComparison.Ordinal)}";
            if (StringSlot("string", label, missing: false, width))
            {
                OpenLocalize(row.Key, EntryNameFrom(_editor.Inspector.EntityHeader.Name, row.Text.Text));
            }

            _inspectorPlaces["localized-string"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        string own = row.Text.Text ?? string.Empty;
        DrawLocalizePopup(new StringPick(
            row.Key,
            row.Key is not null || row.Mixed,
            own,
            (table, name) => _editor.Localize(row.Picked, table, name, own),
            () => _editor.Unlocalize(row.Picked),
            "Stop Localizing"));
        ImGui.PopID();
    }

    /// <summary>
    /// What the Localize popup picks a string for: the string said now and whether any of those picked
    /// says one, known or not, what a new entry says in the default language, what picking one does (why not, where it
    /// cannot be), and what its last button, which stops saying one, is called and does.
    /// </summary>
    private sealed record StringPick(StringKey? Key, bool Held, string Own, Func<string, string, string?> Pick, Action Stop, string Stopping);

    /// <summary>
    /// A field naming a string of the game's — a <see cref="LocalizedString"/> — as a slot: the string,
    /// <c>General ▸ Hello</c>, None, or Missing where no table of the project has it; a click opens
    /// Localize, its last button None. Resting on it says what it says in the language shown.
    /// </summary>
    private void DrawStringSlot(FieldViewModel field)
    {
        LocalizationViewModel localization = _editor.Localization;
        ImGui.PushID(field.Name);
        float width = Named(Words.Of(field.Name), field.Tooltip ?? "A string of the game's, said in each language", code: field.Name);
        LocalizedString? said = field.Said;
        StringKey? key = said is { IsNone: false } held ? localization.KeyOf(held) : null;
        (string shown, bool missing) = said switch
        {
            null => (Mixed, false),
            { IsNone: true } => ("None (String)", false),
            _ when key is { } named => ($"{Icons.Translate}  {named.Name.Replace(".", " ▸ ", StringComparison.Ordinal)}", false),
            _ => ("Missing (String)", true),
        };

        ImGui.BeginDisabled(field.ReadOnly);
        bool pressed = StringSlot("string-slot", shown, missing, width);
        _inspectorPlaces[$"string-slot:{field.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (key is { } shownKey && localization.Says(shownKey) is { } says)
        {
            Tooltips.ForItem(says);
        }

        if (pressed)
        {
            OpenLocalize(key, EntryNameFrom(field.Name));
        }

        ImGui.EndDisabled();
        DrawLocalizePopup(new StringPick(
            key,
            said is not { IsNone: true },
            string.Empty,
            (table, name) => _editor.PickString(field, table, name),
            () => field.Say(LocalizedString.None),
            "None"));
        ImGui.PopID();
    }

    /// <summary>
    /// A string's slot, framed as a value is, <paramref name="width"/> wide: <paramref name="shown"/>
    /// in it, its icon as far from the frame's left as from the words after it, in the warning's
    /// color where <paramref name="missing"/>.
    /// </summary>
    /// <returns>Whether it was clicked.</returns>
    private static bool StringSlot(string id, string shown, bool missing, float width)
    {
        float tall = ImGui.GetFrameHeight();
        Vector2 at = ImGui.GetCursorScreenPos();
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(at, at + new Vector2(width, tall), ImGui.GetColorU32(ImGuiCol.FrameBg), ImGui.GetStyle().FrameRounding);
        bool pressed = Buttons.Selectable($"##{id}", false, ImGuiSelectableFlags.None, new Vector2(width, tall));
        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        // The gap before it the two spaces between an icon and what follows it.
        float side = ImGui.CalcTextSize("  ").X;
        float high = ImGui.GetTextLineHeight();
        draw.PushClipRect(min, max, true);
        draw.AddText(
            new Vector2(min.X + side, min.Y + ((max.Y - min.Y - high) / 2f)),
            missing ? ImGui.GetColorU32(WarningColor) : ImGui.GetColorU32(ImGuiCol.Text),
            ShownText.Of(shown));
        draw.PopClipRect();
        return pressed;
    }

    /// <summary>Opens Localize on the string said now, else on <paramref name="name"/>.</summary>
    private void OpenLocalize(StringKey? said, string name)
    {
        LocalizationViewModel localization = _editor.Localization;
        if (said is { } key && localization.PathOf(key.Table) is { } path)
        {
            _localizeTable = path;
            _localizeName = key.Name[(key.Name.LastIndexOf('.') + 1)..];
        }
        else
        {
            _localizeName = name;
        }

        _localizeRefused = null;
        ImGui.OpenPopup("##localize");
    }

    /// <summary>
    /// Localize's popup: the table, the entry's name, and the table's entries whose name or default
    /// text has what is typed in it, one picked by a click; what it will say; and Make Entry, which
    /// makes it from the element's words, or Use Entry for one there already, and the button that
    /// stops saying one.
    /// </summary>
    private void DrawLocalizePopup(StringPick row)
    {
        if (!ImGui.BeginPopup("##localize"))
        {
            return;
        }

        LocalizationViewModel localization = _editor.Localization;
        float em = ImGui.GetFontSize();
        float width = em * 22f;
        IReadOnlyList<StringTableRow> tables = localization.Tables;
        if (tables.Count == 0)
        {
            Dim("The game has no string table yet.");
            if (Buttons.Text($"{Icons.Plus}  New String Table"))
            {
                _localizeTable = localization.NewTable();
            }

            _inspectorPlaces["localize:new-table"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.EndPopup();
            return;
        }

        if (_localizeTable is null || !tables.Any(table => table.Path == _localizeTable))
        {
            _localizeTable = tables[0].Path;
        }

        StringTableRow picked = tables.First(table => table.Path == _localizeTable);
        ImGui.SetNextItemWidth(width);
        if (ImGui.BeginCombo("##localize-table", $"{Icons.Translate}  {picked.Name}"))
        {
            foreach (StringTableRow table in tables)
            {
                if (Buttons.Selectable($"{table.Name}##{table.Path}", table.Path == picked.Path))
                {
                    _localizeTable = table.Path;
                }

                _inspectorPlaces[$"localize:table:{table.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndCombo();
        }

        _inspectorPlaces["localize:table"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(width);
        bool entered = ImGui.InputTextWithHint("##localize-name", $"{Icons.MagnifyingGlass}  Entry", ref _localizeName, 128, ImGuiInputTextFlags.EnterReturnsTrue);
        _inspectorPlaces["localize:name"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        string name = _localizeName.Trim();

        Language? language = localization.Default;
        string? DefaultText(StringEntry entry) => language is { } first
            ? entry.Plural is null ? entry.Texts.GetValueOrDefault(first.Code) : entry.Forms.GetValueOrDefault(first.Code)?.GetValueOrDefault(PluralCategory.Other)
            : null;
        IReadOnlyList<StringEntry> entries = localization.EntriesOf(picked.Path);
        if (ImGui.BeginChild("##localize-entries", new Vector2(width, em * 9f)))
        {
            foreach (StringEntry entry in entries.Where(entry => name.Length == 0
                || entry.Key.Contains(name, StringComparison.OrdinalIgnoreCase)
                || (DefaultText(entry)?.Contains(name, StringComparison.OrdinalIgnoreCase) ?? false)))
            {
                if (Buttons.Selectable($"{entry.Key}##{entry.Id}", entry.Key == name))
                {
                    _localizeName = entry.Key;
                    _localizeRefused = null;
                }

                (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                _inspectorPlaces[$"localize:entry:{entry.Key}"] = (min, max);
                string said = ShownText.Of(DefaultText(entry) ?? string.Empty);
                Vector2 size = ImGui.CalcTextSize(said);
                float from = MathF.Max(min.X + ImGui.CalcTextSize(entry.Key).X + em, max.X - size.X - ImGui.GetStyle().FramePadding.X);
                ImDrawListPtr draw = ImGui.GetWindowDrawList();
                draw.PushClipRect(new Vector2(from, min.Y), max, true);
                draw.AddText(new Vector2(from, min.Y + ((max.Y - min.Y - size.Y) / 2f)), ImGui.GetColorU32(ImGuiCol.TextDisabled), said);
                draw.PopClipRect();
            }
        }

        ImGui.EndChild();

        // What it will say: the entry's own text, or the element's words for one made.
        StringEntry? found = entries.FirstOrDefault(entry => entry.Key == name);
        string own = row.Own;
        bool sayable = StringTable.IsKey(name);
        if (sayable)
        {
            string says = found is null ? own : DefaultText(found) ?? string.Empty;
            Dim($"Strings.{picked.Name}.{name} · {language?.EnglishName} “{says}”");
        }
        else if (name.Length > 0)
        {
            Said($"{name} is no name code can say", WarningColor);
        }

        if (_localizeRefused is { } refused)
        {
            Said(refused, WarningColor);
        }

        var button = new Vector2(em * 7f, 0f);
        bool close = ImGui.IsKeyPressed(ImGuiKey.Escape, false);
        if (row.Held)
        {
            if (Buttons.Text(row.Stopping, new Vector2(MathF.Max(em * 7f, ImGui.CalcTextSize(row.Stopping).X + (ImGui.GetStyle().FramePadding.X * 2f)), 0f)))
            {
                row.Stop();
                close = true;
            }

            _inspectorPlaces["localize:stop"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.SameLine();
        }

        ImGui.BeginDisabled(!sayable);
        bool confirm = Buttons.Text(found is null ? "Make Entry" : "Use Entry", button) || (entered && sayable);
        ImGui.EndDisabled();
        _inspectorPlaces["localize:confirm"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();
        close |= Buttons.Text("Cancel", button);
        _inspectorPlaces["localize:cancel"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (confirm && sayable)
        {
            _localizeRefused = row.Pick(picked.Path, name);
            close |= _localizeRefused is null;
        }

        if (close)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// A name for an entry, made from the first of <paramref name="candidates"/> that gives one code
    /// can say: its words run together, each from a capital, <c>Play button</c> as <c>PlayButton</c>.
    /// </summary>
    internal static string EntryNameFrom(params string?[] candidates)
    {
        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            string[] words = System.Text.RegularExpressions.Regex.Split(candidate, @"[^\p{L}\p{Nd}]+");
            string name = string.Concat(words.Where(word => word.Length > 0).Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
            if (StringTable.IsKey(name))
            {
                return name;
            }
        }

        return "NewEntry";
    }
}
