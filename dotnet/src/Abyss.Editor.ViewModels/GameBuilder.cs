using System.Diagnostics;
using System.Xml.Linq;
using Abyss.Core;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels;

/// <summary>What building a game's executable made: the executable, or what went wrong.</summary>
/// <param name="Executable">The executable, its whole path; null where it was not made.</param>
/// <param name="Errors">What went wrong, in words; empty when it was made.</param>
/// <param name="Took">How long it took.</param>
public sealed record PlayerPublished(string? Executable, IReadOnlyList<string> Errors, TimeSpan Took)
{
    /// <summary>What went wrong beside it that did not stop it: notices that could not be written.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>The engine's modules the executable was built with, as its build said (<see cref="EngineModules.Said"/>); null where it said none.</summary>
    public IReadOnlyList<string>? Modules { get; init; }

    /// <summary>The build number App Store Connect took of it, where it was sent there with Player's own; null otherwise.</summary>
    public int? Uploaded { get; init; }
}

/// <summary>Builds the executable a game is played from, with the platform's tools; see <see cref="GameBuilder"/>.</summary>
public interface IPlayerPublisher
{
    /// <summary>
    /// Says which Build Profile the builds that follow are of, before the first: the symbols the game and
    /// its packages are compiled with, the ids of the packages left out of it (<see cref="BuildPackages"/>),
    /// and the engine's modules found in what it packs (<see cref="EngineModules"/>). Nothing, unless a
    /// publisher says.
    /// </summary>
    void Building(BuildProfile profile, IReadOnlyList<string> leftOut, IReadOnlyList<string> modules)
    {
    }

    /// <summary>Builds the game's executable into a folder, under a name, and says where it is or what went wrong.</summary>
    /// <remarks>Called off the interface thread, and takes as long as compiling the game takes.</remarks>
    /// <param name="folder">Where the executable goes, its whole path.</param>
    /// <param name="name">What the executable is called, without an extension.</param>
    /// <param name="resources">
    /// What the executable carries, linked into it: on Windows its version information and its icon,
    /// as a compiled resource file; on Linux its icon, a PNG; null for none, and on a Mac, whose
    /// app carries them.
    /// </param>
    /// <param name="stop">
    /// Said when the build is to stop, the editor closing: the tools it started are ended, and
    /// nothing is made.
    /// </param>
    PlayerPublished Publish(string folder, string name, string? resources, CancellationToken stop);

    /// <summary>
    /// Builds the game for the web into a folder, under a name - its page, <c>index.html</c>, and a
    /// WebAssembly module of it for each graphics API a browser draws it through - and says where
    /// the page is or what went wrong.
    /// </summary>
    /// <remarks>Called off the interface thread, and takes as long as compiling the game takes, for each module.</remarks>
    /// <param name="folder">Where the page goes, its whole path, the game's packs already there.</param>
    /// <param name="name">What the page is titled: the game's name.</param>
    /// <param name="page">The page, as Player's Web says: which, its colors, its badge and its icon.</param>
    /// <param name="stop">Said when the build is to stop, the editor closing: the tools it started are ended.</param>
    PlayerPublished PublishForWeb(string folder, string name, WebPageChoice page, CancellationToken stop);

    /// <summary>
    /// Builds the game for Android into a folder, under a name - an APK, <c>Orbit.apk</c>, the game's
    /// packs inside it - and says where it is or what went wrong. None, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, and takes as long as compiling the game and the engine for Android takes.</remarks>
    /// <param name="folder">Where the APK goes, its whole path, the game's packs already there to be put inside it.</param>
    /// <param name="name">What the APK is called, and what the launcher calls the game.</param>
    /// <param name="android">The app, as Player's Android says, and the tools it is built with.</param>
    /// <param name="notices">
    /// The third-party notices the app carries inside it, asked once the game is compiled and before
    /// the app is made of it, as what it carries is known then; null for none.
    /// </param>
    /// <param name="stop">Said when the build is to stop, the editor closing: the tools it started are ended.</param>
    PlayerPublished PublishForAndroid(string folder, string name, AndroidChoice android, Func<string?> notices, CancellationToken stop) =>
        new(null, ["this editor builds no game for Android"], TimeSpan.Zero);

    /// <summary>
    /// What the app <see cref="PublishForAndroid"/> compiled carries of other people's code: as
    /// <see cref="Notices"/> says of an executable, for Android. None, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, once the game is compiled for Android.</remarks>
    /// <exception cref="InvalidOperationException">What it carries cannot be found out, saying why.</exception>
    IReadOnlyList<ThirdPartyNotice> AndroidNotices() => [];

    /// <summary>
    /// Builds the game's executable for iOS into a folder, under a name, as <paramref name="ios"/> says -
    /// for the Simulator or a device - and says where it is or what went wrong; the app is made of it
    /// after (<see cref="IOSBundle"/>). None, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, and takes as long as compiling the game and the engine for iOS takes.</remarks>
    /// <param name="folder">Where the executable goes, its whole path, the game's packs already there.</param>
    /// <param name="name">What the executable is called.</param>
    /// <param name="ios">The app, as Player says, and the Xcode it is built with.</param>
    /// <param name="stop">Said when the build is to stop, the editor closing: the tools it started are ended.</param>
    PlayerPublished PublishForIOS(string folder, string name, IOSChoice ios, CancellationToken stop) =>
        new(null, ["this editor builds no game for iOS"], TimeSpan.Zero);

    /// <summary>
    /// What the executable <see cref="PublishForIOS"/> built carries of other people's code: as
    /// <see cref="Notices"/> says of an executable, for iOS. None, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, once the executable is built.</remarks>
    /// <exception cref="InvalidOperationException">What it carries cannot be found out, saying why.</exception>
    IReadOnlyList<ThirdPartyNotice> IOSNotices() => [];

    /// <summary>
    /// What the executable <see cref="Publish"/> built carries of other people's code, each piece with
    /// the texts of its license; see <see cref="ThirdPartyNotices"/>. None, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, once the executable is built.</remarks>
    /// <exception cref="InvalidOperationException">What it carries cannot be found out, saying why.</exception>
    IReadOnlyList<ThirdPartyNotice> Notices() => [];

    /// <summary>
    /// What the page <see cref="PublishForWeb"/> built carries of other people's code, in its modules:
    /// as <see cref="Notices"/> says of an executable, for the web. None, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, once the page is built.</remarks>
    /// <exception cref="InvalidOperationException">What it carries cannot be found out, saying why.</exception>
    IReadOnlyList<ThirdPartyNotice> WebNotices() => [];

    /// <summary>
    /// Signs a Mac app, as a Mac with Apple Silicon needs anything it runs to be: by
    /// <paramref name="identity"/>, a team's, or ad hoc; nothing elsewhere, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, once the app is made of what <see cref="Publish"/> built.</remarks>
    /// <param name="app">The app, its whole path.</param>
    /// <param name="entitlements">The entitlements' plist it is signed with, its whole path: an iOS app's for App Store Connect, which Xcode signs again with them; null for none.</param>
    /// <param name="identity">The SHA-1 of the certificate a Mac app is signed by (<see cref="IOSSigning.MacIdentity"/>); null to sign it ad hoc.</param>
    /// <param name="notarized">Whether it is signed to be notarized (<see cref="Notarize"/>): under the hardened runtime, with a secure timestamp from Apple's server, as the notary service takes no app signed otherwise.</param>
    /// <returns>What went wrong, which does not stop the build, unless it is to be notarized; empty where nothing did.</returns>
    IReadOnlyList<string> Sign(string app, string? entitlements = null, string? identity = null, bool notarized = false) => [];

    /// <summary>
    /// Notarizes a Mac app signed to be (<see cref="Sign"/>): sends it to Apple's notary service with
    /// <paramref name="key"/>, waits for its answer and staples the ticket it gives to the app, so that a copy
    /// downloaded on another Mac is opened by macOS rather than refused, offline too; nothing, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, once the app is signed. It takes minutes, mostly waiting on the service.</remarks>
    /// <param name="app">The app, its whole path.</param>
    /// <param name="key">The App Store Connect API key the service is signed in to with.</param>
    /// <param name="stop">Stops it: what it started ended, and the build stopped.</param>
    /// <returns>What went wrong, which stops the build, as the profile asked for an app players can open; empty where nothing did.</returns>
    IReadOnlyList<string> Notarize(string app, AppStoreConnectKey key, CancellationToken stop) => [];

    /// <summary>
    /// Compiles a Mac app's icon of Apple's newer layers, an Icon Composer file
    /// (<see cref="MacBundle.GlassIcon"/>), with Xcode's <c>actool</c> into <paramref name="output"/>:
    /// <c>Assets.car</c>, which macOS 26 shows with Liquid Glass, and what it adds to
    /// <c>Info.plist</c> written to <paramref name="partial"/>; nothing, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, once the app is made and before it is signed, as its signature covers the icon.</remarks>
    /// <param name="icon">The Icon Composer file, <c>AppIcon.icon</c>, its whole path.</param>
    /// <param name="output">Where <c>actool</c> writes what it compiles, its whole path, which is there.</param>
    /// <param name="partial">Where <c>actool</c> writes what it adds to <c>Info.plist</c>, its whole path.</param>
    /// <returns>Null where this Mac has no Xcode to compile it, the app keeping its flat icon; otherwise what went wrong, which does not stop the build; empty where nothing did.</returns>
    IReadOnlyList<string>? CompileMacIcon(string icon, string output, string partial) => [];

    /// <summary>
    /// Signs an iOS app for a device: by <paramref name="identity"/>, with the entitlements of
    /// <paramref name="entitlements"/>, as its provisioning profile grants them; nothing, unless a
    /// publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, once the app is made with its profile inside it.</remarks>
    /// <param name="app">The app, its whole path.</param>
    /// <param name="identity">The SHA-1 of the identity's certificate, which <c>codesign</c> signs by.</param>
    /// <param name="entitlements">The entitlements' plist, its whole path.</param>
    /// <returns>What went wrong, which stops the build, as a device runs no app not signed; empty where nothing did.</returns>
    IReadOnlyList<string> SignForDevice(string app, string identity, string entitlements) => [];

    /// <summary>
    /// Compiles an iOS app's asset catalog into it with Xcode's <c>actool</c>: its icon, as
    /// <c>Assets.car</c> and the files an iPhone and an iPad read, what it adds to <c>Info.plist</c>
    /// written to <paramref name="partial"/>; nothing, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread, once the app is made and before it is signed, as its signature covers the icon.</remarks>
    /// <param name="app">The app, its whole path.</param>
    /// <param name="catalog">The asset catalog, <c>Assets.xcassets</c>, its whole path (<see cref="IOSBundle.IconCatalog"/>).</param>
    /// <param name="partial">Where <c>actool</c> writes what it adds to <c>Info.plist</c>, its whole path.</param>
    /// <param name="ios">The app, for the Simulator or a device, and the Xcode it is built with.</param>
    /// <returns>What went wrong, which does not stop the build, the app keeping iOS's blank icon; empty where nothing did.</returns>
    IReadOnlyList<string> CompileIOSAssets(string app, string catalog, string partial, IOSChoice ios) => [];

