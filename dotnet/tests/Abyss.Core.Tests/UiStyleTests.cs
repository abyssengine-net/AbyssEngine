using System.Text;
using System.Text.Json;
using Abyss.Core.Scenes;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's interface styled by stylesheets: a document styled by the sheets it names and the
/// project's theme beneath them, the sheet a new document is made with, a sheet read again as it is
/// saved, classes given and taken away from code, and the settings that name the theme.
/// </summary>
public sealed class UiStyleTests : IDisposable
{
    private const string MenuPath = "ui/main menu.ui";
    private const string SheetPath = "ui/main menu.css";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-ui-style-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiStyleTests() => Directory.CreateDirectory(Path.Combine(_root, "ui"));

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
                { "id": 1, "name": "Main Camera", "components": { "UiDocument": { "document": { "ui": "{{document}}", "guid": "{{id}}" }, "sort_order": 0 } } }
              ]
            }
            """);
        return SceneFile.Apply(world, scene).Entities[0];
    }

    private sealed class Menu(ulong rootId = 0) : UiView
    {
        public UiElement ElementOf(ulong id) => Element(id);

        protected override ulong RootId => rootId;
    }

    /// <summary>The color a component of an element holds at <paramref name="path"/>, as eight-bit sRGB, or null where it holds none.</summary>
    private static (int Red, int Green, int Blue)? Color(World world, ulong entity, string component, string path = "0")
    {
        ComponentId id = world.ComponentByName(component)!.Value;
        string? json;
        try
        {
            if (!world.ChoicesIn(entity, id).TryGetValue(path, out json))
            {
                return null;
            }
        }
        catch (AbyssException)
        {
            // It does not carry the component, yet.
            return null;
        }

        using JsonDocument written = JsonDocument.Parse(json);
        JsonElement root = written.RootElement;
        if (root.TryGetProperty("Srgba", out JsonElement srgba))
        {
            return Bytes(srgba.GetProperty("red").GetDouble(), srgba.GetProperty("green").GetDouble(), srgba.GetProperty("blue").GetDouble());
        }

        // A color a transition moved is left in the space it moved through.
        if (root.TryGetProperty("LinearRgba", out JsonElement linear))
        {
            return Bytes(Gamma(linear.GetProperty("red").GetDouble()), Gamma(linear.GetProperty("green").GetDouble()), Gamma(linear.GetProperty("blue").GetDouble()));
        }

        if (root.TryGetProperty("Oklaba", out JsonElement oklab))
        {
            // Björn Ottosson's Oklab to linear sRGB (https://bottosson.github.io/posts/oklab/).
            double lightness = oklab.GetProperty("lightness").GetDouble();
            double a = oklab.GetProperty("a").GetDouble();
            double b = oklab.GetProperty("b").GetDouble();
            double l = Math.Pow(lightness + (0.3963377774 * a) + (0.2158037573 * b), 3);
            double m = Math.Pow(lightness - (0.1055613458 * a) - (0.0638541728 * b), 3);
            double s = Math.Pow(lightness - (0.0894841775 * a) - (1.2914855480 * b), 3);
            return Bytes(
                Gamma((4.0767416621 * l) - (3.3077115913 * m) + (0.2309699292 * s)),
                Gamma((-1.2684380046 * l) + (2.6097574011 * m) - (0.3413193965 * s)),
                Gamma((-0.0041960863 * l) - (0.7034186147 * m) + (1.7076147010 * s)));
        }

        Seen = json;
        return null;

        static (int, int, int) Bytes(double red, double green, double blue) =>
            ((int)Math.Round(Math.Clamp(red, 0, 1) * 255), (int)Math.Round(Math.Clamp(green, 0, 1) * 255), (int)Math.Round(Math.Clamp(blue, 0, 1) * 255));

        static double Gamma(double channel) => channel <= 0.0031308 ? 12.92 * channel : (1.055 * Math.Pow(channel, 1 / 2.4)) - 0.055;
    }

    /// <summary>Whether a color read is <paramref name="wanted"/> to within a step of each channel: one moved through Oklab comes back so.</summary>
    private static bool Near((int Red, int Green, int Blue)? read, (int Red, int Green, int Blue) wanted) =>
        read is { } color
        && Math.Abs(color.Red - wanted.Red) <= 1
        && Math.Abs(color.Green - wanted.Green) <= 1
        && Math.Abs(color.Blue - wanted.Blue) <= 1;

    /// <summary>The last color <see cref="Color"/> read that was not sRGB, as the engine wrote it.</summary>
    private static string? Seen { get; set; }

    /// <summary>A shown document's element by its name in the file.</summary>
    private static UiElement Named(Menu menu, string file, string name)
    {
        SceneDocument written = SceneJson.Parse(File.ReadAllText(file));
        return menu.ElementOf(written.Entities.Single(entity => entity.Name == name).Id!.Value);
    }

    private Menu Shown(World world)
    {
        string file = Path.Combine(_root, "ui", "main menu.ui");
        SceneDocument written = SceneJson.Parse(File.ReadAllText(file));
        Menu? made = null;
        world.Ui.Register(world.SceneLoader.Database!.IdOf(MenuPath), () => made = new Menu(written.Entities.Single(entity => entity.Name == "Screen").Id!.Value));
        ShowOn(world, MenuPath);
        Until(world, () => made is { Root: not 0 });
        return made!;
    }

    /// <summary>
    /// A new document made with its sheet is styled by it: the document keeps where each element is,
    /// the sheet what it looks like, by the classes the document gives each element.
    /// </summary>
    [Fact]
    public void ANewDocumentIsStyledByTheSheetBesideIt()
    {
        string file = Path.Combine(_root, "ui", "main menu.ui");
        File.WriteAllText(file, UiDocumentFiles.New(MenuPath, SheetPath));
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.css"), StyleSheetFiles.Starter());
        Assert.Equal([new UiSheetReference(SheetPath, AssetGuid.None)], UiDocumentFiles.SheetsIn(File.ReadAllText(file)));

        World world = Game();
        Menu menu = Shown(world);
        UiElement play = Named(menu, file, "Play");
        UiElement label = Named(menu, file, "Label");
        UiElement title = Named(menu, file, "Title");
        Until(world, () => Near(Color(world, play.Entity, "BackgroundColor"), (0xf2, 0xc1, 0x4e)));

        // And seen: shown as its instance is built and again as its class is made, it is hidden only
        // until its sheet is made.
        ComponentId visibility = world.ComponentByName("Visibility")!.Value;
        Until(world, () => world.ChoicesIn(menu.Root, visibility).Values.Single() != "\"Hidden\"");
        Assert.Equal((0x1b, 0x1f, 0x2b), Color(world, label.Entity, "TextColor"));
        Assert.Equal((0xf3, 0xef, 0xe6), Color(world, title.Entity, "TextColor"));
        Assert.True(play.HasClass("button"));
        Assert.False(play.HasClass("title"));

        // The document is laid out by itself: its column fills the screen whatever the sheet says.
        SceneDocument document = SceneJson.Parse(File.ReadAllText(file));
        Assert.Contains(document.Entities[0].Components, component => component.Name == "Node" && component.Fields.Count > 0);
    }

    /// <summary>
    /// A game's code gives an element a class, takes it away, toggles it and asks after it, one at a
    /// time and without garbage; the sheet restyles the element as it does. A name that is no class is
    /// refused, and an element that is not there has none and cannot be given one.
    /// </summary>
    [Fact]
    public void ClassesAreGivenAndTakenAwayFromCode()
    {
        string file = Path.Combine(_root, "ui", "main menu.ui");
        File.WriteAllText(file, UiDocumentFiles.New(MenuPath, SheetPath));
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.css"), StyleSheetFiles.Starter() + ".lit { background-color: #ff0000; }\n");

        World world = Game();
        Menu menu = Shown(world);
        UiElement play = Named(menu, file, "Play");
        Until(world, () => Near(Color(world, play.Entity, "BackgroundColor"), (0xf2, 0xc1, 0x4e)));

        play.AddClass("lit");
        Assert.True(play.HasClass("lit"));
        Assert.True(play.HasClass("button"), "its other classes stay");
        Until(world, () => Near(Color(world, play.Entity, "BackgroundColor"), (0xff, 0x00, 0x00)));

        Assert.False(play.ToggleClass("lit"));
        Until(world, () => Near(Color(world, play.Entity, "BackgroundColor"), (0xf2, 0xc1, 0x4e)));
        Assert.True(play.ToggleClass("lit"));
        play.ToggleClass("lit", false);
        Assert.False(play.HasClass("lit"));
        play.ToggleClass("lit", true);
        play.RemoveClass("lit");
        play.RemoveClass("lit");
        Assert.False(play.HasClass("lit"));

        Assert.Throws<AbyssException>(() => play.AddClass("two words"));
        Assert.Throws<AbyssException>(() => play.HasClass(string.Empty));
        Assert.False(menu.ElementOf(12345).HasClass("lit"));
        Assert.Throws<InvalidOperationException>(() => menu.ElementOf(12345).AddClass("lit"));

        play.ToggleClass("lit");
        play.ToggleClass("lit");
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int at = 0; at < 100; at++)
        {
            play.ToggleClass("lit");
            _ = play.HasClass("button");
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>
    /// The project's theme styles every document beneath its own sheets: what a document's sheet says
    /// as specifically is said over it, and the rest of it stands; none, the document's alone.
    /// </summary>
    [Fact]
    public void TheThemeIsBeneathADocumentsOwnSheets()
    {
        string file = Path.Combine(_root, "ui", "main menu.ui");
        File.WriteAllText(file, UiDocumentFiles.New(MenuPath, SheetPath));
        File.WriteAllText(Path.Combine(_root, "ui", "main menu.css"), ".button { background-color: #00ff00; }\n");
        File.WriteAllText(Path.Combine(_root, "ui", "theme.css"), ".button { background-color: #0000ff; } .title { color: #ff0000; }\n");

        World world = Game();
        world.UseUiSettings(new UiSettings { Theme = "ui/theme.css" });
        Menu menu = Shown(world);
        UiElement play = Named(menu, file, "Play");
        UiElement title = Named(menu, file, "Title");
        Until(world, () => Near(Color(world, title.Entity, "TextColor"), (0xff, 0x00, 0x00)));
        Assert.Equal((0x00, 0xff, 0x00), Color(world, play.Entity, "BackgroundColor"));

        Assert.Throws<AbyssException>(() => world.SetUiTheme("[]"));
    }

    /// <summary>A sheet saved again is read again as the editor asks, and the documents it styles restyled.</summary>
    [Fact]
    public void ASheetReadAgainRestylesItsDocuments()
    {
        string file = Path.Combine(_root, "ui", "main menu.ui");
        string sheet = Path.Combine(_root, "ui", "main menu.css");
        File.WriteAllText(file, UiDocumentFiles.New(MenuPath, SheetPath));
        File.WriteAllText(sheet, StyleSheetFiles.Starter());

        World world = Game();
        Menu menu = Shown(world);
        UiElement play = Named(menu, file, "Play");
        Until(world, () => Near(Color(world, play.Entity, "BackgroundColor"), (0xf2, 0xc1, 0x4e)));

        File.WriteAllText(sheet, StyleSheetFiles.Starter().Replace("#f2c14e", "#123456", StringComparison.Ordinal));
        world.ReloadStyleSheet(SheetPath);
        Until(world, () => Near(Color(world, play.Entity, "BackgroundColor"), (0x12, 0x34, 0x56)));
    }

    /// <summary>
    /// The settings a game's interface has as a whole: none and 1920 by 1080, matching the height,
    /// written and read back, the theme by its path and identity, and refused where they are not.
    /// </summary>
    [Fact]
    public void TheInterfacesSettingsAreWrittenAndReadBack()
    {
        var made = new UiSettings();
        Assert.Equal((null, 1920f, 1080f, 1f, true), (made.Theme, made.ReferenceWidth, made.ReferenceHeight, made.MatchHeight, made.Scaled));
        Assert.Equal("null", made.ThemeJson());
        Assert.Equal(made.ToJson(), UiSettings.Parse(made.ToJson()).ToJson());

        AssetGuid id = AssetGuid.Parse("00112233445566778899aabbccddeeff");
        var themed = new UiSettings { Theme = "ui/theme.css", ThemeId = id, ReferenceWidth = 1280f, ReferenceHeight = 720f, MatchHeight = 0.5f, Scaled = false };
        UiSettings read = UiSettings.Parse(themed.ToJson());
        Assert.Equal(("ui/theme.css", id, 1280f, 720f, 0.5f, false), (read.Theme, read.ThemeId, read.ReferenceWidth, read.ReferenceHeight, read.MatchHeight, read.Scaled));
        Assert.Equal("""{"css":"ui/theme.css","guid":"00112233445566778899aabbccddeeff"}""", themed.ThemeJson());
        Assert.Equal("""{"css":"ui/theme.css"}""", new UiSettings { Theme = "ui/theme.css" }.ThemeJson());

        string home = Path.Combine(_root, "game");
        Assert.Null(UiSettings.Read(home).Theme);
        themed.Write(home);
        Assert.Equal("ui/theme.css", UiSettings.Read(home).Theme);
        Assert.True(File.Exists(Path.Combine(home, "settings", "ui.json")));

        Assert.Throws<FormatException>(() => UiSettings.Parse("""{"abyssUi": 2}"""));
        Assert.Throws<FormatException>(() => UiSettings.Parse("""{"theme": null}"""));
        Assert.Throws<FormatException>(() => UiSettings.Parse("""{"abyssUi": 1, "reference": {"width": 0, "height": 1, "matchHeight": 1, "scaled": true}}"""));
        Assert.Throws<FormatException>(() => UiSettings.Parse("""{"abyssUi": 1, "theme": {"css": ""}}"""));
        Assert.Equal(1f, UiSettings.Parse("""{"abyssUi": 1, "reference": {"width": 10, "height": 10, "matchHeight": 4, "scaled": true}}""").MatchHeight);
    }

    /// <summary>
    /// A game plays with the interface's settings its pack holds, or its folders; one with none has
    /// the defaults, and one that cannot be read has the defaults and says why as it starts.
    /// </summary>
    [Fact]
    public void AGamePlaysWithTheInterfacesSettingsItsPackOrItsFoldersHold()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);
        Assert.Null(Player.Plan(home, []).Ui.Theme);

        new UiSettings { Theme = "ui/folder.css", ReferenceWidth = 800f }.Write(home);
        PlayerStart folders = Player.Plan(home, []);
        Assert.Equal(("ui/folder.css", 800f, (string?)null), (folders.Ui.Theme, folders.Ui.ReferenceWidth, folders.UiProblem));

        string beside = Path.Combine(home, Pack.Main);
        Packed(beside, new UiSettings { Theme = "ui/packed.css" }.ToJson());
        Assert.Equal("ui/packed.css", Player.Plan(home, []).Ui.Theme);

        string broken = Path.Combine(_root, "broken.abypack");
        Packed(broken, """{"abyssUi": 9}""");
        PlayerStart refused = Player.Plan(home, ["--pack", broken]);
        Assert.Null(refused.Ui.Theme);
        Assert.Contains("version 9", refused.UiProblem, StringComparison.Ordinal);

        File.Delete(beside);
        File.WriteAllText(UiSettings.FileIn(home), "not json");
        PlayerStart unread = Player.Plan(home, []);
        Assert.NotNull(unread.UiProblem);

        World world = Game();
        LogReader reader = LogReader.FromNow();
        Player.UseUi(world, unread);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("settings/ui.json could not be read, so the interface has no theme", StringComparison.Ordinal));
    }

    private static void Packed(string path, string? ui)
    {
        using PackWriter writer = PackWriter.Create(path, AssetGuid.Parse("00112233445566778899aabbccddeeff"));
        writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(new BuildSettings().ToJson()));
        if (ui is not null)
        {
            writer.Add(AssetGuid.None, 6, PackEntryKind.Settings, UiSettings.PathName, Encoding.UTF8.GetBytes(ui));
        }

        writer.Finish();
    }

    /// <summary>
    /// A document's sheets and its elements' classes are read from its text and written into it: the
    /// sheets on its top element in order, none written as no list; an element's classes tidied, and
    /// none taking the component away.
    /// </summary>
    [Fact]
    public void ADocumentsSheetsAndClassesAreEditedInItsText()
    {
        string text = UiDocumentFiles.New(MenuPath);
        Assert.Empty(UiDocumentFiles.SheetsIn(text));
        Assert.Equal(["Screen", "Title", "Play", "Label"], UiDocumentFiles.ElementsIn(text).Select(element => element.Name));
        Assert.Equal([0, 1, 1, 2], UiDocumentFiles.ElementsIn(text).Select(element => element.Depth));
        Assert.All(UiDocumentFiles.ElementsIn(text), element => Assert.Equal(string.Empty, element.Classes));

        AssetGuid id = AssetGuid.Parse("00112233445566778899aabbccddeeff");
        UiSheetReference[] sheets = [new("ui/a.css", id), new("ui/b.css", AssetGuid.None)];
        string styled = UiDocumentFiles.WithSheets(text, sheets)!;
        Assert.Equal(sheets, UiDocumentFiles.SheetsIn(styled));
        Assert.Null(UiDocumentFiles.WithSheets(styled, sheets));
        SceneDocument parsed = SceneJson.Parse(styled);
        Assert.Equal("""[{"css":"ui/a.css","guid":"00112233445566778899aabbccddeeff"},{"css":"ui/b.css"}]""",
            System.Text.Json.Nodes.JsonNode.Parse(parsed.Entities[0].Components.Single(component => component.Name == "UiStyleSheets").Fields.Single().Choice!)!.ToJsonString());

        string none = UiDocumentFiles.WithSheets(styled, [])!;
        Assert.Empty(UiDocumentFiles.SheetsIn(none));
        Assert.Equal("null", SceneJson.Parse(none).Entities[0].Components.Single(component => component.Name == "UiStyleSheets").Fields.Single().Choice);

        string classed = UiDocumentFiles.WithClasses(text, 2, "  button   wide ")!;
        Assert.Equal("button wide", UiDocumentFiles.ElementsIn(classed)[2].Classes);
        Assert.Null(UiDocumentFiles.WithClasses(classed, 2, "button wide"));
        Assert.Null(UiDocumentFiles.WithClasses(classed, 9, "x"));
        Assert.Null(UiDocumentFiles.WithSheets("not json", sheets));
        string bare = UiDocumentFiles.WithClasses(classed, 2, " ")!;
        Assert.DoesNotContain("UiClasses", bare, StringComparison.Ordinal);

        Assert.Equal("ui/main menu.css", StyleSheetFiles.BesideDocument(MenuPath));
        Assert.True(StyleSheetFiles.Is("ui/THEME.CSS"));
        Assert.False(StyleSheetFiles.Is("ui/theme.css.abyss"));
    }
}
