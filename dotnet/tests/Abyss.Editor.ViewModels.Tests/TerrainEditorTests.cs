using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Terrain in the editor: made from the 3D Object menu and shown as its rows, its layers added,
/// changed and taken away; its Resolution, and its heights from another tool's file and to one, each
/// written to its file beside its scene as one step of the undo; and its ground sculpted and painted
/// by the Scene panel's brushes, a stroke a step of the undo.
/// </summary>
public sealed class TerrainEditorTests : IDisposable
{
    /// <summary>The extension of a terrain's file.</summary>
    private const string Extension = ".abyterrain";

    /// <summary>Straight down.</summary>
    private static readonly Vector3 Down = -Vector3.UnitY;

    private readonly string _root = Directory.CreateTempSubdirectory("abyss-terrain-editor-").FullName;
    private readonly List<World> _worlds = [];

    private string Assets => Path.Combine(_root, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>The engine's thread as a test needs it: what is posted, done at once.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>
    /// The 3D Object menu makes a Terrain, whose section is its Size, Data, Resolution and Layers, its
    /// one layer's rows its maps and numbers; a layer added, and each of its rows changed, is a step of
    /// the undo each, the numbers kept to what a layer may have.
    /// </summary>
    [Fact]
    public void TheMenuMakesATerrainShownAndChangedAsItsRows()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(AppContext.BaseDirectory, "assets")) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        ulong made = 0;
        editor.Maker = (into, document) => made = SceneFile.Apply(into, document).Entities[0];
        editor.Refresh();
        editor.Show();

