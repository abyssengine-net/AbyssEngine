using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A dropdown as a game's code has it: its pick read, set and heard, its options read and set, it
/// opened and closed, bound to a whole number as a slider is too, the class every document has on a
/// touch screen, and the game's own interface mirrored where it asks.
/// </summary>
public sealed class UiDropdownTests : IDisposable
{
    private const string SettingsPath = "ui/settings.ui";

    private const string Settings = """
        {
          "abyssScene": 14,
          "ui": { "class": "Settings" },
          "assets": [],
          "entities": [
            { "id": 1, "name": "Screen", "components": { "Node": { "width": { "Percent": 100.0 }, "height": { "Percent": 100.0 }, "flex_direction": "Column" } } },
            { "id": 2, "name": "Quality", "parent": 0, "components": { "Node": { "width": { "Px": 200.0 }, "height": { "Px": 40.0 } }, "UiDropdown": { "picked": 1, "opens": "UnderTheField" } } },
            { "id": 3, "name": "Label", "parent": 1, "components": { "Node": {}, "Text": { "0": "words" }, "UiDropdownLabel": {} } },
            { "id": 4, "name": "List", "parent": 1, "components": { "Node": { "position_type": "Absolute", "flex_direction": "Column" }, "UiDropdownList": {} } },
            { "id": 5, "name": "Low", "parent": 3, "components": { "Node": { "height": { "Px": 30.0 } }, "Text": { "0": "Low" }, "UiDropdownOption": {} } },
            { "id": 6, "name": "Medium", "parent": 3, "components": { "Node": { "height": { "Px": 30.0 } }, "Text": { "0": "Medium" }, "UiDropdownOption": {} } },
            { "id": 7, "name": "High", "parent": 3, "components": { "Node": { "height": { "Px": 30.0 } }, "Text": { "0": "High" }, "UiDropdownOption": {} } },
            { "id": 8, "name": "Volume", "parent": 0, "components": { "Node": { "width": { "Px": 200.0 }, "height": { "Px": 20.0 } }, "Slider": {}, "SliderValue": { "0": 0.0 }, "SliderRange": { "start": 0.0, "end": 10.0 } } },
            { "id": 9, "name": "Title", "parent": 0, "components": { "Node": {}, "Text": { "0": "Settings" } } }
          ]
        }
        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ui-dropdown-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiDropdownTests() => Directory.CreateDirectory(Path.Combine(_root, "ui"));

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

        public UiElement Screen => Element(1);

        public UiElement Quality => Element(2);

        public UiElement Low => Element(5);

        public UiElement High => Element(7);

        public UiElement Volume => Element(8);

        public UiElement Title => Element(9);

        protected override ulong RootId => 1;

        protected internal override void Dispatch(ulong element, UiEventKind kind, float value) =>
            Heard.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{element}:{kind}:{value}"));
    }

    private View Shown(World world)
    {
        File.WriteAllText(Path.Combine(_root, "ui", "settings.ui"), Settings);
        world.SceneLoader.Database = AssetDatabase.Open(_root);
        world.SceneLoader.Prefabs = new PrefabFolder(world.SceneLoader.Database);
        AssetGuid id = world.SceneLoader.Database.IdOf(SettingsPath);
        View? made = null;
        world.Ui.Register(id, () => made = new View());
        SceneDocument scene = SceneJson.Parse($$"""
            {
              "abyssScene": 14,
              "entities": [
                { "id": 1, "name": "Menu", "components": { "UiDocument": { "document": { "ui": "{{SettingsPath}}", "guid": "{{id}}" }, "sort_order": 0, "modal": false } } }
              ]
            }
            """);
        SceneFile.Apply(world, scene);
        Until(world, () => made is { Root: not 0 } && made.Quality.Exists);
        return made!;
    }

    /// <summary>
    /// A dropdown's pick is read with its words, set from code unheard, and a player's heard by its
    /// class with its place; a click on it opens it and one on an option picks it and closes it. What
    /// is no dropdown has no pick and no options, and refuses to be given any.
    /// </summary>
    [Fact]
    public void APickIsReadSetAndHeard()
    {
        World world = Game();
        View view = Shown(world);
        Assert.Equal(1, view.Quality.Picked);
        Assert.Equal("Medium", view.Quality.PickedText);
        Assert.Equal(["Low", "Medium", "High"], view.Quality.Options);

        view.Heard.Clear();
        view.Quality.Picked = 2;
        Frame(world);
        Assert.Equal("High", view.Quality.PickedText);
        view.Quality.Picked = -3;
        Assert.Equal(0, view.Quality.Picked);
        view.Quality.Picked = 2;
        Assert.Empty(view.Heard);

        view.Quality.SimulateClick();
        Assert.True(view.Quality.IsOpen);
        view.Low.SimulateClick();
        Until(world, () => view.Heard.Count > 0);
        Assert.Equal(["2:Changed:0"], view.Heard);
        Assert.Equal(0, view.Quality.Picked);
        Assert.False(view.Quality.IsOpen);

        view.Quality.Open();
        Assert.True(view.Quality.IsOpen);
        view.Quality.Close();
        Assert.False(view.Quality.IsOpen);

        Assert.Equal(0, view.Title.Picked);
        Assert.Empty(view.Title.Options);
        Assert.False(view.Title.IsOpen);
        Assert.Throws<InvalidOperationException>(() => view.Title.SetOptions(["x"]));
        Assert.Throws<InvalidOperationException>(view.Title.Open);
    }

    /// <summary>
    /// Options set from code are a dropdown's, in order, whatever script they are written in, the
    /// option picked staying where it is; one with no words is still one, and none are none; one
    /// holding the separator the words cross by is refused.
    /// </summary>
    [Fact]
    public void OptionsAreSetFromCode()
    {
        World world = Game();
        View view = Shown(world);
        view.Quality.SetOptions(["English", "Русский", "日本語", "العربية"]);
        Frame(world);
        Assert.Equal(["English", "Русский", "日本語", "العربية"], view.Quality.Options);
        Assert.Equal("Русский", view.Quality.PickedText);

        view.Quality.SetOptions(["Only"]);
        Assert.Equal(("Only", 0), (view.Quality.PickedText, view.Quality.Picked));
        view.Quality.SetOptions([string.Empty]);
        Assert.Equal([string.Empty], view.Quality.Options);
        view.Quality.SetOptions([string.Empty, "B"]);
        Assert.Equal([string.Empty, "B"], view.Quality.Options);
        view.Quality.SetOptions([]);
        Assert.Empty(view.Quality.Options);
        Assert.Throws<ArgumentException>(() => view.Quality.SetOptions(["a" + (char)0x1E + "b"]));
    }

    /// <summary>
    /// A dropdown bound to a whole number has that option picked as it changes and writes the player's
    /// pick; a slider bound to one moves to it and writes its value rounded; a text is bound to none.
    /// </summary>
    [Fact]
    public void ADropdownAndASliderAreBoundToWholeNumbers()
    {
        World world = Game();
        View view = Shown(world);
        int quality = 0;
        int volume = 3;
        view.Quality.Bind(() => quality, picked => quality = picked);
        view.Volume.Bind(() => volume, value => volume = value);
        Frame(world);
        Assert.Equal((0, 3f), (view.Quality.Picked, view.Volume.Value));

        quality = 2;
        Frame(world);
        Assert.Equal("High", view.Quality.PickedText);
        world.Ui.Heard(view.Volume.Entity, UiEventKind.Changed, 6.6f);
        Assert.Equal(7, volume);

        view.Quality.SimulateClick();
        view.Low.SimulateClick();
        Until(world, () => quality == 0);
        Assert.Equal(0, view.Quality.Picked);
        Assert.Throws<InvalidOperationException>(() => view.Title.Bind(() => 1));
    }

    /// <summary>
    /// Every shown document's top has the class <c>touch</c> while the game is on a touch screen, which
    /// a game's code can say; a computer's is not one.
    /// </summary>
    [Fact]
    public void ATouchScreensDocumentsHaveTheClassTouch()
    {
        World world = Game();
        View view = Shown(world);
        UiElement top = view.Screen;
        Assert.False(world.Ui.Touch);
        Assert.False(top.HasClass("touch"));

        world.Ui.Touch = true;
        Until(world, () => top.HasClass("touch"));
        Assert.True(world.Ui.Touch);
        world.Ui.Touch = false;
        Until(world, () => !top.HasClass("touch"));
    }

    /// <summary>
    /// A node of the game's interface is mirrored as the game asks, and no longer; what is no node, or
    /// is gone, is refused.
    /// </summary>
    [Fact]
    public void AGamesOwnInterfaceIsMirroredWhereItAsks()
    {
        World world = Game();
        View view = Shown(world);
        ComponentId mirror = world.ComponentByName("UiMirror")!.Value;
        world.Ui.Mirror(view.Screen.Entity);
        Assert.Contains(mirror, world.ComponentsOf(view.Screen.Entity));
        world.Ui.Mirror(view.Screen.Entity, mirrored: false);
        Assert.DoesNotContain(mirror, world.ComponentsOf(view.Screen.Entity));
        Assert.Throws<Abyss.Native.AbyssException>(() => world.Ui.Mirror(ulong.MaxValue));
    }
}
