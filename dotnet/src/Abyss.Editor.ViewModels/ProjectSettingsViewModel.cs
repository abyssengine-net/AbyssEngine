using System.Globalization;
using Abyss.Core;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels;

/// <summary>An icon as the editor shows it before a build: made at one size, as the build makes it.</summary>
/// <param name="Size">How many pixels square it is.</param>
/// <param name="Pixels">Its pixels, four bytes each; null when it could not be made.</param>
/// <param name="Problem">Why it could not be made; null when it was.</param>
/// <param name="Version">Which picture this is, new each time one is made, for the panel to know when to show it again.</param>
public sealed record IconPicture(int Size, byte[]? Pixels, string? Problem, int Version);

/// <summary>A platform whose icon is put together of layers: see <see cref="IconLayers"/>.</summary>
public enum LayeredPlatform
{
    /// <summary>macOS, its layers on Apple's plate.</summary>
    Mac,

    /// <summary>Android, its adaptive icon.</summary>
    Android,

    /// <summary>iOS, its layers filling the square it rounds.</summary>
    IOS,
}

/// <summary>One of a layered icon's images.</summary>
public enum IconLayer
{
    /// <summary>The image under the rest, filling the shape.</summary>
    Background,

    /// <summary>The image over the background.</summary>
    Foreground,

    /// <summary>Android's layer a themed launcher tints.</summary>
    Monochrome,
}

