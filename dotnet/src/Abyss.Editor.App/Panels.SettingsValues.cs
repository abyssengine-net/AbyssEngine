using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.DearImGui;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// A Project Settings page for settings that are a class: each member a row as the Inspector draws a
/// field, a class held a section of its own, a list its items one under another, an item that is a
/// class folded open to its members. A handle dragged moves its item a place each time the pointer
/// passes the next, and every edit is one change, written to the file at once.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The most text a member's box takes.</summary>
    private const uint SettingsTextLimit = 4096;

    /// <summary>
    /// Each list's items' identities as Dear ImGui knows them, by page and list: moved with their items,
    /// so a handle dragged stays held as its item moves. Made again for a list whose length changed
    /// another way, an undo's.
    /// </summary>
    private readonly Dictionary<string, List<int>> _settingsItemIds = new(StringComparer.Ordinal);

    private int _settingsNextItemId;

    /// <summary>The page's members, each as its kind is drawn, one hidden from the Inspector left off; first what is wrong with the whole.</summary>
    private void DrawSettingsValues(SettingsPageViewModel page)
    {
        DrawSettingsProblems(page, string.Empty);
        foreach (SettingsMember member in page.Type.Shape!.Members.Where(member => !member.Hidden))
        {
            DrawSettingsMember(page, member, member.Name);
        }
    }

    /// <summary>What is wrong with the member at <paramref name="path"/> itself, in red under its row.</summary>
    private static void DrawSettingsProblems(SettingsPageViewModel page, string path)
    {
        foreach (string problem in page.ProblemsAt(path))
        {
            SaidWrapped(problem, ErrorColor);
        }
    }

    private void DrawSettingsMember(SettingsPageViewModel page, SettingsMember member, string path)
    {
        ImGui.PushID(path);
        if (member.IsList)
        {
            DrawSettingsList(page, member, path);
        }
        else
        {
            DrawSettingsValue(page, member, path);
            DrawSettingsProblems(page, path);
        }

        ImGui.PopID();
    }

    /// <summary>A member that holds one value: a switch, a class's section, or its name and a box.</summary>
    private void DrawSettingsValue(SettingsPageViewModel page, SettingsMember member, string path)
    {
        string label = Words.Of(member.Name);
        JsonNode? node = page.ValueAt(path);
        if (member.Kind == SettingsValueKind.Bool)
        {
            bool value = node is JsonValue held && held.TryGetValue(out bool switched) && switched;
            if (Switch(label, ref value, member.Tooltip, member.Name))
            {
                page.Set(path, JsonValue.Create(value), SettingsWhat(path));
            }

            return;
        }

        if (member.Kind == SettingsValueKind.Object)
        {
            DrawSettingsObject(page, member, path, label, node);
            return;
        }

        float width = Named(label, member.Tooltip, code: member.Name);
        DrawSettingsBox(page, member, path, node, width);
    }

    /// <summary>A class held: a section of its members, or, where it may be none and is, its name and a box to make one.</summary>
    private void DrawSettingsObject(SettingsPageViewModel page, SettingsMember member, string path, string label, JsonNode? node)
    {
        if (node is not JsonObject || member.Object is not { } shape)
        {
            Named(label, member.Tooltip, code: member.Name);
            if (Buttons.Small($"{Icons.Plus} Create##create"))
            {
                page.Set(path, ProjectSettingsFile.NewValueOf(member), SettingsWhat(path));
            }

            return;
        }

        if (Buttons.TreeNode($"{label}###section", ImGuiTreeNodeFlags.DefaultOpen))
        {
            Tooltips.ForItem(member.Tooltip);
            foreach (SettingsMember held in shape.Members.Where(held => !held.Hidden))
            {
                DrawSettingsMember(page, held, path + "/" + held.Name);
            }

            ImGui.TreePop();
        }
    }

    /// <summary>
    /// A list: its name and how many it holds, folding its items away; each item under it after its
    /// handle, a class's folded open to its members under its name, any other's a box, each with a
    /// cross that takes it away; then Add.
    /// </summary>
    private void DrawSettingsList(SettingsPageViewModel page, SettingsMember member, string path)
    {
        JsonArray? items = page.ValueAt(path) as JsonArray;
        int count = items?.Count ?? 0;
        bool wrong = page.HasProblemsUnder(path);
        if (wrong)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ErrorColor);
        }

        bool open = Buttons.TreeNode($"{Words.Of(member.Name)}  {count.ToString(CultureInfo.InvariantCulture)}###list", ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.Framed);
        if (wrong)
        {
            ImGui.PopStyleColor();
        }

        Tooltips.ForItem(member.Tooltip);
        DrawSettingsProblems(page, path);
        if (!open)
        {
            return;
        }

        List<int> ids = SettingsItemIds(page.Title + "|" + path, count);
        float row = ImGui.GetFrameHeight();
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        for (int at = 0; at < count; at++)
        {
            string item = SettingsPageViewModel.Path(path, at);
            ImGui.PushID(ids[at]);

            // The handle: dragged past the next item, its item moves a place that way.
            Buttons.IconSelectable("##handle", Icons.DotsSixVertical, false, ImGuiSelectableFlags.AllowOverlap, new Vector2(row, row));
            if (ImGui.IsItemActive() && !ImGui.IsItemHovered())
            {
                int to = at + (ImGui.GetMouseDragDelta(ImGuiMouseButton.Left).Y < 0f ? -1 : 1);
                if (to >= 0 && to < count)
                {
                    page.Move(path, at, to, SettingsWhat(path));
                    (ids[at], ids[to]) = (ids[to], ids[at]);
                    ImGui.ResetMouseDragDelta(ImGuiMouseButton.Left);
                }
            }

            ImGui.SameLine(0f, spacing);
            float room = ImGui.GetContentRegionAvail().X - row - spacing;
            bool opened = false;
            if (member.Kind == SettingsValueKind.Object)
            {
                // An item with anything wrong inside it is red, folded or not.
                opened = page.Opened.Contains(item);
                string title = SettingsItemTitle(member, items?[at], at);
                bool itemWrong = page.HasProblemsUnder(item);
                if (itemWrong)
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, ErrorColor);
                }

                if (Buttons.Selectable($"{(opened ? Icons.CaretDown : Icons.CaretRight)}  {title}##head", false, ImGuiSelectableFlags.AllowOverlap, new Vector2(room, row)))
                {
                    page.Toggle(item);
                }

                if (itemWrong)
                {
                    ImGui.PopStyleColor();
                }
            }
            else
            {
                DrawSettingsBox(page, member, item, items?[at], room);
            }

            ImGui.SameLine(0f, spacing);
            if (Buttons.Icon("##remove", Icons.X, new Vector2(row, row)))
            {
                page.Remove(path, at, SettingsWhat(path));
                ids.RemoveAt(at);
                ImGui.PopID();
                break;
            }

            if (member.Kind != SettingsValueKind.Object)
            {
                DrawSettingsProblems(page, item);
            }

            if (opened && member.Object is { } shape)
            {
                ImGui.Indent(row + spacing);
                foreach (SettingsMember held in shape.Members.Where(held => !held.Hidden))
                {
                    DrawSettingsMember(page, held, item + "/" + held.Name);
                }

                ImGui.Unindent(row + spacing);
            }

            ImGui.PopID();
        }

        if (Buttons.Small($"{Icons.Plus} Add##add"))
        {
            page.Add(path, SettingsWhat(path));
            ids.Add(_settingsNextItemId++);
        }

        ImGui.TreePop();
    }

    /// <summary>An item that is a class, named by its key's name, or else the first text or key of its own it holds, or by its place.</summary>
    private static string SettingsItemTitle(SettingsMember member, JsonNode? item, int at)
    {
        if (item is JsonObject members && member.Object is { } shape)
        {
            foreach (SettingsMember held in shape.Members.Where(held => held.Kind is SettingsValueKind.Text or SettingsValueKind.Key && !held.IsList).OrderByDescending(held => held.KeyName))
            {
                if (members[held.Name] is JsonValue value && value.TryGetValue(out string? text) && !string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }
        }

        return $"Item {(at + 1).ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>One value's box, <paramref name="width"/> wide: text, a whole number or a number, a vector's numbers, a choice of an enum's names, or a switch.</summary>
    private static void DrawSettingsBox(SettingsPageViewModel page, SettingsMember member, string path, JsonNode? node, float width)
    {
        switch (member.Kind)
        {
            case SettingsValueKind.Bool:
            {
                bool value = node is JsonValue held && held.TryGetValue(out bool switched) && switched;
                if (ImGui.Checkbox("##value", ref value))
                {
                    page.Set(path, JsonValue.Create(value), SettingsWhat(path));
                }

                return;
            }

            case SettingsValueKind.Text:
            {
                string text = node is JsonValue held && held.TryGetValue(out string? said) ? said ?? string.Empty : string.Empty;
                ImGui.SetNextItemWidth(width);
                if (ImGui.InputText("##value", ref text, SettingsTextLimit))
                {
                    page.Set(path, JsonValue.Create(text), SettingsWhat(path));
                }

                return;
            }

            case SettingsValueKind.Enum:
            {
                // A value no member's name covers is kept as its number.
                string current = node is not JsonValue held ? string.Empty
                    : held.TryGetValue(out string? named) ? named ?? string.Empty
                    : held.ToJsonString();
                ImGui.SetNextItemWidth(width);
                if (ImGui.BeginCombo("##value", Words.Of(current)))
                {
                    foreach (string choice in member.Choices)
                    {
                        if (Buttons.Selectable(Words.Of(choice), choice == current) && choice != current)
                        {
                            page.Set(path, JsonValue.Create(choice), SettingsWhat(path));
                        }
                    }

                    ImGui.EndCombo();
                }

                return;
            }

            case SettingsValueKind.Key:
            {
                // The names the list that makes these keys has now, as its page is edited.
                string current = node is JsonValue held && held.TryGetValue(out string? named) ? named ?? string.Empty : string.Empty;
                ImGui.SetNextItemWidth(width);
                if (ImGui.BeginCombo("##value", current.Length == 0 && member.Nullable ? "None" : current))
                {
                    // A key its type lets be left out, a key struct's T?, is none as null.
                    if (member.Nullable && Buttons.Selectable("None", current.Length == 0) && current.Length > 0)
                    {
                        page.Set(path, null, SettingsWhat(path));
                    }

                    foreach (string choice in member.KeyOf is { } of ? page.KeyNames(of) ?? [] : [])
                    {
                        if (Buttons.Selectable(choice, choice == current) && choice != current)
                        {
                            page.Set(path, JsonValue.Create(choice), SettingsWhat(path));
                        }
                    }

                    ImGui.EndCombo();
                }

                return;
            }

            case SettingsValueKind.Vector2 or SettingsValueKind.Vector3 or SettingsValueKind.Vector4 or SettingsValueKind.Quaternion:
                DrawSettingsVector(page, member, path, node as JsonArray, width);
                return;

            case SettingsValueKind.Float or SettingsValueKind.Double:
            {
                double value = SettingsNumber(node);
                ImGui.SetNextItemWidth(width);
                if (ImGui.InputDouble("##value", ref value, 0d, 0d, "%g"))
                {
                    page.Set(path, JsonValue.Create(SettingsBound(member, value)), SettingsWhat(path));
                }

                return;
            }

            default:
                DrawSettingsWhole(page, member, path, node, width);
                return;
        }
    }

    /// <summary>A whole number's box, kept within its type and its range.</summary>
    private static void DrawSettingsWhole(SettingsPageViewModel page, SettingsMember member, string path, JsonNode? node, float width)
    {
        (double least, double most) = member.Kind switch
        {
            SettingsValueKind.SByte => ((double)sbyte.MinValue, (double)sbyte.MaxValue),
            SettingsValueKind.Byte => (byte.MinValue, byte.MaxValue),
            SettingsValueKind.Short => (short.MinValue, short.MaxValue),
            SettingsValueKind.UShort => (ushort.MinValue, ushort.MaxValue),
            SettingsValueKind.Int => (int.MinValue, int.MaxValue),
            SettingsValueKind.UInt => (uint.MinValue, uint.MaxValue),
            SettingsValueKind.ULong => (0d, ulong.MaxValue),
            _ => (long.MinValue, long.MaxValue),
        };

        // A number past an int's is typed as text, which Dear ImGui's int box cannot hold.
        ImGui.SetNextItemWidth(width);
        if (most <= int.MaxValue && least >= int.MinValue)
        {
            int value = (int)Math.Clamp(SettingsNumber(node), least, most);
            if (ImGui.InputInt("##value", ref value, 0, 0))
            {
                page.Set(path, JsonValue.Create((long)Math.Clamp(SettingsBound(member, value), least, most)), SettingsWhat(path));
            }

            return;
        }

        string typed = node?.ToJsonString() ?? "0";
        if (ImGui.InputText("##value", ref typed, 32, ImGuiInputTextFlags.CharsDecimal))
        {
            if (member.Kind == SettingsValueKind.ULong && ulong.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out ulong large))
            {
                page.Set(path, JsonValue.Create(large), SettingsWhat(path));
            }
            else if (long.TryParse(typed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole))
            {
                page.Set(path, JsonValue.Create((long)Math.Clamp(SettingsBound(member, whole), least, most)), SettingsWhat(path));
            }
        }
    }

    /// <summary>A vector's numbers, a box each after its axis, side by side.</summary>
    private static void DrawSettingsVector(SettingsPageViewModel page, SettingsMember member, string path, JsonArray? numbers, float width)
    {
        string[] axes = member.Kind switch
        {
            SettingsValueKind.Vector2 => ["X", "Y"],
            SettingsValueKind.Vector3 => ["X", "Y", "Z"],
            _ => ["X", "Y", "Z", "W"],
        };

        float spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        float each = (width - (spacing * (axes.Length - 1))) / axes.Length;
        for (int at = 0; at < axes.Length; at++)
        {
            if (at > 0)
            {
                ImGui.SameLine(0f, spacing);
            }

            double value = SettingsNumber(numbers is not null && at < numbers.Count ? numbers[at] : null);
            ImGui.PushID(at);
            ImGui.SetNextItemWidth(Axis(axes[at], each));
            if (ImGui.InputDouble(axes[at], ref value, 0d, 0d, "%g"))
            {
                var changed = new JsonArray();
                for (int axis = 0; axis < axes.Length; axis++)
                {
                    changed.Add((JsonNode)JsonValue.Create(axis == at ? value : SettingsNumber(numbers is not null && axis < numbers.Count ? numbers[axis] : null)));
                }

                page.Set(path, changed, SettingsWhat(path));
            }

            ImGui.PopID();
        }
    }

    /// <summary>A number a value holds, however it was read: zero for none.</summary>
    private static double SettingsNumber(JsonNode? node)
    {
        if (node is not JsonValue value)
        {
            return 0d;
        }

        return value.TryGetValue(out double number) ? number
            : value.TryGetValue(out long whole) ? whole
            : value.TryGetValue(out ulong large) ? large
            : value.TryGetValue(out int small) ? small
            : 0d;
    }

    /// <summary>A number kept within the range its member's attribute gives.</summary>
    private static double SettingsBound(SettingsMember member, double value) =>
        Math.Clamp(value, member.Minimum ?? double.MinValue, member.Maximum ?? double.MaxValue);

    /// <summary>What an edit at <paramref name="path"/> is called in the undo: its members' names, the items' numbers left out.</summary>
    private static string SettingsWhat(string path) => string.Join(
        '.',
        path.Split('/').Where(part => !int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _)));

    /// <summary>The identities of a list's items, as many as it has: made again where it has another number than they.</summary>
    private List<int> SettingsItemIds(string list, int count)
    {
        if (!_settingsItemIds.TryGetValue(list, out List<int>? ids) || ids.Count != count)
        {
            ids = [.. Enumerable.Range(0, count).Select(_ => _settingsNextItemId++)];
            _settingsItemIds[list] = ids;
        }

        return ids;
    }
}
