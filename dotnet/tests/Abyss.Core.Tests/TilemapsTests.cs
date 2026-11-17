using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Tilemaps from C#: a Tilemap's tiles set one and many at once through <c>world.Tilemaps</c>, read,
/// found by their slice's name and cleared, the cell under a point, its tile set given and read; and
/// its tiles and tile set kept by its scene.
/// </summary>
public sealed class TilemapsTests : IDisposable
{
    private const string Tiles = "sprites/tiles.tga";

    private static readonly SpriteSlice Grass = new(0x0123_4567_89ab_cdef, "grass", 0, 0, 32, 32, Vector2.Zero, Vector4.Zero);
    private static readonly SpriteSlice Dirt = new(0x0fed_cba9_8765_4321, "dirt", 32, 0, 32, 32, Vector2.Zero, Vector4.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-tilemaps-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public TilemapsTests()
    {
        // 64 by 32: the two slices side by side.
        string path = Path.Combine(_root, "sprites", "tiles.tga");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = new List<byte>([0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 64, 0, 32, 0, 32, 0x28]);
        for (int at = 0; at < 64 * 32; at++)
        {
            bytes.AddRange(at % 64 < 32 ? [40, 160, 60, 255] : [30, 70, 120, 255]);
        }

        File.WriteAllBytes(path, [.. bytes]);
        var database = AssetDatabase.Open(_root);
        database.Set(Tiles, database.SettingsOf(Tiles) with { TextureType = ImportTextureType.Sprite });
        database.SetSprites(Tiles, new SpriteSheet(SpriteMode.Multiple, 64, 32, [Grass, Dirt]) { PixelsPerUnit = 32 });
    }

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
    /// A Tilemap's tiles set one and many at once are what it reads back, one by one and every one,
    /// flipped as they were set, an empty cell <see cref="Tile.None"/>; a slice is found by its name, every tile taken off, the
    /// cell a point is over found; its tile set read and taken away; and an entity with no Tilemap, a
    /// slice of no such name and an id that packs no entity refused.
    /// </summary>
    [Fact]
    public void CodeSetsATilemapsTilesAndReadsThem()
    {
        (World world, ulong map, ulong rock) = Made($$"""{ "Transform": { "translation.x": 10.0 }, "Tilemap": { "tile_size.x": 0.5, "tile_size.y": 0.5, "tileset": { "image": "{{Tiles}}" } } }""");
        Tile grass = world.Tilemaps.TileNamed(map, "grass");
        Tile dirt = world.Tilemaps.TileNamed(map, "dirt");
        Assert.Equal((Grass.Id, Dirt.Id), (grass.Slice, dirt.Slice));

        world.Tilemaps.SetTile(map, 2, -1, grass);
        world.Tilemaps.SetTiles(map, [new PlacedTile(0, 0, dirt.Flipped(true, false)), new PlacedTile(-20, 40, grass.Flipped(false, true))]);
        Assert.Equal(grass, world.Tilemaps.TileAt(map, 2, -1));
        Assert.Equal(new Tile(Dirt.Id, FlipX: true), world.Tilemaps.TileAt(map, 0, 0));
        Assert.Equal(new Tile(Grass.Id, FlipY: true), world.Tilemaps.TileAt(map, -20, 40));
        Assert.True(world.Tilemaps.TileAt(map, 1, 1).IsNone);
        Assert.Equal(
            [new PlacedTile(-20, 40, new Tile(Grass.Id, FlipY: true)), new PlacedTile(0, 0, new Tile(Dirt.Id, FlipX: true)), new PlacedTile(2, -1, grass)],
            world.Tilemaps.Tiles(map).OrderBy(each => each.X));

        world.RunBevyFrame();
        world.Tilemaps.SetTile(map, 2, -1, Tile.None);
        Assert.Equal(Tile.None, world.Tilemaps.TileAt(map, 2, -1));
        Assert.Equal(new Tile(Dirt.Id, FlipX: true), world.Tilemaps.TileAt(map, 0, 0));
        Assert.Equal([new PlacedTile(-20, 40, new Tile(Grass.Id, FlipY: true)), new PlacedTile(0, 0, new Tile(Dirt.Id, FlipX: true))], world.Tilemaps.Tiles(map).OrderBy(each => each.X));
        world.Tilemaps.Clear(map);
        Assert.True(world.Tilemaps.TileAt(map, 0, 0).IsNone);
        Assert.Empty(world.Tilemaps.Tiles(map));

        // A fill of empty cells goes as far as the rectangle round the tiles and the cell.
        world.Tilemaps.SetTile(map, 3, 0, grass);
        Assert.Equal(3, world.Tilemaps.Fill(map, 0, 0, dirt));
        Assert.Equal(dirt, world.Tilemaps.TileAt(map, 2, 0));
        Assert.Equal(grass, world.Tilemaps.TileAt(map, 3, 0));
        Assert.Equal(0, world.Tilemaps.Fill(map, 1, 0, dirt));
        world.Tilemaps.Clear(map);

        Assert.Equal((2, -1), world.Tilemaps.CellAt(map, new Vector3(11.2f, -0.1f, 0f)));
        Assert.NotEqual(default, world.Tilemaps.Tileset(map));
        world.Tilemaps.SetTileset(map, default);
        Assert.Equal(default, world.Tilemaps.Tileset(map));
        Assert.Equal(AbyssStatus.InvalidSpriteSheet, Assert.Throws<AbyssException>(() => world.Tilemaps.TileNamed(map, "grass")).Status);

        Assert.Equal(AbyssStatus.ComponentNotPresent, Assert.Throws<AbyssException>(() => world.Tilemaps.SetTile(rock, 0, 0, grass)).Status);
        Assert.Equal(AbyssStatus.ComponentNotPresent, Assert.Throws<AbyssException>(() => world.Tilemaps.TileAt(rock, 0, 0)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Tilemaps.Clear(0UL)).Status);
    }

    /// <summary>
    /// A slice of no such name is refused saying the names it has; and a Tilemap's tiles are its tile
    /// set's own size each way its Tile Size says zero, a tile's pixels over its Pixels Per Unit, the
    /// cell under a point by them.
    /// </summary>
    [Fact]
    public void WhatCannotBeFoundIsSaid()
    {
        (World world, ulong map, _) = Made($$"""{ "Transform": {}, "Tilemap": { "tile_size.y": 0.5, "tileset": { "image": "{{Tiles}}" } } }""");
        AbyssException lava = Assert.Throws<AbyssException>(() => world.Tilemaps.TileNamed(map, "lava"));
        Assert.Equal(AbyssStatus.InvalidSpriteSheet, lava.Status);
        Assert.Contains("grass, dirt", lava.Message, StringComparison.Ordinal);
        Assert.Equal(new Vector2(1f, 0.5f), world.Tilemaps.TileSize(map));
        Assert.Equal((1, 2), world.Tilemaps.CellAt(map, new Vector3(1.5f, 1.25f, 0f)));
    }

    /// <summary>
    /// A Tilemap's tiles and its tile set are kept by its scene — its tile set as the file, by its
    /// path, its tiles as text — and a world that loads the scene reads the same tiles.
    /// </summary>
    [Fact]
    public void ATilemapsTilesAndTileSetAreKeptInItsScene()
    {
        (World world, ulong map, _) = Made($$"""{ "Transform": {}, "Tilemap": { "tileset": { "image": "{{Tiles}}" } } }""");
        Tile grass = world.Tilemaps.TileNamed(map, "grass");
        world.Tilemaps.SetTiles(map, [new PlacedTile(3, 4, grass), new PlacedTile(-1, -1, grass.Flipped(true, true))]);

        AssetDatabase database = AssetDatabase.Open(_root);
        string json = SceneJson.ToJson(SceneFile.Capture(world, [map], database).Document);
        Assert.Contains($"\"image\": \"{Tiles}\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"tiles\": \"1|{Grass.IdText}|", json, StringComparison.Ordinal);

        World again = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(again);
        SpriteSheet.UseAll(again, database);
        SceneLoad loaded = SceneFile.Apply(again, SceneJson.Parse(json), database);
        ulong read = Assert.Single(loaded.Entities);
        Assert.Equal(grass, again.Tilemaps.TileAt(read, 3, 4));
        Assert.Equal(grass.Flipped(true, true), again.Tilemaps.TileAt(read, -1, -1));
        Assert.Equal(world.Tilemaps.TileNamed(map, "dirt"), again.Tilemaps.TileNamed(read, "dirt"));
    }

    /// <summary>
    /// A slice's collision is kept in its image's sidecar and read back, only where it is not solid,
    /// and told to the world with its slices; the Tilemap's outline follows it — grass a loop, dirt
    /// one-way the line along its top — its version the same until something it is made of changes.
    /// </summary>
    [Fact]
    public void ATilemapsOutlineFollowsItsSlicesCollisions()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        database.SetSprites(Tiles, new SpriteSheet(SpriteMode.Multiple, 64, 32, [Grass, Dirt with { Collision = TileCollision.OneWay }]) { PixelsPerUnit = 32 });
        SpriteSheet read = AssetDatabase.Open(_root).SpritesOf(Tiles);
        Assert.Equal([TileCollision.Solid, TileCollision.OneWay], read.Slices.Select(slice => slice.Collision));
        string json = read.EngineJson(64, 32);
        Assert.Contains("\"collision\":\"oneWay\"", json, StringComparison.Ordinal);
        Assert.Equal(2, json.Split("\"collision\"").Length);

        (World world, ulong map, ulong rock) = Made($$"""{ "Transform": {}, "Tilemap": { "tileset": { "image": "{{Tiles}}" } } }""");
        world.Tilemaps.SetTiles(map, [new PlacedTile(0, 0, new Tile(Grass.Id)), new PlacedTile(1, 0, new Tile(Grass.Id)), new PlacedTile(3, 0, new Tile(Dirt.Id))]);
        IReadOnlyList<TileOutline> outlines = world.Tilemaps.Outlines(map, out ulong version);
        TileOutline loop = Assert.Single(outlines, outline => outline.Closed);
        Assert.Equal([Vector2.Zero, new Vector2(2f, 0f), new Vector2(2f, 1f), new Vector2(0f, 1f)], loop.Points);
        TileOutline top = Assert.Single(outlines, outline => outline.OneWay);
        Assert.Equal([new Vector2(4f, 1f), new Vector2(3f, 1f)], top.Points);
        Assert.False(top.Closed);
        Assert.Equal(version, world.Tilemaps.OutlineVersion(map));

        world.Tilemaps.SetTile(map, 3, 0, Tile.None);
        Assert.NotEqual(version, world.Tilemaps.OutlineVersion(map));
        Assert.Single(world.Tilemaps.Outlines(map, out _));
        Assert.Equal(AbyssStatus.ComponentNotPresent, Assert.Throws<AbyssException>(() => world.Tilemaps.OutlineVersion(rock)).Status);
    }

