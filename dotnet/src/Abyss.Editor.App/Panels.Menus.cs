using System.Numerics;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The menu bar: File, Edit, Entity, Window and Help, the account's menu, and the
/// items that make an entity, as the hierarchy's Create menu shares them.
/// </summary>
internal sealed partial class Panels
{
    private Request Menu()
    {
        // Before the bar, because a keystroke is not a menu click and must work whether or not
        // anybody has opened a menu.
        Request request = Chord();
        PanelChord();
        HistoryChord();
        PlayChord();
        HelpChord();
        ScreenshotChord();
        VideoChord();
        CreateChord();
        ToolChord();

        // What was chosen in a Mac's menu bar since the last frame, where the menus are.
        if (NativeMenus() is not Request.None and var chosen)
        {
            request = chosen;
        }

        if (!ImGui.BeginMainMenuBar())
        {
            return request;
        }

        _menuItems.Clear();
        if (!MenusNative)
        {
            request = OwnMenus(request);
        }

        PlayControls();
        ProfileMenu(_editor.Play.IsPlaying);

        ImGui.EndMainMenuBar();
        return request;
    }

    /// <summary>
    /// The editor's own menus, File, Edit, Entity, Window and Help, at the left of the bar across the top: the
    /// request made in them, else <paramref name="request"/>.
    /// </summary>
    private Request OwnMenus(Request request)
    {
        // File first and quit at the bottom of it, because that is where somebody will look
        // for both.
        bool filing = Buttons.BeginMenu("File");
        Placed(_menuItems, "File");

        if (filing)
        {
            // A second dialog while one is up does nothing, so the item says so rather than
            // looking broken.
            ImGui.BeginDisabled(Files.Busy);

            if (Menus.Item("New Scene...", Icons.FilePlus, "Ctrl+N"))
            {
                request = Request.NewScene;
            }

            Placed(_menuItems, "File/New Scene...");

            if (Menus.Item("Open Scene...", Icons.FolderOpen, "Ctrl+O"))
            {
                request = Request.OpenScene;
            }

            if (Menus.Item("Save Scene", Icons.FloppyDisk, "Ctrl+S"))
            {
                request = Request.SaveScene;
            }

            if (Menus.Item("Save Scene As...", Icons.FloppyDiskBack, "Ctrl+Shift+S"))
            {
                request = Request.SaveSceneAs;
            }

            // The game built, its packs and its executable; its packs alone are built from Window > Addressables.
            ImGui.Separator();
            if (Menus.Item("Build Settings...", Icons.Hammer, "Ctrl+Shift+B"))
            {
                OpenBuildSettings();
            }

            ImGui.EndDisabled();
            ImGui.Separator();

            if (Menus.Item("Refresh", Icons.ArrowsClockwise, "Ctrl+R"))
            {
                request = Request.Refresh;
            }

            ImGui.Separator();

            if (Menus.Item("Quit", Icons.SignOut, "Alt+F4"))
            {
                request = Request.Quit;
            }

            ImGui.EndMenu();
        }

        bool editing = Buttons.BeginMenu("Edit");
        Placed(_menuItems, "Edit");

        if (editing)
        {
            History history = _editor.History;

            if (Menus.Item(history.UndoName, Icons.ArrowCounterClockwise, "Ctrl+Z", enabled: history.CanUndo))
            {
                history.Undo.Execute();
            }

            if (Menus.Item(history.RedoName, Icons.ArrowClockwise, "Ctrl+Y", enabled: history.CanRedo))
            {
                history.Redo.Execute();
            }

            // What is picked, cut, copied, pasted, renamed, duplicated or deleted, whichever it
            // is - an entity in the hierarchy, a file in the Project panel, or the cells of a
            // Tilemap the Scene panel's Select picked - with the keys that panel answers.
            ImGui.Separator();
            HierarchyViewModel tree = _editor.Hierarchy;
            ProjectViewModel project = _editor.Project;
            TilePainting painting = _editor.TilePainting;
            bool mac = OperatingSystem.IsMacOS();
            bool tiles = TilesEdited();
            bool entities = !tiles && tree.PickedIds.Count > 0;
            bool files = !tiles && FilesEdited(tree, project);
            string? why = files ? null : entities ? tree.Edits.WhyNotDeleted() : null;

            string? whyNotCut = files ? project.WhyNotCut() : entities ? tree.Edits.WhyNotCut() : null;
            if (Menus.Item("Cut", Icons.Scissors, mac ? "Cmd+X" : "Ctrl+X", enabled: tiles ? painting.HasSelection : (files || entities) && whyNotCut is null))
            {
                if (tiles)
                {
                    CutTiles();
                }
                else
                {
                    _ = files ? project.Cut() : tree.Edits.Cut();
                }
            }

            Placed(_menuItems, "Edit/Cut");
            Tooltips.ForItem(whyNotCut);

            string? whyNotCopied = files ? project.WhyNotCopied() : entities ? tree.Edits.WhyNotCopied() : null;
            if (Menus.Item("Copy", Icons.Copy, mac ? "Cmd+C" : "Ctrl+C", enabled: tiles ? painting.HasSelection : (files || entities) && whyNotCopied is null))
            {
                if (tiles)
                {
                    CopyTiles();
                }
                else
                {
                    _ = files ? project.Copy() : tree.Edits.Copy();
                }
            }

            Placed(_menuItems, "Edit/Copy");
            Tooltips.ForItem(whyNotCopied);

            if (tiles)
            {
                // The brush, laid with Paint; Paste Special's two are an entity's.
                if (Menus.Item("Paste", Icons.Clipboard, mac ? "Cmd+V" : "Ctrl+V", enabled: !painting.Brush.IsEmpty))
                {
                    painting.PasteBrush();
                }

                Placed(_menuItems, "Edit/Paste");
                Buttons.BeginMenu("Paste Special", false);
                Placed(_menuItems, "Edit/Paste Special");
                Tooltips.ForItem("Paste Special pastes an entity under the one picked");
            }
            else if (files)
            {
                // Into the open folder; Paste Special's two are an entity's.
                string? whyNotPasted = project.WhyNotPasted();
                if (Menus.Item("Paste", Icons.Clipboard, mac ? "Cmd+V" : "Ctrl+V", enabled: whyNotPasted is null))
                {
                    project.Paste();
                }

                Placed(_menuItems, "Edit/Paste");
                Tooltips.ForItem(project.Held is null ? null : whyNotPasted);
                Buttons.BeginMenu("Paste Special", false);
                Placed(_menuItems, "Edit/Paste Special");
                Tooltips.ForItem("Paste Special pastes an entity under the one picked");
            }
            else
            {
                PasteItems(tree, "Edit/");
            }

            string? whyNotRenamed = files ? project.WhyNotRenamed() : entities ? tree.Edits.WhyNotRenamed() : null;
            if (Menus.Item("Rename", Icons.PencilSimple, mac ? "Enter" : "F2", enabled: (files || entities) && whyNotRenamed is null))
            {
                _ = files ? project.BeginRename() : tree.Edits.BeginRename();
            }

            Placed(_menuItems, "Edit/Rename");
            Tooltips.ForItem(whyNotRenamed);

            string? whyNotDuplicated = files ? project.WhyNotDuplicated() : entities ? tree.Edits.WhyNotDuplicated() : null;
            if (Menus.Item("Duplicate", Icons.CopySimple, mac ? "Cmd+D" : "Ctrl+D", enabled: (files || entities) && whyNotDuplicated is null))
            {
                if (files)
                {
                    project.Duplicate();
                }
                else
                {
                    tree.Edits.Duplicate();
                }
            }

            Placed(_menuItems, "Edit/Duplicate");
            Tooltips.ForItem(whyNotDuplicated);

            if (Menus.Item("Delete", Icons.Trash, mac ? "Cmd+Backspace" : "Delete", enabled: tiles ? painting.HasSelection : files ? project.Picked is not null : entities && why is null))
            {
                if (tiles)
                {
                    DeleteTiles();
                }
                else
                {
                    _ = files ? project.AskDelete() : tree.Edits.Delete();
                }
            }

            Placed(_menuItems, "Edit/Delete");
            Tooltips.ForItem(why);

            // Every row the hierarchy shows, as its own menu's Select All picks them; everything the
            // Project panel shows, when what is edited is its; or every cell of the Tilemap holding a
            // tile, when its cells are.
            ImGui.Separator();
            if (Menus.Item("Select All", Icons.SelectionAll, mac ? "Cmd+A" : "Ctrl+A", enabled: tiles || (files ? project.Contents.Count > 0 : tree.Entities.Count > 0)))
            {
                if (tiles)
                {
                    SelectAllTiles();
                }
                else if (files)
                {
                    project.PickAll();
                }
                else
                {
                    tree.PickAll();
                }
            }

            Placed(_menuItems, "Edit/Select All");

            // Play, Pause and Step, with their chords.
            ImGui.Separator();
            PlayViewModel play = _editor.Play;

            if (Menus.Item("Play", Icons.Play, "Ctrl+P", selected: play.IsPlaying))
            {
                play.Play.Execute();
            }

            if (Menus.Item("Pause", Icons.Pause, "Ctrl+Shift+P", selected: play.IsPaused, enabled: play.IsPlaying))
            {
                play.Pause.Execute();
            }

            if (Menus.Item("Step", Icons.SkipForward, "Ctrl+Alt+P"))
            {
                play.Step.Execute();
            }

            // The game's shaders drawn as a built game draws them: from their compiled variants only.
            ShaderVariants variants = _editor.Variants;
            if (Menus.Item("Use Compiled Shaders", null, selected: variants.UseCompiled))
            {
                variants.SetUseCompiled(!variants.UseCompiled);
            }

            Placed(_menuItems, "Edit/Use Compiled Shaders");

            // What the game keeps of the player's as it plays here, cleared as a fresh install has none, and shown; not
            // cleared while it plays, which would write what it holds back as it stops.
            bool playerData = Buttons.BeginMenu("Player Data", _editor.PlayerDataFolder is not null);
            Placed(_menuItems, "Edit/Player Data");
            if (playerData)
            {
                bool clearable = _editor.CanClearPlayerData;
                if (Menus.Item("Clear Preferences", Icons.Eraser, enabled: clearable))
                {
                    _editor.Questions.AskClearPlayerData(PlayerDataClear.Preferences);
                }

                Placed(_menuItems, "Edit/Player Data/Clear Preferences");
                if (Menus.Item("Clear All", Icons.Trash, enabled: clearable))
                {
                    _editor.Questions.AskClearPlayerData(PlayerDataClear.All);
                }

                Placed(_menuItems, "Edit/Player Data/Clear All");
                ImGui.Separator();
                if (Menus.Item("Show Folder", Icons.FolderOpen))
                {
                    _editor.ShowPlayerData();
                }

                Placed(_menuItems, "Edit/Player Data/Show Folder");
                ImGui.EndMenu();
            }

            // The game's settings, last, where the Edit menu keeps them, after the editor's own.
            ImGui.Separator();
            if (Menus.Item("Preferences...", Icons.SlidersHorizontal))
            {
                OpenPreferences();
            }

            Placed(_menuItems, "Edit/Preferences...");
            if (Menus.Item("Project Settings...", Icons.GearSix))
            {
                OpenProjectSettings();
            }

            Placed(_menuItems, "Edit/Project Settings...");
            ImGui.EndMenu();
        }

        // The Entity menu, after Edit: what it makes goes at the top, as the main menu has nothing
        // to put it under, and Create Empty Child under what is picked.
        bool making = Buttons.BeginMenu("Entity");
        Placed(_menuItems, "Entity");
        if (making)
        {
            HierarchyViewModel tree = _editor.Hierarchy;

            if (Menus.Item("Create Empty", Icons.Cube, "Ctrl+Shift+N"))
            {
                tree.Edits.Create(NewEntity.Empty, null);
            }

            if (Menus.Item("Create Empty Child", Icons.Cube, "Alt+Shift+N"))
            {
                tree.Edits.CreateChild(NewEntity.Empty);
            }

            ImGui.Separator();
            MadeItems(what => tree.Edits.Create(what, null));
            ImGui.Separator();
            ViewItems(_menuItems, "Entity/", action => action());
            ImGui.EndMenu();
        }

        DrawToolsMenu();

        // Every panel can be closed with the button on its tab, and this is where one comes back
        // from; the arrangement as a whole is reset from here too.
        bool windows = Buttons.BeginMenu("Window");
        Placed(_menuItems, "Window");
        if (windows)
        {
            foreach ((string title, string icon, _, string shortcut, _) in WindowMenu)
            {
                if (Menus.Item(title, icon, shortcut))
                {
                    Show(title);
                }
            }

            ImGui.Separator();

            if (Menus.Item(AddressablesTitle, Icons.Tag))
            {
                OpenAddressables();
            }

            Placed(_menuItems, "Window/" + AddressablesTitle);
            if (Menus.Item(PackagesTitle, Icons.Package))
            {
                OpenPackages();
            }

            Placed(_menuItems, "Window/" + PackagesTitle);
            PluginWindowItems();
            ImGui.Separator();

            // No icon, and its name still lines up with the panels': see Menus.
            if (Buttons.MenuItem("Reset Layout"))
            {
                request = Request.ResetLayout;
            }

            ImGui.EndMenu();
        }

        bool helping = Buttons.BeginMenu("Help");
        Placed(_menuItems, "Help");
        if (helping)
        {
            // The manual at this editor's version, as F1 opens the page of what the pointer is over.
            if (Menus.Item("Manual", Icons.BookOpenText, "F1"))
            {
                _editor.Manual.OpenManual();
            }

            Placed(_menuItems, "Help/Manual");
            if (Menus.Item("Scripting API", Icons.Code))
            {
                _editor.Manual.OpenScriptingApi();
            }

            Placed(_menuItems, "Help/Scripting API");
            ImGui.Separator();
            if (Menus.Item("Report a Bug", Icons.Bug))
            {
                _editor.CrashReport.ReportBug();
            }

            Placed(_menuItems, "Help/Report a Bug");
            if (Menus.Item("Show Log Folder", Icons.FolderOpen))
            {
                _editor.CrashReport.ShowLogFolder();
            }

            Placed(_menuItems, "Help/Show Log Folder");
            if (Menus.Item("Copy Agent Address", Icons.Robot, enabled: _editor.Agents.Address is not null))
            {
                CopyAgentAddress();
            }

            Placed(_menuItems, "Help/Copy Agent Address");
            ImGui.Separator();
            if (Menus.Item("About", Icons.Info))
            {
                _editor.About.Open();
            }

            Placed(_menuItems, "Help/About");
            ImGui.EndMenu();
        }

        return request;
    }

