using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>What went wrong finding a game to open, said so a person can fix it.</summary>
internal sealed class GameProjectException(string message) : Exception(message);

/// <summary>
/// A game the editor was asked to open: a folder with the game's C# project in it and its assets
/// beside it.
/// </summary>
/// <remarks>
/// <para>
/// The editor opens the folder, builds the project's scripts and loads them, so the components they
/// declare can be added to entities and saved in scenes. The folder's <c>.csproj</c> is the project
/// file: it already gives the game's name, its references and, through
/// <c>dotnet/build/Abyss.Native.targets</c>, the Rust crate built into its library, so there is no
/// second file to keep in sync. Assets are in <c>assets</c>, and the game's C# in <c>scripts</c>, its own
/// top-level folder in the Project panel. The build takes every <c>.cs</c> file under the folder, as
/// an SDK project does, except its packages', each built into its own assembly the game references
/// (<c>dotnet/build/Abyss.Packages.targets</c>).
/// </para>
/// <para>
/// The editor builds it with the SDK the game would use anyway, in the editor's own configuration,
/// since a Release editor loading a Debug engine would run at a tenth of its speed for no visible
/// reason.
/// </para>
/// </remarks>
internal sealed class GameProject : IPlayerPublisher
{
    /// <summary>The configuration the editor builds a game in: its own.</summary>
#if DEBUG
    public const string Configuration = "Debug";
#else
    public const string Configuration = "Release";
#endif

    private GameProject(string projectFile)
    {
        ProjectFile = projectFile;
        Folder = Path.GetDirectoryName(projectFile)!;
    }

    /// <summary>The game's C# project file.</summary>
    public string ProjectFile { get; }

    /// <summary>The symbols the build under way compiles the game with, its Build Profile's.</summary>
    private IReadOnlyList<string> _publishing = [];

    /// <summary>The ids of the packages the build under way leaves out, as its Build Profile says.</summary>
    private IReadOnlyList<string> _leftOut = [];

    /// <summary>The engine's modules the build under way found in what the game packs.</summary>
    private IReadOnlyList<string> _modules = [];

    /// <summary>The id of the Build Profile the build under way is of.</summary>
    private string _profile = string.Empty;

    /// <summary>Whether the build under way carries the Profiler, as its Build Profile says.</summary>
    private bool _profiler;

    /// <summary>What the build under way's profile makes of Player that the build reads from its file itself.</summary>
    private IReadOnlyList<string> _player = [];

