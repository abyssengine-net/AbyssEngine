using System.Text;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>A kind of data asset, as a game's code would declare one.</summary>
[DataAsset("Test Item", Menu = "Tests/Items")]
public partial struct TestItem
{
    public FixedText32 Name = "Stick";

    [FormerlySerializedAs("Cost")]
    public int Price = 10;

    public PrefabRef Model;

    public AssetRef<TestItem> Upgrade;
}

/// <summary>Another kind, at Create itself.</summary>
[DataAsset("Test Loot")]
public partial struct TestLoot
{
    public float Chance = 0.5f;
}

/// <summary>A component naming a data asset, as a game's would.</summary>
[AbyssComponent]
public partial struct TestHolder
{
    public AssetRef<TestItem> Held;
}

/// <summary>
/// Data assets declared in code: a kind registered as a component nothing carries and listed for
/// Create; its file written and read, tolerating what changed; packed as its bytes and the table they
/// were written by, read back by name where the struct changed since; read by a game on first ask from
/// its folders or its pack, and again once forgotten; and named by a scene.
/// </summary>
public sealed class DataAssetTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-data-assets-{Guid.NewGuid():N}");

    public DataAssetTests() => Directory.CreateDirectory(Path.Combine(_root, "assets"));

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

    /// <summary>A kind is listed by where Create offers it, described as a component is, carried by nothing and written by no curve; the same struct again is the registration it had.</summary>
    [Fact]
    public void AKindIsListedForCreateAndCarriedByNothing()
    {
        using World world = World.Create();
        ComponentType<TestItem> item = TestItem.Register(world);
        TestLoot.Register(world);

        Assert.Equal(["Test Loot", "Tests/Items/Test Item"], world.DataAssetTypes().Select(kind => kind.MenuPath));
        DataAssetType described = world.DataAssetTypes()[1];
        Assert.Equal(("Test Item", "Tests/Items", "Abyss.Core.Tests.TestItem"), (described.Title, described.Menu, described.Name));
        Assert.Equal(["Name", "Price", "Model", "Upgrade"], described.Fields.Select(field => field.Name));
        FieldHint upgrade = described.Hints.Single(hint => hint.Field == "Upgrade");
        Assert.Equal((FieldAsset.Data, "Abyss.Core.Tests.TestItem"), (upgrade.Asset, upgrade.DataType));
        Assert.True(described.Hints.Single(hint => hint.Field == "Name").Text);

        Assert.Equal(item.Id, TestItem.Register(world).Id);
        Assert.DoesNotContain(world.AddableComponents(), component => component.Name == described.Name);
        Assert.DoesNotContain(world.CurveFields(), field => field.StartsWith(described.Name, StringComparison.Ordinal));

        int version = world.DataAssetsVersion;
        world.ForgetTypesFrom(typeof(TestItem).Assembly);
        Assert.Empty(world.DataAssetTypes());
        Assert.NotEqual(version, world.DataAssetsVersion);
    }

    /// <summary>
    /// A new one's file is what one starts as, read back as it was; a field renamed is found by its
    /// old name and a reference by its path; a file of another kind, too new, or no JSON is said.
    /// </summary>
    [Fact]
    public void AFileIsWrittenAndReadToleratingWhatChanged()
    {
        using World world = World.Create();
        TestItem.Register(world);
        DataAssetType kind = world.DataAssetTypes().Single(each => each.Title == "Test Item");

        string made = DataAssetFile.New(kind);
        Assert.Equal("Abyss.Core.Tests.TestItem", DataAssetFile.TypeOf(made));
        Assert.Equal(kind.Start, DataAssetFile.Read(kind, made, "x.asset").Bytes);
        Assert.Empty(DataAssetFile.Read(kind, made, "x.asset").Problems);

        var prefab = AssetGuid.Parse("00112233445566778899aabbccddeeff");
        (byte[] bytes, IReadOnlyList<string> problems) = DataAssetFile.Read(
            kind,
            """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestItem", "fields": {"Name": "Sword", "Cost": 99, "Model": {"path": "prefabs/sword.prefab"}}}""",
            "sword.asset",
            path => path == "prefabs/sword.prefab" ? prefab : AssetGuid.None);
        Assert.Empty(problems);
        TestItem sword = System.Runtime.InteropServices.MemoryMarshal.Read<TestItem>(bytes);
        Assert.Equal(("Sword", 99, prefab), (sword.Name.ToString(), sword.Price, sword.Model.Id));

        string written = DataAssetFile.Write(kind, bytes, id => id == prefab ? "prefabs/sword.prefab" : null);
        Assert.Contains("\"path\": \"prefabs/sword.prefab\"", written, StringComparison.Ordinal);
        Assert.Equal(bytes, DataAssetFile.Read(kind, written, "sword.asset").Bytes);

        Assert.Contains("not a Abyss.Core.Tests.TestItem", Assert.Single(DataAssetFile.Read(kind, """{"abyssAsset": 1, "type": "Other", "fields": {}}""", "a.asset").Problems), StringComparison.Ordinal);
        Assert.Contains("version 4", Assert.Single(DataAssetFile.Read(kind, """{"abyssAsset": 4}""", "a.asset").Problems), StringComparison.Ordinal);
        Assert.Contains("is not JSON", Assert.Single(DataAssetFile.Read(kind, "{", "a.asset").Problems), StringComparison.Ordinal);
        Assert.Null(DataAssetFile.TypeOf("not json"));
        Assert.True(DataAssetFile.Is("a/b.ASSET") && !DataAssetFile.Is("a.assets"));
    }

    /// <summary>
    /// Packed as its bytes and the table they were written by, it reads back as it was; read by a
    /// struct laid out otherwise since, each field it still has is found by name, a renamed one by its
    /// old name, and a new one is what it starts as; a pack of another kind or none is refused.
    /// </summary>
    [Fact]
    public void ThePackedFormMapsFieldsByNameWhereTheStructChanged()
    {
        using World world = World.Create();
        TestItem.Register(world);
        DataAssetType kind = world.DataAssetTypes().Single(each => each.Title == "Test Item");
        byte[] bytes = DataAssetFile.Read(kind, """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestItem", "fields": {"Name": "Bow", "Price": 30}}""", "bow.asset").Bytes;

        byte[] packed = DataAssetBinary.Write(kind, bytes);
        Assert.Equal(bytes, DataAssetBinary.Read(kind, packed).Bytes);

        // The struct as it was before: Price called Cost and first, a field since taken away.
        var older = new DataAssetType("Test Item", "Tests/Items", kind.Name,
            [new ComponentField(default, "Cost", 0, FieldKind.I32, 1), new ComponentField(default, "Gone", 4, FieldKind.F32, 1)],
            [],
            new byte[8]);
        byte[] old = new byte[8];
        BitConverter.TryWriteBytes(old.AsSpan(0, 4), 77);
        (byte[]? mapped, string? problem) = DataAssetBinary.Read(kind, DataAssetBinary.Write(older, old));
        Assert.Null(problem);
        TestItem read = System.Runtime.InteropServices.MemoryMarshal.Read<TestItem>(mapped);
        Assert.Equal(("Stick", 77), (read.Name.ToString(), read.Price));

        var other = kind with { Name = "Other" };
        Assert.Contains("not a Abyss.Core.Tests.TestItem", DataAssetBinary.Read(kind, DataAssetBinary.Write(other, bytes)).Problem, StringComparison.Ordinal);
        Assert.NotNull(DataAssetBinary.Read(kind, [1, 2, 3]).Problem);
    }

    /// <summary>
    /// A game reads one on first ask, from its folders, and keeps it until it is forgotten; a
    /// reference to nothing, to nothing it has, or to another kind is refused, which TryData says.
    /// </summary>
    [Fact]
    public void AGameReadsOneFromItsFoldersOnFirstAsk()
    {
        string assets = Path.Combine(_root, "assets");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        TestItem.Register(world);
        TestLoot.Register(world);
        DataAssetType kind = world.DataAssetTypes().Single(each => each.Title == "Test Item");
        string file = Path.Combine(assets, "items", "axe.asset");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestItem", "fields": {"Name": "Axe", "Price": 40}}""");
        AssetDatabase database = AssetDatabase.Open(assets);
        world.SceneLoader.Database = database;
        var axe = new AssetRef<TestItem>(database.IdOf("items/axe.asset"));

        Assert.Equal(("Axe", 40), (world.Data(axe).Name.ToString(), world.Data(axe).Price));
        Assert.Equal(40, new AssetAccess(world).Data(axe).Price);

        File.WriteAllText(file, """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestItem", "fields": {"Price": 41}}""");
        Assert.Equal(40, world.Data(axe).Price);
        world.ForgetData(axe.Id);
        Assert.Equal(("Stick", 41), (world.Data(axe).Name.ToString(), world.Data(axe).Price));

        Assert.Throws<KeyNotFoundException>(() => world.Data(AssetRef<TestItem>.None));
        Assert.Throws<KeyNotFoundException>(() => world.Data(new AssetRef<TestItem>(AssetGuid.Parse("ffeeddccbbaa99887766554433221100"))));
        Assert.Throws<InvalidOperationException>(() => world.Data(new AssetRef<TestLoot>(axe.Id)));
        Assert.False(world.TryData(new AssetRef<TestLoot>(axe.Id), out TestLoot loot));
        Assert.Equal(default, loot);
        Assert.True(world.TryData(axe, out TestItem held) && held.Price == 41);
        Assert.Throws<InvalidOperationException>(() => world.Data(new AssetRef<TestHolder>(axe.Id)));
        Assert.NotNull(kind);
    }

    /// <summary>
    /// A key reads one as a reference does: by its file's identity, wherever the file is, or by its
    /// address alone; one made again from an identity reads it too, and one of another kind refuses.
    /// </summary>
    [Fact]
    public void AKeyReadsOneByItsIdentityOrItsAddress()
    {
        string assets = Path.Combine(_root, "assets");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        TestItem.Register(world);
        TestLoot.Register(world);
        File.WriteAllText(Path.Combine(assets, "axe.asset"), """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestItem", "fields": {"Name": "Axe", "Price": 40}}""");
        AssetDatabase database = AssetDatabase.Open(assets);
        Assert.True(database.SetAddress("axe.asset", new AssetAddress("items/axe")));
        world.SceneLoader.Database = database;
        AssetGuid id = database.IdOf("axe.asset");

        Assert.Equal(40, world.Data(new DataAddress<TestItem>("items/axe", id.ToString())).Price);
        Assert.Equal(40, world.Data(new DataAddress<TestItem>("items/axe")).Price);
        Assert.Equal("Axe", new AssetAccess(world).Data(DataAddress<TestItem>.FromId(id)).Name.ToString());
        Assert.Throws<InvalidOperationException>(() => world.Data(new DataAddress<TestLoot>("items/axe", id.ToString())));
        Assert.False(world.TryData(new DataAddress<TestItem>("items/gone"), out TestItem gone));
        Assert.Equal(default, gone);
        Assert.True(world.TryData(new DataAddress<TestItem>("items/axe"), out TestItem held) && held.Price == 40);
    }

    /// <summary>
    /// A data asset an importer made of a file has an identity of its own, made of its file's and its
    /// label, which the project's files name it by and find it by while the sidecar says it was made;
    /// any other piece of the file is named by the file's. The editor's copy of it is what a reference,
    /// a key of it, and the file's own key for the first, read.
    /// </summary>
    [Fact]
    public void ADataAssetAnImporterMadeHasAnIdentityOfItsOwn()
    {
        string assets = Path.Combine(_root, "assets");
        File.WriteAllText(Path.Combine(assets, "shop.items"), "Axe 40\n");
        AssetDatabase database = AssetDatabase.Open(assets);
        AssetGuid file = database.IdOf("shop.items");
        AssetGuid axe = AssetGuid.OfPart(file, "Axe");
        Assert.Equal(axe, AssetGuid.OfPart(file, "Axe"));
        Assert.NotEqual(axe, AssetGuid.OfPart(file, "Bow"));
        Assert.Equal(file, database.IdOf("shop.items#Axe"));
        Assert.Null(database.PathOf(axe));

        Assert.True(database.SetMade("shop.items", [new MadeAsset("Axe", ImportedKind.Data) { DataType = "Abyss.Core.Tests.TestItem" }, new MadeAsset("Icon", ImportedKind.Image)]));
        Assert.Equal(axe, database.IdOf("shop.items#Axe"));
        Assert.Equal(file, database.IdOf("shop.items#Icon"));
        Assert.Equal("shop.items#Axe", database.PathOf(axe));
        Assert.Equal("Abyss.Core.Tests.TestItem", AssetDatabase.Open(assets).MadeOf("shop.items")[0].DataType);
        Assert.Equal("shop.items#Axe", AssetDatabase.Open(assets).PathOf(axe));

        Assert.True(database.SetMade("shop.items", [new MadeAsset("Bow", ImportedKind.Data) { DataType = "Abyss.Core.Tests.TestItem" }]));
        Assert.Null(database.PathOf(axe));
        Assert.Equal("shop.items#Bow", database.PathOf(AssetGuid.OfPart(file, "Bow")));

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        TestItem.Register(world);
        world.SceneLoader.Database = database;
        string kept = Path.Combine(_root, "Bow.asset");
        File.WriteAllText(kept, """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestItem", "fields": {"Name": "Bow", "Price": 25}}""");
        world.UseImportedData("shop.items#Bow", kept);
        world.UseImportedData("shop.items", kept);
        Assert.Equal(25, world.Data(new AssetRef<TestItem>(AssetGuid.OfPart(file, "Bow"))).Price);
        Assert.Equal(25, world.Data(new DataAddress<TestItem>("shop.items#Bow", file.ToString())).Price);
        Assert.Equal("Bow", world.Data(new DataAddress<TestItem>("shop.items", file.ToString())).Name.ToString());
        Assert.Throws<KeyNotFoundException>(() => world.Data(new AssetRef<TestItem>(AssetGuid.OfPart(file, "Axe"))));

        File.WriteAllText(kept, """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestItem", "fields": {"Name": "Bow", "Price": 30}}""");
        world.UseImportedData("shop.items#Bow", kept);
        Assert.Equal(30, world.Data(new AssetRef<TestItem>(AssetGuid.OfPart(file, "Bow"))).Price);
    }

    /// <summary>A game playing from its pack reads one's packed form, found by its identity through the pack's catalog.</summary>
    [Fact]
    public void AGameReadsOneFromItsPack()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        TestItem.Register(world);
        DataAssetType kind = world.DataAssetTypes().Single(each => each.Title == "Test Item");
        var id = AssetGuid.Parse("0123456789abcdef0123456789abcdef");
        byte[] bytes = DataAssetFile.Read(kind, """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestItem", "fields": {"Name": "Shield", "Price": 55}}""", "shield.asset").Bytes;

        string pack = Path.Combine(_root, "game.abypack");
        using (PackWriter writer = PackWriter.Create(pack, AssetGuid.Parse("00112233445566778899aabbccddeeff")))
        {
            writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(new BuildSettings().ToJson()));
            writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, "catalog", Encoding.UTF8.GetBytes($$"""{"abyssCatalog": 1, "assets": [{"path": "items/shield.asset", "id": "{{id:N}}"}]}"""));
            writer.Add(id, 0, PackEntryKind.DataAsset, "items/shield.asset", DataAssetBinary.Write(kind, bytes));
            writer.Finish();
        }

        world.MountPack(pack);
        TestItem shield = world.Data(new AssetRef<TestItem>(id));
        Assert.Equal(("Shield", 55), (shield.Name.ToString(), shield.Price));
    }

    /// <summary>A scene writes the data asset a component names by its path and identity, and reads it back.</summary>
    [Fact]
    public void ASceneNamesADataAssetByItsPathAndIdentity()
    {
        string assets = Path.Combine(_root, "assets");
        File.WriteAllText(Path.Combine(assets, "sword.asset"), """{"abyssAsset": 1, "type": "Abyss.Core.Tests.TestItem", "fields": {}}""");
        AssetDatabase database = AssetDatabase.Open(assets);
        AssetGuid sword = database.IdOf("sword.asset");

        string json;
        using (World source = World.Create())
        {
            source.SceneLoader.Database = database;
            ComponentType<TestHolder> holder = TestHolder.Register(source);
            CommandBuffer commands = source.CreateCommandBuffer();
            SpawnBatch batch = commands.Spawn(source.CreateArchetype(source.Transform().Id, holder.Id), 1);
            batch.GetSpan<Transform>(0)[0] = Transform.Identity;
            batch.GetSpan<TestHolder>(1)[0] = new TestHolder { Held = new AssetRef<TestItem>(sword) };
            ulong entity = batch.Entities[0];
            source.Apply(commands);
            json = SceneJson.ToJson(SceneFile.Capture(source, [entity], database).Document);
        }

        Assert.Matches("\"Held\":\\s*\\{\\s*\"asset\":\\s*\"sword.asset\",\\s*\"guid\":\\s*\"" + sword.ToString() + "\"", json);

        using World target = World.Create();
        target.SceneLoader.Database = database;
        ComponentType<TestHolder> arrived = TestHolder.Register(target);
        ulong back = Assert.Single(SceneFile.Apply(target, SceneJson.Parse(json)).Entities);
        Span<byte> held = stackalloc byte[16];
        target.ReadComponent(back, arrived.Id, held);
        Assert.Equal(sword, System.Runtime.InteropServices.MemoryMarshal.Read<AssetRef<TestItem>>(held).Id);
    }
}
