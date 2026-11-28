using System.Runtime.InteropServices;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>A component a game might declare: a door, the scene it leads to and the sound it makes.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct LevelDoor
{
    /// <summary>How long it takes to open, in seconds.</summary>
    public float Opening;

    /// <summary>Where it leads.</summary>
    public SceneRef Next;

    /// <summary>What it sounds like as it opens.</summary>
    public AudioClipRef Creak;
}

/// <summary>
/// Fields naming a scene and a sound clip: each one field of two numbers, its identity's halves,
/// shown as a slot; written in a scene as the file it names, found by its path when its identity is
/// lost; and loaded as a game loads a scene or a clip by its path.
/// </summary>
public sealed class SceneAndClipRefTests : IDisposable
{
    private const string Hall = "scenes/hall.scene";
    private const string Creak = "audio/creak.wav";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-scene-ref-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public SceneAndClipRefTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "scenes"));
        Directory.CreateDirectory(Path.Combine(_root, "assets", "audio"));
        File.WriteAllText(Path.Combine(Assets, Hall), """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Thief", "components": {} } ] }""");
        File.WriteAllBytes(Path.Combine(Assets, Creak), AudioTests.Wav(0.25f));
    }

    private string Assets => Path.Combine(_root, "assets");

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
    /// The generator describes a <see cref="SceneRef"/> and an <see cref="AudioClipRef"/> each as one
    /// field of two whole numbers, hinted a scene and a sound clip; the world registers them so.
    /// </summary>
    [Fact]
    public void ASceneFieldAndAClipFieldAreEachOneFieldOfTwoNumbers()
    {
        ComponentFieldSpec next = Assert.Single(LevelDoor.AbyssFields.ToArray(), field => field.Name == "Next");
        ComponentFieldSpec creak = Assert.Single(LevelDoor.AbyssFields.ToArray(), field => field.Name == "Creak");
        Assert.Equal((FieldKind.U64, 2, 8), (next.Kind, next.Count, next.Offset));
        Assert.Equal((FieldKind.U64, 2, 24), (creak.Kind, creak.Count, creak.Offset));
        Assert.Equal(
            [("Next", FieldAsset.Scene), ("Creak", FieldAsset.Audio)],
            LevelDoor.AbyssHints.ToArray().Select(hint => (hint.Field, hint.Asset)));
        Assert.Equal((16, 16), (Marshal.SizeOf<SceneRef>(), Marshal.SizeOf<AudioClipRef>()));

        using World world = World.Create();
        ComponentType<LevelDoor> door = LevelDoor.Register(world);
        Assert.Equal([FieldAsset.Scene, FieldAsset.Audio], world.HintsOf(door.Id).Select(hint => hint.Asset));
    }

    /// <summary>Each holds an identity, laid out as its two halves; none is none.</summary>
    [Fact]
    public void AReferenceHoldsAnIdentity()
    {
        var id = new AssetGuid(Guid.NewGuid());
        var scene = new SceneRef(id);
        var clip = new AudioClipRef(id);
        Assert.Equal(id.Low, BitConverter.ToUInt64(MemoryMarshal.AsBytes(new ReadOnlySpan<SceneRef>(in scene))));
        Assert.Equal(id.High, BitConverter.ToUInt64(MemoryMarshal.AsBytes(new ReadOnlySpan<AudioClipRef>(in clip))[8..]));

        Assert.Equal(id, new SceneRef(id).Id);
        Assert.True(new SceneRef(id) == new SceneRef(id));
        Assert.True(new SceneRef(id) != SceneRef.None);
        Assert.True(SceneRef.None.IsNone);
        Assert.Equal(("none", id.ToString()), (SceneRef.None.ToString(), new SceneRef(id).ToString()));

        Assert.Equal(id, new AudioClipRef(id).Id);
        Assert.True(new AudioClipRef(id).Equals((object)new AudioClipRef(id)));
        Assert.True(AudioClipRef.None.IsNone);
        Assert.Equal(new AudioClipRef(id).GetHashCode(), new AudioClipRef(id).GetHashCode());
    }

    /// <summary>
    /// A scene writes a field naming a scene and one naming a clip as the files — each path, then its
    /// identity — not as numbers; read back and built, the component names the same ones. A field
    /// naming none is not written.
    /// </summary>
    [Fact]
    public void FieldsNamingASceneAndAClipAreWrittenAsTheFiles()
    {
        World source = Game();
        AssetDatabase database = source.SceneLoader.Database;
        AssetGuid hall = database.IdOf(Hall);
        AssetGuid creak = database.IdOf(Creak);
        ulong named = DoorWith(source, new LevelDoor { Opening = 2f, Next = new SceneRef(hall), Creak = new AudioClipRef(creak) });
        ulong none = DoorWith(source, new LevelDoor { Opening = 3f });

        SceneDocument document = SceneFile.Capture(source, [named, none], database).Document;
        string json = SceneJson.ToJson(document);

        Assert.Contains($"\"scene\": \"{Hall}\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"guid\": \"{hall}\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"audio\": \"{Creak}\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"guid\": \"{creak}\"", json, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(json, "\"Next\""));
        SceneComponent written = document.Entities[0].Components.Single(component => component.Name == "LevelDoor");
        Assert.Equal(new SceneReference(FieldAsset.Scene, Hall, hall), written.Fields.Single(field => field.Name == "Next").Reference);
        Assert.Equal(new SceneReference(FieldAsset.Audio, Creak, creak), written.Fields.Single(field => field.Name == "Creak").Reference);

        World target = Game();
        SceneLoad load = SceneFile.Apply(target, SceneJson.Parse(json), target.SceneLoader.Database);

        Assert.Equal((hall, creak, 2f), (Read(target, load.Entities[0]).Next.Id, Read(target, load.Entities[0]).Creak.Id, Read(target, load.Entities[0]).Opening));
        Assert.True(Read(target, load.Entities[1]).Next.IsNone);
        Assert.Equal(json, SceneJson.ToJson(SceneFile.Capture(target, [.. load.Entities], target.SceneLoader.Database).Document));
    }

    /// <summary>
    /// A scene field whose identity is no file's now is found by the path the scene wrote; and one
    /// that names a scene by anything but a path is refused, saying so.
    /// </summary>
    [Fact]
    public void ASceneFieldWhoseIdentityIsLostIsFoundByItsPath()
    {
        World world = Game();
        AssetGuid hall = world.SceneLoader.Database.IdOf(Hall);
        var lost = new AssetGuid(Guid.NewGuid());

        string json = $$"""
            {
              "abyssScene": 1,
              "entities": [
                { "name": "Lost", "components": { "LevelDoor": { "Next": { "scene": "{{Hall}}", "guid": "{{lost}}" } } } },
                { "name": "Pathed", "components": { "LevelDoor": { "Next": { "scene": "{{Hall}}" } } } }
              ]
            }
            """;

        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse(json), world.SceneLoader.Database);
        Assert.Equal(hall, Read(world, load.Entities[0]).Next.Id);
        Assert.Equal(hall, Read(world, load.Entities[1]).Next.Id);

        SceneFormatException refused = Assert.Throws<SceneFormatException>(() => SceneJson.Parse("""
            { "abyssScene": 1, "entities": [ { "components": { "LevelDoor": { "Next": { "scene": 3 } } } } ] }
            """));
        Assert.Contains("names a scene by 3", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A game loads the scene a field names, as it loads one by its path, and the clip, as the same id
    /// its path loads; a field naming none is refused, saying so.
    /// </summary>
    [Fact]
    public void AGameLoadsTheSceneAndTheClipAFieldNames()
    {
        World world = Game();
        AssetDatabase database = world.SceneLoader.Database;
        var next = new SceneRef(database.IdOf(Hall));

        SceneId scene = new SceneAccess(world).Load(next, SceneMode.Additive);
        Until(world, () => world.SceneLoader.StateOf(scene) != SceneState.Loading);
        Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(scene));
        Assert.Equal(Hall, world.ScenePath(scene));

        var creak = new AudioClipRef(database.IdOf(Creak));
        AudioClipId clip = new AssetAccess(world).LoadAudioClip(creak);
        Assert.Equal(world.LoadAudioClip(Creak), clip);
        Until(world, () => world.StateOf(clip) != AssetState.Loading);
        Assert.Equal(AssetState.Loaded, world.StateOf(clip));

        Assert.Contains("names no scene", Assert.Throws<ArgumentException>(() => world.SceneLoader.Load(SceneRef.None)).Message, StringComparison.Ordinal);
        Assert.Contains("names no sound clip", Assert.Throws<ArgumentException>(() => world.LoadAudioClip(AudioClipRef.None)).Message, StringComparison.Ordinal);
    }

    private World Game()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        LevelDoor.Register(world);
        world.SceneLoader.Database = AssetDatabase.Open(Assets);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        return world;
    }

    private static void Until(World world, Func<bool> done)
    {
        for (int frame = 0; frame < 2_000 && !done(); frame++)
        {
            world.SceneLoader.Step();
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(1);
        }

        Assert.True(done(), "it never happened");
    }

    private static ulong DoorWith(World world, LevelDoor value)
    {
        Archetype holder = world.CreateArchetype(world.Transform().Id, world.GlobalTransform().Id, world.Component<LevelDoor>().Id);
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(holder, 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        batch.GetSpan<LevelDoor>(2)[0] = value;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static LevelDoor Read(World world, ulong entity)
    {
        var bytes = new byte[Marshal.SizeOf<LevelDoor>()];
        world.ReadComponent(entity, world.Component<LevelDoor>().Id, bytes);
        return MemoryMarshal.Read<LevelDoor>(bytes);
    }
}