    /// <summary>
    /// Has Xcode sign an iOS app archived for App Store Connect for the App Store and package it,
    /// <c>xcodebuild -exportArchive</c>, the <c>.ipa</c> written into <paramref name="exported"/>; or
    /// send it to App Store Connect, as <paramref name="options"/> says; nothing, unless a publisher says.
    /// </summary>
    /// <remarks>Called off the interface thread; Xcode may make the team's App Store profile as it goes, and asks Apple for it.</remarks>
    /// <param name="archive">The archive, <c>Name.xcarchive</c>, its whole path (<see cref="IOSBundle.Archive"/>).</param>
    /// <param name="options">Its export options' plist, its whole path (<see cref="IOSBundle.ExportOptions"/>).</param>
    /// <param name="exported">Where Xcode writes what it made, its whole path.</param>
    /// <param name="ios">The app, and the Xcode it is built with.</param>
    /// <param name="stop">Stops it, as the build is.</param>
    /// <returns>What went wrong, in Xcode's words, which stops the build; empty where nothing did.</returns>
    IReadOnlyList<string> ExportIOS(string archive, string options, string exported, IOSChoice ios, CancellationToken stop) => [];
}

/// <summary>What building a game made: the folder, its executable and its pack, and what went wrong.</summary>
/// <param name="Folder">Where the game was built, its whole path.</param>
/// <param name="Executable">Its executable, its whole path; null where it was not made.</param>
/// <param name="Pack">Its pack, as building it went; null where it was not started.</param>
/// <param name="Errors">What stopped it, in words; empty when it was built.</param>
public sealed record GameBuilt(string Folder, string? Executable, PackBuilt? Pack, IReadOnlyList<string> Errors)
{
    /// <summary>How long it took, from the build's start to its end.</summary>
    public TimeSpan Took { get; init; }

    /// <summary>What went wrong beside it that did not stop it: notices that could not be written.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>The engine's modules its executable was built with, as its build said; null where it said none.</summary>
    public IReadOnlyList<string>? Modules { get; init; }

    /// <summary>
    /// The number the store took, where the build sent it there with the one Player keeps, which is raised past it:
    /// App Store Connect's build number (<see cref="ProjectSettingsViewModel.RaiseIOSBuildNumber"/>) or Google Play's
    /// version code (<see cref="ProjectSettingsViewModel.RaiseAndroidVersionCode"/>), as <see cref="Platform"/> says;
    /// null for a build that sent nothing, or sent a number a build server gave.
    /// </summary>
    public int? Uploaded { get; init; }

    /// <summary>The platform it was built for; null for a build that never started.</summary>
    public GamePlatform? Platform { get; init; }

    /// <summary>Whether the game was built: its pack and its executable both made.</summary>
    public bool Succeeded => Errors.Count == 0 && Executable is not null && Pack?.Written is not null;
}

/// <summary>
/// Builds a game into a folder: its pack, <c>game.abypack</c>, and beside it the executable that
/// plays it, named after the game; everything a player needs and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// First the packs, as Build Packs makes them, with their imports brought up to date; then the
/// executable, which <see cref="Publisher"/> makes with the platform's tools, the game's C# compiled
/// ahead of time and linked with the engine and the game's Rust (<c>dotnet/build/Abyss.Game.targets</c>).
/// A pack that cannot be made stops the build.
/// </para>
/// <para>
/// The executable takes the name the build settings give the game, or its folder's name, without the
/// characters a file name cannot hold. It goes into the game's <c>builds</c> folder unless told
/// otherwise, one folder per platform (<c>builds/win64</c>, <c>builds/linux64</c>, <c>builds/macos</c>)
/// with its own <c>.gitignore</c>, so nobody is asked where to put each build
/// (<see cref="StartDefault"/>). The command line can name another folder.
/// </para>
/// <para>
/// It builds for the editor's own platform (<see cref="GamePlatform.Host"/>): on Windows the
/// executable carries its details and icon, and on a Mac the result is a signed app with the packs
/// inside (<see cref="MacBundle"/>). It also builds for the web, as a page; for Android, as an APK
/// with the packs inside, after checking for a package name and Android's tools
/// (<see cref="AndroidBuildSupport"/>); and on a Mac for iOS, as an app with the packs inside
/// (<see cref="IOSBundle"/>), after checking for a bundle identifier and Xcode
/// (<see cref="IOSBuildSupport"/>), signed ad hoc for the Simulator or, for a device, for its Build Profile's team
/// with a provisioning profile found or made (<see cref="IOSSigning"/>).
/// </para>
/// <para>Interface thread, except for building the executable; results reach the interface at <see cref="Pump"/>.</para>
/// </remarks>
public sealed class GameBuilder
{
    private const string Source = "build";

    /// <summary>The folder in a game's folder its builds go in, one folder inside it a target.</summary>
    public const string BuildsFolder = "builds";

    private readonly Stopwatch _clock = new();

    private readonly ProjectViewModel _project;
    private readonly PackBuilder _pack;
    private string? _folder;
    private string? _name;
    private PackBuilt? _packed;

    /// <summary>The ids of the game's packages the build under way leaves out, as its profile says.</summary>
    private IReadOnlyList<string> _leftOut = [];
    private Task<PlayerPublished>? _publishing;
    private CancellationTokenSource? _stopping;
    private bool _stopAsked;

    /// <param name="project">The game built.</param>
    /// <param name="pack">What builds its pack.</param>
    public GameBuilder(ProjectViewModel project, PackBuilder pack)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(pack);

