using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game's scripts for its page in the project browser: its <c>web</c> folder, shown where it is
/// there and watched where it is not; its <c>.js</c> files drawn as JavaScript of the page and opened
/// in the code editor, with no sidecar; and a script made from the Create menu, in that folder.
/// </summary>
public sealed class ProjectWebTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-web-{Guid.NewGuid():N}");

    public ProjectWebTests()
    {
        Make("Game.csproj", "<Project />");
        Make("assets/textures/wall.png", "wall");
        Make("scripts/Ads.cs", "static partial class Ads { }");
        Make("packages/acme.demo/package.json", """{ "abyssPackage": 1, "id": "acme.demo", "version": "1.2.0" }""");
        Make("packages/acme.demo/scripts/Body.cs", "struct Body { }");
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
        project.Scan(Assets, AssetDatabase.Open(Assets), ["shaders", "scripts", PackageFiles.Rust, ProjectViewModel.WebFolder]);
        return project;
    }

    private static string[] Tops(ProjectViewModel project) => [.. project.Tops.Select(top => top.Path)];

    /// <summary>
    /// The web folder is shown where the game has one, last, empty or not; where it has none it is
    /// not, and is watched all the same, so one made outside the editor is shown as it comes.
    /// </summary>
    [Fact]
    public void TheWebFolderIsShownWhereTheGameHasOne()
    {
        ProjectViewModel project = Scanned();
        Assert.Equal(["assets", "scripts"], Tops(project));
        Assert.Contains(In("web"), project.TopPaths);

        Directory.CreateDirectory(In("web"));
        Assert.True(project.Rescan());
        Assert.Equal(["assets", "scripts", "web"], Tops(project));
        Assert.Equal(1, project.TopPaths.Count(path => path == In("web")));
    }

    /// <summary>
    /// A script of the page is JavaScript, found by <c>t:javascript</c>, drawn full, opened in the code
    /// editor rather than loaded, and shown in the inspector as its text with Open; it has no sidecar.
    /// </summary>
    [Fact]
    public void AScriptOfThePageIsOpenedInTheCodeEditor()
    {
        Make("web/Ads.js", "export async function showRewarded(offer) { return \"completed\"; }");
        ProjectViewModel project = Scanned();
        List<string> opened = [];
        project.OpenRequested += opened.Add;

        AssetEntryViewModel script = project.Entries.Single(entry => entry.Path == "web/Ads.js");
        Assert.Equal(AssetFlavor.WebScript, script.Flavor);
        Assert.True(script.IsWebScript && script.Usable && script.HasAction);
        Assert.Contains("JavaScript", script.Kinds);
        Assert.Contains("[JSImport]", script.Report, StringComparison.Ordinal);
        Assert.Equal(AssetFlavor.WebScript, AssetShelf.FlavorOf("web/helpers.mjs"));

        project.Activate(script);

        Assert.Equal([In("web/Ads.js")], opened);
        Assert.Equal(("JavaScript", "web/Ads.js"), (project.Script!.Kind, project.Script.Path));
        Assert.False(File.Exists(In("web/Ads.js.abyss")), "no sidecar beside the assets");
    }

    /// <summary>
    /// The Create menu's Web Script makes a script in the game's web folder, made with it where it is
    /// not there, from whichever folder is open; it shows that folder, picks the script and starts
    /// typing its name. In a folder of the web folder it is made there; for a package shown, in the
    /// package's web folder. None is made where no game is open.
    /// </summary>
    [Fact]
    public void AScriptOfThePageIsMadeInTheWebFolder()
    {
        ProjectViewModel project = Scanned();
        Assert.Null(project.Making.WhyNoWebScript);

        FileChange made = project.Making.NewWebScript()!;

        string path = $"web/{AssetFiles.NewWebScriptName}.js";
        Assert.True(made.Done, made.Said);
        Assert.Equal(WebScriptTemplate.Text, File.ReadAllText(In(path)));
        Assert.Equal("web", project.Open.Path);
        Assert.Equal(path, project.Picked?.Path);
        Assert.Same(project.Picked, project.Renaming);
        Assert.Contains("web", Tops(project));

        Directory.CreateDirectory(In("web/shared"));
        project.Rescan();
        project.OpenFolder(project.Tops.Single(top => top.Path == "web").Folders.Single(child => child.Path == "web/shared"));
        Assert.True(project.Making.NewWebScript()!.Done);
        Assert.True(File.Exists(In($"web/shared/{AssetFiles.NewWebScriptName}.js")));

        project.Show("acme.demo");
        Assert.Null(project.Making.WhyNoWebScript);
        Assert.True(project.Making.NewWebScript()!.Done);
        Assert.True(File.Exists(In($"packages/acme.demo/web/{AssetFiles.NewWebScriptName}.js")), "the package's, in its own web folder");
        Assert.Equal("packages/acme.demo/web", project.Open.Path);

        var none = new ProjectViewModel();
        none.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        Assert.StartsWith("No game is open", none.Making.WhyNoWebScript, StringComparison.Ordinal);
        Assert.Null(none.Making.NewWebScript());
    }
}
