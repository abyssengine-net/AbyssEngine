using System.Text.Json;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// Groups and addressable folders: an address's group kept in its sidecar; a folder ticked making
/// every file inside it addressable by its address and path inside, with its labels and group; the
/// game's groups and the pack each is built into; and a game mounting a pack and taking it away.
/// </summary>
public sealed class GroupTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-groups-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public GroupTests() => Directory.CreateDirectory(Assets);

    private string Assets => Path.Combine(_game, "assets");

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

    private string Write(string relative, string contents = "x")
    {
        string full = Path.Combine(Assets, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, contents);
        return full;
    }

    private JsonElement Sidecar(string relative)
    {
        using JsonDocument read = JsonDocument.Parse(File.ReadAllText(AssetDatabase.SidecarFor(Path.Combine(Assets, relative))));
        return read.RootElement.Clone();
    }

    /// <summary>An address is in the default group unless it says another, which it keeps through a change of its labels or its address.</summary>
    [Fact]
    public void AnAddressIsInAGroup()
    {
        var plain = new AssetAddress("enemy");
        Assert.Equal(AssetAddress.DefaultGroup, plain.Group);
        Assert.True(plain.InDefault);
        Assert.Equal(AssetAddress.DefaultGroup, new AssetAddress("enemy", null, "  ").Group);

        AssetAddress grouped = plain.In(" Enemies ");
        Assert.Equal("Enemies", grouped.Group);
        Assert.False(grouped.InDefault);
        Assert.NotEqual(plain, grouped);
        Assert.NotEqual(plain.GetHashCode(), grouped.GetHashCode());
        Assert.Equal("Enemies", grouped.With(["wave1"]).Group);
        Assert.Equal("Enemies", grouped.At("foe").Group);
        Assert.Equal("enemy in Enemies", grouped.ToString());
        Assert.Equal("enemy [wave1]", plain.With(["wave1"]).ToString());
    }

    /// <summary>A group is in the sidecar beside the address, the default one never written; one that is not a name is said, and the address kept in the default.</summary>
    [Fact]
    public void AGroupIsKeptInTheSidecar()
    {
        Write("enemy.prefab");
        Write("odd.prefab");
        AssetDatabase database = AssetDatabase.Open(Assets);

        database.SetAddress("enemy.prefab", new AssetAddress("enemy", null, "Enemies"));
        Assert.Equal("Enemies", Sidecar("enemy.prefab").GetProperty("group").GetString());
        database.SetAddress("enemy.prefab", new AssetAddress("enemy"));
        Assert.False(Sidecar("enemy.prefab").TryGetProperty("group", out _));
        database.SetAddress("enemy.prefab", new AssetAddress("enemy", null, "Enemies"));

        string guid = database.IdOf("odd.prefab").ToString();
        File.WriteAllText(AssetDatabase.SidecarFor(Path.Combine(Assets, "odd.prefab")), $$"""{ "version": 1, "guid": "{{guid}}", "address": "odd", "group": 7 }""");

        AssetDatabase again = AssetDatabase.Open(Assets);
        Assert.Equal("Enemies", again.AddressOf("enemy.prefab")!.Group);
        Assert.Equal(AssetAddress.DefaultGroup, again.AddressOf("odd.prefab")!.Group);
        Assert.Contains(again.Notes, note => note.Contains("'odd.prefab' has a group of 7", StringComparison.Ordinal));
        Assert.Equal([AssetAddress.DefaultGroup, "Enemies"], again.Groups);
    }

    /// <summary>
    /// A folder ticked has a sidecar beside it, and every file inside it is addressable by the folder's
    /// address and its path inside, with the folder's labels and group, whatever its own sidecar said;
    /// unticked, the sidecar goes and the files are as they were.
    /// </summary>
    [Fact]
    public void AFolderTickedMakesWhatIsInsideAddressable()
    {
        Write("enemies/grunt.prefab");
        Write("enemies/fast/runner.prefab");
        Write("other.prefab");
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("enemies/grunt.prefab", new AssetAddress("grunt", ["own"]));
        int version = database.AddressVersion;

        Assert.True(database.SetAddress("enemies", new AssetAddress("foes", ["wave1"], "Enemies")));
        Assert.True(database.AddressVersion > version);
        string sidecar = Path.Combine(Assets, "enemies.abyss");
        Assert.True(File.Exists(sidecar));
        Assert.Equal("foes", Sidecar("enemies").GetProperty("address").GetString());
        Assert.True(AssetGuid.Parse(Sidecar("enemies").GetProperty("guid").GetString()).Known);

        Assert.Equal(new AssetAddress("foes/grunt.prefab", ["wave1"], "Enemies"), database.AddressOf("enemies/grunt.prefab"));
        Assert.Equal(new AssetAddress("foes/fast/runner.prefab", ["wave1"], "Enemies"), database.AddressOf("enemies/fast/runner.prefab"));
        Assert.Equal("enemies", database.FolderOf("enemies/fast/runner.prefab"));
        Assert.Null(database.FolderOf("enemies"));
        Assert.Null(database.FolderOf("other.prefab"));
        Assert.Equal(new AssetAddress("foes", ["wave1"], "Enemies"), database.AddressOf("enemies/"));
        Assert.Equal("enemies/grunt.prefab", database.Addressed("foes/grunt.prefab"));
        Assert.Null(database.Addressed("grunt"));
        Assert.Equal(["enemies/fast/runner.prefab", "enemies/grunt.prefab"], database.Labeled("wave1"));
        Assert.Empty(database.Labeled("own"));
        Assert.Equal(["enemies/fast/runner.prefab", "enemies/grunt.prefab"], database.Inside("enemies").Select(held => held.Path));
        Assert.Equal([("enemies", true)], database.Entries.Select(entry => (entry.Path, entry.Folder)));
        Assert.Contains("wave1", database.Labels);

        // Read again from the disk, as the editor opens a project.
        AssetDatabase again = AssetDatabase.Open(Assets);
        Assert.Equal("enemies/grunt.prefab", again.Addressed("foes/grunt.prefab"));

        Assert.True(again.SetAddress("enemies", null));
        Assert.False(File.Exists(sidecar));
        Assert.Equal(new AssetAddress("grunt", ["own"]), again.AddressOf("enemies/grunt.prefab"));
        Assert.Null(again.AddressOf("enemies/fast/runner.prefab"));
        Assert.True(again.SetAddress("enemies", null), "a folder that says nothing already");
    }

    /// <summary>A folder inside an addressable one goes with the outer, its own address not used; the outer unticked, it is its own again.</summary>
    [Fact]
    public void AFolderInsideOneGoesWithTheOuter()
    {
        Write("a/b/c.prefab");
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("a/b", new AssetAddress("inner"));
        database.SetAddress("a", new AssetAddress("outer", null, "Outer"));

        Assert.Equal("a", database.FolderOf("a/b"));
        Assert.Equal("outer/b/c.prefab", database.AddressOf("a/b/c.prefab")!.Address);
        Assert.Equal("outer/b", database.AddressOf("a/b")!.Address);
        Assert.Equal([("a", true)], database.Entries.Select(entry => (entry.Path, entry.Folder)));

        database.SetAddress("a", null);
        Assert.Equal("inner/c.prefab", database.AddressOf("a/b/c.prefab")!.Address);
    }

    /// <summary>A file whose path would put a # in its address through its folder is not addressable through it.</summary>
    [Fact]
    public void AFileWhosePathCannotBeAnAddressIsNotAddressableThroughItsFolder()
    {
        Write("bits/one#two.png");
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("bits", new AssetAddress("bits"));

        Assert.Empty(database.Addresses);
        Assert.Null(database.Addressed("bits/one#two.png"));
        Assert.Null(database.Addressed("bits/one"));
    }

    /// <summary>A group renamed, or deleted to the default, moves every file and folder in it, in their sidecars.</summary>
    [Fact]
    public void AGroupMovesWhatIsInIt()
    {
        Write("a.prefab");
        Write("folder/b.prefab");
        Write("c.prefab");
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("a.prefab", new AssetAddress("a", null, "Old"));
        database.SetAddress("folder", new AssetAddress("folder", null, "Old"));
        database.SetAddress("c.prefab", new AssetAddress("c", null, "Other"));

        Assert.Equal(2, database.Regroup("Old", "New"));
        AssetDatabase again = AssetDatabase.Open(Assets);
        Assert.Equal("New", again.AddressOf("a.prefab")!.Group);
        Assert.Equal("New", again.AddressOf("folder/b.prefab")!.Group);
        Assert.Equal("Other", again.AddressOf("c.prefab")!.Group);

        Assert.Equal(2, again.Regroup("New", AssetAddress.DefaultGroup));
        Assert.True(again.AddressOf("a.prefab")!.InDefault);
        Assert.Equal(0, again.Regroup("Nothing", "Else"));
    }

    /// <summary>
    /// A game's groups are a file of its own, read and written as words, each group once and the
    /// default never; listed default first, then the file's, then any a file names; and each built into
    /// a pack named after it, numbered where two would be one, or one the main pack.
    /// </summary>
    [Fact]
    public void TheGamesGroupsAndTheirPacks()
    {
        var settings = new AddressableSettings();
        Assert.True(settings.Add(" Level 2 "));
        Assert.False(settings.Add("Level 2"));
        Assert.False(settings.Add(AssetAddress.DefaultGroup));
        Assert.False(settings.Add("  "));
        Assert.True(settings.Add("Враги"));
        settings.Write(_game);

        Assert.Equal(Path.Combine(_game, "settings", "addressables.json"), AddressableSettings.FileIn(_game));
        Assert.Contains("\"abyssAddressables\": 1", File.ReadAllText(AddressableSettings.FileIn(_game)), StringComparison.Ordinal);
        Assert.Equal(["Level 2", "Враги"], AddressableSettings.Read(_game).Groups);
        Assert.Empty(AddressableSettings.Read(Path.Combine(_game, "none")).Groups);
        Assert.Throws<FormatException>(() => AddressableSettings.Parse("{ \"groups\": [] }"));
        Assert.Throws<FormatException>(() => AddressableSettings.Parse("{ \"abyssAddressables\": 3 }"));
        Assert.Throws<FormatException>(() => AddressableSettings.Parse("{ "));

        Write("x.prefab");
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("x.prefab", new AssetAddress("x", null, "Bonus"));
        Assert.Equal([AssetAddress.DefaultGroup, "Level 2", "Враги", "Bonus"], AddressableSettings.GroupsOf(_game, database));
        Assert.Equal([AssetAddress.DefaultGroup, "Bonus"], AddressableSettings.GroupsOf(string.Empty, database));

        IReadOnlyDictionary<string, string> packs = AddressableSettings.PackNames([AssetAddress.DefaultGroup, "Level 2", "Level-2", "Game", "!!!", "Враги"]);
        Assert.Equal(Pack.Main, packs[AssetAddress.DefaultGroup]);
        Assert.Equal("level2.abypack", packs["Level 2"]);
        Assert.Equal("level22.abypack", packs["Level-2"]);
        Assert.Equal("game2.abypack", packs["Game"]);
        Assert.Equal("group.abypack", packs["!!!"]);
        Assert.Equal("враги.abypack", packs["Враги"]);
    }

    /// <summary>A built game lists every other pack beside its main one, in order of their names, to mount as it starts.</summary>
    [Fact]
    public void APlayerMountsEveryPackBesideTheMainOne()
    {
        string folder = Path.Combine(_game, "build");
        Directory.CreateDirectory(folder);
        foreach (string name in new[] { Pack.Main, "zeta.abypack", "alpha.abypack" })
        {
            using PackWriter writer = PackWriter.Create(Path.Combine(folder, name), new AssetGuid(Guid.NewGuid()));
            writer.Finish();
        }

        File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a pack");

        PlayerStart start = Player.Plan(folder, []);
        Assert.Equal(Path.Combine(folder, Pack.Main), start.Pack);
        Assert.Equal([Path.Combine(folder, "alpha.abypack"), Path.Combine(folder, "zeta.abypack")], start.More);
        Assert.Empty(Player.Plan(_game, []).More);
    }

    /// <summary>
    /// A game's code mounts a pack - by a path relative to the main pack's folder - whose addresses are
    /// found from then on, and takes it away again, its addresses with it; one not mounted is not taken.
    /// </summary>
    [Fact]
    public void AGameMountsAPackAndTakesItAway()
    {
        Write("bonus/gem.prefab", SceneJson.ToJson(new SceneDocument { Entities = { new SceneEntity { Name = "Gem" } } }));
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("bonus/gem.prefab", new AssetAddress("gem", ["bonus"], "Bonus"));

        string folder = Path.Combine(_game, "build");
        Directory.CreateDirectory(Path.Combine(folder, "dlc"));
        using (PackWriter writer = PackWriter.Create(Path.Combine(folder, Pack.Main), new AssetGuid(Guid.NewGuid())))
        {
            writer.Finish();
        }

        using (World packing = World.Create())
        using (PackWriter writer = PackWriter.Create(Path.Combine(folder, "dlc", "bonus.abypack"), new AssetGuid(Guid.NewGuid())))
        {
            using var image = new MemoryStream();
            SceneImage.Write(packing, SceneJson.Parse(File.ReadAllText(Path.Combine(Assets, "bonus", "gem.prefab"))), PrefabSource.None, image);
            writer.Add(database.IdOf("bonus/gem.prefab"), 0, PackEntryKind.Prefab, "bonus/gem.prefab", image.ToArray());
            writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, AssetCatalog.PathName, System.Text.Encoding.UTF8.GetBytes(AssetCatalog.Of(database, ["bonus/gem.prefab"]).ToJson()));
            writer.Finish();
        }

        Directory.CreateDirectory(Path.Combine(_game, "player"));
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_game, "player")) });
        _worlds.Add(world);
        world.MountPack(Path.Combine(folder, Pack.Main));
        var packs = new PackAccess(world);
        Assert.Equal(folder, packs.Folder);

        PackId bonus = packs.Attach("dlc/bonus.abypack");
        Assert.Equal(Path.Combine(folder, "dlc", "bonus.abypack"), bonus.Path);
        Assert.Equal([Path.Combine(folder, Pack.Main), bonus.Path], packs.Attached);
        Assert.Equal("bonus/gem.prefab", world.Addressed("gem"));
        Assert.Equal(["bonus/gem.prefab"], world.Labeled("bonus"));

        Assert.True(packs.Detach(bonus));
        Assert.Null(world.Addressed("gem"));
        Assert.Equal([Path.Combine(folder, Pack.Main)], packs.Attached);
        Assert.False(packs.Detach(bonus));
        Assert.False(world.UnmountPack(Path.Combine(folder, "never.abypack")));
    }

    /// <summary>With no pack mounted, a pack named by a relative path is looked for beside the game's assets.</summary>
    [Fact]
    public void WithNoPackAPathIsTheGames()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        world.SceneLoader.Database = AssetDatabase.Open(Assets);

        Assert.Equal(_game, new PackAccess(world).Folder);
        Assert.Empty(new PackAccess(world).Attached);
    }
}
