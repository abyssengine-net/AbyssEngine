using System.Globalization;
using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// File > Build Settings: the scenes a build holds, the platform it is for, and the build itself.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>File > Build Settings, as Dear ImGui knows its window.</summary>
    internal const string BuildTitle = "Build Settings";

    /// <summary>A scene in the build's list, dragged to another place in it.</summary>
    private const string BuildScenePayload = "abyss-build-scene";

    /// <summary>
    /// The platforms the window lists, each picked to show it: the one the editor runs on and those it
    /// builds for besides, and the others saying where they are built.
    /// </summary>
    private static readonly (string Icon, string Name, GamePlatform Platform)[] Platforms =
    [
        (Icons.WindowsLogo, "Windows", GamePlatform.Windows),
        (Icons.LinuxLogo, "Linux", GamePlatform.Linux),
        (Icons.AppleLogo, "macOS", GamePlatform.Mac),
        (Icons.Globe, "Web", GamePlatform.Web),
        (Icons.AndroidLogo, "Android", GamePlatform.Android),
        (Icons.DeviceMobile, "iOS", GamePlatform.IOS),
    ];

    /// <summary>Where each of the Build Settings window's controls was drawn this frame, for a test to find.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _buildPlaces = new(StringComparer.Ordinal);

    private bool _buildOpen;
    private bool _buildFocus;
    private int? _buildDragged;
    private Action? _buildLater;

    /// <summary>Whether the Build Settings window was drawn this frame.</summary>
    internal bool BuildShown { get; private set; }

    /// <summary>Where the Build Settings window's controls were drawn this frame: <c>build</c>, <c>run</c>, <c>add-open</c>, <c>reveal</c>, <c>row:0</c>, <c>check:0</c>...</summary>
    internal IReadOnlyDictionary<string, (Vector2 Min, Vector2 Max)> BuildPlaces => _buildPlaces;

    /// <summary>Opens File > Build Settings, or brings it forward, with the build's settings read again.</summary>
    internal void OpenBuildSettings()
    {
        _buildOpen = true;
        _buildFocus = true;
        _editor.BuildSettings.Reload();
    }

    /// <summary>
    /// File > Build Settings: the platforms on the left, Windows the one that builds; the scenes in the
    /// build, ticked, dragged into order and dropped in from the Project panel; where a build goes; and
    /// Build and Build And Run, with how far along a build is beside them.
    /// </summary>
    /// <remarks>
    /// A window of its own, centered over the editor the first time and wherever it was
    /// left after, docked or not - the library keeps that in the layout file. What a click asks for is
    /// done once the window is drawn, so the rows drawn are the rows clicked.
    /// </remarks>
    private void DrawBuildSettings()
    {
        BuildShown = false;
        _buildPlaces.Clear();

        if (!ImGui.GetIO().WantTextInput && ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.B))
        {
            OpenBuildSettings();
        }

        if (!_buildOpen)
        {
            return;
        }

        float em = ImGui.GetFontSize();
        ImGuiViewportPtr main = ImGui.GetMainViewport();
        ImGui.SetNextWindowSize(new Vector2(em * 50f, em * 32f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(main.GetCenter(), ImGuiCond.FirstUseEver, new Vector2(0.5f));
        if (_buildFocus)
        {
            _buildFocus = false;
            ImGui.SetNextWindowFocus();
        }

        bool open = true;
        bool visible = ImGui.Begin($"{Icons.Hammer} {BuildTitle}###{BuildTitle}", ref open, ImGuiWindowFlags.NoCollapse);
        if (visible)
        {
            PlatformFrames.LeaveSizingToThePlatform();
            Helped(BuildTitle);
        }
        if (!open)
        {
            _buildOpen = false;
        }

        if (visible)
        {
            BuildShown = true;
            DrawBuildContents(_editor.BuildSettings, em);
        }

        ImGui.End();

        Action? later = _buildLater;
        _buildLater = null;
        later?.Invoke();
    }

    private void DrawBuildContents(BuildSettingsViewModel build, float em)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        float footer = ImGui.GetFrameHeight() + (style.ItemSpacing.Y * 2f) + 1f;

        ImGui.BeginChild("##platforms", new Vector2(em * 10f, -footer));
        BuildHeader(null, "Platform", null);
        // Every platform reads the same: one this editor cannot build for is still built in the cloud, and its Build
        // button says why not here.
        foreach ((string icon, string name, GamePlatform platform) in Platforms)
        {
            if (Buttons.PaneRow($"{icon}  {name}", platform == build.Platform))
            {
                build.Platform = platform;
            }

            BuildPlaced($"platform:{name}");
        }

        ImGui.EndChild();
        ImGui.SameLine();

        ImGui.BeginChild("##build", new Vector2(0f, -footer));
        build.Reach();
        int ticked = build.Scenes.Count(scene => scene.Enabled);
        BuildHeader(Icons.FilmSlate, "Scenes In Build", build.Scenes.Count == 0 ? null : $"{ticked} of {build.Scenes.Count} ticked · the first opens");

        if (build.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        DrawBuildScenes(build, em);

        float end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.AlignTextToFramePadding();
        Said("Drag scenes here from the Project panel · drag to reorder · Delete takes one out");
        string addOpen = $"{Icons.Plus} Add Open Scenes";
        ImGui.SameLine(end - ImGui.CalcTextSize(addOpen).X - (style.FramePadding.X * 2f));
        if (Buttons.Text(addOpen))
        {
            IEnumerable<string> open = _editor.Hierarchy.Headings.Where(heading => !heading.IsOutside && heading.Path.Length > 0).Select(heading => heading.Path).ToList();
            _buildLater += () => build.Add(open);
        }

        BuildPlaced("add-open");
        ImGui.Spacing();

        GamePlatform shown = build.Platform;
        BuildHeader(Platforms.First(each => each.Platform == shown).Icon, shown.Name, shown.Architecture);
        if (shown.WhyNot is { } why)
        {
            // A game's C# is compiled for the system the editor runs on: built for another there alone.
            SaidWrapped(why, WarningColor);
            BuildPlaced("elsewhere");
        }
        else if (build.NeedsWebBuildSupport)
        {
            DrawWebBuildSupport(build);
        }
        else if (build.AndroidMissing.Count > 0)
        {
            DrawAndroidBuildSupport(build);
        }
        else if (build.IOSMissing.Count > 0)
        {
            Said("Building for iOS needs, on this Mac:");
            foreach (string missing in build.IOSMissing)
            {
                ImGui.Bullet();
                ImGui.SameLine();
                SaidWrapped(char.ToUpperInvariant(missing[0]) + missing[1..]);
            }

            BuildPlaced("ios-missing");
        }
        else
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted($"Builds to {build.Destination}");
            ImGui.SameLine();
            if (Buttons.Small($"{Icons.FolderOpen} {RevealLabel}"))
            {
                _buildLater += build.Reveal;
            }

            BuildPlaced("reveal");
            string? what = shown.Bundled
                ? "The game's app, its C# compiled ahead of time and linked with the engine, its packs inside it — game.abypack with these scenes, what they reach and the default group, and a pack for each other group of Window › Addressables — signed ad hoc, as a Mac runs it."
                : shown == GamePlatform.Android
                ? "The game's app, an APK or with App Bundle the AAB Google Play takes, its C# compiled ahead of time for Android and linked with the engine, its packs inside it — game.abypack with these scenes, what they reach and the default group, and a pack for each other group of Window › Addressables — signed with the release key Player › Android names, or this computer's debug key. Build And Run makes an APK, installs it on the phone plugged in with USB debugging on, starts it, and shows what it logs in the Console."
                : shown.InBrowser
                ? "The game's page, index.html, its C# compiled to WebAssembly and linked with the engine once for WebGPU and once for WebGL2 — the page plays WebGPU's where the browser has it — and its packs beside it: game.abypack with these scenes, what they reach and the default group, and a pack for each other group of Window › Addressables, for any web server to serve."
                : shown == GamePlatform.IOS
                ? null
                : "The game's executable, its C# compiled ahead of time and linked with the engine, and its packs beside it: game.abypack with these scenes, what they reach and the default group, and a pack for each other group of Window › Addressables.";
            if (what is not null)
            {
                Wrapped(what);
            }

            if (shown == GamePlatform.IOS)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted("Run On");
                ImGui.SameLine();
                int on = build.IOSDevice ? 1 : 0;
                ImGui.SetNextItemWidth(ImGui.GetFontSize() * 12f);
                if (ImGui.Combo("##ios-run-on", ref on, "Simulator\0iPhone or iPad\0"))
                {
                    bool device = on == 1;
                    _buildLater += () => build.IOSDevice = device;
                }

                BuildPlaced("ios-run-on");
                Tooltips.ForItem(build.IOSDevice
                    ? "Signed for Player › iOS's Team ID, with the certificate and development profile Xcode makes where this Mac has none; Build And Run installs it on the iPhone or iPad plugged in"
                    : "Built for the Simulator on this Mac, which needs no team; Build And Run starts a simulated iPhone");

                bool store = build.IOSAppStore;
                if (ImGui.Checkbox("App Store (TestFlight)", ref store))
                {
                    _buildLater += () => build.IOSAppStore = store;
                }

                BuildPlaced("ios-app-store");
                Tooltips.ForItem("Build makes the .ipa App Store Connect takes, signed by Xcode for the App Store for Player › iOS's Team ID; Build And Run always makes an app, for the Simulator or the device");
                if (build.IOSAppStore)
                {
                    ImGui.Indent();
                    bool upload = build.IOSUpload;
                    if (ImGui.Checkbox("Upload to App Store Connect", ref upload))
                    {
                        _buildLater += () => build.IOSUpload = upload;
                    }

                    BuildPlaced("ios-upload");
                    Tooltips.ForItem("Sends the .ipa to App Store Connect with the Apple Account signed in to Xcode, for TestFlight, then raises Player › iOS's Build Number by one");
                    ImGui.Unindent();
                }
            }

            if (shown == GamePlatform.Android)
            {
                bool bundle = build.AndroidAppBundle;
                if (ImGui.Checkbox("App Bundle (Google Play)", ref bundle))
                {
                    _buildLater += () => build.AndroidAppBundle = bundle;
                }

                BuildPlaced("app-bundle");
                Tooltips.ForItem("Build makes the .aab Google Play takes and makes each phone's app from, rather than an APK; Build And Run always makes an APK, to install");
                if (build.AndroidAppBundle)
                {
                    ImGui.Indent();
                    bool upload = build.AndroidUpload;
                    if (ImGui.Checkbox("Upload to Google Play", ref upload))
                    {
                        _buildLater += () => build.AndroidUpload = upload;
                    }

                    BuildPlaced("android-upload");
                    Tooltips.ForItem("Uploads the .aab to Google Play with Player › Android's Google Play key, then raises Player › Android's Version Code by one");
                    if (build.AndroidUpload)
                    {
                        ImGui.SameLine();
                        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 9f);
                        if (ImGui.BeginCombo("##android-track", BuildSettingsViewModel.TrackName(build.AndroidTrack)))
                        {
                            foreach (string track in BuildSettings.AndroidTracks)
                            {
                                if (Buttons.Selectable(BuildSettingsViewModel.TrackName(track), track == build.AndroidTrack))
                                {
                                    _buildLater += () => build.AndroidTrack = track;
                                }
                            }

                            ImGui.EndCombo();
                        }

                        BuildPlaced("android-track");
                        Tooltips.ForItem("The Google Play track the upload goes to");
                    }

                    ImGui.Unindent();
                }
            }
        }

        ImGui.Spacing();

        DrawLastBuild(_editor.Pack.Last);
        DrawCloudBuilds(_editor.CloudBuilds);
        ImGui.EndChild();

        ImGui.Separator();
        DrawBuildFooter(build, em);
        DrawAndroidLicense(build);
    }

    /// <summary>
    /// Google's Android SDK license over Build Settings, as Install Android Build Support shows it
    /// before it installs the SDK: its text, read from Google's list of its SDK's packages as it
    /// opens, then Accept and Install, or Cancel; why it could not be read, where it could not.
    /// </summary>
    private void DrawAndroidLicense(BuildSettingsViewModel build)
    {
        const string Id = "Android SDK License##android-license";
        if (build.AndroidLicenseShown && !ImGui.IsPopupOpen(Id))
        {
            ImGui.OpenPopup(Id);
        }

        float em = ImGui.GetFontSize();
        bool open = true;
        ImGui.SetNextWindowSize(new Vector2(em * 36f, em * 28f), ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal(Id, ref open))
        {
            return;
        }

        float buttons = ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y;
        if (build.AndroidLicense is { } license)
        {
            ImGui.BeginChild("##android-license-text", new Vector2(0f, -buttons), ImGuiChildFlags.Borders);
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(license);
            ImGui.PopTextWrapPos();
            ImGui.EndChild();
        }
        else if (build.AndroidLicenseProblem is { } problem)
        {
            SaidWrapped($"Google's license could not be read: {problem}", WarningColor);
        }
        else
        {
            Said("Reading Google's license…");
        }

        BuildPlaced("android-license");
        ImGui.SetCursorPosY(Math.Max(ImGui.GetCursorPosY(), ImGui.GetWindowHeight() - buttons - ImGui.GetStyle().WindowPadding.Y + ImGui.GetStyle().ItemSpacing.Y));
        ImGui.BeginDisabled(build.AndroidLicense is null);
        if (Buttons.Text("Accept and Install"))
        {
            _buildLater += build.AcceptAndroidLicense;
        }

        ImGui.EndDisabled();
        BuildPlaced("android-license-accept");
        ImGui.SameLine();
        if (Buttons.Text("Cancel"))
        {
            open = false;
        }

        BuildPlaced("android-license-cancel");
        if (!open)
        {
            _buildLater += build.DeclineAndroidLicense;
        }

        if (!open || !build.AndroidLicenseShown)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// The Last Build section: each pack the last build made, its size and what it holds; a file in no
    /// group that two packs needed and were each given, in amber; what nothing reached and was left
    /// out; and a pack an earlier build made that was taken away.
    /// </summary>
    private void DrawLastBuild(PackBuilt? built)
    {
        BuildHeader(Icons.Package, "Last Build", built?.Packs.Count is > 0 and var count ? $"{count} {(count == 1 ? "pack" : "packs")}" : null);
        if (built is null)
        {
            Said("Nothing built yet since the editor opened.");
            return;
        }

        if (built.Written is null)
        {
            ImGui.PushTextWrapPos(0f);
            Said($"Not made: {string.Join("; ", built.Notes)}", WarningColor);
            ImGui.PopTextWrapPos();
            return;
        }

        if (ImGui.BeginTable("##packs", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableSetupColumn("Pack", ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableSetupColumn("Size", ImGuiTableColumnFlags.WidthStretch, 0.5f);
            ImGui.TableSetupColumn("What it holds", ImGuiTableColumnFlags.WidthStretch, 2f);
            ImGui.TableHeadersRow();
            foreach (PackMade pack in built.Packs)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(pack.AddOn ? $"{Icons.PuzzlePiece} {System.IO.Path.GetFileName(pack.File)}" : System.IO.Path.GetFileName(pack.File));
                Placed(_buildPlaces, $"pack:{System.IO.Path.GetFileName(pack.File)}");
                Tooltips.ForItem(pack.AddOn ? $"{pack.File}: an add-on, which does not ship with the game; upload {System.IO.Path.GetFileName(built.AddOns)} as it is, with its {AddOnList.FileName}" : pack.File);
                ImGui.TableNextColumn();
                ImGui.TextUnformatted($"{pack.Written.Stored / 1048576.0:F1} MB");
                ImGui.TableNextColumn();
                string scenes = pack.Scenes == 0 ? string.Empty : $"{pack.Scenes} {(pack.Scenes == 1 ? "scene" : "scenes")}, ";
                string what = $"{scenes}{pack.Assets} {(pack.Assets == 1 ? "asset" : "assets")}";
                ImGui.TextUnformatted(
                    pack.Group == AssetAddress.DefaultGroup ? $"The build's scenes and the default group: {what}"
                    : pack.AddOn ? $"{pack.Group}: {what} · add-on"
                    : $"{pack.Group}: {what}");
            }

            ImGui.EndTable();
        }

        ImGui.PushTextWrapPos(0f);
        foreach ((string path, IReadOnlyList<string> packs) in built.Copied)
        {
            Said($"{Icons.Warning} {path} is in no group and is in {string.Join(" and ", packs)}: give it a group to keep one copy.", WarningColor);
        }

        if (built.LeftOut.Count > 0)
        {
            const int Named = 5;
            string named = string.Join(", ", built.LeftOut.Take(Named));
            Said($"{Icons.Info} Left out, as nothing reaches them and they are not addressable: {named}{(built.LeftOut.Count > Named ? $" and {built.LeftOut.Count - Named:N0} more" : string.Empty)}.");
            Placed(_buildPlaces, "left-out");
        }

        foreach (string removed in built.Removed)
        {
            Said($"{Icons.Trash} {removed} was taken away: an earlier build made it, and no group is its now.");
        }

        ImGui.PopTextWrapPos();
    }

    /// <summary>
    /// The list of scenes: a row each, its grip, its tick, the scene and its place among those ticked;
    /// then each scene a build packs past them, read-only, with what names it.
    /// </summary>
    private void DrawBuildScenes(BuildSettingsViewModel build, float em)
    {
        float row = ImGui.GetFrameHeight();
        float height = Math.Clamp((build.Scenes.Count + build.Reached.Count + 1) * row, row * 4f, row * 9f);
        ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;

        if (ImGui.BeginTable("##scenes", 4, flags, new Vector2(0f, height)))
        {
            ImGui.TableSetupColumn("##grip", ImGuiTableColumnFlags.WidthFixed, em * 1.2f);
            ImGui.TableSetupColumn("##on", ImGuiTableColumnFlags.WidthFixed, row);
            ImGui.TableSetupColumn("##scene", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("##index", ImGuiTableColumnFlags.WidthFixed, em * 2f);

            for (int at = 0; at < build.Scenes.Count; at++)
            {
                BuildSceneRow scene = build.Scenes[at];
                int here = at;
                ImGui.PushID(at);
                ImGui.TableNextRow(ImGuiTableRowFlags.None, row);

                ImGui.TableNextColumn();
                ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
                // Left on purpose: the grip begins the row, which the selectable spans.
                if (Buttons.Selectable(Icons.DotsSixVertical + "##row", build.Picked == at, ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowOverlap, new Vector2(0f, row)))
                {
                    build.Picked = at;
                }

                ImGui.PopStyleColor();
                BuildPlaced($"row:{at}");

                if (ImGui.BeginPopupContextItem("##scene"))
                {
                    build.Picked = at;
                    if (Menus.Item("Remove From Build", Icons.Trash, "Delete"))
                    {
                        _buildLater += () => build.Remove(here);
                    }

                    ImGui.EndPopup();
                }

                if (ImGui.BeginDragDropSource())
                {
                    _buildDragged = at;
                    ImGui.SetDragDropPayload(BuildScenePayload, IntPtr.Zero, 0);
                    ImGui.TextUnformatted($"{Icons.FilmSlate} {scene.Path}");
                    ImGui.EndDragDropSource();
                }

                BuildDropTarget(build, at);

                ImGui.TableNextColumn();
                bool on = scene.Enabled;
                if (ImGui.Checkbox("##on", ref on))
                {
                    _buildLater += () => build.Toggle(here);
                }

                BuildPlaced($"check:{at}");

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                if (scene.Missing)
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
                }
                else if (!scene.Enabled)
                {
                    ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
                }

                ImGui.TextUnformatted($"{Icons.FilmSlate} {scene.Path}");
                if (scene.Missing || !scene.Enabled)
                {
                    ImGui.PopStyleColor();
                }

                Tooltips.ForItem(scene.Missing ? $"{scene.Path} is nowhere in the assets, so a build cannot hold it" : null);
                if (scene.Packed is { } packed)
                {
                    ImGui.SameLine();
                    Said(WhyPacked(packed));
                }

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                if (scene.Index is int index)
                {
                    string number = index.ToString(CultureInfo.InvariantCulture);
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(number).X);
                    Said(number);
                }

                ImGui.PopID();
            }

            // Read-only: no grip, no tick and no place, as the list does not hold them.
            for (int at = 0; at < build.Reached.Count; at++)
            {
                ReachedScene reached = build.Reached[at];
                ImGui.PushID($"reached:{at}");
                ImGui.TableNextRow(ImGuiTableRowFlags.None, row);
                ImGui.TableNextColumn();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                Said(Icons.ArrowElbowDownRight);
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                Said($"{Icons.FilmSlate} {reached.Path}");
                BuildPlaced($"reached:{at}");
                ImGui.SameLine();
                Said(WhyPacked(reached));
                ImGui.TableNextColumn();
                ImGui.PopID();
            }

            ImGui.EndTable();
        }

        // Dropped below the last row: at the end.
        BuildDropTarget(build, build.Scenes.Count);

        if (build.Picked is int picked && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && !ImGui.GetIO().WantTextInput && ImGui.IsKeyPressed(ImGuiKey.Delete))
        {
            _buildLater += () => build.Remove(picked);
        }

        // A drag of a row ends as the button is let go, dropped or not.
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            _buildDragged = null;
        }
    }

    /// <summary>
    /// Why a build packs a scene the list does not tick: what names it - <c>from scenes/level.scene</c> -
    /// or <c>addressable</c> where its group holds it, and the group whose pack holds it where that is
    /// not the game's own.
    /// </summary>
    internal static string WhyPacked(ReachedScene scene) =>
        (scene.From is { } from ? $"from {from}" : "addressable") + (scene.Group is { } group ? $" · in {group}" : string.Empty);

    /// <summary>What the item just drawn takes when dropped on: a scene of the list's, moved before <paramref name="at"/>, or scenes from the Project panel, put there.</summary>
    private unsafe void BuildDropTarget(BuildSettingsViewModel build, int at)
    {
        if (!ImGui.BeginDragDropTarget())
        {
            return;
        }

        if (ImGui.AcceptDragDropPayload(BuildScenePayload).NativePtr != null && _buildDragged is int from)
        {
            _buildLater += () => build.Move(from, at);
        }

        if (ImGui.AcceptDragDropPayload(AssetPayload).NativePtr != null && _dragging is { } dragged)
        {
            List<string> scenes = [.. dragged.OfType<AssetEntryViewModel>().Where(item => item.Flavor == AssetFlavor.Scene && item.AssetPath is not null).Select(item => item.AssetPath!)];
            _buildLater += () => build.Add(scenes, at);
        }

        ImGui.EndDragDropTarget();
    }

    /// <summary>Player Settings..., how far a build is along or how the last one ended, and Build and Build And Run.</summary>
    private void DrawBuildFooter(BuildSettingsViewModel build, float em)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        float end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;

        if (Buttons.Text($"{Icons.SlidersHorizontal} Player Settings..."))
        {
            _buildLater += () =>
            {
                OpenProjectSettings(ProjectSettingsViewModel.PlayerCategory);
                _editor.ProjectSettings.PlayerPlatform = build.Platform;
            };
        }

        BuildPlaced("player");
        ImGui.SameLine();

        string stopLabel = $"{Icons.Stop} Stop";
        bool cloudWorking = _editor.CloudBuilds.Working is not null;
        string cloudLabel = cloudWorking ? $"{stopLabel}##cloud" : $"{Icons.CloudArrowUp} Build in Cloud";
        string buildLabel = $"{Icons.Hammer} Build";
        string runLabel = $"{Icons.Play} Build And Run";
        bool building = build.Working is not null;

        // Build in Cloud stands apart from Build, so a press meant for one does not land on the other.
        float apart = em * 1.5f;
        float buttons = building
            ? ImGui.CalcTextSize(stopLabel).X + (style.FramePadding.X * 2f)
            : ImGui.CalcTextSize(cloudLabel, true).X + ImGui.CalcTextSize(buildLabel).X + ImGui.CalcTextSize(runLabel).X + (style.FramePadding.X * 6f) + (style.ItemSpacing.X * 2f) + apart;
        float right = end - buttons;
        float room = MathF.Max(1f, right - ImGui.GetCursorPosX() - style.ItemSpacing.X);

        ImGui.BeginChild("##progress", new Vector2(room, ImGui.GetFrameHeight()), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (build.Working is { } working)
        {
            float fraction = build.Fraction ?? (float)(-ImGui.GetTime());
            ImGui.SetCursorPosY((ImGui.GetFrameHeight() - (em * 0.45f)) * 0.5f);
            ImGui.ProgressBar(fraction, new Vector2(em * 8f, em * 0.45f), string.Empty);
            ImGui.SameLine();
            ImGui.SetCursorPosY(style.FramePadding.Y);
            ImGui.TextUnformatted(working);
        }
        else if (_editor.CloudBuilds.Working is { } sending)
        {
            float fraction = _editor.CloudBuilds.Fraction ?? (float)(-ImGui.GetTime());
            ImGui.SetCursorPosY((ImGui.GetFrameHeight() - (em * 0.45f)) * 0.5f);
            ImGui.ProgressBar(fraction, new Vector2(em * 8f, em * 0.45f), string.Empty);
            ImGui.SameLine();
            ImGui.SetCursorPosY(style.FramePadding.Y);
            ImGui.TextUnformatted(sending);
        }
        else if (build.Outcome is { } outcome)
        {
            ImGui.SetCursorPosY(style.FramePadding.Y);
            ImGui.PushStyleColor(ImGuiCol.Text, build.Succeeded ? ImGui.GetColorU32(ImGuiCol.CheckMark) : build.Stopped ? ImGui.GetColorU32(ImGuiCol.TextDisabled) : ImGui.GetColorU32(WarningColor));
            ImGui.TextUnformatted(outcome);
            ImGui.PopStyleColor();
            Tooltips.ForItem(build.Succeeded || build.Stopped ? null : "The Logs panel says all of it");
        }

        ImGui.EndChild();

        ImGui.SameLine(right);

        // A build under way has one thing to ask: to stop it, where Build and Build And Run stand.
        if (building)
        {
            ImGui.BeginDisabled(build.Stopping);
            if (Buttons.Text(stopLabel))
            {
                _buildLater += build.Stop;
            }

            ImGui.EndDisabled();
            BuildPlaced("stop");
            return;
        }
        string? why = build.Platform.WhyNot
            ?? (build.CanBuild ? null
            : !build.HasGame ? "No game is open: the editor's own scene has nothing to build"
            : build.NeedsWebBuildSupport ? "Building for the web needs Web Build Support: install it first"
            : "A build is under way");

        // What this computer cannot build, the website's machines may: the website says what it does not. While the
        // game's files are being sent, or a game downloaded, the button stops it.
        string? notInCloud = cloudWorking ? null : _editor.CloudBuilds.WhyNot(build.Platform);
        ImGui.BeginDisabled(notInCloud is not null);
        if (Buttons.Text(cloudLabel))
        {
            GamePlatform platform = build.Platform;
            _buildLater += cloudWorking ? _editor.CloudBuilds.Stop : () => _editor.CloudBuilds.Start(platform);
        }

        ImGui.EndDisabled();
        Tooltips.ForItem(notInCloud);
        BuildPlaced("cloud");
        ImGui.SameLine(0f, style.ItemSpacing.X + apart);

        ImGui.BeginDisabled(why is not null);
        if (Buttons.Text(buildLabel))
        {
            _buildLater += () => build.Build(andRun: false);
        }

        ImGui.EndDisabled();
        Tooltips.ForItem(why);
        BuildPlaced("build");

        ImGui.SameLine();
        ImGui.BeginDisabled(why is not null);
        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
        if (Buttons.Text(runLabel))
        {
            _buildLater += () => build.Build(andRun: true);
        }

        ImGui.PopStyleColor();
        ImGui.EndDisabled();
        Tooltips.ForItem(why);
        BuildPlaced("run");
    }

    /// <summary>
    /// The web's pane while the tools a web build needs are not on this computer: what they are, and
    /// Install Web Build Support, or how far it has come while it downloads them, or why it did not.
    /// </summary>
    private void DrawWebBuildSupport(BuildSettingsViewModel build)
    {
        float em = ImGui.GetFontSize();
        Wrapped($"Building for the web needs Web Build Support, installed once for this computer: the WASI SDK, wasm-bindgen and Binaryen, {WebBuildSupport.DownloadSize / 1048576} MB to download from their releases, and Rust's WebAssembly target.");

        if (build.WebBuildSupportProgress is { } progress)
        {
            ImGui.ProgressBar(progress.Fraction, new Vector2(em * 12f, em * 0.45f), string.Empty);
            ImGui.SameLine();
            ImGui.TextUnformatted(progress.Doing);
            BuildPlaced("installing-web");
            return;
        }

        if (build.WebBuildSupportProblem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        if (Buttons.Text($"{Icons.Wrench} Install Web Build Support"))
        {
            _buildLater += build.InstallWebBuildSupport;
        }

        BuildPlaced("install-web");
    }

    /// <summary>
    /// What building for Android lacks on this computer, each on a line of its own, and the button
    /// that installs it, while there is anything to install.
    /// </summary>
    private void DrawAndroidBuildSupport(BuildSettingsViewModel build)
    {
        float em = ImGui.GetFontSize();
        Said("Building for Android needs, on this computer:");
        foreach (string missing in build.AndroidMissing)
        {
            ImGui.Bullet();
            ImGui.SameLine();
            SaidWrapped(char.ToUpperInvariant(missing[0]) + missing[1..]);
        }

        BuildPlaced("android-missing");
        if (build.AndroidBuildSupportProgress is { } progress)
        {
            ImGui.ProgressBar(progress.Fraction, new Vector2(em * 12f, em * 0.45f), string.Empty);
            ImGui.SameLine();
            ImGui.TextUnformatted(progress.Doing);
            BuildPlaced("installing-android");
            return;
        }

        if (build.AndroidBuildSupportProblem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
        }

        if (!build.NeedsAndroidBuildSupport)
        {
            return;
        }

        ImGui.BeginDisabled(build.InstallingWebBuildSupport);
        if (Buttons.Text($"{Icons.Wrench} Install Android Build Support"))
        {
            _buildLater += build.InstallAndroidBuildSupport;
        }

        ImGui.EndDisabled();
        BuildPlaced("install-android");
        Tooltips.ForItem($"{char.ToUpperInvariant(build.AndroidPlan.Says[0])}{build.AndroidPlan.Says[1..]}, once for this computer, into {AndroidBuildSupport.Folder}");
    }

    /// <summary>A section's heading in the Build Settings window: a band the width of its column, an icon, a name, and a note on the right.</summary>
    private static void BuildHeader(string? icon, string name, string? note)
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImGuiStylePtr style = ImGui.GetStyle();
        Vector2 min = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight());
        draw.AddRectFilled(min, min + size, ImGui.GetColorU32(ImGuiCol.TableHeaderBg), style.FrameRounding);

        float y = min.Y + style.FramePadding.Y;
        string text = icon is null ? name : $"{icon} {name}";
        draw.AddText(new Vector2(min.X + style.FramePadding.X, y), ImGui.GetColorU32(ImGuiCol.Text), text);
        if (note is not null)
        {
            float width = ImGui.CalcTextSize(note).X;
            draw.AddText(new Vector2(min.X + size.X - style.FramePadding.X - width, y), ImGui.GetColorU32(ImGuiCol.TextDisabled), note);
        }

        ImGui.Dummy(size);
    }

    private void BuildPlaced(string key) => Placed(_buildPlaces, key);
}
