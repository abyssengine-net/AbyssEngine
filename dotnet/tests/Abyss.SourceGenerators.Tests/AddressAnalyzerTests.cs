using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A game's code, and a package's, refused where it loads an asset by a string rather than by the key
/// the build writes for it, or makes a key from a string - an error as the game is built, with the key
/// a string written as it is most likely meant; a key, and one made from a saved identity, said nothing of.
/// </summary>
public sealed class AddressAnalyzerTests
{
    private const string Assets = @"C:\Game\assets";

    private const string Shaders = @"C:\Game\shaders";

    private const string Loads = "a game loads an asset by the key the build writes for it";

    private const string FromData = "from saved data, a key is made from its identity: PrefabAddress.FromId(id)";

    private static (string Path, string Text) Sidecar(string relative, string guid, string rest, string root = Assets) =>
        ($@"{root}\{relative.Replace('/', '\\')}.abyss", $$"""{ "version": 1, "guid": "{{guid}}", {{rest}} }""");

    private static readonly (string Path, string Text)[] Project =
    [
        Sidecar("models/pyramid.gltf", "b612f1ee9f5e49a0b04e2e28e9f37485", """ "meshes": [{ "label": "Mesh0/Primitive0", "mesh": "Pyramid", "material": "Stone" }], "materials": [{ "label": "Material0", "name": "Stone" }], "address": "pyramid" """),
        Sidecar("models/fox.glb", "fba788ef5f244de79da49a4380a06761", """ "clips": ["Run", "Walk"], "meshes": [{ "label": "Mesh0/Primitive0", "mesh": "Fox" }], "address": "fox", "labels": ["Animals"] """),
        Sidecar("scenes/moons.scene", "7feed0ff59764b6994f75977bc3666d3", """ "address": "scenes/moons.scene" """),
        Sidecar("textures/stone.png", "11111111111111111111111111111111", """ "import": { } """),
        Sidecar("ui/menu.ui", "22222222222222222222222222222222", """ "address": "menu" """),
        Sidecar("zoo/fox.glb", "33333333333333333333333333333333", """ "clips": ["Jump"], "address": "fox" """),
        Sidecar("glow.wgsl", "44444444444444444444444444444444", """ "import": { } """, Shaders),
        Sidecar("water/deep.wgsl", "55555555555555555555555555555555", """ "import": { } """, Shaders),
    ];

