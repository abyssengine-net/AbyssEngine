using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>Kept for the binding tests: settings a game shares as it plays.</summary>
[Preferences("test-audio")]
public sealed partial class TestAudio
{
    public float Volume = 0.25f;

    public bool Music = true;

    public string Name = "Hero";
}

/// <summary>
/// Elements bound to what the game holds: a slider, a toggle, a text field and a label brought to it
/// between frames and writing what the player does, a setting shared and saved as it is let go of;
/// and a panel of cards following a list.
/// </summary>
public sealed class UiBindingTests : IDisposable
{
    private const string Layout = "ui/panel.ui";
    private const string Template = "ui/card.ui";

    private const string LayoutText = """
        {
          "abyssScene": 1,
          "ui": { "class": "Panel" },
          "assets": [],
          "entities": [
            { "id": 51, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 }, "height": { "Percent": 100.0 } } } },
            { "id": 52, "name": "Volume", "parent": 0, "components": { "Node": { "width": { "Px": 200.0 }, "height": { "Px": 20.0 } }, "Slider": {}, "SliderValue": { "0": 0.5 } } },
            { "id": 53, "name": "Music", "parent": 0, "components": { "Node": { "width": { "Px": 40.0 }, "height": { "Px": 20.0 } }, "Checkbox": {} } },
            { "id": 54, "name": "Name", "parent": 0, "components": { "Node": { "width": { "Px": 200.0 }, "height": { "Px": 30.0 } }, "UiTextField": { "value": "Wanderer" } } },
            { "id": 55, "name": "Score", "parent": 0, "components": { "Text": { "0": "" } } },
            { "id": 56, "name": "Cards", "parent": 0, "components": { "Node": {} } }
          ]
        }
        """;

    private const string TemplateText = """
        {
          "abyssScene": 1,
          "ui": { "class": "Card" },
          "assets": [],
          "entities": [
            { "id": 61, "name": "Card", "components": { "Node": {} } },
            { "id": 62, "name": "Named", "parent": 0, "components": { "Text": { "0": "Card" } } }
          ]
        }
        """;

    private const string IconTemplate = "ui/icon card.ui";

