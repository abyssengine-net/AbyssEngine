using System.Runtime.InteropServices;
using System.Text.Json;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>A component a game might declare: a sign, what it says, and how big.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct TestPlaque
{
    /// <summary>How big its letters are.</summary>
    public float Size;

    /// <summary>What it says.</summary>
    public LocalizedString Caption;
}

/// <summary>A test list of lines a character says, each a string of the game's and a pause after it.</summary>
[AbyssList]
public partial struct TestRemark
{
    /// <summary>What is said.</summary>
    public LocalizedString Said;

    /// <summary>Seconds before the next.</summary>
    public float Pause;
}

/// <summary>
/// A field naming a string of the game's: one field of three numbers, its table's identity's halves
/// and its entry's; written in a scene as its name, its table and its entry, in a list's item too and
/// in a data asset's or settings' file; built back from the file and from its image; and said in the
/// player's language.
/// </summary>
public sealed class LocalizedStringTests : IDisposable
{
    private const string MenuPath = "localization/menu.strings";

    private const string Menu = """
        { "abyssStrings": 1, "nextId": 3, "entries": {
          "Play": { "id": 1, "text": { "en": "Play", "ru": "Играть" } },
          "Coins": { "id": 2, "plural": "count", "text": { "en": { "one": "{count} coin", "other": "{count} coins" } } }
        } }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-localized-string-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public LocalizedStringTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "localization"));
        File.WriteAllText(Path.Combine(_root, MenuPath), Menu);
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

    private (World World, AssetDatabase Database) Game()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        TestPlaque.Register(world);
        TestRemark.Register(world);
        return (world, AssetDatabase.Open(_root));
    }

    private static ulong SignWith(World world, TestPlaque sign)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Component<TestPlaque>().Id), 1);
        batch.GetSpan<TestPlaque>(0)[0] = sign;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static TestPlaque Read(World world, ulong entity)
    {
        var bytes = new byte[Marshal.SizeOf<TestPlaque>()];
        world.ReadComponent(entity, world.Component<TestPlaque>().Id, bytes);
        return MemoryMarshal.Read<TestPlaque>(bytes);
    }

    /// <summary>The generator describes a string as one field of three whole numbers and hints it names one; the world registers it so.</summary>
    [Fact]
    public void AStringFieldIsOneFieldOfThreeNumbers()
    {
        ComponentFieldSpec caption = Assert.Single(TestPlaque.AbyssFields.ToArray(), field => field.Name == "Caption");
        Assert.Equal((FieldKind.U64, 3, 8), (caption.Kind, caption.Count, caption.Offset));
        FieldHint hint = Assert.Single(TestPlaque.AbyssHints.ToArray());
        Assert.Equal(("Caption", true), (hint.Field, hint.Localized));

        (World world, _) = Game();
        Assert.True(Assert.Single(world.HintsOf(world.Component<TestPlaque>().Id)).Localized);
        using World other = World.Create();
        ComponentFieldSpec[] fields = [new("Size", 0, FieldKind.F32, 1), new("Caption", 8, FieldKind.U64, 3)];
        var thrown = Assert.Throws<ArgumentException>(() => other.RegisterComponent<TestPlaque>(fields, [new FieldHint("Size") { Localized = true }]));
        Assert.Contains("'Size' says it names a string", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>A string holds its table's identity and its entry's, a key's left behind its name; none is none.</summary>
    [Fact]
    public void AStringHoldsItsTableAndItsEntry()
    {
        var table = new AssetGuid(Guid.NewGuid());
        LocalizedString said = new StringKey(table, 7, "Menu.Play");
        Assert.Equal((table, 7u), (said.Table, said.Entry));
        Assert.Equal(said, new LocalizedString(said.Low, said.High, 7));
        Assert.Equal((new PrefabRef(table).Low, new PrefabRef(table).High), (said.Low, said.High));
        Assert.True(said != new LocalizedString(table, 8) && said == new LocalizedString(table, 7));
        Assert.True(LocalizedString.None.IsNone && new LocalizedString(AssetGuid.None, 3).IsNone && !said.IsNone);
        Assert.Equal(($"{table}:7", "none"), (said.ToString(), LocalizedString.None.ToString()));
        Assert.Equal(said.GetHashCode(), new LocalizedString(table, 7).GetHashCode());
    }

    /// <summary>
    /// A scene writes a string as its name, its table and its entry, a list's item's too, and none as
    /// none; read back from the file and from its image, the component names the same string, which
    /// the world says in the player's language.
    /// </summary>
    [Fact]
    public void AFieldNamingAStringIsWrittenAsItsNameTableAndEntry()
    {
        (World source, AssetDatabase database) = Game();
        AssetGuid table = database.IdOf(MenuPath);
        ulong sign = SignWith(source, new TestPlaque { Size = 2f, Caption = new LocalizedString(table, 1) });
        ulong blank = SignWith(source, new TestPlaque { Size = 3f });
        CommandBuffer commands = source.CreateCommandBuffer();
        SpawnBatch spawned = commands.Spawn(source.CreateArchetype(source.Component<TestPlaque>().Id, source.List<TestRemark>().Id), 1);
        spawned.GetSpan<TestPlaque>(0)[0] = new TestPlaque { Caption = new LocalizedString(table, 9) };
        ulong talker = spawned.Entities[0];
        source.Apply(commands);
        source.SetList(talker, source.List<TestRemark>(), [new TestRemark { Said = new LocalizedString(table, 2), Pause = 1f }, new TestRemark { Pause = 2f }]);

        SceneDocument document = SceneFile.Capture(source, [sign, blank, talker], database).Document;
        string json = SceneJson.ToJson(document);
        Assert.Contains($"\"string\": \"Menu.Play\",\n            \"table\": \"{table}\",\n            \"entry\": 1", json.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains($"\"string\": \"Menu.Coins\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"string\": \"\",", json, StringComparison.Ordinal);
        SceneField field = document.Entities[0].Components.Single(component => component.Name == "TestPlaque").Fields.Single(field => field.Name == "Caption");
        Assert.Equal(new SceneLocalized(table, 1, "Menu.Play"), field.Localized);

        foreach (bool fromImage in new[] { false, true })
        {
            (World target, _) = Game();
            SceneLoad load;
            if (fromImage)
            {
                using var bytes = new MemoryStream();
                SceneImage.Write(source, SceneJson.Parse(json), PrefabSource.None, bytes);
                load = SceneFile.Apply(target, SceneImage.Read(bytes.ToArray()), target.CreateScene(), database);
            }
            else
            {
                load = SceneFile.Apply(target, SceneJson.Parse(json), database);
            }

            Assert.Empty(load.Notes);
            Assert.Equal((table, 1u, 2f), (Read(target, load.Entities[0]).Caption.Table, Read(target, load.Entities[0]).Caption.Entry, Read(target, load.Entities[0]).Size));
            Assert.True(Read(target, load.Entities[1]).Caption.IsNone);
            TestRemark[] lines = target.ListOf<TestRemark>(load.Entities[2]).ToArray();
            Assert.Equal([new LocalizedString(table, 2), LocalizedString.None], lines.Select(line => line.Said));
            Assert.Equal(json, SceneJson.ToJson(SceneFile.Capture(target, [.. load.Entities], database).Document));

            target.Localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" });
            target.Localization.UseTables([(table, StringTable.Parse(Menu))]);
            target.Localization.Preview(Language.Of("ru"));
            Assert.Equal(("Играть", "5 coins", string.Empty), (
                target.Localization.Text(Read(target, load.Entities[0]).Caption),
                target.Localization.Format(lines[0].Said, ("count", 5)),
                target.Localization.Text(LocalizedString.None)));
        }
    }

    /// <summary>A hand-written string with no table or entry is refused, saying which field; none is none.</summary>
    [Fact]
    public void AStringWithNoTableOrEntryIsRefused()
    {
        string Scene(string caption) => $$"""
            { "abyssScene": 14, "entities": [ { "id": 1, "components": { "TestPlaque": { "Caption": {{caption}} } } } ] }
            """;
        Assert.Contains("Caption", Assert.Throws<SceneFormatException>(() => SceneJson.Parse(Scene("""{ "string": "Menu.Play" }"""))).Message, StringComparison.Ordinal);
        Assert.Contains("Caption", Assert.Throws<SceneFormatException>(() => SceneJson.Parse(Scene("""{ "string": "Menu.Play", "table": "nonsense", "entry": 1 }"""))).Message, StringComparison.Ordinal);
        SceneField none = Assert.Single(Assert.Single(Assert.Single(SceneJson.Parse(Scene("""{ "string": null }""")).Entities).Components).Fields);
        Assert.Equal(new SceneLocalized(AssetGuid.None, 0, null), none.Localized);
        Assert.All(none.Values, value => Assert.Equal(0UL, value.ToUInt64()));
    }

    /// <summary>A data asset's or settings' file writes a string as its table and its entry, and none as null, and reads them back; what is no string is said and left as it starts.</summary>
    [Fact]
    public void ADataFileWritesAStringAsItsTableAndEntry()
    {
        (World world, _) = Game();
        ComponentId id = world.Component<TestPlaque>().Id;
        IReadOnlyList<ComponentField> fields = world.LayoutOf(id)!.Fields;
        IReadOnlyList<FieldHint> hints = world.HintsOf(id);
        var table = new AssetGuid(Guid.NewGuid());
        byte[] bytes = new byte[Marshal.SizeOf<TestPlaque>()];
        MemoryMarshal.Write(bytes, new TestPlaque { Size = 4f, Caption = new LocalizedString(table, 5) });

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            StructFields.Write(writer, fields, hints, bytes);
            writer.WriteEndObject();
        }

        string written = System.Text.Encoding.UTF8.GetString(buffer.ToArray());
        Assert.Contains($"\"Caption\":{{\"table\":\"{table}\",\"entry\":5}}", written, StringComparison.Ordinal);

        var problems = new List<string>();
        byte[] read = new byte[bytes.Length];
        StructFields.Read(JsonDocument.Parse(written).RootElement, fields, hints, read, "data/sign.json", problems);
        Assert.Empty(problems);
        Assert.Equal(new LocalizedString(table, 5), MemoryMarshal.Read<TestPlaque>(read).Caption);

        StructFields.Read(JsonDocument.Parse("""{ "Caption": null }""").RootElement, fields, hints, read, "data/sign.json", problems);
        Assert.True(MemoryMarshal.Read<TestPlaque>(read).Caption.IsNone);
        StructFields.Read(JsonDocument.Parse("""{ "Caption": 3 }""").RootElement, fields, hints, read, "data/sign.json", problems);
        Assert.Contains("names no string", Assert.Single(problems), StringComparison.Ordinal);
    }
}
