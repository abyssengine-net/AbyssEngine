using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A UI document made from code under an element of another as the game plays: a card in a panel of
/// cards, its own class made, told it is shown and hearing its own elements; listed under the panel,
/// taken away alone, with what was made in it, all at once, and with the document it is in.
/// </summary>
public sealed class UiTemplateTests : IDisposable
{
    private const string Layout = "ui/inventory.ui";
    private const string Template = "ui/card.ui";

    private const string LayoutText = """
        {
          "abyssScene": 1,
          "ui": { "class": "Inventory" },
          "assets": [],
          "entities": [
            { "id": 11, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 }, "height": { "Percent": 100.0 } } } },
            { "id": 12, "name": "Cards", "parent": 0, "components": { "Node": {} } },
            { "id": 13, "name": "Title", "parent": 0, "components": { "Text": { "0": "Inventory" } } }
          ]
        }
        """;

    private const string TemplateText = """
        {
          "abyssScene": 1,
          "ui": { "class": "Card" },
          "assets": [],
          "entities": [
            { "id": 21, "name": "Card", "components": { "Node": {}, "Button": {}, "UiClasses": { "0": "card" } } },
            { "id": 22, "name": "Name", "parent": 0, "components": { "Text": { "0": "Card" } } },
            { "id": 23, "name": "Buy", "parent": 0, "components": { "Node": {}, "Button": {} } },
            { "id": 24, "name": "Badges", "parent": 0, "components": { "Node": {} } }
          ]
        }
        """;

    private const string Shelf = "ui/shelf.ui";
    private const string CardGuid = "c4a2d0e1f3b54c6d8e9fa0b1c2d3e4f5";
    private const string TagGuid = "7a6b5c4d3e2f41a0b9c8d7e6f5a4b3c2";

    /// <summary>A shelf placing two cards, each named otherwise, and a tag whose document has no class, as the editor writes them.</summary>
    private const string ShelfText = $$"""
        {
          "abyssScene": 1,
          "ui": { "class": "Shelf" },
          "assets": [
            { "name": "card", "kind": "prefab", "path": "ui/card.ui", "guid": "{{CardGuid}}" },
            { "name": "tag", "kind": "prefab", "path": "ui/tag.ui", "guid": "{{TagGuid}}" }
          ],
          "entities": [
            { "id": 31, "name": "Shelf", "components": { "Node": {}, "Button": {} } },
            { "id": 32, "name": "Left", "parent": 0, "prefab": "card", "overrides": [ { "id": 22, "components": { "Text": { "0": "Sword" } } } ] },
            { "id": 33, "name": "Right", "parent": 0, "prefab": "card", "overrides": [ { "id": 22, "components": { "Text": { "0": "Shield" } } } ] },
            { "id": 34, "name": "Tag", "parent": 0, "prefab": "tag" }
          ]
        }
        """;

