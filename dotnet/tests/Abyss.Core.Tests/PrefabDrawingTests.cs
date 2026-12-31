using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// An instance of a prefab that draws with a textured material, as every model's prefab does:
/// written down as untouched while it is, its own material kept when the scene gives it one, and
/// still drawn after its prefab changes shape and back.
/// </summary>
public sealed class PrefabDrawingTests : IDisposable
{
    /// <summary>Prefabs a test wrote and may write again, found by the identity each was given.</summary>
    private sealed class Shelf : IPrefabSource
    {
        private readonly Dictionary<AssetGuid, SceneDocument> _held = [];

        public AssetGuid Add(SceneDocument prefab)
        {
            var id = new AssetGuid(Guid.NewGuid());
            _held[id] = prefab;
            return id;
        }

        public void Replace(AssetGuid id, SceneDocument prefab) => _held[id] = prefab;

        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            if (_held.TryGetValue(id, out SceneDocument? found))
            {
                why = string.Empty;
                return found;
            }

            why = "nothing on this shelf has that identity";
            return null;
        }
    }

    private const ulong Top = 500;
    private const ulong Node = 501;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-prefab-drawing-{Guid.NewGuid():N}");
    private readonly Shelf _shelf = new();
    private readonly BuiltPrefabs _built = new();
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Drawing()
    {
        Directory.CreateDirectory(_root);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        return world;
    }

    /// <summary>Where a node is, all ten numbers, as a model's prefab writes it.</summary>
    private static SceneComponent Placed() =>
        new()
        {
            Name = "Transform",
            Fields =
            [
                new SceneField("translation.x", [0]),
                new SceneField("translation.y", [0]),
                new SceneField("translation.z", [0]),
                new SceneField("rotation.x", [0]),
                new SceneField("rotation.y", [0]),
                new SceneField("rotation.z", [0]),
                new SceneField("rotation.w", [1]),
                new SceneField("scale.x", [1]),
                new SceneField("scale.y", [1]),
                new SceneField("scale.z", [1]),
            ],
        };

    /// <summary>The engine's cube, in stone with tiles: what a model's prefab draws with, by its own keys.</summary>
    private static void Drawn(SceneDocument prefab)
    {
        prefab.Assets.Add(new SceneAsset { Name = "Cube", Kind = SceneAssetKind.Mesh });
        prefab.Assets.Add(new SceneAsset { Name = "Texture0", Kind = SceneAssetKind.Image, Path = "textures/tiles.png" });
        prefab.Assets.Add(new SceneAsset
        {
            Name = "Stone",
            Kind = SceneAssetKind.Material,
            Material = new SceneMaterial { BaseColor = new Color(0.82f, 0.8f, 0.76f), Roughness = 0.75f, Texture = "Texture0" },
        });
    }

    /// <summary>A model's prefab as one node, its root, drawing the cube.</summary>
    private static SceneDocument Collapsed()
    {
        var prefab = new SceneDocument();
        Drawn(prefab);
        prefab.Entities.Add(new SceneEntity { Id = Node, Name = "crate", Mesh = "Cube", Material = "Stone", Components = [Placed()] });
        return prefab;
    }

    /// <summary>The same with a root of its own, the node under it drawing the cube.</summary>
    private static SceneDocument Kept()
    {
        var prefab = new SceneDocument();
        Drawn(prefab);
        prefab.Entities.Add(new SceneEntity { Id = Top, Name = "crate", Components = [Placed()] });
        prefab.Entities.Add(new SceneEntity { Id = Node, Name = "Crate", Parent = 0, Mesh = "Cube", Material = "Stone", Components = [Placed()] });
        return prefab;
    }

    private SceneLoad Instanced(World world, AssetGuid prefab)
    {
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "crate", Kind = SceneAssetKind.Prefab, Path = "models/crate.gltf", Guid = prefab });
        scene.Entities.Add(new SceneEntity { Id = 77, Prefab = "crate" });
        return SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _built.Reading(_shelf));
    }

    private PrefabRefreshed Refresh(World world, SceneId scene)
    {
        IReadOnlyList<AssetGuid> changed = _built.Changed(_shelf);
        PrefabRefreshed refreshed = PrefabRefresh.Refresh(world, scene, changed, _built.Before(_shelf), _built.Reading(_shelf), AssetDatabase.Empty);
        foreach (AssetGuid id in changed)
        {
            _built.Settle(id, _shelf.Open(id, null, out _)!);
        }

        return refreshed;
    }

    private static ulong Find(World world, SceneId scene, string name) =>
        SceneFile.EntitiesIn(world, scene).SingleOrDefault(entity => world.EntityName(entity) == name);

    private SceneCapture Capture(World world, SceneId scene) =>
        SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _built.Before(_shelf));

    /// <summary>
    /// An instance nobody changed writes no material of its own, at its root or below it: its
    /// tiles are the prefab's however each file calls them.
    /// </summary>
    [Fact]
    public void AnUntouchedInstanceOfATexturedPrefabWritesNothing()
    {
        World world = Drawing();

        SceneLoad collapsed = Instanced(world, _shelf.Add(Collapsed()));
        SceneEntity written = Assert.Single(Capture(world, collapsed.Scene).Document.Entities);
        Assert.Null(written.Material);
        Assert.Null(written.Mesh);
        Assert.Empty(written.Overrides);

        SceneLoad kept = Instanced(world, _shelf.Add(Kept()));
        written = Assert.Single(Capture(world, kept.Scene).Document.Entities);

        // Nothing of what the node draws with, or of its name. Its visibility is said here, and
        // not in the editor: a mesh brings one only where Bevy's visibility plugin says so
        // (bevy_camera 0.20.1, `src/visibility/mod.rs:500`), which comes with the renderer this
        // world has none of.
        Assert.All(written.Overrides, over =>
        {
            Assert.Null(over.Material);
            Assert.Null(over.Mesh);
            Assert.Null(over.Name);
            Assert.All(over.Components, component => Assert.Equal("Visibility", component.Name));
        });
    }

    /// <summary>
    /// Another image of the same model is another image: a material alike in every number but
    /// drawing the model's second texture where the prefab's draws its first is the scene's own.
    /// </summary>
    [Fact]
    public void AnotherTextureOfTheSameModelIsAChange()
    {
        World world = Drawing();
        File.WriteAllText(Path.Combine(_root, "crate.gltf"), "{}");
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid model = database.IdOf("crate.gltf");
        Assert.True(model.Known);

        SceneDocument Tiled(string label)
        {
            SceneDocument prefab = Collapsed();
            prefab.Assets.RemoveAll(asset => asset.Name == "Texture0");
            prefab.Assets.Add(new SceneAsset { Name = "Texture0", Kind = SceneAssetKind.Image, Path = $"crate.gltf#{label}", Guid = model });
            return prefab;
        }

        AssetGuid crate = _shelf.Add(Tiled("Texture0"));
        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "crate", Kind = SceneAssetKind.Prefab, Path = "models/crate.prefab", Guid = crate });
        scene.Entities.Add(new SceneEntity { Id = 77, Prefab = "crate" });
        SceneLoad loaded = SceneFile.Apply(world, scene, world.CreateScene(), database, _built.Reading(_shelf));
        ulong placed = Find(world, loaded.Scene, "crate");

        SceneCapture untouched = SceneFile.Capture(world, SceneFile.EntitiesIn(world, loaded.Scene), database, _built.Before(_shelf));
        Assert.Null(Assert.Single(untouched.Document.Entities).Material);

        // The same surface drawing the model's second texture, made as a file makes one.
        SceneLoad other = SceneFile.Apply(world, Tiled("Texture1"), world.CreateScene(), database);
        (MeshId mesh, MaterialId second) = world.MeshOf(Assert.Single(other.Entities))!.Value;
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.SetMesh(placed, mesh, second);
        world.Apply(commands);

        SceneCapture changed = SceneFile.Capture(world, SceneFile.EntitiesIn(world, loaded.Scene), database, _built.Before(_shelf));
        Assert.NotNull(Assert.Single(changed.Document.Entities).Material);
    }

    /// <summary>
    /// A material the scene gave an entity inside an instance is in the file with the change that
    /// names it, and draws it when the file is opened again.
    /// </summary>
    [Fact]
    public void AMaterialGivenInsideAnInstanceIsKeptInTheFile()
    {
        World world = Drawing();
        SceneLoad loaded = Instanced(world, _shelf.Add(Kept()));
        ulong crate = Find(world, loaded.Scene, "Crate");

        (MeshId mesh, _) = world.MeshOf(crate)!.Value;
        MaterialId red = world.CreateMaterial(MaterialSpec.Colored(new Color(1f, 0f, 0f)));
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.SetMesh(crate, mesh, red);
        world.Apply(commands);

        SceneDocument written = Capture(world, loaded.Scene).Document;
        SceneOverride over = Assert.Single(Assert.Single(written.Entities).Overrides);
        SceneAsset material = Assert.Single(written.Assets, asset => asset.Name == over.Material);
        Assert.Equal(1f, material.Material!.BaseColor.R);

        SceneLoad again = SceneFile.Apply(world, SceneJson.Parse(SceneJson.ToJson(written)), world.CreateScene(), AssetDatabase.Empty, _built.Reading(_shelf));
        Assert.Empty(again.Notes);
        Assert.NotNull(world.MeshOf(Find(world, again.Scene, "Crate")));
    }

    /// <summary>
    /// A prefab given a root of its own and then not, as Preserve Hierarchy turned on and off, is
    /// still drawn: the node it collapses to again draws the cube.
    /// </summary>
    [Fact]
    public void AnInstanceTurnedOnAndOffIsStillDrawn()
    {
        World world = Drawing();
        AssetGuid crate = _shelf.Add(Collapsed());
        SceneLoad loaded = Instanced(world, crate);
        SceneId scene = loaded.Scene;
        Assert.NotNull(world.MeshOf(Find(world, scene, "crate")));

        _shelf.Replace(crate, Kept());
        PrefabRefreshed on = Refresh(world, scene);
        Assert.Empty(on.Notes);
        Assert.Null(world.MeshOf(Find(world, scene, "crate")));
        Assert.NotNull(world.MeshOf(Find(world, scene, "Crate")));

        _shelf.Replace(crate, Collapsed());
        PrefabRefreshed off = Refresh(world, scene);
        Assert.Empty(off.Notes);
        Assert.Equal(0ul, Find(world, scene, "Crate"));
        Assert.NotNull(world.MeshOf(Find(world, scene, "crate")));

        _shelf.Replace(crate, Kept());
        Refresh(world, scene);
        Assert.NotNull(world.MeshOf(Find(world, scene, "Crate")));
    }

    /// <summary>
    /// A change inside an instance naming an asset its file does not have - what a file written
    /// before that was kept holds - keeps the prefab's, and says so, rather than drawing nothing.
    /// </summary>
    [Fact]
    public void AChangeNamingAnAssetTheFileLacksKeepsThePrefabs()
    {
        World world = Drawing();
        AssetGuid crate = _shelf.Add(Kept());

        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "crate", Kind = SceneAssetKind.Prefab, Path = "models/crate.gltf", Guid = crate });
        scene.Entities.Add(new SceneEntity
        {
            Id = 77,
            Prefab = "crate",
            Overrides = [new SceneOverride { Id = Node, Material = "material3" }],
        });

        SceneLoad loaded = SceneFile.Apply(world, scene, world.CreateScene(), AssetDatabase.Empty, _built.Reading(_shelf));

        Assert.Contains(loaded.Notes, note => note.Contains("'material3'", StringComparison.Ordinal));
        Assert.NotNull(world.MeshOf(Find(world, loaded.Scene, "Crate")));
    }
}