    /// <inheritdoc/>
    public void Building(BuildProfile profile, IReadOnlyList<string> leftOut, IReadOnlyList<string> modules)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(leftOut);
        ArgumentNullException.ThrowIfNull(modules);
        _publishing = [.. profile.Defines];
        _leftOut = [.. leftOut];
        _modules = [.. modules];
        _profile = profile.Id;
        _profiler = profile.Profiler;
        _player = PlayerArguments(profile);
    }

    /// <summary>
    /// What tells MSBuild whether a build carries the Profiler, <c>-p:AbyssProfiler=true</c>, as its Build Profile says:
    /// its engine module and the C# that links the game to the editor's Profiler (dotnet/build/Abyss.Game.targets).
    /// </summary>
    internal static string ProfilerArgument(bool profiler) => $"-p:AbyssProfiler={(profiler ? "true" : "false")}";

    /// <summary>
    /// What tells MSBuild what a profile makes of Player that the build reads from <c>settings/player.json</c> itself -
    /// Optimize For, <c>-p:AbyssPlayerOptimize=size</c>, and Culture Data, <c>-p:AbyssPlayerCultureData=true</c>
    /// (dotnet/build/Abyss.Game.targets) - each where the profile sets it, as the file's would win otherwise.
    /// </summary>
    internal static IReadOnlyList<string> PlayerArguments(BuildProfile profile)
    {
        PlayerSettings player = new PlayerSettings().With(profile.Player);
        List<string> arguments = [];
        if (profile.Player.Has(PlayerField.Optimize))
        {
            arguments.Add($"-p:AbyssPlayerOptimize={(player.Optimize == BuildOptimization.Size ? "size" : "speed")}");
        }

        if (profile.Player.Has(PlayerField.CultureData))
        {
            arguments.Add($"-p:AbyssPlayerCultureData={(player.CultureData ? "true" : "false")}");
        }

        return arguments;
    }

    /// <summary>
    /// What tells MSBuild the packages a build leaves out, <c>-p:AbyssPackagesLeftOut=acme.store%3Bacme.ads</c>,
    /// escaped as <see cref="DefinesArgument"/> is; given empty too, for a build that leaves none out.
    /// </summary>
    internal static string LeftOutArgument(IReadOnlyList<string> leftOut) => $"-p:AbyssPackagesLeftOut={string.Join("%3B", leftOut)}";

    /// <summary>
    /// What tells MSBuild the engine's modules found in what the game packs, <c>-p:AbyssEngineModulesFound=audio%3Bgamepads</c>,
    /// or <c>none</c>: the build adds those its compiled C# calls (dotnet/build/AbyssEngineModulesOf.cs).
    /// </summary>
    internal static string ModulesArgument(IReadOnlyList<string> modules) => $"-p:AbyssEngineModulesFound={(modules.Count == 0 ? "none" : string.Join("%3B", modules))}";

    /// <summary>
    /// What tells MSBuild the symbols a build compiles with, <c>-p:AbyssDefines=STEAM%3BDEMO</c>: escaped, as a
    /// command line's <c>-p:</c> takes a bare semicolon for the start of another property. Given for a
    /// profile with none too, as it wins over those of the profile picked in the editor, which the game's
    /// project reads from the cache (<see cref="BuildProfiles.Keep"/>).
    /// </summary>
    internal static string DefinesArgument(IReadOnlyList<string> defines) => $"-p:AbyssDefines={string.Join("%3B", defines)}";

    /// <summary>
    /// What tells MSBuild the entitlements a build for the Simulator links into its executable,
    /// <c>-p:AbyssIOSEntitlements=</c> and their path, escaped: a command line's <c>-p:</c> takes a bare
    /// comma or semicolon for the start of another property.
    /// </summary>
    internal static string EntitlementsArgument(string path) =>
        "-p:AbyssIOSEntitlements=" + path.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);

    /// <summary>The folder it is in, which is the game's.</summary>
    public string Folder { get; }

    /// <summary>What the game is called: its project's name.</summary>
    public string Name => Path.GetFileNameWithoutExtension(ProjectFile);

    /// <summary>The name of the folder beside the assets that a game's C# is in.</summary>
    public const string ScriptsFolder = "scripts";

    /// <summary>Where its assets are, which is where the editor resolves every path from.</summary>
    public string Assets => Path.Combine(Folder, "assets");

    /// <summary>Where its scripts are: <see cref="ScriptsFolder"/>, beside the assets.</summary>
    public string Scripts => Path.Combine(Folder, ScriptsFolder);

    /// <summary>
    /// The name of the folder beside the assets that a game's shaders are in, which the engine reads
    /// a shader out of; see <c>abyss_core::shading</c>.
    /// </summary>
    public const string ShadersFolder = "shaders";

    /// <summary>Where its shaders are: <see cref="ShadersFolder"/>, beside the assets.</summary>
    public string Shaders => Path.Combine(Folder, ShadersFolder);

    /// <summary>
    /// The name of the folder beside the assets that a game's Rust is in, a crate the build links
    /// into the game's library with the engine; a package's is in the package's.
    /// </summary>
    public const string RustFolder = PackagePath.Rust;

    /// <summary>
    /// The name of the folder beside the assets that a game's scripts for its page are in, which its
    /// <c>[JSImport]</c> methods call and a web build loads before the game starts.
    /// </summary>
    public const string WebFolder = Abyss.Editor.ViewModels.ProjectViewModel.WebFolder;

    /// <summary>Finds the game at a path: a folder with one C# project in it, or the project file.</summary>
    /// <exception cref="GameProjectException">There is no game there, or more than one.</exception>
    public static GameProject Find(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string full = Path.GetFullPath(path);

        if (File.Exists(full))
        {
            return full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                ? new GameProject(full)
                : throw new GameProjectException($"'{full}' is not a C# project file, which is what a game is opened by.");
        }

        if (!Directory.Exists(full))
        {
            throw new GameProjectException($"There is no game at '{full}': nothing is there.");
        }

        string[] projects = Directory.GetFiles(full, "*.csproj", SearchOption.TopDirectoryOnly);

        return projects.Length switch
        {
            1 => new GameProject(projects[0]),
            0 => throw new GameProjectException($"There is no game in '{full}': a game's folder has its C# project file in it."),
            _ => throw new GameProjectException(
                $"'{full}' has {projects.Length} C# project files in it, so which one is the game has to be said: " +
                $"open the file itself ({string.Join(", ", projects.Select(Path.GetFileName))})."),
        };
    }

    /// <summary>Builds the game, and says where what it built is - or why it did not build.</summary>
    /// <remarks>
    /// <para>
    /// One run of the SDK does both halves: the build, and then the properties the editor needs -
    /// the assembly, and the native library if the game has one - which <c>-getProperty</c>
    /// prints as JSON once the build has run, because <c>-t:Build</c> is given. Without the target
    /// it evaluates the project and builds nothing.
    /// </para>
    /// <para>
    /// <b>Not the variables of whatever started the editor.</b> Inside a test run, or a build, the
    /// process has MSBuild's own variables set, and a second build that inherits them is pointed
    /// at the first one's tools; they are taken out, and nothing else is.
    /// </para>
    /// </remarks>
    public GameBuild Build() => Build(CancellationToken.None);

    /// <summary>
    /// Builds the game as <see cref="Build()"/> does, unless <paramref name="stop"/> is said first,
    /// which ends the build and everything it started: what the splash's close button does as the
    /// editor opens. A build stopped says it failed. <paramref name="rust"/> is called, once and on
    /// another thread, when Cargo has been building the game's Rust for <see cref="RustSaidAfter"/>.
    /// </summary>
    public GameBuild Build(CancellationToken stop, Action? rust = null)
    {
        // As the Build Profile picked says now: its symbols, and the packages it leaves out, which the
        // game's project reads from the cache and an analyzer says the use of. Kept again before each build,
        // as a package installed or its builds changed since change what it leaves out.
        BuildProfiles.KeepPicked(Folder);
        DeleteRustBuilding();
        using var watching = new CancellationTokenSource();
        Task watched = rust is null ? Task.CompletedTask : Task.Run(() => WatchRust(RustBuilding, rust, watching.Token), CancellationToken.None);
        try
        {
            return BuildNow(stop);
        }
        finally
        {
            watching.Cancel();
            watched.Wait(CancellationToken.None);
            DeleteRustBuilding();
        }
    }

    /// <summary>The file the build keeps while Cargo builds the game's Rust (see <c>dotnet/build/Abyss.Native.targets</c>).</summary>
    public string RustBuilding => Path.Combine(Folder, "obj", "abyss-rust-building");

    /// <summary>How long Cargo runs before the build is said to be building the game's Rust: one with nothing to compile ends well within it.</summary>
    internal static readonly TimeSpan RustSaidAfter = TimeSpan.FromSeconds(1.5);

    /// <summary>Calls <paramref name="building"/> once <paramref name="marker"/> has been there for <see cref="RustSaidAfter"/>, unless <paramref name="stop"/> comes first.</summary>
    internal static async Task WatchRust(string marker, Action building, CancellationToken stop)
    {
        Stopwatch? since = null;
        while (!stop.IsCancellationRequested)
        {
            if (!File.Exists(marker))
            {
                since = null;
            }
            else if ((since ??= Stopwatch.StartNew()).Elapsed >= RustSaidAfter)
            {
                building();
                return;
            }

            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), stop).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                return;
            }
        }
    }

    // A build that failed or was stopped while Cargo ran leaves the file behind.
    private void DeleteRustBuilding()
    {
        try
        {
            File.Delete(RustBuilding);
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            // Said only by the splash, which this run's build says again.
        }
    }

    private GameBuild BuildNow(CancellationToken stop)
    {
        var start = new ProcessStartInfo(DotNet())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Folder,
        };

        foreach (string argument in (string[])[
            "build", ProjectFile, "-c", Configuration, "-t:Build", "-nologo", "-nodeReuse:false",
            "-getProperty:TargetPath", "-getProperty:AbyssGamePath", "-getProperty:AbyssForceSerializeAllFields",
            "-getProperty:RootNamespace"])
        {
            start.ArgumentList.Add(argument);
        }

        foreach (string variable in start.Environment.Keys.Where(IsMsBuilds).ToList())
        {
            start.Environment.Remove(variable);
        }

        var clock = Stopwatch.StartNew();
        Ran build = Run(start, stop, NoSdk());
        return GameBuild.Read(build.ExitCode, build.Output, build.Errors, clock.Elapsed) with { Restored = TakeRestored(RestoredReport) };
    }

    /// <summary>The file the build adds a line to for each package it put back or moved (see <c>dotnet/build/Abyss.Packages.targets</c>).</summary>
    public string RestoredReport => Path.Combine(Folder, "obj", "packages-restored.txt");

    /// <summary>
    /// What a build put back and moved of the packages <c>settings/packages.json</c> lists, a line
    /// each, taken from <paramref name="report"/> so each is said once; empty where it did nothing.
    /// </summary>
    internal static IReadOnlyList<string> TakeRestored(string report)
    {
        try
        {
            if (!File.Exists(report))
            {
                return [];
            }

            string[] lines = File.ReadAllLines(report);
            File.Delete(report);
            return [.. lines.Where(line => line.Length > 0)];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // Said in the build's output; the editor's Logs go without it.
            return [];
        }
    }

    /// <summary>Builds the game's executable into a folder, under a name, and says where it is or what went wrong.</summary>
    /// <remarks>
    /// <c>dotnet publish</c> with <c>AbyssPlayer</c>, in Release whatever the editor runs in, since a
    /// built game is one: the game's C# compiled ahead of time and linked with the engine and its Rust
    /// by Cargo, as <c>dotnet/build/Abyss.Game.targets</c> says. Its errors are read as a build's are.
    /// </remarks>
    public PlayerPublished Publish(string folder, string name, string? resources, CancellationToken stop)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);

        string[] carries = resources is null ? [] : [$"-p:AbyssPlayerResources={resources}"];
        return Published(folder, name, carries, Path.Combine(folder, OperatingSystem.IsWindows() ? name + ".exe" : name), stop);
    }

    /// <summary>Builds the game for the web into a folder, under a name, and says where its page is or what went wrong.</summary>
    /// <remarks>
    /// <c>dotnet publish</c> for <c>wasi-wasm</c> with <c>AbyssPlayerWeb</c> as well: the game's C#
    /// compiled to WebAssembly by .NET's experimental NativeAOT for it, and linked with the engine
    /// once for each graphics API a browser draws it through, as <c>dotnet/build/Abyss.Web.targets</c>
    /// says, with the tools Web Build Support installed (<see cref="WebBuildSupport.Folder"/>).
    /// </remarks>
    public PlayerPublished PublishForWeb(string folder, string name, WebPageChoice page, CancellationToken stop)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(page);

        // The page as Player says, a semicolon in a path written as MSBuild reads one in a property.
        string[] web =
        [
            "-r", GamePlatform.Web.Runtime, "-p:AbyssPlayerWeb=true", "-p:MSBuildEnableWorkloadResolver=false", $"-p:AbyssWebTools={WebBuildSupport.Folder}",
            $"-p:AbyssWebPage={page.Page}", $"-p:AbyssWebBackground={page.Background}", $"-p:AbyssWebAccent={page.Accent}",
            $"-p:AbyssWebBadge={(page.Badge ? "true" : "false")}", .. page.Icon is { } icon ? [$"-p:AbyssWebIcon={icon.Replace(";", "%3B", StringComparison.Ordinal)}"] : Array.Empty<string>(),
        ];
        return Published(folder, name, web, GamePlatform.Web.Built(folder, name), stop);
    }

    /// <summary>Builds the game for Android into a folder, under a name, and says where its APK is or what went wrong.</summary>
    /// <remarks>
    /// <c>dotnet publish</c> for <c>android-arm64</c> with <c>AbyssPlayerAndroid</c> as well: the
    /// game's C# compiled by NativeAOT for Android, the engine linked with it by Cargo with the NDK's
    /// tools, for x86-64 too where Player says, and the app made by Gradle, as <c>dotnet/build/Abyss.Android.targets</c> says, with the
    /// tools <see cref="AndroidBuildSupport"/> found; the NDK's tools first on the PATH, where NativeAOT
    /// looks for them. What Gradle says went wrong is said as the build's error.
    /// </remarks>
    public PlayerPublished PublishForAndroid(string folder, string name, AndroidChoice android, Func<string?> notices, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(notices);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(android);

        // Each path as MSBuild reads one in a property, a semicolon written so.
        static string Escaped(string path) => path.Replace(";", "%3B", StringComparison.Ordinal);
        AndroidTools tools = android.Tools;
        string[] options =
        [
            "-r", GamePlatform.Android.Runtime, "-p:AbyssPlayerAndroid=true",
            $"-p:AbyssAndroidSdk={Escaped(tools.Sdk)}", $"-p:AbyssAndroidNdk={Escaped(tools.Ndk)}",
            $"-p:AbyssJavaHome={Escaped(tools.JavaHome)}", $"-p:AbyssGradle={Escaped(tools.Gradle)}",
            $"-p:AbyssAndroidPackage={android.Package}", $"-p:AbyssAndroidVersion={android.Version}",
            $"-p:AbyssAndroidVersionCode={android.VersionCode.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
            $"-p:AbyssAndroidOrientation={android.Orientation}", $"-p:AbyssAndroidFullscreen={(android.Fullscreen ? "true" : "false")}",
            $"-p:AbyssAndroidBundle={(android.AppBundle ? "true" : "false")}", $"-p:AbyssAndroidX64={(android.X64 ? "true" : "false")}",
            .. android.Icons is { } icons ? [$"-p:AbyssAndroidIcons={Escaped(icons)}"] : Array.Empty<string>(),
            .. android.Filled is { } filled ? [$"-p:AbyssAndroidFilled={Escaped(filled)}"] : Array.Empty<string>(),
        ];

        // The release key, which Gradle reads in its environment and nothing writes down; none for
        // this computer's debug key, whatever the editor's own environment says.
        Dictionary<string, string?> signing = new()
        {
            [AndroidSigning.KeystoreVariable] = android.Key?.Keystore,
            [AndroidSigning.KeystorePasswordVariable] = android.Key?.StorePassword,
            [AndroidSigning.KeyAliasVariable] = android.Key?.Alias,
            [AndroidSigning.KeyPasswordVariable] = android.Key?.KeyPassword,
        };
        // Compiled, and the app's project written; then the notices put in its assets; then the app.
        string app = Path.Combine(Folder, "obj", "android");
        PlayerPublished compiled = Published(folder, name, [.. options, "-p:AbyssAndroidGradle=false"], Path.Combine(app, "build.gradle.kts"), stop, tools.NdkBin, GradleWentWrong, signing);
        if (compiled.Executable is null)
        {
            return compiled;
        }

        string notice = Path.Combine(app, "pack", ThirdPartyNotices.FileName);
        if (notices() is { } text)
        {
            File.WriteAllText(notice, text, new System.Text.UTF8Encoding(false));
        }
        else
        {
            File.Delete(notice);
        }

        // The app an earlier build left taken away first, so the one there after is this build's.
        string built = android.Built(folder, name);
        try
        {
            File.Delete(built);
        }
        catch (Exception locked) when (locked is IOException or UnauthorizedAccessException)
        {
            return new PlayerPublished(null, [$"{built} could not be replaced: {locked.Message}"], compiled.Took);
        }

        string[] made = ["-p:RuntimeIdentifier=" + GamePlatform.Android.Runtime, .. options.Skip(2)];
        PlayerPublished finished = Published(folder, name, made, built, stop, tools.NdkBin, GradleWentWrong, signing, ["msbuild", ProjectFile, "-t:AbyssAndroidApp", "-p:Configuration=Release"]);
        // The modules the first step linked the library with, which the app's step only packs.
        return finished with { Took = compiled.Took + finished.Took, Notes = [.. compiled.Notes, .. finished.Notes], Modules = compiled.Modules ?? finished.Modules };
    }

    /// <summary>Builds the game's executable for iOS into a folder, under a name, and says where it is or what went wrong.</summary>
    /// <remarks>
    /// <c>dotnet publish</c> for <c>ios-arm64</c> or <c>iossimulator-arm64</c> with <c>AbyssPlayerIOS</c>
    /// as well: the game's C# compiled by NativeAOT for iOS and linked with the engine by Cargo for
    /// Rust's iOS target, as <c>dotnet/build/Abyss.IOS.targets</c> says, with the Xcode
    /// <see cref="IOSBuildSupport"/> found named in <c>DEVELOPER_DIR</c>, where <c>xcrun</c> looks for
    /// its SDK. Rust's iOS targets are added first where rustup has not got them.
    /// </remarks>
    public PlayerPublished PublishForIOS(string folder, string name, IOSChoice ios, CancellationToken stop)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(ios);

        try
        {
            IOSBuildSupport.AddRustTargets(stop).GetAwaiter().GetResult();
        }
        catch (IOException refused)
        {
            return new PlayerPublished(null, [refused.Message], TimeSpan.Zero);
        }

        // For the Simulator, the entitlements its executable is linked with (Abyss.IOS.targets).
        Dictionary<string, string?> xcode = new() { ["DEVELOPER_DIR"] = ios.Tools.Developer };
        string[] options = ios.Entitlements is { } entitlements
            ? ["-r", ios.Runtime, "-p:AbyssPlayerIOS=true", EntitlementsArgument(entitlements)]
            : ["-r", ios.Runtime, "-p:AbyssPlayerIOS=true"];
        return Published(folder, name, options, Path.Combine(folder, name), stop, environment: xcode);
    }

    /// <summary>
    /// What Gradle said went wrong, from what a build printed - the lines under its
    /// <c>* What went wrong:</c>, to its <c>* Try:</c> - in one; null where it said nothing of it.
    /// </summary>
    internal static string? GradleWentWrong(string said)
    {
        ArgumentNullException.ThrowIfNull(said);

        string[] lines = said.Split('\n', StringSplitOptions.TrimEntries);
        int start = Array.FindIndex(lines, line => line.EndsWith("* What went wrong:", StringComparison.Ordinal));
        if (start < 0)
        {
            return null;
        }

        IEnumerable<string> wrong = lines.Skip(start + 1)
            .TakeWhile(line => !line.StartsWith("* ", StringComparison.Ordinal) && !line.StartsWith("BUILD FAILED", StringComparison.Ordinal))
            .Select(line => line.TrimStart('>', ' '))
            .Where(line => line.Length > 0);
        string joined = string.Join(" ", wrong).Trim();
        return joined.Length > 0 ? $"Gradle could not make the app: {joined}" : null;
    }

    /// <summary>
    /// <c>dotnet publish</c> of the game's player into a folder, with what a platform adds to the
    /// command line, and where what it builds is, or what went wrong, its errors read as a build's are.
    /// </summary>
    /// <param name="tools">A folder put first on the PATH the build runs with, where a platform's tools are; null for none.</param>
    /// <param name="wrong">What a platform's tool said went wrong, read from what the build printed, said before its errors; null for none.</param>
    /// <param name="command">What dotnet is told to do with the project, <c>publish</c> in Release unless a platform's step says.</param>
    private PlayerPublished Published(string folder, string name, IEnumerable<string> options, string built, CancellationToken stop, string? tools = null, Func<string, string?>? wrong = null, IReadOnlyDictionary<string, string?>? environment = null, IReadOnlyList<string>? command = null)
    {
        var start = new ProcessStartInfo(DotNet())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Folder,
        };

        foreach (string argument in (string[])[
            .. command ?? ["publish", ProjectFile, "-c", "Release"], "-nologo", "-nodeReuse:false",
            "-p:AbyssPlayer=true", $"-p:AbyssPlayerOutput={Path.TrimEndingDirectorySeparator(folder)}{Path.DirectorySeparatorChar}",
            $"-p:AbyssPlayerName={name}", $"-p:AbyssBuildProfile={_profile}", DefinesArgument(_publishing), LeftOutArgument(_leftOut), ModulesArgument(_modules), ProfilerArgument(_profiler), .. _player, .. options])
        {
            start.ArgumentList.Add(argument);
        }

        foreach (string variable in start.Environment.Keys.Where(IsMsBuilds).ToList())
        {
            start.Environment.Remove(variable);
        }

        if (tools is not null)
        {
            start.Environment["PATH"] = tools + Path.PathSeparator + (start.Environment.TryGetValue("PATH", out string? path) ? path : null);
        }

        foreach ((string variable, string? value) in environment ?? new Dictionary<string, string?>())
        {
            if (value is null)
            {
                start.Environment.Remove(variable);
            }
            else
            {
                start.Environment[variable] = value;
            }
        }

        var clock = Stopwatch.StartNew();
        Ran publish = Run(start, stop, NoSdk());
        if (publish.Stopped)
        {
            return new PlayerPublished(null, [GameBuilder.Stopped], clock.Elapsed);
        }

        if (publish.ExitCode == 0 && File.Exists(built))
        {
            // What NativeAOT warned of a NuGet package it cannot vouch for, which the build went on past;
            // and the engine's modules the executable was built with, as the build said.
            return new PlayerPublished(built, [], clock.Elapsed)
            {
                Notes = NuGetAssets.Warned(publish.Output + "\n" + publish.Errors, NuGetPackages()),
                Modules = EngineModules.Said(publish.Output),
            };
        }

        IReadOnlyList<string> failed = GameBuild.Read(publish.ExitCode == 0 ? 1 : publish.ExitCode, publish.Output, publish.Errors, clock.Elapsed).Errors;
        if (wrong?.Invoke(publish.Output + "\n" + publish.Errors) is { } said)
        {
            failed = [said, .. failed];
        }

        return new PlayerPublished(null, failed, clock.Elapsed);
    }

    /// <summary>
    /// Signs a Mac app - <c>codesign --force --deep --sign</c>, the executable and the libraries inside
    /// it with it - by <paramref name="identity"/>, a team's certificate, with no timestamp, which
    /// Apple's server would be asked for; or ad hoc, <c>-</c>, as a Mac with Apple Silicon needs
    /// anything it runs to be signed; nothing on any other platform. One to be notarized is signed
    /// under the hardened runtime, <c>--options runtime</c>, with Apple's timestamp, as the notary
    /// service takes no other, and with no entitlements: a game's C# is compiled ahead of time, so
    /// nothing in it asks for memory to write code into, which the hardened runtime refuses. An iOS
    /// app for App Store Connect is signed ad hoc with <paramref name="entitlements"/>, which Xcode
    /// keeps as it signs it again, the frameworks inside it signed first, without them, as Xcode
    /// signs them.
    /// </summary>
    public IReadOnlyList<string> Sign(string app, string? entitlements = null, string? identity = null, bool notarized = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(app);

        if (!OperatingSystem.IsMacOS())
        {
            return [];
        }

        const string Unsigned = "the app was not signed, so a Mac may refuse to open it";
        const string Missing = "codesign could not be started to sign the app: Xcode's command line tools have it, `xcode-select --install`";
        foreach (string framework in Frameworks(app))
        {
            if (Codesign(["--force", "--sign", "-", framework], Unsigned, Missing) is { Count: > 0 } failed)
            {
                return failed;
            }
        }

        return identity is not null && notarized
            ? Codesign(["--force", "--deep", "--options", "runtime", "--timestamp", "--sign", identity, app], Unsigned, Missing)
            : identity is not null
            ? Codesign(["--force", "--deep", "--sign", identity, "--timestamp=none", app], Unsigned, Missing)
            : entitlements is null
            ? Codesign(["--force", "--deep", "--sign", "-", app], Unsigned, Missing)
            : Codesign(["--force", "--sign", "-", "--entitlements", entitlements, app], Unsigned, Missing);
    }

    /// <summary>
    /// Signs an iOS app for a device - <c>codesign --force --sign &lt;identity&gt; --entitlements
    /// &lt;file&gt;</c>, its entitlements written as DER too, as iOS reads them from iOS 15 - with no
    /// timestamp, which a development build needs none of and Apple's server would be asked for; each
    /// framework inside it first, by the same identity with no entitlements, as Xcode signs them.
    /// </summary>
    public IReadOnlyList<string> SignForDevice(string app, string identity, string entitlements)
    {
        ArgumentException.ThrowIfNullOrEmpty(app);
        ArgumentException.ThrowIfNullOrEmpty(identity);
        ArgumentException.ThrowIfNullOrEmpty(entitlements);

        const string Unsigned = "the app could not be signed for the device";
        const string Missing = "codesign could not be started to sign the app: Xcode has it";
        foreach (string framework in Frameworks(app))
        {
            if (Codesign(["--force", "--sign", identity, "--timestamp=none", framework], Unsigned, Missing) is { Count: > 0 } failed)
            {
                return failed;
            }
        }

        return Codesign(["--force", "--sign", identity, "--entitlements", entitlements, "--generate-entitlement-der", "--timestamp=none", app], Unsigned, Missing);
    }

    /// <summary>The frameworks an iOS app carries, in its <c>Frameworks</c>; none for a Mac app, whose are signed with it.</summary>
    private static IEnumerable<string> Frameworks(string app)
    {
        string folder = Path.Combine(app, IOSBundle.FrameworksFolder);
        return Directory.Exists(folder) ? Directory.EnumerateDirectories(folder, "*.framework").Order(StringComparer.Ordinal) : [];
    }

    /// <summary>Runs <c>codesign</c>: nothing where it signed, else <paramref name="unsigned"/> with what it said; <paramref name="missing"/> where it could not be started.</summary>
    private static IReadOnlyList<string> Codesign(string[] arguments, string unsigned, string missing)
    {
        var start = new ProcessStartInfo("codesign")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            Ran signed = Run(start, CancellationToken.None, missing);
            return signed.ExitCode == 0 ? [] : [$"{unsigned}: {signed.Errors.Trim()}"];
        }
        catch (GameProjectException failed)
        {
            return [failed.Message];
        }
    }

    /// <summary>
    /// Compiles an iOS app's asset catalog into it with Xcode's <c>actool</c>, for the Simulator or a
    /// device as it was built, iPhone and iPad, iOS 18 the oldest: its app icon set, from whose one
    /// image it makes every size, and what it adds to <c>Info.plist</c> written to
    /// <paramref name="partial"/>.
    /// </summary>
    public IReadOnlyList<string> CompileIOSAssets(string app, string catalog, string partial, IOSChoice ios)
    {
        ArgumentException.ThrowIfNullOrEmpty(app);
        ArgumentException.ThrowIfNullOrEmpty(catalog);
        ArgumentException.ThrowIfNullOrEmpty(partial);
        ArgumentNullException.ThrowIfNull(ios);

        var start = new ProcessStartInfo("/usr/bin/xcrun")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (string argument in (string[])[
            "actool", catalog, "--compile", app,
            "--platform", ios.Simulator ? "iphonesimulator" : "iphoneos",
            "--minimum-deployment-target", IOSBundle.MinimumSystem,
            "--target-device", "iphone", "--target-device", "ipad",
            "--app-icon", IOSBundle.IconSet,
            "--output-partial-info-plist", partial,
            "--output-format", "human-readable-text", "--errors", "--warnings"])
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DEVELOPER_DIR"] = ios.Tools.Developer;
        return Actool(start);
    }

    /// <summary>
    /// Compiles a Mac app's icon of Apple's newer layers with Xcode's <c>actool</c>, an Xcode's that
    /// has it (<see cref="IOSBuildSupport.IconCompiler()"/>): into <paramref name="output"/>, for a
    /// Mac, the oldest macOS a game runs on the oldest it is for, and what it adds to
    /// <c>Info.plist</c> written to <paramref name="partial"/>; null where this Mac has no Xcode.
    /// </summary>
    public IReadOnlyList<string>? CompileMacIcon(string icon, string output, string partial)
    {
        ArgumentException.ThrowIfNullOrEmpty(icon);
        ArgumentException.ThrowIfNullOrEmpty(output);
        ArgumentException.ThrowIfNullOrEmpty(partial);

        if (IOSBuildSupport.IconCompiler() is not { } developer)
        {
            return null;
        }

        var start = new ProcessStartInfo("/usr/bin/xcrun")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (string argument in (string[])[
            "actool", icon, "--compile", output,
            "--platform", "macosx",
            "--minimum-deployment-target", MacBundle.MinimumSystem,
            "--target-device", "mac",
            "--app-icon", MacBundle.GlassIconName,
            "--output-partial-info-plist", partial,
            "--output-format", "human-readable-text", "--errors", "--warnings"])
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DEVELOPER_DIR"] = developer;
        return Actool(start);
    }

    /// <summary>Runs Xcode's <c>actool</c> as <paramref name="start"/> says, and what went wrong, in its words; empty where nothing did.</summary>
    private static IReadOnlyList<string> Actool(ProcessStartInfo start)
    {
        try
        {
            Ran compiled = Run(start, CancellationToken.None, "actool could not be started: Xcode has it");

            // actool says its errors and warnings on standard output, under "error:" and "warning:".
            string[] said = [.. (compiled.Output + "\n" + compiled.Errors).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(line => line.Contains("error:", StringComparison.Ordinal))];
            return compiled.ExitCode == 0 && said.Length == 0
                ? []
                : [said.Length > 0 ? string.Join("; ", said) : $"actool ended with {compiled.ExitCode}: {compiled.Errors.Trim()}"];
        }
        catch (GameProjectException missing)
        {
            return [missing.Message];
        }
    }

    /// <summary>
    /// Has Xcode export an archive for App Store Connect - <c>xcodebuild -exportArchive</c>, allowed
    /// to ask Apple for what signing needs, so the team's App Store profile is made where there is
    /// none, with the app's App Store Connect API key, or the Apple Account signed in to Xcode where
    /// it has none - writing the <c>.ipa</c>, or sending it, as the options say.
    /// </summary>
    public IReadOnlyList<string> ExportIOS(string archive, string options, string exported, IOSChoice ios, CancellationToken stop)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);
        ArgumentException.ThrowIfNullOrEmpty(options);
        ArgumentException.ThrowIfNullOrEmpty(exported);
        ArgumentNullException.ThrowIfNull(ios);

        var start = new ProcessStartInfo("/usr/bin/xcrun")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (string argument in (string[])["xcodebuild", "-exportArchive", "-archivePath", archive, "-exportPath", exported, "-exportOptionsPlist", options, "-allowProvisioningUpdates", .. ios.ApiKey?.Arguments ?? []])
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DEVELOPER_DIR"] = ios.Tools.Developer;
        try
        {
            Ran done = Run(start, stop, "xcodebuild could not be started: Xcode has it");
            if (done.ExitCode == 0)
            {
                return [];
            }

            // xcodebuild says why on standard error, as "error: ..." lines, its own last.
            string[] said = [.. (done.Errors + "\n" + done.Output).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(line => line.Contains("error:", StringComparison.Ordinal))
                .Select(line => line[(line.IndexOf("error:", StringComparison.Ordinal) + 6)..].Trim())
                .Distinct(StringComparer.Ordinal)];
            return [said.Length > 0 ? $"Xcode could not export the app for App Store Connect: {string.Join(" ", said)}" : $"xcodebuild -exportArchive ended with {done.ExitCode}"];
        }
        catch (GameProjectException missing)
        {
            return [missing.Message];
        }
    }

    /// <summary>
    /// Notarizes a Mac app: zipped with <c>ditto</c>, which keeps its signature as <c>zip</c> does not; sent to Apple's
    /// notary service with <c>xcrun notarytool submit --wait</c>, signed in with <paramref name="key"/>; and, taken,
    /// its ticket stapled to it with <c>xcrun stapler staple</c>, so a Mac opening a copy offline finds it too.
    /// Refused, the service's log says why, issue by issue. The zip is let go of either way.
    /// </summary>
    public IReadOnlyList<string> Notarize(string app, AppStoreConnectKey key, CancellationToken stop)
    {
        ArgumentException.ThrowIfNullOrEmpty(app);
        ArgumentNullException.ThrowIfNull(key);

        if (!OperatingSystem.IsMacOS())
        {
            return ["a Mac app is notarized on a Mac, with Xcode's notarytool"];
        }

        const string Missing = "xcrun could not be started to notarize the app: Xcode, or its command line tools, has it, `xcode-select --install`";
        string sending = Directory.CreateTempSubdirectory("abyss-notary-").FullName;
        try
        {
            string zip = Path.Combine(sending, Path.GetFileNameWithoutExtension(app) + ".zip");
            Ran zipped = Run(Tool("/usr/bin/ditto", ["-c", "-k", "--keepParent", app, zip]), stop, "ditto could not be started to zip the app for Apple's notary service");
            if (zipped.Stopped)
            {
                return [GameBuilder.Stopped];
            }

            if (zipped.ExitCode != 0)
            {
                return [$"the app could not be zipped for Apple's notary service: {zipped.Errors.Trim()}"];
            }

            Ran sent = Run(Tool("/usr/bin/xcrun", ["notarytool", "submit", zip, .. key.NotaryArguments, "--wait", "--output-format", "json"]), stop, Missing);
            if (sent.Stopped)
            {
                return [GameBuilder.Stopped];
            }

            (string? id, string? status, string? message) = MacNotary.Submitted(sent.Output);
            if (status != MacNotary.Accepted)
            {
                string? log = null;
                if (status is not null && id is not null)
                {
                    Ran logged = Run(Tool("/usr/bin/xcrun", ["notarytool", "log", id, .. key.NotaryArguments]), stop, Missing);
                    log = logged.ExitCode == 0 ? logged.Output : null;
                }

                return [MacNotary.Refusal(status, message, sent.Errors, log)];
            }

            Ran stapled = Run(Tool("/usr/bin/xcrun", ["stapler", "staple", app]), stop, Missing);
            return stapled.Stopped ? [GameBuilder.Stopped]
                : stapled.ExitCode == 0 ? []
                : [$"Apple's notary service took the app, submission {id}, but its ticket could not be stapled to it: {(stapled.Output + stapled.Errors).Trim()}"];
        }
        catch (GameProjectException missing)
        {
            return [missing.Message];
        }
        finally
        {
            try
            {
                Directory.Delete(sending, recursive: true);
            }
            catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
            {
                // Left in the temporary folder, which macOS empties itself.
            }
        }
    }

    /// <summary>A tool run with <paramref name="arguments"/>, both its outputs read, no window of its own.</summary>
    private static ProcessStartInfo Tool(string path, IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return start;
    }

    /// <summary>What a tool said, run to its end: its exit code, its two outputs, and whether it was stopped.</summary>
    internal readonly record struct Ran(int ExitCode, string Output, string Errors, bool Stopped);

    /// <summary>
    /// Runs a tool to its end, reading both its outputs; where <paramref name="stop"/> is said first,
    /// ends it and everything it started.
    /// </summary>
    /// <remarks>
    /// Everything, since a game's executable is built by MSBuild's nodes, and under them Cargo and
    /// the compilers, which compile the engine for minutes after it changes: the tool alone ended,
    /// they would go on after the editor has gone, and hold its outputs open, so that reading them
    /// would wait for them too.
    /// </remarks>
    /// <exception cref="GameProjectException">It could not be started: <paramref name="refused"/>, and why.</exception>
    internal static Ran Run(ProcessStartInfo start, CancellationToken stop, string refused)
    {
        ArgumentNullException.ThrowIfNull(start);

        Process? started;
        try
        {
            started = Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception missing)
        {
            throw new GameProjectException($"{refused} ({missing.Message})");
        }

        using Process process = started ?? throw new GameProjectException(refused);
        using CancellationTokenRegistration stopping = stop.Register(() =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception gone) when (gone is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // It ended on its own first.
            }
        });

        // Both at once, so neither pipe fills while the other is being waited on.
        Task<string> errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return new Ran(process.ExitCode, output, errors.Result, stop.IsCancellationRequested);
    }

    /// <summary>
    /// What the executable <see cref="Publish"/> built carries of other people's code: the .NET runtime,
    /// every crate Cargo linked into its player, as <c>cargo metadata</c> of the player's crate says,
    /// the NuGet packages its C# uses, what its packages' native libraries beside it are built from,
    /// and the font the engine draws a game's interface in.
    /// </summary>
    /// <exception cref="InvalidOperationException">Cargo could not say, saying why.</exception>
    public IReadOnlyList<ThirdPartyNotice> Notices() => Notices("player", GamePlatform.Host);

    /// <summary>What the app <see cref="PublishForAndroid"/> compiled carries: as an executable does, for Android.</summary>
    /// <exception cref="InvalidOperationException">Cargo could not say, saying why.</exception>
    public IReadOnlyList<ThirdPartyNotice> AndroidNotices() => Notices("player-android", GamePlatform.Android);

    /// <summary>What the executable <see cref="PublishForIOS"/> built carries: as an executable does, from the same crate, for iOS.</summary>
    /// <exception cref="InvalidOperationException">Cargo could not say, saying why.</exception>
    public IReadOnlyList<ThirdPartyNotice> IOSNotices() => Notices("player", GamePlatform.IOS);

    /// <summary>
    /// What the page <see cref="PublishForWeb"/> built carries in its modules: as an executable does,
    /// from the crate of the web's build, for WebAssembly; the .NET runtime as NativeAOT-LLVM compiles
    /// it; and what the WASI SDK links in beside the game's C#, WASI's C library and LLVM's C++ ones.
    /// </summary>
    /// <exception cref="InvalidOperationException">Cargo could not say, saying why.</exception>
    public IReadOnlyList<ThirdPartyNotice> WebNotices() => Notices("player-web", GamePlatform.Web);

    /// <summary>What a player built for <paramref name="platform"/> carries, from its crate in the game's <c>obj</c> folder.</summary>
    private IReadOnlyList<ThirdPartyNotice> Notices(string crate, GamePlatform platform)
    {
        string manifest = Path.Combine(Folder, "obj", crate, "Cargo.toml");
        if (!File.Exists(manifest))
        {
            throw new InvalidOperationException($"the player's crate is not at {manifest}");
        }

        var start = new ProcessStartInfo(Cargo())
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Folder,
        };

        foreach (string argument in (string[])["metadata", "--format-version", "1", "--manifest-path", manifest, "--all-features", "--filter-platform", platform.Target, "--offline"])
        {
            start.ArgumentList.Add(argument);
        }

        using Process cargo = Start(start);
        Task<string> errors = cargo.StandardError.ReadToEndAsync();
        string json = cargo.StandardOutput.ReadToEnd();
        cargo.WaitForExit();
        if (cargo.ExitCode != 0)
        {
            throw new InvalidOperationException($"cargo metadata failed: {errors.Result.Trim()}");
        }

        List<ThirdPartyNotice> notices = [.. ThirdPartyNotices.FromCargo(json, RustCfg.Of(platform.Target, Rustc(), Folder)), .. ThirdPartyNotices.FromNuGet(NuGetPackages()), .. ThirdPartyNotices.FromPackages([.. GamePackages.In(Folder).Where(package => !_leftOut.Contains(package.Manifest.Id))], platform.Runtime)];
        string dotnet = Path.GetDirectoryName(DotNet()) is { Length: > 0 } installed ? installed : Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        string packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } set
            ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        if ((platform.InBrowser ? ThirdPartyNotices.DotNetForWeb(dotnet, packages) : ThirdPartyNotices.DotNet(dotnet, packages, Environment.Version)) is { } runtime)
        {
            notices.Insert(0, runtime);
        }

        if (platform.InBrowser)
        {
            notices.AddRange(ThirdPartyNotices.FromWasiSdk());
        }

        notices.Add(ThirdPartyNotices.Roboto);
        notices.Add(ThirdPartyNotices.Cldr);

        return notices;
    }

    /// <summary>
    /// The NuGet packages the game's last restore put into it, its packages' and its own, as its
    /// <c>obj/project.assets.json</c> says; none where it has none or it cannot be read.
    /// </summary>
    internal IReadOnlyList<NuGetPackage> NuGetPackages()
    {
        string assets = Path.Combine(Folder, "obj", NuGetAssets.FileName);
        try
        {
            return File.Exists(assets) ? NuGetAssets.Read(File.ReadAllText(assets)) : [];
        }
        catch (Exception unread) when (unread is FormatException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Cargo, as the build finds it: in Cargo's home, where rustup puts it, or on the path.</summary>
    private static string Cargo()
    {
        string home = Environment.GetEnvironmentVariable("CARGO_HOME") is { Length: > 0 } set
            ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo");
        string cargo = Path.Combine(home, "bin", OperatingSystem.IsWindows() ? "cargo.exe" : "cargo");
        return File.Exists(cargo) ? cargo : "cargo";
    }

    /// <summary>rustc, beside the cargo the build finds, or on the path.</summary>
    private static string Rustc() =>
        Path.Combine(Path.GetDirectoryName(Cargo()) ?? string.Empty, OperatingSystem.IsWindows() ? "rustc.exe" : "rustc");

    /// <exception cref="InvalidOperationException">It could not be started, saying why.</exception>
    private static Process Start(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start) ?? throw new InvalidOperationException($"{start.FileName} could not be started");
        }
        catch (System.ComponentModel.Win32Exception missing)
        {
            throw new InvalidOperationException($"{start.FileName} could not be started: {missing.Message}", missing);
        }
    }

    private static bool IsMsBuilds(string variable) =>
        variable.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)
        || variable.Equals("DOTNET_HOST_PATH", StringComparison.OrdinalIgnoreCase);

    /// <summary>The SDK's <c>dotnet</c>, as <see cref="DotNetSdk"/> finds it.</summary>
    private static string DotNet() => DotNetSdk.Find();

    // What a build says where no SDK could be started: which one it needs, and where it is got.
    private string NoSdk() =>
        $"The .NET SDK could not be started to build '{Name}': install .NET {Environment.Version.Major}'s SDK, from the Hub or https://dotnet.microsoft.com/download, then build again.";
}

