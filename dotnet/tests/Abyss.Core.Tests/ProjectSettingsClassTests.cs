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
}
