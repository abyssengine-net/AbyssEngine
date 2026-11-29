using System.Diagnostics;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// Strings players download: a language's strings joined from every pack mounted, the main pack's
/// and each add-on's, arriving and going as an add-on of them is attached and detached; what a
/// language still needs; and a group's add-on downloaded with its strings in the language in use.
/// </summary>
public sealed class LanguageAddOnTests : IDisposable
{
    private static readonly AssetGuid Game = new(Guid.Parse("6d2a8f1c4b9e4d7a8c3f1e5b9a7d2c40"));
    private static readonly AssetGuid Menu = new(Guid.Parse("0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b"));
    private static readonly AssetGuid Hud = new(Guid.Parse("1a2b3c4d5e6f47a8b9c0d1e2f3a4b5c6"));

    private const string MenuTable = """
        { "abyssStrings": 1, "nextId": 3, "entries": {
            "Play": { "id": 1, "text": { "en": "Play", "ru": "Играть" } },
            "Quit": { "id": 2, "text": { "en": "Quit", "ru": "Выйти" } } } }
        """;

    private const string HudTable = """
        { "abyssStrings": 1, "nextId": 2, "entries": {
            "Score": { "id": 1, "text": { "en": "Score: {score}", "ru": "Очки: {score}", "de": "Punkte: {score}" } } } }
        """;

