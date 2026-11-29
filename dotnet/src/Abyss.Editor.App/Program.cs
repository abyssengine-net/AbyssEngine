using System.Reflection;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.App;

/// <summary>
/// The editor.
/// </summary>
/// <remarks>
/// <para>
/// <b>An engine that draws an editor, rather than an editor that hosts an engine.</b> The engine
/// owns the process's main thread, opens one window, and draws the interface into the same frame
/// as the scene, so nothing is reparented, nothing is composited by two systems at once, and the
/// viewport is a rectangle the editor declines to draw over.
/// </para>
/// <para>
/// <b>A panel torn off is a window of its own</b>, one the engine opened on the interface's behalf,
/// drawn in the same frame by the same path, with the scene following the Scene panel into
/// whichever window it is in.
/// </para>
/// </remarks>
internal static partial class Program
{
    /// <summary>What the editor's own messages are written to the log as.</summary>
    internal const string LogSource = "editor";

    /// <summary>What the window is called, after the scene and the game: the engine's name and version, <c>AbyssEngine 0.1.0</c>.</summary>
    private static readonly string Title = $"AbyssEngine {EngineVersion.Current}";

    /// <summary>What a scene's notes are written to the log as.</summary>
    private const string SceneSource = "scene";

    /// <summary>What opening a game - building it, loading it - is written to the log as.</summary>
    private const string GameSource = "game";

    /// <summary>What the Project panel does to the project's files - a copy dropped in, a move, a rename, a delete - is written to the log as.</summary>
    private const string ProjectSource = "project";

    /// <summary>What a game's shader read again after it is saved is said under.</summary>
    private const string ShaderSource = "shader";

    /// <summary>How often the panels take a fresh look at the world.</summary>
    /// <remarks>
    /// <para>
    /// Counting entities walks and sorts all of them, so this is a readout refreshed several times
    /// a second rather than every frame. A readout that costs more than what it reports on is a
    /// bad readout - the same rule the sample follows.
    /// </para>
    /// <para>
    /// <b>A time rather than a number of frames</b>: six frames would be ten captures a second at
    /// 60 Hz and forty at 240 Hz, four times the work on the faster display.
    /// </para>
    /// </remarks>
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMilliseconds(100);

    /// <summary>What Build And Run for Android installs and starts the game on the phone with, and follows its log.</summary>
    private static readonly AndroidRunner s_android = new();

    /// <summary>What Build And Run for iOS installs and starts the game in the Simulator with, and follows what it writes.</summary>
    private static readonly IOSRunner s_ios = new();

    /// <summary>
    /// How long after the Package Manager changes a package the game's code is built as soon as the
    /// platform says what changed, which it says a moment after; see <see cref="PackagesViewModel.Changed"/>.
    /// </summary>
    private static readonly TimeSpan PackagesSettle = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How often where the Scene panel looks in each scene is written while it changes, so that an
    /// editor that never closes as it should loses no more of it; see <see cref="SceneViews"/>.
    /// </summary>
    private static readonly TimeSpan ViewsEvery = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Runs the editor, and says why where a panic in the engine stopped it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Single-apartment because the window system wants it: winit calls <c>OleInitialize</c>, and
    /// a multi-threaded apartment makes it fail from inside the native library with a complaint
    /// about drag and drop. It is an attribute on an entry point now rather than a property of a
    /// thread somebody started, which is what makes it hard to lose.
    /// </para>
    /// <para>
    /// <b>Said once the world is gone</b>, and its window with it: a message box runs a loop of
    /// its own, which would hand the editor's window messages that winit's loop, ended, is no
    /// longer there to take.
    /// </para>
    /// </remarks>
    [STAThread]
    private static int Main(string[] args)
    {
        int exit = Open(args);
        if (s_stopped is { } why)
        {
            ErrorDialog.Show(Title, why);
        }

        return exit;
    }

    /// <summary>Why a panic in the engine stopped the editor, said once its world is gone; null while none has.</summary>
    private static string? s_stopped;

    /// <summary>Opens the editor on the project <paramref name="args"/> name and runs it until it is quit or stopped.</summary>
    private static int Open(string[] args)
    {
        Launch launch = Launch.Read(args);

        // What a Mac's menu bar calls the editor, said before AppKit starts, which reads it then; see Panels.NativeMenus.
        if (OperatingSystem.IsMacOS())
        {
            MacMenuBar.Name("Abyss Engine");
        }

        // Said once there is a log to say it in. The engine keeps the log, and which engine this
        // is - the editor's own, or a game's with its Rust plugins in it - is not decided until the
        // game has been built.
        List<(LogSeverity Severity, string Text)> said = [.. launch.Problems.Select(problem => (LogSeverity.Error, problem))];

        // On Linux, the entry a desktop knows the editor's windows by, written before the splash's is made; see
        // DesktopEntry. Not for an editor run by dotnet, whose windows' class is dotnet's name.
        if (OperatingSystem.IsLinux() && Environment.ProcessPath is { } executable && Path.GetFileName(executable) == DesktopEntry.WindowClass)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            try
            {
                DesktopEntry.Offer(DesktopEntry.Folder(Environment.GetEnvironmentVariable, home), executable, Path.Combine(Host.EditorAssets, "icons", "logo", "abyss_256.png"));
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                said.Add((LogSeverity.Warning, $"the editor's desktop entry could not be written, so the taskbar may show its windows as another program's: {refused.Message}"));
            }
        }

        // The engine's SDK this editor carries, offered to every game on the machine before one is
        // built, so a game naming AbyssEngine.Sdk needs no nuget.config of its own; see SdkFeed.
        try
        {
            said.AddRange(SdkFeed.Offer(Path.Combine(AppContext.BaseDirectory, "sdk"), SdkFeed.Folder, SdkFeed.UserSettings, SdkFeed.Packages).Select(line => (LogSeverity.Info, line)));
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            said.Add((LogSeverity.Warning, $"the engine's SDK could not be offered to games, which then need a nuget.config naming it: {refused.Message}"));
        }

        // And the engine's own packages it carries, put in the package registry the person chose,
        // so the Package Manager offers them to any game; see EnginePackages.
        (IReadOnlyList<string> offered, IReadOnlyList<string> notOffered) = EnginePackages.Offer(
            Path.Combine(AppContext.BaseDirectory, EnginePackages.FolderName),
            new PackageRegistry(new EditorPreferences(EditorPreferences.DefaultFile).Registry));
        said.AddRange(offered.Select(line => (LogSeverity.Info, line)));
        said.AddRange(notOffered.Select(line => (LogSeverity.Warning, line)));

        // A build from a script: no window, no GPU and no interface; see BuildWithoutWindow.
        if (launch.Build is { } into)
        {
            return BuildWithoutWindow(launch, into, said);
        }

        // A project or nothing: everything the editor does is done to one.
        if (FindGame(launch) is not { } game)
        {
            return 1;
        }

        // The splash while the editor opens: building the game and starting the engine take
        // seconds with none of the editor's windows on the screen. Its close button stops it
        // opening, the game's build and all. See Splash.
        using var stopping = new CancellationTokenSource();
        using Splash? splash = Splash.Show("Opening…", null, stopping.Cancel);

        // On a Mac the build is run off the main thread, which the splash's window is run on meanwhile.
        (GameBuild? built, string? library) = Splash.Meanwhile(splash, () => OpenGame(game, said, splash, stopping.Token));
        if (stopping.IsCancellationRequested)
        {
            return 0;
        }

        // What the editor says written to a file too from here on, so a crash leaves what led to it behind,
        // and the last session that never ended offered as a report once the editor is open. Not sooner:
        // which native library the engine is, the editor's or the game's, is decided by the game's build.
        SessionLog.CatchUnhandled(LogSource);
        IReadOnlyList<EndedSession> ended = [];
        try
        {
            ended = SessionLog.Begin(CrashReportViewModel.LogFolder, CrashReportViewModel.LogName, Title);
        }
        catch (AbyssException refused)
        {
            said.Add((LogSeverity.Warning, $"the editor's log is not written to a file: {refused.Message}"));
        }

        // The game's assets and scripts, even when it did not build: its scenes and its files are
        // still there, and a scene naming a component that did not build says so when it is opened.
        Host.OpenGame(game);

        // All of it named as the world is made, since the game's plugins are installed last and find
        // what is there; see WorldSetup. The asset root is stated rather than left to the renderer's
        // default: it is the only boundary between a path and the disk, and an editor should know
        // where its project is rather than inherit a guess.
        splash?.Say("Starting the engine…");

        // Where the window was when it was last open, from the layout file, which the interface reads
        // the rest of only once the window is there.
        EditorWindowPlace? place = EditorWindowPlace.Read(EditorPreferences.LayoutFile);
        (int width, int height) = place?.Logical ?? (1440, 810);
        using World world = World.Create(new WorldSetup
        {
            Window = new WindowSetup($"{game.Name} — {Title}", width, height)
            {
                Place = place is { } at ? (at.X, at.Y) : null,
                Maximized = place?.Maximized ?? false,
            },
            Assets = new AssetSetup(Host.AssetRoot),
            Rendering = new RenderSetup(),
            Audio = true,
        });

        if (stopping.IsCancellationRequested)
        {
            SessionLog.End();
            return 0;
        }

        foreach ((LogSeverity severity, string text) in said)
        {
            Log.Write(severity, GameSource, text);
        }

        // Its packages before anything is read, so a scene naming a file in one finds it; one come
        // or gone while the editor is open is put in or taken out as the Project panel sees it. A
        // folder that is not a package is said by the panel.
        GamePackages.PutInto(world, game.Folder);
        ListPackages(game.Folder);

        world.EnablePainting();

        // The window's close button and Alt+F4 ask, rather than close: the open scene's changes are
        // asked about first; see Quit, below.
        world.HoldWindowClose(true);

        // Two walks of the same folder, for two different questions. The first asks what every
        // file is *called* - minting an identity for anything that has none, so a scene saved from
        // here survives the file being moved later. The second asks what is *in* it, for the
        // browser.
        Scene.ScanAssets();

        // And what a game loads while it plays or is edited is found the same way; see SceneLoader.
        world.SceneLoader.Database = Scene.Assets;
        world.SceneLoader.Prefabs = new PrefabFolder(Scene.Assets);

        // What a scene loads is kept, as an undo may name it again after the entity holding it has
        // gone; what a game played loaded is given back when it stops.
        world.SceneLoader.LetsGo = false;

        // Before any scene is opened, because a component a world has not registered is one a
        // scene cannot build. Built and loaded again from here on as the game's C# changes.
        splash?.Say($"Loading {game.Name}'s scripts…");
        using GameScripts scripts = Scripts(world, game, built, library);

        // From the oldest line the engine still holds rather than from now: what Bevy said while
        // the window and the renderer were coming up - which adapter it picked, above all - was
        // said before there was a panel to show it, and is worth reading.
        var logs = new LogReader();

        var host = new Host();
        var editor = new EditorViewModel(host);

        // What builds the game's executable, beside its pack: the game's own project; see GameBuilder.
        editor.Build.Publisher = game;

        // And the game looked at with Git, for Window > Version Control and the Project panel's marks.
        editor.UsesGit = true;

        // A game's C# components, its packages' among them, headed by their own names with their
        // namespace beside: those the last build registered, as each build replaces them.
        editor.Inspector.Declared = name => scripts.Components.Any(component => component.Name == name);
        var scene = new Scene(world) { Writing = built?.Writing ?? SceneWriting.Default };

        // The UI document open on its own, beside the scene it sets aside.
        var documents = new Documents(editor, scene, world);

        // The namespace a script made in the Project panel is written in: the game's, as its last build
        // said, or as the SDK would make it of its name before one has.
        string scriptNamespace = built?.RootNamespace ?? ComponentScript.Namespace(game.Name);

        // The assembly a script is built into, as the inspector names it: the file the last build made.
        string? assembly = built is { Built: true, Assembly: { } made } ? Path.GetFileName(made) : null;
        // Over the Scene panel, the lights' and cameras' icons, the outline of what is picked and what
        // the game draws with its gizmos, asked of the world as the interface is drawn, inside its frame.
        var overlay = new WorldOverlay(world);
        var panels = new Panels(editor) { Overlay = overlay };
        panels.MainWindow = place;

