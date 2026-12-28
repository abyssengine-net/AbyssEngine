using System.Reflection;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Editor.App;

/// <summary>The game's code: its packages listed, its build loaded, its plugins found, and a build run.</summary>
internal static partial class Program
{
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

    /// <summary>A game's Player as its file says now, and <paramref name="profile"/> makes it; the defaults for no game, or a file that cannot be read.</summary>
    internal static PlayerSettings ReadPlayer(string home, BuildProfile? profile = null)
    {
        if (home.Length == 0)
        {
            return new PlayerSettings();
        }

        try
        {
            return PlayerSettings.Read(home).For(profile);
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

    /// <summary>
    /// Starts a game that was just built, and says so, or why it could not be started: a desktop game
    /// from its folder, a Mac app by the executable inside it, pointed at the editor's server for its
    /// add-ons while Project Settings > Add-ons serves them; a web game's page served by it and opened
    /// in the browser. A build that carries the Profiler is told where the editor's is, which shows it
    /// once it connects.
    /// </summary>
    private static void RunBuilt(AddOnSettingsViewModel addOns, ProfilerViewModel profiler, GameBuilt built, string game)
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

            // Its add-ons from the editor's server while it serves them, at this computer's own
            // address, which adb makes the phone's too: by USB, with no network between them.
            string[] commandLine = addOns.ContentFor(built, device: false) is { } content ? ["--content", content] : [];
            if (commandLine.Length > 0)
            {
                Log.Write(LogSeverity.Info, AndroidRunner.Source, $"the game downloads its add-ons from {commandLine[1]}, which the phone reaches through adb");
            }

            // The Profiler on this computer too, which adb makes the phone's.
            ProfiledGame? onPhone = null;
            if (Profiled(profiler, built, game, "Android device", network: false) is ({ } phoneAddress, { } phoneGame))
            {
                commandLine = [.. commandLine, ProfilerServer.Option, phoneAddress.ToString()];
                onPhone = phoneGame;
            }

            s_android.Run(android.Tools, apk, android.Package, Path.GetFileNameWithoutExtension(apk), commandLine, model =>
            {
                if (onPhone is not null)
                {
                    onPhone.Device = model;
                }
            });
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

            // Its add-ons from the editor's server while it serves them: a device's at this
            // computer's address on the network, as it cannot reach this computer's own.
            bool device = IOSBundle.ForDevice(ios);
            string[] commandLine = addOns.ContentFor(built, device) is { } content ? ["--content", content] : [];
            if (commandLine.Length > 0)
            {
                Log.Write(LogSeverity.Info, IOSRunner.Source, $"the game downloads its add-ons from {commandLine[1]}");
            }

            // The Profiler as the add-ons are: a device's at this computer's address on the network.
            ProfiledGame? onIOS = null;
            if (Profiled(profiler, built, game, device ? "iOS device" : "Simulator", network: device) is ({ } iosAddress, { } iosGame))
            {
                commandLine = [.. commandLine, ProfilerServer.Option, iosAddress.ToString()];
                onIOS = iosGame;
            }

            void Found(string named)
            {
                if (onIOS is not null)
                {
                    onIOS.Device = named;
                }
            }

            if (device)
            {
                s_ios.RunOnDevice(xcode, ios, identifier, Path.GetFileNameWithoutExtension(ios), commandLine, Found);
            }
            else
            {
                s_ios.Run(xcode, ios, identifier, Path.GetFileNameWithoutExtension(ios), commandLine, Found);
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
            // The page told where the Profiler is, which it reaches on this computer.
            if (Profiled(profiler, built, game, "Browser", network: false) is ({ } pageAddress, _))
            {
                executable += $"{(executable.Contains('?', StringComparison.Ordinal) ? '&' : '?')}profiler={Uri.EscapeDataString(pageAddress.ToString())}";
            }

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

        if (Profiled(profiler, built, game, ProfilerServer.ThisComputer, network: false) is ({ } address, _))
        {
            arguments = arguments is null ? $"{ProfilerServer.Option} {address}" : $"{arguments} {ProfilerServer.Option} {address}";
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

    /// <summary>
    /// Where a game just built connects to the editor's Profiler, and the game the Profiler waits
    /// for, where the build carries the Profiler (<see cref="BuildProfile.Profiler"/>): on this
    /// computer, or at its address on the network for a game on another device; null for a build
    /// without it.
    /// </summary>
    private static (Uri Address, ProfiledGame Game)? Profiled(ProfilerViewModel profiler, GameBuilt built, string game, string device, bool network)
    {
        if (built.Modules?.Contains(EngineModules.Profiler) != true)
        {
            return null;
        }

        string name = ReadPlayer(game).ProductOr(Path.GetFileName(Path.TrimEndingDirectorySeparator(game)));
        if (profiler.Server.Expect(name, built.Platform?.Name ?? device, device, network) is not { } expected)
        {
            return null;
        }

        Log.Write(LogSeverity.Info, "build", $"{name} is profiled by the editor's Profiler, at {expected.Address.GetLeftPart(UriPartial.Authority)}");
        return expected;
    }
}
