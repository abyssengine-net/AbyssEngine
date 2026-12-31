using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>How a test's picture font is imported.</summary>
[ImportSettings]
public partial struct PictureFontSettings
{
    /// <summary>Whether its letters are all tinted.</summary>
    public bool TintAll = false;

    /// <summary>How far apart its letters stand, added to each advance.</summary>
    public int Spacing = 1;

    /// <summary>As it starts.</summary>
    public PictureFontSettings()
    {
    }
}

/// <summary>
/// An importer of a test's picture font: a <c>.pic</c> names its page, beside it, whose first 8 x 8 is A,
/// white, and whose next is B, red.
/// </summary>
[Imports(".pic", Version = 2, Title = "Picture Font")]
public sealed class PictureFontImporter : FileImporter<PictureFontSettings>
{
    /// <inheritdoc/>
    public override void Import(ImportContext context, in PictureFontSettings settings)
    {
        string page = context.ReadText().Trim();
        var font = new ImageFont("Picture Test", size: 16, ascent: 12, descent: 4);
        int at = font.Page(context.Beside(page));
        bool? tinted = settings.TintAll ? true : null;
        font.Letter('A', at, 0, 0, 8, 8, 0, 10, 8 + settings.Spacing, tinted);
        font.Letter('B', at, 8, 0, 8, 8, 0, 10, 8 + settings.Spacing, tinted);
        font.Letter(' ', at, 0, 0, 0, 0, 0, 0, 5);
        font.Kerning('A', 'B', -1);
        context.Warn("this test font has two letters");
        context.AddFont("Font", font);
    }
}

/// <summary>
/// An importer of a test's sprite sheet: a <c>.sheet</c> names its page beside it, which it makes an
/// image of, pixel art, cut into A and B; then a second image of its own pixels, two by two.
/// </summary>
[Imports(".sheet", Title = "Picture Sheet")]
public sealed class PictureSheetImporter : FileImporter
{
    /// <summary>The second image's pixels: red, green, blue and clear white.</summary>
    public static readonly byte[] Tint = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 0];

    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        ImportedImage sheet = context.ReadImage(context.Beside(context.ReadText().Trim()));
        sheet.Filter = ImportFilter.Point;
        sheet.PixelsPerUnit = 16;
        sheet.Slice("A", 0, 0, 8, 8);
        sheet.Slice("B", 8, 0, 8, 8, new System.Numerics.Vector2(0, -0.5f));
        context.AddImage("Sheet", sheet);
        context.AddImage("Tint", new ImportedImage(2, 2, Tint) { Color = ImportColor.Linear });
    }
}

/// <summary>
/// An importer of a test's item table: each line of a <c>.items</c>, <c>Name Price</c>, made a
/// <see cref="TestItem"/> of that label; a line <c>loot</c> made a <see cref="TestLoot"/>, and one
/// <c>holder</c> what no data asset is.
/// </summary>
[Imports(".items", Title = "Item Table")]
public sealed class ItemTableImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        foreach (string line in context.ReadText().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] words = line.Split(' ');
            switch (words[0])
            {
                case "loot":
                    context.AddData("Loot", new TestLoot { Chance = 0.25f });
                    break;
                case "holder":
                    context.AddData("Holder", new TestHolder());
                    break;
                default:
                    context.AddData(words[0], new TestItem { Name = words[0], Price = int.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture) });
                    break;
            }
        }
    }
}

/// <summary>
/// An importer of a test's tones: a quarter of a second of a beep, kept as it is; a hum in stereo,
/// encoded as Vorbis and streamed; and the WAV the <c>.tones</c> names beside it, read and kept as it is.
/// </summary>
[Imports(".tones", Title = "Tones")]
public sealed class ToneImporter : FileImporter
{
    /// <summary>A sine of <paramref name="hertz"/>, a quarter of a second at 8000 frames a second, a sample for each channel.</summary>
    public static float[] Tone(float hertz, int channels)
    {
        float[] samples = new float[2000 * channels];
        for (int at = 0; at < samples.Length; at++)
        {
            samples[at] = 0.5f * MathF.Sin(2f * MathF.PI * hertz * (at / channels) / 8000f);
        }

        return samples;
    }

    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        context.AddSound("Beep", new ImportedSound(8000, 1, Tone(880f, 1)));
        context.AddSound("Hum", new ImportedSound(8000, 2, Tone(110f, 2)) { Compression = AudioCompression.Vorbis, Quality = 40, LoadType = AudioLoadType.Streaming });
        context.AddSound("Copied", ImportedSound.Read(context.Beside(context.ReadText().Trim())));
    }
}

/// <summary>
/// An importer of a test's rocks: a quad made a mesh with its normals worked out and its corners
/// colored; a triangle given its own normals; a stone material of the standard surface, its color
/// and roughness set, its color texture an image beside it and tinted by vertex colors; and a
/// material running a game's shader.
/// </summary>
[Imports(".rocks", Title = "Rocks")]
public sealed class RockImporter : FileImporter
{
    /// <summary>The shader the second material runs.</summary>
    public static readonly ShaderAddress Glow = new("glow.wesl", "0123456789abcdef0123456789abcdef");

    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        Vector3[] quad = [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)];
        context.AddMesh("Slab", new ImportedMeshData(quad, [0, 1, 2, 0, 2, 3]) { Colors = [Vector4.One, Vector4.One, Vector4.One, Vector4.One] });
        context.AddMesh("Shard", new ImportedMeshData(quad[..3], [0, 1, 2]) { Normals = [Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ], Uvs = [Vector2.Zero, Vector2.UnitX, Vector2.One] });
        var stone = new ImportedMaterial { VertexColors = true };
        stone.Set(Shaders.Standard.Color, new Color(0.5f, 0.25f, 0f));
        stone.Set(Shaders.Standard.Roughness, 0.75f);
        stone.SetTexture(StandardTexture.Color, "textures/stone.png");
        context.AddMaterial("Stone", stone);
        var glow = new ImportedMaterial(Glow);
        glow.Set(ShaderParameter<float>.Of("speed"), 2f);
        glow.SetTexture(ShaderTexture.Of("noise"), context.Path + "#Noise");
        context.AddMaterial("Glow", glow);
    }
}