/// <summary>What building a game made, or why it made nothing.</summary>
/// <param name="Assembly">The game's assembly, when it built.</param>
/// <param name="Library">Its native library, when it built and has one.</param>
/// <param name="Errors">What the build said went wrong: empty when it built.</param>
/// <param name="Took">How long it took.</param>
internal sealed record GameBuild(string? Assembly, string? Library, IReadOnlyList<string> Errors, TimeSpan Took)
{
    /// <summary>Whether it built, which is what the rest of the editor asks.</summary>
    public bool Built => Errors.Count == 0 && Assembly is not null;

    /// <summary>Each package the build put back or moved as <c>settings/packages.json</c> lists it, a line each: "put back abyss.physics3d 0.9.0 from the registry, ...".</summary>
    public IReadOnlyList<string> Restored { get; init; } = [];

    /// <summary>How the game's scenes are written, as its project file says.</summary>
    /// <remarks>
    /// <c>&lt;AbyssForceSerializeAllFields&gt;true&lt;/AbyssForceSerializeAllFields&gt;</c> in the
    /// project file, read with the rest of what the build printed: the project file is where a
    /// team's settings already are - which Rust crate is built into the game's library, what it
    /// references - so a setting every scene is saved by is shared the same way. See
    /// <see cref="SceneWriting.ForceSerializeAllFields"/>.
    /// </remarks>
    public SceneWriting Writing { get; init; } = SceneWriting.Default;

