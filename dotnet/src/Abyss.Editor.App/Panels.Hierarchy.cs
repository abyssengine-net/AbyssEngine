using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The Hierarchy panel: the scene's entities as a tree, picked, renamed, dragged, dropped and made,
/// and the menus and keys that act on them.
/// </summary>
internal sealed partial class Panels
{
    // -------------------------------------------------------------------------------------------
    // The panels
    // -------------------------------------------------------------------------------------------

    private void DrawHierarchy()
    {
        HierarchyViewModel tree = _editor.Hierarchy;

        if (!IsOpen(Hierarchy))
        {
            return;
        }

        // A row runs from one side of the panel to the other, highlight and all; see DrawEntity. So
        // the panel has no side margin of its own, and what sits above the rows is given the usual
        // one back. Popped straight after Begin, which is where a window takes its padding from
        // the style: a tooltip opened inside must not inherit it.
        Vector2 padding = ImGui.GetStyle().WindowPadding;
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(0f, padding.Y));
        bool open = BeginPanel(Hierarchy);
        ImGui.PopStyleVar();

        if (!open)
        {
            ImGui.End();
            return;
        }

        _hierarchyItems.Clear();
        _entityPlaces.Clear();

        if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
        {
            _filesLast = false;
            _tilesLast = false;
        }

        // A name that started being typed since the last frame: its box takes the keyboard. One
        // that was being typed when the frame began and whose box is not drawn — its row hidden
        // under a parent closed, or by a search — is given as typed, after the rows.
        bool renameStarts = !ReferenceEquals(tree.Renaming, _entityRenameSeen);
        _entityRenameSeen = tree.Renaming;
        if (renameStarts)
        {
            _entityRenameFocused = null;
        }

        _entityRenameDrawn = false;
        EntityViewModel? naming = renameStarts ? null : tree.Renaming;

        // A drag begun here that has ended, on a row or on nothing, carries nothing any more; and
        // why it cannot go where it is over is found again, over whatever that is now.
        if (!DraggingEntity())
        {
            _draggingEntity = null;
            _entityDragRow = 0;
        }

        ulong menuRow = _entityMenuRow;
        _entityMenuRow = 0;

        _refused = _refusing;
        _refusing = null;

        ImGui.Indent(padding.X);

        // A file open on its own: the way back to the scene it set aside, and what is open.
        if (_editor.Stage is { } stage)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
            if (Buttons.Small($"{Icons.CaretLeft} {stage.SetAside}"))
            {
                _headingRequest = Request.LeaveDocument;
            }

            ImGui.PopStyleColor();
            _hierarchyItems["back"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem($"Back to {stage.SetAside}, asked first about what changed in {stage.Name}");
            ImGui.SameLine(0f, 4f);
            Said(Icons.CaretRight);
            ImGui.SameLine(0f, 4f);
            switch (stage.Kind)
            {
                case StageKind.UiDocument:
                    Said($"{Icons.AppWindow} {stage.Name}", UiDocumentColor);
                    break;
                case StageKind.Prefab:
                    Said($"{(_editor.Project.Entries.Any(entry => entry.IsVariant && entry.AssetPath == stage.Path) ? Icons.CubeFocus : Icons.Cube)} {stage.Name}", PrefabColor);
                    break;
                default:
                    Said($"{Icons.Cube} {stage.Name}");
                    ImGui.SameLine(0f, 6f);
                    Dim("read-only");
                    Tooltips.ForItem("A model's prefab, which its import makes: changed in its import settings, or in a prefab made of an instance of it");
                    break;
            }

            ImGui.Separator();
        }

        // The Create menu, at the same end of the same line as the Project panel's: what it makes
        // goes at the top, as what the main menu makes does.
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        ImGui.BeginDisabled(tree.ReadOnly);
        if (IconButton("create", Icons.Plus, new Vector2(ImGui.GetFrameHeight(), 0f)))
        {
            ImGui.OpenPopup("##create-menu");
        }

        ImGui.EndDisabled();
        _createAt = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.PopStyleColor();
        Tooltips.ForItem("Make an entity");

        if (ImGui.BeginPopup("##create-menu"))
        {
            CreateItems(tree, null);
            ImGui.EndPopup();
        }

        ImGui.SameLine(0f, 2f);

        // The hint spells out the syntax, because a prefix nobody can see is a feature nobody finds.
        // The model's text, read every frame rather than kept here: a search is emptied from
        // elsewhere too (a reveal that the search was hiding), and a copy here would go on showing
        // words that filter nothing.
        string search = tree.Search;
        ImGui.SetNextItemWidth(-padding.X);
        if (ImGui.InputTextWithHint("##search", SearchHint, ref search, SearchLimit))
        {
            tree.Search = search;
        }

        // Up or Down gives the keys to the rows, whose next press moves the pick; see
        // HierarchyViewModel.FromSearch.
        if (ImGui.IsItemActive() && (ImGui.IsKeyPressed(ImGuiKey.UpArrow, false) || ImGui.IsKeyPressed(ImGuiKey.DownArrow, false)))
        {
            HeldControl.LetGo();
            _hierarchyLater += tree.FromSearch;
        }

        _hierarchyItems["##search"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        // Not while typing: the box is where the pointer rests, and a tooltip would cover the rows
        // the typing is changing.
        if (!ImGui.IsItemActive() && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip) && Tooltips.Begin(SyntaxSize()))
        {
            if (ImGui.BeginTable("##syntax", 2))
            {
                foreach ((string typed, string means) in SearchSyntax)
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(typed);
                    ImGui.TableNextColumn();
                    Said(means);
                }

                ImGui.EndTable();
            }