    /// <summary>A key, and a key made from a saved identity, loads as it is; every load by a string is refused, each at its string, with the key it most likely meant.</summary>
    [Fact]
    public void AStringLoadIsAnError()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static void Loads(global::Abyss.Core.World world, global::Abyss.Core.AssetAccess assets, global::Abyss.Core.SceneAccess scenes, global::Abyss.Core.PrefabAddress key, global::Abyss.Core.AssetGuid saved, int number)
                {
                    const string named = "pyramid";
                    assets.LoadPrefab(key);
                    assets.LoadPrefab(global::Abyss.Core.PrefabAddress.FromId(saved));
                    scenes.Load(global::Abyss.Core.SceneAddress.FromId(saved));
                    world.LoadPrefab(key);
                    world.LoadPrefab("pyramid");
                    world.LoadPrefab("models/pyramid.gltf");
                    world.LoadPrefab(named);
                    world.LoadPrefab($"levels/{number}");
                    world.LoadImage("textures/stone.png");
                    world.LoadClip("fox#Walk");
                    world.LoadClip("fox#Wlak");
                    world.LoadClip("fox#Jump");
                    world.LoadClip("pyramid#Spin");
                    world.LoadClip("fxo#Walk");
                    world.LoadMesh("pyramid#Mesh0/Primitive0");
                    world.LoadMesh("pyramid#Mesh0/Primitive1");
                    world.LoadMesh("fox#Wak");
                    world.LoadMaterial("pyramid#Material0");
                    world.LoadMaterial("pyramid#Materal0");
                    world.LoadMaterial("pyramid#Mesh0/Primitive0");
                    world.LoadMaterial("pyramid#Mesh0/Primitve0");
                    world.LoadPrefabs("Animals");
                    world.LoadPrefabs("Animls");
                    world.LoadPrefabs("Nobody");
                    world.Labeled("Animals");
                    world.Addressed("fox");
                    world.SceneLoader.Load("scenes/moons.scene");
                    global::Abyss.Core.Scenes.SceneFile.Open(world, "scenes/moon.scene");
                    world.LoadShader("glow.wgsl");
                    world.LoadShader("water/deep.wgsl");
                    world.LoadShader("glwo.wgsl");
                    world.LoadPrefab("pyramd");
                    world.LoadPrefab("modles/pyramid.gltf");
                    world.LoadImage("textures/stoen.png");
                    world.LoadImage("nothing/like/it.png");
                    world.LoadPrefab("menu");
                    world.LoadPrefab("");
                    world.LoadMaterial("materials/stone.mat");
                    world.LoadAudioClip(number.ToString());
                    System.Func<string, global::Abyss.Core.PrefabId> taken = world.LoadPrefab;
                    System.Func<global::Abyss.Core.PrefabAddress, global::Abyss.Core.PrefabId> keyed = world.LoadPrefab;
                }
            }
            """;

        IReadOnlyList<Diagnostic> said = Analyze(code, Project);

        Assert.All(said, diagnostic =>
        {
            Assert.Equal("ABYSS026", diagnostic.Id);
            Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        });
        Assert.Equal(Enumerable.Range(12, 36), said.Select(diagnostic => diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1));
        Assert.Equal(
            [
                $"'pyramid' is a string, and {Loads}: Addresses.Pyramid is 'pyramid'",
                $"'models/pyramid.gltf' is a string, and {Loads}: Addresses.Pyramid is 'models/pyramid.gltf'",
                $"'pyramid' is a string, and {Loads}: Addresses.Pyramid is 'pyramid'",
                $"LoadPrefab is given a string: {Loads} — Addresses, Labels, Shaders — not by a string; {FromData}",
                $"'textures/stone.png' is a string, and {Loads}: 'textures/stone.png' is not addressable, so it has no key: tick it Addressable, and its key is written as the game is built",
                $"'fox#Walk' is a string, and {Loads}: Addresses.Fox.Walk is 'fox#Walk'",
                $"'fox#Wlak' is a string, and {Loads}: Addresses.Fox has no clip 'Wlak'; Addresses.Fox.Walk is 'Walk'",
                $"'fox#Jump' is a string, and {Loads}: Addresses.Fox has no clip 'Jump'",
                $"'pyramid#Spin' is a string, and {Loads}: Addresses.Pyramid has no clip 'Spin'",
                $"'fxo#Walk' is a string, and {Loads}: no asset is 'fxo'; Addresses.Fox.Walk is 'fox#Walk'",
                $"'pyramid#Mesh0/Primitive0' is a string, and {Loads}: Addresses.Pyramid.Meshes.Pyramid is 'pyramid#Mesh0/Primitive0'",
                $"'pyramid#Mesh0/Primitive1' is a string, and {Loads}: Addresses.Pyramid has no mesh 'Mesh0/Primitive1'; Addresses.Pyramid.Meshes.Pyramid is 'Mesh0/Primitive0'",
                $"'fox#Wak' is a string, and {Loads}: Addresses.Fox has no mesh 'Wak'",
                $"'pyramid#Material0' is a string, and {Loads}: Addresses.Pyramid.Materials.Stone is 'pyramid#Material0'",
                $"'pyramid#Materal0' is a string, and {Loads}: Addresses.Pyramid has no material 'Materal0'; Addresses.Pyramid.Materials.Stone is 'Material0'",
                $"'pyramid#Mesh0/Primitive0' is a string, and {Loads}: Addresses.Pyramid.Meshes.Pyramid is 'pyramid#Mesh0/Primitive0', a mesh, which LoadMesh takes",
                $"'pyramid#Mesh0/Primitve0' is a string, and {Loads}: Addresses.Pyramid has no material 'Mesh0/Primitve0'",
                $"'Animals' is a string, and {Loads}: Labels.Animals is 'Animals'",
                $"'Animls' is a string, and {Loads}: no addressable asset carries the label 'Animls'; Labels.Animals is 'Animals'",
                $"'Nobody' is a string, and {Loads}: no addressable asset carries the label 'Nobody'",
                $"'Animals' is a string, and {Loads}: Labels.Animals is 'Animals'",
                $"'fox' is a string, and {Loads}: Addresses.Fox is 'fox'",
                $"'scenes/moons.scene' is a string, and {Loads}: Addresses.Scenes.Moons is 'scenes/moons.scene'",
                $"'scenes/moon.scene' is a string, and {Loads}: no asset is 'scenes/moon.scene'; Addresses.Scenes.Moons is 'scenes/moons.scene'",
                $"'glow.wgsl' is a string, and {Loads}: Shaders.Glow is 'glow.wgsl'",
                $"'water/deep.wgsl' is a string, and {Loads}: Shaders.Water.Deep is 'water/deep.wgsl'",
                $"'glwo.wgsl' is a string, and {Loads}: no shader is 'glwo.wgsl'; Shaders.Glow is 'glow.wgsl'",
                $"'pyramd' is a string, and {Loads}: no asset is 'pyramd'; Addresses.Pyramid is 'pyramid'",
                $"'modles/pyramid.gltf' is a string, and {Loads}: no asset is 'modles/pyramid.gltf'; Addresses.Pyramid is 'models/pyramid.gltf'",
                $"'textures/stoen.png' is a string, and {Loads}: no asset is 'textures/stoen.png'; the nearest is 'textures/stone.png'",
                $"'nothing/like/it.png' is a string, and {Loads}; {FromData}",
                $"'menu' is a string, and {Loads}: 'menu' is the address of a file nothing loads by a key",
                $"'' is a string, and {Loads}; {FromData}",
                $"'materials/stone.mat' is a string, and {Loads}; {FromData}",
                $"LoadAudioClip is given a string: {Loads} — Addresses, Labels, Shaders — not by a string; {FromData}",
                $"LoadPrefab is given a string: {Loads} — Addresses, Labels, Shaders — not by a string; {FromData}",
            ],
            Messages(said));
    }

    /// <summary>A key made from a string is refused, with the key the build wrote for what it names; one made from an identity is not.</summary>
    [Fact]
    public void AKeyMadeFromAStringIsAnError()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static void Makes(global::Abyss.Core.AssetGuid saved, int number)
                {
                    _ = global::Abyss.Core.PrefabAddress.FromId(saved);
                    _ = global::Abyss.Core.ClipAddress.FromId(saved, "Walk");
                    _ = new global::Abyss.Core.PrefabAddress("pyramid");
                    _ = new global::Abyss.Core.ClipAddress("fox#Wlak");
                    _ = new global::Abyss.Core.ShaderAddress("glow.wgsl");
                    _ = new global::Abyss.Core.MeshAddress("pyramid#Mesh0/Primitve0");
                    _ = new global::Abyss.Core.MaterialAddress("pyramid#Material1");
                    _ = new global::Abyss.Core.LabelName("Animals");
                    global::Abyss.Core.SceneAddress made = new(number.ToString());
                    _ = new global::Abyss.Core.ImageAddress("nothing/like/it.png", saved.ToString());
                }
            }
            """;

        IReadOnlyList<Diagnostic> said = Analyze(code, Project);

        Assert.All(said, diagnostic => Assert.Equal("ABYSS026", diagnostic.Id));
        Assert.Equal(Enumerable.Range(9, 8), said.Select(diagnostic => diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1));
        const string Build = "is the build's, written for each addressable asset";
        Assert.Equal(
            [
                $"PrefabAddress is made from a string: a key {Build} — Addresses.Pyramid is 'pyramid'; {FromData}",
                $"ClipAddress is made from a string: a key {Build} — Addresses.Fox has no clip 'Wlak'; Addresses.Fox.Walk is 'Walk'; {FromData}",
                $"ShaderAddress is made from a string: a key {Build} — Shaders.Glow is 'glow.wgsl'; {FromData}",
                $"MeshAddress is made from a string: a key {Build} — Addresses.Pyramid has no mesh 'Mesh0/Primitve0'; Addresses.Pyramid.Meshes.Pyramid is 'Mesh0/Primitive0'; {FromData}",
                $"MaterialAddress is made from a string: a key {Build} — Addresses.Pyramid has no material 'Material1'; Addresses.Pyramid.Materials.Stone is 'Material0'; {FromData}",
                $"LabelName is made from a string: a label's name {Build} — Labels.Animals is 'Animals'; {FromData}",
                $"SceneAddress is made from a string: a key {Build}; {FromData}",
                $"ImageAddress is made from a string: a key {Build}; {FromData}",
            ],
            Messages(said));
    }

    /// <summary>A package's code is held to keys as a game's is, its shaders named after its id; a project that is neither is said nothing of.</summary>
    [Fact]
    public void APackageIsHeldToKeysAndNothingElseIs()
    {
        const string PackageShaders = @"C:\Game\packages\acme.demo\shaders";
        const string code = """
            namespace Acme.Demo;

            public static class Probe
            {
                public static void Loads(global::Abyss.Core.World world)
                {
                    world.LoadShader("acme.demo://noise.wgsl");
                    world.LoadPrefab("nothing at all");
                }
            }
            """;
        (string Path, string Text)[] package = [Sidecar("noise.wgsl", "66666666666666666666666666666666", """ "import": { } """, PackageShaders)];

        Assert.Equal(
            [
                $"'acme.demo://noise.wgsl' is a string, and {Loads}: Shaders.Noise is 'acme.demo://noise.wgsl'",
                $"'nothing at all' is a string, and {Loads}; {FromData}",
            ],
            Messages(Analyze(code, package, Kind.Package, assets: null, shaders: PackageShaders)));

        // Wherever its assets are said to be, or nowhere: a string is refused all the same.
        Assert.Equal(2, Analyze(code, Project, assets: null, shaders: null).Count);
        Assert.Equal(2, Analyze(code, Project, assets: " ").Count);
        Assert.Empty(Analyze(code, Project, Kind.Other));
    }

    /// <summary>
    /// A blend shape of a model of the game's named by a string written as it is is refused at the
    /// string, with its key; a key, a string worked out, and a name no model's shape has, are not.
    /// </summary>
    [Fact]
    public void ABlendShapeNamedByAStringIsAnError()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static void Shapes(global::Abyss.Core.World world, ulong face, global::Abyss.Core.BlendShapeKey key, string downloaded)
                {
                    global::Abyss.Core.BlendShapes shapes = world.BlendShapes(face);
                    shapes[key] = 1f;
                    shapes[downloaded] = 1f;
                    shapes["Grin"] = 1f;
                    shapes["Smile"] = 0.5f;
                    _ = shapes.Has("Blink");
                }
            }
            """;
        (string Path, string Text)[] project =
        [
            .. Project,
            Sidecar("models/face.gltf", "77777777777777777777777777777777", """ "address": "face", "blendShapes": [{ "name": "Smile", "index": 0 }, { "name": "Blink", "index": 1 }] """),
        ];

        const string Rest = "which a build checks where the model changes; a string names a shape of a model the game downloads";
        Assert.Equal(
            [
                $"'Smile' is a blend shape of models/face.gltf: its weight is set by its key, Addresses.Face.BlendShapes.Smile, {Rest}",
                $"'Blink' is a blend shape of models/face.gltf: its weight is set by its key, Addresses.Face.BlendShapes.Blink, {Rest}",
            ],
            Messages(Analyze(code, project)));
        Assert.Empty(Analyze(code, project, Kind.Other));
    }

    /// <summary>
    /// A value or a texture of a shader of the game's named by a string written as it is is warned of at the string,
    /// with its key in each shader that takes one of that name; a key, a string worked out, a name no shader takes, a
    /// texture's name given as a value's, and a value no key holds, are not.
    /// </summary>
    [Fact]
    public void AShadersValueNamedByAStringIsWarnedOf()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static void Paint(global::Abyss.Core.World world, global::Abyss.Core.MaterialId sea, string picked)
                {
                    world.SetFloat(sea, "speed", 2f);
                    world.SetColor(sea, "tint", global::System.Numerics.Vector4.One);
                    world.SetFloat(sea, picked, 2f);
                    world.SetFloat(sea, "brightness", 2f);
                    world.SetFloat(sea, "ripples", 2f);
                    world.SetTexture(sea, "ripples", null);
                    world.SetWords(sea, "cells", [1u, 2u]);
                    _ = world.GetFloat(sea, "speed");
                }
            }
            """;
        const string Water = """
            struct Params { @color tint: vec4<f32>, speed: f32, cells: vec2<i32> }
            @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
            @group(constants::MATERIAL_BIND_GROUP) @binding(1) var ripples: texture_2d<f32>;
            """;
        const string Lava = """
            struct Params { speed: f32 }
            @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
            """;
        (string Path, string Text)[] project =
        [
            .. Project,
            ($@"{Shaders}\sea.wesl.abyss", """{ "version": 1, "guid": "88888888888888888888888888888888" }"""),
            ($@"{Shaders}\sea.wesl", Water),
            ($@"{Shaders}\hot\lava.wesl.abyss", """{ "version": 1, "guid": "99999999999999999999999999999999" }"""),
            ($@"{Shaders}\hot\lava.wesl", Lava),
        ];

        const string Rest = "which a build checks where the shader changes; a string names one of a shader the game picks as it runs";
        IReadOnlyList<Diagnostic> said = Analyze(code, project);
        Assert.All(said, diagnostic => Assert.Equal(("ABYSS072", DiagnosticSeverity.Warning), (diagnostic.Id, diagnostic.Severity)));
        Assert.Equal(
            [
                $"'speed' is a value of sea.wesl and hot/lava.wesl: set it by its key, Shaders.Sea.Speed or Shaders.Hot.Lava.Speed, {Rest}",
                $"'tint' is a value of sea.wesl: set it by its key, Shaders.Sea.Tint, {Rest}",
                $"'ripples' is a texture of sea.wesl: set it by its key, Shaders.Sea.Ripples, {Rest}",
                $"'speed' is a value of sea.wesl and hot/lava.wesl: set it by its key, Shaders.Sea.Speed or Shaders.Hot.Lava.Speed, {Rest}",
            ],
            Messages(said));
        Assert.Empty(Analyze(code, project, Kind.Other));
    }

    private static string[] Messages(IEnumerable<Diagnostic> said) =>
        [.. said.Select(diagnostic => diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture))];

    private enum Kind
    {
        Game,
        Package,
        Other,
    }

    private static IReadOnlyList<Diagnostic> Analyze(string source, IReadOnlyList<(string Path, string Text)> files, Kind kind = Kind.Game, string? assets = Assets, string? shaders = Shaders)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "AddressAnalyzerTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        var global = new Dictionary<string, string>
        {
            ["build_property.AbyssGame"] = kind == Kind.Game ? "true" : "false",
            ["build_property.AbyssPackage"] = kind == Kind.Package ? "true" : "false",
        };

        if (kind == Kind.Package)
        {
            global["build_property.AbyssPackageId"] = "acme.demo";
        }

        if (assets is not null)
        {
            global["build_property.AbyssAssets"] = assets;
        }

        if (shaders is not null)
        {
            global["build_property.AbyssShaders"] = shaders;
        }

        var options = new AnalyzerOptions([.. files.Select(file => (AdditionalText)new File(file.Path, file.Text))], new Options(global));
        ImmutableArray<Diagnostic> said = compilation
            .WithAnalyzers([new AddressAnalyzer()], options)
            .GetAnalyzerDiagnosticsAsync()
            .GetAwaiter()
            .GetResult();
        return [.. said.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start)];
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.PrefabAddress).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }

    private sealed class File(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class Options(Dictionary<string, string> global) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(global);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values([]);
    }

    private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
    }
}