        // A texture's preview, under its import settings, is a paint texture of its own.
        panels.UploadTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels);
        panels.UploadNearestTexture = (texture, width, height, pixels) => world.SetPaintTexture(texture, width, height, pixels, nearest: true);

        // A picked Tilemap, as the Scene panel's tools paint it.
        panels.Tiles = new WorldTileSurface(world);

        // The plugins' windows draw from the world as the panels are drawn, on this thread.
        panels.World = world;

        // Back from the middle of the scene far enough to see all of it, looking at it, which is where
        // the camera stood before it could fly: the middle its pivot, so an orbit turns round it.
        editor.Scene.Camera.LookAt(
            System.Numerics.Vector3.Zero,
            System.Numerics.Quaternion.Identity,
            FlyCamera.SizeFor(scene.Framed),
            instant: true);

        // What Play plays: the game's plugins. Made before the first frame, which would otherwise be
        // the game's first; what always runs and the editor's own are built now.
        List<string> unbuilt = [];
        using var play = new PlayMode(world, Plugins(game, scripts.Code, scripts.Packages), scene.Camera, unbuilt);

        // What the game's C# draws with its gizmos, drawn over the Scene panel with what its Rust draws.
        overlay.Drawn = play.Drawn;

        foreach (string note in unbuilt)
        {
            Log.Write(LogSeverity.Warning, GameSource, note);
        }

        // A game that did not build has nothing to play, and says so rather than playing half of
        // itself, whose other half would be whatever the last build left. Again after a rebuild that
        // failed, until one does not.
        string? unplayable = scripts.Code is null ? Unplayable(game.Name) : null;

        // A rebuild that finished while the game played, which is loaded when it stops.
        GameBuild? waiting = null;
        bool focused = false;

        // When the Package Manager last changed a package, and the build of the game's Rust whose
        // restart was put off with Later, so it is not asked about again until the Rust changes again.
        long? packagesChanged = null;
        string? putOff = null;

        // A component being renamed with its file, in the game's C#; and whether the scripts are
        // to be built again once the build running now has finished, since the rename changed them
        // under it.
        Task<ComponentRenamed>? renaming = null;
        bool buildAgain = false;

        // The components renamed since the game's scripts last loaded, by their old names and new.
        List<(string Was, string Now)> renamedSinceLoad = [];

        // What the history held when Play was pressed, which Stop goes back to.
        History.Bookmark? beforePlay = null;

        // Says what has just happened, over the readout, for long enough to read it.
        var notice = new Notice();

        // What went wrong opening the game is the first thing to know, before the readout.
        if (said.FirstOrDefault(line => line.Severity == LogSeverity.Error) is { Text: { } first })
        {
            notice.Say(first);
        }

        // What the editor costs, smoothed. A number that jumps every frame cannot be read, and the
        // question somebody has is whether the editor is keeping up rather than what one frame did.
        float frameMs = 0f;
        var sinceRefresh = System.Diagnostics.Stopwatch.StartNew();

        editor.Project.Scan(Host.AssetRoot, Scene.Assets, Host.Beside);

        // The file the open scene is read from and saved to, once it has been opened or saved: null
        // for one no file holds, which a Save asks where to write.
        string? sceneFile = null;

        // The open scene's unsaved changes backed up into the project's cache, as Preferences says, to
        // be restored as the scene opens after a crash or a game that hung the editor; see SceneBackups.
        SceneBackups? backups = editor.Project.Home.Length > 0 ? SceneBackups.InProject(editor.Project.Home) : null;
        var backupClock = System.Diagnostics.Stopwatch.StartNew();
        bool backedUpAtPlay = false;
        void BackUp() => backups?.Write(BackupKey(editor, sceneFile), scene.Capture, editor.History.Edits);

        // What changes in the project's folders while the editor is open, from anywhere: the browser
        // is read again once it is quiet; see ProjectWatcher.
        using var watcher = new ProjectWatcher(editor.Project.TopPaths);

        // And a game's shaders saved, each read again, so what is drawn with it changes as it is saved.
        using var shaders = new SaveWatcher(game.Shaders, "*.w?sl");

        // And its material files: each edit in the inspector saved to its file, and one saved by
        // anything else read again; see MaterialFileSaver.
        editor.Saver.Root = Host.AssetRoot;
        using var materials = new SaveWatcher(Host.AssetRoot, "*" + MaterialFiles.Extension);

        // And the animator controllers, so one changed elsewhere is shown and run as it is now.
        using var controllers = new SaveWatcher(Host.AssetRoot, "*" + ControllerFiles.Extension);

        // And the clip files, so a sprite plays a clip as it is saved.
        using var animationClips = new SaveWatcher(Host.AssetRoot, "*" + AnimationClipFiles.Extension);

        // And the stylesheets, so a document is styled by a sheet as it is saved.
        using var styleSheets = new SaveWatcher(Host.AssetRoot, "*" + StyleSheetFiles.Extension);

        // And the UI documents, so what shows one - the game playing, or a preview - shows it as it
        // is saved, by its own Inspector or anything else.
        using var uiDocuments = new SaveWatcher(Host.AssetRoot, "*" + UiDocumentFiles.Extension);

        // And each data asset, read again the next time the game asks for it, its inspector shown it.
        using var dataAssets = new SaveWatcher(Host.AssetRoot, "*" + DataAssetFile.Extension);

        // And the prefabs, so one written again by anything else - a text editor, a tool, a pull - is
        // what the open scene's instances of it are built of, as one written by the editor is.
        using var prefabFiles = new SaveWatcher(Host.AssetRoot, "*" + SceneFile.PrefabExtension);

        // And the files the editor imports, so an image a paint program saves over in place, which the project's
        // watcher does not hear, is imported again as it is saved; a model or a sound too.
        using var imported = new SaveWatcher(Host.AssetRoot, SaveWatcher.ImportedFiles);

        // And the sidecars, so one written by anything else - a pull, a merge - gives its file the
        // identity, address and import settings it says now; see ProjectViewModel.Reread.
        using var sidecars = new SaveWatcher(Host.AssetRoot, "*" + AssetDatabase.Sidecar);

        // And the game's keys written from them, so a code editor shows an asset made addressable,
        // renamed or deleted at once; see AddressesWriter.
        using var addresses = new AddressesWriter(game.Folder, Host.AssetRoot, game.Shaders, scriptNamespace);

        // And the scenes, so the open one's file written by anything else is opened again, or asked
        // about where the scene has unsaved changes; see Scene.ChangedOnDisk.
        using var sceneSaves = new SaveWatcher(Host.AssetRoot, "*" + SceneFile.SceneExtension);
        bool sceneWritten = false;

        // A component renamed rewrites the scenes that name it, the open one's file among them: the
        // editor's own write, and no change by another program.
        void Rewrote(ScenesRenamed scenes)
        {
            if (sceneFile is { } open
                && scenes.Rewritten.Contains(Path.GetRelativePath(Host.AssetRoot, open).Replace(Path.DirectorySeparatorChar, '/'), StringComparer.OrdinalIgnoreCase))
            {
                scene.Know(open);
            }
        }

        // And every file of the game's packages, each read again as the project's of its kind is.
        using var packageSaves = new SaveWatcher(Path.Combine(game.Folder, GamePackages.FolderName), "*");

        // And what comes and goes in them, which with what is saved keeps packages/.gitignore as the
        // packages are: each engine package as installed left out of git, one changed kept; see
        // PackageIgnoring.
        using var packageFiles = new ProjectWatcher([Path.Combine(game.Folder, GamePackages.FolderName)]);
        var ignoring = new PackageIgnoring(game.Folder);
        void KeepIgnored()
        {
            foreach ((LogSeverity severity, string text) in ignoring.Update())
            {
                Log.Write(severity, GameSource, $"{game.Name}: {text}");
            }
        }

        KeepIgnored();
        string playing = game.Name;

        // What a build of the game's scripts made, once it has finished: loaded now, or when the
        // game stops if it is playing. One that failed loads nothing, and the game is not played
        // until one builds.
        void Rebuilt(GameScripts scripts, GameBuild finished)
        {
            foreach (string line in finished.Restored)
            {
                Log.Write(LogSeverity.Info, GameSource, $"{scripts.Name}: {line}");
            }

            if (!finished.Built)
            {
                Log.Write(
                    LogSeverity.Error,
                    GameSource,
                    $"{scripts.Name} did not build, so what was loaded stays. {finished.Errors.Count} errors follow.");

                foreach (string error in finished.Errors)
                {
                    Log.Write(LogSeverity.Error, GameSource, error);
                }

                unplayable = Unplayable(scripts.Name);
                Failed(notice, $"{scripts.Name} did not build: its errors are in Logs, and what was loaded stays");
                return;
            }

            // What its project file says now, which a change to it is what rebuilt it for.
            scene.Writing = finished.Writing;
            scriptNamespace = finished.RootNamespace ?? scriptNamespace;
            addresses.Namespace = scriptNamespace;
            assembly = Path.GetFileName(finished.Assembly) ?? assembly;

            if (play.IsPlaying)
            {
                waiting = finished;
                notice.Say($"{scripts.Name} built, and its scripts are loaded when the game stops");
                return;
            }

            Reload(finished);
        }

        // Loads what a build made in place of what was loaded, and says what did not come across.
        void Reload(GameBuild finished)
        {
            GameReload reloaded = scripts.Reload(world, finished);
            List<string> notes = [.. reloaded.Notes];

            if (reloaded.Loaded)
            {
                // What always runs and the editor's own, drawing over the Scene panel among other
                // things, are built from the build just loaded; the last one's are let go of.
                play.Reload(Plugins(game, scripts.Code, scripts.Packages), notes);

                // Nothing is gone: a component no build declares now is kept where it was, under the
                // id every change to it was made through, so those changes can still be taken back.
                int forgotten = editor.History.Move(reloaded.Moves, []);
                if (forgotten > 0)
                {
                    notes.Add(forgotten == 1
                        ? "one change could not be carried across, so it and what came before it cannot be undone"
                        : $"{forgotten} changes could not be carried across, so they and what came before them cannot be undone");
                }

                // And what was copied, kept as the components were, for the same reason.
                if (editor.ForgetCopied(reloaded.Moves, []))
                {
                    notes.Add("what was copied carried a component built again, so it is not pasted: copy it again");
                }

                RenameAgainInScenes(notes);

                unplayable = null;
                editor.RequestCapture();
            }

            if (reloaded.RustChanged)
            {
                notes.Add($"{scripts.Name}'s Rust changed too, and is loaded when the editor next starts: a process runs " +
                    "the engine it started with");

                // And a restart offered, which loads it: once for each build of it, so Later is not
                // asked again at every build of the C# until the Rust changes again.
                string? rust = finished.Library is { } library && File.Exists(library) ? GameLibrary.Identity(library) : null;
                if (rust != putOff)
                {
                    editor.AskRestart(scripts.Name, () => Restart(), () => putOff = rust);
                }
            }

            Said(
                notice,
                reloaded.Loaded
                    ? $"reloaded {scripts.Name}'s scripts, built in {finished.Took.TotalSeconds:F1} s"
                    : $"{scripts.Name}'s scripts could not be loaded, so what was loaded stays",
                notes,
                GameSource,
                reloaded.Told);
        }

        // Builds the game's scripts, saying so, unless a build is running.
        void Refresh(GameScripts scripts)
        {
            notice.Say(scripts.Refresh()
                ? $"building {scripts.Name}'s scripts..."
                : $"{scripts.Name}'s scripts are being built already");
        }

        // A component's file renamed in the Project panel renames the component: in the game's C#
        // on a thread of its own, since Roslyn takes a moment, and then in the scenes, here. See
        // ComponentRenames.
        void RenameWithFile(FileChange change)
        {
            string file = Path.Combine(editor.Project.Home, change.To.Replace('/', Path.DirectorySeparatorChar));
            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return;
            }

            if (ComponentRenames.Plan(change.From, file, text, (was, now) => ComponentRenames.Taken(world, was, now)) is not { } plan)
            {
                return;
            }

            if (plan.Why is null && renaming is not null)
            {
                plan = plan with { Why = $"{plan.Was.Name} keeps its name: the scripts are still being changed for the last rename" };
            }

            if (plan.Why is { } why)
            {
                Log.Write(LogSeverity.Warning, ProjectSource, why);
                notice.Say($"{change.Said}; {why}");
                return;
            }

            notice.Say($"{change.Said}; renaming the component {plan.Was.Name} to {plan.Now.Name} in {game.Name}'s scripts...");
            IReadOnlyList<string> references = ComponentRenames.References(scripts.Built);
            renaming = Task.Run(() => ComponentRenames.Rename(game.Folder, plan, references));
        }

        // What renaming a component in the game's C# did: the scenes are rewritten to its new name,
        // the world takes the two names as one until the code is built again, and it is built.
        void Renamed(Task<ComponentRenamed> done)
        {
            if (done.Status != TaskStatus.RanToCompletion || done.Result.Why is not null)
            {
                string why = done.Status == TaskStatus.RanToCompletion
                    ? done.Result.Why!
                    : $"the component was not renamed: {done.Exception?.InnerException?.Message}";
                Log.Write(LogSeverity.Warning, ProjectSource, why);
                notice.Say(why);
                return;
            }

            ComponentRenamed result = done.Result;
            (DeclaredComponent was, DeclaredComponent now) = (result.Plan.Was, result.Plan.Now);
            List<string> files = [.. result.Scripts.Select(Path.GetFileName).OfType<string>()];
            List<string> notes = [];

            string what;
            if (was.Name != now.Name)
            {
                world.SayRenamed(was.Name, now.Name);

                ComponentRenames.Chain(renamedSinceLoad, was.Name, now.Name);

                ScenesRenamed scenes = ComponentRenames.RenameInScenes(game.Folder, game.Assets, was, now);
                Rewrote(scenes);
                files.AddRange(scenes.Rewritten.Select(Path.GetFileName).OfType<string>());
                notes.AddRange(scenes.Notes);
                what = $"renamed the component {was.Name} to {now.Name} in {ComponentRenames.Listed(files)}";
            }
            else
            {
                what = $"renamed the struct {was.Type} to {now.Type} in {ComponentRenames.Listed(files)}; scenes call it {was.Name} still, as its [AbyssComponent] says";
            }

            Log.Write(LogSeverity.Info, ProjectSource, what);
            foreach (string note in notes)
            {
                Log.Write(LogSeverity.Warning, ProjectSource, note);
            }

            // Built now rather than when somebody next comes back to the editor, which they have
            // not left: the rename was made in it.
            buildAgain = !scripts.Refresh();
            string building = $"building {scripts.Name}'s scripts...";
            notice.Say(notes.Count > 0
                ? $"{what}; {building} — {notes.Count} notes in Logs, the first: {notes[0]}"
                : $"{what}; {building}");
        }

        // Once the build declaring a renamed component's new name has loaded, the scenes are
        // rewritten again: one saved since the rename wrote the name the world had then.
        void RenameAgainInScenes(List<string> notes)
        {
            foreach ((string was, string now) in renamedSinceLoad.Where(pair => world.ComponentByName(pair.Now) is not null).ToList())
            {
                ScenesRenamed scenes = ComponentRenames.RenameInScenes(game.Folder, game.Assets, was, now);
                Rewrote(scenes);
                notes.AddRange(scenes.Rewritten.Select(scene => $"{scene} was saved naming {was} after it was renamed, and names {now} now"));
                notes.AddRange(scenes.Notes);
                renamedSinceLoad.Remove((was, now));
            }
        }

        editor.Play.PlayRequested += () => host.Post(_ =>
        {
            // What plays is the scene set aside, which a document open on its own gives back first.
            if (editor.Stage is not null)
            {
                LeaveDocument("before playing", () => editor.Play.Play.Execute(null));
                return;
            }

            if (unplayable is not null)
            {
                Failed(notice, unplayable);
                return;
            }

            // The scene's changes backed up first, as Preferences says: a game that hangs the editor
            // does so as it plays, where no backup is made, so these are the changes it would lose.
            if (backups is not null && backups.DueAtPlay(editor.Preferences.Backups, editor.History.Unsaved, editor.History.Edits))
            {
                BackUp();
            }

            backedUpAtPlay = backups?.Holds(editor.History.Edits) ?? false;
            beforePlay = editor.History.Mark();

            // What the game loads while it plays is found as the editor finds a file: by identity,
            // where it moved, and its prefabs from the project's.
            world.SceneLoader.Database = Scene.Assets;
            world.SceneLoader.Prefabs = new PrefabFolder(Scene.Assets);

            List<string> notes = [];

            // The game's scripts loaded afresh, so their static fields start as they do in the game
            // on its own rather than as the last play left them; what always runs and the editor's
            // own built again from them.
            long loading = System.Diagnostics.Stopwatch.GetTimestamp();
            if (scripts.LoadAgain(world, notes))
            {
                play.Reload(Plugins(game, scripts.Code, scripts.Packages), notes);
                Log.Write(LogSeverity.Info, GameSource, $"{scripts.Name}'s scripts loaded again in {System.Diagnostics.Stopwatch.GetElapsedTime(loading).TotalMilliseconds:F0} ms");
            }

            // What the game is as its code asks, from Player as it is now; its display kept as it is
            // set, and not applied to the editor's window, which the game's is not.
            PlayerSettings player = ReadPlayer(editor.Project.Home);
            world.Application.Start(player, player.ProductOr(game.Name), inEditor: true);
            world.Display.Start(player.Fullscreen, vsync: true, applies: false);

            // The cursor free and shown, as a game on its own starts.
            world.Cursor.Unlock();
            world.Cursor.Show();

            // The game's input actions as its file says them now, every player starting again.
            (InputActions input, string? unbound) = editor.Project.Home.Length > 0
                ? Player.InputIn(editor.Project.Home)
                : (InputActions.Default(), null);
            if (unbound is not null)
            {
                notes.Add($"{InputActions.PathName} could not be read, so the game has the default input actions: {unbound}");
            }

            // What its players bind is kept in the project's cache, apart from the built game's, and
            // read back as the actions are used.
            world.Preferences.UseFolder(editor.Project.Home.Length > 0 ? Preferences.InProject(editor.Project.Home) : null);
            world.UseInputActions(input);

            // And its interface as Project Settings says, as the game may lay it out otherwise.
            editor.Ui.Retell();

            // And its clock, as the game may have changed its time scale the last time it played; and
            // the settings its code declares, as the files say, which the snapshot Play takes keeps.
            editor.Time.Retell();
            editor.SettingsPages.Retell();

            // And its strings, in the language its Localization settings start it in, its player's
            // choice read from the project's cache.
            editor.Localization.Retell(playing: true);

            // And its add-ons, the project's add-on groups, every one attached, or none until the game
            // downloads it, as the Game panel says.
            editor.AddOnSettings.Retell(playing: true);

            play.Play(notes);
            editor.Play.Report(play.State);
            Said(notice, $"playing {playing}: the scene is put back on Stop, and a material file changed stays changed", notes);
        });

        editor.Play.StopRequested += () => host.Post(_ =>
        {
            // What Stop puts back is the scene set aside, which a document opened as the game played
            // gives back first.
            if (editor.Stage is not null)
            {
                LeaveDocument("before stopping", () => editor.Play.Play.Execute(null));
                return;
            }

            if (play.Stop() is not { } restored)
            {
                return;
            }

            // The clock as Project Settings says, whatever the game made of its time scale; and the
            // settings its code declares as their files say, a page's edit while it played included.
            editor.Time.Retell();
            editor.SettingsPages.Retell();

            // And its strings shown in the default language again, whichever the game was in.
            editor.Localization.Retell(playing: false);

            // And none of the add-ons the game played with, nor what it downloaded of them.
            editor.AddOnSettings.Retell(playing: false);

            // What the game took away is back as other entities, which what was done to them before
            // Play, and is undone now, has to find.
            editor.Respawned(restored.Respawned);
            scene.Respawned(restored.Respawned);

            if (beforePlay is not null)
            {
                editor.History.ReturnTo(beforePlay);
                beforePlay = null;

                // Put back as it was at Play, which the backup held then, it holds it still.
                if (backedUpAtPlay)
                {
                    backups?.Holding(editor.History.Edits);
                }
            }

            editor.Play.Report(play.State);
            Said(notice, Stopped(restored), []);

            // What was built while the game played is loaded now it has stopped.
            if (waiting is { } built)
            {
                waiting = null;
                Reload(built);
            }

            // And a prefab that changed while it played is what its instances are built of now.
            Brought(editor, play, scene);
        });

        editor.Play.PauseRequested += paused => host.Post(_ =>
        {
            play.Pause(paused);
            editor.Play.Report(play.State);
        });

        editor.Play.StepRequested += () => host.Post(_ =>
        {
            // A step of a game playing goes on with a document open; one starting it goes back to the
            // scene first.
            if (editor.Stage is not null && !play.IsPlaying)
            {
                LeaveDocument("before playing", () => editor.Play.Step.Execute(null));
                return;
            }

            if (unplayable is not null)
            {
                Failed(notice, unplayable);
                return;
            }

            beforePlay ??= editor.History.Mark();
            List<string> notes = [];
            play.Step(notes);
            editor.Play.Report(play.State);

            if (notes.Count > 0)
            {
                Said(notice, $"playing {playing}, one frame at a time", notes);
            }
        });

        // Instance in Scene: one change, as what the Create menu makes is, at the top of the open scene
        // or under a prefab's top entity, which Ctrl+Z takes back; said where it cannot be.
        editor.Project.InstanceRequested += path => editor.Instance(path, null);

        // A prefab double-clicked in the Project panel opens on its own, as a UI document does, the
        // open scene set aside with its changes and drawn again once it is left; a model too, its
        // prefab looked at and never changed. Not while the game plays, as a scene is not opened.
        editor.Project.PrefabRequested += (path, model) =>
        {
            if (editor.Stage?.Path == path)
            {
                return;
            }

            if (play.IsPlaying)
            {
                notice.Say($"stop the game first: while it plays, what is drawn is the game's, and {Path.GetFileName(path)} is opened over the scene");
                return;
            }

            host.Post(_ => LeaveDocument(Opening(path), () => OpenPrefab(host, documents, scene, notice, path, model)));
        };

        // A model imported again has its prefab made again, which every instance of it in the open
        // scene is brought up to date with, what the scene changed in each kept.
        editor.Models.PrefabMade += _ => host.Post(_ => Brought(editor, play, scene));

        // And a prefab an Apply wrote, or its undo, at once: what the undo does next waits for it.
        editor.PrefabsWritten += () => Brought(editor, play, scene);

        // What the hierarchy's Create menu makes goes into the open scene, as a file's entities do;
        // or into the UI document open on its own.
        editor.Maker = (_, document) => scene.Make(document);
        editor.MadeIn = () => scene.MadeIn;

        // The Scene panel's camera is the editor's, which an undo of a Tools command leaves alone.
        editor.CameraEntity = scene.Camera;

        // A prefab made of an entity is written as the game's scenes are; and what the editor says of
        // what it did, or would not, held in the status line long enough to read.
        editor.Writing = () => scene.Writing;
        editor.Said += notice.Say;

        // A UI document double-clicked in the Project panel opens on its own, the open scene set
        // aside with its changes, as a prefab opens; not while the game plays, as a scene does not.
        // While the game plays too: saved, the game shows it again as it is written; and Stop goes
        // back to the scene first, as Play does.
        editor.Project.DocumentRequested += path =>
        {
            if (editor.Stage?.Path == path)
            {
                return;
            }

            host.Post(_ => LeaveDocument(Opening(path), () => OpenDocument(host, documents, scene, notice, path)));
        };

        // A script opens where the platform opens a C# file: in the code editor somebody already uses.
        editor.Project.OpenRequested += path => OpenInEditor(notice, path);

        // Signed in to the website through its page in the browser, what it says said in the status bar; the
        // computer's sign-in, which the Hub and every editor version share, read at once.
        editor.Account.BrowserRequested += address => OpenInBrowser(notice, address);
        editor.Account.Said += notice.Say;
        editor.Account.Begin();

        // Help > About: what the engine says of itself, and its links in the browser.
        editor.About.AskEngine = world.About;
        editor.About.Browse += address => OpenInBrowser(notice, address);
        editor.About.OpenFile += path => Program.Opened(notice, path, Path.GetFileName(path));

        // The last session that never ended, offered as a report; and Help > Report a Bug and Show Log Folder.
        editor.CrashReport.AskEngine = world.About;
        editor.CrashReport.Browse += address => OpenInBrowser(notice, address);
        editor.CrashReport.RevealRequested += path => Reveal(notice, path);
        editor.CrashReport.OpenFolderRequested += folder => OpenFolder(notice, folder);

        // Edit > Player Data > Show Folder: the player's data the game keeps as it plays here.
        editor.PlayerDataFolderRequested += folder => OpenFolder(notice, folder);
        // Remembered until it is answered, so one the editor closed over, crashed over or hid is offered again.
        editor.CrashReport.UnansweredFile = Path.Combine(CrashReportViewModel.LogFolder, CrashReportViewModel.UnansweredName);
        editor.CrashReport.OfferNewest(ended);

        // Help > Manual, a component's ? and F1: the manual's pages in the browser, a C# component's as it names one.
        editor.Manual.Browse += address => OpenInBrowser(notice, address);
        editor.Services.Browse += address => OpenInBrowser(notice, address);
        editor.LargeFiles.Browse += address => OpenInBrowser(notice, address);
        editor.Manual.Declared = name => scripts.Documented.TryGetValue(name, out (string Type, string? Page) declared) ? declared : null;

        // A stylesheet's rules edited in the Style Sheets panel, read and written by the engine; a
        // rule opened at its line in the code editor, where the code editor can be told one.
        editor.StyleSheets.Engine = new WorldStyleSheets(world);
        editor.StyleSheets.OpenRequested += (file, line) => OpenAtLine(notice, file, line);
        editor.Logs.OpenRequested += (file, line) => OpenAtLine(notice, file, line);
        editor.Project.RevealRequested += path => Reveal(notice, path);

        // Build Settings' Show in Explorer, and Build And Run once the game is built.
        editor.BuildSettings.RevealRequested += path => Reveal(notice, path);
        editor.Screenshots.RevealRequested += path => Reveal(notice, path);
        editor.Screenshots.OpenRequested += folder => OpenFolder(notice, folder);
        editor.Video.RevealRequested += path => Reveal(notice, path);
        editor.Video.OpenRequested += folder => OpenFolder(notice, folder);

        // A video is of the game playing: asked for while it is not, the game is played first.
        editor.Video.PlayWanted += () =>
        {
            if (!editor.Play.IsPlaying)
            {
                editor.Play.Play.Execute(null);
            }
        };
        editor.BuildSettings.RunRequested += built => RunBuilt(editor.AddOnSettings, built, editor.Project.Home);

        // Where the Scene panel looked in each of the game's scenes, and the scene open last: the
        // editor opens again on that scene, and each scene opened is looked at from where it was left.
        var views = new SceneViews();
        if (views.Open(editor.Project.Home) && views.Problem is { } unread)
        {
            Log.Write(LogSeverity.Warning, ProjectSource, unread);
        }

        // And the windows the game's plugins and its packages' give: which are open, and what each
        // one's state holds, each person's own, kept beside it.
        PluginWindowsViewModel pluginWindows = editor.PluginWindows;
        pluginWindows.PathOf = id => editor.Project.Database.PathOf(id);
        pluginWindows.IdOf = path => editor.Project.Database.IdOf(path);
        if (pluginWindows.Load(editor.Project.Home) && pluginWindows.Problem is { } unkept)
        {
            Log.Write(LogSeverity.Warning, ProjectSource, unkept);
        }

        var sinceViews = System.Diagnostics.Stopwatch.StartNew();
        int menusVersion = -1;
        int windowsVersion = -1;
        string? viewedFile = null;
        AssetGuid viewed = AssetGuid.None;
        string? viewsProblem = null;
        string? windowsProblem = pluginWindows.Problem;

        // Written as it changes, every ViewsEvery at most, and as the editor closes; a write that
        // fails is said once.
        void SaveViews()
        {
            views.Save();
            if (views.Problem is { } failed && failed != viewsProblem)
            {
                Log.Write(LogSeverity.Warning, ProjectSource, failed);
            }

            viewsProblem = views.Problem;
            pluginWindows.Save();
            if (pluginWindows.Problem is { } unwritten && unwritten != windowsProblem)
            {
                Log.Write(LogSeverity.Warning, ProjectSource, unwritten);
            }

            windowsProblem = pluginWindows.Problem;
            sinceViews.Restart();
        }

        // The Profiler: recording while it is open and its Record is on, the engine timing its side
        // and the game's systems timed as they run; as each frame ends, what the editor took of it
        // and counted is told, and what the engine finished of the frames before taken.
        bool profiling = false;
        string[] profileStages = [];
        string[] profileParts = [];
        var engineFrames = new ProfiledFrame[64];
        var renderFrames = new ProfiledRender[64];
        long processBytes = 0;
        int drawn = 0;
        long profiled = 0;
        void Profile(double gameMs, double interfaceMs)
        {
            ProfilerViewModel profiler = editor.Profiler;
            bool wanted = profiler.Recording && panels.ProfilerShown;
            if (wanted != profiling)
            {
                profiling = wanted;
                world.RecordProfile(wanted);
                play.Timings = wanted ? profiler : null;
                profiler.Restarted();
            }

            if (!profiling)
            {
                return;
            }

            if (profileStages.Length == 0)
            {
                profileStages = [.. Enumerable.Range(0, ProfiledFrame.MaxStages)
                    .Select(index => world.ProfilePartName(ProfilePart.Stage, index))
                    .TakeWhile(name => name.Length > 0)];
                profileParts = [.. Enumerable.Range(0, ProfiledRender.PartCount).Select(index => world.ProfilePartName(ProfilePart.Render, index))];
            }

            // The platform's count of the editor's memory and what the cameras drew, every tenth frame.
            if (profiled++ % 10 == 0)
            {
                processBytes = Environment.WorkingSet;
                drawn = (int)world.VisibleCount();
            }

            profiler.HostFrameEnded(
                world.ProfileFrame(),
                gameMs,
                interfaceMs,
                new ProfileCounters(GC.GetTotalMemory(false), processBytes, editor.Hierarchy.Total, drawn, GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)));

            int taken;
            do
            {
                taken = world.TakeProfiledFrames(engineFrames);
                for (int at = 0; at < taken; at++)
                {
                    profiler.EngineFrame(engineFrames[at], profileStages);
                }
            }
            while (taken == engineFrames.Length);

            do
            {
                taken = world.TakeProfiledRenders(renderFrames);
                for (int at = 0; at < taken; at++)
                {
                    profiler.RenderFrame(renderFrames[at], profileParts);
                }
            }
            while (taken == renderFrames.Length);
        }

        // A scene file's identity, which what is kept of it goes by; none for a scene never saved.
        AssetGuid SceneId(string? file) => file is { Length: > 0 }
            ? editor.Project.Database.IdOf(Path.GetRelativePath(Host.AssetRoot, file).Replace(Path.DirectorySeparatorChar, '/'))
            : AssetGuid.None;

        // An empty scene left where a file could not be opened once the open one had gone: no file
        // holds it, so a save asks where.
        void Untitled() => sceneFile = null;

        // A scene opened, looked at from where it was left; whether it was.
        bool Opened(string chosen)
        {
            sceneFile = chosen;
            if (views.Of(SceneId(chosen)) is not { } kept)
            {
                return false;
            }

            editor.Scene.Camera.PutBack(kept);
            return true;
        }

        // A scene double-clicked in the Project panel opens as one picked in File > Open does, and
        // not while the game plays, as Open does not.
        editor.Project.SceneRequested += path =>
        {
            if (play.IsPlaying)
            {
                notice.Say("stop the game first: while it plays, what is open is the game's, and Stop puts the scene back");
                return;
            }

            LeaveDocument(Opening(path), () => editor.Leave(Opening(path), () => OpenFile(host, editor, scene, notice, backups, path, chosen => Opened(chosen), Untitled)));
        };

        // Saving the scene before what would lose its changes, when that is the answer: where it was
        // read from or last written, or wherever somebody says when it has never been saved.
        editor.SaveThen = then =>
        {
            if (editor.Stage is { } open)
            {
                SaveDocument(host, documents, notice, open, then);
            }
            else if (sceneFile is { Length: > 0 } already)
            {
                SaveScene(host, editor, scene, notice, already, then);
            }
            else
            {
                AskWhereToSave(host, editor, scene, notice, sceneFile, chosen => sceneFile = chosen, then);
            }
        };
        // File > New Scene's Create, once the open scene's changes are asked about: a scene no file
        // holds, which Save asks where to write.
        editor.MakeScene = template => NewScene(host, editor, scene, notice, template, () => sceneFile = null);

        if (launch.Scene is { Length: > 0 } starting)
        {
            splash?.Say($"Opening {Path.GetFileName(starting)}…");
            OpenFile(host, editor, scene, notice, backups, Path.Combine(Host.AssetRoot, starting), chosen => Opened(chosen), Untitled);
        }
        else if (views.LastSceneIn(editor.Project.Database, Host.AssetRoot) is { } last)
        {
            // Asked for none, the scene open as the editor was last closed, looked at from where it was.
            splash?.Say($"Opening {Path.GetFileName(last)}…");
            OpenFile(host, editor, scene, notice, backups, Path.Combine(Host.AssetRoot, last), chosen => Opened(chosen), Untitled);
        }
        else if (StartScene.Of(game.Folder, Host.AssetRoot, editor.Project.Database) is { } opening)
        {
            splash?.Say($"Opening {Path.GetFileName(opening)}…");
            // Asked for none and none open before, the first scene of the game's build, as it plays
            // first: a project new from a template opens on the template's scene, in the 2D view where
            // it is for sprites and in the 3D view where it is not, whichever the layout was left in by
            // another game.
            string file = Path.Combine(Host.AssetRoot, opening);
            bool? twoD = StartScene.TwoD(file);
            OpenFile(host, editor, scene, notice, backups, file, chosen =>
            {
                if (!Opened(chosen) && twoD is { } seen)
                {
                    editor.Scene.Camera.SetTwoD(seen, instant: true);
                }
            }, Untitled);
        }

        // And a scene no file held, backed up before a crash or a hang, asked about once that is open.
        if (backups is not null)
        {
            host.Post(_ => OfferUntitled(host, editor, scene, notice, backups, Untitled));
        }

        if (launch.Document is { Length: > 0 } document)
        {
            OpenDocument(host, documents, scene, notice, document.Replace(Path.DirectorySeparatorChar, '/'));
        }

        // What the Project panel deletes goes to the platform's trash. Whatever it moves, renames,
        // makes or deletes is said, and the open scene's file is kept where the change put it, so
        // Ctrl+S writes the file that was opened rather than a new one at its old path.
        editor.Project.PutInTrash = Trash.Put;

        // And a package the Package Manager could not remove is said with the program holding it.
        editor.Packages.Holders = FileHolders.Of;

        // A package installed, made, updated, put back or removed there changes the game's code with
        // the editor in front, so it is built at once rather than when the editor is next come back to.
        editor.Packages.Changed += () => packagesChanged = System.Diagnostics.Stopwatch.GetTimestamp();

        // And makes a component's script, whose name typed renames it; see RenameWithFile.
        // And a shader, lit or not, in its shaders; see ShaderTemplates.
        editor.Project.ShadersFolder = GameProject.ShadersFolder;

        // And gives a script's copy a component of its own name; see ComponentRenames.Copied. And
        // makes a UI document's half of its class from its Inspector; see UiDocumentScript.
        // Each in the namespace of the game, or of the package whose scripts it is made in.
        editor.Project.Scripts = new ScriptTemplate(GameProject.ScriptsFolder, ComponentScript.Text)
        {
            Namespace = () => scriptNamespace,
            Copy = ComponentRenames.Copied,
            Document = UiDocumentScript.Text,
        };

        // And shows one picked in the inspector: its assembly, what it declares, its text.
        editor.Project.Reading = ComponentRenames.Reading(world, () => assembly);

        // A model's clips renamed in its import settings: what the world loaded by an old name is
        // known by the new, as the controllers that play them name them now.
        editor.Project.ClipsRenamed += (model, renamed) => host.Post(engine =>
        {
            foreach ((string from, string to) in renamed)
            {
                engine.MoveAssetPaths($"{model}#{from}", $"{model}#{to}");
            }
        });

        editor.Project.Changed += change =>
        {
            Log.Write(change.Done ? LogSeverity.Info : LogSeverity.Warning, ProjectSource, change.Said);
            foreach (string note in change.Notes)
            {
                Log.Write(LogSeverity.Warning, ProjectSource, note);
            }

            string said = change.Notes.Count > 0 ? $"{change.Said}; {change.Notes[0]}" : change.Said;

            // A script copied is built at once, as one renamed is, so the component its copy declares
            // is there to add; see ComponentRenames.Copied.
            if (change is { Kind: FileChangeKind.Copied, Done: true }
                && (change.To.StartsWith(GameProject.ScriptsFolder + "/", StringComparison.OrdinalIgnoreCase)
                    || change.To.Split('/') is [GamePackages.FolderName, _, GameProject.ScriptsFolder, _, ..]))
            {
                buildAgain = !scripts.Refresh();
                said += $"; building {scripts.Name}'s scripts...";
            }

            notice.Say(said);

            if (sceneFile is { } open)
            {
                sceneFile = Follow(editor.Project.Home, open, change);

                if (sceneFile is null)
                {
                    string what = $"the open scene's file is in the {Trash.Name} now, so Save asks where to write the scene";
                    Log.Write(LogSeverity.Warning, ProjectSource, what);
                    notice.Say($"{change.Said}; {what}");
                }
            }

            if (change is { Kind: FileChangeKind.Renamed, Done: true })
            {
                host.Post(_ => RenameWithFile(change));
            }

            // What the world loaded from a file renamed or moved is known by where it is now: a mesh
            // drawn with a material renamed names it so, and an edit of it is written there.
            if (change is { Kind: FileChangeKind.Renamed or FileChangeKind.Moved, Done: true }
                && editor.Project.AssetPathOf(change.From) is { } movedFrom
                && editor.Project.AssetPathOf(change.To) is { } movedTo)
            {
                host.Post(engine => engine.MoveAssetPaths(movedFrom, movedTo));
            }

            // A material file deleted, or a folder of them, is drawn as missing - magenta, its
            // Inspector saying so - rather than by what the world read of it before.
            if (change is { Kind: FileChangeKind.Deleted, Done: true }
                && editor.Project.AssetPathOf(change.From) is { } deleted)
            {
                AssetGuid had = editor.Project.Database.IdOf(deleted);
                host.Post(engine => engine.MarkMaterialsMissing(deleted, had));
            }

            // The UI document open on its own follows its file, as Ctrl+S writes it where it is; one put
            // in the trash is closed, as there is nowhere to write it.
            if (change.Done && editor.Stage is { } document)
            {
                string file = Path.Combine(Host.AssetRoot, document.Path.Replace('/', Path.DirectorySeparatorChar));
                string? moved = Follow(editor.Project.Home, file, change);
                if (moved is null)
                {
                    host.Post(_ => documents.Close());
                    notice.Say($"{change.Said}; {document.Name} is in the {Trash.Name} now, so it was closed, its changes with it");
                }
                else if (moved != file)
                {
                    string now = Path.GetRelativePath(Host.AssetRoot, moved).Replace(Path.DirectorySeparatorChar, '/');
                    editor.MoveStage(now);
                    host.Post(_ => world.SceneSavedAs(document.Scene, Path.GetFileName(moved), moved));
                }
            }
        };

        string layout = EditorPreferences.LayoutFile;
        bool restored = File.Exists(layout);

        using GuiRuntime gui = GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = Path.Combine(
                Host.EditorAssets,
                "fonts",
                "Roboto",
                "Roboto-VariableFont_wdth,wght.ttf"),
            IconFontPath = Path.Combine(Host.EditorAssets, "fonts", "Phosphor", "Phosphor-Fill.ttf"),

            // The scripts Roboto has no letters of; see EditorFonts.
            FallbackFonts = EditorFonts.For(Host.EditorAssets, []),
            FontSize = 15f,
            Docking = true,

            // A panel dragged out of the window becomes a window of its own, which can go on
            // another monitor - the Scene panel included, and the game goes with it.
            Viewports = true,

            // Wherever it is put down. Otherwise a panel dropped inside the editor is merged into its
            // window and ends up under every panel that is a window, whichever was clicked last; see
            // GuiOptions.FloatingPanelsAreWindows.
            FloatingPanelsAreWindows = true,
            LayoutPath = layout,

            // Which panels are closed is part of the arrangement, and the library does not keep it.
            LayoutSections = [panels.Layout],

            // The platform's, so what is copied here pastes anywhere, and the other way round.
            Clipboard = new PlatformClipboard(),
        });

        // Where the editor's camera is drawing, so that it is only moved when the Scene panel is.
        WindowId sceneWindow = WindowId.Primary;
        GameInput? gameInput = null;
        WindowId? pointerHidden = null;

        // The window holding the pointer while the Scene panel's camera flies, or null.
        WindowId? pointerHeld = null;

        bool quitting = false;
        bool restarting = false;
        bool badged = false;

        // Quitting asks about the open scene's changes first, from the menu or the window's close
        // button alike. A game playing is stopped before, so what is asked about is the scene and
        // not where the game had got to: the stop is posted first, and is done first.
        void Quit() => Stop(restart: false);

        // Restarting quits as Quitting does, asking the same, and then starts the editor again on
        // the game and the scene as it was saved, or the game's starting scene for one never saved:
        // what loads a game's changed Rust. See RestartQuestion.
        void Restart() => Stop(restart: true);

        void Stop(bool restart)
        {
            if (play.IsPlaying)
            {
                editor.Play.Play.Execute(null);
            }

            string before = restart ? "before restarting" : "before quitting";

            // Import settings the Inspector shows not applied are asked about first, then the scene's.
            host.Post(_ => editor.ApplyThen(before, () => LeaveDocument(before, () => editor.Leave(before, () =>
            {
                restarting = restart;
                quitting = true;
            }))));
        }

        // A UI document open on its own is left before what replaces the scene it set aside, or
        // plays it: its changes asked about as a scene's are, and the scene, its history and its
        // changes given back. At once, while none is open.
        void LeaveDocument(string before, Action then)
        {
            if (editor.Stage is null)
            {
                then();
                return;
            }

            editor.Leave(before, () =>
            {
                documents.Close();

                // A prefab saved while it was open is what the scene's instances are built of now, as the
                // scene is given back, rather than once the prefabs' watcher hears its file written again.
                Brought(editor, play, scene);
                then();
            });
        }

        // `sceneFile`, above, is what the open scene is called once it has been saved or opened.
        // Null means it came from nowhere -- which is what a Save has to notice, so that the first
        // one asks.

        // Until the editor is quit, or a panic in the engine leaves the world nothing can be trusted to.
        // The engine the game was last opened with: this one's written into it, and another's asked
        // about first, over the editor, since it is this one that writes its files from now on.
        editor.Stamp(ask: true, Quit);

        // And VS Code told that the engine's files are JSON, and which extensions the game wants.
        if (editor.Project.Home.Length > 0)
        {
            CodeEditorSettings.Write(editor.Project.Home);
        }

        int exit = UntilStopped(() => world.RunFrameLoop(delta =>
        {
            // The window does not exist until the loop has run once, so the icon goes on at the
            // first frame that has one rather than before the loop. An executable's icon and its
            // window's icon are two different things; see World.SetWindowIcon.
            if (!badged)
            {
                badged = world.SetWindowIcon(
                    Path.Combine(Host.EditorAssets, "icons", "logo", "abyss_256.png"));

                // The editor's window is up, so the splash goes, handing it the front; or it was
                // closed a moment before, and the editor stops opening here.
                if (badged)
                {
                    splash?.Close(world.WindowHandle() is (WindowHandleKind.Win32 or WindowHandleKind.AppKit or WindowHandleKind.Xlib, ulong main) ? main : null);
                }

                if (stopping.IsCancellationRequested)
                {
                    return true;
                }
            }

            // Whatever capture has arrived, before anything is drawn from it. Asking for the next
            // one is still on the slower cadence below; this is only about not sitting on one that
            // has already landed, which is what made a new selection take a tenth of a second to
            // fill in.
            editor.Show();

            // Every frame, like the capture above: nothing new is one call that finds nothing, and
            // an error that appeared a tenth of a second late would look unrelated to what caused it.
            editor.Logs.Pull(logs);

            // A file dragged in from the desktop, copied into the folder the Project panel has open when
            // it is dropped; the panel shows where while it is on its way.
            if (editor.Project.Take(world.ReadFileDrops()) is { } copied)
            {
                Copied(notice, editor.Project, copied);
            }

            // Files come or gone, or a sidecar something else wrote: the project read again, and
            // whatever imports from its files after it.
            bool cameOrWent = watcher.Due();
            IReadOnlyList<string> sidecarsSaved = sidecars.Due();
            bool reread = editor.Project.Reread(sidecarsSaved);
            bool savedOver = imported.Due().Count > 0;
            if (cameOrWent || reread)
            {
                if (!reread)
                {
                    editor.Project.Rescan();
                }

                // And a top-level folder come since, or gone, watched or waited for in turn: a game's
                // rust folder made, say.
                watcher.Follow(editor.Project.TopPaths);
            }

            if (cameOrWent || reread || savedOver)
            {
                // A texture, a sound or a model changed on the disk is imported again, whether or not
                // files came or went.
                editor.Textures.Sync();
                editor.Clips.Sync();
                editor.Models.Sync();

                // And a prefab written since its instances were built is what they are built of now.
                Brought(editor, play, scene);
            }

            foreach (string saved in shaders.Due())
            {
                Reread(world, saved);

                // Any shader may import the one saved, so each drawn so far is looked at again, and
                // a variant made from what the file said before is compiled again.
                editor.Variants.Changed();
            }

            foreach (string saved in materials.Due())
            {
                editor.MaterialSaved(saved);
            }

            foreach (string saved in controllers.Due())
            {
                editor.ControllerSaved(saved);
            }

            foreach (string saved in animationClips.Due())
            {
                editor.AnimationClipSaved(saved);
            }

            IReadOnlyList<string> dataSaved = dataAssets.Due();
            foreach (string saved in dataSaved)
            {
                editor.DataAssetSaved(saved);
            }

            // A prefab written again in place, which the project's watcher does not hear: its instances
            // brought up to date as they are when files come or go. One the editor wrote they are already.
            bool prefabsSaved = prefabFiles.Due().Count > 0;

            // What a build's scenes reach into it, which Build Settings shows, worked out again as a file
            // comes or goes, a sidecar may say another group, or a prefab or a data asset is written - a
            // scene, below.
            if (cameOrWent || sidecarsSaved.Count > 0 || prefabsSaved || dataSaved.Count > 0)
            {
                editor.BuildSettings.Stale();
            }

            foreach (string saved in uiDocuments.Due())
            {
                // What the editor wrote itself it showed again as it wrote it.
                string file = Path.Combine(Host.AssetRoot, saved.Replace('/', Path.DirectorySeparatorChar));
                if (documents.Written is { } written && written.Path == saved && File.Exists(file) && File.GetLastWriteTimeUtc(file) == written.When)
                {
                    continue;
                }

                documents.ShowAgain(saved);
            }

            foreach (string saved in styleSheets.Due())
            {
                try
                {
                    world.ReloadStyleSheet(saved);
                }
                catch (AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, "ui", $"{saved} could not be read again: {refused.Message}");
                }
            }

            // A package's file saved, read again as the project's are, by the name the engine gives
            // it: acme.demo/shaders/noise.wesl is acme.demo://noise.wesl.
            IReadOnlyList<string> packagesSaved = packageSaves.Due();
            if ((packagesSaved.Count > 0) | packageFiles.Due())
            {
                // A package changed, or put back, or one come or gone: left out of git, or kept, as it is now.
                KeepIgnored();
            }

            foreach (string saved in packagesSaved)
            {
                string[] parts = saved.Split('/', 3);
                if (parts.Length < 3 || !PackagePath.IsId(parts[0]))
                {
                    continue;
                }

                string named = PackagePath.Join(parts[0], parts[2]);
                if (parts[1] == GameProject.ShadersFolder && ShaderFiles.Is(named))
                {
                    Reread(world, named);
                    editor.Variants.Changed();
                }
                else if (parts[1] == "assets" && MaterialFiles.Is(named))
                {
                    editor.MaterialSaved(named);
                }
                else if (parts[1] == "assets" && named.EndsWith(ControllerFiles.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    editor.ControllerSaved(named);
                }
                else if (parts[1] == "assets" && named.EndsWith(AnimationClipFiles.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    editor.AnimationClipSaved(named);
                }
                else if (parts[1] == "assets" && DataAssetFile.Is(named))
                {
                    editor.DataAssetSaved(named);
                }
                else if (parts[1] == "assets" && named.EndsWith(SceneFile.PrefabExtension, StringComparison.OrdinalIgnoreCase))
                {
                    prefabsSaved = true;
                }
                else if (parts[1] == "assets" && named.EndsWith(StyleSheetFiles.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        world.ReloadStyleSheet(named);
                    }
                    catch (AbyssException refused)
                    {
                        Log.Write(LogSeverity.Warning, "ui", $"{named} could not be read again: {refused.Message}");
                    }
                }
            }

            if (prefabsSaved)
            {
                Brought(editor, play, scene);
            }

            // Where the window is, kept with the layout so that it opens there again.
            panels.MainWindow = EditorWindowPlace.Following(panels.MainWindow, gui.MainWindowState);

            // Where the Scene panel looks in the scene open, kept so that it is looked at from there
            // again: the scene's own view while a prefab is open on its own, and nothing of a
            // document's. A scene saved for the first time is known once its identity is made.
            if (!ReferenceEquals(viewedFile, sceneFile) || !viewed.Known)
            {
                viewedFile = sceneFile;
                viewed = SceneId(sceneFile);
            }

            if ((editor.Stage is null ? editor.Scene.Camera.Kept : editor.SceneViewSetAside) is { } looked)
            {
                views.Follow(viewed, looked);
            }

            if ((views.Changed || pluginWindows.Changed) && sinceViews.Elapsed >= ViewsEvery)
            {
                SaveViews();
            }

            // The open scene's changes backed up every ten minutes as it is edited, and its backup
            // deleted once it has none, saved or undone: while it is the scene edited, not a document
            // open on its own nor the game playing it, and not while a backup is asked about.
            if (backups is not null && !play.IsPlaying && editor.Stage is null && editor.BackupQuestion is null && !quitting)
            {
                if (!editor.History.Unsaved && backups.HasBackup)
                {
                    backups.Forget();
                }

                if (backups.Due(editor.Preferences.Backups, editor.History.Unsaved, editor.History.Edits, backupClock.Elapsed))
                {
                    BackUp();
                }
            }

            // The open scene's file written by something else - a pull, a merge, another program -
            // opened again where the scene has no unsaved changes, and asked about where it has: once
            // the game has stopped, the document open on its own is closed and no question is up.
            bool scenesSaved = sceneSaves.Due().Count > 0;
            sceneWritten |= scenesSaved;
            if (scenesSaved)
            {
                editor.BuildSettings.Stale();
            }
            if (sceneWritten && !play.IsPlaying && editor.Stage is null && !quitting
                && editor.SaveQuestion is null && editor.BackupQuestion is null && editor.SceneChangedQuestion is null)
            {
                sceneWritten = false;
                if (sceneFile is { } written && scene.ChangedOnDisk(written))
                {
                    scene.Know(written);
                    if (!editor.History.Unsaved)
                    {
                        Log.Write(LogSeverity.Info, SceneSource, $"{Path.GetFileName(written)} was changed by another program, and is opened again as it is now");
                        OpenFile(host, editor, scene, notice, backups, written, chosen => Opened(chosen), Untitled);
                    }
                    else
                    {
                        editor.AskSceneChanged(
                            Path.GetFileNameWithoutExtension(written),
                            () => OpenFile(host, editor, scene, notice, backups, written, chosen => Opened(chosen), Untitled),
                            () => notice.Say($"kept {Path.GetFileName(written)} as it is open: saving it writes over what the other program wrote"));
                    }
                }
            }

            // What the game's plugins and its packages' put in the editor's menus, read again as it
            // changes - the scripts built again, Play started or stopped - each package's named by
            // its manifest.
            if (world.MenuItemsVersion != menusVersion)
            {
                menusVersion = world.MenuItemsVersion;
                editor.PluginMenus.Use(
                    world.MenuItems,
                    editor.Project.Home.Length > 0
                        ? GamePackages.In(editor.Project.Home).Select(package => (package.Manifest.Namespace, package.Manifest.DisplayName))
                        : []);
            }

            // And the windows they give, each one's state made of what is kept of it.
            if (world.EditorWindowsVersion != windowsVersion)
            {
                windowsVersion = world.EditorWindowsVersion;
                pluginWindows.Use(world.EditorWindows, world.EditorWindowStateOf);
            }


            (float width, float height, float scale) = world.WindowSize() ?? (1440f, 810f, 1f);

            // A minimized window has no pixels, and the game goes on running in it -- but nothing
            // is laid out against it. An interface measured
            // against a surface of zero by zero is work thrown away, the dock host would be asked
            // for a negative height, and the camera has no panel to be confined to.
            bool onScreen = width >= 1f && height >= 1f;
            Panels.Request request = Panels.Request.None;
            double interfaceMs = 0;

            // Which scene the File menu saves, for its heading in the hierarchy to say so too: the UI
            // document open on its own, while one is.
            editor.OpenScene = editor.Stage?.Scene ?? scene.Id;

            // And whether it has changed since it was saved: while the game plays, whether it had when
            // Play was pressed, as Stop puts back what the game and anybody did since. Said in the
            // title bar too, scene first, as an editor of documents says it.
            editor.SceneUnsaved = beforePlay?.Unsaved ?? editor.History.Unsaved;
            world.RetitleWindow(
                WindowId.Primary,
                $"{editor.OpenSceneName}{(editor.SceneUnsaved ? "*" : string.Empty)} — {game.Name} — {Title}");

            // The window's close button, or Alt+F4, which the engine holds for this.
            if (gui.TakeCloseRequest())
            {
                Quit();
            }

            if (onScreen)
            {
                InputState input = world.ReadWindowInput();
                long drawing = System.Diagnostics.Stopwatch.GetTimestamp();
                EditorFonts.Follow(gui, editor.Localization.Languages);
                gui.BeginFrame(delta, width, height, input, world.ReadWindowText(), world.ReadWindowKeys());
                request = panels.Draw(restored, new System.Numerics.Vector2(input.MotionX, input.MotionY));
                gui.EndFrame();
                interfaceMs = System.Diagnostics.Stopwatch.GetElapsedTime(drawing).TotalMilliseconds;

                Confine(world, gui, panels, scale, ref sceneWindow);
                ShowGame(world, panels, editor.Video, scale);
                TakeScreenshots(world, editor);
                RecordVideos(world, editor, panels, scale);
                ShowPreview(world, panels, scale);
                ShowCanvas(world, editor, panels, scale);

                // What of the devices the playing game has, and where its picture is.
                bool playing = editor.Play.IsPlaying;
                WindowId? gameWindow = GiveGameInput(world, gui, panels, playing, ref gameInput);

                // The pointer out of sight and held while the Scene panel's camera flies, in the
                // window the panel is in, and back where it was when it stops; or held in the Game
                // panel's while the game holds it there, until Escape lets it go.
                bool gameHolds = playing && panels.GameFocused && !panels.CursorLetGo && gameWindow is not null && world.Cursor.IsLocked;
                HoldPointer(world, editor.Scene.Camera.Flying ? sceneWindow : gameHolds ? gameWindow : null, ref pointerHeld);
                bool gameHides = playing && panels.GameFocused && panels.GameHovered && !panels.CursorLetGo && !gameHolds && world.Cursor.IsHidden;
                HidePointer(world, gameHides ? gameWindow : null, ref pointerHidden);
            }
            else
            {
                HoldPointer(world, null, ref pointerHeld);
                HidePointer(world, null, ref pointerHidden);
                world.SetCameraViewport(null);
            }

            switch (request)
            {
                // A UI document open on its own is saved as the game plays too, which shows it again
                // from what was written.
                case Panels.Request.SaveScene or Panels.Request.SaveSceneAs when editor.Stage is { } saved:
                    SaveDocument(host, documents, notice, saved);
                    break;

                // While the game plays, what is open is the game's rather than the scene: a save
                // would write where a game had got to, and an open would be undone by Stop.
                case Panels.Request.NewScene or Panels.Request.OpenScene or Panels.Request.SaveScene or Panels.Request.SaveSceneAs
                    when play.IsPlaying:
                    notice.Say("stop the game first: while it plays, what is open is the game's, and Stop puts the scene back");
                    break;
                case Panels.Request.NewScene:
                    LeaveDocument(EditorViewModel.MakingNewScene, () => editor.AskNewScene());
                    break;
                case Panels.Request.LeaveDocument when editor.Stage is { } leaving:
                    LeaveDocument($"before going back to {leaving.SetAside}", () => notice.Say($"back to {leaving.SetAside}"));
                    break;
                case Panels.Request.OpenScene:
                    LeaveDocument("before opening a scene", () => OpenScene(host, editor, scene, notice, backups, sceneFile, chosen => Opened(chosen), Untitled));
                    break;
                case Panels.Request.SaveScene when sceneFile is { Length: > 0 } already:
                    SaveScene(host, editor, scene, notice, already);
                    break;
                case Panels.Request.SaveScene:
                case Panels.Request.SaveSceneAs:
                    AskWhereToSave(host, editor, scene, notice, sceneFile, chosen => sceneFile = chosen);
                    break;
                case Panels.Request.Refresh:
                    Reread(editor);
                    Refresh(scripts);
                    break;
                case Panels.Request.ResetLayout:
                    panels.ResetLayout();
                    break;
                case Panels.Request.Quit:
                    Quit();
                    break;
            }

            // After the interface is built, so a frame's panels all describe the same world.
            host.Drain(world);

            // Coming back to the editor with the game's C# changed builds it, and what a build made
            // is loaded here, between the interface and the game's frame. So does a package changed
            // in the Package Manager a moment ago, as soon as the platform says what it changed.
            bool now = gui.HasFocus;
            bool settling = packagesChanged is { } changed
                && System.Diagnostics.Stopwatch.GetElapsedTime(changed) < PackagesSettle
                && !scripts.Building;
            if (scripts.Stale && ((now && !focused) || settling))
            {
                Refresh(scripts);
            }

            focused = now;

            if (scripts.Finished() is { } finished)
            {
                Rebuilt(scripts, finished);
            }

            if (renaming is { IsCompleted: true } renamed)
            {
                renaming = null;
                Renamed(renamed);
            }

            if (buildAgain && !scripts.Building)
            {
                buildAgain = false;
                Refresh(scripts);
            }

            // The game's C#, then the end of the frame. Its Rust runs on Bevy's frames around this.
            long gameStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            play.Frame(delta);
            double gameMs = System.Diagnostics.Stopwatch.GetElapsedTime(gameStarted).TotalMilliseconds;

            // A quit from the game's code stops Play, as the Stop button does.
            if (world.Application.TakeQuit() && play.IsPlaying)
            {
                editor.Play.Play.Execute(null);
            }

            // Then what the game asked to load and unload, a slice of it within the loader's budget.
            world.SceneLoader.Step();
            scene.Step(editor.Scene.Camera.Position, editor.Scene.Camera.Rotation, SceneLens.Projection(editor.Scene.Camera));

            // A tenth of one frame's news, which settles in about a second and rides out the odd
            // slow frame without hiding a run of them.
            frameMs += ((delta * 1000f) - frameMs) * 0.1f;

            if (sinceRefresh.Elapsed >= RefreshEvery)
            {
                sinceRefresh.Restart();
                Report(editor, world, gui, panels, notice, sceneFile, frameMs);
            }

            Profile(gameMs, interfaceMs);
            return quitting;
        }, play.Fixed), out s_stopped);

        // A game's executable still being built stops with the editor, its compilers and all, not
        // left compiling the engine for minutes with nobody to see it; and Web Build Support's
        // downloads with it.
        editor.Build.Stop();
        editor.BuildSettings.StopInstalling();
        s_android.Dispose();
        s_ios.Dispose();
        SaveViews();

        // Quit, the open scene's changes were asked about, so its backup goes; stopped by a panic, the
        // backup being written is finished, to be restored as the scene opens again.
        // And its session ended well, so the next is not told it crashed; stopped by a panic, it is.
        if (quitting)
        {
            backups?.Forget();
            SessionLog.End();
        }
        else
        {
            backups?.Finish();
        }

        if (restarting)
        {
            StartAgain(game.Folder, sceneFile);
        }

        return exit;
    }

    /// <summary>
    /// Starts the editor again on the game and the scene it had open, as a restart does; said in the
    /// log where it cannot be.
    /// </summary>
    private static void StartAgain(string? project, string? scene)
    {
        try
        {
            string program = Environment.ProcessPath ?? throw new InvalidOperationException("this process does not say which program it is");
            using System.Diagnostics.Process? started = System.Diagnostics.Process.Start(Launch.Again(program, typeof(Program).Assembly.Location, project, scene));
        }
        catch (Exception failed) when (failed is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Write(LogSeverity.Error, GameSource, $"the editor could not be started again: {failed.Message}");
        }
    }

    /// <summary>What the editor exits with when a panic in the engine stopped it: sysexits.h's <c>EX_SOFTWARE</c>.</summary>
    internal const int Panicked = 70;

    /// <summary>What the editor says when a panic in the engine stopped it: that nothing was saved, and the panic.</summary>
    internal static string WhyStopped(string panic) => string.Join(
        Environment.NewLine,
        "The editor stopped: the engine panicked, and a world a panic went through cannot be trusted with anything more, saving included. What was not saved is lost.",
        string.Empty,
        panic);

    /// <summary>Runs the editor's loop, and gives why when a panic in the engine is what ended it.</summary>
    /// <remarks>
    /// <para>
    /// A panic inside the engine poisons the world: nothing may be read from it or written to it,
    /// since what the panic left is not known, and the editor draws itself through the same world.
    /// Under a call the editor made, the engine ends the loop after that frame and the loop reports
    /// <see cref="AbyssStatus.Poisoned"/>; in Bevy's own frames, the loop itself fails with
    /// <see cref="AbyssStatus.Panic"/>. Either way the window goes with it.
    /// </para>
    /// <para>
    /// Nothing is saved on the way out, for the same reason: a scene read out of a world a panic
    /// went through could be written over a good one. What was not saved is lost, as it is when
    /// any editor crashes, and the message says so rather than leaving it to be found.
    /// </para>
    /// </remarks>
    /// <param name="loop">The editor's loop, giving the exit code when it is quit.</param>
    /// <param name="stopped">Why it stopped, where a panic stopped it, to be said once the world is gone; null where it was quit.</param>
    internal static int UntilStopped(Func<int> loop, out string? stopped)
    {
        stopped = null;
        try
        {
            return loop();
        }
        catch (AbyssException panicked) when (panicked.Status is AbyssStatus.Poisoned or AbyssStatus.Panic)
        {
            stopped = WhyStopped(panicked.Message);
            return Panicked;
        }
    }

    /// <summary>
    /// Puts the scene, through the editor's camera, inside the Scene panel, in whichever window that
    /// panel is.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rectangle the interface laid out is in logical pixels and a window's surface is in real
    /// ones, so the scale is applied exactly once, here, by the side that knows what it laid out
    /// with. Applying it in both places is the classic way to get an editor that is only correct
    /// on one display.
    /// </para>
    /// <para>
    /// <b>The window before the rectangle.</b> A Scene panel dragged onto another monitor is in a
    /// window of its own, and a rectangle measured in that window means nothing in the main one -
    /// so the camera is moved first, and only when the panel has moved, and then confined.
    /// </para>
    /// <para>
    /// <b>No panel, no scene.</b> With the Scene panel closed, or behind another panel's tab - the
    /// Game panel's, while the game plays - nothing shows the scene, so the editor's camera is
    /// switched off rather than drawn under the interface for nobody. It keeps where it was pointed,
    /// so the scene is back where it was the frame the panel is. The game's own cameras are the
    /// Game panel's; see <see cref="ShowGame"/>.
    /// </para>
    /// </remarks>
    private static void Confine(
        World world,
        GuiRuntime gui,
        Panels panels,
        float scale,
        ref WindowId current)
    {
        if (panels.Scene is not { } rect)
        {
            world.SetCameraActive(false);
            return;
        }

        world.SetCameraActive(true);

        // A viewport with no window yet is a panel in the very frame it was torn off. It gets its
        // window before the next one; until then the scene stays where it was drawing.
        if (gui.WindowOf(rect.Viewport) is not { } window)
        {
            return;
        }

        Aim(world, window, ref current);

        uint x = (uint)MathF.Max(rect.X * scale, 0f);
        uint y = (uint)MathF.Max(rect.Y * scale, 0f);
        uint wide = (uint)MathF.Max(rect.Width * scale, 1f);
        uint tall = (uint)MathF.Max(rect.Height * scale, 1f);

        world.SetCameraViewport((x, y, wide, tall));
    }

    /// <summary>
    /// Says what of the devices the playing game has - the keyboard and mouse while the Game panel
    /// has focus, gamepads while it plays at all, nothing while it is edited - and where its picture
    /// is, which its cursor is measured in; only as that changes.
    /// </summary>
    /// <returns>The window the Game panel's picture is in, or null while nothing shows it.</returns>
    /// <remarks>
    /// The editor holds the game's cursor itself, in the Game panel, so the engine is told not to put
    /// it on the main window.
    /// </remarks>
    private static WindowId? GiveGameInput(World world, GuiRuntime gui, Panels panels, bool playing, ref GameInput? said)
    {
        WindowId? window = panels.GamePicture is { } picture ? gui.WindowOf(picture.Viewport) : null;
        GamePictureArea? area = window is { } shown && panels.GamePicture is { } at
            ? new GamePictureArea(shown, at.X, at.Y, at.Width, at.Height, panels.GameFixed?.Width ?? 0, panels.GameFixed?.Height ?? 0)
            : null;
        var wanted = new GameInput(playing && panels.GameFocused, playing, PutsCursor: false, area);
        if (said != wanted)
        {
            world.SetGameInput(wanted);
            said = wanted;
        }

        return window;
    }

    /// <summary>Hides the pointer over one window, or none, showing it again over any other: a game's hidden cursor, over its picture.</summary>
    private static void HidePointer(World world, WindowId? wanted, ref WindowId? hidden)
    {
        if (hidden == wanted)
        {
            return;
        }

        if (hidden is { } was)
        {
            world.ShowCursor(was, true);
        }

        if (wanted is { } now)
        {
            world.ShowCursor(now, false);
        }

        hidden = wanted;
    }

    /// <summary>Holds the pointer over one window, or none, letting go of it over any other.</summary>
    /// <param name="world">The world whose windows these are.</param>
    /// <param name="wanted">The window to hold it over, or null to hold it over none.</param>
    /// <param name="held">The window holding it now, kept from one frame to the next.</param>
    /// <remarks>
    /// Hidden while the right button flies the camera, so it does not sweep across the screen as the
    /// view turns, and held where it was and put back there after; see
    /// <see cref="World.CaptureCursor"/>. Only a change is said, so a pointer taken is put back where
    /// it was taken.
    /// </remarks>
    private static void HoldPointer(World world, WindowId? wanted, ref WindowId? held)
    {
        if (held == wanted)
        {
            return;
        }

        if (held is { } was)
        {
            world.CaptureCursor(was, false);
        }

        if (wanted is { } now)
        {
            world.CaptureCursor(now, true);
        }

        held = wanted;
    }

    /// <summary>
    /// Draws the game's own cameras at the Game panel's size, and tells the panel how many there
    /// are.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The size in physical pixels, as the Scene panel's rectangle is, and for the same reason: a
    /// texture is measured in real pixels and the interface in logical ones. Said at every frame,
    /// which costs nothing until it changes; see <see cref="World.ShowGameIn"/>.
    /// </para>
    /// <para>
    /// The panel paints the texture from the next frame on, once the engine has made it. A panel
    /// that is not showing leaves the texture as it was, and the game's cameras go on drawing into
    /// it - a cost, and one the project's gaps record.
    /// </para>
    /// </remarks>
    private static void ShowGame(World world, Panels panels, VideoViewModel video, float scale)
    {
        panels.GameCameras = world.GameCameras();
        panels.UnseenSprites = world.UnseenSprites();

        // Nothing points the game's cameras at the texture until there is one, and until then they
        // draw into the window - over the Scene panel, and the editor's camera stands aside for
        // them. So there is one from the first frame, at a 16:9 size until the panel is first shown
        // and says its own.
        (float Width, float Height) size = panels.GameView ?? (640f, 360f);
        if (panels.GameView is null && panels.GameShown)
        {
            return;
        }

        // While a video holds the Game view, at its size and scale, whatever the panel does meanwhile.
        if (video.Held is { } held)
        {
            world.ShowGameIn(Panels.GameTexture, held.Width, held.Height, held.Scale);
            panels.GameShown = true;
            panels.GamePixels = (held.Width, held.Height);
            return;
        }

        // A size picked: the game drawn at it, as a window of that size at 100% would show it, and the
        // panel fitting the picture into itself.
        if (panels.GameFixed is { } drawnAt)
        {
            world.ShowGameIn(Panels.GameTexture, drawnAt.Width, drawnAt.Height, 1f);
            panels.GameShown = true;
            panels.GamePixels = drawnAt;
            return;
        }

        uint wide = (uint)MathF.Max(MathF.Round(size.Width * scale), 1f);
        uint tall = (uint)MathF.Max(MathF.Round(size.Height * scale), 1f);

        world.ShowGameIn(Panels.GameTexture, wide, tall, scale);
        panels.GameShown = true;
        panels.GamePixels = (wide, tall);
    }

    /// <summary>
    /// Hands the screenshots asked for since the last frame to the engine, and what it has taken
    /// back to the editor, which says what became of each; see <see cref="ScreenshotViewModel"/>.
    /// </summary>
    private static void TakeScreenshots(World world, EditorViewModel editor)
    {
        ScreenshotViewModel shots = editor.Screenshots;
        while (shots.NextRequest() is { } request)
        {
            try
            {
                shots.Started(request, world.TakeScreenshot(request.Width, request.Height, request.Supersample, request.Path, request.Copy));
            }
            catch (AbyssException refused)
            {
                shots.Refused(request, refused.Detail);
            }
        }

        while (world.FinishedScreenshot() is { } finished)
        {
            shots.Finished(finished.Id, finished.Kept);
        }
    }

    /// <summary>How many frames a video asked for waits for the game to play before it is given up.</summary>
    private const int VideoStartFrames = 240;

    /// <summary>
    /// Moves the video the Game panel asked for on by a frame: once the game plays, the Game view held at
    /// its size - the one set, or the view's own as it is - and the video started the frame after, when
    /// the view is drawn at it; how much of it is kept said as it records; stopped when asked or when the
    /// game stops; and what the engine finished said. See <see cref="VideoViewModel"/>.
    /// </summary>
    private static void RecordVideos(World world, EditorViewModel editor, Panels panels, float scale)
    {
        VideoViewModel video = editor.Video;
        bool playing = editor.Play.IsPlaying;
        switch (video.Phase)
        {
            case VideoPhase.Starting when !playing:
                if (video.Wait() > VideoStartFrames)
                {
                    video.Refused("the game did not start playing");
                }

                break;

            case VideoPhase.Starting when video.Held is null:
                if (video.Choice.Pixels is { } size)
                {
                    video.Hold(size.Width, size.Height, 1f);
                }
                else if (panels.GameFixed is { } drawnAt)
                {
                    video.Hold(drawnAt.Width, drawnAt.Height, 1f);
                }
                else if (panels.GamePixels is { } pixels)
                {
                    video.Hold(pixels.Width, pixels.Height, scale);
                }

                break;

            case VideoPhase.Starting when video.Request is { } request && video.Held is { } held && panels.GamePixels == (held.Width, held.Height):
                try
                {
                    video.Started(world.StartRecording(request.Path, request.Fps, request.Quality, request.Steady, request.Sound));
                }
                catch (AbyssException refused)
                {
                    video.Refused(refused.Detail);
                }

                break;

            case VideoPhase.Recording when video.StopAsked || !playing:
                world.StopRecording();
                video.Stopping();
                break;

            case VideoPhase.Recording:
                video.Kept(world.Recording().Seconds);
                break;
        }

        while (world.FinishedRecording() is { } finished)
        {
            video.Finished(finished.Id, finished.Pictures, finished.Written, finished.Path);
        }
    }

    /// <summary>
    /// Has the preview's camera draw a model's picture at the size its inspector drew it this frame,
    /// or stop drawing where none was: a model's inspector shows it, and nothing else.
    /// </summary>
    /// <remarks>
    /// Saying the same size at every frame costs nothing until it changes, as the Game view's does. The
    /// panel paints the texture only once it exists, which is the frame after the first size.
    /// </remarks>
    private static void ShowPreview(World world, Panels panels, float scale)
    {
        if (panels.PreviewView is not { } size)
        {
            if (panels.PreviewShown)
            {
                world.HidePreview();
                panels.PreviewShown = false;
            }

            return;
        }

        uint wide = (uint)MathF.Max(MathF.Round(size.Width * scale), 1f);
        uint tall = (uint)MathF.Max(MathF.Round(size.Height * scale), 1f);

        world.ShowPreviewIn(Panels.ModelTexture, wide, tall, scale);
        panels.PreviewShown = true;
    }

    /// <summary>Moves the editor's camera to a window, if it is not already there.</summary>
    private static void Aim(World world, WindowId window, ref WindowId current)
    {
        if (window == current)
        {
            return;
        }

        world.SetCameraWindow(window);
        current = window;
    }

    /// <summary>
    /// Replaces the open scene with one from a file somebody picks.
    /// </summary>
    /// <remarks>
    /// <b>The history is cleared before the world changes, not after.</b> An undo entry names an
    /// entity and a component id, and both mean something only in the world that issued them -
    /// undoing into a replaced scene writes at an entity that is not there any more, which is
    /// refused if you are lucky and aimed at whatever reused the slot if you are not.
    /// </remarks>
    private static void OpenScene(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups? backups,
        string? current,
        Action<string> opened,
        Action emptied)
    {
        notice.Say("waiting for a file...");

        Files.AskToOpen(Beside(current), path =>
        {
            if (path is not { Length: > 0 })
            {
                notice.Clear();
                return;
            }

            // Asked about the open scene's changes once it is known what replaces it, and on the
            // frame's thread, where the question is drawn: this is the dialog's.
            host.Post(_ => editor.Leave(Opening(path), () => OpenFile(host, editor, scene, notice, backups, path, opened, emptied)));
        });
    }

    /// <summary>
    /// Opens the UI document at <paramref name="path"/> on its own, the open scene set aside: its
    /// elements built into a draft scene, which the hierarchy lists and the Scene panel draws.
    /// </summary>
    /// <param name="path">The document, under the asset root.</param>
    private static void OpenDocument(Host host, Documents documents, Scene scene, Notice notice, string path) =>
        host.Post(_ =>
        {
            string name = Path.GetFileName(path);
            try
            {
                documents.Open(Host.AssetRoot, path);
                notice.Say($"opened {name}: its elements in the Hierarchy, drawn in the Scene panel; the arrow over the Hierarchy goes back to the scene");
            }
            catch (Exception error)
            {
                scene.CloseDocument();
                Failed(notice, $"'{name}' could not be opened: {error.Message}");
            }
        });

    /// <summary>
    /// Opens the prefab or the model at <paramref name="path"/> on its own, the open scene set aside:
    /// its entities built into a scene of their own, which the hierarchy lists and the Scene panel
    /// draws, its top entity picked and framed.
    /// </summary>
    /// <param name="path">The prefab or the model, under the asset root.</param>
    /// <param name="model">Whether it is a model, whose prefab is looked at and never changed.</param>
    private static void OpenPrefab(Host host, Documents documents, Scene scene, Notice notice, string path, bool model) =>
        host.Post(_ =>
        {
            string name = Path.GetFileName(path);
            try
            {
                documents.OpenPrefab(path, model);
                notice.Say(model
                    ? $"opened {name} to look at: its import makes its prefab, so it is changed in its import settings, or in a prefab made of an instance of it; the arrow over the Hierarchy goes back to the scene"
                    : $"opened {name}: its entities in the Hierarchy, drawn in the Scene panel, and saved to it with Ctrl+S; the arrow over the Hierarchy goes back to the scene");
            }
            catch (Exception error)
            {
                scene.CloseDocument();
                Failed(notice, $"'{name}' could not be opened: {error.Message}");
            }
        });

    /// <summary>
    /// Writes the file open on its own to its file - a UI document, its class kept, or a prefab; then,
    /// once it is written, does <paramref name="then"/>. The game's previews of a document are built
    /// again from what was written, and the scene's instances of a prefab once its file is heard of.
    /// A model's prefab is never written, which is said.
    /// </summary>
    /// <remarks>Never when it could not be written: what was to come after a save is what the save was for.</remarks>
    private static void SaveDocument(Host host, Documents documents, Notice notice, DocumentStage open, Action? then = null) =>
        host.Post(_ =>
        {
            if (open.ReadOnly)
            {
                notice.Say($"{open.Name} is a model, whose prefab its import makes, so nothing here is written: change it in its import settings, or make a prefab of an instance of it");
                return;
            }

            try
            {
                SceneCapture captured = documents.Save(Host.AssetRoot);
                string what = open.IsUi ? "elements" : "entities";
                Said(notice, $"saved {captured.Document.Entities.Count:N0} {what} to {open.Name}", captured.Notes);
            }
            catch (Exception error)
            {
                Failed(notice, $"'{open.Name}' could not be saved: {error.Message}");
                return;
            }

            then?.Invoke();
        });

    /// <summary>
    /// Has the canvas draw the UI document open on its own into the picture the Scene panel shows,
    /// at the size it shows it and as the screen it chose; stops it while none is open.
    /// </summary>
    /// <remarks>Saying the same at every frame costs nothing until something changes, as the Game view's does.</remarks>
    private static void ShowCanvas(World world, EditorViewModel editor, Panels panels, float scale)
    {
        if (editor.Stage is not { IsUi: true } open || panels.CanvasView is not { } view)
        {
            if (panels.CanvasShown)
            {
                world.HideUiCanvas();
                panels.CanvasShown = false;
            }

            return;
        }

        uint wide = (uint)MathF.Max(MathF.Round(view.Width * scale), 1f);
        uint tall = (uint)MathF.Max(MathF.Round(view.Height * scale), 1f);
        world.ShowUiCanvasIn(open.Scene, Panels.CanvasTexture, wide, tall, view.Screen);
        panels.CanvasShown = true;
    }

    /// <summary>What opening a scene's file is called at the end of the question about the open one's changes.</summary>
    private static string Opening(string path) => $"before opening {Path.GetFileName(path)}";

    /// <summary>Replaces the open scene with the one in a file already chosen; see <see cref="OpenBackedUp"/>.</summary>
    private static void OpenFile(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups? backups,
        string path,
        Action<string> opened,
        Action emptied) =>
        host.Post(_ => OpenBackedUp(host, editor, scene, notice, backups, path, opened, emptied));

    /// <summary>The name of the backup of the scene in <paramref name="file"/>, null for one no file holds; see <see cref="SceneBackups.KeyOf"/>.</summary>
    internal static string BackupKey(EditorViewModel editor, string? file) => SceneBackups.KeyOf(
        file is { Length: > 0 } ? editor.Project.Database.IdOf(Path.GetRelativePath(Host.AssetRoot, file).Replace(Path.DirectorySeparatorChar, '/')) : AssetGuid.None,
        file);

    /// <summary>
    /// Replaces the open scene with the one in <paramref name="path"/>, as <see cref="OpenRead"/> does,
    /// asking first about a backup of it written after its file was: Restore opens the backup in the
    /// file's place, and Open Saved deletes it and opens the file. The backup of the scene open until now
    /// is deleted before, as its changes were asked about before this.
    /// </summary>
    /// <param name="post">Where the answer's work is done: the engine's frame, after the question is drawn.</param>
    /// <param name="editor">The editor, whose history the scene replaces.</param>
    /// <param name="scene">The open scene.</param>
    /// <param name="notice">The line along the bottom.</param>
    /// <param name="backups">The project's backups, or null for a project with none.</param>
    /// <param name="path">The scene's file, whole.</param>
    /// <param name="opened">Called with <paramref name="path"/> once it is open.</param>
    /// <param name="emptied">Called where it could not be built once the open scene had gone.</param>
    internal static void OpenBackedUp(
        IEngineGateway post,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups? backups,
        string path,
        Action<string> opened,
        Action emptied)
    {
        if (backups is null)
        {
            OpenRead(editor, scene, notice, path, opened, emptied);
            return;
        }

        backups.Forget();
        if (backups.Of(BackupKey(editor, path), path) is not { } backup
            || !editor.AskBackup(
                Path.GetFileNameWithoutExtension(path),
                backup.Written,
                () => post.Post(_ => Restore(editor, scene, notice, backups, backup, path, opened, emptied)),
                () => post.Post(_ =>
                {
                    backups.Discard(backup);
                    OpenRead(editor, scene, notice, path, opened, emptied);
                })))
        {
            OpenRead(editor, scene, notice, path, opened, emptied);
        }
    }

    /// <summary>
    /// Asks about the backup of a scene no file held, where one was left, as the editor starts: Restore
    /// opens it in place of the open scene, as a scene no file holds, and Discard deletes it. Not while
    /// another backup is asked about, which leaves it for the next start.
    /// </summary>
    /// <param name="post">Where the answer's work is done.</param>
    /// <param name="editor">The editor.</param>
    /// <param name="scene">The open scene.</param>
    /// <param name="notice">The line along the bottom.</param>
    /// <param name="backups">The project's backups.</param>
    /// <param name="untitled">Says the open scene is one no file holds, so a save asks where.</param>
    internal static void OfferUntitled(
        IEngineGateway post,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups backups,
        Action untitled)
    {
        if (editor.BackupQuestion is not null || backups.Of(SceneBackups.Untitled, null) is not { } backup)
        {
            return;
        }

        editor.AskBackup(
            null,
            backup.Written,
            () => post.Post(_ => Restore(editor, scene, notice, backups, backup, null, _ => untitled(), untitled)),
            () => post.Post(_ => backups.Discard(backup)));
    }

    /// <summary>
    /// Opens <paramref name="backup"/> in place of the open scene, as the scene in <paramref name="path"/> -
    /// or one no file holds, for null - with its changes unsaved, so a save writes them to the file; the
    /// backup kept until then. One that cannot be read is said and kept, and the file opened instead.
    /// </summary>
    internal static void Restore(
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups backups,
        SceneBackup backup,
        string? path,
        Action<string> opened,
        Action emptied)
    {
        string name = path is null ? "the untitled scene" : Path.GetFileName(path);
        SceneDocument document;
        try
        {
            document = SceneFile.Read(backup.Path);
        }
        catch (Exception error)
        {
            Failed(notice, $"the backup of {name} could not be read, and is left at {backup.Path}: {error.Message}");
            if (path is not null)
            {
                OpenRead(editor, scene, notice, path, opened, emptied);
            }

            return;
        }

        bool built = false;
        OpenSceneDocument(editor, scene, notice, document, path ?? backup.Path, chosen =>
        {
            built = true;
            opened(chosen);
        }, emptied);

        if (built)
        {
            editor.History.MarkUnsaved();
            backups.Restored(backup, editor.History.Edits);
            Said(notice, $"restored {name} from its backup of {BackupQuestion.When(backup.Written, DateTime.Now)}: {document.Entities.Count:N0} entities, not saved", []);
        }
    }

    /// <summary>
    /// Replaces the open scene with the one in the file at <paramref name="path"/>, the file read before
    /// anything is let go of: one the editor does not read leaves the open scene, the file it is
    /// saved to and its history as they were, so a save after writes what was open where it was.
    /// </summary>
    internal static void OpenRead(
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        string path,
        Action<string> opened,
        Action emptied)
    {
        SceneDocument document;
        try
        {
            document = SceneFile.Read(path);
        }
        catch (Exception error)
        {
            Failed(notice, $"'{Path.GetFileName(path)}' could not be opened: {error.Message}");
            return;
        }

        OpenSceneDocument(editor, scene, notice, document, path, opened, emptied);
    }

    /// <summary>
    /// Replaces the open scene with <paramref name="document"/>, read from <paramref name="path"/>.
    /// Where it cannot be built once the open scene has gone, what is left is an empty scene no file
    /// holds, so a save asks where rather than writing nothing over the file that was open.
    /// </summary>
    /// <remarks>The history is cleared before the world changes, not after; see <see cref="OpenScene"/>.</remarks>
    internal static void OpenSceneDocument(
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneDocument document,
        string path,
        Action<string> opened,
        Action emptied)
    {
        editor.History.Clear();

        try
        {
            SceneLoad loaded = scene.Open(document, path);
            opened(path);
            Said(notice, $"opened {Path.GetFileName(path)}: {loaded.Entities.Count:N0} entities", loaded.Notes);
        }
        catch (Exception error)
        {
            emptied();
            Failed(notice, $"'{Path.GetFileName(path)}' could not be opened, so an empty scene is open: {error.Message}");
        }
    }

    /// <summary>
    /// Replaces the open scene with a new one made from <paramref name="template"/>, which no file
    /// holds until it is saved: Untitled, and Save asks where.
    /// </summary>
    /// <remarks>The history is cleared before the world changes, as it is for a file opened; see <see cref="OpenScene"/>.</remarks>
    private static void NewScene(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneTemplate template,
        Action made) =>
        host.Post(_ =>
        {
            editor.History.Clear();
            SceneLoad loaded = scene.New(template.Document());
            made();
            Said(notice, $"made a new scene from {template.Name}: {loaded.Entities.Count:N0} entities", loaded.Notes);
        });

    /// <summary>
    /// Lists each package the game has that <c>settings/packages.json</c> does not - every one of a
    /// game older than the list, or one copied in by hand - so a copy of the game whose package
    /// folders git leaves out has them put back; said in Logs.
    /// </summary>
    private static void ListPackages(string game)
    {
        try
        {
            var registry = new PackageRegistry(new EditorPreferences(EditorPreferences.DefaultFile).Registry);
            HashSet<string> registered = [.. registry.Packages().Select(package => package.Id)];
            foreach (ListedPackage listed in PackageList.ListUnlisted(game, registered.Contains))
            {
                Log.Write(LogSeverity.Info, GameSource, $"listed {listed.Id} {listed.Version} in {PackageList.PathName}, which did not list it");
            }
        }
        catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, GameSource, $"{PackageList.PathName} cannot be read, so the packages it does not list are not listed: {unread.Message}");
        }
    }

    /// <summary>
    /// Builds the game the editor was asked to open, and chooses its library for the engine - before
    /// the first call to it, which is the only time that can be chosen.
    /// </summary>
    /// <remarks>
    /// <b>A game that does not build is still opened</b>, so that the errors in its scripts can be
    /// mended from it: its assets are there to look at, and what failed is said first thing, in the
    /// Logs panel and along the bottom. What it cannot have is anything the build would have made,
    /// so the engine is the editor's own - without the game's Rust plugins, which is said in as many
    /// words rather than left to be found by a scene that will not open.
    /// </remarks>
    private static (GameBuild? Built, string? Library) OpenGame(
        GameProject game,
        List<(LogSeverity Severity, string Text)> said,
        Splash? splash,
        CancellationToken stop)
    {
        GameBuild built;
        splash?.Say($"Building {game.Name}'s scripts…", game.Name);
        try
        {
            built = game.Build(stop, () => splash?.Say($"Building {game.Name}'s Rust…", game.Name));
        }
        catch (Exception error) when (error is GameProjectException or System.ComponentModel.Win32Exception or IOException)
        {
            said.Add((LogSeverity.Error, $"{game.Name} could not be built, because the .NET SDK could not be run: {error.Message}"));
            return (null, null);
        }

        if (stop.IsCancellationRequested)
        {
            return (null, null);
        }

        said.AddRange(built.Restored.Select(line => (LogSeverity.Info, $"{game.Name}: {line}")));

        if (!built.Built)
        {
            said.Add((LogSeverity.Error,
                $"{game.Name} did not build, so none of its components are loaded and the engine is the editor's own, " +
                $"without the game's Rust plugins. {built.Errors.Count} errors follow."));
            said.AddRange(built.Errors.Select(error => (LogSeverity.Error, error)));
            return (built, null);
        }

        said.Add((LogSeverity.Info, $"built {game.Name} ({GameProject.Configuration}) in {built.Took.TotalSeconds:F1} s"));

        if (built.Library is { } library)
        {
            try
            {
                AbyssLibrary.Use(GameLibrary.Stage(game.Name, library));
                said.Add((LogSeverity.Info, $"the engine is {game.Name}'s library, with its Rust plugins in it: {Path.GetFileName(library)}"));
                return (built, library);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                said.Add((LogSeverity.Error,
                    $"{game.Name}'s library could not be copied to be loaded, so the engine is the editor's own, " +
                    $"without the game's Rust plugins: {error.Message}"));
            }
        }

        return (built, null);
    }

    /// <summary>Loads a game's assembly and registers every component it declares, saying which.</summary>
    private static GameScripts Scripts(World world, GameProject game, GameBuild? built, string? library)
    {
        List<string> notes = [];
        GameScripts scripts = GameScripts.Open(game, built, library, world, notes);

        if (scripts.Code is not null)
        {
            Log.Write(
                LogSeverity.Info,
                GameSource,
                scripts.Components.Count == 0
                    ? $"{game.Name} declares no components"
                    : $"{game.Name}'s components: {string.Join(", ", scripts.Components.Select(found => found.Name))}");
        }

        foreach (string note in notes)
        {
            Log.Write(LogSeverity.Warning, GameSource, note);
        }

        return scripts;
    }

    /// <summary>A game's Player as its file says now; the defaults for no game, or a file that cannot be read.</summary>
    internal static PlayerSettings ReadPlayer(string home)
    {
        if (home.Length == 0)
        {
            return new PlayerSettings();
        }

        try
        {
            return PlayerSettings.Read(home);
        }
        catch (Exception unread) when (unread is FormatException or IOException)
        {
            Log.Write(LogSeverity.Warning, GameSource, $"{PlayerSettings.PathName} could not be read, so the game plays as Player's defaults say: {unread.Message}");
            return new PlayerSettings();
        }
    }

    /// <summary>What Play builds: the plugins a game's assembly names.</summary>
    /// <remarks>
    /// A game that names none still plays - its Rust plugins are in the engine either way - and is
    /// told how to name its C# ones, since a game with systems and no plugin is the likely mistake.
    /// </remarks>
    internal static IReadOnlyList<PlayedPlugin> Plugins(GameProject game, Assembly? code, IReadOnlyList<Assembly> packages)
    {
        if (code is null)
        {
            return [];
        }

        // Its packages' plugins first, each after the packages it needs, as the built game builds them.
        IReadOnlyList<AbyssPluginAttribute> named;
        try
        {
            named = [.. packages.SelectMany(AbyssPluginAttribute.In), .. AbyssPluginAttribute.In(code)];
        }
        catch (Exception error) when (error is TypeLoadException or FileNotFoundException or FileLoadException)
        {
            Log.Write(LogSeverity.Warning, GameSource, $"{game.Name}'s plugins could not be read: {error.Message}");
            return [];
        }

        Log.Write(
            LogSeverity.Info,
            GameSource,
            named.Count == 0
                ? $"{game.Name} names no C# plugins, so only its Rust plays: a plugin is named with " +
                  "[assembly: AbyssPlugin<T>]"
                : $"{game.Name}'s C# plugins: {string.Join(", ", named.Select(Described))}");

        return [.. named.Select(PlayedPlugin.Named)];

        static string Described(AbyssPluginAttribute plugin) =>
            plugin.IsEditorOnly ? $"{plugin.Plugin.Name} (editor only)"
            : plugin.ExecutesAlways ? $"{plugin.Plugin.Name} (always)"
            : plugin.Plugin.Name;
    }

    /// <summary>What Play says when the game's scripts have not built.</summary>
    private static string Unplayable(string game) =>
        $"{game} did not build, so there is nothing to play: its errors are in Logs, and it is built again when " +
        "its scripts change, or with Ctrl+R.";

    /// <summary>What Stop says it did.</summary>
    private static string Stopped(SnapshotRestore restored)
    {
        string taken = restored.Despawned switch
        {
            0 => string.Empty,
            1 => ", with the one entity the game made taken away",
            int many => $", with the {many:N0} entities the game made taken away",
        };

        string back = restored.Respawned.Count switch
        {
            0 => string.Empty,
            1 => "; the one it took away is back, as a new entity",
            int many => $"; the {many:N0} it took away are back, as new entities",
        };

        return $"stopped: the scene is as it was when Play was pressed{taken}{back}";
    }

    /// <summary>Asks where the scene should go, and writes it there; then, once it is written, does <paramref name="then"/>.</summary>
    private static void AskWhereToSave(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        string? current,
        Action<string> saved,
        Action? then = null)
    {
        notice.Say("waiting for a file...");

        Files.AskToSave(Beside(current), Path.GetFileName(current), path =>
        {
            if (path is not { Length: > 0 })
            {
                notice.Clear();
                return;
            }

            saved(path);
            SaveScene(host, editor, scene, notice, path, then);
        });
    }

    /// <summary>
    /// Starts a game that was just built, and says so, or why it could not be started: a desktop game
    /// from its folder, a Mac app by the executable inside it, pointed at the editor's server for its
    /// add-ons while Project Settings > Add-ons serves them; a web game's page served by it and opened
    /// in the browser.
    /// </summary>
    private static void RunBuilt(AddOnSettingsViewModel addOns, GameBuilt built, string game)
    {
        // A game for Android, installed on the phone plugged in and started there.
        if (built.Executable is { } apk && apk.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
        {
            if (AndroidBuildSupport.Find(out _) is not { } tools)
            {
                Log.Write(LogSeverity.Error, AndroidRunner.Source, $"{Path.GetFileName(apk)} could not be run, as Android's tools are no longer all on this computer");
                return;
            }

            AndroidChoice android;
            try
            {
                android = GameBuilder.AndroidOf(game, tools);
            }
            catch (Exception unread) when (unread is FormatException or IOException)
            {
                Log.Write(LogSeverity.Error, AndroidRunner.Source, $"{Path.GetFileName(apk)} could not be run, as Player's settings could not be read: {unread.Message}");
                return;
            }

            s_android.Run(android.Tools, apk, android.Package, Path.GetFileNameWithoutExtension(apk));
            return;
        }

        // A game for iOS, installed on a simulated iPhone and started there; before a Mac app is
        // looked for, as both are .app folders.
        if (built.Executable is { } ios && IOSBundle.IsApp(ios))
        {
            if (IOSBuildSupport.Find(out _) is not { } xcode)
            {
                Log.Write(LogSeverity.Error, IOSRunner.Source, $"{Path.GetFileName(ios)} could not be run, as no Xcode that builds for iOS is on this Mac any longer");
                return;
            }

            // The identifier the app was built with, which the build said, and which Player may no
            // longer say where a build was told another.
            if (IOSBundle.Identifier(ios) is not { } identifier)
            {
                Log.Write(LogSeverity.Error, IOSRunner.Source, $"{Path.GetFileName(ios)} could not be run, as its Info.plist names no bundle identifier");
                return;
            }

            if (IOSBundle.ForDevice(ios))
            {
                s_ios.RunOnDevice(xcode, ios, identifier, Path.GetFileNameWithoutExtension(ios));
            }
            else
            {
                s_ios.Run(xcode, ios, identifier, Path.GetFileNameWithoutExtension(ios));
            }

            return;
        }

        if (addOns.RunOf(built) is not (string executable, var arguments))
        {
            return;
        }

        // A game for the web, its page served on this computer and opened in the browser.
        if (executable.StartsWith("http", StringComparison.Ordinal))
        {
            try
            {
                using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable) { UseShellExecute = true });
                Log.Write(LogSeverity.Info, "build", $"playing {Path.GetFileName(built.Folder)} in the browser at {executable}");
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Log.Write(LogSeverity.Error, "build", $"the browser could not be opened at {executable}, which serves the game: {error.Message}");
            }

            return;
        }

        if (executable.EndsWith(MacBundle.Extension, StringComparison.OrdinalIgnoreCase))
        {
            executable = Path.Combine(executable, "Contents", "MacOS", Path.GetFileNameWithoutExtension(executable));
        }

        try
        {
            using System.Diagnostics.Process? started = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable, arguments ?? string.Empty)
            {
                WorkingDirectory = Path.GetDirectoryName(executable)!,
                UseShellExecute = false,
            });
            Log.Write(LogSeverity.Info, "build", arguments is null ? $"started {Path.GetFileName(executable)}" : $"started {Path.GetFileName(executable)} {arguments}");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Log.Write(LogSeverity.Error, "build", $"{executable} could not be started: {error.Message}");
        }
    }

    /// <summary>Writes the open scene to a path already chosen; then, once it is written, does <paramref name="then"/>.</summary>
    /// <remarks>Never when it could not be written: what was to come after a save is what the save was for.</remarks>
    private static void SaveScene(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        string path,
        Action? then = null) =>
        host.Post(_ =>
        {
            try
            {
                SceneCapture captured = scene.Save(path);
                editor.History.Saved();
                Said(
                    notice,
                    $"saved {captured.Document.Entities.Count:N0} entities to {Path.GetFileName(path)}",
                    captured.Notes);
            }
            catch (Exception error)
            {
                Failed(notice, $"'{Path.GetFileName(path)}' could not be saved: {error.Message}");
                return;
            }

            then?.Invoke();
        });

    /// <summary>
    /// Reads a game's shader again after it was saved, saying so in the log; one never read is left
    /// to be read when something asks for it.
    /// </summary>
    /// <remarks>
    /// A shader whose values cannot be read is refused and draws as it did, which is said as an error:
    /// a file half-typed is a moment in somebody's editing. A mistake the renderer finds compiling it
    /// is said by the renderer, in the log, the frame it is drawn.
    /// </remarks>
    private static void Reread(World world, string saved)
    {
        try
        {
            if (world.ReloadShader(saved))
            {
                Log.Write(LogSeverity.Info, ShaderSource, $"read {saved} again, and what runs it draws with what it says now");
            }
        }
        catch (AbyssException error)
        {
            Log.Write(LogSeverity.Error, ShaderSource, $"{saved} was saved and not read again, so it draws as it did: {error.Message}");
        }
    }

    /// <summary>The folder a dialog should start in, or null to let the platform decide.</summary>
    private static string? Beside(string? path) =>
        path is { Length: > 0 } ? Path.GetDirectoryName(path) : Host.AssetRoot;

    /// <summary>
    /// Says what happened, and the first thing that went not quite right, and logs all of it.
    /// </summary>
    /// <remarks>
    /// Notes are what a scene file could not say exactly - a material it had to approximate, a
    /// component this build does not know. Every one goes to the Logs panel as a warning, after the
    /// line saying what they are notes on; the line along the bottom gets the count and the first
    /// one, because a status line that tried to show eleven of them would show none of them.
    /// </remarks>
    /// <param name="notice">The line along the bottom.</param>
    /// <param name="what">What happened.</param>
    /// <param name="notes">What did not go quite right.</param>
    /// <param name="source">What the notes are logged as: a scene's, unless they are about something else.</param>
    /// <param name="told">What went as it should and is worth a line of its own, logged as information.</param>
    private static void Said(Notice notice, string what, IReadOnlyList<string> notes, string source = SceneSource, IReadOnlyList<string>? told = null)
    {
        Log.Write(LogSeverity.Info, LogSource, what);

        // What went as it should and is still worth knowing: a component back with what it held.
        foreach (string line in told ?? [])
        {
            Log.Write(LogSeverity.Info, source, line);
        }

        foreach (string note in notes)
        {
            Log.Write(LogSeverity.Warning, source, note);
        }

        notice.Say(notes.Count > 0 ? $"{what} — {notes.Count} notes in Logs, the first: {notes[0]}" : what);
    }

    /// <summary>
    /// Where the open scene's file is after the Project panel changed the project's files: where
    /// it was, where a move or a rename of it or of a folder it is in put it, or nowhere, if it
    /// was deleted - and then the next Save asks where to write the scene, as a scene from nowhere
    /// does.
    /// </summary>
    /// <param name="project">The project's folder, which the change's paths start from.</param>
    /// <param name="sceneFile">Where the open scene's file was: a whole path.</param>
    /// <param name="change">What the Project panel did.</param>
    internal static string? Follow(string project, string sceneFile, FileChange change)
    {
        string root = Path.GetFullPath(project);
        string relative = Path.GetRelativePath(root, Path.GetFullPath(sceneFile));

        // A scene outside the project is out of the Project panel's reach.
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return sceneFile;
        }

        return change.Follow(relative.Replace('\\', '/')) is { } now
            ? Path.Combine(root, now.Replace('/', Path.DirectorySeparatorChar))
            : null;
    }

    /// <summary>
    /// Opens a file in the code editor at <paramref name="line"/>, where the code editor can be told a
    /// line: Visual Studio Code, by the command its installer puts on the path. Anywhere else, the
    /// file is opened as <see cref="OpenInEditor"/> opens it, at its top.
    /// </summary>
    private static void OpenAtLine(Notice notice, string path, int line)
    {
        string? code = CodeCommand();
        if (code is null)
        {
            OpenInEditor(notice, path);
            return;
        }

        try
        {
            var start = OperatingSystem.IsWindows()
                ? new System.Diagnostics.ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", code, "--goto", $"{path}:{line}" } }
                : new System.Diagnostics.ProcessStartInfo(code) { ArgumentList = { "--goto", $"{path}:{line}" } };
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(start);
            notice.Say($"opened {Path.GetFileName(path)} at line {line}");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            OpenInEditor(notice, path);
        }
    }

    /// <summary>Opens a page of the website in the browser somebody uses.</summary>
    private static void OpenInBrowser(Notice notice, Uri address)
    {
        try
        {
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException)
        {
            // In the log whole, so it can be copied into a browser by hand.
            Log.Write(LogSeverity.Warning, "account", $"the browser could not be opened, so open this page in one: {address.AbsoluteUri} ({error.Message})");
            notice.Say("The browser could not be opened: the page to open is in Logs.");
        }
    }

    /// <summary>Visual Studio Code's command, where its installer put it on the path; null elsewhere.</summary>
    private static string? CodeCommand() => (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(folder => Path.Combine(folder.Trim('"'), OperatingSystem.IsWindows() ? "code.cmd" : "code"))
        .FirstOrDefault(File.Exists);

    /// <summary>
    /// Opens a script of the game's page in a code editor, never running it: in Visual Studio Code
    /// where its command is on the path, and on Windows elsewhere by the file's Edit, which opens its
    /// text - Open, what a double-click in Explorer does, hands a <c>.js</c> file to Windows Script
    /// Host, which runs it - or Open With where nothing edits it.
    /// </summary>
    private static void OpenAsText(Notice notice, string path)
    {
        string name = Path.GetFileName(path);
        if (CodeCommand() is { } code)
        {
            try
            {
                var start = OperatingSystem.IsWindows()
                    ? new System.Diagnostics.ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", code, path } }
                    : new System.Diagnostics.ProcessStartInfo(code) { ArgumentList = { path } };
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(start);
                notice.Say($"opened {name}");
                return;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Opened as Windows edits it, below.
            }
        }

        if (!OperatingSystem.IsWindows())
        {
            Opened(notice, path, name);
            return;
        }

        try
        {
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Verb = "edit" });
            Log.Write(LogSeverity.Info, ProjectSource, $"opened {name}");
            notice.Say($"opened {name}");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            AskWhatOpens(notice, path, name);
        }
    }

    /// <summary>
    /// Opens a script or a shader in whatever the platform opens its kind of file with, and says so,
    /// or says why it could not.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A script or a shader double-clicked in the Project panel opens in a code editor. There are no
    /// preferences to choose one with here yet, so it is the one the platform has for the file: the
    /// code editor somebody has already chosen, started through the platform's shell.
    /// </para>
    /// <para>
    /// <b>A kind of file nothing opens yet</b> - a shader, the first time, on a machine that has
    /// never been given a <c>.wesl</c> - is Windows' error 1155, no association, and there Windows is
    /// asked which program should, as its own file manager asks: the program chosen then opens it,
    /// and every one of its kind after it.
    /// </para>
    /// </remarks>
    private static void OpenInEditor(Notice notice, string path)
    {
        string name = Path.GetFileName(path);
        if (AssetShelf.FlavorOf(path) == AssetFlavor.WebScript)
        {
            OpenAsText(notice, path);
            return;
        }

        Opened(notice, path, name);
    }

    /// <summary>Opens a file as the system opens one of its kind; asks which program opens it where none is chosen.</summary>
    private static void Opened(Notice notice, string path, string name)
    {
        try
        {
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            Log.Write(LogSeverity.Info, ProjectSource, $"opened {name}");
            notice.Say($"opened {name}");
        }
        catch (System.ComponentModel.Win32Exception error) when (OperatingSystem.IsWindows() && error.NativeErrorCode == NoAssociation)
        {
            AskWhatOpens(notice, path, name);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            string what = $"{name} could not be opened: {error.Message}";
            Log.Write(LogSeverity.Warning, ProjectSource, what);
            notice.Say(what);
        }
    }

    /// <summary>Windows' error for a file of a kind no program is chosen to open (<c>ERROR_NO_ASSOCIATION</c>).</summary>
    private const int NoAssociation = 1155;

    /// <summary>Asks Windows which program should open a file of a kind none does yet: its Open With.</summary>
    private static void AskWhatOpens(Notice notice, string path, string name)
    {
        try
        {
            using System.Diagnostics.Process? asked = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Verb = "openas" });
            string what = $"no program opens {Path.GetExtension(path)} files yet, so Windows asks which should open {name}";
            Log.Write(LogSeverity.Info, ProjectSource, what);
            notice.Say(what);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            string what = $"{name} could not be opened: no program opens {Path.GetExtension(path)} files, and {error.Message}";
            Log.Write(LogSeverity.Warning, ProjectSource, what);
            notice.Say(what);
        }
    }

    /// <summary>
    /// Shows a file or a folder in the platform's file manager, picked in the folder it is in, and
    /// says so, or says why it could not: Explorer's <c>/select</c>, Finder's <c>open -R</c>, and
    /// elsewhere the folder it is in, opened.
    /// </summary>
    private static void Reveal(Notice notice, string path)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));

        try
        {
            System.Diagnostics.ProcessStartInfo start;
            if (OperatingSystem.IsWindows())
            {
                // Explorer reads its switch and the path as one argument, the path quoted after the
                // comma, and answers 1 whether it showed it or not; so it is started and not asked.
                start = new System.Diagnostics.ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{path}\"" };
            }
            else if (OperatingSystem.IsMacOS())
            {
                start = new System.Diagnostics.ProcessStartInfo("open") { ArgumentList = { "-R", path } };
            }
            else
            {
                start = new System.Diagnostics.ProcessStartInfo("xdg-open") { ArgumentList = { Path.GetDirectoryName(path) ?? path } };
            }

            using System.Diagnostics.Process? shown = System.Diagnostics.Process.Start(start);
            Log.Write(LogSeverity.Info, ProjectSource, $"showed {name} in the file manager");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            string what = $"{name} could not be shown in the file manager: {error.Message}";
            Log.Write(LogSeverity.Warning, ProjectSource, what);
            notice.Say(what);
        }
    }

    /// <summary>
    /// Opens a folder in the platform's file manager - Explorer, Finder, or the desktop's own - as
    /// <see cref="Reveal"/> shows a file in its folder, saying where it could not.
    /// </summary>
    private static void OpenFolder(Notice notice, string folder)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        try
        {
            string manager = OperatingSystem.IsWindows() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open";
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(manager) { ArgumentList = { folder } });
            Log.Write(LogSeverity.Info, ProjectSource, $"opened {name} in the file manager");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            string what = $"{name} could not be opened in the file manager: {error.Message}";
            Log.Write(LogSeverity.Warning, ProjectSource, what);
            notice.Say(what);
        }
    }

    /// <summary>Says what a drop from the desktop copied into the project, and what it did not.</summary>
    private static void Copied(Notice notice, ProjectViewModel project, CopyReport report)
    {
        string what = report.Copied.Count switch
        {
            0 => $"nothing dropped was copied into {project.DropTarget}",
            1 => $"copied {Path.GetFileName(report.Copied[0])} into {project.DropTarget}",
            var many => $"copied {many} files and folders into {project.DropTarget}",
        };

        Said(notice, what, report.Refused, ProjectSource);
    }

    /// <summary>
    /// Reads the project's folders again, as Refresh asks: every asset's identity first, so one
    /// that arrived while the editor was open is given its own, then the browser.
    /// </summary>
    private static void Reread(EditorViewModel editor)
    {
        Scene.Assets.Refresh();
        editor.Project.Scan(Host.AssetRoot, Scene.Assets, Host.Beside);
    }

    /// <summary>Says something failed, and logs it as an error.</summary>
    private static void Failed(Notice notice, string what)
    {
        Log.Write(LogSeverity.Error, LogSource, what);
        notice.Say(what);
    }

    /// <summary>
    /// Brings the open scene's instances up to date with every prefab that changed since they were
    /// built, and tells the editor each entity of them as the one it was, which its undo and its
    /// pick follow. Not while the game plays: Stop puts the scene back as it was at Play, and does
    /// this after.
    /// </summary>
    private static void Brought(EditorViewModel editor, PlayMode play, Scene scene)
    {
        if (play.IsPlaying)
        {
            return;
        }

        PrefabRefreshed?[] refreshed;
        try
        {
            // And the templates placed in the document open on its own, which keeps its own.
            refreshed = [scene.RefreshPrefabs(), scene.RefreshDocumentPrefabs()];
        }
        catch (Exception error) when (error is AbyssException or IOException or UnauthorizedAccessException or SceneFormatException)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"the scene's instances could not be brought up to date with their prefabs: {error.Message}");
            return;
        }

        foreach (PrefabRefreshed each in refreshed.OfType<PrefabRefreshed>())
        {
            editor.Respawned(each.Remade);
            foreach (string note in each.Notes)
            {
                Log.Write(LogSeverity.Warning, LogSource, note);
            }

            if (each.Instances > 0)
            {
                Log.Write(
                    LogSeverity.Info,
                    LogSource,
                    each.Instances == 1
                        ? "an instance was built again of its prefab, which had changed"
                        : $"{each.Instances} instances were built again of their prefabs, which had changed");
            }
        }
    }

    /// <summary>Refreshes the panels and the line along the bottom.</summary>
    private static void Report(
        EditorViewModel editor,
        World world,
        GuiRuntime gui,
        Panels panels,
        Notice notice,
        string? sceneFile,
        float frameMs)
    {
        editor.Refresh();
        editor.Scene.Renderer = world.RendererDescription();

        string readout =
            $"{frameMs,5:F1} ms  {(frameMs > 0.01f ? 1000f / frameMs : 0f),4:F0} fps   " +
            $"{Path.GetFileName(sceneFile) ?? "untitled",-20} " +
            $"{world.VisibleCount(),5:N0} drawn   " +
            $"{editor.Hierarchy.Total,5:N0} entities   " +
            $"{editor.Inspector.ValueCount,3:N0} fields   " +
            $"{gui.Triangles,6:N0} interface tris in {gui.DrawCalls}   " +
            $"{editor.Scene.Renderer}";

        // A notice wins while it is up: the readout is true several times a second and the thing
        // somebody has just done is true once.
        editor.Status = notice.Over(readout);
    }
}
