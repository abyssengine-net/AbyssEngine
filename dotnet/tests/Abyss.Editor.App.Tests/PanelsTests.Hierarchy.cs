using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Hierarchy's rows: dragged, picked several at a time, moved by the keys, folded, made,
/// renamed, deleted, duplicated, unpacked, cut, copied and pasted, and laid out with no gaps.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A row dragged onto the middle of another goes under it, and one dragged to the top quarter
    /// of a row goes above it: each is one move to take back. What cannot be moved - a row onto
    /// what is under it - asks for nothing.
    /// </summary>
    /// <remarks>
    /// A mouse, pressed on the row and moved there a frame at a time, as the library needs to see
    /// a drag begin and an item hovered under it; the rows are found where the panel drew them.
    /// </remarks>
    [Fact]
    public void ARowIsDraggedOntoAnotherOrAboveIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        var moves = new List<Change>();
        editor.Hierarchy.Edits.Changed += moves.Add;
        Frame(gui, panels, default);
        Frame(gui, panels, default);

        // Root 2 onto Root 1, which is id 2 and holds Leaf 1.
        DragRow(gui, panels, Middle(panels, 4), Middle(panels, 2));
        MoveChange onto = Assert.IsType<MoveChange>(Assert.Single(moves));
        Assert.Equal((4UL, new Placement(2, 0)), (onto.Entity, onto.To));

        // Leaf 3 to the top quarter of Root 1: above it, with nothing over either of them.
        (Vector2 min, Vector2 max) = Place(panels, 2);
        DragRow(gui, panels, Middle(panels, 7), new Vector2((min.X + max.X) / 2f, min.Y + 1f));
        MoveChange above = Assert.IsType<MoveChange>(moves[^1]);
        Assert.Equal((7UL, new Placement(0, 2)), (above.Entity, above.To));

        // Root 1 onto its own leaf: under itself, which nothing is.
        DragRow(gui, panels, Middle(panels, 2), Middle(panels, 3));
        Assert.Equal((2, 2), (moves.Count, editor.History.Count));
    }

    /// <summary>
    /// Ctrl+click adds a row to what is picked and Shift+click the rows between; the inspector edits
    /// them together, drawing the one picked last. A right-click on one of them keeps them for its
    /// menu, whose Rename is grayed and whose Delete takes them all, as one change; a drag of one of
    /// them carries all of them, as one move; Ctrl+A picks every row, and a click on no row lets go
    /// of them.
    /// </summary>
    [Fact]
    public void SeveralRowsArePickedAndActedOnTogether()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities =
        [
            new(2, 2, 0, "Grid"),
            new(3, 3, 0, "Cube", 2),
            new(4, 4, 0, "Camera"),
            new(5, 5, 0, "Floor"),
            new(6, 6, 0, "Lamp"),
        ];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));

        var panels = new Panels(editor);
        var changes = new List<Change>();
        editor.Hierarchy.Edits.Changed += changes.Add;
        Settle(gui, panels);

        ClickRow(gui, panels, 4);
        ClickRow(gui, panels, 6, GuiInputProbe.Shortcut);
        Assert.Equal([4UL, 6UL], editor.Hierarchy.PickedIds);

        // Above two picked apart, from the row clicked last: Grid and Cube added, Floor left out.
        ClickRow(gui, panels, 2, Key.ShiftLeft);
        Assert.Equal([4UL, 6UL, 2UL, 3UL], editor.Hierarchy.PickedIds);
        Assert.Equal((4, editor.Hierarchy.SelectedId), (editor.Inspector.Several, editor.Inspector.Entity));

        RightClick(gui, panels, Middle(panels, 4));
        Assert.Equal(4, editor.Hierarchy.PickedIds.Count);
        ClickOnCreate(gui, panels, "Rename");
        Assert.Null(editor.Hierarchy.Edits.Renaming);
        Assert.NotNull(panels.PlaceOfHierarchyItem("Rename"));
        ClickOnCreate(gui, panels, "Delete");
        ManyChange deleted = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal([2UL, 4UL, 6UL], deleted.Changes.Cast<DeleteChange>().Select(change => change.Entity));
        Assert.Empty(editor.Hierarchy.PickedIds);

        ClickRow(gui, panels, 6);
        ClickRow(gui, panels, 4, GuiInputProbe.Shortcut);
        DragRow(gui, panels, Middle(panels, 6), Middle(panels, 2));
        ManyChange moved = Assert.IsType<ManyChange>(changes[^1]);
        Assert.Equal(
            [(4UL, new Placement(2, 0)), (6UL, new Placement(2, 0))],
            moved.Changes.Cast<MoveChange>().Select(move => (move.Entity, move.To)));
        Assert.Equal([4UL, 6UL], editor.Hierarchy.PickedIds);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Assert.Equal([2UL, 3UL, 4UL, 5UL, 6UL], editor.Hierarchy.PickedIds);

        (_, Vector2 last) = Place(panels, 6);
        Click(gui, panels, NameX, last.Y + 40f);
        Settle(gui, panels);
        Assert.Empty(editor.Hierarchy.PickedIds);

        OnEdit(gui, panels, "Edit/Select All");
        Assert.Equal(5, editor.Hierarchy.PickedIds.Count);
        Assert.Equal(2, changes.Count);
    }

    /// <summary>
    /// The hierarchy's keys move what is picked: Down and Up a row, with Shift or
    /// Ctrl the rows between; End and Home to the last and the first, scrolled to; Page Down and
    /// Page Up as many rows as the list has room for; Left and Right close and open the row picked.
    /// Up or Down in the search box gives the keys to the rows, picking the first row of what it
    /// found, and the next Down moves from it.
    /// </summary>
    [Fact]
    public void TheKeysMoveThePickInTheHierarchyAndKeepItInView()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        HierarchyViewModel tree = editor.Hierarchy;
        var panels = new Panels(editor);
        Settle(gui, panels);

        (Vector2 corner, Vector2 size) = Assert.NotNull(panels.PlaceOf(Panels.Hierarchy));
        float bottom = corner.Y + size.Y;
        // Leaf 24, the last row, is below the panel, so it is not drawn.
        Assert.Null(panels.PlaceOfEntity(49));

        // Not while another panel has the keyboard.
        (Vector2 inspector, Vector2 across) = Assert.NotNull(panels.PlaceOf(Panels.Inspector));
        Click(gui, panels, inspector.X + (across.X / 2f), inspector.Y + (across.Y / 2f));
        Settle(gui, panels);
        Press(gui, panels, Key.ArrowDown);
        Assert.Empty(tree.PickedIds);

        ClickRow(gui, panels, 2);
        Press(gui, panels, Key.ArrowDown);
        Assert.Equal([3UL], tree.PickedIds);
        Keys(gui, panels, Key.ShiftLeft, Key.ArrowDown);
        Assert.Equal([3UL, 4UL], tree.PickedIds);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ArrowDown);
        Assert.Equal([3UL, 4UL, 5UL], tree.PickedIds);
        Press(gui, panels, Key.ArrowUp);
        Assert.Equal([4UL], tree.PickedIds);

        Press(gui, panels, Key.End);
        Assert.Equal([49UL], tree.PickedIds);
        Assert.InRange(Place(panels, 49).Max.Y, corner.Y, bottom);

        // Scrolled to once, and not held there: the wheel takes it away again.
        Vector2 over = new(SceneX(panels) / 2f, Height / 3f);
        Frame(gui, panels, GuiInputProbe.At(over.X, over.Y));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(over.X, over.Y), 1f), []);
        Settle(gui, panels);
        Assert.True(panels.PlaceOfEntity(49) is not { } scrolled || scrolled.Min.Y > bottom, "the wheel scrolls Leaf 24 away");

        Press(gui, panels, Key.Home);
        Assert.Equal([2UL], tree.PickedIds);
        Assert.InRange(Place(panels, 2).Min.Y, corner.Y, bottom);

        Press(gui, panels, Key.PageDown);
        int page = tree.Entities.IndexOf(tree.Selected!);
        Assert.InRange(page, 10, 23);
        Assert.InRange(Place(panels, tree.SelectedId).Max.Y, corner.Y, bottom);
        Press(gui, panels, Key.PageDown);
        Assert.Equal(2 * page, tree.Entities.IndexOf(tree.Selected!));
        Press(gui, panels, Key.PageUp);
        Press(gui, panels, Key.PageUp);
        Assert.Equal([2UL], tree.PickedIds);

        Press(gui, panels, Key.ArrowLeft);
        Assert.DoesNotContain(tree.Entities, row => row.Id == 3);
        Press(gui, panels, Key.ArrowRight);
        Assert.Contains(tree.Entities, row => row.Id == 3);

        // From Leaf 24, which the search hides.
        Press(gui, panels, Key.End);
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfHierarchyItem("##search"));
        Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
        Type(gui, panels, "Root 1");
        Press(gui, panels, Key.ArrowDown);
        Assert.Equal([2UL], tree.PickedIds);
        Assert.Equal("Root 1", tree.Search);
        Press(gui, panels, Key.ArrowDown);
        Assert.Equal([20UL], tree.PickedIds);
    }
    
    /// <summary>
    /// Enter in the search box picks the first entity the search matched, not the root shown above it
    /// as the way to it, and leaves the search as it was typed, with what it found still on show.
    /// </summary>
    [Fact]
    public void EnterInTheSearchBoxPicksTheFirstMatch()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        HierarchyViewModel tree = editor.Hierarchy;
        var panels = new Panels(editor);
        Settle(gui, panels);

        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfHierarchyItem("##search"));
        Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
        Type(gui, panels, "Leaf 12");
        Press(gui, panels, Key.Enter);

        Assert.Equal([25UL], tree.PickedIds);
        Assert.Equal("Leaf 12", tree.Search);
        Assert.Equal([24UL, 25UL], tree.Entities.Select(row => row.Id));
    }

    /// <summary>
    /// The search box has an x at its end only while it holds text, which empties it. The box makes
    /// room for it inside the width it had, keeping its left edge, so it does not move under the
    /// pointer as the first letter is typed.
    /// </summary>
    [Fact]
    public void TheSearchBoxHasAnXWhileItHoldsText()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        HierarchyViewModel tree = editor.Hierarchy;
        var panels = new Panels(editor);
        Settle(gui, panels);

        Assert.Null(panels.PlaceOfHierarchyItem("Clear search"));
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfHierarchyItem("##search"));
        Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
        Type(gui, panels, "Leaf");

        (Vector2 boxMin, Vector2 boxMax) = Assert.NotNull(panels.PlaceOfHierarchyItem("##search"));
        (Vector2 xMin, Vector2 xMax) = Assert.NotNull(panels.PlaceOfHierarchyItem("Clear search"));
        Assert.Equal(min.X, boxMin.X);
        Assert.True(boxMax.X < xMin.X, $"the box ends at {boxMax.X}, the x begins at {xMin.X}");
        Assert.InRange(xMax.X, max.X - 1f, max.X + 1f);

        Click(gui, panels, (xMin + xMax) / 2f);
        Assert.Equal(string.Empty, tree.Search);
        Assert.Null(panels.PlaceOfHierarchyItem("Clear search"));
        Assert.Equal((min, max), panels.PlaceOfHierarchyItem("##search"));
    }

    /// <summary>
    /// The arrows out and in, after the search box, unfold every row and fold every row, each a
    /// square button with its icon and no word.
    /// </summary>
    [Fact]
    public void TheArrowsUnfoldAndFoldEveryRow()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        HierarchyViewModel tree = editor.Hierarchy;
        var panels = new Panels(editor);
        Settle(gui, panels);
        Assert.Equal(2 * Roots, tree.Entities.Count);

        (string icon, Vector2 min, Vector2 max) = panels.IconButtons["collapse-all"];
        Assert.Equal(Icons.ArrowsInLineVertical, icon);
        Assert.Equal(max.X - min.X, max.Y - min.Y);
        Click(gui, panels, (min + max) / 2f);
        Assert.Equal(Roots, tree.Entities.Count);
        Assert.All(tree.Entities, row => Assert.False(row.IsExpanded));

        (icon, min, max) = panels.IconButtons["expand-all"];
        Assert.Equal(Icons.ArrowsOutLineVertical, icon);
        Assert.Equal(max.X - min.X, max.Y - min.Y);
        Click(gui, panels, (min + max) / 2f);
        Assert.Equal(2 * Roots, tree.Entities.Count);
        Assert.All(tree.Entities.Where(row => row.CanCollapse), row => Assert.True(row.IsExpanded));
    }
    
    /// <summary>
    /// Of thousands of rows, as a game playing makes, only those on show are drawn, each a line below
    /// the one before as all of them would be. The list is as long as all of them: End scrolls to the
    /// last, drawn at the bottom of the panel with the one before it above. A row being renamed is
    /// drawn wherever it is scrolled to, so its box keeps what was typed and Enter gives the name.
    /// </summary>
    [Fact]
    public void OfThousandsOfRowsOnlyThoseOnShowAreDrawn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities = [.. Enumerable.Range(1, 3000).Select(id => new EntitySnapshot((ulong)id, (uint)id, 0, $"Row {id}"))];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        HierarchyViewModel tree = editor.Hierarchy;
        var changes = new List<Change>();
        tree.Edits.Changed += changes.Add;
        var panels = new Panels(editor);
        Settle(gui, panels);

        (Vector2 corner, Vector2 size) = Assert.NotNull(panels.PlaceOf(Panels.Hierarchy));
        float bottom = corner.Y + size.Y;
        List<(ulong Id, Vector2 Min, Vector2 Max)> Drawn() =>
            [.. entities.Select(entity => (entity.Id, Place: panels.PlaceOfEntity(entity.Id))).Where(row => row.Place is not null).Select(row => (row.Id, row.Place!.Value.Min, row.Place!.Value.Max))];

        List<(ulong Id, Vector2 Min, Vector2 Max)> top = Drawn();
        Assert.InRange(top.Count, 10, 60);
        Assert.Equal(1UL, top[0].Id);
        float line = top[1].Min.Y - top[0].Min.Y;
        Assert.True(line > 0f);
        for (int at = 1; at < top.Count; at++)
        {
            Assert.Equal(top[0].Id + (ulong)at, top[at].Id);
            Assert.Equal(top[0].Min.Y + (at * line), top[at].Min.Y, 0.01f);
        }

        ClickRow(gui, panels, 1);
        Press(gui, panels, Key.End);
        Settle(gui, panels);
        Assert.Equal([3000UL], tree.PickedIds);
        (Vector2 last, Vector2 lastEnd) = Place(panels, 3000);
        Assert.InRange(lastEnd.Y, corner.Y, bottom + 1f);
        Assert.Equal(last.Y - line, Place(panels, 2999).Min.Y, 0.01f);
        Assert.Null(panels.PlaceOfEntity(1));
        Assert.InRange(Drawn().Count, 10, 60);

        // Renamed, then scrolled all the way back to the top: the row is drawn far below the panel.
        Keys(gui, panels, RenameKeys);
        Assert.Equal(3000UL, tree.Edits.Renaming?.Id);
        Type(gui, panels, "Far");
        Vector2 over = (last + lastEnd) / 2f;
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(over.X, over.Y), 1000f), []);
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfEntity(1));
        Assert.Equal(3000UL, tree.Edits.Renaming?.Id);
        Assert.True(Place(panels, 3000).Min.Y > bottom, "the row renamed is scrolled away");

        Press(gui, panels, Key.Enter);
        Assert.Null(tree.Edits.Renaming);
        Assert.Equal(new NameChange(3000, "Row 3000", "Far"), Assert.Single(changes));
    }

    /// <summary>
    /// A row's menu stays open, and works, when the game playing makes thousands of entities above
    /// the row, which moves it far below what the panel shows: the row draws its menu, so it is
    /// drawn while its menu is open.
    /// </summary>
    [Fact]
    public void ARowsMenuStaysOpenWhenRowsAboveItPushItOutOfView()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities = [.. Enumerable.Range(1, 20).Select(id => new EntitySnapshot((ulong)id, (uint)id, 0, $"Row {id}"))];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        var panels = new Panels(editor);
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, 1));
        Assert.NotNull(panels.PlaceOfHierarchyItem("Rename"));

        // Rows in an order of their own come before those in none.
        List<EntitySnapshot> more = [.. Enumerable.Range(5001, 3000).Select(id => new EntitySnapshot((ulong)id, (uint)id, 0, $"Made {id}", Order: (uint)id)), .. entities];
        editor.Apply(new InspectionSnapshot(2, 0, more.Count, 0, more, [], null));
        Settle(gui, panels);

        (Vector2 corner, Vector2 size) = Assert.NotNull(panels.PlaceOf(Panels.Hierarchy));
        Assert.True(Place(panels, 1).Min.Y > corner.Y + size.Y, "Row 1 is pushed below the panel");
        ClickOnCreate(gui, panels, "Rename");
        Assert.Equal(1UL, editor.Hierarchy.Edits.Renaming?.Id);
    }

    /// <summary>
    /// Move to View, Align with View and Align View to Selected are on the Entity menu and on a row's
    /// menu, and do nothing with nothing picked. A row's Move to View puts its entity at the middle of
    /// the Scene view; Ctrl+Shift+F puts it where the view looks from and Ctrl+Alt+F back at the
    /// middle, each one change to undo; the Entity menu's Align View to Selected takes the view to it.
    /// </summary>
    [Fact]
    public void TheViewCommandsAreOnTheEntityMenuAndARowsMenu()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        ulong crate = Assert.Single(SceneFile.Apply(world, SceneJson.Parse("""
            { "abyssScene": 1, "assets": [], "entities": [ { "name": "Crate", "transform": { "translation.x": 2 } } ] }
            """), scene, AssetDatabase.Empty, PrefabSource.None).Entities);
        var editor = new EditorViewModel(new Immediately(world));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        FlyCamera camera = editor.Scene.Camera;
        camera.Place(new Vector3(4f, 3f, 5f), FlyCamera.Looking(new Vector3(-4f, -3f, -5f)));

        Vector3 At() => world.ReadTransform(crate) is { } now ? new Vector3(now.TranslationX, now.TranslationY, now.TranslationZ) : Vector3.Zero;
        void Near(Vector3 expected) => Assert.True(Vector3.Distance(expected, At()) < 1e-3f, $"{At()}, not {expected}");

        // Nothing picked: on the Entity menu, and grayed.
        OnEntity(gui, panels, "Entity/Align with View");
        Assert.NotNull(panels.PlaceOfMenuItem("Entity/Move to View"));
        Assert.NotNull(panels.PlaceOfMenuItem("Entity/Align View to Selected"));
        Near(new Vector3(2f, 0f, 0f));
        Click(gui, panels, Middle(Assert.NotNull(panels.PlaceOfMenuItem("Entity"))));
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, crate));
        Assert.NotNull(panels.PlaceOfHierarchyItem("Align with View"));
        Assert.NotNull(panels.PlaceOfHierarchyItem("Align View to Selected"));
        ClickOnCreate(gui, panels, "Move to View");
        Near(camera.Pivot);
        Assert.Equal("Undo move Crate to view", editor.History.UndoName);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.F);
        Near(camera.Position);
        Assert.Equal("Undo align Crate with view", editor.History.UndoName);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.AltLeft, Key.F);
        Near(camera.Pivot);

        Vector3 crateAt = At();
        camera.Place(new Vector3(-6f, 2f, 1f), FlyCamera.Looking(new Vector3(6f, -2f, -1f)));
        OnEntity(gui, panels, "Entity/Align View to Selected");
        camera.Animate(FlyCamera.MoveSeconds * 2f);
        Assert.True(Vector3.Distance(crateAt, camera.Position) < 1e-3f, $"the view is at {camera.Position}, not {crateAt}");
    }

    /// <summary>Opens the Entity menu and clicks <paramref name="item"/> on it.</summary>
    private static void OnEntity(GuiRuntime gui, Panels panels, string item)
    {
        Click(gui, panels, Middle(Assert.NotNull(panels.PlaceOfMenuItem("Entity"))));
        Settle(gui, panels);
        Click(gui, panels, Middle(Assert.NotNull(panels.PlaceOfMenuItem(item))));
        Settle(gui, panels);
    }

    /// <summary>
    /// Alt closes and opens what is under a row with it, on a click on its arrow and on Left and
    /// Right: a plain click opens the row alone again, what was under it still closed.
    /// </summary>
    [Fact]
    public void AltClosesAndOpensWhatIsUnderARowToo()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities =
        [
            new(2, 2, 0, "Arm"),
            new(3, 3, 0, "Hand", 2),
            new(4, 4, 0, "Finger", 3),
            new(5, 5, 0, "Post"),
        ];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        HierarchyViewModel tree = editor.Hierarchy;
        var panels = new Panels(editor);
        Settle(gui, panels);

        Vector2 arrow = new(ArrowX, Middle(panels, 2).Y);
        ClickAt(gui, panels, arrow, Key.AltLeft);
        Assert.Equal([2UL, 5UL], tree.Entities.Select(row => row.Id));
        ClickAt(gui, panels, arrow);
        Assert.Equal([2UL, 3UL, 5UL], tree.Entities.Select(row => row.Id));
        ClickAt(gui, panels, arrow);

        ClickRow(gui, panels, 2);
        Keys(gui, panels, Key.AltLeft, Key.ArrowRight);
        Assert.Equal([2UL, 3UL, 4UL, 5UL], tree.Entities.Select(row => row.Id));
        Keys(gui, panels, Key.AltLeft, Key.ArrowLeft);
        Assert.Equal([2UL, 5UL], tree.Entities.Select(row => row.Id));
        Press(gui, panels, Key.ArrowRight);
        Assert.Equal([2UL, 3UL, 5UL], tree.Entities.Select(row => row.Id));
    }

    /// <summary>
    /// The hierarchy makes an entity where it was asked to: from a right-click on a row, which picks
    /// it, under it; from one on no row, which lets go of what is picked, at the top; from the +
    /// button at the top; and with Ctrl+Shift+N at the top and Alt+Shift+N under what is picked. The
    /// Light menu makes each of its lights, the 3D Object menu a plane, the Audio menu an Audio
    /// Source, the 2D Object menu a circle and the Camera menu a 2D camera.
    /// </summary>
    [Fact]
    public void TheHierarchyMakesAnEntityWhereItWasAsked()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities =
        [
            new(2, 2, 0, "Grid"),
            new(3, 3, 0, "Cube", 2),
            new(4, 4, 0, "Camera"),
        ];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));

        var panels = new Panels(editor);
        var made = new List<CreateChange>();
        editor.Hierarchy.Edits.Changed += change => made.Add(Assert.IsType<CreateChange>(change));
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, 2));
        Assert.Equal(2UL, editor.Hierarchy.SelectedId);
        ClickOnCreate(gui, panels, "Create Empty");
        Assert.Equal((NewEntity.Empty, new Placement(2, 0)), (made[^1].What, made[^1].To));

        (_, Vector2 last) = Place(panels, 4);
        RightClick(gui, panels, new Vector2(NameX, last.Y + 40f));
        Assert.Equal(0UL, editor.Hierarchy.SelectedId);
        HoverOnCreate(gui, panels, "Light");
        ClickOnCreate(gui, panels, "Directional Light");
        Assert.Equal((NewEntity.DirectionalLight, new Placement(0, 0)), (made[^1].What, made[^1].To));

        (Vector2 min, Vector2 max) = panels.PlaceOfCreate;
        Vector2 plus = (min + max) / 2f;
        Click(gui, panels, plus.X, plus.Y);
        Settle(gui, panels);
        HoverOnCreate(gui, panels, "Light");
        ClickOnCreate(gui, panels, "Spot Light");
        Assert.Equal((NewEntity.SpotLight, new Placement(0, 0)), (made[^1].What, made[^1].To));

        RightClick(gui, panels, Middle(panels, 2));
        HoverOnCreate(gui, panels, "3D Object");
        ClickOnCreate(gui, panels, "Plane");
        Assert.Equal((NewEntity.Plane, new Placement(2, 0)), (made[^1].What, made[^1].To));

        RightClick(gui, panels, Middle(panels, 2));
        HoverOnCreate(gui, panels, "Audio");
        ClickOnCreate(gui, panels, "Audio Source");
        Assert.Equal((NewEntity.AudioSource, new Placement(2, 0)), (made[^1].What, made[^1].To));

        RightClick(gui, panels, Middle(panels, 2));
        HoverOnCreate(gui, panels, "2D Object");
        ClickOnCreate(gui, panels, "Circle");
        Assert.Equal((NewEntity.Sprites[2], new Placement(2, 0)), (made[^1].What, made[^1].To));

        RightClick(gui, panels, Middle(panels, 2));
        HoverOnCreate(gui, panels, "Camera");
        ClickOnCreate(gui, panels, "Camera 2D");
        Assert.Equal((NewEntity.Camera2D, new Placement(2, 0)), (made[^1].What, made[^1].To));

        RightClick(gui, panels, Middle(panels, 2));
        HoverOnCreate(gui, panels, "UI");
        ClickOnCreate(gui, panels, "UI Panel");
        Assert.Equal((NewEntity.UiPanel, new Placement(2, 0)), (made[^1].What, made[^1].To));

        editor.Hierarchy.Selected = editor.Hierarchy.Entities.Single(row => row.Id == 4);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.N);
        Assert.Equal((NewEntity.Empty, new Placement(0, 0)), (made[^1].What, made[^1].To));
        Keys(gui, panels, Key.AltLeft, Key.ShiftLeft, Key.N);
        Assert.Equal((NewEntity.Empty, new Placement(4, 0)), (made[^1].What, made[^1].To));

        Assert.Equal(10, made.Count);
        Assert.Equal(10, editor.History.Count);
    }

    /// <summary>
    /// A name box that never had the keyboard - begun as something was being dragged, which the
    /// library gives no keyboard during, as when what was just made lands - is closed by a click on
    /// another row all the same, the name given; where before it stayed until it was clicked into
    /// and out of.
    /// </summary>
    [Fact]
    public void ANameBoxWithoutTheKeyboardIsClosedByAClickElsewhere()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities =
        [
            new(2, 2, 0, "Grid"),
            new(3, 3, 0, "Camera"),
            new(4, 4, 0, "Floor"),
            new(5, 5, 0, "Cube"),
        ];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        var panels = new Panels(editor);
        Settle(gui, panels);

        // A row dragged, held still, and the name begun while it is.
        Vector2 grid = Middle(panels, 2);
        Frame(gui, panels, GuiInputProbe.At(grid.X, grid.Y));
        Frame(gui, panels, GuiInputProbe.At(grid.X, grid.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 8; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(grid.X + (step * 3f), grid.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        editor.Hierarchy.Edits.BeginRename(editor.Hierarchy.Entities.Single(entity => entity.Id == 5));
        Frame(gui, panels, GuiInputProbe.At(grid.X + 24f, grid.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(grid.X, grid.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(5UL, editor.Hierarchy.Edits.Renaming?.Id);
        Assert.False(ImGui.GetIO().WantTextInput, "the box is shown, but never had the keyboard");

        Vector2 floor = Middle(panels, 4);
        Click(gui, panels, floor.X, floor.Y);
        Settle(gui, panels);
        Assert.Null(editor.Hierarchy.Edits.Renaming);
    }

    /// <summary>
    /// F2 types a new name where the picked row's name is, and Enter gives it; Escape gives
    /// nothing. Rename on a row's menu starts one too, and one begun elsewhere - for what was just
    /// made - takes the keyboard; one whose row is hidden, under a parent closed, is given as typed.
    /// Delete on a row's menu, and the key, delete; the menu grays Delete for the engine's own.
    /// </summary>
    [Fact]
    public void TheHierarchyRenamesAndDeletesWhereARowIs()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities =
        [
            new(2, 2, 0, "Grid"),
            new(3, 3, 0, "Cube", 2),
            new(4, 4, 0, "Camera"),
            new(9, 9, 0, "Window", 0, EntityKind.Engine),
        ];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        editor.Hierarchy.ShowEngineEntities = true;

        var panels = new Panels(editor);
        var changes = new List<Change>();
        editor.Hierarchy.Edits.Changed += changes.Add;
        Settle(gui, panels);

        Vector2 camera = Middle(panels, 4);
        Click(gui, panels, camera.X, camera.Y);
        Settle(gui, panels);
        Keys(gui, panels, RenameKeys);

        Assert.Equal(4UL, editor.Hierarchy.Edits.Renaming?.Id);
        Assert.True(ImGui.GetIO().WantTextInput);
        (Vector2 box, Vector2 boxEnd) = Assert.NotNull(panels.PlaceOfHierarchyItem("##rename"));
        (Vector2 row, Vector2 rowEnd) = Place(panels, 4);
        Assert.InRange((box.Y + boxEnd.Y) / 2f, row.Y, rowEnd.Y);

        Type(gui, panels, "Eye");
        Press(gui, panels, Key.Enter);
        Assert.Null(editor.Hierarchy.Edits.Renaming);
        Assert.Equal(new NameChange(4, "Camera", "Eye"), Assert.Single(changes));

        Keys(gui, panels, RenameKeys);
        Type(gui, panels, "Lens");
        Press(gui, panels, Key.Escape);
        Assert.Null(editor.Hierarchy.Edits.Renaming);
        Assert.Single(changes);

        RightClick(gui, panels, Middle(panels, 2));
        ClickOnCreate(gui, panels, "Rename");
        Assert.Equal(2UL, editor.Hierarchy.Edits.Renaming?.Id);
        Assert.True(ImGui.GetIO().WantTextInput);
        Press(gui, panels, Key.Escape);

        editor.Hierarchy.Edits.BeginRename(editor.Hierarchy.Entities.Single(entity => entity.Id == 3));
        Settle(gui, panels);
        Assert.True(ImGui.GetIO().WantTextInput, "begun elsewhere, it takes the keyboard");
        Type(gui, panels, "Box");
        editor.Hierarchy.Entities.Single(entity => entity.Id == 2).IsExpanded = false;
        Settle(gui, panels);
        Assert.Null(editor.Hierarchy.Edits.Renaming);
        Assert.Equal(new NameChange(3, "Cube", "Box"), changes[^1]);

        RightClick(gui, panels, Middle(panels, 9));
        ClickOnCreate(gui, panels, "Delete");
        Assert.Equal(2, changes.Count);
        Assert.NotNull(panels.PlaceOfHierarchyItem("Delete"));
        Vector2 away = Middle(panels, 4);
        Click(gui, panels, away.X, away.Y);
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfHierarchyItem("Delete"));

        RightClick(gui, panels, Middle(panels, 2));
        ClickOnCreate(gui, panels, "Delete");
        Assert.Equal(2UL, Assert.IsType<DeleteChange>(changes[^1]).Entity);

        camera = Middle(panels, 4);
        Click(gui, panels, camera.X, camera.Y);
        Settle(gui, panels);
        Keys(gui, panels, DeleteKeys);
        Assert.Equal(4UL, Assert.IsType<DeleteChange>(changes[^1]).Entity);
        Assert.Equal(4, changes.Count);
    }

    /// <summary>
    /// Duplicate on a row's menu, and Ctrl+D, duplicate the row, the copy numbered; the menu grays
    /// Duplicate for the engine's own, and Ctrl+D while a name is typed is the name's.
    /// </summary>
    [Fact]
    public void TheHierarchyDuplicatesWhereARowIs()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities =
        [
            new(2, 2, 0, "Grid"),
            new(3, 3, 0, "Cube", 2),
            new(4, 4, 0, "Camera"),
            new(9, 9, 0, "Window", 0, EntityKind.Engine),
        ];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        editor.Hierarchy.ShowEngineEntities = true;

        var panels = new Panels(editor);
        var changes = new List<Change>();
        editor.Hierarchy.Edits.Changed += changes.Add;
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, 4));
        ClickOnCreate(gui, panels, "Duplicate");
        DuplicateChange camera = Assert.IsType<DuplicateChange>(Assert.Single(changes));
        Assert.Equal((4UL, "Camera (1)"), (camera.Entity, camera.Called));

        RightClick(gui, panels, Middle(panels, 9));
        ClickOnCreate(gui, panels, "Duplicate");
        Assert.Single(changes);
        Assert.NotNull(panels.PlaceOfHierarchyItem("Duplicate"));
        Vector2 grid = Middle(panels, 2);
        Click(gui, panels, grid.X, grid.Y);
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfHierarchyItem("Duplicate"));

        // The click that closed the menu picked nothing; this one picks the grid.
        Click(gui, panels, grid.X, grid.Y);
        Settle(gui, panels);
        Assert.Equal(2UL, editor.Hierarchy.SelectedId);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.D);
        Assert.Equal(2UL, Assert.IsType<DuplicateChange>(changes[^1]).Entity);

        Keys(gui, panels, RenameKeys);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.D);
        Assert.Equal(2, changes.Count);
        Press(gui, panels, Key.Escape);
    }

    /// <summary>
    /// Copy on a row's menu keeps it, and Paste there pastes after that row's siblings; Paste Special
    /// pastes under it, where it is in the world; Cut is grayed for the engine's own. Ctrl+X cuts,
    /// Escape lets go of it, Ctrl+C copies, Ctrl+V pastes after the picked row's siblings and
    /// Ctrl+Shift+V under it; on empty space, the menu cuts nothing and pastes at the top.
    /// </summary>
    /// <summary>
    /// A row's menu holds Prefab, and in it Unpack and Unpack Completely, for the instance the row
    /// is, or is in; on a row in no instance it is grayed, and nothing is asked.
    /// </summary>
    [Fact]
    public void TheHierarchyUnpacksAnInstanceFromItsMenu()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities =
        [
            new(2, 2, 0, "Lamp", 0, EntityKind.Ordinary, ["PrefabInstance", "Transform"]),
            new(3, 3, 0, "Shade", 2),
            new(4, 4, 0, "Camera"),
        ];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));

        var panels = new Panels(editor);
        var changes = new List<Change>();
        editor.Hierarchy.Edits.Changed += changes.Add;
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, 3));
        HoverOnCreate(gui, panels, "Prefab");
        ClickOnCreate(gui, panels, "Unpack Completely");
        UnpackChange unpacked = Assert.IsType<UnpackChange>(Assert.Single(changes));
        Assert.Equal((2UL, true), (unpacked.Entity, unpacked.Completely));

        // Grayed on a row in no instance: what it holds is not shown.
        RightClick(gui, panels, Middle(panels, 4));
        HoverOnCreate(gui, panels, "Prefab");
        Assert.NotNull(panels.PlaceOfHierarchyItem("Prefab"));
        Assert.Null(panels.PlaceOfHierarchyItem("Unpack"));
        Assert.Single(changes);
    }

    [Fact]
    public void TheHierarchyCutsCopiesAndPastesWhereARowIs()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities =
        [
            new(2, 2, 0, "Grid"),
            new(3, 3, 0, "Cube", 2),
            new(4, 4, 0, "Camera"),
            new(9, 9, 0, "Window", 0, EntityKind.Engine),
        ];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        editor.Hierarchy.ShowEngineEntities = true;

        var panels = new Panels(editor);
        var pastes = new List<PasteChange>();
        editor.Hierarchy.Edits.Changed += change => pastes.Add(Assert.IsType<PasteChange>(change));
        Settle(gui, panels);

        RightClick(gui, panels, Middle(panels, 4));
        ClickOnCreate(gui, panels, "Copy");
        Assert.Equal((4UL, false), Held(editor));

        RightClick(gui, panels, Middle(panels, 3));
        ClickOnCreate(gui, panels, "Paste");
        Assert.Equal((2UL, false), (pastes[^1].Parent, pastes[^1].KeepWorld));

        // Under a row folded, which opens it: once the rows are drawn, as a fold is.
        EntityViewModel folded = editor.Hierarchy.Entities.Single(row => row.Id == 2);
        folded.IsExpanded = false;
        Settle(gui, panels);
        RightClick(gui, panels, Middle(panels, 2));
        HoverOnCreate(gui, panels, "Paste Special");
        ClickOnCreate(gui, panels, "Paste as Child (Keep World Transform)");
        Assert.Equal((2UL, true), (pastes[^1].Parent, pastes[^1].KeepWorld));
        Assert.True(folded.IsExpanded);

        RightClick(gui, panels, Middle(panels, 4));
        ClickOnCreate(gui, panels, "Cut");
        Assert.Equal((4UL, true), Held(editor));

        // Grayed for the engine's own, and the menu stays open on it.
        RightClick(gui, panels, Middle(panels, 9));
        ClickOnCreate(gui, panels, "Cut");
        Assert.Equal((4UL, true), Held(editor));
        Assert.NotNull(panels.PlaceOfHierarchyItem("Cut"));

        // The click that closes the menu picks nothing; the next picks the grid.
        Vector2 grid = Middle(panels, 2);
        Click(gui, panels, grid.X, grid.Y);
        Settle(gui, panels);
        Click(gui, panels, grid.X, grid.Y);
        Settle(gui, panels);
        Assert.Equal(2UL, editor.Hierarchy.SelectedId);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.X);
        Assert.Equal((2UL, true), Held(editor));
        Press(gui, panels, Key.Escape);
        Assert.Empty(editor.Hierarchy.Edits.Clipboard);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.C);
        Assert.Equal((2UL, false), Held(editor));

        Vector2 camera = Middle(panels, 4);
        Click(gui, panels, camera.X, camera.Y);
        Settle(gui, panels);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.V);
        Assert.Equal((0UL, "Grid (1)"), (pastes[^1].Parent, pastes[^1].Called));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.V);
        Assert.Equal((4UL, "Grid"), (pastes[^1].Parent, pastes[^1].Called));

        (_, Vector2 last) = Place(panels, 9);
        RightClick(gui, panels, new Vector2(NameX, last.Y + 40f));
        Assert.Equal(0UL, editor.Hierarchy.SelectedId);
        ClickOnCreate(gui, panels, "Cut");
        Assert.False(Held(editor).IsCut);
        ClickOnCreate(gui, panels, "Paste");
        Assert.Equal((0UL, true), (pastes[^1].Parent, pastes[^1].KeepWorld));
        Assert.Equal(5, pastes.Count);
    }

    /// <summary>
    /// The Edit menu cuts, copies, pastes, renames, duplicates and deletes what is picked: an entity
    /// in the hierarchy, and a file in the Project panel, whose delete asks first, as its key does.
    /// Neither panel's clipboard is the other's.
    /// </summary>
    [Fact]
    public void TheEditMenuCutsCopiesPastesRenamesDuplicatesAndDeletesWhatIsPicked()
    {
        using var folder = new Folders("notes.txt");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);

        List<EntitySnapshot> entities = [new(2, 2, 0, "Grid")];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        var changes = new List<Change>();
        editor.Hierarchy.Edits.Changed += changes.Add;
        Settle(gui, panels);

        editor.Hierarchy.Selected = editor.Hierarchy.Entities.Single(row => row.Id == 2);
        OnEdit(gui, panels, "Edit/Cut");
        Assert.Equal((2UL, true), Held(editor));
        OnEdit(gui, panels, "Edit/Copy");
        Assert.Equal((2UL, false), Held(editor));
        OnEdit(gui, panels, "Edit/Paste");
        Assert.Equal((2UL, 0UL), (Assert.IsType<PasteChange>(Assert.Single(changes)).From.Entity, ((PasteChange)changes[0]).Parent));
        OnEdit(gui, panels, "Edit/Rename");
        Assert.Equal(2UL, editor.Hierarchy.Edits.Renaming?.Id);
        Press(gui, panels, Key.Escape);
        OnEdit(gui, panels, "Edit/Duplicate");
        Assert.Equal(2UL, Assert.IsType<DuplicateChange>(changes[^1]).Entity);
        OnEdit(gui, panels, "Edit/Delete");
        Assert.Equal(2UL, Assert.IsType<DeleteChange>(changes[^1]).Entity);

        ProjectViewModel project = editor.Project;
        List<FileChange> files = [];
        project.Changed += files.Add;

        ClickOn(gui, panels, "assets/notes.txt");
        OnEdit(gui, panels, "Edit/Rename");
        Assert.Equal("notes.txt", project.Renaming?.Name);
        Press(gui, panels, Key.Escape);
        OnEdit(gui, panels, "Edit/Duplicate");
        Assert.Equal("duplicated notes.txt as notes 1.txt", Assert.Single(files).Said);
        Assert.Equal("assets/notes 1.txt", project.Picked?.Path);

        OnEdit(gui, panels, "Edit/Copy");
        Assert.Equal(["assets/notes 1.txt"], project.Held);
        Assert.False(project.HeldIsCut);
        OnEdit(gui, panels, "Edit/Paste");
        Assert.Equal("pasted a copy of notes 1.txt into assets as notes 2.txt", files[^1].Said);
        OnEdit(gui, panels, "Edit/Cut");
        Assert.Equal(["assets/notes 2.txt"], project.Held);
        Assert.True(project.HeldIsCut);

        // The menu stays open on an item it grays, and Paste is one, with what was cut where it is.
        OnEdit(gui, panels, "Edit/Paste");
        Assert.NotNull(panels.PlaceOfMenuItem("Edit/Paste"));

        Assert.Equal(2, files.Count);
        Assert.Equal(3, changes.Count);
        Assert.Equal((2UL, false), Held(editor));

        // The Edit menu's own button closes it.
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfMenuItem("Edit"));
        Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
        Settle(gui, panels);
        OnEdit(gui, panels, "Edit/Delete");
        Assert.True(panels.DeleteShown);
        Assert.Equal(3, changes.Count);
    }

    /// <summary>Opens the Edit menu and clicks one of its items, letting the frames after each settle.</summary>
    private static void OnEdit(GuiRuntime gui, Panels panels, string item)
    {
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfMenuItem("Edit"));
        Vector2 at = (min + max) / 2f;
        Click(gui, panels, at.X, at.Y);
        Settle(gui, panels);

        (min, max) = Assert.NotNull(panels.PlaceOfMenuItem(item));
        at = (min + max) / 2f;
        Click(gui, panels, at.X, at.Y);
        Settle(gui, panels);
    }

    /// <summary>Clicks the middle of an item of an open hierarchy menu, and lets the frames after it settle.</summary>
    private static void ClickOnCreate(GuiRuntime gui, Panels panels, string label)
    {
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfHierarchyItem(label));
        Vector2 at = (min + max) / 2f;
        Click(gui, panels, at.X, at.Y);
        Settle(gui, panels);
    }

    /// <summary>Rests the pointer on an item of an open hierarchy menu, which opens a menu that is one.</summary>
    private static void HoverOnCreate(GuiRuntime gui, Panels panels, string label)
    {
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfHierarchyItem(label));
        Vector2 at = (min + max) / 2f;

        for (int frame = 0; frame < 20; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        }
    }

    /// <summary>Keys held down in order and let go in the other, within one frame, and the frames after it.</summary>
    private static void Keys(GuiRuntime gui, Panels panels, params Key[] keys)
    {
        KeyEvent[] chord = [.. keys.Select(key => new KeyEvent(key, true)), .. keys.Reverse().Select(key => new KeyEvent(key, false))];

        gui.BeginFrame(1f / 60f, Width, Height, default, default, chord);
        panels.Draw(false);
        gui.EndFrame();
        Settle(gui, panels);
    }

    /// <summary>What renames the file or entity picked: F2, or Enter on a Mac, as its Finder does.</summary>
    private static Key[] RenameKeys => OperatingSystem.IsMacOS() ? [Key.Enter] : [Key.F2];

    /// <summary>What deletes the files or entities picked: Delete, or Cmd+Backspace on a Mac, as its Finder does.</summary>
    private static Key[] DeleteKeys => OperatingSystem.IsMacOS() ? [GuiInputProbe.Shortcut, Key.Backspace] : [Key.Delete];

    private static (Vector2 Min, Vector2 Max) Place(Panels panels, ulong entity) =>
        Assert.IsType<(Vector2, Vector2)>(panels.PlaceOfEntity(entity));

    private static Vector2 Middle(Panels panels, ulong entity)
    {
        (Vector2 min, Vector2 max) = Place(panels, entity);
        return (min + max) / 2f;
    }

    /// <summary>
    /// Presses on a row, moves to a point a few pixels a frame, holds there, and lets go: a drag
    /// and drop, as the library sees one.
    /// </summary>
    /// <summary>
    /// A click on an entity's row with <paramref name="held"/> pressed before it and held down
    /// through it; the frames after it let go of them.
    /// </summary>
    private static void ClickRow(GuiRuntime gui, Panels panels, ulong entity, params Key[] held) => ClickAt(gui, panels, Middle(panels, entity), held);

    /// <summary>
    /// A click at a point with <paramref name="held"/> pressed before it and held down through it;
    /// the frames after it let go of them.
    /// </summary>
    private static void ClickAt(GuiRuntime gui, Panels panels, Vector2 at, params Key[] held)
    {
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y), held), [.. held.Select(key => new KeyEvent(key, true))]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), held));
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), held));
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), held));
        Settle(gui, panels);
    }

    private static void DragRow(GuiRuntime gui, Panels panels, Vector2 from, Vector2 to)
    {
        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y));
        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));

        const int Steps = 12;
        for (int step = 1; step <= Steps; step++)
        {
            Vector2 at = Vector2.Lerp(from, to, step / (float)Steps);
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(to.X, to.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(to.X, to.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Frame(gui, panels, GuiInputProbe.At(to.X, to.Y));
    }

    /// <summary>
    /// Folding a row does not end the frame in an exception.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Opening or closing a row rebuilds the list of visible rows, which the panel is walking when the
    /// arrow is clicked, so applying it on the spot would throw and take the editor down. The fold is
    /// recorded and applied after the rows are drawn, the same rule the engine queue follows.
    /// </para>
    /// <para>
    /// It clicks instead of calling, since the defect would be in the enumeration and setting
    /// <c>IsExpanded</c> directly would not catch it. It scans for a row instead of pinning a coordinate,
    /// since a row's place depends on the style (font height, padding, search box height) and a pinned
    /// coordinate would turn a style change into what looks like an input bug. The band it scans is well
    /// below the hierarchy's toolbar and inside a list of forty-eight rows, so a click there lands on a
    /// row or on nothing.
    /// </para>
    /// </remarks>
    [Fact]
    public void FoldingARowDoesNotEndTheFrame()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);

        int before = editor.Hierarchy.Entities.Count;
        Assert.Equal(Roots * 2, before);
        Assert.True(editor.Hierarchy.Entities[0].CanCollapse, "a root has an arrow to click");

        // The arrangement is built on the first frame and measured on the second.
        Frame(gui, panels, default);
        Frame(gui, panels, default);

        for (float y = 300f; y < 620f && editor.Hierarchy.Entities.Count == before; y += 3f)
        {
            Click(gui, panels, ArrowX, y);
        }

        // One row folded, so one leaf left the list. Anything else - the Collapse button, say -
        // would have taken every leaf with it, which is how this tells the two apart.
        Assert.Equal(before - 1, editor.Hierarchy.Entities.Count);
        Assert.Single(editor.Hierarchy.Entities, row => row.CanCollapse && !row.IsExpanded);
    }

    /// <summary>
    /// The rows meet, with no gap between one and the next.
    /// </summary>
    /// <remarks>
    /// <b>A list is not a stack of controls.</b> The spacing the rest of the interface puts between
    /// controls reads as a margin once the controls are rows, and it leaves a selection highlight
    /// stopping short of the row below it, a hierarchy whose rows do not meet. It was a real hazard
    /// for the editor's own driving script
    /// as well, whose clicks went into the gaps.
    /// <para>
    /// Proven by clicking rather than by measuring: every point down a stretch of the list has to
    /// select something. A gap between rows is a point that selects nothing.
    /// </para>
    /// </remarks>
    [Fact]
    public void TheRowsHaveNoGapBetweenThem()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);

        Frame(gui, panels, default);
        Frame(gui, panels, default);

        var missed = new List<float>();

        for (float y = 300f; y < 400f; y += 2f)
        {
            editor.Hierarchy.Deselect();
            Click(gui, panels, NameX, y);

            if (editor.Hierarchy.SelectedId == 0)
            {
                missed.Add(y);
            }
        }

        Assert.Empty(missed);
    }

    /// <summary>
    /// A row spans the panel's whole width: a click anywhere across it, edge to edge, selects it.
    /// </summary>
    /// <remarks>
    /// Full-width rows at every depth leave room for a row's own buttons and look consistent. It is
    /// proven by clicking, since the library draws a selectable's highlight over exactly the rectangle it
    /// hit-tests. The left edge is the one at risk: two pixels in from it is the panel's own margin,
    /// which must belong to the row. The right edge stops at the scroll bar, which owns its own space.
    /// </remarks>
    [Fact]
    public void ARowIsTheWholeWidthOfThePanel()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        var panels = new Panels(editor);

        Frame(gui, panels, default);
        Frame(gui, panels, default);

        // The hierarchy ends where the scene begins, and its scroll bar is the last thing in it.
        (_, float scene, _, _, _) = Assert.IsType<(uint, float, float, float, float)>(panels.Scene);
        float right = scene - ImGui.GetStyle().ScrollbarSize - 6f;

        var missed = new List<string>();

        foreach (float x in new[] { 2f, right })
        {
            for (float y = 300f; y < 400f; y += 5f)
            {
                editor.Hierarchy.Deselect();
                Click(gui, panels, x, y);

                if (editor.Hierarchy.SelectedId == 0)
                {
                    missed.Add($"({x}, {y})");
                }
            }
        }

        Assert.Empty(missed);
    }
}
