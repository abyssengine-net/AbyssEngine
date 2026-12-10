using System.Diagnostics;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A built game's downloads of its add-ons from a host on this computer: the list there read as it
/// starts and kept, an add-on downloaded, checked and attached, a download cut off and gone on with,
/// one that is not the add-on refused, a newer build put in an older one's place, one taken away, and
/// what the game downloaded that no list names any more taken away.
/// </summary>
public sealed class AddOnDownloadTests : IDisposable
{
    private static readonly AssetGuid Game = new(Guid.Parse("4f1d0c9a7e2b4c6d8a1f3e5b7c9d0e2f"));
    private static readonly DateTimeOffset Shipped = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-add-on-downloads-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];
    private readonly TestHost _host = new();

    public AddOnDownloadTests()
    {
        Directory.CreateDirectory(Assets);
        foreach ((string path, string address, string group) in new[] { ("bonus/gem.prefab", "gem", "Bonus"), ("castle/tower.prefab", "tower", "Castle") })
        {
            string full = Path.Combine(Assets, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, SceneJson.ToJson(new SceneDocument { Entities = { new SceneEntity { Name = address } } }));
            AssetDatabase.Open(Assets).SetAddress(path, new AssetAddress(address, null, group));
        }
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Built => Path.Combine(_game, "build");

    private string Player => Path.Combine(_game, "player");

    private string Downloaded => Path.Combine(Player, AddOnList.FolderName);

    /// <summary>Where the host serves the add-ons of the platform the tests run on.</summary>
    private string Hosted => "/" + AddOnSettings.Platform + "/";

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        _host.Dispose();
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
    /// A game starting reads the list at its content address, which names a newer build of an add-on
    /// and one made after it shipped, and keeps it; downloads one into the player's folder, how far
    /// it got said as it goes, checked and attached, what is in it found from then on, and a second
    /// download of it ending at once; and takes it away again.
    /// </summary>
    [Fact]
    public void AnAddOnIsDownloadedCheckedAndAttached()
    {
        (AddOn bonus, AddOn castle) = Hosting();
        World world = Started();
        AddOnDownloads downloads = world.Downloads;
        Assert.True(Wait(world, downloads.Checked));
        Assert.Equal(["Bonus", "Castle"], world.AddOns.AddOns.Select(addOn => addOn.Name));
        Assert.Equal(File.ReadAllText(Path.Combine(_game, "hosted", AddOnList.FileName)), File.ReadAllText(Path.Combine(Downloaded, AddOnList.FileName)));
        Assert.Equal(bonus.Size + castle.Size, downloads.SizeToDownload([bonus, castle]));
        Assert.Empty(downloads.Updates);

        AddOnDownload download = downloads.Download(castle);
        Assert.Same(download, downloads.Download(castle));
        Assert.Equal(AddOnDownloadState.Attached, Wait(world, download.Ended));
        Assert.Equal((1f, castle.Size, null), (download.Progress, download.Received, download.Problem));
        Assert.True(world.IsAttached(castle));
        Assert.Equal("castle/tower.prefab", world.Addressed("tower"));
        Assert.True(File.Exists(Path.Combine(Downloaded, "castle.abypack")));
        Assert.False(File.Exists(Path.Combine(Downloaded, "castle.abypack.part")));
        Assert.Contains("\"castle.abypack\"", File.ReadAllText(Path.Combine(Downloaded, "downloads.json")), StringComparison.Ordinal);
        Assert.Equal(bonus.Size, downloads.SizeToDownload([bonus, castle]));

        AddOnDownload again = downloads.Download(castle);
        Assert.Equal(AddOnDownloadState.Attached, again.State);
        Assert.Single(_host.Asked, asked => asked == Hosted + "castle.abypack");

        Assert.True(downloads.Remove(castle));
        Assert.False(world.IsAttached(castle));
        Assert.False(File.Exists(Path.Combine(Downloaded, "castle.abypack")));
        Assert.Null(world.Addressed("tower"));
        Assert.False(downloads.Remove(castle));
    }

    /// <summary>
    /// A download cut off fails, keeping what arrived, and the next goes on from it by asking the
    /// host for the rest; one that is not the add-on its list names fails and keeps nothing; and one
    /// whose bytes stop arriving fails, saying so.
    /// </summary>
    [Fact]
    public void ADownloadCutOffGoesOnAndOneNotTheAddOnIsRefused()
    {
        (AddOn bonus, _) = Hosting();
        World world = Started();
        AddOnDownloads downloads = world.Downloads;
        Assert.True(Wait(world, downloads.Checked));

        _host.CutNextAfter(300);
        AddOnDownload cut = downloads.Download(bonus);
        Assert.Equal(AddOnDownloadState.Failed, Wait(world, cut.Ended));
        Assert.Contains("could not be downloaded", cut.Problem, StringComparison.Ordinal);
        Assert.Equal(300, new FileInfo(Path.Combine(Downloaded, "bonus.abypack.part")).Length);
        Assert.Equal(bonus.Size - 300, downloads.SizeToDownload([bonus]));

        AddOnDownload resumed = downloads.Download(bonus);
        Assert.NotSame(cut, resumed);
        Assert.Equal(AddOnDownloadState.Attached, Wait(world, resumed.Ended));
        Assert.Contains(Hosted + "bonus.abypack bytes=300-", _host.Asked);
        Assert.True(world.IsCurrent(bonus));

        // Another file where the castle is: as long, and not it.
        AddOn castle = world.AddOns.AddOns.Single(addOn => addOn.Name == "Castle");
        _host.Put(Hosted + "castle.abypack", new byte[castle.Size]);
        AddOnDownload wrong = downloads.Download(castle);
        Assert.Equal(AddOnDownloadState.Failed, Wait(world, wrong.Ended));
        Assert.Equal($"{new Uri(_host.Address, Hosted + "castle.abypack")} is not the add-on Castle its list names: its length or SHA-256 is another", wrong.Problem);
        Assert.False(File.Exists(Path.Combine(Downloaded, "castle.abypack.part")));
        Assert.False(world.IsAttached(castle));

        TimeSpan stall = AddOnDownloads.Stall;
        AddOnDownloads.Stall = TimeSpan.FromMilliseconds(300);
        try
        {
            _host.HangNext();
            AddOnDownload hung = downloads.Download(castle);
            Assert.Equal(AddOnDownloadState.Failed, Wait(world, hung.Ended));
            Assert.Equal($"{new Uri(_host.Address, Hosted + "castle.abypack")} stopped arriving for 0.3 s", hung.Problem);
        }
        finally
        {
            AddOnDownloads.Stall = stall;
        }

        _host.HangNext();
        AddOnDownload cancelled = downloads.Download(castle);
        cancelled.Cancel();
        Assert.Equal(AddOnDownloadState.Cancelled, Wait(world, cancelled.Ended));
        Assert.Null(cancelled.Problem);
    }

    /// <summary>
    /// An add-on the player downloaded before is attached as the game starts; the list there names a
    /// newer build, an update, which is downloaded and put in its place, one file of it left; and what
    /// the game downloaded that the list no longer names is taken away, with what a download left,
    /// and what it did not download left alone.
    /// </summary>
    [Fact]
    public void AnUpdateTakesTheOldBuildsPlaceAndWhatNoListNamesGoes()
    {
        (AddOn bonus, _) = Hosting();
        Directory.CreateDirectory(Downloaded);
        File.Copy(Path.Combine(_game, "v1", "bonus.abypack"), Path.Combine(Downloaded, "bonus.abypack"));
        File.WriteAllText(Path.Combine(Downloaded, "old.abypack"), "an add-on the list named once");
        File.WriteAllText(Path.Combine(Downloaded, "gone.abypack.part"), "half of one");
        File.WriteAllText(Path.Combine(Downloaded, "mod.abypack"), "a player's own");
        File.WriteAllText(Path.Combine(Downloaded, "downloads.json"), """{ "abyssDownloads": 1, "files": [ "bonus.abypack", "old.abypack" ] }""");

        World world = Started();
        AddOnDownloads downloads = world.Downloads;
        AddOn shipped = world.AddOns.AddOns.Single();
        Assert.True(world.IsAttached(shipped));
        Assert.True(Wait(world, downloads.Checked));
        Assert.Equal([bonus.Name], downloads.Updates.Select(addOn => addOn.Name));
        Assert.False(File.Exists(Path.Combine(Downloaded, "old.abypack")));
        Assert.False(File.Exists(Path.Combine(Downloaded, "gone.abypack.part")));
        Assert.True(File.Exists(Path.Combine(Downloaded, "mod.abypack")));

        Assert.Equal(AddOnDownloadState.Attached, Wait(world, downloads.Download(downloads.Updates[0]).Ended));
        Assert.Empty(downloads.Updates);
        Assert.True(world.IsCurrent(bonus));
        Assert.Single(world.Packs, pack => pack.Path.EndsWith("bonus.abypack", StringComparison.Ordinal));
        Assert.Equal(["bonus.abypack", "catalog.json", "downloads.json", "mod.abypack"], Directory.EnumerateFiles(Downloaded).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        using Pack now = Pack.Open(Path.Combine(Downloaded, "bonus.abypack"));
        Assert.Equal(bonus.Pack, PackStamp.Of(now)!.Value.Pack);
    }

    /// <summary>
    /// With no host to answer, the list the game has is gone by and the check ends false; a list
    /// another game's is not gone by; a list kept from the content address that is newer than the
    /// main pack's is gone by as the game starts, with no check; and a game with no address downloads
    /// nothing, saying why.
    /// </summary>
    [Fact]
    public void AGameGoesByTheListItHasWhenTheHostsCannotBe()
    {
        Hosting();
        _host.Take(Hosted + AddOnList.FileName);
        World offline = Started();
        Assert.False(Wait(offline, offline.Downloads.Checked));
        Assert.Equal(["Bonus"], offline.AddOns.AddOns.Select(addOn => addOn.Name));

        _host.Put(Hosted + AddOnList.FileName, System.Text.Encoding.UTF8.GetBytes(new AddOnList(new AssetGuid(Guid.NewGuid()), []).ToJson()));
        World others = Started();
        Assert.False(Wait(others, others.Downloads.Checked));
        Assert.Equal(["Bonus"], others.AddOns.AddOns.Select(addOn => addOn.Name));

        Directory.CreateDirectory(Downloaded);
        File.Copy(Path.Combine(_game, "hosted", AddOnList.FileName), Path.Combine(Downloaded, AddOnList.FileName));
        World kept = Started(new AddOnSettings { Address = new Uri(_host.Address, "{platform}/").ToString(), CheckOnStart = false, HashedNames = false });
        Assert.False(Wait(kept, kept.Downloads.Checked));
        Assert.Equal(["Bonus", "Castle"], kept.AddOns.AddOns.Select(addOn => addOn.Name));

        World nowhere = Started(new AddOnSettings());
        AddOnDownload none = nowhere.Downloads.Download(nowhere.AddOns.AddOns[0]);
        Assert.Equal((AddOnDownloadState.Failed, "the game has no content address to download the add-on Bonus from"), (none.State, none.Problem));
    }

    /// <summary>
    /// A game told a content address on its command line, as Build And Run starts it while the
    /// editor serves its add-ons, reads the list there in place of its settings' address, whether
    /// they check as it starts or not; one told an address that is not a whole http or https one
    /// downloads nothing.
    /// </summary>
    [Fact]
    public void AGameToldAContentAddressDownloadsFromIt()
    {
        Assert.Equal("http://127.0.0.1:8790/win64-addons/", Abyss.Core.Player.ContentNamed(["--fullscreen", "--content", "http://127.0.0.1:8790/win64-addons/"]));
        Assert.Null(Abyss.Core.Player.ContentNamed(["--content"]));
        Assert.Null(Abyss.Core.Player.ContentNamed([]));

        (_, AddOn castle) = Hosting();
        var nowhere = new AddOnSettings { Address = "https://cdn.example.invalid/{platform}/", CheckOnStart = false, HashedNames = false };
        World told = Started(nowhere, new Uri(_host.Address, AddOnSettings.Platform).ToString());
        Assert.True(Wait(told, told.Downloads.Checked));
        Assert.Equal(["Bonus", "Castle"], told.AddOns.AddOns.Select(addOn => addOn.Name));
        Assert.Equal(AddOnDownloadState.Attached, Wait(told, told.Downloads.Download(castle).Ended));
        Assert.Contains(Hosted + "castle.abypack", _host.Asked);

        World wrong = Started(nowhere, "file:///C:/addons/");
        Assert.False(Wait(wrong, wrong.Downloads.Checked));
    }

    /// <summary>
    /// Each system a game runs on names its add-ons' folder as its build's is named: a phone's own,
    /// not the desktop it is built like; this computer's as it is.
    /// </summary>
    [Fact]
    public void EachSystemReadsTheFolderItsBuildIsMadeIn()
    {
        Assert.Equal("android", AddOnSettings.PlatformOf(system => system == "android"));
        Assert.Equal("ios", AddOnSettings.PlatformOf(system => system == "ios"));
        Assert.Equal("win64", AddOnSettings.PlatformOf(system => system == "windows"));
        Assert.Equal("macos", AddOnSettings.PlatformOf(system => system == "macos"));
        Assert.Equal("linux64", AddOnSettings.PlatformOf(system => system == "linux"));
        Assert.Equal(OperatingSystem.IsWindows() ? "win64" : OperatingSystem.IsMacOS() ? "macos" : "linux64", AddOnSettings.Platform);
    }

    /// <summary>
    /// The content address as each platform and version reads it, its tokens given way to the
    /// platform's folder and the game's version; add-ons named with their hash, each version reading a
    /// list of its own, unless asked to be named plainly, when every version reads one; and what is
    /// wrong said: an address that is not a whole http or https address, or a version naming a list
    /// or the address that no file can be called.
    /// </summary>
    [Fact]
    public void TheContentAddressAndListAreReadForEachPlatformAndVersion()
    {
        var settings = new AddOnSettings { Address = " https://cdn.example.com/knight/{platform} " };
        Assert.Equal(new Uri("https://cdn.example.com/knight/win64/"), settings.AddressFor("win64", "1.2.3"));
        Assert.Equal(new Uri("https://cdn.example.com/knight/web/"), settings.AddressFor("web", "1.2.3"));        Assert.True(settings.HashedNames);
        Assert.Equal("catalog_1.2.3.json", settings.ListFor("1.2.3"));
        Assert.Null(settings.WhyNot("1.2.3-beta+2"));
        Assert.Equal("Player's Version, 1.0 beta, names its list or its address, and is no file's name: letters, digits, dots, dashes, underscores and plus signs", settings.WhyNot("1.0 beta"));
        Assert.NotNull(settings.WhyNot(".."));
        Assert.Equal(settings.ToJson(), AddOnSettings.Parse(settings.ToJson()).ToJson());

        AddOnSettings plain = AddOnSettings.Parse("""{ "abyssAddOns": 1, "checkOnStart": false, "hashedNames": false }""");
        Assert.Equal((false, false, AddOnList.FileName), (plain.CheckOnStart, plain.HashedNames, plain.ListFor("1.2.3")));
        Assert.Null(plain.WhyNot("1.0 beta"));
        plain.Address = "https://cdn.example.com/knight/{platform}/{version}/";
        Assert.Equal(new Uri("https://cdn.example.com/knight/macos/1.23.1/"), plain.AddressFor("macos", "1.23.1"));
        Assert.NotNull(plain.WhyNot("1.0 beta"));

        Assert.Null(new AddOnSettings().AddressFor("win64", "1.2.3"));
        Assert.Null(new AddOnSettings().WhyNot("1.2.3"));
        var wrong = new AddOnSettings { Address = "ftp://cdn.example.com/{platform}/" };
        Assert.Null(wrong.AddressFor("win64", "1.2.3"));
        Assert.Equal("its content address, ftp://cdn.example.com/{platform}/, is not a whole http or https address", wrong.WhyNot("1.2.3"));
        Assert.Throws<FormatException>(() => AddOnSettings.Parse("""{ "abyssAddOns": 2 }"""));
    }

    /// <summary>
    /// An add-on hosted under its hashed name is downloaded by it, and kept under its own name; a
    /// game whose settings give each version a list reads its version's, in a folder its version
    /// names; and one put beside the game by its hashed name is attached as the game starts.
    /// </summary>
    [Fact]
    public void AnAddOnHostedByItsHashIsDownloadedAndKeptByItsName()
    {
        AddOn first = Listed(Write(Path.Combine(_game, "v1", "bonus.abypack"), "Bonus", "bonus/gem.prefab"));
        AddOn castle = Listed(Write(Path.Combine(_game, "hosted", "castle.abypack"), "Castle", "castle/tower.prefab")) with { Hosted = "castle_0123456789abcdef.abypack" };
        string version = PlayerSettings.DefaultVersion;
        string hosted = $"/{AddOnSettings.Platform}/{version}/";
        _host.Put(hosted + castle.Hosted, File.ReadAllBytes(Path.Combine(_game, "hosted", "castle.abypack")));
        _host.Put(hosted + AddOnList.FileFor(version), System.Text.Encoding.UTF8.GetBytes(new AddOnList(Game, [first, castle]) { Built = Shipped.AddDays(3) }.ToJson()));
        Main(new AddOnList(Game, [first]) { Built = Shipped }, new AddOnSettings { Address = new Uri(_host.Address, "{platform}/{version}/").ToString() });

        World world = Started();
        Assert.True(Wait(world, world.Downloads.Checked));
        Assert.Contains(hosted + AddOnList.FileFor(version), _host.Asked);
        AddOn listed = world.AddOns.AddOns.Single(addOn => addOn.Name == "Castle");
        Assert.Equal("castle_0123456789abcdef.abypack", listed.Hosted);
        Assert.Equal(AddOnDownloadState.Attached, Wait(world, world.Downloads.Download(listed).Ended));
        Assert.Contains(hosted + "castle_0123456789abcdef.abypack", _host.Asked);
        Assert.True(File.Exists(Path.Combine(Downloaded, "castle.abypack")));
        Assert.False(File.Exists(Path.Combine(Downloaded, "castle_0123456789abcdef.abypack")));

        // Put beside the game as it is hosted, by a store: attached as the game starts.
        Directory.CreateDirectory(Path.Combine(Built, AddOnList.FolderName));
        File.Copy(Path.Combine(_game, "hosted", "castle.abypack"), Path.Combine(Built, AddOnList.FolderName, "castle_0123456789abcdef.abypack"));
        Main(new AddOnList(Game, [first, castle]) { Built = Shipped.AddDays(4) }, new AddOnSettings());
        Directory.Delete(Downloaded, recursive: true);
        World stored = Started();
        Assert.True(stored.IsAttached(castle));
    }

    /// <summary>
    /// The game shipped with Bonus's first build listed, and the host serving a list that names its
    /// second and a Castle made after: the main pack in <see cref="Built"/>, each build in a folder of
    /// its own. Gives the hosted builds of the two.
    /// </summary>
    private (AddOn Bonus, AddOn Castle) Hosting()
    {
        AddOn first = Listed(Write(Path.Combine(_game, "v1", "bonus.abypack"), "Bonus", "bonus/gem.prefab"));
        AddOn bonus = Listed(Write(Path.Combine(_game, "hosted", "bonus.abypack"), "Bonus", "bonus/gem.prefab"));
        AddOn castle = Listed(Write(Path.Combine(_game, "hosted", "castle.abypack"), "Castle", "castle/tower.prefab"));
        var hosted = new AddOnList(Game, [bonus, castle]) { Built = Shipped.AddDays(3) };
        File.WriteAllText(Path.Combine(_game, "hosted", AddOnList.FileName), hosted.ToJson());
        foreach (string file in Directory.EnumerateFiles(Path.Combine(_game, "hosted")))
        {
            _host.Put(Hosted + Path.GetFileName(file), File.ReadAllBytes(file));
        }

        Main(new AddOnList(Game, [first]) { Built = Shipped }, new AddOnSettings { Address = new Uri(_host.Address, "{platform}/").ToString(), HashedNames = false });
        return (bonus, castle);
    }

    /// <summary>Writes the main pack, listing <paramref name="list"/> and downloading as <paramref name="settings"/> say.</summary>
    private void Main(AddOnList list, AddOnSettings settings)
    {
        Directory.CreateDirectory(Built);
        using PackWriter writer = PackWriter.Create(Path.Combine(Built, Pack.Main), new AssetGuid(Guid.NewGuid()));
        writer.Add(AssetGuid.None, 990, PackEntryKind.Settings, PackStamp.Name, new PackStamp(Game, new AssetGuid(Guid.NewGuid()), AssetAddress.DefaultGroup).ToBytes());
        writer.Add(AssetGuid.None, 991, PackEntryKind.Settings, AddOnList.PackedName, System.Text.Encoding.UTF8.GetBytes(list.ToJson()));
        writer.Add(AssetGuid.None, 992, PackEntryKind.Settings, AddOnSettings.PathName, System.Text.Encoding.UTF8.GetBytes(settings.ToJson()));
        writer.Finish();
    }

    /// <summary>A game started from <see cref="Built"/> with the player's folder <see cref="Player"/>: its downloads begun and its add-ons on the computer attached; with other settings where given, and told a content address.</summary>
    private World Started(AddOnSettings? settings = null, string? told = null)
    {
        string folder = Path.Combine(_game, $"played-{_worlds.Count}");
        Directory.CreateDirectory(folder);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder) });
        _worlds.Add(world);
        world.Preferences.UseFolder(Player);
        PlayerStart start = Abyss.Core.Player.Plan(Built, []);
        if (settings is not null)
        {
            start = start with { AddOns = settings };
        }

        if (told is not null)
        {
            start = start with { ContentAddress = told };
        }

        world.MountPack(start.Pack!);
        Abyss.Core.Player.UseDownloads(world, start);
        Abyss.Core.Player.UseAddOns(world, start);
        return world;
    }

    /// <summary>What a task gives once it ends, the world's async code stepped meanwhile as a game's frames step it.</summary>
    private static T Wait<T>(World world, Task<T> task)
    {
        var clock = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "it did not end in 20 s");
            world.StepAsync(1f / 60f);
            Thread.Sleep(2);
        }

        world.StepAsync(1f / 60f);
        return task.Result;
    }

    /// <summary>A pack of the game's: <paramref name="group"/>'s, holding <paramref name="prefab"/> and its catalog, with an identity of its own.</summary>
    private string Write(string file, string group, string prefab)
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using World packing = World.Create();
        var id = new AssetGuid(Guid.NewGuid());
        using PackWriter writer = PackWriter.Create(file, id);
        using var image = new MemoryStream();
        SceneImage.Write(packing, SceneJson.Parse(File.ReadAllText(Path.Combine(Assets, prefab))), PrefabSource.None, image);
        writer.Add(database.IdOf(prefab), 0, PackEntryKind.Prefab, prefab, image.ToArray());
        writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, AssetCatalog.PathName, System.Text.Encoding.UTF8.GetBytes(AssetCatalog.Of(database, [prefab]).ToJson()));
        writer.Add(AssetGuid.None, 990, PackEntryKind.Settings, PackStamp.Name, new PackStamp(Game, id, group).ToBytes());
        writer.Finish();
        return file;
    }

    /// <summary>The list's entry for a pack written: its group and file, its length, SHA-256, stamp and catalog.</summary>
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
}
