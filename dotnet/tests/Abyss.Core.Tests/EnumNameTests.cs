using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>How a test walker goes: its members numbered out of the order they are declared in, one renamed.</summary>
public enum TestGait
{
    /// <summary>Slowly.</summary>
    Walk,

    /// <summary>Fastest, which was called Sprint.</summary>
    [FormerlySerializedAs("Sprint")]
    Dash = 2,

    /// <summary>Fast.</summary>
    Run = 1,
}

/// <summary>A test component holding enums: one, one of flags, and a fixed list of them.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct TestRambler
{
    public TestGait Gait = TestGait.Run;

    public TestContact Touching;

    public FixedList8<TestGait> Steps;
}

/// <summary>A test list whose items hold an enum.</summary>
[AbyssList]
public partial struct TestStride
{
    public TestGait Gait;

    public float Length;
}

/// <summary>How a test pacer went before its enum was put in another order.</summary>
public enum TestPaceBefore
{
    Walk,
    Trot,
    Crawl,
}

/// <summary>The same enum after: its members in another order, one renamed.</summary>
public enum TestPaceAfter
{
    Trot,
    Walk,

    [FormerlySerializedAs("Crawl")]
    Creep,
}

/// <summary><c>TestPacer</c> before its enum changed.</summary>
[AbyssComponent(Name = "TestPacer")]
[StructLayout(LayoutKind.Sequential)]
public partial struct TestPacerBefore
{
    public TestPaceBefore Pace;

    public float Speed;
}

/// <summary><c>TestPacer</c> after its enum changed.</summary>
[AbyssComponent(Name = "TestPacer")]
[StructLayout(LayoutKind.Sequential)]
public partial struct TestPacerAfter
{
    public TestPaceAfter Pace;

    public float Speed;
}

/// <summary>A data asset holding enums.</summary>
[DataAsset("Test Gait Asset")]
public partial struct TestGaitAsset
{
    public TestGait Gait = TestGait.Run;

    public TestContact Touching;
}

/// <summary>A player's settings holding enums.</summary>
[Preferences("test-gaits")]
public sealed partial class TestGaitPreferences
{
    public TestGait Gait = TestGait.Run;

    public TestContact Touching;
}

/// <summary>Project settings that are a class holding enums.</summary>
[ProjectSettings("Test Gait Settings")]
public sealed partial class TestGaitSettings
{
    public TestGait Gait = TestGait.Run;

    public TestContact Touching;
}

/// <summary>
/// An enum declared in C# is written by the name of its member, <c>"Dash"</c>, a flags one by the names of
/// its members together, <c>"Ground, Sides"</c>, and a value no name covers by its number: in a scene, its
/// image, a prefab, a data asset, a player's settings and project settings. A file is read by the names
/// members have now or had, and by numbers, as a file written before names were holds them, so a member
/// renumbered or put above the others still loads as itself, across a rebuild of the game's scripts too.
/// </summary>
public sealed class EnumNameTests : IDisposable
{
    private sealed class Shelf : IPrefabSource
    {
        private readonly Dictionary<AssetGuid, SceneDocument> _held = [];

        public AssetGuid Add(SceneDocument prefab)
        {
            var id = new AssetGuid(Guid.NewGuid());
            _held[id] = prefab;
            return id;
        }

        public SceneDocument? Open(AssetGuid id, string? path, out string why)
        {
            why = _held.ContainsKey(id) ? string.Empty : "nothing on this shelf has that identity";
            return _held.GetValueOrDefault(id);
        }
    }

