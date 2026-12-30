using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A UI document in the Project panel: made in the assets from the Create menu, its class named for
/// it and following it as it is named, renamed and copied - unless somebody chose it - and opened in
/// the code editor; and what a UI Document's slot offers.
/// </summary>
public sealed class UiDocumentFileTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-ui-files-{Guid.NewGuid():N}");

    public UiDocumentFileTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "ui"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private string In(string path) => Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));

    private string? ClassOf(string path) => UiDocumentFiles.ClassIn(File.ReadAllText(In(path)));

    private ProjectViewModel Project()
    {
        var project = new ProjectViewModel();
        project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        return project;
    }

    /// <summary>
    /// A UI document is made under the assets and nowhere else, picked with its name being typed and
    /// its class named for it; the name typed names its class too, and a second made beside a first
    /// is numbered, its class with it.
    /// </summary>
    [Fact]
    public void AUiDocumentIsMadeUnderTheAssetsItsClassNamedForIt()
    {
        ProjectViewModel project = Project();
        project.OpenFolder(project.FolderAt("scripts")!);
        Assert.Equal("A UI document is made in the assets folder", project.Making.WhyNoUiDocument);
        Assert.Null(project.Making.NewUiDocument());

        project.OpenFolder(project.FolderAt("assets/ui")!);
        Assert.Null(project.Making.WhyNoUiDocument);
        FileChange made = project.Making.NewUiDocument()!;
        Assert.True(made.Done);
        Assert.Equal("made the UI document assets/ui/NewUIDocument.ui", made.Said);
        Assert.Equal("NewUIDocumentView", ClassOf("assets/ui/NewUIDocument.ui"));
        Assert.Same(project.Picked, project.Renaming);

        AssetEntryViewModel picked = Assert.IsType<AssetEntryViewModel>(project.Picked);
        Assert.Equal(AssetFlavor.UiDocument, picked.Flavor);
        Assert.True(picked.IsUiDocument);
        Assert.True(picked.Usable);
        Assert.False(picked.Loadable);
        Assert.Equal(["UiDocument"], picked.Kinds);
        Assert.Equal("a UI document: a UI Document shows it as the game plays; opens in the code editor", picked.Report);

        project.RenameText = "main menu";
        Assert.True(project.EndRename(true)!.Done);
        Assert.Equal("MainMenuView", ClassOf("assets/ui/main menu.ui"));
        Assert.Equal(["ui/main menu.ui"], project.UiDocuments);

        project.Making.NewUiDocument();
        project.EndRename(false);
        Assert.Equal("assets/ui/NewUIDocument1.ui", project.Making.NewUiDocument()!.To);
        Assert.Equal("NewUIDocument1View", ClassOf("assets/ui/NewUIDocument1.ui"));
        Assert.Equal("No project is open, and a UI document is made in its assets", new ProjectViewModel().Making.WhyNoUiDocument);
    }

    /// <summary>
    /// A document renamed keeps a class somebody chose, and one copied is given its copy's name's,
    /// as two documents of one class are a build that fails; the rest of it as it was.
    /// </summary>
    [Fact]
    public void AChosenClassIsKeptAndACopyIsGivenItsOwn()
    {
        File.WriteAllText(In("assets/ui/hud.ui"), UiDocumentFiles.WithClass(UiDocumentFiles.New("ui/hud.ui"), "Overlay"));
        ProjectViewModel project = Project();
        project.OpenFolder(project.FolderAt("assets/ui")!);

        Assert.True(project.BeginRename(project.Contents.Single(item => item.Name == "hud.ui")));
        project.RenameText = "heads up";
        Assert.True(project.EndRename(true)!.Done);
        Assert.Equal("Overlay", ClassOf("assets/ui/heads up.ui"));

        FileChange copied = project.Duplicate(project.Contents.Single(item => item.Name == "heads up.ui"))!;
        Assert.True(copied.Done);
        Assert.Equal(UiDocumentFiles.ClassFor(copied.To), ClassOf(copied.To));
        Assert.NotEqual("Overlay", ClassOf(copied.To));
        Assert.Equal(
            ["Screen", "Title", "Play", "Label"],
            Abyss.Core.Scenes.SceneJson.Parse(File.ReadAllText(In(copied.To))).Entities.Select(entity => entity.Name));
    }

    /// <summary>
    /// A document picked lists its elements that can have focus; one ticked to have it first, which
    /// lets go of any other, and a direction picked by its element's id, each written into the document
    /// as it is changed; two elements of one name are told apart by their place among those of it.
    /// </summary>
    [Fact]
    public void ADocumentPickedEditsItsNavigation()
    {
        File.WriteAllText(In("assets/ui/settings.ui"), """
            {
              "abyssScene": 1,
              "ui": { "class": "Settings" },
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": {} } },
                { "id": 2, "name": "Title", "parent": 0, "components": { "Text": { "0": "Settings" } } },
                { "id": 3, "name": "Music", "parent": 0, "components": { "Checkbox": {} } },
                { "id": 4, "name": "Back", "parent": 0, "components": { "Button": {} } },
                { "id": 5, "name": "Back", "parent": 0, "components": { "Button": {} } },
                { "id": 6, "parent": 0, "components": { "Button": {} } }
              ]
            }
            """);
        ProjectViewModel project = Project();
        project.OpenFolder(project.FolderAt("assets/ui")!);
        project.Picked = project.Contents.Single(item => item.Name == "settings.ui");
        UiDocumentFileViewModel file = Assert.IsType<UiDocumentFileViewModel>(project.Inspected);
        string Text() => File.ReadAllText(In("assets/ui/settings.ui"));
        List<string> edits = [];
        project.DocumentEdited += change => edits.Add(change.Name);

        Assert.Equal(["Music", "Back", "Back", ""], file.Navigation.Select(element => element.Name));
        Assert.Equal(["Music", "Back", "Back 2", "(no name)", "Missing"], [.. new ulong[] { 3, 4, 5, 6, 9 }.Select(file.LabelOf)]);
        Assert.Null(file.SetFocusFirst(2, true));
        Assert.Null(file.SetFocusFirst(3, true));
        Assert.Equal([false, true, false, false], file.Navigation.Select(element => element.First));
        Assert.Null(file.SetDirection(3, UiDirection.Up, 5));
        Assert.Equal(5UL, file.Navigation[1].Up);
        Assert.Equal(5UL, UiDocumentFiles.NavigationIn(Text())[1].Up);
        Assert.Equal("Up to Back 2 in settings.ui", edits[^1]);
        Assert.Equal(["Screen", "Title", "Music", "Back", "Back", ""], file.Elements.Select(element => element.Name));
    }

    /// <summary>
    /// A document's controls each list every handler they call, as the build declares it: a slider
    /// both its change and its change ended, a text field both its change and its submission.
    /// </summary>
    [Fact]
    public void ADocumentsControlsListEveryHandlerTheyCall()
    {
        File.WriteAllText(In("assets/ui/settings.ui"), """
            {
              "abyssScene": 1,
              "ui": { "class": "Settings" },
              "entities": [
                { "id": 1, "name": "Screen", "components": { "Node": {} } },
                { "id": 2, "name": "Music", "parent": 0, "components": { "Checkbox": {} } },
                { "id": 3, "name": "Volume", "parent": 0, "components": { "Slider": {} } },
                { "id": 4, "name": "Name", "parent": 0, "components": { "UiTextField": { "value": "Hero" } } }
              ]
            }
            """);
        ProjectViewModel project = Project();
        project.OpenFolder(project.FolderAt("assets/ui")!);
        project.Picked = project.Contents.Single(item => item.Name == "settings.ui");

        UiDocumentFileViewModel file = Assert.IsType<UiDocumentFileViewModel>(project.Inspected);
        Assert.Equal(
            [
                "OnMusicToggled(bool on)",
                "OnVolumeChanged(float value)",
                "OnVolumeChangeEnded(float value)",
                "OnNameChanged()",
                "OnNameSubmitted(string text)",
                "OnShown()",
                "OnHidden()",
                "OnCancel()",
            ],
            file.Handlers);
    }

    /// <summary>
    /// A document picked shows its class, its elements as the class names them and the handlers its
    /// script can implement; Create Script makes that script in the scripts folder and opens it, and
    /// it is found again after; the class renamed is renamed in the script too, and a name that is
    /// no class's refused. With no game, no script is made.
    /// </summary>
    [Fact]
    public void ADocumentPickedShowsItsClassAndMakesItsScript()
    {
        File.WriteAllText(In("assets/ui/main menu.ui"), UiDocumentFiles.New("ui/main menu.ui"));
        ProjectViewModel project = Project();
        project.Scripts = new ScriptTemplate("scripts", (space, name) => $"namespace {space}; struct {name} {{ }}")
        {
            Namespace = () => "Made.Game",
            Document = (space, name, document, handlers) => $"// {document} in {space}\npartial class {name}\n{{\n    // {string.Join(", ", handlers)}\n}}\n",
        };
        List<string> opened = [];
        project.OpenRequested += opened.Add;
        project.OpenFolder(project.FolderAt("assets/ui")!);
        project.Picked = project.Contents.Single(item => item.Name == "main menu.ui");

        UiDocumentFileViewModel file = Assert.IsType<UiDocumentFileViewModel>(project.Inspected);
        Assert.Equal(("UI Document", "MainMenuView"), (file.Kind, file.Class));
        Assert.Equal(["Screen", "Title", "Play", "Label"], file.Members);
        Assert.Equal(["OnPlayClicked()", "OnPlayPressed()", "OnShown()", "OnHidden()", "OnCancel()"], file.Handlers);
        Assert.Null(file.Script);
        Assert.Null(file.WhyNoScript);

        Assert.Null(file.OpenScript());
        Assert.Equal("scripts/MainMenuView.cs", file.Script);
        Assert.Equal(In("scripts/MainMenuView.cs"), Assert.Single(opened));
        Assert.Equal("// ui/main menu.ui in Made.Game\npartial class MainMenuView\n{\n    // OnPlayClicked(), OnPlayPressed(), OnShown(), OnHidden(), OnCancel()\n}\n", File.ReadAllText(In("scripts/MainMenuView.cs")));
        Assert.Contains(project.Tops.SelectMany(Files), path => path == "scripts/MainMenuView.cs");
        Assert.Null(file.OpenScript());
        Assert.Equal(2, opened.Count);

        Assert.Contains("cannot name a class", file.Rename("Pause Menu"), StringComparison.Ordinal);
        Assert.Contains("cannot name a class", file.Rename("2Pause"), StringComparison.Ordinal);
        Assert.Null(file.Rename("PauseMenu"));
        Assert.Equal("PauseMenuView", file.Class);
        Assert.Equal("PauseMenuView", ClassOf("assets/ui/main menu.ui"));
        Assert.Contains("partial class PauseMenuView\n", File.ReadAllText(In("scripts/MainMenuView.cs")), StringComparison.Ordinal);
        Assert.Null(file.Rename("CreditsView"));
        Assert.Equal("CreditsView", file.Class);
        Assert.Null(file.Rename("PauseMenu"));
        Assert.Equal("scripts/MainMenuView.cs", file.Script);

        project.Picked = project.Contents.Single(item => item.Name == "main menu.ui");
        Assert.Equal("scripts/MainMenuView.cs", Assert.IsType<UiDocumentFileViewModel>(project.Inspected).Script);

        ProjectViewModel bare = Project();
        bare.OpenFolder(bare.FolderAt("assets/ui")!);
        bare.Picked = bare.Contents.Single(item => item.Name == "main menu.ui");
        UiDocumentFileViewModel unscripted = Assert.IsType<UiDocumentFileViewModel>(bare.Inspected);
        Assert.NotNull(unscripted.WhyNoScript);
        Assert.Equal(unscripted.WhyNoScript, unscripted.OpenScript());

        static IEnumerable<string> Files(FolderViewModel folder) =>
            folder.Files.Select(file => file.Path).Concat(folder.Folders.SelectMany(Files));
    }

    /// <summary>
    /// A UI document is made with a stylesheet of its name beside it holding its look, which it names
    /// and its elements' classes select; renamed, the sheet goes with it and is named where it is
    /// now; a sheet it does not name, or one of another name, stays.
    /// </summary>
    [Fact]
    public void ANewDocumentIsMadeWithASheetThatFollowsItsName()
    {
        ProjectViewModel project = Project();
        project.OpenFolder(project.FolderAt("assets/ui")!);
        project.Making.NewUiDocument();
        Assert.Equal(StyleSheetFiles.Starter(), File.ReadAllText(In("assets/ui/NewUIDocument.css")));
        string made = File.ReadAllText(In("assets/ui/NewUIDocument.ui"));
        Assert.Equal(["ui/NewUIDocument.css"], UiDocumentFiles.SheetsIn(made).Select(sheet => sheet.Path));
        Assert.Equal(["screen", "title", "button", "button-label"], UiDocumentFiles.ElementsIn(made).Select(element => element.Classes));
        Assert.Equal("NewUIDocumentView", UiDocumentFiles.ClassIn(made));

        project.RenameText = "main menu";
        Assert.True(project.EndRename(true)!.Done);
        Assert.False(File.Exists(In("assets/ui/NewUIDocument.css")));
        Assert.True(File.Exists(In("assets/ui/main menu.css")));
        Assert.Equal(["ui/main menu.css"], UiDocumentFiles.SheetsIn(File.ReadAllText(In("assets/ui/main menu.ui"))).Select(sheet => sheet.Path));
        Assert.Equal(["ui/main menu.css"], project.StyleSheets);

        // One whose sheet is taken leaves it, and one naming none takes none along.
        File.WriteAllText(In("assets/ui/hud.ui"), UiDocumentFiles.New("ui/hud.ui"));
        File.WriteAllText(In("assets/ui/hud.css"), ".a { }");
        project = Project();
        project.OpenFolder(project.FolderAt("assets/ui")!);
        Assert.True(project.BeginRename(project.Contents.Single(item => item.Name == "hud.ui")));
        project.RenameText = "overlay";
        Assert.True(project.EndRename(true)!.Done);
        Assert.True(File.Exists(In("assets/ui/hud.css")));
        Assert.False(File.Exists(In("assets/ui/overlay.css")));
    }

    /// <summary>
    /// A stylesheet is made under the assets and nowhere else, from the Create menu, picked with its
    /// name being typed; it is opened in the code editor, its text shown, and offered to documents.
    /// </summary>
    [Fact]
    public void AStyleSheetIsMadeUnderTheAssets()
    {
        ProjectViewModel project = Project();
        List<string> opened = [];
        project.OpenRequested += opened.Add;
        project.OpenFolder(project.FolderAt("scripts")!);
        Assert.Equal("A stylesheet is made in the assets folder", project.Making.WhyNoStyleSheet);
        Assert.Null(project.Making.NewStyleSheet());

        project.OpenFolder(project.FolderAt("assets/ui")!);
        FileChange made = project.Making.NewStyleSheet()!;
        Assert.Equal("made the stylesheet assets/ui/NewStyleSheet.css", made.Said);
        Assert.Equal(StyleSheetFiles.New(), File.ReadAllText(In("assets/ui/NewStyleSheet.css")));
        Assert.Same(project.Picked, project.Renaming);
        project.EndRename(false);

        AssetEntryViewModel picked = Assert.IsType<AssetEntryViewModel>(project.Picked);
        Assert.Equal((AssetFlavor.StyleSheet, true, true), (picked.Flavor, picked.IsStyleSheet, picked.Usable));
        Assert.Equal(["StyleSheet", "Css"], picked.Kinds);
        Assert.Equal("a stylesheet: the UI documents naming it are styled by it; opens in the code editor", picked.Report);
        Assert.Equal(["ui/NewStyleSheet.css"], project.StyleSheets);

        ScriptViewModel shown = Assert.IsType<ScriptViewModel>(project.Inspected);
        Assert.Equal("stylesheet", shown.Kind);
        Assert.Contains(".panel {", shown.Lines);
        project.RequestAction(picked);
        Assert.Equal(In("assets/ui/NewStyleSheet.css"), Assert.Single(opened));
        Assert.Equal("No project is open, and a stylesheet is made in its assets", new ProjectViewModel().Making.WhyNoStyleSheet);
    }

    /// <summary>
    /// A font under the assets is a file of its own kind, which a stylesheet names: drawn plainly with
    /// what it is for, listed for a pack, and shown in the Inspector as read as it is.
    /// </summary>
    [Fact]
    public void AFontIsAFileOfItsOwnKind()
    {
        Directory.CreateDirectory(In("assets/fonts"));
        File.WriteAllBytes(In("assets/fonts/Pixel.ttf"), [0, 1, 0, 0]);
        File.WriteAllBytes(In("assets/fonts/Round.otf"), [0, 1, 0, 0]);
        ProjectViewModel project = Project();
        project.OpenFolder(project.FolderAt("assets/fonts")!);
        project.Picked = project.Contents.Single(item => item.Name == "Pixel.ttf");

        AssetEntryViewModel picked = Assert.IsType<AssetEntryViewModel>(project.Picked);
        Assert.Equal((AssetFlavor.Font, true, true, false), (picked.Flavor, picked.IsFont, picked.Usable, picked.HasAction));
        Assert.Equal(["Font"], picked.Kinds);
        Assert.Equal("a font: a stylesheet draws text in it by naming it in an @font-face rule", picked.Report);
        Assert.Equal(["fonts/Pixel.ttf", "fonts/Round.otf"], project.Fonts);

        ImportViewModel shown = Assert.IsType<ImportViewModel>(project.Inspected);
        Assert.Equal("font", shown.Kind);
        Assert.StartsWith("a font, read as it is", shown.WhyNot, StringComparison.Ordinal);
    }

    /// <summary>
    /// A document picked lists the sheets it is styled by and its elements' classes: a sheet added
    /// after the others by its path and identity, moved and taken away, and an element given classes,
    /// each written into the document as it is changed.
    /// </summary>
    [Fact]
    public void ADocumentPickedEditsItsSheetsAndClasses()
    {
        File.WriteAllText(In("assets/ui/main menu.ui"), UiDocumentFiles.New("ui/main menu.ui"));
        File.WriteAllText(In("assets/ui/a.css"), ".a { }");
        File.WriteAllText(In("assets/ui/b.css"), ".b { }");
        ProjectViewModel project = Project();
        project.OpenFolder(project.FolderAt("assets/ui")!);
        project.Picked = project.Contents.Single(item => item.Name == "main menu.ui");
        UiDocumentFileViewModel file = Assert.IsType<UiDocumentFileViewModel>(project.Inspected);
        string Text() => File.ReadAllText(In("assets/ui/main menu.ui"));

        Assert.Empty(file.Sheets);
        Assert.Equal(["ui/a.css", "ui/b.css"], file.SheetChoices());
        Assert.Null(file.AddSheet("ui/a.css"));
        Assert.Null(file.AddSheet("ui/b.css"));
        Assert.Null(file.AddSheet("ui/a.css"));
        Assert.Equal(["ui/a.css", "ui/b.css"], file.Sheets);
        Assert.Equal(project.IdentityOf("ui/a.css"), UiDocumentFiles.SheetsIn(Text())[0].Id);
        Assert.True(UiDocumentFiles.SheetsIn(Text())[0].Id.Known);

        Assert.Null(file.MoveSheet(1, 0));
        Assert.Equal(["ui/b.css", "ui/a.css"], UiDocumentFiles.SheetsIn(Text()).Select(sheet => sheet.Path));
        Assert.Null(file.MoveSheet(0, 5));
        Assert.Null(file.RemoveSheet(0));
        Assert.Equal(["ui/a.css"], file.Sheets);
        Assert.Null(file.RemoveSheet(7));

        Assert.Equal(["Screen", "Title", "Play", "Label"], file.Elements.Select(element => element.Name));
        Assert.Null(file.SetClasses(2, "button  wide"));
        Assert.Equal("button wide", file.Elements[2].Classes);
        Assert.Equal("button wide", UiDocumentFiles.ElementsIn(Text())[2].Classes);
        Assert.Equal("MainMenuView", file.Class);
    }

    /// <summary>A document's class read and written, the file otherwise as it was; what is no document is neither.</summary>
    [Fact]
    public void ADocumentsClassIsReadAndWritten()
    {
        string made = UiDocumentFiles.New("ui/main menu.ui");
        Assert.Equal("MainMenuView", UiDocumentFiles.ClassIn(made));
        Assert.Null(UiDocumentFiles.WithClass(made, "MainMenuView"));

        string renamed = UiDocumentFiles.WithClass(made, "Pause")!;
        Assert.Equal("Pause", UiDocumentFiles.ClassIn(renamed));
        Assert.DoesNotContain("\r", renamed, StringComparison.Ordinal);
        Assert.Equal(
            Abyss.Core.Scenes.SceneJson.Parse(made).Entities.Select(entity => entity.Id),
            Abyss.Core.Scenes.SceneJson.Parse(renamed).Entities.Select(entity => entity.Id));

        string unnamed = """{ "abyssScene": 1, "entities": [] }""";
        Assert.Null(UiDocumentFiles.ClassIn(unnamed));
        Assert.Equal("Hud", UiDocumentFiles.ClassIn(UiDocumentFiles.WithClass(unnamed, "Hud")!));
        Assert.Null(UiDocumentFiles.ClassIn("{ not json"));
        Assert.Null(UiDocumentFiles.WithClass("[1, 2]", "Hud"));
        Assert.Null(UiDocumentFiles.WithClass("{ not json", "Hud"));
    }
}
