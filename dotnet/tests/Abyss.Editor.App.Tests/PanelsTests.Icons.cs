using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// Icons: the play controls', each panel's tab's, the Window menu's, a log line's and a component's
/// no code declares, and a layout from before the icons.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>Play, Pause and Step are Phosphor's play, pause and skip-forward, once each.</summary>
    [Fact]
    public void ThePlayControlsArePhosphorsIcons()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);

        foreach ((string icon, string name) in new[] { (Icons.Play, "Play"), (Icons.Pause, "Pause"), (Icons.SkipForward, "Step") })
        {
            Assert.True(Drawings(icon).Count == 1, $"{name} was drawn {Drawings(icon).Count} times");
        }
    }

    /// <summary>
    /// Each panel's icon, and the panel
    /// whose tab is in front of its dock when the editor starts.
    /// </summary>
    private static readonly (string Title, string Icon, string Front)[] Tabs =
    [
        (Panels.Viewport, Icons.CubeFocus, Panels.Viewport),
        (Panels.Game, Icons.GameController, Panels.Viewport),
        (Panels.Inspector, Icons.Wrench, Panels.Inspector),
        (Panels.Hierarchy, Icons.TreeView, Panels.Hierarchy),
        (Panels.Project, Icons.FolderOpen, Panels.Project),
        (Panels.Logs, Icons.Scroll, Panels.Project),
        (Panels.Audio, Icons.Faders, Panels.Project),
        (Panels.Animator, Icons.PersonSimpleRun, Panels.Project),
    ];

    /// <summary>
    /// Every panel's tab shows its icon before its name, once, in the text's color, in the tab bar
    /// along the top of its dock.
    /// </summary>
    /// <remarks>
    /// The tabs behind another — Game behind Scene, Logs behind Project — as well as those in
    /// front, since a dock draws every tab. The icon is the panel's name to Dear ImGui as far as
    /// <c>###</c>, so it is drawn and the panel is still known by its title.
    /// </remarks>
    [Fact]
    public void EveryPanelsTabShowsItsIcon()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);

        uint text = ImGui.GetColorU32(ImGuiCol.Text);
        float bar = ImGui.GetFrameHeight();

        foreach ((string title, string icon, string front) in Tabs)
        {
            Assert.Equal($"{icon} {title}###{title}", Panels.Label(title));

            (Vector2 corner, Vector2 size) = Assert.NotNull(panels.PlaceOf(front));
            (Vector2 topLeft, Vector2 bottomRight) = Assert.Single(Places(icon));
            Vector2 middle = (topLeft + bottomRight) / 2f;

            Assert.Equal([text], Drawings(icon));
            Assert.True(
                middle.X > corner.X && middle.X < corner.X + size.X && middle.Y > corner.Y && middle.Y < corner.Y + bar,
                $"{title}'s icon is at {middle}; its dock's tabs are from {corner}, {size.X} across and {bar} down");
        }
    }

    /// <summary>Where the last frame drew an icon, a top-left and a bottom-right corner for each time.</summary>
    private static List<(Vector2 TopLeft, Vector2 BottomRight)> Places(string icon) =>
        AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], icon[0])!.Value.Places();

    /// <summary>
    /// A layout saved before the tabs had icons opens as it was left: every panel in its dock, at
    /// its size, and the tab that was in front still in front.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The file is one the editor wrote the commit before, with the Logs and Game panels brought
    /// forward, which is not how the editor starts; a dock that forgot which tab was in front
    /// would show Project and Scene. Dear ImGui knows a panel by its name, the icon changed every
    /// name, and the tab in front is kept by an identity worked out from the name; see
    /// <see cref="Panels.RenamedWindows"/>. Without the renames every panel would float in a
    /// window of its own.
    /// </para>
    /// <para>
    /// Restored rather than arranged, as the editor draws when it has a file to restore. The file
    /// was written at the 1280 by 720 these tests draw at, so the sizes in it are the sizes.
    /// </para>
    /// </remarks>
    [Fact]
    public void ALayoutFromBeforeTheIconsOpensAsItWasLeft()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(file, LayoutBeforeIcons);

            var panels = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, panels))
            {
                Settle(gui, panels, restored: true);

                foreach ((string title, _, _) in Tabs)
                {
                    Assert.True(panels.DockOf(title) != 0, $"{title} floats");
                }

                Assert.Equal(panels.DockOf(Panels.Project), panels.DockOf(Panels.Logs));
                Assert.Equal(panels.DockOf(Panels.Viewport), panels.DockOf(Panels.Game));
                Assert.True(panels.IsShowing(Panels.Logs) && !panels.IsShowing(Panels.Project), "the Logs panel was left in front of the Project panel");
                Assert.True(panels.IsShowing(Panels.Game) && !panels.IsShowing(Panels.Viewport), "the Game panel was left in front of the Scene panel");
                Assert.True(panels.IsShowing(Panels.Hierarchy) && panels.IsShowing(Panels.Inspector));

                Assert.Equal((new Vector2(0f, 23f), new Vector2(254f, 475f)), panels.PlaceOf(Panels.Hierarchy));
                Assert.Equal((new Vector2(992f, 23f), new Vector2(288f, 671f)), panels.PlaceOf(Panels.Inspector));
            }

            string saved = File.ReadAllText(file);

            foreach ((string title, _, _) in Tabs)
            {
                Assert.Contains($"[Window][###{title}]", saved, StringComparison.Ordinal);
                Assert.DoesNotContain($"[Window][{title}]", saved, StringComparison.Ordinal);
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
    /// A layout file as the editor wrote it the commit before the tabs had icons: the default
    /// arrangement at 1280 by 720, with the Logs and Game panels brought forward.
    /// </summary>
    private const string LayoutBeforeIcons =
        """
        [Window][Hierarchy]
        Pos=0,23
        Size=254,475
        Collapsed=0
        DockId=0x00000005,0

        [Window][Inspector]
        Pos=992,23
        Size=288,671
        Collapsed=0
        DockId=0x00000002,0

        [Window][Project]
        Pos=0,500
        Size=990,194
        Collapsed=0
        DockId=0x00000004,0

        [Window][Logs]
        Pos=0,500
        Size=990,194
        Collapsed=0
        DockId=0x00000004,1

        [Window][Scene]
        Pos=256,23
        Size=734,475
        Collapsed=0
        DockId=0x00000006,0

        [Window][Game]
        Pos=256,23
        Size=734,475
        Collapsed=0
        DockId=0x00000006,1

        [Window][##dockhost]
        Pos=0,23
        Size=1280,671
        Collapsed=0

        [Window][Debug##Default]
        Pos=60,60
        Size=400,400
        Collapsed=0

        [Docking][Data]
        DockSpace       ID=0xD52A9BC3 Window=0xB7D74A37 Pos=0,23 Size=1280,671 Split=X
          DockNode      ID=0x00000001 Parent=0xD52A9BC3 SizeRef=990,694 Split=Y
            DockNode    ID=0x00000003 Parent=0x00000001 SizeRef=990,498 Split=X
              DockNode  ID=0x00000005 Parent=0x00000003 SizeRef=254,498 Selected=0xBABDAE5E
              DockNode  ID=0x00000006 Parent=0x00000003 SizeRef=734,498 CentralNode=1 Selected=0xD1EB2482
            DockNode    ID=0x00000004 Parent=0x00000001 SizeRef=990,194 Selected=0xD7907EC4
          DockNode      ID=0x00000002 Parent=0xD52A9BC3 SizeRef=288,694 Selected=0x36DC96AB

        [Abyss][Panels]

        """;

    /// <summary>
    /// The Window menu shows each panel's icon in a column before the names, and Reset Layout,
    /// which has none, starts its name where the panels' names start.
    /// </summary>
    /// <remarks>
    /// Opened with a click on its name in the menu bar, found by its W, which nothing else in the
    /// bar has. Each icon is then drawn twice, on its tab and in the menu — but those of the panels
    /// that start closed and have no tab; the menu's is the one
    /// in the top half of the window nearest the menu's own name, since the tabs in the top half
    /// are all further along. A name's first letter is placed by where the pen was, as
    /// <see cref="AtlasGlyph"/> gives it.
    /// </remarks>
    [Fact]
    public void TheWindowMenuShowsEachPanelsIcon()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);

        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        float bar = ImGui.GetFrameHeight();
        (Vector2 w, Vector2 wEnd) = Assert.Single(AtlasGlyph.Of(face, 'W')!.Value.Places(), place => place.TopLeft.Y < bar);

        Click(gui, panels, (w.X + wEnd.X) / 2f, (w.Y + wEnd.Y) / 2f);
        Settle(gui, panels);

        var column = new List<Vector2>();

        foreach (string title in new[] { Panels.Viewport, Panels.Game, Panels.Inspector, Panels.Hierarchy, Panels.Project, Panels.Logs, Panels.Audio, Panels.Animator, Panels.SpriteEditorPanel, Panels.AnimationPanel, Panels.StyleSheetsPanel })
        {
            // On its tab as well, but for the Sprite Editor, the Animation window and the Style Sheets
            // panel, which start closed.
            List<(Vector2 TopLeft, Vector2 BottomRight)> places = Places(Panels.IconOf(title));
            int drawn = title is Panels.SpriteEditorPanel or Panels.AnimationPanel or Panels.StyleSheetsPanel ? 1 : 2;
            Assert.True(places.Count == drawn, $"{title}'s icon was drawn {places.Count} times");
            column.Add(places.Where(place => place.TopLeft.Y < Height / 2f).MinBy(place => MathF.Abs(place.TopLeft.X - w.X)).TopLeft);
        }

        Assert.All(column, icon => Assert.Equal(column[0].X, icon.X, 0.01f));
        Assert.True(column.Zip(column.Skip(1)).All(pair => pair.First.Y < pair.Second.Y), "the icons are not in the menu's order");

        float PenOf(char letter, float top, float bottom)
        {
            AtlasGlyph glyph = AtlasGlyph.Of(face, letter)!.Value;
            (Vector2 at, _) = Assert.Single(
                glyph.Places(),
                place => place.TopLeft.X > column[0].X && place.TopLeft.X < column[0].X + 60f && place.TopLeft.Y > top && place.TopLeft.Y < bottom);
            return at.X - glyph.X0;
        }

        float hierarchy = PenOf('H', column[3].Y - 4f, column[3].Y + 12f);
        // Reset Layout, past the windows of their own (Tile Palette, Profiler, Localization and
        // Version Control after Style Sheets), Addressables and Packages, between separators.
        float reset = PenOf('R', column[^1].Y + 12f, column[^1].Y + 185f);

        Assert.True(hierarchy > column[0].X + 10f, $"Hierarchy starts at {hierarchy}, beside its icon at {column[0].X}");
        Assert.Equal(hierarchy, reset, 0.01f);
    }

    /// <summary>
    /// A log line carries its severity's icon in its severity's color, and so do the severity's
    /// filter and, once the line is picked, its details — beside the button that closes them.
    /// </summary>
    [Fact]
    public void ALogLineCarriesItsSeveritysIcon()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Logs.Add([new LogEntry(1, LogSeverity.Warning, DateTimeOffset.UtcNow, "game", "the lamp is low")]);

        Panels panels = ShowingLogs(gui, editor);
        uint amber = ImGui.GetColorU32(Panels.WarningColor);

        // The filter and the line; and the other two filters, which have nothing of their own.
        Assert.Equal([amber, amber], Drawings(Icons.Warning));
        Assert.Single(Drawings(Icons.Info));
        Assert.Single(Drawings(Icons.XCircle));
        Assert.Empty(Drawings(Icons.X));

        editor.Logs.Click(editor.Logs.Shown[0]);
        Settle(gui, panels);

        Assert.Equal([amber, amber, amber], Drawings(Icons.Warning));
        Assert.Single(Drawings(Icons.X));
    }

    /// <summary>
    /// A component no code declares any more is drawn with a warning above its fields, a warning's
    /// icon in a warning's color, and its fields grayed: what is kept is shown and not edited.
    /// </summary>
    /// <remarks>
    /// Its one number is 7.5, and the 5 in it is found among every 5 the frame drew by its color:
    /// the text's, faded as the library fades what it draws disabled, only while it is missing. In
    /// the normal view and in Debug, which draws every component its own way.
    /// </remarks>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void AComponentNoCodeDeclaresIsDrawnWithAWarningAndGrayed(bool missing, bool debug)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [new ComponentSnapshot(new ComponentId(9), "Wobble", 4, true, true, [new FieldSnapshot("Height", 0, FieldKind.F32, [7.5])], Missing: missing)],
            null,
            "Root 1"));

        // The Debug view draws every component its own way, and says the same of this one.
        editor.Inspector.Debug = debug;

        var panels = new Panels(editor);
        Settle(gui, panels);

        ImGuiStylePtr style = ImGui.GetStyle();
        Vector4 text = style.Colors[(int)ImGuiCol.Text];
        uint faded = ImGui.ColorConvertFloat4ToU32(text with { W = text.W * style.DisabledAlpha });
        List<uint> fives = AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], '5')?.Drawings() ?? [];

        Assert.Equal(missing ? [ImGui.GetColorU32(Panels.WarningColor)] : [], Drawings(Icons.Warning));
        Assert.Equal(missing, fives.Contains(faded));
    }
}
