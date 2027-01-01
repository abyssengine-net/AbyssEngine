using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Core.Tests;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The packs a build makes: what a project's scenes reach and its addressable assets written into
/// them once its imports are current, the status bar saying how far along it is, what could not go in
/// said, and a world whose folder holds nothing playing a scene of the project from the packs alone.
/// </summary>
/// <remarks>
/// The worlds here have no renderer, so nothing is drawn in them: a test says what was drawn
/// (<see cref="ShaderVariants.Drew"/>), as the world would have, and everything after is real.
/// </remarks>
public sealed class PackBuilderTests : IDisposable
{
    private const string Plain = "plain.wgsl";
    private const string Warm = "MATERIAL_BIND_GROUP=3u WARM";

    private const string PlainText = """
        struct Params {
            @color @default(1, 0, 0, 1) color: vec4<f32>,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

        @fragment
        fn fragment() -> @location(0) vec4<f32> {
            @if(WARM) {
                return params.color * 2.0;
            } @else {
                return params.color;
            }
        }
        """;

    /// <summary>
    /// A pyramid drawn with the model's own material, a pyramid in the material file's, and the
    /// model placed whole as a prefab.
    /// </summary>
    private const string LevelText = """
        {
          "abyssScene": 1,
          "assets": [
            { "name": "shape", "kind": "mesh", "path": "models/pyramid.gltf#Meshes/Pyramid" },
            { "name": "stone", "kind": "material", "path": "models/pyramid.gltf#Materials/Stone" },
            { "name": "rock", "kind": "material", "path": "materials/rock.mat" },
            { "name": "pyramid", "kind": "prefab", "path": "models/pyramid.gltf" }
          ],
          "entities": [
            { "id": 1, "name": "Stony", "mesh": "shape", "material": "stone", "transform": {} },
            { "id": 2, "name": "Rocky", "mesh": "shape", "material": "rock", "transform": { "translation.x": 3 } },
            { "id": 3, "prefab": "pyramid" }
          ]
        }
        """;

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-pack-builder-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public PackBuilderTests()
    {
        foreach (string folder in new[] { "assets/textures", "assets/models", "assets/materials", "assets/scenes", "assets/prefabs", "scripts", "shaders" })
        {
            Directory.CreateDirectory(Path.Combine(_game, folder));
        }

        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(Assets, "textures", "stone.png"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "models", "pyramid.gltf"), Path.Combine(Assets, "models", "pyramid.gltf"));
        File.WriteAllText(Path.Combine(_game, "shaders", Plain), PlainText);
        File.WriteAllText(
            Path.Combine(Assets, "materials", "rock.mat"),
            """{ "abyssMaterial": 1, "shader": "shaders/plain.wgsl", "values": { "color": [0, 1, 0, 1] } }""");
        File.WriteAllText(Path.Combine(Assets, "scenes", "level.scene"), LevelText);
        File.WriteAllText(Path.Combine(Assets, "scenes", "broken.scene"), "{ \"abyssScene\": 1, \"entities\": [ ");
        File.WriteAllText(Path.Combine(Assets, "notes.txt"), "what the game is about");
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(_game);

        new PlayerSettings { Product = "Level" }.Write(_game);
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Packed => Path.Combine(_game, "build", Pack.Main);

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Ready(string assets)
    {
        Directory.CreateDirectory(assets);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>An editor on the game's world, its project browser on the game's folders: which opens the cache.</summary>
    private static EditorViewModel Editor(World world, string assets)
    {
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.ShadersFolder = "shaders";
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts", "shaders"]);
        return editor;
    }

    /// <summary>Lets every import and compile under way land, and the build start and land after them.</summary>
    private static void Built(EditorViewModel editor)
    {
        editor.Textures.Finish();
        editor.Models.Finish();
        editor.Variants.Finish();
        editor.Show();
        editor.Pack.Finish();
    }

    /// <summary>An image entry's KTX2 file, after the six bytes of settings it starts with: its Vulkan format and its width.</summary>
    private static (uint Format, uint Width) Ktx2(byte[] entry) =>
        (BitConverter.ToUInt32(entry, 6 + 12), BitConverter.ToUInt32(entry, 6 + 20));

    /// <summary>
    /// A texture's Android tab shown imports it for a phone in the background, once, and says what it
    /// made, its preview the phone's; a build for Android then takes that import as it is, the two
    /// sharing the cache; and the Default's tab shows the editor's own again.
    /// </summary>
    [Fact]
    public void AnAndroidTabImportsWhatItShowsAndTheBuildTakesIt()
    {
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        editor.Textures.Finish();
        editor.Show();
        AssetDatabase database = editor.Project.Database;
        Assert.True(database.SetAddress("textures/stone.png", new AssetAddress("stone")));
        var import = new ImportViewModel(database, "textures/stone.png", AssetFlavor.Image, editor.Textures);
        Assert.Equal("not imported yet", import.FormatShownOn(TexturePlatform.Android));

        import.ShownOn = TexturePlatform.Android;
        Assert.Equal("importing", import.FormatShownOn(TexturePlatform.Android));
        editor.Textures.Finish();
        editor.Textures.Pump();
        import.Poll();
        Assert.StartsWith("ASTC 6x6 sRGB · 66 × 66 · ", import.FormatShownOn(TexturePlatform.Android), StringComparison.Ordinal);
        Assert.Contains("ASTC 6x6 sRGB", import.PreviewInfo, StringComparison.Ordinal);
        // Drawn larger texel by texel, a whole number of pixels each.
        Assert.Equal((0u, import.Preview!.Width), (import.Preview.Width % 66, import.Preview.Height));

        string imported = editor.Textures.For(TexturePlatform.Android).ArtifactOf(database.IdOf("textures/stone.png"));
        DateTime written = File.GetLastWriteTimeUtc(imported);
        editor.Pack.Start(Packed, textures: TexturePlatform.Android);
        Built(editor);
        Assert.Equal(written, File.GetLastWriteTimeUtc(imported));

        import.ShownOn = null;
        Assert.DoesNotContain("ASTC", import.PreviewInfo, StringComparison.Ordinal);
        Assert.Equal(import.Format, import.FormatShownOn(TexturePlatform.Desktop));
    }

    /// <summary>
    /// A game built for Android ships every texture imported for a phone's GPUs, as ASTC: an image
    /// in the block its Android tab names, and the one a model carries in the one its Compression
    /// picks, 6x6, which grows its 64 texels to 66; each kept in the cache's android folder and not
    /// imported again by the next build. Built for iOS, as ASTC too, but by its own tab, which says
    /// nothing here, so the image takes the block its Compression picks, kept in an ios folder of its
    /// own. Built for the web, an image whose Web tab overrides its Max Size is imported again at it;
    /// and for a desktop, each is the editor's own import, BC.
    /// </summary>
    [Fact]
    public void EachPlatformShipsItsOwnImports()
    {
        const uint Astc6x6Srgb = 166;
        const uint Astc8x8Srgb = 172;
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        editor.Show();
        AssetDatabase database = editor.Project.Database;
        Assert.True(database.SetAddress("textures/stone.png", new AssetAddress("stone")));
        Assert.True(database.SetPlatforms("textures/stone.png", TexturePlatforms.None
            .With(TexturePlatform.Android, new TextureOverride(0, ImportCompression.Default, ImportFormat.Astc8x8))
            .With(TexturePlatform.Web, new TextureOverride(32, ImportCompression.Default))));

        editor.Pack.Start(Packed, textures: TexturePlatform.Android);
        Built(editor);
        Assert.DoesNotContain(editor.Pack.Last!.Notes, note => note.Contains("import", StringComparison.Ordinal));
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal((Astc8x8Srgb, 64u), Ktx2(pack.Read("textures/stone.png")!));
            Assert.Equal((Astc6x6Srgb, 66u), Ktx2(pack.Read("models/pyramid.gltf#Textures/StoneTiles")!));
        }

        PlatformTextures android = editor.Textures.For(TexturePlatform.Android);
        Assert.Equal(Path.Combine(editor.Project.Home, TextureCache.FolderName, "android"), android.Root);
        string imported = android.ArtifactOf(database.IdOf("textures/stone.png"));
        DateTime written = File.GetLastWriteTimeUtc(imported);
        Assert.Equal(ImportedFormat.Astc8x8Srgb, android.Of(database.IdOf("textures/stone.png"))!.Made.Format);

        editor.Pack.Start(Packed, textures: TexturePlatform.Android);
        Built(editor);
        Assert.Equal(written, File.GetLastWriteTimeUtc(imported));

        editor.Pack.Start(Packed, textures: TexturePlatform.IOS);
        Built(editor);
        Assert.DoesNotContain(editor.Pack.Last!.Notes, note => note.Contains("import", StringComparison.Ordinal));
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal((Astc6x6Srgb, 66u), Ktx2(pack.Read("textures/stone.png")!));
            Assert.Equal((Astc6x6Srgb, 66u), Ktx2(pack.Read("models/pyramid.gltf#Textures/StoneTiles")!));
        }

        PlatformTextures ios = editor.Textures.For(TexturePlatform.IOS);
        Assert.Equal(Path.Combine(editor.Project.Home, TextureCache.FolderName, "ios"), ios.Root);
        Assert.Equal(ImportedFormat.Astc6x6Srgb, ios.Of(database.IdOf("textures/stone.png"))!.Made.Format);
        Assert.Equal(written, File.GetLastWriteTimeUtc(imported));

