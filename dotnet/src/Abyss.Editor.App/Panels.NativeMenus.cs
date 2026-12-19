using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// The editor's menus in a Mac's menu bar (<see cref="MacMenuBar"/>), where a Mac's application keeps them, rather
/// than in the bar across the top of its window, which keeps the Play controls and the account.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>What was chosen in the platform's menu bar since the editor's last frame.</summary>
    private readonly Queue<Action> _chosen = new();

    /// <summary>What a choice in the platform's menu bar asks of the editor, handed on with the frame's.</summary>
    private Request _chosenRequest;

    /// <summary>Whether the menus were put in the platform's menu bar, or tried and could not be.</summary>
    private bool _nativeTried;

    /// <summary>
    /// Whether the menus are the platform's, in its own menu bar - a Mac's - and the bar across the top of the window
    /// has the Play controls and the account alone.
    /// </summary>
    internal bool MenusNative { get; set; }

    /// <summary>Hands what an item chosen in the platform's menu bar does to the editor's next frame.</summary>
    internal void Choose(Action act) => _chosen.Enqueue(act);

    /// <summary>
    /// The editor's menus as a Mac's menu bar has them: the application's own first - About, Preferences, Services,
    /// Hide and Quit - then File, Edit, Entity, Tools, Window and Help as the editor's own menus have them, each item's
    /// shortcut the one the editor answers itself.
    /// </summary>
    internal IReadOnlyList<NativeItem> NativeMenuBar()
    {
        const string Name = "Abyss Engine";
        History history = _editor.History;
        HierarchyViewModel tree = _editor.Hierarchy;
        ProjectViewModel project = _editor.Project;
        PlayViewModel play = _editor.Play;
        ShaderVariants variants = _editor.Variants;

        // A second dialog while one is up does nothing, as in the editor's own File menu.
        static bool Free() => !Files.Busy;

        // What the clipboard's items act on, as the editor's Edit menu has it: the cells Select picked of a Tilemap, or
        // the Project panel's files, where they are what is edited, else the entities picked in the hierarchy; each says
        // why not where nothing is picked.
        TilePainting painting = _editor.TilePainting;
        bool OnTiles() => TilesEdited();
        bool OnFiles() => !OnTiles() && FilesEdited(tree, project);

        NativeItem application = new()
        {
            Title = Name,
            Items =
            [
                new() { Title = $"About {Name}", Symbol = "info.circle", Act = () => _editor.About.Open() },
                NativeItem.Separator,
                new() { Title = "Preferences…", Symbol = "slider.horizontal.3", Shortcut = "Ctrl+,", Act = OpenPreferences },
                NativeItem.Separator,
                new() { Title = "Services", IsServices = true },
                NativeItem.Separator,
                new() { Title = $"Hide {Name}", Shortcut = "Ctrl+H", Selector = "hide:" },
                new() { Title = "Hide Others", Shortcut = "Ctrl+Alt+H", Selector = "hideOtherApplications:" },
                new() { Title = "Show All", Selector = "unhideAllApplications:" },
                NativeItem.Separator,
                new() { Title = $"Quit {Name}", Symbol = "xmark.rectangle", Shortcut = "Ctrl+Q", Act = () => _chosenRequest = Request.Quit },
            ],
        };

        NativeItem file = new()
        {
            Title = "File",
            Items =
            [
                new() { Title = "New Scene…", Symbol = "plus", Shortcut = "Ctrl+N", Answered = true, Enabled = Free, Act = () => _chosenRequest = Request.NewScene },
                new() { Title = "Open Scene…", Symbol = "arrow.up.forward", Shortcut = "Ctrl+O", Answered = true, Enabled = Free, Act = () => _chosenRequest = Request.OpenScene },
                new() { Title = "Save Scene", Symbol = "square.and.arrow.down", Shortcut = "Ctrl+S", Answered = true, Enabled = Free, Act = () => _chosenRequest = Request.SaveScene },
                new() { Title = "Save Scene As…", Symbol = "square.and.arrow.down.on.square", Shortcut = "Ctrl+Shift+S", Answered = true, Enabled = Free, Act = () => _chosenRequest = Request.SaveSceneAs },
                NativeItem.Separator,
                new() { Title = "Build Settings…", Symbol = "hammer", Shortcut = "Ctrl+Shift+B", Answered = true, Enabled = Free, Act = OpenBuildSettings },
                NativeItem.Separator,
                new() { Title = "Refresh", Symbol = "arrow.clockwise", Shortcut = "Ctrl+R", Answered = true, Act = () => _chosenRequest = Request.Refresh },
            ],
        };

        NativeItem edit = new()
        {
            Title = "Edit",
            Items =
            [
                new() { Title = "Undo", Symbol = "arrow.uturn.backward", Titled = () => history.UndoName, Shortcut = "Ctrl+Z", Answered = true, Enabled = () => history.CanUndo, Act = () => history.Undo.Execute() },
                new() { Title = "Redo", Symbol = "arrow.uturn.forward", Titled = () => history.RedoName, Shortcut = "Ctrl+Shift+Z", Answered = true, Enabled = () => history.CanRedo, Act = () => history.Redo.Execute() },
                NativeItem.Separator,
                new()
                {
                    Title = "Cut", Symbol = "scissors", Shortcut = "Ctrl+X", Answered = true,
                    Enabled = () => OnTiles() ? painting.HasSelection : (OnFiles() ? project.WhyNotCut() : tree.Edits.WhyNotCut()) is null,
                    Act = () =>
                    {
                        if (OnTiles())
                        {
                            CutTiles();
                        }
                        else
                        {
                            _ = OnFiles() ? project.Cut() : tree.Edits.Cut();
                        }
                    },
                },
                new()
                {
                    Title = "Copy", Symbol = "document.on.document", Shortcut = "Ctrl+C", Answered = true,
                    Enabled = () => OnTiles() ? painting.HasSelection : (OnFiles() ? project.WhyNotCopied() : tree.Edits.WhyNotCopied()) is null,
                    Act = () =>
                    {
                        if (OnTiles())
                        {
                            CopyTiles();
                        }
                        else
                        {
                            _ = OnFiles() ? project.Copy() : tree.Edits.Copy();
                        }
                    },
                },
                new()
                {
                    Title = "Paste", Symbol = "document.on.clipboard", Shortcut = "Ctrl+V", Answered = true,
                    Enabled = () => OnTiles() ? !painting.Brush.IsEmpty : (OnFiles() ? project.WhyNotPasted() : tree.Edits.WhyNotPasted()) is null,
                    Act = () =>
                    {
                        if (OnTiles())
                        {
                            painting.PasteBrush();
                        }
                        else if (OnFiles())
                        {
                            project.Paste();
                        }
                        else
                        {
                            tree.Edits.Paste();
                        }
                    },
                },
                new()
                {
                    Title = "Paste Special",
                    Items =
                    [
                        new()
                        {
                            Title = "Paste as Child (Keep Local Transform)", Shortcut = "Ctrl+Shift+V", Answered = true,
                            Enabled = () => !OnTiles() && !OnFiles() && tree.Edits.WhyNotPasted(asChild: true) is null,
                            Act = () => tree.Edits.PasteAsChild(keepWorld: false),
                        },
                        new()
                        {
                            Title = "Paste as Child (Keep World Transform)",
                            Enabled = () => !OnTiles() && !OnFiles() && tree.Edits.WhyNotPasted(asChild: true) is null,
                            Act = () => tree.Edits.PasteAsChild(keepWorld: true),
                        },
                    ],
                },
                new()
                {
                    Title = "Rename", Symbol = "pencil", Shortcut = "Enter", Answered = true,
                    Enabled = () => !OnTiles() && (OnFiles() ? project.WhyNotRenamed() : tree.Edits.WhyNotRenamed()) is null,
                    Act = () => _ = OnFiles() ? project.BeginRename() : tree.Edits.BeginRename(),
                },
                new()
                {
                    Title = "Duplicate", Symbol = "plus.square.on.square", Shortcut = "Ctrl+D", Answered = true,
                    Enabled = () => !OnTiles() && (OnFiles() ? project.WhyNotDuplicated() : tree.Edits.WhyNotDuplicated()) is null,
                    Act = () =>
                    {
                        if (OnFiles())
                        {
                            project.Duplicate();
                        }
                        else
                        {
                            tree.Edits.Duplicate();
                        }
                    },
                },
                new()
                {
                    Title = "Delete", Symbol = "trash", Shortcut = "Cmd+Backspace", Answered = true,
                    Enabled = () => OnTiles() ? painting.HasSelection : OnFiles() ? project.Picked is not null : tree.PickedIds.Count > 0 && tree.Edits.WhyNotDeleted() is null,
                    Act = () =>
                    {
                        if (OnTiles())
                        {
                            DeleteTiles();
                        }
                        else
                        {
                            _ = OnFiles() ? project.AskDelete() : tree.Edits.Delete();
                        }
                    },
                },
                NativeItem.Separator,
                new()
                {
                    Title = "Select All", Symbol = "character.textbox", Shortcut = "Ctrl+A", Answered = true,
                    Enabled = () => OnTiles() || (OnFiles() ? project.Contents.Count > 0 : tree.Entities.Count > 0),
                    Act = () =>
                    {
                        if (OnTiles())
                        {
                            SelectAllTiles();
                        }
                        else if (OnFiles())
                        {
                            project.PickAll();
                        }
                        else
                        {
                            tree.PickAll();
                        }
                    },
                },
                NativeItem.Separator,
                new() { Title = "Play", Symbol = "play", Shortcut = "Ctrl+P", Answered = true, Ticked = () => play.IsPlaying, Act = () => play.Play.Execute() },
                new() { Title = "Pause", Symbol = "pause", Shortcut = "Ctrl+Shift+P", Answered = true, Ticked = () => play.IsPaused, Enabled = () => play.IsPlaying, Act = () => play.Pause.Execute() },
                new() { Title = "Step", Symbol = "forward.frame", Shortcut = "Ctrl+Alt+P", Answered = true, Act = () => play.Step.Execute() },
                new() { Title = "Use Compiled Shaders", Ticked = () => variants.UseCompiled, Act = () => variants.SetUseCompiled(!variants.UseCompiled) },
                new()
                {
                    Title = "Player Data",
                    Enabled = () => _editor.PlayerDataFolder is not null,
                    Items =
                    [
                        new() { Title = "Clear Preferences", Symbol = "eraser", Enabled = () => _editor.CanClearPlayerData, Act = () => _editor.Questions.AskClearPlayerData(PlayerDataClear.Preferences) },
                        new() { Title = "Clear All", Symbol = "xmark.bin", Enabled = () => _editor.CanClearPlayerData, Act = () => _editor.Questions.AskClearPlayerData(PlayerDataClear.All) },
                        NativeItem.Separator,
                        new() { Title = "Show Folder", Symbol = "folder.badge.person.crop", Act = _editor.ShowPlayerData },
                    ],
                },
                NativeItem.Separator,
                new() { Title = "Project Settings…", Symbol = "gearshape", Act = () => OpenProjectSettings() },
            ],
        };

        NativeItem entity = new() { Title = "Entity", Made = () => EntityItems(tree) };
        NativeItem tools = new() { Title = "Tools", Made = ToolsItems };

        List<NativeItem> panels = [];
        foreach ((string title, _, string symbol, string shortcut, _) in WindowMenu)
        {
            panels.Add(new() { Title = title, Symbol = symbol, Shortcut = shortcut, Answered = shortcut.Length > 0, Act = () => Show(title) });
        }

        // Made as it opens, as the windows plugins give change with the game's scripts.
        NativeItem window = new()
        {
            Title = "Window",
            IsWindows = true,
            Made = () =>
            [
                new() { Title = "Minimize", Shortcut = "Ctrl+M", Selector = "performMiniaturize:" },
                new() { Title = "Zoom", Selector = "performZoom:" },
                NativeItem.Separator,
                .. panels,
                NativeItem.Separator,
                new() { Title = AddressablesTitle, Symbol = "tag", Act = OpenAddressables },
                new() { Title = PackagesTitle, Symbol = "shippingbox", Act = OpenPackages },
                .. NativePluginWindowItems(),
                NativeItem.Separator,
                new() { Title = "Reset Layout", Symbol = "arrow.counterclockwise", Act = () => _chosenRequest = Request.ResetLayout },
            ],
        };

        // Help last, as a Mac's application has it, the system giving it its search of the menus; About is the
        // application's own. F1 is the editor's, which opens the page of what the pointer is over.
        NativeItem help = new()
        {
            Title = "Help",
            IsHelp = true,
            Items =
            [
                new() { Title = "Manual", Symbol = "book", Shortcut = "F1", Answered = true, Act = _editor.Manual.OpenManual },
                new() { Title = "Scripting API", Symbol = "chevron.left.forwardslash.chevron.right", Act = _editor.Manual.OpenScriptingApi },
                NativeItem.Separator,
                new() { Title = "Report a Bug", Symbol = "ladybug", Act = _editor.CrashReport.ReportBug },
                new() { Title = "Show Log Folder", Symbol = "doc.text.magnifyingglass", Act = _editor.CrashReport.ShowLogFolder },
                new() { Title = "Copy Agent Address", Symbol = "link", Enabled = () => _editor.Agents.Address is not null, Act = CopyAgentAddress },
            ],
        };

        return [application, file, edit, entity, tools, window, help];
    }

    /// <summary>Tools as it opens: what the game's plugins and its packages' put there, as <see cref="DrawToolsMenu"/> draws it; one grayed line where there is none.</summary>
    private List<NativeItem> ToolsItems()
    {
        List<NativeItem> items = NativePluginItems(_editor.PluginMenus.Of(EditorMenuPlace.Tools), item => _editor.RunTool(item));
        return items.Count > 0 ? items : [new() { Title = "No tools", Enabled = () => false }];
    }

    /// <summary>
    /// The Entity menu as it opens: Create Empty and Create Empty Child, then what the hierarchy makes by kind; or, in a
    /// UI document open on its own, its controls.
    /// </summary>
    private List<NativeItem> EntityItems(HierarchyViewModel tree)
    {
        List<NativeItem> items =
        [
            new() { Title = "Create Empty", Shortcut = "Ctrl+Shift+N", Answered = true, Act = () => tree.Edits.Create(NewEntity.Empty, null) },
            new() { Title = "Create Empty Child", Shortcut = "Alt+Shift+N", Answered = true, Act = () => tree.Edits.CreateChild(NewEntity.Empty) },
            NativeItem.Separator,
        ];

        if (_editor.Stage is { IsUi: true })
        {
            foreach (NewEntity control in UiControls.All)
            {
                items.Add(new()
                {
                    Title = control.Name,
                    Act = () => tree.Edits.Create(control, null),
                });
            }

            return items;
        }

        (string Kind, IReadOnlyList<NewEntity> Made)[] kinds =
        [
            ("3D Object", NewEntity.Objects), ("2D Object", NewEntity.Sprites), ("Light", NewEntity.Lights), ("Audio", NewEntity.Audio),
            ("Effects", NewEntity.Effects), ("UI", NewEntity.Interfaces), ("Camera", NewEntity.Cameras),
        ];

        foreach ((string kind, IReadOnlyList<NewEntity> made) in kinds)
        {
            items.Add(new() { Title = kind, Items = [.. made.Select(what => new NativeItem { Title = what.Name, Act = () => tree.Edits.Create(what, null) })] });
        }

        // The kinds plugins make, after a line, as the Entity menu has them.
        List<NativeItem> plugins = NativePluginItems(
            _editor.PluginMenus.Of(EditorMenuPlace.Entity),
            item => tree.Edits.Create(NewEntity.Filled(item.Name, item.Run), null));
        if (plugins.Count > 0)
        {
            items.Add(NativeItem.Separator);
            items.AddRange(plugins);
        }

        return items;
    }

    // At the editor's first frame on a Mac, its menus put in the menu bar, AppKit's application being up by then; what
    // was chosen there since the last frame run, as a click on the editor's own menu is.
    private Request NativeMenus()
    {
        if (!_nativeTried && OperatingSystem.IsMacOS() && MacMenuBar.OnMainThread)
        {
            _nativeTried = true;
            try
            {
                // An editor run from its app has the app's icon from the start; a lone program is given one.
                MacMenuBar.Install(
                    NativeMenuBar(),
                    Choose,
                    EditorBundle.RunsFromApp(Environment.ProcessPath) ? null : Path.Combine(Host.EditorAssets, "icons", "logo", "abyss_256.png"));
                MenusNative = true;
            }
            catch (Exception failed) when (failed is DllNotFoundException or EntryPointNotFoundException)
            {
                Abyss.Core.Log.Write(Abyss.Core.LogSeverity.Warning, "editor", $"the menus stay in the window: the menu bar could not be made ({failed.Message})");
            }
        }

        while (_chosen.TryDequeue(out Action? chosen))
        {
            chosen();
        }

        Request request = _chosenRequest;
        _chosenRequest = Request.None;
        return request;
    }
}
