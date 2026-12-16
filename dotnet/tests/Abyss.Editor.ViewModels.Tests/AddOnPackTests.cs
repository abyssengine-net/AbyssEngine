using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Add-ons in the packs a build makes: an add-on group's pack built beside the game's folder with
/// <c>catalog.json</c>, listed in the main pack, every pack stamped with the game's identity.
/// </summary>
public sealed class AddOnPackTests : IDisposable
{
    private static readonly AssetGuid Game = new(Guid.Parse("4f1d0c9a7e2b4c6d8a1f3e5b7c9d0e2f"));

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-add-on-pack-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AddOnPackTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
    }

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
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// An add-on group's pack goes into the add-ons' folder beside the game's, with a
    /// <c>catalog.json</c> the main pack holds the same of: its length, SHA-256, stamp and what it
    /// holds, and when it was built; where the game downloads its add-ons from beside it. It is
    /// named with its hash, as it is hosted, and the list named by Player's Version, unless the
    /// settings say to name it plainly, in the list every version reads. Every pack is stamped with
    /// the game and its group; a shipped group needing what an add-on holds is said; and the group
    /// shipped again takes the add-on's files away.
    /// </summary>
    [Fact]
    public void AnAddOnIsBuiltBesideTheGameAndListed()
    {
        new ProjectStamp(EngineVersion.Current) { Game = Game }.Write(_game);
        Directory.CreateDirectory(Path.Combine(Assets, "bonus"));
        Directory.CreateDirectory(Path.Combine(Assets, "shop"));
        File.WriteAllText(Path.Combine(Assets, "bonus", "sparkle.prefab"), SceneJson.ToJson(new SceneDocument { Entities = { new SceneEntity { Name = "Sparkle" } } }));
        AssetDatabase database = AssetDatabase.Open(Assets);
        var gem = new SceneDocument();
        gem.Assets.Add(new SceneAsset { Name = "sparkle", Kind = SceneAssetKind.Prefab, Path = "bonus/sparkle.prefab", Guid = database.IdOf("bonus/sparkle.prefab") });
        gem.Entities.Add(new SceneEntity { Name = "Gem", Prefab = "sparkle" });
        File.WriteAllText(Path.Combine(Assets, "bonus", "gem.prefab"), SceneJson.ToJson(gem));
        database = AssetDatabase.Open(Assets);
        var stall = new SceneDocument();
        stall.Assets.Add(new SceneAsset { Name = "gem", Kind = SceneAssetKind.Prefab, Path = "bonus/gem.prefab", Guid = database.IdOf("bonus/gem.prefab") });
        stall.Entities.Add(new SceneEntity { Name = "Stall", Prefab = "gem" });
        File.WriteAllText(Path.Combine(Assets, "shop", "stall.prefab"), SceneJson.ToJson(stall));
        database = AssetDatabase.Open(Assets);
        database.SetAddress("bonus/gem.prefab", new AssetAddress("gem", null, "Bonus"));
        database.SetAddress("shop/stall.prefab", new AssetAddress("stall", null, "Shop"));
        var groups = new AddressableSettings();
        groups.Add("Shop");
        groups.Add("Bonus");
        groups.AddOns.Add("Bonus");
        groups.Write(_game);
        new AddOnSettings { Address = "https://cdn.example.com/knight/{platform}/" }.Write(_game);

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, database, ["scripts"]);

        string folder = Path.Combine(_game, "build");
        string addOns = Path.Combine(_game, "build-addons");
        Built(editor, Path.Combine(folder, Pack.Main));
        PackBuilt built = editor.Pack.Last!;
        Assert.Equal(addOns, built.AddOns);
        string bonus = built.Packs[2].File;
        string sha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(bonus)));
        Assert.Equal(Path.Combine(addOns, $"bonus_{sha256[..16]}.abypack"), bonus);
        Assert.Equal(
            [(Pack.Main, false, PackCodec.Lz4), ("shop.abypack", false, PackCodec.Lz4), (Path.GetFileName(bonus), true, PackCodec.Zstd)],
            built.Packs.Select(pack => (Path.GetFileName(pack.File), pack.AddOn, pack.Codec)));
        Assert.False(File.Exists(Path.Combine(folder, "bonus.abypack")));
        Assert.False(File.Exists(Path.Combine(addOns, "bonus.abypack")));
        Assert.Contains("shop/stall.prefab needs bonus/gem.prefab, which is in the add-on Bonus: a game playing from shop.abypack finds it only once Bonus is attached", built.Notes);

        AddOnList list;
        using (Pack main = Pack.Open(Path.Combine(folder, Pack.Main)))
        {
            list = AddOnList.Read(main);
            Assert.Equal(AddOnSettings.Read(_game).ToJson(), System.Text.Encoding.UTF8.GetString(main.Read(AddOnSettings.PathName)!));
            Assert.Equal(new PackStamp(Game, built.Packs[0].Id, AssetAddress.DefaultGroup), PackStamp.Of(main));
        }

        string versioned = Path.Combine(addOns, AddOnList.FileFor(PlayerSettings.DefaultVersion));
        Assert.Equal(list.ToJson(), File.ReadAllText(versioned));
        Assert.False(File.Exists(Path.Combine(addOns, AddOnList.FileName)));
        Assert.Equal(Game, list.Game);
        Assert.True(list.Built > DateTimeOffset.UtcNow.AddMinutes(-5));
        AddOn listed = Assert.Single(list.AddOns);
        Assert.Equal(("Bonus", "bonus.abypack", Path.GetFileName(bonus), new FileInfo(bonus).Length, built.Packs[2].Id), (listed.Name, listed.File, listed.Hosted, listed.Size, listed.Pack));
        Assert.Equal(sha256, listed.Sha256);
        Assert.Equal("bonus/gem.prefab", listed.Catalog.Addressed("gem"));
        Assert.Equal(["bonus/gem.prefab"], listed.Catalog.Entries.Select(entry => entry.Path));
        using (Pack shop = Pack.Open(Path.Combine(folder, "shop.abypack")))
        {
            Assert.Equal(new PackStamp(Game, built.Packs[1].Id, "Shop"), PackStamp.Of(shop));
        }

        // The add-on's own catalog lists what its assets need too, which the list leaves out.
        using (Pack added = Pack.Open(bonus))
        {
            Assert.Equal(new PackStamp(Game, listed.Pack, "Bonus"), PackStamp.Of(added));
            Assert.Equal(["bonus/gem.prefab", "bonus/sparkle.prefab"], AssetCatalog.Read(added).Entries.Select(entry => entry.Path));
        }

        // Named plainly: as on the player's computer, in the list every version reads; the build named
        // by its hash, and its version's list, taken away.
        new AddOnSettings { Address = "https://cdn.example.com/knight/{platform}/", HashedNames = false }.Write(_game);
        Built(editor, Path.Combine(folder, Pack.Main), clean: true);
        string plain = Path.Combine(addOns, "bonus.abypack");
        Assert.Equal(plain, editor.Pack.Last!.Packs[2].File);
        Assert.Null(AddOnList.Parse(File.ReadAllText(Path.Combine(addOns, AddOnList.FileName))).AddOns[0].Hosted);
        Assert.Equal([$"build-addons/{Path.GetFileName(bonus)}", $"build-addons/{AddOnList.FileFor(PlayerSettings.DefaultVersion)}"], editor.Pack.Last!.Removed);
        Assert.Contains($"build-addons/{AddOnList.FileFor(PlayerSettings.DefaultVersion)} was taken away: an earlier build made it, and this one lists its add-ons in catalog.json", editor.Pack.Last!.Notes);

        // Shipped again: its pack beside the game, and the add-ons' folder emptied of it.
        groups.AddOns.Clear();
        groups.Write(_game);
        Built(editor, Path.Combine(folder, Pack.Main), clean: true);
        Assert.True(File.Exists(Path.Combine(folder, "bonus.abypack")));
        Assert.False(File.Exists(plain));
        Assert.Equal(["build-addons/bonus.abypack", "build-addons/catalog.json"], editor.Pack.Last!.Removed);
        Assert.Contains("build-addons/catalog.json was taken away: an earlier build made it, and this one has no add-ons", editor.Pack.Last!.Notes);
        using (Pack main = Pack.Open(Path.Combine(folder, Pack.Main)))
        {
            Assert.Empty(AddOnList.Read(main).AddOns);
        }
    }

    /// <summary>
    /// A string table in an add-on group is built into a pack for each language that has any of its
    /// strings, each an add-on of its own named for its group and language, with the language and
    /// the table it holds; a group of tables alone has no pack of its own, one with other assets has
    /// one beside them; and the main pack holds every language's strings of the tables that ship
    /// alone, with no note of a table in no pack or left out.
    /// </summary>
    [Fact]
    public void AnAddOnGroupsTablesAreBuiltALanguageAtATime()
    {
        new ProjectStamp(EngineVersion.Current) { Game = Game }.Write(_game);
        foreach ((string path, string text) in new[]
        {
            ("localization/general.strings", """{ "abyssStrings": 1, "nextId": 2, "entries": { "Hello": { "id": 1, "text": { "en": "Hello", "ru": "Привет" } } } }"""),
            ("dialogs/talk.strings", """{ "abyssStrings": 1, "nextId": 3, "entries": { "Hi": { "id": 1, "text": { "en": "Hi", "ru": "Здравствуй" } }, "Bye": { "id": 2, "text": { "en": "Bye", "ru": "Пока" } } } }"""),
            ("levels/level.strings", """{ "abyssStrings": 1, "nextId": 2, "entries": { "Title": { "id": 1, "text": { "en": "Caves" } } } }"""),
            ("levels/gem.prefab", SceneJson.ToJson(new SceneDocument { Entities = { new SceneEntity { Name = "Gem" } } })),
        })
        {
            string full = Path.Combine(Assets, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }

        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("dialogs/talk.strings", new AssetAddress("talk", null, "Dialogs"));
        database.SetAddress("levels/level.strings", new AssetAddress("level", null, "Levels"));
        database.SetAddress("levels/gem.prefab", new AssetAddress("gem", null, "Levels"));
        var groups = new AddressableSettings();
        groups.Add("Dialogs");
        groups.Add("Levels");
        groups.AddOns.Add("Dialogs");
        groups.AddOns.Add("Levels");
        groups.Write(_game);
        new AddOnSettings { HashedNames = false }.Write(_game);
        new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" }.Write(_game);

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, database, ["scripts"]);
        Assert.Equal(3, editor.Project.StringTables.Count);

        string folder = Path.Combine(_game, "build");
        string addOns = Path.Combine(_game, "build-addons");
        Built(editor, Path.Combine(folder, Pack.Main));
        PackBuilt built = editor.Pack.Last!;
        Assert.Equal(
            ["catalog.json", "dialogs-en.abypack", "dialogs-ru.abypack", "levels-en.abypack", "levels.abypack"],
            Directory.EnumerateFiles(addOns).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(built.Notes, note => note.Contains("in no pack", StringComparison.Ordinal));
        Assert.DoesNotContain(built.Notes, note => note.Contains("general.strings", StringComparison.Ordinal));

        AddOnList list = AddOnList.Parse(File.ReadAllText(Path.Combine(addOns, AddOnList.FileName)));
        Assert.Equal(
            [("Dialogs (en)", "dialogs-en.abypack", "en", "Dialogs"), ("Dialogs (ru)", "dialogs-ru.abypack", "ru", "Dialogs"), ("Levels", "levels.abypack", null, "Levels"), ("Levels (en)", "levels-en.abypack", "en", "Levels")],
            list.AddOns.Select(addOn => (addOn.Name, addOn.File, addOn.Language, addOn.Group)).OrderBy(addOn => addOn.Name, StringComparer.Ordinal));
        AddOn dialogsRu = list.AddOns.Single(addOn => addOn.Name == "Dialogs (ru)");
        Assert.Equal(["dialogs/talk.strings"], dialogsRu.Catalog.Entries.Select(entry => entry.Path));
        Assert.Equal(new FileInfo(Path.Combine(addOns, "dialogs-ru.abypack")).Length, dialogsRu.Size);

        static uint Counted(Pack pack, string language) =>
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(pack.Read(Localization.PackedName(language)));

        using (Pack strings = Pack.Open(Path.Combine(addOns, "dialogs-ru.abypack")))
        {
            Assert.Equal(2u, Counted(strings, "ru"));
            Assert.Equal(PackEntryKind.None, strings.Find(Localization.PackedName("en")).Kind);
            Assert.Equal(new PackStamp(Game, dialogsRu.Pack, "Dialogs (ru)"), PackStamp.Of(strings));
            Assert.Equal(["dialogs/talk.strings"], AssetCatalog.Read(strings).Entries.Select(entry => entry.Path));
        }

        using (Pack main = Pack.Open(Path.Combine(folder, Pack.Main)))
        {
            Assert.Equal((1u, 1u), (Counted(main, "en"), Counted(main, "ru")));
            Assert.Equal(list.ToJson(), AddOnList.Read(main).ToJson());
        }
    }

    /// <summary>The folder add-ons go into is beside the one the game is built into, never in it.</summary>
    [Fact]
    public void AddOnsGoBesideTheGamesFolder()
    {
        Assert.Equal(Path.Combine(_game, "builds", "win64-addons"), PackBuilder.AddOnsBeside(Path.Combine(_game, "builds", "win64")));
        Assert.Equal(Path.Combine(_game, "builds", "win64-addons"), PackBuilder.AddOnsBeside(Path.Combine(_game, "builds", "win64") + Path.DirectorySeparatorChar));
    }

    /// <summary>A pack built at <paramref name="path"/>, once what it waits for has landed.</summary>
    private static void Built(EditorViewModel editor, string path, bool clean = false)
    {
        editor.Pack.Start(path, clean);
        editor.Pack.Pump();
        for (int round = 0; round < 2; round++)
        {
            editor.Textures.Finish();
            editor.Models.Finish();
            editor.Clips.Finish();
            editor.Variants.Finish();
            editor.Show();
        }

        editor.Pack.Finish();
        Assert.True(editor.Pack.Last?.Written is not null, string.Join("; ", editor.Pack.Last?.Notes ?? []));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
