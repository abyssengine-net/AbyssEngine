using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The list a slot's pick button opens: under the slot — over it where there is no room below — as
/// wide as the slot within bounds, a search box first that has the keyboard, then the empty choice and
/// every other, each row the file's picture or its kind's icon, its name, and its folder dimmed on
/// the right; a skeleton's bones as a tree. See <see cref="SlotPicker"/>.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>How many rows the list shows before it scrolls.</summary>
    private const int PickerRows = 14;

    /// <summary>The list open, and which slot's: the library's id of its popup.</summary>
    private (uint Popup, SlotPicker List, bool Above, Dictionary<string, AssetEntryViewModel> Files)? _slotList;

    /// <summary>The search box is given the keyboard again on the next frame, after a click elsewhere in the list.</summary>
    private bool _slotListRefocus;

    /// <summary>
    /// The slot's list, drawn while it is open: its popup <c>##choices</c> in the current id's scope,
    /// which the pick button opens. What is picked — a key, empty for the empty choice — or null.
    /// </summary>
    /// <param name="id">The slot's id, which its rows' places are recorded under.</param>
    /// <param name="slot">Where the slot's box and button are, together.</param>
    /// <param name="icon">The slot's icon, which a choice that is not a file of the project is drawn with.</param>
    /// <param name="feed">Gives the list the slot's choices, each frame it is open.</param>
    /// <param name="empty">What the slot calls holding nothing, or null where it cannot be emptied.</param>
    /// <param name="held">The key the slot holds, marked; null for none.</param>
    /// <param name="nested">Whether the choices are shown as a tree.</param>
    /// <param name="nothing">What the list says where there is nothing to pick: none in the project, or the scene.</param>
    /// <param name="treeIcon">The icon each row of a tree is drawn with, or null for none, as a skeleton's bones have.</param>
    private unsafe string? DrawPicker(string id, (Vector2 Min, Vector2 Max) slot, string icon, Action<SlotPicker> feed, string? empty, string? held, bool nested, string nothing, string? treeIcon = null)
    {
        uint popup = ImGui.GetID("##choices");
        if (!ImGui.IsPopupOpen("##choices"))
        {
            if (_slotList is { } closed && closed.Popup == popup)
            {
                _slotList = null;
            }

            return null;
        }

        float frame = ImGui.GetFrameHeight();
        ImGuiStylePtr style = ImGui.GetStyle();
        ImGuiViewportPtr view = ImGui.GetWindowViewport();
        Vector2 workMin = view.WorkPos;
        Vector2 workMax = view.WorkPos + view.WorkSize;
        float width = Math.Min(Math.Clamp(slot.Max.X - slot.Min.X, frame * 14.5f, frame * 22f), view.WorkSize.X - (style.WindowPadding.X * 2f));

        if (_slotList is not { } open || open.Popup != popup)
        {
            var list = new SlotPicker(nested, empty, held);
            feed(list);
            var files = new Dictionary<string, AssetEntryViewModel>(StringComparer.Ordinal);
            foreach (AssetEntryViewModel entry in _editor.Project.Entries)
            {
                if (entry.AssetPath is { } asset)
                {
                    files.TryAdd(asset, entry);
                }
            }

            // Over the slot where the list at its tallest has no room under it, and room over it.
            float tallest = ListHeight(Math.Min(list.Rows.Count, PickerRows), frame, style);
            bool above = slot.Max.Y + tallest > workMax.Y && slot.Min.Y - tallest >= workMin.Y;
            open = (popup, list, above, files);
            _slotList = open;
            _slotListRefocus = true;
        }

        SlotPicker picker = open.List;
        feed(picker);
        IReadOnlyList<SlotRow> rows = picker.Rows;
        int visible = Math.Clamp(Math.Max(rows.Count, 1), 1, PickerRows);
        float height = ListHeight(visible, frame, style);
        float x = Math.Clamp(slot.Min.X, workMin.X, Math.Max(workMin.X, workMax.X - width));
        float y = open.Above ? slot.Min.Y - height - 2f : slot.Max.Y + 2f;
        ImGui.SetNextWindowPos(new Vector2(x, y), ImGuiCond.Always);
        if (!ImGui.BeginPopup("##choices", ImGuiWindowFlags.NoMove))
        {
            return null;
        }

        string? picked = null;
        float inner = width - (style.WindowPadding.X * 2f);

        // The search, which has the keyboard while the list is open.
        if (_slotListRefocus || ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
            _slotListRefocus = false;
        }

        ImGui.SetNextItemWidth(inner);
        string search = picker.Search;
        bool entered = ImGui.InputTextWithHint("##search", $"{Icons.MagnifyingGlass} Search", ref search, 256, ImGuiInputTextFlags.EnterReturnsTrue);
        _inspectorPlaces[$"{id}:search"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        picker.Search = search;

        bool moved = false;
        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow))
        {
            picker.Move(1);
            moved = true;
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.UpArrow))
        {
            picker.Move(-1);
            moved = true;
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.PageDown))
        {
            picker.Move(PickerRows - 1);
            moved = true;
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.PageUp))
        {
            picker.Move(1 - PickerRows);
            moved = true;
        }
        else if (nested && search.Length == 0 && ImGui.IsKeyPressed(ImGuiKey.RightArrow))
        {
            picker.Right();
            moved = true;
        }
        else if (nested && search.Length == 0 && ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
        {
            picker.Left();
            moved = true;
        }

        if (entered || ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter))
        {
            if (picker.HotKey is { } key)
            {
                picked = key;
                ImGui.CloseCurrentPopup();
            }
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            ImGui.CloseCurrentPopup();
        }

        rows = picker.Rows;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, 0f));
        if (ImGui.BeginChild("##list", new Vector2(inner, visible * frame)))
        {
            picked ??= DrawPickerRows(id, picker, rows, icon, treeIcon, open.Files, frame, moved || ImGui.IsWindowAppearing());
            if (rows.All(row => row.Kind != SlotRowKind.Choice))
            {
                Said(picker.Choices.Count == 0 ? nothing : "No match");
            }
        }

        ImGui.EndChild();
        ImGui.PopStyleVar();

        // A row clicked is in the list's scroll, which the library does not close the popup for.
        if (picked is not null)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
        return picked;
    }

    /// <summary>How tall the list's popup is with <paramref name="rows"/> rows showing.</summary>
    private static float ListHeight(int rows, float frame, ImGuiStylePtr style) =>
        (style.WindowPadding.Y * 2f) + frame + style.ItemSpacing.Y + (rows * frame);

    /// <summary>The rows the list's scroll shows; what a click picked, or null.</summary>
    private unsafe string? DrawPickerRows(string id, SlotPicker picker, IReadOnlyList<SlotRow> rows, string icon, string? treeIcon, Dictionary<string, AssetEntryViewModel> files, float frame, bool showHot)
    {
        string? picked = null;
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImGuiStylePtr style = ImGui.GetStyle();
        uint text = ImGui.GetColorU32(ImGuiCol.Text);
        uint faint = ImGui.GetColorU32(FaintText);
        uint found = ImGui.GetColorU32(FoundColor);
        float gap = style.ItemInnerSpacing.X;
        float indent = frame * 0.7f;
        bool tree = picker.Nested && picker.Search.Length == 0;
        bool pointerMoved = ImGui.GetIO().MouseDelta != Vector2.Zero;

        ImGuiListClipperPtr clipper = new(ImGuiNative.ImGuiListClipper_ImGuiListClipper());
        try
        {
            clipper.Begin(rows.Count, frame);
            if (showHot && picker.Hot >= 0)
            {
                clipper.IncludeItemByIndex(picker.Hot);
            }

            while (clipper.Step())
            {
                for (int at = clipper.DisplayStart; at < clipper.DisplayEnd; at++)
                {
                    SlotRow row = rows[at];
                    Vector2 min = ImGui.GetCursorScreenPos();
                    float right = min.X + ImGui.GetContentRegionAvail().X;
                    float middle = min.Y + ((frame - ImGui.GetTextLineHeight()) / 2f);
                    if (row.Kind == SlotRowKind.Heading)
                    {
                        // A group's heading, as the list's SeparatorText drew it: its name, a line after.
                        string heading = row.Heading ?? string.Empty;
                        draw.AddText(new Vector2(min.X + style.FramePadding.X, middle), faint, heading);
                        float after = min.X + style.FramePadding.X + ImGui.CalcTextSize(heading).X + gap;
                        draw.AddLine(new Vector2(after, min.Y + (frame / 2f)), new Vector2(right, min.Y + (frame / 2f)), ImGui.GetColorU32(ImGuiCol.Separator));
                        ImGui.Dummy(new Vector2(right - min.X, frame));
                        continue;
                    }

                    string key = row.Key ?? string.Empty;
                    bool held = row.Kind == SlotRowKind.Choice && key == picker.Held;
                    ImGui.PushID(at);
                    bool clicked = Buttons.Selectable("##row", held, ImGuiSelectableFlags.AllowOverlap, new Vector2(0f, frame));
                    (Vector2 rowMin, Vector2 rowMax) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                    _inspectorPlaces[row.Kind == SlotRowKind.Empty ? $"{id}:{picker.EmptyName}" : $"{id}:{key}"] = (rowMin, rowMax);
                    if (ImGui.IsItemHovered() && pointerMoved)
                    {
                        picker.Hot = at;
                    }

                    if (at == picker.Hot)
                    {
                        draw.AddRectFilled(rowMin, rowMax, ImGui.GetColorU32(ImGuiCol.HeaderHovered), style.FrameRounding);
                        if (showHot && !ImGui.IsRectVisible(rowMin, rowMax))
                        {
                            ImGui.SetScrollHereY(rowMin.Y < ImGui.GetWindowPos().Y ? 0f : 1f);
                        }
                    }

                    float cursor = min.X + style.FramePadding.X;
                    bool folded = false;
                    if (tree && row.Kind == SlotRowKind.Choice)
                    {
                        // The caret that opens and folds a branch, over the row, taking its clicks.
                        cursor += row.Level * indent;
                        if (row.Branch)
                        {
                            ImGui.SetCursorScreenPos(new Vector2(cursor - (gap / 2f), min.Y));
                            if (ImGui.InvisibleButton("##fold", new Vector2(indent + gap, frame)))
                            {
                                picker.Fold(key);
                                _slotListRefocus = true;
                                folded = true;
                            }

                            _inspectorPlaces[$"{id}:fold:{key}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                            draw.AddText(new Vector2(cursor, middle), faint, row.Open ? Icons.CaretDown : Icons.CaretRight);
                        }

                        cursor += indent;
                    }
                    else if (tree)
                    {
                        cursor += indent;
                    }

                    // The file's picture, or its kind's icon in its color; a bone has none, an entity its cube.
                    if (picker.Nested)
                    {
                        if (treeIcon is not null && row.Kind == SlotRowKind.Choice)
                        {
                            draw.AddText(new Vector2(cursor, middle), text, treeIcon);
                            cursor += ImGui.CalcTextSize(treeIcon).X + gap;
                        }
                    }
                    else
                    {
                        float side = frame - 4f;
                        if (row.Kind == SlotRowKind.Empty)
                        {
                            draw.AddRectFilled(new Vector2(cursor, min.Y + 2f), new Vector2(cursor + side, min.Y + 2f + side), ImGui.GetColorU32(ImGuiCol.FrameBg), style.FrameRounding);
                        }
                        else if (!(files.TryGetValue(key, out AssetEntryViewModel? file) && Thumbnail(draw, _editor.Project, file, new Vector2(cursor, min.Y + 2f), side, cut: false)))
                        {
                            (string glyph, uint color) = file is not null ? (IconOf(file), IconColorOf(file, text)) : PartIcon(key, icon, text);
                            float across = ImGui.CalcTextSize(glyph).X;
                            draw.AddText(new Vector2(cursor + ((side - across) / 2f), middle), color, glyph);
                        }

                        cursor += side + gap;
                    }

                    // The name: a prefix every name shares dimmed, what the search matched lit; then the
                    // folder, dimmed, cut from its start to fit; then the mark of what the slot holds.
                    float tick = held ? ImGui.CalcTextSize(Icons.Check).X + gap : 0f;
                    float end = right - style.FramePadding.X - tick;
                    if (row.Kind == SlotRowKind.Empty)
                    {
                        draw.AddText(new Vector2(cursor, middle), text, picker.EmptyName ?? string.Empty);
                    }
                    else if (row.Choice is { } choice)
                    {
                        float named = DrawPickedName(draw, new Vector2(cursor, middle), end - cursor, choice.Name, picker, text, faint, found);
                        float from = cursor + named + (gap * 2f);
                        if (!tree && choice.Folder.Length > 0 && end - from > frame * 2f)
                        {
                            string folder = FitFromStart(choice.Folder, end - from);
                            draw.AddText(new Vector2(end - ImGui.CalcTextSize(folder).X, middle), faint, folder);
                        }
                    }

                    if (held)
                    {
                        draw.AddText(new Vector2(right - style.FramePadding.X - ImGui.CalcTextSize(Icons.Check).X, middle), found, Icons.Check);
                    }

                    ImGui.PopID();
                    if (clicked && !folded)
                    {
                        picked = key;
                    }
                }
            }
        }
        finally
        {
            clipper.Destroy();
        }

        return picked;
    }

    /// <summary>
    /// A choice's name at <paramref name="at"/>, no wider than <paramref name="room"/>, cut with an
    /// ellipsis where it is wider: the prefix every name shares faint, the words searched for lit.
    /// How wide it was drawn.
    /// </summary>
    private static float DrawPickedName(ImDrawListPtr draw, Vector2 at, float room, string name, SlotPicker picker, uint text, uint faint, uint found)
    {
        var lit = new bool[name.Length];
        foreach ((int start, int length) in picker.Matched(name))
        {
            for (int each = start; each < start + length && each < name.Length; each++)
            {
                lit[each] = true;
            }
        }

        int dim = picker.SharedPrefix.Length > 0 && name.StartsWith(picker.SharedPrefix, StringComparison.Ordinal) ? picker.SharedPrefix.Length : 0;
        float whole = ImGui.CalcTextSize(name).X;
        float ellipsis = whole > room ? ImGui.CalcTextSize(NameLines.Ellipsis).X : 0f;
        float limit = room - ellipsis;
        float x = at.X;
        int from = 0;
        while (from < name.Length)
        {
            bool on = lit[from];
            bool dimmed = from < dim;
            int to = from;
            while (to < name.Length && lit[to] == on && (to < dim) == dimmed)
            {
                to++;
            }

            string run = name[from..to];
            float across = ImGui.CalcTextSize(run).X;
            if (x + across - at.X > limit)
            {
                // The last that fits of this run, then the ellipsis.
                int fit = run.Length;
                while (fit > 0 && ImGui.CalcTextSize(run[..fit]).X + x - at.X > limit)
                {
                    fit--;
                }

                draw.AddText(new Vector2(x, at.Y), on ? found : dimmed ? faint : text, run[..fit]);
                x += ImGui.CalcTextSize(run[..fit]).X;
                draw.AddText(new Vector2(x, at.Y), faint, NameLines.Ellipsis);
                return x + ellipsis - at.X;
            }

            draw.AddText(new Vector2(x, at.Y), on ? found : dimmed ? faint : text, run);
            x += across;
            from = to;
        }

        return x - at.X;
    }

    /// <summary><paramref name="text"/> cut from its start to fit <paramref name="width"/>, an ellipsis first where it is cut.</summary>
    private static string FitFromStart(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width)
        {
            return text;
        }

        for (int from = 1; from < text.Length; from++)
        {
            string cut = NameLines.Ellipsis + text[from..];
            if (ImGui.CalcTextSize(cut).X <= width)
            {
                return cut;
            }
        }

        return NameLines.Ellipsis;
    }

    /// <summary>
    /// What a choice that is no file of the project is drawn as: a model's material sky, its clip in
    /// the clips' color, its mesh in the prefabs' teal, as the Project panel draws a model's parts; a
    /// slice of an image, or a choice built in, by the slot's own icon.
    /// </summary>
    private static (string Glyph, uint Color) PartIcon(string key, string icon, uint text)
    {
        if (!key.Contains('#', StringComparison.Ordinal) || key.Contains(SpriteImageRow.SliceMark, StringComparison.Ordinal))
        {
            return (icon, text);
        }

        return icon switch
        {
            Icons.Sphere => (icon, ImGui.GetColorU32(MaterialColor)),
            Icons.FilmStrip => (icon, ImGui.GetColorU32(ClipColor)),
            Icons.Cube or Icons.CubeTransparent => (icon, ImGui.GetColorU32(PrefabColor)),
            _ => (icon, text),
        };
    }
}
