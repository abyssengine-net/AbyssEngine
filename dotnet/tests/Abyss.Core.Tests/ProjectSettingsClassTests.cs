using System.Text.Json.Nodes;

namespace Abyss.Core.Tests;

/// <summary>What a shop's item is, for settings a test's code declares.</summary>
public enum TestItemKind
{
    Small,
    Large,
}

/// <summary>Settings that are a class, as a game's or a package's would be: a list of items, a number, and text that may be none.</summary>
[ProjectSettings("Test Shop")]
public sealed partial class TestShop
{
    public List<TestShopItem> Items { get; set; } = [];

    [Range(1, 10)]
    public int Retries = 3;

    public string? Note { get; set; }
}

/// <summary>An item the shop's settings hold.</summary>
public sealed partial class TestShopItem
{
    public string Name { get; set; } = "";

    [FormerlySerializedAs("Size")]
    public TestItemKind Kind { get; set; } = TestItemKind.Large;

    public float Price = 0.5f;
}

/// <summary>Settings whose members their attributes check, and a class of rules checks past them.</summary>
[ProjectSettings("Test Catalog")]
public sealed partial class TestCatalog
{
    [Required]
    public string Title { get; set; } = "";

    [Range(0, 10)]
    public int Limit = 1;

    [Unique]
    public List<string> Tags { get; set; } = [];

    [Required]
    public List<TestCatalogEntry> Entries { get; set; } = [];
}

/// <summary>An entry the catalog holds, its id unique among the entries.</summary>
public sealed partial class TestCatalogEntry
{
    [Unique, Pattern("^[a-z_]+$")]
    public string Id { get; set; } = "";

    public int Price;
}

/// <summary>What the catalog's attributes cannot say: an entry's price within the catalog's limit, and that it says something at all.</summary>
public sealed class TestCatalogRules : SettingsRules<TestCatalog>
{
    public static bool Fail { get; set; }

    public override void Check(TestCatalog settings, SettingsProblems problems)
    {
        if (Fail)
        {
            throw new InvalidOperationException("broken on purpose");
        }

        foreach (TestCatalogEntry entry in settings.Entries.Where(entry => entry.Price > settings.Limit))
        {
            problems.Add(entry, nameof(TestCatalogEntry.Price), "Over the limit.");
        }

        if (settings.Title == "Empty")
        {
            problems.Add("Say something.");
        }
    }
}

/// <summary>What a key of the test's settings is: its name.</summary>
public sealed record TestKey(string Name);

/// <summary>Settings whose list makes keys, each named by its item's name.</summary>
[ProjectSettings("Test Keyed")]
public sealed partial class TestKeyed
{
    [Keys("TestKeys", typeof(TestKey))]
    public List<TestKeyedItem> Items { get; set; } = [];

    public List<TestGrant> Grants { get; set; } = [];
}

/// <summary>An item of the keyed list.</summary>
public sealed partial class TestKeyedItem
{
    [KeyName]
    public string Name { get; set; } = "";
}

/// <summary>An item that names one of the keyed list's keys.</summary>
public sealed partial class TestGrant
{
    public TestKey Key { get; set; } = new(string.Empty);

    public TestKey? Bonus { get; set; }
}

