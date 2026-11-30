using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Files dragged in from the desktop: copied into the project, the project read again, and what
/// changed on the disk seen without a Refresh.
/// </summary>
/// <remarks>
/// Against folders each test makes: a project, and a desktop somewhere else to drag from.
/// </remarks>
public sealed class ProjectDropTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-drop-{Guid.NewGuid():N}");

    public ProjectDropTests()
    {
        Make(Root, "textures/wall.png", "wall");
        Make(Root, "prefabs/pylon.prefab", "{}");
        Directory.CreateDirectory(Path.Combine(Root, "sounds"));
        Make(Desktop, "rock.png", "rock");
        Make(Desktop, "pylon.prefab", "{\"other\":1}");
        Make(Desktop, "rock.png.abyss", "a sidecar from somewhere else");
        Make(Desktop, "kit/stone.png", "stone");
        Make(Desktop, "kit/stone.png.abyss", "its sidecar");
        Make(Desktop, "kit/sounds/step.wav", "step");
        Directory.CreateDirectory(Path.Combine(Desktop, "kit", "empty"));
    }

    private string Root => Path.Combine(_folder, "assets");

    private string Desktop => Path.Combine(_folder, "desktop");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private static void Make(string root, string path, string text)
    {
        string full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string On(string path) => Path.Combine(Desktop, path);

    private string In(string path) => Path.Combine(Root, path);

    private ProjectViewModel Scanned()
    {
        var project = new ProjectViewModel();
        project.Scan(Root, AssetDatabase.Open(Root));
        return project;
    }

    // ---- The copy ----

    /// <summary>A file is copied into the folder, and what was dropped stays where it was.</summary>
    [Fact]
    public void AFileIsCopiedAndTheOriginalStays()
    {
        CopyReport report = AssetCopy.Into(Root, "textures", [On("rock.png")]);

        Assert.Equal(["textures/rock.png"], report.Copied);
        Assert.Empty(report.Refused);
        Assert.Equal("rock", File.ReadAllText(In("textures/rock.png")));
        Assert.True(File.Exists(On("rock.png")));
    }

    /// <summary>
    /// A name that is taken gets a number after a space, before the extension from its first dot;
    /// taken ignoring case.
    /// </summary>
    [Fact]
    public void ATakenNameGetsANumber()
    {
        Make(Desktop, "WALL.PNG", "shouting");

        CopyReport report = AssetCopy.Into(Root, "textures", [On("WALL.PNG"), On("WALL.PNG")]);
        Assert.Equal(["textures/WALL 1.PNG", "textures/WALL 2.PNG"], report.Copied);

        Assert.Equal(["prefabs/pylon 1.prefab"], AssetCopy.Into(Root, "prefabs", [On("pylon.prefab")]).Copied);
        Assert.Equal(AssetFlavor.Prefab, AssetShelf.FlavorOf("prefabs/pylon 1.prefab"));

        Directory.CreateDirectory(In("kit"));
        Make(Root, ".hidden", "x");
        Assert.Equal(Path.Combine(Root, "kit 1"), AssetCopy.Unique(Root, "kit"));
        Assert.Equal(Path.Combine(Root, ".hidden 1"), AssetCopy.Unique(Root, ".hidden"));
        Assert.Equal(Path.Combine(Root, "new.png"), AssetCopy.Unique(Root, "new.png"));
    }

    /// <summary>
    /// A folder is copied whole, its empty folders too, and without the sidecars in it; a sidecar
    /// dropped on its own is refused, and so is a path that is not there - and the rest are still
    /// copied, in the order given.
    /// </summary>
    [Fact]
    public void AFolderIsCopiedWholeAndSidecarsAreNot()
    {
        CopyReport report = AssetCopy.Into(
            Root,
            string.Empty,
            [On("rock.png.abyss"), On("kit"), On("nowhere.png"), On("rock.png")]);

        Assert.Equal(["kit", "rock.png"], report.Copied);
        Assert.Equal(2, report.Refused.Count);
        Assert.Contains("rock.png.abyss is a sidecar", report.Refused[0], StringComparison.Ordinal);
        Assert.Contains("nowhere.png is not there", report.Refused[1], StringComparison.Ordinal);

        Assert.Equal("stone", File.ReadAllText(In("kit/stone.png")));
        Assert.Equal("step", File.ReadAllText(In("kit/sounds/step.wav")));
        Assert.True(Directory.Exists(In("kit/empty")));
        Assert.False(File.Exists(In("kit/stone.png.abyss")));
        Assert.False(File.Exists(In("rock.png.abyss")));
    }

    /// <summary>A folder that holds the one it would be copied into is refused: its copy would never end.</summary>
    [Fact]
    public void AFolderIsNotCopiedIntoItself()
    {
        CopyReport report = AssetCopy.Into(Root, "textures", [Root, In("textures"), In("sounds")]);

        Assert.Equal(["textures/sounds"], report.Copied);
        Assert.Equal(2, report.Refused.Count);
        Assert.All(report.Refused, why => Assert.Contains("holds the folder it would be copied into", why, StringComparison.Ordinal));
    }

    /// <summary>A folder whose copy fails part way is taken out again, and the report says why.</summary>
    [Fact]
    public void AFolderThatFailsPartWayIsNotLeftHalfCopied()
    {
        // Held open with nothing shared, which Windows refuses to copy; elsewhere a file that
        // cannot be read does the same.
        using FileStream held = OperatingSystem.IsWindows()
            ? new FileStream(On("kit/stone.png"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)
            : Unreadable(On("kit/stone.png"));

        CopyReport report = AssetCopy.Into(Root, string.Empty, [On("kit")]);

        Assert.Empty(report.Copied);
        Assert.Contains("kit could not be copied", Assert.Single(report.Refused), StringComparison.Ordinal);
        Assert.False(Directory.Exists(In("kit")));
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static FileStream Unreadable(string path)
    {
        File.SetUnixFileMode(path, UnixFileMode.None);
        return new FileStream(Path.GetTempFileName(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.DeleteOnClose);
    }

    // ---- The drop ----

    /// <summary>
    /// Files coming over the window are what is hovering, each once, until the drag goes away or is
    /// let go of; nothing dropped is nothing copied.
    /// </summary>
    [Fact]
    public void WhatIsDraggedOverIsHovering()
    {
        ProjectViewModel project = Scanned();

        Assert.Null(project.Take([
            new FileDrop(FileDropKind.Hovered, On("rock.png")),
            new FileDrop(FileDropKind.Hovered, On("kit")),
            new FileDrop(FileDropKind.Hovered, On("rock.png")),
        ]));
        Assert.Equal([On("rock.png"), On("kit")], project.Hovering);

        Assert.Null(project.Take([new FileDrop(FileDropKind.Canceled, string.Empty)]));
        Assert.Empty(project.Hovering);
        Assert.Null(project.Take([]));
    }

    /// <summary>
    /// What is dropped is copied into the open folder, whatever is being searched: the browser is
    /// read again, the copy picked, and the drag over.
    /// </summary>
    [Fact]
    public void WhatIsDroppedGoesIntoTheOpenFolderAndIsPicked()
    {
        ProjectViewModel project = Scanned();
        project.OpenFolder(project.FolderAt("assets/textures")!);
        project.Search = "wall";
        Assert.Equal("assets/textures", project.DropTarget);

        project.Take([new FileDrop(FileDropKind.Hovered, On("rock.png"))]);
        CopyReport report = Assert.IsType<CopyReport>(project.Take([new FileDrop(FileDropKind.Dropped, On("rock.png"))]));

        Assert.Equal(["assets/textures/rock.png"], report.Copied);
        Assert.Empty(project.Hovering);
        Assert.Equal("assets/textures/rock.png", Assert.IsType<AssetEntryViewModel>(project.Picked).Path);
        Assert.Contains(project.Entries, entry => entry.Path == "assets/textures/rock.png");

        // Given an identity of its own, not the sidecar it had on the desktop.
        Assert.True(File.Exists(In("textures/rock.png.abyss")));
        Assert.NotEqual(File.ReadAllText(On("rock.png.abyss")), File.ReadAllText(In("textures/rock.png.abyss")));
    }

    /// <summary>A folder dropped is picked as a folder, found in the tree just read.</summary>
    [Fact]
    public void AFolderDroppedIsPickedAsAFolder()
    {
        ProjectViewModel project = Scanned();

        CopyReport report = project.CopyIn([On("kit")]);

        Assert.Equal(["assets/kit"], report.Copied);
        FolderViewModel kit = Assert.IsType<FolderViewModel>(project.Picked);
        Assert.Same(project.FolderAt("assets/kit"), kit);
        Assert.Equal(["empty", "sounds"], kit.Folders.Select(folder => folder.Name));
    }

    /// <summary>With no project folder there is nowhere for anything to go, and it says so.</summary>
    [Fact]
    public void WithNoProjectNothingIsCopied()
    {
        var project = new ProjectViewModel();

        CopyReport report = project.CopyIn([On("rock.png")]);

        Assert.Empty(report.Copied);
        Assert.Contains("there is no project folder", Assert.Single(report.Refused), StringComparison.Ordinal);
    }

    // ---- Reading again ----

    /// <summary>Nothing come or gone is nothing done: the same rows, and no identity read again.</summary>
    [Fact]
    public void NothingChangedIsNothingDone()
    {
        ProjectViewModel project = Scanned();
        AssetEntryViewModel wall = project.Entries.Single(entry => entry.Name == "wall.png");
        File.WriteAllText(In("textures/wall.png"), "painted over");

        Assert.False(project.Rescan());
        Assert.Same(wall, project.Entries.Single(entry => entry.Name == "wall.png"));
    }

    /// <summary>
    /// A file that arrived from elsewhere is listed and given an identity; what was picked stays
    /// picked, the same row, and the inspector is not told again.
    /// </summary>
    [Fact]
    public void AFileFromElsewhereIsListedAndThePickStays()
    {
        ProjectViewModel project = Scanned();
        AssetEntryViewModel wall = project.Entries.Single(entry => entry.Name == "wall.png");
        project.Picked = wall;

        int told = 0;
        project.Inspecting += _ => told++;
        Make(Root, "textures/brick.png", "brick");

        Assert.True(project.Rescan());
        Assert.Contains(project.Entries, entry => entry.Path == "assets/textures/brick.png");
        Assert.True(File.Exists(In("textures/brick.png.abyss")));
        Assert.Same(wall, project.Picked);
        Assert.Same(wall, project.Entries.Single(entry => entry.Name == "wall.png"));
        Assert.Equal(0, told);
    }

    /// <summary>A folder that came from elsewhere is listed, and a picked folder stays picked by its path.</summary>
    [Fact]
    public void AFolderFromElsewhereIsListedAndAPickedFolderStays()
    {
        ProjectViewModel project = Scanned();
        project.Picked = project.FolderAt("assets/sounds");
        Directory.CreateDirectory(In("music"));

        Assert.True(project.Rescan());
        Assert.NotNull(project.FolderAt("assets/music"));
        Assert.Same(project.FolderAt("assets/sounds"), project.Picked);
    }

    /// <summary>A picked file deleted elsewhere is let go of, and the inspector told.</summary>
    [Fact]
    public void APickedFileDeletedElsewhereIsLetGoOf()
    {
        ProjectViewModel project = Scanned();
        project.Picked = project.Entries.Single(entry => entry.Name == "wall.png");
        var told = new List<InspectedFileViewModel?>();
        project.Inspecting += told.Add;

        File.Delete(In("textures/wall.png"));

        Assert.True(project.Rescan());
        Assert.Null(project.Picked);
        Assert.Equal([null], told);
    }

    /// <summary>
    /// Another project is another project: its scan lets go of what was picked in this one, even
    /// where it has a file at the same path.
    /// </summary>
    [Fact]
    public void AnotherRootLetsGoOfThePick()
    {
        ProjectViewModel project = Scanned();
        project.Picked = project.Entries.Single(entry => entry.Name == "wall.png");
        Make(Desktop, "textures/wall.png", "another wall");

        project.Scan(Desktop);

        Assert.Null(project.Picked);
    }

    // ---- The watcher ----

    /// <summary>
    /// Waits, for up to twenty seconds, until the watcher has heard <paramref name="count"/> changes in all: the
    /// platform reports them on a thread of its own, later the busier the machine is.
    /// </summary>
    private static void HeardAll(ProjectWatcher watcher, int count)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (watcher.Changes < count)
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(20), $"{watcher.Changes} of {count} changes heard");
            Thread.Sleep(10);
        }
    }

    /// <summary>
    /// Files arriving are heard, once for the burst however many there are, and not again until
    /// something else comes or goes.
    /// </summary>
    [Fact]
    public void FilesArrivingAreHeardOnceForTheBurst()
    {
        var clock = new ManualClock();
        using var watcher = new ProjectWatcher(Root, clock);
        Assert.True(watcher.Watching);

        for (int file = 0; file < 20; file++)
        {
            Make(Root, $"textures/tile {file}.png", "tile");
        }

        HeardAll(watcher, 20);
        Assert.False(watcher.Due(), "read before it was quiet");
        Assert.True(DueOnceQuiet(watcher, clock));
        clock.Advance(ProjectWatcher.Quiet * 2);
        Assert.False(watcher.Due());

        int before = watcher.Changes;
        Directory.Delete(In("sounds"));
        HeardAll(watcher, before + 1);
        Assert.True(DueOnceQuiet(watcher, clock));
    }

    /// <summary>
    /// Whether the watcher is due once <see cref="ProjectWatcher.Quiet"/> passes with nothing new, the clock moved on
    /// by it until it is, for up to twenty seconds: a Mac reports a file or folder made or taken away more than once,
    /// the last later the busier the machine is, and each starts the wait again.
    /// </summary>
    private static bool DueOnceQuiet(ProjectWatcher watcher, ManualClock clock)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(20))
        {
            clock.Advance(ProjectWatcher.Quiet);
            if (watcher.Due())
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return false;
    }

    /// <summary>
    /// While files are still arriving the project is not read: only once nothing has come for
    /// <see cref="ProjectWatcher.Quiet"/>.
    /// </summary>
    [Fact]
    public void ABurstIsReadOnlyOnceItIsQuiet()
    {
        var clock = new ManualClock();
        using var watcher = new ProjectWatcher(Root, clock);

        // Six hundred milliseconds of files, never more than fifty apart: more than Quiet in all, so the wait
        // starts again with each.
        for (int file = 0; file < 12; file++)
        {
            Make(Root, $"textures/burst {file}.png", "tile");
            HeardAll(watcher, file + 1);
            clock.Advance(TimeSpan.FromMilliseconds(50));
            Assert.False(watcher.Due(), $"the project was to be read while files were still arriving, after file {file}");
        }

        clock.Advance(ProjectWatcher.Quiet);
        Assert.True(watcher.Due());
    }

    /// <summary>A sidecar coming is not a change: the editor writes one for every file it is given.</summary>
    [Fact]
    public void ASidecarIsNotAChange()
    {
        using var watcher = new ProjectWatcher(Root);

        Make(Root, "textures/wall.png.abyss", "an identity");
        Thread.Sleep(ProjectWatcher.Quiet * 4);

        Assert.False(watcher.Due());
    }

    /// <summary>A folder that is not there is watched by nothing, and never due.</summary>
    [Fact]
    public void AMissingFolderIsNotWatched()
    {
        using var watcher = new ProjectWatcher(Path.Combine(_folder, "nowhere"));

        Assert.False(watcher.Watching);
        Assert.False(watcher.Due());
    }
}
