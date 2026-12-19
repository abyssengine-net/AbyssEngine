using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The editor's menus in a Mac's menu bar: the shortcuts as AppKit's items have them, what the menus hold, and what
/// is chosen there done in the editor's next frame, as a click on its own menus is; the bar across the window's top
/// then has the Play controls and the account alone.
/// </summary>
public sealed partial class PanelsTests
{
    [Theory]
    [InlineData("Ctrl+N", "n", 1UL << 20)]
    [InlineData("Ctrl+Shift+S", "s", (1UL << 20) | (1UL << 17))]
    [InlineData("Ctrl+Alt+P", "p", (1UL << 20) | (1UL << 19))]
    [InlineData("Alt+Shift+N", "n", (1UL << 19) | (1UL << 17))]
    [InlineData("Cmd+Backspace", "\b", 1UL << 20)]
    [InlineData("Enter", "\r", 0UL)]
    [InlineData("Ctrl+,", ",", 1UL << 20)]
    [InlineData("", "", 0UL)]
    [InlineData(null, "", 0UL)]
    public void AShortcut_IsAMacMenuItems(string? written, string key, ulong modifiers) =>
        Assert.Equal(new NativeShortcut(key, (NativeKeys)modifiers), NativeShortcut.Parse(written));

    [Theory]
    [InlineData("Ctrl+Alt+P", "Cmd+Option+P")]
    [InlineData("Ctrl+Shift+S", "Cmd+Shift+S")]
    [InlineData("Cmd+Backspace", "Cmd+Backspace")]
    [InlineData("F2", "F2")]
    public void AShortcut_IsSaidAsAMacSaysIt(string written, string said) => Assert.Equal(said, Menus.OnMac(written));