        _project = project;
        _pack = pack;
        _pack.Built += Packed;
    }

    /// <summary>What builds the game's executable; null with no game open, which builds nothing.</summary>
    public IPlayerPublisher? Publisher { get; set; }

    /// <summary>
    /// The Build Profile it builds: its platform, the folder under <c>builds</c> its id names, the symbols
    /// the game is compiled with, and what Android and iOS make. The default profile of the platform the
    /// editor runs on, unless told another.
    /// </summary>
    public BuildProfile Profile { get; set; } = BuildProfiles.For(GamePlatform.Host);

    /// <summary>The platform it builds for, the profile's; the one the editor runs on for a profile of a platform it does not know, which Build Settings and the command line never build.</summary>
    public GamePlatform Platform => BuildProfiles.PlatformOf(Profile) ?? GamePlatform.Host;

    /// <summary>
    /// What a build is told on the editor's command line past what Player says - its Version, its
    /// Android version code - over what the environment tells it, read as each build starts; see
    /// <see cref="BuildOverrides"/>. None unless the command line gives them.
    /// </summary>
    public BuildOverrides CommandLine { get; set; } = BuildOverrides.None;

    /// <summary>Reads an environment variable for a build's overrides: the process's own unless a test says.</summary>
    public Func<string, string?> Environment { get; set; } = System.Environment.GetEnvironmentVariable;

    /// <summary>
    /// Asks the website the number a build for a store is made with (<see cref="StoreNumbers.AskAsync"/>): an Android App
    /// Bundle's version code, an iOS app for App Store Connect's build number. Null where nobody is asked, as in a test
    /// that does not say; the answer null where the game keeps no number online.
    /// </summary>
    public Func<BuildStore, string, int, CancellationToken, Task<StoreNumber?>>? StoreNumber { get; set; }

    /// <summary>The passwords of a game's Android release key, typed, remembered or given in the environment; see <see cref="AndroidSigning"/>.</summary>
    public AndroidSigning Signing { get; set; } = new(SecretStores.ForThisComputer);

    /// <summary>
    /// Whether the build is one Build And Run starts, which installs it: for Android an APK, whatever
    /// Build Settings says of an App Bundle, which no phone installs.
    /// </summary>
    public bool ForRunning { get; set; }

    /// <summary>
    /// Opens a keystore with its password and finds a key in it before the build starts: Java's keytool
    /// as <see cref="AndroidSigning.Aliases"/> runs it, unless a test says; the keys it holds, or why it
    /// could not be opened.
    /// </summary>
    public Func<string, string, string, (IReadOnlyList<string> Aliases, string? Problem)> ListKeys { get; set; } = static (java, keystore, password) =>
    {
        IReadOnlyList<string> aliases = AndroidSigning.Aliases(java, keystore, password, out string? problem);
        return (aliases, problem);
    };

    private AndroidKey? _key;
    private GooglePlayKey? _playKey;

    /// <summary>What the build under way is told past what Player says.</summary>
    public BuildOverrides Overrides { get; private set; } = BuildOverrides.None;

    /// <summary>What finds Android's tools for an Android build: <see cref="AndroidBuildSupport.Find(out IReadOnlyList{string})"/> unless a test says.</summary>
    public AndroidToolsFinder FindAndroidTools { get; set; } = AndroidBuildSupport.Find;

    /// <summary>What finds Xcode for an iOS build: <see cref="IOSBuildSupport.Find(out IReadOnlyList{string})"/> unless a test says.</summary>
    public IOSToolsFinder FindIOSTools { get; set; } = IOSBuildSupport.Find;

    /// <summary>
    /// What an iOS build for a device is signed with - its Xcode, team, bundle identifier, the folder
    /// Xcode may make a profile in, and what stops it - off the interface thread:
    /// <see cref="IOSSigning.Prepare(IOSTools, string, string, XElement, string, CancellationToken)"/> unless a test says. Throws <see cref="IOException"/> saying why it cannot be.
    /// </summary>
    public Func<IOSTools, string, string, XElement, string, CancellationToken, IOSSigned> SignForIOS { get; set; } = IOSSigning.Prepare;

    /// <summary>
    /// The identity a macOS app of a team is signed by, off the interface thread, or null where this
    /// Mac has none of the team's: <see cref="IOSSigning.MacIdentity"/> unless a test says. Throws
    /// <see cref="IOException"/> where it cannot be asked.
    /// </summary>
    public Func<string, SigningIdentity?> FindMacIdentity { get; set; } = IOSSigning.MacIdentity;

    /// <summary>
    /// What an iOS app's <c>Info.plist</c> says of the Xcode and the Mac that built it, for the
    /// Simulator or not: <see cref="IOSBuildSupport.Toolchain(IOSTools, bool)"/> unless a test says.
    /// </summary>
    public Func<IOSTools, bool, XcodeToolchain?> ToolchainOf { get; set; } = IOSBuildSupport.Toolchain;

    /// <summary>
    /// What uploads an App Bundle to Google Play - its key, the app's package name, the bundle, the track - and says
    /// the version code Google Play took: <see cref="GooglePlayUpload.UploadAsync"/> unless a test says. Throws
    /// <see cref="GooglePlayException"/> saying why not.
    /// </summary>
    public Func<GooglePlayKey, string, string, string, CancellationToken, Task<int>> UploadToGooglePlay { get; set; } =
        (key, package, bundle, track, stop) => new GooglePlayUpload().UploadAsync(key, package, bundle, track, stop);

    /// <summary>What the last build made, once it has landed; null before.</summary>
    public GameBuilt? Last { get; private set; }

    /// <summary>Whether the executable is being built, after the pack: what has no count to show, only time.</summary>
    public bool Publishing => _publishing is not null;

    /// <summary>How long the build under way has taken so far.</summary>
    public TimeSpan Elapsed => _clock.Elapsed;

    /// <summary>Where a game's build for a platform goes by default: <c>builds/win64</c> in its folder, or the platform's own.</summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="target">The platform's folder; null for the one the editor runs on.</param>
    public static string FolderFor(string game, string? target = null) => Path.Combine(game, BuildsFolder, target ?? GamePlatform.Host.Folder);

    /// <summary>
    /// Where Build Packs puts a game's packs, beside its executable: its folder for the platform the
    /// editor runs on - on a Mac its app's <c>Contents/Resources</c>, once there is an app.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    public static string PacksFor(string game)
    {
        string folder = FolderFor(game);
        if (!GamePlatform.Host.Bundled)
        {
            return folder;
        }

        string inside = Path.Combine(folder, NameOf(game) + MacBundle.Extension, "Contents", "Resources");
        return Directory.Exists(inside) ? inside : folder;
    }

    /// <summary>
    /// Makes a game's <c>builds</c> folder if it is not there, with a <c>.gitignore</c> holding
    /// <c>*</c>, which keeps what is built out of version control without touching the game's own.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <exception cref="IOException">The folder could not be made.</exception>
    public static void Prepare(string game)
    {
        string builds = Path.Combine(game, BuildsFolder);
        Directory.CreateDirectory(builds);

        string ignore = Path.Combine(builds, ".gitignore");
        if (!File.Exists(ignore))
        {
            File.WriteAllText(ignore, "# What the editor builds, made again by building.\n*\n");
        }
    }

    /// <summary>Starts building the game into its own folder for its platform, <c>builds/win64</c>, making <c>builds</c> first; nothing while one is being built.</summary>
    public void StartDefault()
    {
        if (Busy || _pack.Busy)
        {
            return;
        }

        string home = _project.Home;
        if (home.Length == 0 || Publisher is null)
        {
            Land(new GameBuilt(string.Empty, null, null, ["there is no game open to build"]));
            return;
        }

        try
        {
            Prepare(home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            _folder = Path.GetFullPath(FolderFor(home, Profile.Id));
            Land(new GameBuilt(_folder, null, null, [$"the builds folder could not be made: {refused.Message}"]));
            return;
        }

        Start(FolderFor(home, Profile.Id));
    }

    /// <summary>Whether a game is being built.</summary>
    public bool Busy => _folder is not null;

    /// <summary>
    /// What the status bar says while the executable is built - <c>Building the player * 0:42</c>,
    /// how long it has taken so far - and null otherwise: while the pack is built, the pack says.
    /// </summary>
    /// <remarks>
    /// There is nothing to count, so how long it has taken is the only sign it is going on. Why it
    /// can take minutes is Build Settings' to say (<see cref="BuildSettingsViewModel.WorkingTooltip"/>),
    /// not this line's. Nor the game's name, which would move the bar after it from game to game.
    /// </remarks>
    public string? Status => _publishing is null
        ? null
        : $"Building the player · {(int)Elapsed.TotalMinutes}:{Elapsed.Seconds:00}";

    /// <summary>What a build stopped says went wrong.</summary>
    public const string Stopped = "the build was stopped";

    /// <summary>Whether the build under way was told to stop, and has not landed yet.</summary>
    public bool Stopping => Busy && (_stopAsked || _stopping?.IsCancellationRequested == true);

    /// <summary>What an Android build says where the game's Player gives it no package name.</summary>
    public const string NoAndroidPackage =
        "the app needs a package name, which Android and Google Play know it by: give the game an Identifier in Project Settings > Player > Identity, or Android a Package Name of its own, a domain you own reversed and the game, as net.example.game";

    /// <summary>What a Mac app's build says where the game's Player gives it no bundle identifier.</summary>
    public const string NoBundleIdentifier =
        "the app needs a bundle identifier, which macOS knows it by: give the game an Identifier in Project Settings > Player > Identity, or macOS a Bundle Identifier of its own, a domain you own reversed and the game, as net.example.game";

    /// <summary>What an iOS build for App Store Connect says where the game has no icon at all, which App Store Connect refuses an app without.</summary>
    public const string NoIOSIcon =
        "App Store Connect takes no app without an icon: give the game a Default Icon in Project Settings > Player > Identity, or iOS an Icon of its own in Player > iOS";

    /// <summary>What an iOS build for a device says where its Build Profile gives it no team, or one Apple gives none of.</summary>
    public const string NoIOSTeam =
        "an iOS app for an iPhone or an iPad is signed for your Apple Developer team: type its Team ID, ten letters and digits, as your account's Membership details show it, in the profile's Publishing in Build Settings";

    /// <summary>What an iOS app's build says where the game's Player gives it no bundle identifier.</summary>
    public const string NoIOSBundleIdentifier =
        "the app needs a bundle identifier, which iOS and the App Store know it by: give the game an Identifier in Project Settings > Player > Identity, or iOS a Bundle Identifier of its own, a domain you own reversed and the game, as net.example.game";

    /// <summary>Raised on the interface thread when a build lands, with what it made.</summary>
    public event Action<GameBuilt>? Built;

    /// <summary>Starts building the game into a folder; nothing while one is being built, or a pack is.</summary>
    /// <param name="folder">Where the game goes: its pack and its executable.</param>
    public void Start(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        if (Busy || _pack.Busy)
        {
            return;
        }

        _folder = Path.GetFullPath(folder);
        _clock.Restart();
        _name = NameOf(_project.Home, Profile);
        _packed = null;

        if (Publisher is null)
        {
            Land(new GameBuilt(_folder, null, null, ["there is no game open to build"]));
            return;
        }

        // What this build is told past Player: the command line's, then the environment's.
        BuildOverrides environment = BuildOverrides.FromEnvironment(Environment, out string? unreadable);
        if (unreadable is not null)
        {
            Land(new GameBuilt(_folder, null, null, [unreadable]));
            return;
        }

        Overrides = CommandLine.Over(environment) with { Profile = Profile };
        if (Profile.Scenes is not null || Profile.Player.Count > 0)
        {
            string?[] own = [Profile.Scenes is null ? null : "scenes", Profile.Player.Count == 0 ? null : $"Player's {string.Join(", ", Profile.Player.Fields)}"];
            Log.Write(LogSeverity.Info, Source, $"{Profile.Name} builds {_name} with its own {string.Join(" and ", own.OfType<string>())}");
        }

        if (!Overrides.SaysNothing)
        {
            Log.Write(LogSeverity.Info, Source, $"building {_name} with {Overrides.Said()}, past what Player says");
        }

        // Asked before minutes of compiling rather than after: the maker's to choose, as none made up
        // would name a domain they own.
        if (Platform.Bundled && MacRefused() is { } unnamed)
        {
            Land(new GameBuilt(_folder, null, null, [unnamed]));
            return;
        }

        if (Platform == GamePlatform.Android && AndroidRefused() is { } refused)
        {
            Land(new GameBuilt(_folder, null, null, [refused]));
            return;
        }

        if (Platform == GamePlatform.IOS && IOSRefused() is { } refusedForIOS)
        {
            Land(new GameBuilt(_folder, null, null, [refusedForIOS]));
            return;
        }

        // The packages the profile takes, which must hold together: asked before anything is compiled.
        (_leftOut, string? unfit) = BuildPackages.Of(_project.Home, Profile);
        if (unfit is not null)
        {
            Land(new GameBuilt(_folder, null, null, [unfit]));
            return;
        }

        if (_leftOut.Count > 0)
        {
            Log.Write(LogSeverity.Info, Source, $"{Profile.Name}'s builds leave out {string.Join(", ", _leftOut)}");
        }

        _pack.Start(Path.Combine(_folder, Pack.Main), clean: true, Platform.Shaders, textures: Platform.Textures, overrides: Overrides);
    }

    /// <summary>
    /// What in the game's Player stops a build for <paramref name="platform"/> before it starts, whichever computer builds
    /// it: a name the platform knows the app by, missing or one it refuses, and for Android a version code it refuses or
    /// none to be worked out; null for nothing. What a build needs of the computer it runs on is asked apart.
    /// </summary>
    public static string? PlayerRefused(GamePlatform platform, PlayerSettings player)
    {
        ArgumentNullException.ThrowIfNull(platform);
        ArgumentNullException.ThrowIfNull(player);
        if (platform.Bundled)
        {
            string? identifier = player.EffectiveMacBundleIdentifier;
            if (identifier is not { Length: > 0 })
            {
                return NoBundleIdentifier;
            }

            return PlayerSettings.IsBundleIdentifier(identifier)
                ? null
                : $"macOS takes no bundle identifier {identifier}: parts between dots, each of letters, digits and hyphens, as net.example.game. {Typed(player.MacBundleIdentifier is not null, "macOS", "Bundle Identifier")}";
        }

        if (platform == GamePlatform.IOS)
        {
            string? identifier = player.EffectiveIOSBundleIdentifier;
            if (identifier is not { Length: > 0 })
            {
                return NoIOSBundleIdentifier;
            }

            return PlayerSettings.IsBundleIdentifier(identifier)
                ? null
                : $"iOS takes no bundle identifier {identifier}: parts between dots, each of letters, digits and hyphens, as net.example.game. {Typed(player.IOSBundleIdentifier is not null, "iOS", "Bundle Identifier")}";
        }

        if (platform != GamePlatform.Android)
        {
            return null;
        }

        string? package = player.EffectiveAndroidPackage;
        if (package is not { Length: > 0 })
        {
            return NoAndroidPackage;
        }

        if (!PlayerSettings.IsAndroidPackage(package))
        {
            return $"Android takes no package name {package}: two parts or more between dots, each a letter and then letters, digits or underscores, as net.example.game. {Typed(player.AndroidPackage is not null, "Android", "Package Name")}";
        }

        if (player.AndroidVersionCode is { } code && !PlayerSettings.IsAndroidVersionCode(code))
        {
            return $"Google Play takes no version code {code}: a whole number from 1 to {PlayerSettings.MaxAndroidVersionCode:N0}. It is Project Settings > Player > Android's Version Code";
        }

        return player.EffectiveAndroidVersionCode is null
            ? $"no version code can be worked out of the Version {player.Version}, its minor or its patch 100 or more: type one in Project Settings > Player > Android's Version Code"
            : null;
    }

    /// <summary>
    /// What stops a Mac app's build before it starts: no bundle identifier, or one Apple refuses; and for one to be
    /// notarized, no team, no API key, or no Developer ID Application certificate of the team on this Mac; null for
    /// nothing.
    /// </summary>
    private string? MacRefused()
    {
        if (PlayerRefused(Platform, Overrides.PlayerOf(_project.Home)) is { } refused)
        {
            return refused;
        }

        if (!MacNotarizing)
        {
            return null;
        }

        if (Profile.MacTeam is not { } team || !BuildProfile.IsAppleTeam(team))
        {
            return NoMacTeamToNotarize;
        }

        if (AppStoreConnectKey.ForMac(_project.Home, Profile, out string? unkeyed) is null)
        {
            return unkeyed ?? NoMacNotaryKey;
        }

        try
        {
            return FindMacIdentity(team) is { IsDeveloperId: true } ? null : NoDeveloperId(team);
        }
        catch (IOException unasked)
        {
            return $"this Mac's signing identities could not be read: {unasked.Message}";
        }
    }

    /// <summary>Whether the build notarizes the Mac app it makes: its profile asks, and it is not Build And Run's.</summary>
    private bool MacNotarizing => Platform == GamePlatform.Mac && !ForRunning && Profile.MacNotarize;

    /// <summary>What a Mac build to be notarized says where its profile names no team.</summary>
    public const string NoMacTeamToNotarize =
        "notarizing needs your Apple Developer team: type its Team ID in the profile's Publishing in Build Settings";

    /// <summary>What a Mac build to be notarized says where it has no App Store Connect API key.</summary>
    public const string NoMacNotaryKey =
        "notarizing needs an App Store Connect API key: choose its .p8 file and type its Key ID and Issuer ID in the profile's Publishing in Build Settings";

    /// <summary>What a Mac build to be notarized says where this Mac has no Developer ID Application certificate of <paramref name="team"/>.</summary>
    public static string NoDeveloperId(string team) =>
        $"notarizing needs the team {team}'s Developer ID Application certificate, which this Mac does not have: the team's Account Holder makes one in Xcode > Settings > Accounts > Manage Certificates";

    /// <summary>What stops an Android build before it starts: no package name, or one Android refuses, or tools not on this computer; null for nothing.</summary>
    private string? AndroidRefused()
    {
        PlayerSettings player = Overrides.PlayerOf(_project.Home);
        if (PlayerRefused(GamePlatform.Android, player) is { } refused)
        {
            return refused;
        }

        if (FindAndroidTools(out IReadOnlyList<string> missing) is not { } tools)
        {
            return $"building for Android needs {string.Join("; ", missing)}";
        }

        // The release key, opened before minutes of compiling: the keystore there, its password right,
        // the key in it.
        _key = Signing.KeyFor(_project.Home, Profile, out string? unsigned);
        if (unsigned is not null)
        {
            return $"the app cannot be signed with its release key: {unsigned}";
        }

        if (_key is { } key)
        {
            (IReadOnlyList<string> aliases, string? unopened) = ListKeys(tools.JavaHome, key.Keystore, key.StorePassword);
            if (unopened is not null)
            {
                return $"the app cannot be signed with its release key: {unopened}";
            }

            if (!aliases.Contains(key.Alias, StringComparer.Ordinal))
            {
                return $"the app cannot be signed with its release key: {key.Keystore} holds no key {key.Alias}{(aliases.Count > 0 ? $", only {string.Join(", ", aliases)}" : string.Empty)}";
            }
        }

        _playKey = null;
        if (GooglePlayTrackWanted() is null)
        {
            return null;
        }

        _playKey = GooglePlayKey.For(_project.Home, Profile, out string? unkeyed);
        return unkeyed is not null ? $"the App Bundle cannot be uploaded to Google Play: {unkeyed}"
            : _playKey is null ? NoGooglePlayKey
            : _key is null ? GooglePlayNeedsReleaseKey
            : null;
    }

    /// <summary>What a build that uploads to Google Play says where no Google Play key is chosen.</summary>
    public const string NoGooglePlayKey =
        $"uploading to Google Play needs the key of a Google Play service account: choose its JSON file in the profile's Publishing in Build Settings, or give it in {GooglePlayKey.Variable}";

    /// <summary>What a build that uploads to Google Play says where the app would be signed with the debug key.</summary>
    public const string GooglePlayNeedsReleaseKey =
        "Google Play takes an App Bundle signed with the release key alone: turn on Release Key in the profile's Publishing in Build Settings";

    /// <summary>
    /// The Google Play track a build for Android uploads to: the command line's, else the profile's where it asks
    /// for an App Bundle uploaded; null for none, and for Build And Run, which makes an APK to install.
    /// </summary>
    private string? GooglePlayTrackWanted() =>
        ForRunning ? null : CommandLine.GooglePlayTrack ?? (Profile.AndroidAppBundle && Profile.AndroidUpload ? Profile.AndroidTrack : null);

    /// <summary>What stops an iOS build before it starts: no bundle identifier, or one Apple refuses, or no Xcode that builds for iOS; null for nothing.</summary>
    private string? IOSRefused()
    {
        PlayerSettings player = Overrides.PlayerOf(_project.Home);
        if (PlayerRefused(GamePlatform.IOS, player) is { } refused)
        {
            return refused;
        }

        bool appStore = !ForRunning && (CommandLine.IOSUpload || Profile.IOSAppStore);
        if ((Profile.IOSDevice || appStore) && !BuildProfile.IsAppleTeam(Profile.IOSTeam))
        {
            return NoIOSTeam;
        }

        if (appStore && player.IOSIcon.For(player.Icon, out _) is null)
        {
            return NoIOSIcon;
        }

        return FindIOSTools(out IReadOnlyList<string> missing) is null ? $"building for iOS needs {string.Join("; ", missing)}" : null;
    }

    /// <summary>Where a platform's name for the app a build refuses was typed: in the platform's own section, or the game's Identifier, which the platform can be given its own in place of.</summary>
    private static string Typed(bool own, string platform, string field) => own
        ? $"It is Project Settings > Player > {platform}'s {field}"
        : $"It is the game's Identifier, in Project Settings > Player > Identity: give {platform} a {field} of its own";

    /// <summary>Takes what the executable's build made once it has landed: every frame, after the pack's.</summary>
    public void Pump()
    {
        if (_publishing is not { IsCompleted: true } publishing)
        {
            return;
        }

        _publishing = null;
        bool stopped = _stopping?.IsCancellationRequested == true;
        _stopping?.Dispose();
        _stopping = null;
        PlayerPublished published = stopped
            ? new PlayerPublished(null, [Stopped], TimeSpan.Zero)
            : publishing.IsCompletedSuccessfully
                ? publishing.Result
                : new PlayerPublished(null, [publishing.Exception?.InnerException?.Message ?? Stopped], TimeSpan.Zero);

        Land(new GameBuilt(_folder!, published.Executable, _packed, published.Errors) { Notes = published.Notes, Modules = published.Modules, Uploaded = published.Uploaded, Platform = Platform });
    }

    /// <summary>
    /// Stops the build under way: its pack at the next piece, and no executable built after it; or the executable's
    /// build, and the tools it started with it, so that nothing goes on compiling after closing the editor. It lands
    /// as <see cref="Stopped"/>. Nothing where no build is.
    /// </summary>
    public void Stop()
    {
        if (!Busy)
        {
            return;
        }

        if (_publishing is not null)
        {
            _stopping?.Cancel();
            return;
        }

        _stopAsked = true;
        _pack.Stop();
    }

    /// <summary>Waits for the build under way, the pack's and the executable's, and takes what it made: what a test does in place of frames.</summary>
    public void Finish()
    {
        _pack.Finish();

        try
        {
            _publishing?.Wait();
        }
        catch (AggregateException)
        {
            // Said by Pump, as any build that fails is.
        }

        Pump();
    }

    /// <summary>What a game's executable is called: what its Player calls it, or its folder's name, as a file can be named.</summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="profile">The profile built, whose Product is the game's where it sets one; none for Player's.</param>
    public static string NameOf(string game, BuildProfile? profile = null)
    {
        string named;
        try
        {
            named = game.Length > 0 ? PlayerSettings.Read(game).For(profile).Product : string.Empty;
        }
        catch (Exception unread) when (unread is FormatException or IOException)
        {
            named = string.Empty;
        }

        return NameFor(named, game);
    }

    /// <summary>What an executable is called with a product's name: that name as a file can be named, or the game's folder's.</summary>
    /// <param name="product">What Player calls the game; empty for nothing.</param>
    /// <param name="game">The game's folder.</param>
    public static string NameFor(string product, string game)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(game);

        string named = product.Length > 0 ? product : Path.GetFileName(Path.TrimEndingDirectorySeparator(game));
        string kept = string.Concat(named.Where(letter => letter >= ' ' && Array.IndexOf(Unnamable, letter) < 0)).Trim().TrimEnd('.');
        return kept.Length > 0 ? kept : "Game";
    }

    /// <summary>
    /// What no file is named with, whatever the platform it is built on: what Windows refuses, which
    /// Linux and macOS take, so a game built on each is called the same.
    /// </summary>
    private static readonly char[] Unnamable = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    /// <summary>The pack this build asked for has landed: the executable next, unless it was not made, or the build was stopped.</summary>
    private void Packed(PackBuilt built)
    {
        if (_folder is null || _publishing is not null || !string.Equals(built.File, Path.Combine(_folder, Pack.Main), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _packed = built;
        if (_stopAsked)
        {
            Land(new GameBuilt(_folder, null, built, [Stopped]));
            return;
        }

        if (built.Written is null)
        {
            Land(new GameBuilt(_folder, null, built, [$"the pack was not made: {string.Join("; ", built.Notes)}"]));
            return;
        }

        Log.Write(LogSeverity.Info, Source, Platform.InBrowser
            ? $"building {_name} for the web into {_folder}: compiling the game to WebAssembly and linking it with the engine for each graphics API"
            : Platform == GamePlatform.Android
                ? $"building {_name} for Android into {_folder}: compiling the game ahead of time for Android, linking it with the engine, and making the app"
                : Platform == GamePlatform.IOS
                ? $"building {_name} for {(!ForRunning && (CommandLine.IOSUpload || Profile.IOSAppStore) ? "App Store Connect" : Profile.IOSDevice ? "an iPhone or an iPad" : "the iOS Simulator")} into {_folder}: compiling the game ahead of time for iOS, linking it with the engine, and making the app"
                : $"building {_name}'s player into {_folder}: compiling the game ahead of time and linking it with the engine");
        IPlayerPublisher publisher = Publisher!;
        publisher.Building(Profile, _leftOut, EngineModules.Found(built));
        IReadOnlyList<string> leftOut = _leftOut;
        string folder = _folder;
        string name = _name!;
        string home = _project.Home;
        AssetDatabase database = _project.Database;
        GamePlatform platform = Platform;

        // The project's settings, which a package's plist or Android files may name: declared as its pages are, here.
        IReadOnlyList<SettingsType> declared = platform == GamePlatform.IOS || platform == GamePlatform.Android ? _pack.Declared() : [];
        AndroidToolsFinder findAndroid = FindAndroidTools;
        IOSToolsFinder findIOS = FindIOSTools;
        Func<IOSTools, string, string, XElement, string, CancellationToken, IOSSigned> signForIOS = SignForIOS;
        Func<IOSTools, bool, XcodeToolchain?> toolchainOf = ToolchainOf;
        Func<string, SigningIdentity?> findMacIdentity = FindMacIdentity;
        string? macTeam = platform == GamePlatform.Mac ? Profile.MacTeam : null;
        AppStoreConnectKey? notaryKey = MacNotarizing ? AppStoreConnectKey.ForMac(home, Profile, out _) : null;
        bool iosAppStore = platform == GamePlatform.IOS && !ForRunning && (CommandLine.IOSUpload || Profile.IOSAppStore);
        bool iosUpload = iosAppStore && (CommandLine.IOSUpload || Profile.IOSUpload);
        bool iosDevice = platform == GamePlatform.IOS && (iosAppStore || Profile.IOSDevice);
        BuildProfile profile = Profile;
        BuildOverrides overrides = Overrides;
        AndroidKey? signedWith = _key;
        string? playTrack = platform == GamePlatform.Android ? GooglePlayTrackWanted() : null;
        GooglePlayKey? playKey = _playKey;
        Func<GooglePlayKey, string, string, string, CancellationToken, Task<int>> uploadToPlay = UploadToGooglePlay;
        bool appBundle = !ForRunning && (Profile.AndroidAppBundle || playTrack is not null);
        Func<BuildStore, string, int, CancellationToken, Task<StoreNumber?>>? storeNumber = StoreNumber;
        _stopping = new CancellationTokenSource();
        CancellationToken stop = _stopping.Token;
        _publishing = Task.Run(() =>
        {
            // A build for a store is made with the number the website gives, so that one on another computer or in the
            // cloud never takes it too: Player's where it is above the last any build had, else the one after.
            if (storeNumber is not null && ((platform == GamePlatform.Android && appBundle) || iosAppStore))
            {
                overrides = Numbered(storeNumber, platform, home, overrides, stop);
            }

            // For the web, a page, and beside it what its modules carry of other people's code.
            if (platform.InBrowser)
            {
                WebPageChoice page;
                try
                {
                    page = WebPageOf(home, database, overrides);
                }
                catch (Exception unread) when (unread is FormatException or IOException)
                {
                    return new PlayerPublished(null, [$"the page could not be written, as Player's settings could not be read: {unread.Message}"], TimeSpan.Zero);
                }

                PlayerPublished built = publisher.PublishForWeb(folder, name, page, stop);
                return built.Executable is null ? built : built with { Notes = [.. built.Notes, .. Notice(publisher, database, home, folder, name, GamePlatform.Web, overrides)] };
            }

            // For iOS, an executable, then an app of it with the packs and the notices inside, signed.
            if (platform == GamePlatform.IOS)
            {
                IOSChoice ios;
                PlayerSettings player;
                string signing = Path.Combine(home, TextureCache.FolderName, "build", "ios-signing");

                // What the game's packages add of their own: entitlements its profile must grant,
                // and keys of its Info.plist and privacy manifest.
                IReadOnlyList<InstalledPackage> packages = [.. GamePackages.In(home).Where(package => !leftOut.Contains(package.Manifest.Id))];
                var settings = new SettingsPlaceholders(home, declared);
                List<string> unasked = [];
                XElement asked = IOSPackagePlists.EntitlementsOf(packages, settings, unasked);
                if (unasked.Count > 0)
                {
                    return new PlayerPublished(null, [.. unasked.Select(why => $"the app could not be built: {why}")], TimeSpan.Zero);
                }

                try
                {
                    ios = IOSOf(home, profile, findIOS(out _) ?? throw new IOException(IOSRefusedLater), overrides, iosDevice, iosAppStore);
                    player = overrides.PlayerOf(home);
                    ios = ios with { Toolchain = toolchainOf(ios.Tools, ios.Simulator) };
                    if (iosAppStore && ios.Toolchain is null)
                    {
                        throw new IOException($"what Xcode and SDK build it could not be read from {ios.Tools.Developer}, which App Store Connect reads of every upload");
                    }

                    // For a device, what it is signed with, before minutes of compiling; for App
                    // Store Connect, Xcode signs it as it exports it.
                    if (ios.Team is { } team && !iosAppStore)
                    {
                        ios = ios with { Signed = signForIOS(ios.Tools, team, ios.BundleIdentifier, asked, signing, stop) };
                    }

                    // For the Simulator, the entitlements its executable is linked with, where it
                    // reads them: its Keychain refuses an app with none.
                    if (ios.Simulator)
                    {
                        Directory.CreateDirectory(signing);
                        string linked = Path.Combine(signing, "simulator.entitlements");
                        File.WriteAllText(linked, IOSSigning.SimulatorEntitlements(ios.Team, ios.BundleIdentifier, asked));
                        ios = ios with { Entitlements = linked };
                    }
                }
                catch (Exception unread) when (unread is FormatException or IOException)
                {
                    return new PlayerPublished(null, [$"the app could not be built: {unread.Message}"], TimeSpan.Zero);
                }

                PlayerPublished compiled = publisher.PublishForIOS(folder, name, ios, stop);
                if (compiled.Executable is null)
                {
                    return compiled;
                }

                IReadOnlyList<string> noted = [.. compiled.Notes, .. Notice(publisher, database, home, folder, name, GamePlatform.IOS, overrides)];
                string made;
                string? entitlements = null;
                try
                {
                    made = IOSBundle.Make(folder, name, ios, player);
                    IReadOnlyList<string> unmerged = IOSPackagePlists.AddTo(made, packages, settings);
                    if (unmerged.Count > 0)
                    {
                        return new PlayerPublished(null, [.. unmerged.Select(why => $"the app could not be made: {why}")], compiled.Took) { Notes = noted };
                    }

                    IReadOnlyList<string> unmade = IconFor(publisher, made, ios, home, database, overrides);
                    if (iosAppStore && unmade.Count > 0)
                    {
                        return new PlayerPublished(null, [.. unmade.Select(why => $"App Store Connect takes no app without an icon, and {why}")], compiled.Took) { Notes = noted };
                    }

                    noted = [.. noted, .. unmade.Select(why => $"the app has iOS's blank icon, as {why}")];
                    if (ios.Signed is { } signed)
                    {
                        Directory.CreateDirectory(signing);
                        entitlements = Path.Combine(signing, "entitlements.plist");
                        File.WriteAllText(entitlements, IOSSigning.Entitlements(signed.Profile, ios.BundleIdentifier, asked));
                    }
                    else if (iosAppStore && asked.HasElements)
                    {
                        // Xcode signs the app for the App Store as it exports it, with the
                        // entitlements its signature has, turning their capabilities on.
                        Directory.CreateDirectory(signing);
                        entitlements = Path.Combine(signing, "entitlements.plist");
                        File.WriteAllText(entitlements, IOSPackagePlists.Write(asked));
                    }
                }
                catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                {
                    return new PlayerPublished(null, [$"the app could not be made: {refused.Message}"], compiled.Took) { Notes = noted };
                }

                // For App Store Connect: signed ad hoc, archived, and exported by Xcode, which signs it
                // for the App Store, as its Organizer does an archive of its own.
                if (iosAppStore)
                {
                    PlayerPublished exported = ExportForAppStore(publisher, compiled with { Notes = [.. noted, .. publisher.Sign(made, entitlements)] }, made, folder, name, ios, player, stop);
                    return iosUpload && exported.Executable is { } ipa
                        ? Upload(publisher, exported, ipa, folder, name, ios, overrides.IOSBuildNumber is null, stop)
                        : exported;
                }

                // Signed by the team's identity for a device, which runs no app that is not; ad hoc for the Simulator.
                if (ios.Signed is { } by && entitlements is not null)
                {
                    IReadOnlyList<string> unsigned = publisher.SignForDevice(made, by.Identity.Sha1, entitlements);
                    return unsigned.Count > 0
                        ? new PlayerPublished(null, unsigned, compiled.Took) { Notes = noted }
                        : compiled with { Executable = made, Notes = noted };
                }

                return compiled with { Executable = made, Notes = [.. noted, .. publisher.Sign(made)] };
            }

            // For Android, an app, which carries the packs inside it.
            if (platform == GamePlatform.Android)
            {
                AndroidChoice android;
                try
                {
                    android = AndroidOf(home, findAndroid(out _) ?? throw new IOException(AndroidRefusedLater), overrides) with { AppBundle = appBundle, Key = signedWith, Icons = AndroidIcons(home, database, overrides) };
                }
                catch (Exception unread) when (unread is FormatException or IOException or Native.AbyssException)
                {
                    return new PlayerPublished(null, [$"the app could not be built: {unread.Message}"], TimeSpan.Zero);
                }

                // What the game's packages' manifests and resources name of the project's settings, filled.
                try
                {
                    string filled = AndroidPackageFiles.FolderIn(home);
                    IReadOnlyList<string> unfilled = AndroidPackageFiles.Write(filled, [.. GamePackages.In(home).Where(package => !leftOut.Contains(package.Manifest.Id))], new SettingsPlaceholders(home, declared));
                    if (unfilled.Count > 0)
                    {
                        return new PlayerPublished(null, [.. unfilled.Select(why => $"the app could not be built: {why}")], TimeSpan.Zero);
                    }

                    android = android with { Filled = Directory.Exists(filled) ? filled : null };
                }
                catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
                {
                    return new PlayerPublished(null, [$"the app could not be built: {unwritten.Message}"], TimeSpan.Zero);
                }

                // The notices inside the app, as there is no folder beside it to hold them.
                List<string> missed = [];
                string? Notices()
                {
                    try
                    {
                        if (!overrides.PlayerOf(home).ThirdPartyNotices)
                        {
                            return null;
                        }

                        (IReadOnlyList<ThirdPartyNotice> assets, IReadOnlyList<string> notRead) = ThirdPartyNotices.FromAssets(database);
                        missed.AddRange(notRead);
                        return ThirdPartyNotices.Compose(name, publisher.AndroidNotices(), assets);
                    }
                    catch (Exception refused) when (refused is InvalidOperationException or FormatException or IOException or UnauthorizedAccessException)
                    {
                        missed.Add($"{ThirdPartyNotices.FileName} was not put inside the app: {refused.Message}");
                        return null;
                    }
                }

                PlayerPublished made = publisher.PublishForAndroid(folder, name, android, Notices, stop);
                made = made with { Notes = [.. made.Notes, .. missed] };
                return playTrack is not null && playKey is not null && made.Executable is { } bundle
                    ? UploadToPlay(uploadToPlay, made, bundle, playKey, android.Package, playTrack, overrides.AndroidVersionCode is null, stop)
                    : made;
            }

            // What the executable carries, linked into it: its details and icon on Windows, its icon on
            // Linux; a Mac's are its app's.
            string? resources = null;
            try
            {
                resources = platform == GamePlatform.Windows ? Resources(home, database, name, overrides)
                    : platform == GamePlatform.Linux ? LinuxIcon(home, database, overrides)
                    : null;
            }
            catch (Exception refused) when (refused is FormatException or IOException or Native.AbyssException)
            {
                return new PlayerPublished(null, [$"the executable's details and icon could not be made: {refused.Message}"], TimeSpan.Zero);
            }

            PlayerPublished published = publisher.Publish(folder, name, resources, stop);
            if (published.Executable is null)
            {
                return published;
            }

            IReadOnlyList<string> notes = [.. published.Notes, .. Notice(publisher, database, home, folder, name, overrides: overrides)];
            if (!platform.Bundled)
            {
                return published with { Notes = notes };
            }

            // On a Mac, an app of it, signed.
            string app;
            try
            {
                app = Bundle(home, database, folder, name, overrides);
            }
            catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException or Native.AbyssException)
            {
                return new PlayerPublished(null, [$"the app could not be made: {refused.Message}"], published.Took) { Notes = notes };
            }

            notes = [.. notes, .. GlassIconFor(publisher, app, home, database, overrides).Select(why => $"the app has no Liquid Glass icon for macOS 26, only its flat one, as {why}")];

            // Signed by the team's certificate where the profile names a team, so the Keychain keeps
            // its protected preferences' key from one version to the next; ad hoc otherwise, and the
            // game keeps the key in the player's folder.
            string? identity = null;
            if (macTeam is not null && BuildProfile.IsAppleTeam(macTeam))
            {
                string why;
                try
                {
                    identity = findMacIdentity(macTeam)?.Sha1;
                    why = $"this Mac has no Developer ID Application or Apple Development certificate of the team {macTeam}";
                }
                catch (IOException unasked)
                {
                    why = $"this Mac's signing identities could not be read: {unasked.Message}";
                }

                if (identity is null)
                {
                    notes = [.. notes, $"the app is signed ad hoc, as {why}, so it keeps its protected preferences in the player's folder"];
                }
            }

            IReadOnlyList<string> macSigning = publisher.Sign(app, identity: identity, notarized: notaryKey is not null);
            if (notaryKey is null)
            {
                return published with { Executable = app, Notes = [.. notes, .. macSigning] };
            }

            // An app the profile asks to be notarized is one to give players: not given unnotarized.
            if (macSigning.Count > 0)
            {
                return new PlayerPublished(null, macSigning, published.Took) { Notes = notes };
            }

            Log.Write(LogSeverity.Info, Source, $"notarizing {app} with Apple's notary service, signed in with the API key {notaryKey.KeyId}: it waits for Apple's answer, which can take minutes");
            IReadOnlyList<string> unnotarized = publisher.Notarize(app, notaryKey, stop);
            if (unnotarized.Count > 0)
            {
                return new PlayerPublished(null, unnotarized, published.Took) { Notes = notes };
            }

            Log.Write(LogSeverity.Info, Source, $"{app} is notarized, its ticket stapled to it");
            return published with { Executable = app, Notes = notes };
        });
    }

    /// <summary>
    /// Writes <see cref="ThirdPartyNotices.FileName"/> beside a game's executable, or its page for the
    /// web - the licenses of what it carries, and of its assets that its project keeps beside them -
    /// or, where its Player says not to, takes away one an earlier build wrote there.
    /// </summary>
    /// <returns>What went wrong, which does not stop the build; empty where nothing did.</returns>
    internal static IReadOnlyList<string> Notice(IPlayerPublisher publisher, AssetDatabase database, string home, string folder, string name, GamePlatform? platform = null, BuildOverrides? overrides = null)
    {
        string file = Path.Combine(folder, ThirdPartyNotices.FileName);
        try
        {
            if (!(overrides ?? BuildOverrides.None).PlayerOf(home).ThirdPartyNotices)
            {
                File.Delete(file);
                return [];
            }

            (IReadOnlyList<ThirdPartyNotice> assets, IReadOnlyList<string> unread) = ThirdPartyNotices.FromAssets(database);
            IReadOnlyList<ThirdPartyNotice> carried = platform == GamePlatform.Web ? publisher.WebNotices()
                : platform == GamePlatform.IOS ? publisher.IOSNotices()
                : publisher.Notices();
            File.WriteAllText(file, ThirdPartyNotices.Compose(name, carried, assets), new System.Text.UTF8Encoding(false));
            return unread;
        }
        catch (Exception refused) when (refused is InvalidOperationException or FormatException or IOException or UnauthorizedAccessException)
        {
            return [$"{ThirdPartyNotices.FileName} was not written beside it: {refused.Message}"];
        }
    }

    /// <summary>Where a build keeps the resources it makes for an executable: in the editor's cache, beside the game.</summary>
    /// <param name="game">The game's folder.</param>
    public static string ResourcesIn(string game) => Path.Combine(game, TextureCache.FolderName, "build", "game.res");

    /// <summary>
    /// Writes what the executable carries on Windows - its details and its icon at every size, each
    /// size's own image where Override for Windows gives it one - from the game's Player, and says
    /// where; null for a game with no folder.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="database">Its assets, which the icons are under.</param>
    /// <param name="name">What the executable is called, without an extension.</param>
    /// <param name="overrides">What the build is told past Player, its Version the file's; none unless given.</param>
    public static string? Resources(string game, AssetDatabase database, string name, BuildOverrides? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(database);

        if (game.Length == 0)
        {
            return null;
        }

        PlayerSettings player = (overrides ?? BuildOverrides.None).PlayerOf(game, database);
        var icons = new List<(int Size, byte[] Png)>();
        foreach (int size in PlayerSettings.WindowsIconSizes)
        {
            if (player.WindowsIconFor(size) is { } image)
            {
                icons.Add((size, WindowsIcon.Png(Path.Combine(database.Root, image.Path), size)));
            }
        }

        string path = ResourcesIn(game);
        WindowsResources.Write(path, WindowsDetails.Of(player, name, DateTime.Now.Year), icons);
        return path;
    }

    /// <summary>
    /// How many pixels square the icon a game's executable carries on Linux is: one image, which the
    /// window system scales for a title bar, a taskbar and a switcher alike, as large as a desktop
    /// shows one.
    /// </summary>
    public const int LinuxIconSize = 256;

    /// <summary>Where a build keeps the icon it gives an executable on Linux: in the editor's cache, beside the game.</summary>
    /// <param name="game">The game's folder.</param>
    public static string LinuxIconIn(string game) => Path.Combine(game, TextureCache.FolderName, "build", "icon.png");

    /// <summary>What an Android build says where its tools went between its start and its compiling.</summary>
    private const string AndroidRefusedLater = "Android's tools are no longer all on this computer";

    /// <summary>What an iOS build says where Xcode went between its start and its compiling.</summary>
    private const string IOSRefusedLater = "no Xcode that builds for iOS is on this Mac any longer";

    /// <summary>
    /// The app an iOS build makes, as the game's Player says - its bundle identifier, which way it is
    /// held and whether the status bar shows - for the Simulator, or for a device signed for Player's
    /// team, with the Xcode it is built with.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="profile">The Build Profile built, whose team and API key it is signed with.</param>
    /// <param name="tools">The Xcode it is built with.</param>
    /// <param name="overrides">What the build is told past Player; none unless given.</param>
    /// <param name="device">Whether it is for an iPhone or an iPad rather than the Simulator.</param>
    /// <param name="appStore">Whether it is for App Store Connect, which is a device's too.</param>
    /// <exception cref="FormatException">Player could not be read.</exception>
    /// <exception cref="IOException">Player could not be read, or gives no bundle identifier, or the profile for a device no team.</exception>
    public static IOSChoice IOSOf(string game, BuildProfile profile, IOSTools tools, BuildOverrides? overrides = null, bool device = false, bool appStore = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(tools);

        device |= appStore;
        PlayerSettings player = (overrides ?? BuildOverrides.None).PlayerOf(game);
        string identifier = player.EffectiveIOSBundleIdentifier is { Length: > 0 } named ? named : throw new IOException(NoIOSBundleIdentifier);
        string? team = device ? (BuildProfile.IsAppleTeam(profile.IOSTeam) ? profile.IOSTeam : throw new IOException(NoIOSTeam)) : null;
        string build = player.EffectiveIOSBuildNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // Xcode signs and sends with the API key where one is given, and with the Apple Account signed in to it where none is.
        AppStoreConnectKey? key = null;
        if (appStore)
        {
            key = AppStoreConnectKey.For(game, profile, out string? unkeyed);
            if (unkeyed is not null)
            {
                throw new IOException(unkeyed);
            }
        }

        string what = appStore ? $"App Store Connect, build {build}, signed for the App Store by the team {team}{(key is null ? string.Empty : $" with the API key {key.KeyId}")}," : device ? $"an iPhone or an iPad, signed for the team {team}," : "the Simulator";
        Log.Write(LogSeverity.Info, Source, $"the app is {identifier}, version {player.Version}, for {what} with Xcode's iOS {tools.Sdk} SDK in {tools.Developer}");
        return new IOSChoice(tools, Simulator: !device, identifier, player.IOSOrientation, player.IOSStatusBarHidden, team) { AppStore = appStore, BuildNumber = player.EffectiveIOSBuildNumber, ApiKey = key };
    }

    /// <summary>
    /// Makes an app for App Store Connect an <c>.ipa</c>: archived as <c>Name.xcarchive</c> where it
    /// was made, the app moved into it, and exported by Xcode into a folder beside it, the
    /// <c>.ipa</c> taken out of it and the rest of what Xcode wrote there let go.
    /// </summary>
    private static PlayerPublished ExportForAppStore(IPlayerPublisher publisher, PlayerPublished compiled, string app, string folder, string name, IOSChoice ios, PlayerSettings player, CancellationToken stop)
    {
        string exported = Path.Combine(folder, name + ".export");
        string archive;
        try
        {
            archive = IOSBundle.Archive(folder, app, name, ios, player);
            if (Directory.Exists(exported))
            {
                Directory.Delete(exported, recursive: true);
            }

            Directory.CreateDirectory(exported);
            File.WriteAllText(Path.Combine(exported, "ExportOptions.in.plist"), IOSBundle.ExportOptions(ios, upload: false));
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return new PlayerPublished(null, [$"the app could not be archived: {refused.Message}"], compiled.Took) { Notes = compiled.Notes };
        }

        IReadOnlyList<string> problems = publisher.ExportIOS(archive, Path.Combine(exported, "ExportOptions.in.plist"), exported, ios, stop);
        string made = Path.Combine(exported, name + ".ipa");
        if (problems.Count > 0 || !File.Exists(made))
        {
            return new PlayerPublished(null, problems.Count > 0 ? problems : [$"Xcode exported no {name}.ipa"], compiled.Took) { Notes = compiled.Notes };
        }

        string ipa = Path.Combine(folder, name + ".ipa");
        File.Move(made, ipa, overwrite: true);
        Directory.Delete(exported, recursive: true);
        return compiled with { Executable = ipa };
    }

    /// <summary>
    /// An iOS app's icon, made of Player's iOS layers or its Default Icon filling the square, opaque
    /// and 1024 pixels square, as a PNG; null for a game with no icon at all, which iOS gives a blank
    /// one of its own.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="database">Its assets, which the layers are under.</param>
    /// <param name="overrides">What the build makes of Player otherwise, its profile's fields; none unless given.</param>
    /// <exception cref="Native.AbyssException">A layer's image cannot be read.</exception>
    /// <exception cref="FormatException">Player could not be read.</exception>
    /// <exception cref="IOException">Player could not be read.</exception>
    public static byte[]? IOSIcon(string game, AssetDatabase database, BuildOverrides? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(database);

        PlayerSettings player = (overrides ?? BuildOverrides.None).PlayerOf(game, database);
        if (player.IOSIcon.For(player.Icon, out _) is not { } layers)
        {
            return null;
        }

        string? Of(SettingsImage? image) => image is null ? null : Path.Combine(database.Root, image.Path);
        return LayeredIcon.IOSPng(Of(layers.Background), layers.ColorValue, Of(layers.Foreground), LayeredIcon.IOSSize);
    }

    /// <summary>
    /// Gives an iOS app its icon, where its Player has one: the catalog written in the editor's cache
    /// beside the game, compiled into the app by <paramref name="publisher"/>, and what that adds to
    /// <c>Info.plist</c> added; and says what went wrong, which leaves the app iOS's blank icon, each
    /// as the end of a sentence.
    /// </summary>
    private static IReadOnlyList<string> IconFor(IPlayerPublisher publisher, string app, IOSChoice ios, string home, AssetDatabase database, BuildOverrides? overrides)
    {
        try
        {
            if (IOSIcon(home, database, overrides) is not { } icon)
            {
                return [];
            }

            string work = Path.Combine(home, TextureCache.FolderName, "build", "ios-icon");
            Directory.CreateDirectory(work);
            string partial = Path.Combine(work, "partial.plist");
            File.Delete(partial);
            IReadOnlyList<string> problems = publisher.CompileIOSAssets(app, IOSBundle.IconCatalog(work, icon), partial, ios);
            if (problems.Count > 0)
            {
                return [.. problems.Select(problem => $"its own could not be compiled: {problem}")];
            }

            if (File.Exists(partial))
            {
                IOSBundle.AddToInfoPlist(app, partial);
            }

            return [];
        }
        catch (Exception unmade) when (unmade is Native.AbyssException or IOException or FormatException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return [$"its own could not be made: {unmade.Message}"];
        }
    }

    /// <summary>
    /// Sends what an App Store build archived to App Store Connect, as its <c>.ipa</c> was made:
    /// exported again by Xcode, to App Store Connect this time. Says the build number it took where it
    /// was Player's own, which <paramref name="players"/> says, to be raised past.
    /// </summary>
    private static PlayerPublished Upload(IPlayerPublisher publisher, PlayerPublished exported, string ipa, string folder, string name, IOSChoice ios, bool players, CancellationToken stop)
    {
        string sending = Path.Combine(folder, name + ".upload");
        string archive = Path.Combine(folder, name + ".xcarchive");
        try
        {
            if (Directory.Exists(sending))
            {
                Directory.Delete(sending, recursive: true);
            }

            Directory.CreateDirectory(sending);
            File.WriteAllText(Path.Combine(sending, "ExportOptions.in.plist"), IOSBundle.ExportOptions(ios, upload: true));
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return new PlayerPublished(null, [$"{Path.GetFileName(ipa)} was made but not sent to App Store Connect: {refused.Message}"], exported.Took) { Notes = exported.Notes };
        }

        Log.Write(LogSeverity.Info, Source, $"sending {name}, build {ios.BuildNumber.ToString(CultureInfoInvariant)}, to App Store Connect");
        IReadOnlyList<string> problems = publisher.ExportIOS(archive, Path.Combine(sending, "ExportOptions.in.plist"), sending, ios, stop);
        try
        {
            Directory.Delete(sending, recursive: true);
        }
        catch (IOException)
        {
            // What Xcode left of its sending, kept: the .ipa was made, and sent or not as it says.
        }

        if (problems.Count > 0)
        {
            return new PlayerPublished(null, [.. problems.Select(problem => $"{Path.GetFileName(ipa)} was made but App Store Connect did not take it: {problem}")], exported.Took) { Notes = exported.Notes };
        }

        Log.Write(LogSeverity.Info, Source, $"App Store Connect took {name}, build {ios.BuildNumber.ToString(CultureInfoInvariant)}: TestFlight has it once Apple has processed it, in a few minutes{(players ? ", and Player's Build Number is raised past it" : string.Empty)}");
        return exported with { Uploaded = players ? ios.BuildNumber : null };
    }

    private static readonly IFormatProvider CultureInfoInvariant = System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>
    /// A build's overrides with the number the website gives a build of the game's app for its store: Google Play's
    /// version code for Android, App Store Connect's build number for iOS. As they were where nobody keeps the number
    /// online, and where the website refuses or cannot be reached, said in the log as Player's number is used.
    /// </summary>
    private static BuildOverrides Numbered(Func<BuildStore, string, int, CancellationToken, Task<StoreNumber?>> ask, GamePlatform platform, string home, BuildOverrides overrides, CancellationToken stop)
    {
        PlayerSettings player;
        try
        {
            player = overrides.PlayerOf(home);
        }
        catch (Exception unread) when (unread is FormatException or IOException)
        {
            // Read again as the app is made, and said there.
            return overrides;
        }

        bool android = platform == GamePlatform.Android;
        string? app = android ? player.EffectiveAndroidPackage : player.EffectiveIOSBundleIdentifier;
        int desired = android ? player.EffectiveAndroidVersionCode ?? 1 : player.EffectiveIOSBuildNumber;
        if (app is not { Length: > 0 })
        {
            return overrides;
        }

        string number = android ? "Google Play's version code" : "App Store Connect's build number";
        StoreNumber? given;
        try
        {
            given = ask(android ? BuildStore.GooglePlay : BuildStore.AppStore, app, desired, stop).GetAwaiter().GetResult();
        }
        catch (SiteException refused)
        {
            Log.Write(LogSeverity.Warning, Source, $"{number} was not given by the website, so it is {desired.ToString(CultureInfoInvariant)}, which a build on another computer may have taken too: {refused.Message}");
            return overrides;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return overrides;
        }

        if (given is not { } numbered)
        {
            return overrides;
        }

        Log.Write(LogSeverity.Info, Source, $"{number} is {numbered.Number.ToString(CultureInfoInvariant)}, as {numbered.From} gives it{(numbered.Number != desired ? $", past the {desired.ToString(CultureInfoInvariant)} asked for" : string.Empty)}");
        return android
            ? overrides with { AndroidVersionCode = numbered.Number, AndroidVersionCodeFrom = numbered.From }
            : overrides with { IOSBuildNumber = numbered.Number, IOSBuildNumberFrom = numbered.From };
    }

    /// <summary>
    /// Uploads an App Bundle made to a track of Google Play, and says the version code it took where it was Player's
    /// own, which <paramref name="players"/> says, to be raised past.
    /// </summary>
    private static PlayerPublished UploadToPlay(Func<GooglePlayKey, string, string, string, CancellationToken, Task<int>> upload, PlayerPublished made, string bundle, GooglePlayKey key, string package, string track, bool players, CancellationToken stop)
    {
        Log.Write(LogSeverity.Info, Source, $"uploading {Path.GetFileName(bundle)} to Google Play's {track} track as {key.ClientEmail}");
        try
        {
            int code = upload(key, package, bundle, track, stop).GetAwaiter().GetResult();
            Log.Write(LogSeverity.Info, Source, $"Google Play took {package}, version code {code.ToString(CultureInfoInvariant)}, into its {track} track{(players ? ", and Player's Version Code is raised past it" : string.Empty)}");
            return made with { Uploaded = players ? code : null };
        }
        catch (GooglePlayException refused)
        {
            return new PlayerPublished(null, [$"{Path.GetFileName(bundle)} was made but Google Play did not take it: {refused.Message}"], made.Took) { Notes = made.Notes };
        }
    }

    /// <summary>
    /// The app an Android build makes, as the game's Player says - its package name, its version,
    /// which way it is held, whether it hides the system bars and whether it is built for x86-64 too -
    /// with the tools it is built with.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="tools">Where Android's tools are.</param>
    /// <param name="overrides">What the build is told past Player; none unless given.</param>
    public static AndroidChoice AndroidOf(string game, AndroidTools tools, BuildOverrides? overrides = null)
    {
        PlayerSettings player = (overrides ?? BuildOverrides.None).PlayerOf(game);
        int code = player.EffectiveAndroidVersionCode ?? 1;
        Log.Write(
            LogSeverity.Info,
            Source,
            $"the app's version is {player.Version}, its version code {code}, {(overrides?.AndroidVersionCode is not null ? $"from {overrides.AndroidVersionCodeFrom}" : player.AndroidVersionCode is not null ? "as Player says" : "worked out of the Version")}");
        return new AndroidChoice(tools, player.EffectiveAndroidPackage ?? string.Empty, player.Version, code, AndroidChoice.ManifestOrientation(player.AndroidOrientation), player.AndroidFullscreen, X64: player.AndroidX64);
    }

    /// <summary>
    /// The page a web build plays a game on, as its Player's Web says: which, its colors and badge,
    /// and the file of its Default Icon, the page's icon and its tab's, where it has one.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="database">Its assets, which the icon is under.</param>
    /// <param name="overrides">What the build makes of Player otherwise, its profile's fields; none unless given.</param>
    public static WebPageChoice WebPageOf(string game, AssetDatabase database, BuildOverrides? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        if (game.Length == 0)
        {
            return WebPageChoice.Default;
        }

        PlayerSettings player = (overrides ?? BuildOverrides.None).PlayerOf(game, database);
        string? icon = player.Icon is { } image ? Path.Combine(database.Root, image.Path) : null;
        return new WebPageChoice(
            PlayerSettings.NameOf(player.WebPage),
            player.WebBackground,
            player.WebAccent,
            player.WebBadge,
            icon is not null && File.Exists(icon) ? icon : null);
    }

    /// <summary>
    /// Writes the icon a game's executable carries on Linux, linked into it for its window - Player's,
    /// <see cref="LinuxIconSize"/> pixels square - and says where; null for a game with no icon or no
    /// folder. Written only when it changed, so an executable is not linked again for the same picture.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="database">Its assets, which the icon is under.</param>
    /// <param name="overrides">What the build makes of Player otherwise, its profile's fields; none unless given.</param>
    public static string? LinuxIcon(string game, AssetDatabase database, BuildOverrides? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(database);

        if (game.Length == 0)
        {
            return null;
        }

        PlayerSettings player = (overrides ?? BuildOverrides.None).PlayerOf(game, database);
        if (player.Icon is not { } icon)
        {
            return null;
        }

        byte[] png = WindowsIcon.Png(Path.Combine(database.Root, icon.Path), LinuxIconSize);
        string path = LinuxIconIn(game);
        if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(png))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, png);
        }

        return path;
    }

    /// <summary>
    /// Makes what a build put in <paramref name="folder"/> a Mac app, its icon Player's at every size an
    /// app carries it, and says where it is (<see cref="MacBundle.Make"/>).
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="database">Its assets, which its icon is under.</param>
    /// <param name="folder">Where it was built.</param>
    /// <param name="name">What the executable is called.</param>
    /// <param name="overrides">What the build is told past Player, its Version the app's; none unless given.</param>
    /// <exception cref="IOException">The executable is not there, or the app could not be made.</exception>
    /// <exception cref="FormatException">Player could not be read.</exception>
    public static string Bundle(string game, AssetDatabase database, string folder, string name, BuildOverrides? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(database);

        PlayerSettings player = (overrides ?? BuildOverrides.None).PlayerOf(game, database);

        // Its layers on Apple's plate, the Default Icon filling it until any is set.
        var icons = new Dictionary<int, byte[]>();
        if (player.MacIcon.For(player.Icon, out _) is { } layers)
        {
            string? Of(SettingsImage? image) => image is null ? null : Path.Combine(database.Root, image.Path);
            foreach (int size in MacBundle.IconSizes)
            {
                icons[size] = LayeredIcon.MacPng(Of(layers.Background), layers.ColorValue, Of(layers.Foreground), size);
            }
        }

        return MacBundle.Make(folder, name, player, icons);
    }

    /// <summary>
    /// Gives a Mac app its icon of Apple's newer layers, which macOS 26 shows with Liquid Glass, where
    /// its Player has an icon: its macOS layers, or its Default Icon behind none, written as an Icon
    /// Composer file in the editor's cache beside the game (<see cref="MacBundle.GlassIcon"/>),
    /// compiled by <paramref name="publisher"/> into the app's <c>Assets.car</c>, and what that adds
    /// to <c>Info.plist</c> added, its flat <c>.icns</c> staying the icon's file. Says what went wrong,
    /// which leaves the app its flat icon alone, each as the end of a sentence.
    /// </summary>
    private static IReadOnlyList<string> GlassIconFor(IPlayerPublisher publisher, string app, string home, AssetDatabase database, BuildOverrides? overrides)
    {
        try
        {
            PlayerSettings player = (overrides ?? BuildOverrides.None).PlayerOf(home, database);
            if (player.MacIcon.For(player.Icon, out _) is not { } layers)
            {
                return [];
            }

            string work = Path.Combine(home, TextureCache.FolderName, "build", "mac-icon");
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }

            string compiled = Directory.CreateDirectory(Path.Combine(work, "compiled")).FullName;
            string Of(SettingsImage image) => Path.Combine(database.Root, image.Path);
            string icon = MacBundle.GlassIcon(
                work,
                layers.Background is { } background ? LayeredIcon.MacLayerPng(Of(background), MacBundle.GlassSize, foreground: false) : null,
                layers.ColorValue,
                layers.Foreground is { } foreground ? LayeredIcon.MacLayerPng(Of(foreground), MacBundle.GlassSize, foreground: true) : null);
            string partial = Path.Combine(work, "partial.plist");
            if (publisher.CompileMacIcon(icon, compiled, partial) is not { } problems)
            {
                return ["this Mac has no Xcode, whose actool compiles it"];
            }

            if (problems.Count > 0)
            {
                return [.. problems.Select(problem => $"it could not be compiled: {problem}")];
            }

            // The catalog alone: actool's own .icns beside it is the layers flattened at fewer sizes
            // than the app's, which stays its file for the macOS before 26.
            string catalog = Path.Combine(compiled, MacBundle.AssetCatalog);
            if (File.Exists(catalog))
            {
                File.Copy(catalog, Path.Combine(app, "Contents", "Resources", MacBundle.AssetCatalog), overwrite: true);
                if (File.Exists(partial))
                {
                    IOSBundle.AddToInfoPlist(Path.Combine(app, "Contents"), partial);
                }
            }

            return [];
        }
        catch (Exception unmade) when (unmade is Native.AbyssException or IOException or FormatException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return [$"it could not be made: {unmade.Message}"];
        }
    }

    /// <summary>
    /// Writes an Android app's adaptive icon as the resources its project takes - each layer at every
    /// density, its color, and the icon naming them - from the game's Player, into the editor's cache
    /// beside the game, and says where its <c>res</c> folder is; null for a game with no icon at all,
    /// which Android gives its own.
    /// </summary>
    /// <param name="game">The game's folder.</param>
    /// <param name="database">Its assets, which the layers are under.</param>
    /// <param name="overrides">What the build makes of Player otherwise, its profile's fields; none unless given.</param>
    /// <exception cref="Native.AbyssException">A layer's image cannot be read.</exception>
    /// <exception cref="IOException">A resource cannot be written.</exception>
    public static string? AndroidIcons(string game, AssetDatabase database, BuildOverrides? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(database);

        PlayerSettings player = (overrides ?? BuildOverrides.None).PlayerOf(game, database);
        if (player.AndroidIcon.For(player.Icon, out bool inset) is not { } layers)
        {
            return null;
        }

        string res = Path.Combine(game, TextureCache.FolderName, "build", "android-icon", "res");
        if (Directory.Exists(res))
        {
            Directory.Delete(res, recursive: true);
        }

        string Of(SettingsImage image) => Path.Combine(database.Root, image.Path);
        foreach ((string density, int size) in LayeredIcon.AndroidSizes)
        {
            string folder = Directory.CreateDirectory(Path.Combine(res, $"mipmap-{density}")).FullName;
            if (layers.Background is { } background)
            {
                File.WriteAllBytes(Path.Combine(folder, "ic_launcher_background.png"), LayeredIcon.AndroidLayerPng(Of(background), size, inset));
            }

            if (layers.Foreground is { } foreground)
            {
                File.WriteAllBytes(Path.Combine(folder, "ic_launcher_foreground.png"), LayeredIcon.AndroidLayerPng(Of(foreground), size, inset: false));
            }

            if (layers.Monochrome is { } monochrome)
            {
                File.WriteAllBytes(Path.Combine(folder, "ic_launcher_monochrome.png"), LayeredIcon.AndroidLayerPng(Of(monochrome), size, inset: false));
            }
        }

        string backgroundDrawable = "@mipmap/ic_launcher_background";
        if (layers.Background is null)
        {
            string values = Directory.CreateDirectory(Path.Combine(res, "values")).FullName;
            string color = "#" + (layers.ColorValue >> 8).ToString("x6", System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllText(Path.Combine(values, "ic_launcher_colors.xml"), $"""
                <?xml version="1.0" encoding="utf-8"?>
                <resources>
                    <color name="ic_launcher_background">{color}</color>
                </resources>

                """);
            backgroundDrawable = "@color/ic_launcher_background";
        }

        string foregroundDrawable = layers.Foreground is null ? "@android:color/transparent" : "@mipmap/ic_launcher_foreground";
        string tinted = layers.Monochrome is null ? string.Empty : """

                <monochrome android:drawable="@mipmap/ic_launcher_monochrome" />
            """;
        string adaptive = Directory.CreateDirectory(Path.Combine(res, "mipmap-anydpi-v26")).FullName;
        File.WriteAllText(Path.Combine(adaptive, "ic_launcher.xml"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <!-- The game's adaptive icon, as its Player says: written by a build. -->
            <adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">
                <background android:drawable="{backgroundDrawable}" />
                <foreground android:drawable="{foregroundDrawable}" />{tinted}
            </adaptive-icon>

            """);
        return res;
    }

    /// <summary>A build is over: said in the log, kept, and told to whoever listens.</summary>
    private void Land(GameBuilt built)
    {
        _folder = null;
        _stopAsked = false;
        _clock.Stop();
        built = built with { Took = _clock.Elapsed };
        Last = built;

        if (built.Succeeded)
        {
            // A desktop's packs are beside its executable; an app's and a package's, inside them.
            bool beside = built.Executable is { } executable && File.Exists(Path.Combine(Path.GetDirectoryName(executable)!, Pack.Main));
            Log.Write(LogSeverity.Info, Source, beside ? $"built {built.Executable}, and its pack beside it" : $"built {built.Executable}, its pack inside it");
            if (built.Modules is { } modules)
            {
                Log.Write(LogSeverity.Info, Source, EngineModules.Told(_name, modules));
            }
        }
        else if (built.Errors is [Stopped])
        {
            // A build stopped is the person's own doing, no fault.
            Log.Write(LogSeverity.Info, Source, $"{built.Folder} was not built: {Stopped}");
        }
        else
        {
            Log.Write(LogSeverity.Error, Source, $"{built.Folder} was not built: {string.Join("; ", built.Errors)}");
        }

        foreach (string note in built.Notes)
        {
            Log.Write(LogSeverity.Warning, Source, note);
        }

        Built?.Invoke(built);
    }
}

/// <summary>Finds Android's tools: where they are, or null with what is missing; see <see cref="AndroidBuildSupport.Find(out IReadOnlyList{string})"/>.</summary>
public delegate AndroidTools? AndroidToolsFinder(out IReadOnlyList<string> missing);

/// <summary>The app an Android build makes, as the game's Player says, and the tools it is built with: see <see cref="GameBuilder.AndroidOf"/>.</summary>
/// <param name="Tools">Where the SDK, the NDK, Java and Gradle are.</param>
/// <param name="Package">Its package name, <c>net.example.game</c>.</param>
/// <param name="Version">Its version as a player sees it, <c>1.2.0</c>.</param>
/// <param name="VersionCode">Its version as Android compares them, a whole number each release raises.</param>
/// <param name="Orientation">Which way it is held, as its manifest says it: <c>sensorLandscape</c>, <c>sensorPortrait</c>, <c>fullUser</c>.</param>
/// <param name="Fullscreen">Whether it hides the status and navigation bars.</param>
/// <param name="AppBundle">Whether it is made an App Bundle, which Google Play takes, rather than an APK.</param>
/// <param name="Key">The release key it is signed with; null for this computer's debug key.</param>
/// <param name="Icons">Its adaptive icon's resources, the <c>res</c> folder <see cref="GameBuilder.AndroidIcons"/> wrote; null for Android's own icon.</param>
/// <param name="X64">Whether it is built for x86-64 as well as for 64-bit ARM.</param>
/// <param name="Filled">Its packages' files naming the project's settings, filled: the folder <see cref="AndroidPackageFiles.Write"/> wrote; null where none name any.</param>
public sealed record AndroidChoice(AndroidTools Tools, string Package, string Version, int VersionCode, string Orientation, bool Fullscreen, bool AppBundle = false, AndroidKey? Key = null, string? Icons = null, bool X64 = false, string? Filled = null)
{
    /// <summary>What the build makes: <c>Orbit.aab</c> for an App Bundle, <c>Orbit.apk</c> otherwise.</summary>
    /// <param name="folder">Where it is built.</param>
    /// <param name="name">What it is called, without an extension.</param>
    public string Built(string folder, string name) =>
        AppBundle ? Path.Combine(folder, name + ".aab") : GamePlatform.Android.Built(folder, name);

    /// <summary>
    /// What an app's manifest calls an orientation: on its side or upright either way round, turned
    /// as the device is; or any way, unless the device's owner has locked it.
    /// </summary>
    public static string ManifestOrientation(ScreenOrientation orientation) => orientation switch
    {
        ScreenOrientation.Portrait => "sensorPortrait",
        ScreenOrientation.Auto => "fullUser",
        _ => "sensorLandscape",
    };
}

/// <summary>The app an iOS build makes, as the game's Player says, and the Xcode it is built with: see <see cref="GameBuilder.IOSOf"/>.</summary>
/// <param name="Tools">The Xcode it is built with.</param>
/// <param name="Simulator">Whether it is for the Simulator on this Mac, which needs no team to sign it, rather than for an iPhone or an iPad.</param>
/// <param name="BundleIdentifier">Its bundle identifier, <c>net.example.game</c>.</param>
/// <param name="Orientation">Which way it is held.</param>
/// <param name="StatusBarHidden">Whether iOS's status bar is hidden over it.</param>
/// <param name="Team">The Apple Developer team it is signed for, for a device; null for the Simulator, which needs none.</param>
public sealed record IOSChoice(IOSTools Tools, bool Simulator, string BundleIdentifier, ScreenOrientation Orientation, bool StatusBarHidden, string? Team = null)
{
    /// <summary>What it is signed with for a device, found or made as the build goes; null for the Simulator, and before.</summary>
    public IOSSigned? Signed { get; init; }

    /// <summary>
    /// The plist of the entitlements a build for the Simulator links into its executable, as Xcode
    /// does (<see cref="IOSSigning.SimulatorEntitlements"/>); null for a device's, which is signed
    /// with them, and before.
    /// </summary>
    public string? Entitlements { get; init; }

    /// <summary>Whether it is made for App Store Connect, an <c>.ipa</c> Xcode signs for the App Store, rather than an app to install.</summary>
    public bool AppStore { get; init; }

    /// <summary>Its build number, <c>CFBundleVersion</c>, as Player says: 1 unless it says another.</summary>
    public int BuildNumber { get; init; } = 1;

    /// <summary>The App Store Connect API key Xcode signs it for the App Store and sends it with; null for the Apple Account signed in to Xcode.</summary>
    public AppStoreConnectKey? ApiKey { get; init; }

    /// <summary>What its <c>Info.plist</c> says of the Xcode and the Mac that built it; null where they could not be read, which a build for App Store Connect is refused for.</summary>
    public XcodeToolchain? Toolchain { get; init; }

    /// <summary>The .NET runtime its C# is compiled for: <c>iossimulator-arm64</c>, or a device's, <c>ios-arm64</c>.</summary>
    public string Runtime => Simulator ? "iossimulator-arm64" : GamePlatform.IOS.Runtime;

    /// <summary>What Apple's SDKs call the platform it is for: <c>iphonesimulator</c>, or a device's, <c>iphoneos</c>.</summary>
    public string SdkName => Simulator ? "iphonesimulator" : "iphoneos";
}

/// <summary>
/// The page a web build plays a game on, as its Player says: <see cref="Page"/> one of the engine's
/// templates, <c>minimal</c>, <c>branded</c>, <c>framed</c>, <c>click</c>, or <c>own</c>, the game's
/// <c>web/index.html</c>; its background and accent, <c>#rrggbb</c>; whether it says what the game
/// was made with; and its icon's file, or none.
/// </summary>
public sealed record WebPageChoice(string Page, string Background, string Accent, bool Badge, string? Icon)
{
    /// <summary>A new game's page: Branded, in the engine's colors, its badge on, no icon.</summary>
    public static WebPageChoice Default { get; } = new("branded", PlayerSettings.DefaultWebBackground, PlayerSettings.DefaultWebAccent, true, null);
}
