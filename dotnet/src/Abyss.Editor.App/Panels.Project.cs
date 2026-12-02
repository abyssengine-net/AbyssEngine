using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using Abyss.DearImGui;
using Abyss.Tooling;

namespace Abyss.Editor.App;

/// <summary>
/// The Project panel: the game's folders and files, as a tree and a grid or a list, picked,
/// renamed, dragged, dropped, made, copied and deleted.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// The project browser in two columns: the folder tree on the left, the open folder's contents on the
    /// right.
    /// </summary>
    /// <remarks>
    /// The contents show as icons, folders first, with a slider at the bottom that resizes them and, at
    /// its far left, turns them into a list; the space left of the slider shows the selected item's full
    /// path. Above the contents is the path to the open folder as a button per folder, and beside the
    /// selected item the button that loads it. Folder icons are amber, so a folder among files is seen
    /// before it is read. Only on-screen rows are drawn, icon rows and list lines alike, through the
    /// library's list clipper, as in the Logs panel.
    /// </remarks>
    private void DrawProject()
    {
        ProjectViewModel project = _editor.Project;

        if (!IsOpen(Project))
        {
            return;
        }

        bool visible = BeginPanel(Project);
        _projectVisible = visible;

        // Whether or not it is in front: the Logs panel may be the tab that is.
        _projectDock = ImGui.GetWindowDockID();

        if (!visible)
        {
            ImGui.End();
            return;
        }

        if (Padlock(Project, _editor.Project.IsLocked))
        {
            _editor.Project.IsLocked = !_editor.Project.IsLocked;
        }

        if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
        {
            _filesLast = true;
            _tilesLast = false;
        }

        // The panel's own area, below its tab, which a drag from the desktop lights up.
        Vector2 area = ImGui.GetCursorScreenPos();
        Vector2 areaEnd = area + ImGui.GetContentRegionAvail();

        _projectPlaces.Clear();
        _importing.Clear();
        _gitMarked.Clear();

        // A drag begun here that has ended, on something or on nothing, carries nothing any more.
        if (!Dragging())
        {
            _dragging = null;
            _placing = null;
        }

        _assetRefused = _assetRefusing;
        _assetRefusing = null;

        // A name that started being typed since the last frame: its box takes the keyboard, with the
        // name selected - a file's without its extension, which it keeps - and goes wherever the name
        // is shown: among the contents, or in the tree for a folder the contents do not show.
        bool renameStarts = !ReferenceEquals(project.Renaming, _renameSeen);
        if (renameStarts)
        {
            _renameSeen = project.Renaming;
            _renameSelect = project.Renaming is { } named ? System.Text.Encoding.UTF8.GetByteCount(named.Shown) : -1;
            _renameFocused = null;
        }

        _renameDrawn = false;
        ProjectItemViewModel? naming = renameStarts ? null : project.Renaming;
        bool renameInTree = project.Renaming is { } renaming && !project.Contents.Any(item => ReferenceEquals(item, renaming));

        DrawProjectBar(project);

        Vector2 room = ImGui.GetContentRegionAvail();
        float tree = MathF.Floor(Math.Clamp(_treeWidth, LeastTreeWidth, MathF.Max(LeastTreeWidth, MathF.Min(MostTreeWidth, room.X / 2f))));

        // The tree's rows meet, as the hierarchy's do.
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 0f));
        if (ImGui.BeginChild("##folders", new Vector2(tree, room.Y)))
        {
            _renameAt = null;
            foreach (FolderViewModel top in project.Tops)
            {
                DrawFolderRow(project, top, renameInTree);
            }
            RenameBox(project);
        }

        ImGui.EndChild();
        ImGui.PopStyleVar();

        ImGui.SameLine(0f, 0f);
        DrawTreeSplitter(tree, room.Y);
        ImGui.SameLine(0f, 0f);

        if (ImGui.BeginChild("##right", new Vector2(0f, room.Y)))
        {
            float status = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y;
            ProjectItemViewModel? activated = null;

            if (ImGui.BeginChild("##contents", new Vector2(0f, -status)))
            {
                _renameAt = null;

                _itemLayout = null;
                if (project.Contents.Count == 0)
                {
                    Said(project.Empty);
                }
                else
                {
                    activated = project.IsList ? DrawProjectList(project) : DrawProjectGrid(project);
                }

                RenameBox(project);

                // A click on nothing lets go of what was picked, as it does in the hierarchy, unless
                // Shift or Ctrl is held; and a drag from there is a rectangle, which picks what it
                // touches.
                if (ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !ImGui.IsAnyItemHovered())
                {
                    BeginItemBox(project);
                }

                DragItemBox(project);

                // And a right-click on nothing offers what can be made there, and a paste into it.
                if (ImGui.BeginPopupContextWindow("##space", ImGuiPopupFlags.MouseButtonRight | ImGuiPopupFlags.NoOpenOverItems))
                {
                    MakeItems(project, "New ");
                    ImGui.Separator();
                    PasteItem(project, null);
                    ImGui.Separator();
                    RevealItem(project, null);
                    ImGui.EndPopup();
                }
            }

            ImGui.EndChild();

            // An entity let go of anywhere over the contents but a folder among them: a prefab in the
            // folder open.
            if (_draggingEntity is { } entities)
            {
                PrefabFolderTarget(project.Open, entities);
            }

            // After the items, never among them: opening a folder changes what they are.
            project.Activate(activated);
            DrawProjectStatus(project);
        }

        ImGui.EndChild();

        ProjectKeys(project);
        DrawDeleteQuestion(project);
        DrawGitDiscardQuestion(Project);

        if (project.Hovering.Count > 0)
        {
            DrawDropTarget(project, area, areaEnd);
        }

        ImGui.End();

        // A name that was being typed when the frame began and whose box was not drawn - scrolled
        // out of sight, or the icons turned into a list under it - is given as typed, as a click
        // elsewhere gives it. Not one begun during the frame, whose box is drawn from the next.
        if (naming is not null && !_renameDrawn && ReferenceEquals(project.Renaming, naming))
        {
            project.EndRename(true);
        }

        // After the panel, never inside it: each of these reads the project again, which grows a
        // new tree and new contents in place of the ones just drawn.
        if (_dropped is { } dropped)
        {
            _dropped = null;
            project.Move(dropped.Items, dropped.Into);
        }
    }

    /// <summary>Whether something of the project browser's is being dragged.</summary>
    private static unsafe bool Dragging()
    {
        ImGuiPayloadPtr payload = ImGui.GetDragDropPayload();
        return payload.NativePtr != null && payload.IsDataType(AssetPayload);
    }

    /// <summary>
    /// A press of the left button on the Project panel's empty space, between or after its items:
    /// it lets go of what was picked, unless Shift or Ctrl is held, and holds the button for a
    /// rectangle a drag from there draws; see <see cref="DragItemBox"/>.
    /// </summary>
    /// <remarks>
    /// Nothing is drawn there to hold it, so it is held as a control is, by the library itself; see
    /// <see cref="HeldControl.Hold"/>. Held, the items are not hovered as it passes over them, and a
    /// panel torn off into a window of its own is not moved by the drag; and the panel is brought
    /// forward, as a click on it does, so its keys act on what the rectangle picks.
    /// </remarks>
    private void BeginItemBox(ProjectViewModel project)
    {
        ImGuiIOPtr io = ImGui.GetIO();

        // Shift with Ctrl adds, as a Shift+click with Ctrl is a Shift+click. What was picked is
        // taken before a click lets go of it, for Escape to put back.
        BoxPick how = io.KeyShift ? BoxPick.Add : io.KeyCtrl ? BoxPick.Flip : BoxPick.Alone;
        uint id = ImGui.GetID("##box");
        HeldControl.Hold(id);
        _itemBox = new ItemBox(Scrolled(io.MousePos), [.. project.PickedItems], how, id);

        // A click on a window's empty space brings it forward, which its keys wait for, and holding
        // the press is what stops the library doing it; so it is done here.
        ImGui.SetWindowFocus();

        if (how == BoxPick.Alone)
        {
            project.Picked = null;
        }
    }

    /// <summary>
    /// The rectangle dragged over the Project panel's items from a left press on empty space to the
    /// pointer, kept inside the items' area: what it touches is selected alone, added with Shift, or
    /// toggled with Ctrl, recomputed from the selection at the press whenever it changes. Under
    /// <see cref="ClickSlack"/> pixels it is a click, which has already cleared the selection.
    /// </summary>
    /// <remarks>
    /// It is anchored among the items, not on the screen, so when the pointer is past the top or bottom
    /// and the items scroll toward it, the rectangle grows over what scrolls in, and items scrolled out of
    /// sight stay covered, computed from the layout instead of from what was drawn. Escape restores the
    /// selection at the press and releases the button, which then does nothing until pressed again. It
    /// is drawn within the items' area, as they are.
    /// </remarks>
    private void DragItemBox(ProjectViewModel project)
    {
        if (_itemBox is not { } box)
        {
            return;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) || HeldControl.Id != box.Id)
        {
            if (HeldControl.Id == box.Id)
            {
                HeldControl.LetGo();
            }

            _itemBox = null;
            return;
        }

        HeldControl.KeepHolding(box.Id);

        if (Popups.Escaped())
        {
            project.PickInBox(box.Before, [], BoxPick.Add);
            HeldControl.LetGo();
            _itemBox = null;
            _itemBoxEscaped = true;
            return;
        }

        Vector2 corner = ImGui.GetWindowPos();
        Vector2 end = corner + ImGui.GetWindowSize();

        // Past the top or the bottom, the items scroll toward the pointer, faster the further it is.
        float beyond = io.MousePos.Y < corner.Y ? io.MousePos.Y - corner.Y
            : io.MousePos.Y > end.Y ? io.MousePos.Y - end.Y
            : 0f;
        if (beyond != 0f)
        {
            ImGui.SetScrollY(Math.Clamp(ImGui.GetScrollY() + (beyond * BoxScrollRate * io.DeltaTime), 0f, ImGui.GetScrollMaxY()));
        }

        Vector2 to = Scrolled(Vector2.Clamp(io.MousePos, corner, end));
        if (!box.Dragged && Vector2.Distance(to, box.From) <= ClickSlack)
        {
            return;
        }

        box.Dragged = true;
        if (box.To != to)
        {
            box.To = to;
            project.PickInBox(box.Before, Touched(project.Contents, box.From, to), box.How);
        }

        Vector2 scroll = new(ImGui.GetScrollX(), ImGui.GetScrollY());
        DrawPickBox(ImGui.GetWindowDrawList(), box.From - scroll + corner, to - scroll + corner);
    }

    /// <summary>
    /// The items a rectangle from <paramref name="from"/> to <paramref name="to"/> touches, among
    /// the items' area's own places (see <see cref="Scrolled"/>), by where they were laid out as last
    /// drawn: each tile, or row, with any of it inside, its edges too.
    /// </summary>
    private List<ProjectItemViewModel> Touched(IReadOnlyList<ProjectItemViewModel> items, Vector2 from, Vector2 to)
    {
        if (_itemLayout is not { } layout)
        {
            return [];
        }

        Vector2 low = Vector2.Min(from, to);
        Vector2 high = Vector2.Max(from, to);
        List<ProjectItemViewModel> touched = [];

        for (int at = 0; at < items.Count; at++)
        {
            Vector2 min = layout.Origin + new Vector2(at % layout.Across * layout.Step.X, at / layout.Across * layout.Step.Y);
            Vector2 max = min + layout.Tile;
            if (max.X >= low.X && min.X <= high.X && max.Y >= low.Y && min.Y <= high.Y)
            {
                touched.Add(items[at]);
            }
        }

        return touched;
    }

    /// <summary>
    /// A point on the screen as a place among the items of the window being drawn: from the corner
    /// of all of them, scrolled into sight or not, so it stays where it is as they scroll.
    /// </summary>
    private static Vector2 Scrolled(Vector2 onScreen) =>
        onScreen - ImGui.GetWindowPos() + new Vector2(ImGui.GetScrollX(), ImGui.GetScrollY());

    /// <summary>
    /// A rectangle dragged out over the Project panel's items: where it was pressed and where it got
    /// to, as places among the items (see <see cref="Scrolled"/>), what was picked then, what it does
    /// with what it touches, and the id it is held by.
    /// </summary>
    private sealed class ItemBox(Vector2 from, IReadOnlyList<ProjectItemViewModel> before, BoxPick how, uint id)
    {
        public Vector2 From { get; } = from;

        public IReadOnlyList<ProjectItemViewModel> Before { get; } = before;

        public BoxPick How { get; } = how;

        public uint Id { get; } = id;

        /// <summary>Whether the pointer has gone further than a click allows, which makes it a rectangle.</summary>
        public bool Dragged { get; set; }

        /// <summary>Where it was last picked to; NaN before then.</summary>
        public Vector2 To { get; set; } = new(float.NaN);
    }

    /// <summary>
    /// Where the Project panel's items were laid out as last drawn, as places among them (see
    /// <see cref="Scrolled"/>): the first's corner, each one's size, how far apart they start across
    /// and down, and how many there are to a row - one for the list.
    /// </summary>
    private readonly record struct ItemLayout(Vector2 Origin, Vector2 Tile, Vector2 Step, int Across);

    /// <summary>Notes where the item just drawn is, under <paramref name="key"/>; see <see cref="PlaceOfProjectItem"/>.</summary>
    private void Placed(string key) => Placed(_projectPlaces, key);

    /// <summary>
    /// Does <paramref name="action"/> once every panel has been drawn this frame, whichever were: what
    /// reads again what it changes, which would grow new contents in place of those being drawn.
    /// </summary>
    private void Later(Action action) => _later += action;

    /// <summary>
    /// Makes what was just drawn something to drag onto a folder, standing for <paramref name="item"/>
    /// and, among the contents, what is picked with it; the pointer carries the icon and the name of
    /// each, up to ten.
    /// </summary>
    /// <param name="project">The browser.</param>
    /// <param name="item">What the drag is begun on.</param>
    /// <param name="alone">
    /// Whether it goes alone, whatever is picked: a folder of the tree, which a click there opens
    /// rather than picks.
    /// </param>
    /// <remarks>
    /// Their names, as the hierarchy's drag lists them; see <see cref="EntityDragSource"/>.
    /// </remarks>
    private void DragSource(ProjectViewModel project, ProjectItemViewModel item, bool alone)
    {
        if (!ImGui.BeginDragDropSource())
        {
            return;
        }

        // Found as it begins, with the keys held then, and kept for as long as it goes on.
        ImGuiIOPtr io = ImGui.GetIO();
        IReadOnlyList<ProjectItemViewModel> dragged = _dragging ?? (alone ? [item] : project.Dragged(item, io.KeyCtrl, io.KeyShift));
        _dragging = dragged;
        ImGui.SetDragDropPayload(AssetPayload, IntPtr.Zero, 0);

        uint text = ImGui.GetColorU32(ImGuiCol.Text);
        foreach (ProjectItemViewModel each in dragged.Take(DraggedNamed))
        {
            ImGui.PushStyleColor(ImGuiCol.Text, IconColorOf(each, text));
            ImGui.TextUnformatted(IconOf(each));
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.TextUnformatted(ShownText.Of(each.Shown));
        }

        if (dragged.Count > DraggedNamed)
        {
            Said($"and {dragged.Count - DraggedNamed} more");
        }

        if (_assetRefused is string refused)
        {
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
            Said(refused);
            ImGui.PopTextWrapPos();
        }

        ImGui.EndDragDropSource();
    }

    /// <summary>
    /// Makes what was just drawn somewhere to let go of what is dragged, if it can go into
    /// <paramref name="folder"/>: it lights up then, and letting go moves it there once the panel
    /// is drawn. Anywhere it cannot go does not light up. An entity dragged from the hierarchy is made
    /// a prefab there instead; see <see cref="PrefabFolderTarget"/>.
    /// </summary>
    private void DropTarget(ProjectViewModel project, FolderViewModel folder)
    {
        if (_draggingEntity is { } entities)
        {
            PrefabFolderTarget(folder, entities);
            return;
        }

        if (_dragging is not { } dragging || !project.CanMove(dragging, folder) || !ImGui.BeginDragDropTarget())
        {
            return;
        }

        if (Dropped(AssetPayload))
        {
            _dropped = (dragging, folder);
        }

        ImGui.EndDragDropTarget();
    }

    /// <summary>
    /// Makes what was just drawn somewhere to let go of an entity dragged from the hierarchy: it lights
    /// up, and letting go makes it a prefab in <paramref name="folder"/>, an instance of which takes its
    /// place; where it cannot be, the drag says why.
    /// </summary>
    private void PrefabFolderTarget(FolderViewModel folder, IReadOnlyList<EntityViewModel> entities)
    {
        if (!ImGui.BeginDragDropTarget())
        {
            return;
        }

        if (_editor.Prefabs.WhyNotMadePrefab(entities, folder) is { } why)
        {
            _refusing = why;
        }
        else if (Dropped(EntityPayload))
        {
            _editor.Prefabs.DropForPrefabs(entities, folder);
        }

        ImGui.EndDragDropTarget();
    }

    /// <summary>What a right-click on a file or a folder among the contents offers: open or load it, show it in the platform's file manager, rename it, delete it, or make a folder.</summary>
    /// <remarks>
    /// A right-click picks what it is on first, as a left one does, unless it is one of what is
    /// picked, which stays; so the menu is about what is picked. See <see cref="ProjectViewModel.Press"/>.
    /// </remarks>
    private void ItemMenu(ProjectViewModel project, ProjectItemViewModel item)
    {
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            ImGuiIOPtr io = ImGui.GetIO();
            project.Press(item, io.KeyCtrl, io.KeyShift);
        }

        if (!ImGui.BeginPopupContextItem("##menu"))
        {
            return;
        }

        if (project.OffersAction)
        {
            if (Menus.Item("Open", null, enabled: project.CanAct))
            {
                Later(() => project.Activate(item));
            }

            Tooltips.ForItem(project.WhyNotActed);
            Placed("menu:act");
        }

        // A prefab or a model: an instance of it at the top of the open scene, or under the top of the
        // prefab open on its own.
        if (item is AssetEntryViewModel { Instanceable: true, AssetPath: { } prefab } entry)
        {
            string? why = project.WhyNotActed ?? _editor.Prefabs.WhyNotInstanced(prefab);
            if (Menus.Item("Instance in Scene", null, enabled: why is null))
            {
                Later(() => project.Instance(entry));
            }

            Tooltips.ForItem(why);
            Placed("menu:instance");

            string? noVariant = project.Making.WhyNoVariant(entry);
            if (Menus.Item("New Prefab Variant", Icons.CubeFocus, enabled: noVariant is null))
            {
                Later(() => project.Making.NewVariant(entry));
            }

            Tooltips.ForItem(noVariant);
            Placed("menu:new-variant");
        }

        RevealItem(project, item);
        CopyPathItems(project, project.PickedItems.Contains(item) ? project.PickedItems : [item]);
        ReimportItem(project.ReimportableIn(project.PickedItems.Contains(item) ? project.PickedItems : [item]), item.IsFolder || project.PickedItems.Any(picked => picked.IsFolder));
        ImGui.Separator();

        // An image, a sound or a font: a localized asset of it beside it, which then asks whether
        // what uses it uses the localized asset instead; apart, between the file's own items and
        // what is done to it.
        if (item is AssetEntryViewModel { IsLocalized: false, AssetPath: { } localizable } file && LocalizedAsset.KindOf(localizable) is not null)
        {
            bool packaged = localizable.Contains("://", StringComparison.Ordinal);
            if (Menus.Item("Create Localized Asset", Icons.Globe, enabled: !packaged))
            {
                Later(() => _editor.CreateLocalized(file));
            }

            Tooltips.ForItem(packaged ? "A package's file is the package's: a localized asset is made of a file of the game's" : null);
            Placed("menu:localize");
            ImGui.Separator();
        }

        // Images picked, and nothing else: a packed texture of them, each in the channel its name says.
        IReadOnlyList<ProjectItemViewModel> picked = project.PickedItems.Contains(item) ? project.PickedItems : [item];
        if (picked.All(each => each is AssetEntryViewModel { Flavor: AssetFlavor.Image, AssetPath: not null }))
        {
            IReadOnlyList<string> images = [.. picked.Select(each => ((AssetEntryViewModel)each).AssetPath!)];
            string? whyNot = project.Making.WhyNotPacked(images);
            if (Menus.Item("Pack Textures", Icons.IntersectThree, enabled: whyNot is null))
            {
                Later(() => project.Making.PackTextures(images));
            }

            Tooltips.ForItem(whyNot);
            Placed("menu:pack-textures");
            ImGui.Separator();
        }

        ChangeItems(project, null, null);
        ImGui.Separator();
        MakeItems(project, "New ");
        ImGui.EndPopup();
    }

    /// <summary>
    /// What a right-click on a folder in the tree offers: show it, show it in the platform's file
    /// manager, make a folder in it, paste into it, and, for any but a top-level folder, cut, copy,
    /// rename, duplicate or delete it.
    /// </summary>
    private void FolderMenu(ProjectViewModel project, FolderViewModel folder)
    {
        if (!ImGui.BeginPopupContextItem("##menu"))
        {
            return;
        }

        if (Menus.Item("Open", null))
        {
            Later(() => project.OpenFolder(folder));
        }

        RevealItem(project, folder);
        CopyPathItems(project, [folder]);
        ReimportItem(project.ReimportableIn([folder]), folder: true);

        if (Menus.Item("New Folder", Icons.FolderPlus))
        {
            Later(() =>
            {
                project.OpenFolder(folder);
                project.Making.NewFolder();
            });
        }

        if (project.TakesScripts(folder))
        {
            if (Menus.Item("New " + ScriptItem, Icons.FileCSharp))
            {
                Later(() =>
                {
                    project.OpenFolder(folder);
                    project.Making.NewScript();
                });
            }

            Placed("menu:new-script");
        }

        if (project.TakesShaders(folder))
        {
            foreach ((string label, ShaderTemplate template, string key) in ShaderItems)
            {
                if (Menus.Item("New " + label, Icons.FileCode))
                {
                    Later(() =>
                    {
                        project.OpenFolder(folder);
                        project.Making.NewShader(template);
                    });
                }

                Placed($"menu:new-{key}");
            }
        }

        if (project.TakesScenes(folder))
        {
            if (Menus.Item("New Scene", Icons.FilmSlate))
            {
                Later(() =>
                {
                    project.OpenFolder(folder);
                    project.Making.NewScene();
                });
            }

            Placed("menu:new-scene");
        }

        if (project.TakesMaterials(folder))
        {
            if (Menus.Item("New Material", Icons.Sphere))
            {
                Later(() =>
                {
                    project.OpenFolder(folder);
                    project.Making.NewMaterial();
                });
            }

            Placed("menu:new-material");

            if (Menus.Item("New Animator Controller", Icons.PersonSimpleRun))
            {
                Later(() =>
                {
                    project.OpenFolder(folder);
                    project.Making.NewController();
                });
            }

            Placed("menu:new-controller");

            if (Menus.Item("New Animation Clip", Icons.FilmStrip))
            {
                Later(() =>
                {
                    project.OpenFolder(folder);
                    project.Making.NewAnimationClip();
                });
            }

            Placed("menu:new-animation-clip");

            if (Menus.Item("New UI Document", Icons.Layout))
            {
                Later(() =>
                {
                    project.OpenFolder(folder);
                    project.Making.NewUiDocument();
                });
            }

            Placed("menu:new-ui-document");
        }

        ImGui.Separator();
        if (folder.IsTop)
        {
            PasteItem(project, folder);
        }
        else
        {
            ChangeItems(project, folder, folder);
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// Cut, Copy, Paste, Rename, Duplicate and Delete, in the order of the hierarchy's and the Edit
    /// menu's, with the keys that do them; grayed, saying why, where one cannot be done.
    /// </summary>
    /// <param name="project">The browser.</param>
    /// <param name="item">What they do it to, or null for everything picked.</param>
    /// <param name="pasteInto">The folder Paste pastes into, opening it first; null for the open folder.</param>
    private void ChangeItems(ProjectViewModel project, ProjectItemViewModel? item, FolderViewModel? pasteInto)
    {
        bool mac = OperatingSystem.IsMacOS();

        string? whyNotCut = project.WhyNotCut(item);
        if (Menus.Item("Cut", Icons.Scissors, mac ? "Cmd+X" : "Ctrl+X", enabled: whyNotCut is null))
        {
            Later(() => project.Cut(item));
        }

        Tooltips.ForItem(whyNotCut);
        Placed("menu:cut");

        string? whyNotCopied = project.WhyNotCopied(item);
        if (Menus.Item("Copy", Icons.Copy, mac ? "Cmd+C" : "Ctrl+C", enabled: whyNotCopied is null))
        {
            Later(() => project.Copy(item));
        }

        Tooltips.ForItem(whyNotCopied);
        Placed("menu:copy");

        PasteItem(project, pasteInto);

        string? whyNotRenamed = project.WhyNotRenamed(item);
        if (Menus.Item("Rename", Icons.PencilSimple, mac ? "Enter" : "F2", enabled: whyNotRenamed is null))
        {
            Later(() => project.BeginRename(item));
        }

        Tooltips.ForItem(whyNotRenamed);
        Placed("menu:rename");

        string? whyNotDuplicated = project.WhyNotDuplicated(item);
        if (Menus.Item("Duplicate", Icons.CopySimple, mac ? "Cmd+D" : "Ctrl+D", enabled: whyNotDuplicated is null))
        {
            Later(() =>
            {
                if (item is null)
                {
                    project.Duplicate();
                }
                else
                {
                    project.Duplicate(item);
                }
            });
        }

        Tooltips.ForItem(whyNotDuplicated);
        Placed("menu:duplicate");

        if (Menus.Item("Delete", Icons.Trash, mac ? "Cmd+Backspace" : "Delete"))
        {
            Later(() => project.AskDelete(item));
        }

        Placed("menu:delete");
        GitDiscardItem(project, item);
    }

    /// <summary>
    /// Show in Explorer - Reveal in Finder on a Mac, Open Containing Folder elsewhere:
    /// <paramref name="item"/> shown in the platform's file manager, picked in its folder; the open
    /// folder for null. Where a program to open a file with is chosen, which a shader needs the
    /// first time.
    /// </summary>
    private void RevealItem(ProjectViewModel project, ProjectItemViewModel? item)
    {
        if (Menus.Item(RevealLabel, Icons.FolderOpen))
        {
            Later(() => project.Reveal(item));
        }

        Placed("menu:reveal");
    }

    /// <summary>
    /// Copy Path and Copy Relative Path: the whole path on the disk of each of <paramref name="items"/>,
    /// or its path from the project's folder, a line each, copied as text to paste anywhere.
    /// </summary>
    private void CopyPathItems(ProjectViewModel project, IReadOnlyList<ProjectItemViewModel> items)
    {
        if (Menus.Item("Copy Path", null))
        {
            ImGui.SetClipboardText(project.PathsOnDisk(items));
        }

        Placed("menu:copy-path");

        if (Menus.Item("Copy Relative Path", null))
        {
            ImGui.SetClipboardText(project.PathsInProject(items));
        }

        Placed("menu:copy-relative-path");
    }

    /// <summary>
    /// Reimport: what is picked, or under a picked folder, imported again from its file whatever its
    /// import holds - models, images and sounds. Not offered for a file that is none of them; grayed
    /// for a folder holding none.
    /// </summary>
    private void ReimportItem(IReadOnlyList<string> reimportable, bool folder)
    {
        if (reimportable.Count == 0 && !folder)
        {
            return;
        }

        if (Menus.Item("Reimport", Icons.ArrowsClockwise, enabled: reimportable.Count > 0))
        {
            Later(() => _editor.Reimport(reimportable));
        }

        Tooltips.ForItem(reimportable.Count == 0 ? "Nothing in it is imported: models, images and sounds are" : null);
        Placed("menu:reimport");
    }

    /// <summary>What the platform's file manager is called in the menu that shows a file in it.</summary>
    internal static string RevealLabel { get; } =
        OperatingSystem.IsWindows() ? "Show in Explorer"
        : OperatingSystem.IsMacOS() ? "Reveal in Finder"
        : "Open Containing Folder";

    /// <summary>
    /// Paste, into <paramref name="into"/>, which is opened first, or into the open folder for null;
    /// grayed, saying why, where what is held cannot go - and why only once something is held.
    /// </summary>
    private void PasteItem(ProjectViewModel project, FolderViewModel? into)
    {
        bool mac = OperatingSystem.IsMacOS();

        // Asked of the folder it would go into: the open one, or the one right-clicked.
        string? why = project.WhyNotPasted(into);

        if (Menus.Item("Paste", Icons.Clipboard, mac ? "Cmd+V" : "Ctrl+V", enabled: why is null))
        {
            Later(() =>
            {
                if (into is not null)
                {
                    project.OpenFolder(into);
                }

                project.Paste();
            });
        }

        Tooltips.ForItem(project.Held is null ? null : why);
        Placed("menu:paste");
    }

    /// <summary>
    /// What can be made in the open folder: a folder, in a game's scripts a component's script, in
    /// its shaders a lit or an unlit shader, and in its assets a scene and a material, each offered
    /// elsewhere too, grayed, saying where it is made; and the game's crate, or the package's shown,
    /// while it has none.
    /// </summary>
    private void MakeItems(ProjectViewModel project, string prefix)
    {
        if (Menus.Item(prefix + "Folder", Icons.FolderPlus))
        {
            Later(() => project.Making.NewFolder());
        }

        Placed("menu:folder");

        string? why = project.Making.WhyNoScript;
        if (Menus.Item(prefix + ScriptItem, Icons.FileCSharp, enabled: why is null))
        {
            Later(() => project.Making.NewScript());
        }

        Tooltips.ForItem(why);
        Placed("menu:script");

        string? noShader = project.Making.WhyNoShader;
        foreach ((string label, ShaderTemplate template, string key) in ShaderItems)
        {
            if (Menus.Item(prefix + label, Icons.FileCode, enabled: noShader is null))
            {
                Later(() => project.Making.NewShader(template));
            }

            Tooltips.ForItem(noShader);
            Placed($"menu:{key}");
        }

        string? noScene = project.Making.WhyNoScene;
        if (Menus.Item(prefix + "Scene", Icons.FilmSlate, enabled: noScene is null))
        {
            Later(() => project.Making.NewScene());
        }

        Tooltips.ForItem(noScene);
        Placed("menu:scene");

        string? noMaterial = project.Making.WhyNoMaterial;
        if (Menus.Item(prefix + "Material", Icons.Sphere, enabled: noMaterial is null))
        {
            Later(() => project.Making.NewMaterial());
        }

        Tooltips.ForItem(noMaterial);
        Placed("menu:material");

        string? noNoise = project.Making.WhyNoNoise;
        if (Menus.Item(prefix + "Noise Texture", Icons.Cloud, enabled: noNoise is null))
        {
            Later(() => project.Making.NewNoise());
        }

        Tooltips.ForItem(noNoise);
        Placed("menu:noise");

        string? noPacked = project.Making.WhyNoPackedTexture;
        if (Menus.Item(prefix + "Packed Texture", Icons.IntersectThree, enabled: noPacked is null))
        {
            Later(() => project.Making.NewPackedTexture());
        }

        Tooltips.ForItem(noPacked);
        Placed("menu:packed-texture");

        string? noRenderTexture = project.Making.WhyNoRenderTexture;
        if (Menus.Item(prefix + "Render Texture", Icons.MonitorPlay, enabled: noRenderTexture is null))
        {
            Later(() => project.Making.NewRenderTexture());
        }

        Tooltips.ForItem(noRenderTexture);
        Placed("menu:render-texture");

        string? noController = project.Making.WhyNoController;
        if (Menus.Item(prefix + "Animator Controller", Icons.PersonSimpleRun, enabled: noController is null))
        {
            Later(() => project.Making.NewController());
        }

        Tooltips.ForItem(noController);
        Placed("menu:controller");

        string? noClip = project.Making.WhyNoAnimationClip;
        if (Menus.Item(prefix + "Animation Clip", Icons.FilmStrip, enabled: noClip is null))
        {
            Later(() => project.Making.NewAnimationClip());
        }

        Tooltips.ForItem(noClip);
        Placed("menu:animation-clip");

        string? noUi = project.Making.WhyNoUiDocument;
        if (Menus.Item(prefix + "UI Document", Icons.Layout, enabled: noUi is null))
        {
            Later(() => project.Making.NewUiDocument());
        }

        Tooltips.ForItem(noUi);
        Placed("menu:ui-document");

        string? noSheet = project.Making.WhyNoStyleSheet;
        if (Menus.Item(prefix + "Style Sheet", Icons.FileCss, enabled: noSheet is null))
        {
            Later(() => project.Making.NewStyleSheet());
        }

        Tooltips.ForItem(noSheet);
        Placed("menu:style-sheet");

        string? noStrings = project.Making.WhyNoStringTable;
        if (Menus.Item(prefix + "String Table", Icons.Translate, enabled: noStrings is null))
        {
            Later(() => project.Making.NewStringTable());
        }

        Tooltips.ForItem(noStrings);
        Placed("menu:string-table");

        // The kinds of data asset the game's and its packages' code declare, each under its menu.
        DataAssetItems(project, prefix, project.DataAssetTypes, 0);

        // A script of the game's page, which most games have none of, in its web folder: made with it
        // where it is not there yet, and opened.
        string? noWebScript = project.Making.WhyNoWebScript;
        if (Menus.Item(prefix + "Web Script", Icons.FileJs, enabled: noWebScript is null))
        {
            Later(() => project.Making.NewWebScript());
        }

        Tooltips.ForItem(noWebScript);
        Placed("menu:web-script");

        // Last, as most games have no Rust: the crate of the game, or of the package shown, which its
        // rust folder shows once it is made.
        string? noCrate = project.Making.WhyNoCrate;
        if (Menus.Item(prefix + "Rust Crate", Icons.FileRs, enabled: noCrate is null))
        {
            Later(() => project.Making.NewCrate());
        }

        Tooltips.ForItem(noCrate);
        Placed("menu:rust-crate");
    }

    /// <summary>
    /// Create's items for kinds of data asset, <paramref name="depth"/> parts down their menus: a
    /// kind whose menu ends here an item, and the kinds under one part a menu of their own, as
    /// Physics 2D > Physics Material 2D.
    /// </summary>
    private void DataAssetItems(ProjectViewModel project, string prefix, IEnumerable<DataAssetType> kinds, int depth)
    {
        string? why = project.Making.WhyNoDataAsset;
        foreach (IGrouping<string, DataAssetType> under in kinds.GroupBy(kind => kind.MenuPath.Split('/')[depth], StringComparer.Ordinal))
        {
            List<DataAssetType> deeper = [.. under.Where(kind => kind.MenuPath.Split('/').Length > depth + 1)];
            foreach (DataAssetType kind in under.Except(deeper))
            {
                if (Menus.Item((depth == 0 ? prefix : string.Empty) + kind.Title, Icons.Blueprint, enabled: why is null))
                {
                    DataAssetType made = kind;
                    Later(() => project.Making.NewDataAsset(made));
                }

                Tooltips.ForItem(why);
                Placed("menu:data:" + kind.MenuPath);
            }

            if (deeper.Count == 0)
            {
                continue;
            }

            bool open = Buttons.BeginMenu(under.Key);
            Placed("menu:data-menu:" + string.Join("/", deeper[0].MenuPath.Split('/').Take(depth + 1)));
            if (open)
            {
                DataAssetItems(project, prefix, deeper, depth + 1);
                ImGui.EndMenu();
            }
        }
    }

    /// <summary>What the menus call a new script, which holds what Edit > Preferences says; see <see cref="CSharpScript"/>.</summary>
    private const string ScriptItem = "C# Script";

    /// <summary>What the menus call a new shader - lit, unlit or a UI element's - from <see cref="ShaderTemplates"/>, and where each is placed for a test.</summary>
    private static readonly (string Label, ShaderTemplate Template, string Key)[] ShaderItems =
        [("Lit Shader", ShaderTemplate.Lit, "lit-shader"), ("Unlit Shader", ShaderTemplate.Unlit, "unlit-shader"), ("UI Shader", ShaderTemplate.Ui, "ui-shader")];

    /// <summary>
    /// The keys the Project panel answers while it has the keyboard: F2 renames what is picked and
    /// Delete asks whether to delete it - on a Mac, Enter and Cmd+Backspace; Ctrl+D duplicates it,
    /// Ctrl+X, Ctrl+C and Ctrl+V cut, copy and paste, Ctrl+A picks everything shown, and Escape lets
    /// go of what was cut or copied.
    /// </summary>
    /// <remarks>
    /// The Mac key asks before it deletes too, as everything that deletes does. Not while a name or
    /// a search is being typed, where the keys are the text's. What reads the project again is done
    /// once the panel is drawn, as a menu's is.
    /// </remarks>
    private void ProjectKeys(ProjectViewModel project)
    {
        // Escape that let go of a rectangle over the items this frame has done all it does.
        bool boxEscaped = _itemBoxEscaped;
        _itemBoxEscaped = false;

        if (!ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) || ImGui.GetIO().WantTextInput
            || project.Renaming is not null || project.Deleting.Count > 0)
        {
            return;
        }

        bool mac = OperatingSystem.IsMacOS();

        if (mac ? ImGui.IsKeyPressed(ImGuiKey.Enter, false) : ImGui.IsKeyPressed(ImGuiKey.F2, false))
        {
            project.BeginRename();
        }
        else if (mac ? ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.Backspace) : ImGui.IsKeyPressed(ImGuiKey.Delete, false))
        {
            project.AskDelete();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.D))
        {
            Later(() => project.Duplicate());
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.X))
        {
            project.Cut();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.C))
        {
            project.Copy();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.V))
        {
            Later(() => project.Paste());
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.A))
        {
            project.PickAll();
        }
        else if (Popups.Escaped() && !boxEscaped)
        {
            project.Forget();
        }
    }

    /// <summary>
    /// The box a new name is typed into, over where the name was: Enter gives it, and so does a
    /// click elsewhere; Escape leaves the name as it was.
    /// </summary>
    /// <param name="project">The browser.</param>
    private void RenameBox(ProjectViewModel project)
    {
        if (_renameAt is not { } place || project.Renaming is null)
        {
            return;
        }

        _renameAt = null;
        _renameDrawn = true;

        ImGui.SetCursorScreenPos(place.At);
        ImGui.SetNextItemWidth(place.Width);

        // The keyboard the first frame the box is drawn, as the hierarchy's name box takes it.
        bool starting = !ReferenceEquals(_renameFocused, project.Renaming);
        if (starting)
        {
            _renameFocused = project.Renaming;
            ImGui.SetKeyboardFocusHere();
        }

        // As tall as a row where the rows meet, so the box covers the name and not the row below.
        if (place.Compact)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 0f));
        }

        string text = project.RenameText;
        bool enter = ImGui.InputText(
            "##rename",
            ref text,
            NameLimit,
            ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll | ImGuiInputTextFlags.CallbackAlways,
            SelectStem);

        if (place.Compact)
        {
            ImGui.PopStyleVar();
        }

        project.RenameText = text;

        if (enter)
        {
            Later(() => project.EndRename(true));
        }
        else if (ImGui.IsItemDeactivated())
        {
            // The library has already put the name back on Escape (imgui_widgets.cpp:4864-4867 and
            // :4944-4952 at v1.91.6-docking), so giving it would change nothing; said anyway, so the
            // rename does not rest on that.
            bool escaped = Popups.Escaped();
            Later(() => project.EndRename(!escaped));
        }
        else if (!starting && ClickedAway())
        {
            Later(() => project.EndRename(true));
        }
    }

    /// <summary>
    /// Selects the name up to its extension the first frame the rename box has the keyboard, as a
    /// platform's file manager does, so typing replaces the name and keeps what kind of file it is.
    /// </summary>
    private static readonly unsafe ImGuiInputTextCallback SelectStem = data =>
    {
        if (_renameSelect >= 0)
        {
            int end = Math.Min(_renameSelect, data->BufTextLen);
            data->SelectionStart = 0;
            data->SelectionEnd = end;
            data->CursorPos = end;
            _renameSelect = -1;
        }

        return 0;
    };

    /// <summary>
    /// The question that comes before a delete: what goes, and where to. Delete or Enter says yes;
    /// Cancel, Escape or the close button, no.
    /// </summary>
    /// <remarks>
    /// <b>In the Project panel's own window.</b> With a window for every panel that floats, the
    /// library gives a modal question a window of its own (<c>imgui.cpp:15597-15602</c> and <c>:16121</c>
    /// at <c>v1.91.6-docking</c>), with no frame and wherever it lands; told which window it is in, it
    /// is drawn over the panel's.
    /// </remarks>
    private void DrawDeleteQuestion(ProjectViewModel project)
    {
        if (project.Deleting.Count == 0)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(DeleteTitle))
        {
            ImGui.OpenPopup(DeleteTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        bool open = true;
        if (!ImGui.BeginPopupModal(DeleteTitle, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            if (!open)
            {
                Later(() => project.EndDelete(false));
            }

            return;
        }

        DeleteShown = true;
        ImGui.TextUnformatted(project.DeleteQuestion);
        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (ImGui.GetFontSize() * 24f));
        Said(project.DeleteDetail);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        var button = new Vector2(ImGui.GetFontSize() * 6f, 0f);
        bool yes = Buttons.Text("Delete", button);
        Placed("delete:yes");
        yes = yes || ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false);

        ImGui.SameLine();
        bool no = Buttons.Text("Cancel", button);
        Placed("delete:no");
        no = no || Popups.Escaped() || !open;

        if (yes || no)
        {
            ImGui.CloseCurrentPopup();
            Later(() => project.EndDelete(yes && !no));
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// What the Project panel shows while files are dragged over the editor from the desktop: the
    /// whole panel lit in the accent, saying which folder they will be copied into.
    /// </summary>
    /// <remarks>
    /// <b>The whole panel, not the folder under the pointer</b>, because the platform does not say
    /// where the pointer is while a file is dragged (see <c>abyss_core::input::FileDropStream</c>):
    /// what is dropped anywhere on the editor goes into the open folder, and this is where that is
    /// said before anything is let go of. On the foreground of the panel's window, over its tree and
    /// its icons, which are windows of their own drawn after it.
    /// </remarks>
    private void DrawDropTarget(ProjectViewModel project, Vector2 min, Vector2 max)
    {
        ImDrawListPtr draw = ImGui.GetForegroundDrawList(ImGui.GetWindowViewport());
        Vector4 accent = ImGui.GetStyle().Colors[(int)ImGuiCol.TabSelectedOverline];

        draw.AddRectFilled(min, max, ImGui.GetColorU32(accent with { W = 0.14f }), 4f);
        draw.AddRect(min, max, ImGui.GetColorU32(accent), 4f, ImDrawFlags.None, 2f);

        int count = project.Hovering.Count;
        string text = count == 1
            ? $"Drop to copy {Path.GetFileName(project.Hovering[0])} into {project.DropTarget}"
            : $"Drop to copy {count} files and folders into {project.DropTarget}";

        text = Fit(text, MathF.Max(0f, max.X - min.X - 40f));
        Vector2 size = ImGui.CalcTextSize(text);
        Vector2 at = new(MathF.Floor((min.X + max.X - size.X) / 2f), MathF.Floor((min.Y + max.Y - size.Y) / 2f));
        var padding = new Vector2(12f, 8f);

        // On a ground of the window's own color, so it reads over the icons.
        draw.AddRectFilled(at - padding, at + size + padding, ImGui.GetColorU32(ImGuiCol.WindowBg), 4f);
        draw.AddRect(at - padding, at + size + padding, ImGui.GetColorU32(accent), 4f);
        draw.AddText(at, ImGui.GetColorU32(ImGuiCol.Text), text);

        DropShown = true;
    }

    /// <summary>The game's packages changed since they were installed, by id, as the switch's list last read them.</summary>
    private HashSet<string> _switchChanged = new(StringComparer.Ordinal);

    /// <summary>
    /// The switch at the left of the Project panel's bar: the project, then each of its packages with
    /// its version, whose folders the panel shows as its own; a package's line says what it is as the
    /// pointer rests on it.
    /// </summary>
    /// <param name="project">The panel's model.</param>
    /// <param name="most">The widest it is drawn, its name cut short past it.</param>
    private void DrawPackageSwitch(ProjectViewModel project, float most)
    {
        string shown = $"{(project.Showing is null ? Icons.FolderOpen : Icons.Package)} {project.ShowingName}";
        ImGuiStylePtr style = ImGui.GetStyle();
        ImGui.SetNextItemWidth(MathF.Min(ImGui.CalcTextSize(shown).X + ImGui.GetFrameHeight() + (style.FramePadding.X * 2f), most));

        // Its list as wide as its widest line, a name, its changed mark and its version, whatever the
        // switch is.
        float widest = project.Packages.Max(package => ImGui.CalcTextSize($"{Icons.Package} {package.Manifest.DisplayName}  {package.Manifest.Version}").X) + ImGui.GetFontSize();
        ImGui.SetNextWindowSizeConstraints(new Vector2(widest + (style.WindowPadding.X * 2f) + (style.ItemSpacing.X * 2f), 0f), new Vector2(float.MaxValue, float.MaxValue));
        bool open = ImGui.BeginCombo("##showing", shown);
        Placed("showing");
        Tooltips.ForItem("Which folders the panel shows: the project's, or one of its packages'");
        if (!open)
        {
            return;
        }

        if (Buttons.Selectable($"{Icons.FolderOpen} {Path.GetFileName(project.Home)}##project", project.Showing is null))
        {
            project.Show(null);
        }

        Placed("showing:project");
        ImGui.Separator();

        // Which have changed since they were installed, read as the list opens.
        if (ImGui.IsWindowAppearing())
        {
            _switchChanged = [.. project.Packages.Where(package => PackageFiles.ChangesOf(package.Folder)?.Any == true).Select(package => package.Manifest.Id)];
        }

        foreach (InstalledPackage package in project.Packages)
        {
            PackageManifest manifest = package.Manifest;
            float end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            string name = $"{Icons.Package} {manifest.DisplayName}";
            if (Buttons.Selectable($"{name}##{manifest.Id}", project.Showing == manifest.Id))
            {
                project.Show(manifest.Id);
            }

            Placed($"showing:{manifest.Id}");
            if (_switchChanged.Contains(manifest.Id))
            {
                _projectPlaces[$"showing-changed:{manifest.Id}"] = ChangedDot(name);
            }

            Tooltips.ForItem(manifest.Description is { Length: > 0 } said ? $"{manifest.Id} {manifest.Version}: {said}" : $"{manifest.Id} {manifest.Version}");
            ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), end - ImGui.CalcTextSize(manifest.Version).X));
            Said(manifest.Version);
        }

        // And where packages come and go: Window > Package Manager.
        ImGui.Separator();
        if (Buttons.Selectable("Manage Packages..."))
        {
            OpenPackages();
        }

        Placed("showing:manage");
        ImGui.EndCombo();
    }

    /// <summary>
    /// The line along the top of the project browser: the path to the open folder, a button for
    /// each folder along it, or what a search found, and the search box at the right-hand end.
    /// </summary>
    private void DrawProjectBar(ProjectViewModel project)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        float left = ImGui.GetCursorPosX();
        float right = left + ImGui.GetContentRegionAvail().X;
        float width = MathF.Floor(MathF.Min(ProjectSearchWidth, (right - left) * 0.4f));

        // Which folders the panel shows, the project's or a package's, where the game has packages:
        // first on the line, as everything after it is of what it shows.
        if (project.Packages.Count > 0)
        {
            DrawPackageSwitch(project, (right - left) * 0.35f);
            ImGui.SameLine(0f, 2f);
        }

        // The Create menu, at the same end of the same line as the hierarchy's: what can be added to
        // the open folder.
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        if (IconButton("make", Icons.Plus, new Vector2(ImGui.GetFrameHeight(), 0f)))
        {
            ImGui.OpenPopup("##make-menu");
        }

        Placed("make");

        ImGui.PopStyleColor();
        Tooltips.ForItem("Make something in the open folder");

        if (ImGui.BeginPopup("##make-menu"))
        {
            MakeItems(project, string.Empty);
            ImGui.EndPopup();
        }

        ImGui.SameLine(0f, 2f);

        if (project.Searching)
        {
            ImGui.AlignTextToFramePadding();
            Said(project.Found);
        }
        else
        {
            DrawCrumbs(project);
        }

        ImGui.SameLine(right - width);

        // The clear button is inside the box's width rather than after it, so the box does not
        // move under the pointer when the first letter is typed.
        bool typed = project.Search.Length > 0;
        float clear = typed ? ImGui.GetFrameHeight() + style.ItemSpacing.X : 0f;

        string search = project.Search;
        ImGui.SetNextItemWidth(width - clear);
        if (ImGui.InputTextWithHint("##find", ProjectSearchHint, ref search, SearchLimit))
        {
            project.Search = search;
        }

        Placed("search");

        if (!ImGui.IsItemActive())
        {
            Tooltips.ForItem(ProjectSearchSyntax);
        }

        if (typed)
        {
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
            if (IconButton("clear", Icons.X, new Vector2(ImGui.GetFrameHeight(), 0f)))
            {
                project.Search = string.Empty;
            }

            ImGui.PopStyleColor();
            Tooltips.ForItem("Clear the search");
        }
    }

    /// <summary>
    /// The open folder's path, a flat button for each folder along it; something dragged can be let
    /// go of on one, to move it up into that folder.
    /// </summary>
    private void DrawCrumbs(ProjectViewModel project)
    {
        var along = new List<FolderViewModel>();
        for (FolderViewModel? folder = project.Open; folder is { Parent: not null }; folder = folder.Parent)
        {
            along.Insert(0, folder);
        }

        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(5f, ImGui.GetStyle().FramePadding.Y));
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);

        for (int at = 0; at < along.Count; at++)
        {
            if (at > 0)
            {
                ImGui.SameLine(0f, 1f);
                ImGui.AlignTextToFramePadding();
                Said("›");
                ImGui.SameLine(0f, 1f);
            }

            ImGui.PushID(at);
            if (Buttons.Text(along[at].Name))
            {
                project.OpenFolder(along[at]);
            }

            DropTarget(project, along[at]);
            ImGui.PopID();
        }

        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
    }

    /// <summary>One row of the folder tree, and the rows of the folders in it if it is open.</summary>
    /// <remarks>
    /// The hierarchy's row: the whole width picks it, with the arrow a button of its own drawn over
    /// it, so a click on the arrow opens the folder in the tree and a click anywhere else shows
    /// what is in it. Nothing here changes a list being walked - opening a folder in the tree sets a
    /// flag, and showing one replaces the contents rather than changing them - so neither waits for
    /// the end of the tree, as a fold in the hierarchy has to.
    /// </remarks>
    /// <param name="project">The browser.</param>
    /// <param name="folder">The folder of this row.</param>
    /// <param name="renameHere">Whether a folder being renamed has its box in the tree, because the contents do not show it.</param>
    private void DrawFolderRow(ProjectViewModel project, FolderViewModel folder, bool renameHere)
    {
        ImGui.PushID(folder.Path);

        bool showing = !project.Searching && ReferenceEquals(project.Open, folder);
        if (Buttons.TreeRow("##folder", showing, ImGuiSelectableFlags.AllowOverlap))
        {
            project.OpenFolder(folder);
        }

        Placed("tree:" + folder.Path);

        // Any folder but a top-level one can be dragged, and anything can be let go of on any
        // folder it can go into, in the tree as in the list.
        if (!folder.IsTop)
        {
            DragSource(project, folder, alone: true);
        }

        DropTarget(project, folder);
        FolderMenu(project, folder);

        if (_dragging is null)
        {
            Tooltips.ForItem(folder.Report);
        }

        // The top-level folders at the left edge, as the tree begins with them.
        ImGui.SameLine((folder.Depth - 1) * ImGui.GetStyle().IndentSpacing);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(2f, 0f));

        if (folder.Folders.Count > 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
            if (ImGui.ArrowButton("##fold", folder.IsExpanded ? ImGuiDir.Down : ImGuiDir.Right))
            {
                folder.IsExpanded = !folder.IsExpanded;
            }

            ImGui.PopStyleColor();
        }
        else
        {
            ImGui.Dummy(new Vector2(ImGui.GetFrameHeight(), ImGui.GetFrameHeight()));
        }

        ImGui.PopStyleVar();
        ImGui.SameLine();
        bool cut = project.IsCut(folder);
        ImGui.PushStyleColor(ImGuiCol.Text, Halved(ImGui.GetColorU32(FolderColor), cut));
        ImGui.TextUnformatted(Icons.Folder);
        ImGui.PopStyleColor();
        Placed("tree-icon:" + folder.Path);
        ImGui.SameLine();

        if (renameHere && ReferenceEquals(project.Renaming, folder))
        {
            // Where the name goes; the box is drawn there once the tree is, see RenameBox.
            _renameAt = (ImGui.GetCursorScreenPos(), MathF.Max(ImGui.GetFontSize() * 4f, ImGui.GetContentRegionAvail().X), true);
            ImGui.NewLine();
        }
        else
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Halved(ImGui.GetColorU32(ImGuiCol.Text), cut));
            ImGui.TextUnformatted(ShownText.Of(folder.Name));
            ImGui.PopStyleColor();
        }

        ImGui.PopID();

        if (folder.IsExpanded)
        {
            foreach (FolderViewModel inner in folder.Folders)
            {
                DrawFolderRow(project, inner, renameHere);
            }
        }
    }

    /// <summary>The bar between the tree and the contents, dragged to make the tree wider.</summary>
    private void DrawTreeSplitter(float tree, float height)
    {
        float left = ImGui.GetCursorScreenPos().X - tree;
        ImGui.InvisibleButton("##split", new Vector2(TreeSplitterWidth, height));

        bool hovered = ImGui.IsItemHovered();
        bool dragging = ImGui.IsItemActive();

        if (hovered || dragging)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEW);
        }

        if (dragging)
        {
            // From where the pointer is, as the Logs panel's bar is, so a drag past either limit
            // and back finds the bar under the pointer.
            _treeWidth = MathF.Round(Math.Clamp(ImGui.GetIO().MousePos.X - left - (TreeSplitterWidth / 2f), LeastTreeWidth, MostTreeWidth));
        }

        if (ImGui.IsItemDeactivated())
        {
            Layout.Changed();
        }

        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        float middle = MathF.Floor((min.X + max.X) / 2f) + 0.5f;
        ImGuiCol color = dragging ? ImGuiCol.SeparatorActive : hovered ? ImGuiCol.SeparatorHovered : ImGuiCol.Separator;
        ImGui.GetWindowDrawList().AddLine(new Vector2(middle, min.Y), new Vector2(middle, max.Y), ImGui.GetColorU32(color), 1f);
    }

    /// <summary>Where <paramref name="item"/> is among <paramref name="items"/>, by itself; -1 where it is not.</summary>
    private static int Index(IReadOnlyList<ProjectItemViewModel> items, ProjectItemViewModel item)
    {
        for (int at = 0; at < items.Count; at++)
        {
            if (ReferenceEquals(items[at], item))
            {
                return at;
            }
        }

        return -1;
    }

    /// <summary>The contents as icons, in rows as many across as fit.</summary>
    /// <returns>What was double-clicked, if anything.</returns>
    private unsafe ProjectItemViewModel? DrawProjectGrid(ProjectViewModel project)
    {
        IReadOnlyList<ProjectItemViewModel> items = project.Contents;
        ProjectItemViewModel? activated = null;

        float glyph = project.IconPixels;
        float line = ImGui.GetTextLineHeight() + 2f;
        var tile = new Vector2(MathF.Max(TileLeast, glyph + 32f), TileAbove + glyph + TileBetween + (NameLinesMost * line) + TileBelow);

        int across = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + TileGap) / (tile.X + TileGap)));
        int rows = (items.Count + across - 1) / across;
        _itemLayout = new ItemLayout(Scrolled(ImGui.GetCursorScreenPos()), tile, tile + new Vector2(TileGap), across);

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(TileGap, TileGap));
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        uint text = ImGui.GetColorU32(ImGuiCol.Text);

        if (project.Pings != _pingScrolled && project.Pinged is { } pinged && Index(items, pinged) is >= 0 and var shown)
        {
            ScrollToPinged(project, shown / across, tile.Y + TileGap);
        }

        ImGuiListClipperPtr clipper = new(ImGuiNative.ImGuiListClipper_ImGuiListClipper());
        clipper.Begin(rows, tile.Y + TileGap);

        while (clipper.Step())
        {
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                for (int at = row * across; at < Math.Min(items.Count, (row + 1) * across); at++)
                {
                    if (at > row * across)
                    {
                        ImGui.SameLine();
                    }

                    ProjectItemViewModel item = items[at];
                    ImGui.PushID(item.Path);

                    Vector2 corner = ImGui.GetCursorScreenPos();
                    if (Buttons.Selectable("##item", project.IsPicked(item), ImGuiSelectableFlags.AllowDoubleClick, tile))
                    {
                        project.Click(item, ImGui.GetIO().KeyCtrl, ImGui.GetIO().KeyShift);
                    }

                    DrawPinged(project, item);
                    Placed(item.Path);

                    if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                    {
                        activated = item;
                    }

                    DragSource(project, item, alone: false);
                    if (item is FolderViewModel into)
                    {
                        DropTarget(project, into);
                    }

                    ItemMenu(project, item);

                    // Not over the box its name is being typed in, nor while something is dragged.
                    if (_dragging is null && !ReferenceEquals(project.Renaming, item))
                    {
                        Tooltips.ForItem(TooltipOf(item));
                    }

                    bool cut = project.IsCut(item);
                    if (item is SliceEntryViewModel or ModelPartViewModel)
                    {
                        draw.AddRectFilled(corner, corner + tile, ImGui.GetColorU32(SliceTile), 4f);
                    }

                    // An image, or a slice of one, is a picture of itself once it is read; its icon until then.
                    var face = new Vector2(MathF.Floor(corner.X + ((tile.X - glyph) / 2f)), corner.Y + TileAbove);
                    if (!Thumbnail(draw, project, item, face, glyph, cut))
                    {
                        GuiRuntime.DrawLargeIcon(
                            draw,
                            IconOf(item),
                            new Vector2(corner.X + (tile.X / 2f), corner.Y + TileAbove + (glyph / 2f)),
                            glyph,
                            Halved(IconColorOf(item, text), cut));
                    }

                    // An image cut into slices, or a model, has an arrow on its right, which shows what it holds beside it.
                    if (item is AssetEntryViewModel unfolds && project.CanUnfold(unfolds))
                    {
                        Fold(project, unfolds, new Vector2(corner.X + tile.X - 10f, corner.Y + TileAbove + (glyph / 2f)), draw);
                    }

                    // A texture, a model or a sound clip importing turns in its top right corner, its
                    // source used meanwhile; and a shader whose variants are compiling.
                    if ((item is AssetEntryViewModel { AssetPath: { } asset } && (_editor.Textures.IsImporting(asset) || _editor.Models.IsImporting(asset) || _editor.Clips.IsImporting(asset)))
                        || (item is AssetEntryViewModel { IsShader: true } && _editor.Variants.IsCompiling(project.InShaders(item.Path))))
                    {
                        var badge = new Vector2(corner.X + (tile.X / 2f) + (glyph * 0.4f), corner.Y + TileAbove + (glyph * 0.12f));
                        draw.AddCircleFilled(badge, glyph * 0.17f, ImGui.GetColorU32(ImGuiCol.PopupBg));
                        Turning(draw, badge, glyph * 0.1f);
                        _importing.Add(item.Path);
                    }

                    // Its state in Git at its bottom right corner, a folder with a change under it a dot there.
                    GitMark(draw, item, new Vector2(corner.X + (tile.X / 2f) + (glyph * 0.4f), corner.Y + TileAbove + (glyph * 0.88f)), MathF.Max(ImGui.GetFontSize() * 1.1f, glyph * 0.3f));

                    uint name = Halved(item is AssetEntryViewModel { Usable: false } ? ImGui.GetColorU32(FaintText) : text, cut);
                    float y = corner.Y + TileAbove + glyph + TileBetween;

                    if (ReferenceEquals(project.Renaming, item))
                    {
                        // The box goes where the name was, once every tile is drawn; see RenameBox.
                        _renameAt = (new Vector2(corner.X + 2f, y - 2f), tile.X - 4f, false);
                        ImGui.PopID();
                        continue;
                    }

                    foreach (string part in LinesOf(item.Shown, tile.X - 8f))
                    {
                        string seen = ShownText.Of(part);
                        float wide = ImGui.CalcTextSize(seen).X;
                        draw.AddText(new Vector2(MathF.Floor(corner.X + ((tile.X - wide) / 2f)), y), name, seen);
                        y += line;
                    }

                    ImGui.PopID();
                }
            }
        }

        clipper.End();
        clipper.Destroy();
        ImGui.PopStyleVar();
        return activated;
    }

    /// <summary>
    /// The arrow on an image cut into slices or a model, at <paramref name="at"/>: pointing right while
    /// its slices or its parts are hidden, left while they are shown beside it, and a click on it either way.
    /// </summary>
    private void Fold(ProjectViewModel project, AssetEntryViewModel file, Vector2 at, ImDrawListPtr draw)
    {
        bool open = project.IsUnfolded(file);
        const float radius = 8f;
        // Over the tile's own button, which takes the press first.
        bool over = Vector2.Distance(ImGui.GetIO().MousePos, at) <= radius + 1f && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        draw.AddCircleFilled(at, radius, ImGui.GetColorU32(over ? ImGuiCol.ButtonHovered : ImGuiCol.Button));
        string caret = open ? Icons.CaretLeft : Icons.CaretRight;
        Vector2 wide = ImGui.CalcTextSize(caret);
        draw.AddText(at - (wide / 2f), ImGui.GetColorU32(ImGuiCol.Text), caret);
        _projectPlaces[$"{file.Path}:fold"] = (at - new Vector2(radius), at + new Vector2(radius));

        if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            Later(() => project.Unfold(file, !open));
        }
    }

    /// <summary>The Project panel's pictures drawn, by the item they are of: the texture each is in, the picture given it, and the frame it was last drawn in.</summary>
    private readonly Dictionary<string, (uint Texture, int Version, int Drawn)> _thumbnails = new(StringComparer.Ordinal);

    /// <summary>
    /// Draws the picture of an image or a slice of one on a tile - a square <paramref name="side"/>
    /// across at <paramref name="min"/>, a shade lighter than the panel - giving the picture a paint
    /// texture of its own first: whether there was one to draw. A picture no larger than the square
    /// is enlarged by whole pixels and drawn crisp, as pixel art is; a larger one is made to fit, drawn
    /// smooth. The textures are handed out again, the one drawn longest ago first, once there are more
    /// pictures than <see cref="ThumbnailSlots"/>.
    /// </summary>
    private bool Thumbnail(ImDrawListPtr draw, ProjectViewModel project, ProjectItemViewModel item, Vector2 min, float side, bool cut)
    {
        if (UploadTexture is null || project.ThumbnailOf(item) is not { } picture)
        {
            return false;
        }

        int frame = ImGui.GetFrameCount();
        if (!_thumbnails.TryGetValue(item.Path, out (uint Texture, int Version, int Drawn) given) || given.Version != picture.Version)
        {
            uint texture = given.Texture;
            if (texture == 0 && _thumbnails.Count < ThumbnailSlots)
            {
                texture = ThumbnailTextures + (uint)_thumbnails.Count;
            }
            else if (texture == 0)
            {
                KeyValuePair<string, (uint Texture, int Version, int Drawn)> oldest = _thumbnails.MinBy(drawn => drawn.Value.Drawn);
                _thumbnails.Remove(oldest.Key);
                texture = oldest.Value.Texture;
            }

            Action<uint, uint, uint, byte[]> upload = picture.Exact ? UploadNearestTexture ?? UploadTexture : UploadTexture;
            try
            {
                upload(texture, (uint)picture.Width, (uint)picture.Height, picture.Pixels);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "project", $"{item.Path}'s picture could not be shown: {refused.Message}");
                return false;
            }

            given = (texture, picture.Version, frame);
        }

        _thumbnails[item.Path] = given with { Drawn = frame };

        // Whole pixels larger where it fits, so each of the image's pixels is a square on screen.
        float scale = picture.Exact && picture.Width <= side && picture.Height <= side
            ? MathF.Max(1f, MathF.Floor(MathF.Min(side / picture.Width, side / picture.Height)))
            : MathF.Min(side / picture.Width, side / picture.Height);
        var size = new Vector2(MathF.Max(1f, MathF.Round(picture.Width * scale)), MathF.Max(1f, MathF.Round(picture.Height * scale)));
        Vector2 at = new(MathF.Floor(min.X + ((side - size.X) / 2f)), MathF.Floor(min.Y + ((side - size.Y) / 2f)));

        draw.AddRectFilled(min, min + new Vector2(side), ImGui.GetColorU32(ImGuiCol.FrameBg), MathF.Min(4f, side / 8f));
        draw.AddImage((IntPtr)given.Texture, at, at + size, Vector2.Zero, Vector2.One, Halved(0xFFFFFFFF, cut));
        return true;
    }

    /// <summary>The contents as a list, one line each.</summary>
    /// <returns>What was double-clicked, if anything.</returns>
    private unsafe ProjectItemViewModel? DrawProjectList(ProjectViewModel project)
    {
        IReadOnlyList<ProjectItemViewModel> items = project.Contents;
        ProjectItemViewModel? activated = null;
        uint text = ImGui.GetColorU32(ImGuiCol.Text);

        // A list, so the rows meet -- the same reason as the hierarchy's. Each row the whole width,
        // a line tall.
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 0f));
        var row = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetTextLineHeight());
        _itemLayout = new ItemLayout(Scrolled(ImGui.GetCursorScreenPos()), row, row with { X = 0f }, 1);

        if (project.Pings != _pingScrolled && project.Pinged is { } pinged && Index(items, pinged) is >= 0 and var shown)
        {
            ScrollToPinged(project, shown, row.Y);
        }

        ImGuiListClipperPtr clipper = new(ImGuiNative.ImGuiListClipper_ImGuiListClipper());
        clipper.Begin(items.Count);

        while (clipper.Step())
        {
            for (int at = clipper.DisplayStart; at < clipper.DisplayEnd; at++)
            {
                ProjectItemViewModel item = items[at];
                ImGui.PushID(item.Path);

                // The row, and then what is on it written over it, as the hierarchy's are: an icon
                // for what it is, and its name - with, in a search, the folder it was found in.
                float left = ImGui.GetCursorPosX();

                if (Buttons.Selectable("##item", project.IsPicked(item), ImGuiSelectableFlags.AllowOverlap | ImGuiSelectableFlags.AllowDoubleClick))
                {
                    project.Click(item, ImGui.GetIO().KeyCtrl, ImGui.GetIO().KeyShift);
                }

                // Its state in Git at the row's right end.
                Vector2 rowEnd = ImGui.GetItemRectMax();
                float rowHigh = ImGui.GetItemRectSize().Y;
                GitMark(ImGui.GetWindowDrawList(), item, new Vector2(rowEnd.X - ImGui.GetFontSize(), rowEnd.Y - (rowHigh / 2f)), ImGui.GetFontSize() * 0.94f);

                DrawPinged(project, item);
                Placed(item.Path);

                if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    activated = item;
                }

                DragSource(project, item, alone: false);
                if (item is FolderViewModel into)
                {
                    DropTarget(project, into);
                }

                ItemMenu(project, item);

                    // Not over the box its name is being typed in, nor while something is dragged.
                if (_dragging is null && !ReferenceEquals(project.Renaming, item))
                {
                    Tooltips.ForItem(TooltipOf(item));
                }

                bool faint = item is AssetEntryViewModel { Usable: false };
                bool cut = project.IsCut(item);

                ImGui.SameLine(left + (item is SliceEntryViewModel or ModelPartViewModel ? ImGui.GetFontSize() * 1.5f : 0f));
                float line = ImGui.GetTextLineHeight();
                if (Thumbnail(ImGui.GetWindowDrawList(), project, item, ImGui.GetCursorScreenPos(), line, cut))
                {
                    ImGui.Dummy(new Vector2(line, line));
                }
                else
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, Halved(IconColorOf(item, text), cut));
                    ImGui.TextUnformatted(IconOf(item));
                    ImGui.PopStyleColor();
                }

                ImGui.SameLine();

                // An image cut into slices: its arrow after its icon.
                if (item is AssetEntryViewModel unfolds && project.CanUnfold(unfolds))
                {
                    float size = ImGui.GetTextLineHeight();
                    Vector2 foldAt = ImGui.GetCursorScreenPos();
                    Fold(project, unfolds, foldAt + new Vector2(size / 2f, size / 2f), ImGui.GetWindowDrawList());
                    ImGui.Dummy(new Vector2(size, size));
                    ImGui.SameLine();
                }

                if (ReferenceEquals(project.Renaming, item))
                {
                    // Where the name goes; the box is drawn there once the list is, see RenameBox.
                    _renameAt = (ImGui.GetCursorScreenPos(), MathF.Max(ImGui.GetFontSize() * 6f, ImGui.GetContentRegionAvail().X), true);
                    ImGui.NewLine();
                    ImGui.PopID();
                    continue;
                }

                ImGui.PushStyleColor(ImGuiCol.Text, Halved(faint ? ImGui.GetColorU32(FaintText) : text, cut));
                ImGui.TextUnformatted(ShownText.Of(item.Shown));
                ImGui.PopStyleColor();

                if (project.Searching && item is AssetEntryViewModel { Folder: var folder })
                {
                    ImGui.SameLine();
                    Said(folder);
                }

                ImGui.PopID();
            }
        }

        clipper.End();
        clipper.Destroy();
        ImGui.PopStyleVar();
        return activated;
    }

    /// <summary>
    /// The line along the bottom of the contents: what is picked, where it is, the button that
    /// opens or loads it and what the engine makes of it; and the slider at the right-hand end.
    /// </summary>
    private void DrawProjectStatus(ProjectViewModel project)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        float spacing = style.ItemSpacing.X;
        float left = ImGui.GetCursorPosX();
        float right = left + ImGui.GetContentRegionAvail().X;
        float slider = MathF.Max(ImGui.CalcTextSize("Size").X, ImGui.CalcTextSize("List").X) + spacing + IconSliderWidth;

        ImGui.AlignTextToFramePadding();

        if (project.PickedItems.Count > 1)
        {
            // How many, and of what; each is acted on from the menus and the keys, and none from here.
            float room = right - left - slider - (3f * spacing);
            ImGui.TextUnformatted(Fit($"{project.PickedCount} picked", room));
            ImGui.SameLine(right - slider);
        }
        else if (project.Picked is { } picked)
        {
            float room = right - left - slider - (3f * spacing);
            // The picked item's action, Open or Instance, where it has one; a material has none.
            float button = project.CanAct ? ImGui.CalcTextSize("Open").X + (style.FramePadding.X * 2f) : 0f;
            string path = picked.Path;
            float pathRoom = MathF.Min(ImGui.CalcTextSize(path).X, MathF.Max(0f, (room - button) * 0.55f));

            ImGui.TextUnformatted(Fit(path, pathRoom));
            if (project.CanAct)
            {
                ImGui.SameLine();
                if (Buttons.Text("Open"))
                {
                    project.Activate(picked);
                }
            }

            float reportRoom = room - pathRoom - button - spacing;
            if (reportRoom > ImGui.GetFontSize() * 2f)
            {
                ImGui.SameLine();
                Said(Fit(picked.Report, reportRoom));
            }

            ImGui.SameLine(right - slider);
        }
        else
        {
            ImGui.SetCursorPosX(right - slider);
        }

        Said(project.IsList ? "List" : "Size");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(IconSliderWidth);

        int size = project.IconSize;
        if (ImGui.SliderInt("##size", ref size, 0, 100, string.Empty))
        {
            project.IconSize = size;
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            Layout.Changed();
        }

        Tooltips.ForItem("How big the icons are; all the way to the left is a list");
    }

    /// <summary>What an item's tooltip says: where it is, and what it is.</summary>
    private static string TooltipOf(ProjectItemViewModel item) => $"{item.Path}\n{item.Report}";

    /// <summary>The lines a name takes under its icon, kept while the icons stay the same width.</summary>
    private IReadOnlyList<string> LinesOf(string name, float width)
    {
        if (width != _nameWidth || _nameLines.Count > 4096)
        {
            _nameLines.Clear();
            _nameWidth = width;
        }

        if (!_nameLines.TryGetValue(name, out IReadOnlyList<string>? lines))
        {
            lines = NameLines.Of(name, width, Measure, NameLinesMost);
            _nameLines[name] = lines;
        }

        return lines;
    }

    /// <summary>Text cut with an ellipsis to fit <paramref name="width"/>.</summary>
    private static string Fit(string text, float width) => NameLines.Of(text, width, Measure, 1)[0];

    private static float Measure(string text) => ImGui.CalcTextSize(text).X;

    /// <summary>What a text file is drawn as, by its extension: file-md for a <c>.md</c>, file-txt for a <c>.txt</c>.</summary>
    internal static string TextIconOf(string path) =>
        path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? Icons.FileMd : Icons.FileTxt;

    /// <summary>What an item in the project browser is drawn as: a folder, or what its file loads as.</summary>
    private static string IconOf(ProjectItemViewModel item) => item switch
    {
        AssetEntryViewModel { IsVariant: true } => Icons.CubeFocus,
        AssetEntryViewModel { IsText: true } text => TextIconOf(text.Path),
        AssetEntryViewModel file => IconOf(file.Flavor),
        SliceEntryViewModel => Icons.ImageSquare,
        ModelPartViewModel { Kind: ModelPartKind.Mesh } => Icons.Cube,
        ModelPartViewModel { Kind: ModelPartKind.Material } => Icons.Sphere,
        ModelPartViewModel { Kind: ModelPartKind.Clip } => Icons.FilmStrip,
        ModelPartViewModel => Icons.Bone,
        _ => Icons.Folder,
    };

    /// <summary>
    /// What color an item's icon is: amber for a folder, green for a C# file, violet for a shader,
    /// sky for a material, coral for a sound clip, teal for a prefab, orange for Rust, yellow for a
    /// script of the game's page, faint for a file there is nothing to do with here, and the text's
    /// own for the rest.
    /// </summary>
    internal static uint IconColorOf(ProjectItemViewModel item, uint text) => item switch
    {
        FolderViewModel => ImGui.GetColorU32(FolderColor),
        ModelPartViewModel { Kind: ModelPartKind.Material } => ImGui.GetColorU32(MaterialColor),
        ModelPartViewModel { Kind: ModelPartKind.Clip or ModelPartKind.Skeleton } => ImGui.GetColorU32(ClipColor),
        ModelPartViewModel => ImGui.GetColorU32(PrefabColor),
        AssetEntryViewModel { IsScript: true } => ImGui.GetColorU32(ScriptColor),
        AssetEntryViewModel { IsShader: true } => ImGui.GetColorU32(ShaderColor),
        AssetEntryViewModel { IsMaterial: true } => ImGui.GetColorU32(MaterialColor),
        AssetEntryViewModel { IsAudio: true } => ImGui.GetColorU32(AudioColor),
        AssetEntryViewModel { IsController: true } => ImGui.GetColorU32(ControllerColor),
        AssetEntryViewModel { IsAnimationClip: true } => ImGui.GetColorU32(ClipColor),
        AssetEntryViewModel { IsUiDocument: true } => ImGui.GetColorU32(UiDocumentColor),
        AssetEntryViewModel { IsStyleSheet: true } => ImGui.GetColorU32(StyleSheetColor),
        AssetEntryViewModel { IsStringTable: true } => ImGui.GetColorU32(StringTableColor),
        AssetEntryViewModel { IsLocalized: true } => ImGui.GetColorU32(LocalizedColor),
        AssetEntryViewModel { IsRust: true } => ImGui.GetColorU32(RustColor),
        AssetEntryViewModel { IsWebScript: true } => ImGui.GetColorU32(WebScriptColor),
        AssetEntryViewModel { IsNativeLibrary: true } => text,
        AssetEntryViewModel { IsDataAsset: true, Usable: true } => ImGui.GetColorU32(DataAssetColor),
        AssetEntryViewModel { Flavor: AssetFlavor.Prefab, Usable: true } => ImGui.GetColorU32(PrefabColor),
        AssetEntryViewModel { Usable: false } => ImGui.GetColorU32(FaintText),
        _ => text,
    };

    /// <summary>
    /// <paramref name="color"/> at half its strength when <paramref name="cut"/>, so what is cut and
    /// waiting to be pasted is faint; as it is otherwise.
    /// </summary>
    internal static uint Halved(uint color, bool cut) =>
        cut ? (color & 0x00FF_FFFFu) | ((color >> 25) << 24) : color;

    /// <summary>
    /// What a file in the project browser is drawn as, by what it is: Phosphor's image for a
    /// texture, cube for a model and a prefab, the prefab's in teal, film-slate for a scene,
    /// file-c-sharp for a script, file-code for a shader, sphere for a material, file-audio for a sound
    /// clip, person-simple-run for an animator controller, film-strip for an animation clip,
    /// layout for a UI document, file-css for a stylesheet, file-rs for a crate's Rust, file-js for
    /// a script of the game's page, cpu for a package's native library, blueprint for a data asset,
    /// text-aa for a font, translate for a string table, globe for a localized asset, file-txt for a text
    /// file - file-md for a <c>.md</c>, <see cref="TextIconOf"/> - and file-dashed for a file the engine
    /// does not read.
    /// </summary>
    internal static string IconOf(AssetFlavor flavor) => flavor switch
    {
        AssetFlavor.DataAsset => Icons.Blueprint,
        AssetFlavor.Font => Icons.TextAa,
        AssetFlavor.Text => Icons.FileTxt,
        AssetFlavor.Image => Icons.Image,
        AssetFlavor.Model => Icons.Cube,
        AssetFlavor.Prefab => Icons.Cube,
        AssetFlavor.Scene => Icons.FilmSlate,
        AssetFlavor.Script => Icons.FileCSharp,
        AssetFlavor.Shader => Icons.FileCode,
        AssetFlavor.Material => Icons.Sphere,
        AssetFlavor.Audio => Icons.FileAudio,
        AssetFlavor.Controller => Icons.PersonSimpleRun,
        AssetFlavor.AnimationClip => Icons.FilmStrip,
        AssetFlavor.UiDocument => Icons.Layout,
        AssetFlavor.RenderTexture => Icons.MonitorPlay,
        AssetFlavor.StyleSheet => Icons.FileCss,
        AssetFlavor.StringTable => Icons.Translate,
        AssetFlavor.Localized => Icons.Globe,
        AssetFlavor.Rust => Icons.FileRs,
        AssetFlavor.WebScript => Icons.FileJs,
        AssetFlavor.NativeLibrary => Icons.Cpu,
        _ => Icons.FileDashed,
    };
}
