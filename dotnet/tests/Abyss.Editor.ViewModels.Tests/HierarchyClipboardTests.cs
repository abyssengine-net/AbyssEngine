using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Cutting, copying and pasting in the hierarchy: Ctrl+C keeps an entity and everything under it
/// as it is, and each Ctrl+V pastes a copy of that after the picked entity's siblings,
/// Ctrl+Shift+V under it; Ctrl+X marks one, and the paste moves it there.
/// </summary>
public sealed class HierarchyClipboardTests
{
    private static readonly string[] Instanced = ["PrefabInstance", "Transform"];

    /// <summary>What a prefab supplied inside an instance carries, as a load puts it on.</summary>
    private static readonly string[] Supplied = ["PrefabPart", "Transform"];

    /// <summary>
    /// Point Light, Grid, an instance of a prefab and Cube with nothing above them; under Grid,
    /// Cube, one nothing named and Cube (1); under the instance, Shade.
    /// </summary>
    private static HierarchyViewModel Scene()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1,
        [
            Snapshots.Named(1, "Point Light"),
            Snapshots.Named(2, "Grid"),
            Snapshots.Child(3, 2, "Cube"),
            Snapshots.Child(4, 2),
            Snapshots.Carrying(5, "Lamp", Instanced),
            Snapshots.Carrying(6, "Shade", Supplied, 5),
            Snapshots.Child(7, 2, "Cube (1)"),
            Snapshots.Named(8, "Cube"),
        ]));
        return hierarchy;
    }

    /// <summary>The one entity copied or cut, or null for none or several.</summary>
    private static Clipboard? Held(HierarchyViewModel hierarchy) =>
        hierarchy.Edits.Clipboard is [Clipboard one] ? one : null;

    private static EntityViewModel Row(HierarchyViewModel hierarchy, ulong id) =>
        hierarchy.Entities.Single(row => row.Id == id);

    /// <summary>
    /// Nothing of the engine's own is cut or copied, nor what a prefab put in an instance, and each
    /// says why; the instance itself is. A copy is kept under a number of its own, which a delete's
    /// and a duplicate's are not, and what is cut under none; each lets go of the one before, and a
    /// name being typed is given first.
    /// </summary>
    [Fact]
    public void WhatCannotBeCutOrCopiedSaysWhy()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.ShowEngineEntities = true;
        hierarchy.Apply(Snapshots.Of(2,
        [
            Snapshots.Engine(9),
            Snapshots.Named(1, "Point Light"),
            Snapshots.Named(2, "Grid"),
            Snapshots.Child(3, 2, "Cube"),
            Snapshots.Child(4, 2),
            Snapshots.Carrying(5, "Lamp", Instanced),
            Snapshots.Carrying(6, "Shade", Supplied, 5),
            Snapshots.Named(8, "Cube"),
        ]));
        var held = new List<(Clipboard? Now, Clipboard? Was)>();
        hierarchy.Edits.ClipboardChanged += (now, was) => held.Add((now is [Clipboard n] ? n : null, was is [Clipboard w] ? w : null));
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        Assert.Contains("engine", hierarchy.Edits.WhyNotCopied(Row(hierarchy, 9)), StringComparison.Ordinal);
        Assert.Contains("engine", hierarchy.Edits.WhyNotCut(Row(hierarchy, 9)), StringComparison.Ordinal);
        Assert.Contains("instance of a prefab, Lamp", hierarchy.Edits.WhyNotCopied(Row(hierarchy, 6)), StringComparison.Ordinal);
        Assert.Contains("keeps its prefab's arrangement", hierarchy.Edits.WhyNotCut(Row(hierarchy, 6)), StringComparison.Ordinal);
        Assert.False(hierarchy.Edits.Copy(Row(hierarchy, 9)));
        Assert.False(hierarchy.Edits.Cut(Row(hierarchy, 9)));
        Assert.False(hierarchy.Edits.Copy(Row(hierarchy, 6)));
        Assert.False(hierarchy.Edits.Cut(Row(hierarchy, 6)));
        Assert.False(hierarchy.Edits.Copy(), "nothing picked");
        Assert.Empty(hierarchy.Edits.Clipboard);
        Assert.Empty(held);

        Assert.Null(hierarchy.Edits.WhyNotCopied(Row(hierarchy, 5)));
        Assert.True(hierarchy.Edits.Copy(Row(hierarchy, 5)));
        Clipboard lamp = Assert.Single(hierarchy.Edits.Clipboard);
        Assert.Equal((5UL, "Lamp", "Lamp", false), (lamp.Entity, lamp.Title, lamp.Name, lamp.IsCut));
        Assert.Equal((lamp, (Clipboard?)null), held[^1]);

        Assert.True(hierarchy.Edits.Cut(Row(hierarchy, 4)));
        Clipboard cut = Assert.Single(hierarchy.Edits.Clipboard);
        Assert.Equal((4UL, "#4", (string?)null, 0UL, true), (cut.Entity, cut.Title, cut.Name, cut.Token, cut.IsCut));
        Assert.Equal((cut, lamp), held[^1]);

        Assert.True(hierarchy.Edits.Copy(Row(hierarchy, 2)));
        Clipboard grid = Assert.Single(hierarchy.Edits.Clipboard);
        Assert.Equal((grid, cut), held[^1]);

        Assert.True(hierarchy.Edits.Delete(Row(hierarchy, 8)));
        Assert.True(hierarchy.Edits.Duplicate(Row(hierarchy, 1)));
        ulong[] tokens = [lamp.Token, grid.Token, Assert.IsType<DeleteChange>(changes[0]).Token, Assert.IsType<DuplicateChange>(changes[1]).Token];
        Assert.Equal(4, tokens.Distinct().Count());
        Assert.DoesNotContain(0UL, tokens);

        hierarchy.Edits.BeginRename(Row(hierarchy, 3));
        hierarchy.Edits.RenameText = " Rock ";
        hierarchy.Selected = Row(hierarchy, 3);
        Assert.True(hierarchy.Edits.Copy());
        Assert.Equal(new NameChange(3, "Cube", "Rock"), changes[^1]);
        Assert.Equal(("Rock", "Rock"), (Held(hierarchy)?.Title, Held(hierarchy)?.Name));
    }

    /// <summary>
    /// What was cut is marked, with everything under it, until Escape lets go of it, or a duplicate
    /// or a copy does, or it leaves the world; a copy is not let go of by Escape.
    /// </summary>
    [Fact]
    public void WhatWasCutIsMarkedUntilItIsLetGo()
    {
        HierarchyViewModel hierarchy = Scene();

        Assert.True(hierarchy.Edits.Cut(Row(hierarchy, 2)));
        Assert.Equal(new ulong[] { 2, 3, 4, 7 }, hierarchy.Entities.Where(row => row.IsCut).Select(row => row.Id).Order().ToArray());

        Assert.True(hierarchy.Edits.ForgetCut());
        Assert.DoesNotContain(hierarchy.Entities, row => row.IsCut);
        Assert.Empty(hierarchy.Edits.Clipboard);
        Assert.False(hierarchy.Edits.ForgetCut());

        hierarchy.Edits.Cut(Row(hierarchy, 2));
        hierarchy.Edits.Duplicate(Row(hierarchy, 8));
        Assert.Empty(hierarchy.Edits.Clipboard);
        Assert.DoesNotContain(hierarchy.Entities, row => row.IsCut);

        hierarchy.Edits.Copy(Row(hierarchy, 8));
        Assert.False(hierarchy.Edits.ForgetCut());
        Assert.False(Held(hierarchy)?.IsCut);

        hierarchy.Edits.Cut(Row(hierarchy, 5));
        Assert.True(Row(hierarchy, 6).IsCut);
        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Named(1, "Point Light"), Snapshots.Named(2, "Grid")]));
        Assert.Empty(hierarchy.Edits.Clipboard);
    }

    /// <summary>
    /// A paste goes last among the picked entity's siblings, or last at the top with nothing picked,
    /// where it stays where it is in the world; as a child, last under the picked entity, keeping its
    /// transform or where it is in the world as asked. A copy keeps its name where nothing beside it
    /// has it, and is numbered as a duplicate is otherwise; each paste is kept under a number of its
    /// own, and what was copied is pasted as often as asked.
    /// </summary>
    [Fact]
    public void APasteGoesAfterThePickedEntitysSiblingsOrUnderIt()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.ShowEngineEntities = true;
        hierarchy.Apply(Snapshots.Of(2,
        [
            Snapshots.Engine(9),
            Snapshots.Named(1, "Point Light"),
            Snapshots.Named(2, "Grid"),
            Snapshots.Child(3, 2, "Cube"),
            Snapshots.Child(4, 2),
            Snapshots.Carrying(5, "Lamp", Instanced),
            Snapshots.Carrying(6, "Shade", Supplied, 5),
            Snapshots.Child(7, 2, "Cube (1)"),
            Snapshots.Named(8, "Cube"),
        ]));
        var pastes = new List<PasteChange>();
        hierarchy.Edits.Changed += change => pastes.Add(Assert.IsType<PasteChange>(change));

        Assert.Equal("Nothing is copied or cut", hierarchy.Edits.WhyNotPasted());
        Assert.False(hierarchy.Edits.Paste());

        hierarchy.Edits.Copy(Row(hierarchy, 3));
        Clipboard cube = Assert.Single(hierarchy.Edits.Clipboard);

        Assert.Equal("Nothing is picked to paste under", hierarchy.Edits.WhyNotPasted(asChild: true));
        Assert.False(hierarchy.Edits.PasteAsChild());
        Assert.True(hierarchy.Edits.Paste());
        Assert.Equal(("Cube", "Cube (1)", 0UL, true, "paste Cube"), (pastes[^1].Title, pastes[^1].Called, pastes[^1].Parent, pastes[^1].KeepWorld, pastes[^1].Name));
        Assert.Same(cube, pastes[^1].From);

        hierarchy.Selected = Row(hierarchy, 1);
        Assert.True(hierarchy.Edits.Paste());
        Assert.Equal((0UL, true), (pastes[^1].Parent, pastes[^1].KeepWorld));

        hierarchy.Selected = Row(hierarchy, 7);
        Assert.True(hierarchy.Edits.Paste());
        Assert.Equal(("Cube (2)", 2UL, false), (pastes[^1].Called, pastes[^1].Parent, pastes[^1].KeepWorld));

        Assert.True(hierarchy.Edits.PasteAsChild());
        Assert.Equal(("Cube", 7UL, false), (pastes[^1].Called, pastes[^1].Parent, pastes[^1].KeepWorld));
        Assert.True(hierarchy.Edits.PasteAsChild(keepWorld: true));
        Assert.Equal((7UL, true), (pastes[^1].Parent, pastes[^1].KeepWorld));

        hierarchy.Selected = Row(hierarchy, 2);
        Row(hierarchy, 2).IsExpanded = false;
        Assert.True(hierarchy.Edits.PasteAsChild());
        Assert.True(Row(hierarchy, 2).IsExpanded);

        hierarchy.Selected = Row(hierarchy, 5);
        Assert.Null(hierarchy.Edits.WhyNotPasted(asChild: true));
        Assert.True(hierarchy.Edits.PasteAsChild());
        Assert.Equal(5UL, pastes[^1].Parent);

        hierarchy.Selected = Row(hierarchy, 9);
        Assert.Contains("engine's own", hierarchy.Edits.WhyNotPasted(asChild: true), StringComparison.Ordinal);
        Assert.False(hierarchy.Edits.PasteAsChild());
        Assert.Null(hierarchy.Edits.WhyNotPasted());
        Assert.True(hierarchy.Edits.Paste());
        Assert.Equal(0UL, pastes[^1].Parent);
        pastes.RemoveAt(pastes.Count - 1);

        Assert.Same(cube, Held(hierarchy));
        Assert.Equal(8, pastes.Select(paste => paste.Token).Append(cube.Token).Distinct().Count());

        hierarchy.Edits.Copy(Row(hierarchy, 4));
        hierarchy.Selected = Row(hierarchy, 8);
        Assert.True(hierarchy.Edits.Paste());
        Assert.Equal(("#4", (string?)null), (pastes[^1].Title, pastes[^1].Called));
        Assert.Equal(8, pastes.Count);
    }

    /// <summary>
    /// What was cut is pasted once, moved last among the picked entity's siblings or under it, and
    /// picked; into an instance of a prefab too, as an addition to it; not beside or under itself,
    /// nor anything under it or above it, while a search is running too.
    /// </summary>
    [Fact]
    public void WhatWasCutIsPastedOnceAndMovedThere()
    {
        HierarchyViewModel hierarchy = Scene();
        var moves = new List<MoveChange>();
        hierarchy.Edits.Changed += change => moves.Add(Assert.IsType<MoveChange>(change));

        hierarchy.Edits.Cut(Row(hierarchy, 3));
        hierarchy.Selected = Row(hierarchy, 8);
        Assert.Null(hierarchy.Edits.WhyNotPasted());
        Assert.True(hierarchy.Edits.Paste());
        Assert.Equal((3UL, new Placement(0, 0), true, "Cube", "cut and paste Cube"), (moves[^1].Entity, moves[^1].To, moves[^1].KeepWorld, moves[^1].Cut, moves[^1].Name));
        Assert.Equal(3UL, hierarchy.SelectedId);
        Assert.Empty(hierarchy.Edits.Clipboard);
        Assert.False(Row(hierarchy, 3).IsCut);
        Assert.False(hierarchy.Edits.Paste());

        hierarchy.Edits.Cut(Row(hierarchy, 2));
        foreach (ulong at in (ulong[])[2, 3])
        {
            hierarchy.Selected = Row(hierarchy, at);
            Assert.Contains("beside or under itself", hierarchy.Edits.WhyNotPasted(), StringComparison.Ordinal);
            Assert.False(hierarchy.Edits.Paste());
            Assert.False(hierarchy.Edits.PasteAsChild());
        }

        hierarchy.Edits.Cut(Row(hierarchy, 3));
        hierarchy.Selected = Row(hierarchy, 2);
        Assert.Contains("above it", hierarchy.Edits.WhyNotPasted(), StringComparison.Ordinal);
        Assert.False(hierarchy.Edits.PasteAsChild());
        hierarchy.Selected = Row(hierarchy, 7);
        Assert.True(hierarchy.Edits.Paste());
        Assert.Equal((new Placement(2, 0), false), (moves[^1].To, moves[^1].KeepWorld));

        hierarchy.Edits.Cut(Row(hierarchy, 8));
        hierarchy.Selected = Row(hierarchy, 6);
        Assert.Null(hierarchy.Edits.WhyNotPasted());
        Assert.True(hierarchy.Edits.Paste());
        Assert.Equal((8UL, new Placement(5, 0), false), (moves[^1].Entity, moves[^1].To, moves[^1].KeepWorld));
        hierarchy.Edits.Cut(Row(hierarchy, 8));
        hierarchy.Selected = Row(hierarchy, 5);
        Assert.Null(hierarchy.Edits.WhyNotPasted(asChild: true));
        Assert.Null(hierarchy.Edits.WhyNotPasted());

        // A drop is refused while the list is searched, and a paste is not.
        hierarchy.Search = "Cube";
        Assert.Contains("searched", hierarchy.Edits.DropAt(Row(hierarchy, 8), Row(hierarchy, 7), DropSide.Onto)?.Refused, StringComparison.Ordinal);
        hierarchy.Selected = Row(hierarchy, 7);
        Assert.Null(hierarchy.Edits.WhyNotPasted());

        hierarchy.Search = string.Empty;
        hierarchy.Selected = Row(hierarchy, 1);
        hierarchy.Search = "Point";
        Assert.True(hierarchy.Edits.PasteAsChild(keepWorld: true));
        Assert.Equal((8UL, new Placement(1, 0), true), (moves[^1].Entity, moves[^1].To, moves[^1].KeepWorld));
        Assert.Equal(4, moves.Count);
    }

    /// <summary>
    /// Against a world: a copy is kept as it was when it was copied, and pasted as often as asked,
    /// each another entity with what was under it: at the top where it was in the world, under a
    /// parent with the transform it had; named as it was where nothing beside it is, and numbered
    /// where something is; picked. One Ctrl+Z takes the last paste out, and Ctrl+Y puts it back as it
    /// was taken.
    /// </summary>
    [Fact]
    public void ACopyIsPastedAsItWasWhenItWasCopiedAsOftenAsAsked()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong parent = Spawned(world, "Parent", x: 10f);
        ulong first = Spawned(world, "First", parent, x: 3f);
        ulong second = Spawned(world, "Second", parent);
        Spawned(world, "Under", first);
        Show(editor);

        Assert.True(tree.Edits.Copy(Row(tree, first)));
        world.SetEntityName(first, "Changed");
        world.WriteTransform(first, Transform.Identity with { TranslationX = 5f });
        Show(editor);

        tree.Deselect();
        Assert.True(tree.Edits.Paste());
        ulong top = Shown(editor);
        Assert.NotEqual(first, top);
        Assert.Equal(("First", (ulong?)null), (world.EntityName(top), world.ParentOf(top)));
        Assert.Equal(13f, world.ReadTransform(top)!.Value.TranslationX, 4);
        Assert.Equal("Under", world.EntityName(Assert.Single(tree.Entities, row => row.Parent == top).Id));
        Assert.Equal(("Changed", 5f), (world.EntityName(first), world.ReadTransform(first)!.Value.TranslationX));
        Assert.Equal("Undo paste First", editor.History.UndoName);

        tree.Selected = Row(tree, second);
        Assert.True(tree.Edits.Paste());
        ulong beside = Shown(editor);
        Assert.Equal(("First", parent), (world.EntityName(beside), world.ParentOf(beside)));
        Assert.Equal(3f, world.ReadTransform(beside)!.Value.TranslationX);
        Assert.Equal((1u, 2u), (Row(tree, second).Order, Row(tree, beside).Order));

        Assert.True(tree.Edits.Paste());
        ulong again = Shown(editor);
        Assert.Equal(("First (1)", parent, 3u), (world.EntityName(again), world.ParentOf(again), Row(tree, again).Order));
        world.WriteTransform(again, Transform.Identity with { TranslationX = 7f });

        editor.History.Undo.Execute();
        Show(editor);
        Assert.False(Exists(world, again));
        Assert.True(Exists(world, beside));
        Assert.True(Exists(world, top));

        editor.History.Redo.Execute();
        ulong back = Shown(editor);
        Assert.NotEqual(again, back);
        Assert.Equal(("First (1)", parent, 3u), (world.EntityName(back), world.ParentOf(back), Row(tree, back).Order));
        Assert.Equal(7f, world.ReadTransform(back)!.Value.TranslationX);
        Assert.NotEmpty(world.ReportTaken(Held(tree)!.Token).Components);
    }

    /// <summary>
    /// Pasted as a child, a copy holds the transform it had, or stays where what was copied was in
    /// the world.
    /// </summary>
    [Fact]
    public void APasteAsAChildKeepsItsTransformOrWhereItWasInTheWorld()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong lamp = Spawned(world, "Lamp", x: 1f);
        ulong post = Spawned(world, "Post", x: 10f);
        Show(editor);

        tree.Edits.Copy(Row(tree, lamp));
        tree.Selected = Row(tree, post);
        Assert.True(tree.Edits.PasteAsChild());
        ulong local = Shown(editor);
        Assert.Equal((post, 1f), (world.ParentOf(local), world.ReadTransform(local)!.Value.TranslationX));

        tree.Selected = Row(tree, post);
        Assert.True(tree.Edits.PasteAsChild(keepWorld: true));
        ulong kept = Shown(editor);
        Assert.Equal(post, world.ParentOf(kept));
        Assert.Equal(-9f, world.ReadTransform(kept)!.Value.TranslationX, 4);
    }

    /// <summary>
    /// Against a world: what was cut is moved where it is pasted, under a parent with the transform
    /// it had, and at the top where it was in the world; one Ctrl+Z puts it back where it was, and
    /// Ctrl+Y moves it again.
    /// </summary>
    [Fact]
    public void WhatWasCutIsMovedWhereItIsPastedAndTheMoveUndone()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong a = Spawned(world, "A", x: 10f);
        ulong lamp = Spawned(world, "Lamp", a, x: 2f);
        ulong b = Spawned(world, "B", x: 100f);
        ulong post = Spawned(world, "Post", b);
        Show(editor);

        Assert.True(tree.Edits.Cut(Row(tree, lamp)));
        tree.Selected = Row(tree, post);
        Assert.True(tree.Edits.Paste());
        Show(editor);
        Assert.Equal((b, 2f), (world.ParentOf(lamp), world.ReadTransform(lamp)!.Value.TranslationX));
        Assert.Equal((0u, 1u), (Row(tree, post).Order, Row(tree, lamp).Order));
        Assert.Equal(lamp, tree.SelectedId);
        Assert.Equal("Undo cut and paste Lamp", editor.History.UndoName);

        editor.History.Undo.Execute();
        Show(editor);
        Assert.Equal((a, 2f), (world.ParentOf(lamp), world.ReadTransform(lamp)!.Value.TranslationX));
        editor.History.Redo.Execute();
        Show(editor);
        Assert.Equal(b, world.ParentOf(lamp));

        tree.Edits.Cut(Row(tree, lamp));
        tree.Deselect();
        Assert.True(tree.Edits.Paste());
        Show(editor);
        Assert.Null(world.ParentOf(lamp));
        Assert.Equal(102f, world.ReadTransform(lamp)!.Value.TranslationX, 4);
    }

    /// <summary>
    /// A copy pasted at the top goes into the scene it is pasted in: beside an entity, that one's;
    /// with nothing picked, the scene the editor makes what it makes in, the scene it was copied from
    /// closed since, and never outside every scene. What was cut, pasted beside an entity of another
    /// scene, goes into that one's and back as it is undone.
    /// </summary>
    [Fact]
    public void APasteGoesIntoTheSceneItIsPastedIn()
    {
        using World world = World.Create();
        (EditorViewModel editor, SceneId open) = Editor(world);
        editor.MadeIn = () => open;
        SceneId castle = world.CreateScene("Castle", string.Empty);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong crate = SpawnedIn(world, "Crate", castle);
        ulong barrel = SpawnedIn(world, "Barrel", castle);
        ulong rock = SpawnedIn(world, "Rock", open);
        Show(editor);

        // Beside an entity of the open scene: into it; beside one of its own: there.
        Assert.True(tree.Edits.Copy(Row(tree, crate)));
        tree.Selected = Row(tree, rock);
        Assert.True(tree.Edits.Paste());
        Assert.Equal(open, world.SceneOf(Shown(editor)));
        tree.Selected = Row(tree, barrel);
        Assert.True(tree.Edits.Paste());
        Assert.Equal(castle, world.SceneOf(Shown(editor)));

        // Cut beside an entity of the open scene: moved into it, and back as it is undone.
        Assert.True(tree.Edits.Cut(Row(tree, barrel)));
        tree.Selected = Row(tree, rock);
        Assert.True(tree.Edits.Paste());
        Show(editor);
        Assert.Equal(open, world.SceneOf(barrel));
        editor.History.Undo.Execute();
        Show(editor);
        Assert.Equal(castle, world.SceneOf(barrel));
        editor.History.Redo.Execute();
        Show(editor);
        Assert.Equal(open, world.SceneOf(barrel));

        // Its scene closed and nothing picked: into the scene the editor makes in.
        Assert.True(tree.Edits.Copy(Row(tree, crate)));
        world.UnloadScene(castle);
        Show(editor);
        tree.Deselect();
        Assert.True(tree.Edits.Paste());
        ulong alone = Shown(editor);
        Assert.Equal(open, world.SceneOf(alone));
        Assert.DoesNotContain(tree.Headings, heading => heading.IsOutside);
        editor.History.Undo.Execute();
        Show(editor);
        Assert.False(Exists(world, alone));
    }

    /// <summary>
    /// What was copied is let go of when the game's scripts built again move a component it carried,
    /// as the history forgets a delete that carried one, and kept otherwise; what was cut is kept
    /// nowhere, and is not. Copying again lets go of what was copied before.
    /// </summary>
    [Fact]
    public void ACopyIsForgottenWhenAComponentItCarriedIsBuiltAgain()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong crate = Spawned(world, "Crate");
        Show(editor);
        ComponentId transform = world.Transform().Id;

        tree.Edits.Copy(Row(tree, crate));
        Clipboard first = Held(tree)!;
        Assert.Contains(transform, first.Components);
        Assert.Equal(new Placement(0, 0), first.Was);

        Assert.False(editor.ForgetCopied([], [Snapshots.Component(transform.Value + 1000)]));
        Assert.Same(first, Held(tree));
        Assert.True(editor.ForgetCopied([], [transform]));
        Assert.Empty(tree.Edits.Clipboard);
        Assert.Empty(world.ReportTaken(first.Token).Components);

        tree.Edits.Copy(Row(tree, crate));
        Clipboard second = Held(tree)!;
        tree.Edits.Copy(Row(tree, crate));
        Assert.Empty(world.ReportTaken(second.Token).Components);
        Assert.NotEmpty(world.ReportTaken(Held(tree)!.Token).Components);

        tree.Edits.Cut(Row(tree, crate));
        Assert.False(editor.ForgetCopied([], [transform]));
        Assert.True(Held(tree)?.IsCut);
    }

    /// <summary>A paste of a scene's entity is saved as another entity, under a name of its own.</summary>
    [Fact]
    public void APasteIsSavedAsAnotherEntity()
    {
        using World world = World.Create();
        (EditorViewModel editor, SceneId scene) = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;

        tree.Edits.Create(NewEntity.Empty, null);
        ulong made = Shown(editor);
        tree.Edits.EndRename(false);
        SceneEntity saved = Assert.Single(SceneFile.Capture(world, scene).Document.Entities);

        tree.Edits.Copy(Row(tree, made));
        tree.Edits.Paste();
        Shown(editor);
        SceneEntity[] both = [.. SceneFile.Capture(world, scene).Document.Entities];

        Assert.Equal(2, both.Length);
        Assert.Equal(saved.Id, both.Single(entity => entity.Name == "Entity").Id);
        Assert.NotEqual(saved.Id, both.Single(entity => entity.Name == "Entity (1)").Id);
    }

    /// <summary>
    /// A paste whose copy an undo took out is forgotten when the game's scripts are built again with
    /// a component the copy carried moved, as a duplicate is, and kept otherwise.
    /// </summary>
    [Fact]
    public void APasteTakenOutKeepingAComponentBuiltAgainIsForgotten()
    {
        var copied = new CopiedEntity();
        copied.Taken.Record(new Placement(0, 0), [Snapshots.Component(7)]);
        var history = new History();
        history.Record(new PasteChange("Crate", "Crate (1)", 0, true, new Clipboard(1, "Crate", "Crate", 1, cut: false), 2, copied));

        Assert.Equal(0, history.Move([], [Snapshots.Component(8)]));
        Assert.Equal(1, history.Count);
        Assert.Equal(1, history.Move([], [Snapshots.Component(7)]));
        Assert.Equal(0, history.Count);
    }

    /// <summary>An editor on a world, making what it makes in a scene of that world.</summary>
    private static (EditorViewModel Editor, SceneId Scene) Editor(World world)
    {
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        Show(editor);
        return (editor, scene);
    }

    private static void Show(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    /// <summary>What is picked once the capture after a change has shown.</summary>
    private static ulong Shown(EditorViewModel editor)
    {
        Show(editor);
        return editor.Hierarchy.SelectedId;
    }

    private static bool Exists(World world, ulong entity)
    {
        try
        {
            world.ComponentsOf(entity);
            return true;
        }
        catch (AbyssException gone) when (gone.Status == AbyssStatus.EntityNotFound)
        {
            return false;
        }
    }

    /// <summary>
    /// An entity with a transform <paramref name="x"/> along, and a name, last under
    /// <paramref name="parent"/>, or last at the top.
    /// </summary>
    private static ulong Spawned(World world, string name, ulong parent = 0, float x = 0f)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity with { TranslationX = x };
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        world.SetEntityName(entity, name);
        if (parent != 0)
        {
            world.Place(entity, parent, 0, keepWorld: false);
        }

        return entity;
    }

    /// <summary>An entity with a transform and a name, last at the top of <paramref name="scene"/>.</summary>
    private static ulong SpawnedIn(World world, string name, SceneId scene)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1, scene).Entities[0];
        world.Apply(commands);
        world.SetEntityName(entity, name);
        return entity;
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
