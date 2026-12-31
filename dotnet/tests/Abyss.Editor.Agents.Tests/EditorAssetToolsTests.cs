using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;

namespace Abyss.Editor.Agents.Tests;

/// <summary>
/// The tools that read and change the game's assets as the Inspector does, called as the server calls them: a
/// texture's, a model's and a sound clip's import settings, named by their Inspector labels and written as Apply
/// writes them, nothing written where anything given is refused; a file's or folder's address row; and a material's
/// shader, values and textures and a data asset's fields, written to the file as one step of the editor's undo.
/// </summary>
public sealed class EditorAssetToolsTests : IDisposable
{
    private const string Glow =
        """
        import bevy_pbr::render::forward_io::VertexOutput;

        struct Params {
            @hdr_color glow_color: vec4<f32>,
            @default(2) @range(0.0, 10.0) speed: f32,
            steps: i32,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
        @group(constants::MATERIAL_BIND_GROUP) @binding(1) var noise: texture_2d<f32>;
        @group(constants::MATERIAL_BIND_GROUP) @binding(2) var noise_sampler: sampler;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            return params.glow_color;
        }
        """;

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-agent-assets-{Guid.NewGuid():N}", "Lantern");
    private readonly List<World> _worlds = [];

    public EditorAssetToolsTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "art"));
        Directory.CreateDirectory(Path.Combine(Assets, "props"));
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        File.WriteAllBytes(Path.Combine(Assets, "art", "rock.png"), Png(64, 64));
        File.WriteAllText(Path.Combine(Assets, "props", "crate.gltf"), """{ "asset": { "version": "2.0" } }""");
        File.WriteAllBytes(Path.Combine(Assets, "props", "creak.wav"), Wav());
        File.WriteAllText(Path.Combine(Assets, "props", "crate.prefab"), """{ "abyssScene": 1, "assets": [], "entities": [ { "name": "Crate", "transform": {} } ] }""");
        File.WriteAllText(Path.Combine(_game, "settings", "addressables.json"), """{ "abyssAddressables": 1, "groups": [ { "name": "Level 2" } ] }""");
        Directory.CreateDirectory(Path.Combine(Assets, "materials"));
        Directory.CreateDirectory(Path.Combine(Assets, "gems"));
        Directory.CreateDirectory(Path.Combine(_game, "shaders"));
        File.WriteAllText(Stone, """{ "abyssMaterial": 1, "shader": "standard", "values": { "metallic": 0.25 } }""");
        File.WriteAllText(Path.Combine(_game, "shaders", "glow.wgsl"), Glow);
        File.WriteAllText(Ruby, """{"abyssAsset": 1, "type": "Tests.Gem", "fields": {"Shine": 0.75, "Price": 120, "Name": "Ruby"}}""");
        File.WriteAllText(Path.Combine(Assets, "gems", "Odd.asset"), """{"abyssAsset": 1, "type": "Tests.Gone", "fields": {}}""");
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Stone => Path.Combine(Assets, "materials", "stone.mat");

    private string Ruby => Path.Combine(Assets, "gems", "Ruby.asset");

    /// <summary>A kind of data asset as a game's code would declare it, described by hand where the generator would.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Gem
    {
        public float Shine;
        public int Price;
        public PrefabRef Model;
        public FixedText32 Name;
        public int Cut;
        public int Facets;
    }

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A texture's settings are read as its Inspector shows them, what nothing said as what it is, each with what it
    /// may be set to; what its type hides is left out; each platform's Max Size and Compression are the Default's.
    /// </summary>
    [Fact]
    public async Task ATexturesSettingsAreReadAsItsInspectorShowsThem()
    {
        (EditorTools tools, _) = Editor();

        JsonNode rock = Parse(await tools.InspectAsset("assets/art/rock.png"));
        Assert.Equal("assets/art/rock.png", (string?)rock["path"]);
        Assert.Equal("texture", (string?)rock["kind"]);
        Assert.NotNull((string?)rock["id"]);

        JsonNode settings = rock["settings"]!;
        Assert.Equal("default", (string?)settings["textureType"]);
        Assert.Equal("bilinear", (string?)settings["filterMode"]);
        Assert.Equal("repeat", (string?)settings["wrapMode"]);
        Assert.Null(settings["wrapV"]);
        Assert.True((bool)settings["generateMipmaps"]!);
        Assert.Equal(2048, (int)settings["maxSize"]!);
        Assert.Equal("normalQuality", (string?)settings["compression"]);
        Assert.Null(settings["spriteMode"]);

        JsonNode options = rock["options"]!;
        Assert.Equal(["default", "normalMap", "sprite", "singleChannel", "cubemap"], Words(options["textureType"]!));
        Assert.Equal(16, (int)options["anisoLevel"]!["max"]!);
        Assert.Null(options["srgb"]);
        Assert.Equal(["automatic", "astc4x4", "astc5x5", "astc6x6", "astc8x8"], Words(options["platforms"]!["format"]!));

        JsonNode android = rock["platforms"]!["android"]!;
        Assert.False((bool)android["override"]!);
        Assert.Equal(2048, (int)android["maxSize"]!);
        Assert.Null(rock["platforms"]!["desktop"]!["format"]);

        Assert.False((bool)rock["address"]!["addressable"]!);
        Assert.Equal(["Default", "Level 2"], Words(rock["address"]!["groups"]!));
    }

    /// <summary>
    /// Settings are written as Apply writes them, into the sidecar, set in the Inspector's order whatever order they
    /// were given in: the type first, which a sprite's mipmaps and wrap follow, then what was given after it.
    /// </summary>
    [Fact]
    public async Task ATexturesSettingsAreWrittenAsApplyWritesThem()
    {
        (EditorTools tools, _) = Editor();

        JsonNode rock = Parse(await tools.SetAsset("assets/art/rock.png", Json("""{ "wrapMode": "mirror", "Filter Mode": "POINT", "textureType": "sprite", "pixelsPerUnit": 32 }""")));
        JsonNode settings = rock["settings"]!;
        Assert.Equal("sprite", (string?)settings["textureType"]);
        Assert.Equal("point", (string?)settings["filterMode"]);
        Assert.Equal("mirror", (string?)settings["wrapMode"]);
        Assert.False((bool)settings["generateMipmaps"]!);
        Assert.Equal("single", (string?)settings["spriteMode"]);
        Assert.Equal(32f, (float)settings["pixelsPerUnit"]!);
        Assert.Null(settings["anisoLevel"]);

        AssetDatabase reopened = AssetDatabase.Open(Assets);
        ImportSettings written = reopened.SettingsOf("art/rock.png");
        Assert.Equal(ImportTextureType.Sprite, written.TextureType);
        Assert.Equal(ImportFilter.Point, written.Filter);
        Assert.Equal(ImportWrap.Mirror, written.Wrap);
        Assert.Equal(32f, reopened.SpritesOf("art/rock.png").PixelsPerUnit);
    }

    /// <summary>
    /// Per Axis is the wrap each way its own, both starting as the one wrap was: V given with it is set after it, and
    /// a wrap both ways again says nothing of down.
    /// </summary>
    [Fact]
    public async Task ATexturesWrapIsSetEachWayUnderPerAxis()
    {
        (EditorTools tools, _) = Editor();

        JsonNode settings = Parse(await tools.SetAsset("assets/art/rock.png", Json("""{ "wrapV": "clamp", "wrapMode": "perAxis" }""")))["settings"]!;
        Assert.Equal("perAxis", (string?)settings["wrapMode"]);
        Assert.Equal("repeat", (string?)settings["wrapU"]);
        Assert.Equal("clamp", (string?)settings["wrapV"]);
        ImportSettings written = AssetDatabase.Open(Assets).SettingsOf("art/rock.png");
        Assert.Equal((ImportWrap.Default, ImportWrap.Clamp), (written.Wrap, written.WrapV));

        settings = Parse(await tools.SetAsset("assets/art/rock.png", Json("""{ "wrapMode": "mirror" }""")))["settings"]!;
        Assert.Equal("mirror", (string?)settings["wrapMode"]);
        Assert.Null(settings["wrapV"]);
        written = AssetDatabase.Open(Assets).SettingsOf("art/rock.png");
        Assert.Equal((ImportWrap.Mirror, ImportWrap.Default), (written.Wrap, written.WrapV));
    }

    /// <summary>
    /// A setting its other settings make meaningless, one there is none of, and a value it does not take are each
    /// refused, saying why, and nothing given with them is written.
    /// </summary>
    [Fact]
    public async Task WhatIsRefusedLeavesTheFileAsItWas()
    {
        (EditorTools tools, _) = Editor();
        string sidecar = File.ReadAllText(Path.Combine(Assets, "art", "rock.png.abyss"));

        await Refused(
            "assets/art/rock.png's anisoLevel means nothing as its other settings are: it is not with filterMode point, nor for a 3D texture",
            tools.SetAsset("assets/art/rock.png", Json("""{ "filterMode": "point", "anisoLevel": 4 }""")));
        await Refused(
            "assets/art/rock.png's spriteMode means nothing as its other settings are: it is only for a texture of the sprite type",
            tools.SetAsset("assets/art/rock.png", Json("""{ "spriteMode": "multiple" }""")));
        await Refused(
            "maxSize is one of 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192, not 1000",
            tools.SetAsset("assets/art/rock.png", Json("""{ "textureType": "normalMap", "maxSize": 1000 }""")));
        Assert.StartsWith(
            "assets/art/rock.png has no setting brightness: its settings are textureType, textureShape,",
            (await Assert.ThrowsAsync<McpException>(() => tools.SetAsset("assets/art/rock.png", Json("""{ "brightness": 2 }""")))).Message);
        await Refused("give settings, platforms, address, material or fields to change", tools.SetAsset("assets/art/rock.png"));

        Assert.Equal(sidecar, File.ReadAllText(Path.Combine(Assets, "art", "rock.png.abyss")));
        Assert.Equal("default", (string?)Parse(await tools.InspectAsset("assets/art/rock.png"))["settings"]!["textureType"]);
    }

    /// <summary>
    /// A platform's own Max Size, Compression and Format are set only with its override on, which may be turned on
    /// with them; the other platforms keep the Default's.
    /// </summary>
    [Fact]
    public async Task APlatformsOwnSettingsAreSetWithItsOverride()
    {
        (EditorTools tools, _) = Editor();

        await Refused(
            "android's maxSize is the Default's while its override is off: give \"override\": true with it",
            tools.SetAsset("assets/art/rock.png", platforms: Json("""{ "android": { "maxSize": 512 } }""")));
        await Refused(
            "desktop has no setting format: it has override, maxSize, compression",
            tools.SetAsset("assets/art/rock.png", platforms: Json("""{ "desktop": { "override": true, "format": "astc6x6" } }""")));

        JsonNode rock = Parse(await tools.SetAsset("assets/art/rock.png", platforms: Json("""{ "Android": { "override": true, "maxSize": 512, "compression": "low quality", "format": "astc6x6" } }""")));
        JsonNode android = rock["platforms"]!["android"]!;
        Assert.True((bool)android["override"]!);
        Assert.Equal(512, (int)android["maxSize"]!);
        Assert.Equal("lowQuality", (string?)android["compression"]);
        Assert.Equal("astc6x6", (string?)android["format"]);
        Assert.False((bool)rock["platforms"]!["ios"]!["override"]!);
        Assert.Equal(2048, (int)rock["settings"]!["maxSize"]!);

        TextureOverride? written = AssetDatabase.Open(Assets).PlatformsOf("art/rock.png").For(TexturePlatform.Android);
        Assert.Equal(512u, written?.MaxSize);
        Assert.Equal(ImportFormat.Astc6x6, written?.Format);

        await Refused(
            "assets/art/rock.png has no platforms' settings: only a texture's Max Size and Compression are its own on each platform, and not a 3D texture's or a cubemap's",
            tools.SetAsset("assets/art/rock.png", Json("""{ "textureType": "cubemap" }"""), Json("""{ "web": { "override": true } }""")));
    }

    /// <summary>A model's settings are written as its Model tab's Apply writes them, a setting its normals make meaningless refused.</summary>
    [Fact]
    public async Task AModelsSettingsAreWritten()
    {
        (EditorTools tools, _) = Editor();

        JsonNode crate = Parse(await tools.InspectAsset("assets/props/crate.gltf"));
        Assert.Equal("model", (string?)crate["kind"]);
        Assert.Equal(1f, (float)crate["settings"]!["scaleFactor"]!);
        Assert.Equal("auto", (string?)crate["settings"]!["indexFormat"]);
        Assert.Null(crate["settings"]!["smoothingAngle"]);
        Assert.Null(crate["settings"]!["bakers"]);

        await Refused(
            "assets/props/crate.gltf's smoothingAngle means nothing as its other settings are: it is only with normals calculate",
            tools.SetAsset("assets/props/crate.gltf", Json("""{ "smoothingAngle": 30 }""")));

        crate = Parse(await tools.SetAsset("assets/props/crate.gltf", Json("""{ "scaleFactor": 2.5, "normals": "calculate", "smoothingAngle": 30, "indexFormat": "uint32", "castShadows": false }""")));
        Assert.Equal(30, (int)crate["settings"]!["smoothingAngle"]!);

        ImportSettings written = AssetDatabase.Open(Assets).SettingsOf("props/crate.gltf");
        Assert.Equal(ImportSettings.ScaleOf(2.5f), written.Scale);
        Assert.Equal(ImportNormals.Calculate, written.Normals);
        Assert.Equal(ImportSettings.SmoothingOf(30), written.SmoothingAngle);
        Assert.Equal(ImportIndexFormat.UInt32, written.IndexFormat);
        Assert.Equal(ImportSettings.Off, written.CastShadows);
    }

    /// <summary>A sound clip's settings are written as its Apply writes them; Quality is Vorbis's, and Sample Rate an override's.</summary>
    [Fact]
    public async Task ASoundClipsSettingsAreWritten()
    {
        (EditorTools tools, _) = Editor();

        JsonNode creak = Parse(await tools.InspectAsset("assets/props/creak.wav"));
        Assert.Equal("audio clip", (string?)creak["kind"]);
        Assert.Equal("preserve", (string?)creak["settings"]!["sampleRateSetting"]);
        Assert.Null(creak["settings"]!["quality"]);

        await Refused(
            "assets/props/creak.wav's quality means nothing as its other settings are: it is only with compressionFormat vorbis",
            tools.SetAsset("assets/props/creak.wav", Json("""{ "compressionFormat": "adpcm", "quality": 40 }""")));

        creak = Parse(await tools.SetAsset("assets/props/creak.wav", Json("""{ "loadType": "streaming", "compressionFormat": "vorbis", "quality": 40, "sampleRateSetting": "override", "sampleRate": 32000, "forceToMono": true }""")));
        Assert.Equal(40, (int)creak["settings"]!["quality"]!);
        Assert.Equal(32000, (int)creak["settings"]!["sampleRate"]!);

        AudioImport written = AssetDatabase.Open(Assets).AudioOf("props/creak.wav");
        Assert.Equal(AudioLoadType.Streaming, written.LoadType);
        Assert.Equal(new AudioEncoding(AudioCompression.Vorbis, 40, 32000, true), written.Encoding);
    }

    /// <summary>
    /// A file is made addressable with its address, labels and group, each written to its sidecar at once; its labels
    /// replaced by those given; a group the project does not have refused; and unticked, it has no address.
    /// </summary>
    [Fact]
    public async Task AFileIsMadeAddressableWithItsAddressLabelsAndGroup()
    {
        (EditorTools tools, _) = Editor();

        JsonNode address = Parse(await tools.SetAsset("assets/art/rock.png", address: Json("""{ "addressable": true, "address": " rock ", "labels": ["props", "level"], "group": "Level 2" }""")))["address"]!;
        Assert.True((bool)address["addressable"]!);
        Assert.Equal("rock", (string?)address["address"]);
        Assert.Equal(["level", "props"], Words(address["labels"]!));
        Assert.Equal("Level 2", (string?)address["group"]);
        Assert.Equal(new AssetAddress("rock", ["props", "level"], "Level 2"), AssetDatabase.Open(Assets).AddressOf("art/rock.png"));

        address = Parse(await tools.SetAsset("assets/art/rock.png", address: Json("""{ "labels": ["level"] }""")))["address"]!;
        Assert.Equal(["level"], Words(address["labels"]!));

        await Refused(
            "group is one of the project's groups, Default, Level 2, not \"Level 3\": the Addressables window makes another",
            tools.SetAsset("assets/art/rock.png", address: Json("""{ "group": "Level 3" }""")));
        await Refused(
            "'ro#ck' cannot be an address: " + AssetAddress.Problem("ro#ck"),
            tools.SetAsset("assets/art/rock.png", address: Json("""{ "address": "ro#ck" }""")));
        await Refused(
            "assets/props/crate.gltf has no address, labels or group while it is not addressable: give \"addressable\": true with them",
            tools.SetAsset("assets/props/crate.gltf", address: Json("""{ "labels": ["props"] }""")));

        address = Parse(await tools.SetAsset("assets/art/rock.png", address: Json("""{ "addressable": false }""")))["address"]!;
        Assert.False((bool)address["addressable"]!);
        Assert.Null(AssetDatabase.Open(Assets).AddressOf("art/rock.png"));
    }

    /// <summary>A folder is made addressable as a file is, and a file in it is then addressable through it, which is where it is changed.</summary>
    [Fact]
    public async Task AFileInAnAddressableFolderIsChangedThroughTheFolder()
    {
        (EditorTools tools, _) = Editor();

        JsonNode props = Parse(await tools.SetAsset("assets/props", address: Json("""{ "addressable": true, "address": "props" }""")));
        Assert.Equal("folder", (string?)props["kind"]);
        Assert.True((bool)props["address"]!["addressable"]!);

        JsonNode crate = Parse(await tools.InspectAsset("assets/props/crate.gltf"))["address"]!;
        Assert.True((bool)crate["addressable"]!);
        Assert.Equal("assets/props", (string?)crate["through"]);
        Assert.Equal("props/crate.gltf", (string?)crate["address"]);

        await Refused(
            "assets/props/crate.gltf is addressable through its folder assets/props, which its address, labels and group are changed through",
            tools.SetAsset("assets/props/crate.gltf", address: Json("""{ "address": "crate" }""")));
    }

    /// <summary>
    /// A file the Inspector shows is changed through what it shows, which shows the change at once; not while it holds
    /// changes the developer has not applied, which would be written with it.
    /// </summary>
    [Fact]
    public async Task TheInspectorsChangesNotAppliedAreNotWrittenOver()
    {
        (EditorTools tools, EditorViewModel editor) = Editor();
        editor.Project.Selected = editor.Project.Entries.Single(entry => entry.Path == "assets/art/rock.png");
        ImportViewModel shown = editor.Project.Import!;

        shown.Filter = ImportFilter.Trilinear;
        await Refused(
            "the Inspector shows changes to assets/art/rock.png not applied: the developer applies or reverts them first",
            tools.SetAsset("assets/art/rock.png", Json("""{ "maxSize": 512 }""")));
        Assert.Equal(ImportFilter.Default, AssetDatabase.Open(Assets).SettingsOf("art/rock.png").Filter);

        shown.Revert.Execute();
        await tools.SetAsset("assets/art/rock.png", Json("""{ "maxSize": 512 }"""));
        Assert.Same(shown, editor.Project.Import);
        Assert.Equal(512u, shown.MaxSize);
        Assert.False(shown.Changed);
    }

    /// <summary>An image the Inspector shows among several picked is changed through what it shows of it, so that shows the change too.</summary>
    [Fact]
    public async Task AnImagePickedAmongSeveralIsChangedThroughTheInspector()
    {
        File.WriteAllBytes(Path.Combine(Assets, "art", "sand.png"), Png(32, 32));
        (EditorTools tools, EditorViewModel editor) = Editor();
        editor.Project.Click(editor.Project.Entries.Single(entry => entry.Path == "assets/art/rock.png"));
        editor.Project.Click(editor.Project.Entries.Single(entry => entry.Path == "assets/art/sand.png"), toggle: true);
        ImportsViewModel shown = Assert.IsType<ImportsViewModel>(editor.Project.Inspected);

        await tools.SetAsset("assets/art/sand.png", Json("""{ "filterMode": "point" }"""));
        Assert.Equal(ImportFilter.Point, shown.Files.Single(file => file.Path == "art/sand.png").Filter);
        Assert.Equal(ImportFilter.Default, shown.Files.Single(file => file.Path == "art/rock.png").Filter);
        Assert.False(shown.Changed);
        Assert.Equal(ImportFilter.Point, AssetDatabase.Open(Assets).SettingsOf("art/sand.png").Filter);
    }

    /// <summary>A file with no import settings says why, and a path outside the game's assets, or with nothing there, is refused.</summary>
    [Fact]
    public async Task WhatHasNoSettingsOrIsNotThereIsRefused()
    {
        (EditorTools tools, _) = Editor();

        JsonNode crate = Parse(await tools.InspectAsset("assets/props/crate.prefab"));
        Assert.Equal("prefab", (string?)crate["kind"]);
        Assert.Equal("a prefab, which has no import settings.", (string?)crate["note"]);
        Assert.Null(crate["settings"]);
        await Refused("assets/props/crate.prefab is a prefab, which has no import settings", tools.SetAsset("assets/props/crate.prefab", Json("""{ "maxSize": 512 }""")));

        await Refused("there is no file or folder at assets/art/moss.png", tools.InspectAsset("assets/art/moss.png"));
        await Refused("../secret.png is not in the game's assets folder", tools.InspectAsset("../secret.png"));
    }

    /// <summary>
    /// A material's values and textures are read as its material holds them, with what Bevy's own surface takes and
    /// the shaders it may run; set, they are written to its file and read again, one step of the editor's undo named
    /// for the agent, which puts the file back.
    /// </summary>
    [Fact]
    public async Task AMaterialsValuesAndTexturesAreSetAndUndone()
    {
        (EditorTools tools, EditorViewModel editor) = Contents();
        string before = File.ReadAllText(Stone);

        JsonNode stone = Parse(await tools.InspectAsset("assets/materials/stone.mat"));
        Assert.Equal("material", (string?)stone["kind"]);
        Assert.Equal("standard", (string?)stone["material"]!["shader"]);
        Assert.Equal(0.25, (double)stone["material"]!["values"]!["metallic"]!);
        Assert.Equal("opaque", (string?)stone["material"]!["values"]!["alpha_mode"]);
        Assert.Null(stone["material"]!["textures"]!["base_color"]);
        JsonNode takes = stone["takes"]!;
        Assert.Equal(1, (double)takes["values"]!["metallic"]!["max"]!);
        Assert.True((bool)takes["values"]!["emissive"]!["hdr"]!);
        Assert.Equal(4, (int)takes["values"]!["base_color"]!["count"]!);
        Assert.Equal("bool", (string?)takes["values"]!["unlit"]!["kind"]);
        Assert.Equal(["opaque", "mask", "blend", "premultiplied", "alpha_to_coverage", "add", "multiply"], Words(takes["values"]!["alpha_mode"]!["options"]!));
        Assert.Equal(["base_color", "emissive", "metallic_roughness", "normal_map", "occlusion"], Words(takes["textures"]!));
        Assert.Equal(["standard", "shaders/glow.wgsl"], Words(stone["shaders"]!));

        JsonNode set = Parse(await tools.SetAsset(
            "assets/materials/stone.mat",
            material: Json("""{ "values": { "metallic": 1, "base_color": [1, 0.5, 0, 1], "alpha_mode": "Blend" }, "textures": { "base_color": "assets/art/rock.png" } }""")));
        Assert.Equal(1, (double)set["material"]!["values"]!["metallic"]!);
        Assert.Equal([1, 0.5, 0, 1], set["material"]!["values"]!["base_color"]!.AsArray().Select(lane => (double)lane!));
        Assert.Equal("blend", (string?)set["material"]!["values"]!["alpha_mode"]);
        Assert.Equal("assets/art/rock.png", (string?)set["material"]!["textures"]!["base_color"]);
        string written = File.ReadAllText(Stone);
        Assert.Contains("\"base_color\": [1, 0.5, 0, 1]", written, StringComparison.Ordinal);
        Assert.Contains("\"base_color\": \"art/rock.png\"", written, StringComparison.Ordinal);
        Assert.Equal("Undo Agent: set stone.mat", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(before, File.ReadAllText(Stone));
        Assert.Equal(0.25, (double)Parse(await tools.InspectAsset("assets/materials/stone.mat"))["material"]!["values"]!["metallic"]!);
    }

    /// <summary>
    /// The textures Bevy's own surface lays by the second UV set are a list of its slots, said as a slot is in any case
    /// and each once, written in its slots' order; an empty list takes the value out of the file.
    /// </summary>
    [Fact]
    public async Task TheTexturesLaidByTheSecondUvSetAreAListOfSlots()
    {
        (EditorTools tools, _) = Contents();
        const string Path = "assets/materials/stone.mat";

        JsonNode takes = Parse(await tools.InspectAsset(Path))["takes"]!["values"]!["uv1_textures"]!;
        Assert.Equal("words", (string?)takes["kind"]);
        Assert.Equal(["base_color", "emissive", "metallic_roughness", "normal_map", "occlusion"], Words(takes["options"]!));

        JsonNode set = Parse(await tools.SetAsset(Path, material: Json("""{ "values": { "uv1_textures": ["Occlusion", "normal map", "occlusion"] } }""")));
        Assert.Equal(["normal_map", "occlusion"], Words(set["material"]!["values"]!["uv1_textures"]!));
        Assert.Contains("\"uv1_textures\": [\"normal_map\", \"occlusion\"]", File.ReadAllText(Stone), StringComparison.Ordinal);

        // A rule named with underscores, as a slot is.
        JsonNode covered = Parse(await tools.SetAsset(Path, material: Json("""{ "values": { "alpha_mode": "alpha_to_coverage" } }""")));
        Assert.Equal("alpha_to_coverage", (string?)covered["material"]!["values"]!["alpha_mode"]);

        JsonNode emptied = Parse(await tools.SetAsset(Path, material: Json("""{ "values": { "uv1_textures": [] } }""")));
        Assert.Null(emptied["material"]!["values"]!["uv1_textures"]);
        Assert.DoesNotContain("uv1_textures", File.ReadAllText(Stone), StringComparison.Ordinal);
    }

    /// <summary>
    /// A shader given is run, by its name in the shaders folder too, and the values and textures given with it are
    /// its own, read from it: an HDR color, the ends of a slider, a whole number. What Bevy's own surface took stays
    /// in the file, for choosing it again.
    /// </summary>
    [Fact]
    public async Task AMaterialRunsAShaderGivenWithItsValues()
    {
        (EditorTools tools, _) = Contents();

        JsonNode glowing = Parse(await tools.SetAsset(
            "assets/materials/stone.mat",
            material: Json("""{ "shader": "glow.wgsl", "values": { "speed": 4, "glow_color": [2, 1, 0, 1], "steps": -3 }, "textures": { "noise": "assets/art/rock.png" } }""")));
        JsonNode material = glowing["material"]!;
        Assert.Equal("shaders/glow.wgsl", (string?)material["shader"]);
        Assert.Equal(4, (double)material["values"]!["speed"]!);
        Assert.Equal(-3, (int)material["values"]!["steps"]!);
        Assert.Equal([2, 1, 0, 1], material["values"]!["glow_color"]!.AsArray().Select(lane => (double)lane!));
        Assert.Null(material["values"]!["metallic"]);
        Assert.Equal("assets/art/rock.png", (string?)material["textures"]!["noise"]);

        JsonNode takes = glowing["takes"]!;
        Assert.Equal(10, (double)takes["values"]!["speed"]!["max"]!);
        Assert.True((bool)takes["values"]!["glow_color"]!["hdr"]!);
        Assert.Equal("i32", (string?)takes["values"]!["steps"]!["kind"]);
        Assert.NotNull(takes["values"]!["alpha_mode"]);
        Assert.Equal(["noise"], Words(takes["textures"]!));
        Assert.Contains("\"metallic\": 0.25", File.ReadAllText(Stone), StringComparison.Ordinal);
    }

    /// <summary>
    /// What a material's shader does not take, a value of another shape or past its ends, a slot it has not, a file
    /// that is no image, a shader the game has not, and a file that is no material, are each refused, the file left
    /// as it was and nothing remembered to undo.
    /// </summary>
    [Fact]
    public async Task WhatAMaterialDoesNotTakeIsRefused()
    {
        (EditorTools tools, EditorViewModel editor) = Contents();
        string before = File.ReadAllText(Stone);
        const string Path = "assets/materials/stone.mat";

        await Refused(
            "Bevy's own surface takes no value speed: it takes base_color, emissive, metallic, perceptual_roughness, reflectance, alpha_cutoff, tiling, offset, unlit, double_sided, flip_normal_map_y, vertex_colors, alpha_mode, uv1_textures",
            tools.SetAsset(Path, material: Json("""{ "values": { "speed": 4 } }""")));
        await Refused("metallic is between 0 and 1, not 2", tools.SetAsset(Path, material: Json("""{ "values": { "metallic": 2 } }""")));
        await Refused(
            "base_color is a list of 4 numbers, a color's red, green, blue in sRGB and alpha, not [1, 0, 0]",
            tools.SetAsset(Path, material: Json("""{ "values": { "base_color": [1, 0, 0] } }""")));
        await Refused(
            "alpha_mode is one of opaque, mask, blend, premultiplied, alpha_to_coverage, add, multiply, not \"see-through\"",
            tools.SetAsset(Path, material: Json("""{ "values": { "alpha_mode": "see-through" } }""")));
        await Refused("unlit is true or false, not 1", tools.SetAsset(Path, material: Json("""{ "values": { "unlit": 1 } }""")));
        await Refused(
            "uv1_textures is a list of any of base_color, emissive, metallic_roughness, normal_map, occlusion, not \"occlusion\"",
            tools.SetAsset(Path, material: Json("""{ "values": { "uv1_textures": "occlusion" } }""")));
        await Refused(
            "uv1_textures lists any of base_color, emissive, metallic_roughness, normal_map, occlusion, not \"detail\"",
            tools.SetAsset(Path, material: Json("""{ "values": { "uv1_textures": ["occlusion", "detail"] } }""")));
        await Refused(
            "Bevy's own surface has no texture noise: its textures are base_color, emissive, metallic_roughness, normal_map, occlusion",
            tools.SetAsset(Path, material: Json("""{ "textures": { "noise": "assets/art/rock.png" } }""")));
        await Refused(
            "assets/props/creak.wav is no image a material's texture takes: those are the game's images but a Cubemap or a 3D texture, its localized images and its render textures",
            tools.SetAsset(Path, material: Json("""{ "textures": { "base_color": "assets/props/creak.wav" } }""")));
        await Refused("shader is one of standard, shaders/glow.wgsl, not \"plasma.wgsl\"", tools.SetAsset(Path, material: Json("""{ "shader": "plasma.wgsl" }""")));

        // Checked against the shader given with them, not the one it runs.
        await Refused(
            "shaders/glow.wgsl takes no value metallic: it takes glow_color, speed, steps, alpha_mode, double_sided",
            tools.SetAsset(Path, material: Json("""{ "shader": "shaders/glow.wgsl", "values": { "metallic": 1 } }""")));
        await Refused(
            "assets/props/crate.prefab has no shader, values or textures: only a material file's .mat has",
            tools.SetAsset("assets/props/crate.prefab", material: Json("""{ "values": {} }""")));

        Assert.Equal(before, File.ReadAllText(Stone));
        Assert.Equal("Undo", editor.History.UndoName);
    }

    /// <summary>
    /// A data asset's fields are read as its file says them, over what its kind starts as, with what each is: a
    /// slider's ends, the kind of file it names, a fixed text's room, an enum's names. Set - a file by its path, an
    /// enum's value by its name, a flags enum's by its members' - they are written to its file, one step of the editor's undo, which puts it back.
    /// </summary>
    [Fact]
    public async Task ADataAssetsFieldsAreSetAndUndone()
    {
        (EditorTools tools, EditorViewModel editor) = Contents();
        string before = File.ReadAllText(Ruby);

        JsonNode ruby = Parse(await tools.InspectAsset("assets/gems/Ruby.asset"));
        Assert.Equal("data asset", (string?)ruby["kind"]);
        Assert.Equal("Tests.Gem", (string?)ruby["type"]);
        Assert.Equal("Gem", (string?)ruby["title"]);
        JsonNode fields = ruby["fields"]!;
        Assert.Equal(0.75, (double)fields["Shine"]!);
        Assert.Equal(120, (int)fields["Price"]!);
        Assert.Equal("Ruby", (string?)fields["Name"]);
        Assert.Null(fields["Model"]);
        Assert.Equal("Round", (string?)fields["Cut"]);
        Assert.Empty(fields["Facets"]!.AsArray());
        JsonNode about = ruby["about"]!;
        Assert.Equal(1, (double)about["Shine"]!["max"]!);
        Assert.Equal("i32", (string?)about["Price"]!["kind"]);
        Assert.Equal("a prefab or a model", (string?)about["Model"]!["takes"]);
        Assert.Equal(32, (int)about["Name"]!["bytes"]!);
        Assert.Equal(["Round", "Princess", "Emerald"], Words(about["Cut"]!["options"]!));

        JsonNode set = Parse(await tools.SetAsset(
            "assets/gems/Ruby.asset",
            fields: Json("""{ "Shine": 0.5, "Price": 300, "Name": "Star Ruby", "Model": "assets/props/crate.prefab", "Cut": "emerald", "Facets": ["Table", "Pavilion"] }""")));
        fields = set["fields"]!;
        Assert.Equal(0.5, (double)fields["Shine"]!);
        Assert.Equal(300, (int)fields["Price"]!);
        Assert.Equal("Star Ruby", (string?)fields["Name"]);
        Assert.Equal("assets/props/crate.prefab", (string?)fields["Model"]);
        Assert.Equal("Emerald", (string?)fields["Cut"]);
        Assert.Equal(["Table", "Pavilion"], Words(fields["Facets"]!));
        string written = File.ReadAllText(Ruby);
        Assert.Contains("\"Cut\": \"Emerald\"", written, StringComparison.Ordinal);
        Assert.Contains("\"Facets\": \"Table, Pavilion\"", written, StringComparison.Ordinal);
        Assert.Contains("\"path\": \"props/crate.prefab\"", written, StringComparison.Ordinal);
        Assert.Equal("Undo Agent: set Ruby.asset", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(before, File.ReadAllText(Ruby));
        Assert.Equal(120, (int)Parse(await tools.InspectAsset("assets/gems/Ruby.asset"))["fields"]!["Price"]!);
    }

    /// <summary>
    /// A field its kind has not, a number past its ends or not whole where it holds a whole one, a text past its room,
    /// a file of another kind, an enum's name it has not, a kind no script declares, and a file that is no data asset,
    /// are each refused, the file left as it was.
    /// </summary>
    [Fact]
    public async Task WhatADataAssetDoesNotHoldIsRefused()
    {
        (EditorTools tools, EditorViewModel editor) = Contents();
        string before = File.ReadAllText(Ruby);
        const string Path = "assets/gems/Ruby.asset";

        await Refused("a Gem has no field Weight: its fields are Shine, Price, Model, Name, Cut, Facets", tools.SetAsset(Path, fields: Json("""{ "Weight": 3 }""")));
        await Refused("Shine is between 0 and 1, not 2", tools.SetAsset(Path, fields: Json("""{ "Shine": 2 }""")));
        await Refused("Price is a whole number from -2147483648 to 2147483647, not 1.5", tools.SetAsset(Path, fields: Json("""{ "Price": 1.5 }""")));
        await Refused(
            "Name holds 32 bytes of UTF-8, and \"The Great Ruby of the Western Mountains\" takes 39",
            tools.SetAsset(Path, fields: Json("""{ "Name": "The Great Ruby of the Western Mountains" }""")));
        await Refused("assets/props/creak.wav is not what Model takes: it takes a prefab or a model", tools.SetAsset(Path, fields: Json("""{ "Model": "assets/props/creak.wav" }""")));
        await Refused("Cut is one of Round, Princess, Emerald, not \"Oval\"", tools.SetAsset(Path, fields: Json("""{ "Cut": "Oval" }""")));
        await Refused(
            "assets/gems/Odd.asset's fields cannot be set: It is a Tests.Gone, which no script of the game's declares: build the game, or put the struct back.",
            tools.SetAsset("assets/gems/Odd.asset", fields: Json("""{ "Shine": 1 }""")));
        await Refused("assets/art/rock.png has no fields: only a data asset's .asset file has", tools.SetAsset("assets/art/rock.png", fields: Json("""{ "Shine": 1 }""")));

        Assert.Equal(before, File.ReadAllText(Ruby));
        Assert.Equal("Undo", editor.History.UndoName);
    }

    /// <summary>An editor over a world of its own, with the game <c>Lantern</c> open: a texture, a model, a sound clip and a prefab, and a group besides the Default.</summary>
    private (EditorTools Tools, EditorViewModel Editor) Editor()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets));
        return (new EditorTools(editor, new Immediately(world)), editor);
    }

    /// <summary>
    /// An editor as <see cref="Editor"/> makes, with the game's shaders folder, and the kind of data asset its scripts
    /// declare, <c>Tests.Gem</c>, as a capture has told it.
    /// </summary>
    private (EditorTools Tools, EditorViewModel Editor) Contents()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        world.RegisterDataAsset(
            [new ComponentFieldSpec("Shine", 0, FieldKind.F32, 1), new ComponentFieldSpec("Price", 4, FieldKind.I32, 1), new ComponentFieldSpec("Model", 8, FieldKind.U64, 2), new ComponentFieldSpec("Name", 24, FieldKind.U8, 32), new ComponentFieldSpec("Cut", 56, FieldKind.I32, 1), new ComponentFieldSpec("Facets", 60, FieldKind.I32, 1)],
            [
                new FieldHint("Shine") { Range = new FieldRange(0, 1) },
                new FieldHint("Model") { Asset = FieldAsset.Prefab },
                new FieldHint("Name") { Text = true },
                new FieldHint("Cut") { Choices = [new FieldChoice("Round", 0), new FieldChoice("Princess", 1), new FieldChoice("Emerald", 2)] },
                new FieldHint("Facets") { Flags = true, Choices = [new FieldChoice("Table", 1), new FieldChoice("Crown", 2), new FieldChoice("Pavilion", 4)] },
            ],
            "Tests.Gem",
            "Gem",
            "Treasure",
            new Gem { Shine = 0.5f, Price = 10 });
        var editor = new EditorViewModel(new Immediately(world));
        editor.Saver.Root = Assets;
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["shaders"]);
        editor.Project.ShadersFolder = "shaders";
        editor.Refresh();
        editor.Show();
        return (new EditorTools(editor, new Immediately(world)), editor);
    }

    private static async Task Refused(string why, Task<string> call) =>
        Assert.Equal(why, (await Assert.ThrowsAsync<McpException>(() => call)).Message);

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static JsonNode Parse(string text) => JsonNode.Parse(text)!;

    private static List<string?> Words(JsonNode list) => [.. list.AsArray().Select(word => (string?)word)];

    /// <summary>The start of a PNG of the given size: its signature and its header chunk.</summary>
    private static byte[] Png(uint width, uint height)
    {
        byte[] png = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 0, 0, 0, 0, 0, 8, 6, 0, 0, 0, 0, 0, 0, 0];
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), height);
        return png;
    }

    /// <summary>A WAV of a few silent 16-bit mono samples at 22,050 Hz.</summary>
    private static byte[] Wav()
    {
        const int samples = 16;
        byte[] wav = new byte[44 + (samples * 2)];
        "RIFF"u8.CopyTo(wav);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4), wav.Length - 8);
        "WAVEfmt "u8.CopyTo(wav.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24), 22_050);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28), 44_100);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(34), 16);
        "data"u8.CopyTo(wav.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40), samples * 2);
        return wav;
    }
}
