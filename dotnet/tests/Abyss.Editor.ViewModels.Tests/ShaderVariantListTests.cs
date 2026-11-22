using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// <c>settings/shader-variants.json</c>: each shader by its path in the game's folder, a package's
/// after its id, and each variant a line of its switches, in order; read back as written, and a
/// file that is not one refused, saying why.
/// </summary>
public sealed class ShaderVariantListTests
{
    /// <summary>
    /// Written in order whatever order they were added in — shaders by path, a shader's variants by
    /// their switches — a variant with no switches an empty line of them, and read back the same.
    /// </summary>
    [Fact]
    public void VariantsAreWrittenALineEachInOrderAndReadBack()
    {
        var list = new ShaderVariantList();
        Assert.True(list.Add("water.wgsl", "VERTEX_UVS"));
        Assert.True(list.Add("glow.wgsl", "MULTISAMPLED VERTEX_COLORS VERTEX_UVS"));
        Assert.True(list.Add("glow.wgsl", "VERTEX_COLORS"));
        Assert.True(list.Add("glow.wgsl", ""));
        Assert.True(list.Add("acme.demo://noise.wesl", "MATERIAL_BIND_GROUP=3u"));
        Assert.False(list.Add("glow.wgsl", "VERTEX_COLORS"), "there already");

        string written = list.ToJson();
        Assert.Equal(
            """
            {
              "abyssShaderVariants": 1,
              "shaders": {
                "acme.demo://noise.wesl": [
                  ["MATERIAL_BIND_GROUP=3u"]
                ],
                "shaders/glow.wgsl": [
                  [],
                  ["MULTISAMPLED", "VERTEX_COLORS", "VERTEX_UVS"],
                  ["VERTEX_COLORS"]
                ],
                "shaders/water.wgsl": [
                  ["VERTEX_UVS"]
                ]
              }
            }

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            written);

        ShaderVariantList read = ShaderVariantList.Parse(written);
        Assert.Equal(["acme.demo://noise.wesl", "glow.wgsl", "water.wgsl"], read.Shaders);
        Assert.Equal(["", "MULTISAMPLED VERTEX_COLORS VERTEX_UVS", "VERTEX_COLORS"], read.Of("glow.wgsl"));
        Assert.Equal(written, read.ToJson());
    }

    /// <summary>A list with nothing in it says so, and a shader taken away is gone from the file.</summary>
    [Fact]
    public void AnEmptyListIsWrittenAsOne()
    {
        var list = new ShaderVariantList();
        Assert.True(list.IsEmpty);
        Assert.Equal("{\n  \"abyssShaderVariants\": 1,\n  \"shaders\": {}\n}\n", list.ToJson());

        list.Add("glow.wgsl", "WARM");
        Assert.True(list.Remove("glow.wgsl"));
        Assert.False(list.Remove("glow.wgsl"));
        Assert.True(list.IsEmpty);
        Assert.Empty(ShaderVariantList.Parse(list.ToJson()).Shaders);

        list.Add("glow.wgsl", "WARM");
        Assert.True(list.Clear());
        Assert.False(list.Clear());
    }

    /// <summary>
    /// A file that does not say it is one, one of a later version, a shader outside the game's
    /// shaders folder, and a switch that is not one word, are each refused, saying why.
    /// </summary>
    [Theory]
    [InlineData("""{ "shaders": {} }""", "does not say which version")]
    [InlineData("""{ "abyssShaderVariants": 2, "shaders": {} }""", "it is version 2, and this build reads version 1 alone")]
    [InlineData("""{ "abyssShaderVariants": 1, "shaders": { "glow.wgsl": [["WARM"]] } }""", "it names glow.wgsl, and a game's shader is in its shaders/ folder")]
    [InlineData("""{ "abyssShaderVariants": 1, "shaders": { "shaders/glow.wgsl": [["WARM COLD"]] } }""", "shaders/glow.wgsl has a switch \"WARM COLD\", and a switch is one word")]
    [InlineData("""{ "abyssShaderVariants": 1, "shaders": { "shaders/glow.wgsl": [ """, "it is not shader variants")]
    public void AFileThatIsNotOneIsRefusedSayingWhy(string json, string said)
    {
        FormatException refused = Assert.Throws<FormatException>(() => ShaderVariantList.Parse(json));
        Assert.Contains(said, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A game with no file has no variants; written, it is in the game's settings and read back from there.</summary>
    [Fact]
    public void AGamesListIsKeptWithItsSettings()
    {
        string game = Path.Combine(Path.GetTempPath(), $"abyss-variant-list-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(game);
            Assert.True(ShaderVariantList.Read(game).IsEmpty);

            var list = new ShaderVariantList();
            list.Add("glow.wgsl", "WARM");
            list.Write(game);

            Assert.Equal(Path.Combine(game, "settings", "shader-variants.json"), ShaderVariantList.FileIn(game));
            Assert.Equal(["WARM"], ShaderVariantList.Read(game).Of("glow.wgsl"));
        }
        finally
        {
            Directory.Delete(game, recursive: true);
        }
    }
}