    private const string TagText = """
        {
          "abyssScene": 1,
          "assets": [],
          "entities": [
            { "id": 41, "name": "Tag", "components": { "Node": {}, "Button": {} } },
            { "id": 42, "name": "Label", "parent": 0, "components": { "Text": { "0": "New" } } }
          ]
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ui-templates-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiTemplateTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "ui"));
        File.WriteAllText(Path.Combine(_root, "ui", "inventory.ui"), LayoutText);
        File.WriteAllText(Path.Combine(_root, "ui", "card.ui"), TemplateText);
        File.WriteAllText(Path.Combine(_root, "ui", "card.ui.abyss"), $$"""{ "version": 1, "guid": "{{CardGuid}}" }""");
        File.WriteAllText(Path.Combine(_root, "ui", "shelf.ui"), ShelfText);
        File.WriteAllText(Path.Combine(_root, "ui", "tag.ui"), TagText);
        File.WriteAllText(Path.Combine(_root, "ui", "tag.ui.abyss"), $$"""{ "version": 1, "guid": "{{TagGuid}}" }""");
    }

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

    private static ulong ShowOn(World world, string document)
    {
        AssetGuid id = world.SceneLoader.Database!.IdOf(document);
        SceneDocument scene = SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Main Camera", "components": { "UiDocument": { "document": { "ui": "{{document}}", "guid": "{{id}}" } } } }
              ]
            }
            """);
        return SceneFile.Apply(world, scene).Entities[0];
    }

    /// <summary>What the build would write half of for the layout.</summary>
    private sealed class Inventory : UiView
    {
        public UiElement Cards => Element(12);

        public UiElement Title => Element(13);

        protected override ulong RootId => 11;
    }

    /// <summary>What the build would write half of for the template: a class hearing its own elements.</summary>
    private sealed class Card : UiView
    {
        public List<(ulong Element, UiEventKind Kind)> Heard { get; } = [];

        public int ShownTimes { get; private set; }

        public int HiddenTimes { get; private set; }

        public UiElement Top => Element(21);

        public UiElement Named => Element(22);

        public UiElement Buy => Element(23);

        public UiElement Badges => Element(24);

        protected override ulong RootId => 21;

        protected internal override void Dispatch(ulong element, UiEventKind kind, float value) => Heard.Add((element, kind));

        protected internal override void Shown() => ShownTimes++;

        protected internal override void Hidden() => HiddenTimes++;
    }

    /// <summary>A class of no document's.</summary>
    private sealed class Stray : UiView;

    /// <summary>What the build would write half of for the shelf: its cards by their classes, its tag as an element.</summary>
    private sealed class ShelfView : UiView
    {
        public List<(ulong Element, UiEventKind Kind)> Heard { get; } = [];

        public Card Left => Template<Card>(32);

        public Card Right => Template<Card>(33);

        public UiElement Tag => Element(34);

        public UiElement Top => Element(31);

        public UiElement LeftTop => Element(32);

        /// <summary>The cards, as the shelf's class found them as it was told it is shown.</summary>
        public (string? Left, string? Right) ShownWith { get; private set; }

        protected override ulong RootId => 31;

        protected internal override void Dispatch(ulong element, UiEventKind kind, float value) => Heard.Add((element, kind));

        protected internal override void Shown() => ShownWith = (Left.Named.Text, Right.Named.Text);
    }

    /// <summary>What the build would write half of for the layout, filled with cards as it is shown, as a level select is.</summary>
    private sealed class Filled : UiView
    {
        /// <summary>The text of each card, as it was written into it after the card was made.</summary>
        public List<string> Written { get; } = [];

        public UiElement Cards => Element(12);

        protected override ulong RootId => 11;

        protected internal override void Shown()
        {
            foreach (string name in new[] { "Sword", "Shield", "Bow" })
            {
                Card card = Cards.Add<Card>();
                card.Named.Text = name;
                Written.Add(card.Named.Text);
            }
        }
    }

    /// <summary>A world showing the layout, with both classes registered as the build registers them, the template loaded.</summary>
    private (World World, Inventory Layout, ulong Owner) Shown()
    {
        World world = Game();
        Inventory? layout = null;
        world.Ui.Register(world.SceneLoader.Database!.IdOf(Layout), () => layout = new Inventory());
        world.Ui.Register<Card>(world.SceneLoader.Database.IdOf(Template), static () => new Card());
        Assert.True(world.Ui.HoldsLoaded(world.SceneLoader.Database.IdOf(Template)), "loaded as its class is registered");
        ulong owner = ShowOn(world, Layout);
        PrefabId template = world.LoadPrefab(world.SceneLoader.Database.IdOf(Template));
        Until(world, () => layout is { Root: not 0 } && world.StateOf(template) == AssetState.Loaded);
        world.Release(template);
        return (world, layout!, owner);
    }

    /// <summary>
    /// As the game stops its classes give back the templates they held loaded, before Stop forgets
    /// every load: a template's file written afterwards is shown again rather than giving back a load
    /// that is gone, which closed the editor the next time a document was saved after a Stop; and its
    /// class registered again, as the next Play does, loads it again.
    /// </summary>
    [Fact]
    public void ATemplateLetGoOfAtStopIsShownAgainAndLoadedAgain()
    {
        (World world, _, _) = Shown();
        AssetGuid template = world.SceneLoader.Database!.IdOf(Template);

        world.Ui.End(despawn: true);
        world.SceneLoader.Forget();
        Assert.False(world.Ui.HoldsLoaded(template), "let go of as the game stopped");
        world.Ui.ShowAgain(template);

        world.Ui.Register<Card>(template, static () => new Card());
        Assert.True(world.Ui.HoldsLoaded(template), "loaded again as its class is registered again");
    }

    /// <summary>
    /// A card made under the layout's panel is shown at once, its template having loaded with the
    /// game: its own class told so, its elements found, its top under the panel and part of the
    /// layout's document; each card heard by its own class alone, and listed under the panel in the
    /// order it was made. Refused under what is no element of a document shown, and for a class of
    /// no document's.
    /// </summary>
    [Fact]
    public void ACardIsMadeUnderAPanelAndHearsItsOwnElements()
    {
        (World world, Inventory layout, _) = Shown();
        Card first = layout.Cards.Add<Card>();
        Card second = layout.Cards.Add<Card>();

        Assert.True(first.IsShown);
        Assert.Equal(1, first.ShownTimes);
        Assert.Equal("Card", first.Named.Text);
        first.Named.Text = "Sword";
        second.Named.SetText($"Shield {2}");
        Assert.Equal(("Sword", "Shield 2"), (first.Named.Text, second.Named.Text));
        Assert.Equal(layout.Cards.Entity, world.ParentOf(first.Root));
        Assert.Equal(layout.Owner, first.Owner);
        Assert.NotEqual(first.Buy.Entity, second.Buy.Entity);
        Assert.Equal([first, second], layout.Cards.Items);
        Assert.Empty(layout.Title.Items);

        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int listed = world.Entities(0, rows, out _);
        Assert.True((rows.Take(listed).Single(row => row.Id == second.Buy.Entity).Flags & EntityKind.Ui) != 0, "the document's, not the scene's");

        second.Buy.SimulateClick();
        Until(world, () => second.Heard.Count > 0);
        Assert.Equal([(23UL, UiEventKind.Clicked)], second.Heard);
        Assert.Empty(first.Heard);
        Assert.True(second.Buy.WasClicked);

        // Its top, by the identity its document gave it.
        first.Top.SimulateClick();
        Until(world, () => first.Heard.Count > 0);
        Assert.Equal([(21UL, UiEventKind.Clicked)], first.Heard);

        Assert.Throws<InvalidOperationException>(() => layout.Cards.Add<Stray>());
        Assert.Throws<InvalidOperationException>(() => new Card().Named.Add<Card>());
    }

    /// <summary>
    /// A built game, its documents read out of its pack as their images and no folder to read them
    /// from, makes a card as the editor does: shown at once, told so, its elements found, heard by its
    /// class. Its world registers no mark of an instance, which a pack's images do not carry, so a
    /// card waiting on the mark would never be shown.
    /// </summary>
    [Fact]
    public void ACardMadeFromAPackIsShownAsOneFromItsFile()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid layoutId = database.IdOf(Layout);
        AssetGuid templateId = database.IdOf(Template);

        // Packed as the build packs a document: a prefab's image.
        string pack = Path.Combine(_root, Pack.Main);
        using (World packing = World.Create())
        using (PackWriter writer = PackWriter.Create(pack, new AssetGuid(Guid.NewGuid())))
        {
            packing.Transform();
            foreach ((string path, AssetGuid id) in new[] { (Layout, layoutId), (Template, templateId) })
            {
                using var image = new MemoryStream();
                SceneImage.Write(packing, SceneJson.Parse(File.ReadAllText(Path.Combine(_root, path))), PrefabSource.None, image);
                writer.Add(id, 0, PackEntryKind.Prefab, path, image.ToArray());
            }

            AssetCatalog catalog = AssetCatalog.Of(database, [Layout, Template]);
            writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, AssetCatalog.PathName, System.Text.Encoding.UTF8.GetBytes(catalog.ToJson()));
            writer.Finish();
        }

        string empty = Path.Combine(_root, "player");
        Directory.CreateDirectory(empty);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(empty) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        world.MountPack(pack);

        Inventory? layout = null;
        world.Ui.Register(layoutId, () => layout = new Inventory());
        world.Ui.Register<Card>(templateId, static () => new Card());
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Main Camera", "components": { "UiDocument": { "document": { "ui": "{{Layout}}", "guid": "{{layoutId}}" } } } }
              ]
            }
            """));
        PrefabId template = world.LoadPrefab(templateId);
        Until(world, () => layout is { Root: not 0 } && world.StateOf(template) == AssetState.Loaded);
        world.Release(template);

        Card card = layout!.Cards.Add<Card>();
        Assert.True(card.IsShown, "shown at once, its document read out of the pack as the game started");
        Assert.Equal(1, card.ShownTimes);
        Assert.Equal("Card", card.Named.Text);
        Assert.Equal(layout.Cards.Entity, world.ParentOf(card.Root));

        card.Buy.SimulateClick();
        Until(world, () => card.Heard.Count > 0);
        Assert.Equal([(23UL, UiEventKind.Clicked)], card.Heard);
    }

    /// <summary>
    /// A card is taken away alone, its class told it is hidden and its elements none after; every
    /// card under a panel at once; a card made in a card goes with it; and every card goes with the
    /// document it is in, each class told.
    /// </summary>
    [Fact]
    public void CardsAreTakenAwayAloneAllAtOnceAndWithTheirDocument()
    {
        (World world, Inventory layout, ulong owner) = Shown();
        Card first = layout.Cards.Add<Card>();
        Card second = layout.Cards.Add<Card>();
        Card badge = first.Badges.Add<Card>();
        ulong firstRoot = first.Root;
        Assert.Equal([badge], first.Badges.Items);

        Assert.True(first.Remove());
        Assert.False(first.Remove(), "once");
        Assert.Equal((1, 1), (first.HiddenTimes, badge.HiddenTimes));
        Assert.False(first.IsShown);
        Assert.False(first.Named.Exists);
        Assert.Equal([second], layout.Cards.Items);
        Frame(world);
        Assert.Throws<Abyss.Native.AbyssException>(() => world.ComponentsOf(firstRoot));
        Assert.False(layout.Remove(), "shown by a UI Document, not made under an element");

        Card third = layout.Cards.Add<Card>();
        layout.Cards.Clear();
        Assert.Empty(layout.Cards.Items);
        Assert.Equal((1, 1), (second.HiddenTimes, third.HiddenTimes));

        Card last = layout.Cards.Add<Card>();
        world.RemoveComponent(owner, world.ComponentByName("UiDocument")!.Value);
        Until(world, () => last.HiddenTimes == 1);
        Assert.False(last.IsShown);
    }

    /// <summary>
    /// Cards placed in the shelf's file are shown with it: each given its own class, made before the
    /// shelf's, which finds them as it is shown, each its text as the shelf's file changed it and each
    /// hearing its own elements, its top among them; a tag whose document has no class is the shelf's
    /// element, heard by the shelf. The card's file written, the shelf is shown again, each card told
    /// it is hidden; and the cards go with the shelf.
    /// </summary>
    [Fact]
    public void CardsPlacedInADocumentsFileAreShownWithItEachItsOwnClass()
    {
        World world = Game();
        ShelfView? shelf = null;
        world.Ui.Register<ShelfView>(world.SceneLoader.Database!.IdOf(Shelf), () => shelf = new ShelfView());
        world.Ui.Register<Card>(world.SceneLoader.Database.IdOf(Template), static () => new Card());
        ulong owner = ShowOn(world, Shelf);
        Until(world, () => shelf is { IsShown: true });
        ShelfView shown = shelf!;
        Card left = shown.Left;
        Card right = shown.Right;

        Assert.Equal(("Sword", "Shield"), shown.ShownWith);
        Assert.Equal((1, 1), (left.ShownTimes, right.ShownTimes));
        Assert.Equal(shown.LeftTop.Entity, left.Root);
        Assert.Equal(shown.Root, world.ParentOf(left.Root));
        Assert.Equal(owner, left.Owner);
        Assert.NotEqual(left.Buy.Entity, right.Buy.Entity);

        left.Buy.SimulateClick();
        Until(world, () => left.Heard.Count > 0);
        right.Top.SimulateClick();
        Until(world, () => right.Heard.Count > 0);
        shown.Tag.SimulateClick();
        Until(world, () => shown.Heard.Count > 0);
        shown.Top.SimulateClick();
        Until(world, () => shown.Heard.Count > 1);
        Assert.Equal([(23UL, UiEventKind.Clicked)], left.Heard);
        Assert.Equal([(21UL, UiEventKind.Clicked)], right.Heard);
        Assert.Equal([(34UL, UiEventKind.Clicked), (31UL, UiEventKind.Clicked)], shown.Heard);

        // The card's file written: the shelf, loaded with the game, is read again with it.
        File.WriteAllText(Path.Combine(_root, "ui", "card.ui"), TemplateText.Replace("""{ "Node": {} } }""", """{ "Node": {}, "Text": { "0": "New!" } } }""", StringComparison.Ordinal));
        world.Ui.ShowAgain(world.SceneLoader.Database.IdOf(Template));
        Assert.Equal((1, 1), (left.HiddenTimes, right.HiddenTimes));
        Assert.False(left.IsShown);
        Assert.Throws<InvalidOperationException>(() => shown.Left);
        Until(world, () => shelf is { IsShown: true } again && !ReferenceEquals(again, shown));
        (Card later, Card laterRight) = (shelf!.Left, shelf.Right);
        Assert.Equal(("Sword", "New!"), (later.Named.Text, later.Badges.Text));

        world.RemoveComponent(owner, world.ComponentByName("UiDocument")!.Value);
        Until(world, () => later.HiddenTimes == 1);
        Assert.False(laterRight.IsShown);
    }

    /// <summary>
    /// The editor's Play: the game's classes registered, their templates loaded, then the game's interface ended
    /// as what always runs is built again, which lets go of the templates, and the preview played. Its class is
    /// told it is shown once the templates of the classes registered are loaded again, so each card it makes as it
    /// is shown is built at once and written into: every card, not the first alone.
    /// </summary>
    [Fact]
    public void APreviewPlayedIsShownOnceTheTemplatesItMakesHaveLoaded()
    {
        World world = Game();
        world.GameMode = GameMode.Editing;
        ShowOn(world, Layout);
        Until(world, () => world.Ui.ShownCount == 1);

        Filled? layout = null;
        AssetGuid template = world.SceneLoader.Database!.IdOf(Template);
        world.Ui.Register<Filled>(world.SceneLoader.Database.IdOf(Layout), () => layout = new Filled());
        world.Ui.Register<Card>(template, static () => new Card());
        PrefabId held = world.LoadPrefab(template);
        Until(world, () => world.StateOf(held) == AssetState.Loaded);
        world.Release(held);

        world.Ui.End(despawn: true);
        Assert.False(world.Ui.HoldsLoaded(template), "let go of as the interface ended");
        world.GameMode = GameMode.Playing;
        Until(world, () => layout is { IsShown: true });

        Assert.Equal(["Sword", "Shield", "Bow"], layout!.Written);
        Assert.Equal(["Sword", "Shield", "Bow"], layout.Cards.Items.Select(card => ((Card)card).Named.Text));
    }

    /// <summary>
    /// A schedule stopped is its own part of the game alone, as an editor stops and builds again what always runs
    /// while the game plays on: the documents shown and their cards stay, and so do the settings the game shared,
    /// unsaved. The game's end takes them all: each class told it is hidden, and each setting changed saved.
    /// </summary>
    [Fact]
    public void AScheduleStoppedLeavesTheGameAndItsEndTakesIt()
    {
        (World world, Inventory layout, _) = Shown();
        Card card = layout.Cards.Add<Card>();
        string folder = Path.Combine(_root, "player");
        world.Preferences.UseFolder(folder);
        world.Preferences.Use<TestGraphics>().Brightness = 0.25f;

        using (var schedule = new Schedule(world))
        {
            schedule.Stop();
        }

        Assert.True(layout.IsShown, "the document");
        Assert.Equal((1, 0), (card.ShownTimes, card.HiddenTimes));
        Assert.False(File.Exists(Path.Combine(folder, "graphics.json")), "the settings, unsaved");

        world.EndGame();
        Assert.False(layout.IsShown, "the document, as the game ended");
        Assert.Equal(1, card.HiddenTimes);
        Assert.Contains("\"Brightness\": 0.25", File.ReadAllText(Path.Combine(folder, "graphics.json")), StringComparison.Ordinal);
    }
}
