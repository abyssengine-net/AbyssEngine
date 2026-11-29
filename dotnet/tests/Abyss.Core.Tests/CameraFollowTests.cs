using System.Runtime.InteropServices;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A Camera Follow 2D from C#: its Target an entity field of the engine's, named by its scene id in
/// a file, given the entity on a load, pointed at what came back as Stop restores the world; the
/// engine's hint for it read; and a shake asked of a camera, refused of what is no camera.
/// </summary>
public sealed class CameraFollowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-camera-follow-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public CameraFollowTests() => Directory.CreateDirectory(_root);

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
    /// The Target names the knight by its id in the file, and is given the knight's entity as the
    /// scene is built; saved, it is written by that id again; and as Stop brings the knight back as
    /// another entity, the Target is pointed at it.
    /// </summary>
    [Fact]
    public void ACamerasTargetIsAnEntityOfTheScene()
    {
        (World world, SceneLoad load) = Loaded();
        ulong knight = load.Named["Knight"];
        ulong camera = load.Named["Main Camera"];
        Assert.Equal(knight, TargetOf(world, camera));
        Assert.Contains(world.HintsOf(world.ComponentByName("CameraFollow2D")!.Value), hint => hint is { Field: "target", Entity: true });

        string path = Path.Combine(_root, "follow.scene");
        SceneFile.Save(world, [knight, camera], path);
        string written = File.ReadAllText(path).ReplaceLineEndings("\n");
        Assert.Matches("\"target\": \\{\\s*\"entity\": [0-9]+\\s*\\}", written);
        Assert.Contains("\"vertical\": \"Follow\"", written, StringComparison.Ordinal);

        using WorldSnapshot snapshot = world.Snapshot();
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn([knight]);
        world.Apply(commands);
        SnapshotRestore restored = snapshot.Restore();
        ulong back = Assert.Single(restored.Respawned, pair => pair.Was == knight).Is;
        Assert.NotEqual(knight, back);
        Assert.Equal(back, TargetOf(world, camera));
    }

    /// <summary>
    /// A shake is asked of a camera, and refused of what is no camera, of bits that pack no entity,
    /// of a strength or a number of seconds that is not one, and of a world disposed, as the world's own calls are.
    /// </summary>
    [Fact]
    public void ACameraIsShakenAndWhatIsNoCameraIsNot()
    {
        (World world, SceneLoad load) = Loaded();
        ulong camera = load.Named["Main Camera"];
        world.Cameras.Shake(camera, 0.5f);
        world.Cameras.Shake(camera, 0.25f, 1f);

        Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.Cameras.Shake(load.Named["Knight"], 1f)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Cameras.Shake(0, 1f)).Status);
        Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.Cameras.Shake(camera, float.NaN)).Status);
        Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.Cameras.Shake(camera, 1f, 0f)).Status);

        world.Dispose();
        Assert.Throws<ObjectDisposedException>(() => world.Cameras.Shake(camera, 0.5f));
    }

    /// <summary>The engine says a field names an entity with <c>"entity": true</c>, as a C# <see cref="EntityRef"/>'s hint does.</summary>
    [Fact]
    public void AnEnginesFieldSaysItNamesAnEntity()
    {
        FieldHint[] hints = FieldHint.FromEngine("""[{ "field": "target", "entity": true }, { "field": "speed", "tooltip": "How fast." }]""");
        Assert.True(hints[0].Entity);
        Assert.False(hints[1].Entity);
    }

    /// <summary>
    /// A built game's camera follows the knight too: the scene's image, which a build packs, names
    /// the Target as its file does, though Bevy makes a Camera Follow 2D and the image holds its
    /// values a field at a time.
    /// </summary>
    [Fact]
    public void ACamerasTargetInASceneImageIsTheEntityItsFileNames()
    {
        using var bytes = new MemoryStream();
        SceneImageWritten written = SceneImage.Write(Made(), Following(), PrefabSource.None, bytes);
        Assert.Empty(written.Notes);

        World world = Made();
        SceneLoad load = SceneFile.Apply(world, SceneImage.Read(bytes.ToArray()), world.CreateScene(), AssetDatabase.Open(_root));
        Assert.Empty(load.Notes);
        Assert.Equal(load.Named["Knight"], TargetOf(world, load.Named["Main Camera"]));
    }

    /// <summary>A knight, and a camera following it, smoothing over half a second, up and down as across.</summary>
    private (World World, SceneLoad Load) Loaded()
    {
        World world = Made();
        SceneLoad load = SceneFile.Apply(world, Following(), world.CreateScene(), AssetDatabase.Open(_root), PrefabSource.None);
        Assert.Empty(load.Notes);
        return (world, load);
    }

    /// <summary>A world reading the test's folder, disposed with the test.</summary>
    private World Made()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>The scene of <see cref="Loaded"/>: the knight, and the camera following it.</summary>
    private static SceneDocument Following() => SceneJson.Parse($$"""
        {
          "abyssScene": {{SceneDocument.CurrentVersion}},
          "assets": [],
          "entities": [
            { "id": 21, "name": "Knight", "transform": { "translation.x": 3.0 } },
            { "id": 22, "name": "Main Camera", "transform": {}, "components": { "Camera2d": {}, "CameraFollow2D": { "target": { "entity": 21 }, "smoothing": 0.5, "vertical": "Follow" } } }
          ]
        }
        """);

    /// <summary>What the camera's Camera Follow 2D names, as its field holds it.</summary>
    private static ulong TargetOf(World world, ulong camera)
    {
        ComponentId id = world.ComponentByName("CameraFollow2D")!.Value;
        ComponentLayout layout = world.LayoutOf(id)!;
        var bytes = new byte[layout.Size];
        world.ReadComponent(camera, id, bytes);
        return MemoryMarshal.Read<ulong>(bytes.AsSpan(layout["target"].Offset));
    }
}
