using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Project Settings' Add-ons: the content address and Check on Start, read as a game opens and
/// written as each is changed; the Test Server, kept on this computer; the project's add-ons Play
/// has; and what Build And Run starts.
/// </summary>
[Collection(TestServerPorts.Name)]
public sealed class AddOnSettingsViewModelTests : IDisposable
{
    private static readonly AssetGuid Game = new(Guid.Parse("2b4d6f8a0c1e4a3b5d7f9e1c3a5b7d90"));

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-add-on-settings-vm-{Guid.NewGuid():N}");
    private readonly List<IDisposable> _made = [];
    private readonly HttpClient _client = new();

    public AddOnSettingsViewModelTests() => Directory.CreateDirectory(_game);

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (IDisposable made in _made)
        {
            made.Dispose();
        }

        _client.Dispose();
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
    /// A game with no file downloads from nowhere and checks on start; an address typed is kept
    /// trimmed, and read for each platform; one that is not an address is said; and with no game, or
    /// a file that cannot be read, nothing changes.
    /// </summary>
    [Fact]
    public void TheAddressAndTheCheckAreKept()
    {
        var page = new AddOnSettingsViewModel();
        page.Open(_game);
        Assert.Equal((string.Empty, true, null), (page.Address, page.CheckOnStart, page.AddressProblem));
        Assert.False(File.Exists(AddOnSettings.FileIn(_game)));

        page.SetAddress("  https://cdn.example.com/knight/{platform}/ ");
        page.SetCheckOnStart(false);
        AddOnSettings written = AddOnSettings.Read(_game);
        Assert.Equal(("https://cdn.example.com/knight/{platform}/", false), (written.Address, written.CheckOnStart));
        Assert.Equal(new Uri("https://cdn.example.com/knight/macos/"), page.AddressFor("macos"));

        page.SetAddress("cdn.example.com");
        Assert.Equal("its content address, cdn.example.com, is not a whole http or https address", page.AddressProblem);
        Assert.Null(page.AddressFor("win64"));

        File.WriteAllText(AddOnSettings.FileIn(_game), "{}");
        var unread = new AddOnSettingsViewModel();
        unread.Open(_game);
        Assert.StartsWith("settings/addons.json could not be read", unread.Problem, StringComparison.Ordinal);
        unread.SetAddress("https://cdn.example.com/");
        Assert.Equal("{}", File.ReadAllText(AddOnSettings.FileIn(_game)));

        var none = new AddOnSettingsViewModel();
        none.Open(string.Empty);
        Assert.False(none.HasGame);
        Assert.NotNull(none.WhyNot);
    }

    /// <summary>
    /// Add-ons are named with their hash, each version reading a list of its own named by Player's
    /// Version, read again as Player's file changes, until asked to be named plainly, every version
    /// reading one list; the address can name the version too; a version no file can be called is said.
    /// </summary>
    [Fact]
    public void FileNamesAndListsAreKept()
    {
        var page = new AddOnSettingsViewModel();
        page.Open(_game);
        Assert.Equal((true, PlayerSettings.DefaultVersion, AddOnList.FileFor(PlayerSettings.DefaultVersion)), (page.HashedNames, page.Version, page.ListName));

        page.SetHashedNames(false);
        Assert.False(AddOnSettings.Read(_game).HashedNames);
        Assert.Equal("catalog.json", page.ListName);
        page.SetHashedNames(true);
        Assert.True(AddOnSettings.Read(_game).HashedNames);

        new PlayerSettings { Version = "1.23.1" }.Write(_game);
        File.SetLastWriteTimeUtc(PlayerSettings.FileIn(_game), DateTime.UtcNow.AddSeconds(5));
        Assert.Equal(("1.23.1", "catalog_1.23.1.json"), (page.Version, page.ListName));
        page.SetAddress("https://cdn.example.com/knight/{platform}/{version}");
        Assert.Equal(new Uri("https://cdn.example.com/knight/win64/1.23.1/"), page.AddressFor("win64"));

        new PlayerSettings { Version = "1.0 beta" }.Write(_game);
        File.SetLastWriteTimeUtc(PlayerSettings.FileIn(_game), DateTime.UtcNow.AddSeconds(10));
        Assert.StartsWith("Player's Version, 1.0 beta, names its list or its address", page.AddressProblem, StringComparison.Ordinal);
    }

