using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.Tooling;

namespace Abyss.Editor.App.Tests;

/// <summary>Window > Package Manager, as the editor draws it: the registry's packages listed, one picked, installed into the game and removed again.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A package whose name is longer than its row has room for is cut short with an ellipsis before its version,
    /// never drawn under it.
    /// </summary>
    [Fact]
    public void ALongPackageNameIsCutShortBeforeItsVersion()
    {
        using var folder = new Folders("textures/wall.png");
        string package = Path.Combine(folder.Home, "packages", "acme.long");
        Directory.CreateDirectory(package);
        File.WriteAllText(Path.Combine(package, PackageManifest.FileName), """{ "abyssPackage": 1, "id": "acme.long", "displayName": "Purchases: A Store Whose Name Is Far Too Long For Any Row Of The List", "version": "1.0.0" }""");

        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.PackagesTitle))));
        Click(gui, panels, Center(panels.PackagePlaces["source:in-project"]));
        Settle(gui, panels);

        (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) name = panels.PackagePlaces["name:acme.long"];
        (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) version = panels.PackagePlaces["version:acme.long"];
        Assert.True(name.Max.X <= version.Min.X, $"the name ends at {name.Max.X}, past its version at {version.Min.X}");
        Assert.Equal("acme.long", Assert.Single(editor.Packages.Installed).Id);
    }

    /// <summary>
    /// What the Package Manager last did is said on its buttons' row, so neither they nor the lists
    /// above them move as it comes: one line, cut where the window ends, the whole of it in a tooltip
    /// while the pointer rests on it.
    /// </summary>
    [Fact]
    public void ThePackageManagersNoteLeavesItsButtonsWhereTheyAre()
    {
        using var folder = new Folders("textures/wall.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.PackagesTitle))));
        Settle(gui, panels);
        string[] kept = ["new", "add", "details"];
        (Vector2 Min, Vector2 Max)[] before = [.. kept.Select(place => panels.PackagePlaces[place])];
        Assert.False(panels.PackagePlaces.ContainsKey("note"), "nothing said yet");

        // A file that is not there, its name longer than the row: refused, its path in why.
        Assert.False(editor.Packages.Add(Path.Combine(folder.Home, new string('x', 120) + ".abypackage")));
        Settle(gui, panels);

        string? note = editor.Packages.Note;
        Assert.NotNull(note);
        Assert.True(editor.Packages.Refused);
        Assert.Equal(before, kept.Select(place => panels.PackagePlaces[place]));
        (Vector2 Min, Vector2 Max) said = panels.PackagePlaces["note"];
        (Vector2 Min, Vector2 Max) add = panels.PackagePlaces["add"];
        Assert.True(said.Min.X >= add.Max.X, $"the note starts at {said.Min.X}, before Add from File ends at {add.Max.X}");
        Assert.True(said.Min.Y >= add.Min.Y && said.Max.Y <= add.Max.Y, $"the note from {said.Min.Y} to {said.Max.Y}, off the buttons' row from {add.Min.Y} to {add.Max.Y}");
        Assert.True(said.Max.X <= panels.PackagePlaces["details"].Max.X, $"the note ends at {said.Max.X}, past the window at {panels.PackagePlaces["details"].Max.X}");
        Assert.Null(panels.PackageNoteTooltip);

        // Long enough for the library's wait before a tooltip, the pointer still.
        Vector2 at = Center(said);
        for (int frame = 0; frame < 60; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        }

        Assert.Equal(note, panels.PackageNoteTooltip);
    }

    /// <summary>
    /// Preferences' Packages > Allow Unsigned is off to begin with; ticked, the preferences' file says so at once
    /// and the Package Manager adds unsigned packages without asking, and unticked it asks again.
    /// </summary>
    [Fact]
    public void PreferencesAllowUnsignedTicksAndUnticks()
    {
        string folder = Directory.CreateTempSubdirectory("abyss-panels-unsigned-").FullName;
        try
        {
            using World world = Painting();
            using GuiRuntime gui = Start(world);
            EditorViewModel editor = Editor();
            editor.Preferences = new EditorPreferences(Path.Combine(folder, "editor.json"));
            var panels = new Panels(editor);

            panels.OpenPreferences();
            Settle(gui, panels);
            Assert.False(editor.Packages.AllowsUnsigned);
            Click(gui, panels, Middle(panels.PreferencesPlaces["allow-unsigned"]));
            Settle(gui, panels);
            Assert.True(new EditorPreferences(editor.Preferences.File).AllowUnsignedPackages);
            Assert.True(editor.Packages.AllowsUnsigned);

            Click(gui, panels, Middle(panels.PreferencesPlaces["allow-unsigned"]));
            Settle(gui, panels);
            Assert.False(new EditorPreferences(editor.Preferences.File).AllowUnsignedPackages);
            Assert.False(editor.Packages.AllowsUnsigned);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Window > Package Manager lists what the registry has under My Assets; a package picked shows
    /// Install, which installs it into the game, listed then In Project, where it shows Export and
    /// Remove in Install's place; Remove asks, and answered takes it out of the game into the trash.
    /// </summary>
    [Fact]
    public void APackageIsInstalledAndRemovedInThePackageManager()
    {
        using var folder = new Folders("textures/wall.png");
        string registry = Path.Combine(folder.Home, "..", Path.GetFileName(folder.Home) + "-registry");
        string made = Path.Combine(folder.Home, "..", Path.GetFileName(folder.Home) + "-made");
        try
        {
            Directory.CreateDirectory(Path.Combine(made, "scripts"));
            File.WriteAllText(Path.Combine(made, PackageManifest.FileName), """{ "abyssPackage": 1, "id": "acme.rocks", "displayName": "Acme Rocks", "version": "1.0.0" }""");
            File.WriteAllText(Path.Combine(made, "scripts", "Rock.cs"), "namespace Acme.Rocks;");
            new PackageRegistry(registry).Export(made, "1.0.0");

            using World world = Painting();
            using GuiRuntime gui = Start(world);
            (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
            editor.Preferences = new EditorPreferences(Path.Combine(made, "editor.json"));
            editor.Preferences.SetRegistryFolder(registry);
            Assert.False(panels.PackagesShown);

            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.PackagesTitle))));
            Assert.True(panels.PackagesShown);
            Assert.Equal(["acme.rocks"], editor.Packages.Available.Select(row => row.Id));
            Assert.False(panels.PackagePlaces.ContainsKey("row:acme.rocks"), "the game has none of its own yet");
            Click(gui, panels, Center(panels.PackagePlaces["source:mine"]));
            Settle(gui, panels);
            Assert.True(panels.PackagePlaces.ContainsKey("package-search"), "a search box over the list");

            Click(gui, panels, Center(panels.PackagePlaces["row:acme.rocks"]));
            Assert.Equal("acme.rocks", editor.Packages.Picked);
            Settle(gui, panels);
            Click(gui, panels, Center(panels.PackagePlaces["install"]));

            Assert.Equal("acme.rocks", Assert.Single(editor.Project.Packages).Manifest.Id);
            Assert.Equal(["acme.rocks"], editor.Packages.Installed.Select(row => row.Id));
            Assert.True(panels.PackagePlaces.ContainsKey("export"), "a game's package is exported, not installed");
            Click(gui, panels, Center(panels.PackagePlaces["source:in-project"]));
            Settle(gui, panels);
            Assert.True(panels.PackagePlaces.ContainsKey("row:acme.rocks"), "the game's now");

            List<string> trashed = [];
            editor.Project.PutInTrash = path =>
            {
                trashed.Add(Path.GetFileName(path));
                Directory.Delete(path, recursive: true);
            };

            // Changed, it is marked - in the Project panel's switch as its list opens, and in the
            // window's list as the window is come back to - and put back.
            string rock = Path.Combine(folder.Home, "packages", "acme.rocks", "scripts", "Rock.cs");
            File.WriteAllText(rock, "namespace Acme.Rocks; // mine");
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfProjectItem("showing"))));
            Settle(gui, panels);
            Assert.NotNull(panels.PlaceOfProjectItem("showing-changed:acme.rocks"));
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfProjectItem("showing:project"))));
            Settle(gui, panels);
            Assert.False(panels.PackagePlaces.ContainsKey("changed:acme.rocks"), "not read again while the window is not come back to");
            Click(gui, panels, Center(panels.PackagePlaces["row:acme.rocks"]));
            Settle(gui, panels);
            Assert.True(panels.PackagePlaces.ContainsKey("changed:acme.rocks"), "marked changed in the list");
            Click(gui, panels, Center(panels.PackagePlaces["revert"]));
            Settle(gui, panels);
            Click(gui, panels, Center(panels.PackagePlaces["revert:yes"]));
            Settle(gui, panels);
            Assert.Equal("namespace Acme.Rocks;", File.ReadAllText(rock));
            Assert.Equal(["acme.rocks"], trashed);
            Assert.False(panels.PackagePlaces.ContainsKey("changed:acme.rocks"), "as it was installed");
            trashed.Clear();

            Click(gui, panels, Center(panels.PackagePlaces["remove"]));
            Settle(gui, panels);
            Assert.False(editor.Packages.RemoveUsers?.Any ?? true, "asked with what uses it, which is nothing");
            Click(gui, panels, Center(panels.PackagePlaces["remove:yes"]));
            Settle(gui, panels);

            Assert.Equal(["acme.rocks"], trashed);
            Assert.Empty(editor.Project.Packages);
            Assert.True(panels.PackagePlaces.ContainsKey("install"), "the registry's again, to install");
        }
        finally
        {
            foreach (string scratch in (string[])[registry, made])
            {
                if (Directory.Exists(scratch))
                {
                    Directory.Delete(scratch, recursive: true);
                }
            }
        }
    }

    /// <summary>
    /// A game's package with a newer version in the registry shows Update to it. Where the person
    /// changed a file the version changes too, its question is the tree of what the version changes,
    /// their file unticked and kept as theirs, ticked and unticked by a click, and the rest taken.
    /// </summary>
    [Fact]
    public void APackageIsUpdatedThroughTheTreeOfWhatItChanges()
    {
        using var folder = new Folders("textures/wall.png");
        (string registry, string made) = TwoRockVersions(folder);
        try
        {
            using World world = Painting();
            using GuiRuntime gui = Start(world);
            (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
            OpenRocks(gui, editor, panels, registry, made);
            string rock = Path.Combine(folder.Home, "packages", "acme.rocks", "scripts", "Rock.cs");
            File.WriteAllText(rock, "namespace Acme.Rocks; // mine");
            editor.Packages.RefreshChanges();
            Settle(gui, panels);

            Click(gui, panels, Center(panels.PackagePlaces["update"]));
            Settle(gui, panels);

            Assert.True(panels.PackagePlaces.ContainsKey("update:folder:scripts/"), "its scripts a folder of the tree");
            Assert.True(panels.PackagePlaces.ContainsKey("update:file:scripts/More.cs"));
            Assert.DoesNotContain("scripts/Rock.cs", editor.Packages.Ticked);
            Click(gui, panels, Center(panels.PackagePlaces["update:file:scripts/Rock.cs"]));
            Settle(gui, panels);
            Assert.Contains("scripts/Rock.cs", editor.Packages.Ticked);
            Click(gui, panels, Center(panels.PackagePlaces["update:file:scripts/Rock.cs"]));
            Settle(gui, panels);
            Assert.DoesNotContain("scripts/Rock.cs", editor.Packages.Ticked);
            Click(gui, panels, Center(panels.PackagePlaces["update:yes"]));
            Settle(gui, panels);

            string package = Path.Combine(folder.Home, "packages", "acme.rocks");
            Assert.Equal("1.1.0", PackageManifest.Read(package).Version);
            Assert.True(File.Exists(Path.Combine(package, "scripts", "More.cs")));
            Assert.Equal("namespace Acme.Rocks; // mine", File.ReadAllText(rock));
        }
        finally
        {
            Scrap(registry, made);
        }
    }

    /// <summary>
    /// A package none of whose files the person changed is updated as Update is clicked, nothing asked;
    /// a file of their own that the version leaves alone is kept, and said.
    /// </summary>
    [Fact]
    public void APackageNoneOfWhoseFilesWereChangedIsUpdatedAtOnce()
    {
        using var folder = new Folders("textures/wall.png");
        (string registry, string made) = TwoRockVersions(folder);
        try
        {
            using World world = Painting();
            using GuiRuntime gui = Start(world);
            (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
            OpenRocks(gui, editor, panels, registry, made);
            string package = Path.Combine(folder.Home, "packages", "acme.rocks");
            File.WriteAllText(Path.Combine(package, "scripts", "Mine.cs"), "namespace Acme.Rocks; // mine");

            Click(gui, panels, Center(panels.PackagePlaces["update"]));
            Settle(gui, panels);

            Assert.False(panels.PackagePlaces.ContainsKey("update:yes"), "nothing asked");
            Assert.Equal("1.1.0", PackageManifest.Read(package).Version);
            Assert.Equal("namespace Acme.Rocks; // 1.1", File.ReadAllText(Path.Combine(package, "scripts", "Rock.cs")));
            Assert.True(File.Exists(Path.Combine(package, "scripts", "More.cs")));
            Assert.Equal("namespace Acme.Rocks; // mine", File.ReadAllText(Path.Combine(package, "scripts", "Mine.cs")));
            Assert.Equal("Updated acme.rocks 1.0.0 to 1.1.0: 3 files taken, 1 of yours kept", editor.Packages.Note);
        }
        finally
        {
            Scrap(registry, made);
        }
    }

    /// <summary>
    /// A package settings/packages.json lists that the game's packages folder is missing is a row of
    /// the game's, said missing; picked, Take Off the List takes it off, and its row goes.
    /// </summary>
    [Fact]
    public void AListedPackageMissingIsTakenOffTheList()
    {
        using var folder = new Folders("textures/wall.png");
        (string registry, string made) = TwoRockVersions(folder);
        try
        {
            using World world = Painting();
            using GuiRuntime gui = Start(world);
            (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
            editor.Preferences = new EditorPreferences(Path.Combine(made, "editor.json"));
            editor.Preferences.SetRegistryFolder(registry);
            PackageList.Write(folder.Home, [new ListedPackage("acme.gone", "2.0.0", PackageSource.Assets)]);

            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.PackagesTitle))));
            Settle(gui, panels);
            Click(gui, panels, Center(panels.PackagePlaces["row:acme.gone"]));
            Settle(gui, panels);
            Click(gui, panels, Center(panels.PackagePlaces["forget"]));
            Settle(gui, panels);

            Assert.Empty(PackageList.Read(folder.Home));
            Assert.False(panels.PackagePlaces.ContainsKey("row:acme.gone"));
        }
        finally
        {
            Scrap(registry, made);
        }
    }

    /// <summary>
    /// New Package's window keeps its width whatever the id typed: why it cannot be made wraps under
    /// the fields, rather than widening the window as long as the id is.
    /// </summary>
    [Fact]
    public void NewPackagesWindowKeepsItsWidth()
    {
        using var folder = new Folders("textures/wall.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.PackagesTitle))));
        Settle(gui, panels);
        Click(gui, panels, Center(panels.PackagePlaces["new"]));
        Settle(gui, panels);

        // Typed into the id, which has the keyboard as the window opens.
        float WindowWidth(string id)
        {
            KeyEvent[] selectAll = [new(GuiInputProbe.Shortcut, true), new(Key.A, true), new(Key.A, false), new(GuiInputProbe.Shortcut, false)];
            gui.BeginFrame(1f / 60f, Width, Height, default, default, selectAll);
            panels.Draw(false);
            gui.EndFrame();
            Type(gui, panels, id);
            Assert.Equal(id, editor.Packages.NewId);
            (System.Numerics.Vector2 min, System.Numerics.Vector2 max) = panels.PackagePlaces["new:window"];
            return max.X - min.X;
        }

        float fine = WindowWidth("acme.boats");
        Assert.Null(editor.Packages.NewProblem);
        Assert.Equal(fine, WindowWidth("abyss." + new string('x', 120)));
        Assert.NotNull(editor.Packages.NewProblem);
    }

    /// <summary>
    /// The column of sources picks what is listed: In Project the game's packages, Updates those with
    /// a newer version, the Abyss Registry the engine's, My Assets the person's own, the game's among
    /// them still listed there; a package picked from any is the one shown.
    /// </summary>
    [Fact]
    public void TheSourcesColumnPicksWhatIsListed()
    {
        using var folder = new Folders("textures/wall.png");
        (string registry, string made) = TwoRockVersions(folder);
        try
        {
            string engine = Path.Combine(made, "abyss.trees");
            Directory.CreateDirectory(Path.Combine(engine, "scripts"));
            File.WriteAllText(Path.Combine(engine, PackageManifest.FileName), """{ "abyssPackage": 1, "id": "abyss.trees", "displayName": "Trees", "version": "1.0.0" }""");
            File.WriteAllText(Path.Combine(engine, "scripts", "Tree.cs"), "namespace Abyss.Trees;");
            new PackageRegistry(registry).Export(engine, "1.0.0");

            using World world = Painting();
            using GuiRuntime gui = Start(world);
            (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
            OpenRocks(gui, editor, panels, registry, made);

            bool Listed(string id) => panels.PackagePlaces.ContainsKey("row:" + id);
            void Pick(string source)
            {
                Click(gui, panels, Center(panels.PackagePlaces["source:" + source]));
                Settle(gui, panels);
            }

            // The counts end where each other does, Updates' though it is set in under In Project.
            Assert.InRange(MathF.Abs(panels.PackagePlaces["count:in-project"].Max.X - panels.PackagePlaces["count:updates"].Max.X), 0f, 0.5f);

            Assert.Equal((true, false), (Listed("acme.rocks"), Listed("abyss.trees")));

            // Installed from the Abyss Registry, and listed there still.
            Pick("abyss");
            Assert.Equal((false, true), (Listed("acme.rocks"), Listed("abyss.trees")));
            Click(gui, panels, Center(panels.PackagePlaces["row:abyss.trees"]));
            Settle(gui, panels);
            Assert.Equal("abyss.trees", editor.Packages.Picked);
            Click(gui, panels, Center(panels.PackagePlaces["install"]));
            Settle(gui, panels);
            Assert.Equal((false, true), (Listed("acme.rocks"), Listed("abyss.trees")));

            // Of the two the game has, only the one with a newer version.
            Pick("updates");
            Assert.Equal(PackageView.Updates, editor.Packages.View);
            Assert.Equal((true, false), (Listed("acme.rocks"), Listed("abyss.trees")));

            Pick("mine");
            Assert.Equal((true, false), (Listed("acme.rocks"), Listed("abyss.trees")));

            Pick("in-project");
            Assert.Equal(PackageView.InProject, editor.Packages.View);
            Assert.Equal((true, true), (Listed("acme.rocks"), Listed("abyss.trees")));
        }
        finally
        {
            Scrap(registry, made);
        }
    }

    /// <summary>
    /// An installed package's versions are listed with the one the game has among them, the newest
    /// picked: the game's own, picked, offers nothing to do, and another offers to change to it once
    /// it is picked. Each package picked again starts from its newest, whatever another package's
    /// list had picked, which its own list may have too.
    /// </summary>
    [Fact]
    public void APackagesVersionsStartAtTheNewestForEachPackage()
    {
        using var folder = new Folders("textures/wall.png");
        (string registry, string made) = TwoRockVersions(folder);
        try
        {
            // A second package with the same two versions, so a version picked in one list is in the other's too.
            foreach (string version in (string[])["1.0.0", "1.1.0"])
            {
                string at = Path.Combine(made, "pebbles-" + version);
                Directory.CreateDirectory(Path.Combine(at, "scripts"));
                File.WriteAllText(Path.Combine(at, PackageManifest.FileName), """{ "abyssPackage": 1, "id": "acme.pebbles", "displayName": "Acme Pebbles", "version": "1.0.0" }""");
                File.WriteAllText(Path.Combine(at, "scripts", "Pebble.cs"), "namespace Acme.Pebbles;");
                new PackageRegistry(registry).Export(at, version);
            }

            using World world = Painting();
            using GuiRuntime gui = Start(world);
            (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
            editor.Preferences = new EditorPreferences(Path.Combine(made, "editor.json"));
            editor.Preferences.SetRegistryFolder(registry);
            editor.Packages.Refresh();
            editor.Packages.Picked = "acme.pebbles";
            Assert.True(editor.Packages.Install("1.1.0"));
            OpenRocks(gui, editor, panels, registry, made);

            // The game's 1.0.0 and the newer 1.1.0: the newest picked, to update to.
            Assert.True(panels.PackagePlaces.ContainsKey("update"));
            Click(gui, panels, Center(panels.PackagePlaces["update-version"]));
            Click(gui, panels, Center(panels.PackagePlaces["update-version:1.0.0"]));
            Settle(gui, panels);
            Assert.False(panels.PackagePlaces.ContainsKey("update"), "the version the game has offers nothing");

            // Pebbles, at its newest, offers nothing, though rocks' list had 1.0.0 picked; and 1.0.0
            // picked there offers to go back.
            Click(gui, panels, Center(panels.PackagePlaces["row:acme.pebbles"]));
            Settle(gui, panels);
            Assert.False(panels.PackagePlaces.ContainsKey("update"));
            Click(gui, panels, Center(panels.PackagePlaces["update-version"]));
            Click(gui, panels, Center(panels.PackagePlaces["update-version:1.0.0"]));
            Settle(gui, panels);
            Assert.True(panels.PackagePlaces.ContainsKey("update"), "an older version picked offers to go back");

            // Rocks again: from its newest, to update to, whatever pebbles' list had picked.
            Click(gui, panels, Center(panels.PackagePlaces["row:acme.rocks"]));
            Settle(gui, panels);
            Assert.True(panels.PackagePlaces.ContainsKey("update"));
            Click(gui, panels, Center(panels.PackagePlaces["update"]));
            Settle(gui, panels);
            Assert.Equal("1.1.0", PackageManifest.Read(Path.Combine(folder.Home, "packages", "acme.rocks")).Version);
        }
        finally
        {
            Scrap(registry, made);
        }
    }

    /// <summary>A registry beside <paramref name="folder"/> with acme.rocks 1.0.0 and 1.1.0, the later changing Rock.cs and adding More.cs.</summary>
    private static (string Registry, string Made) TwoRockVersions(Folders folder)
    {
        string registry = Path.Combine(folder.Home, "..", Path.GetFileName(folder.Home) + "-registry");
        string made = Path.Combine(folder.Home, "..", Path.GetFileName(folder.Home) + "-made");
        foreach ((string version, string rock, bool more) in (ReadOnlySpan<(string, string, bool)>)[("1.0.0", "namespace Acme.Rocks;", false), ("1.1.0", "namespace Acme.Rocks; // 1.1", true)])
        {
            string at = Path.Combine(made, version);
            Directory.CreateDirectory(Path.Combine(at, "scripts"));
            File.WriteAllText(Path.Combine(at, PackageManifest.FileName), """{ "abyssPackage": 1, "id": "acme.rocks", "displayName": "Acme Rocks", "version": "1.0.0" }""");
            File.WriteAllText(Path.Combine(at, "scripts", "Rock.cs"), rock);
            if (more)
            {
                File.WriteAllText(Path.Combine(at, "scripts", "More.cs"), "namespace Acme.Rocks; // more");
            }

            new PackageRegistry(registry).Export(at, version);
        }

        return (registry, made);
    }

    /// <summary>acme.rocks 1.0.0 installed from <paramref name="registry"/> and picked in the Packages window.</summary>
    private static void OpenRocks(GuiRuntime gui, EditorViewModel editor, Panels panels, string registry, string made)
    {
        editor.Preferences = new EditorPreferences(Path.Combine(made, "editor.json"));
        editor.Preferences.SetRegistryFolder(registry);
        editor.Project.PutInTrash = path => Directory.Delete(path, recursive: true);
        editor.Packages.Refresh();
        editor.Packages.Picked = "acme.rocks";
        Assert.True(editor.Packages.Install("1.0.0"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.PackagesTitle))));
        Click(gui, panels, Center(panels.PackagePlaces["row:acme.rocks"]));
        Settle(gui, panels);
    }

    /// <summary>
    /// The Store, under the Package Manager's other sources, lists the website's packages with a search box over
    /// them; one picked shows what it is, and, signed out, Sign In to Get beside Open on Website.
    /// </summary>
    [Fact]
    public void TheStoreListsTheWebsitesPackages_AndOnePickedAsksToSignInToGetIt()
    {
        using var folder = new Folders("textures/wall.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Account = new AccountViewModel(new AbyssSite(new Uri("https://abyss.test"), new StoreFront()), new KeptSecrets(), "ADA-PC");
        editor.Account.Begin();
        var uploaded = new List<uint>();
        panels.UploadTexture = (texture, width, height, pixels) =>
        {
            uploaded.Add(texture);
            world.SetPaintTexture(texture, width, height, pixels);
        };

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.PackagesTitle))));
        Click(gui, panels, Center(panels.PackagePlaces["source:store"]));
        StoreViewModel store = editor.Packages.Store;
        Assert.Equal(PackageView.Store, editor.Packages.View);
        Pumped(gui, panels, store, () => store.Rows.Count == 1);
        Assert.True(panels.PackagePlaces.ContainsKey("store-search"), "a search box over the list");

        // A row is the package glyph and its name alone: the icon is the details'.
        Assert.Empty(uploaded);
        Click(gui, panels, Center(panels.PackagePlaces["store:acme.demo"]));
        Pumped(gui, panels, store, () => store.Item?.Versions.Count == 1);
        Assert.True(panels.PackagePlaces.ContainsKey("store-sign-in"), "signed out, Sign In to Get");
        Assert.False(panels.PackagePlaces.ContainsKey("store-get"));
        Assert.True(panels.PackagePlaces.ContainsKey("store-page"));
        Pumped(gui, panels, store, () => panels.PackagePlaces.ContainsKey("store-icon"));
        Assert.Equal([Panels.StoreIconTextures], uploaded.Distinct());
    }

    /// <summary>
    /// A Store package's gallery and README are drawn under what it is: its pictures each in a texture of their own, a
    /// tile picking what the stage shows, its video and playlist played, its model downloaded and imported to be shown,
    /// and a link of its README opened in the browser.
    /// </summary>
    [Fact]
    public void AStorePackagesGalleryAndReadmeAreShown_ItsLinkOpenedInTheBrowser()
    {
        using var folder = new Folders("textures/wall.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Account = new AccountViewModel(new AbyssSite(new Uri("https://abyss.test"), new StoreFront(media: true)), new KeptSecrets(), "ADA-PC");
        editor.Account.Begin();
        editor.Packages.Store.Downloads = Path.Combine(folder.Home, "..", Path.GetFileName(folder.Home) + "-downloads");
        var uploaded = new List<uint>();
        panels.UploadTexture = (texture, width, height, pixels) =>
        {
            uploaded.Add(texture);
            world.SetPaintTexture(texture, width, height, pixels);
        };
        var opened = new List<Uri>();
        editor.Packages.Browse += opened.Add;

        try
        {
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.PackagesTitle))));
            Click(gui, panels, Center(panels.PackagePlaces["source:store"]));
            StoreViewModel store = editor.Packages.Store;
            Pumped(gui, panels, store, () => store.Rows.Count == 1);
            Click(gui, panels, Center(panels.PackagePlaces["store:acme.demo"]));
            Pumped(gui, panels, store, () => store.Item?.Readme is not null);

            // The gallery's first picture on the stage, a tile for each entry under it, and the README under that.
            Pumped(gui, panels, store, () => uploaded.Contains(Panels.MediaTextures));
            Assert.True(panels.PackagePlaces.ContainsKey("gallery-stage"));
            Assert.True(panels.PackagePlaces.ContainsKey("readme"));

            // A tile shows its entry on the stage: the video's poster.
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "gallery:1")));
            Pumped(gui, panels, store, () => uploaded.Distinct().Count(texture => texture >= Panels.MediaTextures) >= 2);

            // Its picture clicked plays it: downloaded, once, to be played in the texture the stage draws.
            StoreVideo video = editor.StoreVideo;
            Assert.Equal("v1", video.Shown?.Id);
            Assert.True(panels.PackagePlaces.ContainsKey("video-play"));
            Assert.True(panels.PackagePlaces.ContainsKey("video-seek"));
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "video-screen")));
            Assert.True(video.Playing);
            Pumped(gui, panels, store, () => !video.Fetching);
            Assert.True(File.Exists(store.MediaFiles.FileOf("video:v1", ".mp4")));

            // The playlist: a sound's button downloads it and plays it, a click on its waveform plays it from there, and
            // another entry picked stops it.
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "gallery:2")));
            Assert.Null(video.Shown);

            // The stage is one size whatever it shows, and the tiles stay under it where they were under the captioned
            // picture.
            (Vector2 stageMin, Vector2 stageMax) = panels.PackagePlaces["gallery-stage"];
            float below = panels.PackagePlaces["gallery:0"].Min.Y - stageMin.Y;
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "gallery:0")));
            Assert.Equal(stageMax - stageMin, panels.PackagePlaces["gallery-stage"].Max - panels.PackagePlaces["gallery-stage"].Min);
            Assert.Equal(below, panels.PackagePlaces["gallery:0"].Min.Y - panels.PackagePlaces["gallery-stage"].Min.Y);
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "gallery:2")));
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "sound:0")));
            StoreSounds sounds = editor.StoreSounds;
            Assert.Equal("s1", sounds.Current?.Id);
            Assert.True(sounds.Playing);
            Pumped(gui, panels, store, () => !sounds.Fetching);
            Assert.True(File.Exists(store.MediaFiles.FileOf("sound:s1", ".ogg")));
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "sound-wave:0")));
            Assert.InRange(sounds.Position, 25.0, 36.0);

            // The model: its poster clicked downloads it and imports it, to be shown in the Package Manager's own preview,
            // with its light and its view's reset under it; another entry picked lets go of it.
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "gallery:3")));
            Assert.Null(sounds.Current);
            StoreModel model = editor.StoreModel;
            Assert.Equal("m1", model.Shown?.Id);
            Assert.True(panels.PackagePlaces.ContainsKey("model-light"));
            Assert.True(panels.PackagePlaces.ContainsKey("model-reset"));
            // The editor here is Nowhere's, which runs no engine work: the model is downloaded and imported, and
            // StoreModelTests sees it placed.
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "model-screen")));
            Pumped(gui, panels, store, () => !model.Fetching && !model.Importing);
            Assert.Null(model.Problem);
            Assert.True(File.Exists(store.MediaFiles.FileOf("model:m1", ".glb")));
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "gallery:0")));
            Assert.Null(model.Shown);

            // The README's link opens in the browser, and nothing else does.
            Pumped(gui, panels, store, () => panels.PackagePlaces.ContainsKey("readme-link:https://acme.example/guide"));
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "readme-link:https://acme.example/guide")));
            Assert.Equal([new Uri("https://acme.example/guide")], opened);
            Click(gui, panels, Center(RevealPackageItem(gui, panels, "readme")));
            Assert.Single(opened);
        }
        finally
        {
            Scrap(editor.Packages.Store.Downloads);
        }
    }

    /// <summary>
    /// Turns the wheel over the Package Manager's details until the item <paramref name="key"/> is in sight, as a person
    /// scrolls to it: down while it is not drawn, as a part scrolled out of sight is not.
    /// </summary>
    private static (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) RevealPackageItem(GuiRuntime gui, Panels panels, string key)
    {
        for (int turn = 0; turn < 60; turn++)
        {
            (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) details = panels.PackagePlaces["details"];
            float lines = -1f;
            if (panels.PackagePlaces.TryGetValue(key, out (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) item))
            {
                float middle = (item.Min.Y + item.Max.Y) / 2f;
                lines = middle < details.Min.Y + 8f ? 1f : middle > details.Max.Y - 8f ? -1f : 0f;
                if (lines == 0f)
                {
                    return item;
                }
            }

            InputState over = GuiInputProbe.At(details.Min.X + 8f, (details.Min.Y + details.Max.Y) / 2f);
            gui.BeginFrame(1f / 60f, Width, Height, GuiInputProbe.Scrolled(over, lines));
            panels.Draw(false);
            gui.EndFrame();
            Settle(gui, panels);
        }

        throw new InvalidOperationException($"{key} never came into sight");
    }

    /// <summary>Frames drawn, what the website said taken in, until something holds.</summary>
    private static void Pumped(GuiRuntime gui, Panels panels, StoreViewModel store, Func<bool> done)
    {
        for (int frame = 0; frame < 500 && !done(); frame++)
        {
            Thread.Sleep(10);
            store.Pump();
            Settle(gui, panels);
        }

        Assert.True(done(), "what was waited for did not happen");
        Settle(gui, panels);
    }

    /// <summary>The website's store, one package in it with its icon, for the window to list.</summary>
    private sealed class StoreFront(bool media = false) : HttpMessageHandler
    {
        /// <summary>What the package's details say of its README and gallery, with them.</summary>
        private const string Media = """
            "readme":{"version":"1.3.0","text":"# Acme Demo\n\nRead [the guide](https://acme.example/guide).\n\n![Grid](docs/grid.png)\n\nThe end.","pictures":{"docs/grid.png":"https://media.test/grid.png"}},
            "media":{"icon":null,"gallery":[
              {"kind":"Picture","media":{"id":"p1","kind":"Picture","url":"https://media.test/shot.png","caption":"A shot","width":16,"height":16,"size":100}},
              {"kind":"Video","media":{"id":"v1","kind":"Video","url":"https://media.test/clip.mp4","poster":"https://media.test/poster.png","width":16,"height":16,"duration":3,"size":100}},
              {"kind":"Sounds","media":null,"sounds":[{"id":"s1","kind":"Sound","url":"https://media.test/wind.ogg","caption":"Wind","duration":61,"size":100}]},
              {"kind":"Model","media":{"id":"m1","kind":"Model","url":"https://media.test/cube.glb","poster":"https://media.test/cube.png","size":100}}]}
            """;

        private static string Logo([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "assets", "icons", "logo", "abyss_16.png"));

        /// <summary>A model of the samples', which the store's .glb files are.</summary>
        private static string Cube([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "samples", "Abyss.Orbit", "assets", "models", "morph-cube", "morph-cube.glb"));

        private const string Demo = """{"id":"acme.demo","displayName":"Acme Demo","description":"A demo.","publisher":{"name":"acme","displayName":"Acme","isEngine":false},"visibility":"Public","latestVersion":"1.3.0","engineRange":null,"category":null,"keywords":[],"price":null,"currency":null,"owned":false,"downloadCount":12,"updatedAt":"2026-10-24T00:00:00+00:00","blocked":null,"icon":null""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host == "media.test" && request.RequestUri.AbsolutePath.EndsWith(".glb", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(File.ReadAllBytes(Cube())) });
            }

            if (request.RequestUri!.Host == "media.test" || request.RequestUri!.AbsolutePath == "/api/v1/packages/acme.demo/icon")
            {
                string logo = Path.Combine(AppContext.BaseDirectory, "assets", "icons", "logo", "abyss_16.png");
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(File.ReadAllBytes(File.Exists(logo) ? logo : Logo())) });
            }

            string json = request.RequestUri!.AbsolutePath switch
            {
                "/api/v1/packages" => """{"items":[""" + Demo + """}],"page":1,"pageSize":50,"totalCount":1,"totalPages":1}""",
                "/api/v1/packages/acme.demo" => Demo + "," + (media ? Media : """ "readme":null,"media":{"icon":null,"gallery":[]} """) + ""","versions":[{"version":"1.3.0","state":"Published","publishedAt":"2026-10-24T00:00:00+00:00","engineRange":null,"sizeBytes":100,"scanState":"Clean","blocked":null}],"dependencies":[]}""",
                _ => string.Empty,
            };
            return Task.FromResult(json.Length == 0
                ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
                : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") });
        }
    }

    private static void Scrap(params string[] folders)
    {
        foreach (string scratch in folders)
        {
            if (Directory.Exists(scratch))
            {
                Directory.Delete(scratch, recursive: true);
            }
        }
    }
}
