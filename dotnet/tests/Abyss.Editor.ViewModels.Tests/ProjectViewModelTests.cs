using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The project browser: what is in the folder, and what the engine made of it.
/// </summary>
/// <remarks>
/// Scanning a folder is this panel's own work and the engine knows nothing about it, which is what
/// lets these run against a directory a test made — no world, no window, no disk beyond a temp
/// folder.
/// </remarks>
public sealed class ProjectViewModelTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), $"abyss-project-{Guid.NewGuid():N}", "assets");

    public ProjectViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "textures"));
        Directory.CreateDirectory(Path.Combine(_root, "models"));
        File.WriteAllBytes(Path.Combine(_root, "textures", "checker.png"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_root, "textures", "wall.png"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_root, "models", "pyramid.gltf"), "not really a model");
        File.WriteAllText(Path.Combine(_root, "notes.bin"), "not an image");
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

    private ProjectViewModel Scanned()
    {
        var project = new ProjectViewModel();
        project.Scan(_root);
        return project;
    }

    /// <summary>Every file under the root is listed, in path order.</summary>
    [Fact]
    public void ScanningListsEveryFile()
    {
        ProjectViewModel project = Scanned();

        Assert.Equal(
            ["assets/models/pyramid.gltf", "assets/notes.bin", "assets/textures/checker.png", "assets/textures/wall.png"],
            project.Entries.Select(entry => entry.Path));
        Assert.Equal("4 files", project.Summary);
    }

    /// <summary>
    /// Paths use forward slashes whatever the platform writes.
    /// </summary>
    /// <remarks>
    /// The engine resolves against forward slashes and a saved scene would record them, so a path
    /// that reads differently on two machines is a path that breaks a project when it moves.
    /// </remarks>
    [Fact]
    public void PathsUseForwardSlashes()
    {
        ProjectViewModel project = Scanned();

        Assert.All(project.Entries, entry => Assert.DoesNotContain('\\', entry.Path));
    }

    /// <summary>
    /// A file the engine cannot read is listed anyway, and says so.
    /// </summary>
    /// <remarks>
    /// Showing only what works would hide the gap. The engine reads images and glTF geometry and
    /// nothing else, and a row that says so is more useful than a row that is missing.
    /// </remarks>
    [Fact]
    public void AFileTheEngineCannotReadIsListedAndMarked()
    {
        ProjectViewModel project = Scanned();
        AssetEntryViewModel notes = project.Entries.Single(entry => entry.Name == "notes.bin");
        AssetEntryViewModel checker = project.Entries.Single(entry => entry.Name == "checker.png");

        Assert.False(notes.Loadable);
        Assert.Equal("not something the engine reads yet", notes.Report);
        Assert.True(notes.Emphasis < checker.Emphasis);
    }

    /// <summary>A folder that is not there empties the list rather than throwing.</summary>
    /// <remarks>
    /// An editor pointed at a project that has been moved should say there is nothing there, not
    /// fail to open.
    /// </remarks>
    [Fact]
    public void AMissingFolderIsEmptyRatherThanFatal()
    {
        var project = new ProjectViewModel();

        project.Scan(Path.Combine(_root, "nowhere"));

        Assert.Empty(project.Entries);
        Assert.Equal("no files", project.Summary);
    }

    /// <summary>Acting is offered only for a file there is something to do with.</summary>
    [Fact]
    public void ActingIsOfferedOnlyForAFileWithSomethingToDo()
    {
        ProjectViewModel project = Scanned();

        Assert.False(project.Act.CanExecute(null));

        project.Selected = project.Entries.Single(entry => entry.Name == "notes.bin");
        Assert.False(project.Act.CanExecute(null));

        project.Selected = project.Entries.Single(entry => entry.Name == "checker.png");
        Assert.True(project.Act.CanExecute(null));
    }

    /// <summary>Opening an image raises its whole path, for the system's program for it.</summary>
    [Fact]
    public void OpeningAnImageRaisesItsWholePath()
    {
        ProjectViewModel project = Scanned();
        var asked = new List<string>();
        project.OpenRequested += asked.Add;

        project.Selected = project.Entries.Single(entry => entry.Name == "checker.png");
        project.Act.Execute(null);

        Assert.Equal(Path.GetFullPath(Path.Combine(_root, "textures", "checker.png")), Path.GetFullPath(Assert.Single(asked)));
    }

    /// <summary>A file the engine cannot read is not opened nor instanced, however it is activated.</summary>
    [Fact]
    public void AFileTheEngineCannotOpenIsNeverAskedFor()
    {
        ProjectViewModel project = Scanned();
        int asked = 0;
        project.OpenRequested += _ => asked++;
        project.InstanceRequested += _ => asked++;

        project.RequestAction(project.Entries.Single(entry => entry.Name == "notes.bin"));

        Assert.Equal(0, asked);
    }

    /// <summary>What the engine says reaches the row it is about.</summary>
    [Fact]
    public void WhatTheEngineSaysReachesTheRow()
    {
        ProjectViewModel project = Scanned();
        AssetEntryViewModel checker = project.Entries.Single(entry => entry.Name == "checker.png");

        project.Apply(new Dictionary<string, AssetStatus>
        {
            ["textures/checker.png"] = new(3UL << 56, AssetState.Loading),
        });

        Assert.Equal("loading...", checker.Report);

        project.Apply(new Dictionary<string, AssetStatus>
        {
            ["textures/checker.png"] = new(3UL << 56, AssetState.Loaded),
        });

        Assert.Equal("loaded as image 0", checker.Report);
    }

    /// <summary>A refusal is shown as words rather than swallowed.</summary>
    [Fact]
    public void ARefusalIsShown()
    {
        ProjectViewModel project = Scanned();
        AssetEntryViewModel checker = project.Entries.Single(entry => entry.Name == "checker.png");

        project.Apply(new Dictionary<string, AssetStatus>
        {
            ["textures/checker.png"] = new(Assets.None, AssetState.Failed, "that path leaves the root"),
        });

        Assert.Equal("that path leaves the root", checker.Report);
    }

    /// <summary>A status for a file no longer in the folder is ignored rather than fatal.</summary>
    [Fact]
    public void AStatusForAFileThatIsGoneIsIgnored()
    {
        ProjectViewModel project = Scanned();

        project.Apply(new Dictionary<string, AssetStatus>
        {
            ["textures/deleted.png"] = new(5, AssetState.Loaded),
        });

        Assert.Equal(4, project.Entries.Count);
    }

    /// <summary>A model opens on its own as a prefab does, its import's, to be looked at, and the row says so.</summary>
    /// <remarks>
    /// A glTF file holds a tree of nodes and the meshes and materials they draw, all of which its
    /// prefab builds; taking one mesh out of it would leave somebody to wonder where the rest went.
    /// </remarks>
    [Fact]
    public void AModelOpensAsItsPrefab()
    {
        ProjectViewModel project = Scanned();
        AssetEntryViewModel model = project.Entries.Single(entry => entry.Name == "pyramid.gltf");
        var opened = new List<string>();
        var prefabs = new List<(string Path, bool Model)>();
        var instanced = new List<string>();
        project.OpenRequested += opened.Add;
        project.PrefabRequested += (path, isModel) => prefabs.Add((path, isModel));
        project.InstanceRequested += instanced.Add;

        Assert.True(model.Loadable);
        Assert.True(model.Instanceable);
        Assert.Equal(AssetFlavor.Model, model.Flavor);
        Assert.Equal("a model: opens on its own to be looked at; dragged into the Hierarchy or the Scene panel, its prefab is instanced there", model.Report);

        project.Picked = model;
        Assert.Equal("Open", project.ActionName);
        project.RequestAction(model);

        Assert.Equal([("models/pyramid.gltf", true)], prefabs);
        Assert.Empty(opened);

        project.Instance(model);
        Assert.Equal(["models/pyramid.gltf"], instanced);
    }

    /// <summary>The label the shelf asks for is the one the row promises.</summary>
    [Fact]
    public void TheFirstPrimitiveIsWhatIsAskedFor()
    {
        Assert.Equal(
            "models/pyramid.gltf#Mesh0/Primitive0",
            AssetShelf.FirstPrimitive("models/pyramid.gltf"));

        Assert.Equal(AssetFlavor.Model, AssetShelf.FlavorOf("a/b.GLB"));
        Assert.Equal(AssetFlavor.Image, AssetShelf.FlavorOf("a/b.PNG"));
        Assert.All(["a/b.jpg", "a/b.JPEG", "a/b.bmp", "a/b.Tga", "a/b.WebP", "a/b.hdr", "a/b.EXR", "a/b.Noise"], image => Assert.Equal(AssetFlavor.Image, AssetShelf.FlavorOf(image)));
        Assert.Equal([".png", ".jpg", ".jpeg", ".bmp", ".tga", ".webp", ".hdr", ".exr", ".noise"], AssetShelf.ImageExtensions);
        Assert.Equal(AssetFlavor.Unknown, AssetShelf.FlavorOf("a/b.tiff"));
        Assert.All(["a/b.wav", "a/b.OGG", "a/b.mp3", "a/b.flac"], sound => Assert.Equal(AssetFlavor.Audio, AssetShelf.FlavorOf(sound)));
        Assert.Equal(AssetFlavor.Unknown, AssetShelf.FlavorOf("a/b.aiff"));
    }

    /// <summary>
    /// A sidecar the editor wrote itself is nothing to read again; one a pull or a person wrote since
    /// is, and what it says is the project's from then on.
    /// </summary>
    [Fact]
    public void ASidecarWrittenByAnythingElseIsReadAgain()
    {
        var project = new ProjectViewModel();
        project.Scan(_root, AssetDatabase.Open(_root));
        Assert.True(project.Database.SetAddress("textures/wall.png", new AssetAddress("wall", [])));
        Assert.False(project.Reread(["textures/wall.png.abyss"]));
        Assert.False(project.Reread(["textures/wall.png"]));

        string sidecar = AssetDatabase.SidecarFor(Path.Combine(_root, "textures", "wall.png"));
        File.WriteAllText(sidecar, File.ReadAllText(sidecar).Replace("\"wall\"", "\"brick\"", StringComparison.Ordinal));
        Assert.True(project.Reread(["textures/wall.png.abyss"]));
        Assert.Equal("brick", project.Database.AddressOf("textures/wall.png")!.Address);
        Assert.False(project.Reread(["textures/wall.png.abyss"]));
    }
}
