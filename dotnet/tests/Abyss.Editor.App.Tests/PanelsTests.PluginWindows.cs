using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The windows plugins give the editor, as the editor shows them: in the Window menu after its own,
/// the game's first and each package's under its name; one picked opens in a window of its own and
/// is drawn by its plugin — its state's rows, a heading, a row that picks its entity and a command
/// that is one step of the undo — and one that throws still opens; and the same on a Mac's menu bar.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>A level checker's state, described by hand where the generator would.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct LevelChecked
    {
        public float Gap;
        public int Steps;
    }

    /// <summary>What a test's plugin windows saw: rows clicked, and the command run.</summary>
    private sealed class WindowsSeen
    {
        public int Rows { get; set; }

        public int Fixed { get; set; }
    }

    /// <summary>
    /// An editor with three plugin windows: the game's own level checker, with a state; a package's
    /// notes, in <c>System.Text</c> called Words; and one that throws. And an entity carrying the
    /// checker's state, for its row to pick and its command to change.
    /// </summary>
    private static (EditorViewModel Editor, EditorWindowItem Check, EditorWindowItem Notes, EditorWindowItem Broken, ulong Entity) WithPluginWindows(World world, WindowsSeen seen)
    {
        ComponentType<LevelChecked> state = world.RegisterWindowState(
            [new ComponentFieldSpec("Gap", 0, FieldKind.F32, 1), new ComponentFieldSpec("Steps", 4, FieldKind.I32, 1)],
            [],
            "Tests.LevelChecked",
            new LevelChecked { Gap = 4f, Steps = 2 });
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(state.Id), 1).Entities[0];
        world.Apply(commands);

        void Draw(EditorUi ui, World _, byte[] bytes)
        {
            LevelChecked check = MemoryMarshal.Read<LevelChecked>(bytes);
            ui.Fields(ref check);
            ui.Heading("1 problem");
            if (ui.Row("Gap after Ledge (3)", EditorIcon.Warning, entity))
            {
                seen.Rows++;
            }

            ui.Command("Fix All", into =>
            {
                seen.Fixed++;
                into.WriteComponent(entity, state.Id, 0, BitConverter.GetBytes(9f));
            });
            MemoryMarshal.Write(bytes, in check);
        }

        var check = new EditorWindowItem("Level Check", null, state.Id, Draw) { StateSize = ComponentType<LevelChecked>.Size };
        var notes = new EditorWindowItem("Checks/Notes", typeof(System.Text.StringBuilder), default, (ui, _, _) => ui.Label("Nothing to note."));
        var broken = new EditorWindowItem("Broken", null, default, (_, _, _) => throw new InvalidOperationException("broken"));

        var editor = new EditorViewModel(new AtOnce(world));
        editor.PluginMenus.Use([], [("System.Text", "Words")]);
        editor.PluginWindows.Use([check, notes, broken], world.EditorWindowStateOf);
        return (editor, check, notes, broken, entity);
    }

    /// <summary>
    /// The Window menu lists the game's window first, after the editor's own, then a package's under
    /// its name; picked, it opens in a window of its own, drawn by its plugin: its row clicked is
    /// seen, and its command clicked is one step of the undo, named as its button.
    /// </summary>
    [Fact]
    public void WindowOpensAPluginsWindowWhichItDraws()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var seen = new WindowsSeen();
        (EditorViewModel editor, EditorWindowItem check, _, EditorWindowItem broken, _) = WithPluginWindows(world, seen);
        var panels = new Panels(editor) { World = world };
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Window"))));
        (Vector2 Min, Vector2 Max) own = Assert.NotNull(panels.PlaceOfMenuItem("Window/Level Check"));
        (Vector2 Min, Vector2 Max) words = Assert.NotNull(panels.PlaceOfMenuItem("Window/Words"));
        Assert.True(own.Min.Y < words.Min.Y, "the game's own first");
        Assert.True(Assert.NotNull(panels.PlaceOfMenuItem("Window/" + Panels.PackagesTitle)).Min.Y < own.Min.Y, "after the editor's own");

        Click(gui, panels, Center(own));
        Assert.True(editor.PluginWindows.IsOpen(check));
        Assert.NotNull(panels.PlaceOfPluginWindow(check.Key));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfPluginWindowItem(check.Key, "Gap after Ledge (3)"))));
        Assert.Equal(1, seen.Rows);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfPluginWindowItem(check.Key, "Fix All"))));
        Assert.Equal(1, seen.Fixed);
        editor.Show();
        Assert.Equal("Undo Fix All", editor.History.UndoName);

        // One that throws still opens, and says so in itself rather than taking the editor down.
        editor.PluginWindows.Open(broken);
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfPluginWindow(broken.Key));
        Assert.NotNull(panels.PlaceOfPluginWindow(check.Key));
    }

    /// <summary>
    /// A row picks the entity it names, and a window's state is drawn with the Inspector's rows: the
    /// row clicked inspects the entity, and the state's fields are listed as the window's.
    /// </summary>
    [Fact]
    public void APluginWindowsRowPicksItsEntity()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var seen = new WindowsSeen();
        (EditorViewModel editor, EditorWindowItem check, _, _, ulong entity) = WithPluginWindows(world, seen);
        var panels = new Panels(editor) { World = world };
        editor.PluginWindows.Open(check);
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfPluginWindowItem(check.Key, "Gap after Ledge (3)"))));
        Assert.Equal(1, seen.Rows);
        Assert.Equal(entity, editor.Inspector.Entity);
    }

    /// <summary>A Mac's Window menu has the same windows after its own, made as it opens; one picked opens.</summary>
    [Fact]
    public void AMacsWindowMenuHasThePluginsWindows()
    {
        using World world = Painting();
        (EditorViewModel editor, EditorWindowItem check, EditorWindowItem notes, _, _) = WithPluginWindows(world, new WindowsSeen());
        var panels = new Panels(editor) { World = world };

        NativeItem window = panels.NativeMenuBar().Single(menu => menu.Title == "Window");
        Assert.True(window.IsWindows);
        IReadOnlyList<NativeItem> items = window.Made!();
        int packages = items.ToList().FindIndex(item => item.Title == Panels.PackagesTitle);
        Assert.True(items[packages + 1].IsSeparator);
        Assert.Equal(["Level Check", "Broken", "Words"], items.Skip(packages + 2).Take(3).Select(item => item.Title));
        Assert.Equal("Notes", Assert.Single(Assert.Single(items[packages + 4].Items!).Items!).Title);

        items[packages + 2].Act!();
        Assert.True(editor.PluginWindows.IsOpen(check));
        Assert.False(editor.PluginWindows.IsOpen(notes));
    }
}
