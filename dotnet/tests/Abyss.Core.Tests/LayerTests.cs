using System.Text;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A project's 32 layers: named in <c>settings/layers.json</c>, Default fixed, two never called the
/// same, each called in code as the build writes it; an entity put on one and a camera's mask of them,
/// as a scene keeps them; a mask made of them; and a game playing with the names its pack or its
/// folders hold.
/// </summary>
public sealed class LayerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-layers-{Guid.NewGuid():N}");

    public void Dispose()
    {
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
    /// Default is layer 0 and stays it; the others are named as they are typed, trimmed, unnamed when
    /// emptied, never two the same whatever their case, and are written and read back, Default left
    /// out of the file.
    /// </summary>
    [Fact]
    public void LayersAreNamedWrittenAndReadBack()
    {
        var layers = new LayerSettings();
        Assert.Equal("Default", layers.NameOf(0));
        Assert.Null(layers.NameOf(8));
        Assert.Equal([(0, "Default")], layers.Named());

        Assert.True(layers.Rename(8, "  Player "));
        Assert.False(layers.Rename(8, "Player"));
        Assert.True(layers.Rename(9, "Enemy"));
        Assert.Equal(8, layers.IndexOf("player"));
        Assert.Equal(-1, layers.IndexOf("Nobody"));
        Assert.Contains("Layer 8 is called Player", layers.WhyNot(10, "PLAYER"), StringComparison.Ordinal);
        Assert.Contains("Default", layers.WhyNot(0, "Ground"), StringComparison.Ordinal);
        Assert.NotNull(layers.WhyNot(10, "!!"));
        Assert.NotNull(layers.WhyNot(10, new string('a', LayerSettings.LongestName + 1)));
        Assert.Throws<ArgumentException>(() => layers.Rename(10, "Enemy"));
        Assert.Throws<ArgumentOutOfRangeException>(() => layers.NameOf(32));

        string json = layers.ToJson();
        Assert.DoesNotContain("Default", json, StringComparison.Ordinal);
        LayerSettings read = LayerSettings.Parse(json);
        Assert.Equal(layers.Named(), read.Named());

        Assert.True(read.Rename(9, string.Empty));
        Assert.Null(read.NameOf(9));

        string home = Path.Combine(_root, "game");
        Assert.Equal([(0, "Default")], LayerSettings.Read(home).Named());
        layers.Write(home);
        Assert.Equal("Player", LayerSettings.Read(home).NameOf(8));

        Assert.Throws<FormatException>(() => LayerSettings.Parse("""{"abyssLayers": 2}"""));
        Assert.Throws<FormatException>(() => LayerSettings.Parse("""{"layers": []}"""));
        Assert.Contains("names layer 0, and a project names layers 1 to 31", Assert.Throws<FormatException>(() => LayerSettings.Parse("""{"abyssLayers": 1, "layers": [{"layer": 0, "name": "Ground"}]}""")).Message, StringComparison.Ordinal);
        Assert.Throws<FormatException>(() => LayerSettings.Parse("""{"abyssLayers": 1, "layers": [{"layer": 32, "name": "Ground"}]}"""));
        Assert.Throws<FormatException>(() => LayerSettings.Parse("""{"abyssLayers": 1, "layers": [{"layer": 3, "name": "A"}, {"layer": 4, "name": "a"}]}"""));
    }

    /// <summary>What the game's code calls each: one word, each part a capital, a number after one a name before it took.</summary>
    [Fact]
    public void EachLayerIsCalledInCodeAsAWord()
    {
        var layers = new LayerSettings();
        layers.Rename(3, "player bullets");
        layers.Rename(4, "Player-Bullets!");
        layers.Rename(5, "2D Things");

        Assert.Equal([(0, "Default"), (3, "PlayerBullets"), (4, "PlayerBullets2"), (5, "_2DThings")], layers.CodeNames());
    }

    /// <summary>A mask is made of the layers' numbers, and says which it has.</summary>
    [Fact]
    public void AMaskIsMadeOfTheLayersNumbers()
    {
        LayerMask mask = LayerMask.Of(0, 8);
        Assert.Equal(0x101u, mask.Bits);
        Assert.True(mask.Contains(8) && !mask.Contains(9));
        Assert.Equal(LayerMask.Of(0, 8, 9), mask.With(9));
        Assert.Equal(LayerMask.Of(8), mask.Without(0));
        Assert.Equal(LayerMask.Of(0, 8, 31), mask | LayerMask.Of(31));
        Assert.Equal(LayerMask.Of(8), mask & LayerMask.Of(8, 9));
        Assert.Equal(LayerMask.Everything, ~LayerMask.Nothing);
        Assert.Throws<ArgumentOutOfRangeException>(() => LayerMask.Of(32));
        Assert.Throws<ArgumentOutOfRangeException>(() => mask.Contains(-1));
    }

    /// <summary>
    /// An entity is on Default until it is put on another; a camera draws every layer until its mask
    /// says otherwise; the world knows the layers by the names it was last told.
    /// </summary>
    [Fact]
    public void AnEntityIsPutOnALayerAndACameraDrawsItsMask()
    {
        using World world = World.Create();
        ulong entity = Spawned(world);
        Assert.Equal(LayerSettings.Default, world.LayerOf(entity));
        Assert.Equal(LayerMask.Everything, world.CullingMaskOf(entity));
        Assert.True(world.SetLayer(entity, 8));
        Assert.False(world.SetLayer(entity, 8));
        Assert.Equal(8, world.LayerOf(entity));
        Assert.True(world.SetLayer(entity, LayerSettings.Default));
        Assert.DoesNotContain(world.ComponentByName("EntityLayer")!.Value, world.ComponentsOf(entity));
        Assert.True(world.SetLayer(entity, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.SetLayer(entity, 32));

        ulong camera = Spawned(world);
        Assert.True(world.AddComponent(camera, world.ComponentByName("Camera3d")!.Value));
        Assert.Equal(LayerMask.Everything, world.CullingMaskOf(camera));
        Assert.True(world.SetCullingMask(camera, LayerMask.Of(0, 8)));
        Assert.Equal(LayerMask.Of(0, 8), world.CullingMaskOf(camera));

        var layers = new LayerSettings();
        layers.Rename(8, "Player");
        world.UseLayers(layers);
        layers.Rename(9, "Later");
        Assert.Equal(("Player", (string?)null), (world.Layers.NameOf(8), world.Layers.NameOf(9)));
    }

    /// <summary>
    /// A scene keeps an entity's layer and a camera's mask where they are not Default and Everything,
    /// and never Bevy's render layers, which the engine works out from them; a load gives them back.
    /// </summary>
    [Fact]
    public void ASceneKeepsLayersAndMasksButNotRenderLayers()
    {
        string json;
        using (World source = World.Create())
        {
            ulong placed = Spawned(source);
            ulong plain = Spawned(source);
            ulong camera = Spawned(source);
            source.AddComponent(camera, source.ComponentByName("Camera3d")!.Value);
            ulong seeing = Spawned(source);
            source.AddComponent(seeing, source.ComponentByName("Camera3d")!.Value);
            source.SetLayer(placed, 8);
            source.SetCullingMask(camera, LayerMask.Of(8));
            source.RunBevyFrame();

            json = SceneJson.ToJson(SceneFile.Capture(source, [placed, plain, camera, seeing]).Document);
        }

        Assert.Contains("\"EntityLayer\"", json, StringComparison.Ordinal);
        Assert.Contains("\"CullingMask\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("RenderLayers", json, StringComparison.Ordinal);
        Assert.Equal(1, json.Split("\"EntityLayer\"").Length - 1);
        Assert.Equal(1, json.Split("\"CullingMask\"").Length - 1);

        using World target = World.Create();
        ulong[] back = [.. SceneFile.Apply(target, SceneJson.Parse(json)).Entities];
        Assert.Equal([8, 0, 0, 0], back.Select(target.LayerOf));
        Assert.Equal((LayerMask.Of(8), LayerMask.Everything), (target.CullingMaskOf(back[2]), target.CullingMaskOf(back[3])));
    }

    /// <summary>
    /// A game plays with the layer names its pack or its folders hold; one with none has Default alone,
    /// and one that cannot be read has Default alone and says why as it starts.
    /// </summary>
    [Fact]
    public void AGamePlaysWithTheLayersItsPackOrItsFoldersHold()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);
        Assert.Null(Player.Plan(home, []).Layers.NameOf(8));

        var named = new LayerSettings();
        named.Rename(8, "Player");
        named.Write(home);
        PlayerStart folders = Player.Plan(home, []);
        Assert.Equal(("Player", (string?)null), (folders.Layers.NameOf(8), folders.LayersProblem));

        string beside = Path.Combine(home, Pack.Main);
        var packed = new LayerSettings();
        packed.Rename(9, "Enemy");
        Packed(beside, packed.ToJson());
        Assert.Equal("Enemy", Player.Plan(home, []).Layers.NameOf(9));

        string broken = Path.Combine(_root, "broken.abypack");
        Packed(broken, """{"abyssLayers": 9}""");
        PlayerStart refused = Player.Plan(home, ["--pack", broken]);
        Assert.Contains("version 9", refused.LayersProblem, StringComparison.Ordinal);

        File.Delete(beside);
        File.WriteAllText(LayerSettings.FileIn(home), "not json");
        PlayerStart unread = Player.Plan(home, []);
        Assert.NotNull(unread.LayersProblem);

        using World world = World.Create();
        LogReader reader = LogReader.FromNow();
        Player.UseLayers(world, folders);
        Assert.Equal("Player", world.Layers.NameOf(8));
        Player.UseLayers(world, unread);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("settings/layers.json could not be read", StringComparison.Ordinal));
        Assert.Null(world.Layers.NameOf(8));
    }

    private static ulong Spawned(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static void Packed(string path, string layers)
    {
        using PackWriter writer = PackWriter.Create(path, AssetGuid.Parse("00112233445566778899aabbccddeeff"));
        writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(new BuildSettings().ToJson()));
        writer.Add(AssetGuid.None, 8, PackEntryKind.Settings, LayerSettings.PathName, Encoding.UTF8.GetBytes(layers));
        writer.Finish();
    }
}
