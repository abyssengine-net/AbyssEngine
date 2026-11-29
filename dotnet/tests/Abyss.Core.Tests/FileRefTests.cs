using System.Runtime.InteropServices;
using System.Text;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>A component naming a file of a package's own kind, as a navmesh's surface names its bake.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct BakedHolder
{
    [FileKind(".baked")]
    public FileRef Baked;
}

/// <summary>
/// A file of a package's own kind a component names (<see cref="FileRef"/>): hinted as one with the
/// ending its slot takes; read as it is from a game's folders and from its pack; and written by a scene
/// by its path and identity, and read back.
/// </summary>
public sealed class FileRefTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-file-refs-{Guid.NewGuid():N}");

    public FileRefTests() => Directory.CreateDirectory(Path.Combine(_root, "assets"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>The generator describes the field as a reference to a file, with the ending its slot takes.</summary>
    [Fact]
    public void AFileReferenceIsHintedWithItsEnding()
    {
        using World world = World.Create();
        ComponentType<BakedHolder> holder = BakedHolder.Register(world);
        FieldHint hint = Assert.Single(world.HintsOf(holder.Id), each => each.Field == "Baked");
        Assert.Equal((FieldAsset.File, ".baked"), (hint.Asset, hint.FileKind));
    }

    /// <summary>
    /// A game reads the file from its folders, again each time; a reference to nothing, or to nothing
    /// it has, is refused, which TryReadFile says.
    /// </summary>
    [Fact]
    public void AGameReadsOneFromItsFolders()
    {
        string assets = Path.Combine(_root, "assets");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        string file = Path.Combine(assets, "scenes", "Level", "Ground.baked");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, [1, 2, 3]);
        AssetDatabase database = AssetDatabase.Open(assets);
        world.SceneLoader.Database = database;
        var ground = new FileRef(database.IdOf("scenes/Level/Ground.baked"));

        Assert.Equal([1, 2, 3], world.ReadFile(ground));
        File.WriteAllBytes(file, [4, 5]);
        Assert.Equal([4, 5], world.ReadFile(ground));

        Assert.Throws<KeyNotFoundException>(() => world.ReadFile(FileRef.None));
        Assert.False(world.TryReadFile(new FileRef(AssetGuid.Parse("ffeeddccbbaa99887766554433221100")), out byte[] none));
        Assert.Empty(none);
    }

    /// <summary>A game playing from its pack reads the file's packed bytes, found by its identity through the pack's catalog.</summary>
    [Fact]
    public void AGameReadsOneFromItsPack()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        var id = AssetGuid.Parse("0123456789abcdef0123456789abcdef");

        string pack = Path.Combine(_root, "game.abypack");
        using (PackWriter writer = PackWriter.Create(pack, AssetGuid.Parse("00112233445566778899aabbccddeeff")))
        {
            writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(new BuildSettings().ToJson()));
            writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, "catalog", Encoding.UTF8.GetBytes($$"""{"abyssCatalog": 1, "assets": [{"path": "scenes/Level/Ground.baked", "id": "{{id:N}}"}]}"""));
            writer.Add(id, 0, PackEntryKind.File, "scenes/Level/Ground.baked", [9, 8, 7, 6]);
            writer.Finish();
        }

        world.MountPack(pack);
        Assert.Equal([9, 8, 7, 6], world.ReadFile(new FileRef(id)));
    }

    /// <summary>A scene writes the file a component names by its path and identity, and reads it back.</summary>
    [Fact]
    public void ASceneNamesAFileByItsPathAndIdentity()
    {
        string assets = Path.Combine(_root, "assets");
        File.WriteAllBytes(Path.Combine(assets, "Ground.baked"), [1]);
        AssetDatabase database = AssetDatabase.Open(assets);
        AssetGuid ground = database.IdOf("Ground.baked");

        string json;
        using (World source = World.Create())
        {
            source.SceneLoader.Database = database;
            ComponentType<BakedHolder> holder = BakedHolder.Register(source);
            CommandBuffer commands = source.CreateCommandBuffer();
            SpawnBatch batch = commands.Spawn(source.CreateArchetype(source.Transform().Id, holder.Id), 1);
            batch.GetSpan<Transform>(0)[0] = Transform.Identity;
            batch.GetSpan<BakedHolder>(1)[0] = new BakedHolder { Baked = new FileRef(ground) };
            ulong entity = batch.Entities[0];
            source.Apply(commands);
            json = SceneJson.ToJson(SceneFile.Capture(source, [entity], database).Document);
        }

        Assert.Matches("\"Baked\":\\s*\\{\\s*\"file\":\\s*\"Ground.baked\",\\s*\"guid\":\\s*\"" + ground.ToString() + "\"", json);

        using World target = World.Create();
        target.SceneLoader.Database = database;
        ComponentType<BakedHolder> arrived = BakedHolder.Register(target);
        ulong back = Assert.Single(SceneFile.Apply(target, SceneJson.Parse(json)).Entities);
        Span<byte> held = stackalloc byte[16];
        target.ReadComponent(back, arrived.Id, held);
        Assert.Equal(ground, MemoryMarshal.Read<FileRef>(held).Id);
    }
}
