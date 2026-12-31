using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Abyss.Core;
using Abyss.SourceGenerators;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The keys a game's build writes for a shader's values and textures are what the engine reads out of it: the build
/// reads the shader's text in C#, without the engine's library, and the engine reads it as it loads the shader, so
/// the two are held to the same names and types over every shader the engine ships, its templates, and shaders
/// written to catch a reader out.
/// </summary>
public sealed partial class ShaderKeysTests : IDisposable
{
    /// <summary>Comments, attributes, a struct named in a comment before the real one, and a value no key holds.</summary>
    private const string Tricky =
        """
        import bevy_pbr::render::forward_io::VertexOutput;

        // struct Params { decoy: f32 }
        /* struct Params { other: vec4<f32> } */
        struct Params {
            @color @default(1, 0.5, 0) glow_color: vec3<f32>,
            @default(2) @range(0.0, 8.0) speed: f32,
            tiling : vec2 < f32 >,
            @default(3) steps: i32,
            seed: u32,
            cells: vec2<i32>,
            from_world: mat4x4<f32>,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
        @group(constants::MATERIAL_BIND_GROUP) @binding(1) var noise: texture_2d<f32>;
        @group(constants::MATERIAL_BIND_GROUP) @binding(2) var noise_sampler: sampler;
        @group(constants::MATERIAL_BIND_GROUP) @binding(7) var last: texture_2d<f32>;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            return vec4<f32>(params.glow_color, 1.0);
        }
        """;

    /// <summary>A sprite's, whose values and textures start at binding 20.</summary>
    private const string Sprite =
        """
        import bevy_sprite_render::mesh2d::vertex_output::VertexOutput;

        struct Shine {
            @default(1) glint: f32,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(20) var<uniform> shine: Shine;
        @group(constants::MATERIAL_BIND_GROUP) @binding(21) var sparkle: texture_2d<f32>;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            return vec4<f32>(shine.glint);
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-shader-keys-{Guid.NewGuid():N}");

    public ShaderKeysTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets"));
        Directory.CreateDirectory(Path.Combine(_root, "shaders"));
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

    /// <summary>Every shader the engine ships and its templates, by a name of its own, and the shaders written here.</summary>
    public static TheoryData<string, string> Shaders()
    {
        var found = new TheoryData<string, string>
        {
            { "lit-template.wesl", ShaderTemplates.Lit },
            { "unlit-template.wesl", ShaderTemplates.Unlit },
            { "ui-template.wesl", ShaderTemplates.Ui },
            { "sprite-template.wesl", ShaderTemplates.Sprite },
            { "tricky.wgsl", Tricky },
            { "sprite.wesl", Sprite },
        };

        string repository = Repository();
        foreach (string folder in (string[])[Path.Combine(repository, "dotnet", "samples"), Path.Combine(repository, "templates"), Path.Combine(repository, "packages")])
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
            {
                bool shader = file.EndsWith(".wesl", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".wgsl", StringComparison.OrdinalIgnoreCase);
                string relative = Path.GetRelativePath(repository, file).Replace('\\', '/');
                if (shader && !relative.Contains("/bin/", StringComparison.Ordinal) && !relative.Contains("/obj/", StringComparison.Ordinal))
                {
                    found.Add(relative.Replace('/', '-'), File.ReadAllText(file));
                }
            }
        }

        return found;
    }

    /// <summary>The keys the build writes for a shader are the engine's values and textures, each typed as the engine holds it.</summary>
    [Theory]
    [MemberData(nameof(Shaders))]
    public void TheBuildsKeysAreWhatTheEngineReads(string name, string source)
    {
        string shaders = Path.Combine(_root, "shaders");
        string file = Path.Combine(shaders, name);
        File.WriteAllText(file, source);
        string sidecar = """{ "version": 1, "guid": "dab96d3d57fc4bf3838c33b700ef6274" }""";
        string written = AddressesSource.Write([(file + ".abyss", sidecar), (file, source)], assets: null, shaders, "Space.Game", package: false, packageId: null);

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        ShaderLayout layout = world.LayoutOf(world.LoadShader(name));

        var expected = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (ShaderValue value in layout.Values)
        {
            if (TypeOf(value) is { } type)
            {
                expected[value.Name] = type;
            }
        }

        var keys = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (Match key in Parameter().Matches(written))
        {
            keys[key.Groups["name"].Value] = key.Groups["type"].Value;
        }

        Assert.Equal(expected, keys);
        Assert.Equal(
            layout.Textures.OfType<string>().Order(StringComparer.Ordinal),
            Texture().Matches(written).Select(key => key.Groups["name"].Value).Order(StringComparer.Ordinal));
    }

    /// <summary>The C# type a key holds a value the engine read as, or null for one no key holds.</summary>
    private static string? TypeOf(ShaderValue value) => (value.Kind, value.Count) switch
    {
        (FieldKind.F32, 3 or 4) when value.IsColor => "global::Abyss.Core.Color",
        (FieldKind.F32, 1) => "float",
        (FieldKind.I32, 1) => "int",
        (FieldKind.U32, 1) => "uint",
        (FieldKind.F32, 2) => "global::System.Numerics.Vector2",
        (FieldKind.F32, 3) => "global::System.Numerics.Vector3",
        (FieldKind.F32, 4) => "global::System.Numerics.Vector4",
        (FieldKind.F32, 16) => "global::System.Numerics.Matrix4x4",
        _ => null,
    };

    [GeneratedRegex("""ShaderParameter<(?<type>[^>]+)> \w+ \{ get; \} = [^;]*\.Of\("(?<name>[^"]+)"\);""")]
    private static partial Regex Parameter();

    [GeneratedRegex("""ShaderTexture \w+ \{ get; \} = [^;]*\.Of\("(?<name>[^"]+)"\);""")]
    private static partial Regex Texture();

    private static string Repository([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));
}
