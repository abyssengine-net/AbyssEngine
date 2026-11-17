using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// Project Settings' Localization: whether the game is localized, its languages in the order a menu
/// lists them, the default among them, which language a game starts in, and what a missing string
/// shows.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>What Add Language's popup searches for: an English name, a language's own, or a code.</summary>
    private string _languageSearch = string.Empty;

    /// <summary>Why the last language was not added, said until another is.</summary>
    private string? _languageRefused;

    /// <summary>
    /// A language's name as the editor writes it: its own, Русский or العربية as it reads, where the
    /// editor's fonts have its letters, else its English one, Hindi, rather than a row of missing
    /// glyphs' boxes. A name whose letters come from a system's CJK face is its English one until the
    /// frame after it is first asked for, when they are in the atlas.
    /// </summary>
    internal static string NameOf(Language language)
    {
        string own = ShownText.Of(language.NativeName);
        return GuiRuntime.Draws(own) ? own : language.EnglishName;
    }

    private void DrawLocalizationSettings(float em)
    {
        LocalizationViewModel localization = _editor.Localization;
        ImGui.TextUnformatted($"{Icons.Translate} {ProjectSettingsViewModel.LocalizationCategory}");
        ImGui.Separator();

        if (!localization.HasGame)
        {
            Said("No game is open: the editor's own scene has no languages of a game's.");
            return;
        }

        if (localization.Problem is { } problem)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(problem);
            ImGui.PopStyleColor();
        }

        ImGui.BeginDisabled(localization.WhyNot is not null);
        bool enabled = localization.Enabled;
        if (ImGui.Checkbox("Localize this game", ref enabled))
        {
            Later(() => localization.SetEnabled(enabled));
        }

        SettingsPlaced("localize");
        Tooltips.ForItem("Shows the game's strings in the languages below, each from its string tables. Unticked, the languages are kept and nothing of localization runs");
        if (!localization.Enabled)
        {
            ImGui.EndDisabled();
            return;
        }

        ImGui.Spacing();
        ImGui.SeparatorText("Languages");
        DrawLanguageRows(localization);
        if (Buttons.Text($"{Icons.Plus}  Add Language"))
        {
            _languageSearch = string.Empty;
            _languageRefused = null;
            ImGui.OpenPopup("add-language");
        }

        SettingsPlaced("add-language");
        DrawAddLanguage(localization);
        if (_languageRefused is { } refused)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(refused);
            ImGui.PopStyleColor();
        }

        ImGui.Spacing();
        ImGui.SeparatorText("Starting language");
        bool saved = localization.SavedChoiceFirst;
        if (ImGui.Checkbox("Saved choice first", ref saved))
        {
            Later(() => localization.SetSavedChoiceFirst(saved));
        }

        SettingsPlaced("saved-choice");
        Tooltips.ForItem("A game starts in the language its player chose last, where they chose one");
        bool system = localization.SystemLanguage;
        if (ImGui.Checkbox("Then the system's", ref system))
        {
            Later(() => localization.SetSystemLanguage(system));
        }

        SettingsPlaced("system-language");
        Tooltips.ForItem("Else the language the system is set to, where the game has it or one of the same language; else the default");

        ImGui.Spacing();
        float label = em * 10f;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Missing strings");
        Tooltips.ForItem("What a string the player's language does not have shows: the same string in the languages it falls back to, or its name, which shows a translation's gaps as the game plays");
        ImGui.SameLine(label);
        string fallBack = localization.Default is { } first ? $"Fall back to {first.EnglishName}" : "Fall back";
        string[] choices = [fallBack, "Show their names"];
        int missing = (int)localization.Missing;
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X, em * 14f));
        if (ImGui.Combo("##missing-strings", ref missing, choices, choices.Length))
        {
            MissingStrings picked = (MissingStrings)missing;
            Later(() => localization.SetMissing(picked));
        }

        SettingsPlaced("missing-strings");

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Digits");
        Tooltips.ForItem("Which digits numbers are written in: each language's as Unicode CLDR says (Bengali, Persian, Marathi, Burmese and Nepali their own, every other Latin), Latin ones everywhere, or each language's own where it has some, Arabic's and Hindi's among them");
        ImGui.SameLine(label);
        string[] digits = ["Each Language's", "Latin (123)", "Each Language's Own"];
        int written = (int)localization.Digits;
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X, em * 14f));
        if (ImGui.Combo("##digits", ref written, digits, digits.Length))
        {
            NumberDigits picked = (NumberDigits)written;
            Later(() => localization.SetDigits(picked));
        }

        SettingsPlaced("digits");

        bool notes = localization.Notes;
        if (ImGui.Checkbox("Notes for Translators", ref notes))
        {
            Later(() => localization.SetNotes(notes));
        }

        SettingsPlaced("translator-notes");
        Tooltips.ForItem("Shows a Note column in the Localization window, each entry's note for translators, and exports it with the spreadsheets; never in a build");
        ImGui.EndDisabled();
    }

    /// <summary>The game's languages, a row each in its order, dragged to another place; Make Default and Remove on its menu.</summary>
    private void DrawLanguageRows(LocalizationViewModel localization)
    {
        IReadOnlyList<Language> languages = localization.Languages;
        Language? first = localization.Default;
        for (int at = 0; at < languages.Count; at++)
        {
            Language language = languages[at];
            ImGui.PushID(language.Code);
            string own = NameOf(language);
            string named = own == language.EnglishName
                ? $"{language.EnglishName} ({language.Code})"
                : $"{own} · {language.EnglishName} ({language.Code})";
            Buttons.Selectable(language == first ? $"{named}  {Icons.Star} Default" : named, false, ImGuiSelectableFlags.AllowOverlap);
            SettingsPlaced($"language:{language.Code}");
            int to = at + Dragged();
            if (to != at && to >= 0 && to < languages.Count)
            {
                int from = at;
                Later(() => localization.MoveLanguage(from, to));
                ImGui.ResetMouseDragDelta(ImGuiMouseButton.Left);
            }

            if (ImGui.BeginPopupContextItem("##language-menu"))
            {
                if (Buttons.MenuItem($"{Icons.Star}  Make Default", enabled: language != first))
                {
                    Later(() => localization.SetDefault(language.Code));
                }

                if (Buttons.MenuItem($"{Icons.Trash}  Remove"))
                {
                    Later(() => localization.RemoveLanguage(language.Code));
                }

                ImGui.EndPopup();
            }

            ImGui.PopID();
        }
    }

    /// <summary>Add Language's popup: the languages the engine knows by name that the game has not, searched, and a code typed that it does not know.</summary>
    private void DrawAddLanguage(LocalizationViewModel localization)
    {
        if (!ImGui.BeginPopup("add-language"))
        {
            return;
        }

        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 18f);
        ImGui.InputTextWithHint("##language-search", $"{Icons.MagnifyingGlass}  Search or type a code", ref _languageSearch, 64);
        SettingsPlaced("language-search");
        string search = _languageSearch.Trim();
        if (ImGui.BeginChild("##languages", new Vector2(ImGui.GetFontSize() * 18f, ImGui.GetFontSize() * 16f)))
        {
            // A code the engine knows no name for, typed: a game's own language, added by its code.
            if (Language.Canonical(search) is { } code && !Language.Known.Any(known => known.Code == code) && !localization.Languages.Any(had => had.Code == code))
            {
                if (Buttons.Selectable($"Add {code} by its code"))
                {
                    Later(() => _languageRefused = localization.AddLanguage(code));
                    ImGui.CloseCurrentPopup();
                }

                SettingsPlaced("language-code");
            }

            foreach (Language language in localization.Addable(search))
            {
                string own = NameOf(language);
                string named = own == language.EnglishName ? language.EnglishName : $"{language.EnglishName} · {own}";
                if (Buttons.Selectable($"{named}  ({language.Code})##{language.Code}"))
                {
                    string adding = language.Code;
                    Later(() => _languageRefused = localization.AddLanguage(adding));
                    ImGui.CloseCurrentPopup();
                }

                SettingsPlaced($"add:{language.Code}");
            }
        }

        ImGui.EndChild();
        ImGui.EndPopup();
    }
}
