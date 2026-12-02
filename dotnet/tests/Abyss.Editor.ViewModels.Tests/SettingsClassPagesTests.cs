using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A Project Settings page for settings that are a class: its values a tree of members, a list's
/// items added, set, moved and taken away each as one change, written to its file at once and told to
/// the world; the items shown open keeping to their items as they move; undone back to no file; a
/// file that cannot be read left alone; found by a member's name.
/// </summary>
public sealed class SettingsClassPagesTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-settings-classes-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public SettingsClassPagesTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
    }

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

    private static readonly SettingsShape ItemShape = new(
        "Tests.ShopItem",
        [new SettingsMember("Name", SettingsValueKind.Text, false, false), new SettingsMember("Count", SettingsValueKind.Int, false, false)])
    {
        Start = """{"Name":"","Count":1}""",
    };

    private static readonly SettingsShape ShopShape = new(
        "Tests.Shop",
        [new SettingsMember("Items", SettingsValueKind.Object, true, false) { Object = ItemShape, Keys = "ShopItems" }, new SettingsMember("Title", SettingsValueKind.Text, false, false) { Required = true }])
    {
        Start = """{"Items":[],"Title":"Shop"}""",
    };

    /// <summary>Settings that are a class, read by hand where the generator would write their reading.</summary>
    private sealed class Shop : ISettingsData
    {
        public List<string> Names { get; } = [];

        public string Title { get; set; } = "Shop";

        public void WritePreferences(Utf8JsonWriter writer) => throw new NotSupportedException();

        public void VisitSettings(string path, Action<object, string> visit) => visit(this, path);

        public void ReadPreferences(JsonElement element)
        {
            Title = element.GetProperty("Title").GetString()!;
            Names.AddRange(element.GetProperty("Items").EnumerateArray().Select(item => item.GetProperty("Name").GetString()!));
        }
    }

    /// <summary>An editor on a world with the game open and the shop's settings registered, a capture having said so.</summary>
    private (EditorViewModel Editor, World World, SettingsPageViewModel Page) Editor()
    {
        string assets = Path.Combine(_game, "assets");
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        world.RegisterSettings<Shop>("Tests.Shop", "Shop", "shop", ShopShape);
        editor.Refresh();
        editor.Show();
        return (editor, world, Assert.Single(editor.SettingsPages.Pages));
    }

    private string FileOf => Path.Combine(_game, "settings", "shop.json");

    /// <summary>
    /// The page is the class's values, what a new one is where the project has no file. Adding an item
    /// gives the list a new one shown open; setting its name, adding another, moving it first and taking
    /// the other away are each a change, written to the file and told to the world, the item shown
    /// open moving with it; undone, the file goes back to none and the world to what a new one is.
    /// </summary>
    [Fact]
    public void AListsItemsAreAddedSetMovedAndTakenAwayAsAChangeEach()
    {
        (EditorViewModel editor, World world, SettingsPageViewModel page) = Editor();
        Assert.True(page.IsClass);
        Assert.Null(page.Text);
        Assert.Equal("""{"Items":[],"Title":"Shop"}""", page.Values!.ToJsonString());
        Assert.Equal("Name", page.MemberAt("Items/0/Name")!.Name);
        Assert.Equal(["Items", "Title"], page.FieldNames);
        Assert.Equal(["shop"], editor.SettingsPages.KeyedFiles);

        int start = editor.History.Count;
        page.Add("Items", "Items");
        Assert.Equal(start + 1, editor.History.Count);
        Assert.Equal("Undo Shop.Items", editor.History.UndoName);
        Assert.True(File.Exists(FileOf));
        Assert.Equal("""[{"Name":"","Count":1}]""", page.ValueAt("Items")!.ToJsonString());
        Assert.Equal(["Items/0"], page.Opened);

        page.Set("Items/0/Name", JsonValue.Create("Gems"), "Items.Name");
        Assert.Equal(["Gems"], world.Settings<Shop>().Names);
        page.Add("Items", "Items");
        page.Set("Items/1/Name", JsonValue.Create("Coins"), "Items.Name");
        page.Toggle("Items/0");
        Assert.Equal(["Items/1"], page.Opened);

        page.Move("Items", 1, 0, "Items");
        Assert.Equal(["Coins", "Gems"], world.Settings<Shop>().Names);
        Assert.Equal(["Items/0"], page.Opened);
        Assert.Contains("\"Coins\"", File.ReadAllText(FileOf), StringComparison.Ordinal);

        page.Remove("Items", 1, "Items");
        Assert.Equal(["Coins"], world.Settings<Shop>().Names);
        Assert.Equal(["Items/0"], page.Opened);
        Assert.Equal(start + 6, editor.History.Count);

        editor.History.Undo.Execute();
        Assert.Equal(["Coins", "Gems"], world.Settings<Shop>().Names);
        while (editor.History.Count > start)
        {
            editor.History.Undo.Execute();
        }

        Assert.False(File.Exists(FileOf));
        Assert.Empty(world.Settings<Shop>().Names);
        Assert.Equal("Shop", world.Settings<Shop>().Title);
    }

    /// <summary>
    /// The names a key can be are those of the list that makes its keys, as that list's page shows it,
    /// read from any page; none where no page's list makes them.
    /// </summary>
    [Fact]
    public void AKeysNamesAreItsListsAsItsPageShowsThem()
    {
        (EditorViewModel editor, World world, SettingsPageViewModel shop) = Editor();
        var reward = new SettingsShape("Tests.Reward", [new SettingsMember("Name", SettingsValueKind.Text, false, false) { KeyName = true }]) { Start = """{"Name":""}""" };
        var rewards = new SettingsShape("Tests.Rewards", [new SettingsMember("Rewards", SettingsValueKind.Object, true, false) { Object = reward, Keys = "Rewards" }]) { Start = """{"Rewards":[]}""" };
        world.RegisterSettings<Unread>("Tests.Rewards", "Rewards", "rewards", rewards);
        editor.Refresh();
        editor.Show();
        SettingsPageViewModel page = editor.SettingsPages.PageOf("rewards")!;
        Assert.Empty(shop.KeyNames("Rewards")!);

        page.Add("Rewards", "Rewards");
        page.Set("Rewards/0/Name", JsonValue.Create("Gems"), "Rewards.Name");
        page.Add("Rewards", "Rewards");
        page.Set("Rewards/1/Name", JsonValue.Create("NoAds"), "Rewards.Name");
        Assert.Equal(["Gems", "NoAds"], shop.KeyNames("Rewards"));
        Assert.Null(shop.KeyNames("Coins"));
    }

    /// <summary>
    /// A key in one page names an item of another page's list: checked once that list is read, though
    /// its page comes first, and checked again as the list changes.
    /// </summary>
    [Fact]
    public void AKeyIsCheckedAgainAsItsListChanges()
    {
        (EditorViewModel editor, World world, _) = Editor();
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        File.WriteAllText(Path.Combine(_game, "settings", "rewards.json"), """{"abyssSettings": 1, "fields": {"Rewards": [{"Name": "Gems"}]}}""");
        File.WriteAllText(Path.Combine(_game, "settings", "deal.json"), """{"abyssSettings": 1, "fields": {"Reward": "Gems"}}""");
        var reward = new SettingsShape("Tests.Reward", [new SettingsMember("Name", SettingsValueKind.Text, false, false) { KeyName = true }]) { Start = """{"Name":""}""" };
        world.RegisterSettings<Unread>("Tests.Rewards", "Rewards", "rewards", new SettingsShape("Tests.Rewards", [new SettingsMember("Rewards", SettingsValueKind.Object, true, false) { Object = reward, Keys = "Rewards" }]) { Start = """{"Rewards":[]}""" });
        world.RegisterSettings<Unread>("Tests.Deal", "Deal", "deal", new SettingsShape("Tests.Deal", [new SettingsMember("Reward", SettingsValueKind.Key, false, false) { KeyOf = "Rewards" }]) { Start = """{"Reward":""}""" });
        editor.Refresh();
        editor.Show();
        editor.Refresh();
        Assert.Empty(world.SettingsProblems("deal"));

        editor.SettingsPages.PageOf("rewards")!.Set("Rewards/0/Name", JsonValue.Create("Coins"), "Rewards.Name");
        Assert.Equal([new SettingsProblem("Reward", "Rewards has no Gems.")], world.SettingsProblems("deal"));
        editor.SettingsPages.PageOf("rewards")!.Set("Rewards/0/Name", JsonValue.Create("Gems"), "Rewards.Name");
        Assert.Empty(world.SettingsProblems("deal"));
    }

    /// <summary>Settings whose values these tests never read.</summary>
    private sealed class Unread : ISettingsData
    {
        public void WritePreferences(Utf8JsonWriter writer) => throw new NotSupportedException();

        public void ReadPreferences(JsonElement element)
        {
        }

        public void VisitSettings(string path, Action<object, string> visit) => visit(this, path);
    }

    /// <summary>
    /// What the world finds wrong as a page's file changes comes back with the next capture, shown at its
    /// member; while it is there it keeps Play and both builds waiting, with one line that names the
    /// page, and fixed, nothing waits.
    /// </summary>
    [Fact]
    public void ProblemsTheWorldFindsKeepPlayAndBuildsWaiting()
    {
        (EditorViewModel editor, _, SettingsPageViewModel page) = Editor();
        Assert.Empty(page.Problems);
        Assert.Null(editor.SettingsPages.Unsettled);

        page.Set("Title", JsonValue.Create(" "), "Title");
        editor.Refresh();
        editor.Refresh();
        Assert.Equal(["Required."], page.ProblemsAt("Title"));
        Assert.True(page.HasProblemsUnder("Title"));
        Assert.False(page.HasProblemsUnder("Items"));
        const string Waiting = "Fix the problems in Project Settings first: Shop (1).";
        Assert.Equal(Waiting, editor.SettingsPages.Unsettled);
        Assert.Equal(Waiting, editor.BuildSettings.Unsettled());
        Assert.False(editor.BuildSettings.CanBuild);
        Assert.Equal(Waiting, editor.CloudBuilds.Refused(editor.BuildSettings.Platform));

        page.Set("Title", JsonValue.Create("Shop"), "Title");
        editor.Refresh();
        editor.Refresh();
        Assert.Empty(page.Problems);
        Assert.Null(editor.SettingsPages.Unsettled);
        Assert.Null(editor.BuildSettings.Unsettled());
    }

    /// <summary>A file that cannot be read is said, left as it is, and the page changes nothing of it.</summary>
    [Fact]
    public void AFileThatCannotBeReadIsLeftAlone()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileOf)!);
        const string broken = """{"abyssSettings": 1, "fields": {"Items": 5}}""";
        File.WriteAllText(FileOf, broken);
        (EditorViewModel editor, _, SettingsPageViewModel page) = Editor();

        Assert.Contains("Items is no list", page.Problem, StringComparison.Ordinal);
        int start = editor.History.Count;
        page.Set("Title", JsonValue.Create("Other"), "Title");
        page.Add("Items", "Items");
        Assert.Equal(start, editor.History.Count);
        Assert.Equal(broken, File.ReadAllText(FileOf));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
