using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game's packages in the project browser: each a folder of its <c>packages</c> folder with
/// <c>assets</c>, <c>shaders</c> and <c>scripts</c> of its own, read with the project's whichever
/// is shown, its files named by the engine after its id, and shown in the panel's place in turn.
/// </summary>
public sealed class ProjectPackagesTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-packages-{Guid.NewGuid():N}");

    public ProjectPackagesTests()
    {
        Make("Game.csproj", "<Project />");
        Make("assets/textures/wall.png", "wall");
        Make("shaders/glow.wgsl", "// glow");
        Make("scripts/Wobble.cs", "struct Wobble { }");
        Make("packages/acme.demo/package.json", """{ "abyssPackage": 1, "id": "acme.demo", "displayName": "Acme Demo", "version": "1.2.0" }""");
        Make("packages/acme.demo/assets/textures/moss.png", "moss");
        Make("packages/acme.demo/assets/materials/rock.mat", """{ "abyssMaterial": 1 }""");
        Make("packages/acme.demo/shaders/noise.wgsl", "// noise");
        Make("packages/acme.demo/scripts/Body.cs", "struct Body { }");
        Make("packages/not-one/readme.txt", "nothing");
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

    private void Make(string path, string text)
    {
        string full = In(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string In(string path) => Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));

    private ProjectViewModel Scanned()
    {
        var project = new ProjectViewModel();
        project.Scan(Assets, AssetDatabase.Open(Assets), ["shaders", "scripts"]);
        project.ShadersFolder = "shaders";
        return project;
    }

    /// <summary>
    /// A game's packages are found as it is read, a folder that is not one left out; the project's
    /// folders are shown, and every file of each is known to what lists them, a package's by the
    /// name the engine gives it, its identity in the database and its shader in the shaders'.
    /// </summary>
    [Fact]
    public void APackagesFilesAreReadWithTheProjects()
    {
        ProjectViewModel project = Scanned();

        Assert.Equal("acme.demo", Assert.Single(project.Packages).Manifest.Id);
        Assert.Null(project.Showing);
        Assert.Equal(Path.GetFileName(_game), project.ShowingName);
        Assert.Equal(["assets", "shaders", "scripts"], project.Tops.Select(top => top.Path));

        Assert.Equal(["textures/wall.png", "acme.demo://textures/moss.png"], project.Images);
        Assert.Contains("acme.demo://materials/rock.mat", project.Materials);
        Assert.Equal(["glow.wgsl", "acme.demo://noise.wgsl"], project.Shaders);
        Assert.Equal("acme.demo://noise.wgsl", project.InShaders("packages/acme.demo/shaders/noise.wgsl"));

        Assert.True(project.Database.IdOf("acme.demo://textures/moss.png").Known);
        Assert.True(File.Exists(In("packages/acme.demo/assets/textures/moss.png.abyss")), "its sidecar in its package");
        Assert.True(project.ShaderDatabase.IdOf("acme.demo://noise.wgsl").Known);
        Assert.Equal(project.ShaderDatabase.IdOf("acme.demo://noise.wgsl"), project.IdentityOf("acme.demo://shaders/noise.wgsl"));
        Assert.Contains(In("packages"), project.TopPaths);
    }

    /// <summary>A material's Shader list has the game's shaders, then a package's under the package's name.</summary>
    [Fact]
    public void AMaterialsShaderListHasAPackagesShadersUnderItsName()
    {
        ProjectViewModel project = Scanned();
        project.Show("acme.demo");
        project.OpenFolder(project.Tops[0].Folders.Single(folder => folder.Name == "materials"));
        project.Picked = project.Entries.Single(entry => entry.Path.EndsWith("rock.mat", StringComparison.Ordinal));

        MaterialFileViewModel rock = Assert.IsType<MaterialFileViewModel>(project.Inspected);
        Assert.Equal(["Glow"], rock.ShaderMenu.Game.Shaders.Select(choice => choice.Name));
        ShaderFolder package = Assert.Single(rock.ShaderMenu.Packages);
        Assert.Equal("Acme Demo", package.Name);
        Assert.Equal(["Noise"], package.Shaders.Select(choice => choice.Name));
        Assert.Equal("acme.other", project.PackageNameOf("acme.other"));
    }

    /// <summary>
    /// A package shown is the panel's place: its own top-level folders, its name read on the switch,
    /// its rows named by the engine after its id; nothing moves between it and the project; the
    /// project shown again, and a package the game has not is not shown.
    /// </summary>
    [Fact]
    public void APackageIsShownInTheProjectsPlace()
    {
        ProjectViewModel project = Scanned();
        project.Show("acme.other");
        Assert.Null(project.Showing);

        project.Show("acme.demo");
        Assert.Equal("acme.demo", project.Showing);
        Assert.Equal("Acme Demo", project.ShowingName);
        Assert.Equal(["packages/acme.demo/assets", "packages/acme.demo/shaders", "packages/acme.demo/scripts"], project.Tops.Select(top => top.Path));
        Assert.Equal(["assets", "shaders", "scripts"], project.Tops.Select(top => top.Name));
        Assert.Equal("packages/acme.demo/assets", project.Open.Path);

        FolderViewModel textures = project.Tops[0].Folders.Single(folder => folder.Name == "textures");
        project.OpenFolder(textures);
        AssetEntryViewModel moss = Assert.IsType<AssetEntryViewModel>(Assert.Single(project.Contents));
        Assert.Equal("acme.demo://textures/moss.png", moss.AssetPath);
        Assert.True(project.TakesMaterials(textures));
        Assert.True(project.TakesShaders(project.Tops[1]));
        Assert.False(project.TakesShaders(project.Tops[0]));
        Assert.False(project.CanMove(moss, project.Tops[1]), "nothing moves between a package's top-level folders");
        Assert.True(project.CanMove(moss, project.Tops[0]));

        // What the engine says of a package's file is shown on its row, found by its name there.
        project.Apply(new Dictionary<string, AssetStatus> { ["acme.demo://textures/moss.png"] = new(7, AssetState.Loaded) });
        Assert.Equal(7UL, moss.Status?.Id);

        project.Show(null);
        Assert.Null(project.Showing);
        Assert.Equal(["assets", "shaders", "scripts"], project.Tops.Select(top => top.Path));
        Assert.Equal("assets", project.Open.Path);
        Assert.False(project.CanMove(moss, project.Tops[0]), "nothing moves from a package into the project");
    }

    /// <summary>
    /// A package's file shown, as a click on it in the Version Control panel asks, switches the panel
    /// to its package and picks it there; a project's file switches back; a package's folder is found
    /// by its path while its package is shown, and in no tree while it is not.
    /// </summary>
    [Fact]
    public void AFileShownIsShownWithItsPackage()
    {
        ProjectViewModel project = Scanned();
        Assert.Null(project.FolderAt("packages/acme.demo/scripts"));

        Assert.True(project.ShowFile(In("packages/acme.demo/scripts/Body.cs")));
        Assert.Equal("acme.demo", project.Showing);
        Assert.Equal("packages/acme.demo/scripts", project.Open.Path);
        Assert.Equal("packages/acme.demo/scripts/Body.cs", Assert.Single(project.PickedItems).Path);
        Assert.Same(project.Open, project.FolderAt("packages/acme.demo/scripts"));
        Assert.Null(project.FolderAt("assets/textures"));

        Assert.True(project.ShowFile(In("assets/textures/wall.png")));
        Assert.Null(project.Showing);
        Assert.Equal("assets/textures", project.Open.Path);
        Assert.Equal("assets/textures/wall.png", Assert.Single(project.PickedItems).Path);
        Assert.False(project.ShowFile(In("packages/acme.demo/package.json")), "a file the panel does not list");
    }

    /// <summary>
    /// Edit Script opens the script declaring a component at its struct's line: the game's own before a
    /// package's of the same name, a package's where the game has none, and nothing for a component no
    /// script declares, or with no game to read them.
    /// </summary>
    [Fact]
    public void EditScriptOpensTheScriptDeclaringAComponentAtItsStruct()
    {
        Make("scripts/Mover.cs", "namespace Made.Game;\n\n[AbyssComponent]\npublic partial struct Mover { }\n");
        Make("scripts/Shared.cs", "namespace Made;\n[AbyssComponent]\nstruct Same { }\n");
        Make("packages/acme.demo/scripts/Body.cs", "namespace Acme.Demo;\n\nusing Abyss.Core;\n\n[AbyssComponent]\nstruct Body { }\n");
        Make("packages/acme.demo/scripts/Same.cs", "namespace Made;\n\n\n[AbyssComponent]\nstruct Same { }\n");
        ProjectViewModel project = Scanned();
        var asked = new List<(string File, int Line)>();
        project.ScriptRequested += (file, line) => asked.Add((file, line));

        Assert.False(project.EditScript("Made.Game.Mover"), "no game to read the scripts with");
        project.Reading = new ScriptReading(() => "Game.dll", Declared, _ => true);

        Assert.True(project.EditScript("Made.Game.Mover"));
        Assert.True(project.EditScript("Acme.Demo.Body"));
        Assert.True(project.EditScript("Made.Same"));
        Assert.False(project.EditScript("Transform"));
        Assert.Equal([(In("scripts/Mover.cs"), 4), (In("packages/acme.demo/scripts/Body.cs"), 6), (In("scripts/Shared.cs"), 3)], asked);

        // The parser's part, faked: each line after [AbyssComponent], "struct Name { }", in the text's namespace.
        static IReadOnlyList<ScriptComponent> Declared(string text)
        {
            string[] lines = text.Split('\n');
            string space = lines[0]["namespace ".Length..].TrimEnd(';');
            return [.. lines
                .Select((line, at) => (Words: line.Split(' '), Line: at + 1))
                .Where(found => found.Line > 1 && lines[found.Line - 2] == "[AbyssComponent]")
                .Select(found => new ScriptComponent(found.Words[^3], $"{space}.{found.Words[^3]}", found.Line))];
        }
    }

    /// <summary>
    /// A script made in a package's <c>scripts</c> is written in the package's namespace - its
    /// manifest's, or its id spelled - and named past the package's own scripts alone; one made in the
    /// game's, in the game's. A package's script names its package's assembly, once the game has built.
    /// </summary>
    [Fact]
    public void AScriptMadeInAPackageIsWrittenInItsNamespace()
    {
        Make("packages/acme.demo/scripts/NewScript.cs", "struct NewScript { }");
        ProjectViewModel project = Scanned();
        project.Scripts = new ScriptTemplate("scripts", (space, name) => $"namespace {space}; struct {name} {{ }}") { Namespace = () => "Made.Game" };
        string built = "Made Game.dll";
        project.Reading = new ScriptReading(() => built, _ => [], _ => false);

        Assert.Equal("Acme.Demo", project.NamespaceOf("packages/acme.demo/scripts/Body.cs"));
        Assert.Equal("Made.Game", project.NamespaceOf("scripts/Wobble.cs"));
        Assert.Equal("Made.Game", project.NamespaceOf("assets/textures/wall.png"));

        project.Show("acme.demo");
        project.OpenFolder(project.Tops[2]);
        FileChange made = project.Making.NewScript()!;
        Assert.True(made.Done, made.Said);
        Assert.Equal("packages/acme.demo/scripts/NewScript1.cs", made.To);
        Assert.Equal("namespace Acme.Demo; struct NewScript1 { }", File.ReadAllText(In(made.To)));
        project.EndRename(keep: false);

        project.Picked = project.Contents.Single(item => item.Name == "Body.cs");
        Assert.Equal("Acme.Demo.dll", Assert.IsType<ScriptViewModel>(project.Inspected).Assembly);

        project.Show(null);
        project.OpenFolder(project.Tops[2]);
        FileChange own = project.Making.NewScript()!;
        Assert.Equal("scripts/NewScript.cs", own.To);
        Assert.Equal("namespace Made.Game; struct NewScript { }", File.ReadAllText(In(own.To)));
        project.EndRename(keep: false);

        project.Picked = project.Contents.Single(item => item.Name == "Wobble.cs");
        Assert.Equal("Made Game.dll", Assert.IsType<ScriptViewModel>(project.Inspected).Assembly);
    }

    /// <summary>
    /// A package's UI document's class script is made in the package's <c>scripts</c>, in its
    /// namespace, and found there again; the game's in the game's.
    /// </summary>
    [Fact]
    public void APackagesDocumentsScriptIsMadeInItsScripts()
    {
        Make("packages/acme.demo/assets/ui/menu.ui", UiDocumentFiles.New("acme.demo://ui/menu.ui"));
        ProjectViewModel project = Scanned();
        project.Scripts = new ScriptTemplate("scripts", (space, name) => $"namespace {space}; struct {name} {{ }}")
        {
            Namespace = () => "Made.Game",
            Document = (space, name, document, _) => $"namespace {space}; partial class {name} {{ }} // {document}\n",
        };

        project.Show("acme.demo");
        project.OpenFolder(project.Tops[0].Folders.Single(folder => folder.Name == "ui"));
        project.Picked = project.Contents.Single(item => item.Name == "menu.ui");
        UiDocumentFileViewModel menu = Assert.IsType<UiDocumentFileViewModel>(project.Inspected);

        Assert.Null(menu.OpenScript());
        Assert.Equal("packages/acme.demo/scripts/MenuView.cs", menu.Script);
        Assert.Equal("namespace Acme.Demo; partial class MenuView { } // acme.demo://ui/menu.ui\n", File.ReadAllText(In("packages/acme.demo/scripts/MenuView.cs")));

        // Picked afresh, it finds the script it made where it made it.
        project.Picked = null;
        project.Picked = project.Contents.Single(item => item.Name == "menu.ui");
        UiDocumentFileViewModel again = Assert.IsType<UiDocumentFileViewModel>(project.Inspected);
        Assert.NotSame(menu, again);
        Assert.Equal("packages/acme.demo/scripts/MenuView.cs", again.Script);
    }

    /// <summary>A package taken away while it is shown is shown no more, and its files are known no more.</summary>
    [Fact]
    public void APackageGoneIsShownNoMore()
    {
        ProjectViewModel project = Scanned();
        project.Show("acme.demo");

        Directory.Delete(In("packages/acme.demo"), recursive: true);
        Assert.True(project.Rescan());

        Assert.Empty(project.Packages);
        Assert.Null(project.Showing);
        Assert.Equal(["assets", "shaders", "scripts"], project.Tops.Select(top => top.Path));
        Assert.Equal(["textures/wall.png"], project.Images);
        Assert.False(project.Database.IdOf("acme.demo://textures/moss.png").Known);
    }
}
