using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The project browser's half of a prefab: recognizing one, and asking for it to be built.
/// </summary>
/// <remarks>
/// <b>Loading an asset and instancing a prefab are different verbs and the panel says which.</b>
/// Loading an image asks the engine for it and puts it nowhere; instancing puts entities in the
/// open scene, which is a change somebody can then save — so they are two events, and the button
/// reads differently depending on which one it is about to raise.
/// </remarks>
public sealed class PrefabBrowserTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), $"abyss-prefab-{Guid.NewGuid():N}", "assets");

    public PrefabBrowserTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "prefabs"));
        Directory.CreateDirectory(Path.Combine(_root, "textures"));
        File.WriteAllText(Path.Combine(_root, "prefabs", "pylon.prefab"), "{}");
        File.WriteAllBytes(Path.Combine(_root, "textures", "checker.png"), [1, 2, 3]);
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

    private ProjectViewModel Browsing()
    {
        var project = new ProjectViewModel();
        project.Scan(_root, AssetDatabase.Open(_root));
        return project;
    }

    private static AssetEntryViewModel Row(ProjectViewModel project, string path) =>
        project.Entries.First(entry => entry.AssetPath == path);

    /// <summary>A scene file is a prefab, which is the same extension a scene has.</summary>
    /// <remarks>
    /// Not an oversight: what makes a scene a prefab is being instanced by another one, and a file
    /// does not have to know which of the two it is going to be.
    /// </remarks>
    [Fact]
    public void ASceneFileIsAPrefab()
    {
        Assert.Equal(AssetFlavor.Prefab, AssetShelf.FlavorOf("prefabs/pylon.prefab"));
        Assert.Equal(AssetFlavor.Image, AssetShelf.FlavorOf("textures/checker.png"));
        Assert.Equal(AssetFlavor.Unknown, AssetShelf.FlavorOf("notes.bin"));
        Assert.Equal(AssetFlavor.Text, AssetShelf.FlavorOf("notes.txt"));
    }

    /// <summary>The button says Open, for a prefab as for an image, each opened where it opens.</summary>
    [Fact]
    public void TheButtonSaysOpen()
    {
        ProjectViewModel project = Browsing();

        Assert.Equal("Open", project.FileActionName);

        project.Selected = Row(project, "prefabs/pylon.prefab");
        Assert.Equal("Open", project.FileActionName);

        project.Selected = Row(project, "textures/checker.png");
        Assert.Equal("Open", project.FileActionName);
    }

    /// <summary>A prefab is opened on its own, and an image opened in a program, each by its own event.</summary>
    [Fact]
    public void APrefabOpensOnItsOwn_AndAnImageInAProgram()
    {
        ProjectViewModel project = Browsing();

        var opened = new List<string>();
        var prefabs = new List<string>();

        project.OpenRequested += opened.Add;
        project.PrefabRequested += (path, _) => prefabs.Add(path);

        project.Selected = Row(project, "prefabs/pylon.prefab");
        project.Act.Execute(null);

        Assert.Equal("prefabs/pylon.prefab", Assert.Single(prefabs));
        Assert.Empty(opened);

        project.Selected = Row(project, "textures/checker.png");
        project.Act.Execute(null);

        Assert.Equal(Path.GetFullPath(Path.Combine(_root, "textures", "checker.png")), Path.GetFullPath(Assert.Single(opened)));
        Assert.Single(prefabs);
    }

    /// <summary>A prefab's row says what it is, rather than what the engine cannot do with it.</summary>
    [Fact]
    public void APrefabsRowSaysWhatItIs()
    {
        AssetEntryViewModel row = Row(Browsing(), "prefabs/pylon.prefab");

        Assert.True(row.Loadable);
        Assert.True(row.Instanceable);
        Assert.Contains("instanced", row.Report, StringComparison.Ordinal);
    }

    /// <summary>
    /// The inspector shows a prefab as a prefab, with no import settings and no complaint.
    /// </summary>
    /// <remarks>
    /// A prefab is the one kind of asset you do something with rather than to, so "nothing imports
    /// this" would be both discouraging and wrong.
    /// </remarks>
    [Fact]
    public void TheInspectorCallsAPrefabAPrefab()
    {
        var import = new ImportViewModel(
            AssetDatabase.Open(_root),
            "prefabs/pylon.prefab",
            AssetFlavor.Prefab);

        Assert.Equal("prefab", import.Kind);
        Assert.False(import.Importable);
        Assert.False(import.IsImage);
        Assert.False(import.IsModel);
        Assert.Equal("a prefab, which has no import settings", import.WhyNot);
    }
}
