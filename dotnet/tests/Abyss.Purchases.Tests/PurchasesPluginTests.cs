using Abyss.Core;

namespace Abyss.Purchases.Tests;

/// <summary>
/// The package in a world, as the editor and a built game run it: in the editor the game buys in the
/// Test Store, whose window is shown for the purchase and answers it, the purchase granted on the
/// engine thread and kept in the project's cache and the player's data; a built game with no store's
/// package sells nowhere, and says so; and Project Settings > Purchases gives the game keys and checks
/// its products.
/// </summary>
public sealed class PurchasesPluginTests : IDisposable
{
    private static readonly ProductKey Gems = new("Gems100");

    private readonly string _project = Path.Combine(Path.GetTempPath(), $"abyss-purchases-{Guid.NewGuid():N}");
    private readonly World _world;

    public PurchasesPluginTests()
    {
        Directory.CreateDirectory(Path.Combine(_project, "assets"));
        _world = World.Create();
        _world.SceneLoader.Database = AssetDatabase.Open(Path.Combine(_project, "assets"));
        PurchasesSettings.Register(_world);
        Assert.Empty(_world.UseSettings("purchases", """
            {"abyssSettings": 1, "fields": {"Products": [
                {"Name": "Gems100", "Id": "gems_100", "Kind": "Consumable", "Test": {"Title": "100 Gems", "Price": 0.99, "Currency": "USD"}},
                {"Name": "NoAds", "Id": "no_ads", "Kind": "NonConsumable", "Test": {"Title": "", "Price": 2.99, "Currency": "USD"}}]}}
            """));
        _world.Preferences.UseFolder(Path.Combine(_project, "cache", "preferences"));
    }

    public void Dispose()
    {
        _world.Dispose();
        if (Directory.Exists(_project))
        {
            Directory.Delete(_project, recursive: true);
        }
    }

    /// <summary>
    /// Playing in the editor, a purchase is made in the Test Store: its window is asked to show, and
    /// pressing Buy there grants it on the engine thread before Buy returns; the store keeps nothing of
    /// a consumable finished, and the player's data keeps that it was granted.
    /// </summary>
    [Fact]
    public async Task InTheEditorTheGameBuysInTheTestStoreWhoseWindowAnswers()
    {
        _world.Application.Start(new PlayerSettings(), "Shop", inEditor: true);
        using var editor = new Schedule(_world);
        editor.AddPlugin(new TestStorePlugin());
        using var playing = new Schedule(_world);
        playing.AddPlugin(new PurchasesPlugin());
        Purchases purchases = _world.Services.Get<Purchases>();
        int gems = 0;
        int engine = Environment.CurrentManagedThreadId;
        int? grantedOn = null;
        purchases.OnBought(purchase =>
        {
            gems += purchase.Product == Gems ? 100 : 0;
            grantedOn = Environment.CurrentManagedThreadId;
        });

        Play(playing);
        Assert.Equal("Test Store", purchases.Store);

        Task<BuyResult> buying = Task.Run(() => purchases.Buy(Gems));
        List<EditorWindowItem> shown = [];
        Step(() =>
        {
            shown.AddRange(_world.TakeEditorWindowsToShow());
            return shown.Count > 0;
        });
        EditorWindowItem window = Assert.Single(shown);
        Assert.Equal((typeof(TestStorePlugin), "Test Store"), (window.Plugin, window.Path));
        Assert.Contains(window, _world.EditorWindows);

        var pressing = new Pressing("Buy");
        Assert.True(_world.DrawEditorWindow(window, pressing, []));
        Assert.Contains("heading Buying 100 Gems", pressing.Said);
        Assert.Equal(0, gems);
        Step(() => buying.IsCompleted);

        BuyResult result = await buying;
        Assert.Equal((BuyOutcome.Bought, true), (result.Outcome, result.Granted));
        Assert.Equal(100, gems);
        Assert.Equal(engine, grantedOn);
        Assert.Contains("\"finished\"", File.ReadAllText(Path.Combine(_project, "cache", "preferences", "packages", "abyss.purchases", "granted.json")));
        Assert.Contains("\"purchases\": []", File.ReadAllText(Path.Combine(_project, "cache", TestStore.FileName)));
    }

    /// <summary>
    /// A built game sells nowhere where no store's package is for where it runs, the Test Store being
    /// the editor's: every call fails as no store.
    /// </summary>
    [Fact]
    public async Task ABuiltGameWithNoStoreForWhereItRunsSaysSo()
    {
        _world.Application.Start(new PlayerSettings(), "Shop", inEditor: false);
        using var editor = new Schedule(_world);
        editor.AddPlugin(new TestStorePlugin());
        using var playing = new Schedule(_world);
        playing.AddPlugin(new PurchasesPlugin());
        Purchases purchases = _world.Services.Get<Purchases>();
        purchases.AddStore(new FakeStore { RunsHere = false });

        Play(playing);
        Assert.Null(purchases.Store);
        Task<BuyResult> buying = purchases.Buy(Gems);
        Step(() => buying.IsCompleted);
        Assert.Equal(PurchaseError.NoStore, (await buying).Failure!.Error);
    }

