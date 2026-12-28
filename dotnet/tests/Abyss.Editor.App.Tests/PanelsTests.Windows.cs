using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The windows of their own and the questions: Build Settings, Project Settings, the version and
/// restart questions, Help > About, and the report of a session that never ended.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// Ctrl+Shift+B opens Build Settings over the editor; Add Open Scenes puts the scene open in the
    /// hierarchy into the build, and a click on its tick takes it out again, each written to the
    /// game's settings at once; Build is grayed while there is no game to build.
    /// </summary>
    [Fact]
    public void BuildSettingsOpensAddsTheOpenSceneAndTicksIt()
    {
        using var folder = new Folders("scenes/orbit.scene");
        string file = Path.Combine(folder.Root, "scenes", "orbit.scene");

        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var orbit = new SceneId(100);
        var editor = new EditorViewModel(new Nowhere()) { OpenScene = orbit };
        editor.Project.Scan(folder.Root);
        EntitySnapshot[] entities = [new(2, 2, 0, "Main Camera", Scene: orbit)];
        editor.Apply(new InspectionSnapshot(1, 0, entities.Length + 1, 0, entities, [], null)
        {
            Scenes = [new(orbit, "orbit", file)],
        });

        var panels = new Panels(editor);
        Settle(gui, panels);
        Assert.False(panels.BuildShown);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.B);
        Assert.True(panels.BuildShown);
        Assert.Empty(editor.BuildSettings.Scenes);

        Click(gui, panels, Middle(panels.BuildPlaces["add-open"]));
        Assert.Equal(["scenes/orbit.scene"], BuildSettings.Read(folder.Home).Scenes.Select(scene => scene.Path));
        Assert.Equal(0, Assert.Single(editor.BuildSettings.Scenes).Index);

        Click(gui, panels, Middle(panels.BuildPlaces["check:0"]));
        Assert.False(Assert.Single(BuildSettings.Read(folder.Home).Scenes).Enabled);

        // No game is open, so there is nothing to build: the button is there, and does nothing.
        Click(gui, panels, Middle(panels.BuildPlaces["build"]));
        Assert.False(editor.Build.Busy);
        Assert.Null(editor.Build.Last);
    }

    /// <summary>
    /// A platform's pane says where it builds to and goes straight on to what follows - a Mac's
    /// Publishing, where the editor runs on one, else the last build: what a build for it makes is the
    /// tooltip of that line, not a paragraph under it.
    /// </summary>
    [Fact]
    public void APlatformsPaneHasNoParagraphUnderWhereItBuildsTo()
    {
        using var folder = new Folders("scenes/orbit.scene");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        editor.BuildSettings.Show(editor.BuildSettings.Profiles.First(profile => profile.Platform == GamePlatform.Host.Name));
        var panels = new Panels(editor);
        Settle(gui, panels);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.B);
        Assert.True(panels.BuildShown);

        (Vector2 _, Vector2 reveal) = panels.BuildPlaces["reveal"];
        (Vector2 next, Vector2 _) = panels.BuildPlaces.TryGetValue("publishing", out (Vector2, Vector2) publishing) ? publishing : panels.BuildPlaces["last-build"];
        float gap = next.Y - reveal.Y;
        Assert.InRange(gap, 0f, ImGui.GetFrameHeightWithSpacing());
    }

    /// <summary>
    /// Build Settings shows under its list, read-only, the scenes a build packs past the ticked ones,
    /// once worked out off the interface thread as the window opens: one a ticked scene's field names,
    /// said with the scene that names it.
    /// </summary>
    [Fact]
    public void BuildSettingsShowsTheScenesTheTickedOnesReach()
    {
        using var folder = new Folders("scenes/level.scene", "scenes/hall.scene");
        File.WriteAllText(Path.Combine(folder.Root, "scenes", "hall.scene"), """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Thief", "transform": {} } ] }""");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        // With the files' identities, which a build walks the project's files by, as the editor opens a game.
        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root));
        AssetGuid hall = editor.Project.Database.IdOf("scenes/hall.scene");
        File.WriteAllText(
            Path.Combine(folder.Root, "scenes", "level.scene"),
            $$"""{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Stairs", "transform": {}, "components": { "LevelDoor": { "Next": { "scene": "scenes/hall.scene", "guid": "{{hall}}" } } } } ] }""");
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(folder.Home);
        var panels = new Panels(editor);
        Settle(gui, panels);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.B);
        editor.BuildSettings.FinishReaching();
        Settle(gui, panels);

        ReachedScene reached = Assert.Single(editor.BuildSettings.Reached);
        Assert.Equal(new ReachedScene("scenes/hall.scene", "scenes/level.scene", null), reached);
        Assert.True(panels.BuildPlaces["reached:0"].Min.Y >= panels.BuildPlaces["row:0"].Max.Y - 1f, "under the list's rows");
        Assert.Equal("from scenes/level.scene", Panels.WhyPacked(reached));
        Assert.Equal("addressable · in Vaults", Panels.WhyPacked(new ReachedScene("scenes/vault.scene", null, "Vaults")));
    }

    /// <summary>
    /// A symbol typed into a profile's Symbols box is added as it is ended - by a space, or a comma or a
    /// semicolon among several pasted - Enter adding the last; what is left as the box is let go of, by a
    /// click on another profile, is added to the profile it was typed for.
    /// </summary>
    [Fact]
    public void ASymbolIsAddedAsItIsEnded()
    {
        using var folder = new Folders("scenes/orbit.scene");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        Settle(gui, panels);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.B);
        BuildProfile shown = editor.BuildSettings.Shown;
        BuildProfile other = editor.BuildSettings.Profiles.First(profile => profile != shown);

        Click(gui, panels, Middle(panels.BuildPlaces["profile-symbol"]));
        Settle(gui, panels);
        Type(gui, panels, "STEAM ");
        Assert.Equal(["STEAM"], shown.Defines);

        Type(gui, panels, "DEMO, BETA;GAMMA");
        Assert.Equal(["STEAM", "DEMO", "BETA"], shown.Defines);
        Press(gui, panels, Key.Enter);
        Assert.Equal(["STEAM", "DEMO", "BETA", "GAMMA"], shown.Defines);

        Click(gui, panels, Middle(panels.BuildPlaces["profile-symbol"]));
        Settle(gui, panels);
        Type(gui, panels, "LAST");
        Click(gui, panels, Middle(panels.BuildPlaces["profile:" + other.Id]));
        Settle(gui, panels);
        Assert.Equal(["STEAM", "DEMO", "BETA", "GAMMA", "LAST"], shown.Defines);
        Assert.Empty(other.Defines);
        Assert.Same(other, editor.BuildSettings.Shown);
    }

    /// <summary>
    /// A profile's Profiler tick, off at first, puts the Profiler in its builds, written to the game's
    /// settings at once; ticked again, it is out of them.
    /// </summary>
    [Fact]
    public void AProfilesProfilerIsTicked()
    {
        using var folder = new Folders("scenes/orbit.scene");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        Settle(gui, panels);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.B);
        BuildProfile shown = editor.BuildSettings.Shown;
        Assert.False(shown.Profiler);

        Click(gui, panels, Middle(panels.BuildPlaces["profile-profiler"]));
        Settle(gui, panels);
        Assert.True(shown.Profiler);
        Assert.True(Assert.Single(BuildSettings.Parse(File.ReadAllText(BuildSettings.FileIn(editor.Project.Home))).Profiles!, profile => profile.Id == shown.Id).Profiler);

        Click(gui, panels, Middle(panels.BuildPlaces["profile-profiler"]));
        Settle(gui, panels);
        Assert.False(shown.Profiler);
    }

    /// <summary>
    /// Build Settings lists the web after the desktops and before Android and iOS, and picking it
    /// shows the web's build, with Install Web Build Support where it is not installed.
    /// </summary>
    [Fact]
    public void BuildSettingsListsTheWeb()
    {
        using var folder = new Folders("scenes/orbit.scene");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        editor.BuildSettings.WebBuildSupportInstalled = () => false;
        var panels = new Panels(editor);
        Settle(gui, panels);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.B);
        float[] rows = [.. ((string[])["win64", "linux64", "macos", "web", "android", "ios"]).Select(id => panels.BuildPlaces["profile:" + id].Min.Y)];
        Assert.Equal(rows.Order(), rows);

        // The profile picked on this computer is ticked within its row, clear of the pane's edge.
        (Vector2 Min, Vector2 Max) picked = panels.BuildPlaces["profile-picked"];
        (Vector2 Min, Vector2 Max) row = panels.BuildPlaces["profile:" + editor.BuildSettings.Active.Id];
        Assert.True(picked.Min.Y >= row.Min.Y && picked.Max.Y <= row.Max.Y, "the tick is within its row");
        Assert.True(row.Max.X - picked.Max.X >= ImGui.GetFontSize() * 0.6f, "the tick is clear of the pane's edge");
        Assert.True(picked.Max.X - picked.Min.X < ImGui.GetFontSize(), "the tick is smaller than the letters");
        Assert.DoesNotContain("install-web", panels.BuildPlaces.Keys);

        Click(gui, panels, Middle(panels.BuildPlaces["profile:web"]));
        Settle(gui, panels);
        Assert.Equal(GamePlatform.Web, editor.BuildSettings.Platform);

        // On a Mac, which builds no game for the web, the pane says so rather than offering what a build there needs.
        Assert.Contains(GamePlatform.Web.Builds ? "install-web" : "elsewhere", panels.BuildPlaces.Keys);
    }

    /// <summary>
    /// Edit > Project Settings opens at Player, and so does Build Settings' Player Settings...: a field
    /// typed into is written to the game's <c>player.json</c> as it is let go of, and what follows it
    /// follows; Override for Windows ticked shows a slot for each size the executable carries; the
    /// icon is shown as the build makes it, large and at each size; and what Windows will show is
    /// under the fields.
    /// </summary>
    [Fact]
    public void ProjectSettingsWritesPlayerAsItIsEdited()
    {
        using var folder = new Folders("art/photo.jpg", "art/old.tga", "art/notes.txt");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "icons", "logo", "abyss_256.png"), Path.Combine(folder.Root, "art", "logo.png"));
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        editor.BuildSettings.Show(editor.BuildSettings.Profiles.First(profile => profile.Platform == GamePlatform.Windows.Name));
        List<uint> uploads = [];
        var panels = new Panels(editor)
        {
            UploadTexture = (texture, width, height, pixels) =>
            {
                uploads.Add(texture);
                world.SetPaintTexture(texture, width, height, pixels);
            },
        };

        Settle(gui, panels);
        Assert.False(panels.SettingsShown);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Assert.True(panels.SettingsShown);
        Assert.Contains("category:Player", panels.SettingsPlaces.Keys);
        Assert.Contains("details", panels.SettingsPlaces.Keys);

        // Closed, and opened again from Build Settings on the tab of the platform picked there; a
        // tab clicked is the one shown.
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.B);
        editor.BuildSettings.Show(editor.BuildSettings.Profiles.First(profile => profile.Platform == GamePlatform.Android.Name));
        Click(gui, panels, Middle(panels.BuildPlaces["player"]));
        Settle(gui, panels);
        Assert.True(panels.SettingsShown);
        Assert.Equal(GamePlatform.Android, editor.ProjectSettings.PlayerPlatform);
        Assert.Contains("android-version-code", panels.SettingsPlaces.Keys);
        Assert.DoesNotContain("details", panels.SettingsPlaces.Keys);

        // Identity folded, so the tabs under the shared sections are in view, and opened again.
        Click(gui, panels, Middle(panels.SettingsPlaces["section:identity"]));
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.SettingsPlaces["tab:Windows"]));
        Settle(gui, panels);
        Assert.Equal(GamePlatform.Windows, editor.ProjectSettings.PlayerPlatform);
        Assert.Contains("details", panels.SettingsPlaces.Keys);
        Assert.DoesNotContain("android-version-code", panels.SettingsPlaces.Keys);
        Click(gui, panels, Middle(panels.SettingsPlaces["section:identity"]));
        Settle(gui, panels);

        Click(gui, panels, Middle(panels.SettingsPlaces["company"]));
        Type(gui, panels, "Abyss Samples");
        Assert.Equal("Abyss Samples", editor.ProjectSettings.Company);
        Assert.False(File.Exists(PlayerSettings.FileIn(folder.Home)));

        Press(gui, panels, Key.Enter);
        Assert.Equal("Abyss Samples", PlayerSettings.Read(folder.Home).Company);
        Assert.Equal(($"© {DateTime.Now.Year} Abyss Samples", true), (editor.ProjectSettings.Copyright, editor.ProjectSettings.CopyrightFollows));
        Assert.Null(PlayerSettings.Read(folder.Home).Copyright);

        // Optimize For, Speed from the start, Size picked: among what every platform shares.
        Assert.Equal(BuildOptimization.Speed, editor.ProjectSettings.Optimize);
        Click(gui, panels, Middle(panels.SettingsPlaces["optimize:Size"]));
        Assert.Equal(BuildOptimization.Size, editor.ProjectSettings.Optimize);
        Assert.Equal(BuildOptimization.Size, PlayerSettings.Read(folder.Home).Optimize);

        // Identity folded, so the Windows tab's fields under the shared ones are in view.
        Click(gui, panels, Middle(panels.SettingsPlaces["section:identity"]));
        Settle(gui, panels);

        Assert.DoesNotContain("windows:16", panels.SettingsPlaces.Keys);
        Click(gui, panels, Middle(panels.SettingsPlaces["override"]));
        Assert.True(PlayerSettings.Read(folder.Home).OverrideWindowsIcons);

        // Third-Party Notices, ticked from the start, unticked.
        Click(gui, panels, Middle(panels.SettingsPlaces["notices"]));
        Assert.False(PlayerSettings.Read(folder.Home).ThirdPartyNotices);

        // Glass Shows, Scene and UI from the start, Scene Only picked.
        Assert.True(editor.ProjectSettings.GlassShowsInterface);
        Click(gui, panels, Middle(panels.SettingsPlaces["glass:scene"]));
        Assert.False(PlayerSettings.Read(folder.Home).GlassShowsInterface);

        Assert.All(PlayerSettings.WindowsIconSizes, size => Assert.Contains($"windows:{size}", panels.SettingsPlaces.Keys));

        // No icon, nothing drawn; one picked, the slot, its three sizes and the seven of Windows'.
        Assert.Equal(0, panels.IconsDrawn);
        Assert.True(editor.ProjectSettings.SetIcon("art/logo.png"));
        Settle(gui, panels);
        Assert.Equal(11, panels.IconsDrawn);
        Assert.Equal(Enumerable.Range(0, 11).Select(slot => Panels.IconTextures + (uint)slot), uploads.Order());
        Assert.Equal("art/logo.png", PlayerSettings.Read(folder.Home).Icon?.Path);

        // Drawn again, nothing is given again.
        Settle(gui, panels);
        Assert.Equal(11, uploads.Count);

        // Its list offers every image in the assets, a JPEG and a TGA among them, and nothing else.
        Click(gui, panels, Middle(panels.SettingsPlaces["icon:pick"]));
        Assert.Equal(
            ["icon:None", "icon:art/logo.png", "icon:art/old.tga", "icon:art/photo.jpg"],
            panels.SettingsPlaces.Keys.Where(key => key.StartsWith("icon:", StringComparison.Ordinal) && key != "icon:pick").Order(StringComparer.Ordinal));
        Click(gui, panels, Middle(panels.SettingsPlaces["icon:art/old.tga"]));
        Assert.Equal("art/old.tga", PlayerSettings.Read(folder.Home).Icon?.Path);
    }

    /// <summary>
    /// A project last opened with another engine is asked about over the editor: Escape does not
    /// answer it, Quit quits and leaves its stamp, and Enter - or Open Anyway, for a newer one -
    /// opens it, stamped with this engine.
    /// </summary>
    [Fact]
    public void TheVersionQuestionIsAskedOverTheEditor()
    {
        using var folder = new Folders("scenes/");
        new ProjectStamp("0.0.1") { VersionControl = ProjectStamp.NoVersionControl }.Write(folder.Home);
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        int quit = 0;

        Assert.True(editor.Questions.Stamp(ask: true, () => quit++));
        Settle(gui, panels);
        Assert.True(panels.VersionShown);
        Assert.NotNull(panels.PlaceOfVersionButton("open"));

        Press(gui, panels, Key.Escape);
        Assert.True(panels.VersionShown);
        Assert.Equal(0, quit);

        Click(gui, panels, Middle(panels.PlaceOfVersionButton("quit")));
        Assert.Equal(1, quit);
        Assert.False(panels.VersionShown);
        Assert.Equal("0.0.1", ProjectStamp.Read(folder.Home)?.Engine);

        Assert.True(editor.Questions.Stamp(ask: true, () => quit++));
        Settle(gui, panels);
        Press(gui, panels, Key.Enter);
        Assert.False(panels.VersionShown);
        Assert.Equal(EngineVersion.Current, ProjectStamp.Read(folder.Home)?.Engine);
        Assert.Equal(ProjectStamp.NoVersionControl, ProjectStamp.Read(folder.Home)?.VersionControl);

        new ProjectStamp("999.0.0").Write(folder.Home);
        Assert.True(editor.Questions.Stamp(ask: true, () => quit++));
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.PlaceOfVersionButton("open")));
        Assert.Equal((1, EngineVersion.Current), (quit, ProjectStamp.Read(folder.Home)?.Engine));
    }

    /// <summary>
    /// Help > About opens over the editor on its Version tab, the engine asked what it is; its tabs
    /// are clicked; a Third-Party row and the website ask the browser for their
    /// pages; Copy Version Info copies what the Version tab says; Escape closes it, and opened again,
    /// it is on its first tab whichever was shown; Close closes it.
    /// </summary>
    [Fact]
    public void HelpAboutShowsTheEditorAndWhatItIsBuiltOn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        editor.About.AskEngine = world.About;
        var panels = new Panels(editor) { UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels) };
        List<Uri> browsed = [];
        editor.About.Browse += browsed.Add;
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help/About"))));
        Settle(gui, panels);
        Assert.True(panels.AboutShown);
        Assert.Equal(AboutTab.Version, editor.About.Tab);
        Assert.Equal("0.20.1", editor.About.Engine?.Bevy);

        Click(gui, panels, Middle(panels.PlaceOfAbout("tab:ThirdParty")));
        Settle(gui, panels);
        Assert.Equal(AboutTab.ThirdParty, editor.About.Tab);
        Click(gui, panels, Middle(panels.PlaceOfAbout("component:Bevy")));
        Assert.Equal([new Uri("https://bevyengine.org")], browsed);

        Click(gui, panels, Middle(panels.PlaceOfAbout("website")));
        Assert.Equal(AboutViewModel.Website, browsed[^1]);

        Click(gui, panels, Middle(panels.PlaceOfAbout("copy")));
        Assert.Equal(editor.About.VersionInfo, gui.Clipboard.Text);

        Press(gui, panels, Key.Escape);
        Settle(gui, panels);
        Assert.False(editor.About.IsOpen);
        Assert.False(panels.AboutShown);

        editor.About.Open();
        Settle(gui, panels);
        Assert.True(panels.AboutShown);
        Assert.Equal(AboutTab.Version, editor.About.Tab);

        Click(gui, panels, Middle(panels.PlaceOfAbout("close")));
        Settle(gui, panels);
        Assert.False(editor.About.IsOpen);
        Assert.False(panels.AboutShown);
    }

    /// <summary>
    /// Edit > Player Data > Clear Preferences asks over the editor: Escape clears nothing, and Clear deletes the game's
    /// preferences, its save left; Show Folder asks for the folder.
    /// </summary>
    [Fact]
    public void PlayerDataIsClearedFromTheEditMenuAfterAQuestion()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        string data = Preferences.InProject(editor.Project.Home);
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "graphics.json"), """{ "abyssPreferences": 1, "Brightness": 1.2 }""");
        File.WriteAllBytes(Path.Combine(data, "save1.dat"), [1, 2, 3]);
        List<string> opened = [];
        editor.PlayerDataFolderRequested += opened.Add;
        var panels = new Panels(editor);
        Settle(gui, panels);

        void Choose(string item)
        {
            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Edit"))));
            System.Numerics.Vector2 at = Center(Assert.NotNull(panels.PlaceOfMenuItem("Edit/Player Data")));
            for (int frame = 0; frame < 20; frame++)
            {
                Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
            }

            Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem($"Edit/Player Data/{item}"))));
            Settle(gui, panels);
        }

        Choose("Clear Preferences");
        Assert.True(panels.PlayerDataShown);
        Press(gui, panels, Key.Escape);
        Settle(gui, panels);
        Assert.False(panels.PlayerDataShown);
        Assert.True(File.Exists(Path.Combine(data, "graphics.json")));

        Choose("Clear Preferences");
        Click(gui, panels, Middle(panels.PlaceOfPlayerDataButton("clear")));
        Settle(gui, panels);
        Assert.False(panels.PlayerDataShown);
        Assert.False(File.Exists(Path.Combine(data, "graphics.json")));
        Assert.True(File.Exists(Path.Combine(data, "save1.dat")));

        Choose("Show Folder");
        Assert.Equal([data], opened);
    }

    /// <summary>
    /// The Inspector's and the Project panel's padlocks, at the right end of each one's tab strip above its content,
    /// lock each and unlock it, the panel staying where it is docked.
    /// </summary>
    [Fact]
    public void ThePadlocksLockAndUnlockTheInspectorAndTheProjectPanel()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        var panels = new Panels(editor);
        Settle(gui, panels);

        foreach (string panel in (ReadOnlySpan<string>)[Panels.Inspector, Panels.Project])
        {
            (System.Numerics.Vector2 Min, System.Numerics.Vector2 Max) padlock = Assert.NotNull(panels.PlaceOfPadlock(panel));
            Func<bool> locked = panel == Panels.Inspector ? () => editor.Inspector.IsLocked : () => editor.Project.IsLocked;

            Click(gui, panels, Middle(padlock));
            Settle(gui, panels);
            Assert.True(locked(), panel);
            Assert.Equal(padlock, panels.PlaceOfPadlock(panel));

            Click(gui, panels, Middle(padlock));
            Settle(gui, panels);
            Assert.False(locked(), panel);
            Assert.Equal(padlock, panels.PlaceOfPadlock(panel));
        }
    }

    /// <summary>
    /// The editor opened after a game hung it, its scene backed up at Play: the crash report and the backup's question
    /// are asked one at a time, the backup's first, each shown and clicked, rather than two modal popups closing each
    /// other every frame, neither seen, while together they keep every click from the editor.
    /// </summary>
    [Fact]
    public void TheQuestionsAfterAHangAreAskedOneAtATime()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        var panels = new Panels(editor);
        string folder = Directory.CreateTempSubdirectory("abyss-crash-report-").FullName;
        try
        {
            string log = Path.Combine(folder, "editor-2026-11-23-07-10-40.log");
            File.WriteAllText(log, "AbyssEngine 0.7.0 on windows x86_64\nthe engine thread has not finished a frame for 10 s\n");
            int restored = 0;
            Settle(gui, panels);

            editor.CrashReport.Offer(new EndedSession(log, "AbyssEngine 0.7.0", DateTimeOffset.UtcNow, Froze: true));
            Assert.True(editor.Questions.AskBackup("ThiefHall", DateTime.UtcNow, () => restored++, () => { }));
            Settle(gui, panels);
            Assert.True(panels.BackupShown);
            Assert.False(panels.CrashReportShown);

            Click(gui, panels, Middle(panels.PlaceOfBackupButton("restore")));
            Assert.Equal(1, restored);
            Settle(gui, panels);
            Assert.False(panels.BackupShown);
            Assert.True(panels.CrashReportShown);

            Click(gui, panels, Middle(panels.PlaceOfCrashReport("dont-send")));
            Settle(gui, panels);
            Assert.False(editor.CrashReport.IsOpen);
            Assert.False(panels.CrashReportShown);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A session that never ended is offered over the editor, what is sent shown with it: Show Log File shows its log,
    /// Escape is Don't Send, and offered again, Don't Send closes it too.
    /// </summary>
    [Fact]
    public void ASessionThatNeverEndedIsOfferedAsAReport()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        var panels = new Panels(editor);
        string folder = Directory.CreateTempSubdirectory("abyss-crash-report-").FullName;
        try
        {
            string log = Path.Combine(folder, "editor-2026-11-22-09-12-55.log");
            File.WriteAllText(log, "AbyssEngine 0.6.1 on windows x86_64\nthe last line before it closed\n");
            var ended = new EndedSession(log, "AbyssEngine 0.6.1", DateTimeOffset.UtcNow, Froze: false);
            List<string> revealed = [];
            editor.CrashReport.RevealRequested += revealed.Add;
            Settle(gui, panels);

            editor.CrashReport.Offer(ended);
            Settle(gui, panels);
            Assert.True(panels.CrashReportShown);
            Assert.NotNull(panels.PlaceOfCrashReport("note"));
            Assert.NotNull(panels.PlaceOfCrashReport("log"));
            Assert.NotNull(panels.PlaceOfCrashReport("send"));

            Click(gui, panels, Middle(panels.PlaceOfCrashReport("show-log")));
            Assert.Equal([log], revealed);

            Press(gui, panels, Key.Escape);
            Settle(gui, panels);
            Assert.False(editor.CrashReport.IsOpen);
            Assert.False(panels.CrashReportShown);

            editor.CrashReport.Offer(ended);
            Settle(gui, panels);
            Assert.True(panels.CrashReportShown);
            Click(gui, panels, Middle(panels.PlaceOfCrashReport("dont-send")));
            Settle(gui, panels);
            Assert.False(editor.CrashReport.IsOpen);
            Assert.False(panels.CrashReportShown);
            Assert.Equal(CrashReportState.Asking, editor.CrashReport.State);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Part of a crash report's log is picked out with the mouse, the pointer over it the text cursor, and
    /// Control+C copies that part alone; Control+A picks all of it.
    /// </summary>
    [Fact]
    public void PartOfACrashReportsLogIsPickedOutAndCopied()
    {
        using World world = Painting();
        var copies = new Copies();
        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, IconFontPath = IconFontPath, FontSize = 15f, Clipboard = copies });
        var editor = new EditorViewModel(new Nowhere());
        var panels = new Panels(editor);
        string folder = Directory.CreateTempSubdirectory("abyss-crash-log-").FullName;
        try
        {
            string log = Path.Combine(folder, "editor-2026-11-28-09-12-55.log");
            File.WriteAllText(log, "AbyssEngine 0.7.1 on windows x86_64\nthe key is gone\n");
            editor.CrashReport.Offer(new EndedSession(log, "AbyssEngine 0.7.1", DateTimeOffset.UtcNow, Froze: false));
            Settle(gui, panels);
            Assert.True(panels.CrashReportShown);

            // "key", from just inside its k to just inside its y, on the log's second line.
            SelectableText text = panels.CrashLogText;
            int line = editor.CrashReport.Log.IndexOf("the key", StringComparison.Ordinal);
            Vector2 from = text.PointOf(line + 4) + new Vector2(1f, 0f);
            Vector2 to = text.PointOf(line + 7) - new Vector2(1f, 0f);
            Frame(gui, panels, GuiInputProbe.At(from.X, from.Y));
            Assert.Equal(ImGuiMouseCursor.TextInput, ImGui.GetMouseCursor());

            DragRow(gui, panels, from, to);
            Settle(gui, panels);
            Assert.Equal("key", text.Selected);

            Keys(gui, panels, GuiInputProbe.Shortcut, Key.C);
            Assert.Equal(["key"], copies.Written);

            Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
            Assert.Equal(editor.CrashReport.Log, text.Selected);
            Assert.True(editor.CrashReport.IsOpen);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A restart for the game's changed Rust is asked over the editor: Escape and Later go on, Enter
    /// and Restart restart, each taking the question down.
    /// </summary>
    [Fact]
    public void TheRestartQuestionIsAskedOverTheEditor()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        var panels = new Panels(editor);
        int restarted = 0;
        int later = 0;

        Assert.True(editor.Questions.AskRestart("Orbit", () => restarted++, () => later++));
        Settle(gui, panels);
        Assert.True(panels.RestartShown);
        Assert.NotNull(panels.PlaceOfRestartButton("later"));

        Press(gui, panels, Key.Escape);
        Assert.Equal((0, 1), (restarted, later));
        Settle(gui, panels);
        Assert.False(panels.RestartShown);

        editor.Questions.AskRestart("Orbit", () => restarted++, () => later++);
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.PlaceOfRestartButton("later")));
        Assert.Equal((0, 2), (restarted, later));

        editor.Questions.AskRestart("Orbit", () => restarted++, () => later++);
        Settle(gui, panels);
        Press(gui, panels, Key.Enter);
        Assert.Equal((1, 2), (restarted, later));

        editor.Questions.AskRestart("Orbit", () => restarted++, () => later++);
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.PlaceOfRestartButton("restart")));
        Assert.Equal((2, 2), (restarted, later));
        Settle(gui, panels);
        Assert.False(panels.RestartShown);
        Assert.Null(editor.Questions.RestartQuestion);
    }
}