    private readonly Shelf _shelf = new();
    private readonly List<World> _worlds = [];
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-enum-names-{Guid.NewGuid():N}");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A scene writes each enum by its member's name, a flags one's members largest first taken and
    /// smallest first written, an item of a fixed list and of a list too; read back from its file and its
    /// image, it is what it was written from.
    /// </summary>
    [Fact]
    public void ASceneWritesAnEnumByItsMembersName()
    {
        World source = Ready();
        var walker = new TestRambler { Gait = TestGait.Dash, Touching = TestContact.Ground | TestContact.Sides, Steps = [TestGait.Walk, TestGait.Dash] };
        (SceneId scene, ulong entity) = Walking(source, walker, striding: true);
        source.SetList(entity, source.List<TestStride>(), [new TestStride { Gait = TestGait.Dash, Length = 1f }]);

        string json = SceneJson.ToJson(Captured(source, scene));
        Assert.Contains("\"Gait\": \"Dash\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Touching\": \"Ground, Sides\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Steps[1]\": \"Dash\"", json, StringComparison.Ordinal);
        Assert.Contains("\"[0].Gait\": \"Dash\"", json, StringComparison.Ordinal);

        foreach ((World world, SceneLoad load) in Loaded(json))
        {
            Assert.Empty(load.Notes);
            ulong back = Assert.Single(load.Entities);
            Assert.Equal(Bytes(walker), Bytes(Rambler(world, back)));
            Assert.Equal([(TestGait.Dash, 1f)], [.. world.ListOf<TestStride>(back).ToArray().Select(stride => (stride.Gait, stride.Length))]);
        }
    }

    /// <summary>A value no name covers, or only some of its bits, is written as its number and read back as it.</summary>
    [Fact]
    public void AValueNoNameCoversIsWrittenAsItsNumber()
    {
        World source = Ready();
        var walker = new TestRambler { Gait = (TestGait)7, Touching = TestContact.Ground | (TestContact)8 };
        (SceneId scene, _) = Walking(source, walker);

        string json = SceneJson.ToJson(Captured(source, scene));
        Assert.Contains("\"Gait\": 7", json, StringComparison.Ordinal);
        Assert.Contains("\"Touching\": 9", json, StringComparison.Ordinal);

        foreach ((World world, SceneLoad load) in Loaded(json))
        {
            Assert.Empty(load.Notes);
            Assert.Equal(Bytes(walker), Bytes(Rambler(world, Assert.Single(load.Entities))));
        }
    }

    /// <summary>
    /// A file is read by its numbers, as one written before names were holds them, by a name a member had,
    /// and by a flags enum's names in any order; a word no member answers to is said, and the field is what
    /// it starts as.
    /// </summary>
    [Fact]
    public void AFileIsReadByNumbersAndTheNamesMembersHad()
    {
        World source = Ready();
        (SceneId scene, _) = Walking(source, new TestRambler { Gait = TestGait.Dash, Touching = TestContact.Ground | TestContact.Wall, Steps = [TestGait.Walk, TestGait.Dash] });
        string json = SceneJson.ToJson(Captured(source, scene));

        string old = json
            .Replace("\"Gait\": \"Dash\"", "\"Gait\": \"Sprint\"", StringComparison.Ordinal)
            .Replace("\"Touching\": \"Ground, Wall\"", "\"Touching\": \"Wall,Ground\"", StringComparison.Ordinal)
            .Replace("\"Steps[1]\": \"Dash\"", "\"Steps[1]\": 2", StringComparison.Ordinal);
        Assert.NotEqual(json, old);
        foreach ((World world, SceneLoad load) in Loaded(old))
        {
            Assert.Empty(load.Notes);
            Assert.Equal(Bytes(new TestRambler { Gait = TestGait.Dash, Touching = TestContact.Ground | TestContact.Wall, Steps = [TestGait.Walk, TestGait.Dash] }), Bytes(Rambler(world, Assert.Single(load.Entities))));
        }

        string unknown = json
            .Replace("\"Gait\": \"Dash\"", "\"Gait\": \"Fly\"", StringComparison.Ordinal)
            .Replace("\"Touching\": \"Ground, Wall\"", "\"Touching\": \"Ground, Roof\"", StringComparison.Ordinal);
        foreach ((World world, SceneLoad load) in Loaded(unknown))
        {
            Assert.Contains("'TestRambler.Gait' has no member called 'Fly' (it has Walk, Dash, Run), so it is what it starts as", load.Notes);
            Assert.Contains("'TestRambler.Touching' has no member called 'Ground, Roof' (it has None, Ground, Wall, Ceiling, Sides), so it is what it starts as", load.Notes);
            Assert.Equal(Bytes(new TestRambler { Steps = [TestGait.Walk, TestGait.Dash] }), Bytes(Rambler(world, Assert.Single(load.Entities))));
        }
    }

