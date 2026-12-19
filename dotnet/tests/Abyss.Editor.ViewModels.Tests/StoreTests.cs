using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;
using Abyss.Tooling.Tests;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Package Manager's Store: the website's packages listed and searched, one picked shown whole, and Get or
/// Install putting it in the game through the registry, with what it needs, each file checked.
/// </summary>
/// <remarks>
/// Against a website that is a stand-in answering as the real one does, whose files are real packages' archives
/// exported into a registry of its own; the editor's registry and the game are folders each test makes.
/// </remarks>
public sealed class StoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-store-{Guid.NewGuid():N}");
    private readonly Website _website;

    public StoreTests()
    {
        Make("game/Game.csproj", "<Project />");
        Make("game/assets/textures/wall.png", "wall");
        _website = new Website(new PackageRegistry(Path.Combine(_root, "website")));
    }

    private string Game => Path.Combine(_root, "game");

    private PackageRegistry Registry => new(Path.Combine(_root, "registry")) { Signers = TestSigning.Signers };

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

    [Fact]
    public void TheStoreListsTheWebsitesPackages_SearchedOnceTypingRests_AndMoreReadsTheNextPage()
    {
        _website.Listed = [Item("acme.physics", "Acme Physics"), Item("acme.paid", "Acme Paid", price: 4.99m), Item("acme.mine", "Acme Mine", owned: true), Item("acme.gone", "Acme Gone", blocked: true)];
        _website.Pages = 2;
        StoreViewModel store = Window().Store;

        store.Open();
        Until(store, () => store.Rows.Count == 4);
        Assert.Equal(
            ["Free", "$4.99", "Owned", "Free"],
            store.Rows.Select(row => row.Price));
        Assert.Equal((4, true), (store.Count, store.HasMore));
        Assert.Contains("Sort=Downloads", _website.Query, StringComparison.Ordinal);
        Assert.Contains("Page=1", _website.Query, StringComparison.Ordinal);
        Assert.Equal("Bearer abyss_pat_ada", _website.Authorization("GET /api/v1/packages"));

        _website.Listed = [Item("acme.more", "Acme More")];
        store.More();
        Until(store, () => store.Rows.Count == 5);
        Assert.Contains("Page=2", _website.Query, StringComparison.Ordinal);
        Assert.False(store.HasMore);

        // Typed, and searched for once typing rests: the list read again from its first page.
        _website.Listed = [Item("acme.physics", "Acme Physics")];
        _website.Pages = 1;
        store.Search = "phys ";
        store.Pump();
        Assert.Equal(5, store.Rows.Count);
        Until(store, () => store.Rows.Count == 1);
        Assert.Contains("Search=phys&", _website.Query + "&", StringComparison.Ordinal);
        Assert.Contains("Page=1", _website.Query, StringComparison.Ordinal);
    }

    [Fact]
    public void AStoreThatCannotBeReached_SaysSo_AndOpensAgain()
    {
        _website.Offline = true;
        StoreViewModel store = Window().Store;
        store.Open();
        Until(store, () => store.Problem is not null);
        Assert.StartsWith("abyss.test cannot be reached", store.Problem, StringComparison.Ordinal);

        _website.Offline = false;
        _website.Listed = [Item("acme.physics", "Acme Physics")];
        store.Open();
        Until(store, () => store.Rows.Count == 1);
        Assert.Null(store.Problem);
    }

    [Fact]
    public void ThePackagePicked_IsReadWhole_ItsPublishedVersionsNewestFirst()
    {
        _website.Listed = [Item("acme.physics", "Acme Physics")];
        _website.Details["acme.physics"] = (["1.0.0", "1.10.0", "1.2.0"], ["1.5.0"], ["1.9.0"], [("acme.math", "^1.0.0")]);
        StoreViewModel store = Window().Store;
        store.Open();
        Until(store, () => store.Rows.Count == 1);

        store.Picked = "acme.physics";
        Assert.Equal("Acme Physics", store.Item?.Name);
        Until(store, () => store.Item?.Versions.Count > 0);
        Assert.Equal(["1.10.0", "1.2.0", "1.0.0"], store.Item!.Versions);
        Assert.Equal([new PackageNeedOnline("acme.math", "^1.0.0")], store.Item.Needs);
        Assert.Equal(("Get", null), (store.Action, store.WhyNot));
        Assert.Equal(new Uri("https://abyss.test/store/packages/acme.physics"), store.Page);
    }

    [Fact]
    public void GettingAFreePackage_AddsItAndWhatItNeedsToMyAssets_DownloadsThem_AndInstallsIt()
    {
        Published("acme.demo", "1.3.0", """ "dependencies": { "acme.math": "^1.0.0" } """);
        Published("acme.math", "1.0.0");
        Published("acme.math", "1.4.0");
        _website.Listed = [Item("acme.demo", "Acme Demo"), Item("acme.math", "Acme Math", version: "1.4.0")];
        PackagesViewModel window = Window();
        StoreViewModel store = window.Store;
        Pick(store, "acme.demo");

        store.Get("1.3.0");
        Assert.Equal(("acme.demo", "Getting Acme Demo 1.3.0…"), (store.Getting, store.Note));
        Until(store, () => store.Getting is null);

        Assert.Null(store.Note);
        Assert.Equal("Installed acme.demo 1.3.0, with acme.math", window.Note);
        Assert.Equal(["acme.demo", "acme.math"], _website.Acquired.Order());
        Assert.Equal(["1.3.0"], Registry.Find("acme.demo")!.Versions.Select(version => version.Version));
        Assert.Equal(["1.4.0"], Registry.Find("acme.math")!.Versions.Select(version => version.Version));
        Assert.Equal(["acme.demo", "acme.math"], window.Installed.Select(row => row.Id));
        Assert.True(File.Exists(Path.Combine(Game, "packages", "acme.math", "package.json")));
        Assert.True(store.Item!.Owned);
        Assert.Equal("1.3.0", store.Rows.Single(row => row.Id == "acme.demo").Has);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "downloads")));

        // The game has it now: In Project changes its version.
        Assert.Null(store.Action);
        Assert.Equal("The game has it, at 1.3.0: In Project changes its version.", store.WhyNot);
    }

    [Fact]
    public void WhatTheRegistryHasToDo_IsNotDownloadedAgain()
    {
        Published("acme.demo", "1.3.0", """ "dependencies": { "acme.math": "^1.0.0" } """);
        Published("acme.math", "1.4.0");
        Export(Registry, "acme.math", "1.2.0");
        _website.Listed = [Item("acme.demo", "Acme Demo", owned: true)];
        PackagesViewModel window = Window();
        StoreViewModel store = window.Store;
        Pick(store, "acme.demo");
        Assert.Equal("Install", store.Action);

        store.Get("1.3.0");
        Until(store, () => store.Getting is null);
        Assert.Equal(["acme.demo"], _website.Resolved);
        Assert.Empty(_website.Acquired);
        Assert.Equal("Installed acme.demo 1.3.0, with acme.math", window.Note);
        Assert.Equal("1.2.0", window.Installed.Single(row => row.Id == "acme.math").Version);
    }

    [Fact]
    public void APaidPackageNeeded_StopsTheGet_SayingWhy()
    {
        Published("acme.demo", "1.3.0", """ "dependencies": { "acme.engine": "^2.0.0" } """);
        Published("acme.engine", "2.0.0");
        _website.Listed = [Item("acme.demo", "Acme Demo"), Item("acme.engine", "Acme Engine", price: 19m)];
        PackagesViewModel window = Window();
        StoreViewModel store = window.Store;
        Pick(store, "acme.demo");

        store.Get("1.3.0");
        Until(store, () => store.Getting is null);
        Assert.True(store.Refused);
        Assert.Equal("Acme Demo 1.3.0 was not got: acme.demo needs Acme Engine, which costs $19.00: buy it on the website first.", store.Note);
        Assert.Null(Registry.Find("acme.demo"));
        Assert.Empty(window.Installed);

        // Kept as the note until the window says something since.
        Export(Registry, "acme.other", "1.0.0");
        window.Refresh();
        Assert.NotNull(store.Note);
        window.Picked = "acme.other";
        window.Install("1.0.0");
        Assert.Equal((null, false), (store.Note, store.Refused));
    }

    /// <summary>
    /// A download that may add nothing to My Assets, as an AI agent's, stops at a free package it needs that the
    /// account does not own, saying so: the account and the registry are as they were.
    /// </summary>
    [Fact]
    public void ADownloadThatAddsNothingToMyAssets_StopsAtAFreePackageNeeded()
    {
        Published("acme.demo", "1.3.0", """ "dependencies": { "acme.math": "^1.0.0" } """);
        Published("acme.math", "1.4.0");
        _website.Listed = [Item("acme.demo", "Acme Demo", owned: true), Item("acme.math", "Acme Math", version: "1.4.0")];
        StoreViewModel store = Window().Store;

        bool? got = null;
        store.Download("acme.demo", "1.3.0", downloaded => got = downloaded, acquires: false);
        Until(store, () => got is not null);
        Assert.False(got);
        Assert.True(store.Refused);
        Assert.Equal("acme.demo 1.3.0 was not got: acme.demo needs acme.math, which the account does not own: get it in the Package Manager first.", store.Note);
        Assert.Empty(_website.Acquired);
        Assert.Null(Registry.Find("acme.demo"));
        Assert.Null(Registry.Find("acme.math"));

        store.Download("acme.demo", "1.3.0", downloaded => got = downloaded);
        Until(store, () => store.Getting is null);
        Assert.True(got);
        Assert.Equal(["acme.math"], _website.Acquired);
    }

    [Fact]
    public void AFileNotAsTheWebsiteSaid_IsRefused_AndNothingIsInstalled()
    {
        Published("acme.demo", "1.3.0");
        _website.Listed = [Item("acme.demo", "Acme Demo", owned: true)];
        _website.Corrupt = true;
        PackagesViewModel window = Window();
        StoreViewModel store = window.Store;
        Pick(store, "acme.demo");

        store.Get("1.3.0");
        Until(store, () => store.Getting is null);
        Assert.Equal("Acme Demo 1.3.0 was not got: acme.demo-1.3.0.abypackage was not downloaded whole: it is not the file the website said.", store.Note);
        Assert.Null(Registry.Find("acme.demo"));
        Assert.Empty(window.Installed);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "downloads")));
    }

    /// <summary>
    /// A file the website did not sign, or signed with a key the editor does not trust, is refused and not kept: it
    /// comes from where files are kept, not from the website. One whose signature does not hold, too.
    /// </summary>
    [Fact]
    public void AFileTheWebsiteDidNotSign_IsRefused_AndNothingIsInstalled()
    {
        Export(_website.Files, "acme.demo", "1.3.0");
        _website.Listed = [Item("acme.demo", "Acme Demo", owned: true)];
        PackagesViewModel window = Window();
        StoreViewModel store = window.Store;
        Pick(store, "acme.demo");

        store.Get("1.3.0");
        Until(store, () => store.Getting is null);
        Assert.Equal("Acme Demo 1.3.0 was not got: The file the website gave for acme.demo 1.3.0 is not signed by the website.", store.Note);

        using var other = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        TestSigning.Sign(_website.Files.ArchiveOf("acme.demo", "1.3.0"), other);
        store.Get("1.3.0");
        Until(store, () => store.Getting is null);
        Assert.Equal($"Acme Demo 1.3.0 was not got: The file the website gave for acme.demo 1.3.0 is signed with a key this editor does not trust ({TestSigning.IdOf(other)}).", store.Note);

        // Signed by the website, then its hashes changed: the signature does not hold.
        string archive = _website.Files.ArchiveOf("acme.demo", "1.3.0");
        TestSigning.Sign(archive);
        using (var zip = System.IO.Compression.ZipFile.Open(archive, System.IO.Compression.ZipArchiveMode.Update))
        {
            using var write = new StreamWriter(zip.CreateEntry("README.md").Open());
            write.Write("# added");
        }

        string files;
        using (var zip = System.IO.Compression.ZipFile.Open(archive, System.IO.Compression.ZipArchiveMode.Update))
        {
            System.IO.Compression.ZipArchiveEntry listed = zip.GetEntry(PackageFiles.FileName)!;
            using (var read = new StreamReader(listed.Open()))
            {
                files = read.ReadToEnd();
            }

            listed.Delete();
            using var write = new StreamWriter(zip.CreateEntry(PackageFiles.FileName).Open());
            write.Write(files.Replace("\"files\": {", "\"files\": {\n    \"README.md\": \"" + PackageFiles.HashOf(new MemoryStream(Encoding.UTF8.GetBytes("# added"))) + "\",", StringComparison.Ordinal));
        }

        store.Get("1.3.0");
        Until(store, () => store.Getting is null);
        Assert.Equal("Acme Demo 1.3.0 was not got: its signature is not abyss.test's: it was changed after it was signed", store.Note);
        Assert.Null(Registry.Find("acme.demo"));
        Assert.Empty(window.Installed);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "downloads")));
    }

    [Fact]
    public void SignedOut_TheEnginesPackagesInstall_AndOthersAskToSignIn()
    {
        Published("abyss.tools", "0.3.0");
        _website.Listed = [Item("abyss.tools", "Abyss Tools", engine: true), Item("acme.demo", "Acme Demo")];
        PackagesViewModel window = Window(signedIn: false);
        StoreViewModel store = window.Store;

        Pick(store, "acme.demo");
        Assert.Equal((null, StoreViewModel.SignInFirst), (store.Action, store.WhyNot));

        Pick(store, "abyss.tools");
        Assert.Equal("Install", store.Action);
        store.Get("0.3.0");
        Until(store, () => store.Getting is null);
        Assert.Equal("Installed abyss.tools 0.3.0", window.Note);
        Assert.Null(_website.Authorization("POST /api/v1/packages/resolve"));
        Assert.Empty(_website.Acquired);
    }

    [Fact]
    public void ABlockedPaidOrUnversionedPackage_IsNotGot_SayingWhy()
    {
        _website.Listed = [Item("acme.gone", "Acme Gone", blocked: true), Item("acme.paid", "Acme Paid", price: 4.99m), Item("acme.new", "Acme New", version: null), Item("acme.bought", "Acme Bought", price: 4.99m, owned: true)];
        StoreViewModel store = Window().Store;

        Pick(store, "acme.gone");
        Assert.Equal((null, "It is blocked: nobody downloads it."), (store.Action, store.WhyNot));
        Pick(store, "acme.paid");
        Assert.Equal((null, "It costs $4.99: buy it on the website, then install it here."), (store.Action, store.WhyNot));
        Pick(store, "acme.new");
        Assert.Equal((null, "It has no version listed yet."), (store.Action, store.WhyNot));
        Pick(store, "acme.bought");
        Assert.Equal(("Install", null), (store.Action, store.WhyNot));
    }

    [Fact]
    public void TheGamesAndTheRegistrysPackages_AreSearchedByNameIdAndKeywords()
    {
        Export(Registry, "acme.rocks", "1.0.0", """ "keywords": [ "terrain", "stone" ] """);
        Export(Registry, "acme.water", "1.0.0", """ "keywords": [ "ocean" ] """);
        Export(Registry, "abyss.lights", "0.1.0");
        PackagesViewModel window = Window();
        window.Picked = "acme.rocks";
        window.Install("1.0.0");
        Assert.Equal(["acme.rocks", "acme.water"], window.MyAssets.Select(row => row.Id));

        window.Search = "STONE";
        Assert.True(window.Searching);
        Assert.Equal(["acme.rocks"], window.MyAssets.Select(row => row.Id));
        Assert.Equal(["acme.rocks"], window.Groups.SelectMany(group => group.Rows).Select(row => row.Id));

        window.Search = "acme water";
        Assert.Equal(["acme.water"], window.MyAssets.Select(row => row.Id));
        Assert.Empty(window.Groups);

        window.Search = "lights";
        Assert.Equal(["abyss.lights"], window.AbyssRegistry.Select(row => row.Id));
        Assert.Empty(window.MyAssets);

        window.Search = "  ";
        Assert.False(window.Searching);
        Assert.Equal(2, window.MyAssets.Count);
    }

    [Fact]
    public void MyAssets_ListsWhatTheAccountOwnsOnTheWebsite_AndOnePickedIsGotFromThere()
    {
        Published("acme.owned", "2.0.0");
        Export(Registry, "acme.kept", "1.0.0");
        _website.Listed = [Item("acme.owned", "Acme Owned", owned: true, version: "2.0.0")];
        _website.Assets = [Item("acme.owned", "Acme Owned", owned: true, version: "2.0.0"), Item("acme.kept", "Acme Kept", owned: true, version: "1.0.0"), Item("abyss.tools", "Abyss Tools", engine: true)];
        PackagesViewModel window = Window();
        window.View = PackageView.MyAssets;
        window.AskWebsite();
        Until(window.Store, () => window.Store.Assets.Count == 3);

        // The registry's own, and what only the website has; the engine's are under the Abyss Registry.
        Assert.Equal(
            [("acme.owned", true), ("acme.kept", false)],
            window.MyAssets.Select(row => (row.Id, row.Online)));

        window.PickOnline("acme.owned");
        Assert.Equal((null, "acme.owned"), (window.Picked, window.PickedOnline));
        Until(window.Store, () => window.Store.Item?.Versions.Count > 0);
        Assert.Equal("Install", window.Store.Action);
        window.Store.Get("2.0.0");
        Until(window.Store, () => window.Store.Getting is null);
        Assert.Equal("Installed acme.owned 2.0.0", window.Note);
        Assert.Equal(("acme.owned", false, "2.0.0"), window.MyAssets.Where(row => row.Id == "acme.owned").Select(row => (row.Id, row.Online, row.Has)).Single());

        // Another source leaves the website's pick.
        window.View = PackageView.InProject;
        Assert.Null(window.PickedOnline);

        // Signed out, what the account owns is not listed, before it is read again.
        window.Store.Account.SignOut.Execute();
        Assert.Empty(window.Store.Assets);
        Assert.DoesNotContain(window.MyAssets, row => row.Online);
    }

    [Fact]
    public void AVersionTheWebsiteHas_OlderThanTheGames_IsNoUpdate()
    {
        Export(Registry, "acme.demo", "1.3.0");
        _website.Listed = [Item("acme.demo", "Acme Demo", owned: true, version: "1.2.0")];
        _website.Details["acme.demo"] = (["1.1.0", "1.2.0"], [], [], []);
        PackagesViewModel window = Window();
        window.Picked = "acme.demo";
        window.Install("1.3.0");

        window.AskWebsite();
        Until(window.Store, () => window.Store.LatestOf("acme.demo") == "1.2.0");
        Assert.Empty(window.Updates);
        Assert.Null(window.Groups.Single().Rows.Single().Newer);
    }

    [Fact]
    public void SignedOut_MyAssetsIsTheRegistrysAlone()
    {
        Export(Registry, "acme.kept", "1.0.0");
        _website.Assets = [Item("acme.owned", "Acme Owned", owned: true)];
        PackagesViewModel window = Window(signedIn: false);
        window.AskWebsite();
        Thread.Sleep(100);
        window.Store.Pump();
        Assert.Empty(window.Store.Assets);
        Assert.Equal(["acme.kept"], window.MyAssets.Select(row => row.Id));
        Assert.Null(_website.Authorization("GET /api/v1/account/assets"));
    }

    [Fact]
    public void AVersionTheWebsiteAloneHas_IsAnUpdate_DownloadedBeforeTheGameChangesToIt()
    {
        Export(Registry, "acme.demo", "1.3.0");
        Published("acme.demo", "1.4.0");
        _website.Listed = [Item("acme.demo", "Acme Demo", owned: true, version: "1.4.0")];
        _website.Details["acme.demo"] = (["1.3.0", "1.4.0"], [], [], []);
        PackagesViewModel window = Window();
        window.Picked = "acme.demo";
        window.Install("1.3.0");
        Assert.Empty(window.Updates);

        window.AskWebsite();
        Until(window.Store, () => window.Updates.Count == 1);
        Assert.Equal(("acme.demo", "1.3.0", "1.4.0"), window.Updates.Select(row => (row.Id, row.Version, row.Newer)).Single());
        Assert.Equal("1.4.0", window.Groups.Single().Rows.Single().Newer);
        window.Picked = "acme.demo";
        Assert.Equal(["1.4.0"], window.UpdateVersions);
        Assert.True(window.NeedsDownload("1.4.0"));

        bool? got = null;
        window.Store.Download("acme.demo", "1.4.0", downloaded => got = downloaded);
        Until(window.Store, () => got is not null);
        Assert.True(got);
        Assert.Equal(["1.3.0", "1.4.0"], Registry.Find("acme.demo")!.Versions.Select(version => version.Version));
        window.Refresh();
        Assert.False(window.NeedsDownload("1.4.0"));
        window.BeginUpdate("1.4.0");
        Assert.True(window.Update(), window.Note);
        Assert.Equal("1.4.0", window.Installed.Single().Version);
        Assert.Empty(window.Updates);
    }

    [Fact]
    public void AStorePackagesIcon_IsReadFromTheWebsiteOnce_AndOneWithNoneHasNone()
    {
        _website.Icons["acme.pictured"] = File.ReadAllBytes(Logo(16));
        StoreViewModel store = Window().Store;

        Assert.Null(store.IconOf("acme.pictured"));
        Until(store, () => store.IconOf("acme.pictured") is not null);
        IconPicture icon = store.IconOf("acme.pictured")!;
        Assert.Equal((StoreViewModel.IconSize, StoreViewModel.IconSize * StoreViewModel.IconSize * 4), (icon.Size, icon.Pixels!.Length));
        Assert.Equal(255, icon.Pixels.Where((_, at) => at % 4 == 3).Max());

        Assert.Null(store.IconOf("acme.plain"));
        Until(store, () => _website.IconsAsked.Contains("acme.plain"));
        Thread.Sleep(50);
        store.Pump();
        Assert.Null(store.IconOf("acme.plain"));
        Assert.Equal(1, _website.IconsAsked.Count(id => id == "acme.pictured"));
        Assert.Equal(1, _website.IconsAsked.Count(id => id == "acme.plain"));
    }

    /// <summary>
    /// A package's README and gallery are read with it, each picture named by the version or the file it is of; a
    /// picture is downloaded from its signed address once, the first time it is shown, and one larger than the store
    /// keeps, or no picture, is said in words.
    /// </summary>
    [Fact]
    public void ThePackagePicked_HasItsReadmeAndGallery_ItsPicturesReadAsTheyAreShown()
    {
        byte[] logo = File.ReadAllBytes(Logo(16));
        _website.MediaFiles["/grid.png"] = logo;
        _website.MediaFiles["/poster.png"] = logo;
        _website.MediaFiles["/huge.png"] = new byte[16_000_001];
        _website.MediaFiles["/text.png"] = Encoding.UTF8.GetBytes("Not a picture.");
        _website.Listed = [Item("acme.trees", "Acme Trees")];
        _website.StorePages["acme.trees"] = """
            "readme":{"version":"1.2.0","text":"# Trees\n\n![Grid](docs/grid.png)\n\n![Huge](docs/huge.png)","pictures":{"docs/grid.png":"https://media.test/grid.png","docs/huge.png":"https://media.test/huge.png"}},
            "media":{"icon":null,"gallery":[
              {"kind":"Video","media":{"id":"8c1d","kind":"Video","url":"https://media.test/clip.mp4","poster":"https://media.test/poster.png","caption":"Growing","width":1920,"height":1080,"duration":12.5,"size":4000000}},
              {"kind":"Sounds","media":null,"sounds":[
                {"id":"a1","kind":"Sound","url":"https://media.test/wind.ogg","caption":"Wind","duration":61,"waveform":[0,128,300],"size":20000},
                {"id":"a2","kind":"Sound","url":"https://media.test/rain.ogg","caption":"Rain","duration":30,"size":10000}]},
              {"kind":"Picture","media":{"id":"9f00","kind":"Picture","url":"https://media.test/text.png","caption":null,"width":16,"height":16,"size":14}},
              {"kind":"Hologram","media":{"id":"77","kind":"Hologram","url":"https://media.test/what","size":1}}]}
            """;
        StoreViewModel store = Window().Store;
        Pick(store, "acme.trees");

        ShownReadme readme = store.Item!.Readme!;
        Assert.Equal(["docs/grid.png", "docs/huge.png"], readme.Document.Pictures);
        Assert.Equal(new PictureSource("acme.trees@1.2.0/docs/grid.png", Url: new Uri("https://media.test/grid.png")), readme.Pictures["docs/grid.png"]);

        IReadOnlyList<StoreGalleryEntry> gallery = store.Item.Gallery!;
        Assert.Equal(3, gallery.Count);
        Assert.Equal(
            new StoreMedia("8c1d", StoreMediaKind.Video, new Uri("https://media.test/clip.mp4"), new Uri("https://media.test/poster.png"), "Growing", 1920, 1080, 12.5, [], 4_000_000),
            gallery[0].Media! with { Waveform = [] });
        Assert.Null(gallery[1].Media);
        Assert.Equal(["Wind", "Rain"], gallery[1].Sounds.Select(sound => sound.Caption));
        Assert.Equal([0, 128, 255], gallery[1].Sounds[0].Waveform);
        Assert.Equal((StoreMediaKind.Picture, (string?)null), (gallery[2].Media!.Kind, gallery[2].Media!.Caption));

        // Read as it is first shown, and downloaded once.
        PictureSource grid = readme.Pictures["docs/grid.png"];
        Assert.Null(store.Pictures.Of(grid));
        Until(store, () => store.Pictures.Of(grid) is not null);
        ShownPicture read = store.Pictures.Of(grid)!;
        Assert.Equal((16, 16, 16 * 16 * 4, null), (read.Width, read.Height, read.Pixels!.Length, read.Problem));
        Assert.Equal(1, _website.MediaAsked.Count(path => path == "/grid.png"));
        Assert.DoesNotContain(_website.MediaAsked, path => path == "/huge.png");

        // Larger than the store keeps, or no picture: said why, and nothing of it is kept.
        PictureSource huge = readme.Pictures["docs/huge.png"];
        Until(store, () => store.Pictures.Of(huge) is not null);
        Assert.Equal((null, "huge.png is larger than the store keeps."), (store.Pictures.Of(huge)!.Pixels, store.Pictures.Of(huge)!.Problem));
        var text = new PictureSource("media:9f00", Url: gallery[2].Media!.Url);
        Until(store, () => store.Pictures.Of(text) is not null);
        Assert.NotNull(store.Pictures.Of(text)!.Problem);
        Assert.Null(store.Pictures.Of(text)!.Pixels);
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(_root, "downloads", "media")), file => file.EndsWith(".part", StringComparison.Ordinal));
        Assert.Equal(2, Directory.EnumerateFiles(Path.Combine(_root, "downloads", "media")).Count());
    }

    private static string Logo(int size, [System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "assets", "icons", "logo", $"abyss_{size}.png"));

    private PackagesViewModel Window(bool signedIn = true)
    {
        var project = new ProjectViewModel();
        string assets = Path.Combine(Game, "assets");
        project.Scan(assets, AssetDatabase.Open(assets), ["shaders", "scripts"]);
        project.PutInTrash = path =>
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else
            {
                File.Delete(path);
            }
        };
        var kept = new Kept();
        var site = new AbyssSite(new Uri("https://abyss.test"), _website);
        if (signedIn)
        {
            kept.Write(site.CredentialName, "abyss_pat_ada");
        }

        var account = new AccountViewModel(site, kept, "ADA-PC");
        account.Begin();
        var window = new PackagesViewModel(() => Registry, project, () => account);
        window.Refresh();
        window.Store.Downloads = Path.Combine(_root, "downloads");
        return window;
    }

    /// <summary>Lists the store and picks a package, read whole.</summary>
    private static void Pick(StoreViewModel store, string id)
    {
        if (store.Rows.Count == 0)
        {
            store.Open();
            Until(store, () => store.Rows.Count > 0);
        }

        store.Picked = id;
        Until(store, () => store.Item?.Versions.Count > 0 || store.Item?.LatestVersion is null);
    }

    /// <summary>A package the website has a version of: made, exported into the website's registry, and signed as the website signs it.</summary>
    private void Published(string id, string version, string fields = "")
    {
        Export(_website.Files, id, version, fields);
        TestSigning.Sign(_website.Files.ArchiveOf(id, version));
    }

    private void Export(PackageRegistry registry, string id, string version, string fields = "")
    {
        string folder = $"made/{Guid.NewGuid():N}/{id}-{version}";
        Make($"{folder}/package.json", $$"""{ "abyssPackage": 1, "id": "{{id}}", "displayName": "{{id}} made", "version": "0.0.1"{{(fields.Trim().Length > 0 ? ", " + fields : string.Empty)}} }""");
        Make($"{folder}/scripts/Code.cs", $"namespace {PackageManifest.NamespaceOf(id)};");
        registry.Export(Path.Combine(_root, folder), version);
    }

    private void Make(string path, string text)
    {
        string full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private static StoreItem Item(string id, string name, decimal? price = null, bool owned = false, bool blocked = false, bool engine = false, string? version = "1.3.0") =>
        new(id, name, $"What {name} is.", engine ? "Abyss Engine" : "Acme", engine, version, null, price, price is null ? null : "USD", owned, 12, blocked, [], []);

    /// <summary>Pumps what landed until something holds, for ten seconds at most.</summary>
    private static void Until(StoreViewModel store, Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            store.Account.Pump();
            store.Pump();
            if (done())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, "what was waited for did not happen");
            Thread.Sleep(10);
        }
    }

    private sealed class Kept : ISecretStore
    {
        private readonly ConcurrentDictionary<string, string> _kept = new();

        public string? Read(string name) => _kept.GetValueOrDefault(name);

        public void Write(string name, string secret) => _kept[name] = secret;

        public void Delete(string name) => _kept.TryRemove(name, out _);
    }

    /// <summary>The website, as far as its store goes, and where its files are kept, answering as the real ones do.</summary>
    private sealed class Website(PackageRegistry files) : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, string?> _authorization = new();

        public PackageRegistry Files { get; } = files;

        public IReadOnlyList<StoreItem> Listed { get; set; } = [];

        public IReadOnlyList<StoreItem> Assets { get; set; } = [];

        public ConcurrentDictionary<string, byte[]> Icons { get; } = new();

        public ConcurrentBag<string> IconsAsked { get; } = [];

        /// <summary>The files of store pages, by their paths at <c>media.test</c>.</summary>
        public ConcurrentDictionary<string, byte[]> MediaFiles { get; } = new();

        public ConcurrentBag<string> MediaAsked { get; } = [];

        /// <summary>What a package's details say of its README and gallery, by id: their JSON's properties.</summary>
        public ConcurrentDictionary<string, string> StorePages { get; } = new();

        public int Pages { get; set; } = 1;

        public bool Offline { get; set; }

        public bool Corrupt { get; set; }

        public ConcurrentDictionary<string, (string[] Published, string[] Unlisted, string[] Blocked, (string Id, string Range)[] Needs)> Details { get; } = new();

        public ConcurrentBag<string> Acquired { get; } = [];

        public ConcurrentBag<string> Resolved { get; } = [];

        public string Query { get; private set; } = string.Empty;

        public string? Authorization(string request) => _authorization.GetValueOrDefault(request);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri uri = request.RequestUri!;
            if (Offline)
            {
                throw new HttpRequestException("No such host is known.");
            }

            if (uri.Host == "storage.test")
            {
                byte[] bytes = await File.ReadAllBytesAsync(Files.ArchiveOf(uri.Segments[1].TrimEnd('/'), uri.Segments[2]), cancellationToken);
                if (Corrupt)
                {
                    bytes[^1] ^= 0xFF;
                }

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }

            if (uri.Host == "media.test")
            {
                MediaAsked.Add(uri.AbsolutePath);
                return MediaFiles.TryGetValue(uri.AbsolutePath, out byte[]? file)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (uri.AbsolutePath.EndsWith("/icon", StringComparison.Ordinal))
            {
                string pictured = uri.Segments[^2].TrimEnd('/');
                IconsAsked.Add(pictured);
                return Icons.TryGetValue(pictured, out byte[]? bytes)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            string key = $"{request.Method} {uri.AbsolutePath}";
            _authorization[key] = request.Headers.Authorization?.ToString();
            if (key == "GET /api/v1/account/tokens/current")
            {
                return Json("""{"id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","scopes":["Read","Acquire"],"expiresAt":"2027-10-24T00:00:00+00:00"}""");
            }

            if (key == "GET /api/v1/account/assets")
            {
                Assert.Contains("Kind=Package", uri.Query, StringComparison.Ordinal);
                return request.Headers.Authorization is null
                    ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    : Json($$"""{"items":[{{string.Join(',', Assets.Select(Asset))}}],"page":1,"pageSize":100,"totalCount":{{Assets.Count}},"totalPages":1}""");
            }

            if (key == "GET /api/v1/packages")
            {
                Query = uri.Query;
                int page = int.Parse(uri.Query.Split("Page=")[1].Split('&')[0], CultureInfo.InvariantCulture);
                return Json(Page(page));
            }

            if (key == "POST /api/v1/packages/resolve")
            {
                using JsonDocument asked = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                JsonElement wanted = asked.RootElement.GetProperty("packages")[0];
                return Json(Resolve(wanted, request.Headers.Authorization is not null));
            }

            if (request.Method == HttpMethod.Post && uri.AbsolutePath.EndsWith("/acquire", StringComparison.Ordinal))
            {
                string id = uri.Segments[^2].TrimEnd('/');
                Acquired.Add(id);
                Listed = [.. Listed.Select(item => item.Id == id ? item with { Owned = true } : item)];
                return Json($$"""{"kind":"Package","id":"{{id}}","userName":"ada","source":"Free","acquiredAt":"2026-10-24T00:00:00+00:00"}""");
            }

            if (request.Method == HttpMethod.Get && uri.AbsolutePath.StartsWith("/api/v1/packages/", StringComparison.Ordinal))
            {
                string id = uri.Segments[^1];
                return Listed.FirstOrDefault(item => item.Id == id) is { } item ? Json(Detail(item)) : new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private string Page(int page) =>
            $$"""{"items":[{{string.Join(',', Listed.Select(Summary))}}],"page":{{page}},"pageSize":50,"totalCount":{{Listed.Count}},"totalPages":{{Pages}}}""";

        private static string Summary(StoreItem item) =>
            $$"""{"id":"{{item.Id}}","displayName":"{{item.Name}}","description":"{{item.Description}}","publisher":{"name":"acme","displayName":"{{item.Publisher}}","isEngine":{{(item.ByEngine ? "true" : "false")}}},"visibility":"Public","latestVersion":{{(item.LatestVersion is { } v ? $"\"{v}\"" : "null")}},"engineRange":null,"category":null,"keywords":[],"price":{{(item.Price is { } p ? p.ToString(CultureInfo.InvariantCulture) : "null")}},"currency":{{(item.Currency is { } c ? $"\"{c}\"" : "null")}},"owned":{{(item.Owned ? "true" : "false")}},"downloadCount":12,"updatedAt":"2026-10-24T00:00:00+00:00","blocked":{{(item.Blocked ? """{"reason":"Malware"}""" : "null")}},"icon":null}""";

        private static string Asset(StoreItem item) =>
            $$"""{"kind":"Package","id":"{{item.Id}}","displayName":"{{item.Name}}","description":"{{item.Description}}","publisher":{"name":"acme","displayName":"{{item.Publisher}}","isEngine":{{(item.ByEngine ? "true" : "false")}}},"visibility":"Public","latestVersion":{{(item.LatestVersion is { } v ? $"\"{v}\"" : "null")}},"engineRange":null,"source":"Free","acquiredAt":"2026-10-24T00:00:00+00:00","role":null}""";

        private string Detail(StoreItem item)
        {
            (string[] published, string[] unlisted, string[] blocked, (string Id, string Range)[] needs) = Details.TryGetValue(item.Id, out var told)
                ? told
                : (item.LatestVersion is { } latest ? [latest] : [], [], [], []);
            IEnumerable<string> versions = published.Select(v => Version(v, "Published", false))
                .Concat(unlisted.Select(v => Version(v, "Unlisted", false)))
                .Concat(blocked.Select(v => Version(v, "Published", true)));
            string summary = Summary(item);
            string page = StorePages.TryGetValue(item.Id, out string? told2) ? told2 : """ "readme":null,"media":{"icon":null,"gallery":[]} """;
            return summary[..^1] + $$""",{{page}},"versions":[{{string.Join(',', versions)}}],"dependencies":[{{string.Join(',', needs.Select(need => $$"""{"id":"{{need.Id}}","range":"{{need.Range}}"}"""))}}]}""";

            static string Version(string version, string state, bool blocked) =>
                $$"""{"version":"{{version}}","state":"{{state}}","publishedAt":"2026-10-24T00:00:00+00:00","engineRange":null,"sizeBytes":100,"scanState":"Clean","blocked":{{(blocked ? """{"reason":"Malware"}""" : "null")}}}""";
        }

        private string Resolve(JsonElement wanted, bool signedIn)
        {
            string id = wanted.GetProperty("id").GetString()!;
            Resolved.Add(id);
            StoreItem? item = Listed.FirstOrDefault(listed => listed.Id == id);
            bool engine = id.StartsWith("abyss.", StringComparison.Ordinal);
            if (!engine && !signedIn)
            {
                return Refusal(id, "SignInNeeded", "Sign in to download it.");
            }

            if (!engine && item is not { Owned: true } && !Acquired.Contains(id))
            {
                return Refusal(id, "NotOwned", "You do not own it.");
            }

            RegisteredPackage? package = Files.Find(id);
            string? version = wanted.TryGetProperty("version", out JsonElement exact) && exact.ValueKind == JsonValueKind.String
                ? package?.Versions.FirstOrDefault(v => v.Version == exact.GetString())?.Version
                : PackageVersion.Newest(package?.Versions.Select(v => v.Version) ?? [], wanted.GetProperty("range").GetString()!);
            if (version is null)
            {
                return Refusal(id, "NoVersionInRange", "No version will do.");
            }

            string archive = Files.ArchiveOf(id, version);
            string hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(archive)));
            return $$"""[{"id":"{{id}}","version":"{{version}}","download":{"url":"https://storage.test/{{id}}/{{version}}","expiresAt":"2026-10-24T00:15:00+00:00","fileName":"{{id}}-{{version}}.abypackage","sizeBytes":{{new FileInfo(archive).Length}},"sha256":"{{hash}}"},"refusal":null}]""";

            static string Refusal(string id, string reason, string message) =>
                $$$"""[{"id":"{{{id}}}","version":null,"download":null,"refusal":{"reason":"{{{reason}}}","message":"{{{message}}}","block":null}}]""";
        }

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