    /// <summary>Whether the account menu was open last frame, so its opening is seen.</summary>
    private bool _accountOpen;

    /// <summary>What the account's place on the line along the bottom says: the account's name signed in, else Sign In.</summary>
    private string AccountLabel() => _editor.Account.State switch
    {
        AccountState.SignedIn => $"{Icons.UserCircle} {_editor.Account.UserName ?? "Signed In"}",
        AccountState.SigningIn => $"{Icons.UserCircle} Signing In…",
        _ => $"{Icons.SignIn} Sign In",
    };

    /// <summary>
    /// Help > Copy Agent Address: where AI agents reach this editor, for an agent that reads neither of the
    /// game's files that name it (<see cref="AgentAddress.AgentsFile"/>, <see cref="AgentAddress.CodeFile"/>).
    /// </summary>
    private void CopyAgentAddress()
    {
        if (_editor.Agents.Address is { } address)
        {
            ImGui.SetClipboardText(address.Url);
        }
    }

    /// <summary>
    /// The editor signed in to the website, at the right end of the line along the bottom, at <paramref name="left"/>:
    /// Sign In while it is not, which opens the website's page in the browser; the account's name while it is, which
    /// opens a menu of its pages and Sign Out above it. See <see cref="AccountViewModel"/>.
    /// </summary>
    /// <remarks>
    /// The computer's sign-in is read again as the menu opens, since the Hub or another editor may have signed in or
    /// out meanwhile, and again before Sign In, which then finds the sign-in rather than making another.
    /// </remarks>
    private void AccountMenu(string label, float left)
    {
        AccountViewModel account = _editor.Account;
        ImGui.SameLine();
        ImGui.SetCursorPosX(left);
        ImGui.BeginDisabled(account.State is AccountState.Unknown);
        bool clicked = Buttons.Selectable(label + "##account", _accountOpen, ImGuiSelectableFlags.None, ImGui.CalcTextSize(label));
        ImGui.EndDisabled();
        Placed(_menuItems, "Account");

        if (account.State is AccountState.SignedOut or AccountState.Unknown)
        {
            _accountOpen = false;
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled))
            {
                Tooltips.Show(account.Problem ?? $"Sign in to {account.Site.Address.Host} in your browser, for the Hub and every editor on this computer");
            }