    /// <summary>
    /// A slice's shape is kept in its image's sidecar and read back, only where it is not Full, and
    /// told to the world with its slices: a tile of a drawn one is met where it is drawn, and of a
    /// traced one where its art shows once the image is read. A slice of a picture is traced as the
    /// engine traces it, its corners from its top left down.
    /// </summary>
    [Fact]
    public void ATilemapsOutlineFollowsItsSlicesShapes()
    {
        // The dirt's left three quarters clear.
        var bytes = new List<byte>([0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 64, 0, 32, 0, 32, 0x28]);
        for (int at = 0; at < 64 * 32; at++)
        {
            bytes.AddRange(at % 64 < 32 ? [40, 160, 60, 255] : [30, 70, 120, (byte)(at % 64 < 56 ? 0 : 255)]);
        }

        File.WriteAllBytes(Path.Combine(_root, "sprites", "tiles.tga"), [.. bytes]);
        Vector2[] wall = [new(25, 0), new(32, 0), new(32, 32), new(25, 32)];
        AssetDatabase database = AssetDatabase.Open(_root);
        database.SetSprites(Tiles, new SpriteSheet(SpriteMode.Multiple, 64, 32, [Grass with { Shape = TileShape.Drawn([wall]) }, Dirt with { Shape = TileShape.Traced(0f) }]) { PixelsPerUnit = 32 });
        SpriteSheet read = AssetDatabase.Open(_root).SpritesOf(Tiles);
        Assert.Equal([TileShape.Drawn([wall]), TileShape.Traced(0f)], read.Slices.Select(slice => slice.Shape));
        string json = read.EngineJson(64, 32);
        Assert.Contains("\"shape\":{\"drawn\":[[[25,0],[32,0],[32,32],[25,32]]]}", json, StringComparison.Ordinal);
        Assert.Contains("\"shape\":{\"traced\":{\"smoothing\":0}}", json, StringComparison.Ordinal);
        Assert.Equal(TileShape.Full, (Grass with { Shape = TileShape.Full }).Shape);
        Assert.Equal(Grass, Grass with { Shape = TileShape.Full });

        (World world, ulong map, _) = Made($$"""{ "Transform": {}, "Tilemap": { "tileset": { "image": "{{Tiles}}" } } }""");
        world.Tilemaps.SetTiles(map, [new PlacedTile(0, 0, new Tile(Grass.Id)), new PlacedTile(2, 0, new Tile(Dirt.Id))]);
        IReadOnlyList<TileOutline> outlines = world.Tilemaps.Outlines(map, out _);
        for (int frame = 0; frame < 300 && !outlines.Any(outline => outline.Points.Contains(new Vector2(2.75f, 0f))); frame++)
        {
            world.RunBevyFrame();
            outlines = world.Tilemaps.Outlines(map, out _);
        }

        Assert.Equal(
            [
                [new Vector2(25f / 32f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(25f / 32f, 1f)],
                [new Vector2(2.75f, 0f), new Vector2(3f, 0f), new Vector2(3f, 1f), new Vector2(2.75f, 1f)],
            ],
            outlines.Select(outline => outline.Points.ToArray()));

        byte[] pixels = [.. Enumerable.Range(0, 8 * 8).SelectMany(at => new byte[] { 255, 255, 255, (byte)(at % 8 >= 6 ? 255 : 0) })];
        var picture = new SourcePicture(8, 8, 8, 8, pixels);
        var strip = new SpriteSlice(1, "strip", 0, 0, 8, 8, Vector2.Zero, Vector4.Zero);
        Assert.Equal([new(6, 8), new(8, 8), new(8, 0), new(6, 0)], Assert.Single(SpriteSheet.Trace(picture, strip, 1f)));
        Assert.Equal(AbyssStatus.InvalidSpriteSheet, Assert.Throws<AbyssException>(() => SpriteSheet.Trace(picture, strip with { Width = 9 }, 1f)).Status);
    }

    /// <summary>A cell is laid out as the engine's: two whole numbers, the slice, its flips and padding, 24 bytes.</summary>
    [Fact]
    public void ACellIsLaidOutAsTheEngines()
    {
        Assert.Equal(24, Unsafe.SizeOf<NativeTileCell>());
        Assert.Equal(8, (int)Marshal.OffsetOf<NativeTileCell>(nameof(NativeTileCell.Slice)));
        Assert.Equal(16, (int)Marshal.OffsetOf<NativeTileCell>(nameof(NativeTileCell.Flags)));
    }

    /// <summary>A world given the project's slices, with the Tilemap <paramref name="components"/> says and a rock beside it.</summary>
    private (World World, ulong Map, ulong Rock) Made(string components)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        AssetDatabase database = AssetDatabase.Open(_root);
        Assert.Empty(SpriteSheet.UseAll(world, database));
        SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 9,
              "assets": [],
              "entities": [
                { "name": "Ground", "components": {{components}} },
                { "name": "Rock", "components": { "Transform": {} } }
              ]
            }
            """), world.CreateScene(), database, PrefabSource.None);
        world.RunBevyFrame();
        return (world, loaded.Entities[0], loaded.Entities[1]);
    }
}