    /// <summary>A card styled by a sheet of its own, its icon a circle as its file has it.</summary>
    private const string IconTemplateText = """
        {
          "abyssScene": 1,
          "ui": { "class": "IconCard" },
          "assets": [],
          "entities": [
            { "id": 71, "name": "IconCard", "components": { "Node": {}, "UiStyleSheets": { "sheets": [ { "css": "ui/icon card.css" } ] } } },
            { "id": 72, "name": "Icon", "parent": 0, "components": { "Node": {}, "UiClasses": { "0": "icon" }, "ImageNode": { "image": { "shape": "Circle" } } } }
          ]
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ui-binding-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiBindingTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "ui"));
        File.WriteAllText(Path.Combine(_root, "ui", "panel.ui"), LayoutText);
        File.WriteAllText(Path.Combine(_root, "ui", "card.ui"), TemplateText);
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

    /// <summary>What the build would write half of for the layout.</summary>
    private sealed class Panel : UiView
    {
        public UiElement Volume => Element(52);

        public UiElement Music => Element(53);

        public UiElement Name => Element(54);

        public UiElement Score => Element(55);

        public UiElement Cards => Element(56);

        protected override ulong RootId => 51;
    }

    /// <summary>What the build would write half of for the template.</summary>
    private sealed class Card : UiView
    {
        public int HiddenTimes { get; private set; }

        public UiElement Named => Element(62);

        protected override ulong RootId => 61;

        protected internal override void Hidden() => HiddenTimes++;
    }

    /// <summary>What the build would write half of for the card with an icon.</summary>
    private sealed class IconCard : UiView
    {
        public UiElement Icon => Element(72);

        protected override ulong RootId => 71;
    }

    /// <summary>A class of no document's.</summary>
    private sealed class Stray : UiView;

    /// <summary>A world showing the layout as the game plays, its player's data in a folder of the test's.</summary>
    private (World World, Panel Panel) Shown()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.Transform();
        world.GlobalTransform();
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        world.Preferences.UseFolder(Path.Combine(_root, "player"));

        Panel? panel = null;
        world.Ui.Register(world.SceneLoader.Database.IdOf(Layout), () => panel = new Panel());
        world.Ui.Register<Card>(world.SceneLoader.Database.IdOf(Template), static () => new Card());
        AssetGuid id = world.SceneLoader.Database.IdOf(Layout);
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Main Camera", "components": { "UiDocument": { "document": { "ui": "{{Layout}}", "guid": "{{id}}" } } } }
              ]
            }
            """));
        PrefabId template = world.LoadPrefab(world.SceneLoader.Database.IdOf(Template));
        Until(world, () => panel is { IsShown: true } && world.StateOf(template) == AssetState.Loaded);
        world.Release(template);
        return (world, panel!);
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

    /// <summary>The cards under the panel, in its order, by their names.</summary>
    private static string[] Named(World world, Panel panel)
    {
        ulong[] tops = [.. world.UiParts(panel.Root).Where(part => world.ParentOf(part) == panel.Cards.Entity)];
        Dictionary<ulong, Card> cards = panel.Cards.Items.OfType<Card>().Where(card => card.IsShown).ToDictionary(card => card.Root);
        return [.. tops.Select(top => cards[top].Named.Text)];
    }

    /// <summary>
    /// A slider, a toggle, a text field and a label bound to a setting the game shares are shown as
    /// it says at once, and follow it as it changes; what the player does to each is written to it,
    /// and saved as it is let go of - a slider let go, a toggle turned, a name typed - not as a slider
    /// moves. A label is the text it reads, and unbound, stays as it is; what holds no slider's or no
    /// toggle's value is refused one. As the game stops, the setting is saved where it changed and
    /// let go of.
    /// </summary>
    [Fact]
    public void ValuesAreBoundBothWaysAndASettingIsSavedAsItIsLetGoOf()
    {
        (World world, Panel panel) = Shown();
        TestAudio audio = world.Preferences.Use<TestAudio>();
        Assert.Same(audio, world.Preferences.Use<TestAudio>());
        int score = 3;

        panel.Volume.Bind(() => audio.Volume, value => audio.Volume = value);
        panel.Music.Bind(() => audio.Music, on => audio.Music = on);
        panel.Name.Bind(() => audio.Name, text => audio.Name = text);
        panel.Score.Bind(() => $"Score {score}");
        Assert.Equal((0.25f, true, "Hero", "Score 3"), (panel.Volume.Value, panel.Music.Checked, panel.Name.Text, panel.Score.Text));

        audio.Volume = 0.75f;
        score = 4;
        Frame(world);
        Assert.Equal((0.75f, "Score 4"), (panel.Volume.Value, panel.Score.Text));

        world.Ui.Heard(panel.Volume.Entity, UiEventKind.Changed, 0.5f);
        Assert.Equal(0.5f, audio.Volume);
        Assert.Null(world.Preferences.Read("test-audio.json"));
        world.Ui.Heard(panel.Volume.Entity, UiEventKind.ChangeEnded, 0.6f);
        Assert.Equal(0.6f, world.Preferences.Load<TestAudio>().Volume);
        Assert.Equal(0, world.Preferences.SaveUsed());

        panel.Music.SimulateClick();
        Until(world, () => !audio.Music);
        Assert.False(world.Preferences.Load<TestAudio>().Music);

        panel.Name.Text = "Ada";
        world.Ui.Heard(panel.Name.Entity, UiEventKind.TextChanged, 0f);
        Assert.Equal("Ada", audio.Name);
        Assert.Equal("Ada", world.Preferences.Load<TestAudio>().Name);

        Assert.Throws<InvalidOperationException>(() => panel.Score.Bind(() => 1f));
        Assert.Throws<InvalidOperationException>(() => panel.Volume.Bind(() => true));
        Assert.True(panel.Score.Unbind());
        Assert.False(panel.Score.Unbind(), "once");
        score = 9;
        Frame(world);
        Assert.Equal("Score 4", panel.Score.Text);

        // Bound one way, a slider the player moved is put back to what it reads.
        panel.Volume.Bind(() => 0.3f);
        panel.Volume.Value = 0.8f;
        world.Ui.Heard(panel.Volume.Entity, UiEventKind.Changed, 0.8f);
        Frame(world);
        Assert.Equal(0.3f, panel.Volume.Value);

        // A binding goes with its document: read no more.
        int reads = 0;
        panel.Score.Bind(() => $"{++reads}");
        world.RemoveComponent(panel.Owner, world.ComponentByName("UiDocument")!.Value);
        Until(world, () => !panel.IsShown);
        int read = reads;
        Frame(world);
        Assert.Equal(read, reads);

        audio.Volume = 0.9f;
        world.Preferences.LetGo();
        Assert.Equal(0.9f, world.Preferences.Load<TestAudio>().Volume);
        Assert.NotSame(audio, world.Preferences.Use<TestAudio>());
    }

    /// <summary>
    /// A panel bound to a list has a card for each item, shown its item, in the list's order: one
    /// made for an item added, taken away with its item, put in order as the list is, and made again
    /// where code took it away while its item stayed. Unbound, the cards stay; and a class of no
    /// document's is refused.
    /// </summary>
    [Fact]
    public void APanelBoundToAListFollowsIt()
    {
        (World world, Panel panel) = Shown();
        List<string> items = ["Sword", "Shield"];

        panel.Cards.Bind(items, (Card card, string item) => card.Named.Text = item);
        Assert.Equal(["Sword", "Shield"], Named(world, panel));

        items.Add("Herbs");
        Frame(world);
        Assert.Equal(["Sword", "Shield", "Herbs"], Named(world, panel));

        Card sword = panel.Cards.Items.OfType<Card>().Single(card => card.Named.Text == "Sword");
        Card shield = panel.Cards.Items.OfType<Card>().Single(card => card.Named.Text == "Shield");
        items.RemoveAt(0);
        Frame(world);
        Assert.Equal(["Shield", "Herbs"], Named(world, panel));
        Assert.Equal(1, sword.HiddenTimes);

        items.Reverse();
        Frame(world);
        Assert.Equal(["Herbs", "Shield"], Named(world, panel));
        Assert.True(shield.IsShown, "kept, not made again");

        shield.Remove();
        Frame(world);
        Assert.Equal(["Herbs", "Shield"], Named(world, panel));
        Assert.NotSame(shield, panel.Cards.Items.OfType<Card>().Single(card => card.Named.Text == "Shield"));

        Assert.True(panel.Cards.Unbind());
        items.Clear();
        Frame(world);
        Assert.Equal(2, panel.Cards.Items.Count);

        Assert.Throws<InvalidOperationException>(() => panel.Cards.Bind(items, (Stray other, string item) => { }));
    }

    /// <summary>
    /// A text is given a font by its key, found by the identity it carries or by its address, which the
    /// engine draws it in over its sheets (<c>abyss_core::ui::font</c>).
    /// </summary>
    [Fact]
    public void ATextIsGivenAFontByItsKey()
    {
        Directory.CreateDirectory(Path.Combine(_root, "fonts"));
        File.WriteAllBytes(Path.Combine(_root, "fonts", "round.ttf"), [0, 1, 0, 0]);
        (World world, Panel panel) = Shown();

        AssetGuid round = world.SceneLoader.Database!.IdOf("fonts/round.ttf");
        Assert.Equal("fonts/round.ttf", world.PathOf(FontAddress.FromId(round)));
        Assert.Equal("fonts/pixel.ttf", world.PathOf(new FontAddress("fonts/pixel.ttf")));
        panel.Score.SetFont(FontAddress.FromId(round));
        panel.Score.SetFont(new FontAddress("fonts/pixel.ttf"));
        Frame(world);
        Assert.Throws<ArgumentNullException>(() => panel.Score.SetFont(null!));
    }

    /// <summary>
    /// A card given its icon as it is shown - a region of an image the game made - keeps it once its
    /// stylesheet styles it, rather than the image its file gives the icon: what the game's code
    /// sets is drawn over the card's sheets.
    /// </summary>
    [Fact]
    public void ACardsIconSetAsItIsShownIsKeptOnceItIsStyled()
    {
        File.WriteAllText(Path.Combine(_root, "ui", "icon card.css"), ".icon { width: 48px; height: 48px; }");
        File.WriteAllText(Path.Combine(_root, "ui", "icon card.ui"), IconTemplateText);
        (World world, Panel panel) = Shown();
        AssetGuid id = world.SceneLoader.Database!.IdOf(IconTemplate);
        world.Ui.Register<IconCard>(id, static () => new IconCard());
        PrefabId template = world.LoadPrefab(id);
        Until(world, () => world.StateOf(template) == AssetState.Loaded);
        world.Release(template);

        ImageId sheet = world.CreateImage(4, 2, new byte[4 * 2 * 4]);
        List<int> items = [0, 1];
        panel.Cards.Bind(items, (IconCard card, int item) => card.Icon.SetImage(sheet, ImageRegion.At(item * 2f, 0f, 2f, 2f)));
        IconCard[] cards = [.. panel.Cards.Items.OfType<IconCard>()];
        Assert.Equal(2, cards.Length);

        ComponentId image = world.ComponentByName("ImageNode")!.Value;
        ComponentId node = world.ComponentByName("Node")!.Value;
        Until(world, () => cards.All(card => world.ChoicesIn(card.Icon.Entity, node)["width"] == "{\"Px\":48.0}"));
        Frame(world);
        for (int at = 0; at < cards.Length; at++)
        {
            IReadOnlyDictionary<string, string> drawn = world.ChoicesIn(cards[at].Icon.Entity, image);
            Assert.DoesNotContain("Circle", drawn.GetValueOrDefault("image") ?? "", StringComparison.Ordinal);
            Assert.Contains($"[{at * 2}.0,0.0]", drawn["rect"], StringComparison.Ordinal);
        }
    }
}
