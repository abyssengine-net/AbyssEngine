using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Files moved, renamed, made and deleted in the project browser, each file with its sidecar.
/// </summary>
/// <remarks>
/// Against a project each test makes, with a trash of its own: a folder beside the project that
/// what is deleted is moved into, so no test puts anything in the Recycle Bin of whoever runs it.
/// </remarks>
public sealed class ProjectEditTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-edit-{Guid.NewGuid():N}");
    private readonly List<string> _trashed = [];

    public ProjectEditTests()
    {
        Make("textures/wall.png", "wall");
        Make("textures/inner/tile.png", "tile");
        Make("prefabs/pylon.prefab", "{}");
        Directory.CreateDirectory(Path.Combine(Root, "sounds"));
        Directory.CreateDirectory(Bin);
    }

    private string Root => Path.Combine(_folder, "assets");

    private string Bin => Path.Combine(_folder, "bin");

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

    private void Make(string path, string text)
    {
        string full = In(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, text);
    }

    private string In(string path) => Path.Combine(Root, path.Replace('/', Path.DirectorySeparatorChar));

    private string Sidecar(string path) => File.ReadAllText(In(path) + AssetDatabase.Sidecar);

    /// <summary>The test's trash: moves what it is given into the bin, and remembers what, in order.</summary>
    private void Trash(string path)
    {
        _trashed.Add(path);
        string into = Path.Combine(Bin, $"{_trashed.Count}-{Path.GetFileName(path)}");

        if (Directory.Exists(path))
        {
            Directory.Move(path, into);
        }
        else
        {
            System.IO.File.Move(path, into);
        }
    }

    private ProjectViewModel Scanned()
    {
        var project = new ProjectViewModel { PutInTrash = Trash, TrashName = "Bin" };
        project.Scan(Root, AssetDatabase.Open(Root));
        return project;
    }

    private static AssetEntryViewModel Row(ProjectViewModel project, string path) =>
        project.Entries.Single(entry => entry.Path == path);

    // ---- On the disk ----

    /// <summary>A file is moved with its sidecar, which is the same sidecar: the file is still who it was.</summary>
    [Fact]
    public void AFileMovesWithItsSidecar()
    {
        AssetDatabase database = AssetDatabase.Open(Root);
        AssetGuid id = database.IdOf("textures/wall.png");
        string sidecar = Sidecar("textures/wall.png");

        Assert.Null(AssetFiles.Move(Root, "textures/wall.png", "prefabs", out string moved));

        Assert.Equal("prefabs/wall.png", moved);
        Assert.Equal("wall", System.IO.File.ReadAllText(In("prefabs/wall.png")));
        Assert.Equal(sidecar, Sidecar("prefabs/wall.png"));
        Assert.False(System.IO.File.Exists(In("textures/wall.png")));
        Assert.False(System.IO.File.Exists(In("textures/wall.png") + AssetDatabase.Sidecar));

        database.Refresh();
        Assert.Equal(id, database.IdOf("prefabs/wall.png"));
        Assert.Equal("prefabs/wall.png", database.PathOf(id));
    }

    /// <summary>A folder is moved whole, the sidecars in it with it; into the top folder too.</summary>
    [Fact]
    public void AFolderMovesWhole()
    {
        AssetDatabase.Open(Root);
        string sidecar = Sidecar("textures/inner/tile.png");

        Assert.Null(AssetFiles.Move(Root, "textures", "sounds", out string moved));
        Assert.Equal("sounds/textures", moved);
        Assert.Equal("tile", System.IO.File.ReadAllText(In("sounds/textures/inner/tile.png")));
        Assert.Equal(sidecar, Sidecar("sounds/textures/inner/tile.png"));
        Assert.False(Directory.Exists(In("textures")));

        Assert.Null(AssetFiles.Move(Root, "sounds/textures/inner", string.Empty, out moved));
        Assert.Equal("inner", moved);
        Assert.True(System.IO.File.Exists(In("inner/tile.png")));
    }

    /// <summary>
    /// Nothing is replaced: a name taken in the folder, ignoring case, is refused, and so is a
    /// sidecar left there by a file that has gone; a folder is not put inside itself; and a path
    /// that is not there is said to be not there. Each leaves the disk as it was.
    /// </summary>
    [Fact]
    public void NothingIsReplacedAndNothingGoesInsideItself()
    {
        AssetDatabase.Open(Root);
        Make("prefabs/WALL.png", "shouting");

        Assert.Contains("wall.png is already in prefabs", AssetFiles.Move(Root, "textures/wall.png", "prefabs", out string moved), StringComparison.Ordinal);
        Assert.Equal(string.Empty, moved);
        Assert.Equal("wall", System.IO.File.ReadAllText(In("textures/wall.png")));
        Assert.Equal("shouting", System.IO.File.ReadAllText(In("prefabs/WALL.png")));

        Make("sounds/wall.png.abyss", "left behind");
        Assert.Contains("a sidecar called wall.png.abyss", AssetFiles.Move(Root, "textures/wall.png", "sounds", out _), StringComparison.Ordinal);
        Assert.True(System.IO.File.Exists(In("textures/wall.png")));

        Assert.Contains("inside itself", AssetFiles.Move(Root, "textures", "textures/inner", out _), StringComparison.Ordinal);
        Assert.Contains("inside itself", AssetFiles.Move(Root, "textures", "textures", out _), StringComparison.Ordinal);
        Assert.True(System.IO.File.Exists(In("textures/inner/tile.png")));

        Assert.Equal("it is not there", AssetFiles.Move(Root, "nowhere.png", "sounds", out _));
        Assert.Equal("nowhere is not there", AssetFiles.Move(Root, "textures/wall.png", "nowhere", out _));
    }

    /// <summary>A file whose sidecar cannot follow is put back where it was, with it.</summary>
    /// <remarks>
    /// A sidecar some other program has open cannot be moved on Windows, which is where this can
    /// be arranged; elsewhere an open file moves, and there is nothing to test.
    /// </remarks>
    [Fact]
    public void AFileWhoseSidecarCannotFollowIsPutBack()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        AssetDatabase.Open(Root);

        string? why;
        using (new FileStream(In("textures/wall.png") + AssetDatabase.Sidecar, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            why = AssetFiles.Move(Root, "textures/wall.png", "sounds", out _);
        }

        Assert.NotNull(why);
        Assert.Equal("wall", System.IO.File.ReadAllText(In("textures/wall.png")));
        Assert.True(System.IO.File.Exists(In("textures/wall.png") + AssetDatabase.Sidecar));
        Assert.False(System.IO.File.Exists(In("sounds/wall.png")));
    }

    /// <summary>
    /// A rename takes the sidecar along, and a rename of the case alone is a rename too, of a file
    /// and of a folder, on a disk that calls the two names one.
    /// </summary>
    [Fact]
    public void ARenameTakesTheSidecarAndCaseAloneIsARename()
    {
        AssetDatabase.Open(Root);
        string sidecar = Sidecar("textures/wall.png");

        Assert.Null(AssetFiles.Rename(Root, "textures/wall.png", "brick.png", out string renamed));
        Assert.Equal("textures/brick.png", renamed);
        Assert.Equal(sidecar, Sidecar("textures/brick.png"));

        Assert.Null(AssetFiles.Rename(Root, "textures/brick.png", "Brick.png", out renamed));
        Assert.Equal("textures/Brick.png", renamed);
        Assert.Equal(["Brick.png", "Brick.png.abyss"], Names("textures"));
        Assert.Equal(sidecar, Sidecar("textures/Brick.png"));

        Assert.Null(AssetFiles.Rename(Root, "textures", "Textures", out renamed));
        Assert.Equal("Textures", renamed);
        Assert.Contains("Textures", Directory.EnumerateDirectories(Root).Select(Path.GetFileName));

        Assert.Contains("already in", AssetFiles.Rename(Root, "Textures", "sounds", out _), StringComparison.Ordinal);
        Assert.Contains("cannot have : in it", AssetFiles.Rename(Root, "Textures", "a:b", out _), StringComparison.Ordinal);

        string[] Names(string folder) =>
            [.. Directory.EnumerateFiles(In(folder)).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];
    }

    /// <summary>Windows' rules for a name, on every platform, and the engine's own: not a sidecar's.</summary>
    [Theory]
    [InlineData("", "empty")]
    [InlineData(".", "a folder of its own")]
    [InlineData("..", "a folder of its own")]
    [InlineData("a<b.png", "<")]
    [InlineData("a>b.png", ">")]
    [InlineData("a:b.png", ":")]
    [InlineData("a\"b.png", "\"")]
    [InlineData("a/b.png", "/")]
    [InlineData("a\\b.png", "\\")]
    [InlineData("a|b.png", "|")]
    [InlineData("a?.png", "?")]
    [InlineData("a*.png", "*")]
    [InlineData("tab\there.png", "control character")]
    [InlineData("rock.", "end in a space or a dot")]
    [InlineData("rock ", "end in a space or a dot")]
    [InlineData("con", "CON for a device")]
    [InlineData("Nul.tar.gz", "NUL for a device")]
    [InlineData("LPT¹.txt", "for a device")]
    [InlineData("COM9", "COM9 for a device")]
    [InlineData("wall.png.ABYSS", "a sidecar's")]
    public void ANameThatWillNotDoSaysWhy(string name, string why) =>
        Assert.Contains(why, AssetFiles.Unfit(name), StringComparison.Ordinal);

    /// <summary>Names that will do, including ones that only look close to one that will not.</summary>
    [Theory]
    [InlineData("rock.png")]
    [InlineData(".hidden")]
    [InlineData("Конь.png")]
    [InlineData("CONSOLE.png")]
    [InlineData("COM10")]
    [InlineData("a b.png")]
    [InlineData("pylon.prefab")]
    public void ANameThatWillDoSaysNothing(string name) => Assert.Null(AssetFiles.Unfit(name));

    /// <summary>A folder is made as New Folder, and numbered when that is taken.</summary>
    [Fact]
    public void ANewFolderIsNumbered()
    {
        Assert.Null(AssetFiles.MakeFolder(Root, "textures", out string made));
        Assert.Equal("textures/New Folder", made);
        Assert.Null(AssetFiles.MakeFolder(Root, "textures", out made));
        Assert.Equal("textures/New Folder 1", made);
        Assert.True(Directory.Exists(In("textures/New Folder 1")));
    }

    /// <summary>
    /// A file goes to the trash and then its sidecar; a folder goes whole, in one. A trash that
    /// will not take the file leaves it with its sidecar; one that will not take the sidecar says so.
    /// </summary>
    [Fact]
    public void ADeleteTrashesTheFileThenItsSidecar()
    {
        AssetDatabase.Open(Root);

        Assert.Null(AssetFiles.Delete(Root, "textures/wall.png", Trash));
        Assert.Equal([In("textures/wall.png"), In("textures/wall.png") + AssetDatabase.Sidecar], _trashed);
        Assert.False(System.IO.File.Exists(In("textures/wall.png") + AssetDatabase.Sidecar));

        _trashed.Clear();
        Assert.Null(AssetFiles.Delete(Root, "textures", Trash));
        Assert.Equal([In("textures")], _trashed);

        Assert.Equal("it is not there", AssetFiles.Delete(Root, "textures", Trash));

        Assert.Equal("in use", AssetFiles.Delete(Root, "prefabs/pylon.prefab", _ => throw new IOException("in use")));
        Assert.True(System.IO.File.Exists(In("prefabs/pylon.prefab")));
        Assert.True(System.IO.File.Exists(In("prefabs/pylon.prefab") + AssetDatabase.Sidecar));

        string? why = AssetFiles.Delete(Root, "prefabs/pylon.prefab", path =>
        {
            if (path.EndsWith(AssetDatabase.Sidecar, StringComparison.Ordinal))
            {
                throw new UnauthorizedAccessException("read only");
            }

            Trash(path);
        });

        Assert.Equal("it went, and its sidecar did not: read only", why);
    }

    // ---- Where it goes afterwards ----

    /// <summary>
    /// What a change does to a path: moved with what it is in, the same if it is somewhere else,
    /// gone if it was deleted, and untouched by a change that was not made.
    /// </summary>
    [Fact]
    public void AChangeSaysWhereAPathIsNow()
    {
        var moved = new FileChange(FileChangeKind.Moved, "textures", "sounds/textures", string.Empty, true);
        Assert.Equal("sounds/textures", moved.Follow("textures"));
        Assert.Equal("sounds/textures/inner/tile.png", moved.Follow("TEXTURES/inner/tile.png"));
        Assert.Equal("textures2/wall.png", moved.Follow("textures2/wall.png"));
        Assert.Equal("prefabs/pylon.prefab", moved.Follow("prefabs/pylon.prefab"));
        Assert.Equal(string.Empty, moved.Follow(string.Empty));

        var deleted = new FileChange(FileChangeKind.Deleted, "textures", string.Empty, string.Empty, true);
        Assert.Null(deleted.Follow("textures/wall.png"));
        Assert.Equal("sounds", deleted.Follow("sounds"));

        Assert.Equal("textures/wall.png", (moved with { Done = false }).Follow("textures/wall.png"));
        Assert.Equal("textures/wall.png", (deleted with { Done = false }).Follow("textures/wall.png"));
        Assert.Equal("textures/wall.png", new FileChange(FileChangeKind.Made, "textures", "textures/New Folder", string.Empty, true).Follow("textures/wall.png"));
    }

    // ---- In the browser ----

    /// <summary>
    /// What can be put where: anywhere it is not already, and a folder anywhere but inside
    /// itself; the top folder nowhere, and nothing without a project.
    /// </summary>
    [Fact]
    public void WhatCanGoWhere()
    {
        ProjectViewModel project = Scanned();
        FolderViewModel textures = project.FolderAt("assets/textures")!;
        FolderViewModel inner = project.FolderAt("assets/textures/inner")!;
        FolderViewModel sounds = project.FolderAt("assets/sounds")!;
        AssetEntryViewModel wall = Row(project, "assets/textures/wall.png");

        Assert.True(project.CanMove(wall, sounds));
        Assert.True(project.CanMove(wall, project.Tops[0]));
        Assert.False(project.CanMove(wall, textures));
        Assert.True(project.CanMove(textures, sounds));
        Assert.True(project.CanMove(inner, project.Tops[0]));
        Assert.False(project.CanMove(textures, textures));
        Assert.False(project.CanMove(textures, inner));
        Assert.False(project.CanMove(inner, textures));
        Assert.False(project.CanMove(project.Tops[0], sounds));

        Assert.False(new ProjectViewModel().CanMove(wall, sounds));
        Assert.Null(project.Move(wall, textures));
    }

    /// <summary>
    /// A file moved stays picked, where it now is, with its identity; the change is said once, and
    /// the inspector is told about the file where it is.
    /// </summary>
    [Fact]
    public void AMovedFileStaysPickedWhereItWent()
    {
        ProjectViewModel project = Scanned();
        project.Picked = Row(project, "assets/textures/wall.png");

        List<FileChange> changes = [];
        List<string?> inspected = [];
        project.Changed += changes.Add;
        project.Inspecting += import => inspected.Add(import?.Path);

        FileChange? change = project.Move(project.Picked!, project.FolderAt("assets/sounds")!);

        Assert.NotNull(change);
        Assert.Equal([change], changes);
        Assert.True(change.Done);
        Assert.Equal("moved wall.png into assets/sounds", change.Said);
        Assert.Equal(("assets/textures/wall.png", "assets/sounds/wall.png"), (change.From, change.To));

        Assert.Equal("assets/sounds/wall.png", project.Picked!.Path);
        Assert.Same(Row(project, "assets/sounds/wall.png"), project.Selected);
        Assert.Equal("sounds/wall.png", inspected[^1]);
        Assert.True(project.Import!.Identity.Length > 0);
    }

    /// <summary>
    /// The open folder moved goes on being the open folder, where it now is, and a folder open in
    /// the tree inside it stays open.
    /// </summary>
    [Fact]
    public void TheOpenFolderMovedIsStillOpen()
    {
        ProjectViewModel project = Scanned();
        project.FolderAt("assets/textures")!.IsExpanded = true;
        project.OpenFolder(project.FolderAt("assets/textures/inner")!);
        project.FolderAt("assets/textures/inner")!.IsExpanded = true;

        project.Move(project.FolderAt("assets/textures")!, project.FolderAt("assets/sounds")!);

        Assert.Equal("assets/sounds/textures/inner", project.Open.Path);
        Assert.True(project.FolderAt("assets/sounds/textures")!.IsExpanded);
        Assert.True(project.FolderAt("assets/sounds/textures/inner")!.IsExpanded);
        Assert.True(project.FolderAt("assets/sounds")!.IsExpanded);
        Assert.Equal(["tile.png"], project.Contents.Select(item => item.Name));
        Assert.Equal("assets/sounds/textures", project.Picked!.Path);
    }

    /// <summary>
    /// A refused move changes nothing and says why; the pick stays.
    /// </summary>
    [Fact]
    public void ARefusedMoveSaysWhy()
    {
        ProjectViewModel project = Scanned();
        Make("sounds/wall.png", "another");
        project.Rescan();
        project.Picked = Row(project, "assets/textures/wall.png");

        FileChange change = project.Move(project.Picked!, project.FolderAt("assets/sounds")!)!;

        Assert.False(change.Done);
        Assert.Equal("wall.png was not moved into assets/sounds: wall.png is already in assets/sounds", change.Said);
        Assert.Equal(string.Empty, change.To);
        Assert.Same(Row(project, "assets/textures/wall.png"), project.Picked);
    }

    /// <summary>
    /// F2 starts a name as the name is, whole; Enter gives it without the spaces around it, and it
    /// stays picked. Escape, or the same name, is nothing.
    /// </summary>
    [Fact]
    public void ARenameStartsAsTheNameIsAndEndsWithTheNewOne()
    {
        ProjectViewModel project = Scanned();
        List<FileChange> changes = [];
        project.Changed += changes.Add;
        project.Picked = Row(project, "assets/textures/wall.png");

        Assert.True(project.BeginRename());
        Assert.Same(project.Picked, project.Renaming);
        Assert.Equal("wall", project.RenameText);

        project.RenameText = "stone.png";
        Assert.Null(project.EndRename(false));
        Assert.Null(project.Renaming);
        Assert.True(System.IO.File.Exists(In("textures/wall.png")));

        project.BeginRename();
        Assert.Null(project.EndRename(true));

        project.BeginRename();
        project.RenameText = "  brick.png ";
        FileChange change = project.EndRename(true)!;

        Assert.True(change.Done);
        Assert.Equal("renamed wall.png to brick.png", change.Said);
        Assert.Equal([change], changes);
        Assert.Null(project.Renaming);
        Assert.Equal("assets/textures/brick.png", project.Picked!.Path);
        Assert.True(System.IO.File.Exists(In("textures/brick.png") + AssetDatabase.Sidecar));
    }

    /// <summary>
    /// A file is shown without its extension, and renamed so: what is typed keeps the file's
    /// extension, typed too or not, in any case; a folder, and a name that is all extension, are
    /// shown whole; nothing typed is no name, not an extension alone.
    /// </summary>
    [Fact]
    public void AFileIsShownAndRenamedWithoutItsExtension()
    {
        ProjectViewModel project = Scanned();
        AssetEntryViewModel wall = Row(project, "assets/textures/wall.png");
        Assert.Equal(("wall", ".png"), (wall.Shown, wall.Extension));
        FolderViewModel textures = project.FolderAt("assets/textures")!;
        Assert.Equal(("textures", string.Empty), (textures.Shown, textures.Extension));
        var hidden = new AssetEntryViewModel("assets/.gitignore", ".gitignore");
        Assert.Equal((".gitignore", string.Empty), (hidden.Shown, hidden.Extension));
        var dotted = new AssetEntryViewModel("assets/my.model.v2.fbx", "my.model.v2.fbx");
        Assert.Equal(("my.model.v2", ".fbx"), (dotted.Shown, dotted.Extension));

        project.BeginRename(wall);
        Assert.Equal("wall", project.RenameText);
        project.RenameText = "stone";
        Assert.Equal("renamed wall.png to stone.png", project.EndRename(true)!.Said);
        Assert.True(System.IO.File.Exists(In("textures/stone.png")));

        project.BeginRename(Row(project, "assets/textures/stone.png"));
        project.RenameText = "rock.PNG";
        Assert.True(project.EndRename(true)!.Done);
        Assert.True(System.IO.File.Exists(In("textures/rock.PNG")));

        project.BeginRename(Row(project, "assets/textures/rock.PNG"));
        project.RenameText = "   ";
        Assert.False(project.EndRename(true)!.Done);
        Assert.False(System.IO.File.Exists(In("textures/.PNG")));
    }

    /// <summary>A name that will not do is said, and the file keeps the one it had.</summary>
    [Fact]
    public void ANameThatWillNotDoLeavesTheFileAlone()
    {
        ProjectViewModel project = Scanned();
        project.BeginRename(Row(project, "assets/textures/wall.png"));
        project.RenameText = "wall?.png";

        FileChange change = project.EndRename(true)!;

        Assert.False(change.Done);
        Assert.StartsWith("wall.png was not renamed to wall?.png: a name cannot have ? in it", change.Said, StringComparison.Ordinal);
        Assert.True(System.IO.File.Exists(In("textures/wall.png")));
    }

    /// <summary>
    /// A name given because something else was clicked leaves what was clicked picked, as a
    /// platform's file manager does.
    /// </summary>
    [Fact]
    public void ANameGivenByClickingElsewhereLeavesTheClickPicked()
    {
        ProjectViewModel project = Scanned();
        project.Picked = Row(project, "assets/textures/wall.png");
        project.BeginRename();
        project.RenameText = "brick.png";

        AssetEntryViewModel pylon = Row(project, "assets/prefabs/pylon.prefab");
        project.Picked = pylon;
        project.EndRename(true);

        Assert.True(System.IO.File.Exists(In("textures/brick.png")));
        Assert.Same(pylon, project.Picked);
    }

    /// <summary>
    /// A top-level folder is the project's, which is not renamed or deleted from inside it; with
    /// nothing picked there is nothing to rename or delete.
    /// </summary>
    [Fact]
    public void TheTopFolderIsNeitherRenamedNorDeleted()
    {
        ProjectViewModel project = Scanned();

        Assert.False(project.BeginRename(project.Tops[0]));
        Assert.False(project.AskDelete(project.Tops[0]));
        Assert.False(project.BeginRename());
        Assert.False(project.AskDelete());
        Assert.Null(project.Renaming);
        Assert.Empty(project.Deleting);
    }

    /// <summary>
    /// A new folder is made in the open folder, ending a search, and is picked with its name being
    /// typed.
    /// </summary>
    [Fact]
    public void ANewFolderIsPickedWithItsNameBeingTyped()
    {
        ProjectViewModel project = Scanned();
        project.OpenFolder(project.FolderAt("assets/textures")!);
        project.Search = "wall";

        FileChange change = project.Making.NewFolder()!;

        Assert.True(change.Done);
        Assert.Equal("made the folder assets/textures/New Folder", change.Said);
        Assert.Equal(string.Empty, project.Search);
        Assert.Equal("assets/textures/New Folder", project.Picked!.Path);
        Assert.Same(project.Picked, project.Renaming);
        Assert.Equal("New Folder", project.RenameText);
        Assert.Contains(project.Picked, project.Contents);

        project.RenameText = "Bricks";
        project.EndRename(true);
        Assert.True(Directory.Exists(In("textures/Bricks")));
        Assert.Equal("assets/textures/Bricks", project.Picked!.Path);

        Assert.Null(new ProjectViewModel().Making.NewFolder());
    }

    /// <summary>
    /// Delete asks first, naming what goes and where; no is nothing, yes puts it and its sidecar in
    /// the trash and lets go of it.
    /// </summary>
    [Fact]
    public void ADeleteAsksFirst()
    {
        ProjectViewModel project = Scanned();
        List<FileChange> changes = [];
        project.Changed += changes.Add;
        project.Picked = Row(project, "assets/textures/wall.png");

        Assert.True(project.AskDelete());
        Assert.Equal("Delete wall?", project.DeleteQuestion);
        Assert.Equal("It goes to the Bin with its sidecar, where both can be put back from.", project.DeleteDetail);

        Assert.Empty(project.EndDelete(false));
        Assert.Empty(project.Deleting);
        Assert.True(System.IO.File.Exists(In("textures/wall.png")));
        Assert.Empty(_trashed);

        project.AskDelete();
        FileChange change = Assert.Single(project.EndDelete(true));

        Assert.True(change.Done);
        Assert.Equal("put wall.png in the Bin", change.Said);
        Assert.Equal([change], changes);
        Assert.Equal(2, _trashed.Count);
        Assert.Null(project.Picked);
        Assert.DoesNotContain(project.Entries, entry => entry.Path == "assets/textures/wall.png");
    }

    /// <summary>A folder's question says what is in it, however deep.</summary>
    [Fact]
    public void AFoldersQuestionSaysWhatIsInIt()
    {
        Make("textures/inner/deeper/rock.png", "rock");
        ProjectViewModel project = Scanned();

        project.AskDelete(project.FolderAt("assets/textures"));
        Assert.Equal("Delete the folder textures?", project.DeleteQuestion);
        Assert.Equal("It holds 3 files and 2 folders. It goes to the Bin, where it can be put back from.", project.DeleteDetail);

        project.AskDelete(project.FolderAt("assets/textures/inner/deeper"));
        Assert.StartsWith("It holds 1 file.", project.DeleteDetail, StringComparison.Ordinal);

        project.AskDelete(project.FolderAt("assets/sounds"));
        Assert.StartsWith("It is empty.", project.DeleteDetail, StringComparison.Ordinal);

        project.EndDelete(true);
        Assert.Null(project.FolderAt("assets/sounds"));
        Assert.Equal([In("sounds")], _trashed);
    }

    /// <summary>With no trash to put it in, nothing is deleted.</summary>
    [Fact]
    public void WithNoTrashNothingIsDeleted()
    {
        var project = new ProjectViewModel();
        project.Scan(Root, AssetDatabase.Open(Root));
        project.AskDelete(project.FolderAt("assets/sounds"));

        FileChange change = Assert.Single(project.EndDelete(true));

        Assert.False(change.Done);
        Assert.Equal("sounds was not deleted: there is no trash to put it in here", change.Said);
        Assert.True(Directory.Exists(In("sounds")));
    }

    /// <summary>
    /// Asking to rename lets go of a question about deleting, and the other way round: one at a
    /// time.
    /// </summary>
    [Fact]
    public void OneQuestionAtATime()
    {
        ProjectViewModel project = Scanned();
        AssetEntryViewModel wall = Row(project, "assets/textures/wall.png");

        project.AskDelete(wall);
        project.BeginRename(wall);
        Assert.Empty(project.Deleting);
        Assert.Same(wall, project.Renaming);

        project.AskDelete(wall);
        Assert.Null(project.Renaming);
        Assert.Same(wall, Assert.Single(project.Deleting));
    }

    /// <summary>
    /// Read again while a folder's name is typed, the name goes on being typed for the folder as it
    /// now is; the question goes on too; and a file deleted from elsewhere while it is being named
    /// is let go of.
    /// </summary>
    [Fact]
    public void ReadAgainWhileANameIsTypedTheNameGoesOn()
    {
        ProjectViewModel project = Scanned();
        project.BeginRename(project.FolderAt("assets/sounds"));
        project.RenameText = "music";

        Make("prefabs/lamp.prefab", "{}");
        Assert.True(project.Rescan());

        Assert.Same(project.FolderAt("assets/sounds"), project.Renaming);
        Assert.Equal("music", project.RenameText);

        project.EndRename(false);
        project.AskDelete(project.FolderAt("assets/textures"));
        Make("prefabs/pole.prefab", "{}");
        project.Rescan();
        Assert.Same(project.FolderAt("assets/textures"), Assert.Single(project.Deleting));
        project.EndDelete(false);

        project.BeginRename(Row(project, "assets/textures/wall.png"));
        System.IO.File.Delete(In("textures/wall.png"));
        project.Rescan();
        Assert.Null(project.Renaming);
    }
}
