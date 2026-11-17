using System.Numerics;
using System.Text.Json;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// An image's Sprite Mode and slices: kept in its sidecar, read back, refused where they cannot be
/// read, told to the world as the engine reads them, found automatically, kept by a copy; and the
/// source image as the Sprite Editor draws it.
/// </summary>
public sealed class SpriteSheetTests : IDisposable
{
    private const string Coins = "sprites/coins.tga";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-sheets-{Guid.NewGuid():N}");

    public SpriteSheetTests()
    {
        // 128 by 64: a 20-pixel square in each of the top row's four cells of 32, and in the
        // bottom row's first two.
        Tga(Path.Combine(_root, "sprites", "coins.tga"), 128, 64, (x, y) => (y < 32 || x < 64) && x % 32 is >= 6 and < 26 && y % 32 is >= 6 and < 26);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>An uncompressed TGA, its rows from the top: a color where <paramref name="solid"/> says, clear elsewhere.</summary>
    private static void Tga(string path, int width, int height, Func<int, int, bool> solid)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = new List<byte>(18 + (width * height * 4));
        bytes.AddRange([0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 32, 0x28]);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bytes.AddRange(solid(x, y) ? [60, 180, 230, 255] : [0, 0, 0, 0]);
            }
        }

        File.WriteAllBytes(path, [.. bytes]);
    }

    /// <summary>An entity with a transform and nothing else.</summary>
    private static ulong Spawned(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    /// <summary>A list of numbers as words: <c>128 64</c>.</summary>
    private static string Numbers(JsonElement list) =>
        string.Join(' ', list.EnumerateArray().Select(number => number.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture)));

    private static readonly SpriteSlice Gold = new(0x0123_4567_89ab_cdef, "gold", 6, 6, 20, 20, new Vector2(0f, -0.5f), new Vector4(2, 3, 4, 5));
    private static readonly SpriteSlice Silver = new(0x0fed_cba9_8765_4321, "silver", 38, 6, 20, 20, Vector2.Zero, Vector4.Zero);

    /// <summary>
    /// An image's slices are kept in its sidecar's import block, only what is said, and read back as
    /// they were written; a change of another setting keeps them, and nothing said is no block.
    /// </summary>
    [Fact]
    public void AnImagesSlicesAreKeptInItsSidecar()
    {
        var database = AssetDatabase.Open(_root);
        Assert.Same(SpriteSheet.None, database.SpritesOf(Coins));

        var sheet = new SpriteSheet(SpriteMode.Multiple, 128, 64, [Gold, Silver]);
        Assert.True(database.SetSprites(Coins, sheet));
        Assert.Equal(sheet, database.SpritesOf(Coins));

        using (JsonDocument written = JsonDocument.Parse(File.ReadAllText(AssetDatabase.SidecarFor(Path.Combine(_root, "sprites", "coins.tga")))))
        {
            JsonElement import = written.RootElement.GetProperty("import");
            Assert.Equal("multiple", import.GetProperty("spriteMode").GetString());
            Assert.Equal("128 64", Numbers(import.GetProperty("spriteSize")));
            JsonElement first = import.GetProperty("slices")[0];
            Assert.Equal(("0123456789abcdef", "gold", "6 6 20 20", "0 -0.5", "2 3 4 5"), (first.GetProperty("id").GetString(), first.GetProperty("name").GetString(), Numbers(first.GetProperty("rect")), Numbers(first.GetProperty("pivot")), Numbers(first.GetProperty("border"))));
            JsonElement second = import.GetProperty("slices")[1];
            Assert.False(second.TryGetProperty("pivot", out _), "nothing said of a pivot at the middle");
            Assert.False(second.TryGetProperty("border", out _));
        }

        var again = AssetDatabase.Open(_root);
        Assert.Equal(sheet, again.SpritesOf(Coins));
        Assert.Equal(sheet, again.SpritesOf(Coins + "#sub"));
        Assert.Empty(again.Notes);

        Assert.True(again.Set(Coins, again.SettingsOf(Coins) with { TextureType = ImportTextureType.Sprite }));
        Assert.Equal(sheet, AssetDatabase.Open(_root).SpritesOf(Coins));

        // Multiple and no slices yet; then nothing said, and the image's other settings only.
        again.SetSprites(Coins, new SpriteSheet(SpriteMode.Multiple, 0, 0, []));
        Assert.Equal(new SpriteSheet(SpriteMode.Multiple, 0, 0, []), AssetDatabase.Open(_root).SpritesOf(Coins));

        // Its Pixels Per Unit, said where it is not a hundred, uncut as it is.
        again.SetSprites(Coins, SpriteSheet.None with { PixelsPerUnit = 32 });
        Assert.Equal(SpriteSheet.None with { PixelsPerUnit = 32 }, AssetDatabase.Open(_root).SpritesOf(Coins));
        using (JsonDocument written = JsonDocument.Parse(File.ReadAllText(AssetDatabase.SidecarFor(Path.Combine(_root, "sprites", "coins.tga")))))
        {
            Assert.Equal(32f, written.RootElement.GetProperty("import").GetProperty("pixelsPerUnit").GetSingle());
        }

        again.SetSprites(Coins, SpriteSheet.None);
        Assert.Same(SpriteSheet.None, AssetDatabase.Open(_root).SpritesOf(Coins));
        Assert.DoesNotContain("slices", File.ReadAllText(AssetDatabase.SidecarFor(Path.Combine(_root, "sprites", "coins.tga"))), StringComparison.Ordinal);

        // A copy keeps them.
        database.SetSprites(Coins, sheet);
        string copy = Path.Combine(_root, "sprites", "copy.tga");
        File.Copy(Path.Combine(_root, "sprites", "coins.tga"), copy);
        Assert.Null(AssetDatabase.CopySidecar(Path.Combine(_root, "sprites", "coins.tga"), copy));
        Assert.Equal(sheet, AssetDatabase.Open(_root).SpritesOf("sprites/copy.tga"));
    }

    /// <summary>What a sidecar says of its slices that cannot be read is left out, and said; what can be is kept.</summary>
    [Fact]
    public void WhatASidecarCannotSayOfItsSlicesIsLeftOutAndSaid()
    {
        string sidecar = AssetDatabase.SidecarFor(Path.Combine(_root, "sprites", "coins.tga"));
        File.WriteAllText(sidecar, $$"""
            {
              "version": {{AssetDatabase.SidecarVersion}},
              "guid": "{{Guid.NewGuid():N}}",
              "import": {
                "spriteMode": "triple",
                "pixelsPerUnit": 0,
                "slices": [
                  { "id": "0123456789abcdef", "name": "gold", "rect": [6, 6, 20, 20] },
                  { "id": "0123456789abcdef", "name": "again", "rect": [6, 6, 20, 20] },
                  { "id": "7", "name": "short", "rect": [6, 6, 20, 20] },
                  { "id": "0fedcba987654321", "name": "nothing", "rect": [6, 6, 0, 20] },
                  { "id": "0fedcba987654322", "name": "three", "rect": [6, 6, 20] },
                  "not a slice"
                ]
              }
            }
            """);

        var database = AssetDatabase.Open(_root);
        SpriteSheet read = database.SpritesOf(Coins);
        Assert.Equal((SpriteMode.Single, 0, 0), (read.Mode, read.Width, read.Height));
        Assert.Equal(["gold"], read.Slices.Select(slice => slice.Name));
        Assert.Contains(database.Notes, note => note.Contains("sprite mode of \"triple\"", StringComparison.Ordinal));
        Assert.Contains(database.Notes, note => note.Contains("no size of the image", StringComparison.Ordinal));
        Assert.Equal(SpriteSheet.DefaultPixelsPerUnit, read.PixelsPerUnit);
        Assert.Contains(database.Notes, note => note.Contains("0 pixels per unit", StringComparison.Ordinal));
        Assert.Equal(5, database.Notes.Count(note => note.Contains("a slice that cannot be read", StringComparison.Ordinal)));
    }

    /// <summary>
    /// What the world is told: the slices that fit in the source as it is now, as the engine reads
    /// them, its size, and its Pixels Per Unit where it is not a hundred. Equal by what they say.
    /// </summary>
    [Fact]
    public void TheWorldIsToldTheSlicesThatFit()
    {
        var sheet = new SpriteSheet(SpriteMode.Multiple, 128, 64, [Gold, Silver]);
        string json = sheet.EngineJson(128, 64)!;
        using (JsonDocument told = JsonDocument.Parse(json))
        {
            Assert.Equal("128 64", Numbers(told.RootElement.GetProperty("size")));
            Assert.Equal(2, told.RootElement.GetProperty("slices").GetArrayLength());
        }

        using (JsonDocument smaller = JsonDocument.Parse(sheet.EngineJson(40, 40)!))
        {
            Assert.Equal(["gold"], smaller.RootElement.GetProperty("slices").EnumerateArray().Select(slice => slice.GetProperty("name").GetString()));
        }

        // Where nothing fits, or it is not cut, its size alone, and nothing where that is not known; its
        // Pixels Per Unit where it is not a hundred.
        Assert.Equal("""{"size":[10,10]}""", sheet.EngineJson(10, 10));
        Assert.Equal("{}", sheet.EngineJson(0, 64));
        Assert.Equal("""{"size":[128,64]}""", (sheet with { Mode = SpriteMode.Single }).EngineJson(128, 64));
        Assert.Equal("""{"size":[128,64]}""", new SpriteSheet(SpriteMode.Multiple, 128, 64, []).EngineJson(128, 64));
        Assert.Equal("""{"size":[128,64],"pixelsPerUnit":64}""", (SpriteSheet.None with { PixelsPerUnit = 64 }).EngineJson(128, 64));

        Assert.True(sheet.Cut);
        Assert.False(sheet.SaysNothing);
        Assert.True(SpriteSheet.None.SaysNothing);
        Assert.Equal(new SpriteSheet(SpriteMode.Multiple, 128, 64, [Gold, Silver]), sheet);
        Assert.NotEqual(new SpriteSheet(SpriteMode.Multiple, 128, 64, [Silver, Gold]), sheet);
        Assert.NotEqual(sheet with { PixelsPerUnit = 32 }, sheet);
        Assert.Equal(Silver, sheet.Slice(Silver.Id));
        Assert.Null(sheet.Slice(7));
        Assert.True(Gold.Holds(6, 6) && Gold.Holds(25, 25) && !Gold.Holds(26, 6) && !Gold.Holds(5, 6));

        Assert.Equal("0123456789abcdef", Gold.IdText);
        Assert.Equal(Gold.Id, SpriteSlice.ParseId("0123456789abcdef"));
        Assert.Null(SpriteSlice.ParseId("0000000000000000"));
        Assert.Null(SpriteSlice.ParseId(null));
        Assert.Null(SpriteSlice.ParseId("0123456789abcdeg"));
        ulong[] made = [.. Enumerable.Range(0, 32).Select(_ => SpriteSlice.NewId())];
        Assert.DoesNotContain(0ul, made);
        Assert.Equal(32, made.Distinct().Count());

        // And the world takes them, or refuses what is not, keeping what it had.
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        world.UseSpriteSheet(Coins, json);
        Assert.Equal(AbyssStatus.InvalidSpriteSheet, Assert.Throws<AbyssException>(() => world.UseSpriteSheet(Coins, """{"size":[0,0]}""")).Status);
        world.UseSpriteSheet(Coins, null);
    }

    /// <summary>
    /// A game played from its folders tells its world every Sprite's slices its sidecars keep, a
    /// scene's sprite drawing its slice; an image that is not a Sprite, or is whole, tells none, and
    /// slices that cannot be used are said.
    /// </summary>
    [Fact]
    public void AGameFromItsFoldersDrawsItsSlices()
    {
        var database = AssetDatabase.Open(_root);
        Tga(Path.Combine(_root, "sprites", "plain.tga"), 8, 8, (_, _) => true);
        database.Set(Coins, database.SettingsOf(Coins) with { TextureType = ImportTextureType.Sprite });
        database.SetSprites(Coins, new SpriteSheet(SpriteMode.Multiple, 128, 64, [Gold, Silver]));
        database.SetSprites("sprites/plain.tga", new SpriteSheet(SpriteMode.Multiple, 8, 8, [Gold with { X = 0, Y = 0, Width = 4, Height = 4 }]));

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        Assert.Empty(SpriteSheet.UseAll(world, AssetDatabase.Open(_root)));
        ComponentId sprite = world.ComponentByName("Sprite")!.Value;
        ulong entity = Spawned(world);
        Assert.True(world.AddComponent(entity, sprite));
        world.SetChoice(entity, sprite, "image", $$"""{"image":"{{Coins}}","slice":"{{Silver.IdText}}"}""");
        AssertNear(new Vector2(0.2f, 0.2f), world.SpriteSize(entity)!.Value);

        // An image that is not a Sprite is told no slices: its sprite waits for them, drawing it
        // whole, and keeps the slice it asked for.
        world.SetChoice(entity, sprite, "image", $$"""{"image":"sprites/plain.tga","slice":"{{Gold.IdText}}"}""");
        Assert.Contains(Gold.IdText, world.ChoicesIn(entity, sprite)["image"], StringComparison.Ordinal);
        Assert.NotEqual(new Vector2(4, 4), world.SpriteSize(entity));

        // A slice whose border is wider than it cannot be used, and says so.
        database.SetSprites(Coins, new SpriteSheet(SpriteMode.Multiple, 128, 64, [Gold with { Border = new Vector4(30, 0, 30, 0) }]));
        string problem = Assert.Single(SpriteSheet.UseAll(world, AssetDatabase.Open(_root)));
        Assert.StartsWith("sprites/coins.tga's slices could not be used", problem, StringComparison.Ordinal);
    }

    /// <summary>
    /// Automatic: the islands of what is not clear, in rows from the top, each from the left, and
    /// the image's size; a file that is not an image refused. And the source as the Sprite Editor
    /// draws it: as it is, its alpha its own, made smaller to fit.
    /// </summary>
    [Fact]
    public void AnImageFileIsReadForItsIslandsAndItsPicture()
    {
        string file = Path.Combine(_root, "sprites", "coins.tga");
        (IReadOnlyList<(int X, int Y, int Width, int Height)> islands, int width, int height) = SpriteSheet.Islands(file, 4);
        Assert.Equal((128, 64), (width, height));
        Assert.Equal([(6, 6, 20, 20), (38, 6, 20, 20), (70, 6, 20, 20), (102, 6, 20, 20), (6, 38, 20, 20), (38, 38, 20, 20)], islands);
        Assert.DoesNotContain(SpriteSheet.Islands(file, 30).Islands, island => island.Width < 30 && island.Height < 30);

        SourcePicture whole = TextureImporter.Source(file, 4096);
        Assert.Equal((128u, 64u, 128u, 64u), (whole.Width, whole.Height, whole.SourceWidth, whole.SourceHeight));
        Assert.Equal(128 * 64 * 4, whole.Pixels.Length);
        Assert.Equal(0, whole.Pixels[3]);
        Assert.Equal([230, 180, 60, 255], whole.Pixels[(((8 * 128) + 8) * 4)..(((8 * 128) + 8) * 4 + 4)]);

        SourcePicture small = TextureImporter.Source(file, 32);
        Assert.Equal((32u, 16u, 128u), (small.Width, small.Height, small.SourceWidth));

        string text = Path.Combine(_root, "sprites", "not.png");
        File.WriteAllText(text, "not an image");
        Assert.Equal(AbyssStatus.InvalidImage, Assert.Throws<AbyssException>(() => SpriteSheet.Islands(text, 4)).Status);
        Assert.Equal(AbyssStatus.InvalidImage, Assert.Throws<AbyssException>(() => TextureImporter.Source(text, 64)).Status);
    }

    /// <summary>Two sizes the same but for what a float leaves over.</summary>
    private static void AssertNear(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < 1e-5f, $"{actual}, not {expected}");
}
