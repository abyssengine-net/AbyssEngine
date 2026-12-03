using System.Numerics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Sprite sheets in the editor: an image of the Sprite type made Multiple in its inspector, cut in the
/// Sprite Editor by a grid, automatically and by hand, its slices named, placed, given pivots and
/// borders, kept by their identities as it is cut again, written by Apply and drawn by the world; its
/// slices beside it in the Project panel, dragged into the scene and named in a sprite's Image slot.
/// </summary>
public sealed class SpriteSheetEditingTests : IDisposable
{
    private const string Coins = "sprites/coins.tga";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-sprite-sheets-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public SpriteSheetEditingTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        SheetImage.WriteCoins(Path.Combine(Assets, "sprites", "coins.tga"));
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>An editor on a world of the game's, its project the game's folders, the image a Sprite cut Multiple.</summary>
    private (EditorViewModel Editor, World World) Editor(SpriteMode mode = SpriteMode.Multiple)
    {
        var database = AssetDatabase.Open(Assets);
        database.Set(Coins, database.SettingsOf(Coins) with { TextureType = ImportTextureType.Sprite });
        database.SetSprites(Coins, new SpriteSheet(mode, 0, 0, []));

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => Abyss.Core.Scenes.SceneFile.Apply(into, document).Entities[0],
        };
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.Refresh();
        editor.Show();
        return (editor, world);
    }

    private static (int, int, int, int)[] Rects(SpriteEditorViewModel sheet) =>
        [.. sheet.Slices.Select(slice => (slice.X, slice.Y, slice.Width, slice.Height))];

    /// <summary>
    /// The Sprite Editor opens an image as it is, its slices from its sidecar; Grid by Cell Size cuts
    /// it into the cells with something in them, or every cell when empty ones are kept, from an
    /// offset and a padding apart; Grid by Cell Count shares it out; Automatic finds its islands.
    /// Each new slice is named after the image and its number.
    /// </summary>
    [Fact]
    public void TheSpriteEditorCutsAnImageByAGridOrAutomatically()
    {
        (EditorViewModel editor, _) = Editor();
        SpriteEditorViewModel sheet = editor.SpriteEditor;
        bool shown = false;
        editor.SpriteEditorShown += () => shown = true;

        Assert.True(editor.OpenSpriteEditor(Coins));
        Assert.True(shown);
        Assert.Equal((Coins, 128, 64), (sheet.Path, sheet.Width, sheet.Height));
        SourcePicture picture = sheet.Picture!;
        Assert.Equal((128u, 64u), (picture.Width, picture.Height));
        Assert.Equal(0, picture.Pixels[3]);
        Assert.Equal(255, picture.Pixels[(((8 * 128) + 8) * 4) + 3]);
        Assert.Empty(sheet.Slices);
        Assert.False(sheet.Changed);

        sheet.CellSize = new Vector2(32, 32);
        Assert.Equal(6, sheet.Slice());
        Assert.Equal([(0, 0, 32, 32), (32, 0, 32, 32), (64, 0, 32, 32), (96, 0, 32, 32), (0, 32, 32, 32), (32, 32, 32, 32)], Rects(sheet));
        Assert.Equal(["coins_0", "coins_1", "coins_2", "coins_3", "coins_4", "coins_5"], sheet.Slices.Select(slice => slice.Name));
        Assert.True(sheet.Changed);
        Assert.Equal("cut into 6 slices", sheet.Note);

        sheet.KeepEmpty = true;
        Assert.Equal(8, sheet.Slice());

        // From four in, cells 24 wide with 8 between them across.
        sheet.KeepEmpty = false;
        (sheet.CellSize, sheet.Offset, sheet.Padding) = (new Vector2(24, 24), new Vector2(4, 4), new Vector2(8, 8));
        sheet.Slice();
        Assert.Equal([(4, 4, 24, 24), (36, 4, 24, 24), (68, 4, 24, 24), (100, 4, 24, 24), (4, 36, 24, 24), (36, 36, 24, 24)], Rects(sheet));

        (sheet.Kind, sheet.CellCount, sheet.Offset, sheet.Padding) = (SliceKind.GridByCellCount, new Vector2(2, 1), Vector2.Zero, Vector2.Zero);
        sheet.Slice();
        Assert.Equal([(0, 0, 64, 64), (64, 0, 64, 64)], Rects(sheet));

        sheet.Kind = SliceKind.Automatic;
        Assert.Equal(6, sheet.Slice());
        Assert.Equal([(6, 6, 20, 20), (38, 6, 20, 20), (70, 6, 20, 20), (102, 6, 20, 20), (6, 38, 20, 20), (38, 38, 20, 20)], Rects(sheet));

        // A new slice is given the pivot Slice gives, and a name no other has.
        sheet.NewPivot = new Vector2(0f, -0.5f);
        Assert.Equal(new Vector2(0f, -0.5f), sheet.Add(0, 60, 8, 4)!.Value.Pivot);
        Assert.Equal("coins_6", sheet.Picked!.Value.Name);

        Assert.False(editor.OpenSpriteEditor("sprites/none.tga"));
        Assert.Contains("could not be read", sheet.Note, StringComparison.Ordinal);
        Assert.Equal(Coins, sheet.Path);
    }

    /// <summary>
    /// Cut again, a slice over one there was - most of it, or most of the new one - keeps its identity,
    /// name, pivot and border, so the sprites drawing it stay on it; one over none is new.
    /// </summary>
    [Fact]
    public void ASliceKeepsItsIdentityAsTheImageIsCutAgain()
    {
        (EditorViewModel editor, _) = Editor();
        SpriteEditorViewModel sheet = editor.SpriteEditor;
        editor.OpenSpriteEditor(Coins);
        sheet.CellSize = new Vector2(32, 32);
        sheet.Slice();
        SpriteSlice first = sheet.Slices[0];
        Assert.True(sheet.Change(first with { Name = "gold", Pivot = new Vector2(0f, -0.5f), Border = new Vector4(2, 2, 2, 2) }));
        ulong[] ids = [.. sheet.Slices.Select(slice => slice.Id)];

        sheet.Kind = SliceKind.Automatic;
        sheet.Slice();
        Assert.Equal(ids, sheet.Slices.Select(slice => slice.Id));
        SpriteSlice gold = sheet.Slices[0];
        Assert.Equal(("gold", 6, 6, 20), (gold.Name, gold.X, gold.Y, gold.Width));
        Assert.Equal((new Vector2(0f, -0.5f), new Vector4(2, 2, 2, 2)), (gold.Pivot, gold.Border));

        // Cells twice the size cover two old ones each: each takes the identity of one it covers most of.
        (sheet.Kind, sheet.CellSize) = (SliceKind.GridByCellSize, new Vector2(64, 64));
        sheet.Slice();
        Assert.Equal(2, sheet.Slices.Count);
        Assert.All(sheet.Slices, slice => Assert.Contains(slice.Id, ids));

        // Two halves of the image, wider than any one slice: most of an old one, so it is that one.
        (sheet.CellSize, sheet.KeepEmpty) = (new Vector2(8, 8), true);
        sheet.Slice();
        Assert.Equal(128, sheet.Slices.Count);
        Assert.Equal(128, sheet.Slices.Select(slice => slice.Name).Distinct().Count());
    }

    /// <summary>
    /// A slice drawn by hand is kept inside the image and made a pixel at least; changed, its
    /// rectangle and border are kept inside it and a name another has is refused; the topmost is
    /// found at a point; and taken away. Each is one edit taken back and done again, a held drag
    /// one step, and Revert puts back what the sidecar says.
    /// </summary>
    [Fact]
    public void SlicesAreDrawnChangedAndTakenBackByHand()
    {
        (EditorViewModel editor, _) = Editor();
        SpriteEditorViewModel sheet = editor.SpriteEditor;
        editor.OpenSpriteEditor(Coins);

        SpriteSlice drawn = sheet.Add(120, -4, 20, 12)!.Value;
        Assert.Equal((120, 0, 8, 8), (drawn.X, drawn.Y, drawn.Width, drawn.Height));
        Assert.Equal(drawn.Id, sheet.Picked!.Value.Id);
        Assert.Null(sheet.Add(200, 0, 4, 4));
        Assert.Null(sheet.Add(10, 10, 0, 4));
        SpriteSlice flipped = sheet.Add(30, 30, -10, -6)!.Value;
        Assert.Equal((20, 24, 10, 6), (flipped.X, flipped.Y, flipped.Width, flipped.Height));

        Assert.False(sheet.Change(flipped with { Name = drawn.Name }));
        Assert.Equal($"another slice is called {drawn.Name}", sheet.Note);
        Assert.True(sheet.Change(flipped with { Width = 500, Border = new Vector4(30, 1, 30, 9) }));
        SpriteSlice wide = sheet.Slices[1];
        Assert.Equal((108, new Vector4(30, 1, 30, 5)), (wide.Width, wide.Border));
        Assert.False(sheet.Change(wide with { Name = "  " }));
        Assert.Equal(wide.Name, sheet.Slices[1].Name);
        Assert.False(sheet.Change(new SpriteSlice(12345, "stranger", 0, 0, 4, 4, Vector2.Zero, Vector4.Zero)));

        Assert.Equal(drawn.Id, sheet.At(121, 1)!.Value.Id);
        Assert.Equal(wide.Id, sheet.At(21, 25)!.Value.Id);
        Assert.Null(sheet.At(2, 2));

        // Held, a drag's changes are one edit.
        int before = Count(sheet);
        sheet.Pick(wide.Id);
        sheet.Hold();
        sheet.Change(wide with { X = 22 });
        sheet.Change(wide with { X = 24 });
        sheet.Release();
        Assert.Equal(24, sheet.Slices[1].X);
        sheet.Undo();
        Assert.Equal(20, sheet.Slices[1].X);
        sheet.Redo();
        Assert.Equal(24, sheet.Slices[1].X);

        // Held and let go of having changed nothing leaves nothing to take back.
        Assert.False(sheet.CanRedo);
        sheet.Hold();
        sheet.Release();
        sheet.Undo();
        Assert.Equal(20, sheet.Slices[1].X);

        sheet.Remove();
        Assert.Single(sheet.Slices);
        Assert.Null(sheet.Picked);
        sheet.Undo();
        Assert.Equal(2, sheet.Slices.Count);

        sheet.Revert.Execute();
        Assert.Empty(sheet.Slices);
        Assert.False(sheet.Changed);
        sheet.Undo();
        Assert.Equal(2, sheet.Slices.Count);
        Assert.True(before > 0);

        static int Count(SpriteEditorViewModel sheet) => sheet.Slices.Count;
    }

    /// <summary>
    /// A point of a slice as its pivot: up being up, kept to one of the nine places near one; and
    /// where a pivot is in the image.
    /// </summary>
    [Fact]
    public void APivotIsAPointOfItsSlice()
    {
        var slice = new SpriteSlice(1, "a", 10, 20, 40, 20, Vector2.Zero, Vector4.Zero);
        Assert.Equal(new Vector2(-0.5f, 0.5f), SpriteEditorViewModel.PivotAt(slice, 11, 21, 3));
        Assert.Equal(new Vector2(0.25f, -0.25f), SpriteEditorViewModel.PivotAt(slice, 40, 35, 3));
        Assert.Equal(new Vector2(0f, -0.5f), SpriteEditorViewModel.PivotAt(slice, 30, 39, 3));
        Assert.Equal(new Vector2(30, 30), SpriteEditorViewModel.PivotPoint(slice));
        Assert.Equal(new Vector2(10, 40), SpriteEditorViewModel.PivotPoint(slice with { Pivot = new Vector2(-0.5f, -0.5f) }));
    }

    /// <summary>
    /// Apply writes the slices into the image's sidecar, the image Multiple, and the world draws
    /// them: a sprite made of a slice is its size, stays on it as the image is cut again and applied,
    /// and draws the whole image once the image is Single again.
    /// </summary>
    [Fact]
    public void ApplyWritesTheSlicesAndTheWorldDrawsThem()
    {
        (EditorViewModel editor, World world) = Editor();
        SpriteEditorViewModel sheet = editor.SpriteEditor;
        editor.OpenSpriteEditor(Coins);
        sheet.Kind = SliceKind.Automatic;
        sheet.Slice();
        string? applied = null;
        sheet.Applied += path => applied = path;

        Assert.True(sheet.Save());
        Assert.Equal(Coins, applied);
        Assert.False(sheet.Changed);
        Assert.False(sheet.Save(), "nothing to write");
        SpriteSheet written = AssetDatabase.Open(Assets).SpritesOf(Coins);
        Assert.Equal((SpriteMode.Multiple, 128, 64, 6), (written.Mode, written.Width, written.Height, written.Slices.Count));
        Assert.Equal(sheet.Slices, written.Slices);
        Assert.NotNull(editor.Textures.SheetOf(Coins));

        SpriteSlice third = sheet.Slices[2];
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Drawing(Coins, third), null));
        editor.Refresh();
        editor.Show();
        ulong sprite = editor.Hierarchy.SelectedId;
        Assert.True(Vector2.Distance(new Vector2(0.2f, 0.2f), world.SpriteSize(sprite)!.Value) < 1e-5f, "twenty pixels at a hundred a unit");
        Assert.Equal(third.Name, editor.Hierarchy.LabelOf(sprite));

        // Cut again around it: it stays on its slice, now the size it is cut.
        sheet.Pick(third.Id);
        sheet.Change(third with { Width = 30, Height = 24 });
        sheet.Save();
        Assert.True(Vector2.Distance(new Vector2(0.3f, 0.24f), world.SpriteSize(sprite)!.Value) < 1e-5f, "the size it is cut, at a hundred pixels a unit");

        // Single again: the whole image.
        var import = new ImportViewModel(editor.Project.Database, Coins, AssetFlavor.Image, editor.Textures);
        import.SpriteMode = SpriteMode.Single;
        Assert.True(import.Save());
        Assert.DoesNotContain("slices", editor.Textures.SheetOf(Coins), StringComparison.Ordinal);
        Assert.DoesNotContain("slice", world.ChoicesIn(sprite, world.ComponentByName("Sprite")!.Value)["image"], StringComparison.Ordinal);
        Assert.Equal(6, editor.Project.Database.SpritesOf(Coins).Slices.Count);

        // Fifty pixels a unit, as the world is told it; nothing taken at or below zero.
        import.PixelsPerUnit = 50;
        import.PixelsPerUnit = 0;
        import.PixelsPerUnit = float.NaN;
        Assert.True(import.Save());
        Assert.Equal(50f, editor.Project.Database.SpritesOf(Coins).PixelsPerUnit);
        Assert.Contains("\"pixelsPerUnit\":50", editor.Textures.SheetOf(Coins), StringComparison.Ordinal);

        // Put back by Revert.
        import.PixelsPerUnit = 25;
        import.Restore();
        Assert.Equal(50f, import.PixelsPerUnit);
        Assert.False(import.Changed);
    }

    /// <summary>
    /// A slice's tile shape, in the Sprite Editor's Shape mode: Traced round what of its art shows,
    /// Drawn starting from that, its corners moved snapped to its pixels and kept inside it, added on a
    /// line and taken out, a box round its art, each one edit; kept inside the slice as it is cut
    /// smaller; and written by Apply, the world told it. Edit Shape opens it there from the Tile
    /// Palette, and the palette's writing reads it again.
    /// </summary>
    [Fact]
    public void ASlicesTileShapeIsTracedDrawnAndDragged()
    {
        (EditorViewModel editor, _) = Editor();
        SpriteEditorViewModel sheet = editor.SpriteEditor;
        editor.OpenSpriteEditor(Coins);
        sheet.CellSize = new Vector2(32, 32);
        sheet.Slice();
        SpriteSlice coin = sheet.Slices[0];
        Assert.True(editor.EditSliceShape(Coins, coin.Id));
        Assert.Equal((SpriteEditorMode.Shape, coin.Id), (sheet.Mode, sheet.Picked!.Value.Id));
        Assert.Equal([TileShapes.Whole(coin)], sheet.ShapeOf(coin));

        // Traced: round the coin, a square of twenty from six in, its corners from the top left down.
        Assert.True(sheet.SetShape(TileShapeKind.Traced));
        Assert.Equal(TileShape.Traced(), sheet.Picked!.Value.Shape);
        Vector2[] round = [new(6, 26), new(26, 26), new(26, 6), new(6, 6)];
        Assert.Equal(round, Assert.Single(sheet.ShapeOf(sheet.Picked!.Value)));
        Assert.True(sheet.SetSmoothing(0.5f));
        Assert.False(sheet.SetSmoothing(0.5f));
        Assert.True(sheet.SetSmoothing(-3f));
        Assert.Equal(TileShape.Traced(0f), sheet.Picked!.Value.Shape);

        // Drawn from the trace; a corner moved to the nearest pixel inside it, added and taken out.
        Assert.True(sheet.SetShape(TileShapeKind.Drawn));
        Assert.Equal(TileShape.Drawn([round]), sheet.Picked!.Value.Shape);
        Assert.True(sheet.MoveCorner(0, 0, new Vector2(3.4f, 30.6f)));
        Assert.Equal(new Vector2(3, 31), sheet.Picked!.Value.Shape.Shapes[0][0]);
        Assert.True(sheet.MoveCorner(0, 1, new Vector2(40f, -5f)));
        Assert.Equal(new Vector2(32, 0), sheet.Picked!.Value.Shape.Shapes[0][1]);
        Assert.True(sheet.AddCorner(0, 0, new Vector2(16f, 31f)));
        Assert.Equal(5, sheet.Picked!.Value.Shape.Shapes[0].Count);
        Assert.Equal(new Vector2(16, 31), sheet.Picked!.Value.Shape.Shapes[0][1]);
        Assert.True(sheet.RemoveCorner(0, 1));
        Assert.True(sheet.RemoveCorner(0, 1));
        Assert.False(sheet.RemoveCorner(0, 1), "three corners kept");
        Assert.Contains("three corners", sheet.Note, StringComparison.Ordinal);
        Assert.False(sheet.MoveCorner(3, 0, Vector2.Zero), "no such shape");

        // Box: round what of the art shows. Taken back one edit at a time.
        Assert.True(sheet.BoxShape());
        Vector2[] box = [new(6, 6), new(26, 6), new(26, 26), new(6, 26)];
        Assert.Equal(TileShape.Drawn([box]), sheet.Picked!.Value.Shape);
        sheet.Undo();
        Assert.Equal(3, sheet.Picked!.Value.Shape.Shapes[0].Count);
        sheet.Redo();

        // Cut smaller, its corners stay inside it.
        Assert.True(sheet.Change(sheet.Picked!.Value with { Width = 20, Height = 16 }));
        Assert.Equal([new(6, 6), new(20, 6), new(20, 16), new(6, 16)], sheet.Picked!.Value.Shape.Shapes[0]);
        sheet.Undo();

        // Applied: written into the sidecar and told to the world.
        Assert.True(sheet.Save());
        Assert.Equal(TileShape.Drawn([box]), AssetDatabase.Open(Assets).SpritesOf(Coins).Slice(coin.Id)!.Value.Shape);
        Assert.Contains("\"shape\":{\"drawn\":[[[6,6],[26,6],[26,26],[6,26]]]}", editor.Textures.SheetOf(Coins), StringComparison.Ordinal);

        // The Tile Palette's own writing read again by the Sprite Editor, with nothing of its own to apply.
        editor.TilePainting.SetBrush(TileBrush.Of(new Tile(coin.Id)));
        editor.TilePalette.Follow(Coins);
        Assert.Equal(TileShapeKind.Drawn, editor.TilePalette.ShapeKind);
        Assert.True(editor.TilePalette.SetShape(TileShapeKind.Traced));
        Assert.Equal(TileShape.Traced(), sheet.Picked!.Value.Shape);
        Assert.False(sheet.Changed);
        Assert.Equal(round, Assert.Single(editor.TilePalette.ShapeOf(sheet.Picked!.Value)));
        Assert.Equal(coin.Id, editor.TilePalette.ShapeSlice!.Value.Id);
    }

    /// <summary>
    /// The import inspector: Sprite Mode only for a Sprite, written with the rest by Apply, put back
    /// by Revert, and the slices kept whichever it is.
    /// </summary>
    [Fact]
    public void SpriteModeIsAnImportSetting()
    {
        (EditorViewModel editor, _) = Editor(SpriteMode.Single);
        var import = new ImportViewModel(editor.Project.Database, Coins, AssetFlavor.Image, editor.Textures);
        Assert.True(import.ShowsSpriteMode);
        Assert.Equal(SpriteMode.Single, import.SpriteMode);
        Assert.Equal([SpriteMode.Single, SpriteMode.Multiple], ImportViewModel.SpriteModeOptions);

        import.SpriteMode = SpriteMode.Multiple;
        Assert.True(import.Changed);
        import.Revert.Execute();
        Assert.Equal(SpriteMode.Single, import.SpriteMode);
        Assert.False(import.Changed);

        import.SpriteMode = SpriteMode.Multiple;
        Assert.True(import.Save());
        Assert.Equal(SpriteMode.Multiple, editor.Project.Database.SpritesOf(Coins).Mode);
        Assert.Equal(0, import.SliceCount);

        import.TextureType = ImportTextureType.Default;
        Assert.False(import.ShowsSpriteMode);
    }

    /// <summary>
    /// The Project panel: an image cut into slices has them beside it once it is opened, each picked
    /// showing the image's settings, never renamed, moved or deleted as a file is, and opened in the
    /// Sprite Editor by a double click; closed, what was picked of them goes with them.
    /// </summary>
    [Fact]
    public void TheProjectPanelShowsAnImagesSlicesBesideIt()
    {
        (EditorViewModel editor, _) = Editor();
        editor.OpenSpriteEditor(Coins);
        editor.SpriteEditor.Kind = SliceKind.Automatic;
        editor.SpriteEditor.Slice();
        editor.SpriteEditor.Save();
        editor.SpriteEditor.Close();
        Assert.Null(editor.SpriteEditor.Path);

        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/sprites")!);
        AssetEntryViewModel coins = Assert.IsType<AssetEntryViewModel>(Assert.Single(project.Contents));
        Assert.Equal(6, project.SlicesOf(coins).Count);
        Assert.False(project.IsUnfolded(coins));

        project.Unfold(coins, true);
        Assert.True(project.IsUnfolded(coins));
        Assert.Equal(7, project.Contents.Count);
        SliceEntryViewModel second = Assert.IsType<SliceEntryViewModel>(project.Contents[2]);
        Assert.Equal(("coins_1", "assets/sprites/coins.tga#" + second.Slice.IdText), (second.Name, second.Path));
        Assert.Same(coins, second.Image);
        Assert.Equal("coins_1, a slice of coins.tga, 20 by 20", second.Report);

        project.Click(second, false, false);
        Assert.Equal(Coins, Assert.IsType<ImportViewModel>(project.Inspected).Path);
        Assert.Equal("A slice is renamed in the Sprite Editor", project.WhyNotRenamed());
        Assert.False(project.AskDelete());
        Assert.NotNull(project.WhyNotDuplicated());
        Assert.False(project.CanMove(second, project.FolderAt("assets")!));
        Assert.Same(second, project.Contents[2]);

        project.Activate(second);
        Assert.Equal(Coins, editor.SpriteEditor.Path);
        Assert.Equal(second.Slice.Id, editor.SpriteEditor.Picked!.Value.Id);

        project.Unfold(coins, false);
        Assert.Single(project.Contents);
        Assert.Empty(project.PickedItems);

        // An image that is not a Sprite has none to show, and the world is told nothing of it.
        var plain = new ImportViewModel(project.Database, Coins, AssetFlavor.Image, editor.Textures) { TextureType = ImportTextureType.Default };
        plain.Save();
        Assert.Empty(project.SlicesOf(coins));
        Assert.Null(editor.Textures.SheetOf(Coins));
    }

    /// <summary>
    /// A click on a slot naming a slice shows it beside its image, the image unfolded for it, and picks
    /// nothing; a double-click picks the slice, showing its image's settings; a slice the image has
    /// not shows the image.
    /// </summary>
    [Fact]
    public void ASlotsSliceIsShownBesideItsImage()
    {
        (EditorViewModel editor, _) = Editor();
        editor.OpenSpriteEditor(Coins);
        editor.SpriteEditor.Kind = SliceKind.Automatic;
        editor.SpriteEditor.Slice();
        editor.SpriteEditor.Save();
        editor.SpriteEditor.Close();

        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets")!);
        AssetEntryViewModel coins = Assert.IsType<AssetEntryViewModel>(project.FolderAt("assets/sprites")!.Files.Single());
        SpriteSlice third = project.SlicesOf(coins)[2];

        Assert.True(project.Ping(Coins, third.Id));
        Assert.Equal("assets/sprites", project.Open.Path);
        Assert.True(project.IsUnfolded(coins));
        SliceEntryViewModel pinged = Assert.IsType<SliceEntryViewModel>(project.Pinged);
        Assert.Equal(third.Id, pinged.Slice.Id);
        Assert.Contains(pinged, project.Contents);
        Assert.Empty(project.PickedItems);

        Assert.True(project.Ping(Coins, 0x1234_5678_9abc_def0));
        Assert.Same(coins, project.Pinged);

        Assert.True(project.Locate(Coins, third.Id));
        Assert.Same(project.Pinged, Assert.Single(project.PickedItems));
        Assert.Equal(Coins, Assert.IsType<ImportViewModel>(project.Inspected).Path);
    }

    /// <summary>
    /// A sprite's Image slot names a slice after its image's path, as the engine keeps it by its
    /// identity; a sprite drawing one is placed by its pivot, which the Pivot row shows and does not
    /// change.
    /// </summary>
    [Fact]
    public void ASpritesImageSlotNamesASlice()
    {
        const ulong id = 0x0123_4567_89ab_cdef;
        string key = SpriteImageRow.KeyOf(Coins, id);
        Assert.Equal($"{Coins}#slice=0123456789abcdef", key);
        Assert.Equal((Coins, (ulong?)id), SpriteImageRow.Split(key));
        Assert.Equal((Coins, (ulong?)null), SpriteImageRow.Split(Coins));
        Assert.Equal(("models/a.gltf#Texture0", (ulong?)null), SpriteImageRow.Split("models/a.gltf#Texture0"));
        Assert.Equal($$"""{"image":"{{Coins}}","slice":"0123456789abcdef"}""", SpriteImageRow.ValueOf(key));
        Assert.Equal(key, SpriteImageRow.KeyOf(SpriteImageRow.ValueOf(key)));
        Assert.Equal(Coins, SpriteImageRow.KeyOf($$"""{"image":"{{Coins}}","slice":"7"}"""));

        var slice = new SpriteSlice(id, "gold", 0, 0, 8, 8, Vector2.Zero, Vector4.Zero);
        NewEntity made = NewEntity.Drawing(Coins, slice, new Vector3(1, 2, 0));
        Assert.Equal(("gold", SpriteImageRow.ValueOf(key), new Vector3(1, 2, 0), true), (made.Name, made.Image, made.Position, made.Dropped));
        Assert.Equal("coins", NewEntity.Drawing(Coins, slice with { Name = string.Empty }).Name);

        (EditorViewModel editor, World world) = Editor();
        editor.OpenSpriteEditor(Coins);
        editor.SpriteEditor.Kind = SliceKind.Automatic;
        editor.SpriteEditor.NewPivot = new Vector2(0f, -0.5f);
        editor.SpriteEditor.Slice();
        editor.SpriteEditor.Save();
        SpriteSlice first = editor.SpriteEditor.Slices[0];

        editor.SceneActions.DrawInScene(new Vector2(200, 150), new Vector2(400, 300), Coins, first);
        editor.Refresh();
        editor.Show();
        ulong sprite = editor.Hierarchy.SelectedId;
        editor.Select(sprite);
        editor.Refresh();
        editor.Show();

        InspectorSection section = Assert.Single(editor.Inspector.Sections, section => section.Title == "Sprite");
        var image = (SpriteImageRow)section.Rows![0];
        Assert.Equal((SpriteImageRow.KeyOf(Coins, first.Id), Coins, (ulong?)first.Id), (image.Key, image.Image, image.Slice));
        var pivot = (PivotRow)section.Rows![6];
        Assert.True(pivot.FromSlice);
        Assert.Equal("Bottom", pivot.Place);
        int before = editor.History.Count;
        pivot.Use("Top Left");
        Assert.Equal(before, editor.History.Count);

        // The whole image again: its own pivot.
        image.Set(Coins);
        editor.Refresh();
        editor.Show();
        section = Assert.Single(editor.Inspector.Sections, section => section.Title == "Sprite");
        Assert.False(((PivotRow)section.Rows![6]).FromSlice);
        Assert.Null(((SpriteImageRow)section.Rows![0]).Slice);
        Assert.DoesNotContain("slice", world.ChoicesIn(sprite, world.ComponentByName("Sprite")!.Value)["image"], StringComparison.Ordinal);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
