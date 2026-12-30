using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Abyss.Core.Scenes;

namespace Abyss.Core;

/// <summary>Where a game plays from, and what its build says of it: what <see cref="Player.Plan"/> works out.</summary>
/// <param name="Home">The folder beside the game: its executable's, or its build's output.</param>
/// <param name="Pack">The pack it plays from, its whole path; null to play from the folders beside it.</param>
/// <param name="Settings">What its build says: its scenes.</param>
/// <param name="Player">What its Player says: its name, its window, its icon.</param>
public sealed record PlayerStart(string Home, string? Pack, BuildSettings Settings, PlayerSettings Player)
{
    /// <summary>
    /// Every other pack beside the main one, by its whole path, in order of their names: each group's
    /// a build made, and any added after it, mounted as the game starts over the main one.
    /// </summary>
    public IReadOnlyList<string> More { get; init; } = [];

    /// <summary>Its mix: the buses its sounds play on, Master alone for a game that says nothing of them.</summary>
    public AudioMix Mix { get; init; } = new();

    /// <summary>Why its mix could not be read, which leaves it Master alone; null when it was.</summary>
    public string? MixProblem { get; init; }

    /// <summary>Its sorting layers: Default alone for a game that says nothing of them.</summary>
    public SortingLayers Sorting { get; init; } = new();

    /// <summary>Why its sorting layers could not be read, which leaves them Default alone; null when they were.</summary>
    public string? SortingProblem { get; init; }

    /// <summary>Its input actions: <see cref="InputActions.Default"/> for a game that says nothing of them.</summary>
    public InputActions Input { get; init; } = InputActions.Default();

    /// <summary>Why its input actions could not be read, which leaves them the default ones; null when they were.</summary>
    public string? InputProblem { get; init; }

    /// <summary>Its interface's theme and reference resolution: none, and 1920 by 1080, for a game that says nothing of them.</summary>
    public UiSettings Ui { get; init; } = new();

    /// <summary>Why its interface's settings could not be read, which leaves them the defaults; null when they were.</summary>
    public string? UiProblem { get; init; }

    /// <summary>Where it downloads its add-ons from: nowhere, for a game that says nothing of it.</summary>
    public AddOnSettings AddOns { get; init; } = new();

    /// <summary>
    /// The address to download its add-ons from in place of its settings': the command line's
    /// <c>--content</c>, which Build And Run gives while the add-on server is on; or null.
    /// </summary>
    public string? ContentAddress { get; init; }

    /// <summary>Why its Add-ons settings could not be read, which leaves it downloading nothing; null when they were.</summary>
    public string? AddOnsProblem { get; init; }

    /// <summary>Its clock: sixty fixed steps a second, at the speed time passes, for a game that says nothing of it.</summary>
    public TimeSettings Time { get; init; } = new();

    /// <summary>Why its Time settings could not be read, which leaves them the defaults; null when they were.</summary>
    public string? TimeProblem { get; init; }

    /// <summary>Its layers by name: Default alone for a game that names none.</summary>
    public LayerSettings Layers { get; init; } = new();

    /// <summary>Why its layers could not be read, which leaves them Default alone; null when they were.</summary>
    public string? LayersProblem { get; init; }
}

/// <summary>
/// The engine's startup for a game: the window, the game's pack, its components and plugins, and its
/// build's first scene; what a built game runs, and what <c>dotnet run</c> runs from a game's folders.
/// </summary>
/// <remarks>
/// A game writes no <c>Main</c>: the source generator writes <c>AbyssGame</c> into it, with its
/// components' registration, <c>Run</c> for its <c>Program</c>, and the <c>abyss_game_main</c> a built
/// game's executable starts through (see <c>abyss-player</c>), both of which come here. It plays from the
/// pack beside it (<see cref="Pack.Main"/>, or one named with <c>--pack</c>), else from its project's
/// folders as the editor reads them (<see cref="HomeOf"/>), with models from the project's cache
/// (<see cref="CacheOf"/>). Nothing is copied beside the game when it builds.
/// </remarks>
public static class Player
{
    private const string Source = "player";

    /// <summary>The folder in the player's data folder that a built game's log files go in, one per run; see <see cref="SessionLog"/>.</summary>
    public const string LogsFolder = "logs";

    /// <summary>What a game's build calls the folder of its project, which a game played from its folders plays from, and finds its cache by.</summary>
    public const string ProjectKey = "AbyssProject";

    /// <summary>Plays a game from where it is, and returns what it exits with.</summary>
    /// <param name="game">The game's assembly, whose plugins it plays.</param>
    /// <param name="register">Registers every component the game declares, before anything names one.</param>
    /// <param name="args">The command line, without the program: <c>--pack</c> and a pack's path, to play from that pack; <c>--no-vsync</c>, to draw as fast as it can, as a game's speed is measured; <c>--headless</c>, to play with no window, renderer or sound, as a dedicated server (<see cref="IsHeadless"/>).</param>
    public static int Run(Assembly game, Action<World> register, IReadOnlyList<string> args) =>
        Run(game, [], register, args, fromExecutable: false);

    /// <summary>Plays a game with packages from where it is, and returns what it exits with.</summary>
    /// <param name="game">The game's assembly, whose plugins it plays.</param>
    /// <param name="packages">Its packages' assemblies, whose plugins it plays before the game's, each after the packages it needs.</param>
    /// <param name="register">Registers every component the game and its packages declare, before anything names one.</param>
    /// <param name="args">The command line, without the program: <c>--pack</c> and a pack's path, to play from that pack; <c>--no-vsync</c>, to draw as fast as it can, as a game's speed is measured; <c>--headless</c>, to play with no window, renderer or sound, as a dedicated server (<see cref="IsHeadless"/>).</param>
    public static int Run(Assembly game, IReadOnlyList<Assembly> packages, Action<World> register, IReadOnlyList<string> args) =>
        Run(game, packages, register, args, fromExecutable: false);

    /// <summary>
    /// Where a game played from its folders finds its models' imports: the project's cache, where the
    /// build says its project is (<see cref="ProjectKey"/>, which a built game is not given); else a cache
    /// beside its folders.
    /// </summary>
    /// <param name="game">The game's assembly.</param>
    /// <param name="home">The folder beside the game.</param>
    public static string CacheOf(Assembly game, string home)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(home);