    /// <summary>
    /// The Test Server starts off, sending at full speed, and Play attaches every add-on; served, the
    /// editor's server serves the game's builds; each choice is kept in the project's cache, not its
    /// settings, and read back as the project opens again, the server serving again; a speed it does
    /// not have is refused; a file that cannot be read starts it as it starts; and with no game
    /// nothing is kept.
    /// </summary>
    [Fact]
    public async Task TheTestServerIsKeptOnThisComputer()
    {
        AddOnSettingsViewModel page = Page();
        Assert.Equal((false, 0L, false, false), (page.Serve, page.Speed, page.PlayToDownload, page.Server.Running));

        Directory.CreateDirectory(Path.Combine(_game, GameBuilder.BuildsFolder, "win64-addons"));
        File.WriteAllText(Path.Combine(_game, GameBuilder.BuildsFolder, "win64-addons", "catalog.json"), "{}");
        page.SetServe(true);
        page.SetSpeed(4L << 20);
        page.SetPlayToDownload(true);
        Assert.Equal(4L << 20, page.Server.Speed);
        Assert.Equal("{}", await _client.GetStringAsync(new Uri(page.Server.Address!, "win64-addons/catalog.json")));
        Assert.Throws<ArgumentOutOfRangeException>(() => page.SetSpeed(1000));
        Assert.False(File.Exists(AddOnSettings.FileIn(_game)));
        string kept = Path.Combine(_game, TextureCache.FolderName, AddOnSettingsViewModel.TestingFile);
        Assert.Contains("\"play\": \"toDownload\"", File.ReadAllText(kept), StringComparison.Ordinal);

        page.Dispose();
        AddOnSettingsViewModel again = Page();
        Assert.Equal((true, 4L << 20, true, true), (again.Serve, again.Speed, again.PlayToDownload, again.Server.Running));
        again.SetServe(false);
        Assert.False(again.Server.Running);

        File.WriteAllText(kept, "{ not json");
        AddOnSettingsViewModel unread = Page();
        Assert.Equal((false, 0L, false), (unread.Serve, unread.Speed, unread.PlayToDownload));

        var none = new AddOnSettingsViewModel();
        none.Open(string.Empty);
        none.SetServe(true);
        Assert.False(none.Serve);
    }

    /// <summary>
    /// Play has each add-on group of the project as an add-on, the files it holds its catalog, and
    /// the main group's as none; its size its files' length and that of what their scenes name, until
    /// a build for this platform lists it, when it is the built add-on's. Told to the world as Play
    /// starts, every one attached, or none until downloaded at the Game panel's To Download; and none
    /// once it stops.
    /// </summary>
    [Fact]
    public void PlayHasTheProjectsAddOns()
    {
        new ProjectStamp(EngineVersion.Current) { Game = Game }.Write(_game);
        Directory.CreateDirectory(Path.Combine(Assets, "levels"));
        Directory.CreateDirectory(Path.Combine(Assets, "art"));
        File.WriteAllBytes(Path.Combine(Assets, "art", "sky.png"), new byte[5000]);
        var gallery = new SceneDocument { Entities = { new SceneEntity { Name = "Gallery" } } };
        gallery.Assets.Add(new SceneAsset { Name = "sky", Kind = SceneAssetKind.Image, Path = "art/sky.png" });
        File.WriteAllText(Path.Combine(Assets, "levels", "gallery.scene"), SceneJson.ToJson(gallery));
        File.WriteAllText(Path.Combine(Assets, "levels", "hall.scene"), SceneJson.ToJson(new SceneDocument { Entities = { new SceneEntity { Name = "Hall" } } }));
        File.WriteAllText(Path.Combine(Assets, "menu.scene"), SceneJson.ToJson(new SceneDocument()));
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("levels", new AssetAddress("levels", null, "Levels"));
        database.SetAddress("menu.scene", new AssetAddress("menu", null, AssetAddress.DefaultGroup));
        database = AssetDatabase.Open(Assets);

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _made.Add(world);
        world.SceneLoader.Database = database;
        AddOnSettingsViewModel page = Page(new Immediately(world));
        page.DatabaseOf = () => database;
        Assert.False(page.HasAddOns);
        page.Retell(playing: true);
        Assert.Empty(world.AddOns.AddOns);

        var groups = new AddressableSettings();
        groups.Add("Levels");
        groups.AddOns.Add("Levels");
        groups.Write(_game);
        File.SetLastWriteTimeUtc(AddressableSettings.FileIn(_game), DateTime.UtcNow.AddSeconds(5));
        Assert.True(page.HasAddOns);
        AddOn levels = Assert.Single(page.ProjectAddOns().AddOns);
        Assert.Equal(("Levels", "levels.abypack", string.Empty), (levels.Name, levels.File, levels.Sha256));
        Assert.Equal(new FileInfo(Path.Combine(Assets, "levels", "gallery.scene")).Length + new FileInfo(Path.Combine(Assets, "levels", "hall.scene")).Length + 5000, levels.Size);
        Assert.Equal(["levels/gallery.scene", "levels/hall.scene"], levels.Catalog.Entries.Select(entry => entry.Path));
        Assert.Equal(Game, page.ProjectAddOns().Game);

        string addOns = PackBuilder.AddOnsBeside(GameBuilder.FolderFor(_game));
        Directory.CreateDirectory(addOns);
        File.WriteAllText(Path.Combine(addOns, page.ListName), new AddOnList(Game, [new AddOn("Levels", "levels.abypack", 36_100_000, new string('a', 64))]).ToJson());
        Assert.Equal(36_100_000, Assert.Single(page.ProjectAddOns().AddOns).Size);

        page.Retell(playing: true);
        Assert.True(world.IsAttached(Assert.Single(world.AddOns.AddOns)));
        Assert.Equal("levels/gallery.scene", world.Addressed("levels/gallery.scene"));

        page.SetPlayToDownload(true);
        page.Retell(playing: true);
        Assert.False(world.IsAttached(world.AddOns.AddOns[0]));
        Assert.Null(world.Addressed("levels/gallery.scene"));
        Assert.Equal("menu.scene", world.Addressed("menu"));

        page.Retell(playing: false);
        Assert.Empty(world.AddOns.AddOns);
        Assert.Equal("levels/gallery.scene", world.Addressed("levels/gallery.scene"));
    }