    /// <summary>
    /// A game's own plugin, built after Purchases', can ask it as the game starts, before the first
    /// scene - whether the player owns No Ads, to know whether to show a banner there - and the store
    /// is picked by then: the start doesn't wait on a flow, which starts only after it.
    /// </summary>
    [Fact]
    public async Task TheGameAsksPurchasesBeforeItsFirstScene()
    {
        _world.Application.Start(new PlayerSettings(), "Shop", inEditor: false);
        using var playing = new Schedule(_world);
        playing.AddPlugin(new PurchasesPlugin());
        var store = new FakeStore { Owning = new([new OwnedProduct { Product = new ProductKey("NoAds"), ProductId = "no_ads", Kind = ProductKind.NonConsumable, TransactionId = "t1", Bought = DateTimeOffset.UnixEpoch }]) };
        _world.Services.Get<Purchases>().AddStore(store);
        string? storeAtStart = null;
        Ownership? noAds = null;
        playing.AddPlugin(new AtStart(async start =>
        {
            Purchases purchases = start.World.Services.Get<Purchases>();
            storeAtStart = purchases.Store;
            noAds = await purchases.Owns(new ProductKey("NoAds"));
        }));

        Task starting = playing.Begin(null, inEditor: false, out _);
        Step(() => starting.IsCompleted);
        await starting;
        Assert.Equal(("Fake Store", Ownership.Owned), (storeAtStart, noAds));
    }

    /// <summary>
    /// The lists give the game keys, Products and Rewards, by each one's name; each product needs a name
    /// that is a key, and an id every store takes that no other product has; and what it gives is one
    /// of the rewards, each once.
    /// </summary>
    [Fact]
    public void TheListGivesKeysAndChecksItsProducts()
    {
        Assert.Equal(
            [("purchases", "Products", "Name", "Products", typeof(ProductKey)), ("purchases", "Rewards", "Name", "Rewards", typeof(RewardKey))],
            typeof(PurchasesSettings).Assembly.GetCustomAttributes(typeof(SettingsKeysAttribute), false).Cast<SettingsKeysAttribute>()
                .Select(keys => (keys.File, keys.List, keys.KeyName, keys.Name, keys.Key)).OrderBy(keys => keys.List, StringComparer.Ordinal));
        Assert.Empty(_world.CheckSettings("purchases"));

        _world.UseSettings("purchases", """
            {"abyssSettings": 1, "fields": {"Products": [
                {"Name": "Gems100", "Id": "Gems 100"},
                {"Name": "2Gems", "Id": "gems"},
                {"Name": "Gold", "Id": "gems", "Test": {"Title": "", "Price": -1, "Currency": "usd"},
                 "Gives": [{"Reward": "Gems", "Amount": 0}, {"Reward": "Gems"}, {"Reward": "Coins"}, {"Reward": ""}]}],
             "Rewards": [{"Name": "Gems"}]}}
            """);
        IReadOnlyList<SettingsProblem> problems = _world.CheckSettings("purchases");
        Assert.Equal(
            [
                ("Products/0/Id", "Lowercase letters, digits, _ and . only, starting with a letter or a digit: what every store takes."),
                ("Products/1/Id", "Another item has \"gems\" too."),
                ("Products/1/Name", "A key's name is letters, digits and _, not starting with a digit."),
                ("Products/2/Gives/0/Amount", "Must be from 1 to 1000000000."),
                ("Products/2/Gives/0/Reward", "Another item has \"Gems\" too."),
                ("Products/2/Gives/1/Reward", "Another item has \"Gems\" too."),
                ("Products/2/Gives/2/Reward", "Rewards has no Coins."),
                ("Products/2/Gives/3/Reward", "Required: pick one of Rewards."),
                ("Products/2/Id", "Another item has \"gems\" too."),
                ("Products/2/Test/Currency", "A currency's three capital letters: USD, EUR."),
                ("Products/2/Test/Price", "Must be from 0 to 100000."),
            ],
            problems.Select(problem => (problem.Path, problem.Message)).Order());
    }

    /// <summary>Starts the game as the player and the editor do: every plugin's BeforeFirstScene, then Started.</summary>
    private void Play(Schedule playing)
    {
        Task starting = playing.Begin(null, inEditor: _world.Application.InEditor, out _);
        Step(() => starting.IsCompleted);
        playing.Started();
    }

    private void Step(Func<bool> done)
    {
        for (int frame = 0; frame < 600 && !done(); frame++)
        {
            _world.StepAsync(1f / 60f);
            Thread.Sleep(1);
        }

        Assert.True(done(), "it never happened");
    }

    /// <summary>A game's plugin whose BeforeFirstScene is <paramref name="start"/>.</summary>
    private sealed class AtStart(Func<GameStart, Task> start) : IPlugin
    {
        public void Build(Schedule schedule)
        {
        }

        public Task BeforeFirstScene(GameStart start1) => start(start1);
    }
}