    private static readonly StringKey Play = new(Menu, 1, "Menu.Play");
    private static readonly StringKey Score = new(Hud, 1, "Hud.Score");

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-language-add-ons-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public LanguageAddOnTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A temporary folder that outlives a test run is not a failed test.
        }
    }

    /// <summary>
    /// A built game shows the strings of every pack mounted, a language's joined from the main pack
    /// and an add-on: the menu's Russian ships, the hud's arrives with its Russian add-on, Changed
    /// raised, and goes with it; the hud's English add-on, the default's, is fallen back to; and
    /// packed strings are joined as one entry list.
    /// </summary>
    [Fact]
    public void ALanguagesStringsArriveWithTheirAddOn()
    {
        byte[] menuRu = StringTable.Pack("ru", [(Menu, StringTable.Parse(MenuTable))]);
        byte[] hudRu = StringTable.Pack("ru", [(Hud, StringTable.Parse(HudTable))]);
        byte[] joined = StringTable.Join([menuRu, hudRu]);
        Assert.Equal(StringTable.Pack("ru", [(Menu, StringTable.Parse(MenuTable)), (Hud, StringTable.Parse(HudTable))]), joined);
        Assert.Throws<FormatException>(() => StringTable.Join([menuRu, new byte[2]]));

        string main = Packed("game.abypack", ("en", [Menu]), ("ru", [Menu]));
        string hudRussian = Packed("hud-ru.abypack", ("ru", [Hud]));
        string hudEnglish = Packed("hud-en.abypack", ("en", [Hud]));
        string hudGerman = Packed("hud-de.abypack", ("de", [Hud]));

        World world = Playing();
        Localization localization = world.Localization;
        localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "ru", "de"], Default = "en" });
        world.MountPack(main);
        localization.Restring();
        localization.Preview(Language.Of("ru"));
        Assert.Equal("Играть", localization.Text(Play));
        Assert.Equal("Hud.Score", localization.Format(Score, ("score", "5")));
        Assert.Equal(["en", "ru"], localization.Strung(world.Packs[0]));

        int changed = 0;
        localization.Changed += _ => changed++;
        world.MountPack(hudRussian);
        Assert.Equal((1, "Очки: 5", "Играть"), (changed, localization.Format(Score, ("score", "5")), localization.Text(Play)));

        world.UnmountPack(hudRussian);
        Assert.Equal((2, "Hud.Score"), (changed, localization.Format(Score, ("score", "5"))));

        world.MountPack(hudEnglish);
        Assert.Equal((3, "Score: 5"), (changed, localization.Format(Score, ("score", "5"))));

        // A language no pack but its add-on holds: its strings go with it, to the default's.
        localization.Preview(Language.Of("de"));
        world.MountPack(hudGerman);
        Assert.Equal("Punkte: 5", localization.Format(Score, ("score", "5")));
        world.UnmountPack(hudGerman);
        Assert.Equal("Score: 5", localization.Format(Score, ("score", "5")));
    }

    /// <summary>
    /// As the editor plays the game as a new player, a table's strings in a language whose add-on is
    /// not attached are left out; what a language needs is its strings' add-ons, a group's once the
    /// group is attached; a group downloaded comes with its strings in the language in use, one
    /// download of both, its size theirs together, the strings shown once attached; one canceled
    /// cancels both; and the group removed takes its strings with it.
    /// </summary>
    [Fact]
    public void AGroupComesWithItsStringsInTheLanguageInUse()
    {
        World world = Playing();
        Localization localization = world.Localization;
        localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" });
        localization.UseTables([(Menu, StringTable.Parse(MenuTable)), (Hud, StringTable.Parse(HudTable))]);
        localization.Preview(Language.Of("ru"));
        Assert.Equal("Играть", localization.Text(Play));

        AddOn levels = new("Levels", "levels.abypack", 3000, string.Empty);
        AddOn levelsRu = Strings("Levels", "ru", 1000, "levels/menu.strings", Menu);
        AddOn levelsEn = Strings("Levels", "en", 900, "levels/menu.strings", Menu);
        AddOn dialogsRu = Strings("Dialogs", "ru", 500, "dialogs/hud.strings", Hud);
        AddOn dialogsEn = Strings("Dialogs", "en", 400, "dialogs/hud.strings", Hud);
        var list = new AddOnList(Game, [levels, levelsRu, levelsEn, dialogsRu, dialogsEn]);
        world.SimulateAddOns(list, attached: false, bytesPerSecond: 0);
        Assert.Equal(("Menu.Play", "Hud.Score"), (localization.Text(Play), localization.Format(Score, ("score", "5"))));
        Assert.Equal([dialogsRu], localization.AddOnsFor(Language.Of("ru")));
        Assert.Equal(4000, world.Downloads.SizeToDownload([levels]));

        AddOnDownload download = world.Downloads.Download(levels);
        Assert.Same(download, world.Downloads.Download(levels));
        Assert.Equal((AddOnDownloadState.Downloading, 4000L), (download.State, download.Size));
        Assert.Equal(AddOnDownloadState.Attached, Wait(world, download.Ended));
        Assert.Equal((4000L, 1f), (download.Received, download.Progress));
        Assert.True(world.IsAttached(levels) && world.IsAttached(levelsRu) && !world.IsAttached(levelsEn));
        Assert.Equal("Играть", localization.Text(Play));
        Assert.Equal([dialogsRu], localization.AddOnsFor(Language.Of("ru")));
        Assert.Equal([levelsEn, dialogsEn], localization.AddOnsFor(Language.Of("en")));
        Assert.Equal(AddOnDownloadState.Attached, world.Downloads.Download(levels).State);

        Assert.Equal(AddOnDownloadState.Attached, Wait(world, world.Downloads.Download(dialogsRu).Ended));
        Assert.Equal("Очки: 5", localization.Format(Score, ("score", "5")));
        Assert.Empty(localization.AddOnsFor(Language.Of("ru")));

        Assert.True(world.Downloads.Remove(levels));
        Assert.False(world.IsAttached(levels) || world.IsAttached(levelsRu));
        Assert.Equal(("Menu.Play", "Очки: 5"), (localization.Text(Play), localization.Format(Score, ("score", "5"))));

        world.SimulateAddOns(list, attached: false, bytesPerSecond: 10);
        AddOnDownload slow = world.Downloads.Download(levels);
        world.StepAsync(1f / 60f);
        slow.Cancel();
        Assert.Equal(AddOnDownloadState.Cancelled, Wait(world, slow.Ended));
        Assert.All(slow.Parts, part => Assert.Equal(AddOnDownloadState.Cancelled, part.State));

        world.SimulateAddOns(null, attached: false, bytesPerSecond: 0);
        Assert.Equal(("Играть", "Очки: 5"), (localization.Text(Play), localization.Format(Score, ("score", "5"))));
        Assert.Null(localization.StringsOf(levels));
    }

    private World Playing()
    {
        string folder = Path.Combine(_root, $"played-{_worlds.Count}");
        Directory.CreateDirectory(folder);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>A language's strings of a group's table, as the build lists them.</summary>
    private static AddOn Strings(string group, string language, long size, string table, AssetGuid id) =>
        new(AddOn.NameOf(group, language), $"{group.ToLowerInvariant()}-{language}.abypack", size, string.Empty)
        {
            Language = language,
            Group = group,
            Catalog = AssetCatalog.Parse($$"""{ "abyssCatalog": 1, "assets": [ { "path": "{{table}}", "id": "{{id}}" } ] }"""),
        };

    /// <summary>A pack holding each language's strings of the tables given.</summary>
    private string Packed(string name, params (string Language, AssetGuid[] Tables)[] languages)
    {
        string file = Path.Combine(_root, name);
        using PackWriter writer = PackWriter.Create(file, new AssetGuid(Guid.NewGuid()));
        uint part = 1000;
        foreach ((string language, AssetGuid[] tables) in languages)
        {
            IEnumerable<(AssetGuid, StringTable)> read = tables.Select(table => (table, StringTable.Parse(table == Menu ? MenuTable : HudTable)));
            writer.Add(AssetGuid.None, part++, PackEntryKind.Strings, Localization.PackedName(language), StringTable.Pack(language, read));
        }

        writer.Finish();
        return file;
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
}
