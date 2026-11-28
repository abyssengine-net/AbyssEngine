using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>A gate's state, as a game's component a condition reads: how far it is wanted open, and whether it is shut fast.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct GateFields
{
    /// <summary>How far it is wanted open.</summary>
    public float Want;

    /// <summary>Whether it is shut fast.</summary>
    public bool Shut;
}

/// <summary>
/// The Animator panel, as the editor shows it: a tab beside Logs, an animator controller's states in
/// order, each picked for the Inspector, added, dragged and deleted; a condition typed, checked and
/// completed; a blend space made, placed along a field and its points placed and dragged; a number
/// dragged; a controller made and opened from the Project panel; and an Animator's Controller slot,
/// whose controller the panel follows.
/// </summary>
public sealed partial class PanelsTests
{
    private const string HeroController = """
        { "abyssController": 1, "layers": [ { "name": "Base", "fade": 0.25, "states": [
          { "name": "Run", "when": "Gate.Want > 3", "clip": "models/hero.glb#Run" },
          { "name": "Walk", "when": "Gate.Want > 1" },
          { "name": "Idle" } ] } ] }
        """;

    /// <summary>
    /// An editor with a game whose assets hold <c>animators/hero.controller</c>, the Animator panel in
    /// front following it; the world's work run on <paramref name="engine"/>, or nowhere.
    /// </summary>
    private static (EditorViewModel Editor, Panels Panels) Animating(GuiRuntime gui, Folders folder, IEngineGateway? engine = null)
    {
        Directory.CreateDirectory(Path.Combine(folder.Root, "animators"));
        File.WriteAllText(Path.Combine(folder.Root, "animators", "hero.controller"), HeroController);

        var editor = new EditorViewModel(engine ?? new Nowhere());
        List<EntitySnapshot> entities = Tree();
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        // A bottom dock tall enough for every row, as the Audio panel's tests have it.
        var panels = new Panels(editor) { BottomShare = 0.6f };
        Settle(gui, panels);
        editor.Animator.FollowFile("animators/hero.controller");
        panels.Show(Panels.Animator);
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.Animator));
        return (editor, panels);
    }

    private static Vector2 AnimatorItem(Panels panels, string key) => Center(Assert.NotNull(panels.PlaceOfAnimatorItem(key)));

    private static string[] StatesOf(Folders folder) =>
        [.. ControllerDocument.Parse(File.ReadAllText(Path.Combine(folder.Root, "animators", "hero.controller"))).Layers[0].States.Select(state => state.Name)];

    /// <summary>The Animator panel is a tab beside Logs and Audio, behind the Project panel, and Ctrl+9 brings it forward.</summary>
    [Fact]
    public void AnimatorIsATabBesideLogsAndCtrl9BringsItForward()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);
        Assert.NotEqual(0u, panels.DockOf(Panels.Animator));
        Assert.Equal(panels.DockOf(Panels.Logs), panels.DockOf(Panels.Animator));
        Assert.False(panels.IsShowing(Panels.Animator));
        Assert.Equal($"{Icons.PersonSimpleRun} Animator###Animator", Panels.Label(Panels.Animator));

        KeyEvent[] chord = [new(GuiInputProbe.Shortcut, true), new(Key.Digit9, true), new(Key.Digit9, false), new(GuiInputProbe.Shortcut, false)];
        gui.BeginFrame(1f / 60f, Width, Height, default, default, chord);
        panels.Draw(false);
        gui.EndFrame();
        Settle(gui, panels);

        Assert.True(panels.IsShowing(Panels.Animator));
        Assert.False(panels.IsShowing(Panels.Project));

        // With nothing followed, it says what to pick.
        Assert.Null(panels.PlaceOfAnimatorItem("controller"));
        Assert.Null(panels.PlaceOfAnimatorItem("add-state"));
    }

    /// <summary>A layout saved before the Animator panel existed puts it beside the Logs panel rather than floating it.</summary>
    [Fact]
    public void ALayoutFromBeforeAnimatorPutsItBesideLogs()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            var first = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
            }

            string[] kept = File.ReadAllLines(file);
            int from = Array.IndexOf(kept, "[Window][###Animator]");
            Assert.True(from >= 0, "the file never had the panel to take out");
            int to = Array.FindIndex(kept, from + 1, line => line.StartsWith('['));
            File.WriteAllLines(file, [.. kept[..from], .. kept[to..]]);

            var second = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, second))
            {
                Settle(gui, second, restored: true);

                Assert.NotEqual(0u, second.DockOf(Panels.Animator));
                Assert.Equal(second.DockOf(Panels.Logs), second.DockOf(Panels.Animator));
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// A controller's states are rows in their order, under its layer; a row clicked is what the
    /// Inspector shows, the layer clicked too, and a click on an entity puts them down.
    /// </summary>
    [Fact]
    public void AControllersStatesAreRowsAndAPickedOneIsInTheInspector()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Animating(gui, folder);

        Assert.NotNull(panels.PlaceOfAnimatorItem("controller"));
        Assert.NotNull(panels.PlaceOfAnimatorItem("layer:0"));
        Vector2 run = AnimatorItem(panels, "state:0");
        Vector2 walk = AnimatorItem(panels, "state:1");
        Vector2 idle = AnimatorItem(panels, "state:2");
        Assert.True(run.Y < walk.Y && walk.Y < idle.Y, "in their order");
        Assert.Null(panels.PlaceOfAnimatorItem("state:3"));

        Click(gui, panels, walk);
        ControllerStateViewModel state = Assert.IsType<ControllerStateViewModel>(editor.Inspector.File);
        Assert.Equal(("Walk", 1), (state.State?.Name, state.Index));
        Assert.NotNull(panels.PlaceOfInspectorItem("state-when"));
        Assert.NotNull(panels.PlaceOfInspectorItem("clip-slot"));
        Assert.NotNull(panels.PlaceOfInspectorItem("speed"));

        Click(gui, panels, AnimatorItem(panels, "layer:0"));
        Assert.IsType<ControllerLayerViewModel>(editor.Inspector.File);
        Assert.NotNull(panels.PlaceOfInspectorItem("layer-fade"));
        Assert.NotNull(panels.PlaceOfInspectorItem("add-fade"));

        editor.Select(2);
        Settle(gui, panels);
        Assert.IsNotType<ControllerLayerViewModel>(editor.Inspector.File);
        Assert.Null(editor.Animator.Picked);
        Assert.Equal("animators/hero.controller", editor.Animator.Path);
    }

    /// <summary>
    /// + State adds one at the end and picks it; a row dragged onto another goes there; a row's
    /// Delete takes it away; each is written to the file, and undone.
    /// </summary>
    [Fact]
    public void StatesAreAddedDraggedAndDeletedFromThePanel()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Animating(gui, folder);

        Click(gui, panels, AnimatorItem(panels, "add-state"));
        Settle(gui, panels);
        Assert.Equal(["Run", "Walk", "Idle", "New State"], StatesOf(folder));
        Assert.Equal(3, editor.Animator.Picked);

        DragTo(gui, panels, AnimatorItem(panels, "state:0"), AnimatorItem(panels, "state:2"));
        Settle(gui, panels);
        Assert.Equal(["Walk", "Idle", "Run", "New State"], StatesOf(folder));

        RightClick(gui, panels, AnimatorItem(panels, "state:0"));
        Click(gui, panels, AnimatorItem(panels, "state-delete:0"));
        Settle(gui, panels);
        Assert.Equal(["Idle", "Run", "New State"], StatesOf(folder));

        editor.History.Undo.Execute(null);
        Settle(gui, panels);
        Assert.Equal(["Walk", "Idle", "Run", "New State"], StatesOf(folder));
        Assert.Equal("Undo move Run", editor.History.UndoName);
    }

    /// <summary>
    /// A condition typed is checked by the world as it is typed: the fields it can go on with are
    /// suggested and Tab puts the first in, Enter gives it to the file, and a mistake is said under it.
    /// </summary>
    [Fact]
    public void AConditionIsTypedCheckedAndCompleted()
    {
        using var folder = new Folders();
        using World world = Painting();
        world.RegisterComponent<GateFields>([new ComponentFieldSpec("Want", 0, FieldKind.F32, 1), new ComponentFieldSpec("Shut", 4, FieldKind.Bool, 1)], "Gate");
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Animating(gui, folder, new Immediately(world));

        Click(gui, panels, AnimatorItem(panels, "state:2"));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("state-when"))));
        Type(gui, panels, "Gate.W");
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("suggestion:0"));
        Assert.Null(panels.PlaceOfInspectorItem("suggestion:1"));

        Press(gui, panels, Key.Tab);
        Type(gui, panels, " > 0.5");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        ControllerDocument written = ControllerDocument.Parse(File.ReadAllText(Path.Combine(folder.Root, "animators", "hero.controller")));
        Assert.Equal("Gate.Want > 0.5", written.Layers[0].States[2].When);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("state-when"))));
        Press(gui, panels, Key.End);
        Type(gui, panels, " &&");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Equal("Gate.Want > 0.5 &&", editor.Animator.Shown!.States[2].When);
        Assert.Equal("Something to compare is missing at the end", editor.Animator.MistakeOf("Gate.Want > 0.5 &&", out bool known)?.Message);
        Assert.True(known);
        Assert.NotNull(panels.PlaceOfInspectorItem("state-verdict"));
    }

    /// <summary>
    /// A condition's suggestions are lit with Up and Down and put in with Tab or Enter, or put in by a
    /// click on one; each keeps the box with the keyboard and the caret after what was put in, so what
    /// is typed next goes on from it, and Enter then gives the condition. The list is over the panel,
    /// so nothing under the box moves while it is shown.
    /// </summary>
    [Fact]
    public void AConditionsSuggestionsArePickedByArrowsEnterAndClicks()
    {
        using var folder = new Folders();
        using World world = Painting();
        world.RegisterComponent<GateFields>([new ComponentFieldSpec("Want", 0, FieldKind.F32, 1), new ComponentFieldSpec("Shut", 4, FieldKind.Bool, 1)], "Gate");
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Animating(gui, folder, new Immediately(world));
        string Written() => StateOnDisk(folder, 2).When;

        Click(gui, panels, AnimatorItem(panels, "state:2"));
        Settle(gui, panels);
        float plays = Assert.NotNull(panels.PlaceOfInspectorItem("plays")).Min.Y;
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("state-when"))));
        Type(gui, panels, "Gate.");
        Assert.NotNull(panels.PlaceOfInspectorItem("suggestion:1"));
        Assert.Equal(plays, Assert.NotNull(panels.PlaceOfInspectorItem("plays")).Min.Y);
        Assert.True(panels.PlaceOfInspectorItem("suggestion:1")!.Value.Min.Y > plays, "over the rows under the box");

        // Down lights the second, Shut, and Tab puts it in.
        Press(gui, panels, Key.ArrowDown);
        Press(gui, panels, Key.Tab);
        Type(gui, panels, " && Gate.");

        // Down twice comes round to the first, Want, and Enter puts it in rather than giving the condition.
        Press(gui, panels, Key.ArrowDown);
        Press(gui, panels, Key.ArrowDown);
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Equal(string.Empty, Written());
        Type(gui, panels, " > 1 || Gate.");

        // A click on one puts it in, and what is typed next goes on after it.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("suggestion:1"))));
        Settle(gui, panels);
        Type(gui, panels, " && !Gate.Shut");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Equal("Gate.Shut && Gate.Want > 1 || Gate.Shut && !Gate.Shut", Written());
        Assert.Equal("Undo Idle condition", editor.History.UndoName);
    }

    /// <summary>
    /// The Project panel's + menu makes an animator controller, one layer and no states, named to be
    /// typed over; one opened brings the Animator panel forward following it; and one picked says what
    /// it holds in the Inspector, with a button that opens it there too.
    /// </summary>
    [Fact]
    public void TheProjectPanelMakesAndOpensAnAnimatorController()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Animating(gui, folder);
        panels.Show(Panels.Project);
        Settle(gui, panels);

        editor.Project.NewController();
        Settle(gui, panels);
        string made = Path.Combine(folder.Root, AssetFiles.NewControllerName + ControllerFiles.Extension);
        Assert.True(File.Exists(made));
        Assert.Equal(["Base"], ControllerDocument.Parse(File.ReadAllText(made)).Layers.Select(layer => layer.Name));
        editor.Project.EndRename(true);

        editor.Project.OpenFolder(editor.Project.FolderAt("assets/animators")!);
        Settle(gui, panels);
        AssetEntryViewModel hero = editor.Project.Entries.Single(entry => entry.Path == "assets/animators/hero.controller");
        Assert.True(hero.IsController && hero.Usable);
        Assert.Equal("Open", hero.ActionName);
        Assert.Equal(ImGui.GetColorU32(Panels.ControllerColor), Panels.IconColorOf(hero, 0u));

        editor.Animator.FollowFile(AssetFiles.NewControllerName + ControllerFiles.Extension);
        editor.Project.Click(hero);
        Settle(gui, panels);
        Assert.Equal("animators/hero.controller", editor.Animator.Path);
        ControllerFileViewModel file = Assert.IsType<ControllerFileViewModel>(editor.Inspector.File);
        Assert.Equal("1 layer, 3 states", file.Summary);

        panels.Show(Panels.Project);
        editor.Animator.FollowFile(AssetFiles.NewControllerName + ControllerFiles.Extension);
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("open-animator"))));
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.Animator));
        Assert.Equal("animators/hero.controller", editor.Animator.Path);

        panels.Show(Panels.Project);
        editor.Animator.FollowFile(AssetFiles.NewControllerName + ControllerFiles.Extension);
        editor.Project.Activate(hero);
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.Animator));
        Assert.Equal("animators/hero.controller", editor.Animator.Path);
    }

    /// <summary>
    /// An Animator's Controller is a slot showing the controller it names; the entity picked, the
    /// Animator panel follows it and that controller.
    /// </summary>
    [Fact]
    public void AnAnimatorsControllerSlotIsFollowedByTheAnimatorPanel()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Animating(gui, folder);
        File.WriteAllText(Path.Combine(folder.Root, "animators", "other.controller"), ControllerFiles.New);
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        editor.Animator.FollowFile("animators/other.controller");

        AssetGuid hero = editor.Project.Database.IdOf("animators/hero.controller");
        var held = new PrefabRef(hero);
        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        var animator = new ComponentSnapshot(
            new ComponentId(9),
            "Animator",
            24,
            true,
            true,
            [new FieldSnapshot("speed", 0, FieldKind.F32, [1]), new FieldSnapshot("controller", 8, FieldKind.U64, [FieldValue.Whole(held.Low), FieldValue.Whole(held.High)])],
            Hints: [new FieldHint("controller") { Asset = FieldAsset.Controller }]);
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [animator], null, SelectedName: "Hero", Animator: new AnimatorSnapshot([], hero)));
        Settle(gui, panels);

        Assert.NotNull(panels.PlaceOfInspectorItem("controller-slot"));
        Assert.Equal((2UL, "Hero", "animators/hero.controller"), (editor.Animator.Entity, editor.Animator.EntityName, editor.Animator.Path));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("controller-slot:pick"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("controller-slot:animators/other.controller"));
    }

    /// <summary>
    /// + beside the layers adds one over the others and picks it, a layer's right-click moves it, and
    /// in the Inspector a layer above the first is given a weight, a blending and a mask: the door
    /// picked as the model its bones are ticked on, every bone ticked, and the hinge unticked with
    /// the panel under it.
    /// </summary>
    [Fact]
    public void LayersAreAddedMovedAndTheirMaskTickedInTheInspector()
    {
        using var folder = new Folders("models/");
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        Directory.CreateDirectory(Path.Combine(folder.Root, "animators"));
        File.WriteAllText(Path.Combine(folder.Root, "animators", "hero.controller"), HeroController);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor) { BottomShare = 0.6f };
        editor.Models.Finish();
        editor.Show();
        Settle(gui, panels);
        editor.Animator.FollowFile("animators/hero.controller");
        panels.Show(Panels.Animator);
        Settle(gui, panels);
        ControllerDocument OnDisk() => ControllerDocument.Parse(File.ReadAllText(Path.Combine(folder.Root, "animators", "hero.controller")));

        Click(gui, panels, AnimatorItem(panels, "add-layer"));
        Click(gui, panels, AnimatorItem(panels, "add-layer"));
        Settle(gui, panels);
        Assert.Equal(["Base", "New Layer", "New Layer 1"], OnDisk().Layers.Select(layer => layer.Name));
        Assert.IsType<ControllerLayerViewModel>(editor.Inspector.File);
        Assert.NotNull(panels.PlaceOfAnimatorItem("lets-go"));

        RightClick(gui, panels, AnimatorItem(panels, "layer:2"));
        Click(gui, panels, AnimatorItem(panels, "layer-left:2"));
        Settle(gui, panels);
        Assert.Equal(["Base", "New Layer 1", "New Layer"], OnDisk().Layers.Select(layer => layer.Name));
        Assert.Equal(1, editor.Animator.Layer);

        RightClick(gui, panels, AnimatorItem(panels, "layer:2"));
        Click(gui, panels, AnimatorItem(panels, "layer-delete:2"));
        Settle(gui, panels);
        Assert.Equal(["Base", "New Layer 1"], OnDisk().Layers.Select(layer => layer.Name));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("blending"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("blending:1"))));
        Settle(gui, panels);
        Assert.Equal(LayerBlending.Additive, OnDisk().Layers[1].Blending);
        Assert.Null(panels.PlaceOfInspectorItem("mask-model"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("blending"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("blending:0"))));
        Settle(gui, panels);

        (Vector2 Min, Vector2 Max) slider = Assert.NotNull(panels.PlaceOfInspectorItem("layer-weight"));
        float middle = (slider.Min.Y + slider.Max.Y) / 2f;
        DragTo(gui, panels, Center(slider), new Vector2(slider.Min.X + ((slider.Max.X - slider.Min.X) * 0.25f), middle));
        Assert.InRange(OnDisk().Layers[1].Weight, 0.15f, 0.35f);
        Assert.Equal("Undo layer weight", editor.History.UndoName);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("mask-model:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("mask-model:models/door.gltf"))));
        Settle(gui, panels);
        BoneMask mask = Assert.IsType<BoneMask>(OnDisk().Layers[1].Mask);
        Assert.Equal("models/door.gltf", mask.From);
        Assert.Equal(["Door", "Frame", "Hinge", "Panel"], mask.Bones);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("bone:2"))));
        Settle(gui, panels);
        Assert.Equal(["Door", "Frame"], OnDisk().Layers[1].Mask!.Bones);
        Assert.NotNull(panels.PlaceOfInspectorItem("mask-count"));
        Assert.Equal("Undo untick Hinge", editor.History.UndoName);
    }

    private static ControllerState StateOnDisk(Folders folder, int index) =>
        ControllerDocument.Parse(File.ReadAllText(Path.Combine(folder.Root, "animators", "hero.controller"))).Layers[0].States[index];

    /// <summary>
    /// A state made to play a blend space from Plays, its clip its first point; a point added one on;
    /// the field it is placed along typed and completed with Tab, only numbers suggested; a point
    /// dragged in its picture, as one change undone; and before the game plays, a drag elsewhere in
    /// the picture shows the mix there.
    /// </summary>
    [Fact]
    public void ABlendSpaceIsMadePlacedAndDraggedInTheInspector()
    {
        using var folder = new Folders();
        using World world = Painting();
        world.RegisterComponent<GateFields>([new ComponentFieldSpec("Want", 0, FieldKind.F32, 1), new ComponentFieldSpec("Shut", 4, FieldKind.Bool, 1)], "Gate");
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Animating(gui, folder, new Immediately(world));

        Click(gui, panels, AnimatorItem(panels, "state:0"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("plays"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("plays:1"))));
        Settle(gui, panels);
        BlendSpace blend = Assert.IsType<BlendSpace>(StateOnDisk(folder, 0).Blend);
        Assert.Equal(("models/hero.glb#Run", 0f), (Assert.Single(blend.Points).Clip, blend.Points[0].X));
        Assert.Null(panels.PlaceOfInspectorItem("clip-slot"));
        Assert.NotNull(panels.PlaceOfInspectorItem("point-clip:0"));
        Assert.NotNull(panels.PlaceOfInspectorItem("along-why:0"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("add-point"))));
        Settle(gui, panels);
        Assert.Equal([0f, 1f], StateOnDisk(folder, 0).Blend!.Points.Select(point => point.X));

        // Its field, typed: only the number is suggested, and a click puts it in.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("along:0"))));
        Type(gui, panels, "Gate.");
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("along-suggestion:0"));
        Assert.Null(panels.PlaceOfInspectorItem("along-suggestion:1"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("along-suggestion:0"))));
        Settle(gui, panels);
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Equal(["Gate.Want"], StateOnDisk(folder, 0).Blend!.Along);
        Assert.Null(panels.PlaceOfInspectorItem("along-why:0"));

        // Before the game plays, a drag in the picture shows the mix there.
        (Vector2 Min, Vector2 Max) picture = Assert.NotNull(panels.PlaceOfInspectorItem("blend-picture"));
        Vector2 first = Center(Assert.NotNull(panels.PlaceOfInspectorItem("blend-point:0")));
        Vector2 second = Center(Assert.NotNull(panels.PlaceOfInspectorItem("blend-point:1")));
        Assert.True(first.X < second.X && first.Y == second.Y, "along a line");
        Vector2 between = new((first.X * 0.25f) + (second.X * 0.75f), picture.Max.Y - 3f);
        DragTo(gui, panels, new Vector2(picture.Min.X + 3f, between.Y), between);
        Assert.Equal(2, panels.BlendSharesDrawn.Count);
        Assert.InRange(panels.BlendSharesDrawn[0], 0.19f, 0.31f); // A quarter of the way, to the pixel.
        Assert.InRange(panels.BlendSharesDrawn[1], 0.69f, 0.81f);
        Assert.Equal([0f, 1f], StateOnDisk(folder, 0).Blend!.Points.Select(point => point.X));

        // A point dragged moves as one change, and is undone.
        DragTo(gui, panels, second, second + new Vector2(second.X - first.X, 0f));
        float moved = StateOnDisk(folder, 0).Blend!.Points[1].X;
        Assert.InRange(moved, 1.8f, 2.2f);
        Assert.Equal(MathF.Round(moved, 2), moved);
        Assert.Equal("Undo Run move point", editor.History.UndoName);
        editor.History.Undo.Execute(null);
        Settle(gui, panels);
        Assert.Equal(1f, StateOnDisk(folder, 0).Blend!.Points[1].X);
    }

    /// <summary>A number of the Inspector dragged keeps going as it is dragged, and is given once let go of, as one change.</summary>
    [Fact]
    public void ANumberDraggedInTheInspectorIsGivenOnceLetGoOf()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Animating(gui, folder);

        Click(gui, panels, AnimatorItem(panels, "state:0"));
        Settle(gui, panels);
        Vector2 speed = Center(Assert.NotNull(panels.PlaceOfInspectorItem("speed")));
        DragTo(gui, panels, speed, speed + new Vector2(100f, 0f));
        Assert.InRange(StateOnDisk(folder, 0).Speed, 1.8f, 2.05f);
        Assert.Equal("Undo Run speed", editor.History.UndoName);
    }
}
