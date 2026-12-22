using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Terrains from C#: the ground of an entity's Terrain read through <c>world.Terrains</c> where it
/// stands, its file read the first time, before any frame; and the editor's own, a terrain's file made
/// from another tool's heights, made another size or a layer fewer, and handed to the world.
/// </summary>
public sealed class TerrainsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-terrains-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public TerrainsTests() => Directory.CreateDirectory(_root);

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

    /// <summary>
    /// A Terrain naming no file is flat ground at its entity's height, facing up, all of it its first
    /// layer; an entity with no Terrain and an id that packs no entity are refused.
    /// </summary>
    [Fact]
    public void CodeReadsTheGroundWhereATerrainStands()
    {
        (World world, ulong flat, ulong rock) = Made(
            """{ "Terrain": { "size.x": 64.0, "size.y": 10.0, "size.z": 64.0 } }""", """{ "translation.y": 2.0 }""", AssetDatabase.Empty);

        Assert.Equal(2f, world.Terrains.HeightAt(flat, new Vector3(3f, 50f, -7f)), 4);
        Assert.Equal(Vector3.UnitY, world.Terrains.NormalAt(flat, Vector3.Zero));
        Assert.Equal(0, world.Terrains.LayerAt(flat, new Vector3(30f, 0f, 30f)));
        Assert.Equal(AbyssStatus.ComponentNotPresent, Assert.Throws<AbyssException>(() => world.Terrains.HeightAt(rock, Vector3.Zero)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Terrains.LayerAt(0UL, Vector3.Zero)).Status);
    }

    /// <summary>
    /// The editor makes a terrain's file from another tool's raw heights and writes it among the assets;
    /// a game loading a scene that names it reads its ground at once, the file read then, with no frame
    /// between. The editor makes it another size and hands the world what it made, which is then what
    /// is read; heights that are no square, a layer past the last and no file at all are refused, and a
    /// file the game does not have is refused as a terrain's that cannot be read.
    /// </summary>
    [Fact]
    public void TheEditorMakesATerrainsFileAndAGameReadsIt()
    {
        (World maker, ulong flat, _) = Made("""{ "Terrain": { "size.x": 128.0, "size.y": 20.0, "size.z": 128.0 } }""", "{}", AssetDatabase.Empty);
        Assert.Equal(513, maker.TerrainResolution(flat));
        byte[] raw = [.. Enumerable.Repeat(BitConverter.GetBytes((ushort)32768), 129 * 129).SelectMany(pair => pair)];
        byte[] halfway = maker.TerrainWithHeights(flat, raw, TerrainHeightsFormat.Raw);
        string path = Path.Combine(_root, "scenes", "Level", "Ground" + World.TerrainExtension);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, halfway);
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("scenes/Level/Ground" + World.TerrainExtension);
        Assert.True(id.Known);

        (World game, ulong ground, _) = Made(
            $$"""{ "Terrain": { "size.x": 128.0, "size.y": 20.0, "size.z": 128.0, "data": { "file": "scenes/Level/Ground.abyterrain", "guid": "{{id}}" } } }""",
            "{}",
            database,
            frame: false);
        Assert.Equal(10f, game.Terrains.HeightAt(ground, new Vector3(5f, 0f, 5f)), 2);
        Assert.Equal(129, game.TerrainResolution(ground));
        Assert.Equal(raw, game.TerrainHeights(ground, TerrainHeightsFormat.Raw));

        byte[] larger = game.TerrainResampled(ground, 257);
        game.HoldTerrain(new FileRef(id), larger);
        Assert.Equal(257, game.TerrainResolution(ground));
        Assert.Equal(10f, game.Terrains.HeightAt(ground, new Vector3(-20f, 0f, 33f)), 2);

        AssertRefused(() => game.TerrainWithHeights(ground, raw.AsSpan(0, raw.Length - 2), TerrainHeightsFormat.Raw));
        AssertRefused(() => game.TerrainWithoutLayer(ground, 8));
        AssertRefused(() => game.HoldTerrain(FileRef.None, larger));
        AssertRefused(() => game.HoldTerrain(new FileRef(id), [1, 2, 3]));

        (World missing, ulong lost, _) = Made(
            """{ "Terrain": { "data": { "file": "scenes/Level/Gone.abyterrain", "guid": "ffeeddccbbaa99887766554433221100" } } }""",
            "{}",
            database);
        AssertRefused(() => missing.Terrains.HeightAt(lost, Vector3.Zero));
        AssertRefused(() => missing.Terrains.HeightAt(lost, Vector3.Zero));
    }

    /// <summary>
    /// The editor's brush strokes a terrain in place, a ray finding its ground: Raise lifts it a quarter
    /// of its height a second at full strength; ended, the stroke is the rectangle it changed before and
    /// after, which put back undo and redo it, and the whole file, as the ground is. A stroke given up
    /// leaves the ground as it was; one with none begun, or on a Terrain naming no file of its own, is
    /// refused. Its step crosses to the engine laid out as the engine's.
    /// </summary>
    [Fact]
    public void TheEditorsBrushStrokesATerrainInPlace()
    {
        Assert.Equal(48, Unsafe.SizeOf<NativeTerrainBrush>());
        Assert.Equal(24, (int)Marshal.OffsetOf<NativeTerrainBrush>(nameof(NativeTerrainBrush.Radius)));
        Assert.Equal(40, (int)Marshal.OffsetOf<NativeTerrainBrush>(nameof(NativeTerrainBrush.Layer)));

        (World maker, ulong flat, _) = Made("""{ "Terrain": { "size.x": 128.0, "size.y": 20.0, "size.z": 128.0 } }""", "{}", AssetDatabase.Empty);
        AssertRefused(() => maker.TerrainStrokeBegin(flat, TerrainBrushTool.Raise));
        byte[] halfway = maker.TerrainWithHeights(flat, [.. Enumerable.Repeat(BitConverter.GetBytes((ushort)32768), 129 * 129).SelectMany(pair => pair)], TerrainHeightsFormat.Raw);
        string path = Path.Combine(_root, "scenes", "Level", "Ground" + World.TerrainExtension);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, halfway);
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("scenes/Level/Ground" + World.TerrainExtension);
        (World world, ulong ground, _) = Made(
            $$"""{ "Terrain": { "size.x": 128.0, "size.y": 20.0, "size.z": 128.0, "data": { "file": "scenes/Level/Ground.abyterrain", "guid": "{{id}}" } } }""",
            "{}",
            database);

        Assert.Equal(10f, world.TerrainRayHit(ground, new Vector3(3f, 50f, 0f), -Vector3.UnitY)!.Value.Y, 2);
        Assert.Null(world.TerrainRayHit(ground, new Vector3(300f, 50f, 0f), -Vector3.UnitY));
        AssertRefused(() => world.TerrainStroke(ground, Brush(1f)));

        world.TerrainStrokeBegin(ground, TerrainBrushTool.Raise);
        world.TerrainStroke(ground, Brush(1f));
        TerrainStroke ended = world.TerrainStrokeEnd(ground)!;
        Assert.Equal(15f, world.Terrains.HeightAt(ground, Vector3.Zero), 2);
        Assert.True(ended.Before.Length < ended.Written.Length / 4);

        Assert.Equal(halfway, world.TerrainWithRegion(new FileRef(id), ended.Before));
        Assert.Equal(10f, world.Terrains.HeightAt(ground, Vector3.Zero), 2);
        Assert.Equal(ended.Written, world.TerrainWithRegion(new FileRef(id), ended.After));
        Assert.Equal(15f, world.Terrains.HeightAt(ground, Vector3.Zero), 2);
        AssertRefused(() => world.TerrainWithRegion(new FileRef(id), [1, 2, 3]));

        world.TerrainStrokeBegin(ground, TerrainBrushTool.Paint);
        world.TerrainStroke(ground, Brush(1f) with { Layer = 2 });
        Assert.Equal(2, world.Terrains.LayerAt(ground, Vector3.Zero));
        world.TerrainStrokeCancel(ground);
        Assert.Equal(0, world.Terrains.LayerAt(ground, Vector3.Zero));
        world.TerrainStrokeBegin(ground, TerrainBrushTool.Smooth);
        Assert.Null(world.TerrainStrokeEnd(ground));

        static NativeTerrainBrush Brush(float seconds) =>
            new() { Radius = 16f, Strength = 1f, Falloff = 0.5f, Seconds = seconds };
    }

    /// <summary>
    /// A Terrain's whole ground reads as its file holds it: its size, its samples a side and its heights,
    /// row by row from its corner toward -X and -Z, flat for one naming no file; its version stays while
    /// nothing changes and is newer once its file is held anew. Its triangles go through every step-th
    /// sample and the last, each facing up, split on the diagonal it is drawn with. An entity with no
    /// Terrain, a step of none and a sample off the grid are refused.
    /// </summary>
    [Fact]
    public void ATerrainsGroundIsReadWholeWithItsVersion()
    {
        (World maker, ulong flat, ulong rock) = Made("""{ "Terrain": { "size.x": 128.0, "size.y": 20.0, "size.z": 64.0 } }""", "{}", AssetDatabase.Empty);
        TerrainGround level = maker.Terrains.Ground(flat);
        Assert.Equal(513, level.Resolution);
        Assert.Equal(new Vector3(128f, 20f, 64f), level.Size);
        Assert.True(level.Heights.IndexOfAnyExcept((ushort)0) < 0);
        Assert.NotEqual(0UL, level.Version);
        Assert.Equal(level.Version, maker.Terrains.GroundVersion(flat));
        Assert.Equal(AbyssStatus.ComponentNotPresent, Assert.Throws<AbyssException>(() => maker.Terrains.Ground(rock)).Status);

        // One sample at the top, 5 along X and 3 along Z.
        ushort[] raw = new ushort[129 * 129];
        raw[(3 * 129) + 5] = ushort.MaxValue;
        byte[] file = maker.TerrainWithHeights(flat, MemoryMarshal.AsBytes(raw.AsSpan()), TerrainHeightsFormat.Raw);
        string path = Path.Combine(_root, "scenes", "Level", "Ground" + World.TerrainExtension);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, file);
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("scenes/Level/Ground" + World.TerrainExtension);
        (World world, ulong ground, _) = Made(
            $$"""{ "Terrain": { "size.x": 128.0, "size.y": 20.0, "size.z": 64.0, "data": { "file": "scenes/Level/Ground.abyterrain", "guid": "{{id}}" } } }""",
            "{}",
            database);

        TerrainGround read = world.Terrains.Ground(ground);
        Assert.Equal(129, read.Resolution);
        Assert.Equal(raw, read.Heights.ToArray());
        Assert.Equal(new Vector3(-59f, 20f, -30.5f), read.PointAt(5, 3));
        Assert.Equal(new Vector3(64f, 0f, 32f), read.PointAt(128, 128));
        Assert.Equal(read.Version, world.Terrains.GroundVersion(ground));
        world.HoldTerrain(new FileRef(id), file);
        Assert.True(world.Terrains.GroundVersion(ground) > read.Version, "held anew");

        MeshGeometry whole = read.Triangles();
        Assert.Equal(129 * 129, whole.Positions.Length);
        Assert.Equal(128 * 128 * 2, whole.Triangles);
        Assert.Equal(read.PointAt(5, 3), whole.Positions[(3 * 129) + 5]);
        Assert.Equal([0u, 130u, 1u, 0u, 129u, 130u], whole.Indices[..6]);
        for (int at = 0; at < whole.Indices.Length; at += 3)
        {
            Vector3 a = whole.Positions[whole.Indices[at]];
            Vector3 up = Vector3.Cross(whole.Positions[whole.Indices[at + 1]] - a, whole.Positions[whole.Indices[at + 2]] - a);
            Assert.True(up.Y > 0f, $"triangle {at / 3} faces up");
        }

        // Through samples 0, 48, 96 and the last, 128.
        MeshGeometry coarse = read.Triangles(48);
        Assert.Equal(16, coarse.Positions.Length);
        Assert.Equal(18, coarse.Triangles);
        Assert.Equal(read.PointAt(128, 96), coarse.Positions[(2 * 4) + 3]);

        Assert.Throws<ArgumentOutOfRangeException>(() => read.Triangles(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => read.PointAt(129, 0));
    }

    private static void AssertRefused(Action call) =>
        Assert.Equal(AbyssStatus.InvalidTerrain, Assert.Throws<AbyssException>(call).Status);

    /// <summary>A world reading the project's assets through <paramref name="database"/>, holding a Terrain with <paramref name="components"/> placed by <paramref name="transform"/> and a rock beside it, run a frame unless <paramref name="frame"/> says not.</summary>
    private (World World, ulong Terrain, ulong Rock) Made(string components, string transform, AssetDatabase database, bool frame = true)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.SceneLoader.Database = database;
        world.UseAssetIndex(database);
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Terrain", "transform": {{transform}}, "components": {{components}} },
                { "name": "Rock", "transform": {} }
              ]
            }
            """), world.CreateScene(), database, PrefabSource.None);
        if (frame)
        {
            world.RunBevyFrame();
        }

        return (world, loaded.Entities[0], loaded.Entities[1]);
    }
}
