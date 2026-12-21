using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Native;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;
using Abyss.Tooling;

namespace Abyss.Editor.App;

/// <summary>
/// Edit > Preferences, the editor's own settings - where the package registry is - and Window >
/// Package Manager, where a game's packages come from the registry, go into it and are removed.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>Edit > Preferences, as Dear ImGui knows its window.</summary>
    internal const string PreferencesTitle = "Preferences";

    /// <summary>Window > Package Manager, as Dear ImGui knows its window.</summary>
    internal const string PackagesTitle = "Package Manager";

    private const string ExportPopup = "Export Package";

    private const string NewPackagePopup = "New Package";

    private const string RemovePopup = "Remove Package";

    private const string RevertPopup = "Revert to Original";

    private const string UpdatePopup = "Update Package";

    private const string UnsignedPopup = "Unsigned Package";

    private bool _preferencesOpen;
    private bool _preferencesFocus;
    private string? _preferencesProblem;
    private bool _packagesOpen;
    private bool _packagesFocus;
    private bool _openExport;
    private bool _openRemove;
    private bool _openRevert;
    private bool _openUpdate;
    private bool _packagesFocused;
    private bool _openNewPackage;
    private bool _openUnsigned;

    /// <summary>Whether the open question for an unsigned package is ticked to allow every one from then on; unticked as it opens.</summary>
    private bool _alwaysUnsigned;

    /// <summary>What a file dialog chose, on its own thread, for the next frame: the registry's folder, and a package's file to add.</summary>
    private string? _chosenRegistry;
    private string? _chosenArchive;

    /// <summary>What the folder dialog chose for the screenshots' folder, on its own thread, for the next frame.</summary>
    private string? _chosenScreenshots;

    /// <summary>What the folder dialog chose for the videos' folder, on its own thread, for the next frame.</summary>
    private string? _chosenVideos;

    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _packagePlaces = [];
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _preferencesPlaces = [];

    /// <summary>What each way of backing scenes up is called in Preferences, in <see cref="SceneBackupMode"/>'s order.</summary>
    internal static readonly string[] BackupNames = ["Off", "Every 10 Minutes", "Every 10 Minutes and at Play"];

    /// <summary>What each kind of new script is called in Preferences, in <see cref="NewScriptKind"/>'s order.</summary>
    internal static readonly string[] ScriptNames = ["Component, System and Plugin", "Component", "Empty Class"];

    /// <summary>Where Preferences' controls were drawn this frame: <c>backups</c>, and <c>backups:1</c> for a choice while its list is open.</summary>
    internal IReadOnlyDictionary<string, (Vector2 Min, Vector2 Max)> PreferencesPlaces => _preferencesPlaces;

    /// <summary>Whether Window > Package Manager was drawn this frame.</summary>
    internal bool PackagesShown { get; private set; }

    /// <summary>Where the Package Manager's controls were drawn this frame: <c>row:acme.demo</c>, <c>install</c>, <c>remove</c>...</summary>
    internal IReadOnlyDictionary<string, (Vector2 Min, Vector2 Max)> PackagePlaces => _packagePlaces;

    /// <summary>What the tooltip over the Package Manager's cut note said this frame: the whole note, while the pointer rests on it.</summary>
    internal string? PackageNoteTooltip { get; private set; }

    /// <summary>Opens Edit > Preferences, or brings it forward.</summary>
    internal void OpenPreferences()
    {
        _preferencesOpen = true;
        _preferencesFocus = true;
    }

    /// <summary>Opens Window > Package Manager, or brings it forward, the packages read afresh.</summary>
    internal void OpenPackages()
    {
        _packagesOpen = true;
        _packagesFocus = true;
        _editor.Packages.Refresh();
        _editor.Packages.AskWebsite();
    }

    /// <summary>
    /// Text drawn as it is, dimmed or in <paramref name="color"/>: never read as a format, as Dear
    /// ImGui's Text, TextDisabled and TextColored read theirs, where a % in a path, a note or a
    /// measurement - "about 8% slower" - is taken for a directive and drawn as "(null)".
    /// </summary>
    internal static void Said(string text, Vector4? color = null)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color ?? ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    /// <summary>Text drawn as <see cref="Said"/> draws it, wrapped where the window ends.</summary>
    internal static void Wrapped(string text, Vector4? color = null)
    {
        ImGui.PushTextWrapPos(0f);
        Said(text, color);
        ImGui.PopTextWrapPos();
    }

    /// <summary>
    /// Text drawn as it is, wrapped where the window ends unless a wrap is already set, as Dear
    /// ImGui's TextWrapped does: its text's every % doubled, which a format reads as one.
    /// </summary>
    internal static void SaidWrapped(string text) => ImGui.TextWrapped(text.Replace("%", "%%", StringComparison.Ordinal));

    /// <summary>Text drawn as <see cref="SaidWrapped(string)"/> draws it, in <paramref name="color"/>.</summary>
    internal static void SaidWrapped(string text, Vector4 color)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        SaidWrapped(text);
        ImGui.PopStyleColor();
    }

    /// <summary>
    /// A window of its own, centered the first time and wherever it was left after, known by
    /// <paramref name="id"/> or by its title; whether it shows this frame.
    /// </summary>
    private bool BeginOwnWindow(string icon, string title, Vector2 size, ref bool shown, ref bool focus, string? id = null)
    {
        ImGui.SetNextWindowSize(size * ImGui.GetFontSize(), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().GetCenter(), ImGuiCond.FirstUseEver, new Vector2(0.5f));
        if (focus)
        {
            focus = false;
            ImGui.SetNextWindowFocus();
        }

        bool open = true;
        bool visible = ImGui.Begin($"{icon} {title}###{id ?? title}", ref open, ImGuiWindowFlags.NoCollapse);
        if (visible)
        {
            PlatformFrames.LeaveSizingToThePlatform();
            Helped(title);
        }

        shown = open;
        return visible;
    }

    /// <summary>
    /// Edit > Preferences: where the package registry is and whether unsigned packages are added without
    /// asking, where the Game panel's screenshots and videos go, each chosen with a folder dialog or set back
    /// to the person's own, when scenes are backed up, and what a new script holds.
    /// </summary>
    private void DrawPreferences()
    {
        if (Interlocked.Exchange(ref _chosenRegistry, null) is { } folder)
        {
            SetRegistry(folder);
        }

        if (Interlocked.Exchange(ref _chosenScreenshots, null) is { } screenshotsFolder)
        {
            SetScreenshots(screenshotsFolder);
        }

        if (Interlocked.Exchange(ref _chosenVideos, null) is { } videosFolder)
        {
            SetVideos(videosFolder);
        }

        if (!_preferencesOpen)
        {
            return;
        }

        if (BeginOwnWindow(Icons.SlidersHorizontal, PreferencesTitle, new Vector2(36f, 19f), ref _preferencesOpen, ref _preferencesFocus))
        {
            EditorPreferences preferences = _editor.Preferences;
            _preferencesPlaces.Clear();
            ImGui.SeparatorText("Packages");

            float width = Named("Registry", "Where the packages a game installs are kept, every version as its author made it: your own, or a folder a team shares");
            float buttons = ImGui.CalcTextSize("Browse...Use Default").X + (ImGui.GetStyle().FramePadding.X * 4f) + (ImGui.GetStyle().ItemSpacing.X * 2f);
            string registry = preferences.Registry;
            ImGui.SetNextItemWidth(MathF.Max(ImGui.GetFontSize() * 6f, width - buttons));
            ImGui.InputText("##registry", ref registry, 4096, ImGuiInputTextFlags.ReadOnly);
            ImGui.SameLine();
            ImGui.BeginDisabled(Files.Busy);
            if (Buttons.Text("Browse..."))
            {
                Files.AskForFolder(preferences.Registry, chosen =>
                {
                    if (chosen is not null)
                    {
                        Volatile.Write(ref _chosenRegistry, chosen);
                    }
                });
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled(preferences.RegistryFolder is null);
            if (Buttons.Text("Use Default"))
            {
                SetRegistry(null);
            }

            ImGui.EndDisabled();
            Tooltips.ForItem($"Your own: {PackageRegistry.DefaultFolder}");

            Named("Allow Unsigned", "Add packages abyssengine.net did not sign without asking, and show no warning for them");
            bool allowUnsigned = preferences.AllowUnsignedPackages;
            if (ImGui.Checkbox("##allow-unsigned", ref allowUnsigned))
            {
                SetAllowUnsigned(allowUnsigned);
            }

            Placed(_preferencesPlaces, "allow-unsigned");

            // Where the Game panel's screenshots go, a folder for each game made in it.
            ImGui.SeparatorText("Screenshots");
            float shotsWidth = Named("Folder", "Where the Game panel's screenshots go, a folder of each game's own made in it");
            string screenshots = preferences.Screenshots;
            ImGui.SetNextItemWidth(MathF.Max(ImGui.GetFontSize() * 6f, shotsWidth - buttons));
            ImGui.InputText("##screenshots", ref screenshots, 4096, ImGuiInputTextFlags.ReadOnly);
            ImGui.SameLine();
            ImGui.BeginDisabled(Files.Busy);
            if (Buttons.Text("Browse...##screenshots"))
            {
                Files.AskForFolder(preferences.Screenshots, chosen =>
                {
                    if (chosen is not null)
                    {
                        Volatile.Write(ref _chosenScreenshots, chosen);
                    }
                });
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled(preferences.ScreenshotsFolder is null);
            if (Buttons.Text("Use Default##screenshots"))
            {
                SetScreenshots(null);
            }

            ImGui.EndDisabled();
            Tooltips.ForItem($"Your own: {ScreenshotViewModel.DefaultRoot}");

            // Where the Game panel's videos go, a folder for each game made in it.
            ImGui.SeparatorText("Videos");
            float videosWidth = Named("Folder", "Where the Game panel's videos go, a folder of each game's own made in it");
            string videos = preferences.Videos;
            ImGui.SetNextItemWidth(MathF.Max(ImGui.GetFontSize() * 6f, videosWidth - buttons));
            ImGui.InputText("##videos", ref videos, 4096, ImGuiInputTextFlags.ReadOnly);
            ImGui.SameLine();
            ImGui.BeginDisabled(Files.Busy);
            if (Buttons.Text("Browse...##videos"))
            {
                Files.AskForFolder(preferences.Videos, chosen =>
                {
                    if (chosen is not null)
                    {
                        Volatile.Write(ref _chosenVideos, chosen);
                    }
                });
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled(preferences.VideosFolder is null);
            if (Buttons.Text("Use Default##videos"))
            {
                SetVideos(null);
            }

            ImGui.EndDisabled();
            Tooltips.ForItem($"Your own: {VideoViewModel.DefaultRoot}");

            // When the open scene's unsaved changes are backed up into the project's cache.
            ImGui.SeparatorText("Scenes");
            float backupsWidth = Named("Backups", "When the open scene's unsaved changes are backed up into the project's cache, to be restored after a crash or a game that hangs the editor");
            ImGui.SetNextItemWidth(backupsWidth);
            int backups = (int)preferences.Backups;
            if (ImGui.BeginCombo("##backups", BackupNames[backups]))
            {
                for (int mode = 0; mode < BackupNames.Length; mode++)
                {
                    if (Buttons.Selectable(BackupNames[mode], mode == backups))
                    {
                        SetBackups((SceneBackupMode)mode);
                    }

                    Placed(_preferencesPlaces, $"backups:{mode}");
                }

                ImGui.EndCombo();
            }
            else
            {
                Placed(_preferencesPlaces, "backups");
            }

            // What the Project panel's C# Script holds.
            ImGui.SeparatorText("Scripts");
            float scriptsWidth = Named("New C# Script", "What a script made in the Project panel holds: a component with a system and a plugin, a component alone, or an empty class");
            ImGui.SetNextItemWidth(scriptsWidth);
            int scripts = (int)preferences.NewScripts;
            if (ImGui.BeginCombo("##new-scripts", ScriptNames[scripts]))
            {
                for (int kind = 0; kind < ScriptNames.Length; kind++)
                {
                    if (Buttons.Selectable(ScriptNames[kind], kind == scripts))
                    {
                        SetNewScripts((NewScriptKind)kind);
                    }

                    Placed(_preferencesPlaces, $"new-scripts:{kind}");
                }

                ImGui.EndCombo();
            }
            else
            {
                Placed(_preferencesPlaces, "new-scripts");
            }

            if (_preferencesProblem is { } problem)
            {
                Wrapped(problem, WarningColor);
            }
        }

        ImGui.End();
    }

    /// <summary>Sets what a new script holds, saying where it could not be written.</summary>
    private void SetNewScripts(NewScriptKind kind)
    {
        try
        {
            _editor.Preferences.SetNewScripts(kind);
            _preferencesProblem = null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            _preferencesProblem = $"The preferences could not be written to {_editor.Preferences.File}: {refused.Message}";
        }
    }

    /// <summary>Sets when scenes are backed up, saying where it could not be written.</summary>
    private void SetBackups(SceneBackupMode mode)
    {
        try
        {
            _editor.Preferences.SetBackups(mode);
            _preferencesProblem = null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            _preferencesProblem = $"The preferences could not be written to {_editor.Preferences.File}: {refused.Message}";
        }
    }

    /// <summary>Sets where videos go, saying where it could not be written.</summary>
    private void SetVideos(string? folder)
    {
        try
        {
            _editor.Preferences.SetVideosFolder(folder);
            _preferencesProblem = null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            _preferencesProblem = $"The preferences could not be written to {_editor.Preferences.File}: {refused.Message}";
        }
    }

    /// <summary>Sets where screenshots go, saying where it could not be written.</summary>
    private void SetScreenshots(string? folder)
    {
        try
        {
            _editor.Preferences.SetScreenshotsFolder(folder);
            _preferencesProblem = null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            _preferencesProblem = $"The preferences could not be written to {_editor.Preferences.File}: {refused.Message}";
        }
    }

    /// <summary>Sets whether unsigned packages are added without asking, saying where it could not be written.</summary>
    private void SetAllowUnsigned(bool allow)
    {
        try
        {
            _editor.Preferences.SetAllowUnsignedPackages(allow);
            _preferencesProblem = null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            _preferencesProblem = $"The preferences could not be written to {_editor.Preferences.File}: {refused.Message}";
        }
    }

    /// <summary>Sets where the registry is, saying where it could not be written.</summary>
    private void SetRegistry(string? folder)
    {
        try
        {
            _editor.Preferences.SetRegistryFolder(folder);
            _preferencesProblem = null;
            _editor.Packages.Refresh();
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            _preferencesProblem = $"The preferences could not be written to {_editor.Preferences.File}: {refused.Message}";
        }
    }

    /// <summary>
    /// Window > Package Manager: the game's packages and the registry's beside each other, the one
    /// picked shown on the right - what its manifest says, what it needs and whether the game has
    /// it - with Install for one of the registry's, Export and Remove for one of the game's, and New
    /// Package and Add from File under the list, what was last done beside them.
    /// </summary>
    private void DrawPackages()
    {
        PackagesShown = false;
        _packagePlaces.Clear();
        PackagesViewModel packages = _editor.Packages;
        if (Interlocked.Exchange(ref _chosenArchive, null) is { } archive && !packages.Add(archive) && packages.Unsigned is not null)
        {
            _openUnsigned = true;
        }

        if (!_packagesOpen)
        {
            return;
        }

        if (BeginOwnWindow(Icons.Package, PackagesTitle, new Vector2(54f, 26f), ref _packagesOpen, ref _packagesFocus))
        {
            PackagesShown = true;

            // What the game's packages have changed, read again each time the window is come back
            // to: a file of one may have been saved anywhere since.
            bool focused = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
            if (focused && !_packagesFocused)
            {
                packages.RefreshChanges();
            }

            _packagesFocused = focused;
            float em = ImGui.GetFontSize();
            // The Store's own note while it has one: what is being got, or why it was not, until the window says more.
            (string? note, bool refused) = packages.Store.Note is { } got
                ? (got, packages.Store.Refused)
                : (packages.Note, packages.Refused);
            float footer = ImGui.GetFrameHeightWithSpacing();
            float sources = MathF.Min(em * 10f, ImGui.GetContentRegionAvail().X * 0.25f);
            float list = MathF.Min(em * 16f, (ImGui.GetContentRegionAvail().X - sources) * 0.45f);

            // Where packages are listed from, a column of sources; the packages of the one picked
            // beside it; and the one picked of those beside that.
            if (ImGui.BeginChild("##package-sources", new Vector2(sources, -footer), ImGuiChildFlags.Borders))
            {
                DrawPackageSources(packages);
            }

            ImGui.EndChild();
            ImGui.SameLine();
            if (ImGui.BeginChild("##package-list", new Vector2(list, -footer), ImGuiChildFlags.Borders))
            {
                // The game's and the registry's searched here, by name, id and keywords; the Store asks the website.
                if (packages.View != PackageView.Store)
                {
                    string search = packages.Search;
                    ImGui.SetNextItemWidth(-1f);
                    if (ImGui.InputTextWithHint("##package-search", PackageSearchHint, ref search, SearchLimit))
                    {
                        packages.Search = search;
                    }

                    Placed(_packagePlaces, "package-search");
                }

                switch (packages.View)
                {
                    case PackageView.Updates:
                        DrawPackageRows(null, packages.Updates, packages);
                        break;
                    case PackageView.AbyssRegistry:
                        DrawPackageRows(null, packages.AbyssRegistry, packages);
                        break;
                    case PackageView.MyAssets:
                        DrawPackageRows(null, packages.MyAssets, packages);
                        DrawAssetsState(packages.Store);
                        break;
                    case PackageView.Store:
                        DrawStoreRows(packages.Store);
                        break;
                    default:
                        IReadOnlyList<PackageGroup> groups = packages.Groups;
                        foreach (PackageGroup group in groups)
                        {
                            DrawPackageRows(group.Heading, group.Rows, packages);
                        }

                        IReadOnlyList<ListedPackage> missingFound = packages.MissingFound;
                        DrawPackageRows(groups.Count > 0 && missingFound.Count > 0 ? "Missing" : null, [], packages, missingFound, none: groups.Count == 0);
                        break;
                }
            }

            ImGui.EndChild();
            ImGui.SameLine();
            if (ImGui.BeginChild("##package-details", new Vector2(0f, -footer)))
            {
                _packagePlaces["details"] = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
                if (packages.View == PackageView.Store || packages.PickedOnline is not null)
                {
                    DrawStoreDetails(packages.Store);
                    if (packages.Store.Item is { } item)
                    {
                        DrawStoreMedia(packages, item);
                    }
                }
                else
                {
                    DrawPackageDetails(packages);

                    // What the package says of itself, under what can be done with it.
                    if (packages.PickedReadme is { } readme && !packages.PickedMissing)
                    {
                        ImGui.Spacing();
                        ImGui.Separator();
                        ImGui.Spacing();
                        DrawReadme(readme, packages.Store.Pictures, packages.Visit);
                    }
                }
            }

            ImGui.EndChild();

            if (Buttons.Text($"{Icons.Plus} New Package"))
            {
                _openNewPackage = true;
            }

            Placed(_packagePlaces, "new");
            ImGui.SameLine();
            ImGui.BeginDisabled(Files.Busy);
            if (Buttons.Text("Add from File..."))
            {
                Files.AskForPackage(chosen =>
                {
                    if (chosen is not null)
                    {
                        Volatile.Write(ref _chosenArchive, chosen);
                    }
                });
            }

            ImGui.EndDisabled();
            Tooltips.ForItem("Copies a package's file into the registry, every file checked against its hash, to install from there");
            Placed(_packagePlaces, "add");

            // Beside the buttons, so they never move: one line cut to the room there is, the
            // whole of it under the pointer.
            PackageNoteTooltip = null;
            if (note is not null)
            {
                ImGui.SameLine();
                string shown = Fit(note.ReplaceLineEndings(" "), ImGui.GetContentRegionAvail().X);
                Said(shown, refused ? WarningColor : null);
                Placed(_packagePlaces, "note");
                if (shown != note)
                {
                    Tooltips.ForItem(() => PackageNoteTooltip = note);
                }
            }

            DrawExportPopup(packages);
            DrawRemovePopup(packages);
            DrawRevertPopup(packages);
            DrawUpdatePopup(packages);
            DrawNewPackagePopup(packages);
            DrawUnsignedPopup(packages);
        }

        ImGui.End();
    }

    /// <summary>A heading and its packages, each picked by a click, a newer version the registry has said beside the game's.</summary>
    /// <remarks>
    /// Under them, each package settings/packages.json lists that the game is missing, its version
    /// said as missing. A registry's row the game has says the version it has. Without a heading, the
    /// source's column says what they are.
    /// </remarks>
    private void DrawPackageRows(string? heading, IReadOnlyList<PackageRow> rows, PackagesViewModel packages, IReadOnlyList<ListedPackage>? missing = null, bool none = true)
    {
        if (heading is not null)
        {
            Said(heading);
        }

        missing ??= [];
        if (none && rows.Count == 0 && missing.Count == 0)
        {
            Said(packages.Searching ? "Nothing matches." : "None");
        }

        foreach (PackageRow row in rows)
        {
            float end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            string version = row.Has is { } has ? (has == row.Version ? $"{has} · in project" : $"{has} in project · {row.Version}")
                : row.Newer is { } newer ? $"{row.Version} · {newer} newer"
                : row.Online ? $"{row.Version} · on the website"
                : row.Version;
            string whole = $"{Icons.Package} {row.Name}";
            string name = RowName(whole, end, version, row.Changed);
            if (Buttons.Selectable($"{name}##{row.Id}", row.Online ? packages.PickedOnline == row.Id : packages.Picked == row.Id))
            {
                if (row.Online)
                {
                    packages.PickOnline(row.Id);
                }
                else
                {
                    packages.Picked = row.Id;
                }
            }

            Placed(_packagePlaces, $"row:{row.Id}");
            Vector2 named = ImGui.GetItemRectMin() + new Vector2(ImGui.GetStyle().FramePadding.X, 0f);
            _packagePlaces[$"name:{row.Id}"] = (named, named + ImGui.CalcTextSize(name));

            if (row.Changed)
            {
                _packagePlaces[$"changed:{row.Id}"] = ChangedDot(name, name == whole ? null : row.Name);
            }
            else if (name != whole)
            {
                Tooltips.ForItem(row.Name);
            }

            ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), end - ImGui.CalcTextSize(version).X));
            Said(version);
            Placed(_packagePlaces, $"version:{row.Id}");
        }

        foreach (ListedPackage listed in missing)
        {
            float end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            string version = $"{listed.Version} · missing";
            if (Buttons.Selectable($"{RowName($"{Icons.Package} {listed.Id}", end, version, changed: false)}##{listed.Id}", packages.Picked == listed.Id))
            {
                packages.Picked = listed.Id;
            }

            Placed(_packagePlaces, $"row:{listed.Id}");
            Tooltips.ForItem($"{listed.Id}: {PackageList.PathName} lists it, and no registry has the version to put back");
            ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), end - ImGui.CalcTextSize(version).X));
            Said(version, WarningColor);
        }

        ImGui.Spacing();
    }

    /// <summary>
    /// The sources packages are listed from, one picked: In Project, the game's own, with Updates under
    /// it, the Abyss Registry and My Assets; In Project and Updates each with how many it lists.
    /// </summary>
    private void DrawPackageSources(PackagesViewModel packages)
    {
        void Source(string key, string icon, string name, PackageView view, int? count, float indent = 0f)
        {
            float end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            if (indent > 0f)
            {
                ImGui.Indent(indent);
            }

            if (Buttons.Selectable($"{icon} {name}##source-{key}", packages.View == view))
            {
                packages.View = view;
                if (view == PackageView.Store)
                {
                    packages.Store.Open();
                }
            }

            Placed(_packagePlaces, $"source:{key}");
            if (count is { } shown)
            {
                string number = shown.ToString(System.Globalization.CultureInfo.InvariantCulture);
                ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), end - ImGui.CalcTextSize(number).X));
                Said(number);
                Placed(_packagePlaces, $"count:{key}");
            }

            if (indent > 0f)
            {
                ImGui.Unindent(indent);
            }
        }

        Source("in-project", Icons.Folder, "In Project", PackageView.InProject, packages.Installed.Count + packages.Missing.Count);
        Source("updates", Icons.ArrowsClockwise, "Updates", PackageView.Updates, packages.Updates.Count, ImGui.GetFontSize());
        ImGui.Spacing();
        Source("abyss", Icons.Package, "Abyss Registry", PackageView.AbyssRegistry, null);
        Source("mine", Icons.Stack, "My Assets", PackageView.MyAssets, null);
        ImGui.Spacing();
        Source("store", Icons.Storefront, "Store", PackageView.Store, null);
    }

    /// <summary>What the search box over a list of the game's and the registry's packages says before anything is typed.</summary>
    private const string PackageSearchHint = Icons.MagnifyingGlass + " Search: name, id, keyword";

    /// <summary>Under My Assets: what the account owns being read, why it was not, or that signing in lists it.</summary>
    private void DrawAssetsState(StoreViewModel store)
    {
        ImGui.PushTextWrapPos(0f);
        if (store.Account.State is not AccountState.SignedIn)
        {
            Said($"Sign in to list what you own on {store.Account.Site.Address.Host} too.");
            if (store.Account.SignIn.CanExecute() && Buttons.Text($"{Icons.SignIn} Sign In"))
            {
                store.Account.SignIn.Execute();
            }
        }
        else if (store.AssetsLoading)
        {
            Said("Reading what you own on the website…");
        }
        else if (store.AssetsProblem is { } problem)
        {
            Said(problem, WarningColor);
        }

        ImGui.PopTextWrapPos();
    }

    /// <summary>What the Store's search box says before anything is typed.</summary>
    private const string StoreSearchHint = Icons.MagnifyingGlass + " Search the Store";

    /// <summary>
    /// The Store's packages, the most downloaded first: a search box over them, searched once typing rests, and
    /// More under them for the next page; each row its price, or the version the game has.
    /// </summary>
    private void DrawStoreRows(StoreViewModel store)
    {
        string search = store.Search;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextWithHint("##store-search", StoreSearchHint, ref search, SearchLimit))
        {
            store.Search = search;
        }

        Placed(_packagePlaces, "store-search");
        if (store.Problem is { } problem)
        {
            Wrapped(problem, WarningColor);
            if (Buttons.Text("Try Again"))
            {
                store.Open();
            }

            return;
        }

        IReadOnlyList<StoreRow> rows = store.Rows;
        if (rows.Count == 0)
        {
            Said(store.Loading ? "Loading…" : store.Search.Trim().Length > 0 ? "Nothing matches." : "None");
            return;
        }

        foreach (StoreRow row in rows)
        {
            float end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            string right = row.Has is { } has ? $"{has} · in project" : row.Price;
            string whole = $"{Icons.Package} {row.Name}";
            string name = RowName(whole, end, right, changed: false);
            if (Buttons.Selectable($"{name}##store-{row.Id}", store.Picked == row.Id))
            {
                store.Picked = row.Id;
            }

            Placed(_packagePlaces, $"store:{row.Id}");
            Tooltips.ForItem(name == whole ? $"{row.Id} · {row.Publisher}" : $"{row.Name} · {row.Id} · {row.Publisher}");
            ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), end - ImGui.CalcTextSize(right).X));
            Said(right);
        }

        ImGui.Spacing();
        if (store.HasMore)
        {
            ImGui.BeginDisabled(store.Loading);
            if (Buttons.Text(store.Loading ? "Loading…" : $"More ({rows.Count} of {store.Count})"))
            {
                store.More();
            }

            ImGui.EndDisabled();
            Placed(_packagePlaces, "store-more");
        }
        else if (store.Loading)
        {
            Said("Loading…");
        }
    }

    /// <summary>The Store's package picked: what it is and costs, what it needs, and Get or Install; or why not.</summary>
    private void DrawStoreDetails(StoreViewModel store)
    {
        if (store.Item is not { } item)
        {
            ImGui.PushTextWrapPos(0f);
            Said(store.ItemProblem is { } unread ? unread : store.Picked is null
                ? $"The packages of {store.Account.Site.Address.Host}. Pick one to see it."
                : "Loading…");
            ImGui.PopTextWrapPos();
            return;
        }

        // Its icon, the store's, beside its name where it has one.
        float side = (ImGui.GetTextLineHeightWithSpacing() * 2f) + ImGui.GetTextLineHeight();
        Vector2 at = ImGui.GetCursorScreenPos();
        bool pictured = StoreIcon(store, item.Id, at, side);
        if (pictured)
        {
            _packagePlaces["store-icon"] = (at, at + new Vector2(side));
            ImGui.Dummy(new Vector2(side));
            ImGui.SameLine();
            ImGui.BeginGroup();
        }

        ImGui.TextUnformatted(pictured ? item.Name : $"{Icons.Package} {item.Name}");
        Said($"{item.Id} · {item.LatestVersion ?? "no version yet"} · {item.Publisher}");
        if (pictured)
        {
            ImGui.EndGroup();
        }
        if (item.Description is { Length: > 0 } description)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(description);
            ImGui.PopTextWrapPos();
        }

        ImGui.Spacing();
        if (ImGui.BeginTable("##store-facts", 2, ImGuiTableFlags.SizingFixedFit))
        {
            void Fact(string name, string value, bool warn = false)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                Said(name);
                ImGui.TableNextColumn();
                if (warn)
                {
                    Said(value, WarningColor);
                }
                else
                {
                    ImGui.TextUnformatted(value);
                }
            }

            Fact("Price", item.Owned ? "Owned" : store.Rows.FirstOrDefault(row => row.Id == item.Id)?.Price ?? "Free");
            Fact("Downloads", item.Downloads.ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
            if (item.EngineRange is { } engine)
            {
                Fact("Engine", $"{engine} (this editor: {EngineVersion.Current})", warn: !store.EngineFits);
            }

            foreach (PackageNeedOnline need in item.Needs)
            {
                Fact("Needs", store.HasOf(need.Id) is { } has ? $"{need.Id} {need.Range} ({has} installed)" : $"{need.Id} {need.Range}");
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        IReadOnlyList<string> versions = item.Versions.Count > 0 ? item.Versions : item.LatestVersion is { } latest ? [latest] : [];
        string? storeVersion = VersionPicked(ref _storeVersion, item.Id, versions);
        if (versions.Count > 0)
        {
            ImGui.SetNextItemWidth(ImGui.GetFontSize() * 7f);
            if (ImGui.BeginCombo("##store-version", storeVersion ?? string.Empty))
            {
                foreach (string version in versions)
                {
                    if (Buttons.Selectable(version, version == storeVersion))
                    {
                        _storeVersion = (item.Id, version);
                        storeVersion = version;
                    }
                }

                ImGui.EndCombo();
            }

            ImGui.SameLine();
        }

        string? why = store.WhyNot;
        if (why == StoreViewModel.SignInFirst && store.Account.SignIn.CanExecute())
        {
            if (Buttons.Text($"{Icons.SignIn} Sign In to Get"))
            {
                store.Account.SignIn.Execute();
            }

            Placed(_packagePlaces, "store-sign-in");
        }
        else
        {
            ImGui.BeginDisabled(store.Action is null || store.Getting is not null || storeVersion is null);
            if (Buttons.Text(store.Getting == item.Id ? "Getting…" : store.Action ?? "Get") && storeVersion is { } chosen)
            {
                store.Get(chosen);
            }

            ImGui.EndDisabled();
            Placed(_packagePlaces, "store-get");
            Tooltips.ForItem(why ?? (store.Action == "Get"
                ? "Adds it to your My Assets, free, and installs it in the game with what it needs"
                : "Downloads it into the registry with what it needs, and installs it in the game"));
        }

        ImGui.SameLine();
        if (Buttons.Text("Open on Website"))
        {
            store.OpenPage();
        }

        Placed(_packagePlaces, "store-page");
        if (why is not null)
        {
            Wrapped(why);
        }
    }

    /// <summary>The store's icons drawn in the window, by package, each the texture it is in and the picture given it last.</summary>
    private readonly Dictionary<string, (uint Texture, int Version)> _storeIcons = new(StringComparer.Ordinal);

    /// <summary>
    /// Draws the store's icon of a package into a square, giving it a paint texture of its own first: whether it has
    /// one to draw. The textures are handed out again once there are more icons than <see cref="StoreIconSlots"/>.
    /// </summary>
    private bool StoreIcon(StoreViewModel store, string id, Vector2 min, float side)
    {
        if (store.IconOf(id) is not { Pixels: { } pixels } picture || UploadTexture is null)
        {
            return false;
        }

        if (!_storeIcons.TryGetValue(id, out (uint Texture, int Version) given) || given.Version != picture.Version)
        {
            if (!_storeIcons.ContainsKey(id) && _storeIcons.Count >= StoreIconSlots)
            {
                _storeIcons.Clear();
            }

            uint texture = given.Texture != 0 ? given.Texture : StoreIconTextures + (uint)_storeIcons.Count;
            try
            {
                UploadTexture(texture, (uint)picture.Size, (uint)picture.Size, pixels);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "packages", $"{id}'s icon could not be shown: {refused.Message}");
                return false;
            }

            given = (texture, picture.Version);
            _storeIcons[id] = given;
        }

        ImGui.GetWindowDrawList().AddImage((IntPtr)given.Texture, min, min + new Vector2(side), Vector2.Zero, Vector2.One);
        return true;
    }

    /// <summary>The version the Store's Get installs, as its list has it.</summary>
    private (string Id, string? Version) _storeVersion;

    /// <summary>The color a package changed since it was installed is marked in: an amber dot after its name.</summary>
    private static readonly Vector4 ChangedColor = new(0.96f, 0.70f, 0.30f, 1f);

    /// <summary>What resting on a changed package says.</summary>
    private const string ChangedTip = "Changed here since it was installed: Revert to Original in the Package Manager puts it back";

    /// <summary>
    /// The amber dot after a package's name, the item just drawn, that marks it changed since it
    /// was installed, resting on the item saying what it means; where it was drawn.
    /// </summary>
    /// <summary>
    /// A row's name as it fits before what the row says at its right end, <paramref name="right"/>, ending at
    /// <paramref name="end"/>, and a changed package's dot after it: cut with an ellipsis where it is longer.
    /// </summary>
    private static string RowName(string name, float end, string right, bool changed)
    {
        float em = ImGui.GetFontSize();
        float room = end - ImGui.GetCursorPosX() - ImGui.CalcTextSize(right).X - (ImGui.GetStyle().ItemSpacing.X * 2f) - (changed ? em : 0f);
        return Fit(name, MathF.Max(room, em * 3f));
    }

    private static (Vector2 Min, Vector2 Max) ChangedDot(string name, string? whole = null)
    {
        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        float radius = MathF.Max(2.5f, ImGui.GetFontSize() * 0.2f);
        var center = new Vector2(min.X + ImGui.CalcTextSize(name).X + (radius * 3f), (min.Y + max.Y) * 0.5f);
        ImGui.GetWindowDrawList().AddCircleFilled(center, radius, ImGui.ColorConvertFloat4ToU32(ChangedColor));
        Tooltips.ForItem(whole is null ? ChangedTip : $"{whole} · {ChangedTip}");
        return (center - new Vector2(radius), center + new Vector2(radius));
    }

    /// <summary>What the picked package's manifest says, what it needs, and what can be done with it.</summary>
    /// <summary>
    /// The Build Profiles whose builds the picked package goes into, as a layer mask is picked: Nothing,
    /// Everything - each, those made later too - and a box for each profile of the platforms it is for,
    /// which keeps the list open, so several are ticked at once.
    /// </summary>
    private void DrawPackageBuilds(PackagesViewModel packages)
    {
        IReadOnlyList<BuildProfile> profiles = packages.PickedProfiles;
        IReadOnlyList<string>? into = packages.PickedInto;
        string named = string.Join(", ", profiles.Where(profile => into?.Contains(profile.Id) == true).Select(profile => profile.Name));
        string shown = into is null ? "Everything" : named.Length > 0 ? named : "Nothing";
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 14f);
        bool open = ImGui.BeginCombo("##package-builds", shown);
        Placed(_packagePlaces, "builds");
        if (!open)
        {
            return;
        }

        if (Buttons.Selectable("Nothing", into is { Count: 0 }))
        {
            Later(() => packages.PutPickedInto([]));
        }

        Placed(_packagePlaces, "builds:Nothing");
        if (Buttons.Selectable("Everything", into is null))
        {
            Later(() => packages.PutPickedInto(null));
        }

        Placed(_packagePlaces, "builds:Everything");
        ImGui.Separator();
        foreach (BuildProfile profile in profiles)
        {
            bool on = into is null || into.Contains(profile.Id);
            if (ImGui.Checkbox($"{PlatformIcon(BuildProfiles.PlatformOf(profile))}  {profile.Name}##{profile.Id}", ref on))
            {
                List<string> now = into is null ? [.. profiles.Select(each => each.Id)] : [.. into];
                if (on)
                {
                    now.Add(profile.Id);
                }
                else
                {
                    now.Remove(profile.Id);
                }

                Later(() => packages.PutPickedInto(now));
            }

            Placed(_packagePlaces, "builds:" + profile.Id);
        }

        ImGui.EndCombo();
    }

    private void DrawPackageDetails(PackagesViewModel packages)
    {
        // Listed, and no build could put it back: what is wrong, and taking it off the list.
        if (packages.PickedMissing && packages.Missing.FirstOrDefault(listed => listed.Id == packages.Picked) is { } missing)
        {
            ImGui.TextUnformatted($"{Icons.Package} {missing.Id}");
            Wrapped($"{PackageList.PathName} lists {missing.Id} {missing.Version}, and the game's packages folder has no {missing.Id}: no registry here has that version to put back. Install it again, or take it off the list.", WarningColor);
            ImGui.Spacing();
            if (Buttons.Text("Take Off the List"))
            {
                packages.Forget();
            }

            Placed(_packagePlaces, "forget");
            Tooltips.ForItem($"Takes {missing.Id} off {PackageList.PathName}, so builds stop asking for it");
            return;
        }

        if (packages.Manifest is not { } manifest)
        {
            Said(packages.Installed.Count + packages.Available.Count == 0
                ? "No packages yet: make one with New Package, or add one's file to the registry."
                : "Pick a package to see it.");
            return;
        }

        ImGui.TextUnformatted($"{Icons.Package} {manifest.DisplayName}");
        string who = manifest.Author is { } author ? $" · {author.Name}" : string.Empty;
        Said($"{manifest.Id} · {manifest.Version}{who}");
        if (manifest.Description is { Length: > 0 } description)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(description);
            ImGui.PopTextWrapPos();
        }

        ImGui.Spacing();
        if (ImGui.BeginTable("##package-facts", 2, ImGuiTableFlags.SizingFixedFit))
        {
            void Fact(string name, string value, bool warn = false)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                Said(name);
                ImGui.TableNextColumn();
                if (warn)
                {
                    Said(value, WarningColor);
                }
                else
                {
                    ImGui.TextUnformatted(value);
                }
            }

            Fact("License", manifest.License ?? "Not said");
            if (manifest.Engine is { } engine)
            {
                Fact("Engine", $"{engine} (this editor: {EngineVersion.Current})", warn: !packages.EngineFits);
            }

            foreach (PackageNeed need in packages.Needs)
            {
                Fact("Needs", need.Installed is { } has ? $"{need.Id} {need.Range} ({has} installed)" : $"{need.Id} {need.Range} (not installed)", warn: need.Installed is not null && !need.Fits);
            }

            if (packages.PickedInstalled)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                Said("Builds");
                Tooltips.ForItem("The Build Profiles whose builds it goes into, of the platforms it is for. Everything is each, those made later too");
                ImGui.TableNextColumn();
                DrawPackageBuilds(packages);
            }

            if (manifest.Copyright is { } copyright)
            {
                Fact("Copyright", copyright);
            }

            // Who signed the registry's archive of the version shown, where it has one.
            if (packages.PickedSignature is { } signature)
            {
                Fact("Signature", signature.Said, signature.Warn);
            }

            // What the game's copy has changed of what it was installed as, where it has.
            if (packages.PickedChanges is { Any: true } changes)
            {
                Fact("Changed here", ChangesSaid(changes), warn: true);
            }

            // A version the list says, a teammate's update, that the copy here was not moved to: it is changed, or no registry has it.
            if (packages.ListedVersion is { } listedAt)
            {
                Fact("Listed", $"{listedAt} in {PackageList.PathName}, not the version here", warn: true);
            }

            ImGui.EndTable();
        }

        ImGui.Spacing();
        if (packages.PickedInstalled)
        {
            if (Buttons.Text("Export..."))
            {
                packages.BeginExport();
                _openExport = true;
            }

            Placed(_packagePlaces, "export");
            Tooltips.ForItem("Writes it into the registry as a version of it, for other games to install");
            ImGui.SameLine();
            if (Buttons.Text("Remove..."))
            {
                packages.BeginRemove();
                _openRemove = true;
            }

            Placed(_packagePlaces, "remove");
            Tooltips.ForItem($"Takes it out of the game, into the {_editor.Project.TrashName}, saying first what uses it");

            // Put back as it was installed, where it has changed and the registry has its version.
            if (packages.PickedChanges is not null)
            {
                ImGui.SameLine();
                string? problem = packages.RevertProblem;
                ImGui.BeginDisabled(problem is not null);
                if (Buttons.Text("Revert to Original..."))
                {
                    _openRevert = true;
                }

                ImGui.EndDisabled();
                Placed(_packagePlaces, "revert");
                Tooltips.ForItem(problem ?? $"Puts it back as the registry's {manifest.Version}, your versions of what that changes going to the {_editor.Project.TrashName}");
            }

            // Every version the registry has, the one the game has among them, the newest picked as the
            // package is: another version, newer or older, is changed to through the tree of what it
            // changes, and only once it is picked, and the one the game has offers nothing to do.
            IReadOnlyList<string> offered = packages.PickedVersions;
            if (offered.Count > 1)
            {
                string? updateVersion = VersionPicked(ref _updateVersion, manifest.Id, offered);
                string Shown(string? version) => version == manifest.Version ? $"{version} (installed)" : version ?? string.Empty;

                ImGui.SetNextItemWidth(ImGui.GetFontSize() * 9f);
                bool open = ImGui.BeginCombo("##update-version", Shown(updateVersion));
                Placed(_packagePlaces, "update-version");
                if (open)
                {
                    foreach (string version in offered)
                    {
                        if (Buttons.Selectable(Shown(version), version == updateVersion))
                        {
                            _updateVersion = (manifest.Id, version);
                            updateVersion = version;
                        }

                        Placed(_packagePlaces, $"update-version:{version}");
                    }

                    ImGui.EndCombo();
                }

                if (updateVersion is { } target && target != manifest.Version)
                {
                    ImGui.SameLine();
                    ImGui.BeginDisabled(packages.Store.Getting is not null);
                    if (Buttons.Text($"{(Older(target, manifest.Version) ? "Go Back" : "Update")} to {target}"))
                    {
                        // A version the website alone has downloaded into the registry first, with what it needs.
                        if (packages.NeedsDownload(target))
                        {
                            packages.Store.Download(manifest.Id, target, got =>
                            {
                                if (got)
                                {
                                    packages.Refresh();
                                    StartUpdate(packages, target);
                                }
                            });
                        }
                        else
                        {
                            StartUpdate(packages, target);
                        }
                    }

                    ImGui.EndDisabled();

                    Placed(_packagePlaces, "update");
                    Tooltips.ForItem("Changes it to that version: at once where you changed none of the files it changes; where you did, or it would break another package, it says first what changes, your files left as yours unless you tick them");
                }
            }

            return;
        }

        // One of the registry's: installed at the version picked, the newest first.
        IReadOnlyList<string> versions = packages.Versions;
        string? installVersion = VersionPicked(ref _installVersion, packages.Picked ?? string.Empty, versions);
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 7f);
        if (ImGui.BeginCombo("##install-version", installVersion ?? string.Empty))
        {
            foreach (string version in versions)
            {
                if (Buttons.Selectable(version, version == installVersion))
                {
                    _installVersion = (packages.Picked ?? string.Empty, version);
                    installVersion = version;
                }
            }

            ImGui.EndCombo();
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(installVersion is null);
        if (Buttons.Text("Install") && installVersion is { } chosen)
        {
            packages.Install(chosen);
        }

        ImGui.EndDisabled();
        Placed(_packagePlaces, "install");
        Tooltips.ForItem("Into the game's packages, with each package it needs the game has not");
    }

    /// <summary>
    /// Changes the picked package to a version the registry has: asked only where it takes something of the person's
    /// or breaks something; else done at once, said in the note and in Logs.
    /// </summary>
    private void StartUpdate(PackagesViewModel packages, string target)
    {
        packages.BeginUpdate(target);
        if (packages.UpdateAsks)
        {
            _openUpdate = true;
        }
        else if (packages.UpdatePlan is not null)
        {
            packages.Update();
        }
    }

    /// <summary>The version the Install button installs, as its list has it, and the package it was picked for.</summary>
    private (string Id, string? Version) _installVersion;

    /// <summary>The version the Update button changes the game's package to, as its list has it, and the package it was picked for.</summary>
    private (string Id, string? Version) _updateVersion;

    /// <summary>
    /// The version a list of <paramref name="id"/>'s picks: the one picked in it, while it is still
    /// that package's and the list still has it, else the list's first, its newest. Never one picked
    /// in another package's list, which this one may happen to have too, and never an older one
    /// unless it is picked.
    /// </summary>
    private static string? VersionPicked(ref (string Id, string? Version) held, string id, IReadOnlyList<string> versions)
    {
        if (held.Id != id || held.Version is not { } version || !versions.Contains(version))
        {
            held = (id, versions.Count > 0 ? versions[0] : null);
        }

        return held.Version;
    }

    /// <summary>Whether <paramref name="version"/> comes before <paramref name="than"/>.</summary>
    private static bool Older(string? version, string than) =>
        PackageVersion.Parse(version) is { } at && PackageVersion.Parse(than) is { } other && at.CompareTo(other) < 0;

    /// <summary>Export's question: the version to write, the next patch to start with, raised by a button.</summary>
    private void DrawExportPopup(PackagesViewModel packages)
    {
        if (_openExport)
        {
            _openExport = false;
            ImGui.OpenPopup(ExportPopup);
        }

        if (!Dialogs.Begin(ExportPopup, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        ImGui.TextUnformatted($"{packages.Manifest?.DisplayName} into the registry, as");
        string version = packages.ExportVersion;
        ImGui.SetNextItemWidth(ImGui.GetFontSize() * 8f);
        if (ImGui.InputText("##export-version", ref version, 64))
        {
            packages.ExportVersion = version;
        }

        foreach ((string label, PackageBump bump) in (ReadOnlySpan<(string, PackageBump)>)[("Patch", PackageBump.Patch), ("Minor", PackageBump.Minor), ("Major", PackageBump.Major)])
        {
            ImGui.SameLine();
            if (Buttons.Text(label))
            {
                packages.Bump(bump);
            }
        }

        // Wrapped, so a long one does not widen a window sized to what it holds. What the store would refuse does not
        // stop Export, which is the registry's.
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 28f);
        foreach (string problem in packages.ExportProblem is { } stops ? [stops, .. packages.ExportStoreProblems] : packages.ExportStoreProblems)
        {
            Said(problem, WarningColor);
        }

        ImGui.PopTextWrapPos();
        ImGui.BeginDisabled(packages.ExportProblem is not null);
        if (Buttons.Text("Export") && packages.Export())
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndDisabled();
        ImGui.SameLine();
        if (Buttons.Text("Cancel"))
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// Add from File's question for a file no key the editor trusts signed: Add Anyway, ticked to allow every one from
    /// then on without asking, or Cancel.
    /// </summary>
    private void DrawUnsignedPopup(PackagesViewModel packages)
    {
        if (_openUnsigned)
        {
            _openUnsigned = false;
            _alwaysUnsigned = false;
            ImGui.OpenPopup(UnsignedPopup);
        }

        if (!Dialogs.Begin(UnsignedPopup, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        if (packages.Unsigned is not { } file)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }

        ImGui.TextUnformatted($"Add {Path.GetFileName(file)} to the registry?");
        Said(packages.UnsignedHasKey ? "It is signed with a key this editor does not trust." : "It is not signed by abyssengine.net.", WarningColor);
        ImGui.Checkbox("Always allow unsigned packages", ref _alwaysUnsigned);
        if (Buttons.Text("Add Anyway"))
        {
            packages.AddUnsigned(_alwaysUnsigned);
            ImGui.CloseCurrentPopup();
        }

        ImGui.SameLine();
        if (Buttons.Text("Cancel"))
        {
            packages.KeepOut();
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// Remove's question: what uses the package, which will miss it, and what the registry cannot
    /// give back, answered Remove - Remove Anyway, where something uses it - or Cancel.
    /// </summary>
    private void DrawRemovePopup(PackagesViewModel packages)
    {
        if (_openRemove)
        {
            _openRemove = false;
            ImGui.OpenPopup(RemovePopup);
        }

        if (!Dialogs.Begin(RemovePopup, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        float em = ImGui.GetFontSize();
        ImGui.TextUnformatted($"Remove {packages.Manifest?.DisplayName} from the game?");
        Said($"Into the {_editor.Project.TrashName}, with everything in it.");
        PackageUsers users = packages.RemoveUsers ?? new PackageUsers([], [], []);
        if (users.Any)
        {
            ImGui.Spacing();
            ImGui.PushTextWrapPos(em * 28f);
            Said("What uses it will miss it: a scene shows nothing where its files were, and the game's code and its Rust will not build while anything names it.", WarningColor);
            ImGui.PopTextWrapPos();
            float rows = users.Files.Count + users.Packages.Count + users.Scripts.Count + users.Crates.Count + 4;
            if (ImGui.BeginChild("##remove-users", new Vector2(em * 28f, MathF.Min(rows, 12f) * ImGui.GetTextLineHeightWithSpacing()), ImGuiChildFlags.Borders))
            {
                void Users(string heading, IReadOnlyList<string> names)
                {
                    if (names.Count == 0)
                    {
                        return;
                    }

                    Said(heading);
                    foreach (string name in names)
                    {
                        ImGui.TextUnformatted("  " + name);
                    }
                }

                Users("Files that name its files or components", users.Files);
                Users("Packages that need it", users.Packages);
                Users("Scripts that name its namespace", users.Scripts);
                Users("Crates that name its crate", users.Crates);
            }

            ImGui.EndChild();
        }

        if (packages.RemoveLoses is { } loses)
        {
            ImGui.Spacing();
            ImGui.PushTextWrapPos(em * 28f);
            Said(loses, WarningColor);
            ImGui.PopTextWrapPos();
        }

        ImGui.Spacing();
        if (Buttons.Text(users.Any ? "Remove Anyway" : "Remove"))
        {
            packages.Remove();
            ImGui.CloseCurrentPopup();
        }

        Placed(_packagePlaces, "remove:yes");
        ImGui.SameLine();
        if (Buttons.Text("Cancel"))
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    /// <summary>What a package has changed, in a line: <c>3 files: 1 changed, 1 added, 1 gone</c>.</summary>
    internal static string ChangesSaid(PackageChanges changes)
    {
        IEnumerable<string> parts = new[] { (changes.Changed.Count, "changed"), (changes.Added.Count, "added"), (changes.Gone.Count, "gone") }
            .Where(part => part.Item1 > 0)
            .Select(part => $"{part.Item1} {part.Item2}");
        return $"{changes.Count} {(changes.Count == 1 ? "file" : "files")}: {string.Join(", ", parts)}";
    }

    /// <summary>
    /// Revert to Original's question: each file the package has changed, as putting it back does to
    /// it - written as it was, taken out, written again - and where the person's versions go,
    /// answered Revert or Cancel.
    /// </summary>
    private void DrawRevertPopup(PackagesViewModel packages)
    {
        if (_openRevert)
        {
            _openRevert = false;
            packages.RefreshChanges();
            ImGui.OpenPopup(RevertPopup);
        }

        if (!Dialogs.Begin(RevertPopup, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        float em = ImGui.GetFontSize();
        PackageChanges changes = packages.PickedChanges ?? new PackageChanges([], [], []);
        ImGui.TextUnformatted($"Put {packages.Manifest?.DisplayName} back as the registry's {packages.Manifest?.Version}?");
        Said(ChangesSaid(changes));
        if (ImGui.BeginChild("##revert-files", new Vector2(em * 28f, MathF.Min(changes.Count + 1f, 12f) * ImGui.GetTextLineHeightWithSpacing()), ImGuiChildFlags.Borders))
        {
            void Listed(string tag, IReadOnlyList<string> paths)
            {
                foreach (string path in paths)
                {
                    Said(tag);
                    ImGui.SameLine(em * 7f);
                    ImGui.TextUnformatted(path);
                }
            }

            Listed("Written back", changes.Changed);
            Listed("Taken out", changes.Added);
            Listed("Restored", changes.Gone);
        }

        ImGui.EndChild();
        if (changes.Changed.Count + changes.Added.Count > 0)
        {
            Said($"Your versions of those written back and taken out go to the {_editor.Project.TrashName}.");
        }

        ImGui.BeginDisabled(packages.RevertProblem is not null);
        if (Buttons.Text("Revert"))
        {
            packages.Revert();
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndDisabled();
        Placed(_packagePlaces, "revert:yes");
        ImGui.SameLine();
        if (Buttons.Text("Cancel"))
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// Update's question: what changing the picked package to another version does to each file, as
    /// a tree of its folders, each file ticked to take the version's or not to keep the game's - one
    /// the person changed too starting unticked, the manifest always taken - with what the version
    /// needs that the game has not, what it would break, and the person's files it leaves alone.
    /// </summary>
    private void DrawUpdatePopup(PackagesViewModel packages)
    {
        if (_openUpdate)
        {
            _openUpdate = false;
            ImGui.OpenPopup(UpdatePopup);
        }

        if (!Dialogs.Begin(UpdatePopup, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        if (packages.UpdatePlan is not { } plan)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }

        float em = ImGui.GetFontSize();
        bool back = Older(plan.To, plan.From);
        ImGui.TextUnformatted($"{(back ? "Go back with" : "Update")} {packages.Manifest?.DisplayName} from {plan.From} to {plan.To}");
        ImGui.PushTextWrapPos(em * 30f);
        foreach (string said in plan.Problems.Concat(plan.Warnings))
        {
            Said(said, WarningColor);
        }

        ImGui.PopTextWrapPos();
        if (ImGui.BeginChild("##update-files", new Vector2(em * 30f, MathF.Min(plan.Files.Count + 2f, 16f) * ImGui.GetFrameHeightWithSpacing()), ImGuiChildFlags.Borders))
        {
            DrawUpdateFolder(packages, plan.Files, string.Empty);
        }

        ImGui.EndChild();
        if (Buttons.Text("All"))
        {
            packages.Tick(string.Empty, take: true);
        }

        ImGui.SameLine();
        if (Buttons.Text("None"))
        {
            packages.Tick(string.Empty, take: false);
        }

        ImGui.SameLine();
        string kept = plan.Kept.Count > 0 ? $", and {plan.Kept.Count} {(plan.Kept.Count == 1 ? "file" : "files")} of yours it leaves as they are" : string.Empty;
        Said($"{packages.Ticked.Count} of {plan.Files.Count} taken{kept}");
        Said($"Unticked, yours is kept. Ticked over a change of yours, yours goes to the {_editor.Project.TrashName}.");

        ImGui.BeginDisabled(packages.UpdateProblem is not null);
        if (Buttons.Text(back ? "Go Back" : "Update"))
        {
            packages.Update();
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndDisabled();
        Placed(_packagePlaces, "update:yes");
        ImGui.SameLine();
        if (Buttons.Text("Cancel"))
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// The files of an update under <paramref name="prefix"/>: each folder in them, ticked as all its
    /// files are, a bar where some are, opening on its own; then each file, ticked or not, its name
    /// struck through where the version takes it out, what the version does and what the person did.
    /// </summary>
    private void DrawUpdateFolder(PackagesViewModel packages, IReadOnlyList<UpdateFile> files, string prefix)
    {
        IEnumerable<string> folders = files
            .Where(file => file.Path.IndexOf('/', prefix.Length) > prefix.Length)
            .Select(file => file.Path[prefix.Length..file.Path.IndexOf('/', prefix.Length)])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        foreach (string folder in folders)
        {
            string path = $"{prefix}{folder}/";
            UpdateFile[] inside = [.. files.Where(file => file.Path.StartsWith(path, StringComparison.Ordinal))];
            int ticked = inside.Count(file => packages.Ticked.Contains(file.Path));
            bool all = ticked == inside.Length;
            ImGui.BeginDisabled(inside.All(file => file.Locked));
            if (MixedCheckbox($"##folder:{path}", ref all, ticked > 0 && ticked < inside.Length))
            {
                packages.Tick(path, all);
            }

            ImGui.EndDisabled();
            Placed(_packagePlaces, $"update:folder:{path}");
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Text, FolderColor);
            bool open = Buttons.TreeNode($"{Icons.Folder}##{path}", ImGuiTreeNodeFlags.DefaultOpen);
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.TextUnformatted(folder);
            if (open)
            {
                DrawUpdateFolder(packages, inside, path);
                ImGui.TreePop();
            }
        }

        foreach (UpdateFile file in files.Where(file => file.Path.IndexOf('/', prefix.Length) < 0))
        {
            bool take = packages.Ticked.Contains(file.Path);
            ImGui.BeginDisabled(file.Locked);
            if (ImGui.Checkbox($"##file:{file.Path}", ref take))
            {
                packages.Tick(file.Path, take);
            }

            ImGui.EndDisabled();
            Placed(_packagePlaces, $"update:file:{file.Path}");
            ImGui.SameLine();
            ImGui.TextUnformatted(file.Path[prefix.Length..]);
            if (file.Kind == UpdateKind.Deleted)
            {
                Vector2 min = ImGui.GetItemRectMin();
                Vector2 max = ImGui.GetItemRectMax();
                float middle = MathF.Round((min.Y + max.Y) * 0.5f);
                ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, middle), new Vector2(max.X, middle), ImGui.GetColorU32(ImGuiCol.Text), 1f);
            }

            ImGui.SameLine();
            (string tag, Vector4 color) = file.Kind switch
            {
                UpdateKind.New => ("New", HeldColor),
                UpdateKind.Deleted => ("Deleted", ErrorColor),
                _ => ("Updated", SyncColor),
            };
            Said(file.Locked ? $"{tag}, always" : tag, color);
            if (file.Conflict)
            {
                ImGui.SameLine();
                Said(
                    file.Yours switch
                    {
                        YoursKind.Added => "· you made one too",
                        YoursKind.Deleted => "· you deleted it",
                        _ => "· you changed it too",
                    },
                    WarningColor);
            }
        }
    }

    /// <summary>New Package's question: its id, its name, its description and its store category, made in the game's packages with a README and its three folders.</summary>
    private void DrawNewPackagePopup(PackagesViewModel packages)
    {
        if (_openNewPackage)
        {
            _openNewPackage = false;
            ImGui.OpenPopup(NewPackagePopup);
        }

        if (!Dialogs.Begin(NewPackagePopup, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        _packagePlaces["new:window"] = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        float width = ImGui.GetFontSize() * 16f;
        string id = packages.NewId;
        const string IdLabel = "Id: its maker's name, then its own, joined by a dot: acme.physics";
        Said(IdLabel);
        ImGui.SetNextItemWidth(width);
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        if (ImGui.InputText("##new-id", ref id, 128))
        {
            packages.NewId = id;
        }

        string name = packages.NewName;
        Said("Name, as a person reads it");
        ImGui.SetNextItemWidth(width);
        if (ImGui.InputTextWithHint("##new-name", id, ref name, 128))
        {
            packages.NewName = name;
        }

        string description = packages.NewDescription;
        Said("Description, one line");
        ImGui.SetNextItemWidth(width);
        if (ImGui.InputText("##new-description", ref description, 1024))
        {
            packages.NewDescription = description;
        }

        Said("Category in the store");
        ImGui.SetNextItemWidth(width);
        if (ImGui.BeginCombo("##new-category", packages.NewCategory is { } category ? StoreCategories.NameOf(category) : "None"))
        {
            if (Buttons.Selectable("None", packages.NewCategory is null))
            {
                packages.NewCategory = null;
            }

            foreach (StoreCategory group in StoreCategories.PackageGroups)
            {
                ImGui.SeparatorText(group.Name);
                ImGui.PushID(group.Id);
                foreach (StoreCategory each in group.Children)
                {
                    if (Buttons.Selectable(each.Name, packages.NewCategory == each.Id))
                    {
                        packages.NewCategory = each.Id;
                    }
                }

                ImGui.PopID();
            }

            ImGui.EndCombo();
        }

        Placed(_packagePlaces, "new:category");

        if (packages.NewId.Length > 0 && packages.NewProblem is { } problem)
        {
            // Wrapped as wide as what is above it, which a window sized to what it holds is as wide as.
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + MathF.Max(width, ImGui.CalcTextSize(IdLabel).X));
            Said(problem, WarningColor);
            ImGui.PopTextWrapPos();
        }

        ImGui.BeginDisabled(packages.NewProblem is not null);
        if (Buttons.Text("Create") && packages.CreatePackage())
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndDisabled();
        ImGui.SameLine();
        if (Buttons.Text("Cancel"))
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }
}