            ImGui.EndTooltip();
        }

        if (Buttons.Small("Expand"))
        {
            tree.ExpandEverything.Execute(null);
        }

        ImGui.SameLine();
        if (Buttons.Small("Collapse"))
        {
            tree.CollapseEverything.Execute(null);
        }

        ImGui.SameLine();
        // The text rather than `Searching`, which is false for a `t:` that asks nothing yet — and
        // that is still text in the box somebody may want gone.
        if (Buttons.Small("Clear") && tree.Search.Length > 0)
        {
            tree.ClearSearch.Execute(null);
        }

        ImGui.SameLine();
        bool engine = tree.ShowEngineEntities;
        if (ImGui.Checkbox("Engine", ref engine))
        {
            tree.ShowEngineEntities = engine;
        }


        Said(tree.Summary);
        ImGui.Unindent(padding.X);
        ImGui.Separator();

        // Rows meet. The spacing the rest of the interface puts between controls reads as a
        // margin once the controls are a list, and a highlight that stops short of the next row
        // reads as a gap in the list rather than as a gap around a control.
        _menuSpacing = ImGui.GetStyle().ItemSpacing;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 0f));

        if (ImGui.BeginChild("##rows"))
        {
            // A page: as many rows as fit, a row being a line of text high; see DrawEntity.
            _hierarchyPage = (int)MathF.Floor(ImGui.GetWindowHeight() / ImGui.GetTextLineHeight());

            // Each scene's heading before the first of its rows, or where they would be while it is
            // folded, and its rows a step in from it. A world with no scene has no headings, and its
            // rows are where they always were.
            IReadOnlyList<SceneHeadingViewModel> headings = tree.Headings;
            float margin = padding.X + (headings.Count > 0 ? HeadingStep : 0f);
            int heading = 0;

            // Only the rows on show are drawn, and those that must be wherever they are scrolled to;
            // the others are counted into the list's height alone, so it scrolls as if they were all
            // there. A game playing makes thousands of entities, and a row drawn for each costs a
            // millisecond a frame. The few headings are always drawn.
            IReadOnlyList<EntityViewModel> rows = tree.Entities;
            float line = ImGui.GetTextLineHeight();
            float from = ImGui.GetScrollY() - line;
            float to = ImGui.GetScrollY() + ImGui.GetWindowHeight() + line;
            float y = ImGui.GetCursorPosY();
            bool flowing = true;

            for (int at = 0; at < rows.Count; at++)
            {
                while (heading < headings.Count && headings[heading].At <= at)
                {
                    ImGui.SetCursorPosY(y);
                    DrawHeading(headings[heading++], padding.X);
                    y = ImGui.GetCursorPosY();
                    flowing = true;
                }

                EntityViewModel row = rows[at];
                bool shown = y + line > from && y < to;
                if (!shown && row.Id != _keepInView && row.Id != _scrollTo && row.Id != _entityDragRow && row.Id != menuRow && !ReferenceEquals(row, tree.Renaming))
                {
                    y += line;
                    flowing = false;
                    continue;
                }

                if (!flowing)
                {
                    ImGui.SetCursorPosY(y);
                    flowing = true;
                }

                DrawEntity(tree, row, margin, renameStarts);
                y = ImGui.GetCursorPosY();
            }

            while (heading < headings.Count)
            {
                ImGui.SetCursorPosY(y);
                DrawHeading(headings[heading++], padding.X);
                y = ImGui.GetCursorPosY();
                flowing = true;
            }

            // The rows left out still reach as far down as they would.
            if (!flowing)
            {
                ImGui.SetCursorPosY(y);
                ImGui.Dummy(Vector2.Zero);
            }

            // Under the last row, as far down as the panel goes, or a row's height where the list
            // runs past it: last among the entities with no parent.
            if (_draggingEntity is { } dragged)
            {
                Vector2 room = ImGui.GetContentRegionAvail();
                ImGui.InvisibleButton("##below", new Vector2(MathF.Max(room.X, 1f), MathF.Max(room.Y, ImGui.GetTextLineHeight())));

                if (ImGui.BeginDragDropTarget())
                {
                    (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                    Offer(tree.DropAtEnd(dragged), () => Line(min.X + padding.X, max.X, min.Y));
                    ImGui.EndDragDropTarget();
                }
            }
            else if (DraggedImageOrLocalized is { } image)
            {
                // An image from the Project panel, let go of under the rows: a sprite drawing it, at
                // the top.
                Vector2 room = ImGui.GetContentRegionAvail();
                ImGui.InvisibleButton("##below", new Vector2(MathF.Max(room.X, 1f), MathF.Max(room.Y, ImGui.GetTextLineHeight())));
                _hierarchyItems["below"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

                if (ImGui.BeginDragDropTarget())
                {
                    unsafe
                    {
                        if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
                        {
                            tree.Create(NewEntity.Drawing(image), null);
                        }
                    }

                    ImGui.EndDragDropTarget();
                }
            }
            else if (DraggedSlice is var (sliced, slice))
            {
                // A slice, let go of under the rows: a sprite drawing it, at the top.
                Vector2 room = ImGui.GetContentRegionAvail();
                ImGui.InvisibleButton("##below", new Vector2(MathF.Max(room.X, 1f), MathF.Max(room.Y, ImGui.GetTextLineHeight())));
                _hierarchyItems["below"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

                if (ImGui.BeginDragDropTarget())
                {
                    unsafe
                    {
                        if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
                        {
                            tree.Create(NewEntity.Drawing(sliced, slice), null);
                        }
                    }

                    ImGui.EndDragDropTarget();
                }
            }
            else if (DraggedPrefab is not null)
            {
                // A prefab or a model, let go of under the rows: an instance of it, at the top, or under
                // the top entity of the prefab open on its own.
                Vector2 room = ImGui.GetContentRegionAvail();
                ImGui.InvisibleButton("##below", new Vector2(MathF.Max(room.X, 1f), MathF.Max(room.Y, ImGui.GetTextLineHeight())));
                _hierarchyItems["below"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                PrefabDropTarget(null);
            }
            else if (DraggedUiDocument is not null && _editor.Stage is { IsUi: true })
            {
                // A UI document, let go of under the rows of the one open on its own: placed in it,
                // under its top element.
                Vector2 room = ImGui.GetContentRegionAvail();
                ImGui.InvisibleButton("##below", new Vector2(MathF.Max(room.X, 1f), MathF.Max(room.Y, ImGui.GetTextLineHeight())));
                _hierarchyItems["below"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                TemplateDropTarget(null);
            }
            else if (DraggedFrames is { } frames)
            {
                // Images or slices together, let go of under the rows: a sprite playing them, at the top.
                Vector2 room = ImGui.GetContentRegionAvail();
                ImGui.InvisibleButton("##below", new Vector2(MathF.Max(room.X, 1f), MathF.Max(room.Y, ImGui.GetTextLineHeight())));
                _hierarchyItems["below"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

                if (ImGui.BeginDragDropTarget())
                {
                    unsafe
                    {
                        if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
                        {
                            _editor.Animate(frames, null);
                        }
                    }

                    ImGui.EndDragDropTarget();
                }
            }

            // A right-click on no row lets go of what is picked, and offers what can be pasted and
            // made at the top, so what is made is not put under what had been picked. A left click
            // there lets go of it too.
            if (ImGui.IsWindowHovered()
                && (ImGui.IsMouseClicked(ImGuiMouseButton.Right) || ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                && !ImGui.IsAnyItemHovered())
            {
                tree.Deselect();
            }

            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, _menuSpacing);
            if (ImGui.BeginPopupContextWindow("##space", ImGuiPopupFlags.MouseButtonRight | ImGuiPopupFlags.NoOpenOverItems))
            {
                ChangeEntityItems(tree, null);
                ImGui.Separator();
                CreateItems(tree, null);

                // The game's interface, as it plays: its documents listed under a heading of their own.
                ImGui.Separator();
                if (Menus.Item("Show the Game's Interface", Icons.AppWindow, selected: tree.ShowInterface, enabled: _editor.Play.IsPlaying))
                {
                    tree.ShowInterface = !tree.ShowInterface;
                }

                _hierarchyItems["show-interface"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                Tooltips.ForItem(_editor.Play.IsPlaying
                    ? "Lists the UI documents the game shows, under a heading of their own: looked at and picked, nothing of them changed for good"
                    : "Lists the UI documents the game shows, while it plays");
                ImGui.EndPopup();
            }

            ImGui.PopStyleVar();
        }

        ImGui.EndChild();
        ImGui.PopStyleVar();

        HierarchyKeys(tree);

        if (naming is not null && !_entityRenameDrawn && ReferenceEquals(tree.Renaming, naming))
        {
            tree.EndRename(true);
        }

        // After the rows, as a fold is: a rename ends by setting off a change, and a delete lets go
        // of what is picked.
        Action? later = _hierarchyLater;
        _hierarchyLater = null;
        later?.Invoke();

        // After the rows, as a fold is: making one opens the row it goes under, and the capture
        // that has it adds a row.
        if (_creating is { } creating)
        {
            _creating = null;
            tree.Create(creating.What, creating.Under);
        }

        // After the rows, as a fold is: a move opens the parent it went under, which rebuilds the
        // list the loop above walks.
        if (_droppedEntity is { } drop)
        {
            _droppedEntity = null;
            tree.Drop(drop);
        }

        // After the rows, never inside them. Opening or closing a row rebuilds the list the loop
        // above is walking, and a collection cannot be changed while it is being enumerated -- so
        // doing it where it is clicked ends the frame in an exception instead of a fold.
        //
        // It is the rule the engine queue already follows, for the same reason: a panel is drawn
        // in the middle of building a frame and must not restructure what the frame is reading.
        if (_folding is { } fold)
        {
            _folding = null;
            tree.Fold(fold.Row, !fold.Row.IsExpanded, fold.Under);
        }

        if (_foldingHeading is { } folded)
        {
            _foldingHeading = null;
            tree.Fold(folded, !folded.IsExpanded);
        }

        ImGui.End();
    }

    /// <summary>How far a scene's rows are in from its heading: one step of the tree.</summary>
    private const float HeadingStep = 12f;

    /// <summary>
    /// Draws a scene's heading in the hierarchy: a band across the panel in the heading color, a
    /// fold arrow, the film-slate a scene file has in the Project panel, the scene's name, and ⋮ at
    /// the end for what can be done with the scene, which a right-click on the band opens too. A
    /// click on the band folds it. The heading of the entities in no scene has the infinity sign and
    /// nothing at its end.
    /// </summary>
    /// <param name="heading">Which.</param>
    /// <param name="margin">How far in from the panel's edge its arrow starts, as a root row's does.</param>
    private void DrawHeading(SceneHeadingViewModel heading, float margin)
    {
        ImGui.PushID($"scene-{heading.Scene.Value}");

        Vector2 start = ImGui.GetCursorScreenPos();
        float width = MathF.Max(ImGui.GetContentRegionAvail().X, 1f);
        float height = ImGui.GetFrameHeight();
        float line = ImGui.GetTextLineHeight();

        // The band first, the whole width, and what is on it drawn over it afterwards, as a row is;
        // what is drawn later takes the pointer where it is over the band.
        ImGui.SetNextItemAllowOverlap();
        if (ImGui.InvisibleButton("##heading", new Vector2(width, height)))
        {
            _foldingHeading = heading;
        }

        bool hovered = ImGui.IsItemHovered();
        bool menu = !heading.IsOutside && ImGui.IsItemClicked(ImGuiMouseButton.Right);
        _hierarchyItems[$"heading:{heading.Name}"] = (start, start + new Vector2(width, height));

        ImGui.GetWindowDrawList().AddRectFilled(
            start,
            start + new Vector2(width, height),
            ImGui.GetColorU32(hovered ? ImGuiCol.HeaderHovered : ImGuiCol.Header));

        ImGui.SetCursorScreenPos(new Vector2(start.X + margin, start.Y + ((height - line) * 0.5f)));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(2f, 0f));
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);

        if (ImGui.ArrowButton("##fold", heading.IsExpanded ? ImGuiDir.Down : ImGuiDir.Right))
        {
            _foldingHeading = heading;
        }

        ImGui.PopStyleColor();
        ImGui.PopStyleVar();
        ImGui.SameLine();

        if (heading.IsOutside)
        {
            Said(Icons.Infinity);
            ImGui.SameLine();
            Said(ShownText.Of(heading.Name));
        }
        else
        {
            ImGui.TextUnformatted(Icons.FilmSlate);
            ImGui.SameLine();

            // The open scene changed since it was saved, as an editor of documents marks one.
            bool unsaved = heading.Scene == _editor.OpenScene && _editor.SceneUnsaved;
            ImGui.TextUnformatted(unsaved ? ShownText.Of(heading.Name) + "*" : ShownText.Of(heading.Name));

            // How far along it is while it is not simply shown, at the band's end before its menu.
            if (heading.Busy is { } busy)
            {
                DrawLoading(heading, busy, start, width, height);
            }

            // What more there is to do with it, at the end of the band, bare until the pointer is over it.
            ImGui.SetCursorScreenPos(new Vector2(start.X + width - height - 4f, start.Y));
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
            if (IconButton($"scene-menu-{heading.Name}", Icons.DotsThreeVertical, new Vector2(height, height)))
            {
                menu = true;
            }

            ImGui.PopStyleColor();
            Tooltips.ForItem($"What can be done with {heading.Name}");
        }

        if (menu)
        {
            ImGui.OpenPopup("##scene-menu");
        }

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, _menuSpacing);
        if (ImGui.BeginPopup("##scene-menu"))
        {
            SceneItems(heading);
            ImGui.EndPopup();
        }

        ImGui.PopStyleVar();

        // Back to where the band ends, which is where the next row starts.
        ImGui.SetCursorScreenPos(new Vector2(start.X, start.Y + height));
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
    }

    /// <summary>
    /// Says at the end of a scene's heading how far along it is: <c>Loading 45%</c> or
    /// <c>Unloading</c> in amber after a turning ring, or <c>Ready · held</c> in green after a tick
    /// for one the game holds — its entities listed only once it is shown.
    /// </summary>
    private void DrawLoading(SceneHeadingViewModel heading, string text, Vector2 start, float width, float height)
    {
        bool held = heading.State == SceneState.Ready;
        uint ink = ImGui.GetColorU32(held ? HeldColor : LoadingColor);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();

        const float Ring = 9f;
        const float Gap = 6f;
        float said = ImGui.CalcTextSize(text).X;
        float lead = held ? ImGui.CalcTextSize(Icons.Check).X : Ring;
        float right = start.X + width - height - 8f;
        float left = right - said - Gap - lead;
        float y = start.Y + ((height - ImGui.GetTextLineHeight()) * 0.5f);

        if (held)
        {
            draw.AddText(new Vector2(left, y), ink, Icons.Check);
        }
        else
        {
            // A ring with a quarter of it missing, turning once in 0.9 seconds.
            var center = new Vector2(left + (Ring * 0.5f), start.Y + (height * 0.5f));
            float turn = (float)(ImGui.GetTime() * Math.Tau / 0.9);
            draw.PathArcTo(center, (Ring * 0.5f) - 1f, turn, turn + (MathF.PI * 1.5f), 12);
            draw.PathStroke(ink, ImDrawFlags.None, 2f);
        }

        draw.AddText(new Vector2(right - said, y), ink, text);
        _hierarchyItems[$"heading-busy:{heading.Name}"] = (new Vector2(left, start.Y), new Vector2(right, start.Y + height));
    }

    /// <summary>
    /// What a scene's heading offers: to save it and save it elsewhere, which is the File menu's,
    /// for the scene that is open; to show its file in the Project panel; and, while the game plays,
    /// to unload a scene the game loaded. Grayed, saying why, where it cannot.
    /// </summary>
    private void SceneItems(SceneHeadingViewModel heading)
    {
        string? whyNotSaved = Files.Busy
            ? "A file is being chosen"
            : heading.Scene != _editor.OpenScene
                ? $"{heading.Name} is not the scene that is open, which is what the editor saves"
                : _editor.Play.IsPlaying
                    ? "Stop the game first: while it plays, what is open is the game's, and Stop puts the scene back"
                    : null;

        if (Menus.Item("Save Scene", Icons.FloppyDisk, "Ctrl+S", enabled: whyNotSaved is null))
        {
            _headingRequest = Request.SaveScene;
        }

        _hierarchyItems["Save Scene"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNotSaved);

        if (Menus.Item("Save Scene As...", Icons.FloppyDiskBack, "Ctrl+Shift+S", enabled: whyNotSaved is null))
        {
            _headingRequest = Request.SaveSceneAs;
        }

        Tooltips.ForItem(whyNotSaved);

        string? whyNotShown = heading.Path.Length == 0
            ? $"{heading.Name} has never been saved, so it is in no file"
            : null;

        if (Menus.Item("Show in Project", Icons.FolderOpen, enabled: whyNotShown is null))
        {
            if (_editor.Project.ShowFile(heading.Path))
            {
                Show(Project);
            }
            else
            {
                Log.Write(LogSeverity.Warning, "scene", $"{heading.Path} is not in the project's folders, so the Project panel cannot show it");
            }
        }

        _hierarchyItems["Show in Project"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNotShown);
        ImGui.Separator();

        string? whyNotUnloaded = _editor.WhyNotUnloaded(heading);
        if (Menus.Item("Unload Scene", Icons.X, enabled: whyNotUnloaded is null))
        {
            _editor.Unload(heading);
        }

        Tooltips.ForItem(whyNotUnloaded);
    }

    /// <summary>Draws one row of the hierarchy.</summary>
    /// <param name="margin">How far in from the panel's edge a root row's arrow starts.</param>
    /// <param name="renameStarts">Whether a name began to be typed since the last frame, which the row's box then takes the keyboard for.</param>
    private void DrawEntity(HierarchyViewModel tree, EntityViewModel row, float margin, bool renameStarts)
    {
        ImGui.PushID((int)row.Index);

        // The row first, the whole width of the panel, and what is on it drawn over it
        // afterwards. A selectable after the arrow — which is what this was — starts where the
        // indentation ends, so the highlight stopped short of the panel's edge by one indent per
        // level, and the row had no room for anything but its name. Here the highlight is the
        // width of the panel at every depth.
        //
        // AllowOverlap is what lets the arrow — and whatever joins it — have the pointer when it
        // is over them: the library gives the hover to an item drawn later over one that allows
        // it. The name is text, which takes no pointer, so a click on it picks the row.
        //
        // Picked as it is let go of, which is the library's way with a selectable, and what a row
        // that can be dragged needs: a press on one of several picked keeps them all for a drag.
        // Ctrl, or Cmd on a Mac, adds it or takes it away, and Shift picks what is between; see
        // HierarchyViewModel.Click.
        ImGuiIOPtr io = ImGui.GetIO();
        if (Buttons.TreeRow("##row", row.IsPicked, ImGuiSelectableFlags.AllowOverlap))
        {
            tree.Click(row, io.KeyCtrl, io.KeyShift);
        }

        // A double-click frames it in the Scene panel, as F does.
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            _frameAsked = true;
        }

        _entityPlaces[row.Id] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (_keepInView == row.Id)
        {
            _keepInView = 0;
            Reveal();
        }

        EntityDragSource(tree, row);
        EntityDropTarget(tree, row, margin);
        MaterialDropTarget(row);

        // A right-click picks the row, as a left one does, unless it is one of what is picked,
        // which stays for the menu to act on; the menu offers to cut, copy, paste beside or under
        // it, rename, duplicate or delete it, and after those, what can be made under it.
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            tree.Press(row, io.KeyCtrl, io.KeyShift);
        }

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, _menuSpacing);
        if (ImGui.BeginPopupContextItem("##made"))
        {
            _entityMenuRow = row.Id;
            ChangeEntityItems(tree, row);
            ImGui.Separator();
            CreateItems(tree, row);
            ImGui.Separator();
            PrefabItems(tree, row);
            ImGui.Separator();
            ViewItems(_hierarchyItems, "", action => _hierarchyLater += action);
            ImGui.EndPopup();
        }

        ImGui.PopStyleVar();

        ImGui.SameLine(margin + (row.Depth * 12f));

        // The arrow is a button rather than part of the row, because clicking a row selects it and
        // clicking its arrow must not. Tree nodes would fold the two together.
        //
        // With no padding above and below it, it is exactly as tall as the row's text, so a row is
        // one line high whether or not it has children and the highlights meet.
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(2f, 0f));

        if (row.CanCollapse)
        {
            // A bare triangle at rest. The button's own fill would otherwise be a box sitting on a
            // selected row's highlight; it still lights up under the pointer, which is how it reads
            // as something to click.
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);

            if (ImGui.ArrowButton("##fold", row.IsExpanded ? ImGuiDir.Down : ImGuiDir.Right))
            {
                // Remembered rather than done: see DrawHierarchy. With Alt, everything under it too.
                _folding = (row, io.KeyAlt);
            }

            ImGui.PopStyleColor();
        }
        else
        {
            ImGui.Dummy(new Vector2(ImGui.GetFrameHeight(), ImGui.GetFrameHeight()));
        }

        ImGui.PopStyleVar();
        ImGui.SameLine();

        // An engine entity is the world's own bookkeeping rather than the game's, and a row that
        // matched only because a search reached into a subtree is context rather than an answer.
        // Faint, too, is a row that is switched off, itself or by something above it, and one cut
        // and waiting to be pasted.
        bool faint = row.IsEngine || row.IsContext || row.IsInactive || row.IsCut;
        bool naming = ReferenceEquals(tree.Renaming, row);

        // An instance of a prefab, and what is in it, in the prefab's teal, icon and name; faint
        // too, it is a fainter teal, so it still says where it came from.
        bool teal = row.IsInPrefab;
        if (teal)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, faint ? PrefabColor with { W = 0.55f } : PrefabColor);
        }
        else if (faint)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.55f, 0.58f, 0.64f, 1f));
        }

        // An icon in front of the name. An entity has no type of its own, so it is the one icon for
        // every row, Phosphor's cube, in the name's color so that a faint row is faint all along.
        ImGui.TextUnformatted(Icons.Cube);
        ImGui.SameLine();

        if (!naming)
        {
            ImGui.TextUnformatted(ShownText.Of(row.Label));
        }

        if (teal || faint)
        {
            ImGui.PopStyleColor();
        }

        // Or, where the name was, the box a new one is typed into, in the ordinary color.
        if (naming)
        {
            EntityNameBox(tree, margin);
        }

        if (_scrollTo == row.Id)
        {
            _scrollTo = 0;
            ImGui.SetScrollHereY(0.5f);
        }

        ImGui.PopID();
    }

    /// <summary>
    /// What a hierarchy menu offers to make, under <paramref name="under"/> or at the top: Create
    /// Empty, 3D Object and Light, with the icons picked for them. Grayed, saying why, under a row
    /// nothing can go under.
    /// </summary>
    /// <remarks>
    /// Made once the rows are drawn, as a fold is. A row's menu has no Create Empty Child, since its
    /// Create Empty already makes the entity under the row.
    /// </remarks>
    private void CreateItems(HierarchyViewModel tree, EntityViewModel? under)
    {
        string? why = tree.WhyNotMadeUnder(under);

        if (Menus.Item("Create Empty", Icons.Cube, under is null ? "Ctrl+Shift+N" : null, enabled: why is null))
        {
            _creating = (NewEntity.Empty, under);
        }

        _hierarchyItems["Create Empty"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(why);
        ImGui.Separator();
        MadeItems(what => _creating = (what, under), why is null);
    }

    /// <summary>
    /// Prefab, on a row's menu, holding Open Prefab, Unpack and Unpack Completely for the instance
    /// what is picked is, or is in; grayed, saying why, where it is in none.
    /// </summary>
    /// <remarks>Done once the rows are drawn, as the rest of the menu is. The header has no icon.</remarks>
    private void PrefabItems(HierarchyViewModel tree, EntityViewModel? row)
    {
        string? why = tree.WhyNotUnpacked();
        bool open = Buttons.BeginMenu("Prefab", why is null);
        _hierarchyItems["Prefab"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(why);

        if (!open)
        {
            return;
        }

        string? closed = _editor.WhyNotPrefabOpened(row);
        if (Menus.Item("Open Prefab", Icons.FolderOpen, enabled: closed is null) && row is not null)
        {
            _hierarchyLater += () => _editor.OpenPrefab(row);
        }

        _hierarchyItems["Open Prefab"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(closed ?? "Opens the prefab on its own, the scene set aside, as a double-click on its file does");
        ImGui.Separator();

        if (Menus.Item("Unpack", Icons.BoxArrowUp))
        {
            _hierarchyLater += () => tree.Unpack(completely: false);
        }

        _hierarchyItems["Unpack"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Makes its entities the scene's own; a prefab it holds stays an instance of its own");

        if (Menus.Item("Unpack Completely", Icons.LinkBreak))
        {
            _hierarchyLater += () => tree.Unpack(completely: true);
        }

        _hierarchyItems["Unpack Completely"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Makes every entity under it the scene's own, the prefabs it holds too");
        ImGui.EndMenu();
    }

    /// <summary>
    /// Cut, Copy, Paste, Paste Special, Rename, Duplicate and Delete, on a row's menu, with the keys
    /// that do them, as the Project panel's are; each grayed, saying why, where it cannot; and Select
    /// All after them. On empty space, with no row, the menu is the row menu with nothing picked, so
    /// only Paste and Select All can be chosen.
    /// </summary>
    /// <remarks>
    /// What is picked is what each acts on — the row right-clicked, or every row picked when it is one
    /// of them — and Rename only while one is. Done once the rows are drawn, as a fold is.
    /// </remarks>
    private void ChangeEntityItems(HierarchyViewModel tree, EntityViewModel? row)
    {
        bool mac = OperatingSystem.IsMacOS();

        string? whyNotCut = row is null ? null : tree.WhyNotCut();
        if (Menus.Item("Cut", Icons.Scissors, mac ? "Cmd+X" : "Ctrl+X", enabled: row is not null && whyNotCut is null))
        {
            _hierarchyLater += () => tree.Cut();
        }

        _hierarchyItems["Cut"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNotCut);

        string? whyNotCopied = row is null ? null : tree.WhyNotCopied();
        if (Menus.Item("Copy", Icons.Copy, mac ? "Cmd+C" : "Ctrl+C", enabled: row is not null && whyNotCopied is null))
        {
            _hierarchyLater += () => tree.Copy();
        }

        _hierarchyItems["Copy"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNotCopied);

        PasteItems(tree, "");

        string? whyNotRenamed = row is null ? null : tree.WhyNotRenamed();
        if (Menus.Item("Rename", Icons.PencilSimple, mac ? "Enter" : "F2", enabled: row is not null && whyNotRenamed is null))
        {
            _hierarchyLater += () => tree.BeginRename(row);
        }

        _hierarchyItems["Rename"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNotRenamed);

        string? whyNotDuplicated = row is null ? null : tree.WhyNotDuplicated();
        if (Menus.Item("Duplicate", Icons.CopySimple, mac ? "Cmd+D" : "Ctrl+D", enabled: row is not null && whyNotDuplicated is null))
        {
            _hierarchyLater += () => tree.Duplicate();
        }

        _hierarchyItems["Duplicate"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNotDuplicated);

        string? why = row is null ? null : tree.WhyNotDeleted();
        if (Menus.Item("Delete", Icons.Trash, mac ? "Cmd+Backspace" : "Delete", enabled: row is not null && why is null))
        {
            _hierarchyLater += () => tree.Delete();
        }

        _hierarchyItems["Delete"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(why);

        ImGui.Separator();
        if (Menus.Item("Select All", Icons.SelectionAll, mac ? "Cmd+A" : "Ctrl+A", enabled: tree.Entities.Count > 0))
        {
            _hierarchyLater += tree.PickAll;
        }

        _hierarchyItems["Select All"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    /// <summary>
    /// Move to View, Align with View and Align View to Selected, on the Entity menu and a row's menu:
    /// what is picked put where the Scene panel's view is, or the view taken to it. Grayed, saying why,
    /// where they cannot; Ctrl+Alt+F and Ctrl+Shift+F do the first two, Cmd on a Mac.
    /// </summary>
    /// <param name="places">Where each item is recorded, under <paramref name="prefix"/>.</param>
    /// <param name="prefix">What tells the Entity menu's from the row menu's.</param>
    /// <param name="run">When what is chosen is done: at once from the Entity menu, once the rows are drawn from a row's.</param>
    private void ViewItems(Dictionary<string, (Vector2 Min, Vector2 Max)> places, string prefix, Action<Action> run)
    {
        string command = OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl";
        string? whyNot = _editor.WhyNotAligned(Overlay);
        string? whyNotViewed = _editor.WhyNotViewAligned(Overlay);

        if (Menus.Item("Move to View", Icons.ArrowsOutCardinal, $"{command}+Alt+F", enabled: whyNot is null) && Overlay is { } moving)
        {
            run(() => _editor.MoveToView(moving));
        }

        places[prefix + "Move to View"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNot);

        if (Menus.Item("Align with View", Icons.VideoCamera, $"{command}+Shift+F", enabled: whyNot is null) && Overlay is { } aligning)
        {
            run(() => _editor.AlignWithView(aligning));
        }

        places[prefix + "Align with View"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNot);

        if (Menus.Item("Align View to Selected", Icons.Eye, enabled: whyNotViewed is null) && Overlay is { } viewing)
        {
            run(() => _editor.AlignViewToSelected(viewing));
        }

        places[prefix + "Align View to Selected"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(whyNotViewed);
    }

    /// <summary>
    /// Paste, and Paste Special with its two Paste as Child, where the picked entity is — beside it,
    /// or under it — or at the top when none is; grayed, saying why, where nothing can be pasted.
    /// </summary>
    /// <remarks>
    /// Ctrl+Shift+V pastes as a child keeping its local transform, and Paste Special holds both that
    /// and the one keeping its world transform. Recorded under <paramref name="prefix"/>, which tells
    /// the row menu's, with none, from the Edit menu's.
    /// </remarks>
    private void PasteItems(HierarchyViewModel tree, string prefix)
    {
        bool mac = OperatingSystem.IsMacOS();
        string? whyNot = tree.WhyNotPasted();

        if (Menus.Item("Paste", Icons.Clipboard, mac ? "Cmd+V" : "Ctrl+V", enabled: whyNot is null))
        {
            Do(() => tree.Paste());
        }

        Record(prefix + "Paste");
        Tooltips.ForItem(tree.Clipboard.Count == 0 ? null : whyNot);

        string? whyNotUnder = tree.WhyNotPasted(asChild: true);
        bool special = Buttons.BeginMenu("Paste Special", whyNotUnder is null);
        Record(prefix + "Paste Special");
        Tooltips.ForItem(tree.Clipboard.Count == 0 ? null : whyNotUnder);

        if (!special)
        {
            return;
        }

        if (Menus.Item("Paste as Child (Keep Local Transform)", Icons.ArrowElbowDownRight, mac ? "Cmd+Shift+V" : "Ctrl+Shift+V"))
        {
            Do(() => tree.PasteAsChild(keepWorld: false));
        }

        Record(prefix + "Paste as Child (Keep Local Transform)");

        if (Menus.Item("Paste as Child (Keep World Transform)", Icons.ArrowElbowDownRight))
        {
            Do(() => tree.PasteAsChild(keepWorld: true));
        }

        Record(prefix + "Paste as Child (Keep World Transform)");
        ImGui.EndMenu();

        // The row menu's once the rows are drawn, as a fold is; the Edit menu's at once, since the
        // hierarchy may not be drawn at all.
        void Do(Action paste)
        {
            if (prefix.Length == 0)
            {
                _hierarchyLater += paste;
            }
            else
            {
                paste();
            }
        }

        void Record(string item)
        {
            (Vector2, Vector2) place = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (prefix.Length == 0)
            {
                _hierarchyItems[item] = place;
            }
            else
            {
                _menuItems[item] = place;
            }
        }
    }

    /// <summary>
    /// What a key does to the entities picked, from the hierarchy or from the Scene panel, whichever
    /// has the keyboard: Delete deletes them, Ctrl+D duplicates them, Ctrl+X, Ctrl+C and Ctrl+V cut,
    /// copy and paste them, Ctrl+Shift+V pastes under them, and Ctrl+A picks every entity — on a
    /// Mac, Cmd+Backspace deletes, and Cmd is Ctrl. Null for any other key. A chord is matched with
    /// exactly its modifiers, so Ctrl+Shift+V is not also Ctrl+V.
    /// </summary>
    /// <returns>What to do, once the panel is drawn.</returns>
    private static Action? EntityChord(HierarchyViewModel tree)
    {
        bool mac = OperatingSystem.IsMacOS();

        if (mac ? ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.Backspace) : ImGui.IsKeyPressed(ImGuiKey.Delete, false))
        {
            return () => tree.Delete();
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.D))
        {
            return () => tree.Duplicate();
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.X))
        {
            return () => tree.Cut();
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.C))
        {
            return () => tree.Copy();
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.V))
        {
            return () => tree.Paste();
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.V))
        {
            return () => tree.PasteAsChild();
        }

        return ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.A) ? tree.PickAll : null;
    }

    /// <summary>
    /// The keys the hierarchy answers while it has the keyboard: F2 renames what is picked, Ctrl+D
    /// duplicates it and Delete deletes it — on a Mac, Enter, Cmd+D and Cmd+Backspace — as the
    /// Project panel's keys do its files; Ctrl+X, Ctrl+C and Ctrl+V cut, copy and paste it, and
    /// Ctrl+Shift+V pastes under it, and Escape lets go of what was cut; Ctrl+A picks every row. Up,
    /// Down, Home, End, Page Up and Page Down move what is picked, and with Shift or Ctrl grow it, and
    /// Left and Right close and open it, with Alt what is under it too; held, they go on. Not while a
    /// name or a search is being typed, where the keys are the text's. A chord is matched with exactly
    /// its modifiers, so Ctrl+Shift+V is not also Ctrl+V.
    /// </summary>
    private void HierarchyKeys(HierarchyViewModel tree)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        if (!ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) || io.WantTextInput || tree.Renaming is not null)
        {
            return;
        }

        bool mac = OperatingSystem.IsMacOS();
        bool range = io.KeyShift || io.KeyCtrl;
        bool under = io.KeyAlt;
        int page = _hierarchyPage;

        if (mac ? ImGui.IsKeyPressed(ImGuiKey.Enter, false) : ImGui.IsKeyPressed(ImGuiKey.F2, false))
        {
            _hierarchyLater += () => tree.BeginRename();
        }
        else if (EntityChord(tree) is { } edit)
        {
            _hierarchyLater += edit;
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            _hierarchyLater += () => tree.ForgetCut();
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.UpArrow))
        {
            _hierarchyLater += () => tree.Up(range);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.DownArrow))
        {
            _hierarchyLater += () => tree.Down(range);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.Home))
        {
            _hierarchyLater += () => tree.Home(range);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.End))
        {
            _hierarchyLater += () => tree.End(range);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.PageUp))
        {
            _hierarchyLater += () => tree.PageUp(page, range);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.PageDown))
        {
            _hierarchyLater += () => tree.PageDown(page, range);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
        {
            _hierarchyLater += () => tree.Left(range, under);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.RightArrow))
        {
            _hierarchyLater += () => tree.Right(range, under);
        }
    }

    /// <summary>
    /// The box a row's new name is typed into, where its name was, to the row's end, and as tall as
    /// it: Enter gives the name, and so does a click elsewhere; Escape leaves it as it was.
    /// </summary>
    /// <remarks>
    /// The box takes the keyboard, with all of the name chosen, the first frame it is drawn — which
    /// is not always the first frame of the name: a row made, or scrolled to, as the name begins is
    /// drawn from a frame after, and a box that never had the keyboard could not lose it, so a click
    /// elsewhere did not give the name. A click elsewhere gives it all the same now, had the box the
    /// keyboard or not.
    /// </remarks>
    /// <param name="tree">The hierarchy.</param>
    /// <param name="margin">How far in from the panel's edge the rows start, which the box stops short of at the other.</param>
    private void EntityNameBox(HierarchyViewModel tree, float margin)
    {
        _entityRenameDrawn = true;

        ImGui.SetNextItemWidth(MathF.Max(40f, ImGui.GetContentRegionAvail().X - margin));

        bool starting = !ReferenceEquals(_entityRenameFocused, tree.Renaming);
        if (starting)
        {
            _entityRenameFocused = tree.Renaming;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(ImGui.GetStyle().FramePadding.X, 0f));
        string text = tree.RenameText;
        bool enter = ImGui.InputText("##rename", ref text, NameLimit, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        ImGui.PopStyleVar();

        tree.RenameText = text;
        _hierarchyItems["##rename"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (enter)
        {
            _hierarchyLater += () => tree.EndRename(true);
        }
        else if (ImGui.IsItemDeactivated())
        {
            // The library has put the name back on Escape already, as it does in the Project
            // panel's box; it is kept anyway, rather than resting on that.
            bool escaped = ImGui.IsKeyPressed(ImGuiKey.Escape, false);
            _hierarchyLater += () => tree.EndRename(!escaped);
        }
        else if (!starting && ClickedAway())
        {
            _hierarchyLater += () => tree.EndRename(true);
        }
    }

    /// <summary>
    /// Whether a button was pressed this frame somewhere other than the box just drawn, while the box
    /// does not have the keyboard: a click away from a name being typed that the library cannot see
    /// as one, the box never having had the keyboard to lose.
    /// </summary>
    private static bool ClickedAway() =>
        !ImGui.IsItemActive()
        && !ImGui.IsItemHovered()
        && (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right));

    /// <summary>
    /// Makes the row just drawn something to drag somewhere else in the hierarchy, with the rest of
    /// what is picked when it is one of it, if they can be moved: the pointer carries each one's icon
    /// and name, up to ten, and why they cannot go where they are over. What cannot be moved says why
    /// when a drag is begun on it.
    /// </summary>
    private void EntityDragSource(HierarchyViewModel tree, EntityViewModel row)
    {
        if (tree.WhyNotDragged(row) is string why)
        {
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            {
                Tooltips.Show(why);
            }

            return;
        }

        if (!ImGui.BeginDragDropSource())
        {
            return;
        }

        _entityDragRow = row.Id;

        // Found as it begins, with the keys held then, and kept for as long as it goes on.
        ImGuiIOPtr io = ImGui.GetIO();
        IReadOnlyList<EntityViewModel> dragged = _draggingEntity ?? tree.Dragged(row, io.KeyCtrl, io.KeyShift);
        _draggingEntity = dragged;
        ImGui.SetDragDropPayload(EntityPayload, IntPtr.Zero, 0);

        foreach (EntityViewModel each in dragged.Take(DraggedNamed))
        {
            ImGui.TextUnformatted(Icons.Cube);
            ImGui.SameLine();
            ImGui.TextUnformatted(each.Label);
        }

        if (dragged.Count > DraggedNamed)
        {
            Said($"and {dragged.Count - DraggedNamed} more");
        }

        if (_refused is string refused)
        {
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 24f);
            Said(refused);
            ImGui.PopTextWrapPos();
        }

        ImGui.EndDragDropSource();
    }

    /// <summary>
    /// Makes the row just drawn somewhere to let go of a dragged one: its top quarter puts it above,
    /// its bottom quarter below, and the rest under it. Where it would go is marked — a line at the
    /// depth it lands at between rows, or the row outlined as the Project panel's folders are — and
    /// letting go moves it there once the rows are drawn.
    /// </summary>
    private void EntityDropTarget(HierarchyViewModel tree, EntityViewModel row, float margin)
    {
        if (_draggingEntity is not { } dragged || !ImGui.BeginDragDropTarget())
        {
            return;
        }

        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        float quarter = (max.Y - min.Y) / 4f;
        float pointer = ImGui.GetMousePos().Y;
        DropSide side = pointer < min.Y + quarter ? DropSide.Above : pointer > max.Y - quarter ? DropSide.Below : DropSide.Onto;

        HierarchyDrop? drop = tree.DropAt(dragged, row, side);
        Offer(drop, () =>
        {
            if (side == DropSide.Onto)
            {
                // Inside what the list shows: a row reaches past both its sides by half the spacing
                // between items, and an outline drawn on its edges lost those two sides.
                ImDrawListPtr draw = ImGui.GetWindowDrawList();
                Vector2 inside = Vector2.Max(min, draw.GetClipRectMin() + Vector2.One);
                Vector2 across = Vector2.Min(max, draw.GetClipRectMax() - Vector2.One);
                draw.AddRect(inside, across, ImGui.GetColorU32(ImGuiCol.DragDropTarget), 0f, ImDrawFlags.None, 2f);
                return;
            }

            Line(min.X + margin + (drop!.Depth * 12f), max.X, side == DropSide.Above ? min.Y : max.Y);
        });

        ImGui.EndDragDropTarget();
    }

    /// <summary>
    /// Makes the row just drawn somewhere to let go of a material file or an image dragged from the
    /// Project panel: it lights up, and letting go draws the row's entity with the material, or makes
    /// a sprite drawing the image under it.
    /// </summary>
    private unsafe void MaterialDropTarget(EntityViewModel row)
    {
        if (DraggedMaterial is { } material && ImGui.BeginDragDropTarget())
        {
            if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
            {
                _editor.Assign([row.Id], material);
            }

            ImGui.EndDragDropTarget();
        }

        // An image: a sprite drawing it, under the row's entity.
        if (DraggedImageOrLocalized is { } image && ImGui.BeginDragDropTarget())
        {
            if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
            {
                _editor.Hierarchy.Create(NewEntity.Drawing(image), row);
            }

            ImGui.EndDragDropTarget();
        }

        // A slice: a sprite drawing it, under the row's entity.
        if (DraggedSlice is var (sliced, slice) && ImGui.BeginDragDropTarget())
        {
            if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
            {
                _editor.Hierarchy.Create(NewEntity.Drawing(sliced, slice), row);
            }

            ImGui.EndDragDropTarget();
        }

        // Images or slices together: a sprite playing them, under the row's entity.
        if (DraggedFrames is { } frames && ImGui.BeginDragDropTarget())
        {
            if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
            {
                _editor.Animate(frames, row);
            }

            ImGui.EndDragDropTarget();
        }

        // A UI document, in the one open on its own: placed in it, under the row's element.
        TemplateDropTarget(row);

        // A prefab or a model: an instance of it, under the row's entity.
        PrefabDropTarget(row);
    }

    /// <summary>
    /// Makes the item just drawn somewhere to let go of a prefab or a model dragged from the Project
    /// panel: it lights up, and letting go instances it there, under <paramref name="under"/>'s entity
    /// or at the top, as one change; where it cannot go, the drag says why.
    /// </summary>
    private unsafe void PrefabDropTarget(EntityViewModel? under)
    {
        if (DraggedPrefab is not { } prefab || !ImGui.BeginDragDropTarget())
        {
            return;
        }

        if ((WhyNotInstanced(prefab) ?? _editor.Hierarchy.WhyNotMadeUnder(under)) is { } why)
        {
            _assetRefusing = why;
        }
        else if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
        {
            _editor.Instance(prefab, under);
        }

        ImGui.EndDragDropTarget();
    }

    /// <summary>
    /// Why the prefab or the model dragged cannot be instanced where things are made now, asked once a
    /// drag and once for each file opened on its own: a prefab open reads the files it holds.
    /// </summary>
    private string? WhyNotInstanced(string prefab)
    {
        string? open = _editor.Stage?.Path;
        if (_instancing is not { } asked || asked.Prefab != prefab || asked.Open != open)
        {
            asked = (prefab, open, _editor.WhyNotInstanced(prefab));
            _instancing = asked;
        }

        return asked.Why;
    }

    /// <summary>The prefab last asked whether it can be instanced, with what was open on its own, and why not; see <see cref="WhyNotInstanced"/>.</summary>
    private (string Prefab, string? Open, string? Why)? _instancing;

    /// <summary>
    /// Makes the item just drawn somewhere to let go of a UI document dragged from the Project panel
    /// while one is open on its own: it lights up, and letting go places it there, under
    /// <paramref name="under"/>'s element or the top one; where it cannot go, the drag says why.
    /// </summary>
    private unsafe void TemplateDropTarget(EntityViewModel? under)
    {
        if (DraggedUiDocument is not { } document || _editor.Stage is not { IsUi: true } || !ImGui.BeginDragDropTarget())
        {
            return;
        }

        if ((WhyNotPlaced(document) ?? _editor.Hierarchy.WhyNotMadeUnder(under)) is { } why)
        {
            _assetRefusing = why;
        }
        else if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null)
        {
            _editor.Place(document, under);
        }

        ImGui.EndDragDropTarget();
    }

    /// <summary>Why the UI document dragged cannot be placed in the one open on its own, asked once a drag: it reads the files it places.</summary>
    private string? WhyNotPlaced(string document)
    {
        if (_placing is not { } asked || asked.Document != document)
        {
            asked = (document, _editor.WhyNotPlaced(document));
            _placing = asked;
        }

        return asked.Why;
    }

    /// <summary>
    /// Takes a drop the dragged row can go to, marking where it goes while it is over it and keeping
    /// it once it is let go of; one it cannot go to is not taken, and the drag says why.
    /// </summary>
    private unsafe void Offer(HierarchyDrop? drop, Action mark)
    {
        if (drop is null)
        {
            return;
        }

        if (drop.Refused is string why)
        {
            _refusing = why;
            return;
        }

        ImGuiPayloadPtr payload = ImGui.AcceptDragDropPayload(
            EntityPayload,
            ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect);
        if (payload.NativePtr == null)
        {
            return;
        }

        mark();

        if (payload.IsDelivery())
        {
            _droppedEntity = drop;
        }
    }

    /// <summary>The line that says where a dragged row lands between rows, in the drop target's color.</summary>
    private static void Line(float from, float to, float y) =>
        ImGui.GetWindowDrawList().AddLine(new Vector2(from, y), new Vector2(to, y), ImGui.GetColorU32(ImGuiCol.DragDropTarget), 2f);

    /// <summary>Whether what the library is carrying is a row of the hierarchy.</summary>
    private static unsafe bool DraggingEntity()
    {
        ImGuiPayloadPtr payload = ImGui.GetDragDropPayload();
        return payload.NativePtr != null && payload.IsDataType(EntityPayload);
    }
}