/// <summary>
/// Project settings that are a class: registered with what a new one is, read as their file says
/// and made again as it changes; what a file cannot say of them said, each member, and each item of
/// a list, kept as it can be; given to a game from its folders; their page and file one another's
/// as a struct's are.
/// </summary>
public sealed class ProjectSettingsClassTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-project-settings-classes-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Registered, the settings are described by their title, file and members, with no fields or bytes
    /// of a struct's, and are a new one until a file is read: the same one each time it is asked for,
    /// a new one made of what the file says once it is read, and a new one again with no file. They
    /// have no bytes, and the same class again is the registration it had.
    /// </summary>
    [Fact]
    public void TheyAreANewOneUntilAFileSaysOtherwise()
    {
        using World world = World.Create();
        SettingsType type = TestShop.Register(world);

        Assert.Same(type, Assert.Single(world.SettingsTypes()));
        Assert.Equal(("Test Shop", "settings/test-shop.json"), (type.Title, type.PathName));
        Assert.Equal((0, 0), (type.Fields.Count, type.Start.Length));
        Assert.Equal(["Items", "Retries", "Note"], type.Shape!.Members.Select(member => member.Name));
        Assert.Same(type, TestShop.Register(world));

        TestShop first = world.Settings<TestShop>();
        Assert.Equal((0, 3, null), (first.Items.Count, first.Retries, first.Note));
        Assert.Same(first, world.Settings<TestShop>());

        Assert.Empty(world.UseSettings("test-shop", """{"abyssSettings": 1, "fields": {"Items": [{"Name": "Gems", "Size": "Small", "Price": 2}], "Note": "hi"}}"""));
        TestShop read = world.Settings<TestShop>();
        Assert.NotSame(first, read);
        TestShopItem item = Assert.Single(read.Items);
        Assert.Equal(("Gems", TestItemKind.Small, 2f), (item.Name, item.Kind, item.Price));
        Assert.Equal((3, "hi"), (read.Retries, read.Note));

        world.UseSettings("test-shop", null);
        Assert.Empty(world.Settings<TestShop>().Items);
        Assert.Throws<InvalidOperationException>(() => world.SettingsBytes("test-shop"));
    }

    /// <summary>
    /// A file keeps each member it can: one it does not name is what a new one is, one renamed found
    /// by its old name, one gone passed over. A value it cannot hold is said where it is and kept as it
    /// starts: an enum's name none of its own, a number of text, an item of a list that is no object,
    /// which is a new item. The values are every member, in the class's order, and written they read
    /// back as they were.
    /// </summary>
    [Fact]
    public void AFileKeepsWhatItCanAndSaysWhatItCannot()
    {
        using World world = World.Create();
        SettingsType type = TestShop.Register(world);

        (JsonObject values, IReadOnlyList<string> problems) = ProjectSettingsFile.ReadValues(type, """
            {"abyssSettings": 1, "fields": {
              "Gone": 1,
              "Retries": "many",
              "Items": [{"Name": "A", "Kind": "Huge"}, 5, {"Size": "Small"}]
            }}
            """);

        Assert.Equal(["Items", "Retries", "Note"], values.Select(pair => pair.Key));
        Assert.Equal("""[{"Name":"A","Kind":"Large","Price":0.5},{"Name":"","Kind":"Large","Price":0.5},{"Name":"","Kind":"Small","Price":0.5}]""", values["Items"]!.ToJsonString());
        Assert.Equal((3, null), (values["Retries"]!.GetValue<long>(), values["Note"]));
        Assert.Equal(3, problems.Count);
        Assert.Contains(problems, said => said.Contains("Items[0] Kind is \"Huge\", which is none of Small, Large", StringComparison.Ordinal));
        Assert.Contains(problems, said => said.Contains("Items[1] is 5, which is no object", StringComparison.Ordinal));
        Assert.Contains(problems, said => said.Contains("Retries is \"many\", which is no whole number in range", StringComparison.Ordinal));

        string written = ProjectSettingsFile.WriteValues(type, values);
        (JsonObject again, IReadOnlyList<string> none) = ProjectSettingsFile.ReadValues(type, written);
        Assert.Empty(none);
        Assert.Equal(values.ToJsonString(), again.ToJsonString());

        Assert.Contains("version 2", Assert.Single(ProjectSettingsFile.ReadValues(type, """{"abyssSettings": 2, "fields": {}}""").Problems), StringComparison.Ordinal);
        Assert.Contains("is not JSON", Assert.Single(ProjectSettingsFile.ReadValues(type, "{ nope").Problems), StringComparison.Ordinal);
        Assert.Equal(ProjectSettingsFile.StartOf(type.Shape!).ToJsonString(), ProjectSettingsFile.ReadValues(type, null).Values.ToJsonString());
    }

    /// <summary>A game is given what its class's file says as it starts, from its folders.</summary>
    [Fact]
    public void AGameIsGivenWhatTheirFileSays()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(home, "settings"));
        File.WriteAllText(Path.Combine(home, "settings", "test-shop.json"), """{"abyssSettings": 1, "fields": {"Retries": 8}}""");

        using World world = World.Create();
        TestShop.Register(world);
        Player.UseProjectSettings(world, new PlayerStart(home, null, new BuildSettings(), new PlayerSettings()));
        Assert.Equal(8, world.Settings<TestShop>().Retries);
    }

    /// <summary>
    /// A check says what the attributes ask and the rules say, each at the member it is of: text
    /// required and blank, a list required and empty, two items sharing what is unique, text that does
    /// not match its pattern, a number out of its range, and what the rules say of an entry and of the
    /// whole. What they last found is kept, its version moved only as it changes; rules that fail are
    /// said as a problem of their own.
    /// </summary>
    [Fact]
    public void ACheckSaysWhatTheAttributesAskAndTheRulesSay()
    {
        using World world = World.Create();
        TestCatalog.Register(world);
        Assert.Equal(
            [new SettingsProblem("Title", "Required."), new SettingsProblem("Entries", "Required: add one.")],
            world.CheckSettings("test-catalog"));

        world.UseSettings("test-catalog", """
            {"abyssSettings": 1, "fields": {
              "Title": "Shop", "Limit": 3, "Tags": ["a", "b", "a"],
              "Entries": [{"Id": "gems", "Price": 2}, {"Id": "gems", "Price": 5}, {"Id": "Bad Id", "Price": 1}]
            }}
            """);
        int version = world.SettingsProblemsVersion;
        IReadOnlyList<SettingsProblem> found = world.CheckSettings("test-catalog");
        Assert.Equal(
            [
                new SettingsProblem("Tags/0", "Another item has \"a\" too."),
                new SettingsProblem("Tags/2", "Another item has \"a\" too."),
                new SettingsProblem("Entries/2/Id", "Must match ^[a-z_]+$."),
                new SettingsProblem("Entries/0/Id", "Another item has \"gems\" too."),
                new SettingsProblem("Entries/1/Id", "Another item has \"gems\" too."),
                new SettingsProblem("Entries/1/Price", "Over the limit."),
            ],
            found);
        Assert.Same(found, world.SettingsProblems("test-catalog"));
        Assert.Equal(version + 1, world.SettingsProblemsVersion);
        world.CheckSettings("test-catalog");
        Assert.Equal(version + 1, world.SettingsProblemsVersion);

        world.UseSettings("test-catalog", """{"abyssSettings": 1, "fields": {"Title": "Empty", "Limit": 11, "Entries": [{"Id": "a"}]}}""");
        Assert.Equal([new SettingsProblem("Limit", "Must be from 0 to 10."), new SettingsProblem(string.Empty, "Say something.")], world.CheckSettings("test-catalog"));

        TestCatalogRules.Fail = true;
        try
        {
            Assert.Contains(world.CheckSettings("test-catalog"), problem => problem.Path.Length == 0 && problem.Message == "TestCatalogRules could not check Test Catalog: broken on purpose");
        }
        finally
        {
            TestCatalogRules.Fail = false;
        }

        Assert.Empty(world.SettingsProblems("nobody"));
    }

    /// <summary>
    /// A list that makes keys is described as one, its items' name as what names them; and a check
    /// says a name that is none, one no key can have, a word C# keeps for itself, and one two items share.
    /// </summary>
    [Fact]
    public void AKeysNameIsCheckedAsOne()
    {
        using World world = World.Create();
        SettingsType type = TestKeyed.Register(world);
        Assert.Equal("TestKeys", type.Shape!.Members[0].Keys);
        Assert.True(type.Shape.Members[0].Object!.Members[0].KeyName);

        world.UseSettings("test-keyed", """{"abyssSettings": 1, "fields": {"Items": [{"Name": ""}, {"Name": "9lives"}, {"Name": "class"}, {"Name": "Gems"}, {"Name": "Gems"}, {"Name": "Fine_2"}]}}""");
        Assert.Equal(
            [
                new SettingsProblem("Items/0/Name", "Required: it names the key."),
                new SettingsProblem("Items/1/Name", "A key's name is letters, digits and _, not starting with a digit."),
                new SettingsProblem("Items/2/Name", "class is a word C# keeps for itself."),
                new SettingsProblem("Items/3/Name", "Another item has \"Gems\" too."),
                new SettingsProblem("Items/4/Name", "Another item has \"Gems\" too."),
            ],
            world.CheckSettings("test-keyed"));
    }

    /// <summary>
    /// A key names an item of the list that makes its class of keys: a blank one is asked for, one the
    /// list has not is said, and one no list makes said too; the world gives the list's names, and the
    /// settings read the key.
    /// </summary>
    [Fact]
    public void AKeyNamesAnItemOfItsList()
    {
        using World world = World.Create();
        SettingsType type = TestKeyed.Register(world);
        Assert.Equal((SettingsValueKind.Key, "TestKeys"), (type.Shape!.Members[1].Object!.Members[0].Kind, type.Shape.Members[1].Object!.Members[0].KeyOf));

        world.UseSettings("test-keyed", """{"abyssSettings": 1, "fields": {"Items": [{"Name": "Gems"}, {"Name": "Coins"}], "Grants": [{"Key": "Gems"}, {"Key": ""}, {"Key": "Stars"}]}}""");
        Assert.Equal(["Gems", "Coins"], world.KeyNames("TestKeys"));
        Assert.Null(world.KeyNames("Nothing"));
        Assert.Equal(
            [new SettingsProblem("Grants/1/Key", "Required: pick one of TestKeys."), new SettingsProblem("Grants/2/Key", "TestKeys has no Stars.")],
            world.CheckSettings("test-keyed"));
        Assert.Equal("Gems", world.Settings<TestKeyed>().Grants[0].Key.Name);

        var values = System.Text.Json.Nodes.JsonNode.Parse("""{"Items": [], "Grants": [{"Key": "Gems"}]}""")!.AsObject();
        Assert.Equal([new SettingsProblem("Grants/0/Key", "No list makes the keys TestKeys.")], SettingsChecks.Check(type.Shape, values, _ => null));
    }

    /// <summary>
    /// A key its type lets be left out is none where it is blank or null, which is asked of nobody, and a new one
    /// is none; one it names must still be one of the list's.
    /// </summary>
    [Fact]
    public void AKeyItsTypeLetsBeLeftOutMayBeNone()
    {
        using World world = World.Create();
        SettingsType type = TestKeyed.Register(world);
        SettingsMember bonus = type.Shape!.Members[1].Object!.Members[1];
        Assert.Equal((SettingsValueKind.Key, "TestKeys", true), (bonus.Kind, bonus.KeyOf, bonus.Nullable));
        Assert.Null(ProjectSettingsFile.NewValueOf(bonus));

        world.UseSettings("test-keyed", """
            {"abyssSettings": 1, "fields": {"Items": [{"Name": "Gems"}],
             "Grants": [{"Key": "Gems", "Bonus": "Gems"}, {"Key": "Gems", "Bonus": ""}, {"Key": "Gems", "Bonus": null}, {"Key": "Gems"}, {"Key": "Gems", "Bonus": "Stars"}]}}
            """);
        Assert.Equal([new SettingsProblem("Grants/4/Bonus", "TestKeys has no Stars.")], world.CheckSettings("test-keyed"));
        Assert.Equal(["Gems", null, null, null, "Stars"], world.Settings<TestKeyed>().Grants.Select(grant => grant.Bonus?.Name));
    }

    /// <summary>A struct's and a class's settings take their pages and files from one another, as two structs' do.</summary>
    [Fact]
    public void AStructsAndAClasssPagesAndFilesAreOneAnothers()
    {
        using World world = World.Create();
        TestPhysics.Register(world);
        var shape = new SettingsShape("A.Shop", []);

        Assert.Throws<InvalidOperationException>(() => world.RegisterSettings<TestShop>("A.Shop", "Test Physics", "elsewhere", shape));
        Assert.Throws<InvalidOperationException>(() => world.RegisterSettings<TestShop>("A.Shop", "Elsewhere", "test-physics", shape));
        Assert.Throws<ArgumentException>(() => world.RegisterSettings<TestShop>("A.Shop", "Time", "clock", shape));
        Assert.Throws<InvalidOperationException>(() => world.Settings<TestShop>());
    }

    /// <summary>
    /// Settings are told of the page theirs is under; pages under different pages may share a title,
    /// which two under one page may not, and no settings can be under their own page.
    /// </summary>
    [Fact]
    public void PagesUnderDifferentPagesMayShareATitle()
    {
        using World world = World.Create();
        TestPhysics.Register(world);

        SettingsType under = world.RegisterSettings<TestShop>("A.Shop", "Test Physics", "test-physics-shop", new SettingsShape("A.Shop", []), parent: "test-physics");
        Assert.Equal("test-physics", under.Parent);
        Assert.Null(world.SettingsTypes().Single(type => type.File == "test-physics").Parent);

        var keyed = new SettingsShape("A.Keyed", []);
        Assert.Throws<InvalidOperationException>(() => world.RegisterSettings<TestKeyed>("A.Keyed", "test physics", "other", keyed, parent: "test-physics"));
        Assert.Throws<ArgumentException>(() => world.RegisterSettings<TestKeyed>("A.Keyed", "Own", "own", keyed, parent: "own"));
        Assert.Equal("Shop Two", world.RegisterSettings<TestKeyed>("A.Keyed", "Shop Two", "shop-two", keyed, parent: "test-physics").Title);
    }
}
