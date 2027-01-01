using System.Text.Json.Nodes;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's interface as it plays: a UI document named by a UI Document shown apart from the scene,
/// its class made and told, its elements found by the identities the document gave them, its text
/// read and written, its button heard, and all of it gone as the component goes or the game stops.
/// </summary>
public sealed class UiDocumentTests : IDisposable
{
    private const string MenuPath = "ui/main menu.ui";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ui-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiDocumentTests() => Directory.CreateDirectory(Path.Combine(_root, "ui"));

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
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A game's world with its assets' database, as a game played from its folders has.</summary>
    private World Game()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        return world;
    }

    /// <summary>One frame of a game: its loads, its code between frames, Bevy's frame and the C# end of it.</summary>
    private static void Frame(World world)
    {
        world.SceneLoader.Step();
        world.StepAsync(1f / 60f);
        world.RunBevyFrame();
        world.Tick();
    }

    private static void Until(World world, Func<bool> done)
    {
        for (int frame = 0; frame < 2_000 && !done(); frame++)
        {
            Frame(world);
            Thread.Sleep(1);
        }

        Assert.True(done(), "it never happened");
    }

    private static string Written(SceneDocument document)
    {
        using var buffer = new MemoryStream();
        SceneJson.Write(document, buffer);
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>An entity carrying a UI Document naming <paramref name="document"/>, built as a scene builds one.</summary>
    private static ulong ShowOn(World world, string document)
    {
        AssetGuid id = world.SceneLoader.Database!.IdOf(document);
        SceneDocument scene = SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Main Camera", "components": { "UiDocument": { "document": { "ui": "{{document}}", "guid": "{{id}}" }, "sort_order": 2 } } }
              ]
            }
            """);
        return SceneFile.Apply(world, scene).Entities[0];
    }

    /// <summary>A class whose handler awaits work done elsewhere, and says the thread it came back on.</summary>
    private sealed class Waiter(ulong rootId) : UiView
    {
        public int? Came { get; set; }

        public bool Waiting { get; set; }

        public UiElement ElementOf(ulong id) => Element(id);

        protected override ulong RootId => rootId;

        protected internal override void Dispatch(ulong element, UiEventKind kind, float value) => _ = Wait();

        private async Task Wait()
        {
            Waiting = true;
            await Task.Run(() => Thread.Sleep(5));
            Came = Environment.CurrentManagedThreadId;
        }
    }

    /// <summary>What the build would write half of: a class that hears its document.</summary>
    private sealed class Menu(ulong rootId = 0) : UiView
    {
        public List<(ulong Element, UiEventKind Kind)> Heard { get; } = [];

        public int ShownTimes { get; private set; }

        public int HiddenTimes { get; private set; }

        public UiElement ElementOf(ulong id) => Element(id);

        protected override ulong RootId => rootId;

        protected internal override void Dispatch(ulong element, UiEventKind kind, float value) => Heard.Add((element, kind));

        protected internal override void Shown() => ShownTimes++;

        protected internal override void Hidden() => HiddenTimes++;
    }

    /// <summary>
    /// A new document is a column holding its title and a Play button, its class named for its file
    /// in capitals word by word, and it follows a rename while it is still the one the old name gave.
    /// </summary>
    [Fact]
    public void ANewDocumentIsNamedForItsFile()
    {
        SceneDocument made = SceneJson.Parse(UiDocumentFiles.New(MenuPath));
        Assert.Equal("MainMenuView", made.UiClass);
        Assert.Equal(["Screen", "Title", "Play", "Label"], made.Entities.Select(entity => entity.Name));
        Assert.Equal("MainMenuView", SceneJson.Parse(Written(made)).UiClass);
        Assert.Null(SceneJson.Parse(Written(new SceneDocument())).UiClass);

        Assert.Equal("HudView", UiDocumentFiles.ClassFor("ui/hud.ui"));
        Assert.Equal("_3DOptionsView", UiDocumentFiles.ClassFor("3D options.ui"));
        Assert.Equal("ClassView", UiDocumentFiles.ClassFor("class.ui"));
        Assert.Equal("SettingsView", UiDocumentFiles.ClassFor("ui/settings view.ui"));
        Assert.Equal("ViewView", UiDocumentFiles.ClassFor("view.ui"));
        Assert.Equal(("SettingsView", "SettingsView"), (UiDocumentFiles.Viewed("Settings"), UiDocumentFiles.Viewed("SettingsView")));
        Assert.Equal([false, true, false, false], new[] { "Settings", "SettingsView", "View", "class" }.Select(UiDocumentFiles.IsClassName));
        Assert.Equal("PauseMenuView", UiDocumentFiles.ClassOnRename("ui/main menu.ui", "ui/pause menu.ui", "MainMenuView"));
        Assert.Equal("ChosenView", UiDocumentFiles.ClassOnRename("ui/main menu.ui", "ui/pause menu.ui", "ChosenView"));
        Assert.True(UiDocumentFiles.Is("ui/MENU.UI"));
        Assert.False(UiDocumentFiles.Is("ui/menu.uss"));
    }

    /// <summary>
    /// An element localized every frame, as a counter's code does with nothing kept of its own, makes
    /// nothing and moves nothing while its number stays the same: no garbage, and no chunk a system holds
    /// made stale. A new number is written at once, in place, and the language changed fills it again.
    /// </summary>
    [Fact]
    public void AnElementLocalizedEveryFrameMakesNothing()
    {
        AssetGuid table = new(Guid.Parse("0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b"));
        string menu = UiDocumentFiles.New(MenuPath);
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), menu);
        SceneDocument written = SceneJson.Parse(menu);
        ulong Id(string name) => written.Entities.Single(entity => entity.Name == name).Id!.Value;

        const string Strings = """
            { "abyssStrings": 1, "nextId": 2, "entries": {
              "Coins": { "id": 1, "text": { "en": "Coins: {count}", "ru": "Монеты: {count}" } }
            } }
            """;
        World world = Game();
        world.Localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" });
        world.Localization.UseTables([(table, StringTable.Parse(Strings))]);
        Menu? made = null;
        world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Menu(Id("Screen")));
        ShowOn(world, MenuPath);
        Until(world, () => made is { Root: not 0 } && world.Ui.ShownCount == 1);
        Frame(world);

        UiElement label = made!.ElementOf(Id("Label"));
        var coins = new StringKey(table, 1, "Hud.Coins");
        int count = 1234;
        label.Localize(coins, ("count", count));
        Assert.Equal("Coins: 1,234", label.Text);
        Frame(world);

        ulong version = world.Version;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 50; frame++)
        {
            label.Localize(coins, ("count", count));
            label.Localize(new LocalizedText(coins, new LocalizedArgument("count", count)));
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(version, world.Version);
        label.Localize(new LocalizedText(coins, new LocalizedArgument("count", 4321)));
        Assert.Equal("Coins: 4,321", label.Text);
        label.Localize(coins, ("count", count));

        label.Localize(coins, ("count", count + 1));
        Assert.Equal("Coins: 1,235", label.Text);
        Assert.Equal(version, world.Version);

        world.Localization.Preview(Language.Of("ru"));
        label.Localize(coins, ("count", count + 1));
        Assert.Equal($"Монеты: 1{(char)0xA0}235", label.Text);
    }

    /// <summary>
    /// A document whose title names a string of the game's shows it in the player's language, and
    /// again as it changes; code makes an element's text a string, filled with its arguments, and
    /// gives it text of its own again.
    /// </summary>
    [Fact]
    public void AnElementSaysAStringOfTheGamesInThePlayersLanguage()
    {
        AssetGuid table = new(Guid.Parse("0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b"));
        string menu = UiDocumentFiles.New(MenuPath).Replace(
            "\"Text\": \"My Game\",",
            $$"""
            "Text": "My Game", "LocalizedText": { "table": "{{table}}", "entry": 1, "name": "Menu.Play" },
            """,
            StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), menu);
        SceneDocument written = SceneJson.Parse(menu);
        ulong Id(string name) => written.Entities.Single(entity => entity.Name == name).Id!.Value;

        const string Strings = """
            { "abyssStrings": 1, "nextId": 3, "entries": {
              "Play": { "id": 1, "text": { "en": "Play", "ru": "Играть" } },
              "Coins": { "id": 2, "plural": "count", "text": {
                "en": { "one": "{count} coin", "other": "{count} coins" },
                "ru": { "one": "{count} монета", "few": "{count} монеты", "many": "{count} монет", "other": "{count} монеты" } } }
            } }
            """;
        World world = Game();
        world.Localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" });
        world.Localization.UseTables([(table, StringTable.Parse(Strings))]);
        world.Localization.Preview(Language.Of("ru"));
        Menu? made = null;
        world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Menu(Id("Screen")));
        ShowOn(world, MenuPath);
        Until(world, () => made is { Root: not 0 } && world.Ui.ShownCount == 1);
        Frame(world);

        UiElement title = made!.ElementOf(Id("Title"));
        Assert.Equal("Играть", title.Text);
        world.Localization.Preview(Language.Of("en"));
        Frame(world);
        Assert.Equal("Play", title.Text);

        UiElement label = made.ElementOf(Id("Label"));
        var coins = new StringKey(table, 2, "Menu.Coins");
        label.Localize(coins, ("count", 3));
        Assert.Equal("3 coins", label.Text);
        world.Localization.Preview(Language.Of("ru"));
        Frame(world);
        Assert.Equal(("Играть", "3 монеты"), (title.Text, label.Text));
        label.Localize(coins, ("count", 5));
        Assert.Equal("5 монет", label.Text);

        label.Text = "Gold";
        world.Localization.Preview(Language.Of("en"));
        Frame(world);
        Assert.Equal(("Play", "Gold"), (title.Text, label.Text));

        // Packed as a built game packs it, its image read out of the pack, the title says the string too.
        AssetGuid menuId = world.SceneLoader.Database!.IdOf(MenuPath);
        string pack = Path.Combine(_root, Pack.Main);
        using (World packing = World.Create())
        using (PackWriter writer = PackWriter.Create(pack))
        {
            packing.Transform();
            using var image = new MemoryStream();
            SceneImage.Write(packing, SceneJson.Parse(menu), PrefabSource.None, image);
            writer.Add(menuId, 0, PackEntryKind.Prefab, MenuPath, image.ToArray());
            AssetCatalog catalog = AssetCatalog.Of(world.SceneLoader.Database, [MenuPath]);
            writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, AssetCatalog.PathName, System.Text.Encoding.UTF8.GetBytes(catalog.ToJson()));
            writer.Finish();
        }

        string empty = Path.Combine(_root, "player");
        Directory.CreateDirectory(empty);
        World built = World.Create(new WorldSetup { Assets = new AssetSetup(empty) });
        _worlds.Add(built);
        built.Transform();
        built.GlobalTransform();
        built.MountPack(pack);
        built.Localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "ru"], Default = "en" });
        built.Localization.UseTables([(table, StringTable.Parse(Strings))]);
        built.Localization.Preview(Language.Of("ru"));
        Menu? shown = null;
        built.Ui.Register(menuId, () => shown = new Menu(Id("Screen")));
        SceneFile.Apply(built, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Main Camera", "components": { "UiDocument": { "document": { "ui": "{{MenuPath}}", "guid": "{{menuId}}" } } } }
              ]
            }
            """));
        Until(built, () => shown is { Root: not 0 } && built.Ui.ShownCount == 1);
        Frame(built);
        Assert.Equal("Играть", shown!.ElementOf(Id("Title")).Text);

        // No longer localized, the title says what its document wrote, found by its entity too.
        world.Ui.ElementOf(title.Entity).Unlocalize();
        Assert.Equal("My Game", title.Text);
        world.Localization.Preview(Language.Of("ru"));
        Frame(world);
        Assert.Equal("My Game", title.Text);
    }

    /// <summary>
    /// Named by a UI Document, a document is shown as the game plays: its class made and told so,
    /// its elements found by their identities, its text read and written, kept out of the scene's
    /// hierarchy, its button pressed from the keyboard and heard - the class told and the element
    /// saying so for the step - shown afresh, a new class made, where something despawned it while
    /// its UI Document still names it, and all of it gone, the class told, as the component goes.
    /// </summary>
    [Fact]
    public void ADocumentIsShownAsTheGamePlaysAndItsButtonHeard()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        SceneDocument written = SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "ui", "main menu.ui")));
        ulong Id(string name) => written.Entities.Single(entity => entity.Name == name).Id!.Value;

        World world = Game();
        Menu? made = null;
        world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Menu(Id("Screen")));
        ulong owner = ShowOn(world, MenuPath);

        Until(world, () => made is { Root: not 0 } && world.Ui.ShownCount == 1);
        Assert.Equal(owner, made!.Owner);
        Assert.Equal(1, made.ShownTimes);
        Assert.Same(made, world.Ui.Find<Menu>());

        Assert.Equal("My Game", made.ElementOf(Id("Title")).Text);
        Assert.Same(made.ElementOf(Id("Title")), made.ElementOf(Id("Title")));
        Assert.Equal(made.Root, made.ElementOf(Id("Screen")).Entity);
        made.ElementOf(Id("Label")).Text = "Start";
        Assert.Equal("Start", made.ElementOf(Id("Label")).Text);

        // Text written as an interpolated string, a span or UTF-8, with formats, alignment and
        // more than its buffer starts with; and every frame's of it making no garbage.
        UiElement label = made.ElementOf(Id("Label"));
        int score = 1250;
        double seconds = 3.25;
        label.SetText($"Score: {score} in {seconds:F1} s");
        Assert.Equal($"Score: {score} in {seconds:F1} s", label.Text);
        label.SetText($"[{score,6}|{"left",-6}|{'é'}]");
        Assert.Equal("[  1250|left  |é]", label.Text);
        string longer = new('x', 3000);
        label.SetText($"{longer}{score}");
        Assert.Equal(longer + "1250", label.Text);
        label.SetText("Привет".AsSpan());
        Assert.Equal("Привет", label.Text);
        label.SetText("Go"u8);
        Assert.Equal("Go", label.Text);
        Assert.Throws<Abyss.Native.AbyssException>(() => label.SetText([0xFF, 0xFE]));
        Assert.Throws<InvalidOperationException>(() => made.ElementOf(12345).SetText($"{score}"));

        for (int frame = 0; frame < 3; frame++)
        {
            label.SetText($"Score: {frame} in {seconds:F1} s");
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 100; frame++)
        {
            label.SetText($"Score: {frame} in {seconds:F1} s");
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal($"Score: 99 in {seconds:F1} s", label.Text);
        Assert.False(made.ElementOf(12345).Exists);
        Assert.False(new Menu().ElementOf(Id("Title")).Exists);
        Assert.Equal(string.Empty, made.ElementOf(Id("Play")).Text);

        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int listed = world.Entities(0, rows, out _);
        EntityRow root = rows.Take(listed).Single(row => row.Id == made.Root);
        Assert.True((root.Flags & EntityKind.Ui) != 0, "the document's, not the scene's");

        UiElement play = made.ElementOf(Id("Play"));
        play.Focus();
        Assert.True(play.Focused);
        Assert.False(made.ElementOf(Id("Title")).Focused);
        play.SimulateClick();
        Until(world, () => made.Heard.Count > 0);
        Assert.Equal([(Id("Play"), UiEventKind.Clicked)], made.Heard);
        Assert.True(play.WasClicked, "for the step it was heard in");
        Frame(world);
        Assert.False(play.WasClicked);

        Menu first = made;
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(first.Root);
        world.Apply(commands);
        Until(world, () => !ReferenceEquals(made, first) && made.Root != 0);
        Assert.Equal(1, first.HiddenTimes);
        Assert.NotEqual(first.Root, made.Root);
        Assert.Equal(1, world.Ui.ShownCount);

        world.RemoveComponent(owner, world.ComponentByName("UiDocument")!.Value);
        Until(world, () => made.HiddenTimes == 1);
        Assert.Equal(0, world.Ui.ShownCount);
        Assert.Null(world.Ui.Find<Menu>());
    }

    /// <summary>
    /// What a document's class awaits as it hears its document comes back to the engine thread
    /// between frames while its game plays, as a flow's code does; and never once the game stopped.
    /// </summary>
    /// <summary>
    /// A text given tags reads back as written, tags and all, though the engine shows them as
    /// formatting; with no typewriter it is all shown, and asking it to reveal itself changes
    /// nothing but the world's version, which the world reads again; an element that is not there
    /// is as good as revealed.
    /// </summary>
    [Fact]
    public void ATextsTagsReadBackAsWrittenAndATextWithNoTypewriterIsRevealed()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        SceneDocument written = SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "ui", "main menu.ui")));
        ulong Id(string name) => written.Entities.Single(entity => entity.Name == name).Id!.Value;

        World world = Game();
        Menu? made = null;
        world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Menu(Id("Screen")));
        ShowOn(world, MenuPath);
        Until(world, () => made is { Root: not 0 } && world.Ui.ShownCount == 1);

        UiElement label = made!.ElementOf(Id("Label"));
        label.SetText("Press <b>Space</b> to <wave speed=2>jump</wave>");
        Frame(world);
        Assert.Equal("Press <b>Space</b> to <wave speed=2>jump</wave>", label.Text);
        Assert.True(label.TextRevealed);
        label.RevealText();
        ulong known = world.Version;
        world.RefreshVersion();
        Assert.Equal(known, world.Version);
        Frame(world);
        Assert.True(label.TextRevealed);
        Assert.False(label.WasTextRevealed);
        Assert.Equal("Press <b>Space</b> to <wave speed=2>jump</wave>", label.Text);

        UiElement gone = made.ElementOf(12345);
        Assert.True(gone.TextRevealed);
        Assert.False(gone.WasTextRevealed);
        gone.RevealText();
    }

    [Fact]
    public void AHandlersAwaitComesBackToTheEngineThreadWhileTheGamePlays()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        SceneDocument written = SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "ui", "main menu.ui")));
        ulong Id(string name) => written.Entities.Single(entity => entity.Name == name).Id!.Value;

        World world = Game();
        using var schedule = new Schedule(world);
        _ = schedule.Begin(null, inEditor: false, out _);
        Waiter? made = null;
        world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Waiter(Id("Screen")));
        ShowOn(world, MenuPath);
        Until(world, () => made is { Root: not 0 });

        int engine = Environment.CurrentManagedThreadId;
        made!.ElementOf(Id("Play")).SimulateClick();
        Until(world, () => made.Came is not null);
        Assert.Equal(engine, made.Came);

        made.Came = null;
        made.Waiting = false;
        made.ElementOf(Id("Play")).SimulateClick();
        Until(world, () => made.Waiting);
        schedule.Stop();
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(world);
            Thread.Sleep(1);
        }

        Assert.Null(made.Came);
    }

    /// <summary>
    /// Several entities showing one document each have a class of their own, found by the entity:
    /// none for an entity showing another document's class, nor for one showing nothing, nor once
    /// its UI Document goes.
    /// </summary>
    [Fact]
    public void EachEntitysDocumentIsFoundByTheEntity()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        File.WriteAllText(Path.Combine(_root, "ui", "hud.ui"), UiDocumentFiles.New("ui/hud.ui"));
        World world = Game();
        AssetDatabase database = world.SceneLoader.Database!;
        var made = new List<Menu>();
        world.Ui.Register(database.IdOf(MenuPath), () =>
        {
            var menu = new Menu();
            made.Add(menu);
            return menu;
        });
        world.Ui.Register(database.IdOf("ui/hud.ui"), () => new Other());
        ulong first = ShowOn(world, MenuPath);
        ulong second = ShowOn(world, MenuPath);
        ulong other = ShowOn(world, "ui/hud.ui");
        Until(world, () => world.Ui.ShownCount == 3 && made is [{ Root: not 0 }, { Root: not 0 }]);

        Menu found = Assert.IsType<Menu>(world.Ui.Find<Menu>(first));
        Assert.Equal(first, found.Owner);
        Assert.Equal(second, world.Ui.Find<Menu>(second)!.Owner);
        Assert.NotSame(found, world.Ui.Find<Menu>(second));
        Assert.Null(world.Ui.Find<Menu>(other));
        Assert.IsType<Other>(world.Ui.Find<Other>(other));
        Assert.Null(world.Ui.Find<Menu>(found.Root));

        world.RemoveComponent(first, world.ComponentByName("UiDocument")!.Value);
        Until(world, () => world.Ui.ShownCount == 2);
        Assert.Null(world.Ui.Find<Menu>(first));
        Assert.Equal(second, world.Ui.Find<Menu>(second)!.Owner);
    }

    /// <summary>A class of another document than <see cref="Menu"/>'s.</summary>
    private sealed class Other : UiView;

    /// <summary>
    /// A document opened from code, by its class, is shown as one a scene names is, and closed it
    /// goes, its class told; an element of it draws an image the game made, the whole of it or a
    /// region of its pixels, and none again; it is put where it is told, an element first put
    /// somewhere moving to another table, which chunks read before refuse, and where it was put is
    /// given back to its document, one side at a time; a region that is no rectangle, a place that
    /// is no number and a document of no identity are refused; and with no mouse the pointer is
    /// nowhere.
    /// </summary>
    [Fact]
    public void ADocumentOpenedFromCodeDrawsAGamesImageWhereItIsPut()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        SceneDocument written = SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "ui", "main menu.ui")));
        ulong Id(string name) => written.Entities.Single(entity => entity.Name == name).Id!.Value;

        World world = Game();
        Menu? made = null;
        Assert.Throws<InvalidOperationException>(() => world.Ui.Open<Menu>());
        Assert.Equal(Abyss.Native.AbyssStatus.InvalidUiRequest, Assert.Throws<Abyss.Native.AbyssException>(() => world.Ui.Open(AssetGuid.None)).Status);

        world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Menu(Id("Screen")));
        ulong owner = world.Ui.Open<Menu>(modal: true, sortOrder: 3);
        Until(world, () => made is { Root: not 0 } && world.Ui.ShownCount == 1);
        Assert.Equal(owner, made!.Owner);
        Assert.Same(made, world.Ui.Find<Menu>());

        UiElement title = made.ElementOf(Id("Title"));
        ImageId sheet = world.CreateImage(4, 2, new byte[4 * 2 * 4]);
        ComponentId image = world.ComponentByName("ImageNode")!.Value;
        title.SetImage(sheet);
        Assert.Contains(image, world.ComponentsOf(title.Entity));
        Assert.Equal("null", world.ChoicesIn(title.Entity, image)["rect"]);

        title.SetImage(sheet, ImageRegion.At(2f, 0f, 2f, 2f));
        string region = world.ChoicesIn(title.Entity, image)["rect"];
        Assert.True(region.Contains("[2.0,0.0]", StringComparison.Ordinal) && region.Contains("[4.0,2.0]", StringComparison.Ordinal), region);

        foreach (ImageRegion none in new[] { new ImageRegion(3f, 0f, 2f, 2f), new ImageRegion(-1f, 0f, 2f, 2f), new ImageRegion(0f, float.NaN, 2f, 2f) })
        {
            Assert.Equal(Abyss.Native.AbyssStatus.InvalidUiRequest, Assert.Throws<Abyss.Native.AbyssException>(() => title.SetImage(sheet, none)).Status);
        }

        Assert.Equal(region, world.ChoicesIn(title.Entity, image)["rect"]);
        title.ClearImage();
        Assert.Equal("null", world.ChoicesIn(title.Entity, image)["rect"]);

        UiElement play = made.ElementOf(Id("Play"));
        ComponentType<Position> position = world.RegisterComponent<Position>();
        Assert.True(world.AddComponent(play.Entity, position.Id));
        using Query marked = world.CreateQuery([position.Read()]);
        ChunkCollection before = marked.Resolve();
        play.MoveTo(new System.Numerics.Vector2(3f, 4f));
        InvalidOperationException? stale = null;
        try
        {
            _ = before[0].GetReadOnlySpan<Position>(0).Length;
        }
        catch (InvalidOperationException error)
        {
            stale = error;
        }

        Assert.Contains("structural change", stale?.Message, StringComparison.Ordinal);

        ComponentId node = world.ComponentByName("Node")!.Value;
        title.MoveTo(new System.Numerics.Vector2(12f, 34.5f));
        IReadOnlyDictionary<string, string> placed = world.ChoicesIn(title.Entity, node);
        Assert.Equal(("{\"Px\":12.0}", "{\"Px\":34.5}"), (placed["left"], placed["top"]));
        Assert.Equal(Abyss.Native.AbyssStatus.InvalidUiRequest, Assert.Throws<Abyss.Native.AbyssException>(() => title.MoveTo(new System.Numerics.Vector2(float.NaN, 0f))).Status);

        title.ClearStyle(Fields.Node.Left);
        Until(world, () => world.ChoicesIn(title.Entity, node)["left"] != "{\"Px\":12.0}");
        Assert.Equal("{\"Px\":34.5}", world.ChoicesIn(title.Entity, node)["top"]);
        Assert.Throws<ArgumentNullException>(() => title.ClearStyle<UiLength>(null!));

        Assert.Null(world.Ui.Pointer);

        world.Ui.Close(owner);
        Until(world, () => made.HiddenTimes == 1);
        Assert.Equal(0, world.Ui.ShownCount);
        world.Ui.Close(owner);
    }

    /// <summary>
    /// A UI Document's Document is a UI document it names: so the engine says of its field, which a
    /// scene saved from the editor writes as the file - <c>{"ui": path, "guid": ...}</c> - and reads
    /// back the same.
    /// </summary>
    [Fact]
    public void AUiDocumentsDocumentIsWrittenAsTheFile()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        World world = Game();
        ComponentId shows = world.ComponentByName("UiDocument")!.Value;
        FieldHint slot = Assert.Single(world.HintsOf(shows), hint => hint.Asset != FieldAsset.None);
        Assert.Equal(("document", FieldAsset.Ui), (slot.Field, slot.Asset));

        ulong owner = ShowOn(world, MenuPath);
        AssetGuid id = world.SceneLoader.Database!.IdOf(MenuPath);
        string json = SceneJson.ToJson(SceneFile.Capture(world, [owner], world.SceneLoader.Database).Document);
        Assert.Contains($"\"ui\": \"{MenuPath}\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"guid\": \"{id}\"", json, StringComparison.Ordinal);
        SceneField field = SceneJson.Parse(json).Entities.SelectMany(entity => entity.Components).Single(component => component.Name == "UiDocument").Fields.Single(each => each.Name == "document");
        Assert.Equal(new SceneReference(FieldAsset.Ui, MenuPath, id), field.Reference);
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));
    }

    /// <summary>
    /// An element's grid tracks are kept as the rest of it is: a load gives them, a save writes them
    /// again, and it says nothing of its <c>Node</c>, nothing of which is left out.
    /// </summary>
    [Fact]
    public void AnElementsGridTracksAreKeptAndNothingIsSaidOfThem()
    {
        World world = Game();
        const string Columns = """[{"repetition":{"Count":3},"tracks":[{"min_sizing_function":"Auto","max_sizing_function":{"Fraction":1.0}}]}]""";
        SceneDocument scene = SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Grid", "components": { "Node": { "display": "Grid", "grid_template_columns": {{Columns}} } } }
              ]
            }
            """);
        ulong grid = SceneFile.Apply(world, scene).Entities[0];
        ComponentId node = world.ComponentByName("Node")!.Value;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Columns), JsonNode.Parse(world.ChoicesIn(grid, node)["grid_template_columns"])));

        SceneCapture captured = SceneFile.Capture(world, [grid], world.SceneLoader.Database);
        Assert.DoesNotContain(captured.Notes, note => note.Contains("'Node'", StringComparison.Ordinal));
        SceneField columns = captured.Document.Entities.Single().Components.Single(component => component.Name == "Node").Fields.Single(field => field.Name == "grid_template_columns");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Columns), JsonNode.Parse(columns.Choice!)));
    }

    /// <summary>
    /// A text's font, its features and its variations are its stylesheet's, which a load gives it
    /// again: a save keeps its size and says nothing of what it brings, which is nothing lost.
    /// </summary>
    [Fact]
    public void ATextsFontIsItsStylesheetsAndNothingIsSaidOfIt()
    {
        World world = Game();
        SceneDocument scene = SceneJson.Parse("""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Title", "components": { "Node": {}, "Text": "My Game", "TextFont": { "font_size": { "Px": 64.0 } } } }
              ]
            }
            """);
        ulong title = SceneFile.Apply(world, scene).Entities[0];

        SceneCapture captured = SceneFile.Capture(world, [title], world.SceneLoader.Database);
        Assert.DoesNotContain(captured.Notes, note => note.Contains("TextFont", StringComparison.Ordinal));
        SceneComponent font = captured.Document.Entities.Single().Components.Single(component => component.Name == "TextFont");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"Px":64.0}"""), JsonNode.Parse(font.Fields.Single(field => field.Name == "font_size").Choice!)));
    }

    /// <summary>
    /// A document is shown by the engine in the frame its instance is built, not when the game's
    /// code next looks: it is never drawn as a tree no document named.
    /// </summary>
    [Fact]
    public void ADocumentIsShownInTheFrameItIsBuilt()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        World world = Game();
        ShowOn(world, MenuPath);
        Frame(world);

        // Frames of the engine's alone from here: the game's code does not look again.
        EntityRow? top = null;
        for (int frame = 0; frame < 2_000 && top is null; frame++)
        {
            world.SceneLoader.Step();
            world.RunBevyFrame();
            world.Tick();
            world.Entities(0, [], out int total);
            var rows = new EntityRow[total];
            int listed = world.Entities(0, rows, out _);
            top = rows.Take(listed).Cast<EntityRow?>().FirstOrDefault(row => world.EntityName(row!.Value.Id) == "Screen");
            Thread.Sleep(1);
        }

        Assert.NotNull(top);
        Assert.True((top.Value.Flags & EntityKind.Ui) != 0, "a document's from its first frame");
    }

    /// <summary>
    /// While the game is edited a document is a preview: shown, but its class not made and a click
    /// on it not heard. As the game plays, the same document's class is made and told it is shown,
    /// and its button heard.
    /// </summary>
    [Fact]
    public void ADocumentIsAPreviewWhileTheGameIsEdited()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        SceneDocument written = SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "ui", "main menu.ui")));
        ulong Id(string name) => written.Entities.Single(entity => entity.Name == name).Id!.Value;
        World world = Game();
        world.GameMode = GameMode.Editing;
        Menu? made = null;
        world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Menu(Id("Screen")));
        ShowOn(world, MenuPath);

        Until(world, () => world.Ui.ShownCount == 1);
        ulong top = Top(world)!.Value;
        world.SimulateUiClick(Parts(world).Single(part => world.EntityName(part) == "Play"));
        for (int frame = 0; frame < 5; frame++)
        {
            Frame(world);
        }

        Assert.Null(made);
        Assert.Null(world.Ui.Find<Menu>());

        world.GameMode = GameMode.Playing;
        Until(world, () => made is { ShownTimes: 1 });
        Assert.Equal(top, made!.Root);
        Assert.Empty(made.Heard);
        made.ElementOf(Id("Play")).SimulateClick();
        Until(world, () => made.Heard.Count == 1);
    }

    /// <summary>The top of the document named Screen, where one is in the world.</summary>
    private static ulong? Top(World world) =>
        Parts(world).Cast<ulong?>().FirstOrDefault(part => world.EntityName(part!.Value) == "Screen");

    /// <summary>Every entity in the world.</summary>
    private static ulong[] Parts(World world)
    {
        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int listed = world.Entities(0, rows, out _);
        return [.. rows.Take(listed).Select(row => row.Id)];
    }

    /// <summary>A document whose UI Document goes before it is shown is never built: nothing of it is left in the scene.</summary>
    [Fact]
    public void ADocumentGoneBeforeItIsShownIsNeverBuilt()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        World world = Game();
        ulong owner = ShowOn(world, MenuPath);
        Frame(world);
        Assert.Equal(0, world.Ui.ShownCount);

        world.RemoveComponent(owner, world.ComponentByName("UiDocument")!.Value);
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(world);
            Thread.Sleep(1);
        }

        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int listed = world.Entities(0, rows, out _);
        Assert.DoesNotContain(rows.Take(listed), row => world.EntityName(row.Id) is "Screen" or "Title" or "Play");
    }

    /// <summary>
    /// A document shown again, as its file is written while the game plays, is taken away - its class
    /// told it is hidden - and built again from the file as it is now, a class made of it again and
    /// told it is shown; another document is left as it is.
    /// </summary>
    [Fact]
    public void ADocumentWrittenIsShownAgainFromItsFileAlone()
    {
        string file = Path.Combine(_root, "ui", "main menu.ui");
        File.WriteAllText(file, UiDocumentFiles.New(MenuPath));
        File.WriteAllText(Path.Combine(_root, "ui", "hud.ui"), UiDocumentFiles.New("ui/hud.ui"));
        SceneDocument written = SceneJson.Parse(File.ReadAllText(file));
        ulong title = written.Entities.Single(entity => entity.Name == "Title").Id!.Value;

        World world = Game();
        AssetDatabase database = world.SceneLoader.Database!;
        var made = new List<Menu>();
        world.Ui.Register(database.IdOf(MenuPath), () =>
        {
            var menu = new Menu();
            made.Add(menu);
            return menu;
        });
        Menu? hud = null;
        world.Ui.Register(database.IdOf("ui/hud.ui"), () => hud = new Menu());
        ShowOn(world, MenuPath);
        ShowOn(world, "ui/hud.ui");
        Until(world, () => world.Ui.ShownCount == 2 && made is [{ Root: not 0 }] && hud is { Root: not 0 });
        Assert.Equal("My Game", made[0].ElementOf(title).Text);

        File.WriteAllText(file, File.ReadAllText(file).Replace("\"My Game\"", "\"Again\"", StringComparison.Ordinal));
        world.SceneLoader.Prefabs = new PrefabFolder(database);
        world.Ui.ShowAgain(database.IdOf(MenuPath));
        Assert.Equal((1, 0), (made[0].HiddenTimes, hud!.HiddenTimes));

        Until(world, () => made is [_, { Root: not 0 }] && world.Ui.ShownCount == 2);
        Assert.Equal(1, made[1].ShownTimes);
        Assert.NotEqual(made[0].Root, made[1].Root);
        Assert.Equal("Again", made[1].ElementOf(title).Text);
        Assert.Equal((1, 0), (hud.ShownTimes, hud.HiddenTimes));
    }

    /// <summary>
    /// An element is drawn with a material its class gives it: one running a UI shader, read back
    /// as what it is drawn with; none as it starts, and one of Bevy's own surface, or none, refused,
    /// as is an element that is gone.
    /// </summary>
    [Fact]
    public void AnElementIsGivenAMaterialByItsClass()
    {
        // The world's shaders are beside its assets: a file of this test's own name there.
        string shaders = Path.Combine(Path.GetDirectoryName(_root)!, "shaders");
        string named = $"fill-{Guid.NewGuid():N}.wgsl";
        Directory.CreateDirectory(shaders);
        File.WriteAllText(
            Path.Combine(shaders, named),
            "import bevy_ui_render::ui_vertex_output::UiVertexOutput;\n\n@fragment\nfn fragment(in: UiVertexOutput) -> @location(0) vec4<f32> {\n    return vec4<f32>(1.0);\n}\n");
        try
        {
            File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
            SceneDocument written = SceneJson.Parse(File.ReadAllText(Path.Combine(_root, "ui", "main menu.ui")));
            ulong play = written.Entities.Single(entity => entity.Name == "Play").Id!.Value;
            World world = Game();
            Menu? made = null;
            world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Menu());
            ShowOn(world, MenuPath);
            Until(world, () => made is { Root: not 0 });

            UiElement button = made!.ElementOf(play);
            Assert.Null(button.Material);
            MaterialId fill = world.CreateMaterial(world.LoadShader(named));
            button.Material = fill;
            Assert.Equal(fill, button.Material);
            Assert.Contains(world.ComponentByName("MaterialNode<ShaderMaterial>")!.Value, world.ComponentsOf(button.Entity));

            Assert.Throws<ArgumentException>(() => button.Material = world.CreateMaterial(MaterialSpec.Default));
            Assert.Throws<ArgumentNullException>(() => button.Material = null);
            Assert.Equal(fill, button.Material);
            Assert.Null(made.ElementOf(12345).Material);
            Assert.Throws<InvalidOperationException>(() => made.ElementOf(12345).Material = fill);
        }
        finally
        {
            File.Delete(Path.Combine(shaders, named));
        }
    }

    /// <summary>
    /// A document with no class the build made is shown all the same; the game stopping lets go of
    /// every document, each class told, and takes them from the world: those it showed are gone, whatever
    /// its UI Documents show again.
    /// </summary>
    [Fact]
    public void TheGameStoppingLetsGoOfEveryDocument()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.ui"), UiDocumentFiles.New(MenuPath));
        File.WriteAllText(Path.Combine(_root, "ui", "hud.ui"), UiDocumentFiles.New("ui/hud.ui"));
        World world = Game();
        Menu? made = null;
        world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Menu());
        ShowOn(world, MenuPath);
        ShowOn(world, "ui/hud.ui");

        Until(world, () => world.Ui.ShownCount == 2);
        ulong[] shown = [.. Parts(world).Where(part => world.EntityName(part) == "Screen")];
        Assert.Equal(2, shown.Length);
        world.Ui.End(despawn: true);
        Assert.Equal(1, made!.HiddenTimes);
        Assert.Equal(0, world.Ui.ShownCount);
        Frame(world);
        Assert.All(shown, root => Assert.Throws<Abyss.Native.AbyssException>(() => world.ComponentsOf(root)));
    }
}
