using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>A test notice: how big, and what it says.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct TestNotice
{
    /// <summary>How big.</summary>
    public float Size;

    /// <summary>What it says.</summary>
    public SharedText Caption;
}

/// <summary>A test notice whose text field, and itself, were called something else before.</summary>
[AbyssComponent]
[FormerlySerializedAs("TestWordsNotice")]
public partial struct TestRenamedNotice
{
    /// <summary>What it says, which a scene written before called Words.</summary>
    [FormerlySerializedAs("Words")]
    public SharedText Said;
}

/// <summary>A test conversation's line: who says it, and what.</summary>
[AbyssList]
public partial struct TestLine
{
    /// <summary>Who says it.</summary>
    public int Speaker;

    /// <summary>What they say.</summary>
    public SharedText Said;
}

/// <summary>
/// A shared text: made, shared by equal strings and read; held while a component or a list's item
/// holds it, and let go of once nothing does; kept by a scene's file and its image, in a component
/// and in a list's items; written by a prefab's instance only where it says another, and reverted;
/// and put back as it was by Play's snapshot.
/// </summary>
public sealed partial class SharedTextTests : IDisposable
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

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    private World Ready()
    {
        World world = World.Create();
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        TestNotice.Register(world);
        TestLine.Register(world);
        return world;
    }

    /// <summary>An entity with a notice and lines, in a scene of its own.</summary>
    private static (SceneId Scene, ulong Entity) Signed(World world, string caption, params (int Speaker, string Said)[] lines)
    {
        SceneId scene = world.CreateScene();
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Component<TestNotice>().Id, world.List<TestLine>().Id), 1, scene);
        batch.GetSpan<TestNotice>(0)[0] = new TestNotice { Size = 2f, Caption = world.Text(caption) };
        ulong entity = batch.Entities[0];
        commands.SetList(entity, world.List<TestLine>(), [.. lines.Select(line => new TestLine { Speaker = line.Speaker, Said = world.Text(line.Said) })]);
        world.Apply(commands);
        return (scene, entity);
    }

    private static TestNotice Sign(World world, ulong entity)
    {
        TestNotice sign = default;
        world.ReadComponent(entity, world.Component<TestNotice>().Id, MemoryMarshal.AsBytes(new Span<TestNotice>(ref sign)));
        return sign;
    }

    private static string[] Lines(World world, ulong entity) =>
        [.. world.ListOf<TestLine>(entity).ToArray().Select(line => $"{line.Speaker}: {world.TextOf(line.Said)}")];

    /// <summary>Frames, each a tick, until texts made have been swept twice.</summary>
    private static void Sweep(World world)
    {
        for (int round = 0; round < 2; round++)
        {
            world.Text($"made in round {round}");
            for (int frame = 0; frame < 60; frame++)
            {
                world.Tick();
            }
        }
    }

    /// <summary>
    /// A text an interpolated string writes, as a score's caption is written every frame, is made with
    /// no string and nothing else in C#: the same text as from the string, which reads back as
    /// written, and from a span too.
    /// </summary>
    [Fact]
    public void AnInterpolatedTextMakesNothing()
    {
        using var world = World.Create();
        int score = 7;
        SharedText seven = world.Text($"Score {score}");
        Assert.Equal(world.Text("Score 7"), seven);
        Assert.Equal(seven, world.Text("Score 7".AsSpan()));
        Assert.Equal("Score 7", world.TextOf(seven));
        Assert.Equal(SharedText.Empty, world.Text($""));

        for (int frame = 0; frame < 3; frame++)
        {
            world.Text($"Score {frame}");
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 50; frame++)
        {
            world.Text($"Score {frame}");
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>
    /// Made, a text reads as its string; equal strings share a handle and empty is none; a text a
    /// component or a list's item holds lives on, and one nothing holds goes, read as gone.
    /// </summary>
    [Fact]
    public void ATextLivesWhileSomethingHoldsIt()
    {
        World world = Ready();
        SharedText hello = world.Text("hello");
        Assert.Equal(hello, world.Text("hello"));
        Assert.Equal("hello", world.TextOf(hello));
        Assert.True(world.Text(string.Empty).IsEmpty);
        Assert.Equal(string.Empty, world.TextOf(SharedText.Empty));
        Assert.Equal(FieldKind.Text, TestNotice.AbyssFields.ToArray().Single(field => field.Name == "Caption").Kind);

        (_, ulong entity) = Signed(world, "Exit", (1, "Hi"), (2, "Bye"));
        SharedText loose = world.Text("nobody holds this");
        Sweep(world);

        Assert.Equal("Exit", world.TextOf(Sign(world, entity).Caption));
        Assert.Equal(["1: Hi", "2: Bye"], Lines(world, entity));
        Assert.Null(world.TryTextOf(loose));
        Assert.Throws<AbyssException>(() => world.TextOf(loose));
    }

    /// <summary>
    /// A scene's file writes a text as its string, in a component and a list's items; built from the
    /// file and from its image, column and record alike, each says what it said.
    /// </summary>
    [Fact]
    public void ASceneKeepsTextsAsTheirStrings()
    {
        World world = Ready();
        (SceneId scene, _) = Signed(world, "Mind the gap", (7, "Over here"), (8, string.Empty));
        SceneDocument document = SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene)).Document;
        string json = SceneJson.ToJson(document);
        Assert.Contains("\"Caption\": \"Mind the gap\"", json, StringComparison.Ordinal);
        Assert.Contains("\"[0].Said\": \"Over here\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("[1].Said", json, StringComparison.Ordinal);

        World fromFile = Ready();
        SceneLoad file = SceneFile.Apply(fromFile, SceneJson.Parse(json), fromFile.CreateScene(), AssetDatabase.Empty);
        Assert.Empty(file.Notes);
        Assert.Equal("Mind the gap", fromFile.TextOf(Sign(fromFile, Assert.Single(file.Entities)).Caption));
        Assert.Equal(["7: Over here", "8: "], Lines(fromFile, Assert.Single(file.Entities)));

        using var bytes = new MemoryStream();
        Assert.Empty(SceneImage.Write(Ready(), document, _shelf, bytes).Notes);
        World fromImage = Ready();
        SceneLoad built = SceneFile.Apply(fromImage, SceneImage.Read(bytes.ToArray()), fromImage.CreateScene(), AssetDatabase.Empty);
        Assert.Empty(built.Notes);
        ulong entity = Assert.Single(built.Entities);
        Assert.Equal(("Mind the gap", 2f), (fromImage.TextOf(Sign(fromImage, entity).Caption), Sign(fromImage, entity).Size));
        Assert.Equal(["7: Over here", "8: "], Lines(fromImage, entity));
    }

    /// <summary>A snapshot puts a text back as it was, the old one held while the game said another.</summary>
    [Fact]
    public void ASnapshotPutsTheTextBack()
    {
        World world = Ready();
        (_, ulong entity) = Signed(world, "Before");
        using WorldSnapshot snapshot = world.Snapshot();

        world.WriteComponent(entity, world.Component<TestNotice>().Id, (int)Marshal.OffsetOf<TestNotice>(nameof(TestNotice.Caption)), BitConverter.GetBytes(world.Text("During").Handle));
        Sweep(world);
        Assert.Equal("During", world.TextOf(Sign(world, entity).Caption));

        snapshot.Restore();
        Assert.Equal("Before", world.TextOf(Sign(world, entity).Caption));
    }

    /// <summary>A text field is no curve a clip can key.</summary>
    [Fact]
    public void ATextIsNoCurve()
    {
        World world = Ready();
        IReadOnlyList<string> curves = world.CurveFields();
        Assert.Contains(curves, field => field.EndsWith("TestNotice.Size", StringComparison.Ordinal));
        Assert.DoesNotContain(curves, field => field.EndsWith("TestNotice.Caption", StringComparison.Ordinal));
        _ = Unsafe.SizeOf<TestNotice>();
    }

    /// <summary>
    /// An instance of a prefab writes a text only where it says another than the prefab does, a
    /// line's among them; loaded again it says it, and reverted it says the prefab's again.
    /// </summary>
    [Fact]
    public void AnInstanceWritesOnlyTheTextsItChanged()
    {
        var prefab = new SceneDocument();
        prefab.Entities.Add(new SceneEntity
        {
            Id = 1,
            Name = "Gate",
            Components =
            [
                new SceneComponent { Name = "TestNotice", Fields = [new("Size", [FieldValue.Of(1)]), SceneField.Texted("Caption", "Exit")] },
                new SceneComponent { Name = "TestLine", Fields = [new("Count", [FieldValue.Whole(1)]), SceneField.Texted("[0].Said", "Halt")] },
            ],
        });
        AssetGuid gate = _shelf.Add(SceneJson.Parse(SceneJson.ToJson(prefab)));

        var scene = new SceneDocument();
        scene.Assets.Add(new SceneAsset { Name = "gate", Kind = SceneAssetKind.Prefab, Path = "prefabs/gate.prefab", Guid = gate });
        scene.Entities.Add(new SceneEntity { Prefab = "gate" });

        World world = Ready();
        SceneId placed = world.CreateScene();
        ulong root = SceneFile.Apply(world, scene, placed, AssetDatabase.Empty, _shelf).Named["Gate"];
        Assert.Equal("Exit", world.TextOf(Sign(world, root).Caption));
        Assert.Equal(["0: Halt"], Lines(world, root));
        Assert.Empty(Captured(world, placed).Entities[0].Components);

        world.WriteComponent(root, world.Component<TestNotice>().Id, (int)Marshal.OffsetOf<TestNotice>(nameof(TestNotice.Caption)), BitConverter.GetBytes(world.Text("Way out").Handle));
        world.ListOf<TestLine>(root)[0].Said = world.Text("Pass");
        SceneDocument saved = Captured(world, placed);
        Assert.Equal(
            ["TestLine.[0].Said: Pass", "TestNotice.Caption: Way out"],
            saved.Entities[0].Components.SelectMany(component => component.Fields.Select(field => $"{component.Name}.{field.Name}: {field.Text}")));

        World again = Ready();
        ulong reloaded = SceneFile.Apply(again, SceneJson.Parse(SceneJson.ToJson(saved)), again.CreateScene(), AssetDatabase.Empty, _shelf).Named["Gate"];
        Assert.Equal("Way out", again.TextOf(Sign(again, reloaded).Caption));
        Assert.Equal(["0: Pass"], Lines(again, reloaded));

        Assert.NotNull(SceneFile.Revert(world, root, "TestNotice", "Caption", AssetDatabase.Empty, _shelf, SceneWriting.Default));
        ulong rebuilt = SceneFile.EntitiesIn(world, placed).Single(entity => world.EntityName(entity) == "Gate");
        Assert.Equal("Exit", world.TextOf(Sign(world, rebuilt).Caption));
        Assert.Equal(["0: Pass"], Lines(world, rebuilt));
    }

    /// <summary>
    /// Made and read on several threads at once, equal strings share one handle and each reads as
    /// itself, as a schedule's systems running side by side make and read them.
    /// </summary>
    [Fact]
    public void TextsAreMadeAndReadOnSeveralThreads()
    {
        World world = Ready();
        var made = new SharedText[8][];
        Parallel.For(0, 8, thread => made[thread] = [.. Enumerable.Range(0, 200).Select(at => world.Text($"line {at % 50}"))]);
        Assert.All(made, each => Assert.Equal(made[0], each));

        string[] read = new string[8];
        Parallel.For(0, 8, thread => read[thread] = world.TextOf(made[thread][thread]));
        Assert.Equal(Enumerable.Range(0, 8).Select(at => $"line {at}"), read);
    }

    /// <summary>A system gives each row's component a text of its own through its context, and reads it back.</summary>
    [Fact]
    public void ASystemGivesATextThroughItsContext()
    {
        World world = Ready();
        (_, ulong entity) = Signed(world, "Before");
        using (var schedule = new Schedule(world))
        {
            AddCaptionBySize(schedule, world.Component<TestNotice>());
            schedule.Run(0.1f);
        }

        Assert.Equal("Size 2 after Before", world.TextOf(Sign(world, entity).Caption));
    }

    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CaptionBySize(ref TestNotice notice, in SystemContext context) =>
        notice.Caption = context.Text($"Size {notice.Size} after {context.TextOf(notice.Caption)}");

    /// <summary>
    /// A scene written by hand gives a plain string to a text as its text, a shared one's, a fixed
    /// one's and a list's item's, where the same string is an enum's value on a field that is one;
    /// a text saying a word a number may be written as says it; and saved again, each is the string
    /// it was.
    /// </summary>
    [Fact]
    public void APlainStringIsATextWhereTheFieldIsOne()
    {
        const string Scene = """
            { "abyssScene": 1, "entities": [ { "id": 1, "name": "Gate", "visibility": "Hidden", "components": {
                "TestNotice": { "Size": 2, "Caption": "Mind the gap" },
                "TestLine": { "Count": 3, "[0].Said": "NaN", "[1].Said": "Infinity", "[2].Said": "-Infinity" },
                "TestSign": { "Label": "Exit" } } } ] }
            """;

        World world = Ready();
        TestSign.Register(world);
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse(Scene), world.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Empty(load.Notes);
        ulong gate = Assert.Single(load.Entities);
        Assert.Equal("Mind the gap", world.TextOf(Sign(world, gate).Caption));
        Assert.Equal(["0: NaN", "0: Infinity", "0: -Infinity"], Lines(world, gate));
        TestSign sign = default;
        world.ReadComponent(gate, world.Component<TestSign>().Id, MemoryMarshal.AsBytes(new Span<TestSign>(ref sign)));
        Assert.Equal("Exit", sign.Label.ToString());
        Assert.Equal("\"Hidden\"", world.ChoicesIn(gate, world.ComponentByName("Visibility")!.Value)[string.Empty]);

        // A game's build writes the image from the file as it is, plain strings and all.
        World writing = Ready();
        TestSign.Register(writing);
        using var bytes = new MemoryStream();
        Assert.Empty(SceneImage.Write(writing, SceneJson.Parse(Scene), _shelf, bytes).Notes);
        World built = Ready();
        TestSign.Register(built);
        SceneLoad image = SceneFile.Apply(built, SceneImage.Read(bytes.ToArray()), built.CreateScene(), AssetDatabase.Empty);
        Assert.Empty(image.Notes);
        ulong fromImage = Assert.Single(image.Entities);
        Assert.Equal("Mind the gap", built.TextOf(Sign(built, fromImage).Caption));
        Assert.Equal(["0: NaN", "0: Infinity", "0: -Infinity"], Lines(built, fromImage));
        built.ReadComponent(fromImage, built.Component<TestSign>().Id, MemoryMarshal.AsBytes(new Span<TestSign>(ref sign)));
        Assert.Equal("Exit", sign.Label.ToString());

        string json = SceneJson.ToJson(Captured(world, load.Scene));
        Assert.Contains("\"visibility\": \"Hidden\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Caption\": \"Mind the gap\"", json, StringComparison.Ordinal);
        Assert.Contains("\"[1].Said\": \"Infinity\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Label\": \"Exit\"", json, StringComparison.Ordinal);
    }

    /// <summary>
    /// A text field renamed takes the string a scene written before gives it under the name it had,
    /// in its component named as it is now and as it was.
    /// </summary>
    [Theory]
    [InlineData("TestRenamedNotice")]
    [InlineData("TestWordsNotice")]
    public void ARenamedTextFieldIsFoundByTheNameItHad(string component)
    {
        string scene = $$"""
            { "abyssScene": 1, "entities": [ { "id": 1, "name": "Sign", "components": { "{{component}}": { "Words": "Hello" } } } ] }
            """;

        World world = Ready();
        TestRenamedNotice.Register(world);
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse(scene), world.CreateScene(), AssetDatabase.Empty, _shelf);
        Assert.Empty(load.Notes);
        TestRenamedNotice notice = default;
        world.ReadComponent(Assert.Single(load.Entities), world.Component<TestRenamedNotice>().Id, MemoryMarshal.AsBytes(new Span<TestRenamedNotice>(ref notice)));
        Assert.Equal("Hello", world.TextOf(notice.Said));
    }

    /// <summary>
    /// A component no code declares keeps a text the scene gives it as a text, and writes it again as
    /// its string; declared again, a shared text's and a fixed text's fields each take it.
    /// </summary>
    [Fact]
    public void AComponentNoCodeDeclaresKeepsItsTexts()
    {
        const string Scene = """
            { "abyssScene": 1, "entities": [ { "id": 1, "name": "Gate", "components": {
                "TestNotice": { "Size": 2, "Caption": "Mind the gap" },
                "TestSign": { "Label": "Exit", "Count": 3 } } } ] }
            """;

        World world = World.Create();
        _worlds.Add(world);
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse(Scene), world.CreateScene(), AssetDatabase.Empty, _shelf);
        ulong gate = Assert.Single(load.Entities);
        (ComponentId notice, ComponentId label) = (world.MissingNamed("TestNotice")!.Value, world.MissingNamed("TestSign")!.Value);
        Sweep(world);

        string json = SceneJson.ToJson(Captured(world, load.Scene));
        Assert.Contains("\"Caption\": \"Mind the gap\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Label\": \"Exit\"", json, StringComparison.Ordinal);

        world.MoveComponent(notice, TestNotice.Register(world).Id);
        world.MoveComponent(label, TestSign.Register(world).Id);
        Assert.Equal(("Mind the gap", 2f), (world.TextOf(Sign(world, gate).Caption), Sign(world, gate).Size));
        TestSign sign = default;
        world.ReadComponent(gate, world.Component<TestSign>().Id, MemoryMarshal.AsBytes(new Span<TestSign>(ref sign)));
        Assert.Equal(("Exit", 3), (sign.Label.ToString(), sign.Count));
    }

    private SceneDocument Captured(World world, SceneId scene) =>
        SceneFile.Capture(world, SceneFile.EntitiesIn(world, scene), AssetDatabase.Empty, _shelf).Document;
}
