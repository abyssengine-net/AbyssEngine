using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The project browser in two columns: the folder tree, the open folder's contents, the path to it,
/// the search, what is picked and the icons' size.
/// </summary>
/// <remarks>Against a folder each test makes, as <see cref="ProjectViewModelTests"/> is.</remarks>
public sealed class ProjectBrowserTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), $"abyss-browser-{Guid.NewGuid():N}", "assets");

    public ProjectBrowserTests()
    {
        Make("icons/logo/abyss_128.png");
        Make("icons/logo/abyss_16.png");
        Make("models/pyramid.gltf");
        Make("prefabs/pylon.prefab");
        Make("prefabs/pylon.prefab.abyss");
        Make("textures/checker.png");
        Make("readme.bin");
        Directory.CreateDirectory(Path.Combine(_root, "sounds"));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private void Make(string path)
    {
        string full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, string.Empty);
    }

    private ProjectViewModel Scanned()
    {
        var project = new ProjectViewModel();
        project.Scan(_root);
        return project;
    }

    private static FolderViewModel Folder(ProjectViewModel project, string path)
    {
        FolderViewModel folder = project.Tops[0];
        foreach (string name in path.Split('/'))
        {
            folder = folder.Folders.Single(inner => inner.Name == name);
        }

        return folder;
    }

    private static string[] Names(IEnumerable<ProjectItemViewModel> items) => [.. items.Select(item => item.Name)];

    /// <summary>
    /// The tree is the folders on the disk, each holding its folders and its files by name, under a
    /// root named as the folder is; a folder with nothing in it is there too.
    /// </summary>
    [Fact]
    public void TheTreeIsTheFoldersOnTheDisk()
    {
        ProjectViewModel project = Scanned();

        Assert.Equal("assets", project.Tops[0].Name);
        Assert.Equal("assets", project.Tops[0].Path);
        Assert.True(project.Tops[0].IsTop);
        Assert.Single(project.Tops);
        Assert.Equal(["icons", "models", "prefabs", "sounds", "textures"], Names(project.Tops[0].Folders));
        Assert.Equal(["readme.bin"], Names(project.Tops[0].Files));

        FolderViewModel logo = Folder(project, "icons/logo");
        Assert.Equal("assets/icons/logo", logo.Path);
        Assert.Equal(3, logo.Depth);
        Assert.Same(Folder(project, "icons"), logo.Parent);
        Assert.Equal(["abyss_128.png", "abyss_16.png"], Names(logo.Files));

        // A sidecar is what a file is called, and no more a file here than in the list.
        Assert.Equal(["pylon.prefab"], Names(Folder(project, "prefabs").Files));
        Assert.Empty(Folder(project, "sounds").Folders);
        Assert.Empty(Folder(project, "sounds").Files);
    }

    /// <summary>
    /// It starts at the root, open in the tree, with the root's folders first and then its files.
    /// </summary>
    [Fact]
    public void ItStartsAtTheRootWithFoldersFirst()
    {
        ProjectViewModel project = Scanned();

        Assert.Same(project.Tops[0], project.Open);
        Assert.True(project.Tops[0].IsExpanded);
        Assert.False(Folder(project, "icons").IsExpanded);
        Assert.Equal(["icons", "models", "prefabs", "sounds", "textures", "readme.bin"], Names(project.Contents));
        Assert.True(project.Contents[0].IsFolder);
        Assert.False(project.Contents[^1].IsFolder);
    }

    /// <summary>
    /// Opening a folder shows what is in it, opens the tree down to it so its row can be seen, and
    /// lets go of what was picked, which is not in it.
    /// </summary>
    [Fact]
    public void OpeningAFolderShowsItAndTheTreeDownToIt()
    {
        ProjectViewModel project = Scanned();
        project.Picked = project.Contents[^1];

        FolderViewModel logo = Folder(project, "icons/logo");
        project.OpenFolder(logo);

        Assert.Same(logo, project.Open);
        Assert.Equal(["abyss_128.png", "abyss_16.png"], Names(project.Contents));
        Assert.True(Folder(project, "icons").IsExpanded);
        Assert.Null(project.Picked);
        Assert.Equal("This folder is empty.", ScannedOpen(project, "sounds").Empty);
    }

    private static ProjectViewModel ScannedOpen(ProjectViewModel project, string path)
    {
        project.OpenFolder(Folder(project, path));
        Assert.Empty(project.Contents);
        return project;
    }

    /// <summary>
    /// Read again, it stays where it was: the same folder open, the same folders open in the tree.
    /// A folder that has gone leaves it in the nearest one above that is still there.
    /// </summary>
    [Fact]
    public void ReadingAgainKeepsThePlace()
    {
        ProjectViewModel project = Scanned();
        project.OpenFolder(Folder(project, "icons/logo"));
        Folder(project, "prefabs").IsExpanded = true;

        Make("icons/logo/abyss_32.png");
        project.Scan(_root);

        Assert.Equal("assets/icons/logo", project.Open.Path);
        Assert.Equal(["abyss_128.png", "abyss_16.png", "abyss_32.png"], Names(project.Contents));
        Assert.True(Folder(project, "icons").IsExpanded);
        Assert.True(Folder(project, "prefabs").IsExpanded);
        Assert.False(Folder(project, "models").IsExpanded);

        Directory.Delete(Path.Combine(_root, "icons", "logo"), recursive: true);
        project.Scan(_root);

        Assert.Equal("assets/icons", project.Open.Path);
        Assert.Empty(project.Contents);
    }

    /// <summary>
    /// A search looks through every folder, whichever is open, for files with every word in their
    /// name, and says how many it found of how many.
    /// </summary>
    [Fact]
    public void ASearchLooksThroughEveryFolder()
    {
        ProjectViewModel project = Scanned();
        project.OpenFolder(Folder(project, "models"));

        project.Search = "ABYSS";

        Assert.True(project.Searching);
        Assert.Equal(["abyss_128.png", "abyss_16.png"], Names(project.Contents));
        Assert.Equal("Found 2 of 6 files, in every folder", project.Found);

        project.Search = "abyss 16";
        Assert.Equal(["abyss_16.png"], Names(project.Contents));

        project.Search = "nothing like it";
        Assert.Empty(project.Contents);
        Assert.Equal("Nothing in the project matches the search.", project.Empty);

        project.Search = string.Empty;
        Assert.False(project.Searching);
        Assert.Equal(["pyramid.gltf"], Names(project.Contents));
    }

    /// <summary>
    /// <c>t:</c> asks what a file is: the word the panel uses or the name of a class the kind is;
    /// a file the engine cannot read is no kind, and <c>t:</c> alone asks nothing yet.
    /// </summary>
    [Theory]
    [InlineData("t:image", new[] { "abyss_128.png", "abyss_16.png", "checker.png" })]
    [InlineData("t:Texture", new[] { "abyss_128.png", "abyss_16.png", "checker.png" })]
    [InlineData("t:texture2D", new[] { "abyss_128.png", "abyss_16.png", "checker.png" })]
    [InlineData("t:model", new[] { "pyramid.gltf" })]
    [InlineData("t:mesh", new[] { "pyramid.gltf" })]
    [InlineData("t:scene", new string[0])]
    [InlineData("t:prefab", new[] { "pylon.prefab" })]
    [InlineData("t=Image", new[] { "abyss_128.png", "abyss_16.png", "checker.png" })]
    [InlineData("t:image 128", new[] { "abyss_128.png" })]
    [InlineData("t:sound", new string[0])]
    [InlineData("readme", new[] { "readme.bin" })]
    public void ATypeTermAsksWhatAFileIs(string typed, string[] found)
    {
        ProjectViewModel project = Scanned();
        project.Search = typed;

        Assert.Equal(found, Names(project.Contents));
    }

    /// <summary><c>t:</c> on its own is somebody still typing: the folder stays in view.</summary>
    [Fact]
    public void AnEmptyTypeTermLeavesTheFolderShowing()
    {
        ProjectViewModel project = Scanned();
        project.Search = "t:";

        Assert.False(project.Searching);
        Assert.Equal(6, project.Contents.Count);
    }

    /// <summary>Opening a folder ends a search: what is shown is that folder.</summary>
    [Fact]
    public void OpeningAFolderEndsASearch()
    {
        ProjectViewModel project = Scanned();
        project.Search = "abyss";

        project.OpenFolder(Folder(project, "textures"));

        Assert.Equal(string.Empty, project.Search);
        Assert.Equal(["checker.png"], Names(project.Contents));
    }

    /// <summary>
    /// A folder picked has no import settings, so picking one lets go of the file, and says so to
    /// the inspector; its button opens it.
    /// </summary>
    [Fact]
    public void PickingAFolderLetsGoOfTheFile()
    {
        ProjectViewModel project = Scanned();
        project.Scan(_root, Abyss.Core.AssetDatabase.Open(_root, mint: false));
        var inspected = new List<InspectedFileViewModel?>();
        project.Inspecting += inspected.Add;

        AssetEntryViewModel readme = project.Entries.Single(entry => entry.Name == "readme.bin");
        project.Picked = readme;
        Assert.Same(readme, project.Selected);
        Assert.False(project.CanAct);
        Assert.False(project.OffersAction);

        FolderViewModel icons = Folder(project, "icons");
        project.Picked = icons;

        Assert.Null(project.Selected);
        Assert.Same(icons, project.Picked);
        Assert.Equal("Open", project.ActionName);
        Assert.True(project.CanAct);
        Assert.Equal(2, inspected.Count);
        Assert.NotNull(inspected[0]);
        Assert.Equal("icons", Assert.IsType<FolderInspectionViewModel>(inspected[1]).AssetPath);

        // And back: a file picked lets go of the folder.
        project.Picked = readme;
        Assert.Same(readme, project.Picked);

        // Let go of: nothing is left picked, not the folder from before the file.
        project.Selected = null;
        Assert.Null(project.Picked);

        project.Picked = icons;
        project.Deselect();
        Assert.Null(project.Picked);
    }

    /// <summary>
    /// Picking a file sets the selection the button and the inspector read; the button says Open,
    /// for a prefab, which opens on its own, as for the rest.
    /// </summary>
    [Fact]
    public void AFilesButtonSaysWhatItWillDo()
    {
        ProjectViewModel project = Scanned();

        project.Picked = project.Entries.Single(entry => entry.Name == "pylon.prefab");
        Assert.Equal("Open", project.ActionName);
        Assert.True(project.CanAct);

        project.Picked = project.Entries.Single(entry => entry.Name == "checker.png");
        Assert.Equal("Open", project.ActionName);
        Assert.Equal("an image: loads as a texture", project.Picked!.Report);
    }

    /// <summary>
    /// A double-click opens a folder, opens an image in the system's program and a prefab on its
    /// own; on a file the engine cannot read it only picks it.
    /// </summary>
    [Fact]
    public void ADoubleClickDoesWhatTheButtonSays()
    {
        ProjectViewModel project = Scanned();
        var opened = new List<string>();
        var prefabs = new List<string>();
        project.OpenRequested += opened.Add;
        project.PrefabRequested += (path, _) => prefabs.Add(path);

        project.Activate(Folder(project, "prefabs"));
        Assert.Equal("assets/prefabs", project.Open.Path);

        project.Activate(project.Contents.Single());
        Assert.Equal(["prefabs/pylon.prefab"], prefabs);

        project.Activate(project.Entries.Single(entry => entry.Name == "checker.png"));
        Assert.EndsWith(Path.Combine("textures", "checker.png"), Assert.Single(opened), StringComparison.Ordinal);
        Assert.True(File.Exists(opened[0]));

        AssetEntryViewModel readme = project.Entries.Single(entry => entry.Name == "readme.bin");
        project.Activate(readme);
        Assert.Single(opened);
        Assert.Same(readme, project.Picked);

        project.Activate(null);
        Assert.Same(readme, project.Picked);
    }

    /// <summary>
    /// The slider runs from zero to a hundred: a list below eight, then icons from 32 pixels to
    /// 96, starting at 48.
    /// </summary>
    [Fact]
    public void TheSliderGoesFromAListToBigIcons()
    {
        var project = new ProjectViewModel();

        Assert.Equal(ProjectViewModel.DefaultIconSize, project.IconSize);
        Assert.Equal(48f, project.IconPixels);
        Assert.False(project.IsList);

        project.IconSize = 7;
        Assert.True(project.IsList);

        project.IconSize = 8;
        Assert.False(project.IsList);
        Assert.Equal(37f, project.IconPixels);

        project.IconSize = 250;
        Assert.Equal(100, project.IconSize);
        Assert.Equal(96f, project.IconPixels);

        project.IconSize = -3;
        Assert.Equal(0, project.IconSize);
        Assert.Equal(32f, project.IconPixels);
    }

    /// <summary>A folder says what is in it; an empty one says it is empty.</summary>
    [Fact]
    public void AFolderSaysWhatIsInIt()
    {
        ProjectViewModel project = Scanned();

        Assert.Equal("a folder: 1 folder, 0 files", Folder(project, "icons").Report);
        Assert.Equal("a folder: 0 folders, 2 files", Folder(project, "icons/logo").Report);
        Assert.Equal("an empty folder", Folder(project, "sounds").Report);
        Assert.True(project.Tops[0].Holds(Folder(project, "icons/logo")));
        Assert.False(Folder(project, "models").Holds(Folder(project, "icons/logo")));
    }

    /// <summary>With no project folder it says so, rather than that a folder is empty.</summary>
    [Fact]
    public void WithNoFolderItSaysThereIsNone()
    {
        var project = new ProjectViewModel();

        Assert.Empty(project.Contents);
        Assert.Equal("There is no project folder.", project.Empty);
    }

    /// <summary>
    /// A scene heading's Show in Project opens the folder its file is in and picks the file, found
    /// by where it is on the disk or under the asset root; a file the panel does not list changes
    /// nothing.
    /// </summary>
    [Fact]
    public void AFileIsShownInTheFolderItIsIn()
    {
        ProjectViewModel project = Scanned();
        project.OpenFolder(Folder(project, "icons"));

        Assert.True(project.ShowFile(Path.Combine(_root, "prefabs", "pylon.prefab")));
        Assert.Equal("assets/prefabs", project.Open.Path);
        Assert.Equal("assets/prefabs/pylon.prefab", project.Picked?.Path);

        project.OpenFolder(Folder(project, "icons"));
        Assert.True(project.ShowFile("models/pyramid.gltf"));
        Assert.Equal("assets/models/pyramid.gltf", project.Picked?.Path);

        Assert.False(project.ShowFile(Path.Combine(Path.GetTempPath(), "elsewhere.scene")));
        Assert.False(project.ShowFile("prefabs/gone.prefab"));
        Assert.Equal("assets/models/pyramid.gltf", project.Picked?.Path);
    }

    /// <summary>
    /// A click on a slot naming a file shows where it is — its folder opened and the tree down to it,
    /// a search ended, the file marked, a new ping each time — and picks nothing, so the inspector
    /// goes on showing what it showed; a part of a model shows the model; a double-click picks it.
    /// A file the project has not, or a path outside it, changes nothing.
    /// </summary>
    [Fact]
    public void ASlotsFileIsShownWithoutPickingIt()
    {
        ProjectViewModel project = Scanned();
        project.OpenFolder(Folder(project, "textures"));
        project.Click(project.Contents.Single(item => item.Name == "checker.png"));
        ProjectItemViewModel picked = project.Picked!;
        project.Search = "pylon";

        Assert.True(project.Ping("icons/logo/abyss_16.png"));
        Assert.Same(Folder(project, "icons/logo"), project.Open);
        Assert.True(Folder(project, "icons").IsExpanded);
        Assert.Empty(project.Search);
        Assert.Equal("assets/icons/logo/abyss_16.png", project.Pinged?.Path);
        Assert.Contains(project.Pinged!, project.Contents);
        Assert.Equal(1, project.Pings);
        Assert.Same(picked, project.Picked);

        Assert.True(project.Ping("models/pyramid.gltf#Mesh0"));
        Assert.Equal("assets/models/pyramid.gltf", project.Pinged?.Path);
        Assert.Equal(2, project.Pings);
        Assert.Same(picked, project.Picked);

        Assert.True(project.Ping("readme.bin"));
        Assert.Same(project.Tops[0], project.Open);
        Assert.Equal("assets/readme.bin", project.Pinged?.Path);

        Assert.False(project.Ping("prefabs/gone.prefab"));
        Assert.False(project.Ping(string.Empty));
        Assert.False(project.Ping("#Mesh0"));
        Assert.False(project.Ping(Path.Combine(_root, "textures", "checker.png")));
        Assert.False(project.Ping("../elsewhere.png"));
        Assert.False(project.Locate("prefabs/gone.prefab"));
        Assert.Equal((3, "assets/readme.bin"), (project.Pings, project.Pinged?.Path));
        Assert.Same(project.Tops[0], project.Open);
        Assert.Same(picked, project.Picked);

        Assert.True(project.Locate("prefabs/pylon.prefab"));
        Assert.Equal(("assets/prefabs", "assets/prefabs/pylon.prefab"), (project.Open.Path, project.Picked?.Path));
        Assert.Same(project.Pinged, project.Picked);
        Assert.Equal(4, project.Pings);
    }
}