    /// <summary>
    /// An instance of a prefab that names an enum's member, by the name it had, writes nothing of it while
    /// it holds the same, and the name of the member it holds once it holds another.
    /// </summary>
    [Fact]
    public void AnInstanceWritesAnEnumOnlyWhereItDiffersFromItsPrefab()
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = 1001,
            Name = "Walker",
            Components = [new SceneComponent { Name = "TestRambler", Fields = [new SceneField("Gait", [], "\"Sprint\""), new SceneField("Touching", [3])] }],
        });
        AssetGuid id = _shelf.Add(SceneJson.Parse(SceneJson.ToJson(prefab)));

        World world = Ready();
        SceneId scene = world.CreateScene();
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset { Name = "walker", Kind = SceneAssetKind.Prefab, Path = "prefabs/walker.prefab", Guid = id });
        document.Entities.Add(new SceneEntity { Prefab = "walker" });
        SceneLoad load = SceneFile.Apply(world, document, scene, AssetDatabase.Empty, _shelf);
        Assert.Empty(load.Notes);
        ulong root = Assert.Single(load.Entities);
        Assert.Equal(Bytes(new TestRambler { Gait = TestGait.Dash, Touching = TestContact.Ground | TestContact.Wall }), Bytes(Rambler(world, root)));

        Assert.DoesNotContain(Assert.Single(Captured(world, scene).Entities).Components, component => component.Name == "TestRambler");

        Assert.True(world.Write(root, Rambler(world, root) with { Gait = TestGait.Walk }));
        SceneField written = Assert.Single(Assert.Single(Assert.Single(Captured(world, scene).Entities).Components, component => component.Name == "TestRambler").Fields);
        Assert.Equal(("Gait", "Walk"), (written.Name, written.EnumName));
    }

    /// <summary>
    /// A rebuild whose enum put its members in another order, and renamed one, moves each entity's value by
    /// its member's name, a disabled entity's too; a value no name covers keeps its number.
    /// </summary>
    [Fact]
    public void AReloadMovesAnEnumByItsMembersName()
    {
        World world = Ready();
        ComponentType<TestPacerBefore> before = TestPacerBefore.Register(world);
        ulong walking = Spawn(world, before, new TestPacerBefore { Pace = TestPaceBefore.Walk, Speed = 1f });
        ulong trotting = Spawn(world, before, new TestPacerBefore { Pace = TestPaceBefore.Trot, Speed = 2f });
        ulong crawling = Spawn(world, before, new TestPacerBefore { Pace = TestPaceBefore.Crawl, Speed = 3f });
        ulong odd = Spawn(world, before, new TestPacerBefore { Pace = (TestPaceBefore)9, Speed = 4f });
        Assert.True(world.SetActive(crawling, false));

        ComponentType<TestPacerAfter> after = TestPacerAfter.Register(world);
        world.MoveComponent(before.Id, after.Id);

        Assert.Equal(new TestPacerAfter { Pace = TestPaceAfter.Walk, Speed = 1f }, Read(world, after, walking));
        Assert.Equal(new TestPacerAfter { Pace = TestPaceAfter.Trot, Speed = 2f }, Read(world, after, trotting));
        Assert.Equal(new TestPacerAfter { Pace = TestPaceAfter.Creep, Speed = 3f }, Read(world, after, crawling));
        Assert.Equal(new TestPacerAfter { Pace = (TestPaceAfter)9, Speed = 4f }, Read(world, after, odd));
    }

    /// <summary>
    /// A scene naming a component nothing declares keeps an enum's name as a text; the component declared,
    /// the text becomes the member of that name, or the one that had it.
    /// </summary>
    [Fact]
    public void AKeptComponentsEnumNameBecomesItsMember()
    {
        World world = Ready();
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Components = [new SceneComponent { Name = "TestPacer", Fields = [new SceneField("Pace", [], "\"Crawl\""), new SceneField("Speed", [5])] }],
        });

        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse(SceneJson.ToJson(document)));
        ulong entity = Assert.Single(load.Entities);
        ComponentId kept = Assert.Single(world.Missing).Id;

        ComponentType<TestPacerAfter> after = TestPacerAfter.Register(world);
        world.MoveComponent(kept, after.Id);
        Assert.Equal(new TestPacerAfter { Pace = TestPaceAfter.Creep, Speed = 5f }, Read(world, after, entity));
    }

    /// <summary>
    /// A data asset's file writes an enum by its member's name, or a value no name covers by its number, and
    /// reads names, names members had and numbers back; a word no member answers to is said.
    /// </summary>
    [Fact]
    public void ADataAssetsFileWritesAnEnumByItsMembersName()
    {
        World world = Ready();
        TestGaitAsset.Register(world);
        DataAssetType kind = world.DataAssetTypes().Single(each => each.Title == "Test Gait Asset");

        byte[] bytes = Bytes(new TestGaitAsset { Gait = TestGait.Dash, Touching = TestContact.Ground | TestContact.Wall });
        string written = DataAssetFile.Write(kind, bytes);
        Assert.Contains("\"Gait\": \"Dash\"", written, StringComparison.Ordinal);
        Assert.Contains("\"Touching\": \"Ground, Wall\"", written, StringComparison.Ordinal);
        Assert.Equal(bytes, DataAssetFile.Read(kind, written, "a.asset").Bytes);
        Assert.Contains("\"Gait\": 7", DataAssetFile.Write(kind, Bytes(new TestGaitAsset { Gait = (TestGait)7 })), StringComparison.Ordinal);

        (byte[] old, IReadOnlyList<string> none) = DataAssetFile.Read(kind, """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestGaitAsset", "fields": {"Gait": "Sprint", "Touching": 6}}""", "a.asset");
        Assert.Empty(none);
        Assert.Equal(Bytes(new TestGaitAsset { Gait = TestGait.Dash, Touching = TestContact.Sides }), old);

        (byte[] unknown, IReadOnlyList<string> problems) = DataAssetFile.Read(kind, """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestGaitAsset", "fields": {"Gait": "Fly"}}""", "a.asset");
        Assert.Equal("a.asset: Gait has no member called 'Fly', so it is what it starts as", Assert.Single(problems));
        Assert.Equal(Bytes(new TestGaitAsset()), unknown);
    }

    /// <summary>
    /// A player's settings write an enum by its member's name and a value no name covers by its number, and
    /// read names, names members had and numbers back; two members of a plain enum together are none of it.
    /// </summary>
    [Fact]
    public void APlayersSettingsReadAnEnumByTheNamesItsMembersHad()
    {
        World world = Ready();
        Preferences preferences = world.Preferences;
        preferences.UseFolder(_root);
        string file = Path.Combine(_root, "test-gaits.json");

        preferences.Save(new TestGaitPreferences { Gait = (TestGait)7, Touching = TestContact.Ground | TestContact.Sides });
        string written = File.ReadAllText(file);
        Assert.Contains("\"Gait\": 7", written, StringComparison.Ordinal);
        Assert.Contains("\"Touching\": \"Ground, Sides\"", written, StringComparison.Ordinal);
        TestGaitPreferences saved = preferences.Load<TestGaitPreferences>();
        Assert.Equal(((TestGait)7, TestContact.Ground | TestContact.Sides), (saved.Gait, saved.Touching));

        preferences.WriteText("test-gaits.json", """{ "abyssPreferences": 1, "Gait": "Sprint", "Touching": 3 }""");
        TestGaitPreferences old = preferences.Load<TestGaitPreferences>();
        Assert.Equal((TestGait.Dash, TestContact.Ground | TestContact.Wall), (old.Gait, old.Touching));

        preferences.WriteText("test-gaits.json", """{ "abyssPreferences": 1, "Gait": "Walk, Run", "Touching": "Wall, Ground" }""");
        TestGaitPreferences mixed = preferences.Load<TestGaitPreferences>();
        Assert.Equal((TestGait.Run, TestContact.Ground | TestContact.Wall), (mixed.Gait, mixed.Touching));
    }

    /// <summary>
    /// Project settings that are a class read an enum as the editor and the game read it: by a name its
    /// member has or had, a flags one's names together, and a number.
    /// </summary>
    [Fact]
    public void ProjectSettingsReadAnEnumByTheNamesItsMembersHad()
    {
        World world = Ready();
        SettingsType type = TestGaitSettings.Register(world);
        const string Old = """{"abyssSettings": 1, "fields": {"Gait": "Sprint", "Touching": "Wall, Ground"}}""";

        (JsonObject values, IReadOnlyList<string> problems) = ProjectSettingsFile.ReadValues(type, Old);
        Assert.Empty(problems);
        Assert.Equal(("Dash", "Wall, Ground"), (values["Gait"]!.GetValue<string>(), values["Touching"]!.GetValue<string>()));
        Assert.Equal(7, ProjectSettingsFile.ReadValues(type, """{"abyssSettings": 1, "fields": {"Gait": 7}}""").Values["Gait"]!.GetValue<long>());

        Assert.Empty(world.UseSettings("test-gait-settings", Old));
        TestGaitSettings read = world.Settings<TestGaitSettings>();
        Assert.Equal((TestGait.Dash, TestContact.Ground | TestContact.Wall), (read.Gait, read.Touching));
    }

    private World Ready()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        TestRambler.Register(world);
        TestStride.Register(world);
        return world;
    }

    /// <summary>An entity carrying <paramref name="walker"/>, and a list of strides where it is <paramref name="striding"/>, alone in a scene.</summary>
    private static (SceneId Scene, ulong Entity) Walking(World world, TestRambler walker, bool striding = false)
    {
        SceneId scene = world.CreateScene();
        CommandBuffer commands = world.CreateCommandBuffer();
        ComponentId rambler = world.ComponentByName("TestRambler")!.Value;
        SpawnBatch batch = commands.Spawn(striding ? world.CreateArchetype(rambler, world.List<TestStride>().Id) : world.CreateArchetype(rambler), 1, scene);
        batch.GetSpan<TestRambler>(0)[0] = walker;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return (scene, entity);
    }

    private SceneDocument Captured(World world, SceneId scene) =>
        SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;

    /// <summary><paramref name="json"/> loaded into a world of its own from the file, and into another from its image.</summary>
    private IEnumerable<(World World, SceneLoad Load)> Loaded(string json)
    {
        World fromFile = Ready();
        yield return (fromFile, SceneFile.Apply(fromFile, SceneJson.Parse(json), fromFile.CreateScene(), AssetDatabase.Empty, _shelf));

        using var bytes = new MemoryStream();
        SceneImageWritten written = SceneImage.Write(Ready(), SceneJson.Parse(json), _shelf, bytes);
        World fromImage = Ready();
        SceneLoad built = SceneFile.Apply(fromImage, SceneImage.Read(bytes.ToArray()), fromImage.CreateScene(), AssetDatabase.Empty);
        yield return (fromImage, built with { Notes = [.. written.Notes, .. built.Notes] });
    }

    private static TestRambler Rambler(World world, ulong entity) =>
        world.TryRead(entity, out TestRambler walker) ? walker : throw new InvalidOperationException("no rambler");

    private static ulong Spawn<T>(World world, ComponentType<T> component, T value)
        where T : unmanaged
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(component.Id), 1);
        batch.GetSpan<T>(0)[0] = value;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static T Read<T>(World world, ComponentType<T> component, ulong entity)
        where T : unmanaged
    {
        var bytes = new byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, component.Id, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }

    private static byte[] Bytes<T>(T value)
        where T : unmanaged => MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)).ToArray();
}
