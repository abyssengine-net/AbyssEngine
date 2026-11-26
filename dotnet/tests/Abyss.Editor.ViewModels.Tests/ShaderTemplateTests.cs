using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What the Project panel's Lit and Unlit shaders start as, compiled as a build compiles them and
/// read by the engine: each takes Tiling and Offset, starting as a Standard material's, and reads its
/// texture where they lay it.
/// </summary>
public sealed class ShaderTemplateTests : IDisposable
{
    // What Bevy turns on for a lit mesh's main pass and a cut-out's depth pass, as a game's settings
    // record its variants.
    private const string MainPass =
        "DEBAND_DITHER IRRADIANCE_VOLUMES_ARE_USABLE MATERIAL_BIND_GROUP=3u MESH_PIPELINE MULTIPLE_LIGHTMAPS_IN_ARRAY " +
        "MULTIPLE_LIGHT_PROBES_IN_ARRAY MULTISAMPLED SCREEN_SPACE_SPECULAR_TRANSMISSION_BLUR_TAPS=4 SHADOW_FILTER_METHOD_GAUSSIAN " +
        "TONEMAPPING_LUT_SAMPLER_BINDING_INDEX=19u TONEMAPPING_LUT_TEXTURE_BINDING_INDEX=18u TONEMAP_IN_SHADER " +
        "TONEMAP_METHOD_TONY_MC_MAPFACE VERTEX_NORMALS VERTEX_OUTPUT_INSTANCE_INDEX VERTEX_POSITIONS VERTEX_TANGENTS " +
        "VERTEX_UVS VERTEX_UVS_A VIEW_PROJECTION_PERSPECTIVE";

    private const string DepthPass =
        "DEPTH_PREPASS MATERIAL_BIND_GROUP=3u MAY_DISCARD MULTIPLE_LIGHTMAPS_IN_ARRAY PREPASS_PIPELINE " +
        "VERTEX_OUTPUT_INSTANCE_INDEX VERTEX_POSITIONS VERTEX_UVS VERTEX_UVS_A VIEW_PROJECTION_PERSPECTIVE";

    private const string Laid = "in.uv * params.tiling + params.offset";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-shader-templates-{Guid.NewGuid():N}");

    public ShaderTemplateTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets"));
        Directory.CreateDirectory(Path.Combine(_root, "shaders"));
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
        File.WriteAllText(Path.Combine(_root, "shaders", "lit.wesl"), ShaderTemplates.Lit);
        File.WriteAllText(Path.Combine(_root, "shaders", "unlit.wesl"), ShaderTemplates.Unlit);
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
    /// A Lit and an Unlit shader compile, the Lit's depth pass too, and a material running either
    /// starts laid once, as a Standard material does, its texture read at the UV tiled and moved.
    /// </summary>
    [Fact]
    public void ALitAndAnUnlitShaderTakeTilingAndOffset()
    {
        // A renderer with no GPU, as a build with none compiles against: Bevy's shader library, which
        // these import, loaded and nothing drawn.
        using World world = World.Create(new WorldSetup
        {
            Assets = new AssetSetup(Path.Combine(_root, "assets")),
            Rendering = new RenderSetup { Gpu = false },
        });
        world.RunBevyFrame();
        using ShaderCompiler compiler = world.ShaderCompiler();
        foreach (string shader in (string[])["lit.wesl", "unlit.wesl"])
        {
            Assert.True(compiler.Compile(shader, MainPass, Path.Combine(_root, "cache", shader + ".spv")).Bytes > 0, shader);
            MaterialId material = world.CreateMaterial(world.LoadShader(shader));
            Assert.Equal(new Vector4(1f, 1f, 0f, 0f), world.GetVector(material, "tiling"));
            Assert.Equal(Vector4.Zero, world.GetVector(material, "offset"));
        }

        Assert.True(compiler.Compile("lit.wesl", DepthPass, Path.Combine(_root, "cache", "lit-depth.spv")).Bytes > 0);
        Assert.Contains(Laid, ShaderTemplates.Lit, StringComparison.Ordinal);
        Assert.Contains(Laid, ShaderTemplates.Unlit, StringComparison.Ordinal);
    }
}
