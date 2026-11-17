using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A model's blend shapes from C#: its prefab's node given the engine's list of their weights as
/// the file starts them, each world registering the list as it is made; a weight set and read by a
/// shape's key or name, at the node or the model's root, and one no mesh has refused; and a clip of
/// the model playing its weights into the list.
/// </summary>
public sealed class BlendShapeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-shapes-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public BlendShapeTests() => Directory.CreateDirectory(Path.Combine(_root, "assets", "models"));

    private string Source => Path.Combine(_root, "assets", "models", "face.gltf");

    private string Artifact => Path.Combine(_root, "cache", "models", "fa", "face" + ModelImporter.Extension);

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
    /// A triangle, Face, with two blend shapes: Smile, which the mesh starts at a quarter, and Blink;
    /// and a clip, Talk, taking them from none to Smile whole and Blink at a half in a second.
    /// </summary>
    private void WriteFace()
    {
        float[] floats =
        [
            0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f,
            0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0f,
            0f, 0f, 0f, 0.25f, 0f, 0f, 0f, 0f, 0f,
            0f, 1f,
            0f, 0f, 1f, 0.5f,
        ];
        byte[] bytes = new byte[floats.Length * sizeof(float)];
        Buffer.BlockCopy(floats, 0, bytes, 0, bytes.Length);
        JsonNode view(int offset, int length) => new JsonObject { ["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = length };
        JsonNode positions(int view) => new JsonObject
        {
            ["bufferView"] = view,
            ["componentType"] = 5126,
            ["count"] = 3,
            ["type"] = "VEC3",
            ["min"] = new JsonArray(0f, 0f, 0f),
            ["max"] = new JsonArray(1f, 1f, 0f),
        };

        var gltf = new JsonObject
        {
            ["asset"] = new JsonObject { ["version"] = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new JsonArray(new JsonObject { ["nodes"] = new JsonArray(0) }),
            ["nodes"] = new JsonArray(new JsonObject { ["name"] = "Face", ["mesh"] = 0 }),
            ["meshes"] = new JsonArray(new JsonObject
            {
                ["name"] = "Face",
                ["primitives"] = new JsonArray(new JsonObject
                {
                    ["attributes"] = new JsonObject { ["POSITION"] = 0 },
                    ["targets"] = new JsonArray(new JsonObject { ["POSITION"] = 1 }, new JsonObject { ["POSITION"] = 2 }),
                }),
                ["weights"] = new JsonArray(0.25f, 0f),
                ["extras"] = new JsonObject { ["targetNames"] = new JsonArray("Smile", "Blink") },
            }),
            ["accessors"] = new JsonArray(
                positions(0),
                positions(1),
                positions(2),
                new JsonObject { ["bufferView"] = 3, ["componentType"] = 5126, ["count"] = 2, ["type"] = "SCALAR", ["min"] = new JsonArray(0f), ["max"] = new JsonArray(1f) },
                new JsonObject { ["bufferView"] = 4, ["componentType"] = 5126, ["count"] = 4, ["type"] = "SCALAR" }),
            ["bufferViews"] = new JsonArray(view(0, 36), view(36, 36), view(72, 36), view(108, 8), view(116, 16)),
            ["buffers"] = new JsonArray(new JsonObject
            {
                ["byteLength"] = bytes.Length,
                ["uri"] = $"data:application/octet-stream;base64,{Convert.ToBase64String(bytes)}",
            }),
            ["animations"] = new JsonArray(new JsonObject
            {
                ["name"] = "Talk",
                ["samplers"] = new JsonArray(new JsonObject { ["input"] = 3, ["output"] = 4, ["interpolation"] = "LINEAR" }),
                ["channels"] = new JsonArray(new JsonObject { ["sampler"] = 0, ["target"] = new JsonObject { ["node"] = 0, ["path"] = "weights" } }),
            }),
        };
        File.WriteAllText(Source, gltf.ToJsonString());
    }

    /// <summary>The face's prefab, built from its import, its clips imported as <paramref name="clips"/> say.</summary>
    private SceneDocument Prefab(ClipSettings? clips = null)
    {
        WriteFace();
        ModelImporter.Import(Source, ImportSettings.NothingSaid, Artifact, clips);
        return ModelPrefab.Build(ModelDescription.Read(ModelImporter.DescriptionOf(Artifact)), "models/face.gltf", new AssetGuid(Guid.NewGuid()), keepHierarchy: false, _ => AssetGuid.None, []);
    }

    /// <summary>A world reading the face out of its import, its prefab built in it, and its mesh there: the face.</summary>
    private (World World, ulong Face) Face(ClipSettings? clips = null)
    {
        SceneDocument prefab = Prefab(clips);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        _worlds.Add(world);
        world.UseImportedModel("models/face.gltf", Artifact);
        ulong face = SceneFile.Apply(world, prefab).Entities[0];
        Until(world, () => world.BlendShapeNames(face).Count == 2);
        return (world, face);
    }

    /// <summary>Runs frames, each with its tick, until <paramref name="done"/>, or long enough that it never will.</summary>
    private static void Until(World world, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never happened");
    }

    private static float[] Weights(World world, ulong face) =>
        [.. world.ListOf<BlendShapeWeight>(face).ToArray().Select(weight => weight.Weight)];

    /// <summary>
    /// The node drawing a mesh with blend shapes carries the list in its prefab, a weight of each
    /// shape, as the file starts them; a world has it registered as it is made, so a scene finds it.
    /// </summary>
    [Fact]
    public void AModelsPrefabGivesItsNodeTheWeightsAsTheFileStartsThem()
    {
        SceneComponent shapes = Assert.Single(Prefab().Entities[0].Components, component => component.Name == BlendShapes.List);
        Assert.Equal(["Count", "[0].Weight"], shapes.Fields.Select(field => field.Name));
        Assert.Equal([2.0, 0.25], shapes.Fields.Select(field => field.Values[0].Number));

        using World world = World.Create();
        Assert.Equal(world.List<BlendShapeWeight>().Id, world.ComponentByName(BlendShapes.List));
    }

    /// <summary>
    /// A shape's weight is set and read by its key, at its place or by its name where the place
    /// holds another, and by its name; at the node, or at what it is under. One no mesh there has
    /// is refused, and only tried by TrySet.
    /// </summary>
    [Fact]
    public void AShapesWeightIsSetAndReadByItsKey()
    {
        (World world, ulong face) = Face();
        var smile = new BlendShapeKey("Smile", 0, "id");
        var blink = new BlendShapeKey("Blink", 0, "id");
        Assert.Equal(["Smile", "Blink"], world.BlendShapeNames(face));

        BlendShapes shapes = world.BlendShapes(face);
        Assert.Equal(0.25f, shapes[smile]);
        shapes[blink] = 1f;
        Assert.Equal([0.25f, 1f], Weights(world, face));
        Assert.Equal(1f, shapes["Blink"]);

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong root = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        commands = world.CreateCommandBuffer();
        commands.SetParent(face, root);
        world.Apply(commands);
        world.BlendShapes(root)[smile] = 0.5f;
        Assert.Equal([0.5f, 1f], Weights(world, face));

        var grin = new BlendShapeKey("Grin", 1, "id");
        Assert.False(shapes.Has(grin));
        Assert.True(shapes.Has(smile));
        Assert.False(shapes.TrySet(grin, 1f));
        Assert.Throws<ArgumentException>(() => shapes[grin] = 1f);
        Assert.Throws<ArgumentException>(() => _ = shapes["Grin"]);
    }

    /// <summary>A clip of the model playing its weights writes them into the list as it plays.</summary>
    [Fact]
    public void AModelsClipPlaysItsWeightsIntoTheList()
    {
        (World world, ulong face) = Face();
        ClipId talk = world.LoadClip("models/face.gltf#Talk");
        Until(world, () => world.StateOf(talk) == AssetState.Loaded);

        world.Play(face, talk);
        Until(world, () => Weights(world, face) is [> 0.99f, > 0.49f and < 0.51f]);
    }

    /// <summary>
    /// A clip's curve whose field is a blend shape's, <c>BlendShapes.Blink</c>, sets that shape's
    /// weight as the clip plays, beside what the file's own channel plays of the others; and a
    /// field names a shape, dots and all, by what follows <c>BlendShapes.</c>.
    /// </summary>
    [Fact]
    public void AClipsCurveSetsAShapesWeightAsItPlays()
    {
        Assert.Equal("BlendShapes.mouth.open", BlendShapes.FieldOf("mouth.open"));
        Assert.Equal("mouth.open", BlendShapes.ShapeOf("BlendShapes.mouth.open"));
        Assert.Null(BlendShapes.ShapeOf("BlendShapes."));
        Assert.Null(BlendShapes.ShapeOf("Transform.translation.x"));

        ClipCurve blink = new(BlendShapes.FieldOf("Blink"), false, [new CurveKey(0f, 0.3f), new CurveKey(1f, 0.3f)]);
        (World world, ulong face) = Face(ClipSettings.Default.WithCurves("Talk", [blink]));
        ClipId talk = world.LoadClip("models/face.gltf#Talk");
        Until(world, () => world.StateOf(talk) == AssetState.Loaded);

        world.Play(face, talk);
        Until(world, () => Weights(world, face) is [> 0.99f, > 0.29f and < 0.31f]);
    }
}
