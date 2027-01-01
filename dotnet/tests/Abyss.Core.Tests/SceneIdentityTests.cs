using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A scene that still opens after somebody tidies their folders.
/// </summary>
/// <remarks>
/// <b>This is the whole of why identities exist</b>, and the failure it prevents is the quiet
/// kind: a scene names its files by path, so moving a model empties every scene that used it -
/// the entities load, the meshes do not, and nothing reports it. So the shape of these tests is
/// always the same. Write a scene, move the file, open the scene, and look at what it is drawn
/// with.
/// </remarks>
public sealed class SceneIdentityTests : IDisposable
{
    private const string Primitive = "models/pyramid.gltf#Meshes/Pyramid";

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"abyss-scene-id-{Guid.NewGuid():N}");

    public SceneIdentityTests()
    {
        // A copy of the fixture, because these tests move files about and the shared one is used
        // by every other asset test in the suite.
        string source = Path.Combine(AppContext.BaseDirectory, "assets");
        foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(_root, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder that outlives a test run is not a failed test.
        }
    }

    private World Assets() =>
        World.Create(new WorldSetup { Assets = new AssetSetup(_root) });

    /// <summary>Builds a one-entity scene drawn with the model, and captures it.</summary>
    private SceneDocument Capture(AssetDatabase database)
    {
        using World world = Assets();

        MeshId mesh = world.LoadMesh(Primitive);
        MaterialId material = world.CreateMaterial(MaterialSpec.Default);

        ComponentType<Transform> transform = world.Transform();
        ComponentType<GlobalTransform> global = world.GlobalTransform();
        Archetype node = world.CreateArchetype(transform.Id, global.Id);

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
        world.Apply(commands);

        commands.SetMesh(entities[0], mesh, material);
        world.Apply(commands);

        return SceneFile.Capture(world, entities, database).Document;
    }

    /// <summary>Moves the model into a subfolder, taking its sidecar with it.</summary>
    private void MoveTheModel()
    {
        Directory.CreateDirectory(Path.Combine(_root, "models", "props"));

        foreach (string name in new[] { "pyramid.gltf", "pyramid.gltf.abyss" })
        {
            string from = Path.Combine(_root, "models", name);
            if (File.Exists(from))
            {
                File.Move(from, Path.Combine(_root, "models", "props", name));
            }
        }
    }

    /// <summary>A capture writes the file's identity alongside its path.</summary>
    [Fact]
    public void ACaptureWritesTheIdentityAndThePath()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneDocument document = Capture(database);

        SceneAsset mesh = document.Assets.Single(asset => asset.Kind == SceneAssetKind.Mesh);

        Assert.Equal(Primitive, mesh.Path);
        Assert.True(mesh.Guid.Known);
        Assert.Equal(database.IdOf("models/pyramid.gltf"), mesh.Guid);

        // And the file carries both, with the path first because that is what a person reads.
        string json = SceneJson.ToJson(document);
        Assert.Contains(Primitive, json, StringComparison.Ordinal);
        Assert.Contains(mesh.Guid.ToString(), json, StringComparison.Ordinal);
    }

    /// <summary>A scene opens after its model has been moved.</summary>
    /// <remarks>
    /// <b>The test this whole increment is for.</b> The document still names the old path - it was
    /// written before the move and nothing rewrites scenes - and the identity is what finds the
    /// file where it is now.
    /// </remarks>
    [Fact]
    public void ASceneOpensAfterItsModelMoves()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneDocument document = Capture(database);

        // Through a file, because a document held in memory would not prove the identity survived
        // being written down.
        document = SceneJson.Parse(SceneJson.ToJson(document));

        MoveTheModel();
        database.Refresh();

        using World world = Assets();
        SceneLoad load = SceneFile.Apply(world, document, database);

        Assert.Empty(load.Notes);

        (MeshId Mesh, MaterialId Material) drawn = world.MeshOf(load.Entities[0])!.Value;
        Assert.Equal("models/props/pyramid.gltf#Meshes/Pyramid", world.PathOf(drawn.Mesh));
    }

    /// <summary>Without the database, the same scene follows the stale path and says so.</summary>
    /// <remarks>
    /// The control for the test above: the difference between them is one argument, and it is the
    /// difference between a level that opens and a level full of invisible things.
    /// </remarks>
    [Fact]
    public void WithoutTheDatabaseTheSameSceneFollowsTheStalePath()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneDocument document = Capture(database);

        MoveTheModel();

        using World world = Assets();
        SceneLoad load = SceneFile.Apply(world, document);

        // The path is loaded as written, which now names nothing: an id the engine issues eagerly
        // and a file that will never arrive.
        (MeshId Mesh, MaterialId Material) drawn = world.MeshOf(load.Entities[0])!.Value;
        Assert.Equal(Primitive, world.PathOf(drawn.Mesh));
    }

    /// <summary>A scene from before identities existed still opens, by its paths.</summary>
    /// <remarks>
    /// Which is every scene anybody has written so far. A reference with no identity is not an
    /// error and never becomes one - it is the fallback, and it is what the format always did.
    /// </remarks>
    [Fact]
    public void ASceneWithNoIdentitiesStillOpens()
    {
        SceneDocument document = Capture(AssetDatabase.Empty);

        Assert.All(document.Assets, asset => Assert.False(asset.Guid.Known));
        Assert.DoesNotContain("guid", SceneJson.ToJson(document), StringComparison.Ordinal);

        AssetDatabase database = AssetDatabase.Open(_root);

        using World world = Assets();
        SceneLoad load = SceneFile.Apply(world, document, database);

        Assert.Empty(load.Notes);
        Assert.Equal(Primitive, world.PathOf(world.MeshOf(load.Entities[0])!.Value.Mesh));
    }

    /// <summary>A material read out of a moved model is found too.</summary>
    /// <remarks>
    /// The other half of a model. It travels as a path for the same reason a mesh does, so it
    /// needed the same identity beside it.
    /// </remarks>
    [Fact]
    public void AMaterialFromAMovedModelIsFoundToo()
    {
        const string Surface = "models/pyramid.gltf#Materials/Stone";
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneDocument document;

        using (World source = Assets())
        {
            MeshId mesh = source.LoadMesh(Primitive);
            MaterialId material = source.LoadMaterial(Surface);

            ComponentType<Transform> transform = source.Transform();
            ComponentType<GlobalTransform> global = source.GlobalTransform();
            Archetype node = source.CreateArchetype(transform.Id, global.Id);

            CommandBuffer commands = source.CreateCommandBuffer();
            ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
            source.Apply(commands);

            commands.SetMesh(entities[0], mesh, material);
            source.Apply(commands);

            document = SceneFile.Capture(source, entities, database).Document;
        }

        SceneAsset written = document.Assets.Single(asset => asset.Kind == SceneAssetKind.Material);
        Assert.Equal(Surface, written.Path);
        Assert.True(written.Guid.Known);

        MoveTheModel();
        database.Refresh();

        using World world = Assets();
        SceneLoad load = SceneFile.Apply(world, document, database);

        Assert.Empty(load.Notes);
        Assert.Equal(
            "models/props/pyramid.gltf#Materials/Stone",
            world.PathOf(world.MeshOf(load.Entities[0])!.Value.Material));
    }

    /// <summary>
    /// A scene loaded before its model moved is saved with where the model is now, and who it is:
    /// the mesh and the material read out of it both.
    /// </summary>
    /// <remarks>
    /// <b>The save the Project panel's moves need.</b> The world keeps the path it loaded a file
    /// from, and the file is somewhere else by the time the scene is saved; written as the world
    /// has it, the scene would name a path that is nowhere, and without an identity beside it
    /// nothing to find the model by.
    /// </remarks>
    [Fact]
    public void ASceneLoadedBeforeItsModelMovedIsSavedWhereTheModelIsNow()
    {
        const string Surface = "models/pyramid.gltf#Materials/Stone";
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("models/pyramid.gltf");

        using World world = Assets();
        MeshId mesh = world.LoadMesh(Primitive);
        MaterialId material = world.LoadMaterial(Surface);

        ComponentType<Transform> transform = world.Transform();
        ComponentType<GlobalTransform> global = world.GlobalTransform();
        Archetype node = world.CreateArchetype(transform.Id, global.Id);

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] entities = commands.Spawn(node, 1).Entities.ToArray();
        world.Apply(commands);

        commands.SetMesh(entities[0], mesh, material);
        world.Apply(commands);

        MoveTheModel();
        database.Refresh();

        SceneDocument document = SceneFile.Capture(world, entities, database).Document;

        SceneAsset writtenMesh = document.Assets.Single(asset => asset.Kind == SceneAssetKind.Mesh);
        Assert.Equal("models/props/pyramid.gltf#Meshes/Pyramid", writtenMesh.Path);
        Assert.Equal(id, writtenMesh.Guid);

        SceneAsset writtenMaterial = document.Assets.Single(asset => asset.Kind == SceneAssetKind.Material);
        Assert.Equal("models/props/pyramid.gltf#Materials/Stone", writtenMaterial.Path);
        Assert.Equal(id, writtenMaterial.Guid);

        // And it opens, drawn with the model where it is.
        using World again = Assets();
        SceneLoad load = SceneFile.Apply(again, SceneJson.Parse(SceneJson.ToJson(document)), database);

        Assert.Empty(load.Notes);
        Assert.Equal("models/props/pyramid.gltf#Meshes/Pyramid", again.PathOf(again.MeshOf(load.Entities[0])!.Value.Mesh));
    }

    /// <summary>A scene's own file is an asset too, and gets an identity like any other.</summary>
    /// <remarks>
    /// Nothing refers to a scene by identity yet - there are no nested scenes - but the database
    /// does not know or care what kind of file anything is, which is what will make prefabs
    /// referring to each other a format change rather than a mechanism.
    /// </remarks>
    [Fact]
    public void AnythingUnderTheRootGetsAnIdentity()
    {
        File.WriteAllText(Path.Combine(_root, "level.abyssscene"), "{}");

        AssetDatabase database = AssetDatabase.Open(_root);

        Assert.True(database.IdOf("level.abyssscene").Known);
    }
}
