using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A game's scripts in the project browser: <c>scripts</c>, a top-level folder of its own beside
/// <c>assets</c>.
/// </summary>
/// <remarks>
/// Against a game each test makes: its project file, its assets, its scripts and a build's
/// leavings, with a trash of its own that moves what is deleted into a bin beside the game.
/// </remarks>
public sealed class ProjectScriptsTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-scripts-{Guid.NewGuid():N}");
    private readonly List<string> _trashed = [];

    public ProjectScriptsTests()
    {
        Make("Game.csproj", "<Project />");
        Make("bin/Game.dll", "built");
        Make("assets/textures/wall.png", "wall");
        Make("assets/prefabs/pylon.prefab", "{}");
        Make("scripts/Program.cs", "static class Program { }");
        Make("scripts/Wobble.cs", "struct Wobble { }");
        Make("scripts/components/Spin.cs", "struct Spin { }");
        Make("scripts/logo.png", "not an asset");
        Directory.CreateDirectory(Path.Combine(_game, "trash"));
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
        _trashed.Add(path);
        File.Move(path, Path.Combine(_game, "trash", $"{_trashed.Count}-{Path.GetFileName(path)}"));
    }

    private ProjectViewModel Scanned()
    {
        var project = new ProjectViewModel { PutInTrash = Trash, TrashName = "Bin" };
        project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        return project;
    }

    private static AssetEntryViewModel Row(ProjectViewModel project, string path) =>
        project.Entries.Single(entry => entry.Path == path);

    private static string[] Names(IEnumerable<ProjectItemViewModel> items) => [.. items.Select(item => item.Name)];

    /// <summary>
    /// The scripts are a top-level folder after the assets, both open; the browser starts in the
    /// assets; and nothing of the game's own folder - its project file, its build - is shown.
    /// </summary>
    [Fact]
    public void TheScriptsAreATopLevelFolderAfterTheAssets()
    {
        ProjectViewModel project = Scanned();

        Assert.Equal(["assets", "scripts"], Names(project.Tops));
        Assert.All(project.Tops, top => Assert.True(top.IsTop && top.IsExpanded && top.Depth == 1));
        Assert.Same(project.Tops[0], project.Open);
        Assert.Equal(Path.GetFullPath(_game), project.Home);
        Assert.Equal([Path.Combine(_game, "assets"), Path.Combine(_game, "scripts")], project.TopPaths);

        FolderViewModel scripts = project.Tops[1];
        Assert.Equal("scripts", scripts.Path);
        Assert.Equal(["components"], Names(scripts.Folders));
        Assert.Equal(["logo.png", "Program.cs", "Wobble.cs"], Names(scripts.Files));
        Assert.False(project.FolderAt("scripts/components")!.IsTop);

        Assert.Equal(
            ["assets/prefabs/pylon.prefab", "assets/textures/wall.png", "scripts/components/Spin.cs", "scripts/logo.png", "scripts/Program.cs", "scripts/Wobble.cs"],
            project.Entries.Select(entry => entry.Path));
        Assert.Equal("6 files", project.Summary);
    }

    /// <summary>
    /// A script is a script, opened rather than loaded and never dimmed; a file of the scripts'
    /// folder is not an asset, and one the engine could read says it is not under assets; an asset
    /// is called by where it is under them.
    /// </summary>
    [Fact]
    public void WhatAFileIsDependsOnWhatAndWhere()
    {
        ProjectViewModel project = Scanned();
        AssetEntryViewModel wobble = Row(project, "scripts/Wobble.cs");
        AssetEntryViewModel logo = Row(project, "scripts/logo.png");
        AssetEntryViewModel wall = Row(project, "assets/textures/wall.png");

        Assert.True(wobble.IsScript);
        Assert.Equal(AssetFlavor.Script, wobble.Flavor);
        Assert.Null(wobble.AssetPath);
        Assert.False(wobble.Loadable);
        Assert.True(wobble.Usable);
        Assert.Equal("a C# script, built into the game: opens in the code editor", wobble.Report);
        Assert.Equal(wall.Emphasis, wobble.Emphasis);
        Assert.Equal("scripts", wobble.Folder);

        Assert.Null(logo.AssetPath);
        Assert.False(logo.Loadable);
        Assert.False(logo.Usable);
        Assert.Equal("not under assets, where the engine loads from", logo.Report);
        Assert.True(logo.Emphasis < wall.Emphasis);

        Assert.Equal("textures/wall.png", wall.AssetPath);
        Assert.True(wall.Loadable);
        Assert.Equal("assets/textures", wall.Folder);
    }

    /// <summary>
    /// A prefab outside the assets is not one the open scene can have built in it, nor a scene one
    /// to open: the engine reads nothing from there, so nothing is asked of either.
    /// </summary>
    [Fact]
    public void APrefabOutsideTheAssetsIsNotInstanced()
    {
        Make("scripts/level.prefab", "{}");
        Make("scripts/arena.scene", "{}");
        ProjectViewModel project = Scanned();
        List<string> asked = [];
        project.InstanceRequested += asked.Add;
        project.OpenRequested += asked.Add;
        project.SceneRequested += asked.Add;

        AssetEntryViewModel level = Row(project, "scripts/level.prefab");
        Assert.False(level.Instanceable);
        Assert.False(level.Loadable);
        Assert.False(level.HasAction);
        Assert.Equal("not under assets, where the engine loads from", level.Report);

        AssetEntryViewModel arena = Row(project, "scripts/arena.scene");
        Assert.Equal((false, "not under assets, where the engine loads from"), (arena.HasAction, arena.Report));

        project.Activate(level);
        project.Activate(arena);
        Assert.Empty(asked);
        Assert.False(project.CanAct);
        Assert.True(Row(project, "assets/prefabs/pylon.prefab").Instanceable);
    }

    /// <summary>
    /// A scene double-clicked asks to be opened, by where its file is, as File > Open opens one; a
    /// prefab asks to be opened on its own, and is instanced by its menu's Instance in Scene. Each
    /// says so.
    /// </summary>
    [Fact]
    public void ASceneOpensAndAPrefabOpensOnItsOwn()
    {
        Make("assets/scenes/arena.scene", "{}");
        ProjectViewModel project = Scanned();
        List<string> opened = [];
        List<(string Path, bool Model)> prefabs = [];
        List<string> instanced = [];
        project.SceneRequested += opened.Add;
        project.PrefabRequested += (path, model) => prefabs.Add((path, model));
        project.InstanceRequested += instanced.Add;

        AssetEntryViewModel arena = Row(project, "assets/scenes/arena.scene");
        AssetEntryViewModel pylon = Row(project, "assets/prefabs/pylon.prefab");
        Assert.Equal("a scene: opens in place of the one that is open", arena.Report);
        Assert.Equal("a prefab: opens on its own to be edited; dragged into the Hierarchy or the Scene panel, it is instanced there", pylon.Report);
        Assert.Equal((AssetFlavor.Scene, AssetFlavor.Prefab), (arena.Flavor, pylon.Flavor));

        project.Activate(arena);
        project.Activate(pylon);

        Assert.Equal([In("assets/scenes/arena.scene")], opened);
        Assert.Equal([("prefabs/pylon.prefab", false)], prefabs);
        Assert.Empty(instanced);

        project.Instance(pylon);
        project.Instance(arena);
        Assert.Equal(["prefabs/pylon.prefab"], instanced);
    }

    /// <summary>
    /// The folders beside the assets come after them in the order they are asked for, not by name;
    /// and only the assets are assets, however like theirs another's name is.
    /// </summary>
    [Fact]
    public void TheAssetsComeFirstAndAreTheOnlyAssets()
    {
        Make("art/sky.png", "sky");
        Make("assets-old/sky.png", "sky");

        var project = new ProjectViewModel();
        project.Scan(Assets, AssetDatabase.Empty, ["scripts", "assets-old", "art"]);

        Assert.Equal(["assets", "scripts", "assets-old", "art"], Names(project.Tops));
        Assert.Null(Row(project, "assets-old/sky.png").AssetPath);
        Assert.Null(Row(project, "art/sky.png").AssetPath);
        Assert.Equal("textures/wall.png", Row(project, "assets/textures/wall.png").AssetPath);
    }

    /// <summary>
    /// A script double-clicked, or opened with the button, asks for its whole path to be opened,
    /// and for nothing to be instanced; what the inspector is given is the script, and nothing for a
    /// file of the scripts that is not one.
    /// </summary>
    [Fact]
    public void AScriptIsOpenedRatherThanLoaded()
    {
        ProjectViewModel project = Scanned();
        List<string> opened = [];
        List<string> loaded = [];
        List<InspectedFileViewModel?> inspected = [];
        project.OpenRequested += opened.Add;
        project.InstanceRequested += loaded.Add;
        project.Inspecting += inspected.Add;

        project.Activate(Row(project, "scripts/components/Spin.cs"));

        Assert.Equal([Path.Combine(_game, "scripts", "components", "Spin.cs")], opened);
        Assert.Empty(loaded);
        Assert.Null(project.Import);
        ScriptViewModel script = Assert.IsType<ScriptViewModel>(Assert.Single(inspected));
        Assert.Same(script, project.Script);
        Assert.Equal("scripts/components/Spin.cs", script.Path);
        Assert.True(project.CanAct);

        project.RequestAction(project.Selected);
        Assert.Equal(2, opened.Count);

        project.Activate(Row(project, "scripts/logo.png"));
        Assert.Equal(2, opened.Count);
        Assert.Empty(loaded);
        Assert.False(project.CanAct);
        Assert.Null(inspected[^1]);
        Assert.Null(project.Script);
    }

    /// <summary>
    /// A script picked is shown as the editor reads the game's: the assembly its last build made,
    /// the components the text declares, each saying whether the loaded build has it, and the text;
    /// its Open opens it, as a double-click does.
    /// </summary>
    [Fact]
    public void APickedScriptIsShownAsTheGameReadsIt()
    {
        ProjectViewModel project = Scanned();
        List<string> opened = [];
        project.OpenRequested += opened.Add;
        project.Reading = Reading("Game.dll", built: ["Wobble"]);
        Make("scripts/components/Spin.cs", "struct Spin { }\nstruct Wobble { }\n");

        project.Picked = Row(project, "scripts/components/Spin.cs");

        ScriptViewModel script = project.Script!;
        Assert.Equal("script", script.Kind);
        Assert.Equal("Spin.cs", script.Name);
        Assert.Equal("Game.dll", script.Assembly);
        Assert.Equal(["Spin", "Wobble"], script.Components.Select(component => component.Name));
        Assert.Equal([false, true], script.Components.Select(component => component.Built));
        Assert.Equal("Spin is not in the build the editor has loaded yet", script.Components[0].NotBuilt);
        Assert.Equal(["struct Spin { }", "struct Wobble { }"], script.Lines);
        Assert.Empty(script.NoComponents);

        script.Open.Execute();
        Assert.Equal([In("scripts/components/Spin.cs")], opened);

        // One that declares none says so; with no game to read it, a script is its text alone.
        project.Picked = Row(project, "scripts/Program.cs");
        Assert.Equal("declares no component", project.Script!.NoComponents);

        project.Reading = null;
        project.Picked = Row(project, "scripts/Wobble.cs");
        Assert.Empty(project.Script!.Assembly);
        Assert.Empty(project.Script.Components);
        Assert.Empty(project.Script.NoComponents);
        Assert.Equal(["struct Wobble { }"], project.Script.Lines);
    }

    /// <summary>
    /// A script shown is read again when the disk says something changed, though no file came or
    /// went, and when the folders are read again; and it goes when its file does.
    /// </summary>
    [Fact]
    public void AScriptShownIsReadAgainWhenItChanges()
    {
        var project = new ProjectViewModel { Reading = Reading("Game.dll", built: []) };
        AssetDatabase database = AssetDatabase.Open(Assets);
        project.Scan(Assets, database, ["scripts"]);
        List<InspectedFileViewModel?> inspected = [];
        project.Inspecting += inspected.Add;
        project.Picked = Row(project, "scripts/Wobble.cs");
        ScriptViewModel script = project.Script!;

        Make("scripts/Wobble.cs", "struct Wobble { }\nstruct Wiggle { }");
        Assert.False(project.Rescan());
        Assert.Equal(["struct Wobble { }", "struct Wiggle { }"], script.Lines);
        Assert.Equal(["Wobble", "Wiggle"], script.Components.Select(component => component.Name));

        Make("scripts/Wobble.cs", "struct Wobble { }");
        project.Scan(Assets, database, ["scripts"]);
        Assert.Same(script, project.Script);
        Assert.Equal(["struct Wobble { }"], script.Lines);

        File.Delete(In("scripts/Wobble.cs"));
        Assert.True(project.Rescan());
        Assert.Null(project.Script);
        Assert.Null(inspected[^1]);
    }

    /// <summary>
    /// What the editor would say of a game: its assembly, a component for each <c>struct</c> the
    /// text has, as the C# parser would find the marked ones, and which the loaded build has.
    /// </summary>
    private static ScriptReading Reading(string assembly, IReadOnlyList<string> built) => new(
        () => assembly,
        text => [.. text.Split('\n')
            .Where(line => line.StartsWith("struct ", StringComparison.Ordinal))
            .Select(line => line.Split(' ')[1])
            .Select(name => new ScriptComponent(name, name))],
        built.Contains);

    /// <summary>
    /// Nothing leaves its top-level folder: not a script into the assets, not an asset into the
    /// scripts; a top-level folder moves nowhere; nothing goes above them.
    /// </summary>
    [Fact]
    public void NothingLeavesItsTopLevelFolder()
    {
        ProjectViewModel project = Scanned();
        FolderViewModel assets = project.Tops[0];
        FolderViewModel scripts = project.Tops[1];
        FolderViewModel components = project.FolderAt("scripts/components")!;
        FolderViewModel textures = project.FolderAt("assets/textures")!;
        AssetEntryViewModel wobble = Row(project, "scripts/Wobble.cs");
        AssetEntryViewModel wall = Row(project, "assets/textures/wall.png");
        FolderViewModel above = project.FolderAt(string.Empty)!;

        Assert.True(project.CanMove(wobble, components));
        Assert.True(project.CanMove(Row(project, "scripts/components/Spin.cs"), scripts));
        Assert.True(project.CanMove(wall, assets));

        Assert.False(project.CanMove(components, scripts));
        Assert.False(project.CanMove(wobble, assets));
        Assert.False(project.CanMove(wobble, textures));
        Assert.False(project.CanMove(wall, scripts));
        Assert.False(project.CanMove(wall, components));
        Assert.False(project.CanMove(components, textures));
        Assert.False(project.CanMove(scripts, textures));
        Assert.False(project.CanMove(scripts, assets));
        Assert.False(project.CanMove(assets, components));
        Assert.False(project.CanMove(wobble, above));

        Assert.Null(project.Move(wobble, textures));
        Assert.True(File.Exists(In("scripts/Wobble.cs")));
    }

    /// <summary>
    /// A top-level folder is not renamed or deleted, and the project's own folder above them is not
    /// somewhere the browser goes.
    /// </summary>
    [Fact]
    public void TheTopLevelFoldersStayWhereTheyAre()
    {
        ProjectViewModel project = Scanned();
        FolderViewModel scripts = project.Tops[1];

        Assert.False(project.BeginRename(scripts));
        Assert.False(project.AskDelete(scripts));

        project.OpenFolder(scripts);
        project.OpenFolder(project.FolderAt(string.Empty)!);
        Assert.Same(scripts, project.Open);
        Assert.Equal(["components", "logo.png", "Program.cs", "Wobble.cs"], Names(project.Contents));
    }

    /// <summary>
    /// A script is moved, renamed, made a folder beside and deleted as an asset is, with no sidecar
    /// made for it or looked for; what is said names it from its top-level folder.
    /// </summary>
    [Fact]
    public void AScriptIsMovedRenamedAndDeletedWithNoSidecar()
    {
        ProjectViewModel project = Scanned();
        List<FileChange> changes = [];
        project.Changed += changes.Add;

        FileChange moved = project.Move(Row(project, "scripts/Wobble.cs"), project.FolderAt("scripts/components")!)!;
        Assert.True(moved.Done);
        Assert.Equal("moved Wobble.cs into scripts/components", moved.Said);
        Assert.Equal(("scripts/Wobble.cs", "scripts/components/Wobble.cs"), (moved.From, moved.To));
        Assert.True(File.Exists(In("scripts/components/Wobble.cs")));
        Assert.Equal("scripts/components/Wobble.cs", project.Picked!.Path);

        project.BeginRename();
        Assert.Equal("Wobble", project.RenameText);
        project.RenameText = "Bob.cs";
        FileChange renamed = project.EndRename(true)!;
        Assert.True(renamed.Done);
        Assert.Equal("scripts/components/Bob.cs", renamed.To);

        project.OpenFolder(project.Tops[1]);
        FileChange made = project.Making.NewFolder()!;
        Assert.Equal("made the folder scripts/New Folder", made.Said);
        Assert.Same(project.Picked, project.Renaming);
        project.EndRename(false);

        project.AskDelete(Row(project, "scripts/components/Bob.cs"));
        Assert.Equal("It goes to the Bin, where it can be put back from.", project.DeleteDetail);
        FileChange deleted = Assert.Single(project.EndDelete(true));
        Assert.True(deleted.Done);
        Assert.Equal([In("scripts/components/Bob.cs")], _trashed);

        Assert.Equal(4, changes.Count);
        Assert.Empty(Directory.GetFiles(In("scripts"), "*" + AssetDatabase.Sidecar, SearchOption.AllDirectories));
    }

    /// <summary>What a test's script holds: the name it was given, on a line of its own.</summary>
    private static readonly ScriptTemplate Template = new("scripts", (_, name) => $"struct {name} {{ }}\n");

    /// <summary>
    /// A script is made in the open folder of the scripts, holding what the editor writes for its
    /// name, ending a search, picked, and with its name being typed; the name given renames it.
    /// </summary>
    [Fact]
    public void AScriptIsMadeInTheScriptsWithItsNameBeingTyped()
    {
        ProjectViewModel project = Scanned();
        project.Scripts = Template;
        List<FileChange> changes = [];
        project.Changed += changes.Add;
        project.OpenFolder(project.FolderAt("scripts/components")!);
        project.Search = "spin";

        Assert.Null(project.Making.WhyNoScript);
        FileChange made = project.Making.NewScript()!;

        Assert.True(made.Done);
        Assert.Equal(FileChangeKind.Made, made.Kind);
        Assert.Equal("made the script scripts/components/NewScript.cs", made.Said);
        Assert.Equal(("scripts/components", "scripts/components/NewScript.cs"), (made.From, made.To));
        Assert.Equal("struct NewScript { }\n", File.ReadAllText(In("scripts/components/NewScript.cs")));
        Assert.Equal(string.Empty, project.Search);
        Assert.Equal("scripts/components/NewScript.cs", project.Picked!.Path);
        Assert.Same(project.Picked, project.Renaming);
        Assert.Equal("NewScript", project.RenameText);
        Assert.Equal([made], changes);

        project.RenameText = "Health.cs";
        FileChange renamed = project.EndRename(true)!;
        Assert.Equal(("scripts/components/NewScript.cs", "scripts/components/Health.cs"), (renamed.From, renamed.To));
        Assert.Empty(Directory.GetFiles(In("scripts"), "*" + AssetDatabase.Sidecar, SearchOption.AllDirectories));
    }

    /// <summary>
    /// A new script's name is numbered against every script of the game, with no space, since it
    /// is a struct's name too: one in another folder, of any case, takes it.
    /// </summary>
    [Fact]
    public void ANewScriptIsNumberedAgainstEveryScript()
    {
        Make("scripts/newscript.cs", "struct newscript { }");
        ProjectViewModel project = Scanned();
        project.Scripts = Template;
        project.OpenFolder(project.FolderAt("scripts/components")!);

        Assert.Equal("scripts/components/NewScript1.cs", project.Making.NewScript()!.To);
        project.EndRename(false);
        Assert.Equal("scripts/components/NewScript2.cs", project.Making.NewScript()!.To);
        Assert.Equal("struct NewScript2 { }\n", File.ReadAllText(In("scripts/components/NewScript2.cs")));
    }

    /// <summary>
    /// No script is made outside the scripts, or with no game to make one for: the menu says why,
    /// and making one there makes nothing. A folder in the scripts takes one; one in the assets
    /// does not.
    /// </summary>
    [Fact]
    public void AScriptIsMadeOnlyInTheScripts()
    {
        ProjectViewModel project = Scanned();
        project.OpenFolder(project.FolderAt("scripts/components")!);

        Assert.Equal("No game is open, and a script is made in a game's scripts", project.Making.WhyNoScript);
        Assert.Null(project.Making.NewScript());

        project.Scripts = Template;
        project.OpenFolder(project.FolderAt("assets/textures")!);

        Assert.Equal("A script is made in the scripts folder, beside the assets", project.Making.WhyNoScript);
        Assert.Null(project.Making.NewScript());
        Assert.Empty(Directory.GetFiles(_game, "NewScript*", SearchOption.AllDirectories));

        Assert.True(project.TakesScripts(project.FolderAt("scripts/components")!));
        Assert.True(project.TakesScripts(project.Tops[1]));
        Assert.False(project.TakesScripts(project.Tops[0]));
        Assert.False(project.TakesScripts(project.FolderAt("assets/textures")!));
    }

    /// <summary>
    /// A script that cannot be written is not made, and says why: a file called as it would be
    /// that appears between the names being read and the file being made is not written over.
    /// </summary>
    [Fact]
    public void AScriptThatCannotBeMadeSaysWhy()
    {
        string why = AssetFiles.MakeScript(_game, "scripts/gone", "scripts", name => Template.Text(string.Empty, name), out string made)!;

        Assert.NotNull(why);
        Assert.Equal(string.Empty, made);

        // Written while the name is being chosen, as another program could.
        string scripts = In("scripts");
        string? refused = AssetFiles.MakeScript(_game, "scripts", "scripts", name =>
        {
            File.WriteAllText(Path.Combine(scripts, name + ".cs"), "someone else's");
            return name;
        }, out made);

        Assert.NotNull(refused);
        Assert.Equal(string.Empty, made);
        Assert.Equal("someone else's", File.ReadAllText(Path.Combine(scripts, "NewScript.cs")));
    }

    /// <summary>
    /// A search looks through every top-level folder: <c>t:script</c> finds the scripts, and a word
    /// after it narrows them by name.
    /// </summary>
    [Fact]
    public void ASearchLooksThroughEveryTopLevelFolder()
    {
        ProjectViewModel project = Scanned();

        project.Search = "t:script";
        Assert.Equal(["Spin.cs", "Program.cs", "Wobble.cs"], Names(project.Contents));
        Assert.Equal("Found 3 of 6 files, in every folder", project.Found);

        project.Search = "t:script wob";
        Assert.Equal(["Wobble.cs"], Names(project.Contents));

        project.Search = "l";
        Assert.Equal(["pylon.prefab", "wall.png", "logo.png", "Wobble.cs"], Names(project.Contents));
    }

    /// <summary>
    /// A folder beside the assets that is not there is not shown until it is; one asked for twice,
    /// or named as the assets are, is shown once; and a name that is not a folder's alone is refused.
    /// </summary>
    [Fact]
    public void AFolderBesideIsShownWhileItIsThere()
    {
        var project = new ProjectViewModel();
        project.Scan(Assets, AssetDatabase.Empty, ["scripts", "shaders", "scripts", "assets"]);
        Assert.Equal(["assets", "scripts"], Names(project.Tops));
        Assert.Equal("6 files", project.Summary);

        Directory.CreateDirectory(In("shaders"));
        Assert.True(project.Rescan());
        Assert.Equal(["assets", "scripts", "shaders"], Names(project.Tops));

        Assert.Throws<ArgumentException>(() => project.Scan(Assets, AssetDatabase.Empty, ["../elsewhere"]));
        Assert.Throws<ArgumentException>(() => project.Scan(Assets, AssetDatabase.Empty, ["a/b"]));
        Assert.Throws<ArgumentException>(() => project.Scan(Assets, AssetDatabase.Empty, [".."]));
        Assert.Throws<ArgumentException>(() => project.Scan(Assets, AssetDatabase.Empty, [string.Empty]));
    }

    /// <summary>
    /// Read again, a top-level folder closed in the tree stays closed, and the scripts' folder open
    /// on the right stays open.
    /// </summary>
    [Fact]
    public void ReadAgainTheTopLevelFoldersAreAsTheyWereLeft()
    {
        ProjectViewModel project = Scanned();
        project.Tops[0].IsExpanded = false;
        project.OpenFolder(project.FolderAt("scripts/components")!);

        Make("scripts/Orbit.cs", "struct Orbit { }");
        Assert.True(project.Rescan());

        Assert.False(project.Tops[0].IsExpanded);
        Assert.True(project.Tops[1].IsExpanded);
        Assert.Equal("scripts/components", project.Open.Path);

        Directory.Delete(In("scripts"), recursive: true);
        Assert.True(project.Rescan());
        Assert.Equal(["assets"], Names(project.Tops));
        Assert.Same(project.Tops[0], project.Open);
    }

    /// <summary>What the engine says about an asset is found by where it is under the assets.</summary>
    [Fact]
    public void WhatTheEngineSaysIsFoundByTheAssetsPath()
    {
        ProjectViewModel project = Scanned();

        project.Apply(new Dictionary<string, AssetStatus>
        {
            ["textures/wall.png"] = new AssetStatus((3UL << 56) + 7, AssetState.Loaded),
            ["scripts/logo.png"] = new AssetStatus((3UL << 56) + 8, AssetState.Loaded),
        });

        Assert.Equal("loaded as image 7", Row(project, "assets/textures/wall.png").Report);
        Assert.Null(Row(project, "scripts/logo.png").Status);
    }

    /// <summary>A file dropped while the scripts are open goes into them, and is given no identity.</summary>
    [Fact]
    public void WhatIsDroppedOnTheScriptsGoesIntoThem()
    {
        string desktop = Path.Combine(_game, "desktop");
        Directory.CreateDirectory(desktop);
        File.WriteAllText(Path.Combine(desktop, "Orbit.cs"), "struct Orbit { }");

        ProjectViewModel project = Scanned();
        project.OpenFolder(project.Tops[1]);
        Assert.Equal("scripts", project.DropTarget);

        CopyReport report = project.CopyIn([Path.Combine(desktop, "Orbit.cs")]);

        Assert.Equal(["scripts/Orbit.cs"], report.Copied);
        Assert.Equal("scripts/Orbit.cs", project.Picked!.Path);
        Assert.False(File.Exists(In("scripts/Orbit.cs") + AssetDatabase.Sidecar));
    }

    /// <summary>
    /// Both top-level folders are watched: a file saved into the scripts from elsewhere is heard, and
    /// a folder that is not there is left out.
    /// </summary>
    [Fact]
    public void BothTopLevelFoldersAreWatched()
    {
        using var watcher = new ProjectWatcher([Path.Combine(_game, "assets"), Path.Combine(_game, "scripts"), Path.Combine(_game, "nowhere")]);
        Assert.Equal(2, watcher.Watched);

        Make("scripts/components/Orbit.cs", "struct Orbit { }");

        var waited = System.Diagnostics.Stopwatch.StartNew();
        bool heard = false;
        while (!heard && waited.Elapsed < TimeSpan.FromSeconds(5))
        {
            heard = watcher.Due();
            Thread.Sleep(20);
        }

        Assert.True(heard);
    }

    /// <summary>
    /// The editor's preferences say what a new script holds: a component, a system and a plugin unless
    /// a person says otherwise, which is written and read back; a word the file does not know is the default.
    /// </summary>
    [Fact]
    public void PreferencesSayWhatANewScriptHolds()
    {
        string file = Path.Combine(_game, "editor.json");
        var preferences = new EditorPreferences(file);
        Assert.Equal(NewScriptKind.ComponentSystemAndPlugin, preferences.NewScripts);

        preferences.SetNewScripts(NewScriptKind.EmptyClass);
        Assert.Contains("\"newScripts\": \"emptyClass\"", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Equal(NewScriptKind.EmptyClass, new EditorPreferences(file).NewScripts);

        preferences.SetNewScripts(NewScriptKind.Component);
        Assert.Equal(NewScriptKind.Component, new EditorPreferences(file).NewScripts);

        preferences.SetNewScripts(NewScriptKind.ComponentSystemAndPlugin);
        Assert.DoesNotContain("newScripts", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => preferences.SetNewScripts((NewScriptKind)7));

        File.WriteAllText(file, """{ "abyssEditor": 1, "newScripts": "everything" }""");
        Assert.Equal(NewScriptKind.ComponentSystemAndPlugin, new EditorPreferences(file).NewScripts);
    }
}