    /// <summary>The namespace the game's code is in, as its project says, which a new script is written in.</summary>
    /// <remarks>
    /// The project's <c>RootNamespace</c>, which the .NET SDK makes the project's name, its spaces
    /// made underscores, where the project does not say (<c>Microsoft.NET.Sdk.props:42</c> in SDK
    /// 10.0.400). Null where the build said none, as a failed one says nothing.
    /// </remarks>
    public string? RootNamespace { get; init; }

    /// <summary>Reads what one run of <c>dotnet build</c> printed.</summary>
    /// <remarks>
    /// On success the output is the JSON <c>-getProperty</c> prints, and on failure it is not:
    /// the errors are on the error stream, in the form every .NET tool writes them -
    /// <c>file(line,col): error CODE: text [project]</c> - and those lines are what is kept.
    /// A failure with none of those is still a failure, said with whatever it did print.
    /// </remarks>
    public static GameBuild Read(int exitCode, string output, string errors, TimeSpan took)
    {
        IEnumerable<string> said = (errors + "\n" + output)
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (exitCode != 0)
        {
            List<string> failed = [.. said.Where(line => line.Contains(": error ", StringComparison.Ordinal)).Distinct()];
            if (failed.Count == 0)
            {
                failed.Add($"the build stopped with exit code {exitCode}: {string.Join(" ", said).Trim()}");
            }

            return new GameBuild(null, null, failed, took);
        }

        try
        {
            using JsonDocument json = JsonDocument.Parse(output);
            JsonElement properties = json.RootElement.GetProperty("Properties");

            return new GameBuild(
                Found(properties, "TargetPath"),
                Found(properties, "AbyssGamePath"),
                [],
                took)
            {
                Writing = new SceneWriting
                {
                    ForceSerializeAllFields = string.Equals(
                        Found(properties, "AbyssForceSerializeAllFields"),
                        "true",
                        StringComparison.OrdinalIgnoreCase),
                },
                RootNamespace = Found(properties, "RootNamespace"),
            };
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return new GameBuild(null, null, [$"the build said nothing the editor could read: {output.Trim()}"], took);
        }
    }