        string beside = Path.Combine(home, ModelImporter.CacheFolder);
        if (ProjectOf(game) is not { } project)
        {
            return beside;
        }

        string cache = Path.Combine(project, ModelImporter.CacheFolder);
        return Directory.Exists(cache) ? cache : beside;
    }

    /// <summary>
    /// Where a game plays from: the folder beside it, where a pack to play is there (the one <c>--pack</c>
    /// names, or <see cref="Pack.Main"/>), or a Mac app's <c>Contents/Resources</c> where the pack is there;
    /// else the folder of the project its build names (<see cref="ProjectKey"/>, which a built game is not
    /// given), read in place as the editor reads it; else the folder beside it.
    /// </summary>
    /// <param name="game">The game's assembly.</param>
    /// <param name="beside">The folder beside the game.</param>
    /// <param name="args">The command line, without the program.</param>
    public static string HomeOf(Assembly game, string beside, IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentException.ThrowIfNullOrEmpty(beside);
        ArgumentNullException.ThrowIfNull(args);

        if (PackNamed(args) is not null || File.Exists(Path.Combine(beside, Pack.Main)))
        {
            return beside;
        }

        // A Mac app's, where Apple keeps what is not code: Contents/Resources, beside Contents/MacOS.
        string resources = Path.GetFullPath(Path.Combine(beside, "..", "Resources"));
        if (File.Exists(Path.Combine(resources, Pack.Main)))
        {
            return resources;
        }

        return ProjectOf(game) is { } project && Directory.Exists(project) ? project : beside;
    }

    /// <summary>
    /// The window a game opens: its title, and its Player's size, mode and resizing; synced to the
    /// display unless the command line says <c>--no-vsync</c>, for measuring a game's speed.
    /// </summary>
    public static WindowSetup WindowFor(string title, PlayerSettings player, IReadOnlyList<string> args) =>
        WindowFor(title, player, args, wholeScreen: IOS.IsHost);

    /// <summary>
    /// The window a game opens, as <see cref="WindowFor(string, PlayerSettings, IReadOnlyList{string})"/>
    /// says, borderless whatever Player says where it is to fill the screen: on iOS. There winit
    /// makes the window at the size asked with no screen to ask about, and Bevy then scales it by
    /// the screen's 3, drawing 3840 by 2160 into a screen of 2532 by 1170 and showing two thirds of
    /// it; and the one size winit says comes before Bevy has the window. Borderless, Bevy sizes the
    /// window by the screen itself.
    /// </summary>
    internal static WindowSetup WindowFor(string title, PlayerSettings player, IReadOnlyList<string> args, bool wholeScreen)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(args);
        return new WindowSetup(title, player.Width, player.Height)
        {
            Fullscreen = wholeScreen ? FullscreenMode.Borderless : player.Fullscreen,
            Resizable = player.Resizable,
            VSync = !args.Contains("--no-vsync"),
        };
    }

    /// <summary>
    /// Whether the command line says <c>--headless</c>: the game played with no window, renderer or sound, as a dedicated
    /// server is run, and as a test runs it on a computer with no screen or GPU. Only on a computer, the one place a game
    /// is given a command line.
    /// </summary>
    /// <param name="args">The command line, without the program.</param>
    public static bool IsHeadless(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Contains("--headless") && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS());
    }

    /// <summary>
    /// What a game's world is made with: its <paramref name="window"/>, a renderer and sound with it; and with no window,
    /// none of them, its assets alone.
    /// </summary>
    internal static WorldSetup SetupFor(WindowSetup? window, PlayerStart start) => new()
    {
        Window = window,
        Assets = new AssetSetup(Path.Combine(start.Home, "assets")),
        // On Android the cameras' MSAA is the Player's, none unless the game says: see RenderSetup.CameraMsaa.
        Rendering = window is null ? null : new RenderSetup { CameraMsaa = Android.IsHost ? start.Player.AndroidMsaa : null },
        Audio = window is not null,
    };

    /// <summary>
    /// The frames a second a game with no window is capped at: its fixed rate, so each frame takes about one fixed step,
    /// as a server's tick.
    /// </summary>
    internal static int HeadlessFrameCap(TimeSettings time) => Math.Clamp((int)Math.Round(time.FixedRate), 1, GameDisplay.MostFrames);

    /// <summary>
    /// Starts the game's network as its command line says: <c>--join address</c> joins the server there, <c>--code code</c>
    /// joins the game of that code through the relay, <c>--host</c> hosts and <c>--serve</c> serves, on <c>--port</c> or
    /// <see cref="GameNetwork.DefaultPort"/>, through the relay too with <c>--relay</c>; nothing for none.
    /// <c>--relay address</c> names a relay other than the engine's own, such as one on this computer. With
    /// <c>--ping milliseconds</c> and <c>--loss percent</c>, over a worse network made on purpose
    /// (<see cref="GameNetwork.Simulate"/>). In a browser, its page's <c>?join=</c>, <c>?code=</c> and <c>?relay=</c> say
    /// the same. One that cannot start is said in the log, and the game plays on with no network.
    /// </summary>
    internal static void StartNetwork(World world, IReadOnlyList<string> args)
    {
        int port = int.TryParse(Named(args, "--port"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int given)
            ? given
            : GameNetwork.DefaultPort;
        try
        {
            float ping = Number(Named(args, "--ping")) / 1000f;
            float loss = Number(Named(args, "--loss")) / 100f;
            if (ping > 0f || loss > 0f)
            {
                world.Network.Simulate(ping, loss);
            }

            bool relays = args.Contains("--relay");
            if ((Named(args, "--relay") ?? PageSays("relay")) is { Length: > 0 } relay && !relay.StartsWith("--", StringComparison.Ordinal))
            {
                world.Network.RelayAddress = relay;
            }

            if ((Named(args, "--join") ?? PageSays("join")) is { Length: > 0 } address)
            {
                world.Network.Join(address);
            }
            else if ((Named(args, "--code") ?? PageSays("code")) is { Length: > 0 } code)
            {
                world.Network.JoinByCode(code);
            }
            else if (args.Contains("--host"))
            {
                world.Network.Host(port, relay: relays);
            }
            else if (args.Contains("--serve"))
            {
                world.Network.Serve(port, relay: relays);
            }
        }
        catch (Exception refused) when (refused is Native.AbyssException or ArgumentException)
        {
            Log.Write(LogSeverity.Error, "network", $"the network the command line asks for could not start: {refused.Message}");
        }
    }

    /// <summary>
    /// What a game in a browser's page says of its network as it starts, as the command line does on a desktop:
    /// <c>?join=</c> the server it joins - a link to play on a server - <c>?code=</c> the game it joins through the relay,
    /// <c>?relay=</c> a relay other than the engine's own. Null for none, or elsewhere than in a browser.
    /// </summary>
    private static string? PageSays(string option)
    {
        if (!Browser.IsHost)
        {
            return null;
        }

        try
        {
            return JSCalls.Read(JSCalls.Call("#engine", "networkOption", $"[\"{option}\"]"), JSCalls.ReadString);
        }
        catch (JSException)
        {
            return null;
        }
    }

    /// <summary>A whole number the command line gives, 0 for none or one that is not.</summary>
    private static int Number(string? given) =>
        int.TryParse(given, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : 0;

    /// <summary>The pack the command line names after <c>--pack</c>, wherever among its arguments; null for none.</summary>
    private static string? PackNamed(IReadOnlyList<string> args) => Named(args, "--pack");

    /// <summary>What the command line gives after <paramref name="option"/>; null where it does not.</summary>
    private static string? Named(IReadOnlyList<string> args, string option)
    {
        for (int at = 0; at < args.Count - 1; at++)
        {
            if (args[at] == option)
            {
                return args[at + 1];
            }
        }

        return null;
    }

    /// <summary>
    /// The address to download add-ons from in place of the settings': the command line's <c>--content</c>,
    /// or in a browser the page's <c>?content=</c>, which Build And Run gives while the add-on server is on;
    /// null for none.
    /// </summary>
    internal static string? ContentNamed(IReadOnlyList<string> args)
    {
        if (Named(args, "--content") is { Length: > 0 } named)
        {
            return named;
        }

        if (!Browser.IsHost)
        {
            return null;
        }

        try
        {
            return JSCalls.Read(JSCalls.Call("#engine", "contentAddress", "[]"), JSCalls.ReadString);
        }
        catch (JSException)
        {
            return null;
        }
    }

    /// <summary>
    /// Where the editor's Profiler is, which Build And Run gives a build that has the Profiler: the
    /// command line's <c>--profiler</c>, or in a browser the page's <c>?profiler=</c>; null for none.
    /// </summary>
    internal static string? ProfilerNamed(IReadOnlyList<string> args)
    {
        if (Named(args, ProfilerLink.Option) is { Length: > 0 } named)
        {
            return named;
        }

        if (!Browser.IsHost)
        {
            return null;
        }

        try
        {
            return JSCalls.Read(JSCalls.Call("#engine", "profilerAddress", "[]"), JSCalls.ReadString);
        }
        catch (JSException)
        {
            return null;
        }
    }

    /// <summary>The folder of the project a game's build names; null where it names none.</summary>
    private static string? ProjectOf(Assembly game) =>
        game.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(attribute => attribute.Key == ProjectKey)?.Value is { Length: > 0 } project
            ? project
            : null;

    private static int Run(Assembly game, IReadOnlyList<Assembly> packageCode, Action<World> register, IReadOnlyList<string> args, bool fromExecutable)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(packageCode);
        ArgumentNullException.ThrowIfNull(register);
        ArgumentNullException.ThrowIfNull(args);

        PlayerStart start = Plan(HomeOf(game, AppContext.BaseDirectory, args), args);
        BuildSettings settings = start.Settings;
        PlayerSettings player = start.Player;
        string title = player.ProductOr(game.GetName().Name ?? "Game");

        WindowSetup? window = IsHeadless(args) ? null : WindowFor(title, player, args);

        // Everything the game's Rust plugins will find, since they are installed last, as a Bevy
        // game's plugins come after Bevy's own.
        using World world = World.Create(SetupFor(window, start));

        // What the game is, as its code asks; and its display as the window opens, applied as it is
        // changed. Its window's close is the game's to answer, as a quit from its code is: its plugins
        // told while the world is there, so what they save is saved.
        world.Application.Start(player, title, inEditor: false, settings.PackedFor ?? string.Empty, headless: window is null, settings.OnlineProject);
        world.Application.Arguments = [.. args];
        if (window is not null)
        {
            world.Display.Start(window.Fullscreen, window.VSync, applies: true);
            world.SetUiGlass(player.GlassShowsInterface);
            world.HoldWindowClose(true);
        }
        else
        {
            // With no display to pace its frames, it would take a whole core to wait for nothing.
            world.Display.Start(FullscreenMode.Windowed, vsync: false, applies: true, HeadlessFrameCap(start.Time));
        }

        // An exception nothing caught written to the log before .NET ends the process, and to its file once the
        // session below is begun.
        SessionLog.CatchUnhandled("game");

        // Its packages, each a folder of its packages folder: a path in one is read from there.
        IReadOnlyList<InstalledPackage> packages = GamePackages.PutInto(world, start.Home, problem => Log.Write(LogSeverity.Warning, Source, problem));

        // Where its files are, before anything asks for one: registering the game's UI preloads its
        // documents. And the build's first scene, by its identity wherever it is now, then by its path.
        SceneAddress? first = settings.FirstScene?.Key;
        if (start.Pack is { } pack)
        {
            // Everything from the pack: its scenes as their images, every identity it holds known, and
            // its shaders drawn from their compiled variants.
            int entries = world.MountPack(pack);
            Log.Write(LogSeverity.Info, Source, $"playing {title} from {pack}: {entries:N0} entries");

            // And every other pack beside it, each group's: what a game loads by an address is
            // found in whichever holds it. Another game's is left alone.
            foreach (string more in start.More)
            {
                try
                {
                    if (world.WhyNotAttached(more) is { } why)
                    {
                        Log.Write(LogSeverity.Warning, Source, $"{why}, so it is beside the game and not mounted");
                        continue;
                    }

                    Log.Write(LogSeverity.Info, Source, $"mounted {Path.GetFileName(more)}: {world.MountPack(more):N0} entries");
                }
                catch (Abyss.Native.AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, Source, $"{Path.GetFileName(more)} is beside the game and could not be mounted: {refused.Message}");
                }
            }
        }
        else
        {
            // Every file's identity and place, read from the folders as the editor reads them, so a scene,
            // image or shader is found wherever it moved. Never written: the identities are the editor's to give.
            string assets = Path.Combine(start.Home, "assets");
            AssetDatabase database = AssetDatabase.Open(assets, mint: false);
            if (database.UsePackages(packages.Select(package => (package.Manifest.Id, Path.Combine(package.Folder, "assets")))))
            {
                database.Refresh(mint: false);
            }

            world.SceneLoader.Database = database;

            // Its models from the imports the editor made, a model never being read from its
            // source; and their prefabs from beside them.
            string cache = CacheOf(game, start.Home);
            world.SceneLoader.Cache = cache;
            world.SceneLoader.Prefabs = new PrefabFolder(database, cache);
            foreach (string problem in ModelImporter.UseCache(world, database, cache))
            {
                Log.Write(LogSeverity.Warning, Source, problem);
            }

            // Each sound clip kept as its import settings say, as the editor plays it, and read from the
            // import the editor made of it where it is imported.
            foreach ((string path, _) in database.Files.Where(file => AudioImport.IsAudio(file.Path)))
            {
                world.UseAudioSettings(path, database.AudioOf(path).Settings);
            }

            // Each image read from its source as its import settings say, whoever asks for it - a
            // sprite a scene names, a frame of a clip, a material file's slot - with its own filter
            // and wrap: pixel art in blocks and clamped, not smoothed into the clear pixels about it.
            foreach ((string path, _) in database.Files.Where(file => TextureImporter.IsImage(file.Path)))
            {
                if (database.SettingsOf(path) is { SaysNothing: false } read)
                {
                    world.UseImageSettings(path, read);
                }
            }

            foreach (string problem in AudioImporter.UseCache(world, database, cache))
            {
                Log.Write(LogSeverity.Warning, Source, problem);
            }

            // Each localized asset, showing the file of the language in use as it changes.
            List<string> unread = [];
            world.UseLocalized(LocalizedAsset.AllIn(database, unread));
            foreach (string problem in unread)
            {
                Log.Write(LogSeverity.Warning, Source, problem);
            }

            // Each image cut into slices, read from its source as it was cut: its sprites draw them.
            foreach (string problem in SpriteSheet.UseAll(world, database))
            {
                Log.Write(LogSeverity.Warning, Source, problem);
            }

            string shaders = Path.Combine(start.Home, "shaders");
            AssetDatabase? shading = Directory.Exists(shaders) ? AssetDatabase.Open(shaders, mint: false) : null;
            if (shading is not null && shading.UsePackages(packages.Select(package => (package.Manifest.Id, Path.Combine(package.Folder, "shaders")))))
            {
                shading.Refresh(mint: false);
            }

            world.UseAssetIndex(database, shading);

            Log.Write(LogSeverity.Info, Source, $"playing {title} from its folders, {start.Home}");
        }

        // Its icon: the executable's own in a built game, which the build wrote into it, and the
        // PNG Player names when it plays from its folders. Set once the window is there.
        bool iconed = player.Icon is null || window is null;

        // Before the scene, which names them: a component a world has not registered is one a scene
        // cannot build.
        register(world);

        // Its mix before anything plays: a sound asked for on a bus the world has not heard of would
        // play on Master.
        UseMix(world, start);

        // And its sorting layers before anything is drawn, and its input actions before anything asks,
        // with what each player bound of them where the player's data is kept.
        UseSorting(world, start);
        UseInput(world, start);
        UseUi(world, start);
        UseTime(world, start);
        UseLayers(world, start);
        UseProjectSettings(world, start);
        UsePreferences(world, start, game, player.Company, title);

        // Its log on disk as well, in the player's data folder, now that there is one, from the process's first line:
        // what a player sends the game's maker when it crashed. Not on a page, which has no files to keep it in.
        BeginSession(world, title, player.Version);

        // Its add-ons on the computer, once the player's folder is known, which those it downloaded
        // are kept in, as the list it has names them: the one it kept from its content address where
        // that is newer than the main pack's, whose reading again there begins.
        UseDownloads(world, start);
        UseAddOns(world, start);

        // Its languages and strings once the player's data is known, which may say the language
        // they chose last: the game starts in it, or in the one its settings pick.
        UseLocalization(world, start);

        // Serving or joining as its command line says, before the game's code runs: how the editor's Play starts its
        // other players, and a dedicated server.
        StartNetwork(world, args);

        // The plugins its packages and the game name, which are what the editor plays too; and then
        // the game started, each plugin's BeforeFirstScene in turn, which the first scene waits for
        // and may choose.
        using var schedule = new Schedule(world);
        schedule.AddPlugins(game, packageCode);

        // The editor's Profiler, where the build has it and Build And Run said where the editor is.
        ProfilerLink? profiler = ProfilerLink.IsSupported ? ProfilerLink.Start(world, schedule, ProfilerNamed(args)) : null;
        Task starting = schedule.Begin(first, inEditor: false, out GameStart begun);
        bool opened = false;
        bool started = false;
        SceneId opening = SceneId.None;

        // Its systems run on Bevy's frames, which the window's loop drives, on the game's time: its
        // fixed systems once for each step of its fixed clock, before the frame's.
        bool stopped = false;
        bool macQuitAsks = false;
        using StopSignals? signals = StopSignals.Listen();
        int exit = world.RunFrameLoop(delta =>
        {
            long frameStarted = System.Diagnostics.Stopwatch.GetTimestamp();

            // Its end asked for by its window's close, by its terminal or its system, or on a Mac by its
            // Quit, which the game answers itself while it holds its quit; the Mac's asked of it once
            // AppKit's delegate is there. A stop from outside is said, as whoever runs a server reads why it ended.
            if (signals?.TakeAsked() == true)
            {
                Log.Write(LogSeverity.Info, Source, "asked to stop by its terminal or its system; asked again, it ends at once");
                world.Application.AskToQuit();
            }

            if (world.WindowStateOf(WindowId.Primary) is { CloseRequested: true })
            {
                world.Application.AskToQuit();
            }

            if (OperatingSystem.IsMacOS() && window is not null)
            {
                macQuitAsks = macQuitAsks || MacQuit.Install();
                MacQuit.Held = world.Application.HoldQuit;
                if (MacQuit.TakeAsked())
                {
                    world.Application.AskToQuit();

                    // A game that came to hold its quit since AppKit asked answers it itself, as one that held
                    // it then does: AppKit stops waiting, and the process goes on.
                    if (!world.Application.Quitting)
                    {
                        MacQuit.Reply(end: false);
                    }
                }
            }

            // Its end asked for, by its code or by what was asked: told to its plugins now, while the
            // world is there, and the loop ended after this frame.
            if (world.Application.Quitting)
            {
                schedule.Stop();
                world.EndGame();
                if (ProfilerLink.IsSupported)
                {
                    profiler?.Dispose();
                }

                stopped = true;

                // A Mac's Quit that AppKit waits on ends the process in AppKit once answered, after this frame
                // and before anything after the loop: the session ended well here.
                if (OperatingSystem.IsMacOS() && MacQuit.Waiting)
                {
                    SessionLog.End();
                    MacQuit.Reply(end: true);
                }

                return true;
            }

            if (!iconed)
            {
                try
                {
                    iconed = fromExecutable
                        ? world.SetWindowIconFromExecutable()
                        : world.SetWindowIcon(Path.Combine(start.Home, "assets", player.Icon!.Path));
                }
                catch (Native.AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, Source, $"the window keeps the platform's icon: {refused.Message}");
                    iconed = true;
                }
            }

            // Whether it has gone to the background or come back, told first: going, this frame is its
            // last before the system may stop it.
            world.FollowBackground();

            // What the game's async code awaited and has come, before its systems run.
            float played = world.Time.DeltaTime;
            world.StepAsync(played);

            if (!opened && starting.IsCompleted)
            {
                opened = true;
                opening = Open(world, begun.FirstScene);
            }

            // Started once its first scene is there, or is not coming.
            if (opened && !started && world.SceneLoader.StateOf(opening) != SceneState.Loading)
            {
                started = true;
                schedule.Started();
            }

            schedule.Run(played);
            world.SceneLoader.Step();
            world.Tick();

            // All of the frame's C# the game's, as nothing of an editor's runs in it.
            if (ProfilerLink.IsSupported)
            {
                profiler?.FrameEnded(System.Diagnostics.Stopwatch.GetElapsedTime(frameStarted).TotalMilliseconds);
            }

            return false;
        }, schedule.RunFixed);

        // On a page the loop has only started, and the game goes on in its frames; see World.LoopOnPage.
        if (!stopped && !world.LoopOnPage)
        {
            schedule.Stop();
            world.EndGame();
            if (ProfilerLink.IsSupported)
            {
                profiler?.Dispose();
            }
        }

        // Ended well, so the next start finds no session gone without ending.
        SessionLog.End();
        return exit;
    }

    /// <summary>Tells the world the game's mix, and says in the log why it is Master alone where its file could not be read.</summary>
    internal static void UseMix(World world, PlayerStart start)
    {
        if (start.MixProblem is { } unread)
        {
            Log.Write(LogSeverity.Warning, Source, $"{AudioMix.PathName} could not be read, so every sound plays on Master: {unread}");
        }

        world.UseAudioMix(start.Mix);
    }

    /// <summary>Tells the world the game's sorting layers, and says in the log why they are Default alone where their file could not be read.</summary>
    internal static void UseSorting(World world, PlayerStart start)
    {
        if (start.SortingProblem is { } unread)
        {
            Log.Write(LogSeverity.Warning, Source, $"{SortingLayers.PathName} could not be read, so every sprite is drawn on Default: {unread}");
        }

        world.UseSortingLayers(start.Sorting);
    }

    /// <summary>Tells the world the game's interface's theme and reference resolution, and says in the log why they are the defaults where their file could not be read.</summary>
    internal static void UseUi(World world, PlayerStart start)
    {
        if (start.UiProblem is { } unread)
        {
            Log.Write(LogSeverity.Warning, Source, $"{UiSettings.PathName} could not be read, so the interface has no theme and is laid out for 1920 by 1080: {unread}");
        }

        try
        {
            world.UseUiSettings(start.Ui);
        }
        catch (Abyss.Native.AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, Source, $"the interface's theme could not be used: {refused.Message}");
        }
    }

    /// <summary>Tells the world the game's clock, and says in the log why it is the default one where its file could not be read.</summary>
    internal static void UseTime(World world, PlayerStart start)
    {
        if (start.TimeProblem is { } unread)
        {
            Log.Write(LogSeverity.Warning, Source, $"{TimeSettings.PathName} could not be read, so the game takes sixty fixed steps a second, at the speed time passes: {unread}");
        }

        world.UseTimeSettings(start.Time);
    }

    /// <summary>Tells the world the game's layers by name, and says in the log why they are Default alone where their file could not be read.</summary>
    internal static void UseLayers(World world, PlayerStart start)
    {
        if (start.LayersProblem is { } unread)
        {
            Log.Write(LogSeverity.Warning, Source, $"{LayerSettings.PathName} could not be read, so the game's layers have no names but Default: {unread}");
        }

        world.UseLayers(start.Layers);
    }

    /// <summary>The online project the game at <paramref name="home"/> is linked to, as its <c>settings/project.json</c> says; null for none, or a stamp that cannot be read.</summary>
    private static Guid? OnlineProjectIn(string home)
    {
        try
        {
            return ProjectStamp.Read(home)?.OnlineProject;
        }
        catch (Exception unread) when (unread is FormatException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Makes each project setting the game and its packages declare what its file says (in the pack, or
    /// beside the game), logging what could not be read, which starts as its defaults.
    /// </summary>
    internal static void UseProjectSettings(World world, PlayerStart start)
    {
        foreach (SettingsType type in world.SettingsTypes())
        {
            string? json = start.Pack is null
                ? File.Exists(type.FileIn(start.Home)) ? File.ReadAllText(type.FileIn(start.Home)) : null
                : world.Packed(type.PathName) is { Kind: PackEntryKind.Settings } packed && packed.Pack.Read(type.PathName) is { } bytes
                    ? Encoding.UTF8.GetString(bytes)
                    : null;
            foreach (string problem in world.UseSettings(type.File, json))
            {
                Log.Write(LogSeverity.Warning, Source, problem);
            }
        }
    }

    /// <summary>
    /// Gives the game its languages and their strings (from the pack, or the string tables beside it) and
    /// starts it in the language its settings pick; logs what could not be read, left unlocalized.
    /// </summary>
    internal static void UseLocalization(World world, PlayerStart start)
    {
        LocalizationSettings settings;
        try
        {
            settings = start.Pack is null
                ? LocalizationSettings.Read(start.Home)
                : world.Packed(LocalizationSettings.PathName) is { Kind: PackEntryKind.Settings } packed && packed.Pack.Read(LocalizationSettings.PathName) is { } bytes
                    ? LocalizationSettings.Parse(Encoding.UTF8.GetString(bytes))
                    : new LocalizationSettings();
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{LocalizationSettings.PathName} could not be read, so the game is not localized: {refused.Message}");
            return;
        }

        if (!settings.Localized)
        {
            return;
        }

        try
        {
            world.Localization.Use(settings);
            if (start.Pack is null)
            {
                world.Localization.UseTables(TablesIn(start.Home));
            }
            else
            {
                // Every language's strings the packs mounted hold, the main pack's and the add-ons'
                // attached; an add-on attached later brings its own.
                world.Localization.Restring();
            }

            world.Localization.Start();
        }
        catch (Exception refused) when (refused is ArgumentException or Abyss.Native.AbyssException or IOException)
        {
            Log.Write(LogSeverity.Warning, Source, $"the game's strings could not be used: {refused.Message}");
        }
    }

    /// <summary>
    /// Gives the game where it downloads add-ons from and keeps them (<c>addons</c> in the player's folder),
    /// logging why it downloads nothing where its settings could not be read.
    /// </summary>
    internal static void UseDownloads(World world, PlayerStart start)
    {
        if (start.Pack is null)
        {
            return;
        }

        if (start.AddOnsProblem is { } unread)
        {
            Log.Write(LogSeverity.Warning, Source, $"{AddOnSettings.PathName} could not be read, so the game downloads no add-on: {unread}");
        }

        world.Downloads.Start(start.AddOns, start.Player.Version, world.Preferences.Folder is { } player ? Path.Combine(player, AddOnList.FolderName) : null, start.ContentAddress);
    }

    /// <summary>
    /// Attaches each add-on the game lists that is on the computer: downloaded, in the player's folder's
    /// <c>addons</c>, or beside the game where a store installs it, by its name or as hosted, with its hash.
    /// One from another build of the game is attached and logged. A pack there it does not list is its
    /// code's to attach.
    /// </summary>
    internal static void UseAddOns(World world, PlayerStart start)
    {
        if (start.Pack is null)
        {
            return;
        }

        List<string> folders = [Path.Combine(Path.GetDirectoryName(start.Pack)!, AddOnList.FolderName)];
        if (world.Preferences.Folder is { } player)
        {
            folders.Insert(0, Path.Combine(player, AddOnList.FolderName));
        }

        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (AddOn addOn in world.AddOns.AddOns)
        {
            listed.Add(addOn.File);
            listed.Add(addOn.HostedFile);
            foreach (string file in folders.SelectMany(folder => new[] { addOn.File, addOn.HostedFile }.Distinct().Select(name => Path.Combine(folder, name))).Where(File.Exists))
            {
                try
                {
                    if (world.WhyNotAttached(file) is { } why)
                    {
                        Log.Write(LogSeverity.Warning, Source, $"{why}, so the add-on {addOn.Name} is not attached from {Path.GetDirectoryName(file)}");
                        continue;
                    }

                    int entries = world.MountPack(file);
                    using (Pack pack = Pack.Open(file))
                    {
                        string build = PackStamp.Of(pack)?.Pack == addOn.Pack ? string.Empty : ", another build's than the game lists";
                        Log.Write(LogSeverity.Info, Source, $"attached the add-on {addOn.Name} from {file}{build}: {entries:N0} entries");
                    }

                    break;
                }
                catch (Abyss.Native.AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, Source, $"the add-on {addOn.Name} in {Path.GetDirectoryName(file)} could not be attached: {refused.Message}");
                }
            }
        }

        foreach (string folder in folders.Where(Directory.Exists))
        {
            foreach (string other in Directory.EnumerateFiles(folder, "*" + Pack.Extension).Where(file => !listed.Contains(Path.GetFileName(file))).Order(StringComparer.OrdinalIgnoreCase))
            {
                Log.Write(LogSeverity.Info, Source, $"{other} is no add-on the game lists, so it is the game's code's to attach");
            }
        }
    }

    /// <summary>Every string table under a game's assets, each with its identity, read as they are: one that cannot be read said in the log, and left out.</summary>
    private static List<(AssetGuid Table, StringTable Strings)> TablesIn(string home)
    {
        string assets = Path.Combine(home, "assets");
        List<(AssetGuid, StringTable)> tables = [];
        if (!Directory.Exists(assets))
        {
            return tables;
        }

        AssetDatabase database = AssetDatabase.Open(assets, mint: false);
        foreach (string file in Directory.EnumerateFiles(assets, "*" + StringTable.Extension, SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string path = Path.GetRelativePath(assets, file).Replace(Path.DirectorySeparatorChar, '/');
            try
            {
                tables.Add((database.IdOf(path), StringTable.Parse(File.ReadAllText(file))));
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                Log.Write(LogSeverity.Warning, Source, $"{path} could not be read, so the game has none of its strings: {refused.Message}");
            }
        }

        return tables;
    }

    /// <summary>Tells the world the game's input actions, and says in the log why they are the default ones where their file could not be read.</summary>
    internal static void UseInput(World world, PlayerStart start)
    {
        if (start.InputProblem is { } unread)
        {
            Log.Write(LogSeverity.Warning, Source, $"{InputActions.PathName} could not be read, so the game has the default input actions: {unread}");
        }

        world.UseInputActions(start.Input);
    }

    /// <summary>
    /// Keeps the player's data where the platform keeps a game's, by its company and name; for a game
    /// played from its folders, in the project's cache, as the editor does, so trying it touches nothing a
    /// built game's player has. Nowhere, logged, where there is none.
    /// </summary>
    internal static void UsePreferences(World world, PlayerStart start, Assembly game, string company, string title)
    {
        try
        {
            if (start.Pack is null)
            {
                world.Preferences.UseFolder(Path.Combine(CacheOf(game, start.Home), Preferences.CacheFolder));
            }
            else
            {
                world.Preferences.UseGame(company, title);
            }
        }
        catch (Abyss.Native.AbyssException nowhere)
        {
            Log.Write(LogSeverity.Warning, Source, $"the player's data has nowhere to be kept, so nothing of it is: {nowhere.Detail}");
        }
    }

    /// <summary>
    /// Begins the game's session in <c>logs</c> of the player's data folder (see <see cref="SessionLog"/>); nothing on a
    /// page, or where the player's data has no folder, and a warning where the session cannot be begun.
    /// </summary>
    internal static void BeginSession(World world, string title, string version)
    {
        if (OperatingSystem.IsBrowser() || world.Preferences.Folder is not { } data)
        {
            return;
        }

        try
        {
            SessionLog.Begin(Path.Combine(data, LogsFolder), "player", $"{title} {version}, AbyssEngine {EngineVersion.Current}");
        }
        catch (Abyss.Native.AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, Source, $"the game's log is not kept on disk: {refused.Message}");
        }
    }

    /// <summary>Starts loading the scene the game opens, or says there is none.</summary>
    private static SceneId Open(World world, SceneAddress? first)
    {
        if (first is null)
        {
            Log.Write(LogSeverity.Warning, Source, $"the build has no scene to open: {BuildSettings.PathName} names none ticked, and no plugin chose one");
            return SceneId.None;
        }

        return world.SceneLoader.Load(first);
    }

    /// <summary>
    /// Plays a game from a built game's executable, which hands over its command line as C strings,
    /// and returns what it exits with; what it throws is said in the log and ends it.
    /// </summary>
    /// <param name="game">The game's assembly, whose plugins it plays.</param>
    /// <param name="register">Registers every component the game declares.</param>
    /// <param name="argc">How many arguments there are, the program's own path first.</param>
    /// <param name="argv">The arguments: that many pointers to null-terminated UTF-8.</param>
    public static int RunNative(Assembly game, Action<World> register, int argc, nint argv) =>
        RunNative(game, [], register, argc, argv);

    /// <summary>Plays a game with packages from a built game's executable; see <see cref="RunNative(Assembly, Action{World}, int, nint)"/>.</summary>
    /// <param name="game">The game's assembly, whose plugins it plays.</param>
    /// <param name="packages">Its packages' assemblies, whose plugins it plays before the game's.</param>
    /// <param name="register">Registers every component the game and its packages declare.</param>
    /// <param name="argc">How many arguments there are, the program's own path first.</param>
    /// <param name="argv">The arguments: that many pointers to null-terminated UTF-8.</param>
    public static int RunNative(Assembly game, IReadOnlyList<Assembly> packages, Action<World> register, int argc, nint argv)
    {
        try
        {
            return Run(game, packages, register, Arguments(argc, argv), fromExecutable: true);
        }
        catch (Exception failed)
        {
            // Nothing above to throw to: the executable's main called in, and an exception leaving
            // here would end the process with nothing said.
            Log.Write(LogSeverity.Error, Source, $"the game stopped: {failed}");
            Console.Error.WriteLine(failed);
            return 1;
        }
    }

    /// <summary>
    /// Every other pack beside <paramref name="pack"/>, by name: in its folder, or for one inside an archive
    /// (an Android APK) in its folder there, each named as <paramref name="pack"/> is.
    /// </summary>
    internal static List<string> PacksBeside(string pack)
    {
        ArgumentException.ThrowIfNullOrEmpty(pack);
        int split = pack.IndexOf(Abyss.Core.Pack.InArchive, StringComparison.Ordinal);
        if (split < 0)
        {
            return [.. Directory.EnumerateFiles(Path.GetDirectoryName(pack)!, "*" + Abyss.Core.Pack.Extension)
                .Select(other => Path.GetFullPath(other))
                .Where(other => !string.Equals(other, Path.GetFullPath(pack), StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)];
        }

        string archive = pack[..split];
        string inside = pack[(split + Abyss.Core.Pack.InArchive.Length)..];
        string folder = inside[..(inside.LastIndexOf('/') + 1)];
        using System.IO.Compression.ZipArchive zip = System.IO.Compression.ZipFile.OpenRead(archive);
        return [.. zip.Entries
            .Select(entry => entry.FullName)
            .Where(name => name.StartsWith(folder, StringComparison.Ordinal)
                && name.IndexOf('/', folder.Length) < 0
                && name.EndsWith(Abyss.Core.Pack.Extension, StringComparison.OrdinalIgnoreCase)
                && name != inside)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(name => archive + Abyss.Core.Pack.InArchive + name)];
    }

    /// <summary>
    /// Where a game plays from, and its build's settings: the pack <c>--pack</c> names, or
    /// <see cref="Pack.Main"/> beside it, with the settings it holds; or, with neither, the folders
    /// beside it, with <c>settings/build.json</c> there.
    /// </summary>
    /// <param name="home">The folder beside the game.</param>
    /// <param name="args">The command line, without the program.</param>
    /// <exception cref="FormatException">The settings are not a build's this engine reads.</exception>
    public static PlayerStart Plan(string home, IReadOnlyList<string> args)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);
        ArgumentNullException.ThrowIfNull(args);

        string beside = Path.Combine(home, Pack.Main);
        string? pack = PackNamed(args) is { } named
            ? Path.GetFullPath(named, home)
            : File.Exists(beside) ? beside : null;

        if (pack is null)
        {
            (AudioMix mix, string? problem) = ReadOr(() => AudioMix.Read(home), () => new AudioMix());
            (SortingLayers layers, string? unsorted) = ReadOr(() => SortingLayers.Read(home), () => new SortingLayers());
            (InputActions input, string? unmapped) = InputIn(home);
            (UiSettings ui, string? unstyled) = UiIn(home);
            (TimeSettings time, string? untimed) = TimeIn(home);
            (LayerSettings layerNames, string? unlayered) = LayersIn(home);
            BuildSettings folder = BuildSettings.Read(home);
            folder.OnlineProject = OnlineProjectIn(home);
            return new PlayerStart(home, null, folder, PlayerSettings.Read(home))
            {
                Ui = ui,
                UiProblem = unstyled,
                Time = time,
                TimeProblem = untimed,
                Layers = layerNames,
                LayersProblem = unlayered,
                Mix = mix,
                MixProblem = problem,
                Sorting = layers,
                SortingProblem = unsorted,
                Input = input,
                InputProblem = unmapped,
            };
        }

        using Pack opened = Pack.Open(pack);
        string? Kept(string name) => opened.Find(name).Kind == PackEntryKind.Settings && opened.Read(name) is { } bytes
            ? Encoding.UTF8.GetString(bytes)
            : null;

        BuildSettings build = Kept(BuildSettings.PathName) is { } scenes ? BuildSettings.Parse(scenes) : new BuildSettings();

        PlayerSettings player = Kept(PlayerSettings.PathName) is { } said ? PlayerSettings.Parse(said) : new PlayerSettings();

        List<string> more = PacksBeside(pack);

        (AudioMix packed, string? unread) = ReadOr(() => Kept(AudioMix.PathName) is { } buses ? AudioMix.Parse(buses) : new AudioMix(), () => new AudioMix());
        (SortingLayers sorting, string? unlisted) = ReadOr(() => Kept(SortingLayers.PathName) is { } listed ? SortingLayers.Parse(listed) : new SortingLayers(), () => new SortingLayers());
        (InputActions actions, string? unbound) = ReadOr(() => Kept(InputActions.PathName) is { } written ? InputActions.Parse(written) : InputActions.Default(), () => InputActions.Default());
        (UiSettings styled, string? unthemed) = ReadOr(() => Kept(UiSettings.PathName) is { } said ? UiSettings.Parse(said) : new UiSettings(), () => new UiSettings());
        (TimeSettings timed, string? unclocked) = ReadOr(() => Kept(TimeSettings.PathName) is { } said ? TimeSettings.Parse(said) : new TimeSettings(), () => new TimeSettings());
        (LayerSettings layered, string? unnamed) = ReadOr(() => Kept(LayerSettings.PathName) is { } said ? LayerSettings.Parse(said) : new LayerSettings(), () => new LayerSettings());
        AddOnSettings downloads = new();
        string? undownloaded = null;
        try
        {
            downloads = Kept(AddOnSettings.PathName) is { } written ? AddOnSettings.Parse(written) : new AddOnSettings();
        }
        catch (FormatException refused)
        {
            undownloaded = refused.Message;
        }

        return new PlayerStart(home, pack, build, player)
        {
            AddOns = downloads,
            AddOnsProblem = undownloaded,
            ContentAddress = ContentNamed(args),
            Ui = styled,
            UiProblem = unthemed,
            Time = timed,
            TimeProblem = unclocked,
            Layers = layered,
            LayersProblem = unnamed,
            More = more,
            Mix = packed,
            MixProblem = unread,
            Sorting = sorting,
            SortingProblem = unlisted,
            Input = actions,
            InputProblem = unbound,
        };
    }

    /// <summary>
    /// The input actions of the game at <paramref name="home"/>: its <c>settings/input.json</c>, the
    /// default ones where it has none, and the default ones and why where it cannot be read.
    /// </summary>
    public static (InputActions Actions, string? Problem) InputIn(string home) => ReadOr(() => InputActions.Read(home), () => InputActions.Default());

    /// <summary>
    /// The interface's settings of the game at <paramref name="home"/>: its <c>settings/ui.json</c>,
    /// the defaults where it has none, and the defaults and why where it cannot be read.
    /// </summary>
    public static (UiSettings Settings, string? Problem) UiIn(string home) => ReadOr(() => UiSettings.Read(home), () => new UiSettings());

    /// <summary>
    /// The Time settings of the game at <paramref name="home"/>: its <c>settings/time.json</c>, the
    /// defaults where it has none, and the defaults and why where it cannot be read.
    /// </summary>
    public static (TimeSettings Settings, string? Problem) TimeIn(string home) => ReadOr(() => TimeSettings.Read(home), () => new TimeSettings());

    /// <summary>
    /// The layers of the game at <paramref name="home"/>: its <c>settings/layers.json</c>, Default
    /// alone where it has none, and Default alone and why where it cannot be read.
    /// </summary>
    public static (LayerSettings Settings, string? Problem) LayersIn(string home) => ReadOr(() => LayerSettings.Read(home), () => new LayerSettings());

    /// <summary>
    /// A game's settings, or <paramref name="fallback"/> and why where they cannot be read: a game plays on
    /// with its defaults - unstyled, its layers unnamed, sixty steps a second - rather than not at all.
    /// </summary>
    private static (T Value, string? Problem) ReadOr<T>(Func<T> read, Func<T> fallback)
    {
        try
        {
            return (read(), null);
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            return (fallback(), refused.Message);
        }
    }

    /// <summary>The arguments a C <c>main</c> was given, as strings, without the program's own path.</summary>
    private static string[] Arguments(int argc, nint argv)
    {
        var arguments = new string[Math.Max(argc - 1, 0)];
        for (int at = 1; at < argc; at++)
        {
            arguments[at - 1] = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(argv, at * IntPtr.Size)) ?? string.Empty;
        }

        return arguments;
    }
}
