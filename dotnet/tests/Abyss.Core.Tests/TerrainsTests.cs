using System.Numerics;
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