    private static string? Found(JsonElement properties, string name) =>
        properties.TryGetProperty(name, out JsonElement value) && value.GetString() is { Length: > 0 } path
            ? path
            : null;
}

/// <summary>
/// A game's assembly loaded into the editor, with what it declares registered in a world.
/// </summary>
/// <remarks>
/// <para>
/// It has its own load context that shares the editor's assemblies. The game references the engine's
/// assemblies, which must be the editor's own: a <c>World</c> from the game's copy of <c>Abyss.Core</c>
/// would be a different type, and registrations through one would be invisible through the other. So
/// anything the editor started with comes from the editor, and only the rest (the game, its packages'
/// assemblies, what only the game uses) is read from the game's build through its dependency file.
/// Its packages are those its own code lists (<see cref="PackagesOf"/>), each after its dependencies.
/// </para>
/// <para>
/// Assemblies are read from memory, not from the files, so the editor never holds the game's build
/// open: rebuilding with the editor running is the ordinary case, and an open file would fail it. The
/// context is collectible, so once a rebuilt game replaces it and nothing holds its types, the old one
/// unloads instead of living as long as the editor (<see cref="GameScripts"/>).
/// </para>
/// </remarks>
internal sealed class GameAssembly : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    /// <summary>The game's name and the folder its build is in, where its packages' native libraries are copied.</summary>
    private readonly string _name;
    private readonly string _folder;

    /// <summary>The native libraries this build has loaded, each the copy it first loaded.</summary>
    private readonly NativeHandles _natives = new();

    /// <summary>
    /// Every game's context until it is unloaded. The runtime holds a collectible context only weakly,
    /// and its finalizer starts the unload: let go of, a context would refuse every assembly its game
    /// asks for afterwards, such as a package's on its first use as the game plays.
    /// </summary>
    private static readonly ConcurrentDictionary<GameAssembly, byte> Live = new();

    private GameAssembly(string path)
        : base($"game:{Path.GetFileNameWithoutExtension(path)}", isCollectible: true)
    {
        _resolver = new AssemblyDependencyResolver(path);
        _name = Path.GetFileNameWithoutExtension(path);
        _folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Live[this] = 0;
        Unloading += unloading => Live.TryRemove(this, out _);
    }

    /// <summary>Everything the editor was started with, by name, which a game shares rather than brings.</summary>
    private static readonly HashSet<string> Editors = [.. (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(Path.GetFileNameWithoutExtension)
        .OfType<string>()];

    /// <summary>Loads a game's assembly.</summary>
    public static Assembly Read(string path)
    {
        var context = new GameAssembly(path);

        using var code = new MemoryStream(File.ReadAllBytes(path));
        string symbols = Path.ChangeExtension(path, ".pdb");
        using MemoryStream? pdb = File.Exists(symbols) ? new MemoryStream(File.ReadAllBytes(symbols)) : null;

        return context.LoadFromStream(code, pdb);
    }

    /// <inheritdoc/>
    protected override Assembly? Load(AssemblyName name)
    {
        // Null is "ask the editor's context", which is how the engine's types stay one set of types.
        if (name.Name is null || Editors.Contains(name.Name))
        {
            return null;
        }

        // From memory too, as the game is: a package's assembly is rebuilt beside the game's.
        return _resolver.ResolveAssemblyToPath(name) is { } path ? FromMemory(path) : null;
    }

    /// <summary>
    /// A native library the game's C# calls by name: a package's, which the game's build puts
    /// beside it from the package's native folder, or a NuGet package's the game's dependencies
    /// list. Loaded from a copy of the editor's own, as the game's own library is (see
    /// <see cref="GameLibrary"/>), so the game is rebuilt over it with the editor open; any other
    /// found as the system finds it. Never the engine's own, of which the editor has the one.
    /// </summary>
    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        if (string.Equals(Path.GetFileNameWithoutExtension(unmanagedDllName), Abyss.Native.AbyssFfi.Library, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        // Asked again for each of the library's functions as each is first called, which may be long
        // after a rebuild wrote another library where this one was: given the copy it loaded first,
        // never that one, whose state is not this one's.
        string? library = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName) ?? NativeLibraryFile.Beside(_folder, unmanagedDllName);
        return library is null
            ? 0
            : _natives.Of(library, () => LoadUnmanagedDllFromPath(GameLibrary.Stage(Path.Combine(_name + ".native", Path.GetFileName(library)), library)));
    }

    /// <summary>An assembly and its symbols, read whole into memory and loaded from there, so no file of it is held open.</summary>
    private Assembly FromMemory(string path)
    {
        using var code = new MemoryStream(File.ReadAllBytes(path));
        string symbols = Path.ChangeExtension(path, ".pdb");
        using MemoryStream? pdb = File.Exists(symbols) ? new MemoryStream(File.ReadAllBytes(symbols)) : null;
        return LoadFromStream(code, pdb);
    }

    /// <summary>
    /// A game's packages' assemblies, each after the packages it needs, as the game's own code lists
    /// them (the <c>AbyssGame</c> the generator writes): loaded into the game's context as they are
    /// named, from beside the game's build. None for a game with no packages, or one built without
    /// the engine's generator; and what cannot be loaded is said.
    /// </summary>
    public static IReadOnlyList<Assembly> PackagesOf(Assembly game, ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(notes);

        try
        {
            return game.GetType("AbyssGame")?.GetField("PackageAssemblies", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as Assembly[] ?? [];
        }
        catch (Exception error) when (error is TargetInvocationException or TypeInitializationException or FileNotFoundException or FileLoadException or BadImageFormatException)
        {
            notes.Add($"The game's packages could not be loaded: {(error.InnerException ?? error).Message}");
            return [];
        }
    }

    /// <summary>
    /// Registers what a game and its packages declare (<see cref="Register"/>): each package's, after
    /// the packages it needs, then the game's.
    /// </summary>
    /// <returns>Every component registered, by name, the packages' first.</returns>
    public static IReadOnlyList<(string Name, ComponentId Id)> RegisterAll(Assembly game, IReadOnlyList<Assembly> packages, World world, ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(packages);

        return [.. packages.SelectMany(package => Register(package, world, notes)), .. Register(game, world, notes)];
    }

    /// <summary>
    /// What declares each component of a game and its packages, by the name the engine knows it by, as
    /// <see cref="Register"/> names it: its type's full name and the page its
    /// <see cref="AbyssComponentAttribute.Page"/> names. Text alone, which keeps nothing of the assemblies loaded.
    /// </summary>
    public static IReadOnlyDictionary<string, (string Type, string? Page)> Documented(Assembly? game, IReadOnlyList<Assembly> packages)
    {
        ArgumentNullException.ThrowIfNull(packages);

        var documented = new Dictionary<string, (string Type, string? Page)>(StringComparer.Ordinal);
        foreach (Assembly assembly in game is null ? packages : [.. packages, game])
        {
            foreach (Type type in Components(assembly))
            {
                (string? name, string? page) = Declared(type);
                string full = (type.FullName ?? type.Name).Replace('+', '.');
                documented[name ?? full] = (full, page);
            }
        }

        return documented;
    }

    /// <summary>The name and the page a component's or a list's attribute says, each null where it says none.</summary>
    private static (string? Name, string? Page) Declared(Type type) =>
        type.GetCustomAttribute<AbyssListAttribute>() is { } list
            ? (list.Name, list.Page)
            : (type.GetCustomAttribute<AbyssComponentAttribute>()?.Name, type.GetCustomAttribute<AbyssComponentAttribute>()?.Page);

    /// <summary>The components an assembly declares: every struct marked <c>[AbyssComponent]</c>, and every list's item, marked <c>[AbyssList]</c>.</summary>
    public static IEnumerable<Type> Components(Assembly assembly)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partly)
        {
            types = partly.Types;
        }

        return types
            .OfType<Type>()
            .Where(type => type.IsValueType && (type.IsDefined(typeof(AbyssComponentAttribute), inherit: false) || type.IsDefined(typeof(AbyssListAttribute), inherit: false)))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    /// <summary>The animation events an assembly declares: every struct marked <c>[AnimationEvent]</c>.</summary>
    public static IEnumerable<Type> AnimationEvents(Assembly assembly)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partly)
        {
            types = partly.Types;
        }

        return types
            .OfType<Type>()
            .Where(type => type.IsValueType && type.IsDefined(typeof(AnimationEventAttribute), inherit: false))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    /// <summary>The kinds of data asset an assembly declares: every struct marked <c>[DataAsset]</c>.</summary>
    public static IEnumerable<Type> DataAssets(Assembly assembly)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partly)
        {
            types = partly.Types;
        }

        return types
            .OfType<Type>()
            .Where(type => type.IsValueType && type.IsDefined(typeof(DataAssetAttribute), inherit: false))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    /// <summary>The editor windows' states an assembly declares: every struct marked <c>[WindowState]</c>.</summary>
    public static IEnumerable<Type> WindowStates(Assembly assembly)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partly)
        {
            types = partly.Types;
        }

        return types
            .OfType<Type>()
            .Where(type => type.IsValueType && type.IsDefined(typeof(WindowStateAttribute), inherit: false))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    /// <summary>The importers' settings an assembly declares: every struct marked <c>[ImportSettings]</c>.</summary>
    public static IEnumerable<Type> ImportSettings(Assembly assembly)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partly)
        {
            types = partly.Types;
        }

        return types
            .OfType<Type>()
            .Where(type => type.IsValueType && type.IsDefined(typeof(ImportSettingsAttribute), inherit: false))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    /// <summary>The project's settings an assembly declares: every struct and class marked <c>[ProjectSettings]</c>.</summary>
    public static IEnumerable<Type> ProjectSettings(Assembly assembly)
    {
        Type?[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException partly)
        {
            types = partly.Types;
        }

        return types
            .OfType<Type>()
            .Where(type => type.IsDefined(typeof(ProjectSettingsAttribute), inherit: false))
            .OrderBy(type => type.FullName, StringComparer.Ordinal);
    }

    /// <summary>
    /// Registers every component an assembly declares, the way the game itself would, and says what
    /// could not be; every animation event, which a clip's timeline offers and nothing carries; the
    /// project's settings it declares, a page of Project Settings each; its editor windows' states;
    /// its importers' settings; and its UI documents' classes, so a document shown as the game plays is heard by its class.
    /// </summary>
    /// <remarks>
    /// Through the <c>Register</c> the generator writes for each of them, which hands over the
    /// field table and the hints - so a game's component is described and shown in the editor
    /// exactly as it is in the game, sliders and tooltips included.
    /// </remarks>
    /// <returns>The names registered, in order, with the components they are in this world.</returns>
    public static IReadOnlyList<(string Name, ComponentId Id)> Register(Assembly assembly, World world, ICollection<string> notes)
    {
        List<(string Name, ComponentId Id)> registered = [];

        foreach (Type type in Components(assembly))
        {
            string name = Declared(type).Name ?? (type.FullName ?? type.Name).Replace('+', '.');
            MethodInfo? register = type.GetMethod(
                "Register",
                BindingFlags.Public | BindingFlags.Static,
                [typeof(World), typeof(string)]);

            if (register is null)
            {
                notes.Add($"'{name}' has no generated Register, so it was built without the engine's source generator.");
                continue;
            }

            try
            {
                // What the generator writes returns the registration, a ComponentType or a ListType of
                // the game's own type, which this code cannot name; its id is the same property on all
                // of them.
                object? made = register.Invoke(null, [world, null]);
                if (made?.GetType().GetProperty(nameof(ComponentType<int>.Id))?.GetValue(made) is ComponentId id)
                {
                    // By the name it was registered by, which its generator chose: a game's in full.
                    registered.Add((world.NameOf(id) ?? name, id));
                }
            }
            catch (TargetInvocationException failed)
            {
                notes.Add($"'{name}' could not be registered: {failed.InnerException?.Message ?? failed.Message}");
            }
        }

        // Its events, by the Register the generator writes for each as well; none is a component an
        // entity carries, so none is among what is returned.
        foreach (Type type in AnimationEvents(assembly))
        {
            string name = type.GetCustomAttribute<AnimationEventAttribute>()?.Name ?? type.Name;
            MethodInfo? register = type.GetMethod(
                "Register",
                BindingFlags.Public | BindingFlags.Static,
                [typeof(World), typeof(string)]);

            if (register is null)
            {
                notes.Add($"'{name}' has no generated Register, so it was built without the engine's source generator.");
                continue;
            }

            try
            {
                register.Invoke(null, [world, null]);
            }
            catch (TargetInvocationException failed)
            {
                notes.Add($"'{name}' could not be registered: {failed.InnerException?.Message ?? failed.Message}");
            }
        }

        // Its project's settings, by the Register the generator writes for each: a resource from now
        // on, and a page of Project Settings, which the next capture tells the editor of.
        foreach (Type type in ProjectSettings(assembly))
        {
            string name = type.GetCustomAttribute<ProjectSettingsAttribute>()?.Title ?? type.Name;
            MethodInfo? register = type.GetMethod(
                "Register",
                BindingFlags.Public | BindingFlags.Static,
                [typeof(World), typeof(string)]);

            if (register is null)
            {
                notes.Add($"'{name}' has no generated Register, so it was built without the engine's source generator.");
                continue;
            }

            try
            {
                register.Invoke(null, [world, null]);
            }
            catch (TargetInvocationException failed)
            {
                notes.Add($"The settings '{name}' could not be registered: {failed.InnerException?.Message ?? failed.Message}");
            }
        }

        // Its kinds of data asset, by the Register the generator writes for each: what Create
        // offers, and a data asset's inspector shows; none is a component an entity carries.
        foreach (Type type in DataAssets(assembly))
        {
            string name = type.GetCustomAttribute<DataAssetAttribute>()?.Title ?? type.Name;
            MethodInfo? register = type.GetMethod(
                "Register",
                BindingFlags.Public | BindingFlags.Static,
                [typeof(World), typeof(string)]);

            if (register is null)
            {
                notes.Add($"'{name}' has no generated Register, so it was built without the engine's source generator.");
                continue;
            }

            try
            {
                register.Invoke(null, [world, null]);
            }
            catch (TargetInvocationException failed)
            {
                notes.Add($"The kind of data asset '{name}' could not be registered: {failed.InnerException?.Message ?? failed.Message}");
            }
        }

        // Its editor windows' states, by the Register the generator writes for each, before its
        // editor-only plugins are built, which name them; none is a component an entity carries.
        foreach (Type type in WindowStates(assembly))
        {
            MethodInfo? register = type.GetMethod(
                "Register",
                BindingFlags.Public | BindingFlags.Static,
                [typeof(World), typeof(string)]);

            if (register is null)
            {
                notes.Add($"'{type.Name}' has no generated Register, so it was built without the engine's source generator.");
                continue;
            }

            try
            {
                register.Invoke(null, [world, null]);
            }
            catch (TargetInvocationException failed)
            {
                notes.Add($"The window's state '{type.Name}' could not be registered: {failed.InnerException?.Message ?? failed.Message}");
            }
        }

        // Its importers' settings, by the Register the generator writes for each, before its
        // editor-only plugins are built, which register its importers; none is a component an
        // entity carries.
        foreach (Type type in ImportSettings(assembly))
        {
            MethodInfo? register = type.GetMethod(
                "Register",
                BindingFlags.Public | BindingFlags.Static,
                [typeof(World), typeof(string)]);

            if (register is null)
            {
                notes.Add($"'{type.Name}' has no generated Register, so it was built without the engine's source generator.");
                continue;
            }

            try
            {
                register.Invoke(null, [world, null]);
            }
            catch (TargetInvocationException failed)
            {
                notes.Add($"The importer's settings '{type.Name}' could not be registered: {failed.InnerException?.Message ?? failed.Message}");
            }
        }

        RegisterUi(assembly, world, notes);
        return registered;
    }

    /// <summary>
    /// A type's twin in <paramref name="now"/>, the same build loaded again: the type of its full name,
    /// and a generic made of twins where it is made of <paramref name="old"/>'s types; the type
    /// itself where it is neither; null where <paramref name="now"/> has none. What
    /// <see cref="World.AdoptTypes"/> asks.
    /// </summary>
    public static Type? TwinOf(Type type, Assembly old, Assembly now)
    {
        ArgumentNullException.ThrowIfNull(type);

        if (!type.IsGenericType)
        {
            return type.Assembly == old ? now.GetType(type.FullName!) : type;
        }

        Type definition = type.GetGenericTypeDefinition();
        Type? twin = definition.Assembly == old ? now.GetType(definition.FullName!) : definition;
        Type?[] arguments = [.. type.GetGenericArguments().Select(argument => TwinOf(argument, old, now))];
        return twin is null || arguments.Any(argument => argument is null) ? null : twin.MakeGenericType(arguments!);
    }

    /// <summary>
    /// Has the world make each of an assembly's UI document classes as its document is shown, through
    /// the <c>RegisterUi</c> the generator writes beside <c>AbyssGame</c>, or beside a package's
    /// <c>AbyssPackage</c> - what a built game's <c>Register</c> calls. Nothing for one with no
    /// documents, whose <c>RegisterUi</c> the compiler leaves out, having nothing to put in it.
    /// </summary>
    public static void RegisterUi(Assembly assembly, World world, ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(notes);

        Type? registrar = assembly.GetCustomAttribute<AbyssPackageAttribute>()?.Registrar ?? assembly.GetType("AbyssGame");
        MethodInfo? register = registrar?.GetMethod(
            "RegisterUi",
            BindingFlags.NonPublic | BindingFlags.Static,
            [typeof(World)]);
        if (register is null)
        {
            return;
        }

        try
        {
            register.Invoke(null, [world]);
        }
        catch (TargetInvocationException failed)
        {
            notes.Add($"{assembly.GetName().Name}'s UI documents' classes could not be registered: {failed.InnerException?.Message ?? failed.Message}");
        }
    }
}