/// <summary>A hero's crest, a component of a test's game a prefab an importer makes carries.</summary>
[AbyssComponent]
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public partial struct Crest
{
    /// <summary>How high it ranks.</summary>
    public int Rank;

    /// <summary>How brightly it shines.</summary>
    public float Shine;
}

/// <summary>
/// An importer of a test's heroes: a sheet of two frames, a walk of them that loops and steps
/// halfway, and the hero as a prefab - a body under its root and a badge on it, an instance of a
/// prefab of the game's carrying a crest.
/// </summary>
[Imports(".heroes", Title = "Heroes")]
public sealed class HeroImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        var sheet = new ImportedImage(4, 2, new byte[4 * 2 * 4]);
        sheet.Slice("Walk0", 0, 0, 2, 2);
        sheet.Slice("Walk1", 2, 0, 2, 2);
        context.AddImage("Sheet", sheet);

        var walk = new AnimationClipDocument { Samples = 10, Loop = true };
        walk.Frames.Add(context.Frame(0f, "Sheet", "Walk0"));
        walk.Frames.Add(context.Frame(0.1f, "Sheet", "Walk1"));
        walk.Events.Add(new ClipEvent(0.1f, "Step", "{}"));
        context.AddClip("Walk", walk);

        context.AddPrefab("Hero", Hero());
    }

    /// <summary>The hero: its body, placed and drawn with the file's own mesh, a badge on it carrying a crest, and a second body.</summary>
    public static ImportedPrefab Hero()
    {
        var hero = new ImportedPrefab("Hero");
        PrefabEntity body = hero.Spawn("Body");
        hero.Set(body, new Transform { Translation = new Vector3(0f, 1f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One });
        hero.SetMesh(body, "#Body");
        PrefabEntity badge = hero.Instance("props/badge.prefab", body);
        hero.Set(badge, new Crest { Rank = 3, Shine = 0.5f });
        hero.Spawn("Body");
        return hero;
    }
}

/// <summary>An importer whose import fails, as one reading a file it cannot does.</summary>
[Imports(".broken")]
public sealed class BrokenImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context) => throw new InvalidDataException("not a font this reads");
}

