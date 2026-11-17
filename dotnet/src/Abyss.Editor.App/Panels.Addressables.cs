using System.Numerics;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// Window ▸ Addressables: the groups of the game's addressable files and what each holds.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>Window ▸ Addressables, as Dear ImGui knows its window.</summary>
    internal const string AddressablesTitle = "Addressables";

    /// <summary>Where each of the Addressables window's controls was drawn this frame, for a test to find.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _addressablePlaces = new(StringComparer.Ordinal);

    private bool _addressablesOpen;
    private bool _addressablesFocus;

    /// <summary>Whether the Addressables window was drawn this frame.</summary>
    internal bool AddressablesShown { get; private set; }

    /// <summary>Where the Addressables window's controls were drawn this frame: <c>search</c>, <c>row:0</c>…</summary>
    internal IReadOnlyDictionary<string, (Vector2 Min, Vector2 Max)> AddressablePlaces => _addressablePlaces;

    /// <summary>Opens Window ▸ Addressables, or brings it forward.</summary>
    internal void OpenAddressables()
    {
        _addressablesOpen = true;
        _addressablesFocus = true;
    }

    /// <summary>
    /// Window ▸ Addressables: every addressable file, by its address, with its file and its labels,
    /// searched by any of them; an address two files have in amber. Clicking a row shows its file in
    /// the Project panel, where its inspector changes it.
    /// </summary>
    /// <remarks>
    /// A window of its own, as Build Settings is: centered the first time, wherever it was left after.
    /// </remarks>
    private void DrawAddressables()
    {
        AddressablesShown = false;
        _addressablePlaces.Clear();

        if (!_addressablesOpen)
        {
            return;
        }

        float em = ImGui.GetFontSize();
        ImGui.SetNextWindowSize(new Vector2(em * 40f, em * 24f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().GetCenter(), ImGuiCond.FirstUseEver, new Vector2(0.5f));
        if (_addressablesFocus)
        {
            _addressablesFocus = false;
            ImGui.SetNextWindowFocus();
        }

        bool open = true;
        bool visible = ImGui.Begin($"{Icons.Tag} {AddressablesTitle}###{AddressablesTitle}", ref open, ImGuiWindowFlags.NoCollapse);
        if (visible)
        {
            PlatformFrames.LeaveSizingToThePlatform();
            Helped(AddressablesTitle);
        }
        if (!open)
        {
            _addressablesOpen = false;
        }

        if (visible)
        {
            AddressablesShown = true;
            DrawAddressableRows(_editor.Addressables);
        }

        ImGui.End();
    }

    /// <summary>What a drag of an addressable row is called to the library: the path dragged is <see cref="_draggingAddress"/>.</summary>
    private const string AddressPayload = "abyss-address-row";

    /// <summary>The groups folded away in Window ▸ Addressables, by name.</summary>
    private readonly HashSet<string> _groupsFolded = new(StringComparer.Ordinal);

    /// <summary>The addressable folders whose files are folded away there, by path.</summary>
    private readonly HashSet<string> _foldersFolded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The addressable row being dragged onto a group, by its path; null for none.</summary>
    private string? _draggingAddress;

    /// <summary>The group being renamed where its name is, and what is typed; null while none is.</summary>
    private (string Group, string Text)? _renamingGroup;

    /// <summary>
    /// The groups: New Group and the search along the top, and each group a band — its name, its pack
    /// on the right, an add-on's said — folding what is in it away, which takes a row or a Project
    /// file dropped on it, and whose right-click renames it where its name is, makes it an add-on or
    /// deletes it. A row is dragged by its address; a folder's files are under it, grayed, as they go
    /// where it goes.
    /// </summary>
    private unsafe void DrawAddressableRows(AddressablesViewModel addressables)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        IReadOnlyList<AddressGroup> groups = addressables.Groups;
        string count = $"{groups.Count:N0} {(groups.Count == 1 ? "group" : "groups")} · {addressables.Count:N0} addressable";

        if (Buttons.Text($"{Icons.Plus} New Group") && addressables.NewGroup() is { } made)
        {
            _groupsFolded.Remove(made);
            _renamingGroup = (made, made);
        }

        _addressablePlaces["new-group"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        // Every pack built again beside the game's executable, which is not: what a group's content
        // or a scene changed needs, at a pack build's pace.
        string? whyNot = _editor.WhyNotBuildPacks;
        ImGui.BeginDisabled(whyNot is not null);
        if (Buttons.Text($"{Icons.Package} Build Packs"))
        {
            _editor.BuildPacks();
        }

        ImGui.EndDisabled();
        _addressablePlaces["build-packs"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNot ?? $"Build every pack again into {GameBuilder.PacksFor(_editor.Project.Home)}, beside the game's executable, which is not built again");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(MathF.Max(40f, ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(count).X - style.ItemSpacing.X));
        string search = addressables.Search;
        if (ImGui.InputTextWithHint("##search", $"{Icons.MagnifyingGlass} Search by address, file, label or group", ref search, SearchLimit))
        {
            addressables.Search = search;
        }

        _addressablePlaces["search"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();
        Dim(count);

        ImGui.PushTextWrapPos(0f);
        if (addressables.Problem is { } why)
        {
            Said(why, WarningColor);
        }

        // How the packs' build is going, or what the last one made; Build Settings' Last Build says all of it.
        if (_editor.Pack.Status is { } building)
        {
            Dim(building);
        }
        else if (_editor.Pack.Last is { Written: null } failed)
        {
            Said($"The packs were not made: {string.Join("; ", failed.Notes)}", WarningColor);
        }
        else if (_editor.Pack.Last is { Packs.Count: > 0 } last)
        {
            double size = last.Packs.Sum(pack => pack.Written.Stored) / 1048576.0;
            Dim($"Last built: {last.Packs.Count} {(last.Packs.Count == 1 ? "pack" : "packs")}, {size:F1} MB, into {System.IO.Path.GetDirectoryName(last.File)}; Build Settings says what each holds");
            _addressablePlaces["built"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        ImGui.PopTextWrapPos();

        ImGui.BeginChild("##groups", Vector2.Zero);
        string? shown = null;
        bool folder = false;
        Action? later = null;

        foreach (AddressGroup group in groups)
        {
            ImGui.PushID(group.Name);
            later ??= GroupBand(addressables, group);

            if (!_groupsFolded.Contains(group.Name))
            {
                if (group.Rows.Count == 0)
                {
                    Dim(group.IsDefault
                        ? "    Nothing yet: tick Addressable in an asset's or a folder's inspector."
                        : "    Nothing yet: drag a row or a file from the Project panel onto it.");
                }

                foreach (AddressRow row in group.Rows)
                {
                    (string? picked, bool isFolder) = AddressRowDrawn(row, depth: 0);
                    if (picked is not null)
                    {
                        (shown, folder) = (picked, isFolder);
                    }
                }
            }

            ImGui.PopID();
        }

        ImGui.EndChild();

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) && ImGui.GetDragDropPayload().NativePtr == null)
        {
            _draggingAddress = null;
        }

        later?.Invoke();
        if (shown is not null && (folder ? _editor.Project.ShowFolder(shown) : _editor.Project.ShowFile(shown)))
        {
            Show(Project);
        }
    }

    /// <summary>
    /// A group's band: its fold arrow, its name — or the box it is renamed in — and its pack, a drop
    /// target for a row or Project files, and its menu. What a click asks for is given back to be done
    /// once everything is drawn.
    /// </summary>
    private unsafe Action? GroupBand(AddressablesViewModel addressables, AddressGroup group)
    {
        Action? later = null;
        ImGuiStylePtr style = ImGui.GetStyle();
        Vector2 min = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight());
        bool folded = _groupsFolded.Contains(group.Name);

        if (_renamingGroup is { } renaming && renaming.Group == group.Name)
        {
            string text = renaming.Text;
            ImGui.SetNextItemWidth(size.X);
            if (ImGui.IsWindowAppearing() || !ImGui.IsAnyItemActive())
            {
                ImGui.SetKeyboardFocusHere();
            }

            bool enter = ImGui.InputText("##rename", ref text, NameLimit, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
            _renamingGroup = (group.Name, text);
            _addressablePlaces[$"rename:{group.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (enter || ImGui.IsItemDeactivatedAfterEdit())
            {
                string name = group.Name;
                _renamingGroup = null;
                later = () => addressables.Rename(name, text);
            }
            else if (ImGui.IsKeyPressed(ImGuiKey.Escape))
            {
                _renamingGroup = null;
            }

            return later;
        }

        if (ImGui.InvisibleButton("##band", size))
        {
            if (!_groupsFolded.Add(group.Name))
            {
                _groupsFolded.Remove(group.Name);
            }
        }

        _addressablePlaces[$"group:{group.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        bool hovered = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);

        if (ImGui.BeginDragDropTarget())
        {
            if (ImGui.AcceptDragDropPayload(AddressPayload).NativePtr != null && _draggingAddress is { } moved)
            {
                string into = group.Name;
                later = () => addressables.Move(moved, into);
            }

            if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null && _dragging is { } items)
            {
                string into = group.Name;
                List<string> paths = [.. items.Select(_editor.Project.AssetPathOf).OfType<string>()];
                later = () =>
                {
                    foreach (string path in paths)
                    {
                        addressables.Add(path, into);
                    }
                };
            }

            ImGui.EndDragDropTarget();
        }

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        uint fill = ImGui.GetColorU32(hovered ? ImGuiCol.HeaderHovered : ImGuiCol.TableHeaderBg);
        draw.AddRectFilled(min, min + size, fill, style.FrameRounding);
        float y = min.Y + style.FramePadding.Y;
        string title = $"{(folded ? Icons.CaretRight : Icons.CaretDown)}  {Icons.Folder} {group.Name}";
        draw.AddText(new Vector2(min.X + style.FramePadding.X, y), ImGui.GetColorU32(ImGuiCol.Text), title);
        string note = group.IsDefault ? $"main pack · {group.Pack}" : group.AddOn ? $"add-on · {AddOnFiles(group)}" : group.Pack;
        float width = ImGui.CalcTextSize(note).X;
        draw.AddText(new Vector2(min.X + size.X - style.FramePadding.X - width, y), ImGui.GetColorU32(ImGuiCol.TextDisabled), note);

        if (ImGui.BeginPopupContextItem("##group-menu"))
        {
            if (Menus.Item("New Group", Icons.Plus))
            {
                later = () =>
                {
                    if (addressables.NewGroup() is { } made)
                    {
                        _renamingGroup = (made, made);
                    }
                };
            }

            _addressablePlaces["menu:New Group"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (Menus.Item("Rename", Icons.PencilSimple, enabled: !group.IsDefault))
            {
                _renamingGroup = (group.Name, group.Name);
            }

            _addressablePlaces["menu:Rename"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (Menus.Item("Add-on", Icons.PuzzlePiece, selected: group.AddOn, enabled: !group.IsDefault))
            {
                string marked = group.Name;
                bool addOn = !group.AddOn;
                later = () => addressables.SetAddOn(marked, addOn);
            }

            _addressablePlaces["menu:Add-on"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(group.IsDefault
                ? "The default group is the main pack's: what is in it ships with the game's scenes"
                : $"Built apart from the game, into {System.IO.Path.GetFileName(PackBuilder.AddOnsBeside(GameBuilder.FolderFor(_editor.Project.Home)))} beside it, for the game to attach once it has it: downloaded, put beside it by a store, or given");
            ImGui.Separator();
            if (Menus.Item("Delete", Icons.Trash, enabled: !group.IsDefault))
            {
                string gone = group.Name;
                later = () => addressables.Delete(gone);
            }

            _addressablePlaces["menu:Delete"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (group.IsDefault)
            {
                Tooltips.ForItem("The default group is the main pack's: what is in it ships with the game's scenes");
            }

            ImGui.EndPopup();
        }

        return later;
    }

    /// <summary>
    /// One addressable row — its address, an amber one where another file has it, its file and its
    /// labels — dragged onto a group to move it there; a folder's with its files under it, grayed.
    /// </summary>
    /// <returns>The file or folder a click on it shows, and whether it is a folder; null for none.</returns>
    private (string? Shown, bool Folder) AddressRowDrawn(AddressRow row, int depth)
    {
        (string? Shown, bool Folder) shown = (null, false);
        ImGuiStylePtr style = ImGui.GetStyle();
        float indent = depth * ImGui.GetFontSize() * 1.5f;
        float column = ImGui.GetContentRegionAvail().X;
        bool folded = row.Folder && _foldersFolded.Contains(row.Path);

        ImGui.PushID(row.Path);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + indent);
        string arrow = row.Folder ? $"{(folded ? Icons.CaretRight : Icons.CaretDown)} {Icons.Folder} " : string.Empty;
        ImGui.BeginDisabled(depth > 0);
        if (Buttons.Selectable($"##row", false, ImGuiSelectableFlags.AllowOverlap, new Vector2(column - indent, 0f)))
        {
            if (row.Folder && ImGui.GetMousePos().X < ImGui.GetItemRectMin().X + ImGui.CalcTextSize(arrow).X)
            {
                if (!_foldersFolded.Add(row.Path))
                {
                    _foldersFolded.Remove(row.Path);
                }
            }
            else
            {
                shown = (row.Path, row.Folder);
            }
        }

        ImGui.EndDisabled();
        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        _addressablePlaces[$"row:{row.Path}"] = (min, max);

        if (depth == 0 && ImGui.BeginDragDropSource())
        {
            _draggingAddress = row.Path;
            ImGui.SetDragDropPayload(AddressPayload, IntPtr.Zero, 0);
            ImGui.TextUnformatted($"{Icons.Tag} {row.Address}");
            ImGui.EndDragDropSource();
        }

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        uint text = ImGui.GetColorU32(depth > 0 ? ImGuiCol.TextDisabled : ImGuiCol.Text);
        uint dim = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        float y = min.Y;
        float x = min.X + style.FramePadding.X;
        float address = (max.X - min.X) * 0.38f;
        float file = (max.X - min.X) * 0.38f;

        draw.PushClipRect(new Vector2(x, min.Y), new Vector2(min.X + address - style.ItemSpacing.X, max.Y), true);
        draw.AddText(new Vector2(x, y), row.Repeated ? ImGui.GetColorU32(WarningColor) : text, arrow + row.Address);
        draw.PopClipRect();
        draw.PushClipRect(new Vector2(min.X + address, min.Y), new Vector2(min.X + address + file - style.ItemSpacing.X, max.Y), true);
        draw.AddText(new Vector2(min.X + address, y), dim, row.Folder ? $"{row.Path}/ · {row.Inside.Count:N0} {(row.Inside.Count == 1 ? "file" : "files")}" : row.Path);
        draw.PopClipRect();
        draw.PushClipRect(new Vector2(min.X + address + file, min.Y), max, true);
        draw.AddText(new Vector2(min.X + address + file, y), text, string.Join(", ", row.Labels));
        draw.PopClipRect();

        if (row.Repeated)
        {
            Tooltips.ForItem("Another file has this address: a load finds the first by path");
        }

        ImGui.PopID();

        if (!folded)
        {
            foreach (AddressRow inner in row.Inside)
            {
                AddressRowDrawn(inner, depth + 1);
            }
        }

        return shown;
    }

    /// <summary>
    /// What a build writes of an add-on group: its pack, and, where it holds string tables, a pack of
    /// their strings for each language, <c>dialogs-{language}.abypack</c>; a group of tables alone,
    /// those alone.
    /// </summary>
    internal static string AddOnFiles(AddressGroup group)
    {
        IEnumerable<string> paths = group.Rows.SelectMany(row => row.Folder ? row.Inside : [row]).Select(row => row.Path);
        bool tables = false;
        bool others = false;
        foreach (string path in paths)
        {
            bool table = path.EndsWith(Abyss.Core.StringTable.Extension, StringComparison.OrdinalIgnoreCase);
            tables |= table;
            others |= !table;
        }

        string strings = $"{Path.GetFileNameWithoutExtension(group.Pack)}-{{language}}{Path.GetExtension(group.Pack)}";
        return !tables ? group.Pack : others ? $"{group.Pack}, {strings}" : strings;
    }
}