    /// <summary>
    /// With the menus in the menu bar, the window's bar draws none of them, and keeps the account; what is chosen in
    /// the menu bar is the next frame's request, once.
    /// </summary>
    [Fact]
    public void WithTheMenusInTheMenuBar_TheWindowsBarKeepsTheAccount_AndAChoiceIsTheNextFramesRequest()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfMenuItem("File"));

        panels.MenusNative = true;
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfMenuItem("File"));
        Assert.Null(panels.PlaceOfMenuItem("Edit"));
        Assert.Null(panels.PlaceOfMenuItem("Window"));
        Assert.NotNull(panels.PlaceOfMenuItem("Account"));

        IReadOnlyList<NativeItem> bar = panels.NativeMenuBar();
        Assert.Equal(["Abyss Engine", "File", "Edit", "Entity", "Tools", "Window", "Help"], bar.Select(menu => menu.Title));

        panels.Choose(Native(bar, "File", "Save Scene").Act!);
        Assert.Equal(Panels.Request.SaveScene, Drawn(gui, panels));
        Assert.Equal(Panels.Request.None, Drawn(gui, panels));

        panels.Choose(Native(bar, "Abyss Engine", "Quit Abyss Engine").Act!);
        Assert.Equal(Panels.Request.Quit, Drawn(gui, panels));
        panels.Choose(Native(bar, "Window", "Reset Layout").Act!);
        Assert.Equal(Panels.Request.ResetLayout, Drawn(gui, panels));
    }

    /// <summary>
    /// The Edit menu's items as their menu opens: Undo names what it takes back and can be chosen only with something
    /// to take back; Copy, with an entity picked, copies it in the next frame.
    /// </summary>
    [Fact]
    public void TheMenuBarsEditItems_AreReadAsTheMenuOpens_AndDoneInTheNextFrame()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        var panels = new Panels(editor) { MenusNative = true };
        Settle(gui, panels);
        IReadOnlyList<NativeItem> bar = panels.NativeMenuBar();

        NativeItem undo = Native(bar, "Edit", "Undo");
        Assert.Equal((editor.History.UndoName, false, "Ctrl+Z", true), (undo.Titled!(), undo.Enabled!(), undo.Shortcut, undo.Answered));

        NativeItem copy = Native(bar, "Edit", "Copy");
        Assert.False(copy.Enabled!());
        editor.Hierarchy.Selected = editor.Hierarchy.Entities.Single(row => row.Id == 2);
        Assert.True(copy.Enabled!());
        panels.Choose(copy.Act!);
        Assert.Equal((null, null), Held(editor));
        Drawn(gui, panels);
        Assert.Equal((2UL, false), Held(editor));

        // Play ticked while the game plays; Pause only then.
        NativeItem pause = Native(bar, "Edit", "Pause");
        Assert.Equal((false, false), (Native(bar, "Edit", "Play").Ticked!(), pause.Enabled!()));
    }

    /// <summary>
    /// The Entity menu is made as it opens, what the hierarchy makes in a submenu by kind; the Window menu has a panel
    /// each with its shortcut. No two items of the bar have one shortcut.
    /// </summary>
    [Fact]
    public void TheMenuBarsEntityAndWindowMenus_HoldWhatTheEditorsOwnDo()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        var panels = new Panels(editor) { MenusNative = true };
        var made = new List<CreateChange>();
        editor.Hierarchy.Edits.Changed += change => made.Add(Assert.IsType<CreateChange>(change));
        Settle(gui, panels);
        IReadOnlyList<NativeItem> bar = panels.NativeMenuBar();

        NativeItem entity = bar.Single(menu => menu.Title == "Entity");
        Assert.NotNull(entity.Made);
        IReadOnlyList<NativeItem> kinds = entity.Made();
        Assert.Equal(["Create Empty", "Create Empty Child", string.Empty, "3D Object", "2D Object", "Light", "Audio", "Effects", "Spline", "UI", "Camera"], kinds.Select(item => item.Title));
        NewEntity cube = NewEntity.Objects.First(what => what.Name == "Cube");
        panels.Choose(kinds.Single(item => item.Title == "3D Object").Items!.Single(item => item.Title == "Cube").Act!);
        Drawn(gui, panels);
        Assert.Equal(cube, Assert.Single(made).What);

        NativeItem inspector = Native(bar, "Window", "Inspector");
        Assert.Equal(("Ctrl+3", true), (inspector.Shortcut, inspector.Answered));
        Assert.True(bar.Single(menu => menu.Title == "Window").IsWindows);

        string[] shortcuts = [.. Everything(bar).Select(item => item.Shortcut).OfType<string>().Where(shortcut => shortcut.Length > 0)];
        Assert.Equal(shortcuts.Length, shortcuts.Distinct().Count());
    }

    /// <summary>
    /// The menu bar's items have the symbols the system gives the same actions in every application, and every panel
    /// of the Window menu one of its own; no two items have one symbol, and each is a symbol the system has.
    /// </summary>
    [Fact]
    public void TheMenuBarsSymbols_AreTheSystemsForItsActions_EachItemsOwn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var panels = new Panels(Editor()) { MenusNative = true };
        Settle(gui, panels);
        IReadOnlyList<NativeItem> bar = panels.NativeMenuBar();

        Assert.Equal(
            new string?[] { "square.and.arrow.down", "arrow.uturn.backward", "document.on.document", "trash", "info.circle" },
            new[] { Native(bar, "File", "Save Scene"), Native(bar, "Edit", "Undo"), Native(bar, "Edit", "Copy"), Native(bar, "Edit", "Delete"), Native(bar, "Abyss Engine", "About Abyss Engine") }
                .Select(item => item.Symbol));
        Assert.All(Panels.PanelTitles, panel => Assert.NotNull(Native(bar, "Window", panel).Symbol));
        Assert.Null(Native(bar, "Window", "Minimize").Symbol);

        string[] symbols = [.. Everything(bar).Select(item => item.Symbol).OfType<string>()];
        Assert.Equal(symbols.Length, symbols.Distinct().Count());
        if (OperatingSystem.IsMacOS())
        {
            Assert.Equal(0, MacMenuBar.Symbol("no.such.symbol"));
            foreach (string symbol in symbols)
            {
                Assert.True(MacMenuBar.Symbol(symbol) != 0, $"macOS has no symbol {symbol}");
            }
        }
    }

    // An item of a menu of the bar, by the menu's title and its own.
    private static NativeItem Native(IReadOnlyList<NativeItem> bar, string menu, string title)
    {
        NativeItem top = bar.Single(each => each.Title == menu);
        return Everything(top.Items ?? top.Made!()).Single(each => each.Title == title);
    }

    // Every item of the menus, those of their submenus too.
    private static IEnumerable<NativeItem> Everything(IReadOnlyList<NativeItem> items) =>
        items.SelectMany(item => (item.Items ?? item.Made?.Invoke()) is { } under ? Everything(under) : [item]);

    // The request a frame of the whole editor made.
    private static Panels.Request Drawn(GuiRuntime gui, Panels panels)
    {
        gui.BeginFrame(1f / 60f, Width, Height, default);
        Panels.Request request = panels.Draw(false);
        gui.EndFrame();
        return request;
    }
}
