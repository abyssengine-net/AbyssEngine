using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A prefab opened on its own: built into a scene of its own, what it holds an instance still, while
/// the scene set aside is a draft; written back as it was, its instances references; closed, the scene
/// given back. A model not imported has no prefab to open, and nothing is set aside.
/// </summary>
public sealed class PrefabStageTests : IDisposable
{
    private const string Lamp = """
        {
          "abyssScene": 9,
          "assets": [],
          "entities": [
            { "id": 1, "name": "Lamp", "components": { "Transform": {} } },
            { "id": 2, "name": "Bulb", "parent": 0, "components": { "Transform": { "translation.y": 1 } } }
          ]
        }
        """;

    private const string Post = """
        {
          "abyssScene": 9,
          "assets": [ { "name": "lamp", "kind": "prefab", "path": "prefabs/lamp.prefab", "guid": "11111111111111111111111111111111" } ],
          "entities": [
            { "id": 11, "name": "Post", "components": { "Transform": {} } },
            { "id": 12, "name": "Lamp", "parent": 0, "prefab": "lamp" }
          ]
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-prefab-stage-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public PrefabStageTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "prefabs"));
        Directory.CreateDirectory(Path.Combine(_root, "models"));
        Write("prefabs/lamp.prefab", "11111111111111111111111111111111", Lamp);
        Write("prefabs/post.prefab", "22222222222222222222222222222222", Post);
        Write("models/rock.glb", "33333333333333333333333333333333", "not imported");
    }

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

    /// <summary>
    /// The post opened is its own entities and the lamp it holds, an instance of the lamp, while the
    /// scene's cube is a draft; the post moved and written is its file again with the lamp a reference;
    /// closed, it is gone and the cube a scene's again.
    /// </summary>
    [Fact]
    public void APrefabOpensOnItsOwn_IsWrittenAsItWas_AndGivesTheSceneBack()
    {
        World world = Ready();
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId main = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse("""{ "abyssScene": 9, "assets": [], "entities": [ { "name": "Cube", "components": { "Transform": {} } } ] }"""), main, database, PrefabSource.None);

        SceneId stage = PrefabStage.Open(world, "prefabs/post.prefab", database, new PrefabFolder(database), main);

        Assert.Equal(["Post", "Lamp", "Bulb"], SceneFile.EntitiesIn(world, stage).Select(world.EntityName));
        ulong lamp = SceneFile.EntitiesIn(world, stage).Single(entity => world.EntityName(entity) == "Lamp");
        Assert.True(SceneFile.Instanced(world, [lamp]).ContainsKey(lamp));
        Assert.All(KindsIn(world, main), kind => Assert.True(kind.HasFlag(EntityKind.Draft)));
        Assert.All(KindsIn(world, stage), kind => Assert.False(kind.HasFlag(EntityKind.Draft)));

        ulong post = SceneFile.EntitiesIn(world, stage)[0];
        Transform moved = world.ReadTransform(post)!.Value;
        moved.TranslationX = 5f;
        world.WriteTransform(post, moved);
        string file = Path.Combine(_root, "prefabs", "post.prefab");
        SceneCapture written = PrefabStage.Save(world, stage, file, database, new PrefabFolder(database), SceneWriting.Default);

        Assert.Empty(written.Notes);
        SceneDocument again = SceneJson.Parse(File.ReadAllText(file));
        Assert.Equal(2, again.Entities.Count);
        Assert.Equal("lamp", again.Entities[1].Prefab);
        Assert.Empty(again.Entities[1].Components);
        Assert.Empty(again.Entities[1].Overrides);
        Assert.Contains(again.Entities[0].Components.Single(component => component.Name == "Transform").Fields, field => field.Name == "translation.x");

        PrefabStage.Close(world, stage, main);
        Assert.Empty(KindsIn(world, stage));
        Assert.All(KindsIn(world, main), kind => Assert.False(kind.HasFlag(EntityKind.Draft)));
    }

    /// <summary>A model not imported yet has no prefab, which is said, and the scene is not set aside.</summary>
    [Fact]
    public void AModelNotImportedIsNotOpened()
    {
        World world = Ready();
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneId main = world.CreateScene();
        SceneFile.Apply(world, SceneJson.Parse("""{ "abyssScene": 9, "assets": [], "entities": [ { "name": "Cube", "components": { "Transform": {} } } ] }"""), main, database, PrefabSource.None);

        var refused = Assert.Throws<InvalidOperationException>(() => PrefabStage.Open(world, "models/rock.glb", database, new PrefabFolder(database), main));

        Assert.Equal("'models/rock.glb' has not been imported yet, so it has no prefab to build", refused.Message);
        Assert.All(KindsIn(world, main), kind => Assert.False(kind.HasFlag(EntityKind.Draft)));
    }

    private World Ready()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        return world;
    }

    private static List<EntityKind> KindsIn(World world, SceneId scene)
    {
        var rows = new EntityRow[4096];
        int written = world.Entities(0, rows, out _);
        return [.. rows[..written].Where(row => row.Scene == scene).Select(row => row.Flags)];
    }

    private void Write(string path, string guid, string text)
    {
        string file = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        File.WriteAllText(file, text);
        File.WriteAllText(file + ".abyss", $$"""{ "version": 3, "guid": "{{guid}}" }""");
    }
}