/// <summary>
/// Edit > Project Settings: a game's settings by category, Player being the built-in one: the game's
/// name and maker, its version, icon and window, and what its Windows executable says about itself.
/// </summary>
/// <remarks>
/// <para>
/// Player is <c>settings/player.json</c>, read when the window opens and written as each change is
/// finished (a field released, a box ticked, an icon dropped), as Build Settings writes its list.
/// Fields derived from others until someone types their own (the description from the product name,
/// the copyright from the year and the company) show their built value grayed, and emptying the field
/// returns to it.
/// </para>
/// <para>
/// An icon is an image from the assets (PNG, JPEG, BMP or TGA, as for a texture), named by path and
/// identity, so a moved image stays the icon. Each size a Windows executable carries is made from it,
/// unless Override for Windows gives that size its own image, such as one drawn pixel by pixel for 16.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class ProjectSettingsViewModel
{
    /// <summary>The Player category: the game's name, its window, its icon.</summary>
    public const string PlayerCategory = "Player";

    /// <summary>
    /// The Layers category: the project's 32 layers by name (<see cref="LayersViewModel"/>), and
    /// the sorting layers sprites are drawn in, and the axis between two of one
    /// (<see cref="SortingLayersViewModel"/>).
    /// </summary>
    public const string LayersCategory = "Layers";

    /// <summary>The category of the game's input actions, <c>settings/input.json</c>.</summary>
    public const string InputCategory = "Input";

    /// <summary>The category of the game's clock, <c>settings/time.json</c>; see <see cref="TimeSettingsViewModel"/>.</summary>
    public const string TimeCategory = "Time";

    /// <summary>The category of how the editor plays a networked game, <c>settings/multiplayer.json</c>; see <see cref="MultiplayerSettingsViewModel"/>.</summary>
    public const string MultiplayerCategory = "Multiplayer";

    /// <summary>The category of the game's interface as a whole, <c>settings/ui.json</c>; see <see cref="UiSettingsViewModel"/>.</summary>
    public const string UiCategory = "UI";

    /// <summary>The category of the game's languages, <c>settings/localization.json</c>; see <see cref="LocalizationViewModel"/>.</summary>
    public const string LocalizationCategory = "Localization";

    /// <summary>The category of where a built game downloads its add-ons from, <c>settings/addons.json</c>; see <see cref="AddOnSettingsViewModel"/>.</summary>
    public const string AddOnsCategory = "Add-ons";

    /// <summary>The category of the game's shader variants, <c>settings/shader-variants.json</c>; see <see cref="ShaderVariantsPageViewModel"/>.</summary>
    public const string ShaderVariantsCategory = "Shader Variants";

    /// <summary>The category of what keeps the game's history, <c>settings/project.json</c>; see <see cref="VersionControlViewModel"/>.</summary>
    public const string VersionControlCategory = "Version Control";

    /// <summary>The category of the online project the game is linked to, <c>settings/project.json</c>; see <see cref="OnlineProjectViewModel"/>.</summary>
    public const string ServicesCategory = "Services";

    /// <summary>The size the icon is shown at, large, in its slot.</summary>
    public const int SlotSize = 96;

    private const string Source = "settings";

    // Declared before the lists of fields below, whose initializers read it.
    /// <summary>The platforms Player has a tab for, in the order Build Settings lists them.</summary>
    public static IReadOnlyList<GamePlatform> PlayerPlatforms { get; } =
        [GamePlatform.Windows, GamePlatform.Linux, GamePlatform.Mac, GamePlatform.Web, GamePlatform.Android, GamePlatform.IOS];

    /// <summary>What Player's fields every platform shares are called, which the search finds them by.</summary>
    private static readonly string[] SharedPlayerFields =
    [
        "Company Name", "Product Name", "Identifier", "Version", "Copyright", "Icon", "Default Icon", "Licenses",
        "Third-Party Notices", "Executable", "Optimize For", "Culture Data",
    ];

    /// <summary>The window a desktop game opens, in each desktop platform's tab.</summary>
    private static readonly string[] ResolutionFields = ["Resolution", "Fullscreen Mode", "Default Window Size", "Resizable Window"];

    /// <summary>What each of Player's platform tabs calls its fields, which the search lights it by.</summary>
    private static readonly Dictionary<GamePlatform, string[]> PlatformFields = new()
    {
        [GamePlatform.Windows] = [.. ResolutionFields, "File Description", "Override for Windows"],
        [GamePlatform.Linux] = ResolutionFields,
        [GamePlatform.Mac] = [.. ResolutionFields, "Bundle Identifier", "Icon", "Background", "Background Color", "Foreground"],
        [GamePlatform.Web] = ["Web Page", "Background Color", "Accent Color", "Engine Badge"],
        [GamePlatform.Android] =
        [
            "Package Name", "Version Code", "Orientation", "Hide System Bars", "Anti-Aliasing", "MSAA", "Target Architectures",
            "ARM64", "x86-64", "Icon", "Background",
            "Background Color", "Foreground", "Monochrome",
        ],
        [GamePlatform.IOS] =
        [
            "Bundle Identifier", "Orientation", "Hide Status Bar", "Build Number", "Icon", "Background", "Background Color", "Foreground",
        ],
    };

    /// <summary>What Player's fields are called, which the search finds it by: those every platform shares, then each tab's and its name.</summary>
    private static readonly string[] PlayerFields =
        [.. SharedPlayerFields.Concat(PlayerPlatforms.SelectMany(platform => PlatformFields[platform].Append(platform.Name))).Distinct(StringComparer.Ordinal)];

    /// <summary>What Layers' fields are called, which the search finds it by.</summary>
    private static readonly string[] LayersFields = ["Layer", "User Layer", "Sorting Layer", "Default", "Sort Axis"];

    /// <summary>What Time's fields are called, which the search finds it by.</summary>
    private static readonly string[] TimeFields = ["Fixed Timestep", "Maximum Allowed Timestep", "Time Scale", "Fixed Update", "Physics"];

    /// <summary>What Multiplayer's fields are called, which the search finds it by.</summary>
    private static readonly string[] MultiplayerFields = ["Players in Play", "Connect Automatically", "Simulated Ping", "Simulated Packet Loss", "Lag", "Network", "Host", "Join"];

    /// <summary>What UI's fields are called, which the search finds it by.</summary>
    private static readonly string[] UiFields = ["Theme", "Style Sheet", "Reference Resolution", "Match", "Scale With Screen"];

    /// <summary>What Localization's fields are called, which the search finds it by.</summary>
    private static readonly string[] LocalizationFields = ["Localize This Game", "Language", "Default", "Saved Choice First", "System Language", "Missing Strings", "Notes for Translators", "Translation"];

    /// <summary>What Add-ons' fields are called, which the search finds it by.</summary>
    private static readonly string[] AddOnsFields = ["Content Address", "Check on Start", "Download", "DLC"];

    /// <summary>What the Shader Variants page shows, which the search finds it by.</summary>
    private static readonly string[] ShaderVariantsFields = ["Shader", "Variant", "Switch", "Clear All"];

    /// <summary>What the Version Control page's fields are called, which the search finds it by.</summary>
    private static readonly string[] VersionControlFields = ["Mode", "Git", "None", "Large Files", "Git LFS", "Storage", "Server", "Kept", "Files"];

    private static readonly string[] ServicesFields = ["Online Project", "Id", "New Project", "Owner", "Make Project", "Link", "Unlink"];

    private static readonly string[] InputFields =
    [
        "Action Map", "Action", "Binding", "Priority", "On at Start", "Type", "Path", "Listen", "Dead Zone",
        "Scale", "Invert", "Keyboard", "Mouse", "Gamepad", "Composite",
    ];

    private readonly ProjectViewModel _project;
    private readonly Dictionary<(string Path, int Size), (DateTime Written, IconPicture Picture)> _pictures = [];

    /// <summary>Player as it is shown and changed: its file, or the profile shown's fields over it.</summary>
    private PlayerSettings _player = new();

    /// <summary>Player's file, as read; what the profile shown's fields are laid over.</summary>
    private PlayerSettings _file = new();

    /// <summary>What was shown as it was last read or saved: what a change to a profile's Player is told from.</summary>
    private PlayerSettings _was = new();
    private int _pictured;

    /// <param name="project">The game whose settings they are.</param>
    public ProjectSettingsViewModel(ProjectViewModel project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _project = project;
    }

    /// <summary>Whether a game is open, whose settings these are; the editor's own scene has none.</summary>
    public bool HasGame => _project.Home.Length > 0;

    /// <summary>Why Player could not be read, which leaves its file as it is; null when it was.</summary>
    public string? Problem { get; private set; }

    /// <summary>What the search box holds: the categories shown are those it finds, by their names or their fields'.</summary>
    public string Search
    {
        get => _search;
        set
        {
            _search = value ?? string.Empty;

            // A tab the search finds nothing in gives way to the first that it does.
            if (!Found(PlayerPlatform) && PlayerPlatforms.FirstOrDefault(Found) is { } found)
            {
                PlayerPlatform = found;
            }
        }
    }

    private string _search = string.Empty;

    /// <summary>The platform Build Settings has picked, which Player's tabs open on until one is chosen.</summary>
    public Func<GamePlatform> BuildPlatform { get; set; } = static () => GamePlatform.Host;

    /// <summary>
    /// Player's platform tab shown: Build Settings' platform until one is chosen, then the one chosen while the editor
    /// runs; the profile's own while Player is shown for one (<see cref="ShownProfile"/>).
    /// </summary>
    public GamePlatform PlayerPlatform
    {
        get => ShownProfile is { } profile && BuildProfiles.PlatformOf(profile) is { } platform ? platform : _playerPlatform ?? BuildPlatform();
        set => _playerPlatform = value;
    }

    private GamePlatform? _playerPlatform;

    /// <summary>The game's Build Profiles, which Player can be shown for: Build Settings'. None unless the editor says.</summary>
    public Func<IReadOnlyList<BuildProfile>> Profiles { get; set; } = static () => [];

    /// <summary>Writes the profiles once one's fields of Player changed: Build Settings', which keeps <c>settings/build.json</c>. The editor's to set.</summary>
    public Action ProfileChanged { get; set; } = static () => { };

    /// <summary>
    /// The profile Player is shown for, by its id: what is changed is then its own, the rest Player's; null for Player
    /// itself, which every profile builds. Shown again as it is set.
    /// </summary>
    public string? PlayerProfile
    {
        get => _playerProfile;
        set
        {
            if (value != _playerProfile)
            {
                _playerProfile = value;
                Reload();
            }
        }
    }

    private string? _playerProfile;

    /// <summary>The profile Player is shown for; null for Player itself, or for one no longer listed.</summary>
    public BuildProfile? ShownProfile => _playerProfile is { } id ? Profiles().FirstOrDefault(profile => profile.Id == id) : null;

    /// <summary>Whether the profile shown sets one of <paramref name="fields"/> of its own (<see cref="PlayerField"/>), or a field in a section one names; false for Player itself.</summary>
    public bool Overrides(params ReadOnlySpan<string> fields)
    {
        if (ShownProfile is not { } profile)
        {
            return false;
        }

        foreach (string field in fields)
        {
            if (profile.Player.Has(field))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes <paramref name="fields"/> of the profile shown's own away, leaving Player's, and shows them so; nothing for Player itself.</summary>
    public void Revert(params ReadOnlySpan<string> fields)
    {
        if (Problem is not null || ShownProfile is not { } profile)
        {
            return;
        }

        int taken = 0;
        foreach (string field in fields)
        {
            taken += profile.Player.Remove(field);
        }

        if (taken > 0)
        {
            ProfileChanged();
            Shown();
        }
    }

    /// <summary>Whether the search finds a platform's tab: its name, or what any of its fields is called; false while nothing is searched for.</summary>
    public bool Found(GamePlatform platform) =>
        PlatformFields.TryGetValue(platform, out string[]? fields) && (Found(platform.Name) || fields.Any(Found));

    /// <summary>The pages a game's and its packages' code declare: listed after the engine's own, as a tree.</summary>
    public Func<IEnumerable<DeclaredPage>> Declared { get; set; } = static () => [];

    /// <summary>The declared pages whose pages under them are hidden, by their keys; none at first.</summary>
    private readonly HashSet<string> _folded = new(StringComparer.Ordinal);

    /// <summary>
    /// The rows of the categories' list the search finds, in their order: the engine's own, then those
    /// code declares, each followed by the pages under it, a step further in, unless it is folded.
    /// While searching, a page found is shown with the pages above it, and none is folded.
    /// </summary>
    public IReadOnlyList<SettingsCategory> Rows => Listed(folding: true);

    /// <summary>The categories the search finds, by their keys, in the order of <see cref="Rows"/>: those under a folded page too.</summary>
    public IReadOnlyList<string> Categories => [.. Listed(folding: false).Select(row => row.Key)];

    /// <summary>The category shown, by its key: an engine page's title, or a declared page's file.</summary>
    public string Category { get; set; } = PlayerCategory;

    /// <summary>Whether the pages under the declared page <paramref name="key"/> are hidden.</summary>
    public bool IsFolded(string key) => _folded.Contains(key);

    /// <summary>Hides the pages under the declared page <paramref name="key"/>, or shows them where they are hidden.</summary>
    public void Fold(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!_folded.Add(key))
        {
            _folded.Remove(key);
        }
    }

    /// <summary>The keys of the declared pages under <paramref name="key"/>, and under those, however far down.</summary>
    public IReadOnlyList<string> PagesUnder(string key)
    {
        List<DeclaredPage> pages = [.. Declared()];
        Dictionary<string, string?> above = Above(pages);
        return [.. pages.Where(page => IsUnder(page.Key, key, above)).Select(page => page.Key)];
    }

    /// <summary>The engine's own pages, each by its title and what its fields are called.</summary>
    private static (string Title, IReadOnlyList<string> Fields)[] EnginePages =>
        [(PlayerCategory, PlayerFields), (InputCategory, InputFields), (LayersCategory, LayersFields), (TimeCategory, TimeFields), (MultiplayerCategory, MultiplayerFields), (UiCategory, UiFields), (LocalizationCategory, LocalizationFields), (AddOnsCategory, AddOnsFields), (ShaderVariantsCategory, ShaderVariantsFields), (VersionControlCategory, VersionControlFields), (ServicesCategory, ServicesFields)];

    /// <summary>The rows the search finds; with <paramref name="folding"/>, without those under a folded page.</summary>
    private List<SettingsCategory> Listed(bool folding)
    {
        bool searching = Search.Trim().Length > 0;
        List<SettingsCategory> rows = [.. EnginePages
            .Where(page => !searching || Found(page.Title) || page.Fields.Any(Found))
            .Select(page => new SettingsCategory(page.Title, page.Title, 0, false, false))];

        List<DeclaredPage> pages = [.. Declared()];
        Dictionary<string, string?> above = Above(pages);
        var shown = new HashSet<string>(StringComparer.Ordinal);
        foreach (DeclaredPage page in pages.Where(page => !searching || Found(page.Title) || page.Fields.Any(Found)))
        {
            for (string? at = page.Key; at is not null && shown.Add(at); at = above[at])
            {
            }
        }

        ILookup<string?, DeclaredPage> under = pages
            .Where(page => shown.Contains(page.Key))
            .OrderBy(page => page.Title, StringComparer.OrdinalIgnoreCase)
            .ToLookup(page => above[page.Key], StringComparer.Ordinal);
        void Add(string? parent, int depth)
        {
            foreach (DeclaredPage page in under[parent])
            {
                bool parenting = under[page.Key].Any();
                rows.Add(new SettingsCategory(page.Key, page.Title, depth, parenting, page.Fields.Count == 0));
                if (!folding || searching || !_folded.Contains(page.Key))
                {
                    Add(page.Key, depth + 1);
                }
            }
        }

        Add(null, 0);
        return rows;
    }

    /// <summary>
    /// The page each declared page is under, by their keys: null for one under no page, under a page
    /// that is not declared, or under pages that lead back to it.
    /// </summary>
    private static Dictionary<string, string?> Above(List<DeclaredPage> pages)
    {
        var keys = pages.Select(page => page.Key).ToHashSet(StringComparer.Ordinal);
        var parents = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (DeclaredPage page in pages)
        {
            parents[page.Key] = page.Parent is { } parent && keys.Contains(parent) ? parent : null;
        }

        var above = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (DeclaredPage page in pages)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { page.Key };
            string? at = parents[page.Key];
            while (at is not null && seen.Add(at))
            {
                at = parents[at];
            }

            above[page.Key] = at is null ? parents[page.Key] : null;
        }

        return above;
    }

    private static bool IsUnder(string key, string top, Dictionary<string, string?> above)
    {
        for (string? at = above[key]; at is not null; at = above[at])
        {
            if (at == top)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Who makes the game.</summary>
    public string Company
    {
        get => _player.Company;
        set => _player.Company = value ?? string.Empty;
    }

    /// <summary>What the game is called; empty for its folder's name.</summary>
    public string Product
    {
        get => _player.Product;
        set => _player.Product = value ?? string.Empty;
    }

    /// <summary>What the game is called where Player does not say: its folder's name, grayed in the empty field.</summary>
    public string ProductHint => Path.GetFileName(Path.TrimEndingDirectorySeparator(_project.Home));

    /// <summary>Its version, <c>major.minor.patch</c>.</summary>
    public string Version
    {
        get => _player.Version;
        set => _player.Version = value ?? string.Empty;
    }

    /// <summary>The version as Windows' four numbers, as its file version is written: <c>0.1.0.0</c>.</summary>
    public string FileVersion => string.Join('.', _player.FileVersion);

    /// <summary>The executable's description as it will be built: the one typed, or the product's name.</summary>
    public string Description => _player.DescriptionOr(ExecutableName);

    /// <summary>Whether the description follows the product's name, nobody having typed one.</summary>
    public bool DescriptionFollows => _player.Description is null;

    /// <summary>The executable's copyright as it will be built: the one typed, or "© year" and the company.</summary>
    public string Copyright => _player.CopyrightFor(Year);

    /// <summary>Whether the copyright follows the company, nobody having typed one.</summary>
    public bool CopyrightFollows => _player.Copyright is null;

    /// <summary>What every platform that knows an app by a name of its own knows the game by, as typed; empty until one is.</summary>
    public string Identifier => _player.Identifier ?? string.Empty;

    /// <summary>
    /// What is wrong with the identifier for the platforms following it, for the field to say: each
    /// that refuses it, which can be given a name of its own; null where none does.
    /// </summary>
    public string? IdentifierProblem
    {
        get
        {
            if (_player.Identifier is not { } name)
            {
                return null;
            }

            List<string> refused = [];
            if (_player.MacBundleIdentifier is null && !PlayerSettings.IsBundleIdentifier(name))
            {
                refused.Add("macOS takes letters, digits and hyphens between dots: change it, or give macOS a Bundle Identifier of its own");
            }

            if (_player.AndroidPackage is null && !PlayerSettings.IsAndroidPackage(name))
            {
                refused.Add("Android takes two parts or more between dots, each a letter and then letters, digits or underscores: change it, or give Android a Package Name of its own");
            }

            if (_player.IOSBundleIdentifier is null && !PlayerSettings.IsBundleIdentifier(name))
            {
                refused.Add("iOS takes letters, digits and hyphens between dots: change it, or give iOS a Bundle Identifier of its own");
            }

            return refused.Count == 0 ? null : string.Join(". ", refused);
        }
    }

    /// <summary>The Mac app's bundle identifier as it will be built: the one typed, or the Identifier; empty for neither, which a macOS build asks for.</summary>
    public string BundleIdentifier => _player.EffectiveMacBundleIdentifier ?? string.Empty;

    /// <summary>Whether the bundle identifier follows the Identifier, nobody having typed one.</summary>
    public bool BundleIdentifierFollows => _player.MacBundleIdentifier is null;

    /// <summary>What is wrong with the bundle identifier typed, for the field to say; null when it is one Apple takes, or none is typed.</summary>
    public string? BundleIdentifierProblem =>
        _player.MacBundleIdentifier is { } name && !PlayerSettings.IsBundleIdentifier(name)
            ? "macOS takes letters, digits and hyphens between dots"
            : null;

    /// <summary>The iOS app's bundle identifier as it will be built: the one typed, or the Identifier; empty for neither, which an iOS build asks for.</summary>
    public string IOSBundleIdentifier => _player.EffectiveIOSBundleIdentifier ?? string.Empty;

    /// <summary>Whether the iOS bundle identifier follows the Identifier, nobody having typed one.</summary>
    public bool IOSBundleIdentifierFollows => _player.IOSBundleIdentifier is null;

    /// <summary>What is wrong with the iOS bundle identifier typed, for the field to say; null when it is one Apple takes, or none is typed.</summary>
    public string? IOSBundleIdentifierProblem =>
        _player.IOSBundleIdentifier is { } name && !PlayerSettings.IsBundleIdentifier(name)
            ? "iOS takes letters, digits and hyphens between dots"
            : null;

    /// <summary>Which way the game is held on an iPhone or an iPad.</summary>
    public ScreenOrientation IOSOrientation
    {
        get => _player.IOSOrientation;
        set => _player.IOSOrientation = value;
    }

    /// <summary>Whether iOS's status bar is hidden over the game.</summary>
    public bool IOSStatusBarHidden
    {
        get => _player.IOSStatusBarHidden;
        set => _player.IOSStatusBarHidden = value;
    }

    /// <summary>Player as it is edited here, saved or not, for what reads it as it is typed.</summary>
    internal PlayerSettings Player => _player;

    /// <summary>The Android app's package name as it will be built: the one typed, or the Identifier; empty for neither, which an Android build asks for.</summary>
    public string AndroidPackage => _player.EffectiveAndroidPackage ?? string.Empty;

    /// <summary>Whether the package name follows the Identifier, nobody having typed one.</summary>
    public bool AndroidPackageFollows => _player.AndroidPackage is null;

    /// <summary>What is wrong with the package name typed, for the field to say; null when it is one Android takes, or none is typed.</summary>
    public string? AndroidPackageProblem =>
        _player.AndroidPackage is { } name && !PlayerSettings.IsAndroidPackage(name)
            ? "Android takes two parts or more between dots, each a letter and then letters, digits or underscores"
            : null;

    /// <summary>
    /// The Android app's version code as it will be built: the website's next for a store build where it keeps one
    /// (<see cref="AndroidVersionCodeOnline"/>), else the one typed, or worked out of the Version; empty where none gives one.
    /// </summary>
    public string AndroidVersionCode => (SiteNext(BuildStore.GooglePlay, _player.EffectiveAndroidVersionCode) ?? _player.EffectiveAndroidVersionCode ?? _player.AndroidVersionCode)?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Whether the version code follows the Version, nobody having typed one and the website keeping none.</summary>
    public bool AndroidVersionCodeFollows => _player.AndroidVersionCode is null && !AndroidVersionCodeOnline;

    /// <summary>Whether the website keeps the app's version code for the online project, which the field shows and sets.</summary>
    public bool AndroidVersionCodeOnline => SiteLast(BuildStore.GooglePlay) is not null;

    /// <summary>What is wrong with the version code, for the field to say: one typed Google Play does not take, or a Version none can be worked out of; null for none.</summary>
    public string? AndroidVersionCodeProblem => _player.AndroidVersionCode is { } code
        ? PlayerSettings.IsAndroidVersionCode(code) ? null : $"Google Play takes a whole number from 1 to {PlayerSettings.MaxAndroidVersionCode.ToString("N0", CultureInfo.InvariantCulture)}"
        : PlayerSettings.VersionCodeOf(_player.Version) is null ? "none can be worked out of a Version with a minor or a patch of 100 or more: type one" : null;

    /// <summary>Types the Android app's version code, digits alone; empty goes back to following the Version.</summary>
    public void SetAndroidVersionCode(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            _player.AndroidVersionCode = null;
        }
        else if (long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long typed))
        {
            _player.AndroidVersionCode = (int)Math.Min(typed, int.MaxValue);
            Typed(BuildStore.GooglePlay, _player.AndroidVersionCode.Value);
        }
    }

    /// <summary>
    /// The iOS app's build number as it will be built: the website's next for an App Store build where it keeps one
    /// (<see cref="IOSBuildNumberOnline"/>), else the one Player keeps, or 1.
    /// </summary>
    public string IOSBuildNumber => (SiteNext(BuildStore.AppStore, _player.EffectiveIOSBuildNumber) ?? _player.IOSBuildNumber ?? _player.EffectiveIOSBuildNumber).ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether the build number is 1 for want of one, nobody having typed one or uploaded and the website keeping none.</summary>
    public bool IOSBuildNumberFollows => _player.IOSBuildNumber is null && !IOSBuildNumberOnline;

    /// <summary>Whether the website keeps the app's build number for the online project, which the field shows and sets.</summary>
    public bool IOSBuildNumberOnline => SiteLast(BuildStore.AppStore) is not null;

    /// <summary>
    /// The online project's store numbers, which Version Code and Build Number show and set where the website keeps one;
    /// none unless the editor says.
    /// </summary>
    public StoreNumbersViewModel? StoreNumbers { get; set; }

    /// <summary>What the website said went wrong with the store numbers, for the fields to say; null for nothing.</summary>
    public string? StoreNumbersProblem => StoreNumbers?.Problem;

    /// <summary>Keeps the website's store numbers known while a store's tab is shown.</summary>
    public void WatchStoreNumbers() => StoreNumbers?.Watch();

    /// <summary>The numbers typed for the stores since Player was last saved, to set on the website as it is.</summary>
    private readonly Dictionary<BuildStore, int> _typedNext = [];

    /// <summary>The app a store numbers: the package name for Google Play, the bundle identifier for the App Store.</summary>
    private string? AppOf(BuildStore store) => store == BuildStore.GooglePlay ? _player.EffectiveAndroidPackage : _player.EffectiveIOSBundleIdentifier;

    /// <summary>The number the website gave the app's latest build for <paramref name="store"/>; null where it keeps none.</summary>
    private int? SiteLast(BuildStore store) => StoreNumbers?.LastOf(store, AppOf(store));

    /// <summary>The next store build's number where the website keeps one: past its last, or Player's where that is above.</summary>
    private int? SiteNext(BuildStore store, int? players) => SiteLast(store) is { } last ? Math.Max(players ?? 0, last + 1) : null;

    /// <summary>Notes a number typed where the website keeps the store's, for <see cref="Save"/> to set there.</summary>
    private void Typed(BuildStore store, int number)
    {
        if (SiteLast(store) is not null)
        {
            _typedNext[store] = number;
        }
    }

    /// <summary>Sets on the website the numbers typed since the last save.</summary>
    private void TellStores()
    {
        foreach ((BuildStore store, int next) in _typedNext)
        {
            if (AppOf(store) is { Length: > 0 } app)
            {
                StoreNumbers?.SetNext(store, app, next);
            }
        }

        _typedNext.Clear();
    }

    /// <summary>What is wrong with the build number typed, for the field to say; null for none.</summary>
    public string? IOSBuildNumberProblem => _player.IOSBuildNumber is { } number && !PlayerSettings.IsIOSBuildNumber(number)
        ? "App Store Connect takes a whole number from 1"
        : null;

    /// <summary>
    /// Raises the Android version code past <paramref name="uploaded"/>, the one Google Play has just taken, which it
    /// takes once only, and saves; Player read again first, as the build read it from its file, and nothing done where
    /// the code is past it already. The code is typed from then on, no longer worked out of the Version.
    /// </summary>
    /// <param name="uploaded">The code Google Play took.</param>
    /// <param name="built">The profile built, whose own code is raised where it sets one; none for Player's.</param>
    public void RaiseAndroidVersionCode(int uploaded, BuildProfile? built = null) => RaiseIn(built, PlayerField.AndroidVersionCode, player =>
    {
        if ((player.EffectiveAndroidVersionCode ?? 0) > uploaded || uploaded >= PlayerSettings.MaxAndroidVersionCode)
        {
            return false;
        }

        player.AndroidVersionCode = uploaded + 1;
        return true;
    });

    /// <summary>
    /// Raises a store's number in the profile built where it sets that number of its own, in Player otherwise: read
    /// again first, as the build read it, and saved where <paramref name="raise"/> changed it; then Player is shown as it was.
    /// </summary>
    private void RaiseIn(BuildProfile? built, string field, Func<PlayerSettings, bool> raise)
    {
        string? shown = _playerProfile;
        _playerProfile = built is not null && Profiles().FirstOrDefault(profile => profile.Id == built.Id) is { } listed && listed.Player.Has(field) ? listed.Id : null;
        Reload();
        if (Problem is null && raise(_player))
        {
            Save();
        }

        _playerProfile = shown;
        Reload();
    }

    /// <summary>
    /// Raises the iOS build number past <paramref name="uploaded"/>, the one App Store Connect has
    /// just taken, which it takes once only, and saves; Player read again first, as the build read it
    /// from its file, and nothing done where the number is past it already.
    /// </summary>
    /// <param name="uploaded">The number App Store Connect took.</param>
    /// <param name="built">The profile built, whose own number is raised where it sets one; none for Player's.</param>
    public void RaiseIOSBuildNumber(int uploaded, BuildProfile? built = null) => RaiseIn(built, PlayerField.IOSBuildNumber, player =>
    {
        if (player.EffectiveIOSBuildNumber > uploaded || uploaded >= int.MaxValue)
        {
            return false;
        }

        player.IOSBuildNumber = uploaded + 1;
        return true;
    });

    /// <summary>Types the iOS app's build number, digits alone; empty for 1 again.</summary>
    public void SetIOSBuildNumber(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            _player.IOSBuildNumber = null;
        }
        else if (long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long typed))
        {
            _player.IOSBuildNumber = (int)Math.Min(typed, int.MaxValue);
            Typed(BuildStore.AppStore, _player.IOSBuildNumber.Value);
        }
    }

    /// <summary>Which way the game is held on an Android device.</summary>
    public ScreenOrientation AndroidOrientation
    {
        get => _player.AndroidOrientation;
        set => _player.AndroidOrientation = value;
    }

    /// <summary>Whether the game hides an Android device's status and navigation bars.</summary>
    public bool AndroidFullscreen
    {
        get => _player.AndroidFullscreen;
        set => _player.AndroidFullscreen = value;
    }

    /// <summary>How many samples a camera draws with on Android where it says none of its own: 1 for none, 2, 4 or 8; anything else is none.</summary>
    public int AndroidMsaa
    {
        get => _player.AndroidMsaa;
        set => _player.AndroidMsaa = PlayerSettings.IsMsaa(value) ? value : 1;
    }

    /// <summary>Whether an Android build is made for x86-64 as well as for 64-bit ARM, which it always is.</summary>
    public bool AndroidX64
    {
        get => _player.AndroidX64;
        set => _player.AndroidX64 = value;
    }

    /// <summary>How the game's window fills the screen.</summary>
    public FullscreenMode Fullscreen
    {
        get => _player.Fullscreen;
        set => _player.Fullscreen = value;
    }

    /// <summary>How wide the window opens, from 1 to 16384.</summary>
    public int Width
    {
        get => _player.Width;
        set => _player.Width = Math.Clamp(value, 1, 16384);
    }

    /// <summary>How tall the window opens, from 1 to 16384.</summary>
    public int Height
    {
        get => _player.Height;
        set => _player.Height = Math.Clamp(value, 1, 16384);
    }

    /// <summary>Whether a player can resize the window.</summary>
    public bool Resizable
    {
        get => _player.Resizable;
        set => _player.Resizable = value;
    }

    /// <summary>Whether a build writes <c>THIRD-PARTY-NOTICES.txt</c> beside the game's executable; see <see cref="PlayerSettings.ThirdPartyNotices"/>.</summary>
    public bool ThirdPartyNotices
    {
        get => _player.ThirdPartyNotices;
        set => _player.ThirdPartyNotices = value;
    }

    /// <summary>What the built executable is compiled and its packs compressed for; see <see cref="PlayerSettings.Optimize"/>.</summary>
    public BuildOptimization Optimize
    {
        get => _player.Optimize;
        set => _player.Optimize = value;
    }

    /// <summary>The page a web build plays the game on; see <see cref="PlayerSettings.WebPage"/>.</summary>
    public WebPage WebPage
    {
        get => _player.WebPage;
        set => _player.WebPage = value;
    }

    /// <summary>The web page's background, <c>#rrggbb</c>; see <see cref="PlayerSettings.WebBackground"/>.</summary>
    public string WebBackground
    {
        get => _player.WebBackground;
        set => _player.WebBackground = PlayerSettings.IsWebColor(value) ? value.ToLowerInvariant() : _player.WebBackground;
    }

    /// <summary>The web page's accent, <c>#rrggbb</c>; see <see cref="PlayerSettings.WebAccent"/>.</summary>
    public string WebAccent
    {
        get => _player.WebAccent;
        set => _player.WebAccent = PlayerSettings.IsWebColor(value) ? value.ToLowerInvariant() : _player.WebAccent;
    }

    /// <summary>Whether the web page says the game was made with the engine; see <see cref="PlayerSettings.WebBadge"/>.</summary>
    public bool WebBadge
    {
        get => _player.WebBadge;
        set => _player.WebBadge = value;
    }

    /// <summary>Whether the game has a page of its own, <c>web/index.html</c>, which Player may pick as its page.</summary>
    public bool HasOwnWebPage => _project.Home.Length > 0 && File.Exists(Path.Combine(_project.Home, PackagePath.Web, "index.html"));

    /// <summary>Whether the built executable carries culture data; see <see cref="PlayerSettings.CultureData"/>.</summary>
    public bool CultureData
    {
        get => _player.CultureData;
        set => _player.CultureData = value;
    }

    /// <summary>Whether glass shows the interface under it as well as the scene; see <see cref="PlayerSettings.GlassShowsInterface"/>.</summary>
    public bool GlassShowsInterface
    {
        get => _player.GlassShowsInterface;
        set => _player.GlassShowsInterface = value;
    }

    /// <summary>Whether the Windows executable's sizes may each be given an image of their own.</summary>
    public bool OverrideWindowsIcons
    {
        get => _player.OverrideWindowsIcons;
        set => _player.OverrideWindowsIcons = value;
    }

    /// <summary>The icon, by its path under the assets now; null for the platform's own.</summary>
    public SettingsImage? Icon => _player.Icon;

    /// <summary>The year the copyright says: this one, as a build now would.</summary>
    public int Year { get; set; } = DateTime.Now.Year;

    /// <summary>What the built executable is called, without its extension: the product's name as a file can be named, or the game's folder's.</summary>
    public string ExecutableName => GameBuilder.NameFor(_player.Product, _project.Home);

    /// <summary>What the built executable will say of itself on Windows, as its Details tab shows it.</summary>
    public WindowsDetails Details => WindowsDetails.Of(_player, ExecutableName, Year);

    /// <summary>Whether a label is one the search finds, for the window to show it found; false while nothing is searched for.</summary>
    public bool Found(string label) =>
        Search.Trim() is { Length: > 0 } sought && (label ?? string.Empty).Contains(sought, StringComparison.OrdinalIgnoreCase);

    /// <summary>The image given to one of the Windows executable's sizes; null for one made from the icon.</summary>
    public SettingsImage? WindowsIconOf(int size) => _player.WindowsIcons.GetValueOrDefault(size);

    /// <summary>The image the build makes one of the Windows executable's sizes from: its own where Override for Windows gives it one, the icon otherwise.</summary>
    public SettingsImage? IconFor(int size) => _player.WindowsIconFor(size);

    /// <summary>Reads the game's Player again, as the window opens, and shows it as the profile shown makes it.</summary>
    public void Reload()
    {
        Problem = null;
        _pictures.Clear();

        if (_project.Home.Length == 0)
        {
            _file = new PlayerSettings();
            Shown();
            return;
        }

        try
        {
            _file = PlayerSettings.Read(_project.Home);
            if (_project.Root.Length > 0)
            {
                _file = _file.Resolved(_project.Database);
            }

            Shown();
        }
        catch (Exception unread) when (unread is FormatException or IOException)
        {
            Problem = $"{PlayerSettings.PathName} could not be read, so it is left as it is: {unread.Message}";
            _file = new PlayerSettings();
            Shown();
        }
    }

    /// <summary>Shows Player's file, or the profile shown's fields over it, each image where it is now; and keeps it as it was shown.</summary>
    private void Shown()
    {
        _player = ShownProfile is { } profile ? _file.With(profile.Player) : _file.Copy();
        if (ShownProfile is not null && _project.Root.Length > 0)
        {
            _player = _player.Resolved(_project.Database);
        }

        _was = _player.Copy();
    }

    /// <summary>Types the executable's description; empty goes back to following the product's name.</summary>
    public void SetDescription(string text) => _player.Description = string.IsNullOrEmpty(text) ? null : text;

    /// <summary>Types the executable's copyright; empty goes back to following the company.</summary>
    public void SetCopyright(string text) => _player.Copyright = string.IsNullOrEmpty(text) ? null : text;

    /// <summary>Types what every platform that knows an app by a name of its own knows the game by; empty for none.</summary>
    public void SetIdentifier(string text) => _player.Identifier = string.IsNullOrEmpty(text) ? null : text;

    /// <summary>Types the Mac app's bundle identifier; empty goes back to following the Identifier.</summary>
    public void SetBundleIdentifier(string text) => _player.MacBundleIdentifier = string.IsNullOrEmpty(text) ? null : text;

    /// <summary>Types the Android app's package name; empty goes back to following the Identifier.</summary>
    public void SetAndroidPackage(string text) => _player.AndroidPackage = string.IsNullOrEmpty(text) ? null : text;

    /// <summary>Types the iOS app's bundle identifier; empty goes back to following the Identifier.</summary>
    public void SetIOSBundleIdentifier(string text) => _player.IOSBundleIdentifier = string.IsNullOrEmpty(text) ? null : text;

    /// <summary>
    /// Makes an image the icon - a path under the assets, or a whole path inside them - and saves;
    /// null or empty for none. Only an image is an icon.
    /// </summary>
    /// <returns>Whether it was taken.</returns>
    public bool SetIcon(string? path)
    {
        if (!Image(path, out SettingsImage? image))
        {
            return false;
        }

        _player.Icon = image;
        Save();
        return true;
    }

    /// <summary>A platform's icon layers as Player says them; none set for the Default Icon filling its shape.</summary>
    public IconLayers LayersOf(LayeredPlatform platform) => platform switch
    {
        LayeredPlatform.Mac => _player.MacIcon,
        LayeredPlatform.Android => _player.AndroidIcon,
        _ => _player.IOSIcon,
    };

    /// <summary>Whether a platform's icon background is a color rather than an image.</summary>
    public bool BackgroundIsColor(LayeredPlatform platform) => LayersOf(platform) is { Background: null, BackgroundColor: not null };

    /// <summary>
    /// Gives one of a platform's icon layers an image - a path under the assets, or a whole path
    /// inside them - and saves; null or empty for none. An image as the background takes the place
    /// of its color.
    /// </summary>
    /// <returns>Whether it was taken.</returns>
    public bool SetIconLayer(LayeredPlatform platform, IconLayer layer, string? path)
    {
        if (!Image(path, out SettingsImage? image))
        {
            return false;
        }

        IconLayers layers = LayersOf(platform);
        Layers(platform, layer switch
        {
            IconLayer.Background => layers with { Background = image, BackgroundColor = image is null ? layers.BackgroundColor : null },
            IconLayer.Foreground => layers with { Foreground = image },
            _ => layers with { Monochrome = image },
        });
        return true;
    }

    /// <summary>Makes a platform's icon background a color, <c>#rrggbb</c>, in place of its image, and saves; null for an image again, none chosen yet.</summary>
    public void SetIconBackgroundColor(LayeredPlatform platform, string? color)
    {
        IconLayers layers = LayersOf(platform);
        Layers(platform, color is null
            ? layers with { BackgroundColor = null }
            : layers with { Background = null, BackgroundColor = IconLayers.Parse(color) is null ? IconLayers.DefaultColor : color.ToLowerInvariant() });
    }

    /// <summary>
    /// A platform's icon as its build makes it, <paramref name="size"/> pixels square, for the window
    /// to show: a Mac's on its plate, an Android app's as a launcher cuts it with a circle, an iOS
    /// app's as a home screen rounds it. Made again as its layers or their files change, each
    /// platform's kept apart from the others', as they are shown at once; null with no icon at all.
    /// </summary>
    public IconPicture? LayeredPicture(LayeredPlatform platform, int size)
    {
        if (_project.Root.Length == 0 || LayersOf(platform).For(_player.Icon, out bool inset) is not { } layers)
        {
            return null;
        }

        string? File(SettingsImage? image) => image is null ? null : Path.Combine(_project.Root, image.Path);
        string? background = File(layers.Background);
        string? foreground = File(layers.Foreground);
        string key = string.Join('|', size, inset, layers, Stamp(background), Stamp(foreground));
        if (_layered.TryGetValue(platform, out (string Key, IconPicture Picture) kept) && kept.Key == key)
        {
            return kept.Picture;
        }

        IconPicture picture;
        try
        {
            byte[] pixels = platform switch
            {
                LayeredPlatform.Mac => LayeredIcon.MacPixels(background, layers.ColorValue, foreground, size),
                LayeredPlatform.Android => LayeredIcon.AndroidPixels(background, layers.ColorValue, inset, foreground, size),
                _ => LayeredIcon.IOSPixels(background, layers.ColorValue, foreground, size),
            };
            picture = new IconPicture(size, pixels, null, ++_pictured);
        }
        catch (AbyssException refused)
        {
            picture = new IconPicture(size, null, refused.Message, ++_pictured);
        }

        _layered[platform] = (key, picture);
        return picture;

        static long Stamp(string? file) => file is not null && System.IO.File.Exists(file) ? System.IO.File.GetLastWriteTimeUtc(file).Ticks : 0;
    }

    private readonly Dictionary<LayeredPlatform, (string Key, IconPicture Picture)> _layered = [];

    private void Layers(LayeredPlatform platform, IconLayers layers)
    {
        switch (platform)
        {
            case LayeredPlatform.Mac:
                _player.MacIcon = layers;
                break;
            case LayeredPlatform.Android:
                _player.AndroidIcon = layers;
                break;
            default:
                _player.IOSIcon = layers;
                break;
        }

        Save();
    }

    /// <summary>
    /// Gives one of the Windows executable's sizes an image of its own, and saves; null or empty to
    /// make it from the icon again. Only an image, and only a size the executable carries.
    /// </summary>
    /// <returns>Whether it was taken.</returns>
    public bool SetWindowsIcon(int size, string? path)
    {
        if (!PlayerSettings.WindowsIconSizes.Contains(size) || !Image(path, out SettingsImage? image))
        {
            return false;
        }

        if (image is null)
        {
            _player.WindowsIcons.Remove(size);
        }
        else
        {
            _player.WindowsIcons[size] = image;
        }

        Save();
        return true;
    }

    /// <summary>
    /// An image made into an icon of one size, as the build would make it, for the window to show:
    /// made again when its file changes. Null for none.
    /// </summary>
    public IconPicture? Picture(SettingsImage? image, int size)
    {
        if (image is null || _project.Root.Length == 0)
        {
            return null;
        }

        string file = Path.Combine(_project.Root, image.Path);
        DateTime written = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
        if (_pictures.TryGetValue((image.Path, size), out var kept) && kept.Written == written)
        {
            return kept.Picture;
        }

        IconPicture picture;
        try
        {
            picture = new IconPicture(size, WindowsIcon.Pixels(file, size), null, ++_pictured);
        }
        catch (AbyssException refused)
        {
            picture = new IconPicture(size, null, refused.Message, ++_pictured);
        }

        _pictures[(image.Path, size)] = (written, picture);
        return picture;
    }

    /// <summary>
    /// Writes Player, as it is now, unless it could not be read; what cannot be written is said in the log. Shown for
    /// a profile, what changed since is the profile's own from then on, written with Build Settings'.
    /// </summary>
    public void Save()
    {
        if (Problem is not null || _project.Home.Length == 0)
        {
            return;
        }

        TellStores();

        if (ShownProfile is { } profile)
        {
            if (profile.Player.Take(_was, _player).Count > 0)
            {
                ProfileChanged();
            }

            Shown();
            return;
        }

        if (_project.Root.Length > 0)
        {
            _player = _player.Resolved(_project.Database);
        }

        try
        {
            _player.Write(_project.Home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Error, Source, $"{PlayerSettings.PathName} could not be written: {refused.Message}");
        }

        _file = _player.Copy();
        _was = _player.Copy();
    }

    /// <summary>An icon's image from a path dropped or picked: an image under the assets, or none for null or empty.</summary>
    private bool Image(string? given, out SettingsImage? image)
    {
        image = null;
        if (string.IsNullOrEmpty(given))
        {
            return true;
        }

        string? path = Relative(given);
        if (path is null || !AssetShelf.IsImage(path))
        {
            return false;
        }

        image = new SettingsImage(path, _project.Root.Length > 0 ? _project.Database.IdOf(path) : AssetGuid.None);
        return true;
    }

    /// <summary>A path under the assets, from one under them or a whole path inside them; null for one outside.</summary>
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
}

/// <summary>A page a game's or a package's code declares, for the categories' list.</summary>
/// <param name="Key">What picks it: its settings' file.</param>
/// <param name="Title">Its name in the list.</param>
/// <param name="Parent">The key of the page it is under; null for none.</param>
/// <param name="Fields">What its fields are called, which the search finds it by; none for a page that only holds pages under it.</param>
public sealed record DeclaredPage(string Key, string Title, string? Parent, IReadOnlyList<string> Fields);

/// <summary>A row of the categories' list.</summary>
/// <param name="Key">What picks it, <see cref="ProjectSettingsViewModel.Category"/>: an engine page's title, or a declared page's file.</param>
/// <param name="Title">Its name.</param>
/// <param name="Depth">How many pages it is under.</param>
/// <param name="Parenting">Whether pages are under it, which it folds away.</param>
/// <param name="Empty">Whether it has no fields of its own, so picking it folds it rather than showing nothing.</param>
public sealed record SettingsCategory(string Key, string Title, int Depth, bool Parenting, bool Empty);