        Assert.Equal(NewEntity.Terrain, NewEntity.Menus.Single(menu => menu.Menu == "3D Object").Items[^1]);
        Assert.DoesNotContain(NewEntity.Terrain, NewEntity.Objects);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Terrain, null));
        editor.Hierarchy.Edits.EndRename(true);
        editor.Select(made);
        Show(editor);

        InspectorSection section = Assert.Single(editor.Inspector.Sections, each => each.Title == "Terrain");
        Assert.NotNull(section.Rows);
        Assert.Equal(["Brush", "Size", "Data", "Resolution", "Layers"], section.Rows.Select(row => row.Label));
        Assert.Equal(1, Assert.IsType<TerrainBrushRow>(section.Rows[0]).Layers);
        TerrainLayersRow layers = Assert.IsType<TerrainLayersRow>(section.Rows[4]);
        TerrainLayerRow first = Assert.Single(layers.Layers);
        Assert.Equal(["Color Map", "Normal Map", "Mask Map", "Tint", "Tile Size", "Metallic", "Roughness"], first.Rows.Select(row => row.Label));
        Assert.Equal(0.85f, Assert.IsType<PartNumberRow>(first.Rows[6]).Value, 3);
        Assert.Equal((10f, 10f), (Assert.IsType<PartVectorRow>(first.Rows[4]).Value(0), ((PartVectorRow)first.Rows[4]).Value(1)));
        Assert.Equal(string.Empty, Assert.IsType<SpriteImageRow>(first.Rows[0]).Key);

        ((PartNumberRow)first.Rows[6]).Set(0.5f);
        layers.Add();
        Show(editor);
        Assert.Equal(2, layers.Layers.Count);
        Assert.Equal("Layer 2", layers.Layers[1].Label);
        Assert.Equal(0.5f, ((PartNumberRow)layers.Layers[1].Rows[6]).Value);
        IReadOnlyList<InspectorRow> second = layers.Layers[1].Rows;
        ((PartNumberRow)second[5]).Set(2f);
        ((PartVectorRow)second[4]).Set(1, 4f);
        ((PartColorRow)second[3]).Color.Set(new LinearColor(1, 0, 0, 1));
        ((SpriteImageRow)second[0]).Set("textures/checker.png");
        Show(editor);

        ComponentId terrain = world.ComponentByName(TerrainEditor.Component)!.Value;
        var written = (JsonArray)JsonNode.Parse(world.ChoicesIn(made, terrain)[TerrainEditor.Layers])!;
        JsonNode layer = written[1]!;
        Assert.Equal(1f, layer["metallic"]!.GetValue<float>());
        Assert.Equal([10f, 4f], layer["tileSize"]!.AsArray().Select(number => number!.GetValue<float>()));
        Assert.Equal([1f, 0f, 0f, 1f], layer["tint"]!.AsArray().Select(number => number!.GetValue<float>()));
        Assert.Equal("textures/checker.png", ((SpriteImageRow)layers.Layers[1].Rows[0]).Key);
        Assert.Equal(string.Empty, ((SpriteImageRow)layers.Layers[0].Rows[0]).Key);

        // Each a step of its own, the layer's add the first.
        for (int step = 0; step < 4; step++)
        {
            editor.History.Undo.Execute();
        }

        Show(editor);
        Assert.Equal(2, layers.Layers.Count);
        Assert.Equal(0f, ((PartNumberRow)layers.Layers[1].Rows[5]).Value);
        Assert.Equal("Undo Layer 2 added to its layers", editor.History.UndoName);
        editor.History.Undo.Execute();
        Show(editor);
        Assert.Single(layers.Layers);
    }

    /// <summary>
    /// Resolution writes the Terrain's file beside its scene, under its name, which it names from then
    /// on; changed again, the file is rewritten in place; each is a step of the undo, the first's undo
    /// taking the naming away and leaving the file, and a resolution it has already is no step.
    /// </summary>
    [Fact]
    public void ResolutionIsWrittenBesideItsSceneAsAStepOfTheUndo()
    {
        (World world, EditorViewModel editor, AssetDatabase database, ulong ground) = Made("scenes/Level.scene", "Ground");
        Assert.Null(editor.Terrains.ResolutionOf(ground, AssetGuid.None));
        Assert.Equal(513, editor.Terrains.ResolutionOf(ground, AssetGuid.None));

        editor.Terrains.SetResolution([ground], 257);
        editor.Show();
        string file = Path.Combine(Assets, "scenes", "Level", "Ground" + Extension);
        Assert.True(File.Exists(file));
        AssetGuid id = database.IdOf("scenes/Level/Ground" + Extension);
        Assert.True(id.Known);
        Assert.Equal(id, FileOf(world, ground).Id);
        Assert.Equal(257, Resolution(editor, world, ground));
        Assert.Equal("Undo Terrain Resolution to 257", editor.History.UndoName);
        byte[] coarse = File.ReadAllBytes(file);

        editor.Terrains.SetResolution([ground], 1025);
        editor.Show();
        Assert.Equal(1025, Resolution(editor, world, ground));
        Assert.Equal(id, database.IdOf("scenes/Level/Ground" + Extension));
        Assert.Equal(id, FileOf(world, ground).Id);
        Assert.False(editor.Terrains.ResolutionOf(ground, id) is 257);

        editor.History.Undo.Execute();
        Assert.Equal(coarse, File.ReadAllBytes(file));
        Assert.Equal(257, Resolution(editor, world, ground));

        editor.History.Undo.Execute();
        Assert.True(FileOf(world, ground).IsNone);
        Assert.Equal(513, Resolution(editor, world, ground));
        Assert.True(File.Exists(file));
        Assert.False(editor.History.Undo.CanExecute());

        editor.History.Redo.Execute();
        Assert.Equal(id, FileOf(world, ground).Id);
        Assert.Equal(257, Resolution(editor, world, ground));
        editor.History.Redo.Execute();
        Assert.Equal(1025, Resolution(editor, world, ground));

        editor.Terrains.SetResolution([ground], 1025);
        editor.Show();
        editor.History.Undo.Execute();
        Assert.Equal(257, Resolution(editor, world, ground));
    }

    /// <summary>
    /// A Terrain naming a file another names too - a copy of it - is given a file of its own beside the
    /// first, under its name and a number, and the first's is left as it was; one in a scene never
    /// saved is given none, its ground as it was.
    /// </summary>
    [Fact]
    public void ACopyIsGivenAFileOfItsOwnAndAnUnsavedSceneNone()
    {
        (World world, EditorViewModel editor, AssetDatabase database, ulong ground) = Made("scenes/Level.scene", "Ground");
        editor.Terrains.SetResolution([ground], 257);
        editor.Show();
        FileRef first = FileOf(world, ground);
        string path = "scenes/Level/Ground" + Extension;
        byte[] held = File.ReadAllBytes(Path.Combine(Assets, path));

        SceneLoad copied = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Ground", "transform": {}, "components": { "Terrain": { "data": { "file": "{{path}}", "guid": "{{first.Id}}" } } } }
              ]
            }
            """), world.SceneOf(ground), database, PrefabSource.None);
        ulong copy = copied.Entities[0];
        Assert.Equal(first, FileOf(world, copy));

        editor.Terrains.SetResolution([copy], 129);
        editor.Show();
        Assert.Equal(database.IdOf("scenes/Level/Ground 2" + Extension), FileOf(world, copy).Id);
        Assert.Equal(129, Resolution(editor, world, copy));
        Assert.Equal(257, Resolution(editor, world, ground));
        Assert.Equal(held, File.ReadAllBytes(Path.Combine(Assets, path)));

        (World unsavedWorld, EditorViewModel unsaved, _, ulong loose) = Made(string.Empty, "Loose");
        unsaved.Terrains.SetResolution([loose], 129);
        unsaved.Show();
        Assert.True(FileOf(unsavedWorld, loose).IsNone);
        Assert.Equal(513, Resolution(unsaved, unsavedWorld, loose));
        Assert.False(unsaved.History.Undo.CanExecute());
    }

    /// <summary>
    /// Another tool's raw heights give a Terrain its ground and their resolution, as a step of the undo,
    /// read back where it stands; and its heights written out are the same file.
    /// </summary>
    [Fact]
    public void HeightsComeFromAnotherToolsFileAndGoBackToOne()
    {
        (World world, EditorViewModel editor, _, ulong ground) = Made("scenes/Level.scene", "Ground");
        const int Side = 129;
        var raw = new byte[Side * Side * 2];
        for (int row = 0; row < Side; row++)
        {
            for (int column = 0; column < Side; column++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(((row * Side) + column) * 2), (ushort)(column * 65535 / (Side - 1)));
            }
        }

        string heights = Path.Combine(_root, "ramp.r16");
        File.WriteAllBytes(heights, raw);
        editor.Terrains.ImportHeights([ground], heights);
        editor.Show();
        Assert.Equal(Side, Resolution(editor, world, ground));

        // A ramp rising along X from its west edge to its east, 100 high across 500.
        Assert.Equal(0f, world.Terrains.HeightAt(ground, new System.Numerics.Vector3(-250f, 0f, 0f)), 2);
        Assert.Equal(100f, world.Terrains.HeightAt(ground, new System.Numerics.Vector3(250f, 0f, 0f)), 2);
        Assert.Equal(50f, world.Terrains.HeightAt(ground, new System.Numerics.Vector3(0f, 0f, 30f)), 2);

        string exported = Path.Combine(_root, "out.raw");
        editor.Terrains.ExportHeights(ground, exported);
        Assert.Equal(raw, File.ReadAllBytes(exported));

        editor.History.Undo.Execute();
        Assert.True(FileOf(world, ground).IsNone);
        Assert.Equal(0f, world.Terrains.HeightAt(ground, new System.Numerics.Vector3(250f, 0f, 0f)));
    }

    /// <summary>
    /// A layer taken away goes from the Terrain's layers, the rest moving down a place, and its weights
    /// from its file with it, as one step of the undo, which puts back both; one naming no file loses
    /// the layer alone.
    /// </summary>
    [Fact]
    public void ALayerTakenAwayTakesItsWeightsWithIt()
    {
        (World world, EditorViewModel editor, _, ulong ground) = Made("scenes/Level.scene", "Ground");
        ComponentId terrain = world.ComponentByName(TerrainEditor.Component)!.Value;
        world.SetChoice(ground, terrain, TerrainEditor.Layers, """[{ "tint": [0, 1, 0, 1] }, { "tint": [0, 0, 1, 1] }]""");
        string before = world.ChoicesIn(ground, terrain)[TerrainEditor.Layers];

        // Without a file, the layer alone.
        editor.Terrains.RemoveLayer([ground], 0);
        editor.Show();
        Assert.Equal([[0f, 0f, 1f, 1f]], Tints(world, ground, terrain));
        Assert.True(FileOf(world, ground).IsNone);
        editor.History.Undo.Execute();
        Assert.Equal(before, world.ChoicesIn(ground, terrain)[TerrainEditor.Layers]);

        // With one, its weights too: all of the ground the first's, given to the second.
        editor.Terrains.SetResolution([ground], 129);
        editor.Show();
        string file = Path.Combine(Assets, "scenes", "Level", "Ground" + Extension);
        byte[] painted = File.ReadAllBytes(file);
        Assert.Equal(0, world.Terrains.LayerAt(ground, System.Numerics.Vector3.Zero));

        editor.Terrains.RemoveLayer([ground], 0);
        editor.Show();
        Assert.Equal([[0f, 0f, 1f, 1f]], Tints(world, ground, terrain));
        Assert.Equal(0, world.Terrains.LayerAt(ground, System.Numerics.Vector3.Zero));
        Assert.Equal("Undo Layer 1 taken from its layers", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(before, world.ChoicesIn(ground, terrain)[TerrainEditor.Layers]);
        Assert.Equal(painted, File.ReadAllBytes(file));

        // A place it has no layer at is none.
        editor.Terrains.RemoveLayer([ground], 5);
        editor.Show();
        Assert.Equal(before, world.ChoicesIn(ground, terrain)[TerrainEditor.Layers]);
    }

    /// <summary>
    /// A brush follows the one Terrain picked, its outline on the ground under the pointer. The first
    /// stroke on a Terrain naming no file gives it one beside its scene, in the same step of the undo,
    /// which takes the naming away; the next, Shift lowering, is the rectangle it changed, undone and
    /// redone in the world and in the file. Paint paints the layer chosen.
    /// </summary>
    [Fact]
    public void AStrokeIsAStepOfTheUndoAndTheFirstGivesTheTerrainAFile()
    {
        (World world, EditorViewModel editor, AssetDatabase database, ulong ground) = Made("scenes/Level.scene", "Ground");
        TerrainPainting painting = Picked(editor, ground);
        Assert.False(painting.Active);
        painting.Choose(TerrainTool.Raise);
        painting.SetSize(100f);
        painting.SetStrength(1f);
        Assert.True(painting.Active);

        painting.Point(Above(0f, 0f), Down);
        Assert.True(painting.OverGround);
        Assert.Equal(TerrainPainting.OutlinePoints, painting.Outline.Count);
        Assert.All(painting.Outline, point => Assert.Equal(50f, new Vector2(point.X, point.Z).Length(), 2));

        // A quarter of its 100 high a second, in two half seconds.
        Stroke(editor, painting, lower: false, 0.5f, 0.5f);
        string file = Path.Combine(Assets, "scenes", "Level", "Ground" + Extension);
        Assert.True(File.Exists(file));
        AssetGuid id = database.IdOf("scenes/Level/Ground" + Extension);
        Assert.Equal(id, FileOf(world, ground).Id);
        Assert.Equal(25f, world.Terrains.HeightAt(ground, Vector3.Zero), 1);
        Assert.Equal("Undo Raise Terrain", editor.History.UndoName);
        byte[] raised = File.ReadAllBytes(file);

        Stroke(editor, painting, lower: true, 0.2f);
        Assert.Equal(20f, world.Terrains.HeightAt(ground, Vector3.Zero), 1);
        Assert.Equal("Undo Lower Terrain", editor.History.UndoName);
        byte[] lowered = File.ReadAllBytes(file);
        Assert.NotEqual(raised, lowered);

        editor.History.Undo.Execute();
        Assert.Equal(25f, world.Terrains.HeightAt(ground, Vector3.Zero), 1);
        Assert.Equal(raised, File.ReadAllBytes(file));
        editor.History.Undo.Execute();
        Assert.True(FileOf(world, ground).IsNone);
        Assert.Equal(0f, world.Terrains.HeightAt(ground, Vector3.Zero));
        Assert.False(editor.History.Undo.CanExecute());

        editor.History.Redo.Execute();
        Assert.Equal(id, FileOf(world, ground).Id);
        Assert.Equal(25f, world.Terrains.HeightAt(ground, Vector3.Zero), 1);
        editor.History.Redo.Execute();
        Assert.Equal(20f, world.Terrains.HeightAt(ground, Vector3.Zero), 1);
        Assert.Equal(lowered, File.ReadAllBytes(file));

        painting.Choose(TerrainTool.Paint);
        painting.SetLayer(1);
        painting.Point(Above(100f, 100f), Down);
        Stroke(editor, painting, lower: false, 1f);
        Assert.Equal(1, world.Terrains.LayerAt(ground, new Vector3(100f, 0f, 100f)));
        Assert.Equal(0, world.Terrains.LayerAt(ground, Vector3.Zero));
        Assert.Equal("Undo Paint Terrain Layer 2", editor.History.UndoName);
    }

    /// <summary>
    /// Escape gives a stroke up: the ground as it was, and a Terrain the stroke gave a file naming none
    /// again, with no step of the undo. A press off the ground, or while the game plays, strokes
    /// nothing; nor does one on a Terrain in a scene never saved, whose file would be beside it.
    /// </summary>
    [Fact]
    public void AStrokeGivenUpOrRefusedChangesNothing()
    {
        (World world, EditorViewModel editor, _, ulong ground) = Made("scenes/Level.scene", "Ground");
        TerrainPainting painting = Picked(editor, ground);
        painting.Choose(TerrainTool.SetHeight);
        painting.SetHeight(40f);
        painting.SetStrength(1f);
        painting.Point(Above(0f, 0f), Down);
        Assert.True(painting.Begin(Above(0f, 0f), Down, lower: false, 1f));
        Assert.True(painting.Painting);
        Assert.Equal(40f, world.Terrains.HeightAt(ground, Vector3.Zero), 0);
        Assert.False(FileOf(world, ground).IsNone);
        painting.Cancel();
        editor.Show();
        Assert.False(painting.Painting);
        Assert.Equal(0f, world.Terrains.HeightAt(ground, Vector3.Zero));
        Assert.True(FileOf(world, ground).IsNone);
        Assert.False(editor.History.Undo.CanExecute());

        painting.Point(Above(400f, 0f), Down);
        Assert.False(painting.OverGround);
        Assert.Empty(painting.Outline);
        Assert.False(painting.Begin(Above(400f, 0f), Down, lower: false, 1f));

        painting.Point(Above(0f, 0f), Down);
        editor.Play.Report(PlayState.Playing);
        painting.Follow();
        Assert.Equal(0UL, painting.Target);
        Assert.False(painting.Begin(Above(0f, 0f), Down, lower: false, 1f));
        editor.Play.Report(PlayState.Editing);

        (World unsavedWorld, EditorViewModel unsaved, _, ulong loose) = Made(string.Empty, "Loose");
        TerrainPainting brush = Picked(unsaved, loose);
        brush.Choose(TerrainTool.Raise);
        brush.Point(Above(0f, 0f), Down);
        Stroke(unsaved, brush, lower: false, 1f);
        Assert.True(FileOf(unsavedWorld, loose).IsNone);
        Assert.Equal(0f, unsavedWorld.Terrains.HeightAt(loose, Vector3.Zero));
        Assert.False(unsaved.History.Undo.CanExecute());
    }

    /// <summary>A brush's numbers are kept to what they may be, and a brush chosen again is put away.</summary>
    [Fact]
    public void ABrushsNumbersAreKeptToWhatTheyMayBe()
    {
        (_, EditorViewModel editor, _, _) = Made("scenes/Level.scene", "Ground");
        TerrainPainting painting = editor.TerrainPainting;
        painting.SetSize(0f);
        painting.SetStrength(2f);
        painting.SetFalloff(-1f);
        painting.SetHeight(-5f);
        painting.SetLayer(9);
        painting.SetSize(float.NaN);
        Assert.Equal(
            (TerrainPainting.LeastSize, 1f, 0f, 0f, TerrainLayersRow.MostLayers - 1),
            (painting.Size, painting.Strength, painting.Falloff, painting.Height, painting.Layer));

        painting.Choose(TerrainTool.Smooth);
        Assert.Equal(TerrainTool.Smooth, painting.Tool);
        painting.Choose(TerrainTool.Smooth);
        Assert.Equal(TerrainTool.None, painting.Tool);
    }

    /// <summary>A point high over <paramref name="x"/>, <paramref name="z"/>, for a ray straight down.</summary>
    private static Vector3 Above(float x, float z) => new(x, 500f, z);

    /// <summary>The editor's brushes, following <paramref name="terrain"/>, picked and shown in the Inspector.</summary>
    private static TerrainPainting Picked(EditorViewModel editor, ulong terrain)
    {
        editor.Refresh();
        editor.Show();
        editor.Select(terrain);
        Show(editor);
        editor.TerrainPainting.Follow();
        Assert.Equal(terrain, editor.TerrainPainting.Target);
        return editor.TerrainPainting;
    }

    /// <summary>A stroke held still where the pointer is, a step each of <paramref name="seconds"/>, then let go of.</summary>
    private static void Stroke(EditorViewModel editor, TerrainPainting painting, bool lower, params float[] seconds)
    {
        Vector3 origin = painting.Outline.Count > 0
            ? Above(painting.Outline.Average(point => point.X), painting.Outline.Average(point => point.Z))
            : Above(0f, 0f);
        Assert.True(painting.Begin(origin, Down, lower, seconds[0]));
        foreach (float step in seconds[1..])
        {
            painting.Drag(origin, Down, step);
        }

        painting.End();
        editor.Show();
    }

    /// <summary>The layers' tints, as the engine keeps them.</summary>
    private static float[][] Tints(World world, ulong entity, ComponentId terrain) =>
        [.. ((JsonArray)JsonNode.Parse(world.ChoicesIn(entity, terrain)[TerrainEditor.Layers])!)
            .Select(layer => layer!["tint"]!.AsArray().Select(number => number!.GetValue<float>()).ToArray())];

    /// <summary>The file the Terrain on <paramref name="entity"/> names, read from its bytes as the engine lays them out.</summary>
    private static FileRef FileOf(World world, ulong entity)
    {
        ComponentLayout layout = world.LayoutOf(world.ComponentByName(TerrainEditor.Component)!.Value)!;
        ComponentField data = layout.Fields.Single(field => field.Name == "data");
        var held = new byte[layout.Size];
        world.ReadComponent(entity, data.Component, held);
        return new FileRef(AssetGuid.FromHalves(
            BinaryPrimitives.ReadUInt64LittleEndian(held.AsSpan(data.Offset)),
            BinaryPrimitives.ReadUInt64LittleEndian(held.AsSpan(data.Offset + 8))));
    }

    /// <summary>How many samples a side the Terrain on <paramref name="entity"/> has, as the editor reads it: asked, then said.</summary>
    private static int? Resolution(EditorViewModel editor, World world, ulong entity)
    {
        AssetGuid file = FileOf(world, entity).Id;
        return editor.Terrains.ResolutionOf(entity, file) ?? editor.Terrains.ResolutionOf(entity, file);
    }

    /// <summary>Shows the capture after the editor's changes, as the next frame would.</summary>
    private static void Show(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    /// <summary>
    /// A world on a project of its own, holding a Terrain called <paramref name="name"/> in a scene at
    /// <paramref name="scene"/> - never saved for none - and an editor on it.
    /// </summary>
    private (World World, EditorViewModel Editor, AssetDatabase Database, ulong Terrain) Made(string scene, string name)
    {
        string assets = Assets;
        Directory.CreateDirectory(Path.Combine(assets, "scenes"));
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(assets);
        world.SceneLoader.Database = database;
        world.UseAssetIndex(database);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "{{name}}", "transform": {}, "components": { "Terrain": {} } }
              ]
            }
            """), world.CreateScene("Level", scene), database, PrefabSource.None);
        var editor = new EditorViewModel(new Immediately(world));
        return (world, editor, database, loaded.Entities[0]);
    }
}