        editor.Pack.Start(Packed, textures: TexturePlatform.Web);
        Built(editor);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(32u, Ktx2(pack.Read("textures/stone.png")!).Width);
            Assert.Equal(64u, Ktx2(pack.Read("models/pyramid.gltf#Textures/StoneTiles")!).Width);
        }

        editor.Pack.Start(Packed);
        Built(editor);
        using (Pack pack = Pack.Open(Packed))
        {
            (uint format, uint width) = Ktx2(pack.Read("textures/stone.png")!);
            Assert.Equal(64u, width);
            Assert.InRange(format, 131u, 146u);
        }
    }

    /// <summary>
    /// A game's packs are compressed with LZ4 for speed, its default, and with Zstd for size, for the web whatever
    /// Optimize For says, and for every add-on: smaller, holding the same.
    /// </summary>
    [Fact]
    public void APacksCodecFollowsOptimizeForAndTheWeb()
    {
        Assert.Equal(PackCodec.Lz4, PackBuilder.CodecFor(TexturePlatform.Desktop, BuildOptimization.Speed, addOn: false));
        Assert.Equal(PackCodec.Lz4, PackBuilder.CodecFor(TexturePlatform.Android, BuildOptimization.Speed, addOn: false));
        Assert.Equal(PackCodec.Zstd, PackBuilder.CodecFor(TexturePlatform.IOS, BuildOptimization.Size, addOn: false));
        Assert.Equal(PackCodec.Zstd, PackBuilder.CodecFor(TexturePlatform.Web, BuildOptimization.Speed, addOn: false));
        Assert.Equal(PackCodec.Zstd, PackBuilder.CodecFor(TexturePlatform.Desktop, BuildOptimization.Speed, addOn: true));

        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        editor.Show();
        (PackCodec Codec, long Stored, byte[] Scene) Build(TexturePlatform platform)
        {
            editor.Pack.Start(Packed, textures: platform);
            Built(editor);
            PackMade made = editor.Pack.Last!.Packs[0];
            using Pack pack = Pack.Open(Packed);
            return (made.Codec, made.Written.Stored, pack.Read("scenes/level.scene")!);
        }

        (PackCodec Codec, long Stored, byte[] Scene) fast = Build(TexturePlatform.Desktop);
        Assert.Equal(PackCodec.Lz4, fast.Codec);
        Assert.Equal(PackCodec.Zstd, Build(TexturePlatform.Web).Codec);

        new PlayerSettings { Product = "Level", Optimize = BuildOptimization.Size }.Write(_game);
        (PackCodec Codec, long Stored, byte[] Scene) small = Build(TexturePlatform.Desktop);
        Assert.Equal(PackCodec.Zstd, small.Codec);
        Assert.True(small.Stored < fast.Stored, $"Zstd {small.Stored} bytes, LZ4 {fast.Stored}");
        Assert.Equal(fast.Scene, small.Scene);
    }

    /// <summary>
    /// Building the packs waits for the project's imports, saying so, then writes every asset in the engine's
    /// own forms - an image as its import, a model's meshes and the image it carries, a material
    /// packed, a shader's layout and the variant drawn, a scene as its column image - and says what it
    /// left out: a file no pack holds, a scene that could not be read, an address it cannot keep -
    /// and its catalog: each asset by path and identity, and its address and labels if it has them.
    /// </summary>
    [Fact]
    public void EveryAssetGoesIntoThePackOnceItsImportsAreCurrent()
    {
        LogReader reader = LogReader.FromNow();
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        editor.Variants.Drew([new DrawnVariant(Plain, Warm)]);
        editor.Show();
        Assert.True(editor.Textures.Busy || editor.Models.Busy || editor.Variants.Busy);

        // The stone imported as pixel art, which its entry says to the game that reads it.
        AssetDatabase database = editor.Project.Database;
        Assert.True(database.Set("textures/stone.png", database.SettingsOf("textures/stone.png") with { Filter = ImportFilter.Point }));

        // The model loaded by an address, with a label; the stone by its own; and notes, which no
        // pack holds, ticked as nothing in the editor would.
        Assert.True(database.SetAddress("models/pyramid.gltf", new AssetAddress("pyramid", ["rain"])));
        Assert.True(database.SetAddress("textures/stone.png", new AssetAddress("stone")));
        Assert.True(database.SetAddress("notes.txt", new AssetAddress("notes")));

        editor.Pack.Start(Packed);

        Assert.True(editor.Pack.Busy);
        Assert.Equal("Building pack · waiting for imports", editor.Pack.Status);
        Assert.Equal(0f, editor.Pack.Progress);

        PackBuilt? landed = null;
        editor.Pack.Built += built => landed = built;
        Built(editor);

        Assert.False(editor.Pack.Busy);
        Assert.Null(editor.Pack.Status);
        Assert.Same(editor.Pack.Last, landed);
        PackBuilt made = Assert.IsType<PackBuilt>(landed);
        Assert.Equal(Packed, made.File);
        Assert.False(File.Exists(Packed + ".part"));

        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Image, pack.Find("textures/stone.png").Kind);
            Assert.Equal(PackEntryKind.Mesh, pack.Find("models/pyramid.gltf").Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find("models/pyramid.gltf#Textures/StoneTiles").Kind);
            Assert.Equal(PackEntryKind.Prefab, pack.Find("models/pyramid.gltf" + Pack.ModelPrefabLabel).Kind);
            Assert.Equal(PackEntryKind.Material, pack.Find("materials/rock.mat").Kind);
            Assert.Equal(PackEntryKind.Shader, pack.Find("shaders/plain.wgsl").Kind);
            Assert.Equal(PackEntryKind.Shader, pack.Find("shaders/plain.wgsl#1").Kind);
            Assert.Equal(PackEntryKind.Scene, pack.Find("scenes/level.scene").Kind);
            Assert.Equal(PackEntryKind.None, pack.Find("scenes/broken.scene").Kind);
            Assert.Equal(PackEntryKind.None, pack.Find("notes.txt").Kind);
            Assert.Equal(PackEntryKind.None, pack.Find("shaders/plain.wgsl#2").Kind);
            Assert.Equal(PackEntryKind.ModelDescription, pack.Find("models/pyramid.gltf" + Pack.ModelDescriptionLabel).Kind);

            // The build's settings, each scene with the identity of the file it is.
            Assert.Equal(PackEntryKind.Settings, pack.Find(BuildSettings.PathName).Kind);
            BuildSettings settings = BuildSettings.Parse(System.Text.Encoding.UTF8.GetString(pack.Read(BuildSettings.PathName)!));
            Assert.Equal(new BuildScene("scenes/level.scene", editor.Project.Database.IdOf("scenes/level.scene")), settings.FirstScene);

            // And Player, which a game opens its window with.
            Assert.Equal(PackEntryKind.Settings, pack.Find(PlayerSettings.PathName).Kind);
            Assert.Equal("Level", PlayerSettings.Parse(System.Text.Encoding.UTF8.GetString(pack.Read(PlayerSettings.PathName)!)).Product);

            // The catalog: what it holds, and the model and the stone by address, the model with its label.
            Assert.Equal(PackEntryKind.Catalog, pack.Find(AssetCatalog.PathName).Kind);
            AssetCatalog catalog = AssetCatalog.Read(pack);
            Assert.Equal(
                ["materials/rock.mat", "models/pyramid.gltf", "scenes/level.scene", "textures/stone.png"],
                catalog.Entries.Select(entry => entry.Path));
            Assert.Equal("models/pyramid.gltf", catalog.Addressed("pyramid"));
            Assert.Equal(["models/pyramid.gltf"], catalog.Labeled("rain"));
            Assert.Equal("scenes/level.scene", catalog.PathOf(database.IdOf("scenes/level.scene")));

            // An image's entry starts with the settings it is read with, a byte each, its filter third.
            byte[] stone = Assert.IsType<byte[]>(pack.Read("textures/stone.png"));
            Assert.Equal((byte)ImportFilter.Point, stone[2]);
        }

        PackWritten written = Assert.IsType<PackWritten>(made.Written);
        Assert.Equal(13, written.Entries);
        Assert.Equal(new FileInfo(Packed).Length, written.Stored);
        Assert.True(written.Stored < written.Length, $"{written.Stored} of {written.Length} bytes");
        Assert.Collection(
            made.Notes,
            note => Assert.Equal("notes.txt is addressable and in no pack, so a game cannot load 'notes'", note),
            note => Assert.Equal("left out, as nothing reaches them and they are not addressable: scenes/broken.scene", note));
        Assert.Equal(["scenes/broken.scene"], made.LeftOut);
        Assert.Equal(Packed, Assert.Single(made.Packs).File);
        Assert.Equal((AssetAddress.DefaultGroup, 4, 1), (made.Packs[0].Group, made.Packs[0].Assets, made.Packs[0].Scenes));

        List<LogEntry> said = [];
        reader.Read(said);
        // Its sizes in kilobytes, as small a pack as this is, not megabytes rounded to nothing.
        Assert.Contains(said, entry => entry.Source == "pack" && entry.Severity == LogSeverity.Info
            && System.Text.RegularExpressions.Regex.IsMatch(entry.Message, $@"^built {System.Text.RegularExpressions.Regex.Escape(Packed)}: 13 entries, \d+(\.\d)? KB of \d+(\.\d)? KB, LZ4$"));
        Assert.Contains(said, entry => entry.Source == "pack" && entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("notes.txt", StringComparison.Ordinal));
    }

    /// <summary>
    /// A build refuses an address two files have, and one that is another file's path, as each would
    /// load a file other than the one asked for: no pack is made, and it says which.
    /// </summary>
    [Fact]
    public void AnAddressTwoFilesHaveOrAnotherFilesPathIsRefused()
    {
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        editor.Show();
        AssetDatabase database = editor.Project.Database;
        Assert.True(database.SetAddress("models/pyramid.gltf", new AssetAddress("pyramid")));
        Assert.True(database.SetAddress("textures/stone.png", new AssetAddress("pyramid")));
        Assert.True(database.SetAddress("notes.txt", new AssetAddress("Textures/Stone.png")));

        editor.Pack.Start(Packed);
        Built(editor);

        PackBuilt made = Assert.IsType<PackBuilt>(editor.Pack.Last);
        Assert.Null(made.Written);
        Assert.Equal(
            [
                "the address of notes.txt, 'Textures/Stone.png', is another file's path: give it another",
                "2 files have the address 'pyramid', models/pyramid.gltf, textures/stone.png: give each its own",
            ],
            made.Notes);
        Assert.False(File.Exists(Packed));
    }

    /// <summary>
    /// A world whose folder holds nothing, the pack mounted, plays the scene as it was in the editor:
    /// the model's instance written out, and every pyramid drawn with the pack's mesh - the one
    /// with the model's own material too, which the pack made the scene's own.
    /// </summary>
    /// <summary>
    /// A pack says the engine's modules its scenes need as it writes them, every instance in them
    /// written out: the level's meshes and its model placed whole are 3D, which a scene of a 2D camera
    /// and an emitter drawn flat among sprites is not.
    /// </summary>
    [Fact]
    public void APackSaysWhetherItsScenesDrawIn3D()
    {
        PackMade Packing()
        {
            EditorViewModel editor = Editor(Ready(Assets), Assets);
            editor.Pack.Start(Packed);
            Built(editor);
            return Assert.Single(Assert.IsType<PackBuilt>(editor.Pack.Last).Packs);
        }

        Assert.Equal([EngineModules.ThreeD], Packing().Modules);

        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            """
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Camera", "transform": {}, "components": { "Camera2d": {} } },
                { "id": 2, "name": "Sparks", "transform": {}, "components": { "ParticleEmitter": { "flat": true } } }
              ]
            }
            """);
        PackMade flat = Packing();
        Assert.Empty(flat.Modules);
        Assert.DoesNotContain(EngineModules.ThreeD, EngineModules.Found(new PackBuilt(Packed, null, []) { Packs = [flat] }));
    }

    [Fact]
    public void AWorldWithNothingButThePackPlaysTheScene()
    {
        EditorViewModel editor = Editor(Ready(Assets), Assets);

        // The material file named where it was before it moved, and found by its identity.
        AssetGuid rock = editor.Project.Database.IdOf("materials/rock.mat");
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            LevelText.Replace("\"path\": \"materials/rock.mat\"", $"\"path\": \"materials/old.mat\", \"guid\": \"{rock}\"", StringComparison.Ordinal));

        editor.Variants.Drew([new DrawnVariant(Plain, Warm)]);
        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);

        // What the engine's player makes of it: the pack named, and the scene its build opens.
        PlayerStart start = Player.Plan(Path.Combine(_game, "player"), ["--pack", Packed]);
        Assert.Equal(Packed, start.Pack);
        Assert.Equal("scenes/level.scene", start.Settings.FirstScene?.Path);

        World world = Ready(Path.Combine(_game, "player", "assets"));
        Assert.Equal(12, world.MountPack(Packed));

        SceneId scene = world.SceneLoader.Load(start.Settings.FirstScene!.Path, SceneMode.Additive);
        for (int step = 0; step < 2_000 && world.SceneLoader.StateOf(scene) != SceneState.Active; step++)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(0);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        List<ulong> entities = [.. world.EntitiesIn(scene)];
        Assert.Contains("Stony", entities.Select(world.EntityName));
        Assert.Contains("Rocky", entities.Select(world.EntityName));

        List<MeshId> meshes = [.. entities.Select(world.MeshOf).OfType<(MeshId Mesh, MaterialId Material)>().Select(drawn => drawn.Mesh)];
        Assert.Equal(3, meshes.Count);
        for (int step = 0; step < 2_000 && meshes.Any(mesh => world.StateOf(mesh) != AssetState.Loaded); step++)
        {
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.All(meshes, mesh => Assert.Equal(AssetState.Loaded, world.StateOf(mesh)));

        // The model's material as the scene's own, drawing the image the model carries; the
        // material file's, running the game's shader from its compiled variant.
        MaterialId stony = world.MeshOf(entities.Single(entity => world.EntityName(entity) == "Stony"))!.Value.Material;
        MaterialId rocky = world.MeshOf(entities.Single(entity => world.EntityName(entity) == "Rocky"))!.Value.Material;
        ImageId carried = world.LoadImage("models/pyramid.gltf#Textures/StoneTiles");
        Assert.Equal(carried.Value, world.SpecOf(stony).BaseColorTexture);
        Assert.NotEqual(AssetState.Failed, world.StateOf(carried));
        Assert.NotNull(world.ShaderOf(rocky));

        // And the model's prefab, beside its mesh, which a game makes instances of: built in the
        // world where it was asked to be.
        int before = world.EntityCount;
        PrefabId pyramid = world.LoadPrefab("models/pyramid.gltf");
        for (int step = 0; step < 2_000 && world.StateOf(pyramid) == AssetState.Loading; step++)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(AssetState.Loaded, world.StateOf(pyramid));
        ulong made = world.Instantiate(pyramid, new System.Numerics.Vector3(0f, 5f, 0f), System.Numerics.Quaternion.Identity);
        Assert.NotNull(world.EntityName(made));
        Assert.Equal(new System.Numerics.Vector3(0f, 5f, 0f), Assert.Single(world.Placements([made])).Translation);
        Assert.True(world.EntityCount > before, "the instance is in the world");
    }

    /// <summary>
    /// The image a scene's sprite draws goes into the pack, named where it was before it moved and
    /// found by its identity; and a world with nothing but the pack draws each sprite with what it
    /// drew - that image, and one of the engine's shapes, which no pack holds.
    /// </summary>
    [Fact]
    public void ASpritesImageGoesIntoThePackAndIsDrawnFromIt()
    {
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        AssetGuid stone = editor.Project.Database.IdOf("textures/stone.png");
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Ball", "transform": {}, "components": { "Sprite": { "image": { "shape": "Circle" } } } },
                { "name": "Stone", "transform": {}, "components": { "Sprite": { "image": { "image": "textures/old.png", "guid": "{{stone}}" }, "flip_x": 1 } } }
              ]
            }
            """);

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);

        World world = Ready(Path.Combine(_game, "player", "assets"));
        world.MountPack(Packed);
        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        for (int step = 0; step < 2_000 && world.SceneLoader.StateOf(scene) != SceneState.Active; step++)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(0);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        List<ulong> entities = [.. world.EntitiesIn(scene)];
        ulong ball = entities.Single(entity => world.EntityName(entity) == "Ball");
        ulong drawn = entities.Single(entity => world.EntityName(entity) == "Stone");
        Assert.Equal(world.ImageByName("Circle"), world.SpriteImage(ball));

        ImageId image = world.SpriteImage(drawn)!.Value;
        Assert.Equal("textures/stone.png", world.PathOf(image));
        for (int step = 0; step < 2_000 && world.StateOf(image) == AssetState.Loading; step++)
        {
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(AssetState.Loaded, world.StateOf(image));
    }

    /// <summary>
    /// The texture a scene's particle emitter draws goes into the pack, named where it was before it
    /// moved and found by its identity, the material file another is drawn with, the model a third
    /// draws a mesh of, the texture and material a fourth's trails are drawn with, and those a Trail
    /// and a Line are drawn with, and the tile set a Tilemap's tiles are slices of; a world with
    /// nothing but the pack draws each with what it named.
    /// </summary>
    [Fact]
    public void AParticleEmittersTextureMaterialAndMeshGoIntoThePack()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "effects"));
        File.WriteAllText(Path.Combine(Assets, "effects", "smoke.mat"), """{"abyssMaterial": 1, "shader": "standard"}""");
        File.WriteAllText(Path.Combine(Assets, "effects", "glow.mat"), """{"abyssMaterial": 1, "shader": "standard"}""");
        File.Copy(Path.Combine(Assets, "textures", "stone.png"), Path.Combine(Assets, "textures", "streak.png"));
        File.WriteAllText(Path.Combine(Assets, "effects", "wake.mat"), """{"abyssMaterial": 1, "shader": "standard"}""");
        File.Copy(Path.Combine(Assets, "textures", "stone.png"), Path.Combine(Assets, "textures", "wake.png"));
        File.WriteAllText(Path.Combine(Assets, "effects", "beam.mat"), """{"abyssMaterial": 1, "shader": "standard"}""");
        File.Copy(Path.Combine(Assets, "textures", "stone.png"), Path.Combine(Assets, "textures", "beam.png"));
        File.Copy(Path.Combine(Assets, "textures", "stone.png"), Path.Combine(Assets, "textures", "ground.png"));
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        AssetGuid stone = editor.Project.Database.IdOf("textures/stone.png");
        AssetGuid pyramid = editor.Project.Database.IdOf("models/pyramid.gltf");
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Sparks", "transform": {}, "components": { "ParticleEmitter": { "texture": { "image": "textures/old.png", "guid": "{{stone}}" } } } },
                { "name": "Smoke", "transform": {}, "components": { "ParticleEmitter": { "material": { "material": "effects/smoke.mat" } } } },
                { "name": "Debris", "transform": {}, "components": { "ParticleEmitter": { "render_mode": "Mesh", "mesh": { "mesh": "models/old.gltf#Meshes/Pyramid", "guid": "{{pyramid}}" } } } },
                { "name": "Comet", "transform": {}, "components": { "ParticleEmitter": { "trail_texture": { "image": "textures/streak.png" }, "trail_material": { "material": "effects/glow.mat" } } } },
                { "name": "Boat", "transform": {}, "components": { "Trail": { "texture": { "image": "textures/wake.png" }, "material": { "material": "effects/wake.mat" } } } },
                { "name": "Laser", "transform": {}, "components": { "Line": { "texture": { "image": "textures/beam.png" }, "material": { "material": "effects/beam.mat" } } } },
                { "name": "Ground", "transform": {}, "components": { "Tilemap": { "tileset": { "image": "textures/ground.png" } } } }
              ]
            }
            """);

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal((PackEntryKind.Image, PackEntryKind.Material), (pack.Find("textures/streak.png").Kind, pack.Find("effects/glow.mat").Kind));
            Assert.Equal((PackEntryKind.Image, PackEntryKind.Material), (pack.Find("textures/wake.png").Kind, pack.Find("effects/wake.mat").Kind));
            Assert.Equal((PackEntryKind.Image, PackEntryKind.Material), (pack.Find("textures/beam.png").Kind, pack.Find("effects/beam.mat").Kind));
            Assert.Equal(PackEntryKind.Image, pack.Find("textures/ground.png").Kind);
        }

        World world = Ready(Path.Combine(_game, "player", "assets"));
        world.MountPack(Packed);
        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        for (int step = 0; step < 2_000 && world.SceneLoader.StateOf(scene) != SceneState.Active; step++)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(0);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        ulong sparks = Assert.Single(world.EntitiesIn(scene), entity => world.EntityName(entity) == "Sparks");
        ComponentId emitter = world.ComponentByName(ParticleEmitterEditor.Component)!.Value;
        string texture = world.ChoicesIn(sparks, emitter)[ParticleEmitterEditor.Texture];
        Assert.Contains("\"textures/stone.png\"", texture, StringComparison.Ordinal);
        ulong smoke = Assert.Single(world.EntitiesIn(scene), entity => world.EntityName(entity) == "Smoke");
        Assert.Contains("\"effects/smoke.mat\"", world.ChoicesIn(smoke, emitter)[ParticleEmitterEditor.Material], StringComparison.Ordinal);
        Assert.DoesNotContain("models/pyramid.gltf", editor.Pack.Last.LeftOut);
        ulong debris = Assert.Single(world.EntitiesIn(scene), entity => world.EntityName(entity) == "Debris");
        Assert.Contains("\"models/pyramid.gltf#Meshes/Pyramid\"", world.ChoicesIn(debris, emitter)[ParticleEmitterEditor.Mesh], StringComparison.Ordinal);
        ulong comet = Assert.Single(world.EntitiesIn(scene), entity => world.EntityName(entity) == "Comet");
        Assert.Contains("\"textures/streak.png\"", world.ChoicesIn(comet, emitter)[ParticleEmitterEditor.TrailTexture], StringComparison.Ordinal);
        Assert.Contains("\"effects/glow.mat\"", world.ChoicesIn(comet, emitter)[ParticleEmitterEditor.TrailMaterial], StringComparison.Ordinal);
        ulong boat = Assert.Single(world.EntitiesIn(scene), entity => world.EntityName(entity) == "Boat");
        ComponentId trail = world.ComponentByName(TrailEditor.Component)!.Value;
        Assert.Contains("\"textures/wake.png\"", world.ChoicesIn(boat, trail)[TrailEditor.Texture], StringComparison.Ordinal);
        Assert.Contains("\"effects/wake.mat\"", world.ChoicesIn(boat, trail)[TrailEditor.Material], StringComparison.Ordinal);
        ulong laser = Assert.Single(world.EntitiesIn(scene), entity => world.EntityName(entity) == "Laser");
        ComponentId drawnLine = world.ComponentByName(LineEditor.Component)!.Value;
        Assert.Contains("\"textures/beam.png\"", world.ChoicesIn(laser, drawnLine)[LineEditor.Texture], StringComparison.Ordinal);
        Assert.Contains("\"effects/beam.mat\"", world.ChoicesIn(laser, drawnLine)[LineEditor.Material], StringComparison.Ordinal);
        ulong ground = Assert.Single(world.EntitiesIn(scene), entity => world.EntityName(entity) == "Ground");
        Assert.Contains("\"textures/ground.png\"", world.ChoicesIn(ground, world.ComponentByName("Tilemap")!.Value)["tileset"], StringComparison.Ordinal);
    }

    /// <summary>
    /// The project tells an image imported as a 3D texture from the rest, which a sprite or a material
    /// is given; the one a scene's Fog Volume takes its density from goes into the pack; and a world
    /// with nothing but the pack has it in hand for the scene's box of fog.
    /// </summary>
    [Fact]
    public void AFogVolumesTextureGoesIntoThePackAndAGameHasIt()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "volumes"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(Assets, "volumes", "smoke.png"));
        World made = Ready(Assets);
        EditorViewModel editor = Editor(made, Assets);
        AssetDatabase database = editor.Project.Database;
        database.Set("volumes/smoke.png", database.SettingsOf("volumes/smoke.png") with { Shape = ImportShape.Volume, Columns = 4, Rows = 4 });
        editor.Textures.Applied("volumes/smoke.png", database.SettingsFor("volumes/smoke.png", TexturePlatform.Desktop));
        Assert.Equal(["volumes/smoke.png"], editor.Project.Volumes);
        Assert.Equal(["textures/stone.png"], editor.Project.FlatImages);

        CommandBuffer commands = made.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(made.CreateArchetype(made.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong mist = batch.Entities[0];
        made.Apply(commands);
        made.SetFogVolume(mist, FogVolume.Default with { DensityTexture = made.LoadVolume("volumes/smoke.png") });
        using (FileStream level = File.Create(Path.Combine(Assets, "scenes", "level.scene")))
        {
            SceneJson.Write(SceneFile.Capture(made, [mist]).Document, level);
        }

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Image, pack.Find("volumes/smoke.png").Kind);
        }

        World world = Ready(Path.Combine(_game, "player", "assets"));
        world.MountPack(Packed);
        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);

        // The scene's file is read on another thread, which a busy machine runs late: waited for by the clock.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(30) && world.SceneLoader.StateOf(scene) != SceneState.Active)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        FogVolume fog = world.FogVolumeOf(Assert.Single(world.EntitiesIn(scene)))!.Value;
        Assert.Equal(world.LoadVolume("volumes/smoke.png"), fog.DensityTexture);
        Assert.Equal(AssetState.Loaded, world.StateOf(fog.DensityTexture));
    }

    /// <summary>
    /// The 3D texture a scene's Particle Force Field carries particles along goes into the pack, and a
    /// world with nothing but the pack gives the scene's field it.
    /// </summary>
    [Fact]
    public void AForceFieldsVectorFieldGoesIntoThePackAndAGameHasIt()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "volumes"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(Assets, "volumes", "flow.png"));
        File.WriteAllText(Path.Combine(Assets, "scenes", "level.scene"), """
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Wind", "transform": {}, "components": { "ParticleForceField": { "vector_field": { "image": "volumes/flow.png" } } } }
              ]
            }
            """);
        World made = Ready(Assets);
        EditorViewModel editor = Editor(made, Assets);
        AssetDatabase database = editor.Project.Database;
        database.Set("volumes/flow.png", database.SettingsOf("volumes/flow.png") with { Shape = ImportShape.Volume, Columns = 4, Rows = 4 });
        editor.Textures.Applied("volumes/flow.png", database.SettingsFor("volumes/flow.png", TexturePlatform.Desktop));

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Image, pack.Find("volumes/flow.png").Kind);
        }

        World world = Ready(Path.Combine(_game, "player", "assets"));
        world.MountPack(Packed);
        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);

        // The scene's file is read on another thread, which a busy machine runs late: waited for by the clock.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(30) && world.SceneLoader.StateOf(scene) != SceneState.Active)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        ulong wind = Assert.Single(world.EntitiesIn(scene));
        ComponentId field = world.ComponentByName(ForceFieldEditor.Component)!.Value;
        Assert.Contains("\"volumes/flow.png\"", world.ChoicesIn(wind, field)[ForceFieldEditor.VectorField], StringComparison.Ordinal);
    }

    /// <summary>
    /// The file a scene's Terrain keeps its ground in, made as the editor makes it, and the images its
    /// layers are made of go into the pack, and a world with nothing but the pack reads its ground.
    /// </summary>
    [Fact]
    public void ATerrainsFileAndItsLayersGoIntoThePackAndAGameReadsItsGround()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "ground"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(Assets, "ground", "grass.png"));
        World made = Ready(Assets);
        EditorViewModel editor = Editor(made, Assets);
        AssetDatabase database = editor.Project.Database;
        made.SceneLoader.Database = database;
        made.UseAssetIndex(database);

        // A ramp rising along X, 129 heights a side, put in as another tool's raw heights.
        const int Side = 129;
        var raw = new byte[Side * Side * 2];
        for (int at = 0; at < Side * Side; at++)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(at * 2), (ushort)(at % Side * 65535 / (Side - 1)));
        }

        string heights = Path.Combine(_game, "ramp.raw");
        File.WriteAllBytes(heights, raw);
        SceneLoad loaded = SceneFile.Apply(made, SceneJson.Parse("""
            { "abyssScene": 1, "assets": [], "entities": [ { "name": "Ground", "transform": {}, "components": { "Terrain": {} } } ] }
            """), made.CreateScene("level", "scenes/level.scene"), database, PrefabSource.None);
        editor.Terrains.ImportHeights([loaded.Entities[0]], heights);
        editor.Show();
        const string Ground = "scenes/level/Ground.abyterrain";
        AssetGuid id = database.IdOf(Ground);
        Assert.True(id.Known);

        File.WriteAllText(Path.Combine(Assets, "scenes", "level.scene"), $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                {
                  "name": "Ground",
                  "transform": {},
                  "components": {
                    "Terrain": {
                      "data": { "file": "{{Ground}}", "guid": "{{id}}" },
                      "layers": [ { "color": { "image": "ground/grass.png" } } ]
                    }
                  }
                }
              ]
            }
            """);

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.File, pack.Find(Ground).Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find("ground/grass.png").Kind);
        }

        World world = Ready(Path.Combine(_game, "player", "assets"));
        world.MountPack(Packed);
        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);

        // The scene's file is read on another thread, which a busy machine runs late: waited for by the clock.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(30) && world.SceneLoader.StateOf(scene) != SceneState.Active)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        ulong terrain = Assert.Single(world.EntitiesIn(scene));
        Assert.Equal(100f, world.Terrains.HeightAt(terrain, new System.Numerics.Vector3(250f, 0f, 0f)), 2);
        Assert.Equal(0f, world.Terrains.HeightAt(terrain, new System.Numerics.Vector3(-250f, 0f, 0f)), 2);
    }

    /// <summary>
    /// The project tells an image imported as a Cubemap from the rest, which a sprite or a material
    /// is given; the one a scene's Skybox draws goes into the pack as that cubemap, the light its sky
    /// gives beside it; and a world with nothing but the pack has it in hand for the scene's camera,
    /// the flat image of the same file never asked for.
    /// </summary>
    [Fact]
    public void ASkyboxsCubemapGoesIntoThePackAndAGameHasIt()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "skies"));
        File.WriteAllBytes(Path.Combine(Assets, "skies", "day.hdr"), Hdr(16, 8));
        World made = Ready(Assets);
        EditorViewModel editor = Editor(made, Assets);
        AssetDatabase database = editor.Project.Database;
        Assert.Contains("skies/day.hdr", editor.Project.FlatImages);
        database.Set("skies/day.hdr", database.SettingsOf("skies/day.hdr") with { TextureType = ImportTextureType.Cubemap });

        // As the Inspector applies a change: the import of the flat image still under way, on a busy machine, is not
        // the one that lands.
        editor.Textures.Applied("skies/day.hdr", database.SettingsFor("skies/day.hdr", TexturePlatform.Desktop));
        Assert.Equal(["skies/day.hdr"], editor.Project.Cubemaps);
        Assert.Equal(["textures/stone.png"], editor.Project.FlatImages);
        Assert.True(editor.Project.IsCubemap("skies/day.hdr"));

        CommandBuffer commands = made.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(made.CreateArchetype(made.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong eye = batch.Entities[0];
        made.Apply(commands);
        Assert.True(made.AddComponent(eye, made.ComponentByName("Camera3d")!.Value));
        made.SetSkybox(eye, new CameraSkybox(made.LoadCubemap("skies/day.hdr"), 800f));
        using (FileStream level = File.Create(Path.Combine(Assets, "scenes", "level.scene")))
        {
            SceneJson.Write(SceneFile.Capture(made, [eye]).Document, level);
        }

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Image, pack.Find("skies/day.hdr").Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find("skies/day.hdr#diffuse").Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find("skies/day.hdr#specular").Kind);
        }

        World world = Ready(Path.Combine(_game, "player", "assets"));
        world.MountPack(Packed);
        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);

        // The scene's file and its sky are read on other threads, which a busy machine runs late: waited for by the
        // clock, not by a count of frames.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(30) && world.SceneLoader.StateOf(scene) != SceneState.Active)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        CameraSkybox sky = world.SkyboxOf(Assert.Single(world.EntitiesIn(scene)))!.Value;
        Assert.Equal((800f, 0f), (sky.Brightness, sky.Turn));
        Assert.Equal(world.LoadCubemap("skies/day.hdr"), sky.Image);
        while (waited.Elapsed < TimeSpan.FromSeconds(30) && world.StateOf(sky.Image) == AssetState.Loading)
        {
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(AssetState.Loaded, world.StateOf(sky.Image));
    }

    /// <summary>
    /// A Radiance HDR file <paramref name="width"/> by <paramref name="height"/>, a sky's blue, its
    /// rows written flat, which a reader takes where a row does not start with the run-length mark.
    /// </summary>
    internal static byte[] Hdr(int width, int height)
    {
        byte[] header = System.Text.Encoding.ASCII.GetBytes($"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y {height} +X {width}\n");
        byte[] pixels = new byte[width * height * 4];
        for (int at = 0; at < pixels.Length; at += 4)
        {
            // Red, green and blue over 256, times two to the exponent less 128: 0.75, 1.125, 1.875.
            (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = ((byte)96, (byte)144, (byte)240, (byte)129);
        }

        return [.. header, .. pixels];
    }

    /// <summary>
    /// The UI document a scene's UI Document names goes into the pack, as a prefab is, and the image
    /// one of its elements draws with it, named where it was before it moved; and a world with
    /// nothing but the pack shows it as the game plays, its class made, its text the document's and
    /// its image the file's.
    /// </summary>
    [Fact]
    public void AUiDocumentGoesIntoThePackAndIsShownFromIt()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "ui"));
        AssetGuid stone = AssetDatabase.Open(Assets).IdOf("textures/stone.png");
        var written = System.Text.Json.Nodes.JsonNode.Parse(UiDocumentFiles.New("ui/main menu.ui"))!.AsObject();
        written["entities"]!.AsArray().Add(System.Text.Json.Nodes.JsonNode.Parse(
            $$"""{ "id": 77, "name": "Logo", "parent": 0, "components": { "ImageNode": { "image": { "image": "textures/old.png", "guid": "{{stone}}" } } } }"""));
        string menu = written.ToJsonString();
        File.WriteAllText(Path.Combine(Assets, "ui", "main menu.ui"), menu);
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        AssetGuid document = editor.Project.Database.IdOf("ui/main menu.ui");
        Assert.Contains("ui/main menu.ui", editor.Project.UiDocuments);
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Main Camera", "transform": {}, "components": { "UiDocument": { "document": { "ui": "ui/main menu.ui", "guid": "{{document}}" } } } }
              ]
            }
            """);

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        Assert.DoesNotContain("textures/stone.png", editor.Pack.Last!.LeftOut);

        World world = Ready(Path.Combine(_game, "player", "assets"));
        world.MountPack(Packed);
        Shown? made = null;
        world.Ui.Register(document, () => made = new Shown());
        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        for (int step = 0; step < 2_000 && (world.SceneLoader.StateOf(scene) != SceneState.Active || world.Ui.ShownCount == 0); step++)
        {
            world.SceneLoader.Step();
            world.StepAsync(1f / 60f);
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(0);
        }

        Assert.Equal(1, world.Ui.ShownCount);
        ulong title = SceneJson.Parse(menu).Entities.Single(entity => entity.Name == "Title").Id!.Value;
        Assert.Equal("My Game", made!.ElementOf(title).Text);
        IReadOnlyDictionary<string, string> logo = world.ChoicesIn(made.ElementOf(77).Entity, world.ComponentByName("ImageNode")!.Value);
        Assert.Contains("\"textures/stone.png\"", logo["image"], StringComparison.Ordinal);
    }

    /// <summary>
    /// A file of a package's own kind a scene's reference names goes into the pack as it is, read back
    /// by its identity; one nothing names is not packed, and is said to be left out, as any file nothing
    /// reaches is.
    /// </summary>
    [Fact]
    public void AFileASceneNamesGoesIntoThePackAsItIs()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "nav"));
        File.WriteAllBytes(Path.Combine(Assets, "nav", "ground.baked"), [1, 2, 3, 4]);
        File.WriteAllBytes(Path.Combine(Assets, "nav", "unused.baked"), [5]);
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        AssetGuid ground = editor.Project.Database.IdOf("nav/ground.baked");
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Ground", "transform": {}, "components": { "Surface": { "Baked": { "file": "nav/ground.baked", "guid": "{{ground}}" } } } }
              ]
            }
            """);

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        Assert.Contains("nav/unused.baked", editor.Pack.Last!.LeftOut);
        Assert.DoesNotContain("nav/ground.baked", editor.Pack.Last!.LeftOut);

        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.File, pack.Find("nav/ground.baked").Kind);
            Assert.Equal([1, 2, 3, 4], pack.Read("nav/ground.baked"));
            Assert.Equal(PackEntryKind.None, pack.Find("nav/unused.baked").Kind);
        }

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        Assert.Equal([1, 2, 3, 4], player.ReadFile(new FileRef(ground)));
    }

    /// <summary>
    /// A video a scene's Video Player names goes into the pack as it is, never compressed, and nothing beside it; a
    /// world with nothing but the pack finds it there and reads its length and its sound track from where it is.
    /// </summary>
    [Fact]
    public void AVideoASceneNamesGoesIntoThePackAndIsFoundThere()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "cutscenes"));
        byte[] movie = TestMovies.Header(2.5, "Voices");
        File.WriteAllBytes(Path.Combine(Assets, "cutscenes", "intro.mp4"), movie);
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        AssetGuid intro = editor.Project.Database.IdOf("cutscenes/intro.mp4");
        var level = new SceneDocument();
        level.Entities.Add(new SceneEntity
        {
            Name = "Screen",
            Components =
            [
                new SceneComponent { Name = "Transform", Fields = [] },
                new SceneComponent
                {
                    Name = "VideoPlayer",
                    Fields = [new SceneField("play_on_awake", [0]), SceneField.Referring("video", FieldAsset.Video, intro, "cutscenes/intro.mp4")],
                },
            ],
        });
        using (FileStream written = File.Create(Path.Combine(Assets, "scenes", "level.scene")))
        {
            SceneJson.Write(level, written);
        }

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        PackBuilt made = Assert.IsType<PackBuilt>(editor.Pack.Last);
        Assert.True(made.Written is not null, string.Join("; ", made.Notes));
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(Packed)!, "videos")));
        using (Pack pack = Pack.Open(Packed))
        {
            (PackEntryKind kind, long length) = pack.Find("cutscenes/intro.mp4");
            Assert.Equal((PackEntryKind.Video, movie.LongLength), (kind, length));
            Assert.Equal(movie, pack.Read("cutscenes/intro.mp4"));
        }

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        SceneId scene = player.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(30) && player.SceneLoader.StateOf(scene) != SceneState.Active)
        {
            player.SceneLoader.Step();
            player.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(SceneState.Active, player.SceneLoader.StateOf(scene));
        ulong screen = Assert.Single(player.EntitiesIn(scene));
        for (int tick = 0; tick < 100 && player.Videos.TrackCountOf(screen) == 0; tick++)
        {
            player.RunBevyFrame();
            player.Tick();
        }

        Assert.Equal(2.5, player.Videos.LengthOf(screen), 3);
        VideoTrack voices = Assert.NotNull(player.Videos.TrackOf(screen, 0));
        Assert.Equal(("Voices", "eng", true), (voices.Name, voices.Language, voices.PlaysByDefault));
    }

    /// <summary>
    /// A video ticked Addressable has its sound tracks read into its sidecar as the project is scanned, for its key, and
    /// goes into the pack though no scene names it; a world with nothing but the pack plays it on a Video Player by its
    /// address and finds a track by its key. One in an add-on's group goes into the add-on, which brings it along.
    /// </summary>
    [Fact]
    public void AnAddressableVideoIsPackedAndPlayedByItsKey()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "cutscenes"));
        File.WriteAllBytes(Path.Combine(Assets, "cutscenes", "intro.mp4"), TestMovies.Header(1.5, "Music", "Voices"));
        File.WriteAllBytes(Path.Combine(Assets, "cutscenes", "bonus.mp4"), TestMovies.Header(1, "Music"));
        var groups = new AddressableSettings();
        groups.Add("Extras");
        groups.AddOns.Add("Extras");
        groups.Write(_game);
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        AssetDatabase database = editor.Project.Database;
        Assert.Equal([new VideoTrackName("Music", "eng", true), new VideoTrackName("Voices", "eng", false)], database.VideoTracksOf("cutscenes/intro.mp4"));
        Assert.True(database.SetAddress("cutscenes/intro.mp4", new AssetAddress("intro")));
        Assert.True(database.SetAddress("cutscenes/bonus.mp4", new AssetAddress("bonus", null, "Extras")));
        Assert.Equal("Addresses.Intro", database.KeyOf("cutscenes/intro.mp4"));
        AssetGuid intro = database.IdOf("cutscenes/intro.mp4");

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        PackBuilt made = Assert.IsType<PackBuilt>(editor.Pack.Last);
        Assert.True(made.Written is not null, string.Join("; ", made.Notes));
        Assert.DoesNotContain(made.Notes, note => note.Contains("bonus.mp4", StringComparison.Ordinal));
        using (Pack main = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Video, main.Find("cutscenes/intro.mp4").Kind);
            Assert.Equal(PackEntryKind.None, main.Find("cutscenes/bonus.mp4").Kind);
        }

        PackMade extras = Assert.Single(made.Packs, one => one.AddOn);
        using (Pack addOn = Pack.Open(extras.File))
        {
            Assert.Equal(PackEntryKind.Video, addOn.Find("cutscenes/bonus.mp4").Kind);
        }

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Name = "Screen",
            Components =
            [
                new SceneComponent { Name = "Transform", Fields = [] },
                new SceneComponent { Name = "VideoPlayer", Fields = [new SceneField("play_on_awake", [0])] },
            ],
        });
        ulong screen = SceneFile.Apply(player, document).Entities[0];
        player.Videos.Play(screen, new VideoAddress("intro"));
        for (int tick = 0; tick < 100 && player.Videos.TrackCountOf(screen) == 0; tick++)
        {
            player.RunBevyFrame();
            player.Tick();
        }

        Assert.Equal(1.5, player.Videos.LengthOf(screen), 3);
        VideoTrack voices = Assert.NotNull(player.Videos.TrackOf(screen, new VideoTrackKey("Voices", 1, intro.ToString())));
        Assert.Equal(("Voices", false), (voices.Name, voices.PlaysByDefault));
    }

    /// <summary>
    /// Build Settings shows the scenes a build packs past the ones it ticks, as the build lays its
    /// packs: one a ticked scene names and one a prefab it places names, each by what names it; one
    /// the default group holds, as addressable; one another group holds, with the group; one the list
    /// holds unticked, on its own row; and none that nothing reaches. Worked out again as the list
    /// changes.
    /// </summary>
    [Fact]
    public async Task BuildSettingsShowsTheScenesABuildPacksPastTheTickedOnes()
    {
        const string Room = """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Thief", "transform": {} } ] }""";
        foreach (string room in new[] { "hall", "cellar", "vault", "secret", "attic" })
        {
            File.WriteAllText(Path.Combine(Assets, "scenes", room + ".scene"), Room);
        }

        string Door(string name, string scene, AssetGuid id) =>
            $$"""{ "id": 9, "name": "{{name}}", "transform": {}, "components": { "LevelDoor": { "Next": { "scene": "{{scene}}", "guid": "{{id}}" } } } }""";

        var groups = new AddressableSettings();
        groups.Add("Vaults");
        groups.Write(_game);
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None), new BuildScene("scenes/hall.scene", AssetGuid.None, Enabled: false) } }.Write(_game);

        EditorViewModel editor = Editor(Ready(Assets), Assets);
        AssetDatabase database = editor.Project.Database;
        Assert.True(database.SetAddress("scenes/vault.scene", new AssetAddress("vault", null, "Vaults")));
        Assert.True(database.SetAddress("scenes/secret.scene", new AssetAddress("secret")));
        File.WriteAllText(
            Path.Combine(Assets, "prefabs", "door.prefab"),
            $$"""
            {
              "abyssScene": 1,
              "entities": [ { "id": 1, "name": "Door", "transform": {}, "components": { "LevelDoor": {
                "Next": { "scene": "scenes/cellar.scene", "guid": "{{database.IdOf("scenes/cellar.scene")}}" } } } } ]
            }
            """);
        editor.Project.Rescan();
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [ { "name": "door", "kind": "prefab", "path": "prefabs/door.prefab", "guid": "{{database.IdOf("prefabs/door.prefab")}}" } ],
              "entities": [
                { "id": 1, "prefab": "door" },
                {{Door("Stairs", "scenes/hall.scene", database.IdOf("scenes/hall.scene"))}},
                {{Door("Hatch", "scenes/vault.scene", database.IdOf("scenes/vault.scene"))}},
                {{Door("Panel", "scenes/secret.scene", database.IdOf("scenes/secret.scene"))}}
              ]
            }
            """);
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "hall.scene"),
            $$"""{ "abyssScene": 1, "entities": [ {{Door("Back", "scenes/level.scene", database.IdOf("scenes/level.scene"))}} ] }""");
        editor.Show();

        BuildSettingsViewModel build = editor.BuildSettings;
        build.Reload();
        build.FinishReaching();
        Assert.Equal(["scenes/level.scene", "scenes/hall.scene"], build.Scenes.Select(scene => scene.Path));
        Assert.Equal([null, new ReachedScene("scenes/hall.scene", "scenes/level.scene", null)], build.Scenes.Select(scene => scene.Packed));
        Assert.Equal(
            [
                new ReachedScene("scenes/cellar.scene", "prefabs/door.prefab", null),
                new ReachedScene("scenes/secret.scene", "scenes/level.scene", null),
                new ReachedScene("scenes/vault.scene", "scenes/level.scene", "Vaults"),
            ],
            build.Reached);
        Assert.DoesNotContain(await editor.Pack.ScenesReached(), scene => scene.Path == "scenes/level.scene");

        // The hall ticked in the level's place: the level is packed all the same, as the hall names it.
        build.Toggle(1);
        build.Toggle(0);
        build.FinishReaching();
        Assert.Equal([new ReachedScene("scenes/level.scene", "scenes/hall.scene", null), null], build.Scenes.Select(scene => scene.Packed));

        // Neither ticked: only what a group holds, as addressable.
        build.Toggle(1);
        build.FinishReaching();
        Assert.Equal([null, null], build.Scenes.Select(scene => scene.Packed));
        Assert.Equal([new ReachedScene("scenes/secret.scene", null, null), new ReachedScene("scenes/vault.scene", null, "Vaults")], build.Reached);
    }

    /// <summary>
    /// A scene and a sound clip a ticked scene's component names go into the main pack, though
    /// neither is ticked nor addressable, and a game playing from it loads the scene by the
    /// reference; a scene another group holds stays in that group's pack, and one nothing names is
    /// left out.
    /// </summary>
    [Fact]
    public void TheScenesAndClipsAScenesFieldsNameArePacked()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "audio"));
        File.WriteAllBytes(Path.Combine(Assets, "audio", "creak.wav"), AudioClipTests.Wav(0.25f));
        const string Room = """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Thief", "transform": {} } ] }""";
        File.WriteAllText(Path.Combine(Assets, "scenes", "hall.scene"), Room);
        File.WriteAllText(Path.Combine(Assets, "scenes", "vault.scene"), Room);
        File.WriteAllText(Path.Combine(Assets, "scenes", "attic.scene"), Room);
        var groups = new AddressableSettings();
        groups.Add("Vaults");
        groups.Write(_game);

        EditorViewModel editor = Editor(Ready(Assets), Assets);
        AssetDatabase database = editor.Project.Database;
        Assert.True(database.SetAddress("scenes/vault.scene", new AssetAddress("vault", null, "Vaults")));
        AssetGuid hall = database.IdOf("scenes/hall.scene");
        AssetGuid vault = database.IdOf("scenes/vault.scene");
        AssetGuid creak = database.IdOf("audio/creak.wav");
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            $$"""
            {
              "abyssScene": 1,
              "entities": [
                { "name": "Door", "transform": {}, "components": { "LevelDoor": {
                  "Next": { "scene": "scenes/hall.scene", "guid": "{{hall}}" },
                  "Creak": { "audio": "audio/creak.wav", "guid": "{{creak}}" } } } },
                { "name": "Hatch", "transform": {}, "components": { "LevelDoor": { "Next": { "scene": "scenes/vault.scene", "guid": "{{vault}}" } } } }
              ]
            }
            """);

        editor.Show();
        editor.Clips.Finish();
        editor.Pack.Start(Packed);
        Built(editor);
        PackBuilt made = Assert.IsType<PackBuilt>(editor.Pack.Last);
        Assert.True(made.Written is not null, string.Join("; ", made.Notes));
        Assert.Contains("scenes/attic.scene", made.LeftOut);

        string vaults = Path.Combine(Path.GetDirectoryName(Packed)!, "vaults.abypack");
        using (Pack main = Pack.Open(Packed))
        using (Pack held = Pack.Open(vaults))
        {
            Assert.Equal(PackEntryKind.Scene, main.Find("scenes/hall.scene").Kind);
            Assert.Equal(PackEntryKind.Audio, main.Find("audio/creak.wav").Kind);
            Assert.Equal(PackEntryKind.None, main.Find("scenes/vault.scene").Kind);
            Assert.Equal(PackEntryKind.Scene, held.Find("scenes/vault.scene").Kind);
        }

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        SceneId shown = player.SceneLoader.Load(new SceneRef(hall), SceneMode.Additive);
        for (int step = 0; step < 2_000 && player.SceneLoader.StateOf(shown) == SceneState.Loading; step++)
        {
            player.SceneLoader.Step();
            player.RunBevyFrame();
            player.Tick();
        }

        Assert.Equal(SceneState.Active, player.SceneLoader.StateOf(shown));
        Assert.Equal("scenes/hall.scene", player.ScenePath(shown));
    }

    /// <summary>A UI document's class, as the build writes half of one.</summary>
    private sealed class Shown : UiView
    {
        public UiElement ElementOf(ulong id) => Element(id);
    }

    /// <summary>
    /// An image cut into slices goes into the pack with them beside it, as it is fitted to its
    /// source; and a world with nothing but the pack draws a scene's sprite on its slice, placed by
    /// the slice's pivot. An image whole has its size and Pixels Per Unit packed, and no slices.
    /// </summary>
    [Fact]
    public void AnImagesSlicesGoIntoThePackBesideIt()
    {
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        AssetDatabase database = editor.Project.Database;
        SourcePicture source = TextureImporter.Source(Path.Combine(Assets, "textures", "stone.png"), 4096);
        database.Set("textures/stone.png", database.SettingsOf("textures/stone.png") with { TextureType = ImportTextureType.Sprite });
        var chip = new SpriteSlice(0x0123_4567_89ab_cdef, "chip", 0, 0, 8, 4, new System.Numerics.Vector2(0f, -0.5f), System.Numerics.Vector4.Zero);
        database.SetSprites("textures/stone.png", new SpriteSheet(SpriteMode.Multiple, (int)source.SourceWidth, (int)source.SourceHeight, [chip]));
        AssetGuid stone = database.IdOf("textures/stone.png");
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Chip", "transform": {}, "components": { "Sprite": { "image": { "image": "textures/stone.png", "guid": "{{stone}}", "slice": "{{chip.IdText}}" } } } }
              ]
            }
            """);

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.SpriteSheet, pack.Find("textures/stone.png" + PackBuilder.SheetSuffix).Kind);
        }

        World world = Ready(Path.Combine(_game, "player", "assets"));
        world.MountPack(Packed);
        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        for (int step = 0; step < 2_000 && world.SceneLoader.StateOf(scene) != SceneState.Active; step++)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(0);
        }

        ulong drawn = Assert.Single(world.EntitiesIn(scene));
        System.Numerics.Vector2 size = world.SpriteSize(drawn)!.Value;
        Assert.True(System.Numerics.Vector2.Distance(new System.Numerics.Vector2(0.08f, 0.04f), size) < 1e-5f, $"drawn at {size}: eight by four pixels at a hundred a unit");
        Assert.Contains(chip.IdText, world.ChoicesIn(drawn, world.ComponentByName("Sprite")!.Value)["image"], StringComparison.Ordinal);

        // Whole again: its size and its Pixels Per Unit packed, and no slices. The world holding the
        // pack open lets go of it first.
        _worlds.Remove(world);
        world.Dispose();
        database.SetSprites("textures/stone.png", SpriteSheet.None);
        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.SpriteSheet, pack.Find("textures/stone.png" + PackBuilder.SheetSuffix).Kind);
            string whole = System.Text.Encoding.UTF8.GetString(pack.Read("textures/stone.png" + PackBuilder.SheetSuffix)!);
            Assert.DoesNotContain("slices", whole, StringComparison.Ordinal);
            Assert.Contains("\"size\"", whole, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A clip file goes into the pack as the engine reads it, with the controller that plays it and the
    /// image its frames show, which the level's Animator reaches though nothing else names them; a
    /// built game reads the clip out of the pack.
    /// </summary>
    [Fact]
    public void AClipFileGoesIntoThePackWithTheImageItShows()
    {
        SheetImage.Write(Path.Combine(Assets, "sprites", "frame.tga"), 4, 4, (_, _) => [255, 255, 255, 255]);
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;
        AssetGuid frame = database.IdOf("sprites/frame.tga");
        File.WriteAllText(Path.Combine(Assets, "sprites", "blink.anim"), AnimationClipDocument.Of([("sprites/frame.tga", frame, null)]).Text());
        Assert.True(database.Set("sprites/blink.anim", ImportSettings.NothingSaid));
        var controller = new ControllerDocument();
        controller.Layers.Add(new ControllerLayer
        {
            Name = "Base",
            States = { new ControllerState { Name = "Blink", Clip = "sprites/blink.anim", Model = database.IdOf("sprites/blink.anim") } },
        });
        File.WriteAllText(Path.Combine(Assets, "sprites", "blink.controller"), controller.Text());
        Assert.True(database.Set("sprites/blink.controller", ImportSettings.NothingSaid));
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "name": "Blinker", "transform": {}, "components": { "Animator": { "controller": { "controller": "sprites/blink.controller", "guid": "{{database.IdOf("sprites/blink.controller")}}" } } } }
              ]
            }
            """);
        editor.Project.Rescan();

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        _worlds.Remove(world);
        world.Dispose();
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.AnimationClip, pack.Find("sprites/blink.anim").Kind);
            Assert.Equal(PackEntryKind.Controller, pack.Find("sprites/blink.controller").Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find("sprites/frame.tga").Kind);
        }

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        ClipId clip = player.LoadClip("sprites/blink.anim");
        Assert.Equal(AssetState.Loaded, player.StateOf(clip));
    }

    /// <summary>
    /// The stylesheets a level's UI document names go into the pack as they are, with each sheet one
    /// of them imports and the interface's theme, and its settings; the fonts their
    /// <c>@font-face</c> rules name, as the files are; and the images their rules name, as imports,
    /// a localized one with its files: each found from its sheet's folder, or from the root after a
    /// slash, as bevy_flair finds it. A sheet, a font or an image nothing reaches stays out.
    /// </summary>
    [Fact]
    public void TheSheetsADocumentNamesAndTheThemeGoIntoThePack()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "ui"));
        Directory.CreateDirectory(Path.Combine(Assets, "fonts"));
        foreach (string image in new[] { "panel.png", "flag.png", "flag-ru.png", "unused.png" })
        {
            File.Copy(Path.Combine(Assets, "textures", "stone.png"), Path.Combine(Assets, "ui", image));
        }

        File.WriteAllText(Path.Combine(Assets, "ui", "flag.localized"), """{ "abyssLocalized": 1, "default": "ui/flag.png", "languages": { "ru": "ui/flag-ru.png" } }""");
        string menuCss = "@import \"base.css\";\n.b { width: 2px; background-image: url(\"/ui/panel.png\"); }\n.flag { -bevy-image: 'flag.localized'; }\n/* url(unused.png) */\n";
        File.WriteAllText(Path.Combine(Assets, "ui", "base.css"), ".a { width: 1px; }\n");
        File.WriteAllText(Path.Combine(Assets, "ui", "menu.css"), menuCss);
        File.WriteAllText(Path.Combine(Assets, "ui", "theme.css"), "@import url(fonts.css);\n@font-face {\n    font-family: \"Pixel\";\n    src: url(\"../fonts/Pixel.ttf\");\n}\n");
        File.WriteAllText(Path.Combine(Assets, "ui", "fonts.css"), "@font-face { font-family: 'Round'; src: '/fonts/Round.otf'; }\n@font-face { font-family: \"Sans\"; src: local(\"Arial\"); }\n.c { }\n");
        File.WriteAllText(Path.Combine(Assets, "ui", "unused.css"), ".d { }\n");
        File.WriteAllBytes(Path.Combine(Assets, "fonts", "Pixel.ttf"), [0, 1, 0, 0, 7]);
        File.WriteAllBytes(Path.Combine(Assets, "fonts", "Round.otf"), [(byte)'O', (byte)'T', (byte)'T', (byte)'O']);
        File.WriteAllBytes(Path.Combine(Assets, "fonts", "Unused.ttf"), [0, 1, 0, 0]);
        File.WriteAllText(Path.Combine(Assets, "ui", "menu.ui"), UiDocumentFiles.New("ui/menu.ui", "ui/menu.css"));
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;
        new UiSettings { Theme = "ui/theme.css", ThemeId = database.IdOf("ui/theme.css"), ReferenceWidth = 1280f }.Write(_game);
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "menu.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 1, "name": "Menu", "transform": {}, "components": { "UiDocument": { "document": { "ui": "ui/menu.ui", "guid": "{{database.IdOf("ui/menu.ui")}}" }, "sort_order": 0 } } }
              ]
            }
            """);
        new BuildSettings { Scenes = { new BuildScene("scenes/menu.scene", AssetGuid.None) } }.Write(_game);

        new PlayerSettings { Product = "Level" }.Write(_game);
        editor.Project.Rescan();

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        _worlds.Remove(world);
        world.Dispose();
        using Pack pack = Pack.Open(Packed);
        foreach (string sheet in new[] { "ui/menu.css", "ui/base.css", "ui/theme.css", "ui/fonts.css" })
        {
            Assert.Equal(PackEntryKind.StyleSheet, pack.Find(sheet).Kind);
        }

        Assert.Equal(menuCss, System.Text.Encoding.UTF8.GetString(pack.Read("ui/menu.css")!));
        Assert.Equal(PackEntryKind.None, pack.Find("ui/unused.css").Kind);
        Assert.Equal(PackEntryKind.Font, pack.Find("fonts/Pixel.ttf").Kind);
        Assert.Equal([0, 1, 0, 0, 7], pack.Read("fonts/Pixel.ttf"));
        Assert.Equal(PackEntryKind.Font, pack.Find("fonts/Round.otf").Kind);
        Assert.Equal(PackEntryKind.None, pack.Find("fonts/Unused.ttf").Kind);
        foreach (string image in new[] { "ui/panel.png", "ui/flag.png", "ui/flag-ru.png" })
        {
            Assert.Equal(PackEntryKind.Image, pack.Find(image).Kind);
        }

        Assert.Equal(PackEntryKind.Localized, pack.Find("ui/flag.localized").Kind);
        Assert.Equal(PackEntryKind.None, pack.Find("ui/unused.png").Kind);
        Assert.Equal(PackEntryKind.Settings, pack.Find(UiSettings.PathName).Kind);
        Assert.Equal(1280f, UiSettings.Parse(System.Text.Encoding.UTF8.GetString(pack.Read(UiSettings.PathName)!)).ReferenceWidth);
    }

    /// <summary>
    /// A render texture a level's camera draws into goes into the pack as its file is, which a built
    /// game makes its picture by and loads as an image; one nothing names stays out.
    /// </summary>
    [Fact]
    public void ARenderTextureACameraDrawsIntoGoesIntoThePack()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "screens"));
        string monitor = new RenderTextureFile { Width = 320, Height = 180, Hdr = true }.ToJson();
        File.WriteAllText(Path.Combine(Assets, "screens", "monitor.rtex"), monitor);
        File.WriteAllText(Path.Combine(Assets, "screens", "unused.rtex"), new RenderTextureFile().ToJson());
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "monitor.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 1, "name": "Monitor Camera", "transform": {}, "components": { "Camera3d": {}, "TargetTexture": { "texture": { "renderTexture": "screens/monitor.rtex", "guid": "{{database.IdOf("screens/monitor.rtex")}}" } } } }
              ]
            }
            """);
        new BuildSettings { Scenes = { new BuildScene("scenes/monitor.scene", AssetGuid.None) } }.Write(_game);
        new PlayerSettings { Product = "Level" }.Write(_game);
        editor.Project.Rescan();
        Assert.Equal(["screens/monitor.rtex", "screens/unused.rtex"], editor.Project.RenderTextures);

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        _worlds.Remove(world);
        world.Dispose();
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.RenderTexture, pack.Find("screens/monitor.rtex").Kind);
            Assert.Equal(monitor, System.Text.Encoding.UTF8.GetString(pack.Read("screens/monitor.rtex")!));
            Assert.Equal(PackEntryKind.None, pack.Find("screens/unused.rtex").Kind);
        }

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        ImageId picture = player.LoadImage("screens/monitor.rtex");
        Assert.Equal(AssetState.Loaded, player.StateOf(picture));
    }

    /// <summary>
    /// Every UI document goes into the main pack, as the game's code shows any of them by its class
    /// and the engine loads each as the game starts: one no scene of the build reaches, with the
    /// template placed in it and the sheet the template names; but one a group holds is in that
    /// group's pack alone, and a prefab nothing reaches is still left out. A world with nothing but
    /// the pack loads the one no scene reaches.
    /// </summary>
    [Fact]
    public void EveryUiDocumentGoesIntoThePackAsTheGamesCodeShowsItByItsClass()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "ui"));
        File.WriteAllText(Path.Combine(Assets, "ui", "card.css"), ".card { width: 1px; }\n");
        File.WriteAllText(Path.Combine(Assets, "ui", "card.ui"), UiDocumentFiles.New("ui/card.ui", "ui/card.css"));
        File.WriteAllText(Path.Combine(Assets, "ui", "shop.ui"), UiDocumentFiles.New("ui/shop.ui"));
        AssetGuid card = AssetDatabase.Open(Assets).IdOf("ui/card.ui");
        var inventory = System.Text.Json.Nodes.JsonNode.Parse(UiDocumentFiles.New("ui/inventory.ui"))!.AsObject();
        inventory["assets"] = System.Text.Json.Nodes.JsonNode.Parse($$"""[{ "name": "card", "kind": "prefab", "path": "ui/card.ui", "guid": "{{card}}" }]""");
        File.WriteAllText(Path.Combine(Assets, "ui", "inventory.ui"), inventory.ToJsonString());
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "empty.scene"),
            """{ "abyssScene": 1, "assets": [], "entities": [ { "id": 1, "name": "Nothing", "transform": {} } ] }""");
        Directory.CreateDirectory(Path.Combine(Assets, "prefabs"));
        File.WriteAllText(
            Path.Combine(Assets, "prefabs", "crate.prefab"),
            """{ "abyssScene": 1, "assets": [], "entities": [ { "id": 1, "name": "Crate", "transform": {} } ] }""");
        new BuildSettings { Scenes = { new BuildScene("scenes/empty.scene", AssetGuid.None) } }.Write(_game);

        new PlayerSettings { Product = "Shop" }.Write(_game);
        var groups = new AddressableSettings();
        groups.Add("Later");
        groups.Write(_game);

        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;
        AssetGuid document = database.IdOf("ui/inventory.ui");
        Assert.True(database.SetAddress("ui/shop.ui", new AssetAddress("shop", null, "Later")));
        editor.Project.Rescan();

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        PackBuilt made = Assert.IsType<PackBuilt>(editor.Pack.Last);
        Assert.NotNull(made.Written);
        Assert.DoesNotContain(made.LeftOut, path => path.EndsWith(".ui", StringComparison.Ordinal));
        Assert.Contains("prefabs/crate.prefab", made.LeftOut);
        _worlds.Remove(world);
        world.Dispose();

        using (Pack main = Pack.Open(Packed))
        using (Pack later = Pack.Open(Path.Combine(Path.GetDirectoryName(Packed)!, "later.abypack")))
        {
            Assert.Equal(PackEntryKind.Prefab, main.Find("ui/inventory.ui").Kind);
            Assert.Equal(PackEntryKind.Prefab, main.Find("ui/card.ui").Kind);
            Assert.Equal(PackEntryKind.StyleSheet, main.Find("ui/card.css").Kind);
            Assert.Equal(PackEntryKind.None, main.Find("ui/shop.ui").Kind);
            Assert.Equal(PackEntryKind.Prefab, later.Find("ui/shop.ui").Kind);
        }

        // The game's code registers its class, which loads it as the class's registration does.
        World game = Ready(Path.Combine(_game, "player", "assets"));
        game.MountPack(Packed);
        game.Ui.Register<Shown>(document, () => new Shown());
        PrefabId loading = game.LoadPrefab(document);
        for (int step = 0; step < 2_000 && game.StateOf(loading) is AssetState.Loading; step++)
        {
            game.SceneLoader.Step();
            game.StepAsync(1f / 60f);
            game.RunBevyFrame();
            game.Tick();
            Thread.Sleep(0);
        }

        Assert.Equal(AssetState.Loaded, game.StateOf(loading));
    }

    /// <summary>
    /// The material file a level's UI element is drawn with goes into the pack with the shader it
    /// runs, named where it was before it moved, and a material nothing reaches stays out; a world
    /// with nothing but the pack reads it as a UI element's.
    /// </summary>
    [Fact]
    public void TheMaterialAUiElementIsDrawnWithGoesIntoThePack()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "ui"));
        File.WriteAllText(Path.Combine(_game, "shaders", "fill.wgsl"), ShaderTemplates.Ui);
        File.WriteAllText(Path.Combine(Assets, "ui", "fill.mat"), """{ "abyssMaterial": 1, "shader": "shaders/fill.wgsl" }""");
        File.WriteAllText(Path.Combine(Assets, "ui", "unused.mat"), """{ "abyssMaterial": 1, "shader": "shaders/fill.wgsl" }""");
        AssetGuid fill = AssetDatabase.Open(Assets).IdOf("ui/fill.mat");
        var written = System.Text.Json.Nodes.JsonNode.Parse(UiDocumentFiles.New("ui/menu.ui"))!.AsObject();
        written["entities"]!.AsArray().Add(System.Text.Json.Nodes.JsonNode.Parse(
            $$"""{ "id": 77, "name": "Bar", "parent": 0, "components": { "Node": {}, "MaterialNode<ShaderMaterial>": { "material": { "material": "ui/old.mat", "guid": "{{fill}}" } } } }"""));
        File.WriteAllText(Path.Combine(Assets, "ui", "menu.ui"), written.ToJsonString());
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "menu.scene"),
            $$"""
            {
              "abyssScene": 1,
              "assets": [],
              "entities": [
                { "id": 1, "name": "Menu", "transform": {}, "components": { "UiDocument": { "document": { "ui": "ui/menu.ui", "guid": "{{database.IdOf("ui/menu.ui")}}" }, "sort_order": 0 } } }
              ]
            }
            """);
        new BuildSettings { Scenes = { new BuildScene("scenes/menu.scene", AssetGuid.None) } }.Write(_game);

        new PlayerSettings { Product = "Level" }.Write(_game);
        editor.Project.Rescan();

        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Material, pack.Find("ui/fill.mat").Kind);
            Assert.Equal(PackEntryKind.Shader, pack.Find("shaders/fill.wgsl").Kind);
            Assert.Contains("\"draws\":\"ui\"", System.Text.Encoding.UTF8.GetString(pack.Read("shaders/fill.wgsl")!), StringComparison.Ordinal);
            Assert.Equal(PackEntryKind.None, pack.Find("ui/unused.mat").Kind);
        }

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        Assert.Equal(ShaderKind.Ui, player.LayoutOf(player.LoadMaterial("ui/fill.mat")).Draws);
    }

    /// <summary>
    /// Finish, which a test calls in place of frames, waits for a build that was waiting on an import
    /// and starts as it is called, as it does for one already under way.
    /// </summary>
    [Fact]
    public void FinishWaitsForTheBuildItStarts()
    {
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        editor.Models.Applied("models/pyramid.gltf", ImportSettings.NothingSaid);
        editor.Pack.Start(Packed);
        Assert.True(editor.Pack.Busy, "waiting on the pyramid's import");

        // The imports landed and taken, as a frame takes them, and the build not started yet.
        editor.Textures.Finish();
        editor.Models.Finish();
        editor.Variants.Finish();
        editor.Textures.Pump();
        editor.Models.Pump();
        editor.Variants.Pump();
        editor.Pack.Finish();

        Assert.False(editor.Pack.Busy);
        Assert.NotNull(editor.Pack.Last?.Written);
    }

    /// <summary>
    /// A material file one of a model's materials is drawn as goes into the pack with the model, which
    /// the level's instance of it reaches, though nothing else names the file; and in the model's
    /// material's place, so a built game's load of that material by its key is the file, as the
    /// editor's is.
    /// </summary>
    [Fact]
    public void AMaterialFileAModelIsDrawnAsGoesIntoThePack()
    {
        File.WriteAllText(Path.Combine(Assets, "materials", "painted.mat"), MaterialFiles.New);
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;
        var painted = new RemappedMaterial(database.IdOf("materials/painted.mat"), "materials/painted.mat");
        Assert.True(database.Set("models/pyramid.gltf", ImportSettings.NothingSaid, ClipSettings.Default, MaterialRemap.None.With("Stone", painted)));
        editor.Models.Applied("models/pyramid.gltf", ImportSettings.NothingSaid);

        editor.Pack.Start(Packed);
        Built(editor);

        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Material, pack.Find("materials/painted.mat").Kind);
            Assert.Equal(PackEntryKind.Material, pack.Find("models/pyramid.gltf#Materials/Stone").Kind);
            Assert.Equal(PackEntryKind.ModelDescription, pack.Find("models/pyramid.gltf" + Pack.ModelDescriptionLabel).Kind);
        }

        // The editor gives the world the project it scans, as its own start does.
        world.SceneLoader.Database = database;
        var stone = new MaterialAddress("pyramid#Materials/Stone", database.IdOf("models/pyramid.gltf").ToString());
        Assert.Equal(world.LoadMaterial("materials/painted.mat"), world.LoadMaterial(stone));

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        Assert.Equal(player.SpecOf(player.LoadMaterial("materials/painted.mat")), player.SpecOf(player.LoadMaterial(stone)));
    }

    /// <summary>
    /// What a model's meshes are baked as, where its sidecar ticks it, goes into the pack with it, a
    /// part of the model named after its path and the baker, which a built game reads by the mesh.
    /// </summary>
    [Fact]
    public void WhatAModelIsBakedAsGoesIntoThePack()
    {
        World world = Ready(Assets);
        using var plugins = new Schedule(world);
        plugins.BakeInEditor("test.counting", "Counting", "1", geometry => [(byte)geometry.Triangles]);
        EditorViewModel editor = Editor(world, Assets);
        editor.Models.Bakers = world.Bakers();
        Assert.True(editor.Project.Database.SetBakes("models/pyramid.gltf", ["test.counting"]));
        for (int round = 0; round < 3; round++)
        {
            editor.Models.Finish();
            editor.Show();
        }

        editor.Pack.Start(Packed);
        Built(editor);

        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Baked, pack.Find("models/pyramid.gltf" + Pack.ModelBakedLabel + "test.counting").Kind);
        }

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        Assert.Equal([6], player.Baked(player.LoadMesh("models/pyramid.gltf#Meshes/Pyramid"), "test.counting"));
    }

    /// <summary>
    /// A model's own material, which its Materials section gives no file, is in a built game what its
    /// packed description says, as the editor draws it from the cache, its texture from the pack.
    /// </summary>
    [Fact]
    public void AModelsOwnMaterialIsDrawnFromItsPackedDescription()
    {
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        editor.Pack.Start(Packed);
        Built(editor);
        MaterialId drawn = world.LoadMaterial("models/pyramid.gltf#Materials/Stone");
        for (int step = 0; step < 500 && world.StateOf(drawn) != AssetState.Loaded; step++)
        {
            world.RunBevyFrame();
            world.Tick();
        }

        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.None, pack.Find("models/pyramid.gltf#Materials/Stone").Kind);
        }

        World player = Ready(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        MaterialId packed = player.LoadMaterial(new MaterialAddress("pyramid#Materials/Stone", editor.Project.Database.IdOf("models/pyramid.gltf").ToString()));
        Assert.Equal(AssetState.Loaded, player.StateOf(packed));
        MaterialSpec own = world.SpecOf(drawn);
        MaterialSpec read = player.SpecOf(packed);
        Assert.Equal((own.BaseColor, own.PerceptualRoughness), (read.BaseColor, read.PerceptualRoughness));
    }

    /// <summary>
    /// An animator controller goes into the pack of its group, as the engine reads it, with the model
    /// each of its states' clips - or each of a blend space's points' - is of, which nothing else of
    /// the group names.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAnimatorControllerGoesIntoThePackWithItsClipsModel(bool blended)
    {
        Directory.CreateDirectory(Path.Combine(Assets, "animators"));
        var groups = new AddressableSettings();
        groups.Add("Animation");
        groups.Write(_game);
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;
        string clip = $"\"clip\": \"models/pyramid.gltf#Spin\", \"model\": \"{database.IdOf("models/pyramid.gltf")}\"";
        string plays = blended ? $"\"blend\": {{ \"along\": \"Spin.Pace\", \"points\": [ {{ {clip}, \"at\": 1 }} ] }}" : clip;
        File.WriteAllText(
            Path.Combine(Assets, "animators", "hero.controller"),
            $$"""{ "abyssController": 1, "layers": [ { "name": "Base", "states": [ { "name": "Spin", {{plays}} } ] } ] }""");
        editor.Project.Rescan();
        Assert.Equal(["animators/hero.controller"], editor.Project.Controllers);
        Assert.True(database.SetAddress("animators/hero.controller", new AssetAddress("hero", null, "Animation")));

        editor.Variants.Drew([new DrawnVariant(Plain, Warm)]);
        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);

        using Pack main = Pack.Open(Packed);
        using Pack animation = Pack.Open(Path.Combine(Path.GetDirectoryName(Packed)!, "animation.abypack"));
        Assert.Equal(PackEntryKind.None, main.Find("animators/hero.controller").Kind);
        Assert.Equal(PackEntryKind.Controller, animation.Find("animators/hero.controller").Kind);
        Assert.Equal(PackEntryKind.Mesh, animation.Find("models/pyramid.gltf").Kind);
    }

    /// <summary>
    /// A model's prefab is made from its import in the folders, as the editor plays a game: loaded by
    /// the model's path, and an instance of it built, drawn with the model's mesh.
    /// </summary>
    [Fact]
    public void AModelsPrefabIsLoadedFromItsImport()
    {
        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        editor.Models.Finish();
        editor.Show();
        world.SceneLoader.Database = AssetDatabase.Open(Assets);

        PrefabId pyramid = world.LoadPrefab("models/pyramid.gltf");
        for (int step = 0; step < 2_000 && world.StateOf(pyramid) == AssetState.Loading; step++)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(AssetState.Loaded, world.StateOf(pyramid));
        ulong made = world.Instantiate(pyramid, System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity);

        bool drawn = false;
        using Query query = world.CreateQuery(world.Transform().Read());
        using var chunks = query.Resolve();
        foreach (var chunk in chunks)
        {
            foreach (ulong entity in chunk.Entities)
            {
                for (ulong? up = entity; up is ulong at; up = world.ParentOf(at))
                {
                    if (at == made)
                    {
                        drawn |= world.MeshOf(entity) is not null;
                        break;
                    }
                }
            }
        }

        Assert.True(drawn, "something of the instance is drawn with the model's mesh");
    }

    /// <summary>
    /// A build waits for every kind of import the project has under way - its images, its models and
    /// its shaders' variants - and starts once the last of them lands, whichever it is.
    /// </summary>
    /// <param name="last">The kind of import that lands last.</param>
    [Theory]
    [InlineData("textures")]
    [InlineData("models")]
    [InlineData("variants")]
    public void ABuildWaitsForEveryKindOfImport(string last)
    {
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        editor.Variants.Drew([new DrawnVariant(Plain, Warm)]);
        editor.Variants.Pump();
        Assert.True(editor.Textures.Busy && editor.Models.Busy && editor.Variants.Busy);

        var landings = new Dictionary<string, Action>
        {
            ["textures"] = () => { editor.Textures.Finish(); editor.Textures.Pump(); },
            ["models"] = () => { editor.Models.Finish(); editor.Models.Pump(); },
            ["variants"] = () => { editor.Variants.Finish(); editor.Variants.Pump(); },
        };

        editor.Pack.Start(Packed);
        foreach ((string kind, Action land) in landings.Where(each => each.Key != last))
        {
            land();
        }

        editor.Pack.Pump();
        Assert.Equal("Building pack · waiting for imports", editor.Pack.Status);

        landings[last]();
        editor.Pack.Pump();
        Assert.StartsWith("Building pack ", editor.Pack.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("waiting", editor.Pack.Status, StringComparison.Ordinal);

        editor.Pack.Finish();
        Assert.Equal(12, editor.Pack.Last?.Written?.Entries);
    }

    /// <summary>
    /// A scene in the build that could not be read stops it, leaving the pack made before as it was
    /// and nothing half made beside it; a scene in the build with no file is said; and a game with no
    /// settings at all is said, its pack then opening nothing.
    /// </summary>
    [Fact]
    public void WhatTheBuildCannotOpenIsSaid()
    {
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last!.Written);
        DateTime before = File.GetLastWriteTimeUtc(Packed);

        new BuildSettings { Scenes = { new BuildScene("scenes/broken.scene", AssetGuid.None), new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(_game);
        editor.Pack.Start(Packed);
        Built(editor);

        Assert.Null(editor.Pack.Last!.Written);
        Assert.StartsWith("scenes/broken.scene could not be read: ", Assert.Single(editor.Pack.Last.Notes), StringComparison.Ordinal);
        Assert.Equal(before, File.GetLastWriteTimeUtc(Packed));
        Assert.False(File.Exists(Packed + ".part"));

        new BuildSettings { Scenes = { new BuildScene("scenes/gone.scene", AssetGuid.None), new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(_game);
        editor.Pack.Start(Packed);
        Built(editor);

        Assert.Contains("scenes/gone.scene is in the build but not in the pack, so a game playing from it cannot open it", editor.Pack.Last!.Notes);

        // With no settings every scene is packed, so the broken one is mended first.
        File.WriteAllText(Path.Combine(Assets, "scenes", "broken.scene"), """{ "abyssScene": 1, "entities": [] }""");
        File.Delete(BuildSettings.FileIn(_game));
        editor.Pack.Start(Packed);
        Built(editor);

        Assert.Contains($"the game has no {BuildSettings.PathName}, so a game playing from the pack opens no scene", editor.Pack.Last!.Notes);
        using Pack pack = Pack.Open(Packed);
        Assert.Equal(PackEntryKind.None, pack.Find(BuildSettings.PathName).Kind);
    }

    /// <summary>
    /// A scene or a material naming a part of a model by a label the model does not have, as one
    /// renamed or taken away in its file since, stops the build, leaving the pack made before as it
    /// was, and says each place; named as the model has them, the build packs again.
    /// </summary>
    [Fact]
    public void APartAModelDoesNotHaveStopsTheBuild()
    {
        string level = Path.Combine(Assets, "scenes", "level.scene");
        string tiles = Path.Combine(Assets, "materials", "tiles.mat");
        string Tiles(string label) => $$"""{ "abyssMaterial": 1, "textures": { "base_color": "models/pyramid.gltf#{{label}}" } }""";
        File.WriteAllText(tiles, Tiles("Textures/StoneTiles"));
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last!.Written);
        DateTime before = File.GetLastWriteTimeUtc(Packed);

        string tiled = LevelText.Replace("materials/rock.mat", "materials/tiles.mat", StringComparison.Ordinal);
        File.WriteAllText(level, tiled.Replace("#Meshes/Pyramid", "#Meshes/Obelisk", StringComparison.Ordinal).Replace("#Materials/Stone", "#Materials/Marble", StringComparison.Ordinal));
        File.WriteAllText(tiles, Tiles("Textures/Tiles"));
        editor.Pack.Start(Packed);
        Built(editor);

        Assert.Null(editor.Pack.Last!.Written);
        string said = Assert.Single(editor.Pack.Last.Notes);
        foreach (string part in new[] { "scenes/level.scene names models/pyramid.gltf#Meshes/Obelisk", "scenes/level.scene names models/pyramid.gltf#Materials/Marble", "materials/tiles.mat names models/pyramid.gltf#Textures/Tiles" })
        {
            Assert.Contains(part, said, StringComparison.Ordinal);
        }

        Assert.Equal(before, File.GetLastWriteTimeUtc(Packed));

        File.WriteAllText(level, tiled);
        File.WriteAllText(tiles, Tiles("Textures/StoneTiles"));
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last!.Written);
    }

    /// <summary>
    /// A text file imported as a license is in no pack and not said to be left out, as it goes into the
    /// notices beside the game; one imported as nothing is said.
    /// </summary>
    [Fact]
    public void ALicenseIsNotSaidToBeLeftOut()
    {
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(_game);
        Directory.CreateDirectory(Path.Combine(Assets, "fonts"));
        File.WriteAllText(Path.Combine(Assets, "fonts", "OFL.txt"), "the font's license");
        File.WriteAllText(Path.Combine(Assets, "fonts", "notes.md"), "a note");
        Assert.True(AssetDatabase.Open(Assets).SetTextImport("fonts/OFL.txt", new TextImport(TextImportAs.License, string.Empty, "OFL-1.1", string.Empty)));

        EditorViewModel editor = Editor(Ready(Assets), Assets);
        editor.Pack.Start(Packed);
        Built(editor);

        Assert.Contains("fonts/notes.md", editor.Pack.Last!.LeftOut);
        Assert.DoesNotContain("fonts/OFL.txt", editor.Pack.Last!.LeftOut);
        using Pack pack = Pack.Open(Packed);
        Assert.Equal(PackEntryKind.None, pack.Find("fonts/OFL.txt").Kind);
    }

    /// <summary>A second build of the packs while one is under way is not started; the one under way is not disturbed.</summary>
    [Fact]
    public void OnePackIsBuiltAtATime()
    {
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        string elsewhere = Path.Combine(_game, "elsewhere", Pack.Main);

        editor.Pack.Start(Packed);
        editor.Pack.Start(elsewhere);
        Built(editor);

        Assert.Equal(Packed, editor.Pack.Last?.File);
        Assert.True(File.Exists(Packed));
        Assert.False(File.Exists(elsewhere));
    }

    /// <summary>
    /// A build that fails partway - here a model's import broken under it - leaves the pack built
    /// there before as it was and nothing half-written beside it, and the log says it was not made.
    /// </summary>
    [Fact]
    public void APackThatFailsLeavesTheOneBeforeAsItWas()
    {
        LogReader reader = LogReader.FromNow();
        EditorViewModel editor = Editor(Ready(Assets), Assets);
        editor.Pack.Start(Packed);
        Built(editor);
        byte[] before = File.ReadAllBytes(Packed);

        string artifact = Assert.IsType<string>(editor.Models.ArtifactOf("models/pyramid.gltf"));
        File.WriteAllText(ModelImporter.DescriptionOf(artifact), "not what an import describes a model with");
        editor.Pack.Start(Packed);
        Built(editor);

        PackBuilt failed = Assert.IsType<PackBuilt>(editor.Pack.Last);
        Assert.Null(failed.Written);
        Assert.Single(failed.Notes);
        Assert.Equal(before, File.ReadAllBytes(Packed));
        Assert.False(File.Exists(Packed + ".part"));
        Assert.False(editor.Pack.Busy);

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "pack" && entry.Severity == LogSeverity.Error && entry.Message.StartsWith($"{Packed} was not made: ", StringComparison.Ordinal));
    }

    /// <summary>
    /// Each group is built into a pack of its own beside the main one, holding what is in it and what
    /// that reaches in no group; the main one holds the build's scenes and what they reach, but what
    /// another group holds; a file in no group two packs need is in each, and said; a build scene put
    /// in a group stays in the main pack, said; and a world mounting them all plays the scene, finding
    /// each address in its pack.
    /// </summary>
    [Fact]
    public void EachGroupIsAPackOfItsOwn()
    {
        File.WriteAllText(Path.Combine(Assets, "prefabs", "boulder.prefab"), """
            {
              "abyssScene": 1,
              "assets": [ { "name": "shape", "kind": "mesh", "path": "models/pyramid.gltf#Meshes/Pyramid" } ],
              "entities": [ { "id": 1, "name": "Boulder", "mesh": "shape", "transform": {} } ]
            }
            """);
        var groups = new AddressableSettings();
        groups.Add("Rocks");
        groups.Add("Ground");
        groups.Write(_game);

        World world = Ready(Assets);
        EditorViewModel editor = Editor(world, Assets);
        AssetDatabase database = editor.Project.Database;
        Assert.True(database.SetAddress("materials/rock.mat", new AssetAddress("rock", null, "Rocks")));
        Assert.True(database.SetAddress("prefabs", new AssetAddress("prefabs", ["heavy"], "Rocks")));
        Assert.True(database.SetAddress("textures/stone.png", new AssetAddress("stone", null, "Ground")));
        Assert.True(database.SetAddress("scenes/level.scene", new AssetAddress("level", null, "Rocks")));

        editor.Variants.Drew([new DrawnVariant(Plain, Warm)]);
        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        PackBuilt made = Assert.IsType<PackBuilt>(editor.Pack.Last);
        Assert.NotNull(made.Written);

        string folder = Path.GetDirectoryName(Packed)!;
        Assert.Equal(
            [(Packed, AssetAddress.DefaultGroup), (Path.Combine(folder, "rocks.abypack"), "Rocks"), (Path.Combine(folder, "ground.abypack"), "Ground")],
            made.Packs.Select(pack => (pack.File, pack.Group)));

        using (Pack main = Pack.Open(Packed))
        using (Pack rocks = Pack.Open(Path.Combine(folder, "rocks.abypack")))
        using (Pack ground = Pack.Open(Path.Combine(folder, "ground.abypack")))
        {
            Assert.Equal(PackEntryKind.Scene, main.Find("scenes/level.scene").Kind);
            Assert.Equal(PackEntryKind.Mesh, main.Find("models/pyramid.gltf").Kind);
            Assert.Equal(PackEntryKind.None, main.Find("materials/rock.mat").Kind);
            Assert.Equal(PackEntryKind.None, main.Find("prefabs/boulder.prefab").Kind);
            Assert.Equal(PackEntryKind.Shader, main.Find("shaders/plain.wgsl").Kind);
            Assert.Equal(PackEntryKind.Settings, main.Find(BuildSettings.PathName).Kind);

            Assert.Equal(PackEntryKind.Material, rocks.Find("materials/rock.mat").Kind);
            Assert.Equal(PackEntryKind.Prefab, rocks.Find("prefabs/boulder.prefab").Kind);
            Assert.Equal(PackEntryKind.Mesh, rocks.Find("models/pyramid.gltf").Kind);
            Assert.Equal(PackEntryKind.Shader, rocks.Find("shaders/plain.wgsl").Kind);
            Assert.Equal(PackEntryKind.None, rocks.Find("scenes/level.scene").Kind);
            Assert.Equal(PackEntryKind.None, rocks.Find(BuildSettings.PathName).Kind);
            Assert.Equal("prefabs/boulder.prefab", AssetCatalog.Read(rocks).Addressed("prefabs/boulder.prefab"));

            Assert.Equal(PackEntryKind.Image, ground.Find("textures/stone.png").Kind);
            Assert.Equal(["textures/stone.png"], AssetCatalog.Read(ground).Entries.Select(entry => entry.Path));
        }

        Assert.Equal(["game.abypack", "rocks.abypack"], made.Copied["models/pyramid.gltf"]);
        Assert.Contains("models/pyramid.gltf is in no group and 2 packs need it, so it is in each: game.abypack, rocks.abypack; give it a group to keep one copy", made.Notes);
        Assert.Contains("scenes/level.scene is in the build's scenes, so it is in the main pack and not in Rocks's", made.Notes);
        Assert.Equal(["notes.txt", "scenes/broken.scene"], made.LeftOut);

        // A game playing from them, every pack mounted as a built game mounts them.
        World game = Ready(Path.Combine(_game, "player", "assets"));
        PlayerStart start = Player.Plan(folder, []);
        game.MountPack(start.Pack!);
        foreach (string more in start.More)
        {
            game.MountPack(more);
        }

        Assert.Equal("materials/rock.mat", game.Addressed("rock"));
        Assert.Equal("textures/stone.png", game.Addressed("stone"));
        Assert.Equal(["prefabs/boulder.prefab"], game.Labeled("heavy"));

        SceneId scene = game.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        for (int step = 0; step < 2_000 && game.SceneLoader.StateOf(scene) != SceneState.Active; step++)
        {
            game.SceneLoader.Step();
            game.Tick();
            Thread.Sleep(0);
        }

        ulong rocky = game.EntitiesIn(scene).Single(entity => game.EntityName(entity) == "Rocky");
        Assert.NotNull(game.ShaderOf(game.MeshOf(rocky)!.Value.Material));
    }

    /// <summary>
    /// A variant the game lists is compiled as the pack is written, with nothing in a cache and
    /// nothing drawn - a fresh copy of the game, or a build machine with no GPU - for a desktop: the
    /// variant, and its twin for a GPU with no binding arrays where it has anything that needs them.
    /// </summary>
    [Fact]
    public void AVariantTheGameListsIsCompiledForABuildWithNoCache()
    {
        var list = new ShaderVariantList();
        list.Add(Plain, Warm);
        list.Add(Plain, "CLUSTERED_DECALS_ARE_USABLE MATERIAL_BIND_GROUP=3u");
        list.Write(_game);
        Assert.False(Directory.Exists(Path.Combine(_game, TextureCache.FolderName, "shaders")));

        EditorViewModel editor = Editor(Ready(Assets), Assets);
        editor.Pack.Start(Packed);
        Built(editor);
        PackBuilt made = Assert.IsType<PackBuilt>(editor.Pack.Last);
        Assert.DoesNotContain(made.Notes, note => note.Contains("plain.wgsl", StringComparison.Ordinal));

        using Pack pack = Pack.Open(Packed);
        Assert.Equal(PackEntryKind.Shader, pack.Find("shaders/plain.wgsl#1").Kind);
        Assert.Equal(PackEntryKind.Shader, pack.Find("shaders/plain.wgsl#2").Kind);
        Assert.Equal(PackEntryKind.Shader, pack.Find("shaders/plain.wgsl#3").Kind);
        Assert.Equal(PackEntryKind.None, pack.Find("shaders/plain.wgsl#4").Kind);
    }

    /// <summary>
    /// A build for a phone is given each variant the game lists and each without MSAA as well, as a
    /// phone's cameras draw with none unless the game says so; a variant without it, once.
    /// </summary>
    [Fact]
    public void APhonesBuildIsGivenEachVariantWithoutMsaaToo()
    {
        var list = new ShaderVariantList();
        list.Add(Plain, "MATERIAL_BIND_GROUP=3u MULTISAMPLED WARM");
        list.Add(Plain, Warm);
        list.Write(_game);

        EditorViewModel editor = Editor(Ready(Assets), Assets);
        editor.Pack.Start(Packed, targets: [ShaderTarget.Mobile]);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);

        // The one with MSAA, and the one without, which the game lists already, once.
        using Pack pack = Pack.Open(Packed);
        Assert.Equal(PackEntryKind.Shader, pack.Find("shaders/plain.wgsl#1").Kind);
        Assert.Equal(PackEntryKind.Shader, pack.Find("shaders/plain.wgsl#2").Kind);
        Assert.Equal(PackEntryKind.None, pack.Find("shaders/plain.wgsl#3").Kind);
    }

    /// <summary>
    /// A pack an earlier build left beside the main one is taken away by a build into the game's own
    /// folder, and only said by one into a folder somebody picked, as a game playing from there mounts it.
    /// </summary>
    /// <param name="clean">Whether the build is the game's own, which takes it away.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APackAnEarlierBuildLeftIsTakenAwayOrSaid(bool clean)
    {
        string folder = Path.GetDirectoryName(Packed)!;
        Directory.CreateDirectory(folder);
        string old = Path.Combine(folder, "old.abypack");
        File.WriteAllText(old, "an old pack");

        EditorViewModel editor = Editor(Ready(Assets), Assets);
        editor.Variants.Drew([new DrawnVariant(Plain, Warm)]);
        editor.Show();
        editor.Pack.Start(Packed, clean);
        Built(editor);
        PackBuilt made = Assert.IsType<PackBuilt>(editor.Pack.Last);

        Assert.Equal(!clean, File.Exists(old));
        Assert.Equal(clean ? ["old.abypack"] : [], made.Removed);
        Assert.Contains(
            made.Notes,
            note => note == (clean
                ? "old.abypack was taken away: an earlier build made it, and this one has no group it is the pack of"
                : "old.abypack is beside the pack and was not made by this build: a game playing from there mounts it too"));
    }

    /// <summary>
    /// Build Packs builds every pack again into the game's own builds folder, made as a build makes it,
    /// taking away a pack an earlier build left there; not while packs or the game are being built, nor
    /// with no game open.
    /// </summary>
    [Fact]
    public void BuildPacksBuildsThePacksBesideTheGame()
    {
        Assert.Equal("There is no game open", new EditorViewModel(new Immediately(Ready(Assets))).WhyNotBuildPacks);

        EditorViewModel editor = Editor(Ready(Assets), Assets);
        string folder = GameBuilder.FolderFor(editor.Project.Home);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "old.abypack"), "an old pack");
        editor.Variants.Drew([new DrawnVariant(Plain, Warm)]);
        editor.Show();

        Assert.Null(editor.WhyNotBuildPacks);
        Assert.True(editor.BuildPacks());
        Assert.Equal("The packs are being built", editor.WhyNotBuildPacks);
        Assert.False(editor.BuildPacks());
        Built(editor);

        Assert.Equal(Path.Combine(folder, Pack.Main), editor.Pack.Last?.File);
        Assert.NotNull(editor.Pack.Last?.Written);
        Assert.True(File.Exists(Path.Combine(folder, Pack.Main)));
        Assert.True(File.Exists(Path.Combine(_game, GameBuilder.BuildsFolder, ".gitignore")));
        Assert.False(File.Exists(Path.Combine(folder, "old.abypack")));
        Assert.Null(editor.WhyNotBuildPacks);
    }

    /// <summary>
    /// A package's files a scene of the game's draws go into the pack by their names after its id -
    /// its model, its material and the shader that runs, with the variant drawn, and the image its
    /// other material shows - in the catalog too; and a world with nothing but the pack, no package
    /// put into it, plays the scene drawn as the editor drew it.
    /// </summary>
    [Fact]
    public void APackagesFilesGoIntoThePackAndArePlayedFromIt()
    {
        string package = Path.Combine(_game, GamePackages.FolderName, "acme.demo");
        foreach (string folder in new[] { "assets/models", "assets/materials", "assets/textures", "shaders" })
        {
            Directory.CreateDirectory(Path.Combine(package, folder));
        }

        File.WriteAllText(Path.Combine(package, PackageManifest.FileName), """{ "abyssPackage": 1, "id": "acme.demo", "version": "1.0.0" }""");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "models", "pyramid.gltf"), Path.Combine(package, "assets", "models", "rock.gltf"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(package, "assets", "textures", "moss.png"));
        File.WriteAllText(Path.Combine(package, "shaders", Plain), PlainText);
        File.WriteAllText(Path.Combine(package, "assets", "materials", "stripes.mat"), """{ "abyssMaterial": 1, "shader": "acme.demo://shaders/plain.wgsl" }""");
        File.WriteAllText(Path.Combine(package, "assets", "materials", "mossy.mat"), """{ "abyssMaterial": 1, "textures": { "base_color": "acme.demo://textures/moss.png" } }""");
        File.WriteAllText(Path.Combine(package, "assets", "materials", "far.mat"), """{ "abyssMaterial": 1, "shader": "acme.demo://shaders/plain.wgsl" }""");
        var groups = new AddressableSettings();
        groups.Add("Far");
        groups.Write(_game);
        File.WriteAllText(
            Path.Combine(Assets, "scenes", "level.scene"),
            """
            {
              "abyssScene": 1,
              "assets": [
                { "name": "shape", "kind": "mesh", "path": "acme.demo://models/rock.gltf#Meshes/Pyramid" },
                { "name": "stripes", "kind": "material", "path": "acme.demo://materials/stripes.mat" },
                { "name": "mossy", "kind": "material", "path": "acme.demo://materials/mossy.mat" }
              ],
              "entities": [
                { "id": 1, "name": "Striped", "mesh": "shape", "material": "stripes", "transform": {} },
                { "id": 2, "name": "Mossy", "mesh": "shape", "material": "mossy", "transform": { "translation.x": 3 } }
              ]
            }
            """);

        EditorViewModel editor = Editor(Ready(Assets), Assets);
        Assert.Equal("acme.demo", Assert.Single(editor.Project.Packages).Manifest.Id);
        Assert.True(editor.Project.Database.SetAddress("acme.demo://materials/far.mat", new AssetAddress("far", null, "Far")));
        editor.Variants.Drew([new DrawnVariant("acme.demo://plain.wgsl", Warm)]);
        editor.Show();
        editor.Pack.Start(Packed);
        Built(editor);
        Assert.NotNull(editor.Pack.Last?.Written);

        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Mesh, pack.Find("acme.demo://models/rock.gltf").Kind);
            Assert.Equal(PackEntryKind.Material, pack.Find("acme.demo://materials/stripes.mat").Kind);
            Assert.Equal(PackEntryKind.Material, pack.Find("acme.demo://materials/mossy.mat").Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find("acme.demo://textures/moss.png").Kind);
            Assert.Equal(PackEntryKind.Shader, pack.Find("acme.demo://shaders/plain.wgsl").Kind);
            Assert.Equal(PackEntryKind.Shader, pack.Find("acme.demo://shaders/plain.wgsl#1").Kind);
            Assert.Contains("acme.demo://models/rock.gltf", AssetCatalog.Read(pack).Entries.Select(entry => entry.Path));
        }

        // A package's material in a group of its own is in that group's pack, with the shader it runs.
        using (Pack far = Pack.Open(Path.Combine(Path.GetDirectoryName(Packed)!, "far.abypack")))
        {
            Assert.Equal(PackEntryKind.Material, far.Find("acme.demo://materials/far.mat").Kind);
            Assert.Equal(PackEntryKind.Shader, far.Find("acme.demo://shaders/plain.wgsl").Kind);
        }

        World world = Ready(Path.Combine(_game, "player", "assets"));
        world.MountPack(Packed);
        SceneId scene = world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);
        for (int step = 0; step < 2_000 && world.SceneLoader.StateOf(scene) != SceneState.Active; step++)
        {
            world.SceneLoader.Step();
            world.Tick();
            Thread.Sleep(0);
        }

        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        List<ulong> entities = [.. world.EntitiesIn(scene)];
        List<MeshId> meshes = [.. entities.Select(world.MeshOf).OfType<(MeshId Mesh, MaterialId Material)>().Select(drawn => drawn.Mesh)];
        Assert.Equal(2, meshes.Count);
        for (int step = 0; step < 2_000 && meshes.Any(mesh => world.StateOf(mesh) != AssetState.Loaded); step++)
        {
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.All(meshes, mesh => Assert.Equal(AssetState.Loaded, world.StateOf(mesh)));
        MaterialId striped = world.MeshOf(entities.Single(entity => world.EntityName(entity) == "Striped"))!.Value.Material;
        MaterialId mossy = world.MeshOf(entities.Single(entity => world.EntityName(entity) == "Mossy"))!.Value.Material;
        Assert.Equal(world.LoadShader("acme.demo://plain.wgsl"), world.ShaderOf(striped));
        ImageId moss = world.LoadImage("acme.demo://textures/moss.png");
        Assert.Equal(moss.Value, world.SpecOf(mossy).BaseColorTexture);
        Assert.NotEqual(AssetState.Failed, world.StateOf(moss));
        Assert.Empty(world.PackageFolders);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
