using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// Add-ons: a group marked one in the game's settings, a game's identity in its stamp, the stamp
/// every pack is given and the list of add-ons a build makes, a file checked against it, and a game
/// attaching its add-ons — given them, or finding them as it starts — and no other game's pack.
/// </summary>
public sealed class AddOnTests : IDisposable
{
    private static readonly AssetGuid Game = new(Guid.Parse("4f1d0c9a7e2b4c6d8a1f3e5b7c9d0e2f"));
    private static readonly AssetGuid Other = new(Guid.Parse("9a8b7c6d5e4f40312a1b2c3d4e5f6a7b"));

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-add-ons-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AddOnTests() => Directory.CreateDirectory(Assets);

    private string Assets => Path.Combine(_game, "assets");

    private string Built => Path.Combine(_game, "build");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder that outlives a test run is not a failed test.
        }
    }

    /// <summary>
    /// A group is an add-on as the game's groups file says, each group written as an object that
    /// says so; a file of names, as an older editor wrote it, is read, and a mark on the default
    /// group, or a version past this build's, is not.
    /// </summary>
    [Fact]
    public void AGroupIsAnAddOnInTheGamesGroups()
    {
        var settings = new AddressableSettings();
        settings.Add("Level 2");
        settings.Add("Level 3");
        settings.AddOns.Add("Level 2");
        string json = settings.ToJson();
        Assert.Contains("\"abyssAddressables\": 2", json, StringComparison.Ordinal);
        Assert.Contains("\"name\": \"Level 2\",\n      \"addOn\": true", json, StringComparison.Ordinal);

        AddressableSettings read = AddressableSettings.Parse(json);
        Assert.Equal(["Level 2", "Level 3"], read.Groups);
        Assert.Equal(["Level 2"], read.AddOns);

        AddressableSettings names = AddressableSettings.Parse("""{ "abyssAddressables": 1, "groups": [ "Level 2", "Level 3" ] }""");
        Assert.Equal(["Level 2", "Level 3"], names.Groups);
        Assert.Empty(names.AddOns);

        Assert.Empty(AddressableSettings.Parse("""{ "abyssAddressables": 2, "groups": [ { "name": "Default", "addOn": true } ] }""").AddOns);
        Assert.Throws<FormatException>(() => AddressableSettings.Parse("""{ "abyssAddressables": 3, "groups": [] }"""));
    }

    /// <summary>A game's identity is kept in its stamp beside the engine's version; a stamp with none is read with none, and written without one.</summary>
    [Fact]
    public void AGameKeepsItsIdentityInItsStamp()
    {
        new ProjectStamp("0.1.5") { Game = Game }.Write(_game);
        Assert.Equal(new ProjectStamp("0.1.5") { Game = Game }, ProjectStamp.Read(_game));

        ProjectStamp.Now.Write(_game);
        Assert.DoesNotContain("\"game\"", File.ReadAllText(ProjectStamp.FileIn(_game)), StringComparison.Ordinal);
        Assert.Equal(AssetGuid.None, ProjectStamp.Read(_game)!.Game);
    }

    /// <summary>
    /// A pack's stamp and the list of add-ons are read as they were written, and a file is the add-on
    /// the list names when it is as long and of its SHA-256; a list this build cannot read is refused,
    /// saying why, and a pack with no stamp has none.
    /// </summary>
    [Fact]
    public void AnAddOnIsListedAndAFileCheckedAgainstIt()
    {
        string bonus = Write(Path.Combine(Built, "bonus.abypack"), new PackStamp(Game, new AssetGuid(Guid.NewGuid()), "Bonus"), gem: true);
        AddOn listed = Listed(bonus);
        using (Pack pack = Pack.Open(bonus))
        {
            Assert.Equal(new PackStamp(Game, listed.Pack, "Bonus"), PackStamp.Of(pack));
        }

        var list = new AddOnList(Game, [listed]);
        Assert.Contains("\"catalog\": {\n        \"abyssCatalog\": 1,\n        \"assets\": [", list.ToJson(), StringComparison.Ordinal);
        AddOnList read = AddOnList.Parse(list.ToJson());
        Assert.Equal(Game, read.Game);
        AddOn back = Assert.Single(read.AddOns);
        Assert.Equal(listed with { Catalog = back.Catalog }, back);
        Assert.Equal("bonus/gem.prefab", back.Catalog.Addressed("gem"));

        Assert.True(AddOnList.Matches(listed, bonus));
        Assert.False(AddOnList.Matches(listed with { Sha256 = new string('0', 64) }, bonus));
        Assert.False(AddOnList.Matches(listed with { Size = listed.Size + 1 }, bonus));

        Assert.Contains("\"abyssContent\"", Assert.Throws<FormatException>(() => AddOnList.Parse("{}")).Message, StringComparison.Ordinal);
        Assert.Contains("reads up to 1", Assert.Throws<FormatException>(() => AddOnList.Parse("""{ "abyssContent": 2 }""")).Message, StringComparison.Ordinal);
        Assert.Contains("SHA-256", Assert.Throws<FormatException>(() => AddOnList.Parse("""{ "abyssContent": 1, "addOns": [ { "name": "Bonus", "file": "bonus.abypack", "size": 4 } ] }""")).Message, StringComparison.Ordinal);

        using Pack bare = Pack.Open(Write(Path.Combine(Built, "bare.abypack"), null));
        Assert.Null(PackStamp.Of(bare));
    }

    /// <summary>
    /// A game playing from its main pack lists its add-ons; an address only an add-on not attached
    /// holds is said to be in it, and found once the add-on is attached; and a pack another game's
    /// build made, or no build stamped, is refused.
    /// </summary>
    [Fact]
    public void AGameAttachesItsAddOnsAndNoOtherGamesPacks()
    {
        string bonus = Write(Path.Combine(Built, "dlc", "bonus.abypack"), new PackStamp(Game, new AssetGuid(Guid.NewGuid()), "Bonus"), gem: true);
        AddOn listed = Listed(bonus);
        Write(Path.Combine(Built, Pack.Main), new PackStamp(Game, new AssetGuid(Guid.NewGuid()), AssetAddress.DefaultGroup), list: new AddOnList(Game, [listed]));
        string other = Write(Path.Combine(Built, "other.abypack"), new PackStamp(Other, new AssetGuid(Guid.NewGuid()), "Bonus"), gem: true);
        string bare = Write(Path.Combine(Built, "bare.abypack"), null, gem: true);

        World world = Playing();
        world.MountPack(Path.Combine(Built, Pack.Main));
        var packs = new PackAccess(world);
        Assert.Equal([listed.Name], packs.AddOns.Select(addOn => addOn.Name));
        Assert.False(packs.IsAttached(listed));
        Assert.Equal(listed.Name, packs.AddOnOf("gem")?.Name);

        LogReader reader = LogReader.FromNow();
        Assert.Equal("bonus/gem.prefab", world.PathByAddress("gem"));
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message == "'gem' is in the add-on Bonus, bonus.abypack, which is not attached: the game attaches it once it has it");

        Assert.True(packs.Check(listed, "dlc/bonus.abypack"));
        Assert.False(packs.Check(listed, other));
        Assert.Equal("other.abypack is another game's pack, so it is not attached.", Assert.Throws<InvalidOperationException>(() => packs.Attach(other)).Message);
        Assert.Equal("bare.abypack was made by no build of this game, so it is not attached.", Assert.Throws<InvalidOperationException>(() => packs.Attach(bare)).Message);
        Assert.Single(packs.Attached);

        PackId attached = packs.Attach("dlc/bonus.abypack");
        Assert.True(packs.IsAttached(listed));
        Assert.Equal("bonus/gem.prefab", world.Addressed("gem"));
        Assert.Null(packs.AddOnOf("gem"));
        Assert.True(packs.Detach(attached));
        Assert.False(packs.IsAttached(listed));
    }

    /// <summary>
    /// A game starting attaches each add-on it lists that is on the computer: in the player's folder,
    /// where what it downloaded is kept, before the one beside it, another build's said as such; a
    /// pack there it does not list is its code's to attach, and is said.
    /// </summary>
    [Fact]
    public void AnAddOnOnTheComputerIsAttachedAsTheGameStarts()
    {
        string beside = Write(Path.Combine(Built, AddOnList.FolderName, "bonus.abypack"), new PackStamp(Game, new AssetGuid(Guid.NewGuid()), "Bonus"), gem: true);
        AddOn listed = Listed(beside);
        Write(Path.Combine(Built, Pack.Main), new PackStamp(Game, new AssetGuid(Guid.NewGuid()), AssetAddress.DefaultGroup), list: new AddOnList(Game, [listed]));
        Write(Path.Combine(Built, AddOnList.FolderName, "mod.abypack"), new PackStamp(Game, new AssetGuid(Guid.NewGuid()), "Mod"), gem: true);

        // From beside the game.
        PlayerStart start = Player.Plan(Built, []);
        World world = Playing();
        world.MountPack(start.Pack!);
        LogReader reader = LogReader.FromNow();
        Player.UseAddOns(world, start);
        Assert.True(world.IsAttached(listed));
        Assert.Equal([Path.Combine(Built, Pack.Main), beside], new PackAccess(world).Attached);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Message.StartsWith($"attached the add-on Bonus from {beside}: ", StringComparison.Ordinal));
        Assert.Contains(said, entry => entry.Message == $"{Path.Combine(Built, AddOnList.FolderName, "mod.abypack")} is no add-on the game lists, so it is the game's code's to attach");

        // From the player's folder first, another build's of it.
        string player = Path.Combine(_game, "player");
        string downloaded = Write(Path.Combine(player, AddOnList.FolderName, "bonus.abypack"), new PackStamp(Game, new AssetGuid(Guid.NewGuid()), "Bonus"), gem: true);
        World again = Playing();
        again.Preferences.UseFolder(player);
        again.MountPack(start.Pack!);
        reader = LogReader.FromNow();
        Player.UseAddOns(again, start);
        Assert.Equal([Path.Combine(Built, Pack.Main), downloaded], new PackAccess(again).Attached);
        said.Clear();
        reader.Read(said);
        Assert.Contains(said, entry => entry.Message.StartsWith($"attached the add-on Bonus from {downloaded}, another build's than the game lists: ", StringComparison.Ordinal));
    }

    /// <summary>A world as a built game's is, with its own empty folder for what it loads.</summary>
    private World Playing()
    {
        string folder = Path.Combine(_game, $"played-{_worlds.Count}");
        Directory.CreateDirectory(folder);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>The list's entry for a pack written: its name and file, its length, SHA-256, stamp and catalog.</summary>
    private static AddOn Listed(string file)
    {
        using Pack pack = Pack.Open(file);
        PackStamp stamp = PackStamp.Of(pack)!.Value;
        return new AddOn(stamp.Group, Path.GetFileName(file), new FileInfo(file).Length, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))))
        {
            Pack = stamp.Pack,
            Catalog = AssetCatalog.Read(pack),
        };
    }

    /// <summary>A pack at <paramref name="file"/>: stamped where a stamp is given, holding a gem prefab at the address <c>gem</c>, and listing add-ons.</summary>
    private string Write(string file, PackStamp? stamp, bool gem = false, AddOnList? list = null)
    {
        string prefab = Path.Combine(Assets, "bonus", "gem.prefab");
        if (!File.Exists(prefab))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(prefab)!);
            File.WriteAllText(prefab, SceneJson.ToJson(new SceneDocument { Entities = { new SceneEntity { Name = "Gem" } } }));
        }

        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("bonus/gem.prefab", new AssetAddress("gem", null, "Bonus"));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using World packing = World.Create();
        using PackWriter writer = PackWriter.Create(file, stamp?.Pack ?? new AssetGuid(Guid.NewGuid()));
        if (gem)
        {
            using var image = new MemoryStream();
            SceneImage.Write(packing, SceneJson.Parse(File.ReadAllText(prefab)), PrefabSource.None, image);
            writer.Add(database.IdOf("bonus/gem.prefab"), 0, PackEntryKind.Prefab, "bonus/gem.prefab", image.ToArray());
            writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, AssetCatalog.PathName, System.Text.Encoding.UTF8.GetBytes(AssetCatalog.Of(database, ["bonus/gem.prefab"]).ToJson()));
        }

        if (stamp is { } stamped)
        {
            writer.Add(AssetGuid.None, 990, PackEntryKind.Settings, PackStamp.Name, stamped.ToBytes());
        }

        if (list is not null)
        {
            writer.Add(AssetGuid.None, 991, PackEntryKind.Settings, AddOnList.PackedName, System.Text.Encoding.UTF8.GetBytes(list.ToJson()));
        }

        writer.Finish();
        return file;
    }
}