/// <summary>
/// The native libraries one build of a game has loaded, by where its build has each: loaded once,
/// and that same library given every time after.
/// </summary>
/// <remarks>
/// The runtime asks a load context for a native library as each function of it is first called,
/// not once. A function a build calls only as it is let go of - Physics 3D's world destroyed when
/// the build's plugins stop - is asked for after a rebuild has written a new library where the
/// old one was. Loaded afresh, that is a second copy beside the first, with none of the first's
/// state, and destroying the old build's world through a library that never made it would bring the
/// editor down.
/// </remarks>
internal sealed class NativeHandles
{
    private readonly Dictionary<string, nint> _loaded = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The library at <paramref name="library"/> as this build first loaded it, or loaded now by
    /// <paramref name="load"/> where it has not been; a library that did not load is asked for again.
    /// </summary>
    public nint Of(string library, Func<nint> load)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(load);
        lock (_loaded)
        {
            if (_loaded.TryGetValue(library, out nint loaded))
            {
                return loaded;
            }

            nint made = load();
            if (made != 0)
            {
                _loaded[library] = made;
            }

            return made;
        }
    }
}

/// <summary>A game's native library, where the editor loads it from.</summary>
internal static class GameLibrary
{
    /// <summary>
    /// Copies a game's native library to a place of the editor's own, and returns where.
    /// </summary>
    /// <remarks>
    /// It is not loaded from the game's build, for the same reason the assembly is read from memory: a
    /// loaded library cannot be replaced while the process runs (on Windows not at all), so the game
    /// could not be rebuilt with the editor open. Copies are keyed by the file's size and write time, so
    /// an unchanged library is not copied on every start, and copies from builds that no longer exist are
    /// deleted along the way when nothing uses them.
    /// </remarks>
    public static string Stage(string name, string library)
    {
        var file = new FileInfo(library);
        string games = Path.Combine(Path.GetTempPath(), "abyss-editor", name);
        string here = Path.Combine(games, Identity(library));
        string staged = Path.Combine(here, file.Name);

        if (!File.Exists(staged))
        {
            Directory.CreateDirectory(here);
            string partial = staged + ".partial";
            file.CopyTo(partial, overwrite: true);
            File.Move(partial, staged, overwrite: true);
        }

        foreach (string old in Directory.GetDirectories(games))
        {
            if (!string.Equals(old, here, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Directory.Delete(old, recursive: true);
                }
                catch (Exception busy) when (busy is IOException or UnauthorizedAccessException)
                {
                    // Another editor has that one loaded; it goes the next time nothing does.
                }
            }
        }

        return staged;
    }