            if (clicked && account.State is AccountState.SignedOut)
            {
                account.SignIn.Execute();
            }

            return;
        }

        if (clicked)
        {
            ImGui.OpenPopup("##account-menu");
        }

        // Opened upward from the line, its right edge at the name's.
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetItemRectMax().X, ImGui.GetWindowPos().Y), ImGuiCond.Always, new Vector2(1f, 1f));
        bool open = ImGui.BeginPopup("##account-menu");
        if (open && !_accountOpen)
        {
            account.Recheck();
        }

        _accountOpen = open;
        if (!open)
        {
            return;
        }

        if (account.State is AccountState.SigningIn)
        {
            Said("Say yes on the website, in your browser.");
            ImGui.Separator();
            if (Menus.Item("Cancel Signing In", Icons.X))
            {
                account.CancelSignIn.Execute();
            }
        }
        else if (account.State is AccountState.SignedIn)
        {
            Said(account.UserName is { } name
                ? $"Signed in as {name}"
                : "Signed in, not checked yet");
            ImGui.Separator();
            if (Menus.Item("My Assets", Icons.Storefront))
            {
                account.OpenPage("/account/assets");
            }

            if (Menus.Item("Access Tokens", Icons.Key))
            {
                account.OpenPage("/account/tokens");
            }

            ImGui.Separator();
            if (Menus.Item("Sign Out", Icons.SignOut))
            {
                account.SignOut.Execute();
            }

            Placed(_menuItems, "Account/Sign Out");
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// The 3D Object, 2D Object, Light, Audio and Camera menus, an item for each object, each light,
    /// each source of sound and each camera the hierarchy makes.
    /// </summary>
    /// <param name="make">What choosing one does.</param>
    /// <param name="enabled">Whether they can be chosen.</param>
    private void MadeItems(Action<NewEntity> make, bool enabled = true)
    {
        // In a UI document open on its own, what is made is a control of it, and nothing of a scene's.
        if (_editor.Stage is { IsUi: true })
        {
            Said("UI");
            foreach (NewEntity control in UiControls.All)
            {
                if (Menus.Item(control.Name, IconOf(control), enabled: enabled))
                {
                    make(control);
                }

                Placed(_hierarchyItems, control.Name);
            }

            return;
        }

        MadeItems("3D Object", NewEntity.Objects, make, enabled);
        MadeItems("2D Object", NewEntity.Sprites, make, enabled);
        MadeItems("Light", NewEntity.Lights, make, enabled);
        MadeItems("Audio", NewEntity.Audio, make, enabled);
        MadeItems("Effects", NewEntity.Effects, make, enabled);
        MadeItems("UI", NewEntity.Interfaces, make, enabled);
        MadeItems("Camera", NewEntity.Cameras, make, enabled);
        PluginMadeItems(make, enabled);
    }

    /// <summary>One menu of what the hierarchy makes, named <paramref name="menu"/>.</summary>
    private void MadeItems(string menu, IReadOnlyList<NewEntity> items, Action<NewEntity> make, bool enabled)
    {
        bool open = Buttons.BeginMenu(menu, enabled);
        Placed(_hierarchyItems, menu);

        if (!open)
        {
            return;
        }

        foreach (NewEntity item in items)
        {
            if (Menus.Item(item.Name, IconOf(item)))
            {
                make(item);
            }

            Placed(_hierarchyItems, item.Name);
        }

        ImGui.EndMenu();
    }

    /// <summary>
    /// The icon a menu shows before what it makes: the hierarchy's cube for an empty entity and a
    /// cube; Phosphor's sphere, pill, cylinder, grid and square for the other 3D objects; its sun,
    /// lightbulb and flashlight for the lights; its speaker for an Audio
    /// Source and its video camera for a camera, the icons the Scene panel marks them with; its film
    /// slate for a camera shot; for a 2D object its image-square, or its shape's; and for a UI
    /// Document its layout, as a UI document's file has, and for a UI Panel its monitor.
    /// </summary>
    internal static string IconOf(NewEntity what) =>
        what.Look is { } look ? look switch
        {
            "panel" => Icons.Rectangle,
            "text" => Icons.TextT,
            "image" => Icons.ImageSquare,
            "button" => Icons.CursorClick,
            "toggle" => Icons.ToggleRight,
            "slider" => Icons.SlidersHorizontal,
            "dropdown" => Icons.CaretDown,
            "scroll-view" => Icons.Scroll,
            "text-field" => Icons.Textbox,
            "number-field" => Icons.Numpad,
            _ => Icons.Square,
        }
        : what.Component == SpriteEditor.Component ? what.Name switch
        {
            "Square" => Icons.Square,
            "Circle" => Icons.Circle,
            "Capsule" => Icons.Pill,
            "Triangle" => Icons.Triangle,
            "Hexagon" => Icons.Hexagon,
            _ => Icons.ImageSquare,
        }
        : what == NewEntity.Camera || what == NewEntity.Camera2D ? Icons.VideoCamera
        : what == NewEntity.CameraBounds2D ? Icons.BoundingBox
        : what.Directed ? Icons.FilmSlate
        : what == NewEntity.AudioSource ? Icons.SpeakerHigh
        : what == NewEntity.ParticleEmitter || what == NewEntity.ParticleEmitter2D ? Icons.Sparkle
        : what == NewEntity.ParticlePlane ? Icons.Rectangle
        : what == NewEntity.Trail || what == NewEntity.Trail2D ? Icons.ShootingStar
        : what == NewEntity.Line || what == NewEntity.Line2D ? Icons.LineSegments
        : what == NewEntity.Tilemap ? Icons.GridNine
        : what == NewEntity.ParticleForceField ? Icons.Hurricane
        : what == NewEntity.FogVolume ? Icons.CloudFog
        : what == NewEntity.UiDocument ? Icons.Layout
        : what == NewEntity.UiPanel ? Icons.Monitor
        : what == NewEntity.DirectionalLight ? Icons.Sun
        : what == NewEntity.PointLight || what == NewEntity.PointLight2D ? Icons.Lightbulb
        : what == NewEntity.SpotLight || what == NewEntity.SpotLight2D ? Icons.Flashlight
        : what == NewEntity.GlobalLight2D ? Icons.Globe
        : what == NewEntity.Sphere ? Icons.Sphere
        : what == NewEntity.Capsule ? Icons.Pill
        : what == NewEntity.Cylinder ? Icons.Cylinder
        : what == NewEntity.Plane ? Icons.GridFour
        : what == NewEntity.Quad ? Icons.Square
        : Icons.Cube;
}
