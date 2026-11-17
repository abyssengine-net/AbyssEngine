using System.Globalization;
using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// Project Settings' Shader Variants: a section a shader, folded by its heading, with its Clear; a
/// row a variant with only its own switches, its size, and its Copy and its remove; and a copy
/// opened under the row it was copied from, its switches chips clicked to drop or give back, and
/// + Switch searching every switch the game's variants have. See <see cref="ShaderVariantsPageViewModel"/>.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>What is typed into + Switch, while a variant is being made.</summary>
    private string _variantSwitchTyped = string.Empty;

    /// <summary>Why the switch last given could not be one, said under the copy until another is.</summary>
    private string? _variantSwitchRefused;

    private void DrawShaderVariantsPage()
    {
        ShaderVariantsPageViewModel page = _editor.VariantsPage;
        ImGui.TextUnformatted($"{Icons.FileCode} {ProjectSettingsViewModel.ShaderVariantsCategory}");
        ImGui.Separator();

        if (!page.HasGame)
        {
            Said("No game is open: the editor's own scene has no shaders of a game's.");
            return;
        }

        if (page.Problem is { } problem)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(problem);
            ImGui.PopStyleColor();
        }

        IReadOnlyList<VariantListSection> sections = page.Sections;
        ImGui.AlignTextToFramePadding();
        Dim(sections.Count == 0 ? "No shader of the game has variants yet" : $"{page.Summary} · {ShaderVariantList.PathName}");
        if (sections.Count > 0)
        {
            string clearAll = $"{Icons.Trash} Clear All";
            ImGui.SameLine();
            RightAligned(ImGui.CalcTextSize(clearAll).X + (ImGui.GetStyle().FramePadding.X * 2f));
            if (Buttons.Text(clearAll + "##variants-clear-all"))
            {
                Later(page.AskClearAll);
            }

            SettingsPlaced("variants:clear-all");
            Tooltips.ForItem("Empties the list and deletes every compiled variant; each is collected again as it is drawn");
        }

        if (page.AskingClearAll)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(page.ClearAllQuestion);
            ImGui.PopStyleColor();
            if (Buttons.Text("Cancel##variants-keep"))
            {
                Later(page.KeepAll);
            }

            SettingsPlaced("variants:keep");
            ImGui.SameLine();
            if (Buttons.Text("Clear All##variants-sure"))
            {
                Later(page.ClearAll);
            }

            SettingsPlaced("variants:clear-all-sure");
        }

        foreach (VariantListSection section in sections)
        {
            ImGui.PushID(section.Shader);
            DrawVariantSection(page, section);
            ImGui.PopID();
        }
    }

    /// <summary>A shader's section: its heading, folding it, with its count and its Clear; what every variant shares; a row a variant.</summary>
    private void DrawVariantSection(ShaderVariantsPageViewModel page, VariantListSection section)
    {
        ImGui.SetNextItemAllowOverlap();
        bool open = ImGui.CollapsingHeader($"{Icons.FileCode} {section.Name}###section", ImGuiTreeNodeFlags.DefaultOpen);
        SettingsPlaced($"variants:section:{section.Shader}");
        if (!section.InGame)
        {
            Tooltips.ForItem("The game has no shader by this name: renamed or deleted, or in a package not restored yet. A build passes over these variants, and Clear takes them out of the list");
        }

        // Its count, and Clear, on its right; and in amber where the game has no such shader.
        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        ImGuiStylePtr style = ImGui.GetStyle();
        const string Clear = "Clear##clear";
        float button = ImGui.CalcTextSize("Clear").X + (style.FramePadding.X * 2f);
        string count = section.Rows.Count == 1 ? "1 variant" : string.Create(CultureInfo.InvariantCulture, $"{section.Rows.Count} variants");
        if (!section.InGame)
        {
            count += " · not in the game";
        }

        ImGui.GetWindowDrawList().AddText(
            new Vector2(max.X - button - (style.ItemSpacing.X * 2f) - ImGui.CalcTextSize(count).X, min.Y + style.FramePadding.Y),
            section.InGame ? ImGui.GetColorU32(ImGuiCol.TextDisabled) : ImGui.GetColorU32(WarningColor),
            count);
        ImGui.SameLine();
        ImGui.SetCursorScreenPos(new Vector2(max.X - button - style.ItemSpacing.X, min.Y + ((max.Y - min.Y - ImGui.GetFontSize()) / 2f)));
        if (Buttons.Small(Clear))
        {
            string shader = section.Shader;
            Later(() => page.Clear(shader));
        }

        SettingsPlaced($"variants:clear:{section.Shader}");
        Tooltips.ForItem("Takes this shader's variants out of the list and deletes what they compiled to; each is collected again as it is drawn");

        if (!open)
        {
            return;
        }

        ImGui.Indent();
        if (section.Shared.Count > 0 && Buttons.TreeNode($"Shared by all · {section.Shared.Count} switches###shared"))
        {
            Chips(section.Shared);
            ImGui.TreePop();
        }

        if (ImGui.BeginTable("##variants", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX))
        {
            ImGui.TableSetupColumn("number", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("00").X);
            ImGui.TableSetupColumn("switches", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("size", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("not compiled").X);
            ImGui.TableSetupColumn("buttons", ImGuiTableColumnFlags.WidthFixed, (SmallIcon(Icons.Copy).X * 2f) + style.ItemSpacing.X);

            foreach (VariantListRow row in section.Rows)
            {
                ImGui.PushID(row.Number);
                ImGui.TableNextRow();
                ImGui.TableSetColumnIndex(0);
                Said(row.Number.ToString(CultureInfo.InvariantCulture));

                ImGui.TableSetColumnIndex(1);
                if (row.Own.Count == 0)
                {
                    Said("only those shared by all");
                }
                else
                {
                    Chips(row.Own);
                }

                SettingsPlaced($"variants:row:{section.Shader}#{row.Number}");
                ImGui.TableSetColumnIndex(2);
                float width = ImGui.CalcTextSize(row.Size).X;
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - width);
                Said(row.Size);

                ImGui.TableSetColumnIndex(3);
                string shader = section.Shader;
                int number = row.Number;
                if (IconButton($"variants-copy:{shader}#{number}", Icons.Copy, SmallIcon(Icons.Copy)))
                {
                    Later(() =>
                    {
                        page.Copy(shader, number);
                        _variantSwitchTyped = string.Empty;
                        _variantSwitchRefused = null;
                    });
                }

                Tooltips.ForItem("Copies this variant under it, to change its switches and add it");
                ImGui.SameLine();
                if (IconButton($"variants-remove:{shader}#{number}", Icons.X, SmallIcon(Icons.X)))
                {
                    Later(() => page.Remove(shader, number));
                }

                Tooltips.ForItem("Takes this variant out of the list");
                ImGui.PopID();

                if (page.DraftShader == section.Shader && page.DraftFrom == row.Number)
                {
                    DrawVariantDraft(page);
                }
            }

            ImGui.EndTable();
        }

        ImGui.Unindent();
    }

    /// <summary>
    /// The copy being made, a row under the one it was copied from: its own switches and, folded,
    /// those every variant shares, each a chip clicked to drop it or give it back; + Switch, and
    /// under it what it offers for what is typed; and Cancel and Add.
    /// </summary>
    private void DrawVariantDraft(ShaderVariantsPageViewModel page)
    {
        ImGui.TableNextRow();
        ImGui.TableSetColumnIndex(0);
        Said("+", WarningColor);

        ImGui.TableSetColumnIndex(1);
        ImGui.PushID("draft");
        if (ToggleChips(page.DraftOwn) is { } ownChip)
        {
            Later(() => page.Toggle(ownChip));
        }

        SettingsPlaced("variants:draft");
        IReadOnlyList<DraftSwitch> shared = page.DraftShared;
        if (shared.Count > 0 && Buttons.TreeNode($"Shared by all · {shared.Count(each => each.Kept)} of {shared.Count}###draft-shared"))
        {
            if (ToggleChips(shared) is { } common)
            {
                Later(() => page.Toggle(common));
            }

            ImGui.TreePop();
        }

        // + Switch, and what it offers under it.
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X, ImGui.GetFontSize() * 22f));
        bool entered = ImGui.InputTextWithHint("##switch", $"{Icons.Plus} Switch", ref _variantSwitchTyped, 128, ImGuiInputTextFlags.EnterReturnsTrue);
        SettingsPlaced("variants:switch");
        IReadOnlyList<SwitchSuggestion> offered = page.Suggestions(_variantSwitchTyped);
        string typed = _variantSwitchTyped.Trim();
        bool typedOwn = typed.Length > 0 && offered.All(each => each.Switch != typed && each.Shown != typed);
        if (entered)
        {
            string given = offered.Count > 0 ? offered[0].Switch : typed;
            Later(() => GiveSwitch(page, given));
        }

        if (typed.Length > 0 || ImGui.IsItemActive())
        {
            foreach (SwitchSuggestion suggestion in offered)
            {
                if (Buttons.Selectable($"{suggestion.Shown}##offer-{suggestion.Switch}"))
                {
                    string given = suggestion.Switch;
                    Later(() => GiveSwitch(page, given));
                }

                SettingsPlaced($"variants:offer:{suggestion.Switch}");
                ImGui.SameLine();
                Dim(suggestion.Where);
            }

            if (typedOwn && Buttons.Selectable($"Add {typed} as a switch of its own##offer-typed"))
            {
                Later(() => GiveSwitch(page, typed));
            }

            if (typedOwn)
            {
                SettingsPlaced("variants:offer-typed");
            }
        }

        if (_variantSwitchRefused is { } refused)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            SaidWrapped(refused);
            ImGui.PopStyleColor();
        }

        if (page.WhyNotAdd is { } why)
        {
            ImGui.AlignTextToFramePadding();
            Said(why, WarningColor);
            ImGui.SameLine();
        }

        if (Buttons.Text("Cancel##draft-cancel"))
        {
            Later(page.Cancel);
        }

        SettingsPlaced("variants:cancel");
        ImGui.SameLine();
        ImGui.BeginDisabled(page.WhyNotAdd is not null);
        if (Buttons.Text("Add##draft-add"))
        {
            Later(() => page.Add());
        }

        ImGui.EndDisabled();
        SettingsPlaced("variants:add");
        ImGui.PopID();

        ImGui.TableSetColumnIndex(2);
        Said(string.Create(CultureInfo.InvariantCulture, $"copy of #{page.DraftFrom}"));
    }

    /// <summary>Gives the copy a switch, and empties + Switch; or says why it cannot be one.</summary>
    private void GiveSwitch(ShaderVariantsPageViewModel page, string word)
    {
        _variantSwitchRefused = page.Give(word);
        if (_variantSwitchRefused is null)
        {
            _variantSwitchTyped = string.Empty;
        }
    }

    /// <summary>
    /// Switches as chips, wrapped as the room allows, each a button: one kept with × after it, one
    /// dropped struck through.
    /// </summary>
    /// <returns>The switch whose chip was clicked this frame, or null.</returns>
    private string? ToggleChips(IReadOnlyList<DraftSwitch> chips)
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 start = ImGui.GetCursorScreenPos();
        float right = start.X + MathF.Max(ImGui.GetContentRegionAvail().X, 1f);
        Vector2 pad = new(5f, 1f);
        const float Gap = 4f;
        float line = ImGui.GetTextLineHeight() + (pad.Y * 2f);
        uint fill = ImGui.GetColorU32(ImGuiCol.FrameBg);
        uint hover = ImGui.GetColorU32(ImGuiCol.FrameBgHovered);
        uint ink = ImGui.GetColorU32(ImGuiCol.Text);
        uint faint = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        Vector2 at = start;
        string? clicked = null;

        for (int index = 0; index < chips.Count; index++)
        {
            DraftSwitch chip = chips[index];
            string label = chip.Kept ? $"{chip.Shown}  ×" : chip.Shown;
            Vector2 size = ImGui.CalcTextSize(label) + (pad * 2f);
            if (at.X > start.X && at.X + size.X > right)
            {
                at = new Vector2(start.X, at.Y + line + Gap);
            }

            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton($"##chip{index}", size))
            {
                clicked = chip.Switch;
            }

            SettingsPlaced($"variants:chip:{chip.Switch}");
            draw.AddRectFilled(at, at + size, ImGui.IsItemHovered() ? hover : fill, 3f);
            draw.AddText(at + pad, chip.Kept ? ink : faint, label);
            if (!chip.Kept)
            {
                float middle = at.Y + (size.Y / 2f);
                draw.AddLine(new Vector2(at.X + pad.X, middle), new Vector2(at.X + size.X - pad.X, middle), faint);
            }

            at.X += size.X + Gap;
        }

        ImGui.SetCursorScreenPos(start);
        ImGui.Dummy(new Vector2(right - start.X, chips.Count == 0 ? 0f : at.Y + line - start.Y));
        return clicked;
    }

    /// <summary>Moves the cursor right, for an item <paramref name="width"/> wide to end where the line does.</summary>
    private static void RightAligned(float width) =>
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - width));
}
