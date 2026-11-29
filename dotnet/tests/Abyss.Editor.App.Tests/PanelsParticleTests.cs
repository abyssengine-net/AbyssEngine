using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Particle Emitter's Inspector, drawn: a number's kind chosen from its arrow, a curve opened in its
/// editor, and a module put on by its box, each written to the emitter in the world.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// Start Size's arrow makes it a curve, which a click opens in its editor; Size over Lifetime's box
    /// puts the module on, as it starts, shrinking; each is the emitter's in the world.
    /// </summary>
    [Fact]
    public void AnEmittersNumbersAndModulesAreEditedInTheInspector()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        ulong emitter = Assert.Single(SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [ { "name": "Sparks", "transform": {}, "components": { "ParticleEmitter": {} } } ]
            }
            """), scene, AssetDatabase.Empty, PrefabSource.None).Entities);
        var editor = new EditorViewModel(new Immediately(world));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        editor.Select(emitter);
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.kind"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.kind.Curve"))));
        Shown(editor, gui, panels);
        Assert.StartsWith("{\"Curve\"", ChoiceOf(world, emitter, "start_size"), StringComparison.Ordinal);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.curve"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.editor"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.shape.Fall"))));
        Shown(editor, gui, panels);
        Assert.Contains("\"value\":0", ChoiceOf(world, emitter, "start_size"), StringComparison.Ordinal);

        // Main folded, so the modules are on the screen.
        Click(gui, panels, new System.Numerics.Vector2(4f, 4f));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("group:Main"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("module:size_over_lifetime.on"))));
        Shown(editor, gui, panels);
        Assert.StartsWith("{\"Curve\"", ChoiceOf(world, emitter, "size_over_lifetime"), StringComparison.Ordinal);
        Assert.NotNull(panels.PlaceOfInspectorItem("particle:size_over_lifetime.kind"));
    }

    /// <summary>
    /// A curve's or a gradient's editor opens under its row where it fits on the screen, above it near
    /// the screen's bottom, and in from the screen's right; never past an edge.
    /// </summary>
    [Fact]
    public void AParticleEditorOpensOnTheScreen()
    {
        var corner = new System.Numerics.Vector2(0f, 0f);
        var room = new System.Numerics.Vector2(1000f, 700f);
        var size = new System.Numerics.Vector2(340f, 300f);

        Assert.Equal(new System.Numerics.Vector2(100f, 222f), Panels.OnScreen(new(100f, 200f), new(400f, 220f), size, corner, room));
        Assert.Equal(new System.Numerics.Vector2(100f, 298f), Panels.OnScreen(new(100f, 600f), new(400f, 620f), size, corner, room));
        Assert.Equal(new System.Numerics.Vector2(652f, 222f), Panels.OnScreen(new(900f, 200f), new(990f, 220f), size, corner, room));
        System.Numerics.Vector2 tall = Panels.OnScreen(new(100f, 100f), new(400f, 120f), new(340f, 650f), corner, room);
        Assert.Equal(8f, tall.Y);
    }

    /// <summary>
    /// The curve editor's grid fits a curve from its lowest to its highest; a flat one from nought to
    /// it, below or above; none, or a flat nought, from nought to one. Its lines across are a round
    /// number apart, about a quarter of it.
    /// </summary>
    [Fact]
    public void TheGridFitsTheCurveAndItsLinesAreRound()
    {
        Assert.Equal((0.2f, 0.6f), Panels.Fitted([new(0f, 0.2f), new(1f, 0.6f)], []));
        Assert.Equal((0f, 5f), Panels.Fitted([new(0f, 5f), new(1f, 5f)], []));
        Assert.Equal((-2f, 0f), Panels.Fitted([new(0f, -2f), new(1f, -2f)], []));
        Assert.Equal((0f, 1f), Panels.Fitted([new(0f, 0f), new(1f, 0f)], []));
        Assert.Equal((0f, 1f), Panels.Fitted([], []));
        Assert.Equal((1f, 3f), Panels.Fitted([new(0f, 1f), new(1f, 1f)], [new(0f, 3f), new(1f, 3f)]));

        Assert.Equal(0.2f, Panels.CurveStep(1f), 5);
        Assert.Equal(2f, Panels.CurveStep(6f), 5);
        Assert.Equal(1f, Panels.CurveStep(4f), 5);
        Assert.Equal(5f, Panels.CurveStep(20f), 5);
        Assert.Equal(10f, Panels.CurveStep(32f), 5);
    }

    /// <summary>
    /// A key's handle dragged takes the slope to where it is and the weight of how far it is toward the
    /// key that side; the other handle tilts with it, unless the key is Broken.
    /// </summary>
    [Fact]
    public void AKeysHandleDraggedTiltsItsSlopeAndWeight()
    {
        ParticleKey[] keys = [new(0f, 0f), new(1f, 1f)];
        ParticleKey tilted = Panels.Tilted(keys, 0, outSide: true, (0.5f, 1f))[0];
        Assert.Equal((ParticleKeyMode.Free, 2f, 2f, 0.5f), (tilted.Mode, tilted.OutSlope, tilted.InSlope, tilted.OutWeight));

        // Dragged behind the key it is held a hundredth of the way on, as steep as that makes it.
        ParticleKey behind = Panels.Tilted(keys, 0, outSide: true, (-0.5f, 1f))[0];
        Assert.Equal(100f, behind.OutSlope, 2);
        Assert.Equal(0.01f, behind.OutWeight, 4);

        ParticleKey[] broken = [new(0f, 0f), new(0.5f, 1f) { InSlope = -1f, OutSlope = 1f, Mode = ParticleKeyMode.Broken }, new(1f, 0f)];
        ParticleKey into = Panels.Tilted(broken, 1, outSide: false, (0.25f, 0f))[1];
        Assert.Equal((ParticleKeyMode.Broken, 4f, 1f, 0.5f), (into.Mode, into.InSlope, into.OutSlope, into.InWeight));
    }

    /// <summary>
    /// In the curve editor a key picked shows its handles, one dragged up tilts the curve as it leaves the
    /// key, and a right click on a key makes it Broken from its menu; in the gradient editor a click on a
    /// mark opens its color in the Inspector's picker.
    /// </summary>
    [Fact]
    public void ACurvesHandlesAndAGradientsMarksAreUsedInTheirEditors()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        ulong emitter = Assert.Single(SceneFile.Apply(world, SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [ { "name": "Sparks", "transform": {}, "components": { "ParticleEmitter": {
                "start_size": { "Curve": { "keys": [ { "time": 0.0, "value": 0.0 }, { "time": 1.0, "value": 1.0 } ] } },
                "start_color": { "Gradient": { "keys": [
                  { "time": 0.0, "color": { "Srgba": { "red": 1.0, "green": 1.0, "blue": 1.0, "alpha": 1.0 } } },
                  { "time": 1.0, "color": { "Srgba": { "red": 0.0, "green": 0.0, "blue": 0.0, "alpha": 1.0 } } } ] } }
              } } } ]
            }
            """), scene, AssetDatabase.Empty, PrefabSource.None).Entities);
        var editor = new EditorViewModel(new Immediately(world));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        editor.Select(emitter);
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Contains("\"value\":1", ChoiceOf(world, emitter, "start_size"), StringComparison.Ordinal);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.curve"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.key0"))));
        System.Numerics.Vector2 handle = Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.handle.out")));
        DragTo(gui, panels, handle, handle with { Y = handle.Y - 40f });
        Shown(editor, gui, panels);
        System.Text.Json.Nodes.JsonNode first = System.Text.Json.Nodes.JsonNode.Parse(ChoiceOf(world, emitter, "start_size"))!["Curve"]!["keys"]![0]!;
        Assert.Equal("Free", first["mode"]!.GetValue<string>());
        Assert.True(first["out_slope"]!.GetValue<double>() > 0.5, first.ToJsonString());

        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.key1"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.key.Broken"))));
        Shown(editor, gui, panels);
        Assert.Contains("\"mode\":\"Broken\"", ChoiceOf(world, emitter, "start_size"), StringComparison.Ordinal);

        Click(gui, panels, new System.Numerics.Vector2(4f, 4f));
        Click(gui, panels, new System.Numerics.Vector2(4f, 4f));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_color.gradient"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_color.mark0.1"))));
        Assert.NotNull(panels.Picking);
        Assert.Equal("key0:1", panels.Picking!.Color.Name);
    }

    /// <summary>
    /// A key picked leaves the curve editor where it was and as big as it was - its line for the key
    /// picked there before, with nothing in it - and a click on a key moves it nowhere: a press is a
    /// pick, and only a drag of a few pixels moves it, with the pointer and not to it.
    /// </summary>
    [Fact]
    public void AKeyPickedMovesNothingUntilItIsDragged()
    {
        using var open = new CurveOpen(Rise);
        Panels panels = open.Panels;
        (System.Numerics.Vector2, System.Numerics.Vector2) grid = Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.editor"));
        (System.Numerics.Vector2, System.Numerics.Vector2) line = Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.time"));
        string before = open.Curve;

        // Each line's fields clear of each other, within the grid's width.
        (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) Place(string item) => Assert.NotNull(panels.PlaceOfInspectorItem($"particle:start_size.{item}"));
        Assert.True(Place("top").Max.X < Place("fit").Min.X);
        Assert.True(Place("bottom").Max.X < Place("shape.Flat").Min.X);
        Assert.True(Place("time").Max.X < Place("value").Min.X && Place("value").Max.X < Place("mode").Min.X && Place("mode").Max.X < Place("delete").Min.X);
        Assert.True(Place("delete").Max.X <= Place("shape.Hump").Max.X + 0.5f && Place("shape.Hump").Max.X <= Place("fit").Max.X + 0.5f);
        Assert.True(Place("top").Max.Y < grid.Item1.Y && grid.Item2.Y < Place("bottom").Min.Y && Place("bottom").Max.Y < Place("time").Min.Y);

        System.Numerics.Vector2 key = Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.key1")));
        Click(open.Gui, panels, key);
        Assert.Equal(grid, panels.PlaceOfInspectorItem("particle:start_size.editor"));
        Assert.Equal(line, panels.PlaceOfInspectorItem("particle:start_size.time"));
        Assert.Equal(before, open.Curve);
        Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_size.handle.in"));

        // Pressed a pixel or two off and let go a pixel or two on: still where it was.
        open.Drag(key + new System.Numerics.Vector2(1f, 2f), key + new System.Numerics.Vector2(2f, 4f));
        Assert.Equal(before, open.Curve);

        // Dragged down from a little off its middle: down by as much, at the same time.
        open.Drag(key + new System.Numerics.Vector2(-3f, 0f), key + new System.Numerics.Vector2(-3f, 40f));
        ParticleKey moved = open.Keys[1];
        Assert.Equal(1f, moved.Time);
        Assert.InRange(moved.Value, 0.6f, 0.9f);
    }

    /// <summary>
    /// A key dragged above the grid's top and held there stops at the top, however many frames it is
    /// held: the grid keeps its heights while the editor is open, so the pointer held still means what
    /// it did.
    /// </summary>
    [Fact]
    public void AKeyDraggedPastTheGridsTopStopsAtIt()
    {
        using var open = new CurveOpen(Rise);
        System.Numerics.Vector2 key = Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.key0")));
        (System.Numerics.Vector2 top, _) = Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.editor"));
        open.Drag(key, key with { Y = top.Y - 60f }, held: 120);
        Assert.Equal(1f, open.Keys[0].Value);
        Assert.Equal(1f, open.Keys[1].Value);
    }

    /// <summary>
    /// The grid's top and bottom typed take the curve with them: a rise from nought to one made to go
    /// from 4.2 to 10.2 rises from 4.2 to 10.2, as it was on the grid; a bottom put above the top moves
    /// the grid there, as tall as it was. Fit puts the grid round the curve, which stays as it is; a
    /// shape is made between the grid's bottom and top.
    /// </summary>
    [Fact]
    public void TheGridsTopAndBottomTypedTakeTheCurveWithThem()
    {
        using var open = new CurveOpen(Rise);
        open.TypeInto("particle:start_size.top", "10.2");
        open.TypeInto("particle:start_size.bottom", "4.2");
        Assert.Equal([4.2f, 10.2f], open.Keys.Select(key => MathF.Round(key.Value, 3)));

        open.TypeInto("particle:start_size.bottom", "30");
        Assert.Equal([30f, 36f], open.Keys.Select(key => MathF.Round(key.Value, 3)));

        string before = open.Curve;
        Click(open.Gui, open.Panels, Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.fit"))));
        Assert.Equal(before, open.Curve);
        Click(open.Gui, open.Panels, Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.shape.Fall"))));
        Assert.Equal([36f, 30f], open.Keys.Select(key => MathF.Round(key.Value, 3)));

        // A top put under the bottom moves the grid there, as tall as it was.
        open.TypeInto("particle:start_size.top", "20");
        Assert.Equal([20f, 14f], open.Keys.Select(key => MathF.Round(key.Value, 3)));

        // A key's value typed past the top makes the grid taller to hold it, so it is dragged from there.
        Click(open.Gui, open.Panels, Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.key0"))));
        open.TypeInto("particle:start_size.value", "25");
        Assert.Equal(25f, open.Keys[0].Value, 3);
        System.Numerics.Vector2 key = Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.key0")));
        open.Drag(key, key + new System.Numerics.Vector2(0f, 20f));
        Assert.InRange(open.Keys[0].Value, 23f, 24.5f);
    }

    /// <summary>A key dragged with Ctrl held keeps to twentieths along and to half the grid's lines up.</summary>
    [Fact]
    public void AKeyDraggedWithCtrlKeepsToTheGrid()
    {
        using var open = new CurveOpen(Rise);
        (System.Numerics.Vector2 min, System.Numerics.Vector2 max) = Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.editor"));
        System.Numerics.Vector2 key = Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.key0")));
        System.Numerics.Vector2 to = new(min.X + ((max.X - min.X) * 0.33f), min.Y + ((max.Y - min.Y) * 0.47f));
        open.Drag(key, to, held: 1, GuiInputProbe.Shortcut);
        ParticleKey moved = open.Keys[0];
        Assert.Equal(0.35f, moved.Time, 4);
        Assert.Equal(0.5f, moved.Value, 4);
    }

    /// <summary>
    /// Keys are added by a double click and by Add Key on the grid's menu, and deleted by the trash on
    /// the key's line and by Delete; the key's mode is chosen on its line.
    /// </summary>
    [Fact]
    public void KeysAreAddedDeletedAndMadeFromTheGridAndTheKeysLine()
    {
        using var open = new CurveOpen(Rise);
        (System.Numerics.Vector2 min, System.Numerics.Vector2 max) = Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.editor"));
        System.Numerics.Vector2 upper = new(min.X + ((max.X - min.X) * 0.25f), min.Y + ((max.Y - min.Y) * 0.25f));
        open.DoubleClick(upper);
        Assert.Equal(3, open.Keys.Count);
        Assert.InRange(open.Keys[1].Value, 0.7f, 0.8f);

        RightClick(open.Gui, open.Panels, new System.Numerics.Vector2(min.X + ((max.X - min.X) * 0.75f), max.Y - 2f));
        Click(open.Gui, open.Panels, Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.grid.Add"))));
        Assert.Equal(4, open.Keys.Count);
        Assert.Equal(0.75f, open.Keys[2].Time, 2);

        Click(open.Gui, open.Panels, Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.mode"))));
        Click(open.Gui, open.Panels, Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.mode.Broken"))));
        Assert.Equal(ParticleKeyMode.Broken, open.Keys[2].Mode);

        Click(open.Gui, open.Panels, Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.delete"))));
        Assert.Equal(3, open.Keys.Count);

        Click(open.Gui, open.Panels, Center(Assert.NotNull(open.Panels.PlaceOfInspectorItem("particle:start_size.key1"))));
        Press(open.Gui, open.Panels, Key.Delete);
        Assert.Equal([0f, 1f], open.Keys.Select(key => key.Time));
    }

    /// <summary>
    /// The gradient editor keeps its size as a mark is picked: the line for the key picked is there
    /// before, with nothing in it, and the gradient stays where it was.
    /// </summary>
    [Fact]
    public void AGradientsMarkPickedLeavesTheEditorWhereItIs()
    {
        using var open = new CurveOpen(
            """{ "Constant": 1.0 }""",
            """
            { "Gradient": { "keys": [
              { "time": 0.0, "color": { "Srgba": { "red": 1.0, "green": 1.0, "blue": 1.0, "alpha": 1.0 } } },
              { "time": 1.0, "color": { "Srgba": { "red": 0.0, "green": 0.0, "blue": 0.0, "alpha": 1.0 } } } ] } }
            """);
        Panels panels = open.Panels;
        (System.Numerics.Vector2, System.Numerics.Vector2) bar = Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_color.bar0"));
        (System.Numerics.Vector2, System.Numerics.Vector2) line = Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_color.time"));
        Click(open.Gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_color.mark0.1"))));
        Assert.NotNull(panels.Picking);
        Assert.Equal(bar, panels.PlaceOfInspectorItem("particle:start_color.bar0"));
        Assert.Equal(line, panels.PlaceOfInspectorItem("particle:start_color.time"));

        // The trash on the key's line deletes it: the first click lets go of the picker, the next is the trash's.
        System.Numerics.Vector2 trash = Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle:start_color.delete")));
        Click(open.Gui, panels, trash);
        Click(open.Gui, panels, trash);
        System.Text.Json.Nodes.JsonNode gradient = System.Text.Json.Nodes.JsonNode.Parse(ChoiceOf(open.World, open.Emitter, "start_color"))!["Gradient"]!;
        Assert.Single(gradient["keys"]!.AsArray());
    }

    /// <summary>
    /// The Sub Emitters list names each of the emitter's by what fires it, and a click on one picks
    /// it; Add Sub Emitter's Death asks for one under the emitter, fired at deaths.
    /// </summary>
    [Fact]
    public void TheSubEmittersListPicksOneAndAddAsksForOne()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        ulong[] made = [.. SceneFile.Apply(world, SceneJson.Parse(
            "{ \"abyssScene\": 1, \"assets\": [], \"entities\": ["
            + "{ \"name\": \"Rocket\", \"transform\": {}, \"components\": { \"ParticleEmitter\": {} } },"
            + "{ \"name\": \"Sparks\", \"parent\": 0, \"transform\": {}, \"components\": { \"ParticleEmitter\": { \"sub_emitter\": " + ParticleModuleRow.StartingSubEmitter + " } } } ] }"),
            scene, AssetDatabase.Empty, PrefabSource.None).Entities];
        var editor = new EditorViewModel(new Immediately(world));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        void Rocket()
        {
            editor.Select(made[0]);
            Shown(editor, gui, panels);
            Shown(editor, gui, panels);
        }

        Shown(editor, gui, panels);
        Rocket();
        foreach (string group in new[] { "Main", "Emission", "Shape" })
        {
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"group:{group}"))));
        }

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"sub:{made[1]}"))));
        Shown(editor, gui, panels);
        Assert.Equal(made[1], editor.Hierarchy.SelectedId);

        Rocket();
        var asking = new List<CreateChange>();
        editor.Hierarchy.Edits.Changed += change => asking.Add(Assert.IsType<CreateChange>(change));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("sub:add"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("sub:add:Death"))));
        CreateChange asked = Assert.Single(asking);
        Assert.Equal(("Sub Emitter", new Placement(made[0], 0)), (asked.What.Name, asked.To));
        SceneComponent emitter = Assert.Single(asked.What.Written("Sub Emitter", atTop: false).Components, component => component.Name == ParticleEmitterEditor.Component);
        Assert.Contains("\"trigger\":\"Death\"", emitter.Fields.Single(field => field.Name == "sub_emitter").Choice, StringComparison.Ordinal);
    }

    /// <summary>
    /// With Trails on, the Renderer's Trail Texture and Trail Material slots each offer Same as
    /// Particles in their lists, and a click on it has the trails drawn with the particles' own.
    /// </summary>
    [Fact]
    public void TheTrailSlotsOfferTheParticlesOwn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        ulong[] made = [.. SceneFile.Apply(world, SceneJson.Parse(
            "{ \"abyssScene\": 1, \"assets\": [], \"entities\": ["
            + "{ \"name\": \"Comet\", \"transform\": {}, \"components\": { \"ParticleEmitter\": { \"trails\": " + ParticleModuleRow.StartingTrails + " } } } ] }"),
            scene, AssetDatabase.Empty, PrefabSource.None).Entities];
        var editor = new EditorViewModel(new Immediately(world));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        editor.Select(made[0]);
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);

        // Everything above the Renderer folded, and the Inspector rolled down to it.
        foreach (string group in new[] { "Main", "Emission", "Shape", "Sub Emitters", "Trails" })
        {
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"group:{group}"))));
        }

        System.Numerics.Vector2 over = Center(Assert.NotNull(panels.PlaceOfInspectorItem("group:Renderer")));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(over.X, over.Y), -10f), []);
        Frame(gui, panels, GuiInputProbe.At(over.X, over.Y), []);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"{ParticleEmitterEditor.TrailTexture}-slot:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"{ParticleEmitterEditor.TrailTexture}-slot:{ParticleEmitterEditor.SameAsParticles}"))));
        Shown(editor, gui, panels);
        Assert.Equal("""{"same":true}""", ChoiceOf(world, made[0], ParticleEmitterEditor.TrailTexture));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("trail-material-slot:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"trail-material-slot:{ParticleEmitterEditor.SameAsParticles}"))));
        Shown(editor, gui, panels);
        Assert.Equal("""{"same":true}""", ChoiceOf(world, made[0], ParticleEmitterEditor.TrailMaterial));
    }

    /// <summary>
    /// The Renderer shows what an emitter's mode and flatness use: Speed Scale and Length Scale while it
    /// is stretched, its sorting while it is flat, a Material slot in 3D, and none of those on a plain
    /// one but the material; its texture is a slot one of the engine's shapes is picked into; Texture
    /// Sheet Animation's Row shows while it goes through a single row, and its Frame over Time while
    /// its time is the lifetime.
    /// </summary>
    [Fact]
    public void TheRendererAndTheSheetShowWhatTheyUse()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        string sheet = ParticleModuleRow.StartingSheet.Replace("WholeSheet", "SingleRow", StringComparison.Ordinal);
        ulong[] made = [.. SceneFile.Apply(world, SceneJson.Parse(
            "{ \"abyssScene\": 1, \"assets\": [], \"entities\": ["
            + "{ \"name\": \"Plain\", \"transform\": {}, \"components\": { \"ParticleEmitter\": {} } },"
            + "{ \"name\": \"Streaks\", \"transform\": {}, \"components\": { \"ParticleEmitter\": { \"render_mode\": \"Stretched\", \"flat\": 1, \"texture_sheet\": " + sheet + " } } } ] }"),
            scene, AssetDatabase.Empty, PrefabSource.None).Entities];
        var editor = new EditorViewModel(new Immediately(world));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        editor.Select(made[0]);
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);

        // Main, Emission and Shape folded, so the Renderer is on the screen.
        foreach (string group in new[] { "Main", "Emission", "Shape" })
        {
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"group:{group}"))));
        }

        Assert.Null(panels.PlaceOfInspectorItem("shown:speed_scale"));
        Assert.Null(panels.PlaceOfInspectorItem("shown:sorting_layer"));
        Assert.NotNull(panels.PlaceOfInspectorItem("texture-slot"));
        Assert.NotNull(panels.PlaceOfInspectorItem("particle-material-slot"));

        editor.Select(made[1]);
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        foreach (string shown in new[] { "speed_scale", "length_scale", "sorting_layer", "order_in_layer", "texture_sheet.row", "texture_sheet.frame_over_time" })
        {
            Assert.NotNull(panels.PlaceOfInspectorItem($"shown:{shown}"));
        }

        Assert.Null(panels.PlaceOfInspectorItem("particle-material-slot"));
        Assert.Null(panels.PlaceOfInspectorItem("shown:texture_sheet.fps"));

        Assert.NotNull(panels.PlaceOfInspectorItem("particle:texture_sheet.tiles_x"));

        // The sheet folded and the Inspector rolled down, so the texture's slot is clear of the panel's foot.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("group:Texture Sheet Animation"))));
        System.Numerics.Vector2 over = Center(Assert.NotNull(panels.PlaceOfInspectorItem("group:Renderer")));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(over.X, over.Y), -5f), []);
        Frame(gui, panels, GuiInputProbe.At(over.X, over.Y), []);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("texture-slot:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("texture-slot:Circle"))));
        Shown(editor, gui, panels);
        Assert.Equal("""{"shape":"Circle"}""", ChoiceOf(world, made[1], ParticleEmitterEditor.Texture));
    }

    /// <summary>
    /// An emitter picked while the game is edited plays in the Scene panel, its overlay over the
    /// view's corner saying how many are out; a click on its buttons pauses and stops it, and picks
    /// nothing in the scene under it.
    /// </summary>
    [Fact]
    public void ThePickedEmitterPlaysUnderTheSceneOverlay()
    {
        using World world = Painting();
        world.GameMode = GameMode.Editing;
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        ulong sparks = Assert.Single(SceneFile.Apply(world, SceneJson.Parse(
            "{ \"abyssScene\": 1, \"assets\": [], \"entities\": ["
            + "{ \"name\": \"Sparks\", \"transform\": {}, \"components\": { \"ParticleEmitter\": { \"rate_over_time\": { \"Constant\": 100.0 } } } } ] }"),
            scene, AssetDatabase.Empty, PrefabSource.None).Entities);
        var editor = new EditorViewModel(new Immediately(world));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        Assert.Null(panels.PlaceOfSceneItem("particles"));

        editor.Select(sparks);
        void Played(int frames)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                world.RunBevyFrame();
                world.Tick();
                Thread.Sleep(15);
                Shown(editor, gui, panels);
            }
        }

        Played(4);
        Assert.NotNull(panels.PlaceOfSceneItem("particles"));
        Assert.True(editor.Particles.State is { Emitters: 1, Count: > 0 }, $"{editor.Particles.State}");

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSceneItem("particles:play"))));
        Assert.True(editor.Particles.Paused);
        Assert.Equal([sparks], editor.Hierarchy.PickedIds);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSceneItem("particles:stop"))));
        Played(3);
        Assert.Equal(0, editor.Particles.State.Count);
        Assert.Equal([sparks], editor.Hierarchy.PickedIds);
    }

    /// <summary>
    /// An emitter drawn as a mesh: 3D Start Size's box gives its size its axes apart, Z among them,
    /// and 3D Start Rotation's is there; the Renderer's Mesh slot picks one of the built-in meshes.
    /// </summary>
    [Fact]
    public void AMeshEmittersAxesAndMeshAreSetInTheInspector()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        ulong emitter = Assert.Single(SceneFile.Apply(world, SceneJson.Parse(
            "{ \"abyssScene\": 1, \"assets\": [], \"entities\": ["
            + "{ \"name\": \"Debris\", \"transform\": {}, \"components\": { \"ParticleEmitter\": { \"render_mode\": \"Mesh\" } } } ] }"),
            scene, AssetDatabase.Empty, PrefabSource.None).Entities);
        var editor = new EditorViewModel(new Immediately(world));
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Shown(editor, gui, panels);
        editor.Select(emitter);
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);

        Assert.NotNull(panels.PlaceOfInspectorItem("axes:start_rotation_3d"));
        Assert.Null(panels.PlaceOfInspectorItem("shown:start_size_3d.z"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("axes:start_size_3d"))));
        Shown(editor, gui, panels);
        Shown(editor, gui, panels);
        Assert.Equal("""{"y":{"Constant":1.0},"z":{"Constant":1.0}}""", ChoiceOf(world, emitter, "start_size_3d"));
        Assert.NotNull(panels.PlaceOfInspectorItem("shown:start_size_3d.z"));

        // Main, Emission and Shape folded and the Inspector rolled down, so the Renderer is on the screen.
        foreach (string group in new[] { "Main", "Emission", "Shape" })
        {
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"group:{group}"))));
        }

        System.Numerics.Vector2 over = Center(Assert.NotNull(panels.PlaceOfInspectorItem("group:Renderer")));
        Frame(gui, panels, GuiInputProbe.Scrolled(GuiInputProbe.At(over.X, over.Y), -5f), []);
        Frame(gui, panels, GuiInputProbe.At(over.X, over.Y), []);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle-mesh-slot:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("particle-mesh-slot:Cube"))));
        Shown(editor, gui, panels);
        Assert.Equal("""{"shape":"Cube"}""", ChoiceOf(world, emitter, ParticleEmitterEditor.Mesh));
    }

    /// <summary>A rise from nought to one, its keys Auto.</summary>
    private const string Rise = """{ "Curve": { "keys": [ { "time": 0.0, "value": 0.0 }, { "time": 1.0, "value": 1.0 } ] } }""";

    /// <summary>
    /// An emitter whose start size is <c>size</c> picked in the Inspector, and the start size's curve
    /// editor open; or, given its start color, the start color's gradient editor.
    /// </summary>
    private sealed class CurveOpen : IDisposable
    {
        public CurveOpen(string size, string? color = null)
        {
            World = Painting();
            Gui = Start(World);
            SceneId scene = World.CreateScene();
            string colored = color is null ? string.Empty : ", \"start_color\": " + color;
            Emitter = Assert.Single(SceneFile.Apply(World, SceneJson.Parse(
                "{ \"abyssScene\": 1, \"assets\": [], \"entities\": [ { \"name\": \"Sparks\", \"transform\": {}, \"components\": { \"ParticleEmitter\": { \"start_size\": "
                + size + colored + " } } } ] }"), scene, AssetDatabase.Empty, PrefabSource.None).Entities);
            Editor = new EditorViewModel(new Immediately(World));
            Panels = new Panels(Editor) { Overlay = new WorldOverlay(World) };
            Shown(Editor, Gui, Panels);
            Editor.Select(Emitter);
            Shown(Editor, Gui, Panels);
            Shown(Editor, Gui, Panels);
            Click(Gui, Panels, Center(Assert.NotNull(Panels.PlaceOfInspectorItem(color is null ? "particle:start_size.curve" : "particle:start_color.gradient"))));
        }

        public World World { get; }

        public GuiRuntime Gui { get; }

        public EditorViewModel Editor { get; }

        public Panels Panels { get; }

        public ulong Emitter { get; }

        /// <summary>The start size as the engine holds it.</summary>
        public string Curve => ChoiceOf(World, Emitter, "start_size");

        /// <summary>The start size's curve's keys.</summary>
        public IReadOnlyList<ParticleKey> Keys => ParticleNumberRow.KeysOf(System.Text.Json.Nodes.JsonNode.Parse(Curve)!["Curve"]);

        /// <summary>Pressed at <paramref name="from"/>, dragged to <paramref name="to"/>, held there <paramref name="held"/> frames, and let go.</summary>
        public void Drag(System.Numerics.Vector2 from, System.Numerics.Vector2 to, int held = 1, params Key[] keys)
        {
            InputState At(System.Numerics.Vector2 at, MouseButtons down, MouseButtons pressed, MouseButtons released) =>
                GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y, down, pressed, released), keys);

            for (int frame = 0; frame < 30; frame++)
            {
                Frame(Gui, Panels, At(from, MouseButtons.None, MouseButtons.None, MouseButtons.None), frame == 0 ? [.. keys.Select(key => new KeyEvent(key, true))] : []);
            }

            Frame(Gui, Panels, At(from, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), []);
            for (int step = 1; step <= 10; step++)
            {
                Frame(Gui, Panels, At(System.Numerics.Vector2.Lerp(from, to, step / 10f), MouseButtons.Left, MouseButtons.None, MouseButtons.None), []);
            }

            for (int frame = 1; frame < held; frame++)
            {
                Frame(Gui, Panels, At(to, MouseButtons.Left, MouseButtons.None, MouseButtons.None), []);
            }

            Frame(Gui, Panels, At(to, MouseButtons.None, MouseButtons.None, MouseButtons.Left), [.. keys.Select(key => new KeyEvent(key, false))]);
            Shown(Editor, Gui, Panels);
        }

        /// <summary>Two clicks at <paramref name="at"/>, after a rest that no earlier click counts across.</summary>
        public void DoubleClick(System.Numerics.Vector2 at)
        {
            for (int frame = 0; frame < 30; frame++)
            {
                Frame(Gui, Panels, GuiInputProbe.At(at.X, at.Y));
            }

            for (int click = 0; click < 2; click++)
            {
                Frame(Gui, Panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
                Frame(Gui, Panels, GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
            }

            Shown(Editor, Gui, Panels);
        }

        /// <summary>The number at <paramref name="place"/> Ctrl+clicked, <paramref name="text"/> typed in, and Enter.</summary>
        public void TypeInto(string place, string text)
        {
            ClickAt(Gui, Panels, Center(Assert.NotNull(Panels.PlaceOfInspectorItem(place))), GuiInputProbe.Shortcut);
            Type(Gui, Panels, text);
            Press(Gui, Panels, Key.Enter);
            Shown(Editor, Gui, Panels);
        }

        public void Dispose()
        {
            Gui.Dispose();
            World.Dispose();
        }
    }

    /// <summary>What the enum at <paramref name="path"/> of the emitter on <paramref name="entity"/> holds, as the engine writes it.</summary>
    private static string ChoiceOf(World world, ulong entity, string path)
    {
        ComponentId emitter = world.ComponentByName(ParticleEmitterEditor.Component)!.Value;
        return world.ChoicesIn(entity, emitter)[path];
    }

    /// <summary>
    /// The Scene panel marks a Particle Emitter with the sparkle, in its shape's color, and draws no
    /// shape for it until a click on the sparkle picks it; picked, its cone is drawn with its dots,
    /// and the one at its disc's side dragged out, where the Move handle's arrows are not, writes its
    /// radius as one change to undo, the emitter still picked.
    /// </summary>
    [Fact]
    public void AnEmittersShapeIsDrawnAndDraggedInTheSceneView()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        ulong emitter = Made(editor, NewEntity.ParticleEmitter);
        world.WriteTransform(emitter, Transform.Identity with { TranslationZ = -5f });
        world.RunBevyFrame();
        editor.Refresh();
        editor.Show();
        editor.Hierarchy.Deselect();
        editor.Scene.Camera.Place(new System.Numerics.Vector3(0f, 3f, 5f), System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitX, -0.25f));

        var overlay = new WorldOverlay(world);
        var panels = new Panels(editor) { Overlay = overlay };
        Settle(gui, panels);
        (_, System.Numerics.Vector2 corner, System.Numerics.Vector2 size) = View(panels);

        var drawn = Assert.IsType<(int, int, int, IReadOnlyList<(ulong, System.Numerics.Vector2, System.Numerics.Vector4)>)>(panels.Overlaid);
        (ulong marked, System.Numerics.Vector2 at, System.Numerics.Vector4 color) = Assert.Single(drawn.Item4);
        Assert.Equal((emitter, SceneGizmos.EmitterColor with { W = 1f }), (marked, color));
        Assert.Equal((0, 0), (drawn.Item3, panels.DotsDrawn));

        Click(gui, panels, corner.X + at.X, corner.Y + at.Y);
        Settle(gui, panels);
        editor.Show();
        Settle(gui, panels);
        Assert.Equal([emitter], editor.Hierarchy.PickedIds);
        drawn = Assert.IsType<(int, int, int, IReadOnlyList<(ulong, System.Numerics.Vector2, System.Numerics.Vector4)>)>(panels.Overlaid);
        Assert.Equal((2 * SceneGizmos.CircleLines) + 4, drawn.Item3);
        Assert.Equal(8, panels.DotsDrawn);

        int made = editor.History.Count;
        System.Numerics.Vector2 dot = corner + SceneLens.ToScreen(editor.Scene.Camera, new System.Numerics.Vector3(-1f, 0f, -5f), size)!.Value;
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y));
        Assert.Equal(ShapeDotKind.Radius, editor.Scene.Shapes.Hover?.Kind);

        Frame(gui, panels, GuiInputProbe.At(dot.X, dot.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (int step = 1; step <= 4; step++)
        {
            Frame(gui, panels, GuiInputProbe.At(dot.X - (step * 10f), dot.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(dot.X - 40f, dot.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        editor.Show();

        SceneMarker dragged = Assert.Single(overlay.Markers());
        Assert.True(dragged.Area.Y > 1.3f, $"{dragged.Area}");
        Assert.StartsWith("{\"Cone\"", ChoiceOf(world, emitter, "shape"), StringComparison.Ordinal);
        Assert.Equal(made + 1, editor.History.Count);
        Assert.Equal("Undo ParticleEmitter.shape", editor.History.UndoName);
        Assert.Equal([emitter], editor.Hierarchy.PickedIds);

        // A torch: a light on the emitter's entity too, its row first, takes none of the emitter's dots.
        Assert.True(world.AddComponent(emitter, world.ComponentByName("PointLight")!.Value));
        world.RunBevyFrame();
        Settle(gui, panels);
        float was = overlay.Markers().Single(marker => marker.Kind == MarkerKind.ParticleEmitter).Area.Y;
        Assert.Equal(MarkerKind.PointLight, overlay.Markers()[0].Kind);
        System.Numerics.Vector2 again = corner + SceneLens.ToScreen(editor.Scene.Camera, new System.Numerics.Vector3(-was, 0f, -5f), size)!.Value;
        Frame(gui, panels, GuiInputProbe.At(again.X, again.Y));
        Frame(gui, panels, GuiInputProbe.At(again.X, again.Y));
        Assert.Equal(ShapeDotKind.Radius, editor.Scene.Shapes.Hover?.Kind);
        Frame(gui, panels, GuiInputProbe.At(again.X, again.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(again.X - 20f, again.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(again.X - 20f, again.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);

        float now = overlay.Markers().Single(marker => marker.Kind == MarkerKind.ParticleEmitter).Area.Y;
        Assert.True(now > was + 0.2f, $"{was} to {now}");
        Assert.Equal(made + 2, editor.History.Count);
    }
}
