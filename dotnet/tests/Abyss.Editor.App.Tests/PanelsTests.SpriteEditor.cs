using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Sprite Editor: closed at first and kept open, an image cut, its changes applied first, and
/// its slices in the Project panel and dragged into the scene.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A project a test makes: its <c>assets</c>, with the files and folders named, in a folder of
    /// its own that a game's <c>scripts</c> can be put beside; deleted with the test.
    /// </summary>
    /// <summary>
    /// The Sprite Editor starts closed, as no other panel does; opened, the layout file keeps it
    /// open, and a new arrangement closes it again.
    /// </summary>
    [Fact]
    public void TheSpriteEditorStartsClosedAndTheLayoutKeepsItOpen()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            var first = new Panels(Editor());
            Assert.False(first.IsOpen(Panels.SpriteEditorPanel));
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
                Assert.False(first.IsOpen(Panels.SpriteEditorPanel));
                Assert.False(first.IsOpen(Panels.AnimationPanel));
                first.Show(Panels.SpriteEditorPanel);
                first.Show(Panels.AnimationPanel);
                Settle(gui, first);
                Assert.True(first.IsOpen(Panels.SpriteEditorPanel));
                Assert.True(first.IsOpen(Panels.AnimationPanel));
            }

            Assert.Contains("SpriteEditorOpen", File.ReadAllLines(file));
            Assert.Contains("AnimationOpen", File.ReadAllLines(file));
            Assert.DoesNotContain(File.ReadAllLines(file), line => line.StartsWith("Closed=", StringComparison.Ordinal) && line.Contains(Panels.SpriteEditorPanel, StringComparison.Ordinal));

            var after = new Panels(Editor());
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, after))
            {
                Settle(gui, after);
                Assert.True(after.IsOpen(Panels.SpriteEditorPanel));
                Assert.True(after.IsOpen(Panels.AnimationPanel));
                after.ResetLayout();
                Settle(gui, after);
                Assert.False(after.IsOpen(Panels.SpriteEditorPanel));
                Assert.False(after.IsOpen(Panels.AnimationPanel));
                Assert.True(after.IsOpen(Panels.Animator));
            }

            Assert.DoesNotContain("SpriteEditorOpen", File.ReadAllLines(file));
            Assert.DoesNotContain("AnimationOpen", File.ReadAllLines(file));

            // A layout that does not say it is open closes it, as it is read.
            var third = new Panels(Editor());
            third.Show(Panels.SpriteEditorPanel);
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, third))
            {
                Assert.False(third.IsOpen(Panels.SpriteEditorPanel));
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

    /// <summary>A project with <c>sprites/coins.tga</c>, a Sprite cut Multiple, browsed with its folder open; its sidecar given what <paramref name="slices"/> says.</summary>
    private static (EditorViewModel Editor, Panels Panels) CoinsProject(GuiRuntime gui, Folders folder, IReadOnlyList<SpriteSlice>? slices = null)
    {
        SheetImage.WriteCoins(Path.Combine(folder.Root, "sprites", "coins.tga"));
        var database = AssetDatabase.Open(folder.Root);
        database.Set("sprites/coins.tga", database.SettingsOf("sprites/coins.tga") with { TextureType = ImportTextureType.Sprite });
        database.SetSprites("sprites/coins.tga", new SpriteSheet(SpriteMode.Multiple, 128, 64, slices ?? []));

        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        Settle(gui, panels);
        return (editor, panels);
    }

    /// <summary>Where a pixel of the image the Sprite Editor shows is on the screen, as its canvas was last drawn.</summary>
    private static Vector2 OnSheet(Panels panels, float x, float y)
    {
        (Vector2 min, Vector2 size, float zoom, Vector2 pan) = Assert.NotNull(panels.SheetCanvas);
        return min + (size / 2f) + ((new Vector2(x, y) - pan) * zoom);
    }

    /// <summary>
    /// An image of the Sprite type cut Multiple has Sprite Editor in its inspector, which opens the
    /// Sprite Editor on it: a slice is drawn by dragging where there is none, Ctrl+Z there takes it
    /// back and Ctrl+Y does it again, leaving the scene's undo alone; Apply writes it; its edge
    /// dragged resizes it, the cursor saying which way, and Escape puts it back; Delete takes it away;
    /// and the Slice menu cuts the image by a grid.
    /// </summary>
    [Fact]
    public void AnImageIsCutInTheSpriteEditor()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = CoinsProject(gui, folder);
        SpriteEditorViewModel sheet = editor.SpriteEditor;

        ClickOn(gui, panels, "assets/sprites/coins.tga");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("sprite-editor"))));
        Settle(gui, panels);
        Assert.True(panels.IsOpen(Panels.SpriteEditorPanel));
        Assert.Equal("sprites/coins.tga", sheet.Path);
        Assert.NotNull(panels.SheetCanvas);

        DragTo(gui, panels, OnSheet(panels, 2, 2), OnSheet(panels, 30, 30));
        SpriteSlice drawn = Assert.Single(sheet.Slices);
        Assert.Equal((2, 2, 28, 28), (drawn.X, drawn.Y, drawn.Width, drawn.Height));
        Assert.Equal(drawn.Id, sheet.Picked?.Id);

        Chord(gui, panels, Key.Z);
        Assert.Empty(sheet.Slices);
        Assert.Equal(0, editor.History.Count);
        Chord(gui, panels, Key.Y);
        Assert.Single(sheet.Slices);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("apply"))));
        Settle(gui, panels);
        Assert.False(sheet.Changed);
        Assert.Single(AssetDatabase.Open(folder.Root).SpritesOf("sprites/coins.tga").Slices);

        // Its right edge, which resizes it across.
        Frame(gui, panels, GuiInputProbe.At(OnSheet(panels, 30, 16).X, OnSheet(panels, 30, 16).Y));
        Frame(gui, panels, GuiInputProbe.At(OnSheet(panels, 30, 16).X, OnSheet(panels, 30, 16).Y));
        Assert.Equal(ImGuiMouseCursor.ResizeEW, ImGui.GetMouseCursor());
        DragTo(gui, panels, OnSheet(panels, 30, 16), OnSheet(panels, 40, 16));
        Assert.Equal(38, sheet.Slices[0].Width);

        // Escape while it is held puts it back.
        Vector2 edge = OnSheet(panels, 40, 16);
        Vector2 further = OnSheet(panels, 60, 16);
        Frame(gui, panels, GuiInputProbe.At(edge.X, edge.Y));
        Frame(gui, panels, GuiInputProbe.At(edge.X, edge.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Assert.Equal(58, sheet.Slices[0].Width);
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), [new KeyEvent(Key.Escape, true)]);
        Frame(gui, panels, GuiInputProbe.At(further.X, further.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), [new KeyEvent(Key.Escape, false)]);
        Settle(gui, panels);
        Assert.Equal(38, sheet.Slices[0].Width);

        Press(gui, panels, Key.Delete);
        Assert.Empty(sheet.Slices);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("slice"))));
        Settle(gui, panels);

        // Each of its rows has room to be read and changed.
        float font = ImGui.GetFontSize();
        foreach (string row in new[] { "slice:type", "slice:Pixel Size", "slice:Offset", "slice:Padding", "slice:pivot" })
        {
            (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfSheetItem(row));
            Assert.True(max.X - min.X >= font * 7f, $"{row} is {max.X - min.X} wide");
        }

        // A cell's width typed in its box, Ctrl and a click making it one to type in.
        (Vector2 cellMin, Vector2 cellMax) = Assert.NotNull(panels.PlaceOfSheetItem("slice:Pixel Size"));
        var width = new Vector2(cellMin.X + ((cellMax.X - cellMin.X) / 4f), (cellMin.Y + cellMax.Y) / 2f);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(width.X, width.Y), GuiInputProbe.Shortcut), [new KeyEvent(GuiInputProbe.Shortcut, true)]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(width.X, width.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), GuiInputProbe.Shortcut), []);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(width.X, width.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), GuiInputProbe.Shortcut), []);
        Frame(gui, panels, GuiInputProbe.At(width.X, width.Y), [new KeyEvent(GuiInputProbe.Shortcut, false)]);
        Type(gui, panels, "32");
        Keys(gui, panels, Key.Enter);
        Assert.Equal(new Vector2(32, 64), sheet.CellSize);
        sheet.CellSize = new Vector2(64, 64);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfSheetItem("slice:go"))));
        Settle(gui, panels);
        Assert.Equal([(0, 0, 64, 64), (64, 0, 64, 64)], sheet.Slices.Select(slice => (slice.X, slice.Y, slice.Width, slice.Height)));
    }

    /// <summary>
    /// Sprite Editor pressed with the image's settings not applied asks first: Cancel opens nothing,
    /// and Apply writes them and opens it.
    /// </summary>
    [Fact]
    public void TheSpriteEditorAsksToApplyFirst()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = CoinsProject(gui, folder);

        ClickOn(gui, panels, "assets/sprites/coins.tga");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Project.Inspected);
        import.Filter = ImportFilter.Point;
        Settle(gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("sprite-editor"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("apply-first:no"))));
        Settle(gui, panels);
        Assert.Null(editor.SpriteEditor.Path);
        Assert.True(import.Changed);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("sprite-editor"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("apply-first:yes"))));
        Settle(gui, panels);
        Assert.False(import.Changed);
        Assert.Equal(ImportFilter.Point, AssetDatabase.Open(folder.Root).SettingsOf("sprites/coins.tga").Filter);
        Assert.Equal("sprites/coins.tga", editor.SpriteEditor.Path);
        Assert.True(panels.IsOpen(Panels.SpriteEditorPanel));
    }

    /// <summary>
    /// An image cut into slices has an arrow on its tile in the Project panel, which shows its slices
    /// beside it and hides them; a slice dragged onto the Scene panel makes a sprite drawing it,
    /// named after it.
    /// </summary>
    [Fact]
    public void AnImagesSlicesAreShownInTheProjectPanelAndDraggedIntoTheScene()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        SpriteSlice[] slices =
        [
            new(0x0000_0000_0000_0011, "gold", 6, 6, 20, 20, Vector2.Zero, Vector4.Zero),
            new(0x0000_0000_0000_0022, "silver", 38, 6, 20, 20, new Vector2(0f, -0.5f), Vector4.Zero),
        ];

        SheetImage.WriteCoins(Path.Combine(folder.Root, "sprites", "coins.tga"));
        var database = AssetDatabase.Open(folder.Root);
        database.Set("sprites/coins.tga", database.SettingsOf("sprites/coins.tga") with { TextureType = ImportTextureType.Sprite });
        database.SetSprites("sprites/coins.tga", new SpriteSheet(SpriteMode.Multiple, 128, 64, slices));

        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        editor.Refresh();
        editor.Show();
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/sprites")!);
        var panels = new Panels(editor) { Overlay = new WorldOverlay(world) };
        Settle(gui, panels);

        Assert.Single(editor.Project.Contents);
        ClickOn(gui, panels, "assets/sprites/coins.tga:fold");
        Assert.Equal(3, editor.Project.Contents.Count);
        string silver = "assets/sprites/coins.tga#" + slices[1].IdText;
        Assert.NotNull(panels.PlaceOfProjectItem(silver));
        Assert.NotNull(panels.PlaceOfProjectItem("assets/sprites/coins.tga#" + slices[0].IdText));

        DragTo(gui, panels, Middle(panels, silver), View(panels).Middle);
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
        EntityViewModel made = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "silver");
        Assert.Contains(slices[1].IdText, world.ChoicesIn(made.Id, world.ComponentByName("Sprite")!.Value)["image"], StringComparison.Ordinal);
        Assert.True(Vector2.Distance(new Vector2(0.2f, 0.2f), world.SpriteSize(made.Id)!.Value) < 1e-5f, "twenty pixels at a hundred a unit");

        // Both slices picked and dragged together: a sprite playing them, gold first by its name, its
        // clip and controller made beside the image and listed.
        ProjectItemViewModel Item(string path) => Assert.Single(editor.Project.Contents, item => item.Path == path);
        editor.Project.Click(Item(silver), false, false);
        editor.Project.Click(Item("assets/sprites/coins.tga#" + slices[0].IdText), toggle: true);
        Settle(gui, panels);
        DragTo(gui, panels, Middle(panels, silver), View(panels).Middle);
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
        EntityViewModel animated = Assert.Single(editor.Hierarchy.Entities, row => row.Label == "gold");
        Assert.Contains(world.ComponentByName("Animator")!.Value, world.ComponentsOf(animated.Id));
        AnimationClipDocument clip = AnimationClipDocument.Parse(File.ReadAllText(Path.Combine(folder.Root, "sprites", "coins.anim")));
        Assert.Equal([(ulong?)slices[0].Id, slices[1].Id], clip.Frames.Select(frame => frame.Slice));
        Assert.NotNull(panels.PlaceOfProjectItem("assets/sprites/coins.anim"));
        Assert.NotNull(panels.PlaceOfProjectItem("assets/sprites/coins.controller"));

        // Dropped under the hierarchy's rows, another at the top; on a row, one under its entity.
        void PickBoth()
        {
            editor.Project.Click(Item(silver), false, false);
            editor.Project.Click(Item("assets/sprites/coins.tga#" + slices[0].IdText), toggle: true);
            Settle(gui, panels);
        }

        PickBoth();
        float lowest = editor.Hierarchy.Entities.Max(row => Assert.NotNull(panels.PlaceOfEntity(row.Id)).Max.Y);
        (Vector2 rowMin, Vector2 rowMax) = Assert.NotNull(panels.PlaceOfEntity(made.Id));
        DragTo(gui, panels, Middle(panels, silver), new Vector2(rowMin.X + 20f, lowest + ((rowMax.Y - rowMin.Y) * 2f)));
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
        EntityViewModel[] golds = [.. editor.Hierarchy.Entities.Where(row => row.Label.StartsWith("gold", StringComparison.Ordinal))];
        Assert.Equal(2, golds.Length);
        Assert.All(golds, row => Assert.Null(world.ParentOf(row.Id)));
        Assert.True(File.Exists(Path.Combine(folder.Root, "sprites", "coins1.anim")));

        PickBoth();
        DragTo(gui, panels, Middle(panels, silver), Center(Assert.NotNull(panels.PlaceOfEntity(made.Id))));
        editor.Refresh();
        editor.Show();
        Settle(gui, panels);
        Assert.Single(editor.Hierarchy.Entities.Where(row => row.Label.StartsWith("gold", StringComparison.Ordinal)), row => world.ParentOf(row.Id) == made.Id);
        Assert.True(File.Exists(Path.Combine(folder.Root, "sprites", "coins2.anim")));

        ClickOn(gui, panels, "assets/sprites/coins.tga:fold");
        Assert.Equal(7, editor.Project.Contents.Count);
    }
}
