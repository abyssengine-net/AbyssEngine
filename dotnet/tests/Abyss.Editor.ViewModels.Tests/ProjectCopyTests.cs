using System.Text;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Files and folders duplicated, copied, cut and pasted in the project browser: each copy another
/// asset, with an identity of its own, and a script's copy a component of its own name.
/// </summary>
/// <remarks>
/// Against a game each test makes, its assets and its scripts, with a trash of its own that moves
/// what is deleted into a bin beside the game.
/// </remarks>
public sealed class ProjectCopyTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-copy-{Guid.NewGuid():N}");

    public ProjectCopyTests()
    {
        Make("assets/textures/wall.png", "wall");
        Make("assets/textures/inner/tile.png", "tile");
        Make("assets/prefabs/pylon.prefab", "{}");
        Make("scripts/Wobble.cs", "struct Wobble { }");
        Make("scripts/components/Spin.cs", "struct Spin { }");
        Directory.CreateDirectory(Path.Combine(_game, "bin"));
    }

    private string Assets => Path.Combine(_game, "assets");

    /// <summary>A script's copy as the editor makes one, here by the name alone: every <c>was</c> in it made <c>now</c>.</summary>
    private static ScriptTemplate Renaming => new("scripts", (_, name) => $"struct {name} {{ }}")
    {
        Copy = (text, was, now) => new ScriptCopy(text.Replace(was, now, StringComparison.Ordinal), null),
    };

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

    private void Trash(string path) => File.Move(path, Path.Combine(_game, "bin", $"{Guid.NewGuid():N}-{Path.GetFileName(path)}"));

    private (ProjectViewModel Project, AssetDatabase Database) Scanned(ScriptTemplate? scripts = null)
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        var project = new ProjectViewModel { PutInTrash = Trash, TrashName = "Bin", Scripts = scripts };
        project.Scan(Assets, database, ["scripts"]);
        return (project, database);
    }

    private static AssetEntryViewModel Row(ProjectViewModel project, string path) =>
        project.Entries.Single(entry => entry.Path == path);

    private static FolderViewModel Folder(ProjectViewModel project, string path) => Assert.IsType<FolderViewModel>(project.FolderAt(path));

    /// <summary>What was done, which there has to be.</summary>
    private static FileChange Made(FileChange? change)
    {
        Assert.NotNull(change);
        return change;
    }

    // ---- Duplicated ----

    /// <summary>
    /// A file duplicated is copied beside itself with a number after its name, picked, and said:
    /// another asset, with how the original says it is read and an identity of its own.
    /// </summary>
    [Fact]
    public void AFileIsDuplicatedBesideItselfAsAnotherAsset()
    {
        (ProjectViewModel project, AssetDatabase database) = Scanned();
        var nearest = new ImportSettings(ImportAxes.AsFile, ImportColor.AsFormat, ImportFilter.Point, ImportWrap.Default);
        Assert.True(database.Set("textures/wall.png", nearest));
        List<FileChange> changes = [];
        project.Changed += changes.Add;

        project.Picked = Row(project, "assets/textures/wall.png");
        FileChange change = Assert.Single(project.Duplicate());

        Assert.Same(change, Assert.Single(changes));
        Assert.Equal(
            (FileChangeKind.Copied, "assets/textures/wall.png", "assets/textures/wall 1.png", "duplicated wall.png as wall 1.png", true),
            (change.Kind, change.From, change.To, change.Said, change.Done));
        Assert.Empty(change.Notes);
        Assert.Equal("wall", File.ReadAllText(In("assets/textures/wall 1.png")));
        Assert.Equal("assets/textures/wall 1.png", project.Picked?.Path);

        Assert.Empty(database.Notes);
        AssetGuid copy = database.IdOf("textures/wall 1.png");
        Assert.True(copy.Known);
        Assert.NotEqual(database.IdOf("textures/wall.png"), copy);
        Assert.Equal(nearest, database.SettingsOf("textures/wall 1.png"));
        Assert.Equal(nearest, database.SettingsOf("textures/wall.png"));
    }

    /// <summary>
    /// A copy is numbered on from the number its name has: the original's copies are 1 and 2, and a
    /// copy of the first is 3. A name's number goes before the whole of its extension.
    /// </summary>
    [Fact]
    public void ACopyCountsOnFromTheNumberItsNameHas()
    {
        (ProjectViewModel project, _) = Scanned();

        Assert.Equal("assets/textures/wall 1.png", project.Duplicate(Row(project, "assets/textures/wall.png"))?.To);
        Assert.Equal("assets/textures/wall 2.png", project.Duplicate(Row(project, "assets/textures/wall.png"))?.To);
        Assert.Equal("assets/textures/wall 3.png", project.Duplicate(Row(project, "assets/textures/wall 1.png"))?.To);
        Assert.Equal("assets/prefabs/pylon 1.prefab", project.Duplicate(Row(project, "assets/prefabs/pylon.prefab"))?.To);

        string textures = In("assets/textures");
        Assert.Equal(Path.Combine(textures, "wall 4.png"), AssetCopy.Unique(textures, "wall 2.png"));
        Assert.Equal(Path.Combine(textures, "wall 7.png"), AssetCopy.Unique(textures, "wall 7.png"));
        Make("assets/textures/wall1.png", "no space");
        Assert.Equal(Path.Combine(textures, "wall1 1.png"), AssetCopy.Unique(textures, "wall1.png"));
        Make("assets/textures/2024.png", "all number");
        Assert.Equal(Path.Combine(textures, "2024 1.png"), AssetCopy.Unique(textures, "2024.png"));
        Make("assets/textures/brick 5.png", "fifth");
        Assert.Equal(Path.Combine(textures, "brick 6.png"), AssetCopy.Unique(textures, "brick 5.png"));
    }

    /// <summary>
    /// A folder duplicated is copied whole beside itself, and each file in it is another asset, with
    /// a sidecar of its own; the original's sidecars are as they were.
    /// </summary>
    [Fact]
    public void AFolderIsDuplicatedWhole()
    {
        (ProjectViewModel project, AssetDatabase database) = Scanned();
        AssetGuid tile = database.IdOf("textures/inner/tile.png");
        int count = database.Count;

        FileChange change = Made(project.Duplicate(Folder(project, "assets/textures")));

        Assert.Equal(("assets/textures 1", "duplicated textures as textures 1"), (change.To, change.Said));
        Assert.Equal("assets/textures 1", project.Picked?.Path);
        Assert.Equal("tile", File.ReadAllText(In("assets/textures 1/inner/tile.png")));
        Assert.Equal("wall", File.ReadAllText(In("assets/textures 1/wall.png")));

        Assert.Empty(database.Notes);
        Assert.Equal(count + 2, database.Count);
        Assert.Equal(4, Directory.GetFiles(In("assets/textures 1"), "*", SearchOption.AllDirectories).Length);
        Assert.Equal(tile, database.IdOf("textures/inner/tile.png"));
        Assert.True(database.IdOf("textures 1/inner/tile.png").Known);
        Assert.NotEqual(tile, database.IdOf("textures 1/inner/tile.png"));
    }

    // ---- Copied and pasted ----

    /// <summary>
    /// What is copied is pasted into the open folder, as it is when it is pasted, and picked there;
    /// under its own name where that is free, and with a number where it is not. It stays copied.
    /// </summary>
    [Fact]
    public void ACopyIsPastedIntoTheOpenFolderAsOftenAsItIsPasted()
    {
        (ProjectViewModel project, AssetDatabase database) = Scanned();

        project.Picked = Row(project, "assets/textures/wall.png");
        Assert.True(project.Copy());
        Assert.Equal(["assets/textures/wall.png"], project.Held);
        Assert.False(project.HeldIsCut);
        Assert.False(project.IsCut(Row(project, "assets/textures/wall.png")));

        File.WriteAllText(In("assets/textures/wall.png"), "painted");
        project.OpenFolder(Folder(project, "assets/prefabs"));
        Assert.Null(project.WhyNotPasted());

        FileChange first = Assert.Single(project.Paste());
        Assert.Equal(
            (FileChangeKind.Copied, "assets/textures/wall.png", "assets/prefabs/wall.png", "pasted a copy of wall.png into assets/prefabs", true),
            (first.Kind, first.From, first.To, first.Said, first.Done));
        Assert.Equal("painted", File.ReadAllText(In("assets/prefabs/wall.png")));

        FileChange second = Assert.Single(project.Paste());
        Assert.Equal(("assets/prefabs/wall 1.png", "pasted a copy of wall.png into assets/prefabs as wall 1.png"), (second.To, second.Said));
        Assert.Equal("assets/prefabs/wall 1.png", project.Picked?.Path);
        Assert.Equal(["assets/textures/wall.png"], project.Held);
        Assert.True(File.Exists(In("assets/textures/wall.png")));

        Assert.Empty(database.Notes);
        Assert.Equal(3, new[] { "textures/wall.png", "prefabs/wall.png", "prefabs/wall 1.png" }.Select(database.IdOf).Distinct().Count());
    }

    /// <summary>
    /// A paste ends a search, so what is pasted is where it can be seen: in the open folder, whatever
    /// the search found.
    /// </summary>
    [Fact]
    public void APasteEndsASearch()
    {
        (ProjectViewModel project, _) = Scanned();
        project.Copy(Row(project, "assets/textures/wall.png"));
        project.OpenFolder(Folder(project, "assets/prefabs"));
        project.Search = "tile";

        Assert.Single(project.Paste());

        Assert.False(project.Searching);
        Assert.Contains(project.Contents, item => item.Path == "assets/prefabs/wall.png");
    }

    // ---- Cut and pasted ----

    /// <summary>
    /// What is cut is drawn faintly and stays where it is until a paste moves it into the open folder,
    /// with its sidecar, as the same asset; it is pasted once.
    /// </summary>
    [Fact]
    public void WhatWasCutIsMovedByOnePaste()
    {
        (ProjectViewModel project, AssetDatabase database) = Scanned();
        AssetGuid id = database.IdOf("textures/wall.png");
        AssetEntryViewModel wall = Row(project, "assets/textures/wall.png");

        project.Picked = wall;
        Assert.True(project.Cut());
        Assert.True(project.HeldIsCut);
        Assert.True(project.IsCut(wall));
        Assert.False(project.IsCut(Row(project, "assets/textures/inner/tile.png")));
        Assert.False(project.IsCut(Folder(project, "assets/textures")));
        Assert.True(File.Exists(In("assets/textures/wall.png")));

        project.OpenFolder(Folder(project, "assets/prefabs"));
        FileChange change = Assert.Single(project.Paste());

        Assert.Equal(
            (FileChangeKind.Moved, "assets/textures/wall.png", "assets/prefabs/wall.png", "moved wall.png into assets/prefabs", true),
            (change.Kind, change.From, change.To, change.Said, change.Done));
        Assert.False(File.Exists(In("assets/textures/wall.png")));
        Assert.Equal(id, database.IdOf("prefabs/wall.png"));
        Assert.Equal("assets/prefabs/wall.png", project.Picked?.Path);

        Assert.Empty(project.Held);
        Assert.False(project.IsCut(Row(project, "assets/prefabs/wall.png")));
        Assert.Equal("Nothing is copied or cut", project.WhyNotPasted());
        Assert.Empty(project.Paste());
    }

    /// <summary>
    /// What was cut is given a number where its name is taken in the folder it is pasted into, as a
    /// copy is, rather than refused as a drag onto the folder is; what was there is left.
    /// </summary>
    [Fact]
    public void WhatWasCutIsNumberedWhereItsNameIsTaken()
    {
        Make("assets/prefabs/WALL.png", "another");
        (ProjectViewModel project, _) = Scanned();

        project.Cut(Row(project, "assets/textures/wall.png"));
        project.OpenFolder(Folder(project, "assets/prefabs"));
        FileChange change = Assert.Single(project.Paste());

        Assert.Equal(("assets/prefabs/wall 1.png", "moved wall.png into assets/prefabs as wall 1.png"), (change.To, change.Said));
        Assert.Equal("wall", File.ReadAllText(In("assets/prefabs/wall 1.png")));
        Assert.Equal("another", File.ReadAllText(In("assets/prefabs/WALL.png")));

        // Numbered only where it would go somewhere else: put where it is, it keeps its name.
        Assert.Null(AssetFiles.Move(_game, "assets/prefabs/WALL.png", "assets/prefabs", out string stayed, numbered: true));
        Assert.Equal("assets/prefabs/WALL.png", stayed);
    }

    // ---- What is not ----

    /// <summary>
    /// What cannot be duplicated, copied, cut or pasted says why: nothing picked, a top-level folder,
    /// nothing held, what was cut pasted where it is, a folder into itself, one top-level folder into
    /// another, what has gone, and no project at all. None of them changes anything.
    /// </summary>
    [Fact]
    public void WhatCannotBeDoneSaysWhy()
    {
        (ProjectViewModel project, _) = Scanned();
        List<FileChange> changes = [];
        project.Changed += changes.Add;
        FolderViewModel assets = project.Tops[0];
        FolderViewModel textures = Folder(project, "assets/textures");

        Assert.Equal("Nothing is picked", project.WhyNotDuplicated());
        Assert.Equal("Nothing is picked", project.WhyNotCopied());
        Assert.Equal("Nothing is picked", project.WhyNotCut());
        Assert.Empty(project.Duplicate());
        Assert.False(project.Copy());
        Assert.Equal("Nothing is copied or cut", project.WhyNotPasted());

        Assert.Equal("assets is a top-level folder of the project, which is not duplicated here", project.WhyNotDuplicated(assets));
        Assert.Equal("assets is a top-level folder of the project, which is not copied here", project.WhyNotCopied(assets));
        Assert.Equal("assets is a top-level folder of the project, which is not cut here", project.WhyNotCut(assets));
        Assert.Null(project.Duplicate(assets));
        Assert.False(project.Cut(assets));
        Assert.Empty(project.Held);

        project.Cut(Row(project, "assets/textures/wall.png"));
        project.OpenFolder(textures);
        Assert.Equal("wall.png is in assets/textures already", project.WhyNotPasted());

        project.Cut(textures);
        Assert.Equal("textures is in assets already", project.WhyNotPasted(assets));
        Assert.Equal("textures would be inside itself", project.WhyNotPasted(textures));
        Assert.Equal("textures would be inside itself", project.WhyNotPasted(Folder(project, "assets/textures/inner")));
        project.Copy(textures);
        Assert.Equal("textures would be copied into itself, so its copy would never end", project.WhyNotPasted(Folder(project, "assets/textures/inner")));
        Assert.Null(project.WhyNotPasted(assets));

        Assert.Equal("textures is in assets, and nothing is put from one top-level folder into another", project.WhyNotPasted(project.Tops[1]));
        project.Copy(Row(project, "scripts/Wobble.cs"));
        Assert.Equal("Wobble.cs is in scripts, and nothing is put from one top-level folder into another", project.WhyNotPasted(assets));

        project.Copy(Row(project, "assets/prefabs/pylon.prefab"));
        File.Delete(In("assets/prefabs/pylon.prefab"));
        Assert.Equal("pylon.prefab is not there any more", project.WhyNotPasted(assets));

        project.OpenFolder(project.Tops[1]);
        Assert.Empty(project.Paste());
        Assert.Empty(changes);

        Assert.Equal(
            "textures would be copied into itself, so its copy would never end",
            AssetFiles.Copy(_game, "assets/textures", "assets/textures/inner", null, out string copied, out _));
        Assert.Equal(string.Empty, copied);
        Assert.False(Directory.Exists(In("assets/textures/inner/textures")));

        var none = new ProjectViewModel();
        Assert.Equal("There is no project folder", none.WhyNotPasted());
        Assert.Equal("There is no project folder", none.WhyNotDuplicated());
    }

    /// <summary>
    /// What is held goes where a rename or a move made here puts it, still cut, and a delete lets go
    /// of it; so do a duplicate and Escape.
    /// </summary>
    [Fact]
    public void WhatIsHeldFollowsItAndIsLetGoOf()
    {
        (ProjectViewModel project, _) = Scanned();

        project.Cut(Row(project, "assets/textures/wall.png"));
        project.BeginRename(Row(project, "assets/textures/wall.png"));
        project.RenameText = "brick.png";
        Assert.NotNull(project.EndRename(true));
        Assert.Equal(["assets/textures/brick.png"], project.Held);
        Assert.True(project.HeldIsCut);
        Assert.True(project.IsCut(Row(project, "assets/textures/brick.png")));

        Assert.NotNull(project.Move(Folder(project, "assets/textures"), Folder(project, "assets/prefabs")));
        Assert.Equal(["assets/prefabs/textures/brick.png"], project.Held);

        project.AskDelete(Row(project, "assets/prefabs/textures/brick.png"));
        Assert.Single(project.EndDelete(true));
        Assert.Empty(project.Held);

        project.Copy(Row(project, "assets/prefabs/pylon.prefab"));
        Assert.NotNull(project.Duplicate(Row(project, "assets/prefabs/pylon.prefab")));
        Assert.Empty(project.Held);

        project.Cut(Row(project, "assets/prefabs/pylon.prefab"));
        project.Forget();
        Assert.Empty(project.Held);
        Assert.False(project.IsCut(Row(project, "assets/prefabs/pylon.prefab")));

        project.Copy(Row(project, "assets/prefabs/pylon.prefab"));
        project.Forget();
        Assert.Empty(project.Held);
    }

    // ---- Scripts ----

    /// <summary>
    /// A script's copy declares a component of its own name: named without a space, counting on
    /// from the name's number, against every script of the game, and holding what the editor makes
    /// of it — here, the name renamed.
    /// </summary>
    [Fact]
    public void AScriptsCopyDeclaresAComponentOfItsOwnName()
    {
        Make("scripts/components/Wobble1.cs", "struct Wobble1 { }");
        (ProjectViewModel project, _) = Scanned(Renaming);

        FileChange change = Made(project.Duplicate(Row(project, "scripts/Wobble.cs")));
        Assert.Equal(("scripts/Wobble2.cs", "duplicated Wobble.cs as Wobble2.cs"), (change.To, change.Said));
        Assert.Equal("struct Wobble2 { }", File.ReadAllText(In("scripts/Wobble2.cs")));
        Assert.Empty(change.Notes);

        Assert.Equal("scripts/Wobble3.cs", project.Duplicate(Row(project, "scripts/Wobble2.cs"))?.To);
        Assert.Equal("struct Wobble3 { }", File.ReadAllText(In("scripts/Wobble3.cs")));

        project.Copy(Row(project, "scripts/components/Spin.cs"));
        project.OpenFolder(project.Tops[1]);
        FileChange pasted = Assert.Single(project.Paste());
        Assert.Equal(("scripts/Spin1.cs", "pasted a copy of Spin.cs into scripts as Spin1.cs"), (pasted.To, pasted.Said));
        Assert.Equal("struct Spin1 { }", File.ReadAllText(In("scripts/Spin1.cs")));
    }

    /// <summary>
    /// A script the editor does not rename in its copy is copied as it was, byte for byte, and the
    /// change says why the game will not build; one it does rename keeps its byte order mark, or goes
    /// without one, as the script had it, and says why too if there is still something in the way.
    /// Without the editor's say, a script is copied as any file is.
    /// </summary>
    [Fact]
    public void AScriptsCopyIsAsTheEditorSays()
    {
        // After a byte order mark, a byte UTF-8 has no letter for, which only a copy as it was keeps.
        byte[] broken = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes("struct Broken { } // caf"), 0xE9];
        File.WriteAllBytes(In("scripts/Broken.cs"), broken);
        File.WriteAllBytes(In("scripts/Marked.cs"), [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes("struct Marked { }")]);
        File.WriteAllBytes(In("scripts/Latin.cs"), Encoding.Latin1.GetBytes("struct Latin { } // café"));
        var refusing = new ScriptTemplate("scripts", (_, name) => name) { Copy = (text, _, _) => new ScriptCopy(text, "it declares two") };
        var besides = new ScriptTemplate("scripts", (_, name) => name)
        {
            Copy = (text, was, now) => new ScriptCopy(text.Replace(was, now, StringComparison.Ordinal), "it declares Toy too"),
        };

        (ProjectViewModel project, _) = Scanned(refusing);
        FileChange change = Made(project.Duplicate(Row(project, "scripts/Broken.cs")));
        Assert.Equal(["it declares two"], change.Notes);
        Assert.Equal(broken, File.ReadAllBytes(In("scripts/Broken1.cs")));

        (project, _) = Scanned(besides);
        change = Made(project.Duplicate(Row(project, "scripts/components/Spin.cs")));
        Assert.Equal(["it declares Toy too"], change.Notes);
        Assert.Equal("struct Spin1 { }", File.ReadAllText(In("scripts/components/Spin1.cs")));

        (project, _) = Scanned(Renaming);
        project.Duplicate(Row(project, "scripts/Marked.cs"));
        Assert.Equal([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes("struct Marked1 { }")], File.ReadAllBytes(In("scripts/Marked1.cs")));
        project.Duplicate(Row(project, "scripts/Latin.cs"));
        Assert.Equal(Encoding.Latin1.GetBytes("struct Latin1 { } // café"), File.ReadAllBytes(In("scripts/Latin1.cs")));
        project.Duplicate(Row(project, "scripts/Wobble.cs"));
        Assert.Equal(Encoding.UTF8.GetBytes("struct Wobble1 { }"), File.ReadAllBytes(In("scripts/Wobble1.cs")));

        (project, _) = Scanned();
        Assert.Equal("scripts/Wobble 1.cs", project.Duplicate(Row(project, "scripts/Wobble.cs"))?.To);
        Assert.Equal("struct Wobble { }", File.ReadAllText(In("scripts/Wobble 1.cs")));
    }

    /// <summary>
    /// Each script in a folder copied is a script's copy, as one copied alone is, and no two of them
    /// are given one name, in whichever of the copy's folders they are; anything else is copied as it
    /// is.
    /// </summary>
    [Fact]
    public void AFolderOfScriptsIsCopiedScriptByScript()
    {
        Make("scripts/components/notes.txt", "notes");
        Make("scripts/components/more/Spin1.cs", "struct Spin1 { }");
        (ProjectViewModel project, _) = Scanned(Renaming);

        FileChange change = Made(project.Duplicate(Folder(project, "scripts/components")));

        Assert.Equal("scripts/components 1", change.To);
        Assert.Equal("struct Spin2 { }", File.ReadAllText(In("scripts/components 1/more/Spin2.cs")));
        Assert.Equal("struct Spin3 { }", File.ReadAllText(In("scripts/components 1/Spin3.cs")));
        Assert.Equal("notes", File.ReadAllText(In("scripts/components 1/notes.txt")));
        Assert.Equal(3, Directory.GetFiles(In("scripts/components 1"), "*", SearchOption.AllDirectories).Length);
        Assert.Equal("struct Spin { }", File.ReadAllText(In("scripts/components/Spin.cs")));
    }
}
