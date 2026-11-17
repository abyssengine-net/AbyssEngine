using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>A localized asset's file in the Inspector: its default, and a file for each of the game's other languages.</summary>
internal sealed partial class Panels
{
    /// <summary>
    /// A localized asset's slots: Default, then under Languages one for each of the game's languages
    /// but the default, each taking a file of the default's kind dropped on it or picked, and Find by
    /// Name, which fills the empty ones from the files named after the default and each language.
    /// </summary>
    private void DrawLocalizedAsset(LocalizedAssetViewModel file)
    {
        if (file.Problem is { } problem)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(problem);
            ImGui.PopStyleColor();
            _inspectorPlaces["localized-problem"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            return;
        }

        LocalizedKind? kind = file.Localized?.Kind;
        float width = Named("Default", "What every language with no file of its own shows, the default language too", code: "default");
        if (LocalizedSlot("default", width, kind, file.Default, empty: null) is { Length: > 0 } picked)
        {
            file.SetDefault(picked);
        }

        ImGui.SeparatorText("Languages");
        _inspectorPlaces["localized-languages"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        foreach (Language language in file.Languages)
        {
            ImGui.PushID(language.Code);
            bool game = file.IsGameLanguage(language);
            string label = $"{language.EnglishName} ({language.Code})";
            if (!game)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            }

            width = Named(label, game ? $"What {language.EnglishName} shows; none shows the default, or the file of the language it falls back to" : $"The game has no {language.EnglishName}: this file is shown in no language", code: language.Code);
            if (!game)
            {
                ImGui.PopStyleColor();
            }

            if (LocalizedSlot($"language:{language.Code}", width, kind, file.FileOf(language), empty: "None") is { } given)
            {
                file.SetFile(language, given.Length == 0 ? null : given);
            }

            ImGui.PopID();
        }

        if (file.Languages.Count > 0)
        {
            ImGui.Spacing();
            if (Buttons.Text("Find by Name"))
            {
                Later(() =>
                {
                    int found = file.FindByName();
                    _editor.Status = found == 0
                        ? $"no file is named after {System.IO.Path.GetFileName(file.Default)} and a language without one"
                        : $"found {(found == 1 ? "1 language's file" : $"{found} languages' files")} by name";
                });
            }

            _inspectorPlaces["localized-find"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem("Fills each language with no file of its own from the files named after the default and its code: flag-ru.png, flag.ru.png or ru/flag.png");
        }

        if (file.Refused is { } refused)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(refused);
            ImGui.PopStyleColor();
            _inspectorPlaces["localized-refused"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }
    }

    /// <summary>
    /// A slot of a localized asset's: the file it holds, by its name, which a file of
    /// <paramref name="kind"/> dropped from the Project panel takes, and whose button lists the
    /// project's files of the kind.
    /// </summary>
    /// <returns>The path dropped or picked, empty for <paramref name="empty"/>, or null when nothing was.</returns>
    private string? LocalizedSlot(string id, float width, LocalizedKind? kind, string? held, string? empty)
    {
        (string icon, Vector4? tint, IReadOnlyList<string> choices) = kind switch
        {
            LocalizedKind.Image => (Icons.Image, (Vector4?)null, _editor.Project.FlatImages),
            LocalizedKind.Sound => (Icons.FileAudio, AudioColor, _editor.Project.AudioClips),
            LocalizedKind.Font => (Icons.TextAa, (Vector4?)null, _editor.Project.Fonts),
            _ => (Icons.FileDashed, (Vector4?)null, (IReadOnlyList<string>)[]),
        };

        bool missing = held is not null && !_editor.Project.Database.IdOf(AssetDatabase.Source(held)).Known;
        string shown = held is null ? empty ?? "None"
            : missing ? $"Missing ({System.IO.Path.GetFileName(held)})"
            : System.IO.Path.GetFileNameWithoutExtension(held);
        string? dragged = DraggedLocalizable is { } file && (kind is null || LocalizedAsset.KindOf(file) == kind) ? file : null;
        return AssetSlot(id, width, icon, missing ? WarningColor : tint, shown, dragged, choices, empty, held: missing ? null : held);
    }
}