    /// <summary>What a library is, as far as telling one build of it from another goes: its size and when it was written.</summary>
    public static string Identity(string library)
    {
        var file = new FileInfo(library);
        return $"{file.Length:x}-{file.LastWriteTimeUtc.Ticks:x}";
    }
}

/// <summary>A native library's file, by the name C# calls it by, as the platform names it.</summary>
internal static class NativeLibraryFile
{
    /// <summary>
    /// The file in <paramref name="folder"/> a library called <paramref name="name"/> is:
    /// <c>box2d</c> is <c>box2d.dll</c> on Windows, <c>libbox2d.so</c> on Linux and
    /// <c>libbox2d.dylib</c> on macOS, or the name as it is; null where there is none.
    /// </summary>
    public static string? Beside(string folder, string name) =>
        NamesOf(name).Select(file => Path.Combine(folder, file)).FirstOrDefault(File.Exists);

    /// <summary>The files a library called <paramref name="name"/> could be, most likely first, as .NET looks for them.</summary>
    public static IEnumerable<string> NamesOf(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        string file = Path.GetFileName(name);
        string extension = OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";
        if (!file.EndsWith(extension, StringComparison.OrdinalIgnoreCase) && !file.Contains(".so.", StringComparison.Ordinal))
        {
            if (!OperatingSystem.IsWindows() && !file.StartsWith("lib", StringComparison.Ordinal))
            {
                yield return "lib" + file + extension;
            }

            yield return file + extension;
        }

        yield return file;
    }
}
