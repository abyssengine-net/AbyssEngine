using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A document's controls as a game's code has them: a toggle turned and heard, its state and a
/// slider's value read and set, a text field's text read and written, and a modal document giving
/// its first element focus as it is shown.
/// </summary>
public sealed class UiControlsTests : IDisposable
{
    private const string SettingsPath = "ui/settings.ui";

    private const string Settings = """
        {
          "abyssScene": 1,
          "ui": { "class": "Settings" },
          "assets": [],
          "entities": [
            { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 }, "height": { "Percent": 100.0 }, "flex_direction": "Column" } } },
            { "id": 2, "name": "Resume", "parent": 0, "components": { "Button": {}, "Node": { "width": { "Px": 120.0 }, "height": { "Px": 30.0 } } } },
            { "id": 3, "name": "Music", "parent": 0, "components": { "Checkbox": {}, "Node": { "width": { "Px": 40.0 }, "height": { "Px": 20.0 } } } },
            { "id": 4, "name": "Volume", "parent": 0, "components": { "Node": { "width": { "Px": 200.0 }, "height": { "Px": 20.0 } }, "Slider": {}, "SliderStep": { "0": 0.1 }, "SliderValue": { "0": 0.5 } } },
            { "id": 5, "name": "Name", "parent": 0, "components": { "Node": { "width": { "Px": 200.0 }, "height": { "Px": 30.0 } }, "UiTextField": { "value": "Wanderer", "max_characters": 16 } } }
          ]
        }
        """;

