using System.Globalization;
using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using Abyss.DearImGui;
using Abyss.Tooling;

namespace Abyss.Editor.App;

/// <summary>
/// Edit > Project Settings: the game's settings, page by page - Player, tags and layers, sorting
/// layers, input, time, UI and the game's own.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>Edit > Project Settings, as Dear ImGui knows its window.</summary>
    internal const string SettingsTitle = "Project Settings";

    /// <summary>The color of a label the Project Settings search found: the accent, lightened.</summary>
    private static readonly Vector4 FoundColor = new(122f / 255f, 186f / 255f, 1f, 1f);

    /// <summary>Where each of the Project Settings window's controls was drawn this frame, for a test to find.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _settingsPlaces = new(StringComparer.Ordinal);

    /// <summary>Which picture each icon texture holds, by its version, and whether it could be shown.</summary>
    private readonly Dictionary<uint, (int Version, bool Shown)> _iconsUploaded = [];

    private bool _settingsOpen;
    private bool _settingsFocus;
    private Action? _settingsLater;

    /// <summary>A map's or an action's name as it is being typed on the Input page, kept until it is let go of.</summary>
    private (string Key, string Text)? _inputTyped;

    /// <summary>A sorting layer's name as it is being typed in the Layers page's Sorting Layers, kept until it is let go of.</summary>
    private (uint Id, string Text)? _layerTyped;

    /// <summary>Whether the Project Settings window was drawn this frame.</summary>
    internal bool SettingsShown { get; private set; }

    /// <summary>
    /// Where the Project Settings window's controls were drawn this frame: <c>search</c>,
    /// <c>category:Player</c>, <c>company</c>, <c>product</c>, <c>version</c>, <c>icon</c>,
    /// <c>icon:pick</c>, <c>fullscreen</c>, <c>width</c>, <c>height</c>, <c>resizable</c>,
    /// <c>description</c>, <c>copyright</c>, <c>override</c>, <c>windows:16</c>..., <c>details</c>.
    /// </summary>
    internal IReadOnlyDictionary<string, (Vector2 Min, Vector2 Max)> SettingsPlaces => _settingsPlaces;

    /// <summary>How many icons the Project Settings window drew this frame, each from a picture it showed.</summary>
    internal int IconsDrawn { get; private set; }

    /// <summary>Opens Edit > Project Settings at a category, or brings it forward there, with the settings read again.</summary>
    internal void OpenProjectSettings(string category = ProjectSettingsViewModel.PlayerCategory)
    {
        _settingsOpen = true;
        _settingsFocus = true;
        _editor.ProjectSettings.Category = category;
        _editor.ProjectSettings.Reload();
    }

    /// <summary>
    /// Edit > Project Settings: the categories on the left, with a search over them and their fields,
    /// and the one picked on the right - Player: what every platform shares in sections that fold
    /// away, Identity, Icon, Licenses and Executable, then a tab for each platform Build Settings lists.
    /// </summary>
    /// <remarks>
    /// A window of its own, as Build Settings is. A field is written to the game's
    /// <c>settings/player.json</c> as it is let go of, and a box, a mode or an icon as it is picked.
    /// </remarks>
    private void DrawProjectSettings()
    {
        SettingsShown = false;
        IconsDrawn = 0;
        _settingsPlaces.Clear();

        if (!_settingsOpen)
        {
            return;
        }

        float em = ImGui.GetFontSize();
        ImGuiViewportPtr main = ImGui.GetMainViewport();
        ImGui.SetNextWindowSize(new Vector2(em * 52f, em * 40f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(main.GetCenter(), ImGuiCond.FirstUseEver, new Vector2(0.5f));
        if (_settingsFocus)
        {
            _settingsFocus = false;
            ImGui.SetNextWindowFocus();
        }

        bool open = true;
        bool visible = ImGui.Begin($"{Icons.GearSix} {SettingsTitle}###{SettingsTitle}", ref open, ImGuiWindowFlags.NoCollapse);
        if (visible)
        {
            PlatformFrames.LeaveSizingToThePlatform();
            Helped(SettingsTitle);
        }
        if (!open)
        {
            _settingsOpen = false;
        }

        if (visible)
        {
            SettingsShown = true;
            DrawSettingsContents(_editor.ProjectSettings, em);
        }

        ImGui.End();

        Action? later = _settingsLater;
        _settingsLater = null;
        later?.Invoke();
    }

    private void DrawSettingsContents(ProjectSettingsViewModel settings, float em)
    {
        ImGui.BeginChild("##categories", new Vector2(em * 12f, 0f));

        // What of the list shows, where its rows are cut, for the tests.
        ImDrawListPtr shown = ImGui.GetWindowDrawList();
        _settingsPlaces["categories"] = (shown.GetClipRectMin(), shown.GetClipRectMax());

        string search = settings.Search;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextWithHint("##search", $"{Icons.MagnifyingGlass} Search", ref search, SearchLimit))
        {
            settings.Search = search;
        }

        SettingsPlaced("search");
        IReadOnlyList<SettingsCategory> rows = settings.Rows;
        foreach (SettingsCategory row in rows)
        {
            DrawCategoryRow(settings, row, em);
        }

        if (rows.Count == 0)
        {
            Said("Nothing is called that");
        }

        ImGui.EndChild();
        ImGui.SameLine();

        ImGui.BeginChild("##category", Vector2.Zero);
        if (settings.Category == ProjectSettingsViewModel.LayersCategory)
        {
            DrawLayersPage(settings, em);
            ImGui.EndChild();
            return;
        }

        if (settings.Category == ProjectSettingsViewModel.InputCategory)
        {
            DrawInput(em);
            ImGui.EndChild();
            return;
        }

        if (settings.Category == ProjectSettingsViewModel.TimeCategory)
        {
            DrawTimeSettings(em);
            ImGui.EndChild();
            return;
        }

        if (settings.Category == ProjectSettingsViewModel.UiCategory)
        {
            DrawUiSettings(em);
            ImGui.EndChild();
            return;
        }

        if (settings.Category == ProjectSettingsViewModel.LocalizationCategory)
        {
            DrawLocalizationSettings(em);
            ImGui.EndChild();
            return;
        }

        if (settings.Category == ProjectSettingsViewModel.AddOnsCategory)
        {
            DrawAddOnSettings(em);
            ImGui.EndChild();
            return;
        }

        if (settings.Category == ProjectSettingsViewModel.ShaderVariantsCategory)
        {
            DrawShaderVariantsPage();
            ImGui.EndChild();
            return;
        }

        if (settings.Category == ProjectSettingsViewModel.VersionControlCategory)
        {
            DrawVersionControlSettings(settings, em);
            ImGui.EndChild();
            return;
        }

        if (settings.Category == ProjectSettingsViewModel.ServicesCategory)
        {
            DrawServicesSettings(settings, em);
            ImGui.EndChild();
            return;
        }

        if (_editor.SettingsPages.PageOf(settings.Category) is { } declared)
        {
            DrawDeclaredSettings(declared);
            ImGui.EndChild();
            return;
        }

        ImGui.TextUnformatted($"{Icons.GameController} {ProjectSettingsViewModel.PlayerCategory}");
        ImGui.Separator();

        if (!settings.HasGame)
        {
            Said("No game is open: the editor's own scene has no settings.");
            ImGui.EndChild();
            return;
        }

        if (settings.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        ImGui.BeginDisabled(settings.Problem is not null);
        float column = em * 11f;

        if (SettingsSection("identity", null, "Identity", "the game, as a player sees it"))
        {
            SettingsLabel(settings, "Company Name", column);
            string company = settings.Company;
            if (ImGui.InputText("##company", ref company, NameLimit))
            {
                settings.Company = company;
            }

            SettingsFinished("company");

            SettingsLabel(settings, "Product Name", column);
            string product = settings.Product;
            if (ImGui.InputTextWithHint("##product", settings.ProductHint, ref product, NameLimit))
            {
                settings.Product = product;
            }

            SettingsFinished("product");
            Tooltips.ForItem(settings.Product.Length == 0 ? "Empty: the game is called what its folder is" : null);

            // What macOS's and Android's sections follow until they are given their own.
            SettingsLabel(settings, "Identifier", column);
            string identifier = settings.Identifier;
            if (ImGui.InputText("##identifier", ref identifier, NameLimit))
            {
                settings.SetIdentifier(identifier);
            }

            SettingsFinished("identifier");
            Tooltips.ForItem("What macOS and Android know the app by, unless their own sections give it another: a domain you own reversed and the game, as net.example.game");
            Warned(settings.IdentifierProblem);

            SettingsLabel(settings, "Version", column);
            ImGui.SetNextItemWidth(em * 7f);
            string version = settings.Version;
            if (ImGui.InputText("##version", ref version, NameLimit))
            {
                settings.Version = version;
            }

            SettingsFinished("version");
            ImGui.SameLine();
            Said($"major.minor.patch · the file version is {settings.FileVersion}");

            // Every platform's that says one: Windows' file properties, and a Mac app's About box.
            SettingsLabel(settings, "Copyright", column);
            FollowingText(
                "copyright",
                settings.Copyright,
                settings.CopyrightFollows,
                settings.SetCopyright,
                "© the year it is built and the Company Name until you type one of your own; empty it to follow again");
        }

        if (SettingsSection("icon", null, "Icon", "an image from the assets"))
        {
            SettingsLabel(settings, "Default Icon", column);
            DrawIconSlot(settings);
        }

        if (SettingsSection("licenses", null, "Licenses", "what goes beside the game"))
        {
            SettingsLabel(settings, "Third-Party Notices", column);
            bool notices = settings.ThirdPartyNotices;
            if (ImGui.Checkbox("##notices", ref notices))
            {
                settings.ThirdPartyNotices = notices;
                _settingsLater += settings.Save;
            }

            SettingsPlaced("notices");
            Tooltips.ForItem("The licenses of the engine and the code it carries — Bevy, its crates, the .NET runtime — which most of them ask to go with the game; the executable is the same either way");
            ImGui.SameLine();
            Said($"{ThirdPartyNotices.FileName} beside the executable");
        }

        if (SettingsSection("compiled", null, "Executable", "what it is compiled for"))
        {
            SettingsLabel(settings, "Optimize For", column);
            foreach (BuildOptimization choice in (ReadOnlySpan<BuildOptimization>)[BuildOptimization.Speed, BuildOptimization.Size])
            {
                if (choice != BuildOptimization.Speed)
                {
                    ImGui.SameLine();
                }

                if (ImGui.RadioButton($"{choice}##optimize", settings.Optimize == choice) && settings.Optimize != choice)
                {
                    settings.Optimize = choice;
                    _settingsLater += settings.Save;
                }

                SettingsPlaced($"optimize:{choice}");
                Tooltips.ForItem(OptimizeTip);
            }

            ImGui.SameLine();
            Said(settings.Optimize == BuildOptimization.Size ? OptimizeSize : OptimizeSpeed);

            SettingsLabel(settings, "Culture Data", column);
            bool culture = settings.CultureData;
            if (ImGui.Checkbox("##culture", ref culture))
            {
                settings.CultureData = culture;
                _settingsLater += settings.Save;
            }

            SettingsPlaced("culture");
            Tooltips.ForItem("Dates, numbers and text compared and cased as each language has them. On Linux .NET reads them from ICU, a library not every machine has, so a game built with them stops at once where it is missing; built without, every culture is the invariant one and the game starts anywhere.");
            ImGui.SameLine();
            Said(settings.CultureData ? "each language's, needs ICU on Linux" : "invariant, needs nothing");
        }

        ImGui.Spacing();
        DrawPlayerTabs(settings, column, em);
        ImGui.EndDisabled();
        ImGui.EndChild();
    }

    /// <summary>The platforms Player has a tab for, as Build Settings lists them and by its icons.</summary>
    private static readonly (GamePlatform Platform, string Icon)[] PlayerTabs =
    [
        (GamePlatform.Windows, Icons.WindowsLogo),
        (GamePlatform.Linux, Icons.LinuxLogo),
        (GamePlatform.Mac, Icons.AppleLogo),
        (GamePlatform.Web, Icons.Globe),
        (GamePlatform.Android, Icons.AndroidLogo),
        (GamePlatform.IOS, Icons.DeviceMobile),
    ];

    /// <summary>The platform tab of Player the window last showed; null before it showed one.</summary>
    private GamePlatform? _playerTabShown;

    /// <summary>
    /// Player's platform tabs, under what every platform shares: the one shown is
    /// <see cref="ProjectSettingsViewModel.PlayerPlatform"/>, picked here as asked for there, and kept
    /// as the one clicked; a tab whose fields the search finds is lit.
    /// </summary>
    private unsafe void DrawPlayerTabs(ProjectSettingsViewModel settings, float column, float em)
    {
        Vector2 top = ImGui.GetCursorScreenPos();
        _settingsPlaces["player-tabs"] = (top, top + new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight()));
        if (!ImGui.BeginTabBar("##player-platforms"))
        {
            return;
        }

        // A tab asked for is selected a frame later; until then the one shown is not the one chosen.
        GamePlatform wanted = settings.PlayerPlatform;
        bool asking = wanted != _playerTabShown;
        foreach ((GamePlatform platform, string icon) in PlayerTabs)
        {
            bool found = settings.Found(platform);
            if (found)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, FoundColor);
            }

            // Natively, which takes no close button where the wrapper's overload with flags has one.
            ImGuiTabItemFlags flags = asking && platform == wanted ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
            bool shown;
            fixed (byte* label = System.Text.Encoding.UTF8.GetBytes($"{icon} {platform.Name}###{platform.Folder}\0"))
            {
                shown = ImGuiNative.igBeginTabItem(label, null, flags) != 0;
            }

            if (found)
            {
                ImGui.PopStyleColor();
            }

            SettingsPlaced($"tab:{platform.Name}");
            if (!shown)
            {
                continue;
            }

            if (!asking || platform == wanted)
            {
                settings.PlayerPlatform = platform;
                _playerTabShown = platform;
            }

            ImGui.Spacing();
            if (platform == GamePlatform.Windows)
            {
                DrawWindowsPlayer(settings, column, em);
            }
            else if (platform == GamePlatform.Mac)
            {
                DrawMacPlayer(settings, column);
            }
            else if (platform == GamePlatform.Web)
            {
                DrawWebPlayer(settings, column);
            }
            else if (platform == GamePlatform.Android)
            {
                DrawAndroidPlayer(settings, column);
            }
            else if (platform == GamePlatform.IOS)
            {
                DrawIOSPlayer(settings, column);
            }

            if (GamePlatform.Desktop.Contains(platform))
            {
                DrawResolution(settings, column, em);
            }

            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    /// <summary>The window a desktop game opens, one setting for Windows, Linux and macOS, in each one's tab.</summary>
    private void DrawResolution(ProjectSettingsViewModel settings, float column, float em)
    {
        if (SettingsSection("resolution", null, "Resolution", "the same on Windows, Linux and macOS"))
        {
            SettingsLabel(settings, "Fullscreen Mode", column);
            int mode = (int)settings.Fullscreen;
            if (ImGui.Combo("##fullscreen", ref mode, "Windowed\0Borderless Fullscreen\0Exclusive Fullscreen\0"))
            {
                settings.Fullscreen = (FullscreenMode)mode;
                _settingsLater += settings.Save;
            }

            SettingsPlaced("fullscreen");

            // Fullscreen is the screen it is on, and is neither sized nor resized.
            bool windowed = settings.Fullscreen == FullscreenMode.Windowed;
            string? why = windowed ? null : "Fullscreen is the size of the screen it is on";
            ImGui.BeginDisabled(!windowed);
            SettingsLabel(settings, "Default Window Size", column);
            ImGui.SetNextItemWidth(em * 5f);
            int width = settings.Width;
            if (ImGui.InputInt("##width", ref width, 0, 0))
            {
                settings.Width = width;
            }

            SettingsFinished("width");
            Tooltips.ForItem(why);
            ImGui.SameLine();
            Said("×");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(em * 5f);
            int height = settings.Height;
            if (ImGui.InputInt("##height", ref height, 0, 0))
            {
                settings.Height = height;
            }

            SettingsFinished("height");
            Tooltips.ForItem(why);

            SettingsLabel(settings, "Resizable Window", column);
            bool resizable = settings.Resizable;
            if (ImGui.Checkbox("##resizable", ref resizable))
            {
                settings.Resizable = resizable;
                _settingsLater += settings.Save;
            }

            SettingsPlaced("resizable");
            Tooltips.ForItem(why);
            ImGui.EndDisabled();
        }
    }

    /// <summary>Player's Windows tab: the executable's details and icons, and what Windows will show of it.</summary>
    private void DrawWindowsPlayer(ProjectSettingsViewModel settings, float column, float em)
    {
        SettingsLabel(settings, "File Description", column);
        FollowingText(
            "description",
            settings.Description,
            settings.DescriptionFollows,
            settings.SetDescription,
            "The Product Name until you type one of your own; empty it to follow again");

        SettingsLabel(settings, "Override for Windows", column);
        bool overriding = settings.OverrideWindowsIcons;
        if (ImGui.Checkbox("##override", ref overriding))
        {
            settings.OverrideWindowsIcons = overriding;
            _settingsLater += settings.Save;
        }

        SettingsPlaced("override");
        ImGui.SameLine();
        Said("an image of its own for each size the executable carries");

        if (overriding)
        {
            DrawWindowsIcons(settings, column);
        }

        ImGui.Spacing();
        DrawDetails(settings, em);
    }

    /// <summary>Player's macOS tab: what the app is known by, and its icon.</summary>
    private void DrawMacPlayer(ProjectSettingsViewModel settings, float column)
    {
        SettingsLabel(settings, "Bundle Identifier", column);
        FollowingText(
            "bundle",
            settings.BundleIdentifier,
            settings.BundleIdentifierFollows,
            settings.SetBundleIdentifier,
            "The Identifier until you type one of your own; empty it to follow again",
            "What macOS knows the app by: a domain you own reversed and the game, as net.example.game. A macOS build asks for one.");
        Warned(settings.BundleIdentifierProblem);
        DrawLayeredIcon(settings, column, LayeredPlatform.Mac);
    }

    /// <summary>Player's iOS tab: what the app is known by, how it is held, the team it is signed for, and its icon.</summary>
    private void DrawIOSPlayer(ProjectSettingsViewModel settings, float column)
    {
        SettingsLabel(settings, "Bundle Identifier", column);
        FollowingText(
            "ios-bundle",
            settings.IOSBundleIdentifier,
            settings.IOSBundleIdentifierFollows,
            settings.SetIOSBundleIdentifier,
            "The Identifier until you type one of your own; empty it to follow again",
            "What iOS and the App Store know the app by: a domain you own reversed and the game, as net.example.game. The App Store never lets it change. An iOS build asks for one.");
        Warned(settings.IOSBundleIdentifierProblem);

        SettingsLabel(settings, "Orientation", column);
        int orientation = (int)settings.IOSOrientation;
        if (ImGui.Combo("##ios-orientation", ref orientation, "Landscape\0Portrait\0Auto Rotation\0"))
        {
            settings.IOSOrientation = (ScreenOrientation)orientation;
            _settingsLater += settings.Save;
        }

        SettingsPlaced("ios-orientation");
        Tooltips.ForItem(settings.IOSOrientation switch
        {
            ScreenOrientation.Landscape => "On its side, either way round, turned as the device is",
            ScreenOrientation.Portrait => "Upright, turned as the device is, and upside down too on an iPad",
            _ => "Any way, turned as the device is unless its owner has locked it",
        });

        SettingsLabel(settings, "Hide Status Bar", column);
        bool hidden = settings.IOSStatusBarHidden;
        if (ImGui.Checkbox("##ios-status-bar", ref hidden))
        {
            settings.IOSStatusBarHidden = hidden;
            _settingsLater += settings.Save;
        }

        SettingsPlaced("ios-status-bar");
        Tooltips.ForItem("The time, the signal and the battery hidden over the game");

        SettingsLabel(settings, "Team ID", column);
        string team = settings.IOSTeam;
        if (ImGui.InputText("##ios-team", ref team, 16))
        {
            settings.SetIOSTeam(team);
        }

        SettingsFinished("ios-team");
        Tooltips.ForItem("Your Apple Developer team's Team ID, as your account's Membership details show it: what an app for an iPhone or an iPad is signed for. The Simulator needs none");
        Warned(settings.IOSTeamProblem);

        SettingsLabel(settings, "Build Number", column);
        FollowingText(
            "ios-build-number",
            settings.IOSBuildNumber,
            settings.IOSBuildNumberFollows,
            settings.SetIOSBuildNumber,
            "1 until you type a number of your own or upload; each upload to App Store Connect raises it by one",
            $"The number App Store Connect tells one upload of a Version from another by, and takes once only; players see the Version. A build server gives its own with {BuildOverrides.IOSBuildNumberSwitch} or {BuildOverrides.IOSBuildNumberVariable}.");
        Warned(settings.IOSBuildNumberProblem);
        DrawLayeredIcon(settings, column, LayeredPlatform.IOS);
        DrawIOSPublishing(settings, column);
    }

    // The .p8 file the picker chose, taken in as iOS's Publishing is drawn next.
    private string? _chosenApiKey;

    // The Google Play key the picker chose, taken in as Android's Publishing is drawn next.
    private string? _chosenPlayKey;

    /// <summary>Android's Google Play Key: the service account's JSON file an App Bundle is uploaded with, typed or chosen.</summary>
    private void DrawGooglePlayKey(ProjectSettingsViewModel settings, float column)
    {
        if (Interlocked.Exchange(ref _chosenPlayKey, null) is { } chosen)
        {
            settings.SetAndroidGooglePlayKey(chosen);
            _settingsLater += settings.Save;
        }

        float em = ImGui.GetFontSize();
        SettingsLabel(settings, "Google Play Key", column);
        string file = settings.AndroidGooglePlayKey;
        ImGui.SetNextItemWidth(Math.Max(em * 6f, ImGui.GetContentRegionAvail().X - (em * 2.2f) - ImGui.GetStyle().ItemSpacing.X));
        if (ImGui.InputText("##android-play-key", ref file, 1024))
        {
            settings.SetAndroidGooglePlayKey(file);
        }

        SettingsFinished("android-play-key");
        Tooltips.ForItem("The JSON key of a Google Play service account with access to the app in Play Console: an App Bundle is uploaded to Google Play with it. Keep it out of version control");
        ImGui.SameLine();
        if (Buttons.Text("…##android-play-key-pick", new Vector2(em * 2.2f, 0f)))
        {
            Files.AskForGooglePlayKey(_editor.Project.Home, picked => Volatile.Write(ref _chosenPlayKey, picked));
        }

        SettingsPlaced("android-play-key-pick");
        Tooltips.ForItem("Choose the JSON key");
        Warned(settings.AndroidGooglePlayKeyProblem);
    }

    /// <summary>
    /// iOS's Publishing: the App Store Connect API key Xcode signs and uploads the app with, its file chosen and its IDs
    /// typed; and Cloud Key, which sends it to the online project's secrets.
    /// </summary>
    private void DrawIOSPublishing(ProjectSettingsViewModel settings, float column)
    {
        if (Interlocked.Exchange(ref _chosenApiKey, null) is { } chosen)
        {
            settings.SetIOSApiKey(chosen);
            _settingsLater += settings.Save;
        }

        ImGui.Spacing();
        ImGui.SeparatorText("Publishing");

        float em = ImGui.GetFontSize();
        SettingsLabel(settings, "API Key", column);
        string file = settings.IOSApiKey;
        ImGui.SetNextItemWidth(Math.Max(em * 6f, ImGui.GetContentRegionAvail().X - (em * 2.2f) - ImGui.GetStyle().ItemSpacing.X));
        if (ImGui.InputText("##ios-api-key", ref file, 1024))
        {
            settings.SetIOSApiKey(file);
        }

        SettingsFinished("ios-api-key");
        Tooltips.ForItem("The App Store Connect API key's .p8 file, from Users and Access > Integrations: Xcode signs the app and uploads it to TestFlight with it. Keep it out of version control");
        ImGui.SameLine();
        if (Buttons.Text("…##ios-api-key-pick", new Vector2(em * 2.2f, 0f)))
        {
            Files.AskForApiKey(_editor.Project.Home, picked => Volatile.Write(ref _chosenApiKey, picked));
        }

        SettingsPlaced("ios-api-key-pick");
        Tooltips.ForItem("Choose the .p8 file");
        Warned(settings.IOSApiKeyProblem);

        SettingsLabel(settings, "Key ID", column);
        string id = settings.IOSApiKeyId;
        if (ImGui.InputText("##ios-api-key-id", ref id, 16))
        {
            settings.SetIOSApiKeyId(id);
        }

        SettingsFinished("ios-api-key-id");
        Tooltips.ForItem("The key's Key ID, shown beside it in App Store Connect");
        Warned(settings.IOSApiKeyIdProblem);

        SettingsLabel(settings, "Issuer ID", column);
        string issuer = settings.IOSApiIssuer;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputText("##ios-api-issuer", ref issuer, 64))
        {
            settings.SetIOSApiIssuer(issuer);
        }

        SettingsFinished("ios-api-issuer");
        Tooltips.ForItem("The Issuer ID, shown over the keys in App Store Connect");
        Warned(settings.IOSApiIssuerProblem);

        DrawCloudKey(settings, column, GamePlatform.IOS, watched: true);
    }

    /// <summary>Player's Web tab: the page the game plays on.</summary>
    private void DrawWebPlayer(ProjectSettingsViewModel settings, float column)
    {
        SettingsLabel(settings, "Web Page", column);
        bool own = settings.HasOwnWebPage;
        foreach ((WebPage page, string name, string tip) in WebPages)
        {
            // As many in a row as the window fits, the rest under them at the column.
            if (page != WebPage.Minimal)
            {
                SameLineIfFits(ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(name).X);
                if (ImGui.GetCursorPosX() < column)
                {
                    ImGui.SetCursorPosX(column);
                }
            }

            bool missing = page == WebPage.Own && !own;
            ImGui.BeginDisabled(missing);
            if (ImGui.RadioButton($"{name}##web-page", settings.WebPage == page) && settings.WebPage != page)
            {
                settings.WebPage = page;
                _settingsLater += settings.Save;
            }

            ImGui.EndDisabled();
            SettingsPlaced($"web-page:{PlayerSettings.NameOf(page)}");
            Tooltips.ForItem(missing ? "The game's own page, web/index.html, once the game has one: it calls play() from abyss-web.js, as the engine's pages do" : tip);
        }

        SettingsLabel(settings, "Background Color", column);
        WebColor("web-background", settings.WebBackground, color => settings.WebBackground = color);
        Tooltips.ForItem("Behind the game's icon and name as it loads, and round its box on the Framed page");

        SettingsLabel(settings, "Accent Color", column);
        WebColor("web-accent", settings.WebAccent, color => settings.WebAccent = color);
        Tooltips.ForItem("The page's bar and its buttons: Fullscreen, Play");

        SettingsLabel(settings, "Engine Badge", column);
        bool badge = settings.WebBadge;
        if (ImGui.Checkbox("##web-badge", ref badge))
        {
            settings.WebBadge = badge;
            _settingsLater += settings.Save;
        }

        SettingsPlaced("web-badge");
        Tooltips.ForItem("A line under the Branded page's bar and under the Framed page's game saying what the game was made with");
        ImGui.SameLine();
        Said("Made with Abyss Engine, on Branded and Framed");
    }

    /// <summary>Player's Android tab: what the app is known by and how it is held, its icon, and the key it is published with.</summary>
    private void DrawAndroidPlayer(ProjectSettingsViewModel settings, float column)
    {
        SettingsLabel(settings, "Package Name", column);
        FollowingText(
            "android-package",
            settings.AndroidPackage,
            settings.AndroidPackageFollows,
            settings.SetAndroidPackage,
            "The Identifier until you type one of your own; empty it to follow again",
            "What Android and Google Play know the app by: a domain you own reversed and the game, as net.example.game. Google Play never lets it change. An Android build asks for one.");
        Warned(settings.AndroidPackageProblem);

        SettingsLabel(settings, "Version Code", column);
        FollowingText(
            "android-version-code",
            settings.AndroidVersionCode,
            settings.AndroidVersionCodeFollows,
            settings.SetAndroidVersionCode,
            "Worked out of the Version, its major times 10000, its minor times 100 and its patch, until you type a number of your own; empty it to follow again",
            $"The number Google Play tells one upload from another by, each larger than the last; players see the Version. A build server gives its own with {BuildOverrides.AndroidVersionCodeSwitch} or {BuildOverrides.AndroidVersionCodeVariable}.");
        Warned(settings.AndroidVersionCodeProblem);

        SettingsLabel(settings, "Orientation", column);
        int orientation = (int)settings.AndroidOrientation;
        if (ImGui.Combo("##android-orientation", ref orientation, "Landscape\0Portrait\0Auto Rotation\0"))
        {
            settings.AndroidOrientation = (ScreenOrientation)orientation;
            _settingsLater += settings.Save;
        }

        SettingsPlaced("android-orientation");
        Tooltips.ForItem(settings.AndroidOrientation switch
        {
            ScreenOrientation.Landscape => "On its side, either way round, turned as the device is",
            ScreenOrientation.Portrait => "Upright, either way up, turned as the device is",
            _ => "Any way, turned as the device is unless its owner has locked it",
        });

        SettingsLabel(settings, "Hide System Bars", column);
        bool fullscreen = settings.AndroidFullscreen;
        if (ImGui.Checkbox("##android-fullscreen", ref fullscreen))
        {
            settings.AndroidFullscreen = fullscreen;
            _settingsLater += settings.Save;
        }

        SettingsPlaced("android-fullscreen");
        Tooltips.ForItem("The status bar and the navigation bar hidden, the game on the whole screen; a swipe from an edge shows them for a moment");

        SettingsLabel(settings, "Anti-Aliasing", column);
        int[] samples = [1, 2, 4, 8];
        int msaa = Math.Max(0, Array.IndexOf(samples, settings.AndroidMsaa));
        if (ImGui.Combo("##android-msaa", ref msaa, "Off\02x MSAA\04x MSAA\08x MSAA\0"))
        {
            settings.AndroidMsaa = samples[msaa];
            _settingsLater += settings.Save;
        }

        SettingsPlaced("android-msaa");
        Tooltips.ForItem("The MSAA a camera draws with on Android where it says none of its own in the Inspector. Off unless you choose: a phone's GPU pays for MSAA in every pass a picture is drawn in");

        // 64-bit ARM always, which Google Play asks of every app; x86-64 as well where it is ticked.
        SettingsLabel(settings, "Target Architectures", column);
        ImGui.BeginDisabled();
        bool arm = true;
        ImGui.Checkbox("ARM64##android-arm64", ref arm);
        ImGui.EndDisabled();
        Tooltips.ForItem("Every Android phone and tablet of recent years: always built, as Google Play asks of every app");
        ImGui.SameLine();
        bool x64 = settings.AndroidX64;
        if (ImGui.Checkbox("x86-64##android-x64", ref x64))
        {
            settings.AndroidX64 = x64;
            _settingsLater += settings.Save;
        }

        SettingsPlaced("android-x64");
        Tooltips.ForItem("Chromebooks and Android's emulator on a PC as well, which run an ARM app slowly or not at all. The game is compiled twice, and an APK is about twice the size; from an App Bundle, Google Play gives each device only its own");

        DrawLayeredIcon(settings, column, LayeredPlatform.Android);
        DrawPublishing(settings, column);
    }

    /// <summary>The pages a web build plays a game on, as Player's Web lists them, each with what it is.</summary>
    private static readonly (WebPage Page, string Name, string Tip)[] WebPages =
    [
        (WebPage.Minimal, "Minimal", "Black, the game's name and a thin bar, then the game fills the window"),
        (WebPage.Branded, "Branded", "The game's icon, the Default Icon above, and its name on its background color, a rounded bar in its accent color and how far along it is, then the game fills the window"),
        (WebPage.Framed, "Framed", "The game in a box at its shape on a page of its background color, its name above and a Fullscreen button: for a game shown on a website among other things"),
        (WebPage.ClickToPlay, "Click to Play", "Loads, then waits for a press of Play: a browser starts no sound before one, so the game's starts with its first frame"),
        (WebPage.Own, "Own Page", "The game's own page, web/index.html, which calls play() from abyss-web.js as the engine's pages do"),
    ];

    /// <summary>A color of the web page, typed as <c>#rrggbb</c> or picked: set as it changes, and saved once it is let go of.</summary>
    private void WebColor(string key, string hex, Action<string> set)
    {
        int rgb = int.Parse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
        var color = new Vector3(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 14f);
        if (ImGui.ColorEdit3($"##{key}", ref color, ImGuiColorEditFlags.DisplayHex | ImGuiColorEditFlags.NoOptions | ImGuiColorEditFlags.InputRGB))
        {
            static int Channel(float value) => (int)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
            set($"#{Channel(color.X):x2}{Channel(color.Y):x2}{Channel(color.Z):x2}");
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            _settingsLater += _editor.ProjectSettings.Save;
        }

        SettingsPlaced(key);
    }

    /// <summary>What Optimize For's two choices are, as resting on it says.</summary>
    private const string OptimizeTip = "What the engine's Rust is compiled for, which is most of the executable; the game's C# is compiled the same either way. Speed: as fast as the engine runs. Size: about a third smaller — the sample's 90 MB is 63, 29 MB zipped 20 — and about 8% slower in the engine's own work: 20,000 cubes drawn in 3.61 ms a frame where Speed takes 3.35. Each is built in a folder of its own, so the engine is compiled once for each.";

    /// <summary>What Speed gives, beside it.</summary>
    private const string OptimizeSpeed = "as fast as the engine runs";

    /// <summary>What Size gives, beside it.</summary>
    private const string OptimizeSize = "about a third smaller, about 8% slower";

    /// <summary>A section of a category: a header that folds it away, with a note on its right, kept as <c>section:</c> and its id.</summary>
    /// <returns>Whether it is open.</returns>
    private bool SettingsSection(string id, string? icon, string name, string note)
    {
        bool open = ImGui.CollapsingHeader($"{(icon is null ? name : $"{icon} {name}")}###{id}", ImGuiTreeNodeFlags.DefaultOpen);
        SettingsPlaced($"section:{id}");
        ImGuiStylePtr style = ImGui.GetStyle();
        Vector2 max = ImGui.GetItemRectMax();
        float width = ImGui.CalcTextSize(note).X;
        ImGui.GetWindowDrawList().AddText(
            new Vector2(max.X - style.FramePadding.X - width, ImGui.GetItemRectMin().Y + style.FramePadding.Y),
            ImGui.GetColorU32(ImGuiCol.TextDisabled),
            note);
        return open;
    }

    /// <summary>A Project Settings category's icon: Player's a game controller, Sorting Layers' a stack, Input's a keyboard, Time's a timer, UI's a window.</summary>
    private string CategoryIcon(string category) => category switch
    {
        ProjectSettingsViewModel.LayersCategory => Icons.Stack,
        ProjectSettingsViewModel.InputCategory => Icons.Keyboard,
        ProjectSettingsViewModel.TimeCategory => Icons.Timer,
        ProjectSettingsViewModel.UiCategory => Icons.AppWindow,
        ProjectSettingsViewModel.LocalizationCategory => Icons.Translate,
        ProjectSettingsViewModel.AddOnsCategory => Icons.PuzzlePiece,
        ProjectSettingsViewModel.ShaderVariantsCategory => Icons.FileCode,
        ProjectSettingsViewModel.VersionControlCategory => Icons.GitBranch,
        ProjectSettingsViewModel.ServicesCategory => Icons.CloudArrowUp,
        _ when _editor.SettingsPages.PageOf(category) is not null => Icons.SlidersHorizontal,
        _ => Icons.GameController,
    };

    /// <summary>
    /// A row of the categories' list, set in by the pages it is under: one with pages under it has an
    /// arrow at its right that folds them away, as a click anywhere on one with no fields of its own
    /// does. A page with problems is red, their count after its name; a folded one counts those under
    /// it too.
    /// </summary>
    private void DrawCategoryRow(ProjectSettingsViewModel settings, SettingsCategory row, float em)
    {
        bool folded = row.Parenting && settings.IsFolded(row.Key);
        int problems = ProblemsOf(row.Key) + (folded ? settings.PagesUnder(row.Key).Sum(ProblemsOf) : 0);
        string arrow = row.Parenting ? (folded ? Icons.CaretRight : Icons.CaretDown) : string.Empty;
        float arrowWidth = arrow.Length > 0 ? ImGui.CalcTextSize(arrow).X : 0f;
        bool picked = Buttons.PaneRow($"###{row.Key}", settings.Category == row.Key);
        SettingsPlaced($"category:{row.Key}");

        // The item's rectangle is the row widened by half the spacing each way (imgui_widgets.cpp:6930-6935),
        // which PaneRow makes a frame's padding: the words go in by that, where the library puts a
        // selectable's own, and the arrow stops short of the right edge by as much.
        // The highlight is cut where the list's window clips (imgui.cpp:7991), short of the widened
        // right edge: the arrow is padded from the edge that shows, as the words are from the left.
        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        float inset = ImGui.GetStyle().FramePadding.X;
        float left = min.X + inset + (row.Depth * em * CategoryIndent);
        float right = Math.Min(max.X, draw.GetClipRectMax().X) - inset;
        float arrowLeft = right - arrowWidth;
        if (picked)
        {
            if (row.Parenting && (row.Empty || ImGui.GetMousePos().X >= arrowLeft - inset))
            {
                settings.Fold(row.Key);
            }
            else
            {
                settings.Category = row.Key;
            }
        }

        string counted = problems > 0 ? $"  ({problems.ToString(CultureInfo.InvariantCulture)})" : string.Empty;
        string label = $"{CategoryIcon(row.Key)}  {row.Title}{counted}";
        uint ink = problems > 0 ? ImGui.ColorConvertFloat4ToU32(ErrorColor) : ImGui.GetColorU32(ImGuiCol.Text);

        // Level with the words of a frame-tall row, which Buttons.Selectable centers.
        float y = min.Y + ((max.Y - min.Y - ImGui.GetTextLineHeight()) * 0.5f);
        float wordsEnd = arrow.Length > 0 ? arrowLeft - inset : right;
        draw.PushClipRect(new Vector2(left, min.Y), new Vector2(wordsEnd, max.Y), true);
        draw.AddText(new Vector2(left, y), ink, label);
        draw.PopClipRect();
        _settingsPlaces[$"label:{row.Key}"] = (new Vector2(left, min.Y), new Vector2(Math.Min(left + ImGui.CalcTextSize(label).X, wordsEnd), max.Y));
        if (arrow.Length > 0)
        {
            draw.AddText(new Vector2(arrowLeft, y), ImGui.GetColorU32(ImGuiCol.TextDisabled), arrow);
            _settingsPlaces[$"fold:{row.Key}"] = (new Vector2(arrowLeft, min.Y), new Vector2(right, max.Y));
        }
    }

    /// <summary>How far a page is set in for each page it is under, in the font's size.</summary>
    private const float CategoryIndent = 1.1f;

    /// <summary>How many problems the declared page <paramref name="key"/> has; none for an engine page's.</summary>
    private int ProblemsOf(string key) => _editor.SettingsPages.PageOf(key)?.Problems.Count ?? 0;

    /// <summary>
    /// A page of Project Settings that code declares - a struct marked <c>[ProjectSettings]</c>,
    /// Physics 2D's - its fields as the Inspector's rows show a component's, sliders, lists and the
    /// layers' masks and matrix included, each edit a step of the undo written to its file at once.
    /// A file that cannot be read is said, and left as it is.
    /// </summary>
    private void DrawDeclaredSettings(SettingsPageViewModel page)
    {
        ImGui.TextUnformatted($"{Icons.SlidersHorizontal} {page.Title}");
        ImGui.Separator();
        if (!_editor.SettingsPages.HasGame)
        {
            Said("No game is open: the editor's own scene has no settings.");
            return;
        }

        if (page.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        Help($"Declared in code by {page.Type.Name}, and kept in {page.Type.PathName}, which a built game's pack carries.");
        ImGui.Spacing();
        ImGui.BeginDisabled(page.Problem is not null);
        if (page.IsClass)
        {
            DrawSettingsValues(page);
        }
        else
        {
            DrawFields(page.Component);
        }

        ImGui.EndDisabled();
    }

    /// <remarks>
    /// A row is picked by a click on its handle or its name, and the bin takes the one picked away.
    /// A name is kept as it is let go of after an edit, a number put after it where another is
    /// called that; a row dragged is moved a place at a time as the pointer passes the next. Each is
    /// written to <c>settings/sorting.json</c> and told to the world at once
    /// (<see cref="SortingLayersViewModel"/>).
    /// </remarks>
    /// <summary>
    /// Project Settings' UI: the theme, a slot of the project's stylesheets, and the reference
    /// resolution, its match between width and height, and whether documents are scaled at all;
    /// see <see cref="UiSettingsViewModel"/>.
    /// </summary>
    private void DrawUiSettings(float em)
    {
        UiSettingsViewModel ui = _editor.Ui;
        ImGui.TextUnformatted($"{Icons.AppWindow} {ProjectSettingsViewModel.UiCategory}");
        ImGui.Separator();

        if (!ui.HasGame)
        {
            Said("No game is open: the editor's own scene shows no documents.");
            return;
        }

        if (ui.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        ImGui.BeginDisabled(ui.WhyNot is not null);
        float label = em * 11f;

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Theme");
        Tooltips.ForItem("The stylesheet every document is styled by, beneath its own: colors and fonts said once for the whole game");
        ImGui.SameLine(label);
        string? dragged = _dragging is [AssetEntryViewModel { IsStyleSheet: true, AssetPath: { } path }] ? path : null;
        string shown = ui.Theme is { } theme ? Path.GetFileNameWithoutExtension(theme) : "None";
        if (AssetSlot("ui-theme", ImGui.GetContentRegionAvail().X, Icons.FileCss, ui.Theme is null ? null : StyleSheetColor, shown, dragged, _editor.Project.StyleSheets, empty: "None", held: ui.Theme) is { } picked)
        {
            Later(() => ui.SetTheme(picked.Length > 0 ? picked : null));
        }

        SettingsPlaced("ui-theme");

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Reference Resolution");
        Tooltips.ForItem("The screen documents are laid out for, in pixels, scaled from there to the one they are drawn on");
        ImGui.SameLine(label);
        Vector2 size = new(ui.ReferenceWidth, ui.ReferenceHeight);
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X, em * 14f));
        ImGui.InputFloat2("##ui-reference", ref size, "%.0f");
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            float width = size.X;
            float height = size.Y;
            Later(() => ui.SetReference(width, height));
        }

        SettingsPlaced("ui-reference");

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Scale With Screen");
        Tooltips.ForItem("Whether documents are scaled with the screen at all; off, they are drawn at the window's own scale");
        ImGui.SameLine(label);
        bool scaled = ui.Scaled;
        if (ImGui.Checkbox("##ui-scaled", ref scaled))
        {
            Later(() => ui.SetScaled(scaled));
        }

        SettingsPlaced("ui-scaled");

        ImGui.BeginDisabled(!ui.Scaled);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Match");
        Tooltips.ForItem("How far towards the height the scale follows: zero matches the width, one the height");
        ImGui.SameLine(label);
        // Where it is dragged to is kept while it is held: the slider writes nothing in the frame it
        // is let go of, which would give the settings what they held before.
        float match = _uiMatchDraft ?? ui.MatchHeight;
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X, em * 14f));
        ImGui.SliderFloat("##ui-match", ref match, 0f, 1f, match <= 0f ? "Width" : match >= 1f ? "Height" : "%.2f");
        _uiMatchDraft = ImGui.IsItemActive() ? match : null;
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            float given = match;
            Later(() => ui.SetMatchHeight(given));
        }

        SettingsPlaced("ui-match");
        ImGui.EndDisabled();
        ImGui.EndDisabled();
    }

    /// <summary>Where Project Settings' UI Match slider is while it is held; null while it is not.</summary>
    private float? _uiMatchDraft;

    /// <summary>A number of Project Settings' Time while it is typed, by its key; made the setting's as its box is let go of.</summary>
    private readonly Draft<string, double> _timeDraft = new();

    /// <summary>
    /// Project Settings' Time: the fixed timestep, with how many steps a second it makes, the
    /// maximum allowed timestep and the time scale, each typed and kept as its box is let go of;
    /// see <see cref="TimeSettingsViewModel"/>.
    /// </summary>
    private void DrawTimeSettings(float em)
    {
        TimeSettingsViewModel time = _editor.Time;
        ImGui.TextUnformatted($"{Icons.Timer} {ProjectSettingsViewModel.TimeCategory}");
        ImGui.Separator();

        if (!time.HasGame)
        {
            Said("No game is open: the editor's own scene has no clock of a game's.");
            return;
        }

        if (time.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        ImGui.BeginDisabled(time.WhyNot is not null);
        float label = em * 13f;
        float box = em * 8f;

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Fixed Timestep");
        Tooltips.ForItem("Seconds between two runs of the game's fixed systems, which move what must move the same at any frame rate: physics, and what pushes on it");
        ImGui.SameLine(label);
        TimeNumber("time-step", time.FixedTimestep, box, "%.6g", time.SetFixedTimestep);
        ImGui.SameLine();
        Said(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{time.FixedRate:0.##} steps a second"));

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Maximum Allowed Timestep");
        Tooltips.ForItem("The most seconds one frame may move the game's time on, however long it took: a slow frame is not made up for with a run of fixed steps");
        ImGui.SameLine(label);
        TimeNumber("time-largest", time.MaximumAllowedTimestep, box, "%.6g", time.SetMaximumAllowedTimestep);

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Time Scale");
        Tooltips.ForItem("How fast the game's time runs as it starts: 1 as fast as time passes, 0.5 at half speed, 0 not at all. A game changes it as it plays with world.Time.Scale");
        ImGui.SameLine(label);
        TimeNumber("time-scale", time.TimeScale, box, "%.6g", time.SetTimeScale);

        ImGui.EndDisabled();
    }

    /// <summary>A number of the Time page: typed, and given to <paramref name="set"/> as its box is let go of, by Enter or a click away.</summary>
    private void TimeNumber(string key, double value, float width, string format, Action<double> set)
    {
        double shown = _timeDraft.Shown(key, value);
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X, width));
        if (ImGui.InputDouble("##" + key, ref shown, 0d, 0d, format))
        {
            _timeDraft.Type(key, shown);
        }

        if (_timeDraft.Finished(key, out double given))
        {
            Later(() => set(given));
        }

        SettingsPlaced(key);
    }

    /// <summary>
    /// Project Settings' Layers: the project's sorting layers, then its layers, each a section
    /// folded away by its heading; see <see cref="DrawSortingLayers"/> and <see cref="DrawLayerNames"/>.
    /// No tags: a component an entity carries is what marks it, which a query asks for.
    /// </summary>
    private void DrawLayersPage(ProjectSettingsViewModel settings, float em)
    {
        ImGui.TextUnformatted($"{Icons.Stack} {ProjectSettingsViewModel.LayersCategory}");
        ImGui.Separator();
        if (!_editor.Layers.HasGame)
        {
            Said("No game is open: the editor's own scene has Default alone.");
            return;
        }

        bool sortingOpen = ImGui.CollapsingHeader("Sorting Layers", ImGuiTreeNodeFlags.DefaultOpen);
        SettingsPlaced("section:sorting-layers");
        if (sortingOpen)
        {
            DrawSortingLayers(settings, em);
        }

        bool layersOpen = ImGui.CollapsingHeader("Layers", ImGuiTreeNodeFlags.DefaultOpen);
        SettingsPlaced("section:layers");
        if (layersOpen)
        {
            DrawLayerNames(em);
        }
    }

    /// <summary>What a section of a page is for, dimmed and wrapped where the page ends.</summary>
    private static void Help(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        SaidWrapped(text);
        ImGui.PopStyleColor();
    }

    /// <summary>A layer's name while it is typed, by its number; made the layer's as its box is let go of.</summary>
    private readonly Draft<int, string> _projectLayerDraft = new();

    /// <summary>Why the name last typed for a layer could not be its, said under it until it is typed again.</summary>
    private (int Layer, string Why)? _projectLayerRefused;

    /// <summary>
    /// The project's 32 layers: Builtin Layer 0, Default, which cannot be renamed, and User Layers 1 to
    /// 31, each a box its name is typed in and kept as it is let go of, and beside a named one what the
    /// game's code calls it - <c>Layers.Player</c>.
    /// </summary>
    private void DrawLayerNames(float em)
    {
        LayersViewModel layers = _editor.Layers;
        if (layers.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        Help("What an entity belongs to, picked in the Inspector under its name. A camera draws only the layers its Culling Mask ticks, and physics and rays take them too. Not the order sprites are drawn in: that is Sorting Layers, above.");
        ImGui.BeginDisabled(layers.WhyNot is not null);
        float label = em * 8f;
        float box = em * 14f;
        float row = ImGui.GetFrameHeightWithSpacing();
        ImGui.BeginChild("##layer-names", new Vector2(0f, (row * 12) + (ImGui.GetStyle().WindowPadding.Y * 2f)), ImGuiChildFlags.Borders);
        for (int layer = 0; layer < LayerSettings.Count; layer++)
        {
            ImGui.PushID(layer);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(layer == LayerSettings.Default ? "Builtin Layer 0" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"User Layer {layer}"));
            ImGui.SameLine(label);
            ImGui.SetNextItemWidth(MathF.Min(box, ImGui.GetContentRegionAvail().X));
            ImGui.BeginDisabled(layer == LayerSettings.Default);
            string text = _projectLayerDraft.Shown(layer, layers.NameOf(layer) ?? string.Empty);
            if (ImGui.InputText("##name", ref text, (uint)LayerSettings.LongestName))
            {
                _projectLayerDraft.Type(layer, text);
            }

            if (_projectLayerDraft.Finished(layer, out string? given))
            {
                int named = layer;
                _projectLayerRefused = layers.WhyNotNamed(named, given) is { } why ? (named, why) : null;
                Later(() => layers.Rename(named, given));
            }

            SettingsPlaced($"layer-name:{layer}");
            ImGui.EndDisabled();
            if (layer != LayerSettings.Default && layers.CodeNameOf(layer) is { } code)
            {
                ImGui.SameLine();
                Dim(code);
                Tooltips.ForItem("What the game's code calls it, a constant its build writes");
            }

            if (_projectLayerRefused is { } refused && refused.Layer == layer)
            {
                SaidWrapped(refused.Why, WarningColor);
            }

            ImGui.PopID();
        }

        ImGui.EndChild();
        ImGui.EndDisabled();
    }

    /// <summary>
    /// The Layers page's Sorting Layers: the game's layers top to bottom, each drawn over those above
    /// it - Default first, kept there and always called Default - each a row whose handle is dragged
    /// to move it and whose name is typed over, + and the bin under them, and Sort Axis.
    /// </summary>
    private void DrawSortingLayers(ProjectSettingsViewModel settings, float em)
    {
        SortingLayersViewModel sorting = _editor.Sorting;

        if (!sorting.HasGame)
        {
            Said("No game is open: the editor's own scene has Default alone.");
            return;
        }

        if (sorting.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        ImGui.BeginDisabled(sorting.WhyNot is not null);
        Help("The order sprites are drawn in. A sprite or Sorting Group picks one as its Sorting Layer, and each layer is drawn over the layers above it in this list. Not what an entity's Layer is: that is Layers, below.");

        IReadOnlyList<SortingLayer> layers = sorting.Layers;
        float row = ImGui.GetFrameHeightWithSpacing();
        float handle = em * 3.2f;
        ImGui.BeginChild("##layers", new Vector2(0f, (row * Math.Min(layers.Count, 12)) + (ImGui.GetStyle().WindowPadding.Y * 2f)), ImGuiChildFlags.Borders);
        for (int at = 0; at < layers.Count; at++)
        {
            SortingLayer layer = layers[at];
            ImGui.PushID(unchecked((int)layer.Id));

            // The handle: Default's none, as it is never moved.
            string grip = at == 0 ? "  " : Icons.DotsSixVertical;
            if (Buttons.Selectable($"{grip} {at}##handle", sorting.Picked == layer.Id, ImGuiSelectableFlags.AllowOverlap, new Vector2(handle, ImGui.GetFrameHeight())))
            {
                sorting.Pick(layer.Id);
            }

            SettingsPlaced($"layer-handle:{layer.Name}");
            if (at > 0 && ImGui.IsItemActive() && !ImGui.IsItemHovered())
            {
                float dragged = ImGui.GetMouseDragDelta(ImGuiMouseButton.Left).Y;
                int to = at + (dragged < 0f ? -1 : 1);
                if (to >= 1 && to < layers.Count && sorting.Move(layer.Id, to))
                {
                    ImGui.ResetMouseDragDelta(ImGuiMouseButton.Left);
                }
            }

            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1f);
            if (at == 0)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(layer.Name);
            }
            else
            {
                string name = _layerTyped is { } typed && typed.Id == layer.Id ? typed.Text : layer.Name;
                if (ImGui.InputText("##name", ref name, NameLimit))
                {
                    _layerTyped = (layer.Id, name);
                }

                if (ImGui.IsItemActivated())
                {
                    sorting.Pick(layer.Id);
                }

                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    sorting.Rename(layer.Id, name);
                    _layerTyped = null;
                }
                else if (ImGui.IsItemDeactivated() && _layerTyped is { } left && left.Id == layer.Id)
                {
                    _layerTyped = null;
                }
            }

            SettingsPlaced($"layer:{layer.Name}");
            ImGui.PopID();
            if (at == 0)
            {
                Tooltips.ForItem("Default is always first, under the other layers, and always called Default");
            }
        }

        ImGui.EndChild();

        if (Buttons.Text($"{Icons.Plus}##add-layer"))
        {
            sorting.Add();
        }

        Tooltips.ForItem("Add a sorting layer, drawn over the others");
        SettingsPlaced("add-layer");
        ImGui.SameLine();
        bool removable = sorting.Picked is { } picked && picked != SortingLayers.Default;
        ImGui.BeginDisabled(!removable);
        if (Buttons.Text($"{Icons.Trash}##remove-layer") && sorting.Picked is { } gone)
        {
            sorting.Remove(gone);
        }

        ImGui.EndDisabled();
        Tooltips.ForItem("Remove the sorting layer picked: a sprite on it is drawn on Default");
        SettingsPlaced("remove-layer");

        ImGui.Spacing();
        SettingsLabel(settings, "Sort Axis", em * 11f);
        if (ImGui.RadioButton("Z", sorting.Axis == SortAxis.Z))
        {
            sorting.SetAxis(SortAxis.Z);
        }

        SettingsPlaced("axis:Z");
        ImGui.SameLine();
        if (ImGui.RadioButton("Y", sorting.Axis == SortAxis.Y))
        {
            sorting.SetAxis(SortAxis.Y);
        }

        SettingsPlaced("axis:Y");
        ImGui.PushTextWrapPos(0f);
        Said(sorting.Axis == SortAxis.Y
            ? "Of two sprites on one layer at one order, the one lower in the world is drawn over the other, as in a game seen from above."
            : "Of two sprites on one layer at one order, the one further along +Z is drawn over the other.");
        ImGui.PopTextWrapPos();
        ImGui.EndDisabled();
    }

    /// <summary>
    /// Project Settings' Input page, in three columns: the game's action maps; the picked map's
    /// actions with their bindings under each, a composite's parts under it; and what is picked -
    /// a map's name, priority and whether it is on at start, an action's name and type, a binding's
    /// path, chosen from a menu or by Listen, its dead zone, scale and inversion.
    /// </summary>
    /// <remarks>
    /// Every change is written to <c>settings/input.json</c> as it is made, a step of the undo, and
    /// told to the world, a playing game keeping what each player has; see
    /// <see cref="InputActionsViewModel"/>. Rows are dragged to move them, and a right-click
    /// duplicates or deletes one, as Delete does.
    /// </remarks>
    private void DrawInput(float em)
    {
        InputActionsViewModel input = _editor.Input;
        ImGui.TextUnformatted($"{Icons.Keyboard} {ProjectSettingsViewModel.InputCategory}");
        ImGui.Separator();

        if (!input.HasGame)
        {
            Said("No game is open: the editor's own scene has the default input actions.");
            return;
        }

        ImGui.PushTextWrapPos(0f);
        if (input.Problem is { } problem)
        {
            Said(problem, WarningColor);
        }

        if (input.Said is { } said)
        {
            Said(said);
        }

        ImGui.PopTextWrapPos();

        ImGui.BeginDisabled(!input.HasPlayersBindings);
        if (Buttons.Text($"{Icons.ArrowCounterClockwise}  Forget Players' Bindings"))
        {
            input.ForgetPlayersBindings();
        }

        ImGui.EndDisabled();
        Tooltips.ForItem(input.HasPlayersBindings
            ? "What the players of the game played here bound of their own, kept in the project's cache apart from the built game's: forgotten, each has the game's bindings again"
            : "The players of the game played here have bound nothing of their own");
        SettingsPlaced("input-forget");

        ImGui.BeginDisabled(input.WhyNot is not null);
        float wide = ImGui.GetContentRegionAvail().X;
        ImGui.BeginChild("##input-maps", new Vector2(MathF.Max(em * 8f, wide * 0.2f), 0f), ImGuiChildFlags.Borders);
        DrawInputMaps(input);
        ImGui.EndChild();
        ImGui.SameLine();
        ImGui.BeginChild("##input-actions", new Vector2(MathF.Max(em * 12f, wide * 0.42f), 0f), ImGuiChildFlags.Borders);
        DrawInputActions(input, em);
        ImGui.EndChild();
        SettingsPlaced("input-actions");
        ImGui.SameLine();
        ImGui.BeginChild("##input-properties", Vector2.Zero, ImGuiChildFlags.Borders);
        DrawInputProperties(input, em);
        ImGui.EndChild();
        ImGui.EndDisabled();
    }

    /// <summary>A column's name, and a + at its right end; whether the + was pressed.</summary>
    private bool InputColumnHead(string title, string add, string tip, bool can = true)
    {
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        Said(title);
        ImGui.SameLine(right - ImGui.GetFrameHeight());
        ImGui.BeginDisabled(!can);
        bool pressed = Buttons.Text($"{Icons.Plus}##{add}", new Vector2(ImGui.GetFrameHeight()));
        ImGui.EndDisabled();
        Tooltips.ForItem(tip);
        SettingsPlaced(add);
        return pressed;
    }

    /// <summary>Which way a row held and dragged off itself goes: one up, one down, or none.</summary>
    private static int Dragged()
    {
        if (!ImGui.IsItemActive() || ImGui.IsItemHovered())
        {
            return 0;
        }

        return ImGui.GetMouseDragDelta(ImGuiMouseButton.Left).Y < 0f ? -1 : 1;
    }

    /// <summary>Whether Delete was pressed with the column drawing now holding the keyboard.</summary>
    private bool DeleteInColumn() =>
        !_editor.Input.Listening && ImGui.IsWindowFocused() && !ImGui.GetIO().WantTextInput && ImGui.IsKeyPressed(ImGuiKey.Delete, false);

    private void DrawInputMaps(InputActionsViewModel input)
    {
        if (InputColumnHead("Maps", "input-add-map", "Add an action map"))
        {
            input.AddMap();
        }

        IReadOnlyList<InputMap> maps = input.Actions.Maps;
        for (int at = 0; at < maps.Count; at++)
        {
            InputMap map = maps[at];
            ImGui.PushID(at);
            bool picked = input.Picked.Map == at;
            if (Buttons.Selectable(map.Name, picked, ImGuiSelectableFlags.AllowOverlap))
            {
                input.Pick(new InputPick(at));
            }

            SettingsPlaced($"input-map:{map.Name}");
            int to = at + Dragged();
            if (to != at && to >= 0 && to < maps.Count && input.MoveMap(at, to))
            {
                ImGui.ResetMouseDragDelta(ImGuiMouseButton.Left);
            }

            if (ImGui.BeginPopupContextItem("##map-menu"))
            {
                if (Buttons.MenuItem($"{Icons.Copy}  Duplicate"))
                {
                    input.DuplicateMap(at);
                }

                if (Buttons.MenuItem($"{Icons.Trash}  Delete"))
                {
                    input.RemoveMap(at);
                }

                ImGui.EndPopup();
            }

            if (!map.Enabled)
            {
                ImGui.SameLine();
                Said("off");
            }

            ImGui.PopID();
        }

        if (DeleteInColumn() && input.PickedMap is not null)
        {
            input.RemoveMap(input.Picked.Map);
        }
    }

    private void DrawInputActions(InputActionsViewModel input, float em)
    {
        InputMap? map = input.PickedMap;
        if (InputColumnHead(map is null ? "Actions" : $"Actions of {map.Name}", "input-add-action", "Add an action to the map", map is not null))
        {
            input.AddAction();
        }

        if (map is null)
        {
            Said("Pick a map.");
            return;
        }

        int index = input.Picked.Map;
        float typeAt = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("Vector2").X;
        for (int at = 0; at < map.Actions.Count; at++)
        {
            InputAction action = map.Actions[at];
            ImGui.PushID(at);
            bool picked = input.Picked.Action == at && input.Picked.Binding is null;
            if (Buttons.Selectable($"{Icons.Lightning}  {action.Name}", picked, ImGuiSelectableFlags.AllowOverlap))
            {
                input.Pick(new InputPick(index, at));
            }

            SettingsPlaced($"input-action:{action.Name}");
            int to = at + Dragged();
            if (to != at && to >= 0 && to < map.Actions.Count && input.MoveAction(index, at, to))
            {
                ImGui.ResetMouseDragDelta(ImGuiMouseButton.Left);
            }

            if (ImGui.BeginPopupContextItem("##action-menu"))
            {
                input.Pick(new InputPick(index, at));
                DrawAddBindingItems(input, action);
                ImGui.Separator();
                if (Buttons.MenuItem($"{Icons.Copy}  Duplicate"))
                {
                    input.DuplicateAction(index, at);
                }

                if (Buttons.MenuItem($"{Icons.Trash}  Delete"))
                {
                    input.RemoveAction(index, at);
                }

                ImGui.EndPopup();
            }

            ImGui.SameLine(typeAt);
            Said(action.Type.ToString());

            ImGui.Indent(em);
            for (int bound = 0; bound < action.Bindings.Count; bound++)
            {
                DrawInputBindingRow(input, index, at, action, bound, em);
            }

            ImGui.Unindent(em);
            ImGui.PopID();
        }

        if (DeleteInColumn())
        {
            if (input.PickedBinding is { } gone && input.Picked.Part is null)
            {
                input.RemoveBinding(index, input.Picked.Action!.Value, gone.Id);
            }
            else if (input.PickedAction is not null && input.Picked.Binding is null)
            {
                input.RemoveAction(index, input.Picked.Action!.Value);
            }
        }
    }

    private void DrawInputBindingRow(InputActionsViewModel input, int map, int action, InputAction owner, int at, float em)
    {
        InputBinding binding = owner.Bindings[at];
        ImGui.PushID(unchecked((int)binding.Id) ^ (int)(binding.Id >> 32));
        bool picked = input.Picked.Action == action && input.Picked.Binding == binding.Id && input.Picked.Part is null;
        string icon = binding.Source is { } source ? DeviceIcon(source) : Icons.Keyboard;
        if (Buttons.Selectable($"{icon}  {InputActionsViewModel.Describe(binding)}", picked, ImGuiSelectableFlags.AllowOverlap))
        {
            input.Pick(new InputPick(map, action, binding.Id));
        }

        SettingsPlaced($"input-binding:{owner.Name}:{at}");
        int to = at + Dragged();
        if (to != at && to >= 0 && to < owner.Bindings.Count && input.MoveBinding(map, action, binding.Id, to))
        {
            ImGui.ResetMouseDragDelta(ImGuiMouseButton.Left);
        }

        if (ImGui.BeginPopupContextItem("##binding-menu"))
        {
            input.Pick(new InputPick(map, action, binding.Id));
            if (Buttons.MenuItem($"{Icons.Copy}  Duplicate"))
            {
                input.DuplicateBinding(map, action, binding.Id);
            }

            if (Buttons.MenuItem($"{Icons.Trash}  Delete"))
            {
                input.RemoveBinding(map, action, binding.Id);
            }

            ImGui.EndPopup();
        }

        if (binding.IsComposite)
        {
            ImGui.Indent(em);
            float sourceAt = ImGui.GetCursorPosX() + (em * 4.5f);
            foreach (CompositePart part in binding.Parts)
            {
                bool on = input.Picked.Action == action && input.Picked.Binding == binding.Id && input.Picked.Part == part.Name;
                if (Buttons.Selectable($"{PartName(part.Name)}##{part.Name}", on, ImGuiSelectableFlags.AllowOverlap))
                {
                    input.Pick(new InputPick(map, action, binding.Id, part.Name));
                }

                SettingsPlaced($"input-part:{owner.Name}:{at}:{part.Name}");
                ImGui.SameLine(sourceAt);
                ImGui.TextUnformatted($"{DeviceIcon(part.Source)}  {InputActionsViewModel.Describe(part.Source)}");
            }

            ImGui.Unindent(em);
        }

        ImGui.PopID();
    }

    /// <summary>The items that add a binding to <paramref name="action"/>: one source, and the composites its type takes.</summary>
    private void DrawAddBindingItems(InputActionsViewModel input, InputAction action)
    {
        if (Buttons.MenuItem($"{Icons.Plus}  Binding"))
        {
            input.AddBinding(NewBinding.Single);
        }

        SettingsPlaced("input-add-binding-item");

        if (action.Type == ActionType.Vector2 && Buttons.MenuItem($"{Icons.Plus}  Up/Down/Left/Right Composite"))
        {
            input.AddBinding(NewBinding.VectorComposite);
        }

        if (action.Type == ActionType.Axis && Buttons.MenuItem($"{Icons.Plus}  Negative/Positive Composite"))
        {
            input.AddBinding(NewBinding.AxisComposite);
        }
    }

    private void DrawInputProperties(InputActionsViewModel input, float em)
    {
        ImGui.AlignTextToFramePadding();
        Said("Properties");
        float column = em * 6.5f;
        if (input.PickedMap is not { } map)
        {
            return;
        }

        InputPick pick = input.Picked;
        if (pick.Action is null)
        {
            InputLabel("Name", column);
            DrawInputName($"map:{map.Id}", map.Name, name => input.RenameMap(pick.Map, name));
            InputLabel("Priority", column);
            int priority = map.Priority;
            if (ImGui.InputInt("##priority", ref priority))
            {
                input.SetPriority(pick.Map, priority);
            }

            SettingsPlaced("input-priority");
            InputLabel("On at Start", column);
            bool on = map.Enabled;
            if (ImGui.Checkbox("##on-at-start", ref on))
            {
                input.SetOnAtStart(pick.Map, on);
            }

            SettingsPlaced("input-on-at-start");
            Wrapped($"Of two maps a player has on that bind one key, the higher priority has it. A game switches a map with input.Enable({input.PickedCodeName}) and input.Disable.");
            return;
        }

        if (input.PickedAction is not { } action)
        {
            return;
        }

        if (pick.Binding is null)
        {
            InputLabel("Name", column);
            DrawInputName($"action:{action.Id}", action.Name, name => input.RenameAction(pick.Map, pick.Action.Value, name));
            InputLabel("Type", column);
            ImGui.SetNextItemWidth(-1f);
            if (ImGui.BeginCombo("##type", action.Type.ToString()))
            {
                foreach (ActionType type in Enum.GetValues<ActionType>())
                {
                    if (Buttons.Selectable(type.ToString(), type == action.Type))
                    {
                        input.SetType(pick.Map, pick.Action.Value, type);
                    }
                }

                ImGui.EndCombo();
            }

            SettingsPlaced("input-type");
            if (Buttons.Text($"{Icons.Plus}  Binding"))
            {
                ImGui.OpenPopup("##add-binding");
            }

            Tooltips.ForItem("An action can have several; the strongest wins each frame");

            SettingsPlaced("input-add-binding");
            if (ImGui.BeginPopup("##add-binding"))
            {
                DrawAddBindingItems(input, action);
                ImGui.EndPopup();
            }

            ImGui.PushTextWrapPos(0f);
            Said(action.Type switch
            {
                ActionType.Button => "Pressed or not, how far between zero and one: held past halfway.",
                ActionType.Axis => "One number, negative one to one.",
                _ => "Two numbers, up positive.",
            });
            Said($"In code: input.Pressed({input.PickedCodeName})");
            ImGui.PopTextWrapPos();
            return;
        }

        if (input.PickedBinding is not { } binding)
        {
            return;
        }

        if (pick.Part is { } part)
        {
            InputLabel(PartName(part), column);
            DrawInputPath(input, action, binding, binding.Parts.First(kept => kept.Name == part).Source);
            return;
        }

        if (binding.Source is { } source)
        {
            InputLabel("Path", column);
            DrawInputPath(input, action, binding, source);
        }
        else
        {
            InputLabel("Composite", column);
            ImGui.TextUnformatted(InputActionsViewModel.Describe(binding));
            Wrapped("Pick a part under it to bind it.");
        }

        InputLabel("Dead Zone", column);
        bool stick = binding.Source is { Kind: SourceKind.Stick or SourceKind.Axis };
        float deadzone = binding.Deadzone ?? (stick ? InputBinding.StickDeadzone : 0f);
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.DragFloat("##deadzone", ref deadzone, 0.005f, 0f, 0.99f, "%.3f"))
        {
            input.SetDeadzone(deadzone);
        }

        Tooltips.ForItem(binding.Deadzone is null ? "The engine's own: 0.2 for a stick, zero for the rest" : "How far from zero it must go before it reads anything");
        SettingsPlaced("input-deadzone");
        InputLabel("Scale", column);
        float scale = binding.Scale;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.DragFloat("##scale", ref scale, 0.01f))
        {
            input.SetScale(scale);
        }

        SettingsPlaced("input-scale");
        bool invertX = binding.InvertX;
        if (action.Type == ActionType.Vector2)
        {
            InputLabel("Invert X", column);
            if (ImGui.Checkbox("##invert-x", ref invertX))
            {
                input.SetInvertX(invertX);
            }

            InputLabel("Invert Y", column);
            bool invertY = binding.InvertY;
            if (ImGui.Checkbox("##invert-y", ref invertY))
            {
                input.SetInvertY(invertY);
            }
        }
        else
        {
            InputLabel("Invert", column);
            if (ImGui.Checkbox("##invert", ref invertX))
            {
                input.SetInvertX(invertX);
            }
        }

        if (Buttons.Text($"{Icons.Trash}  Delete Binding"))
        {
            input.RemoveBinding(pick.Map, pick.Action.Value, binding.Id);
        }
    }

    /// <summary>
    /// The binding's path, a button opening Listen and the keys, mouse and gamepad inputs that fit
    /// the binding; while it listens, a button that stops.
    /// </summary>
    private void DrawInputPath(InputActionsViewModel input, InputAction action, InputBinding binding, BindingSource source)
    {
        string? part = input.Picked.Part;
        bool listening = input.Listening;
        if (listening)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
        }

        string label = listening
            ? $"{Icons.Ear}  Listening: press a key or a button"
            : $"{DeviceIcon(source)}  {InputActionsViewModel.Describe(source)}";
        if (Buttons.Text($"{label}##path", new Vector2(-1f, 0f)))
        {
            if (listening)
            {
                input.StopListening();
            }
            else
            {
                ImGui.OpenPopup("##path-menu");
            }
        }

        if (listening)
        {
            ImGui.PopStyleColor();
        }

        Tooltips.ForItem(listening ? "Click to stop listening" : $"{InputActionsViewModel.DeviceOf(source)}: choose what it reads, or listen for it");
        SettingsPlaced("input-path");

        if (!ImGui.BeginPopup("##path-menu"))
        {
            return;
        }

        if (Buttons.MenuItem($"{Icons.Ear}  Listen"))
        {
            input.Listen();
        }

        SettingsPlaced("input-listen");

        Tooltips.ForItem("The next key, gamepad button, stick pushed past halfway, or the mouse's middle or side button; its left and right are picked from Mouse");
        ImGui.Separator();

        bool Fits(BindingSource candidate)
        {
            InputBinding tried = part is { } named
                ? binding with { Parts = [.. binding.Parts.Select(kept => kept.Name == named ? kept with { Source = candidate } : kept)] }
                : binding with { Source = candidate };
            return tried.Problem(action.Type) is null;
        }

        void Menu(string title, IEnumerable<BindingSource> sources)
        {
            List<BindingSource> fitting = [.. sources.Where(Fits)];
            if (fitting.Count == 0 || !Buttons.BeginMenu(title))
            {
                return;
            }

            foreach (BindingSource candidate in fitting)
            {
                if (Buttons.MenuItem(InputActionsViewModel.Describe(candidate), string.Empty, candidate == source))
                {
                    input.SetSource(candidate);
                }
            }

            ImGui.EndMenu();
        }

        Menu($"{Icons.Keyboard}  Keyboard", Enum.GetValues<Key>().Select(BindingSource.Of));
        Menu($"{Icons.Mouse}  Mouse", Enum.GetValues<MouseInput>().Select(BindingSource.Of));
        Menu(
            $"{Icons.GameController}  Gamepad",
            Enum.GetValues<GamepadButton>().Select(BindingSource.Of)
                .Concat(Enum.GetValues<GamepadAxis>().Select(BindingSource.Of))
                .Concat(Enum.GetValues<GamepadStick>().Select(BindingSource.Of)));
        ImGui.EndPopup();
    }

    /// <summary>A name typed over on the Input page, renamed as it is let go of.</summary>
    private void DrawInputName(string key, string name, Func<string, bool> rename)
    {
        string text = _inputTyped is { } typed && typed.Key == key ? typed.Text : name;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputText("##name", ref text, NameLimit))
        {
            _inputTyped = (key, text);
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            rename(text);
            _inputTyped = null;
        }
        else if (ImGui.IsItemDeactivated() && _inputTyped is { } left && left.Key == key)
        {
            _inputTyped = null;
        }

        SettingsPlaced("input-name");
    }

    /// <summary>A property's label on the Input page, and its field after it at <paramref name="column"/>.</summary>
    private static void InputLabel(string label, float column)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
        ImGui.SameLine(column);
        ImGui.SetNextItemWidth(-1f);
    }

    /// <summary>A composite's part as the page names it: Up, Negative.</summary>
    private static string PartName(string part) => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..];

    /// <summary>The icon of the device a source is on.</summary>
    private static string DeviceIcon(BindingSource source) => source.Kind switch
    {
        SourceKind.Key => Icons.Keyboard,
        SourceKind.Mouse => Icons.Mouse,
        _ => Icons.GameController,
    };

    /// <summary>A field's label, lit when the search finds it, and the field after it at <paramref name="column"/>, as wide as there is room.</summary>
    private static void SettingsLabel(ProjectSettingsViewModel settings, string label, float column)
    {
        ImGui.AlignTextToFramePadding();
        if (settings.Found(label))
        {
            Said(label, FoundColor);
        }
        else
        {
            ImGui.TextUnformatted(label);
        }

        ImGui.SameLine(column);
        ImGui.SetNextItemWidth(-1f);
    }

    /// <summary>Saves Player once the field just drawn is let go of after an edit, and keeps where it was.</summary>
    private void SettingsFinished(string key)
    {
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            _settingsLater += _editor.ProjectSettings.Save;
        }

        SettingsPlaced(key);
    }

    /// <summary>
    /// A platform's icon in layers: the icon as the platform shows it - a Mac's on its plate, an
    /// Android app's as a launcher cuts it, an iOS app's as a home screen rounds it - then its
    /// Background, an image or a color, its Foreground, and on Android its Monochrome, each image a
    /// slot that takes one dropped on it or picked. Until any is set, the Default Icon fills the shape.
    /// </summary>
    private void DrawLayeredIcon(ProjectSettingsViewModel settings, float column, LayeredPlatform platform)
    {
        string key = platform switch { LayeredPlatform.Mac => "mac", LayeredPlatform.Android => "android", _ => "ios" };
        uint first = LayeredIconTextures - IconTextures + (4u * (uint)platform);
        IconLayers layers = settings.LayersOf(platform);

        ImGui.Spacing();
        ImGui.SeparatorText("Icon");

        // The icon as the platform shows it, beside the rows that make it.
        float shown = ProjectSettingsViewModel.SlotSize * 0.75f;
        Vector2 at = ImGui.GetCursorScreenPos() + new Vector2(column, 0f);
        ImGui.SetCursorScreenPos(at);
        ImGui.Dummy(new Vector2(shown));
        SettingsPlaced($"{key}-icon-shown");
        bool drawn = IconImage(first, settings.LayeredPicture(platform, (int)shown), at, shown, 1f);
        Tooltips.ForItem(platform switch
        {
            LayeredPlatform.Mac => "What a Mac shows: the layers on its rounded plate, the Default Icon filling it until any is set",
            LayeredPlatform.Android => "What a phone's launcher shows, cut here by a circle and by its own shape there; the Default Icon filling it until any is set",
            _ => "What an iPhone's home screen shows: the layers filling the square it rounds, white where they leave it clear; the Default Icon filling it until any is set",
        });
        if (!drawn)
        {
            ImGui.SameLine();
            Said(layers.SaysNothing && settings.Icon is null ? "None: give the game a Default Icon, or set its layers" : "Not shown");
        }

        SettingsLabel(settings, "Background", column);
        int kind = settings.BackgroundIsColor(platform) ? 1 : 0;
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 5.5f);
        if (ImGui.Combo($"##{key}-background-kind", ref kind, "Image\0Color\0"))
        {
            int chosen = kind;
            _settingsLater += () => settings.SetIconBackgroundColor(platform, chosen == 1 ? IconLayers.DefaultColor : null);
        }

        SettingsPlaced($"{key}-background-kind");
        ImGui.SameLine();
        if (kind == 1)
        {
            uint rgba = layers.ColorValue;
            Vector3 color = new((rgba >> 24) / 255f, ((rgba >> 16) & 0xFF) / 255f, ((rgba >> 8) & 0xFF) / 255f);
            if (ImGui.ColorEdit3($"##{key}-background-color", ref color, ImGuiColorEditFlags.DisplayHex))
            {
                string hex = string.Create(CultureInfo.InvariantCulture, $"#{(int)MathF.Round(color.X * 255f):x2}{(int)MathF.Round(color.Y * 255f):x2}{(int)MathF.Round(color.Z * 255f):x2}");
                settings.SetIconBackgroundColor(platform, hex);
            }

            SettingsPlaced($"{key}-background-color");
            Tooltips.ForItem("The color under the foreground, filling the shape");
        }
        else
        {
            DrawLayerSlot(settings, platform, IconLayer.Background, key, first + 1, layers.Background, layers.SaysNothing ? "Default Icon" : "None");
        }

        SettingsLabel(settings, "Foreground", column);
        DrawLayerSlot(settings, platform, IconLayer.Foreground, key, first + 2, layers.Foreground, "None");

        if (platform == LayeredPlatform.Android)
        {
            SettingsLabel(settings, "Monochrome", column);
            DrawLayerSlot(settings, platform, IconLayer.Monochrome, key, first + 3, layers.Monochrome, "None");
        }
    }

    /// <summary>
    /// One layer's slot: its picture, which an image dropped on it from the Project panel takes and a
    /// click lists the project's images for, and its path, or what stands in for it.
    /// </summary>
    private void DrawLayerSlot(ProjectSettingsViewModel settings, LayeredPlatform platform, IconLayer layer, string key, uint slot, SettingsImage? image, string none)
    {
        float box = ImGui.GetFrameHeight() * 1.6f;
        string id = $"{key}-{layer.ToString().ToLowerInvariant()}";
        ImGuiStylePtr style = ImGui.GetStyle();
        Vector2 min = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton($"##{id}", new Vector2(box)))
        {
            ImGui.OpenPopup($"##{id}-choices");
        }

        SettingsPlaced(id);
        string? dropped = ImageDropped();
        Tooltips.ForItem(layer switch
        {
            IconLayer.Background => "The image under the rest, filling the shape: drop one here, or click to pick one",
            IconLayer.Foreground => "The image over the background, keeping its own margin, as the platform's own tools make one: drop one here, or click to pick one",
            _ => "The layer a themed launcher tints, Android 13 on, its alpha alone read: drop one here, or click to pick one",
        });

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + new Vector2(box), ImGui.GetColorU32(ImGuiCol.FrameBg), style.FrameRounding);
        draw.AddRect(min, min + new Vector2(box), ImGui.GetColorU32(image is not null ? ImGuiCol.ButtonActive : ImGuiCol.Border), style.FrameRounding);
        if (image is not null)
        {
            float inner = box - 4f;
            IconImage(slot, settings.Picture(image, (int)inner), min + new Vector2(2f), inner, 1f);
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        if (image is null)
        {
            Said(none);
        }
        else
        {
            ImGui.TextUnformatted(image.Path);
        }

        if (ImageChoices($"##{id}-choices", "None", id) is { } picked)
        {
            dropped = picked;
        }

        if (dropped is not null)
        {
            _settingsLater += () => settings.SetIconLayer(platform, layer, dropped);
        }
    }

    /// <summary>What a keystore's or a key's password field holds while it is typed into, before it is taken.</summary>
    private string _keystorePassword = string.Empty;
    private string _keyPassword = string.Empty;
    private bool _rememberKeystore = true;
    private bool _rememberKey = true;

    /// <summary>A keystore a dialog chose, taken on the interface thread.</summary>
    private string? _chosenKeystore;

    /// <summary>The New Keystore window's fields.</summary>
    private string _newKeystore = string.Empty;
    private string _newAlias = string.Empty;
    private string _newPassword = string.Empty;
    private string _newConfirm = string.Empty;
    private string _newOwner = string.Empty;
    private bool _newRemember = true;
    private string? _newProblem;
    private bool _openNewKeystore;

    /// <summary>
    /// Android's Publishing: whether a build is signed with the game's release key; the keystore it
    /// is in, chosen or made; its password and the key's, each held while the editor runs and
    /// remembered on this computer where ticked, or said to be given by the environment; and the key,
    /// from those the keystore holds once it is opened.
    /// </summary>
    private void DrawPublishing(ProjectSettingsViewModel settings, float column)
    {
        settings.Poll();
        if (Interlocked.Exchange(ref _chosenKeystore, null) is { } chosen)
        {
            settings.SetAndroidKeystore(chosen);
            _settingsLater += settings.Save;
        }

        ImGui.Spacing();
        ImGui.SeparatorText("Publishing");

        SettingsLabel(settings, "Release Key", column);
        bool release = settings.AndroidReleaseKey;
        if (ImGui.Checkbox("##android-release-key", ref release))
        {
            settings.AndroidReleaseKey = release;
            _settingsLater += settings.Save;
        }

        SettingsPlaced("android-release-key");
        Tooltips.ForItem("Signed with the game's own release key, which Google Play takes; off, with this computer's debug key, which a phone installs and Play refuses");

        ImGui.BeginDisabled(!settings.AndroidReleaseKey);
        float em = ImGui.GetFontSize();
        SettingsLabel(settings, "Keystore", column);
        string keystore = settings.AndroidKeystore;
        float buttons = (em * 2.2f) + (em * 4.2f) + (ImGui.GetStyle().ItemSpacing.X * 2f);
        ImGui.SetNextItemWidth(Math.Max(em * 6f, ImGui.GetContentRegionAvail().X - buttons));
        if (ImGui.InputText("##android-keystore", ref keystore, 1024))
        {
            settings.SetAndroidKeystore(keystore);
        }

        SettingsFinished("android-keystore");
        Tooltips.ForItem("The file the release key is in, under the game's folder or anywhere: keep it out of version control and backed up, as an app signed with a key lost can never be updated");
        ImGui.SameLine();
        if (Buttons.Text("…##android-keystore-pick", new Vector2(em * 2.2f, 0f)))
        {
            Files.AskForKeystore(_editor.Project.Home, picked => Volatile.Write(ref _chosenKeystore, picked));
        }

        SettingsPlaced("android-keystore-pick");
        Tooltips.ForItem("Choose a keystore");
        ImGui.SameLine();
        if (Buttons.Text("New…##android-keystore-new", new Vector2(em * 4.2f, 0f)))
        {
            _openNewKeystore = true;
            _newKeystore = Path.Combine(_editor.Project.Home, $"{(settings.Product.Length > 0 ? settings.Product : "game")}.keystore");
            _newAlias = (settings.Product.Length > 0 ? settings.Product : "game").ToLowerInvariant().Replace(' ', '-');
            _newPassword = _newConfirm = string.Empty;
            _newOwner = settings.Company;
            _newProblem = null;
        }

        SettingsPlaced("android-keystore-new");
        Tooltips.ForItem("Make a keystore with a key in it, with Java's keytool");

        DrawPasswordRow(
            settings,
            column,
            "Keystore Password",
            "android-keystore-password",
            ref _keystorePassword,
            ref _rememberKeystore,
            settings.KeystorePasswordHeld,
            settings.KeystorePasswordRemembered,
            settings.KeystorePasswordGiven ? AndroidSigning.KeystorePasswordVariable : null,
            settings.SetKeystorePassword,
            settings.RememberKeystorePassword,
            "The keystore's password, held while the editor runs; ticked, remembered on this computer in its own store of passwords, never in the project");

        SettingsLabel(settings, "Key Alias", column);
        string alias = settings.AndroidKeyAlias;
        ImGui.SetNextItemWidth(-1f);
        if (settings.KeyAliases.Count > 0)
        {
            if (ImGui.BeginCombo("##android-key-alias", alias.Length > 0 ? alias : "None"))
            {
                foreach (string key in settings.KeyAliases)
                {
                    if (Buttons.Selectable(key, key == alias))
                    {
                        settings.SetAndroidKeyAlias(key);
                        _settingsLater += settings.Save;
                    }
                }

                ImGui.EndCombo();
            }

            SettingsPlaced("android-key-alias");
        }
        else
        {
            if (ImGui.InputText("##android-key-alias", ref alias, NameLimit))
            {
                settings.SetAndroidKeyAlias(alias);
            }

            SettingsFinished("android-key-alias");
        }

        Tooltips.ForItem("The key in the keystore the app is signed with, listed once the keystore's password opens it");

        DrawPasswordRow(
            settings,
            column,
            "Key Password",
            "android-key-password",
            ref _keyPassword,
            ref _rememberKey,
            settings.KeyPasswordHeld,
            settings.KeyPasswordRemembered,
            settings.KeyPasswordGiven ? AndroidSigning.KeyPasswordVariable : null,
            settings.SetKeyPassword,
            settings.RememberKeyPassword,
            "The key's own password, where it has one; empty, the key is opened with the keystore's, as a keystore New… makes is");

        DrawGooglePlayKey(settings, column);
        DrawCloudKey(settings, column, GamePlatform.Android, watched: settings.AndroidReleaseKey);
        if (settings.KeytoolBusy)
        {
            Said("Opening the keystore…");
        }

        Warned(settings.KeystoreProblem);
        ImGui.EndDisabled();
        DrawNewKeystore(settings);
    }

    /// <summary>
    /// A password's row: a field that never shows what is held, saying so in its hint, which takes
    /// what is typed as Enter is pressed or it is left; Remember beside it; or, where the environment
    /// gives it, which variable.
    /// </summary>
    private void DrawPasswordRow(ProjectSettingsViewModel settings, float column, string label, string key, ref string typed, ref bool remember, bool held, bool remembered, string? given, Action<string, bool> take, Action<bool> keep, string tooltip)
    {
        SettingsLabel(settings, label, column);
        if (given is not null)
        {
            Said($"given in {given}");
            SettingsPlaced(key);
            return;
        }

        float em = ImGui.GetFontSize();
        ImGui.SetNextItemWidth(Math.Max(em * 6f, ImGui.GetContentRegionAvail().X - (em * 7f)));
        string hint = held ? (remembered ? "remembered on this computer" : "held until the editor closes") : string.Empty;
        ImGui.InputTextWithHint($"##{key}", hint, ref typed, 256, ImGuiInputTextFlags.Password);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            take(typed, remember);
            typed = string.Empty;
        }

        SettingsPlaced(key);
        Tooltips.ForItem(tooltip);
        ImGui.SameLine();
        bool ticked = held ? remembered : remember;
        if (ImGui.Checkbox($"Remember##{key}-remember", ref ticked))
        {
            remember = ticked;
            if (held)
            {
                // The password held, remembered on this computer or forgotten there, still held.
                keep(ticked);
            }
        }

        SettingsPlaced($"{key}-remember");
        Tooltips.ForItem("Remembered on this computer, in its own store of passwords, so it is not typed again; never written into the project");
    }

    /// <summary>
    /// The New Keystore window: where it is made, its key's alias, its password twice, who its
    /// certificate says made it, and Remember; Make makes it with Java's keytool and chooses it.
    /// </summary>
    private void DrawNewKeystore(ProjectSettingsViewModel settings)
    {
        if (_openNewKeystore)
        {
            _openNewKeystore = false;
            ImGui.OpenPopup("New Keystore##android");
        }

        bool open = true;
        ImGui.SetNextWindowSize(new Vector2(ImGui.GetFontSize() * 30f, 0f), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal("New Keystore##android", ref open, ImGuiWindowFlags.NoResize))
        {
            return;
        }

        float em = ImGui.GetFontSize();
        float column = em * 8f;
        if (Interlocked.Exchange(ref _chosenNewKeystore, null) is { } chosen)
        {
            _newKeystore = chosen;
        }

        InputLabel("File", column);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - (em * 2.2f) - ImGui.GetStyle().ItemSpacing.X);
        ImGui.InputText("##new-keystore-file", ref _newKeystore, 1024);
        SettingsPlaced("new-keystore-file");
        ImGui.SameLine();
        if (Buttons.Text("…##new-keystore-pick", new Vector2(em * 2.2f, 0f)))
        {
            Files.AskToSaveKeystore(Path.GetDirectoryName(_newKeystore), Path.GetFileName(_newKeystore), picked => Volatile.Write(ref _chosenNewKeystore, picked));
        }

        InputLabel("Key Alias", column);
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputText("##new-keystore-alias", ref _newAlias, NameLimit);
        SettingsPlaced("new-keystore-alias");

        InputLabel("Password", column);
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputText("##new-keystore-password", ref _newPassword, 256, ImGuiInputTextFlags.Password);
        SettingsPlaced("new-keystore-password");

        InputLabel("Confirm", column);
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputText("##new-keystore-confirm", ref _newConfirm, 256, ImGuiInputTextFlags.Password);
        SettingsPlaced("new-keystore-confirm");

        InputLabel("Name", column);
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputText("##new-keystore-owner", ref _newOwner, NameLimit);
        SettingsPlaced("new-keystore-owner");
        Tooltips.ForItem("Who the key's certificate says made the app: your name, or your company's");

        ImGui.Checkbox("Remember the password on this computer##new-keystore-remember", ref _newRemember);
        SettingsPlaced("new-keystore-remember");

        if (_newProblem is { } problem)
        {
            Wrapped(problem, WarningColor);
        }

        ImGui.Spacing();
        bool busy = settings.KeytoolBusy;
        ImGui.BeginDisabled(busy);
        if (Buttons.Text(busy ? "Making…" : "Make"))
        {
            _newProblem = _newPassword != _newConfirm ? "the two passwords are not the same"
                : settings.MakeKeystore(_newKeystore, _newAlias, _newPassword, _newOwner, _newRemember);
            if (_newProblem is null)
            {
                _newPassword = _newConfirm = string.Empty;
                _makingKeystore = true;
            }
        }

        SettingsPlaced("new-keystore-make");
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (Buttons.Text("Cancel"))
        {
            open = false;
        }

        // Made, the keystore is chosen and the window closes; refused, it says why.
        if (_makingKeystore && !busy)
        {
            _makingKeystore = false;
            if (settings.KeystoreProblem is { } refused)
            {
                _newProblem = refused;
            }
            else
            {
                open = false;
            }
        }

        if (!open)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private string? _chosenNewKeystore;
    private bool _makingKeystore;

    /// <summary>What is wrong with the field above, in the warning's color, where anything is.</summary>
    private static void Warned(string? wrong)
    {
        if (wrong is not null)
        {
            SaidWrapped(wrong, WarningColor);
        }
    }

    /// <summary>
    /// A field whose value follows others until somebody types their own: grayed while it follows, and
    /// saying so as its tooltip, after what the field is where <paramref name="about"/> says.
    /// </summary>
    private void FollowingText(string key, string shown, bool follows, Action<string> typed, string why, string? about = null)
    {
        string text = shown;
        if (follows)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        }

        bool changed = ImGui.InputText($"##{key}", ref text, NameLimit);
        if (follows)
        {
            ImGui.PopStyleColor();
        }

        if (changed)
        {
            typed(text);
        }

        SettingsFinished(key);
        Tooltips.ForItem(follows ? (about is null ? why : $"{about} {why}") : about);
    }

    /// <summary>
    /// The default icon: a slot showing it large, which takes an image dropped on it from the Project
    /// panel and lists the project's when clicked, with how it is made at 48, 32 and 16 pixels beside
    /// it, its path, and Pick....
    /// </summary>
    private void DrawIconSlot(ProjectSettingsViewModel settings)
    {
        SettingsImage? icon = settings.Icon;
        float side = ProjectSettingsViewModel.SlotSize;
        Vector2 min = ImGui.GetCursorScreenPos();

        if (ImGui.InvisibleButton("##icon", new Vector2(side)))
        {
            ImGui.OpenPopup("##icon-choices");
        }

        SettingsPlaced("icon");
        string? dropped = ImageDropped();
        Tooltips.ForItem(icon is null ? "Drop an image here, or click to pick one" : $"{icon.Path} · drop an image here, or click to pick one");

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImGuiStylePtr style = ImGui.GetStyle();
        draw.AddRectFilled(min, min + new Vector2(side), ImGui.GetColorU32(ImGuiCol.FrameBg), style.FrameRounding);
        draw.AddRect(min, min + new Vector2(side), ImGui.GetColorU32(ImGui.IsItemHovered() || dropped is not null ? ImGuiCol.ButtonActive : ImGuiCol.Border), style.FrameRounding);
        if (!IconImage(0, settings.Picture(icon, ProjectSettingsViewModel.SlotSize), min, side, 1f))
        {
            string none = icon is null ? "None" : "Unreadable";
            Vector2 size = ImGui.CalcTextSize(none);
            draw.AddText(min + ((new Vector2(side) - size) * 0.5f), ImGui.GetColorU32(ImGuiCol.TextDisabled), none);
        }

        ImGui.SameLine();
        ImGui.BeginGroup();

        // Each size as the build makes it, bottoms in a line.
        float top = ImGui.GetCursorPosY();
        float x = ImGui.GetCursorPosX();
        float caption = ImGui.GetTextLineHeight();
        uint slot = 1;
        foreach (int size in (ReadOnlySpan<int>)[48, 32, 16])
        {
            ImGui.SetCursorPos(new Vector2(x, top + 48f - size));
            Vector2 at = ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(size));
            IconImage(slot++, settings.Picture(icon, size), at, size, 1f);
            string label = size.ToString(CultureInfo.InvariantCulture);
            draw.AddText(new Vector2(at.X + ((size - ImGui.CalcTextSize(label).X) * 0.5f), at.Y + size + 2f), ImGui.GetColorU32(ImGuiCol.TextDisabled), label);
            x += MathF.Max(size, ImGui.CalcTextSize(label).X) + style.ItemSpacing.X * 2f;
        }

        ImGui.SetCursorPosY(top + 48f + caption + style.ItemSpacing.Y);
        if (settings.Picture(icon, 16) is { Problem: { } problem })
        {
            Said(problem, WarningColor);
        }
        else
        {
            Said(icon is null ? "None · the platform's own icon" : icon.Path);
        }

        if (Buttons.Text($"{Icons.Image} Pick..."))
        {
            ImGui.OpenPopup("##icon-choices");
        }

        SettingsPlaced("icon:pick");
        ImGui.EndGroup();

        if (ImageChoices("##icon-choices", "None", "icon") is { } picked)
        {
            dropped = picked;
        }

        if (dropped is not null)
        {
            _settingsLater += () => settings.SetIcon(dropped);
        }
    }

    /// <summary>
    /// Override for Windows: a slot for each size the executable carries, 256 to 16 pixels, each
    /// showing its own image, or the default icon grayed where it has none; an image dropped on one, or
    /// picked from it, is that size's own.
    /// </summary>
    private void DrawWindowsIcons(ProjectSettingsViewModel settings, float column)
    {
        const float box = 52f;
        ImGuiStylePtr style = ImGui.GetStyle();
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImGui.SetCursorPosX(column);
        ImGui.BeginGroup();
        uint slot = 4;

        foreach (int size in PlayerSettings.WindowsIconSizes)
        {
            string label = size.ToString(CultureInfo.InvariantCulture);
            SettingsImage? own = settings.WindowsIconOf(size);
            ImGui.PushID(size);
            ImGui.BeginGroup();
            Vector2 min = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("##size", new Vector2(box)))
            {
                ImGui.OpenPopup("##size-choices");
            }

            SettingsPlaced($"windows:{label}");
            string? dropped = ImageDropped();
            Tooltips.ForItem(own is null
                ? $"{label}×{label}, made from the Default Icon · drop an image drawn for this size here, or click to pick one"
                : $"{label}×{label}: {own.Path}, its own");

            draw.AddRectFilled(min, min + new Vector2(box), ImGui.GetColorU32(ImGuiCol.FrameBg), style.FrameRounding);
            draw.AddRect(min, min + new Vector2(box), ImGui.GetColorU32(own is not null ? ImGuiCol.ButtonActive : ImGuiCol.Border), style.FrameRounding);

            // No larger than the box, and a small size at its own size: 16 is shown as 16 pixels.
            float shown = MathF.Min(size, 48f);
            IconImage(slot++, settings.Picture(settings.IconFor(size), (int)shown), min + new Vector2((box - shown) * 0.5f), shown, own is null ? 0.35f : 1f);

            float wide = ImGui.CalcTextSize(label).X;
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((box - wide) * 0.5f));
            if (own is null)
            {
                Said(label);
            }
            else
            {
                ImGui.TextUnformatted(label);
            }

            ImGui.EndGroup();
            if (ImageChoices("##size-choices", "Made From the Default Icon", $"windows:{label}") is { } picked)
            {
                dropped = picked;
            }

            if (dropped is not null)
            {
                int which = size;
                _settingsLater += () => settings.SetWindowsIcon(which, dropped);
            }

            ImGui.PopID();
            ImGui.SameLine();
        }

        ImGui.NewLine();
        ImGui.EndGroup();
    }

    /// <summary>
    /// What Windows will show of the built executable, the rows of its Properties' Details tab, under
    /// the fields so nothing needs a build to check: a table of the editor's own, as Build Settings'
    /// scenes are.
    /// </summary>
    private void DrawDetails(ProjectSettingsViewModel settings, float em)
    {
        WindowsDetails details = settings.Details;
        (string Property, string Value)[] rows =
        [
            ("File description", details.Description),
            ("Type", "Application"),
            ("File version", string.Join('.', details.FileVersion)),
            ("Product name", details.Product),
            ("Product version", details.Version),
            ("Copyright", details.Copyright),
            ("Original filename", details.FileName),
            ("Company", details.Company),
        ];

        Said($"{Icons.WindowsLogo} What Windows will show of {details.FileName}, in its Properties' Details tab");
        if (!ImGui.BeginTable("##details", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.BordersInnerV))
        {
            return;
        }

        ImGui.TableSetupColumn("Property", ImGuiTableColumnFlags.WidthFixed, em * 10f);
        ImGui.TableSetupColumn("Value", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();

        foreach ((string property, string said) in rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            Said(property);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(said);
        }

        ImGui.EndTable();
        SettingsPlaced("details");
    }

    /// <summary>The material file dropped on the item just drawn from the Project panel, by its path under the assets; null for none.</summary>
    private string? MaterialDropped()
    {
        if (DraggedMaterial is not { } material || !ImGui.BeginDragDropTarget())
        {
            return null;
        }

        string? dropped = Dropped(AssetPayload) ? material : null;
        ImGui.EndDragDropTarget();
        return dropped;
    }

    /// <summary>
    /// The UI document dropped on the item just drawn from the Project panel, by its path under the
    /// assets, where it can be placed in the one open on its own; null for none. One that cannot is
    /// not taken, and the drag says why.
    /// </summary>
    private string? UiDocumentDropped()
    {
        if (DraggedUiDocument is not { } document || !ImGui.BeginDragDropTarget())
        {
            return null;
        }

        string? why = WhyNotPlaced(document);
        if (why is not null)
        {
            _assetRefusing = why;
        }

        string? dropped = why is null && Dropped(AssetPayload) ? document : null;
        ImGui.EndDragDropTarget();
        return dropped;
    }

    /// <summary>The image dropped on the item just drawn from the Project panel, by its path under the assets; null for none.</summary>
    private string? ImageDropped()
    {
        if (DraggedImage is not { } image || !ImGui.BeginDragDropTarget())
        {
            return null;
        }

        string? dropped = Dropped(AssetPayload) ? image : null;
        ImGui.EndDragDropTarget();
        return dropped;
    }

    /// <summary>The list a slot opens: what holding nothing is called, then every image in the project.</summary>
    /// <returns>The path picked, empty for <paramref name="empty"/>, or null when nothing was.</returns>
    private string? ImageChoices(string id, string empty, string key)
    {
        if (!ImGui.BeginPopup(id))
        {
            return null;
        }

        string? picked = null;
        if (Buttons.Selectable(empty))
        {
            picked = string.Empty;
        }

        SettingsPlaced($"{key}:{empty}");
        IReadOnlyList<string> images = _editor.Project.FlatImages;
        foreach (string image in images)
        {
            if (Buttons.Selectable($"{Icons.Image} {image}"))
            {
                picked = image;
            }

            SettingsPlaced($"{key}:{image}");
        }

        if (images.Count == 0)
        {
            Said("no image in the project");
        }

        ImGui.EndPopup();
        return picked;
    }

    /// <summary>
    /// Draws an icon's picture into a square, giving it to its paint texture first when it is new
    /// there: a frame naming a texture never given is refused whole, so one that could not be given
    /// is not drawn.
    /// </summary>
    /// <param name="slot">Which of the icon textures it is shown in, from <see cref="IconTextures"/>.</param>
    /// <returns>Whether it was drawn.</returns>
    private bool IconImage(uint slot, IconPicture? picture, Vector2 min, float side, float alpha)
    {
        if (picture?.Pixels is not { } pixels)
        {
            return false;
        }

        uint texture = IconTextures + slot;
        if (!_iconsUploaded.TryGetValue(texture, out (int Version, bool Shown) uploaded) || uploaded.Version != picture.Version)
        {
            bool shown = false;
            try
            {
                UploadTexture?.Invoke(texture, (uint)picture.Size, (uint)picture.Size, pixels);
                shown = UploadTexture is not null;
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "settings", $"the icon could not be shown: {refused.Message}");
            }

            uploaded = (picture.Version, shown);
            _iconsUploaded[texture] = uploaded;
        }

        if (!uploaded.Shown)
        {
            return false;
        }

        ImGui.GetWindowDrawList().AddImage((IntPtr)texture, min, min + new Vector2(side), Vector2.Zero, Vector2.One, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, alpha)));
        IconsDrawn++;
        return true;
    }

    private void SettingsPlaced(string key) => Placed(_settingsPlaces, key);
}
