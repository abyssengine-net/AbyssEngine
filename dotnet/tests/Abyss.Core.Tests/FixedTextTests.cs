using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>A component holding text in itself, as a game's code would declare one.</summary>
[AbyssComponent]
public partial struct TestSign
{
    public FixedText32 Label = "Danger";
    public int Count;
}

/// <summary>Settings holding text and a reference to an asset, as a game's code would declare them.</summary>
[ProjectSettings("Test Texts")]
public partial struct TestTexts
{
    public FixedText64 Greeting = "Hello";
    public PrefabRef Spawned;
}

/// <summary>
/// Text a struct holds in itself: as much UTF-8 as it has room for and zeros after, refused when it
/// takes more; described as its room's bytes hinted as text; and written as its text by a scene and a
/// settings file, read back, a shorter text the rest of its room zero.
/// </summary>
public sealed class FixedTextTests
{
    /// <summary>A fixed text holds what fits, counted in UTF-8, compares by its text, and refuses what does not fit or holds a zero.</summary>
    [Fact]
    public void AFixedTextHoldsWhatFitsInUtf8()
    {
        FixedText32 sword = "Sword";
        Assert.Equal(("Sword", 5, false), (sword.ToString(), sword.Length, sword.IsEmpty));
        Assert.Equal("Sword", (string)sword);
        Assert.Equal(new FixedText32("Sword"), sword);
        Assert.NotEqual(new FixedText32("Swords"), sword);
        Assert.True(default(FixedText32).IsEmpty);
        Assert.Equal(string.Empty, default(FixedText64).ToString());

        string thirtyTwo = new('x', 32);
        Assert.Equal(32, new FixedText32(thirtyTwo).Length);
        Assert.Throws<ArgumentException>(() => new FixedText32(thirtyTwo + "x"));
        Assert.Throws<ArgumentException>(() => new FixedText32(new string('ж', 17)));
        Assert.Equal(32, new FixedText32(new string('ж', 16)).Length);
        Assert.Throws<ArgumentException>(() => new FixedText64("a\0b"));
        Assert.Equal(256, FixedText256.Capacity);
    }

    /// <summary>
    /// Described as its room's bytes hinted as text; a scene writes the text it holds, and leaves out
    /// what it starts as; a load gives it back, a shorter text the rest of its room zero.
    /// </summary>
    [Fact]
    public void ASceneWritesTheTextAComponentHolds()
    {
        string json;
        using (World source = World.Create())
        {
            ComponentType<TestSign> sign = TestSign.Register(source);
            Assert.Equal((FieldKind.U8, 32), (source.LayoutOf(sign.Id)!["Label"].Kind, source.LayoutOf(sign.Id)!["Label"].Count));
            Assert.True(source.HintsOf(sign.Id).Single(hint => hint.Field == "Label").Text);

            CommandBuffer commands = source.CreateCommandBuffer();
            SpawnBatch batch = commands.Spawn(source.CreateArchetype(source.Transform().Id, sign.Id), 2);
            batch.GetSpan<Transform>(0)[0] = Transform.Identity;
            batch.GetSpan<Transform>(0)[1] = Transform.Identity;
            batch.GetSpan<TestSign>(1)[0] = new TestSign { Label = "Exit", Count = 1 };
            batch.GetSpan<TestSign>(1)[1] = new TestSign();
            ulong[] made = [.. batch.Entities];
            source.Apply(commands);

            json = SceneJson.ToJson(SceneFile.Capture(source, made).Document);
        }

        Assert.Matches("\"Label\":\\s*\"Exit\"", json);
        Assert.Single(json.Split("\"Label\"")[1..]);

        using World target = World.Create();
        ComponentType<TestSign> arrived = TestSign.Register(target);
        ulong[] back = [.. SceneFile.Apply(target, SceneJson.Parse(json)).Entities];
        TestSign exit = Read(target, back[0], arrived.Id);
        Assert.Equal(("Exit", 1, 4), (exit.Label.ToString(), exit.Count, exit.Label.Length));
        Assert.Equal("Danger", Read(target, back[1], arrived.Id).Label.ToString());
    }

    /// <summary>A settings file writes the text and the asset settings name, and reads them back; text too long for its room is said, and what it starts as kept.</summary>
    [Fact]
    public void ASettingsFileWritesTextAndReferences()
    {
        using World world = World.Create();
        TestTexts.Register(world);
        SettingsType type = world.SettingsTypes().Single(each => each.File == "test-texts");
        var prefab = AssetGuid.Parse("00112233445566778899aabbccddeeff");

        ref TestTexts now = ref world.Settings<TestTexts>();
        now.Greeting = "Привет";
        now.Spawned = new PrefabRef(prefab);
        string json = ProjectSettingsFile.Write(type, world.SettingsBytes("test-texts"), id => id == prefab ? "prefabs/enemy.prefab" : null);
        Assert.Contains("\"Greeting\": \"\\u041F", json, StringComparison.Ordinal);
        Assert.Contains("\"guid\": \"00112233445566778899aabbccddeeff\"", json, StringComparison.Ordinal);
        Assert.Contains("\"path\": \"prefabs/enemy.prefab\"", json, StringComparison.Ordinal);

        world.UseSettings("test-texts", null);
        Assert.Equal("Hello", world.Settings<TestTexts>().Greeting.ToString());
        Assert.Empty(world.UseSettings("test-texts", json));
        Assert.Equal(("Привет", prefab), (world.Settings<TestTexts>().Greeting.ToString(), world.Settings<TestTexts>().Spawned.Id));

        // Found by its path where its identity is not known; nothing named; text too long, or not text.
        var other = AssetGuid.Parse("ffeeddccbbaa99887766554433221100");
        (byte[] bytes, IReadOnlyList<string> problems) = ProjectSettingsFile.Read(
            type,
            """{"abyssSettings": 1, "fields": {"Spawned": {"path": "prefabs/boss.prefab"}}}""",
            path => path == "prefabs/boss.prefab" ? other : AssetGuid.None);
        Assert.Empty(problems);
        Assert.Equal(other, System.Runtime.InteropServices.MemoryMarshal.Read<TestTexts>(bytes).Spawned.Id);
        Assert.True(System.Runtime.InteropServices.MemoryMarshal.Read<TestTexts>(ProjectSettingsFile.Read(type, """{"abyssSettings": 1, "fields": {"Spawned": null}}""").Bytes).Spawned.IsNone);

        IReadOnlyList<string> said = world.UseSettings("test-texts", "{\"abyssSettings\": 1, \"fields\": {\"Greeting\": \"" + new string('x', 65) + "\"}}");
        Assert.Contains("Greeting cannot hold what it says", Assert.Single(said), StringComparison.Ordinal);
        Assert.Equal("Hello", world.Settings<TestTexts>().Greeting.ToString());
        Assert.Contains("Greeting is not text", Assert.Single(world.UseSettings("test-texts", """{"abyssSettings": 1, "fields": {"Greeting": 4}}""")), StringComparison.Ordinal);
    }

    private static TestSign Read(World world, ulong entity, ComponentId component)
    {
        Span<byte> bytes = stackalloc byte[System.Runtime.CompilerServices.Unsafe.SizeOf<TestSign>()];
        world.ReadComponent(entity, component, bytes);
        return System.Runtime.InteropServices.MemoryMarshal.Read<TestSign>(bytes);
    }
}
