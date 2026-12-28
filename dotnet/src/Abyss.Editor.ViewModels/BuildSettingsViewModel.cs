using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A row of the Build Settings window's scene list.</summary>
/// <param name="Path">The scene, by its path under the assets now - where it was moved to, if it was.</param>
/// <param name="Guid">Its identity.</param>
/// <param name="Enabled">Whether it is ticked: in the build.</param>
/// <param name="Index">Its place among the ticked scenes, which a game loads it by; null for one unticked.</param>
/// <param name="Missing">Whether its file is nowhere, so a build cannot hold it.</param>
public sealed record BuildSceneRow(string Path, AssetGuid Guid, bool Enabled, int? Index, bool Missing)
{
    /// <summary>For one unticked, why a build packs it all the same; null where it does not.</summary>
    public ReachedScene? Packed { get; init; }
}

/// <summary>
/// File > Build Settings: the game's Build Profiles, the scenes in its build, of which it opens the
/// first, and Build and Build And Run, building the profile shown into its own folder,
/// <c>builds/win64</c>, as <see cref="GameBuilder"/> does.
/// </summary>
/// <remarks>
/// <para>
/// The list is <c>settings/build.json</c>, read when the window opens and written on every change, as
/// a material file is written while edited. Each scene is shown and written at its current path, with
/// its identity, so a moved scene stays the same entry.
/// </para>
/// <para>
/// The profiles are the game's own once it changes them - adds one, copies or deletes one, renames
/// one, gives one symbols or another option - and one for each platform until then
/// (<see cref="BuildProfiles"/>). One is shown, which Build builds; one is picked on this computer
/// (<see cref="Active"/>), whose symbols the editor compiles the game with.
/// </para>
/// <para>
/// Scenes are added by dropping them from the Project panel where they should go, or with the scenes
/// open in the hierarchy, at the end; only <c>.scene</c> files, each once. They can be ticked and
/// unticked, dragged to another place and removed. The list is the game's, which every profile builds,
/// unless the profile shown overrides it with its own (<see cref="OverrideScenes"/>).
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class BuildSettingsViewModel
{
    private const string Source = "build";

    private readonly ProjectViewModel _project;
    private readonly GameBuilder _builder;
    private readonly PackBuilder _pack;
    private BuildSettings _settings = new();
    private List<BuildProfile> _profiles = BuildProfiles.Defaults();
    private BuildProfile _shown;
    private BuildProfile _active;

    /// <summary>The game whose picked profile was last kept: one opened since is compiled as it opens, not again for its profile.</summary>
    private string _keptFor = string.Empty;
    private bool _andRun;
    private GameBuilt? _ended;
    private bool? _webSupport;
    private AndroidInstallPlan? _androidPlan;
    private Task<string>? _androidLicense;
    private bool _androidLicenseAccepted;
    private IReadOnlyList<string>? _androidMissing;
    private IReadOnlyList<string>? _iosMissing;
    private GamePlatform? _installingFor;
    private Task? _installing;
    private CancellationTokenSource? _stopInstalling;
    private volatile WebBuildSupportProgress? _installProgress;
    private IReadOnlyList<ReachedScene> _reached = [];
    private Task<IReadOnlyList<ReachedScene>>? _reaching;
    private bool _reachStale = true;

    /// <param name="project">The game whose build it is.</param>
    /// <param name="builder">What builds it.</param>
    /// <param name="pack">What builds its pack, which says how far along it is.</param>
    public BuildSettingsViewModel(ProjectViewModel project, GameBuilder builder, PackBuilder pack)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(pack);

        _project = project;
        _builder = builder;
        _pack = pack;
        _builder.Built += Ended;
        _active = BuildProfiles.Picked(_profiles, null)!;
        _shown = _active;
        Publishing = new PublishingViewModel(() => _project.Home, () => _shown, () => Save(profiles: true));
    }

    /// <summary>The Publishing of the profile shown: the keys its Android and iOS builds are signed and published with.</summary>
    public PublishingViewModel Publishing { get; }

    /// <summary>The game's Build Profiles, in Build Settings' order: its own once it changed them, else one for each platform.</summary>
    public IReadOnlyList<BuildProfile> Profiles => _profiles;

    /// <summary>The profile the window shows, which Build builds: the one picked on this computer until another is shown.</summary>
    public BuildProfile Shown => _shown;

    /// <summary>
    /// The profile picked on this computer, from the toolbar: the editor compiles the game with its
    /// symbols, and it is what the window shows as it opens. Kept in the project's cache.
    /// </summary>
    public BuildProfile Active => _active;

    /// <summary>Raised when the profile picked or its symbols changed, with it: the game is compiled again with them.</summary>
    public event Action<BuildProfile>? ActiveChanged;

    /// <summary>Shows a profile of <see cref="Profiles"/>, which Build then builds.</summary>
    public void Show(BuildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (_profiles.Contains(profile) && profile != _shown)
        {
            _shown = profile;

            // Its scenes may be its own: another list, packing others.
            Picked = null;
            _reachStale = true;
            Rows();
        }
    }

    /// <summary>
    /// Whether the profile shown builds scenes of its own, the list shown, in place of the game's: Override Scenes.
    /// Turned on, its list starts as the game's; turned off, its own is dropped. Written at once.
    /// </summary>
    public bool OverrideScenes
    {
        get => _shown.Scenes is not null;
        set
        {
            if (value == OverrideScenes)
            {
                return;
            }

            _shown.Scenes = value ? [.. _settings.Scenes] : null;
            Picked = null;
            Save(profiles: true);
        }
    }

    /// <summary>Writes the profiles, one of which changed elsewhere - its fields of Player, on Player's page - and shows them again.</summary>
    public void ProfileChanged() => Save(profiles: true);

    /// <summary>The scenes the list shows and changes: the profile shown's own, or the game's.</summary>
    private List<BuildScene> Listed => _shown.Scenes ?? _settings.Scenes;

    /// <summary>Picks a profile of <see cref="Profiles"/> on this computer: kept, and the game compiled again with its symbols where they differ.</summary>
    public void Activate(BuildProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (!_profiles.Contains(profile) || profile == _active)
        {
            return;
        }

        bool recompile = !profile.Defines.SequenceEqual(_active.Defines);
        _active = profile;
        KeepActive(recompile);
    }

    /// <summary>Adds a profile for <paramref name="platform"/>, after its others, and shows it: its id and name the platform's, numbered where taken.</summary>
    public BuildProfile AddProfile(GamePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(platform);

        var added = new BuildProfile(BuildProfiles.FreeId(_profiles, platform.Folder), BuildProfiles.FreeName(_profiles, platform.Name), platform.Name);
        int last = _profiles.FindLastIndex(profile => BuildProfiles.PlatformOf(profile) == platform);
        _profiles.Insert(last < 0 ? _profiles.Count : last + 1, added);
        _shown = added;
        Save(profiles: true);
        return added;
    }

    /// <summary>Copies the profile shown, with everything it says, under the next free id and name, after it, and shows the copy.</summary>
    public BuildProfile Duplicate()
    {
        BuildProfile copy = _shown.Copy(BuildProfiles.FreeId(_profiles, _shown.Id), BuildProfiles.FreeName(_profiles, _shown.Name));
        _profiles.Insert(_profiles.IndexOf(_shown) + 1, copy);
        _shown = copy;
        Save(profiles: true);
        return copy;
    }

    /// <summary>Whether the profile shown can be deleted: not the last one, as a game with none builds nothing.</summary>
    public bool CanDelete => _profiles.Count > 1;

    /// <summary>Deletes the profile shown and shows the one after it, or before; where it was the one picked, the editor picks another.</summary>
    public void Delete()
    {
        if (!CanDelete)
        {
            return;
        }

        int at = _profiles.IndexOf(_shown);
        BuildProfile deleted = _shown;
        _profiles.RemoveAt(at);
        _shown = _profiles[Math.Min(at, _profiles.Count - 1)];
        Save(profiles: true);
        PackagesFollow(deleted.Id, null);
        if (deleted == _active)
        {
            bool recompile = !deleted.Defines.SequenceEqual(BuildProfiles.Picked(_profiles, null)!.Defines);
            _active = BuildProfiles.Picked(_profiles, null)!;
            KeepActive(recompile);
        }
    }

    /// <summary>Renames the profile shown, the name trimmed; why it cannot be, where it cannot, and nothing changed.</summary>
    public string? Rename(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (BuildProfiles.WhyNotName(_profiles, _shown, name) is { } refused)
        {
            return refused;
        }

        if (_shown.Name != name.Trim())
        {
            _shown.Name = name.Trim();
            Save(profiles: true);
        }

        return null;
    }

    /// <summary>
    /// Gives the profile shown another id, which its builds' folder and the command line then know it by;
    /// why it cannot be, where it cannot, and nothing changed.
    /// </summary>
    public string? ChangeId(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        if (BuildProfiles.WhyNotId(_profiles, _shown, id) is { } refused)
        {
            return refused;
        }

        if (_shown.Id != id)
        {
            string was = _shown.Id;
            _shown.Id = id;
            Save(profiles: true);
            PackagesFollow(was, id);
            if (_shown == _active)
            {
                KeepActive(recompile: false);
            }
        }

        return null;
    }

    /// <summary>
    /// Adds a symbol a profile compiles the game with: <paramref name="to"/>, one of <see cref="Profiles"/>, or the
    /// one shown; why it cannot be, where it cannot.
    /// </summary>
    public string? AddDefine(string symbol, BuildProfile? to = null)
    {
        ArgumentNullException.ThrowIfNull(symbol);

        BuildProfile profile = to is not null && _profiles.Contains(to) ? to : _shown;
        string trimmed = symbol.Trim();
        if (!BuildProfile.IsDefine(trimmed))
        {
            return "A symbol is a letter or an underscore, then letters, digits and underscores";
        }

        if (profile.Defines.Contains(trimmed))
        {
            return $"{profile.Name} has {trimmed} already";
        }

        profile.Defines.Add(trimmed);
        DefinesChanged(profile);
        return null;
    }

    /// <summary>Takes a symbol out of the profile shown.</summary>
    public void RemoveDefine(string symbol)
    {
        if (_shown.Defines.Remove(symbol))
        {
            DefinesChanged(_shown);
        }
    }

    /// <summary>A profile has other symbols: written, and the game compiled again where it is the one picked.</summary>
    private void DefinesChanged(BuildProfile profile)
    {
        Save(profiles: true);
        if (profile == _active)
        {
            KeepActive(recompile: true);
        }
    }

    /// <summary>
    /// The game's packages follow a profile's id changing, or the profile deleted where <paramref name="now"/> is null:
    /// each put into its builds is put into them by its new id, or no longer (<see cref="PackageList.RenameProfile"/>).
    /// </summary>
    private void PackagesFollow(string was, string? now)
    {
        if (_project.Home.Length == 0)
        {
            return;
        }

        try
        {
            PackageList.RenameProfile(_project.Home, was, now);
        }
        catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"the packages put into {was}'s builds could not follow it: {refused.Message}");
        }
    }

    /// <summary>Keeps the profile picked in the project's cache, and says so where the game is to be compiled again.</summary>
    private void KeepActive(bool recompile)
    {
        if (_project.Home.Length > 0 && BuildProfiles.Keep(_project.Home, _active) is { } problem)
        {
            Log.Write(LogSeverity.Warning, Source, problem);
        }

        if (recompile)
        {
            ActiveChanged?.Invoke(_active);
        }
    }

    /// <summary>The scenes in a build of the profile shown, in its order: its own where it overrides them, else the game's.</summary>
    public IReadOnlyList<BuildSceneRow> Scenes { get; private set; } = [];

    /// <summary>
    /// The scenes a build packs that the list does not hold, each with why - the file that names it,
    /// or the group that holds it - as <see cref="Reach"/> last worked them out: none before it has.
    /// </summary>
    public IReadOnlyList<ReachedScene> Reached { get; private set; } = [];

    /// <summary>The row picked, which Delete takes out; null for none.</summary>
    public int? Picked { get; set; }

    /// <summary>Why the settings could not be read, which leaves them as they are on the disk; null when they were.</summary>
    public string? Problem { get; private set; }

    /// <summary>Whether a game is open to be built.</summary>
    public bool HasGame => _project.Home.Length > 0 && _builder.Publisher is not null;

    /// <summary>
    /// Whether Build and Build And Run can start one: a game open, nothing being built, no file being
    /// imported by an importer of the game's or a package's, whose import a build packs, and the
    /// platform shown one the editor builds for - the builder's, or another this system builds, the
    /// web on Windows and Linux - with what it needs installed.
    /// </summary>
    public bool CanBuild => CannotBuild is null;

    /// <summary>Why Build cannot start one now - <c>A build is under way</c> - as its tooltip says it; null where it can (<see cref="CanBuild"/>).</summary>
    public string? CannotBuild =>
        WhyNot
        ?? (!HasGame ? "No game is open: the editor's own scene has nothing to build"
        : _builder.Busy ? "A build is under way"
        : _pack.Busy ? "The packs are being built"
        : _project.Files?.Busy == true ? "Files are being imported, and a build packs what they import"
        : NeedsWebBuildSupport ? "Building for the web needs Web Build Support: install it first"
        : AndroidMissing.Count > 0 ? $"Building for Android needs {string.Join("; ", AndroidMissing)}"
        : IOSMissing.Count > 0 ? $"Building for iOS needs, on this Mac, {string.Join("; ", IOSMissing)}"
        : Unsettled());

    /// <summary>
    /// Why this editor cannot build the profile shown - <c>Building for macOS needs the editor running on a
    /// Mac</c>, or a platform it does not know - or null where it can: the builder's own platform, or
    /// another this system builds.
    /// </summary>
    public string? WhyNot => BuildProfiles.PlatformOf(_shown) is { } platform
        ? platform == _builder.Platform ? null : platform.WhyNot
        : $"This editor builds for no platform called {_shown.Platform}";

    /// <summary>What problems in Project Settings keep Build waiting, as one line, which the window shows; null for none. The editor's to set.</summary>
    public Func<string?> Unsettled { get; set; } = static () => null;

    /// <summary>Whether the platform shown is the web and the tools a web build needs are not installed: Install Web Build Support first.</summary>
    public bool NeedsWebBuildSupport => Platform.InBrowser && !(_webSupport ??= WebBuildSupportInstalled());

    /// <summary>Whether Web Build Support's tools are on this computer: <see cref="WebBuildSupport.Installed"/> unless a test says; asked as the window opens and once Install ends.</summary>
    public Func<bool> WebBuildSupportInstalled { get; set; } = () => WebBuildSupport.Installed;

    /// <summary>What Install Web Build Support runs: <see cref="WebBuildSupport.Install(IProgress{WebBuildSupportProgress}?, CancellationToken)"/> unless a test says.</summary>
    public Func<IProgress<WebBuildSupportProgress>, CancellationToken, Task> WebBuildSupportInstaller { get; set; } = WebBuildSupport.Install;

    /// <summary>Whether Install Web Build Support is under way.</summary>
    public bool InstallingWebBuildSupport => _installing is not null && _installingFor == GamePlatform.Web;

    /// <summary>How far Install Web Build Support has come while it is under way: what it is doing, and how much has come.</summary>
    public WebBuildSupportProgress? WebBuildSupportProgress => InstallingWebBuildSupport ? _installProgress : null;

    /// <summary>Why the last Install Web Build Support did not install it; null while none has failed.</summary>
    public string? WebBuildSupportProblem { get; private set; }

    /// <summary>
    /// What building for Android lacks on this computer, each as a sentence's end says it - <c>the
    /// Android NDK 27 or newer, which Install Android Build Support installs</c> - while the platform
    /// shown is Android; empty where nothing is, or another platform is shown. Asked as the window
    /// opens and once Install ends.
    /// </summary>
    public IReadOnlyList<string> AndroidMissing => Platform == GamePlatform.Android ? _androidMissing ??= AndroidToolsMissing() : [];

    /// <summary>What <see cref="AndroidMissing"/> asks: <see cref="AndroidBuildSupport.Find(out IReadOnlyList{string})"/>'s list unless a test says.</summary>
    public Func<IReadOnlyList<string>> AndroidToolsMissing { get; set; } = () =>
    {
        AndroidBuildSupport.Find(out IReadOnlyList<string> missing);
        return missing;
    };

    /// <summary>Whether the platform shown is Android and anything Install Android Build Support installs is not here.</summary>
    public bool NeedsAndroidBuildSupport => Platform == GamePlatform.Android && !AndroidPlan.Nothing;

    /// <summary>
    /// What building for iOS lacks on this Mac, each as a sentence's end says it - <c>Xcode, from the
    /// App Store, with its iOS platform</c> - while the platform shown is iOS on a Mac; empty where
    /// nothing is, or another platform is shown, or the editor is not on a Mac, which
    /// <see cref="GamePlatform.WhyNot"/> says. Asked as the window opens.
    /// </summary>
    public IReadOnlyList<string> IOSMissing => Platform == GamePlatform.IOS && Platform.Builds ? _iosMissing ??= IOSToolsMissing() : [];

    /// <summary>What <see cref="IOSMissing"/> asks: <see cref="IOSBuildSupport.Find(out IReadOnlyList{string})"/>'s list unless a test says.</summary>
    public Func<IReadOnlyList<string>> IOSToolsMissing { get; set; } = () =>
    {
        IOSBuildSupport.Find(out IReadOnlyList<string> missing);
        return missing;
    };

    /// <summary>What Install Android Build Support would install on this computer: asked as the window opens and once Install ends.</summary>
    public AndroidInstallPlan AndroidPlan => _androidPlan ??= AndroidPlanner();

    /// <summary>What <see cref="AndroidPlan"/> asks: <see cref="AndroidBuildSupport.Plan()"/> unless a test says.</summary>
    public Func<AndroidInstallPlan> AndroidPlanner { get; set; } = AndroidBuildSupport.Plan;

    /// <summary>
    /// What Install Android Build Support runs, told whether Google's SDK license was accepted:
    /// <see cref="AndroidBuildSupport.Install(bool, IProgress{WebBuildSupportProgress}?, CancellationToken)"/> unless a test says.
    /// </summary>
    public Func<bool, IProgress<WebBuildSupportProgress>, CancellationToken, Task> AndroidBuildSupportInstaller { get; set; } = AndroidBuildSupport.Install;

    /// <summary>What reads Google's SDK license: <see cref="AndroidBuildSupport.SdkLicenseText(CancellationToken)"/> unless a test says.</summary>
    public Func<CancellationToken, Task<string>> AndroidLicenseReader { get; set; } = AndroidBuildSupport.SdkLicenseText;

    /// <summary>Whether Google's SDK license is shown to be read and accepted, as Install installs the SDK only once it is.</summary>
    public bool AndroidLicenseShown { get; private set; }

    /// <summary>The license's text once it has been read; null while it is being, or where it could not be.</summary>
    public string? AndroidLicense => _androidLicense is { IsCompletedSuccessfully: true } read ? read.Result : null;

    /// <summary>Why the license could not be read; null where it was, or is being.</summary>
    public string? AndroidLicenseProblem => _androidLicense is { IsFaulted: true } failed ? failed.Exception?.InnerException?.Message ?? "it could not be read" : null;

    /// <summary>Whether Install Android Build Support is under way.</summary>
    public bool InstallingAndroidBuildSupport => _installing is not null && _installingFor == GamePlatform.Android;

    /// <summary>How far Install Android Build Support has come while it is under way.</summary>
    public WebBuildSupportProgress? AndroidBuildSupportProgress => InstallingAndroidBuildSupport ? _installProgress : null;

    /// <summary>Why the last Install Android Build Support did not install it; null while none has failed.</summary>
    public string? AndroidBuildSupportProblem { get; private set; }

    /// <summary>Where a build of the profile shown goes, as the window shows it: <c>builds/win64</c>.</summary>
    public string Destination => $"{GameBuilder.BuildsFolder}/{_shown.Id}";

    /// <summary>The platform of the profile shown; the editor's own for one of a platform it does not know, which it does not build (<see cref="WhyNot"/>).</summary>
    public GamePlatform Platform => BuildProfiles.PlatformOf(_shown) ?? GamePlatform.Host;

    /// <summary>
    /// What the build under way is doing - <c>Building pack 9 of 14 · scenes/orbit.scene</c>, then
    /// <c>Building the player · 0:42</c> - and null while none is.
    /// </summary>
    public string? Working
    {
        get
        {
            if (!_builder.Busy)
            {
                return null;
            }

            // The executable's build says how long it has taken itself.
            if (_builder.Publishing)
            {
                return _builder.Status;
            }

            return _pack.Status ?? "Building pack";
        }
    }

    /// <summary>What the pointer resting on the build's progress is told while the executable is built - <see cref="PlayerTakesMinutes"/> - and null otherwise.</summary>
    /// <remarks>
    /// Minutes, since the game is linked with the engine compiled for a player, which is compiled
    /// again whenever the engine has changed. Apart from <see cref="Working"/>, whose line has room
    /// for little more than the game's name and the time.
    /// </remarks>
    public string? WorkingTooltip => _builder.Publishing ? PlayerTakesMinutes : null;

    /// <summary>What <see cref="WorkingTooltip"/> says while the executable is built.</summary>
    public const string PlayerTakesMinutes = "The first build after the engine changes compiles it too, which takes minutes";

    /// <summary>How far along the pack is, from nothing to all of it; null while the executable is built, which has no count.</summary>
    public float? Fraction => _builder.Publishing ? null : _pack.Progress;

    /// <summary>How the last build this window started ended - <c>Built builds/win64/Orbit.exe in 1:31</c> - or null before one has.</summary>
    public string? Outcome
    {
        get
        {
            if (_ended is not { } ended)
            {
                return null;
            }

            if (ended.Errors is [GameBuilder.Stopped])
            {
                return $"Stopped after {(int)ended.Took.TotalMinutes}:{ended.Took.Seconds:00}";
            }

            if (!ended.Succeeded)
            {
                return $"Not built: {ended.Errors.FirstOrDefault() ?? "it stopped"}";
            }

            // And how much it has to say beside it, which the Logs say whole: a NuGet package NativeAOT
            // cannot vouch for, notices not written.
            string shown = Path.GetRelativePath(_project.Home, ended.Executable!).Replace('\\', '/');
            string notes = ended.Notes.Count switch
            {
                0 => string.Empty,
                1 => " · a note in the Logs",
                int count => $" · {count} notes in the Logs",
            };
            return $"Built {shown} in {(int)ended.Took.TotalMinutes}:{ended.Took.Seconds:00}{notes}";
        }
    }

    /// <summary>Whether the last build this window started was built.</summary>
    public bool Succeeded => _ended?.Succeeded == true;

    /// <summary>Raised to show a file or a folder in the platform's file manager, with its whole path.</summary>
    public event Action<string>? RevealRequested;

    /// <summary>Raised to start a built game, with its build: what Build And Run does once it is built.</summary>
    public event Action<GameBuilt>? RunRequested;

    /// <summary>Reads the game's settings again, as the window opens, and asks again whether Web Build Support, Android's tools and Xcode are installed.</summary>
    public void Reload()
    {
        Problem = null;
        Picked = null;
        _webSupport = null;
        _androidPlan = null;
        _androidMissing = null;
        _iosMissing = null;
        _reachStale = true;

        string shown = _shown.Id;
        BuildProfile before = _active;
        if (_project.Home.Length == 0)
        {
            _settings = new BuildSettings();
        }
        else
        {
            try
            {
                _settings = BuildSettings.Read(_project.Home);
            }
            catch (Exception unread) when (unread is FormatException or IOException)
            {
                Problem = $"{BuildSettings.PathName} could not be read, so it is left as it is: {unread.Message}";
                _settings = new BuildSettings();
            }
        }

        // The profile picked is the one kept, read again as the game's list may have changed under it, as a
        // teammate's change pulled does; the game is compiled again where its symbols are not those it had.
        _profiles = BuildProfiles.Of(_settings);
        _active = BuildProfiles.Picked(_profiles, _project.Home.Length > 0 ? BuildProfiles.KeptIn(_project.Home) : null)!;
        _shown = _profiles.Find(profile => profile.Id == shown) ?? _active;
        if (_project.Home.Length > 0)
        {
            KeepActive(recompile: _keptFor == _project.Home && !_active.Defines.SequenceEqual(before.Defines));
            _keptFor = _project.Home;
        }

        Rows();
    }

    /// <summary>
    /// Whether the profile shown's builds carry the Profiler, which Build And Run connects to the
    /// editor's; without it nothing of the Profiler is in them. Written at once.
    /// </summary>
    public bool Profiler
    {
        get => _shown.Profiler;
        set
        {
            if (_shown.Profiler != value)
            {
                _shown.Profiler = value;
                Save(profiles: true);
            }
        }
    }

    /// <summary>
    /// Whether a build for Android makes an App Bundle, which Google Play takes, rather than an APK;
    /// Build And Run makes an APK whatever it says. Written at once.
    /// </summary>
    public bool AndroidAppBundle
    {
        get => _shown.AndroidAppBundle;
        set
        {
            if (_shown.AndroidAppBundle != value)
            {
                _shown.AndroidAppBundle = value;
                Save(profiles: true);
            }
        }
    }

    /// <summary>
    /// Whether an App Bundle is uploaded to Google Play once it is made, with the profile's Google Play key, and Player's
    /// version code raised after; only with <see cref="AndroidAppBundle"/>. Written at once.
    /// </summary>
    public bool AndroidUpload
    {
        get => _shown.AndroidUpload;
        set
        {
            if (_shown.AndroidUpload != value)
            {
                _shown.AndroidUpload = value;
                Save(profiles: true);
            }
        }
    }

    /// <summary>What Google Play Console calls a track: <c>alpha</c> is Closed testing, <c>beta</c> Open testing.</summary>
    public static string TrackName(string track) => track switch
    {
        "alpha" => "Closed testing",
        "beta" => "Open testing",
        "production" => "Production",
        _ => "Internal testing",
    };

    /// <summary>The Google Play track an upload goes to, one of <see cref="BuildSettings.AndroidTracks"/>. Written at once.</summary>
    public string AndroidTrack
    {
        get => _shown.AndroidTrack;
        set
        {
            if (_shown.AndroidTrack != value && BuildSettings.AndroidTracks.Contains(value))
            {
                _shown.AndroidTrack = value;
                Save(profiles: true);
            }
        }
    }

    /// <summary>
    /// Whether a build for iOS is for an iPhone or an iPad, signed for the profile's team, rather than for
    /// the Simulator; Build And Run installs it on the one plugged in. Written at once.
    /// </summary>
    public bool IOSDevice
    {
        get => _shown.IOSDevice;
        set
        {
            if (_shown.IOSDevice != value)
            {
                _shown.IOSDevice = value;
                Save(profiles: true);
            }
        }
    }

    /// <summary>
    /// Whether Build makes an iOS game an <c>.ipa</c> for App Store Connect, signed for the App Store,
    /// rather than an app to install; Build And Run makes an app whatever it says. Written at once.
    /// </summary>
    public bool IOSAppStore
    {
        get => _shown.IOSAppStore;
        set
        {
            if (_shown.IOSAppStore != value)
            {
                _shown.IOSAppStore = value;
                Save(profiles: true);
            }
        }
    }

    /// <summary>Whether a build for App Store Connect is sent there once it is made, Player's build number raised after; only with <see cref="IOSAppStore"/>. Written at once.</summary>
    public bool IOSUpload
    {
        get => _shown.IOSUpload;
        set
        {
            if (_shown.IOSUpload != value)
            {
                _shown.IOSUpload = value;
                Save(profiles: true);
            }
        }
    }

    /// <summary>Ticks a scene into the build, or takes it out, keeping its place in the list.</summary>
    public void Toggle(int at)
    {
        if (at < 0 || at >= Listed.Count)
        {
            return;
        }

        BuildScene scene = Listed[at];
        Listed[at] = scene with { Enabled = !scene.Enabled };
        Save(profiles: OverrideScenes);
    }

    /// <summary>Moves a scene to another place: before the one at <paramref name="to"/>, or last for the count.</summary>
    public void Move(int from, int to)
    {
        if (from < 0 || from >= Listed.Count || to < 0 || to > Listed.Count || to == from || to == from + 1)
        {
            return;
        }

        BuildScene scene = Listed[from];
        Listed.RemoveAt(from);
        Listed.Insert(to > from ? to - 1 : to, scene);
        Picked = to > from ? to - 1 : to;
        Save(profiles: OverrideScenes);
    }

    /// <summary>Takes a scene out of the list.</summary>
    public void Remove(int at)
    {
        if (at < 0 || at >= Listed.Count)
        {
            return;
        }

        Listed.RemoveAt(at);
        Picked = null;
        Save(profiles: OverrideScenes);
    }

    /// <summary>
    /// Adds scenes, ticked, before the one at <paramref name="at"/> or last: each a path under the
    /// assets or a whole path, and only a <c>.scene</c> the list does not hold already.
    /// </summary>
    /// <returns>How many it added.</returns>
    public int Add(IEnumerable<string> paths, int? at = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        int place = Math.Clamp(at ?? Listed.Count, 0, Listed.Count);
        int added = 0;

        foreach (string given in paths)
        {
            if (Relative(given) is not { } path || !path.EndsWith(Core.Scenes.SceneFile.SceneExtension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            AssetGuid id = _project.Database.IdOf(path);
            if (Listed.Exists(scene => string.Equals(scene.Path, path, StringComparison.OrdinalIgnoreCase) || (id.Known && scene.Guid == id)))
            {
                continue;
            }

            Listed.Insert(place + added, new BuildScene(path, id));
            added++;
        }

        if (added > 0)
        {
            Save(profiles: OverrideScenes);
        }

        return added;
    }

    /// <summary>Starts building the profile shown, into its folder, <c>builds/win64</c>; and, with <paramref name="andRun"/>, starts it once it is built.</summary>
    /// <param name="andRun">Whether to start the game once it is built: Build And Run.</param>
    /// <param name="upload">
    /// Whether an App Bundle or an iOS app goes to the store where the profile says to upload it; false keeps it in
    /// its folder, as an AI agent's build does, since sending a game to its players is the developer's to do.
    /// </param>
    public void Build(bool andRun, bool upload = true)
    {
        if (!CanBuild)
        {
            return;
        }

        _andRun = andRun;
        _ended = null;
        BuildProfile building = _shown.Copy(_shown.Id, _shown.Name);
        bool kept = !upload && (building.AndroidUpload || building.IOSUpload);
        if (kept)
        {
            building.AndroidUpload = false;
            building.IOSUpload = false;
        }

        Log.Write(LogSeverity.Info, Source, $"{(andRun ? "Build And Run" : "Build")}, into {Destination}{(kept ? ", not uploaded" : string.Empty)}");
        _builder.Profile = building;
        _builder.ForRunning = andRun;
        _builder.StartDefault();
    }

    /// <summary>Stops the build under way, its pack or its executable; Build And Run then runs nothing.</summary>
    public void Stop() => _builder.Stop();

    /// <summary>Whether the build under way was told to stop, and has not ended yet.</summary>
    public bool Stopping => _builder.Stopping;

    /// <summary>Whether the last build this window started was stopped before its end.</summary>
    public bool Stopped => _ended?.Errors is [GameBuilder.Stopped];

    /// <summary>
    /// Installs Web Build Support, the tools a web build needs, once for this computer: downloaded
    /// off the interface thread, saying how far it has come (<see cref="WebBuildSupportProgress"/>),
    /// and taken by <see cref="Pump"/> once it ends.
    /// </summary>
    public void InstallWebBuildSupport()
    {
        if (_installing is not null || !NeedsWebBuildSupport)
        {
            return;
        }

        WebBuildSupportProblem = null;
        Log.Write(LogSeverity.Info, Source, $"installing Web Build Support into {WebBuildSupport.Folder}: the WASI SDK, wasm-bindgen and Binaryen, {WebBuildSupport.DownloadSize / 1048576} MB to download");
        Install(GamePlatform.Web, WebBuildSupportInstaller);
    }

    /// <summary>
    /// Installs Android Build Support, what an Android build needs and this computer has not, once
    /// for it: Java, the SDK and its NDK, Gradle, downloaded off the interface thread, and Rust's
    /// Android targets; taken by <see cref="Pump"/> once it ends. Where the SDK is to be installed and
    /// Google's license for it has not been accepted, it shows the license first, and installs once
    /// it is (<see cref="AcceptAndroidLicense"/>).
    /// </summary>
    public void InstallAndroidBuildSupport()
    {
        if (_installing is not null || !NeedsAndroidBuildSupport)
        {
            return;
        }

        AndroidInstallPlan plan = AndroidPlan;
        if (plan.NeedsLicense && !_androidLicenseAccepted)
        {
            AndroidLicenseShown = true;
            if (_androidLicense is null or { IsFaulted: true })
            {
                _androidLicense = AndroidLicenseReader(CancellationToken.None);
            }

            return;
        }

        AndroidBuildSupportProblem = null;
        Log.Write(LogSeverity.Info, Source, $"installing Android Build Support into {AndroidBuildSupport.Folder}: {plan.Says}");
        bool accepted = _androidLicenseAccepted;
        Install(GamePlatform.Android, (progress, stop) => AndroidBuildSupportInstaller(accepted, progress, stop));
    }

    /// <summary>Accepts Google's SDK license as it was shown, and installs: nothing until its text has been read.</summary>
    public void AcceptAndroidLicense()
    {
        if (AndroidLicense is null)
        {
            return;
        }

        _androidLicenseAccepted = true;
        AndroidLicenseShown = false;
        Log.Write(LogSeverity.Info, Source, $"Google's Android SDK license ({AndroidBuildSupport.SdkLicense}) is accepted");
        InstallAndroidBuildSupport();
    }

    /// <summary>Closes the license unaccepted: nothing is installed.</summary>
    public void DeclineAndroidLicense() => AndroidLicenseShown = false;

    /// <summary>Starts an install for a platform off the interface thread, saying how far it has come.</summary>
    private void Install(GamePlatform platform, Func<IProgress<WebBuildSupportProgress>, CancellationToken, Task> install)
    {
        _installProgress = new WebBuildSupportProgress("Starting", 0f);
        _stopInstalling = new CancellationTokenSource();
        _installingFor = platform;
        var told = new Told(said => _installProgress = said);
        CancellationToken stop = _stopInstalling.Token;
        _installing = Task.Run(() => install(told, stop), stop);
    }

    /// <summary>Takes what Install Web Build Support or Install Android Build Support did once it has ended: every frame.</summary>
    public void Pump()
    {
        if (_installing is not { IsCompleted: true } installing)
        {
            return;
        }

        bool android = _installingFor == GamePlatform.Android;
        string name = android ? "Android Build Support" : "Web Build Support";
        _installing = null;
        _installingFor = null;
        _stopInstalling?.Dispose();
        _stopInstalling = null;
        _webSupport = null;
        _androidPlan = null;
        _androidMissing = null;
        if (installing.IsCompletedSuccessfully)
        {
            Log.Write(LogSeverity.Info, Source, $"{name} is installed");
            return;
        }

        string problem = installing.IsCanceled ? $"Install {name} was stopped" : installing.Exception?.InnerException?.Message ?? $"Install {name} stopped";
        if (android)
        {
            AndroidBuildSupportProblem = problem;
        }
        else
        {
            WebBuildSupportProblem = problem;
        }

        Log.Write(LogSeverity.Error, Source, $"{name} was not installed: {problem}");
    }

    /// <summary>Stops the install under way: what closing the editor does. It lands at the next <see cref="Pump"/>.</summary>
    public void StopInstalling() => _stopInstalling?.Cancel();

    /// <summary>Waits for Install Web Build Support under way and takes what it did: what a test does in place of frames.</summary>
    public void Finish()
    {
        try
        {
            _installing?.Wait();
        }
        catch (AggregateException)
        {
            // Said by Pump.
        }

        Pump();
    }

    /// <summary>Shows where builds go in the platform's file manager: the built game, or its folder before there is one.</summary>
    public void Reveal()
    {
        if (_project.Home.Length == 0)
        {
            return;
        }

        string folder = GameBuilder.FolderFor(_project.Home, _shown.Id);
        bool here = _ended is { Executable: { } built } && Path.GetDirectoryName(built) is { } within && Path.GetFullPath(within) == Path.GetFullPath(folder);
        RevealRequested?.Invoke(here && (File.Exists(_ended!.Executable) || Directory.Exists(_ended.Executable)) ? _ended.Executable! : folder);
    }

    /// <summary>A scene's path under the assets, from one under them or a whole path inside them; null for one outside.</summary>
    private string? Relative(string given)
    {
        if (!Path.IsPathRooted(given))
        {
            return given.Replace('\\', '/');
        }

        string root = _project.Root;
        if (root.Length == 0)
        {
            return null;
        }

        string relative = Path.GetRelativePath(root, given);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? null : relative.Replace('\\', '/');
    }

    /// <summary>A build has ended: started again if Build And Run asked for it, and kept to say how it went.</summary>
    private void Ended(GameBuilt built)
    {
        _ended = built;
        if (_andRun && built.Succeeded)
        {
            RunRequested?.Invoke(built);
        }

        _andRun = false;
    }

    /// <summary>
    /// Writes the list, each scene where it is now, and shows it again; with <paramref name="profiles"/>,
    /// the profiles too, which a game that changed one has as its own from then on.
    /// </summary>
    private void Save(bool profiles = false)
    {
        if (Problem is not null || _project.Home.Length == 0)
        {
            Rows();
            return;
        }

        if (profiles)
        {
            _settings.Profiles = _profiles;
        }

        _settings = _settings.Resolved(_project.Database);

        try
        {
            _settings.Write(_project.Home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Error, Source, $"{BuildSettings.PathName} could not be written: {refused.Message}");
        }

        // A scene ticked or unticked changes what the others reach into the build.
        _reachStale = true;
        Rows();
    }

    /// <summary>What a progress said is kept as, from whichever thread says it; <see cref="Progress{T}"/> would post it to another.</summary>
    private sealed class Told(Action<WebBuildSupportProgress> keep) : IProgress<WebBuildSupportProgress>
    {
        public void Report(WebBuildSupportProgress value) => keep(value);
    }

    /// <summary>
    /// The rows, from the settings: each scene where it is now, numbered among those ticked, one
    /// unticked that a build packs all the same saying why; and the scenes a build packs that the list
    /// does not hold.
    /// </summary>
    private void Rows()
    {
        var rows = new List<BuildSceneRow>(Listed.Count);
        int index = 0;
        string root = _project.Root;
        var packed = _reached.ToDictionary(scene => scene.Path, StringComparer.OrdinalIgnoreCase);

        foreach (BuildScene scene in Listed)
        {
            string path = root.Length > 0 ? _project.Database.Resolve(scene.Guid, scene.Path) ?? scene.Path : scene.Path;
            bool missing = root.Length > 0 && !File.Exists(Path.Combine(root, path));
            rows.Add(new BuildSceneRow(path, scene.Guid, scene.Enabled, scene.Enabled ? index++ : null, missing)
            {
                Packed = scene.Enabled ? null : packed.GetValueOrDefault(path),
            });
        }

        Scenes = rows;
        var listed = new HashSet<string>(rows.Select(row => row.Path), StringComparer.OrdinalIgnoreCase);
        Reached = [.. _reached.Where(scene => !listed.Contains(scene.Path))];
    }

    /// <summary>
    /// Works out again what a build packs past the list's ticked scenes where something changed
    /// since - off the interface thread, as <see cref="PackBuilder.ScenesReached"/> lays the packs - and
    /// takes what it worked out: every frame the window is shown.
    /// </summary>
    public void Reach()
    {
        if (_reaching is { IsCompleted: true } done)
        {
            _reaching = null;
            if (done.IsCompletedSuccessfully)
            {
                _reached = done.Result;
                Rows();
            }
        }

        if (_reaching is null && _reachStale && _project.Home.Length > 0)
        {
            _reachStale = false;
            _reaching = _pack.ScenesReached(_shown);
        }
    }

    /// <summary>
    /// Says a file a build's scenes may reach through changed - a scene, a prefab, a data asset, a
    /// sidecar, which says a file's group - so <see cref="Reach"/> works it out again.
    /// </summary>
    public void Stale() => _reachStale = true;

    /// <summary>Waits for what <see cref="Reach"/> started and takes it: what a test does in place of frames.</summary>
    public void FinishReaching()
    {
        Reach();
        try
        {
            _reaching?.Wait();
        }
        catch (AggregateException)
        {
            // Kept as it was: the next change works it out again.
        }

        Reach();
    }
}
