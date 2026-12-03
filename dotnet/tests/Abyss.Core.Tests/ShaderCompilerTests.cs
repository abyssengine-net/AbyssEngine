using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's shaders compiled ahead, a variant at a time: a compiler made from the world, what each
/// is compiled from, the SPIR-V written and how big it is, and the world told to draw from it.
/// </summary>
public sealed class ShaderCompilerTests : IDisposable
{
    private const string Warm = "MATERIAL_BIND_GROUP=3u WARM";

    private const string Plain =
        """
        struct Params {
            @color color: vec4<f32>,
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

    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-shader-compiler-" + Guid.NewGuid().ToString("N"));

    public ShaderCompilerTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets"));
        Directory.CreateDirectory(Path.Combine(_root, "shaders"));
        File.WriteAllText(Path.Combine(_root, "shaders", "plain.wgsl"), Plain);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string Artifact => Path.Combine(_root, "cache", "plain-warm.spv");

    private World Project() => World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });

    /// <summary>
    /// A compiler says what a shader is compiled from, and writes a variant's SPIR-V where it is told,
    /// its size and its size packed; a compiler made after the file changed says it is made of
    /// something else.
    /// </summary>
    [Fact]
    public void AVariantIsCompiledToAFile()
    {
        using World world = Project();
        using ShaderCompiler compiler = world.ShaderCompiler();

        string stamp = compiler.Stamp("plain.wgsl");
        Assert.Matches("^[0-9a-f]{64}$", stamp);

        CompiledShader made = compiler.Compile("plain.wgsl", Warm, Artifact);
        byte[] written = File.ReadAllBytes(Artifact);
        Assert.Equal((uint)written.Length, made.Bytes);
        Assert.Equal(0x07230203u, BitConverter.ToUInt32(written, 0));
        Assert.InRange(made.Packed, 1u, made.Bytes - 1);
        Assert.True(made.Milliseconds >= 0f);

        File.WriteAllText(Path.Combine(_root, "shaders", "plain.wgsl"), Plain.Replace("2.0", "3.0", StringComparison.Ordinal));
        using ShaderCompiler after = world.ShaderCompiler();
        Assert.NotEqual(stamp, after.Stamp("plain.wgsl"));
        Assert.Equal(stamp, compiler.Stamp("plain.wgsl"));
    }

    /// <summary>
    /// A mistake is said with its file, and its line and column where it is found as the shader is
    /// composed; a name nothing declares, found in what it is composed into, with its file and what is
    /// wrong; a file not in the folder, by its name.
    /// </summary>
    [Fact]
    public void AMistakeIsSaidWhereItIs()
    {
        string file = Path.Combine(_root, "shaders", "plain.wgsl");
        File.WriteAllText(file, Plain.Replace("params.color * 2.0", "params.color * )", StringComparison.Ordinal));
        using World world = Project();
        using ShaderCompiler compiler = world.ShaderCompiler();

        var mistake = Assert.Throws<AbyssException>(() => compiler.Compile("plain.wgsl", Warm, Artifact));
        Assert.Equal(AbyssStatus.InvalidShader, mistake.Status);
        Assert.Equal("the shader cannot be used: plain.wgsl:10:31 — unexpected token `)`", mistake.Detail);
        Assert.False(File.Exists(Artifact));

        File.WriteAllText(file, Plain.Replace("params.color * 2.0", "paramz.color", StringComparison.Ordinal));
        using ShaderCompiler again = world.ShaderCompiler();
        var unknown = Assert.Throws<AbyssException>(() => again.Compile("plain.wgsl", Warm, Artifact));
        Assert.StartsWith("the shader cannot be used: plain.wgsl: ", unknown.Detail, StringComparison.Ordinal);
        Assert.Contains("paramz", unknown.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', unknown.Detail);

        var gone = Assert.Throws<AbyssException>(() => compiler.Stamp("gone.wgsl"));
        Assert.Contains("gone.wgsl", gone.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    /// A world with no renderer draws nothing, so tells of no variant; the compiled variants it is
    /// given are kept only while it draws from them, and one whose file is gone is refused.
    /// </summary>
    [Fact]
    public void AWorldIsGivenCompiledVariantsOnlyWhileItUsesThem()
    {
        using World world = Project();
        Assert.Empty(world.DrawnVariants());
        world.ForgetVariants("plain.wgsl");

        using (ShaderCompiler compiler = world.ShaderCompiler())
        {
            compiler.Compile("plain.wgsl", Warm, Artifact);
        }

        CompiledVariant[] compiled = [new(Warm, Artifact)];
        Assert.False(world.UseCompiledVariants("plain.wgsl", compiled));

        world.UseCompiledShaders(true);
        Assert.True(world.UseCompiledVariants("plain.wgsl", compiled));
        Assert.True(world.UseCompiledVariants("plain.wgsl", []));

        var gone = Assert.Throws<AbyssException>(() => world.UseCompiledVariants("plain.wgsl", [new(Warm, Artifact + ".gone")]));
        Assert.Contains("plain-warm.spv.gone", gone.Detail, StringComparison.Ordinal);

        world.UseCompiledShaders(false);
        Assert.False(world.UseCompiledVariants("plain.wgsl", compiled));
    }

    [Fact]
    public void ACompilerDisposedIsNotUsed()
    {
        using World world = Project();
        ShaderCompiler compiler = world.ShaderCompiler();
        compiler.Dispose();
        compiler.Dispose();

        Assert.Throws<ObjectDisposedException>(() => compiler.Stamp("plain.wgsl"));
        Assert.Throws<ObjectDisposedException>(() => compiler.Compile("plain.wgsl", Warm, Artifact));
    }
}