    private const string Ages = """
        {
          "abyssScene": 1,
          "ui": { "class": "Settings" },
          "assets": [],
          "entities": [
            { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 }, "height": { "Percent": 100.0 }, "flex_direction": "Column" } } },
            { "id": 2, "name": "Resume", "parent": 0, "components": { "Button": {}, "Node": { "width": { "Px": 120.0 }, "height": { "Px": 30.0 } } } },
            { "id": 6, "name": "Age", "parent": 0, "components": { "Node": { "width": { "Px": 120.0 }, "height": { "Px": 30.0 } }, "UiNumberField": { "value": 30.0, "min": 0.0, "max": 120.0 } } },
            { "id": 7, "name": "Pin", "parent": 0, "components": { "Node": { "width": { "Px": 120.0 }, "height": { "Px": 30.0 } }, "UiTextField": { "value": "1234", "content": "Digits", "password": true } } }
          ]
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ui-controls-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiControlsTests() => Directory.CreateDirectory(Path.Combine(_root, "ui"));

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

    /// <summary>What the build would write half of: the document's class, hearing its controls.</summary>
    private sealed class View : UiView
    {
        public List<string> Heard { get; } = [];

        public UiElement Resume => Element(2);

        public UiElement Music => Element(3);

        public UiElement Volume => Element(4);

        public UiElement Name => Element(5);

        public UiElement Age => Element(6);

        public UiElement Pin => Element(7);

        protected override ulong RootId => 1;

        protected internal override void Dispatch(ulong element, UiEventKind kind, float value) =>
            Heard.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{element}:{kind}:{value}"));
    }

    private View Shown(World world, bool modal, string document = Settings, bool panel = false)
    {
        File.WriteAllText(Path.Combine(_root, "ui", "settings.ui"), document);
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        AssetGuid id = world.SceneLoader.Database.IdOf(SettingsPath);
        View? made = null;
        world.Ui.Register(id, () => made = new View());
        SceneDocument scene = SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Menu", "components": { "UiDocument": { "document": { "ui": "{{SettingsPath}}", "guid": "{{id}}" }, "sort_order": 0, "modal": {{(modal ? "true" : "false")}} }{{(panel ? ", \"UiPanel\": {}" : string.Empty)}} } }
              ]
            }
            """);
        SceneFile.Apply(world, scene);
        Until(world, () => made is { Root: not 0 } && made.Resume.Exists);
        return made!;
    }

    /// <summary>
    /// A toggle pressed is turned and heard by its class; its state and a slider's value are read
    /// and set from code, a slider's kept in its range, and setting one is not heard; what holds no
    /// value reads none and is left as it is.
    /// </summary>
    [Fact]
    public void AControlsValueIsHeardReadAndSet()
    {
        World world = Game();
        View view = Shown(world, modal: false);

        Assert.False(view.Music.Checked);
        Assert.Equal(0.5f, view.Volume.Value);
        view.Heard.Clear();
        view.Music.SimulateClick();
        Until(world, () => view.Heard.Count > 0);
        Assert.Equal(["3:Toggled:1"], view.Heard);
        Assert.True(view.Music.Checked);

        view.Heard.Clear();
        view.Music.Checked = false;
        view.Volume.Value = 4f;
        Frame(world);
        Frame(world);
        Assert.False(view.Music.Checked);
        Assert.Equal(1f, view.Volume.Value);
        Assert.Empty(view.Heard);

        Assert.False(view.Resume.Checked);
        Assert.Equal(0f, view.Resume.Value);
        view.Resume.Value = 0.3f;
        Assert.Equal(0f, view.Resume.Value);
        Assert.False(new View().Music.Checked);
        Assert.Throws<InvalidOperationException>(() => new View().Volume.Value = 1f);
    }

    /// <summary>
    /// A number field's number is read and set from code, kept in its range and whole, a value that
    /// is no number left out, unheard; bound to the game, it shows what the game holds, and each
    /// number in its range said in it is written back and heard as a number.
    /// </summary>
    [Fact]
    public void ANumberFieldsNumberIsReadSetAndBound()
    {
        World world = Game();
        View view = Shown(world, modal: false, document: Ages);
        Assert.Equal(30d, view.Age.Number);
        Assert.Equal(0d, view.Resume.Number);

        view.Heard.Clear();
        view.Age.Number = 150.7;
        Frame(world);
        Assert.Equal(120d, view.Age.Number);
        Assert.Equal("120", view.Age.Text);
        view.Age.Number = double.NaN;
        view.Resume.Number = 5;
        Frame(world);
        Assert.Equal(120d, view.Age.Number);
        Assert.Empty(view.Heard);

        int age = 40;
        view.Age.Bind(() => age, typed => age = typed);
        Until(world, () => view.Age.Number == 40d);
        Assert.Equal("40", view.Age.Text);
        view.Age.Text = "45";
        Until(world, () => age == 45);
        Assert.Contains("6:Changed:45", view.Heard);
        Assert.Throws<InvalidOperationException>(() => view.Resume.Bind(() => 1.5, _ => { }));
    }

    /// <summary>
    /// A password field's text reads as typed while it shows dots. Password switched off and on, as
    /// a show-password button does, keeps the text and is not heard. What is no text field has no
    /// Password, and setting it there changes nothing.
    /// </summary>
    [Fact]
    public void APasswordFieldIsReadAndShownAgain()
    {
        World world = Game();
        View view = Shown(world, modal: false, document: Ages);
        Assert.True(view.Pin.Password);
        Assert.Equal("1234", view.Pin.Text);

        view.Heard.Clear();
        view.Pin.Password = false;
        Frame(world);
        Assert.False(view.Pin.Password);
        Assert.Equal("1234", view.Pin.Text);
        view.Pin.Password = true;
        Frame(world);
        Assert.True(view.Pin.Password);
        Assert.Empty(view.Heard);

        view.Pin.Text = "5678";
        Frame(world);
        Assert.Equal("5678", view.Pin.Text);
        Assert.False(view.Resume.Password);
        view.Resume.Password = true;
        Assert.False(view.Resume.Password);
    }

    /// <summary>
    /// The field being typed into is the one with focus, with the keys it takes, where it is drawn, and a number that
    /// changes as focus comes to a field and stays while it keeps it; nothing while a button has focus.
    /// </summary>
    [Fact]
    public void TheFieldBeingTypedIntoIsTheFocusedOne()
    {
        World world = Game();
        View view = Shown(world, modal: false, document: Ages);
        Assert.Null(world.Ui.Typing);

        view.Age.Focus();
        Frame(world);
        UiTyping age = world.Ui.Typing ?? throw new InvalidOperationException("no field typed into");
        Assert.Equal(view.Age.Entity, age.Element.Entity);
        Assert.Equal(UiKeys.Digits, age.Keys);
        Assert.True(age.Width > 0f && age.Height > 0f, $"laid out: {age.Width} by {age.Height}");
        Frame(world);
        Assert.Equal(age.Asked, world.Ui.Typing?.Asked);
        Assert.Same(age.Element, world.Ui.Typing?.Element);

        view.Pin.Focus();
        Frame(world);
        UiTyping pin = world.Ui.Typing ?? throw new InvalidOperationException("no field typed into");
        Assert.Equal((view.Pin.Entity, UiKeys.Pin), (pin.Element.Entity, pin.Keys));
        Assert.NotEqual(age.Asked, pin.Asked);
        Assert.True(pin.Y > age.Y, "below the age");

        view.Resume.Focus();
        Frame(world);
        Assert.Null(world.Ui.Typing);
    }

    /// <summary>A text field says its document's text, which code reads and writes.</summary>
    [Fact]
    public void ATextFieldsTextIsReadAndWritten()
    {
        World world = Game();
        View view = Shown(world, modal: false);
        Assert.Equal("Wanderer", view.Name.Text);
        view.Name.Text = "Hero";
        Frame(world);
        Assert.Equal("Hero", view.Name.Text);
    }

    /// <summary>
    /// A document's elements that can have focus are listed by their ids with how focus moves between
    /// them; one is ticked to have focus first, every other let go of, and a direction picked, kept as
    /// the element's id as a document names an entity, and left to the guess again, the document
    /// otherwise as it was.
    /// </summary>
    [Fact]
    public void ADocumentsNavigationIsReadAndWritten()
    {
        IReadOnlyList<UiElementNavigation> listed = UiDocumentFiles.NavigationIn(Settings);
        Assert.Equal(["Resume", "Music", "Volume", "Name"], listed.Select(element => element.Name));
        Assert.Equal([1, 2, 3, 4], listed.Select(element => element.Index));
        Assert.Equal([2UL, 3UL, 4UL, 5UL], listed.Select(element => element.Id));
        Assert.All(listed, element => Assert.False(element.First));
        Assert.All(listed, element => Assert.Equal(0UL, element.Toward(UiDirection.Down)));

        string volumeFirst = UiDocumentFiles.WithFocusFirst(Settings, 3, true)!;
        string resumeFirst = UiDocumentFiles.WithFocusFirst(volumeFirst, 1, true)!;
        Assert.Equal(["Resume"], UiDocumentFiles.NavigationIn(resumeFirst).Where(element => element.First).Select(element => element.Name));
        Assert.Null(UiDocumentFiles.WithFocusFirst(resumeFirst, 1, true));
        Assert.Null(UiDocumentFiles.WithFocusFirst(resumeFirst, 9, true));
        string none = UiDocumentFiles.WithFocusFirst(resumeFirst, 1, false)!;
        Assert.DoesNotContain("UiFocusFirst", none, StringComparison.Ordinal);

        string down = UiDocumentFiles.WithDirection(Settings, 1, UiDirection.Down, 5)!;
        Assert.Equal(
            """{"down":{"entity":5}}""",
            System.Text.Json.Nodes.JsonNode.Parse(down)!["entities"]![1]!["components"]!["UiNavigation"]!.ToJsonString());
        string both = UiDocumentFiles.WithDirection(down, 1, UiDirection.Left, 3)!;
        UiElementNavigation resume = UiDocumentFiles.NavigationIn(both)[0];
        Assert.Equal((5UL, 3UL, 0UL, 0UL), (resume.Down, resume.Left, resume.Up, resume.Right));
        Assert.Null(UiDocumentFiles.WithDirection(both, 1, UiDirection.Down, 5));
        string guessed = UiDocumentFiles.WithDirection(UiDocumentFiles.WithDirection(both, 1, UiDirection.Down, 0)!, 1, UiDirection.Left, 0)!;
        Assert.DoesNotContain("UiNavigation", guessed, StringComparison.Ordinal);
        Assert.Equal(
            System.Text.Json.Nodes.JsonNode.Parse(Settings)!.ToJsonString(),
            System.Text.Json.Nodes.JsonNode.Parse(guessed)!.ToJsonString());
    }

    /// <summary>
    /// Each edit the Inspector makes of a document leaves its keys where a save of a scene puts them,
    /// whatever order the file had them in: an entity's components by name, one added landing among
    /// them rather than last, and the directions in the order of UiNavigation's fields. A new
    /// document starts so.
    /// </summary>
    [Fact]
    public void AnEditOfADocumentKeepsItsKeysAsASaveWritesThem()
    {
        const string scrambled = """
            {
              "entities": [
                { "components": { "Node": {}, "Button": {} }, "name": "Play", "id": 1 }
              ],
              "abyssScene": 1
            }
            """;
        static string[] Keys(System.Text.Json.Nodes.JsonNode? node) => [.. node!.AsObject().Select(pair => pair.Key)];

        string classed = UiDocumentFiles.WithClass(scrambled, "Menu")!;
        System.Text.Json.Nodes.JsonNode document = System.Text.Json.Nodes.JsonNode.Parse(classed)!;
        Assert.Equal(["abyssScene", "ui", "entities"], Keys(document));
        Assert.Equal(["id", "name", "components"], Keys(document["entities"]![0]));
        Assert.Equal(["Button", "Node"], Keys(document["entities"]![0]!["components"]));

        string edited = UiDocumentFiles.WithSheets(classed, [new UiSheetReference("ui/menu.css", AssetGuid.None)])!;
        edited = UiDocumentFiles.WithFocusFirst(edited, 0, true)!;
        edited = UiDocumentFiles.WithDirection(edited, 0, UiDirection.Right, 3)!;
        edited = UiDocumentFiles.WithDirection(edited, 0, UiDirection.Up, 2)!;
        edited = UiDocumentFiles.WithClasses(edited, 0, "wide")!;
        System.Text.Json.Nodes.JsonNode components = System.Text.Json.Nodes.JsonNode.Parse(edited)!["entities"]![0]!["components"]!;
        Assert.Equal(["Button", "Node", "UiClasses", "UiFocusFirst", "UiNavigation", "UiStyleSheets"], Keys(components));
        Assert.Equal(["up", "right"], Keys(components["UiNavigation"]));

        foreach (string made in (string[])[UiDocumentFiles.New("ui/menu.ui"), UiDocumentFiles.New("ui/menu.ui", "ui/menu.css")])
        {
            Assert.All(
                System.Text.Json.Nodes.JsonNode.Parse(made)!["entities"]!.AsArray(),
                entity => Assert.Equal(Keys(entity!["components"]).Order(StringComparer.Ordinal), Keys(entity!["components"])));
        }
    }

    /// <summary>
    /// What the Inspector writes of a document's navigation is what the engine reads: the element
    /// ticked first has focus as a modal document is shown, and a direction picked goes to the element
    /// made of the one it names, renamed since or not.
    /// </summary>
    [Fact]
    public void ADocumentsNavigationAsWrittenIsTheEnginesOwn()
    {
        string written = UiDocumentFiles.WithDirection(UiDocumentFiles.WithFocusFirst(Settings, 2, true)!, 2, UiDirection.Up, 5)!;
        string renamed = written.Replace("\"name\": \"Name\"", "\"name\": \"Player\"", StringComparison.Ordinal);
        Assert.NotEqual(written, renamed);
        foreach (string document in (string[])[written, renamed])
        {
            World world = Game();
            View view = Shown(world, modal: true, document);
            Assert.True(view.Music.Focused, "the one ticked first");

            ComponentId navigation = world.ComponentByName("UiNavigation")!.Value;
            ComponentLayout layout = world.LayoutOf(navigation)!;
            var bytes = new byte[layout.Size];
            world.ReadComponent(view.Music.Entity, navigation, bytes);
            Assert.Equal(view.Name.Entity, BitConverter.ToUInt64(bytes, layout["up"].Offset));
            Assert.Equal(0UL, BitConverter.ToUInt64(bytes, layout["down"].Offset));
        }
    }

    /// <summary>A modal document gives its first element focus as it is shown; one that is not, none.</summary>
    [Fact]
    public void AModalDocumentFocusesItsFirstElement()
    {
        World world = Game();
        View modal = Shown(world, modal: true);
        Assert.True(modal.Resume.Focused);

        World other = Game();
        View plain = Shown(other, modal: false);
        Assert.False(plain.Resume.Focused);
    }

    /// <summary>
    /// A panel in the world is engaged from a game's code: its first element given focus, said to be
    /// engaged, and let go of; what is no panel is not, and with no camera none is in front.
    /// </summary>
    [Fact]
    public void APanelIsEngagedAndLetGoOfFromCode()
    {
        World world = Game();
        View view = Shown(world, modal: false, panel: true);
        Until(world, () => world.Ui.Engage(view.Owner));
        Assert.Equal(view.Owner, world.Ui.Engaged);
        Assert.True(view.Resume.Focused, "its first element");
        Assert.True(world.Ui.Engage(view.Owner), "engaged already");

        Assert.True(world.Ui.Release());
        Assert.Equal(0ul, world.Ui.Engaged);
        Assert.False(view.Resume.Focused);
        Assert.False(world.Ui.Release(), "nothing to let go of");
        Assert.False(world.Ui.Engage(0));
        Assert.Equal(0ul, world.Ui.PanelInFront);

        World other = Game();
        View plain = Shown(other, modal: false);
        Assert.False(other.Ui.Engage(plain.Owner), "no panel");
        Assert.Equal(0ul, other.Ui.Engaged);
    }

    /// <summary>
    /// A game's documents let go of once its world's frame loop has ended - the editor closed as
    /// the game played, which took the world with it - each gone from what is shown, and nothing
    /// asked of the world, which would throw.
    /// </summary>
    [Fact]
    public void DocumentsAreLetGoOfOnceTheFrameLoopHasEnded()
    {
        World world = Game();
        File.WriteAllText(Path.Combine(_root, "ui", "settings.ui"), Settings);
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        AssetGuid id = world.SceneLoader.Database.IdOf(SettingsPath);
        View? made = null;
        world.Ui.Register(id, () => made = new View());
        SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": 1,
              "entities": [
                { "id": 1, "name": "Menu", "components": { "UiDocument": { "document": { "ui": "{{SettingsPath}}", "guid": "{{id}}" }, "sort_order": 0, "modal": false } } }
              ]
            }
            """));

        // As the editor runs a game: the loop Bevy's, the game's frame inside it.
        int frames = 0;
        world.RunFrameLoop(_ =>
        {
            world.SceneLoader.Step();
            world.StepAsync(1f / 60f);
            world.Tick();
            return (made is { Root: not 0 } && made.Resume.Exists) || ++frames > 2_000;
        });
        Assert.True(made is { Root: not 0 }, "shown as the loop ran");
        Assert.True(world.LoopEnded);

        world.Ui.End(despawn: true);
        Assert.Equal(0, world.Ui.ShownCount);
    }
}
