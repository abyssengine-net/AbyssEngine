using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A material as a file of its own: a <c>.mat</c> in the assets, loaded as any material is, read
/// again as it changes, said as a file says it, and named by a scene.
/// </summary>
public sealed class MaterialFileTests : IDisposable
{
    private const string Glow =
        """
        import bevy_pbr::render::forward_io::VertexOutput;

        struct Params {
            tint: vec4<f32>,
            @default(2) speed: f32,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            return params.tint;
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-material-files-" + Guid.NewGuid().ToString("N"));

    public MaterialFileTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "materials"));
        Directory.CreateDirectory(Path.Combine(_root, "shaders"));
        File.WriteAllText(Path.Combine(_root, "shaders", "glow.wgsl"), Glow);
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

    private World Project() => World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });

    private void Write(string name, string text) => File.WriteAllText(Path.Combine(_root, "assets", "materials", name), text);

    /// <summary>An entity drawn with a material, given it as a system's buffer gives it.</summary>
    private static ulong DrawnWith(World world, MaterialId material)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        commands.SetMesh(entity, world.MeshByName("Cube")!.Value, material);
        world.Apply(commands);
        return entity;
    }

    /// <summary>
    /// A material file's image and shader, moved since it was written, are found by their
    /// identities once the world has been told where each is now; and its text names each by its
    /// identity as well as where it is now.
    /// </summary>
    [Fact]
    public void AMaterialFileFindsWhatItNamesByIdentity()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "textures"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(_root, "assets", "textures", "stone.png"));
        AssetDatabase assets = AssetDatabase.Open(Path.Combine(_root, "assets"));
        AssetDatabase shaders = AssetDatabase.Open(Path.Combine(_root, "shaders"));
        string stone = assets.IdOf("textures/stone.png").ToString();
        string glow = shaders.IdOf("glow.wgsl").ToString();
        Write("red.mat", $$"""{ "abyssMaterial": 1, "textures": { "base_color": "textures/old.png" }, "ids": { "base_color": "{{stone}}" } }""");
        Write("hot.mat", $$"""{ "abyssMaterial": 1, "shader": "shaders/old.wgsl", "ids": { "shader": "{{glow}}" }, "values": { "speed": 7 } }""");

        using World world = Project();
        world.UseAssetIndex(assets, shaders);

        MaterialId red = world.LoadMaterial("materials/red.mat");
        Assert.Equal("textures/stone.png", world.PathOf(new ImageId(world.SpecOf(red).BaseColorTexture)));
        MaterialId hot = world.LoadMaterial("materials/hot.mat");
        Assert.Equal(7f, world.GetFloat(hot, "speed"));

        string text = world.MaterialFileText(red);
        Assert.Contains("\"base_color\": \"textures/stone.png\"", text, StringComparison.Ordinal);
        Assert.Contains($"\"base_color\": \"{stone}\"", text, StringComparison.Ordinal);
        Assert.Contains($"\"shader\": \"{glow}\"", world.MaterialFileText(hot), StringComparison.Ordinal);
    }

    /// <summary>A new material file is Bevy's own surface, white, and the file says only that.</summary>
    [Fact]
    public void ANewMaterialFileIsWhite()
    {
        using World world = Project();
        Write("New.mat", MaterialFiles.New);

        MaterialId made = world.LoadMaterial("materials/New.mat");

        Assert.Equal(MaterialSpec.Default, world.SpecOf(made));
        Assert.Null(world.ShaderOf(made));
        Assert.True(MaterialFiles.Is("materials/New.MAT"));
        Assert.False(MaterialFiles.Is("models/pyramid.gltf#Materials/Stone"));
    }

    /// <summary>
    /// A material file is loaded as any material is, known by its path, once for one file; its
    /// values are its spec's, by the engine's names.
    /// </summary>
    [Fact]
    public void AMaterialFileIsLoadedByItsPath()
    {
        using World world = Project();
        Write("red.mat", """{ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1], "metallic": 0.5 } }""");

        MaterialId red = world.LoadMaterial("materials/red.mat");
        MaterialSpec spec = world.SpecOf(red);

        Assert.Equal((1f, 0f, 0f, 1f), (spec.BaseColor.R, spec.BaseColor.G, spec.BaseColor.B, spec.BaseColor.A));
        Assert.Equal(0.5f, spec.Metallic);
        Assert.Equal("materials/red.mat", world.PathOf(red));
        Assert.Equal(AssetState.Loaded, world.StateOf(red));
        Assert.Equal(red, world.LoadMaterial("materials/red.mat"));

        Write("bad.mat", """{ "abyssMaterial": 1, "values": { "metallic": "shiny" } }""");
        AbyssException refused = Assert.Throws<AbyssException>(() => world.LoadMaterial("materials/bad.mat"));
        Assert.Contains("`materials/bad.mat` gives `metallic`", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A material file naming a game's shader runs it, with the values it gives and the rest as the
    /// shader starts them; said as a file, it says the values it holds now.
    /// </summary>
    [Fact]
    public void AMaterialFileRunsTheShaderItNames()
    {
        using World world = Project();
        Write("hot.mat", """{ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "tint": [1, 0.5, 0, 1] } }""");

        MaterialId hot = world.LoadMaterial("materials/hot.mat");

        Assert.Equal(world.LoadShader("glow.wgsl"), world.ShaderOf(hot));
        Assert.Equal(new System.Numerics.Vector4(1f, 0.5f, 0f, 1f), world.GetVector(hot, "tint"));
        Assert.Equal(2f, world.GetFloat(hot, "speed"));

        world.SetFloat(hot, "speed", 6f);
        string text = world.MaterialFileText(hot);
        Assert.Contains("\"shader\": \"shaders/glow.wgsl\"", text, StringComparison.Ordinal);
        Assert.Contains("\"speed\": 6", text, StringComparison.Ordinal);
        Assert.Contains("\"tint\": [1, 0.5, 0, 1]", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A file read again changes its material in place; one never read is not read now; and one
    /// that cannot be read leaves the material as it was.
    /// </summary>
    [Fact]
    public void AMaterialFileReadAgainChangesInPlace()
    {
        using World world = Project();
        Write("red.mat", """{ "abyssMaterial": 1, "values": { "metallic": 0.25 } }""");
        MaterialId red = world.LoadMaterial("materials/red.mat");

        Write("red.mat", """{ "abyssMaterial": 1, "values": { "metallic": 1 } }""");
        Assert.Equal(red, world.ReloadMaterial("materials/red.mat"));
        Assert.Equal(1f, world.SpecOf(red).Metallic);

        Assert.Null(world.ReloadMaterial("materials/blue.mat"));

        Write("red.mat", "{ \"abyssMaterial\": 1, \"val");
        Assert.Throws<AbyssException>(() => world.ReloadMaterial("materials/red.mat"));
        Assert.Equal(1f, world.SpecOf(red).Metallic);
    }

    /// <summary>
    /// A file switched to a game's shader is a new material, and what was drawn with the old one is
    /// drawn with it; the file's path goes with it.
    /// </summary>
    [Fact]
    public void AFileSwitchedToAShaderTakesWhatIsDrawnWithIt()
    {
        using World world = Project();
        Write("red.mat", MaterialFiles.New);
        MaterialId red = world.LoadMaterial("materials/red.mat");
        ulong entity = DrawnWith(world, red);

        Write("red.mat", """{ "abyssMaterial": 1, "shader": "shaders/glow.wgsl" }""");
        MaterialId shaded = Assert.NotNull(world.ReloadMaterial("materials/red.mat"));

        Assert.NotEqual(red, shaded);
        Assert.Equal(shaded, world.MeshOf(entity)?.Material);
        Assert.Equal("materials/red.mat", world.PathOf(shaded));
        Assert.Equal(shaded, world.LoadMaterial("materials/red.mat"));
        Assert.Equal(string.Empty, world.PathOf(red));
    }

    /// <summary>
    /// A scene names a material file by its path, whichever shader the file runs, and opening the
    /// scene draws with the file again.
    /// </summary>
    [Fact]
    public void ASceneNamesAMaterialFileByItsPath()
    {
        Write("hot.mat", """{ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "speed": 4 } }""");
        Write("red.mat", MaterialFiles.New);
        string json;

        using (World world = Project())
        {
            ulong hot = DrawnWith(world, world.LoadMaterial("materials/hot.mat"));
            ulong red = DrawnWith(world, world.LoadMaterial("materials/red.mat"));
            world.SetEntityName(hot, "Hot");
            world.SetEntityName(red, "Red");

            SceneCapture captured = SceneFile.Capture(world, [hot, red]);
            Assert.Empty(captured.Notes);
            Assert.Equal(
                ["materials/hot.mat", "materials/red.mat"],
                captured.Document.Assets.Where(asset => asset.Kind == SceneAssetKind.Material).Select(asset => asset.Path));
            json = SceneJson.ToJson(captured.Document);
        }

        using World again = Project();
        SceneLoad load = SceneFile.Apply(again, SceneJson.Parse(json));

        Assert.Empty(load.Notes);
        MaterialId drawn = Assert.NotNull(again.MeshOf(load.Named["Hot"])).Material;
        Assert.Equal("materials/hot.mat", again.PathOf(drawn));
        Assert.Equal(4f, again.GetFloat(drawn, "speed"));
        Assert.Equal(again.LoadMaterial("materials/red.mat"), again.MeshOf(load.Named["Red"])?.Material);
    }

    /// <summary>
    /// A material file renamed, as the editor's Project panel renames it, is known by its new name:
    /// the entity drawn with it is drawn with the same material, which says its new path, and a
    /// scene saved now names it there rather than at a file that is no longer.
    /// </summary>
    [Fact]
    public void AMaterialFileRenamedIsKnownByItsNewName()
    {
        Write("red.mat", """{ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1] } }""");
        using World world = Project();
        MaterialId red = world.LoadMaterial("materials/red.mat");
        ulong drawn = DrawnWith(world, red);

        string materials = Path.Combine(_root, "assets", "materials");
        File.Move(Path.Combine(materials, "red.mat"), Path.Combine(materials, "crimson.mat"));
        Assert.Equal(1, world.MoveAssetPaths("materials/red.mat", "materials/crimson.mat"));

        Assert.Equal("materials/crimson.mat", world.PathOf(red));
        Assert.Equal(red, world.MeshOf(drawn)?.Material);
        Assert.Equal(red, world.LoadMaterial("materials/crimson.mat"));
        SceneDocument saved = SceneFile.Capture(world, [drawn]).Document;
        Assert.Contains(saved.Assets, asset => asset.Kind == SceneAssetKind.Material && asset.Path == "materials/crimson.mat");
        Assert.DoesNotContain(saved.Assets, asset => asset.Path == "materials/red.mat");
    }

    /// <summary>
    /// A scene naming a material file that is not there loads its mesh drawn magenta by a material
    /// that says it is missing, rather than not drawn at all; saved, the scene names the file by
    /// its path and identity as it did; and the file put back is read into it.
    /// </summary>
    [Fact]
    public void AMaterialFileThatIsNotThereIsDrawnMissingAndKept()
    {
        Write("red.mat", MaterialFiles.New);
        string json;
        using (World world = Project())
        {
            ulong red = DrawnWith(world, world.LoadMaterial("materials/red.mat"));
            world.SetEntityName(red, "Red");
            SceneDocument saved = SceneFile.Capture(world, [red]).Document;
            int at = saved.Assets.FindIndex(asset => asset.Kind == SceneAssetKind.Material);
            SceneAsset filed = saved.Assets[at];
            saved.Assets[at] = new SceneAsset { Name = filed.Name, Kind = filed.Kind, Path = filed.Path, Guid = new AssetGuid(Guid.Parse("5a1e0000-0000-0000-0000-00000000000a")) };
            json = SceneJson.ToJson(saved);
        }

        File.Delete(Path.Combine(_root, "assets", "materials", "red.mat"));
        using World again = Project();
        SceneLoad load = SceneFile.Apply(again, SceneJson.Parse(json));
        Assert.Contains(load.Notes, note => note.Contains("drawn magenta", StringComparison.Ordinal));
        MaterialId missing = Assert.NotNull(again.MeshOf(load.Named["Red"])).Material;
        Assert.Equal(AssetState.Missing, again.StateOf(missing));
        Assert.Equal("materials/red.mat", again.PathOf(missing));

        SceneAsset named = Assert.Single(SceneFile.Capture(again, [load.Named["Red"]]).Document.Assets, asset => asset.Kind == SceneAssetKind.Material);
        Assert.Equal(("materials/red.mat", new AssetGuid(Guid.Parse("5a1e0000-0000-0000-0000-00000000000a"))), (named.Path, named.Guid));

        Write("red.mat", MaterialFiles.New);
        Assert.Equal(missing, again.ReloadMaterial("materials/red.mat"));
        Assert.Equal(AssetState.Loaded, again.StateOf(missing));
    }
}