    /// <summary>
    /// Play has an add-on group's string tables as an add-on for each language that has their
    /// strings, as the build makes them, a group of tables alone with no add-on of its own; played as
    /// a new player, a table's strings are left out, and with every add-on attached they are there.
    /// </summary>
    [Fact]
    public void PlayHasEachLanguagesStringsOfAnAddOnGroup()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "dialogs"));
        Directory.CreateDirectory(Path.Combine(Assets, "levels"));
        const string Talk = """{ "abyssStrings": 1, "nextId": 2, "entries": { "Hi": { "id": 1, "text": { "en": "Hi", "ru": "Здравствуй" } } } }""";
        File.WriteAllText(Path.Combine(Assets, "dialogs", "talk.strings"), Talk);
        File.WriteAllText(Path.Combine(Assets, "levels", "level.strings"), """{ "abyssStrings": 1, "nextId": 2, "entries": { "Title": { "id": 1, "text": { "en": "Caves" } } } }""");
        File.WriteAllText(Path.Combine(Assets, "levels", "gem.prefab"), SceneJson.ToJson(new SceneDocument()));
        AssetDatabase database = AssetDatabase.Open(Assets);
        database.SetAddress("dialogs/talk.strings", new AssetAddress("talk", null, "Dialogs"));
        database.SetAddress("levels", new AssetAddress("levels", null, "Levels"));
        database = AssetDatabase.Open(Assets);
        var groups = new AddressableSettings();
        groups.Add("Dialogs");
        groups.Add("Levels");
        groups.AddOns.Add("Dialogs");
        groups.AddOns.Add("Levels");
        groups.Write(_game);
        new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" }.Write(_game);

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _made.Add(world);
        AddOnSettingsViewModel page = Page(new Immediately(world));
        page.DatabaseOf = () => database;
        AddOnList list = page.ProjectAddOns();
        Assert.Equal(
            [("Dialogs (en)", "dialogs-en.abypack", "en"), ("Dialogs (ru)", "dialogs-ru.abypack", "ru"), ("Levels", "levels.abypack", null), ("Levels (en)", "levels-en.abypack", "en")],
            list.AddOns.Select(addOn => (addOn.Name, addOn.File, addOn.Language)).OrderBy(addOn => addOn.Name, StringComparer.Ordinal));
        AddOn talkRu = list.AddOns.Single(addOn => addOn.Name == "Dialogs (ru)");
        Assert.Equal(StringTable.Pack("ru", [(database.IdOf("dialogs/talk.strings"), StringTable.Parse(Talk))]).Length, talkRu.Size);
        Assert.Equal(["dialogs/talk.strings"], talkRu.Catalog.Entries.Select(entry => entry.Path));
        Assert.Equal(["levels/gem.prefab"], list.AddOns.Single(addOn => addOn.Name == "Levels").Catalog.Entries.Select(entry => entry.Path));

        Localization localization = world.Localization;
        localization.Use(LocalizationSettings.Read(_game));
        localization.UseTables([(database.IdOf("dialogs/talk.strings"), StringTable.Parse(Talk))]);
        localization.Preview(Language.Of("ru"));
        var hi = new StringKey(database.IdOf("dialogs/talk.strings"), 1, "Talk.Hi");
        page.SetPlayToDownload(true);
        page.Retell(playing: true);
        Assert.Equal("Talk.Hi", localization.Text(hi));
        page.SetPlayToDownload(false);
        page.Retell(playing: true);
        Assert.Equal("Здравствуй", localization.Text(hi));
        page.Retell(playing: false);
        Assert.Empty(world.AddOns.AddOns);
    }

    /// <summary>
    /// Build And Run starts a desktop game as it is, unless the Test Server serves and the build made
    /// add-ons, when it is told the server's address of them; a web game's page is played from the
    /// server, which starts for it whatever the Test Server says, told where its add-ons are only
    /// while it serves them; and a build with no executable starts nothing.
    /// </summary>
    [Fact]
    public async Task BuildAndRunPointsTheGameAtTheServer()
    {
        string builds = Path.Combine(_game, GameBuilder.BuildsFolder);
        string exe = Path.Combine(builds, "win64", "Game.exe");
        string page = Path.Combine(builds, "web", "index.html");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        Directory.CreateDirectory(Path.GetDirectoryName(page)!);
        File.WriteAllText(page, "<p>game</p>");
        var desktop = new GameBuilt(Path.Combine(builds, "win64"), exe, null, []);
        var web = new GameBuilt(Path.Combine(builds, "web"), page, null, []);

        AddOnSettingsViewModel addOns = Page();
        Assert.Equal((exe, (string?)null), addOns.RunOf(desktop));
        Assert.False(addOns.Server.Running);
        Assert.Null(addOns.RunOf(desktop with { Executable = null }));

        (string start, string? arguments) = addOns.RunOf(web)!.Value;
        Assert.True(addOns.Server.Running);
        Assert.Equal(($"{addOns.Server.Address}web/index.html", (string?)null), (start, arguments));
        Assert.Equal("<p>game</p>", await _client.GetStringAsync(start));

        addOns.SetServe(true);
        Assert.Equal((exe, (string?)null), addOns.RunOf(desktop));
        Directory.CreateDirectory(Path.Combine(builds, "win64-addons"));
        Directory.CreateDirectory(Path.Combine(builds, "web-addons"));
        string served = addOns.Server.Address!.ToString().TrimEnd('/');
        Assert.Equal((exe, $"--content {served}/win64-addons/"), addOns.RunOf(desktop));
        Assert.Equal(($"{served}/web/index.html?content=/web-addons/", (string?)null), addOns.RunOf(web));

        addOns.SetServe(false);
        Assert.Equal((exe, (string?)null), addOns.RunOf(desktop));
        Assert.EndsWith("/web/index.html", addOns.RunOf(web)!.Value.Start, StringComparison.Ordinal);
    }

    /// <summary>
    /// A game built for a phone is told where its add-ons are while the Test Server serves them, the
    /// server then answering the network: a device at this computer's address on it, the Simulator
    /// at this computer's own; not while it does not serve them, nor for a build that made none.
    /// </summary>
    [Fact]
    public void APhoneIsPointedAtTheServerOnTheNetwork()
    {
        string builds = Path.Combine(_game, GameBuilder.BuildsFolder);
        string app = Path.Combine(builds, "ios", "Game.app");
        Directory.CreateDirectory(app);
        var ios = new GameBuilt(Path.Combine(builds, "ios"), app, null, []);

        AddOnSettingsViewModel addOns = Page();
        addOns.SetServe(true);
        Assert.Null(addOns.ContentFor(ios, device: true));
        Directory.CreateDirectory(Path.Combine(builds, "ios-addons"));

        Assert.Equal($"{addOns.Server.Address!.ToString().TrimEnd('/')}/ios-addons/", addOns.ContentFor(ios, device: false));
        Assert.True(addOns.Server.OnNetwork);
        if (AddOnServer.ThisComputer() is { } here)
        {
            Assert.Equal($"http://{here}:{addOns.Server.Address.Port}/ios-addons/", addOns.ContentFor(ios, device: true));
        }

        addOns.SetServe(false);
        Assert.Null(addOns.ContentFor(ios, device: false));
        Assert.False(addOns.Server.Running);
    }

    private AddOnSettingsViewModel Page(IEngineGateway? engine = null)
    {
        AddOnSettingsViewModel page = engine is null ? new AddOnSettingsViewModel() : new AddOnSettingsViewModel(engine);
        _made.Add(page);
        page.Open(_game);
        return page;
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
