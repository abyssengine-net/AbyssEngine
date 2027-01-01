using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// The engine's model importer from C#: what it made crosses as the engine lays it out, what its
/// file holds, a world reading a mesh out of it in place of its source, and what cannot be
/// imported refused.
/// </summary>
public sealed class ModelImporterTests : IDisposable
{
    private const string Primitive = "models/pyramid.gltf#Meshes/Pyramid";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-model-importer-{Guid.NewGuid():N}");

    public ModelImporterTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "models"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "models", "pyramid.gltf"), Source);
    }

    private string Source => Path.Combine(_root, "assets", "models", "pyramid.gltf");

    private string Artifact => Path.Combine(_root, "cache", "models", "py", "pyramid" + ModelImporter.Extension);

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

    /// <summary>Runs frames, each with its tick, until an asset gets where it is going, or long enough that it will not.</summary>
    private static AssetState Settle(World world, Func<AssetState> state)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();
            world.Tick();
            AssetState settled = state();
            if (settled is AssetState.Loaded or AssetState.Failed)
            {
                return settled;
            }

            Thread.Sleep(2);
        }

        return state();
    }

    /// <summary>What an import made is the forty-eight bytes the engine writes.</summary>
    [Fact]
    public void AnImportedModelIsTheSizeTheAbiNames()
    {
        Assert.Equal(48, Marshal.SizeOf<ImportedModel>());
        Assert.True(ModelImporter.Version >= 1);
    }

    /// <summary>
    /// The pyramid imported, its tangents made; its file's one mesh as its tables describe it; and a
    /// world reading it out of the import in place of the source, off the main thread.
    /// </summary>
    [Fact]
    public void AModelIsImportedDescribedAndRead()
    {
        ImportedModel made = ModelImporter.Import(Source, ImportSettings.NothingSaid, Artifact);
        Assert.Equal(new ImportedModel(1, 0, 18, 6, (18 * (12 + 12 + 8 + 16)) + (18 * 2), Textures: 1), made);
        Assert.True(File.Exists(ModelImporter.DescriptionOf(Artifact)), "what it says of its nodes, beside it");
        Assert.True(File.Exists(ModelImporter.TextureOf(Artifact, 0)), "and the tiles it carries");

        ImportedMesh mesh = Assert.Single(ModelImporter.Contents(Artifact));
        Assert.Equal(("Meshes/Pyramid", "Pyramid", "triangles"), (mesh.Label, mesh.Name, mesh.Topology));
        Assert.Equal((18u, 18u, 2u, 6u), (mesh.Vertices, mesh.Indices, mesh.IndexBytes, mesh.Triangles));
        Assert.Equal(["position", "normal", "UV0", "tangent"], mesh.Streams);
        Assert.Equal(made.Bytes, mesh.Bytes);
        Assert.True(mesh.Size.X > 0 && mesh.Size.Y > 0 && mesh.Size.Z > 0, $"{mesh.Size}");
        Assert.Equal(mesh.Max - mesh.Min, mesh.Size);

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        world.UseImportedModel("models/pyramid.gltf", Artifact);
        MeshId read = world.LoadMesh(Primitive);
        Assert.Equal(AssetState.Loading, world.StateOf(read));
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(read)));
        Assert.Equal(Primitive, world.PathOf(read));
    }

    /// <summary>
    /// An FBX and an OBJ are models the importer reads, whatever the case of their extensions; an
    /// OBJ imported across the boundary is a mesh for each material its <c>.mtl</c> names.
    /// </summary>
    [Fact]
    public void AnFbxAndAnObjAreModelsTheImporterReads()
    {
        Assert.All(["a.gltf", "a.GLB", "a.fbx", "a.FBX", "a.obj", "models/a.Obj"], path => Assert.True(ModelImporter.IsModel(path), path));
        Assert.All(["a.mtl", "a.png", "a.blend", "a.dae"], path => Assert.False(ModelImporter.IsModel(path), path));

        string obj = Path.Combine(_root, "assets", "models", "crate.obj");
        File.WriteAllText(obj, "mtllib crate.mtl\no Crate\nv 0 0 0\nv 1 0 0\nv 1 1 0\nusemtl Wood\nf 1 2 3\n");
        File.WriteAllText(Path.ChangeExtension(obj, ".mtl"), "newmtl Wood\nKd 0.8 0.5 0.25\nmap_Kd wood.png\n");
        string artifact = Path.Combine(_root, "cache", "models", "cr", "crate" + ModelImporter.Extension);

        ImportedModel made = ModelImporter.Import(obj, ImportSettings.NothingSaid, artifact);
        Assert.Equal((1u, 3ul, 1ul), (made.Meshes, made.Vertices, made.Triangles));
        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(artifact));
        Assert.Equal("Wood", Assert.Single(described.Materials).Name);
        Assert.Equal("wood.png", Assert.Single(described.Textures).File);
    }

    /// <summary>The scale and the angle reach the importer as the settings hold them.</summary>
    [Fact]
    public void AModelsSettingsReachTheImporter()
    {
        ImportedModel plain = ModelImporter.Import(Source, ImportSettings.NothingSaid, Artifact);
        Vector3 size = Assert.Single(ModelImporter.Contents(Artifact)).Size;

        var doubled = new ImportSettings(default, default, default, default, Scale: ImportSettings.ScaleOf(2f), Tangents: ImportTangents.None);
        ImportedModel made = ModelImporter.Import(Source, doubled, Artifact);
        ImportedMesh mesh = Assert.Single(ModelImporter.Contents(Artifact));

        Assert.Equal(size * 2, mesh.Size);
        Assert.Equal(["position", "normal", "UV0"], mesh.Streams);
        Assert.Equal(plain.Bytes - (18 * 16), made.Bytes);
    }

    /// <summary>
    /// A model's import told to a world with the textures it carries: its material, on its way until
    /// then, is what the import says, drawn with the model's own tiles under the model's path and
    /// their label.
    /// </summary>
    [Fact]
    public void AModelsImportIsUsedWithTheTexturesItCarries()
    {
        ModelImporter.Import(Source, ImportSettings.NothingSaid, Artifact);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        MaterialId surface = world.LoadMaterial("models/pyramid.gltf#Materials/Stone");
        Assert.Equal(AssetState.Loading, world.StateOf(surface));

        ModelImporter.Use(world, "models/pyramid.gltf", Artifact);
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(surface)));

        var tiles = new ImageId(world.SpecOf(surface).BaseColorTexture);
        Assert.Equal("models/pyramid.gltf#Textures/StoneTiles", world.PathOf(tiles));
        Assert.Equal(AssetState.Loaded, world.StateOf(tiles));
    }

    /// <summary>
    /// A model's file that moves its base color texture - glTF's KHR_texture_transform - has its
    /// material's Tiling and Offset say so, the world's and the description a prefab and an Extract
    /// Materials read; one that moves none lays it once.
    /// </summary>
    [Fact]
    public void AModelsTextureTransformIsItsMaterialsTilingAndOffset()
    {
        var gltf = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Source))!.AsObject();
        gltf["materials"]![0]!["pbrMetallicRoughness"]!["baseColorTexture"]!["extensions"] =
            System.Text.Json.Nodes.JsonNode.Parse("""{ "KHR_texture_transform": { "scale": [4, 2], "offset": [0.5, 0.25] } }""");
        gltf["extensionsUsed"] = new System.Text.Json.Nodes.JsonArray("KHR_texture_transform");
        File.WriteAllText(Source, gltf.ToJsonString());

        ModelImporter.Import(Source, ImportSettings.NothingSaid, Artifact);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        MaterialId surface = world.LoadMaterial("models/pyramid.gltf#Materials/Stone");
        ModelImporter.Use(world, "models/pyramid.gltf", Artifact);
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(surface)));

        MaterialSpec spec = world.SpecOf(surface);
        Assert.Equal((4f, 2f, 0.5f, 0.25f), (spec.TilingX, spec.TilingY, spec.OffsetX, spec.OffsetY));
        SceneMaterial described = ModelDescription.Read(ModelImporter.DescriptionOf(Artifact)).Materials[0].Surface;
        Assert.Equal((4f, 2f, 0.5f, 0.25f), (described.TilingX, described.TilingY, described.OffsetX, described.OffsetY));
    }

    /// <summary>
    /// A game played from its folders draws every model the cache holds an import of, and says of
    /// one it holds none of that it is not drawn: that one waits for an import it never gets.
    /// </summary>
    [Fact]
    public void AGameFromItsFoldersDrawsItsModelsFromTheCache()
    {
        string assets = Path.Combine(_root, "assets");
        File.Copy(Source, Path.Combine(assets, "models", "unimported.gltf"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(assets, "models", "checker.png"));
        AssetDatabase database = AssetDatabase.Open(assets);
        string cache = Path.Combine(_root, "cache");
        ModelImporter.Import(Source, ImportSettings.NothingSaid, ModelImporter.ArtifactOf(cache, database.IdOf("models/pyramid.gltf")));

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        string problem = Assert.Single(ModelImporter.UseCache(world, database, cache));
        Assert.StartsWith("models/unimported.gltf has not been imported", problem, StringComparison.Ordinal);

        MeshId drawn = world.LoadMesh(Primitive);
        MeshId missing = world.LoadMesh("models/unimported.gltf#Mesh0/Primitive0");
        Assert.Equal(AssetState.Loaded, Settle(world, () => world.StateOf(drawn)));
        Assert.Equal(AssetState.Loading, world.StateOf(missing));
    }

    /// <summary>
    /// A model's prefab a game's code loads is read from the cache its scenes are told of, as a
    /// game played from its folders tells them of its project's.
    /// </summary>
    [Fact]
    public void AModelsPrefabIsReadFromTheCacheTheScenesAreToldOf()
    {
        string assets = Path.Combine(_root, "assets");
        AssetDatabase database = AssetDatabase.Open(assets);
        AssetGuid id = database.IdOf("models/pyramid.gltf");
        string cache = Path.Combine(_root, "project", ModelImporter.CacheFolder);
        string artifact = ModelImporter.ArtifactOf(cache, id);
        ModelImporter.Import(Source, ImportSettings.NothingSaid, artifact);
        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(artifact));
        SceneDocument prefab = ModelPrefab.Build(described, "models/pyramid.gltf", id, keepHierarchy: false, _ => AssetGuid.None, []);
        File.WriteAllText(ModelImporter.PrefabOf(artifact), SceneJson.ToJson(prefab));

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        world.SceneLoader.Database = database;
        world.SceneLoader.Cache = cache;
        Assert.Empty(ModelImporter.UseCache(world, database, cache));
        PrefabId pyramid = world.LoadPrefab("models/pyramid.gltf");

        // A prefab's load lands in the scene loader's step.
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (world.StateOf(pyramid) == AssetState.Loading && DateTime.UtcNow < deadline)
        {
            world.SceneLoader.Step();
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.Equal(AssetState.Loaded, world.StateOf(pyramid));
    }

    /// <summary>
    /// A game played from its folders finds the cache of the project its build names, once the
    /// editor has made one; and the cache beside its folders otherwise, or when its build names none.
    /// </summary>
    [Fact]
    public void AGameFromItsFoldersFindsItsProjectsCache()
    {
        string home = Path.Combine(_root, "home");
        string project = Path.Combine(_root, "project");
        AssemblyBuilder game = AssemblyBuilder.DefineDynamicAssembly(
            new AssemblyName($"game-{Guid.NewGuid():N}"),
            AssemblyBuilderAccess.Run,
            [new CustomAttributeBuilder(typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!, [Player.ProjectKey, project])]);

        Assert.Equal(Path.Combine(home, ModelImporter.CacheFolder), Player.CacheOf(game, home));

        Directory.CreateDirectory(Path.Combine(project, ModelImporter.CacheFolder));
        Assert.Equal(Path.Combine(project, ModelImporter.CacheFolder), Player.CacheOf(game, home));
        Assert.Equal(Path.Combine(home, ModelImporter.CacheFolder), Player.CacheOf(typeof(ModelImporterTests).Assembly, home));
    }

    /// <summary>A source that is not glTF, an import of a part of a file and an import that is not there are refused, saying why.</summary>
    [Fact]
    public void WhatCannotBeImportedIsRefused()
    {
        File.WriteAllText(Path.Combine(_root, "assets", "models", "notes.gltf"), "nothing like a model");
        AbyssException refused = Assert.Throws<AbyssException>(
            () => ModelImporter.Import(Path.Combine(_root, "assets", "models", "notes.gltf"), default, Artifact));
        Assert.Contains("notes.gltf", refused.Message, StringComparison.Ordinal);

        ModelImporter.Import(Source, default, Artifact);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        Assert.Throws<AbyssException>(() => world.UseImportedModel(Primitive, Artifact));
        Assert.Throws<AbyssException>(() => world.UseImportedModel("models/pyramid.gltf", Artifact + ".gone"));
        Assert.Throws<AbyssException>(() => ModelImporter.Contents(Artifact + ".gone"));
    }
}
