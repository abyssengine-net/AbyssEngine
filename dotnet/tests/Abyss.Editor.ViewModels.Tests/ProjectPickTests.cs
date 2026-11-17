using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// More than one file or folder picked in the project browser: by a click with Ctrl or Shift, and
/// moved, duplicated, copied, cut, pasted and deleted together.
/// </summary>
/// <remarks>
/// Against a game each test makes, with a trash of its own that moves what is deleted into a bin
/// beside the game.
/// </remarks>
public sealed class ProjectPickTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-pick-{Guid.NewGuid():N}");

    public ProjectPickTests()
    {
        Make("assets/textures/wall.png", "wall");
        Make("assets/textures/brick.png", "brick");
        Make("assets/textures/inner/tile.png", "tile");
        Make("assets/textures/notes.bin", "notes");
        Make("assets/prefabs/pylon.prefab", "{}");
        Make("assets/models/pyramid.gltf", "{}");
        Make("scripts/Wobble.cs", "struct Wobble { }");
        Directory.CreateDirectory(Path.Combine(_game, "bin"));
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

    private void Trash(string path)
    {
        string bin = Path.Combine(_game, "bin", $"{Guid.NewGuid():N}-{Path.GetFileName(path)}");
        if (Directory.Exists(path))
        {
            Directory.Move(path, bin);
        }
        else
        {
            File.Move(path, bin);
        }
    }

    private ProjectViewModel Scanned()
    {
        var project = new ProjectViewModel { PutInTrash = Trash, TrashName = "Bin" };
        project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        return project;
    }

    /// <summary>The project, showing <paramref name="folder"/>.</summary>
    private ProjectViewModel In(string folder, out ProjectViewModel project)
    {
        project = Scanned();
        project.OpenFolder(Folder(project, folder));
        return project;
    }

    private static ProjectItemViewModel Item(ProjectViewModel project, string path) =>
        project.Contents.Single(item => item.Path == path);

    private static FolderViewModel Folder(ProjectViewModel project, string path) => Assert.IsType<FolderViewModel>(project.FolderAt(path));

    private static string[] Paths(IEnumerable<ProjectItemViewModel> items) => [.. items.Select(item => item.Path)];

    // ---- Picked ----

    /// <summary>
    /// A click picks what it is on alone; Ctrl adds it or takes it away; Shift adds what is shown
    /// between it and the one clicked last, folders first as they are shown. The one picked last is
    /// the one looked at, and none is <see cref="ProjectViewModel.Selected"/> while several are.
    /// </summary>
    [Fact]
    public void AClickPicksAloneAndCtrlOrShiftChangesWhatIsPicked()
    {
        In("assets/textures", out ProjectViewModel project);
        ProjectItemViewModel inner = Item(project, "assets/textures/inner");
        ProjectItemViewModel brick = Item(project, "assets/textures/brick.png");
        ProjectItemViewModel notes = Item(project, "assets/textures/notes.bin");
        ProjectItemViewModel wall = Item(project, "assets/textures/wall.png");
        Assert.Equal([inner, brick, notes, wall], project.Contents);

        project.Click(brick);
        Assert.Same(brick, project.Selected);

        project.Click(wall, toggle: true);
        Assert.Equal([brick, wall], project.PickedItems);
        Assert.Same(wall, project.Picked);
        Assert.Null(project.Selected);
        Assert.True(project.IsPicked(brick) && project.IsPicked(wall) && !project.IsPicked(notes));
        Assert.Equal("2 files", project.PickedCount);

        project.Click(inner, range: true);
        Assert.Equal([brick, wall, inner], project.PickedItems);
        Assert.Equal("2 files and 1 folder", project.PickedCount);

        project.Click(brick, toggle: true);
        Assert.Equal([wall, inner], project.PickedItems);

        project.Click(notes);
        Assert.Equal([notes], project.PickedItems);
        project.Click(wall, range: true);
        Assert.Equal([notes, wall], project.PickedItems);

        project.Picked = inner;
        Assert.Equal([inner], project.PickedItems);
        project.Picked = null;
        Assert.Empty(project.PickedItems);
    }

    /// <summary>
    /// A rectangle picks what it touches alone, in the order shown whatever order it was given in;
    /// with Shift, adds it, the one looked at before still looked at; with Ctrl, turns each it
    /// touches over. Each time from what was picked at the press, so one that touched something and
    /// no longer does leaves it as it was; and a Shift+click after picks from the last it picked.
    /// </summary>
    [Fact]
    public void ARectanglePicksWhatItTouchesAloneOrAddsOrTurnsItOver()
    {
        In("assets/textures", out ProjectViewModel project);
        ProjectItemViewModel inner = Item(project, "assets/textures/inner");
        ProjectItemViewModel brick = Item(project, "assets/textures/brick.png");
        ProjectItemViewModel notes = Item(project, "assets/textures/notes.bin");
        ProjectItemViewModel wall = Item(project, "assets/textures/wall.png");

        project.PickInBox([], [wall, brick], BoxPick.Alone);
        Assert.Equal([brick, wall], project.PickedItems);
        Assert.Equal("2 files", project.PickedCount);

        project.PickInBox([brick], [notes], BoxPick.Add);
        Assert.Equal([notes, brick], project.PickedItems);
        project.PickInBox([brick], [], BoxPick.Add);
        Assert.Equal([brick], project.PickedItems);

        project.PickInBox([brick, notes], [notes, wall, inner], BoxPick.Flip);
        Assert.Equal([brick, inner, wall], project.PickedItems);

        project.PickInBox([brick, wall], [], BoxPick.Alone);
        Assert.Empty(project.PickedItems);

        project.PickInBox([], [brick], BoxPick.Alone);
        project.Click(wall, range: true);
        Assert.Equal([brick, notes, wall], project.PickedItems);

        // Picked from the wall, as the last it picked: the files between, not nothing, as one from
        // the notes clicked before it would.
        project.Click(notes);
        project.PickInBox([notes], [wall, brick], BoxPick.Alone);
        project.Click(notes, range: true);
        Assert.Equal([brick, wall, notes], project.PickedItems);
    }

    /// <summary>
    /// A right-click on one of what is picked keeps all of it for its menu, and one elsewhere picks
    /// that alone; Select All picks everything shown, the open folder's or what a search found.
    /// </summary>
    [Fact]
    public void ARightClickKeepsWhatIsPickedAndSelectAllPicksWhatIsShown()
    {
        In("assets/textures", out ProjectViewModel project);
        ProjectItemViewModel brick = Item(project, "assets/textures/brick.png");
        ProjectItemViewModel wall = Item(project, "assets/textures/wall.png");

        project.Click(brick);
        project.Click(wall, toggle: true);
        project.Press(brick);
        Assert.Equal([brick, wall], project.PickedItems);

        project.Press(Item(project, "assets/textures/notes.bin"));
        Assert.Equal(["assets/textures/notes.bin"], Paths(project.PickedItems));

        project.PickAll();
        Assert.Equal(project.Contents, project.PickedItems);

        project.Search = "t:image";
        project.PickAll();
        Assert.Equal(["assets/textures/brick.png", "assets/textures/inner/tile.png", "assets/textures/wall.png"], Paths(project.PickedItems));
    }

    /// <summary>
    /// A drag begun on one of what is picked carries all of it, in the order shown, and nothing in a
    /// folder among it; one begun elsewhere carries that alone. Neither changes what is picked.
    /// </summary>
    [Fact]
    public void ADragCarriesWhatIsPickedAndNothingInAFolderAmongIt()
    {
        In("assets/textures", out ProjectViewModel project);
        ProjectItemViewModel inner = Item(project, "assets/textures/inner");
        ProjectItemViewModel wall = Item(project, "assets/textures/wall.png");

        project.Click(wall);
        project.Click(inner, toggle: true);
        Assert.Equal(["assets/textures/inner", "assets/textures/wall.png"], Paths(project.Dragged(wall)));

        project.Search = "tile";
        ProjectItemViewModel tile = Item(project, "assets/textures/inner/tile.png");
        project.Click(tile, toggle: true);
        Assert.Equal(3, project.PickedItems.Count);
        Assert.Equal(["assets/textures/inner", "assets/textures/wall.png"], Paths(project.Dragged(tile)));

        project.Search = "brick";
        ProjectItemViewModel brick = Item(project, "assets/textures/brick.png");
        Assert.Equal([brick], project.Dragged(brick));
        Assert.Equal(3, project.PickedItems.Count);

        // With Shift, from the one clicked last, taken away: what is picked stays, without it, and
        // the drag carries it alone, as it does one not among what is picked.
        project.Search = string.Empty;
        ProjectItemViewModel notes = Item(project, "assets/textures/notes.bin");
        project.Click(wall);
        project.Click(notes, toggle: true);
        project.Click(notes, toggle: true);
        Assert.Equal([notes], project.Dragged(notes, range: true));
    }

    /// <summary>
    /// What is picked stays picked when the project is read again, each as it now is, and what has
    /// gone from the disk is let go of, alone.
    /// </summary>
    [Fact]
    public void WhatIsPickedStaysPickedWhenTheProjectIsReadAgain()
    {
        In("assets/textures", out ProjectViewModel project);
        project.Click(Item(project, "assets/textures/inner"));
        project.Click(Item(project, "assets/textures/wall.png"), toggle: true);
        project.Click(Item(project, "assets/textures/notes.bin"), toggle: true);

        Make("assets/textures/new.png", "new");
        Assert.True(project.Rescan());
        Assert.Equal(["assets/textures/inner", "assets/textures/wall.png", "assets/textures/notes.bin"], Paths(project.PickedItems));
        Assert.All(project.PickedItems, picked => Assert.Contains(picked, project.Contents));

        File.Delete(In("assets/textures/wall.png"));
        Assert.True(project.Rescan());
        Assert.Equal(["assets/textures/inner", "assets/textures/notes.bin"], Paths(project.PickedItems));
    }

    // ---- In the inspector ----

    /// <summary>
    /// Several picked are shown in the inspector by how many of each kind, the most first and then by
    /// name, each picking those alone; and nothing is loaded from the button that loads one.
    /// </summary>
    [Fact]
    public void SeveralPickedAreShownByKindAndNarrowedFrom()
    {
        In("assets/textures", out ProjectViewModel project);
        List<InspectedFileViewModel?> shown = [];
        project.Inspecting += shown.Add;

        project.Click(Item(project, "assets/textures/wall.png"));
        Assert.IsType<ImportViewModel>(project.Inspected);

        project.Click(Item(project, "assets/textures/inner"), toggle: true);
        project.Click(Item(project, "assets/textures/notes.bin"), toggle: true);
        project.Click(Item(project, "assets/textures/brick.png"), toggle: true);

        PickedItemsViewModel several = Assert.IsType<PickedItemsViewModel>(project.Inspected);
        Assert.Same(several, shown[^1]);
        Assert.Equal((4, "3 files and 1 folder", string.Empty), (several.Count, several.Kind, several.Path));
        Assert.Equal(["2 images", "1 folder", "1 other file"], several.Kinds.Select(kind => kind.Label));
        Assert.Equal(["assets/textures/wall.png", "assets/textures/brick.png"], Paths(several.Kinds[0].Items));

        Assert.False(project.CanAct);
        Assert.False(project.Act.CanExecute(null));
        Assert.True(project.OffersAction);
        Assert.Equal("Several are picked, and one is opened at a time", project.WhyNotActed);

        // Narrowed to the images, their import settings are edited together.
        several.Narrow(several.Kinds[0]);
        Assert.Equal(["assets/textures/wall.png", "assets/textures/brick.png"], Paths(project.PickedItems));
        ImportsViewModel images = Assert.IsType<ImportsViewModel>(project.Inspected);
        Assert.Equal(["textures/wall.png", "textures/brick.png"], images.Files.Select(file => file.Path));

        project.Click(Item(project, "assets/textures/inner"), toggle: true);
        several = Assert.IsType<PickedItemsViewModel>(project.Inspected);
        several.Narrow(several.Kinds.Single(kind => kind.Label == "1 folder"));
        Assert.Equal(["assets/textures/inner"], Paths(project.PickedItems));
        Assert.Equal("textures/inner", Assert.IsType<FolderInspectionViewModel>(project.Inspected).AssetPath);
        Assert.Null(project.WhyNotActed);
        Assert.True(project.CanAct);
    }

    // ---- Changed together ----

    /// <summary>
    /// Several duplicated are each copied beside itself and the copies picked, a file in a folder
    /// among them copied with it and not again beside itself; each is said.
    /// </summary>
    [Fact]
    public void SeveralAreDuplicatedAndTheirCopiesPicked()
    {
        In("assets/textures", out ProjectViewModel project);
        List<FileChange> said = [];
        project.Changed += said.Add;

        project.Click(Item(project, "assets/textures/wall.png"));
        project.Click(Item(project, "assets/textures/inner"), toggle: true);
        project.Search = "tile";
        project.Click(Item(project, "assets/textures/inner/tile.png"), toggle: true);
        project.Search = string.Empty;

        IReadOnlyList<FileChange> changes = project.Duplicate();

        Assert.Equal(["assets/textures/inner 1", "assets/textures/wall 1.png"], changes.Select(change => change.To));
        Assert.Equal(changes, said);
        Assert.Equal(["assets/textures/inner 1", "assets/textures/wall 1.png"], Paths(project.PickedItems));
        Assert.True(File.Exists(In("assets/textures/inner 1/tile.png")));
        Assert.False(File.Exists(In("assets/textures/inner/tile 1.png")));
    }

    /// <summary>
    /// Several copied are held in the order shown and pasted together into the open folder, each
    /// copy picked; they stay held, to be pasted again.
    /// </summary>
    [Fact]
    public void SeveralCopiedArePastedTogether()
    {
        In("assets/textures", out ProjectViewModel project);
        project.Click(Item(project, "assets/textures/wall.png"));
        project.Click(Item(project, "assets/textures/brick.png"), toggle: true);

        Assert.True(project.Copy());
        Assert.Equal(["assets/textures/brick.png", "assets/textures/wall.png"], project.Held);

        project.OpenFolder(Folder(project, "assets/prefabs"));
        IReadOnlyList<FileChange> pasted = project.Paste();

        Assert.Equal(["assets/prefabs/brick.png", "assets/prefabs/wall.png"], pasted.Select(change => change.To));
        Assert.Equal(["assets/prefabs/brick.png", "assets/prefabs/wall.png"], Paths(project.PickedItems));
        Assert.Equal("wall", File.ReadAllText(In("assets/prefabs/wall.png")));
        Assert.Equal(2, project.Held.Count);
        Assert.Equal(["assets/prefabs/brick 1.png", "assets/prefabs/wall 1.png"], project.Paste().Select(change => change.To));
    }

    /// <summary>
    /// Several cut are drawn faintly, and a paste moves each that can go and lets go of all of it;
    /// what is in the folder already stays there. Only when none can go is the paste refused, saying
    /// why the first cannot.
    /// </summary>
    [Fact]
    public void SeveralCutArePastedOnce()
    {
        In("assets/textures", out ProjectViewModel project);
        project.Click(Item(project, "assets/textures/wall.png"));
        project.Click(Item(project, "assets/textures/brick.png"), toggle: true);
        Assert.True(project.Cut());
        Assert.True(project.IsCut(Item(project, "assets/textures/wall.png")) && project.IsCut(Item(project, "assets/textures/brick.png")));
        Assert.False(project.IsCut(Item(project, "assets/textures/notes.bin")));
        Assert.Equal("brick.png is in assets/textures already", project.WhyNotPasted());

        // Picked from two folders, through a search.
        project.Search = "pylon";
        project.Click(Item(project, "assets/prefabs/pylon.prefab"));
        project.Search = "wall";
        project.Click(Item(project, "assets/textures/wall.png"), toggle: true);
        Assert.True(project.Cut());
        Assert.Equal(["assets/prefabs/pylon.prefab", "assets/textures/wall.png"], project.Held);

        project.OpenFolder(Folder(project, "assets/prefabs"));
        Assert.Null(project.WhyNotPasted());
        IReadOnlyList<FileChange> moved = project.Paste();

        FileChange wall = Assert.Single(moved);
        Assert.Equal(("assets/textures/wall.png", "assets/prefabs/wall.png", "moved wall.png into assets/prefabs"), (wall.From, wall.To, wall.Said));
        Assert.True(File.Exists(In("assets/prefabs/pylon.prefab")));
        Assert.Empty(project.Held);
        Assert.Equal(["assets/prefabs/wall.png"], Paths(project.PickedItems));
    }

    /// <summary>
    /// Several deleted are asked about once, by how many and where the first three are, what is in a
    /// folder among them going with it; each goes to the trash and is said. None is when a top-level
    /// folder is among them.
    /// </summary>
    [Fact]
    public void SeveralAreDeletedAfterOneQuestion()
    {
        In("assets/textures", out ProjectViewModel project);
        List<FileChange> said = [];
        project.Changed += said.Add;

        project.PickAll();
        project.Search = "tile";
        project.Click(Item(project, "assets/textures/inner/tile.png"), toggle: true);
        Assert.True(project.AskDelete());

        Assert.Equal(["assets/textures/inner", "assets/textures/brick.png", "assets/textures/notes.bin", "assets/textures/wall.png"], Paths(project.Deleting));
        Assert.Equal("Delete 3 files and 1 folder?", project.DeleteQuestion);
        Assert.Equal(
            "assets/textures/inner\nassets/textures/brick.png\nassets/textures/notes.bin\nand 1 more\n"
                + "They go to the Bin, each file with its sidecar and each folder with what is in it, where they can be put back from.",
            project.DeleteDetail);

        IReadOnlyList<FileChange> changes = project.EndDelete(true);

        Assert.Equal(4, changes.Count);
        Assert.All(changes, change => Assert.Equal((FileChangeKind.Deleted, true), (change.Kind, change.Done)));
        Assert.Equal(changes, said);
        Assert.Empty(Directory.GetFileSystemEntries(In("assets/textures")));
        Assert.Empty(project.PickedItems);
        Assert.Empty(project.Deleting);

        project.Picked = Folder(project, "assets/prefabs");
        Assert.False(project.AskDelete(project.Tops[0]));
        Assert.Empty(project.Deleting);
    }

    /// <summary>
    /// What is said of several scripts deleted, which have no sidecars; and of several files alone.
    /// </summary>
    [Fact]
    public void WhatGoesWithSeveralIsSaid()
    {
        Make("scripts/Spin.cs", "struct Spin { }");
        ProjectViewModel project = Scanned();
        project.OpenFolder(project.Tops[1]);
        project.PickAll();
        Assert.True(project.AskDelete());
        Assert.Equal("scripts/Spin.cs\nscripts/Wobble.cs\nThey go to the Bin, where they can be put back from.", project.DeleteDetail);
        project.EndDelete(false);

        project.OpenFolder(Folder(project, "assets/textures"));
        project.Click(Item(project, "assets/textures/wall.png"));
        project.Click(Item(project, "assets/textures/brick.png"), toggle: true);
        Assert.True(project.AskDelete());
        Assert.Equal("Delete 2 files?", project.DeleteQuestion);
        Assert.EndsWith("\nThey go to the Bin with their sidecars, where they can be put back from.", project.DeleteDetail);
        project.EndDelete(false);

        project.OpenFolder(project.Tops[0]);
        project.Click(Item(project, "assets/models"));
        project.Click(Item(project, "assets/prefabs"), toggle: true);
        Assert.True(project.AskDelete());
        Assert.Equal("Delete 2 folders?", project.DeleteQuestion);
        Assert.EndsWith("\nThey go to the Bin, each folder with what is in it, where they can be put back from.", project.DeleteDetail);
    }

    /// <summary>
    /// Several dragged onto a folder go into it together, and what is in it already stays; none can
    /// be let go of on a folder inside one of them, nor in another top-level folder, nor where all of
    /// them are already.
    /// </summary>
    [Fact]
    public void SeveralAreMovedByOneDrag()
    {
        In("assets/textures", out ProjectViewModel project);
        ProjectItemViewModel inner = Item(project, "assets/textures/inner");
        ProjectItemViewModel wall = Item(project, "assets/textures/wall.png");
        ProjectItemViewModel brick = Item(project, "assets/textures/brick.png");
        FolderViewModel prefabs = Folder(project, "assets/prefabs");

        Assert.True(project.CanMove([inner, wall], prefabs));
        Assert.False(project.CanMove([inner, wall], Folder(project, "assets/textures/inner")));
        Assert.False(project.CanMove([wall, brick], Folder(project, "assets/textures")));
        Assert.False(project.CanMove([wall, brick], project.Tops[1]));
        Assert.False(project.CanMove([], prefabs));
        Assert.True(project.CanMove([wall, brick], (FolderViewModel)inner));

        IReadOnlyList<FileChange> moved = project.Move([inner, wall], prefabs);

        Assert.Equal(["assets/prefabs/inner", "assets/prefabs/wall.png"], moved.Select(change => change.To));
        Assert.True(File.Exists(In("assets/prefabs/inner/tile.png")));
        Assert.Equal(["assets/prefabs/inner", "assets/prefabs/wall.png"], Paths(project.PickedItems));

        Assert.Empty(project.Move([Item(project, "assets/textures/brick.png")], project.Tops[1]));

        // Found by a search in two top-level folders, none of them goes, though one of them could.
        project.Search = "wobble";
        Assert.False(project.CanMove([brick, Item(project, "scripts/Wobble.cs")], prefabs));
    }

    /// <summary>
    /// A top-level folder among several picked, after another folder, says why none of them is
    /// copied, cut or duplicated, and none is; nor asked about to be deleted.
    /// </summary>
    [Fact]
    public void ATopLevelFolderAmongSeveralStopsThemAll()
    {
        ProjectViewModel project = Scanned();
        project.Click(Item(project, "assets/models"));
        project.Click(project.Tops[1], toggle: true);
        Assert.Equal(["assets/models", "scripts"], Paths(project.PickedItems));

        Assert.Equal("scripts is a top-level folder of the project, which is not copied here", project.WhyNotCopied());
        Assert.Equal("scripts is a top-level folder of the project, which is not cut here", project.WhyNotCut());
        Assert.Equal("scripts is a top-level folder of the project, which is not duplicated here", project.WhyNotDuplicated());
        Assert.False(project.Copy());
        Assert.Empty(project.Held);
        Assert.Empty(project.Duplicate());
        Assert.False(project.AskDelete());
        Assert.Empty(project.Deleting);
    }

    /// <summary>One is renamed at a time, and only when it is picked alone.</summary>
    [Fact]
    public void OneIsRenamedAtATime()
    {
        In("assets/textures", out ProjectViewModel project);
        project.Click(Item(project, "assets/textures/wall.png"));
        project.Click(Item(project, "assets/textures/brick.png"), toggle: true);

        Assert.Equal("Several are picked, and one is renamed at a time", project.WhyNotRenamed());
        Assert.False(project.BeginRename());
        Assert.Null(project.WhyNotRenamed(Item(project, "assets/textures/wall.png")));

        project.Click(Item(project, "assets/textures/wall.png"));
        Assert.Null(project.WhyNotRenamed());
        Assert.True(project.BeginRename());
        Assert.Equal("assets/textures/wall.png", project.Renaming?.Path);

        project.Picked = null;
        Assert.Equal("Nothing is picked", project.WhyNotRenamed());
        Assert.Equal("assets is a top-level folder of the project, which is not renamed here", project.WhyNotRenamed(project.Tops[0]));
        Assert.Equal("There is no project folder", new ProjectViewModel().WhyNotRenamed());
    }
}
