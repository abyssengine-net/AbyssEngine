using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The manual from the editor: Help > Manual and Scripting API, the <b>?</b> on a component's header, and F1 over a
/// component, a panel or nothing; each opening its page at the editor's own version.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>An entity carrying a Transform, a camera, and two of a game's components, one naming its page.</summary>
    private static EditorViewModel Documented(List<Uri> browsed)
    {
        static ComponentSnapshot Number(uint id, string name, string field) =>
            new(new ComponentId(id), name, 4, true, true, [new FieldSnapshot(field, 0, FieldKind.F32, [1])]);

        EditorViewModel editor = Editor();
        editor.Inspector.Declared = name => name.StartsWith("Abyss.Orbit.", StringComparison.Ordinal);
        editor.Manual.Declared = name => name switch
        {
            "Abyss.Orbit.Wobble" => ("Abyss.Orbit.Wobble", null),
            "Abyss.Orbit.Spin" => ("Abyss.Orbit.Spin", "https://example.com/docs/spin"),
            _ => null,
        };
        editor.Manual.Browse += browsed.Add;
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                Number(7, "Transform", "translation.x"),
                Number(8, "Camera3d", "screen_space_specular_transmission_steps"),
                Number(9, "Abyss.Orbit.Wobble", "speed"),
                Number(10, "Abyss.Orbit.Spin", "rate"),
            ],
            null,
            "Root 1"));
        return editor;
    }

    /// <summary>
    /// A game's component's header says its namespace on its right, whole where there is room; where its
    /// name is long, the namespace is cut from its start, or left out, and never reaches into the name.
    /// </summary>
    [Fact]
    public void AComponentsNamespaceKeepsOutOfItsName()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        editor.Inspector.Declared = name => name.StartsWith("Abyss.", StringComparison.Ordinal);
        const string Short = "Abyss.Orbit.Spin";
        const string Long = "Abyss.Physics3D.CharacterControllerWithAVeryLongNameIndeedThatGoesOn";
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new(new ComponentId(7), Short, 4, true, true, [new FieldSnapshot("rate", 0, FieldKind.F32, [1])]),
                new(new ComponentId(8), Long, 4, true, true, [new FieldSnapshot("speed", 0, FieldKind.F32, [1])]),
            ],
            null,
            "Root 1"));
        var panels = new Panels(editor);
        Settle(gui, panels);

        Assert.Equal("Abyss.Orbit", panels.DetailOf(Short));
        AssertClear(Short);

        Assert.NotEqual("Abyss.Physics3D", panels.DetailOf(Long));
        if (panels.DetailOf(Long) is { } cut)
        {
            Assert.StartsWith(NameLines.Ellipsis, cut, StringComparison.Ordinal);
            Assert.EndsWith("3D", cut, StringComparison.Ordinal);
            AssertClear(Long);
        }

        void AssertClear(string title)
        {
            (_, Vector2 named) = Assert.NotNull(panels.PlaceOfInspectorItem($"named:{title}"));
            (Vector2 detail, _) = Assert.NotNull(panels.PlaceOfInspectorItem($"detail:{title}"));
            Assert.True(detail.X > named.X, $"{title}'s namespace begins at {detail.X}, inside its name, which ends at {named.X}");
        }
    }

    /// <summary>F1 pressed and let go with the pointer at a point it rested at, and the frames after.</summary>
    private static void PressAt(GuiRuntime gui, Panels panels, Vector2 at, Key key)
    {
        for (int frame = 0; frame < 3; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        }

        KeyEvent[] stroke = [new(key, true), new(key, false)];
        gui.BeginFrame(1f / 60f, Width, Height, GuiInputProbe.At(at.X, at.Y), default, stroke);
        panels.Draw(false);
        gui.EndFrame();
        Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
    }

    [Fact]
    public void HelpOpensTheManualAndTheScriptingApi_AtTheEditorsVersion()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        List<Uri> browsed = [];
        EditorViewModel editor = Editor();
        editor.Manual.Browse += browsed.Add;
        var panels = new Panels(editor);
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help/Manual"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help/Scripting API"))));
        Assert.Equal(
            [new Uri($"https://abyssengine.net/docs/{EngineVersion.Current}/manual"), new Uri($"https://abyssengine.net/docs/{EngineVersion.Current}/api")],
            browsed);

        // And Report a Bug's form, and the editor's log folder.
        List<string> opened = [];
        editor.CrashReport.Browse += browsed.Add;
        editor.CrashReport.OpenFolderRequested += opened.Add;
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help/Report a Bug"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Help/Show Log Folder"))));
        Assert.Equal(CrashReportViewModel.BugPage(EngineVersion.Current), browsed[^1]);
        Assert.Equal([CrashReportViewModel.LogFolder], opened);
    }

    /// <summary>
    /// Each component's header has a <b>?</b> at its right that opens its page: the Transform's and a camera's in the
    /// manual, a game's component the page it names; a game's that names none has none.
    /// </summary>
    [Fact]
    public void AComponentsQuestionMarkOpensItsPage()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        List<Uri> browsed = [];
        EditorViewModel editor = Documented(browsed);
        var panels = new Panels(editor);
        Settle(gui, panels);

        Assert.False(panels.IconButtons.ContainsKey("manual:Abyss.Orbit.Wobble"));
        // Square, the header's height; the namespace close by it, a few pixels from its last letter.
        (_, Vector2 spinMin, Vector2 spinMax) = panels.IconButtons["manual:Abyss.Orbit.Spin"];
        Assert.Equal(spinMax.X - spinMin.X, spinMax.Y - spinMin.Y, 0.5f);
        (Vector2 rowMin, Vector2 rowMax) = Assert.NotNull(panels.PlaceOfSection("Abyss.Orbit.Spin"));
        float said = Assert.NotNull(AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], 't')).Places()
            .Where(place => place.TopLeft.Y >= rowMin.Y && place.BottomRight.Y <= rowMax.Y)
            .Max(place => place.BottomRight.X);
        Assert.InRange(spinMin.X - said, 1f, 6f);

        string[] sections = ["Transform", "Camera", "Abyss.Orbit.Wobble", "Abyss.Orbit.Spin"];
        float[] tops = [.. sections.Select(title => Assert.NotNull(panels.PlaceOfSection(title)).Min.Y)];
        foreach (string title in new[] { "Transform", "Camera", "Abyss.Orbit.Spin" })
        {
            (string icon, Vector2 min, Vector2 max) = panels.IconButtons[$"manual:{title}"];
            Assert.Equal(Icons.Question, icon);

            // At the header's right end, where the panel's room ends, the header's frame going on into half its padding.
            (Vector2 headerMin, Vector2 headerMax) = Assert.NotNull(panels.PlaceOfSection(title));
            Assert.InRange(max.X, headerMax.X - 10f, headerMax.X);
            Assert.InRange(min.Y, headerMin.Y - 1f, headerMax.Y);
            Click(gui, panels, (min + max) / 2f);
        }

        Assert.Equal(
            [
                ManualViewModel.AddressOf("manual/scripting/transforms#transform").AbsoluteUri,
                ManualViewModel.AddressOf("manual/graphics/cameras#camera").AbsoluteUri,
                "https://example.com/docs/spin",
            ],
            browsed.Select(page => page.AbsoluteUri));

        // Each click the button's, not its header's: every section still open, each header where it was.
        Assert.Equal(tops, sections.Select(title => Assert.NotNull(panels.PlaceOfSection(title)).Min.Y));
    }

    /// <summary>
    /// F1 opens the page of what the pointer is over: a component's section, its page; one of a game's with none, the
    /// Inspector's; a panel, its part of the page on the editor's windows.
    /// </summary>
    [Fact]
    public void F1OpensThePageOfWhatThePointerIsOver()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        List<Uri> browsed = [];
        EditorViewModel editor = Documented(browsed);
        var panels = new Panels(editor);
        Settle(gui, panels);

        PressAt(gui, panels, Center(Assert.NotNull(panels.PlaceOfSection("Transform"))), Key.F1);
        PressAt(gui, panels, Center(Assert.NotNull(panels.PlaceOfSection("Abyss.Orbit.Wobble"))), Key.F1);
        (Vector2 corner, Vector2 size) = Assert.NotNull(panels.PlaceOf(Panels.Hierarchy));
        PressAt(gui, panels, corner + (size / 2f), Key.F1);

        Assert.Equal(
            [
                ManualViewModel.AddressOf("manual/scripting/transforms#transform").AbsoluteUri,
                ManualViewModel.AddressOf("manual/editor/inspector").AbsoluteUri,
                ManualViewModel.AddressOf("manual/editor/hierarchy").AbsoluteUri,
            ],
            browsed.Select(page => page.AbsoluteUri));
    }

    [Fact]
    public void AMacsMenuBarHasHelp_ItsF1AsAppKitWritesTheKey()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        List<Uri> browsed = [];
        EditorViewModel editor = Editor();
        editor.Manual.Browse += browsed.Add;
        var panels = new Panels(editor) { MenusNative = true };
        Settle(gui, panels);

        IReadOnlyList<NativeItem> bar = panels.NativeMenuBar();
        NativeItem help = bar[^1];
        Assert.Equal(("Help", true), (help.Title, help.IsHelp));
        Assert.Equal(["Manual", "Scripting API", string.Empty, "Report a Bug", "Show Log Folder", "Copy Agent Address"], help.Items!.Select(item => item.Title));

        // Where agents reach the editor, once it answers them.
        Assert.False(Native(bar, "Help", "Copy Agent Address").Enabled!());
        editor.Agents.Address = new AgentAddress(47213, "k7f2c9a1b3d4");
        Assert.True(Native(bar, "Help", "Copy Agent Address").Enabled!());

        List<string> opened = [];
        editor.CrashReport.Browse += browsed.Add;
        editor.CrashReport.OpenFolderRequested += opened.Add;
        panels.Choose(Native(bar, "Help", "Manual").Act!);
        panels.Choose(Native(bar, "Help", "Scripting API").Act!);
        panels.Choose(Native(bar, "Help", "Report a Bug").Act!);
        panels.Choose(Native(bar, "Help", "Show Log Folder").Act!);
        Settle(gui, panels);
        Assert.Equal([ManualViewModel.AddressOf(ManualViewModel.Home), ManualViewModel.AddressOf(ManualViewModel.ScriptingApi), CrashReportViewModel.BugPage(EngineVersion.Current)], browsed);
        Assert.Equal([CrashReportViewModel.LogFolder], opened);

        Assert.Equal(new NativeShortcut(((char)0xF704).ToString(), NativeKeys.None), NativeShortcut.Parse("F1"));
        Assert.Equal(new NativeShortcut(((char)0xF70F).ToString(), NativeKeys.Shift), NativeShortcut.Parse("Shift+F12"));
        Assert.Equal(new NativeShortcut("f", NativeKeys.Command), NativeShortcut.Parse("Ctrl+F"));
    }
}