/// <summary>
/// The importers of files packages and games declare: registered by a schedule and let go of with it,
/// run off the frame as the editor asks, a font made of what they describe, written where the editor
/// keeps it; their settings read from and written to a file's sidecar.
/// </summary>
public sealed class FileImporterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-file-importers-{Guid.NewGuid():N}");

    public FileImporterTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "fonts"));
        File.WriteAllText(Path.Combine(_root, "assets", "fonts", "test.pic"), "test-page.png\n");
        File.WriteAllBytes(Path.Combine(_root, "assets", "fonts", "test-page.png"), Page());
        File.WriteAllText(Path.Combine(_root, "assets", "fonts", "test.broken"), "?");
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

    /// <summary>
    /// A font is described as the engine makes it: its pages by their paths, each once; its letters
    /// where they are; its kerning. A page it has not is refused for a letter with a picture, and a
    /// size past a byte.
    /// </summary>
    [Fact]
    public void AnImageFontIsDescribedAsTheEngineMakesIt()
    {
        var font = new ImageFont("Pictures", size: 24, ascent: 18, descent: 6) { LineGap = 2 };
        int page = font.Page("C:/pages/one.png");
        Assert.Equal(page, font.Page("c:/PAGES/one.png"));
        font.Letter(0x1F3AE, page, 1, 2, 3, 4, 5, 6, 7, tinted: false);
        font.Letter(' ', 9, 0, 0, 0, 0, 0, 0, 4);
        font.Kerning('A', 'V', -2);
        Assert.Equal(2, font.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => font.Letter('B', 3, 0, 0, 2, 2, 0, 0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ImageFont("Too Big", 256, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ImageFont("Nothing", 0, 1, 1));

        using JsonDocument spec = JsonDocument.Parse(font.Spec());
        JsonElement root = spec.RootElement;
        Assert.Equal("Pictures", root.GetProperty("family").GetString());
        Assert.Equal(24, root.GetProperty("size").GetInt32());
        Assert.Equal(2, root.GetProperty("lineGap").GetInt32());
        Assert.Equal(["C:/pages/one.png"], root.GetProperty("pages").EnumerateArray().Select(each => each.GetString()));
        JsonElement icon = root.GetProperty("letters")[0];
        Assert.Equal(0x1F3AE, icon.GetProperty("character").GetInt32());
        Assert.False(icon.GetProperty("tint").GetBoolean());
        Assert.False(root.GetProperty("letters")[1].TryGetProperty("tint", out _), "the engine says, by its pixels");
        Assert.Equal([65, 86, -2], root.GetProperty("kerning")[0].EnumerateArray().Select(each => each.GetInt32()));
    }

    /// <summary>
    /// An importer is registered by its schedule, by its class, as its attribute says, its title in
    /// words where it says none; its settings described; and let go of with its schedule. A class with
    /// no attribute, or settings no generator described, is refused.
    /// </summary>
    [Fact]
    public void AnImporterIsRegisteredByItsSchedule()
    {
        using World world = World.Create();
        PictureFontSettings.Register(world);
        int before = world.ImportersVersion;
        var schedule = new Schedule(world);
        schedule.ImportFiles<PictureFontImporter>().ImportFiles<BrokenImporter>();
        Assert.NotEqual(before, world.ImportersVersion);

        IReadOnlyList<ImporterInfo> importers = world.Importers();
        Assert.Equal(2, importers.Count);
        Assert.Equal(typeof(PictureFontImporter).FullName, importers[0].Name);
        Assert.Equal((".pic", 2, "Picture Font"), (importers[0].Extension, importers[0].Version, importers[0].Title));
        Assert.Equal(typeof(PictureFontImporter).Assembly.GetName().Name, importers[0].Assembly);
        Assert.Equal(["TintAll", "Spacing"], importers[0].Settings!.Fields.Select(field => field.Name));
        Assert.Equal(("Broken Importer", 1), (importers[1].Title, importers[1].Version));
        Assert.Null(importers[1].Settings);

        schedule.Dispose();
        Assert.Empty(world.Importers());

        using World bare = World.Create();
        using var undescribed = new Schedule(bare);
        Assert.Throws<InvalidOperationException>(() => undescribed.ImportFiles<PictureFontImporter>());
    }

    /// <summary>
    /// A file is imported off the frame by its importer, as its settings say: what it read beside the
    /// file, what it said, and the font it made, written where the editor keeps it - a font of the
    /// letters described, its white one tinted. One whose importer throws, or none is registered for,
    /// says why and makes nothing.
    /// </summary>
    [Fact]
    public void AFileIsImportedIntoAFont()
    {
        using World world = World.Create();
        PictureFontSettings.Register(world);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<PictureFontImporter>().ImportFiles<BrokenImporter>();
        string cache = Path.Combine(_root, "cache", "imports", "ab");

        FileImportLanded landed = Imported(world, typeof(PictureFontImporter).FullName!, "fonts/test.pic", Settings(tintAll: false), cache);
        Assert.Null(landed.Problem);
        Assert.Equal([Path.GetFullPath(Path.Combine(_root, "assets", "fonts", "test-page.png"))], landed.Reads);
        Assert.Equal(["this test font has two letters"], landed.Warnings);
        ImportedOutput made = Assert.Single(landed.Outputs);
        Assert.Equal(("Font", ImportedKind.Font, Path.Combine(cache, "stem.Font.ttf")), (made.Label, made.Kind, made.Artifact));
        byte[] font = File.ReadAllBytes(made.Artifact);
        Assert.Equal(0x00010000u, BinaryPrimitives.ReadUInt32BigEndian(font));
        Assert.Equal([1], TintedGlyphs(font));

        FileImportLanded all = Imported(world, typeof(PictureFontImporter).FullName!, "fonts/test.pic", Settings(tintAll: true), cache);
        Assert.Equal([1, 2], TintedGlyphs(File.ReadAllBytes(all.Outputs[0].Artifact)));

        FileImportLanded broken = Imported(world, typeof(BrokenImporter).FullName!, "fonts/test.broken", [], cache);
        Assert.Equal("not a font this reads", broken.Problem);
        Assert.Empty(broken.Outputs);

        FileImportLanded nobody = Imported(world, "Acme.Gone", "fonts/test.pic", [], cache);
        Assert.Contains("no importer called Acme.Gone", nobody.Problem, StringComparison.Ordinal);

        File.Delete(Path.Combine(_root, "assets", "fonts", "test-page.png"));
        FileImportLanded unpaged = Imported(world, typeof(PictureFontImporter).FullName!, "fonts/test.pic", Settings(tintAll: false), cache);
        Assert.Contains("test-page.png", unpaged.Problem, StringComparison.Ordinal);
        Assert.Single(unpaged.Reads);
    }

    /// <summary>
    /// A file is imported into images, in the order its importer made them: each kept as a PNG, imported
    /// as a texture with the settings it was given, and described beside it - its size, those settings,
    /// and a sprite sheet's slices, whose identities are their names', the same at every import.
    /// </summary>
    [Fact]
    public void AFileIsImportedIntoImages()
    {
        File.WriteAllText(Path.Combine(_root, "assets", "fonts", "test.sheet"), "test-page.png\n");
        using World world = World.Create();
        using var schedule = new Schedule(world);
        schedule.ImportFiles<PictureSheetImporter>();
        string cache = Path.Combine(_root, "cache", "imports", "cd");

        FileImportLanded landed = Imported(world, typeof(PictureSheetImporter).FullName!, "fonts/test.sheet", [], cache);
        Assert.Null(landed.Problem);
        Assert.Equal(
            [("Sheet", ImportedKind.Image, Path.Combine(cache, "stem.Sheet.ktx2")), ("Tint", ImportedKind.Image, Path.Combine(cache, "stem.Tint.ktx2"))],
            landed.Outputs.Select(made => (made.Label, made.Kind, made.Artifact)));
        Assert.All(landed.Outputs, made => Assert.True(new FileInfo(made.Artifact).Length > 0, made.Artifact));

        ImportedImageInfo sheet = ImportedImageInfo.Read(File.ReadAllText(Path.Combine(cache, "stem.Sheet.image.json")), "fonts/test.sheet#Sheet")!;
        Assert.Equal((16, 8, ImportFilter.Point, ImportTextureType.Sprite, 16f), (sheet.Width, sheet.Height, sheet.Settings.Filter, sheet.Settings.TextureType, sheet.Sheet.PixelsPerUnit));
        Assert.Equal(
            [("A", 0, 0, 8, 8, 0f), ("B", 8, 0, 8, 8, -0.5f)],
            sheet.Sheet.Slices.Select(slice => (slice.Name, slice.X, slice.Y, slice.Width, slice.Height, slice.Pivot.Y)));
        Assert.Equal([ImportedImage.IdOf("A"), ImportedImage.IdOf("B")], sheet.Sheet.Slices.Select(slice => slice.Id));
        Assert.Contains("\"slices\"", sheet.SheetJson, StringComparison.Ordinal);

        ImportedImageInfo tint = ImportedImageInfo.Read(File.ReadAllText(Path.Combine(cache, "stem.Tint.image.json")), "fonts/test.sheet#Tint")!;
        Assert.Equal((2, 2, ImportColor.Linear, ImportTextureType.Default), (tint.Width, tint.Height, tint.Settings.Color, tint.Settings.TextureType));
        Assert.Empty(tint.Sheet.Slices);
        Assert.Equal(PictureSheetImporter.Tint, ImportedImage.Read(Path.Combine(cache, "stem.Tint.png")).Pixels);

        FileImportLanded again = Imported(world, typeof(PictureSheetImporter).FullName!, "fonts/test.sheet", [], Path.Combine(_root, "cache", "imports", "ef"));
        ImportedImageInfo reimported = ImportedImageInfo.Read(File.ReadAllText(Path.Combine(_root, "cache", "imports", "ef", "stem.Sheet.image.json")), "fonts/test.sheet#Sheet")!;
        Assert.Null(again.Problem);
        Assert.Equal(sheet.Sheet.Slices.Select(slice => slice.Id), reimported.Sheet.Slices.Select(slice => slice.Id));
        Assert.Null(ImportedImageInfo.Read("{}", "fonts/test.sheet#Sheet"));
    }

    /// <summary>
    /// A file is imported into meshes and materials: each mesh a mesh file holding it alone under its
    /// label, its normals worked out where it gave none, with its corners and triangles kept beside
    /// it; each material a material file of the standard surface, by the file's names for its values
    /// and textures, or of the shader its key names, by the shader's.
    /// </summary>
    [Fact]
    public void AFileIsImportedIntoMeshesAndMaterials()
    {
        File.WriteAllText(Path.Combine(_root, "assets", "fonts", "test.rocks"), "two rocks\n");
        using World world = World.Create();
        using var schedule = new Schedule(world);
        schedule.ImportFiles<RockImporter>();
        string cache = Path.Combine(_root, "cache", "imports", "me");

        FileImportLanded landed = Imported(world, typeof(RockImporter).FullName!, "fonts/test.rocks", [], cache);
        Assert.Null(landed.Problem);
        Assert.Equal(
            [("Slab", ImportedKind.Mesh, "stem.Slab.abymesh"), ("Shard", ImportedKind.Mesh, "stem.Shard.abymesh"), ("Stone", ImportedKind.Material, "stem.Stone.mat"), ("Glow", ImportedKind.Material, "stem.Glow.mat")],
            landed.Outputs.Select(made => (made.Label, made.Kind, Path.GetFileName(made.Artifact))));

        ImportedMesh slab = Assert.Single(ModelImporter.Contents(Path.Combine(cache, "stem.Slab.abymesh")));
        Assert.Equal("Slab", slab.Label);
        Assert.Contains("normal", slab.Streams);
        Assert.Contains("color", slab.Streams);
        Assert.Equal(new ImportedMeshInfo(4, 2), ImportedMeshInfo.Read(File.ReadAllText(Path.Combine(cache, "stem.Slab.mesh.json"))));
        ImportedMesh shard = Assert.Single(ModelImporter.Contents(Path.Combine(cache, "stem.Shard.abymesh")));
        Assert.Equal(3U, shard.Vertices);

        using (JsonDocument stone = JsonDocument.Parse(File.ReadAllText(Path.Combine(cache, "stem.Stone.mat"))))
        {
            JsonElement root = stone.RootElement;
            Assert.Equal("standard", root.GetProperty("shader").GetString());
            Assert.Equal([0.5, 0.25, 0, 1], root.GetProperty("values").GetProperty("base_color").EnumerateArray().Select(part => part.GetDouble()));
            Assert.Equal(0.75, root.GetProperty("values").GetProperty("perceptual_roughness").GetDouble());
            Assert.Equal("textures/stone.png", root.GetProperty("textures").GetProperty("base_color").GetString());
            Assert.True(root.GetProperty("values").GetProperty("vertex_colors").GetBoolean());
        }

        using (JsonDocument glow = JsonDocument.Parse(File.ReadAllText(Path.Combine(cache, "stem.Glow.mat"))))
        {
            JsonElement root = glow.RootElement;
            Assert.Equal(("shaders/glow.wesl", "0123456789abcdef0123456789abcdef"), (root.GetProperty("shader").GetString(), root.GetProperty("ids").GetProperty("shader").GetString()));
            Assert.Equal(2, root.GetProperty("values").GetProperty("speed").GetDouble());
            Assert.Equal("fonts/test.rocks#Noise", root.GetProperty("textures").GetProperty("noise").GetString());
        }
    }

    /// <summary>A mesh is refused no corners, indices that are not whole triangles or that name no corner, and normals, texture coordinates or colors not one for each corner; a material running a shader refuses the standard surface's textures and its vertex colors switch.</summary>
    [Fact]
    public void AMeshAndAMaterialAnImporterMakesAreRefusedWhatTheyCannotBe()
    {
        Assert.Throws<ArgumentException>(() => new ImportedMeshData([], []));
        Assert.Throws<ArgumentException>(() => new ImportedMeshData([Vector3.Zero], [0, 0]));
        Assert.Throws<ArgumentException>(() => new ImportedMeshData([Vector3.Zero], [0, 0, 1]));
        var uneven = new ImportedMeshData([Vector3.Zero, Vector3.UnitX, Vector3.UnitY], [0, 1, 2]) { Uvs = [Vector2.Zero] };
        Assert.Throws<ArgumentException>(() => uneven.Write("Uneven", Path.Combine(_root, "uneven.abymesh")));
        Assert.Throws<InvalidOperationException>(() => new ImportedMaterial(RockImporter.Glow).SetTexture(StandardTexture.Color, "textures/stone.png"));
        Assert.Throws<InvalidOperationException>(() => new ImportedMaterial(RockImporter.Glow) { VertexColors = true });
    }

    /// <summary>
    /// A file is imported into a clip and a prefab: the clip a clip file whose frames name the import's
    /// own image and its slices by their names' identities; the prefab not written as the import runs,
    /// but handed back to be built where the game's components are.
    /// </summary>
    [Fact]
    public void AFileIsImportedIntoAClipAndAPrefab()
    {
        File.WriteAllText(Path.Combine(_root, "assets", "fonts", "test.heroes"), "a hero\n");
        using World world = World.Create();
        using var schedule = new Schedule(world);
        schedule.ImportFiles<HeroImporter>();
        string cache = Path.Combine(_root, "cache", "imports", "he");

        FileImportLanded landed = Imported(world, typeof(HeroImporter).FullName!, "fonts/test.heroes", [], cache);
        Assert.Null(landed.Problem);
        Assert.Equal(
            [("Sheet", ImportedKind.Image, "stem.Sheet.ktx2"), ("Walk", ImportedKind.Clip, "stem.Walk.anim"), ("Hero", ImportedKind.Prefab, "stem.Hero.prefab")],
            landed.Outputs.Select(made => (made.Label, made.Kind, Path.GetFileName(made.Artifact))));

        AnimationClipDocument walk = AnimationClipDocument.Parse(File.ReadAllText(Path.Combine(cache, "stem.Walk.anim")));
        Assert.True(walk.Loop);
        Assert.Equal(
            [(0f, "fonts/test.heroes#Sheet", (ulong?)ImportedImage.IdOf("Walk0")), (0.1f, "fonts/test.heroes#Sheet", ImportedImage.IdOf("Walk1"))],
            walk.Frames.Select(frame => (frame.Time, frame.Image, frame.Slice)));
        Assert.Equal("Step", Assert.Single(walk.Events).Type);

        Assert.False(File.Exists(Path.Combine(cache, "stem.Hero.prefab")));
        Assert.Equal(["Hero"], landed.Prefabs.Keys);
    }

    /// <summary>
    /// A prefab an importer made is built in a world as game code makes entities and written as a prefab's
    /// file: its root, what is under it, each placed, drawn and carrying what it was given, an instance a
    /// reference to its prefab with what was set on it laid over it. Its entities' identities come of the
    /// names on the way to them, the same however often it is built, and nothing built is left in the world.
    /// </summary>
    [Fact]
    public void APrefabAnImporterMadeIsBuiltAsGameCodeMakesEntities()
    {
        string assets = Path.Combine(_root, "assets");
        File.WriteAllText(Path.Combine(assets, "fonts", "test.heroes"), "a hero\n");
        AssetDatabase database = AssetDatabase.Open(assets);
        Assert.True(database.SetMade("fonts/test.heroes", [new MadeAsset("Hero", ImportedKind.Prefab)]));
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        Crest.Register(world);
        int before = world.EntityCount;

        string artifact = Path.Combine(_root, "cache", "imports", "he", "hero.prefab");
        Assert.Equal(4, world.WriteImportedPrefab(HeroImporter.Hero(), "fonts/test.heroes", "Hero", artifact, database));
        Assert.Equal(before, world.EntityCount);
        SceneDocument hero = SceneFile.Read(artifact);

        Assert.Equal(
            [("Hero", (int?)null), ("Body", 0), ("badge", 1), ("Body", 0)],
            hero.Entities.Select(entity => (entity.Name, entity.Parent)).Take(4));
        SceneEntity body = hero.Entities[1];
        Assert.Equal(1.0, body.Components.Single(component => component.Name == "Transform").Fields.Single(field => field.Name == "translation.y").Values[0].Number);
        Assert.Equal("fonts/test.heroes#Body", hero.Assets.Single(asset => asset.Name == body.Mesh).Path);

        SceneEntity badge = hero.Entities[2];
        SceneAsset instanced = hero.Assets.Single(asset => asset.Name == badge.Prefab);
        Assert.Equal((SceneAssetKind.Prefab, "props/badge.prefab"), (instanced.Kind, instanced.Path));
        Assert.Contains(badge.Components, component => component.Name == nameof(Crest));

        Assert.Equal(hero.Entities.Count, hero.Entities.Select(entity => entity.Id).Distinct().Count());
        world.WriteImportedPrefab(HeroImporter.Hero(), "fonts/test.heroes", "Hero", artifact, database);
        Assert.Equal(hero.Entities.Select(entity => entity.Id), SceneFile.Read(artifact).Entities.Select(entity => entity.Id));
    }

    /// <summary>
    /// A file is imported into sounds: samples kept as a 16-bit PCM WAV or encoded as asked, a sound
    /// file read kept as it is, each with how long it is, its rate, its channels and how it is played
    /// kept beside it; and the engine plays each as it is kept.
    /// </summary>
    [Fact]
    public void AFileIsImportedIntoSounds()
    {
        File.WriteAllBytes(Path.Combine(_root, "assets", "fonts", "tone.wav"), new ImportedSound(8000, 1, ToneImporter.Tone(440f, 1)).Wav());
        File.WriteAllText(Path.Combine(_root, "assets", "fonts", "test.tones"), "tone.wav\n");
        using World world = World.Create();
        using var schedule = new Schedule(world);
        schedule.ImportFiles<ToneImporter>();
        string cache = Path.Combine(_root, "cache", "imports", "so");

        FileImportLanded landed = Imported(world, typeof(ToneImporter).FullName!, "fonts/test.tones", [], cache);
        Assert.Null(landed.Problem);
        Assert.Equal(
            [("Beep", ImportedKind.Sound, Path.Combine(cache, "stem.Beep.sound")), ("Hum", ImportedKind.Sound, Path.Combine(cache, "stem.Hum.sound")), ("Copied", ImportedKind.Sound, Path.Combine(cache, "stem.Copied.sound"))],
            landed.Outputs.Select(made => (made.Label, made.Kind, made.Artifact)));
        Assert.Equal([Path.Combine(_root, "assets", "fonts", "tone.wav")], landed.Reads);

        ImportedSoundInfo beep = ImportedSoundInfo.Read(File.ReadAllText(Path.Combine(cache, "stem.Beep.sound.json")))!;
        Assert.Equal((2000UL, 8000U, 1U, AudioLoadType.DecompressOnLoad, AudioCompression.AsEncoded), (beep.Frames, beep.SampleRate, beep.Channels, beep.LoadType, beep.Compression));
        Assert.Equal(0.25, beep.Length.TotalSeconds, 3);
        Assert.Equal("RIFF"u8.ToArray(), File.ReadAllBytes(Path.Combine(cache, "stem.Beep.sound"))[..4]);

        ImportedSoundInfo hum = ImportedSoundInfo.Read(File.ReadAllText(Path.Combine(cache, "stem.Hum.sound.json")))!;
        Assert.Equal((8000U, 2U, AudioLoadType.Streaming, AudioCompression.Vorbis), (hum.SampleRate, hum.Channels, hum.LoadType, hum.Compression));
        Assert.Equal("OggS"u8.ToArray(), File.ReadAllBytes(Path.Combine(cache, "stem.Hum.sound"))[..4]);
        Assert.False(File.Exists(Path.Combine(cache, "stem.Hum.sound.wav")));

        Assert.Equal(File.ReadAllBytes(Path.Combine(_root, "assets", "fonts", "tone.wav")), File.ReadAllBytes(Path.Combine(cache, "stem.Copied.sound")));
        Assert.Null(ImportedSoundInfo.Read("{}"));
    }

    /// <summary>A sound is refused no samples, samples that are not whole frames, a rate or channels it cannot have, a quality out of range, and a file the engine does not play or that is not there.</summary>
    [Fact]
    public void ASoundAnImporterMakesIsRefusedWhatItCannotBe()
    {
        Assert.Throws<ArgumentException>(() => new ImportedSound(8000, 1, []));
        Assert.Throws<ArgumentException>(() => new ImportedSound(8000, 2, new float[3]));
        Assert.Throws<ArgumentException>(() => new ImportedSound(0, 1, new float[4]));
        Assert.Throws<ArgumentException>(() => new ImportedSound(8000, 3, new float[6]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ImportedSound(8000, 1, new float[4]) { Quality = 0 });
        Assert.Throws<ArgumentException>(() => ImportedSound.Read(Path.Combine(_root, "notes.txt")));
        Assert.Throws<FileNotFoundException>(() => ImportedSound.Read(Path.Combine(_root, "gone.ogg")));

        byte[] wav = new ImportedSound(22050, 2, [1f, -1f, 2f, float.NaN]).Wav();
        Assert.Equal((44 + 8, 2, 22050, 22050 * 4), (wav.Length, BitConverter.ToInt16(wav, 22), BitConverter.ToInt32(wav, 24), BitConverter.ToInt32(wav, 28)));
        Assert.Equal([short.MaxValue, (short)-short.MaxValue, short.MaxValue, (short)0], Enumerable.Range(0, 4).Select(at => BitConverter.ToInt16(wav, 44 + (at * 2))));
    }

    /// <summary>
    /// A file is imported into data assets: each kept as a data asset's file is, of its kind, its fields
    /// as they were added; an import making one of a kind no script declares as a data asset fails,
    /// saying so, and a label is refused where the file makes something of it already.
    /// </summary>
    [Fact]
    public void AFileIsImportedIntoDataAssets()
    {
        File.WriteAllText(Path.Combine(_root, "assets", "fonts", "shop.items"), "Axe 40\nBow 25\nloot\n");
        using World world = World.Create();
        TestItem.Register(world);
        TestLoot.Register(world);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<ItemTableImporter>();
        string cache = Path.Combine(_root, "cache", "imports", "da");

        FileImportLanded landed = Imported(world, typeof(ItemTableImporter).FullName!, "fonts/shop.items", [], cache);
        Assert.Null(landed.Problem);
        Assert.Equal(
            [("Axe", ImportedKind.Data, Path.Combine(cache, "stem.Axe.asset")), ("Bow", ImportedKind.Data, Path.Combine(cache, "stem.Bow.asset")), ("Loot", ImportedKind.Data, Path.Combine(cache, "stem.Loot.asset"))],
            landed.Outputs.Select(made => (made.Label, made.Kind, made.Artifact)));

        DataAssetType item = world.DataAssetTypes().Single(kind => kind.Title == "Test Item");
        string axe = File.ReadAllText(Path.Combine(cache, "stem.Axe.asset"));
        Assert.Equal(item.Name, DataAssetFile.TypeOf(axe));
        byte[] bytes = DataAssetFile.Read(item, axe, "fonts/shop.items#Axe").Bytes;
        TestItem read = System.Runtime.InteropServices.MemoryMarshal.Read<TestItem>(bytes);
        Assert.Equal(("Axe", 40), (read.Name.ToString(), read.Price));
        Assert.Equal("Abyss.Core.Tests.TestLoot", DataAssetFile.TypeOf(File.ReadAllText(Path.Combine(cache, "stem.Loot.asset"))));

        File.WriteAllText(Path.Combine(_root, "assets", "fonts", "held.items"), "holder\n");
        FileImportLanded refused = Imported(world, typeof(ItemTableImporter).FullName!, "fonts/held.items", [], Path.Combine(cache, "held"));
        Assert.Empty(refused.Outputs);
        Assert.Contains("TestHolder is no kind of data asset", refused.Problem, StringComparison.Ordinal);

        var context = new ImportContext("fonts/shop.items", Path.Combine(_root, "assets", "fonts", "shop.items"));
        context.AddData("Axe", new TestItem());
        Assert.Throws<ArgumentException>(() => context.AddData("Axe", new TestLoot()));
        Assert.Throws<ArgumentException>(() => context.AddData("an axe", new TestItem()));
    }

    /// <summary>
    /// An image is refused a size of none, pixels that do not fill it, a slice outside it or of a name it
    /// has, a cubemap's type, and once sliced any type but a sprite's; a label is refused where the
    /// file makes something of it already, whatever its kind.
    /// </summary>
    [Fact]
    public void AnImageAnImporterMakesIsRefusedWhatItCannotBe()
    {
        Assert.Throws<ArgumentException>(() => new ImportedImage(0, 2, []));
        Assert.Throws<ArgumentException>(() => new ImportedImage(2, 2, new byte[15]));
        var image = new ImportedImage(4, 4, new byte[64]);
        Assert.Throws<ArgumentException>(() => image.Type = ImportTextureType.Cubemap);
        image.Type = ImportTextureType.NormalMap;
        image.Slice("Left", 0, 0, 2, 4);
        Assert.Equal(ImportTextureType.Sprite, image.Type);
        Assert.Throws<ArgumentException>(() => image.Type = ImportTextureType.Default);
        Assert.Throws<ArgumentException>(() => image.Slice("Left", 2, 0, 2, 4));
        Assert.Throws<ArgumentException>(() => image.Slice("Right", 3, 0, 2, 4));
        Assert.Throws<ArgumentException>(() => image.Slice("Under", 0, -1, 2, 2));
        Assert.Throws<ArgumentException>(() => image.Slice(" ", 0, 0, 2, 2));
        Assert.Single(image.Slices);
        Assert.Throws<AbyssException>(() => ImportedImage.Read(Path.Combine(_root, "assets", "fonts", "test.pic")));

        var context = new ImportContext("art/x.sheet", Path.Combine(_root, "art", "x.sheet"));
        context.AddFont("Made", new ImageFont("Test", 8, 6, 2));
        Assert.Throws<ArgumentException>(() => context.AddImage("Made", image));
        Assert.Throws<ArgumentException>(() => context.AddImage("no spaces", image));
        context.AddImage("Image", image);
        Assert.Equal([("Made", ImportedKind.Font), ("Image", ImportedKind.Image)], context.Made.Select(made => (made.Label, made.Kind)));
    }

    /// <summary>
    /// A file's settings are kept in its sidecar as their fields, none where they are as they start;
    /// read back over what they start as, what cannot be read said; and kept as the sidecar is
    /// written again for something else.
    /// </summary>
    [Fact]
    public void ImportSettingsAreKeptInTheSidecar()
    {
        using World world = World.Create();
        PictureFontSettings.Register(world);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<PictureFontImporter>();
        SettingsType type = world.Importers()[0].Settings!;

        Assert.Null(ImportSettingsFile.Write(type, type.Start));
        var changed = new PictureFontSettings { TintAll = true, Spacing = 3 };
        string written = ImportSettingsFile.Write(type, System.Runtime.InteropServices.MemoryMarshal.AsBytes(new Span<PictureFontSettings>(ref changed)))!;
        Assert.Equal("""{"TintAll":1,"Spacing":3}""", written);

        AssetDatabase database = AssetDatabase.Open(Path.Combine(_root, "assets"));
        Assert.Null(database.ImporterSettingsOf("fonts/test.pic"));
        Assert.True(database.SetImporterSettings("fonts/test.pic", written));
        Assert.True(database.SetAddress("fonts/test.pic", new AssetAddress("Fonts/Test")));
        AssetDatabase reopened = AssetDatabase.Open(Path.Combine(_root, "assets"));
        Assert.Equal(written, reopened.ImporterSettingsOf("fonts/test.pic"));

        (byte[] bytes, IReadOnlyList<string> problems) = ImportSettingsFile.Read(type, """{"Spacing": 7, "Gone": 1, "TintAll": "yes"}""", "fonts/test.pic");
        PictureFontSettings read = System.Runtime.InteropServices.MemoryMarshal.Read<PictureFontSettings>(bytes);
        Assert.Equal((false, 7), (read.TintAll, read.Spacing));
        Assert.Contains(problems, problem => problem.Contains("TintAll", StringComparison.Ordinal));
        Assert.Equal(type.Start, ImportSettingsFile.Read(type, null, "fonts/test.pic").Bytes);
        Assert.Throws<ArgumentException>(() => database.SetImporterSettings("fonts/test.pic", "[1]"));
        Assert.True(reopened.SetImporterSettings("fonts/test.pic", null));
        Assert.Null(AssetDatabase.Open(Path.Combine(_root, "assets")).ImporterSettingsOf("fonts/test.pic"));
    }

    /// <summary>
    /// What an import made is kept in the file's sidecar, which a build elsewhere reads, and gives the file
    /// a key of the kind it made first once it is addressable, as a font file's extension gives it one;
    /// a file whose import made nothing yet has none.
    /// </summary>
    [Fact]
    public void WhatAnImportMadeGivesItsFileAKey()
    {
        File.WriteAllBytes(Path.Combine(_root, "assets", "fonts", "round.ttf"), [0, 1, 0, 0]);
        AssetDatabase database = AssetDatabase.Open(Path.Combine(_root, "assets"));
        Assert.True(database.SetAddress("fonts/test.pic", new AssetAddress("fonts/test")));
        Assert.True(database.SetAddress("fonts/round.ttf", new AssetAddress("fonts/round")));
        Assert.Null(database.KeyOf("fonts/test.pic"));
        Assert.Equal("Addresses.Fonts.Round", database.KeyOf("fonts/round.ttf"));

        Assert.True(database.SetMade("fonts/test.pic", [new MadeAsset("Font", ImportedKind.Font)]));
        Assert.True(database.SetImporterSettings("fonts/test.pic", """{"Spacing":2}"""));
        AssetDatabase reopened = AssetDatabase.Open(Path.Combine(_root, "assets"));
        Assert.Equal([new MadeAsset("Font", ImportedKind.Font)], reopened.MadeOf("fonts/test.pic"));
        Assert.Equal("""{"Spacing":2}""", reopened.ImporterSettingsOf("fonts/test.pic"));
        Assert.Equal("Addresses.Fonts.Test", reopened.KeyOf("fonts/test.pic"));
    }

    /// <summary>The settings' bytes for a picture font, tinting all its letters or by their pixels.</summary>
    private static byte[] Settings(bool tintAll)
    {
        var settings = new PictureFontSettings { TintAll = tintAll };
        return System.Runtime.InteropServices.MemoryMarshal.AsBytes(new Span<PictureFontSettings>(ref settings)).ToArray();
    }

    /// <summary>Imports a file of the assets, and waits for what it came to: the world stays on the test's thread.</summary>
    private FileImportLanded Imported(World world, string importer, string path, byte[] settings, string cache)
    {
        FileImportLanded? landed = null;
        using var done = new ManualResetEventSlim();
        var job = new FileImportJob(importer, path, Path.Combine(_root, "assets", path), settings, cache, "stem");
        world.ImportFile(job, made =>
        {
            landed = made;
            done.Set();
        });
        Assert.True(done.Wait(TimeSpan.FromSeconds(30)), "imported");
        return landed!;
    }

    /// <summary>The glyphs a font's table of the engine's lists as tinted.</summary>
    private static int[] TintedGlyphs(byte[] font)
    {
        int tables = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int at = 0; at < tables; at++)
        {
            int record = 12 + (16 * at);
            if (font.AsSpan(record, 4).SequenceEqual("ABTL"u8))
            {
                int start = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
                int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(start + 2));
                return [.. Enumerable.Range(0, count).Select(index => (int)BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(start + 4 + (2 * index))))];
            }
        }

        return [];
    }

    /// <summary>A 16 x 8 page: its left half white, its right half red, each opaque.</summary>
    private static byte[] Page()
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < 8; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < 16; x++)
            {
                raw.Write(x < 8 ? [255, 255, 255, 200] : [220, 20, 20, 255]);
            }
        }

        using var packed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw.ToArray());
        }

        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, 16);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), 8);
        header[8] = 8;
        header[9] = 6;
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", packed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        png.Write(length);
        byte[] typed = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        png.Write(typed);
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in typed)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        BinaryPrimitives.WriteUInt32BigEndian(length, crc ^ 0xFFFFFFFFu);
        png.Write(length);
    }
}
