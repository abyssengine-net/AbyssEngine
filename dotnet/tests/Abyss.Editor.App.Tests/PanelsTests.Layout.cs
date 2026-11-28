using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The panels' layout: a panel closed and opened again, its tab and its close button, the
/// splitters, buttons with their icons in their middle, Ctrl+Z and Ctrl+Y, and the arrangement kept
/// and reset.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A closed panel is not drawn, and comes back in the dock it left.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Asked for</b>: panels could be torn off and docked again but not closed, and so not
    /// opened again either. Every panel has a close button now, and the Window menu brings one back.
    /// </para>
    /// <para>
    /// <b>Where it comes back is the library's</b>, and it is the right place: Dear ImGui keeps a
    /// dock node alive while a closed window still names it, so the hierarchy's space is given to
    /// the scene while it is closed and taken back when it opens. Measured by where the scene
    /// starts, which is where the hierarchy ends.
    /// </para>
    /// </remarks>
    [Fact]
    public void AClosedPanelComesBackWhereItWas()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);
        float docked = SceneX(panels);

        panels.Close(Panels.Hierarchy);
        Settle(gui, panels);

        Assert.False(panels.IsOpen(Panels.Hierarchy));
        Assert.True(SceneX(panels) < docked - 100f, $"the scene starts at {SceneX(panels)}, and did at {docked}");

        panels.Show(Panels.Hierarchy);
        Settle(gui, panels);

        Assert.True(panels.IsOpen(Panels.Hierarchy));
        Assert.InRange(SceneX(panels), docked - 2f, docked + 2f);
    }

    /// <summary>With the Scene panel closed there is nowhere to draw the game, and the editor is told.</summary>
    /// <remarks>
    /// Which is what switches the game's camera off rather than leaving it drawing a whole window's
    /// worth of scene under the interface for nobody; see <c>Program.Confine</c>.
    /// </remarks>
    [Fact]
    public void AClosedSceneLeavesNowhereToDrawTheGame()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);
        Assert.NotNull(panels.Scene);

        panels.Close(Panels.Viewport);
        Settle(gui, panels);
        Assert.Null(panels.Scene);

        panels.Show(Panels.Viewport);
        Settle(gui, panels);
        Assert.NotNull(panels.Scene);
    }

    /// <summary>A panel's tab has a button that closes it.</summary>
    /// <remarks>
    /// Found by clicking along the hierarchy's tab rather than at a coordinate, for the same reason
    /// the fold test scans: where the button is depends on the font and the label. The library shows
    /// it while the tab is under the pointer, which the frame each click begins with sees to.
    /// </remarks>
    [Fact]
    public void APanelsTabHasACloseButton()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);

        for (float y = 26f; y <= 38f && panels.IsOpen(Panels.Hierarchy); y += 4f)
        {
            for (float x = 30f; x < 200f && panels.IsOpen(Panels.Hierarchy); x += 2f)
            {
                Click(gui, panels, x, y);
            }
        }

        Assert.False(panels.IsOpen(Panels.Hierarchy), "nothing along the hierarchy's tab closed it");
        Assert.True(panels.IsOpen(Panels.Inspector) && panels.IsOpen(Panels.Viewport) && panels.IsOpen(Panels.Project));
    }

    /// <summary>Ctrl+4 opens the hierarchy.</summary>
    [Fact]
    public void CtrlFourOpensTheClosedHierarchy()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        panels.Close(Panels.Hierarchy);
        Settle(gui, panels);

        KeyEvent[] chord =
        [
            new(GuiInputProbe.Shortcut, true),
            new(Key.Digit4, true),
            new(Key.Digit4, false),
            new(GuiInputProbe.Shortcut, false),
        ];

        gui.BeginFrame(1f / 60f, Width, Height, default, default, chord);
        panels.Draw(false);
        gui.EndFrame();
        Settle(gui, panels);

        Assert.True(panels.IsOpen(Panels.Hierarchy));
    }

    /// <summary>
    /// Which panels are closed is kept with the layout, and resetting the layout opens them all.
    /// </summary>
    /// <remarks>
    /// Dear ImGui keeps where a closed panel was docked but not that it was closed, so without this
    /// a panel somebody closed was back at the next start with everything else as they left it.
    /// Through a real layout file, closed and opened the way the editor is.
    /// </remarks>
    [Fact]
    public void ClosedPanelsAreKeptWithTheLayout()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            var first = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
                first.Close(Panels.Project);
                first.Close(Panels.Inspector);
                Settle(gui, first);
            }

            var second = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, second))
            {
                Assert.False(second.IsOpen(Panels.Project));
                Assert.False(second.IsOpen(Panels.Inspector));
                Assert.True(second.IsOpen(Panels.Hierarchy));

                second.ResetLayout();
                Settle(gui, second, restored: true);

                Assert.True(second.IsOpen(Panels.Project) && second.IsOpen(Panels.Inspector));
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// The layout is kept in a folder named in any script, as a person's own folder may be: Dear ImGui is
    /// given its path in UTF-8, which it opens the file by on every system.
    /// </summary>
    [Fact]
    public void TheLayoutIsKeptInAFolderNamedInAnyScript()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-レイアウト-Пользователь-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            var first = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
                first.Close(Panels.Project);
                Settle(gui, first);
            }

            Assert.True(File.Exists(file));

            var second = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, second))
            {
                Assert.False(second.IsOpen(Panels.Project));
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>The splitter between two docked panels asks for the sideways arrow.</summary>
    /// <remarks>
    /// Asked for by somebody who could not tell where a panel could be resized. The library asks
    /// for the arrow once the pointer has rested on the splitter a moment, so the pointer rests.
    /// </remarks>
    [Fact]
    public void TheSplitterBetweenTwoPanelsAsksForTheSidewaysArrow()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);

        float splitter = SceneX(panels) - 1f;

        for (int frame = 0; frame < 8; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(splitter, 300f));
        }

        Assert.Equal(CursorShape.ResizeEW, gui.Cursor);

        for (int frame = 0; frame < 8; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(SceneX(panels) + 200f, 300f));
        }

        Assert.Equal(CursorShape.Default, gui.Cursor);
    }

    /// <summary>
    /// Every button that is an icon has the icon in its middle: the hierarchy's and the project
    /// browser's +, the search's clear button, Play, Pause and Step, the Scene panel's tools, and the
    /// Logs details' Copy all and close.
    /// </summary>
    /// <remarks>
    /// Within half a pixel, since a glyph is put on a whole one; see
    /// <c>GuiIconTests.AnIconButtonHasTheIconInItsMiddle</c> for why they were not.
    /// </remarks>
    [Fact]
    public void EveryButtonThatIsAnIconHasItInItsMiddle()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Logs.Add([new LogEntry(1, LogSeverity.Info, DateTimeOffset.UtcNow, "game", "a lamp")]);
        editor.Project.Search = "nothing";

        var panels = new Panels(editor);
        Settle(gui, panels);
        Centered(panels, "create", "make", "clear", "play", "pause", "step", "Move", "Rotate", "Scale", "Grid", "Bones", "Shaded", "Wireframe", "ShadedWireframe");

        panels.Show(Panels.Logs);
        editor.Logs.Click(editor.Logs.Shown[0]);
        Settle(gui, panels);
        Centered(panels, "copy-all", "close");
    }

    /// <summary>Asserts each of the icon buttons <paramref name="ids"/> has its icon's picture within half a pixel of its middle.</summary>
    private static void Centered(Panels panels, params string[] ids)
    {
        foreach (string id in ids)
        {
            Assert.True(panels.IconButtons.TryGetValue(id, out (string Icon, Vector2 Min, Vector2 Max) button), $"there is no {id} button");
            Vector2 middle = (button.Min + button.Max) / 2f;

            AtlasGlyph glyph = AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], button.Icon[0])!.Value;
            var drawn = glyph.Places().Where(place => Vector2.Distance((place.TopLeft + place.BottomRight) / 2f, middle) < 4f).ToList();
            Assert.True(drawn.Count == 1, $"the {id} button's icon is drawn {drawn.Count} times at its middle");
            (Vector2 topLeft, Vector2 bottomRight) = drawn[0];

            Vector2 apart = ((topLeft + bottomRight) / 2f) - middle;
            Assert.True(MathF.Abs(apart.X) <= 0.5f && MathF.Abs(apart.Y) <= 0.5f, $"the {id} button's icon is {apart} from its middle");
        }
    }

    /// <summary>Ctrl+Z takes back the last change and Ctrl+Y does it again, as the Edit menu says.</summary>
    [Fact]
    public void CtrlZTakesBackTheLastChangeAndCtrlYDoesItAgain()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Inspecting();
        var panels = new Panels(editor);
        Settle(gui, panels);

        editor.Inspector.EntityHeader.Active = false;
        Assert.True(editor.History.CanUndo);

        Chord(gui, panels, Key.Z);
        Assert.False(editor.History.CanUndo);
        Assert.True(editor.History.CanRedo);

        Chord(gui, panels, Key.Y);
        Assert.True(editor.History.CanUndo);
        Assert.False(editor.History.CanRedo);
    }

    /// <summary>Control and a key, pressed and let go within one frame, and the frames after it.</summary>
    private static void Chord(GuiRuntime gui, Panels panels, Key key)
    {
        KeyEvent[] chord = [new(GuiInputProbe.Shortcut, true), new(key, true), new(key, false), new(GuiInputProbe.Shortcut, false)];

        gui.BeginFrame(1f / 60f, Width, Height, default, default, chord);
        panels.Draw(false);
        gui.EndFrame();
        Settle(gui, panels);
    }

    private static GuiRuntime Remembering(World world, string file, Panels panels) =>
        GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = FontPath,
            FontSize = 15f,
            LayoutPath = file,
            LayoutSections = [panels.Layout],
        });

    /// <summary>Reset to default rebuilds the arrangement even when one was restored at start.</summary>
    /// <remarks>
    /// The menu item is how a torn-off panel gets put back. At start the arrangement is built only
    /// when nothing was restored, where a saved layout is somebody's; the reset builds it whatever
    /// was.
    /// </remarks>
    [Fact]
    public void ResetToDefaultWorksAfterARestoredArrangement()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());

        // A start that restored an arrangement - here, nothing at all, so every panel is loose.
        Frame(gui, panels, default, restored: true);
        Frame(gui, panels, default, restored: true);

        panels.ResetLayout();
        Frame(gui, panels, default, restored: true);
        Frame(gui, panels, default, restored: true);

        // The default puts the scene in the middle, past a hierarchy a fifth of the window wide.
        (_, float x, _, float width, _) = Assert.IsType<(uint, float, float, float, float)>(panels.Scene);
        Assert.InRange(x, Width * 0.18f, Width * 0.24f);
        Assert.True(width > Width * 0.4f, $"the scene is {width} wide");
    }

    /// <summary>
    /// The default arrangement has the inspector the whole height at the right, and the
    /// project browser along the bottom under the hierarchy as well as the scene.
    /// </summary>
    /// <remarks>
    /// Asked for by somebody who had the other shape - the hierarchy the whole height, the project
    /// browser only under the scene - which is what cutting the hierarchy off first gives.
    /// </remarks>
    [Fact]
    public void TheProjectBrowserRunsUnderTheHierarchyAndTheInspectorDoesNot()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);

        (Vector2 Corner, Vector2 Size) hierarchy = Assert.NotNull(panels.PlaceOf(Panels.Hierarchy));
        (Vector2 Corner, Vector2 Size) scene = Assert.NotNull(panels.PlaceOf(Panels.Viewport));
        (Vector2 Corner, Vector2 Size) project = Assert.NotNull(panels.PlaceOf(Panels.Project));
        (Vector2 Corner, Vector2 Size) inspector = Assert.NotNull(panels.PlaceOf(Panels.Inspector));

        // The project browser starts where the hierarchy does, and ends where the scene does.
        Assert.Equal(hierarchy.Corner.X, project.Corner.X, 0.5f);
        Assert.Equal(scene.Corner.X + scene.Size.X, project.Corner.X + project.Size.X, 0.5f);

        // The hierarchy stops above it, as the scene does.
        Assert.True(
            hierarchy.Corner.Y + hierarchy.Size.Y <= project.Corner.Y + 0.5f,
            $"the hierarchy reaches {hierarchy.Corner.Y + hierarchy.Size.Y}, below the project browser's top at {project.Corner.Y}");
        Assert.Equal(scene.Size.Y, hierarchy.Size.Y, 0.5f);

        // The inspector runs from the top of the hierarchy to the bottom of the project browser.
        Assert.Equal(hierarchy.Corner.Y, inspector.Corner.Y, 0.5f);
        Assert.Equal(project.Corner.Y + project.Size.Y, inspector.Corner.Y + inspector.Size.Y, 0.5f);

        // And each is the size it was before the order of the cuts changed.
        Assert.InRange(hierarchy.Size.X, Width * 0.18f, Width * 0.22f);
        Assert.InRange(inspector.Size.X, Width * 0.20f, Width * 0.25f);
    }
}
