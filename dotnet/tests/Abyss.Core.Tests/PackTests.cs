using Abyss.Core.Scenes;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's pack: written an entry at a time, read back by path from any thread, and mounted on a
/// world whose folder holds nothing, which loads a scene from it and everything the scene draws.
/// </summary>
public sealed class PackTests : IDisposable
{
    private static readonly AssetGuid Stone = AssetGuid.Parse("6d33cf113bfc4cd183855291b38be3c0");
    private static readonly AssetGuid Shape = AssetGuid.Parse("b612f1ee9f5e49a0b04e2e28e9f37485");
    private static readonly AssetGuid Level = AssetGuid.Parse("0f1e2d3c4b5a69788796a5b4c3d2e1f0");

    /// <summary>Imported as a pack keeps it: uncompressed, so a world with no renderer reads it as any GPU would.</summary>
    private static readonly ImportSettings Settings = ImportSettings.NothingSaid with { Compression = ImportCompression.Uncompressed };

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-pack-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public PackTests() => Directory.CreateDirectory(_root);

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

    private static string Repository([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));

    private World Ready(string assets)
    {
        Directory.CreateDirectory(assets);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>
    /// A scene loaded until it is active, for ten seconds at most: it is read on IO threads, which a
    /// full parallel run keeps waiting, so a count of steps is no measure of how long that is.
    /// </summary>
    private static void Activated(World world, SceneId scene)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (world.SceneLoader.StateOf(scene) != SceneState.Active && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
    }

    /// <summary>
    /// A scene of one pyramid, drawn with the model's mesh in a material of the scene's own whose
    /// image is the stone.
    /// </summary>
    private static SceneDocument Scene() => SceneJson.Parse("""
        {
          "abyssScene": 1,
          "assets": [
            { "name": "shape", "kind": "mesh", "path": "models/pyramid.gltf#Mesh0/Primitive0" },
            { "name": "stone", "kind": "image", "path": "textures/stone.png" },
            { "name": "stony", "kind": "material", "color": [1, 1, 1, 1], "texture": "stone" }
          ],
          "entities": [
            { "id": 7, "name": "Pyramid", "mesh": "shape", "material": "stony", "transform": { "translation.y": 2 } }
          ]
        }
        """);

    /// <summary>The pack a project of a stone, a pyramid and a scene of it makes, its imports made as the editor makes them.</summary>
    private string Packed()
    {
        string cache = Path.Combine(_root, "cache");
        Directory.CreateDirectory(cache);
        TextureImporter.Import(Path.Combine(Repository(), "assets", "textures", "checker.png"), Settings, Path.Combine(cache, "stone.ktx2"));
        ModelImporter.Import(Path.Combine(Repository(), "assets", "models", "pyramid.gltf"), ImportSettings.NothingSaid, Path.Combine(cache, "pyramid.abymesh"));

        using var image = new MemoryStream();
        SceneImage.Write(Ready(Path.Combine(_root, "writer")), Scene(), PrefabSource.None, image);

        string path = Path.Combine(_root, Pack.Main);
        using PackWriter writer = PackWriter.Create(path);
        writer.AddImage(Stone, 0, "textures/stone.png", Settings, File.ReadAllBytes(Path.Combine(cache, "stone.ktx2")));
        writer.Add(Shape, 0, PackEntryKind.Mesh, "models/pyramid.gltf", File.ReadAllBytes(Path.Combine(cache, "pyramid.abymesh")));
        writer.Add(Level, 0, PackEntryKind.Scene, "scenes/level.scene", image.ToArray(), [Stone, Shape]);
        Assert.Equal(3, writer.Finish().Entries);
        return path;
    }

    /// <summary>What is written is read back by its path, whole, from another thread; what is not there is nothing.</summary>
    [Fact]
    public async Task WhatIsWrittenIsReadBackByItsPath()
    {
        string path = Path.Combine(_root, Pack.Main);
        byte[] bytes = [.. Enumerable.Range(0, 5000).Select(at => (byte)(at % 7))];

        using (PackWriter writer = PackWriter.Create(path))
        {
            writer.Add(Level, 0, PackEntryKind.Scene, "scenes/level.scene", bytes);
            PackWritten made = writer.Finish();
            Assert.Equal((1, 5000L), (made.Entries, made.Length));
            Assert.True(made.Stored < 5000, $"compressed, {made.Stored} bytes");
            Assert.Throws<AbyssException>(() => writer.Finish());
        }

        using Pack pack = Pack.Open(path);
        Assert.Equal((PackEntryKind.Scene, 5000L), pack.Find("scenes/level.scene"));
        Assert.Equal((PackEntryKind.None, 0L), pack.Find("scenes/other.scene"));
        Assert.Null(pack.Read("scenes/other.scene"));
        Assert.Equal(bytes, await Task.Run(() => pack.Read("scenes/level.scene")));
    }

    /// <summary>A pack written with each codec reads back the same, Zstd's the smallest and nothing compressed the largest.</summary>
    [Fact]
    public void EachCodecReadsBackTheSame()
    {
        byte[] bytes = [.. Enumerable.Range(0, 20_000).Select(at => (byte)(at * at % 251))];
        var stored = new Dictionary<PackCodec, long>();
        foreach (PackCodec codec in (ReadOnlySpan<PackCodec>)[PackCodec.None, PackCodec.Lz4, PackCodec.Zstd])
        {
            string path = Path.Combine(_root, $"{codec}.abypack");
            using (PackWriter writer = PackWriter.Create(path, codec))
            {
                writer.Add(Level, 0, PackEntryKind.Scene, "scenes/level.scene", bytes);
                stored[codec] = writer.Finish().Stored;
            }

            using Pack pack = Pack.Open(path);
            Assert.Equal(bytes, pack.Read("scenes/level.scene"));
        }

        Assert.True(stored[PackCodec.Zstd] < stored[PackCodec.Lz4], $"Zstd {stored[PackCodec.Zstd]}, LZ4 {stored[PackCodec.Lz4]}");
        Assert.True(stored[PackCodec.Lz4] < stored[PackCodec.None], $"LZ4 {stored[PackCodec.Lz4]}, none {stored[PackCodec.None]}");
        Assert.Throws<AbyssException>(() => PackWriter.Create(Path.Combine(_root, "other.abypack"), (PackCodec)7));
    }

    /// <summary>
    /// Of two packs mounted holding the same path, the one mounted last answers; what only the first
    /// holds is still found in it.
    /// </summary>
    [Fact]
    public void ThePackMountedLastAnswersFirst()
    {
        string first = Path.Combine(_root, "first.abypack");
        string second = Path.Combine(_root, "second.abypack");
        using (PackWriter writer = PackWriter.Create(first))
        {
            writer.Add(Level, 0, PackEntryKind.Scene, "scenes/level.scene", [1, 2, 3]);
            writer.Add(Stone, 0, PackEntryKind.Scene, "scenes/stone.scene", [4]);
            writer.Finish();
        }

        using (PackWriter writer = PackWriter.Create(second))
        {
            writer.Add(Level, 0, PackEntryKind.Scene, "scenes/level.scene", [5, 6]);
            writer.Finish();
        }

        World world = Ready(Path.Combine(_root, "game"));
        world.MountPack(first);
        world.MountPack(second);

        Assert.Equal(2, world.Packs.Count);
        Assert.Equal([5, 6], world.Packed("scenes/level.scene")?.Pack.Read("scenes/level.scene"));
        Assert.Equal([4], world.Packed("scenes/stone.scene")?.Pack.Read("scenes/stone.scene"));
        Assert.Null(world.Packed("scenes/other.scene"));
    }

    /// <summary>A file that is not a pack is refused when it is opened, and when it is mounted.</summary>
    [Fact]
    public void WhatIsNotAPackIsRefused()
    {
        string path = Path.Combine(_root, "not.abypack");
        File.WriteAllText(path, "{ \"abyssScene\": 1, \"entities\": [] }                                            ");

        Assert.Contains("ABYPACK", Assert.Throws<AbyssException>(() => Pack.Open(path)).Message, StringComparison.Ordinal);
        Assert.Throws<AbyssException>(() => Ready(Path.Combine(_root, "game")).MountPack(path));
    }

    /// <summary>
    /// A world whose folder holds nothing, its pack mounted, loads the scene in the pack as a game
    /// loads any scene, and draws it with the pack's mesh and image: nothing is read from a folder.
    /// </summary>
    [Fact]
    public void AWorldLoadsAScenesImageAndWhatItDrawsFromItsPack()
    {
        string pack = Packed();
        World world = Ready(Path.Combine(_root, "game", "assets"));
        Assert.Equal(3, world.MountPack(pack));
        Assert.Single(world.Packs);

        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        Activated(world, scene);
        ulong pyramid = Assert.Single(world.EntitiesIn(scene));
        Assert.Equal("Pyramid", world.EntityName(pyramid));
        (MeshId mesh, MaterialId _) = Assert.IsType<(MeshId, MaterialId)>(world.MeshOf(pyramid));

        for (int step = 0; step < 2_000 && world.StateOf(mesh) != AssetState.Loaded; step++)
        {
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(AssetState.Loaded, world.StateOf(mesh));
        Assert.Equal(AssetState.Loaded, world.StateOf(world.LoadImage("textures/stone.png")));
    }

    /// <summary>
    /// A sprite's size given, which a scene holds bare as two numbers, is given it again: by a scene
    /// read from its file, with nothing said of it, and by a scene a built game reads from its pack.
    /// </summary>
    [Fact]
    public void ASpritesSizeGivenIsKeptByAScene()
    {
        SceneDocument document = SceneJson.Parse("""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                {
                  "id": 7,
                  "name": "Plank",
                  "components": {
                    "Sprite": { "image": { "shape": "Square" } },
                    "SpriteSize": { "size": [14.5, 1.25] }
                  }
                }
              ]
            }
            """);

        World read = Ready(Path.Combine(_root, "read"));
        SceneLoad load = SceneFile.Apply(read, document);
        Assert.Empty(load.Notes);
        Assert.Equal("[14.5,1.25]", read.ChoicesIn(load.Entities[0], read.ComponentByName("SpriteSize")!.Value)["size"]);

        using var image = new MemoryStream();
        SceneImage.Write(Ready(Path.Combine(_root, "writer")), document, PrefabSource.None, image);
        string path = Path.Combine(_root, Pack.Main);
        using (PackWriter writer = PackWriter.Create(path))
        {
            writer.Add(Level, 0, PackEntryKind.Scene, "scenes/level.scene", image.ToArray());
            writer.Finish();
        }

        World game = Ready(Path.Combine(_root, "game"));
        game.MountPack(path);
        SceneId scene = game.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        Activated(game, scene);
        ulong plank = Assert.Single(game.EntitiesIn(scene));
        Assert.Equal("[14.5,1.25]", game.ChoicesIn(plank, game.ComponentByName("SpriteSize")!.Value)["size"]);
    }
}
