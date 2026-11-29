using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Images and slices dragged together: made into a sprite that plays them - a clip of them in the
/// natural order of their names and a controller playing it, made beside the first image with no
/// name to type, and the sprite's Animator naming the controller. And clip files in the Project
/// panel, the Inspector and a controller's clip slot, and an image's slices named afresh as it is
/// cut again.
/// </summary>
public sealed class SpriteAnimationTests : IDisposable
{
    private const string Coins = "sprites/coins.tga";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-sprite-clips-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public SpriteAnimationTests()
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

    /// <summary>An editor on a world of the game's and a scene, its project the game's folders, the image a Sprite cut into its six coins.</summary>
    private (EditorViewModel Editor, World World, SceneId Scene) Editor()
    {
        var database = AssetDatabase.Open(Assets);
        database.Set(Coins, database.SettingsOf(Coins) with { TextureType = ImportTextureType.Sprite });
        database.SetSprites(Coins, new SpriteSheet(SpriteMode.Multiple, 0, 0, []));

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.OpenSpriteEditor(Coins);
        editor.SpriteEditor.Kind = SliceKind.Automatic;
        editor.SpriteEditor.Slice();
        editor.SpriteEditor.Save();
        editor.Refresh();
        editor.Show();
        return (editor, world, scene);
    }

    /// <summary>
    /// Names are put in the order a person reads them, a number in one by the number it is; a clip of
    /// frames is named after the first image, a number at its end left off.
    /// </summary>
    [Fact]
    public void FramesAreOrderedAsTheirNamesReadAndTheClipNamedAfterTheFirst()
    {
        string[] names = ["walk_10", "Walk_2", "walk_1", "walk", "walk_02", "run_3", "walk_1b"];
        Assert.Equal(["run_3", "walk", "walk_1", "walk_1b", "Walk_2", "walk_02", "walk_10"], names.Order(Comparer<string>.Create(SpriteAnimation.Natural)));
        Assert.True(SpriteAnimation.Natural("a9", "a10") < 0);
        Assert.True(SpriteAnimation.Natural("a10", "a9") > 0);
        Assert.True(SpriteAnimation.Natural("b", "a10") > 0);
        Assert.Equal(0, SpriteAnimation.Natural("x", "x"));
        Assert.True(SpriteAnimation.Natural(null, "x") < 0 && SpriteAnimation.Natural("x", null) > 0);
        Assert.True(SpriteAnimation.Natural("a", "A") != 0, "two the same but for case still have an order");

        Assert.Equal("walk", SpriteAnimation.NameOf("sprites/walk_0.png"));
        Assert.Equal("walk", SpriteAnimation.NameOf("walk-12.png"));
        Assert.Equal("frames_angle", SpriteAnimation.NameOf("sprites/frames_angle.png"));
        Assert.Equal("0", SpriteAnimation.NameOf("7/0.png"));

        var slice = new SpriteSlice(1, "coins_3", 0, 0, 4, 4, Vector2.Zero, Vector4.Zero);
        Assert.Equal("coins_3", new DraggedFrame(Coins, slice).Name);
        Assert.Equal("coins", new DraggedFrame(Coins, null).Name);
        Assert.Equal("coins", new DraggedFrame(Coins, slice with { Name = string.Empty }).Name);
        Assert.Equal(["a_2", "a_10"], SpriteAnimation.Ordered([new DraggedFrame("x/a_10.png", null), new DraggedFrame("x/a_2.png", null)]).Select(frame => frame.Name));
    }

    /// <summary>
    /// Slices dropped together on the Scene panel make a sprite showing the first, named after it,
    /// whose Animator names a controller playing a clip of them all, both made beside the image:
    /// frames a sample apart at twelve a second, looping, in the order of their names whatever order
    /// they were dragged in. Again, the files are numbered; an undo takes the sprite and leaves them.
    /// </summary>
    [Fact]
    public void SlicesDroppedTogetherMakeASpriteThatPlaysThem()
    {
        (EditorViewModel editor, World world, SceneId scene) = Editor();
        IReadOnlyList<SpriteSlice> slices = editor.SpriteEditor.Slices;
        Assert.Equal(6, slices.Count);
        DraggedFrame[] dragged = [.. slices.Reverse().Select(slice => new DraggedFrame(Coins, slice))];

        Assert.True(editor.SceneActions.AnimateInScene(new Vector2(200, 150), new Vector2(400, 300), dragged));
        editor.Refresh();
        editor.Show();

        AssetDatabase database = editor.Project.Database;
        AnimationClipDocument clip = AnimationClipDocument.Parse(File.ReadAllText(Path.Combine(Assets, "sprites", "coins.anim")));
        Assert.Equal((12f, true), (clip.Samples, clip.Loop));
        Assert.Equal(slices.Select(slice => (ulong?)slice.Id), clip.Frames.Select(frame => frame.Slice));
        Assert.Equal(Enumerable.Range(0, 6).Select(at => at / 12f), clip.Frames.Select(frame => frame.Time));
        Assert.All(clip.Frames, frame => Assert.Equal((Coins, database.IdOf(Coins)), (frame.Image, frame.Guid)));
        Assert.True(database.IdOf("sprites/coins.anim").Known);

        ControllerDocument controller = ControllerDocument.Parse(File.ReadAllText(Path.Combine(Assets, "sprites", "coins.controller")));
        ControllerState state = Assert.Single(Assert.Single(controller.Layers).States);
        Assert.Equal(("coins", "sprites/coins.anim", database.IdOf("sprites/coins.anim")), (state.Name, state.Clip, state.Model));
        AssetGuid controllerId = database.IdOf("sprites/coins.controller");
        Assert.True(controllerId.Known);

        // The sprite, named after the first slice, showing it, its Animator naming the controller.
        ulong sprite = editor.Hierarchy.SelectedId;
        Assert.Equal("coins_0", world.EntityName(sprite));
        Assert.Contains(world.ComponentByName("Animator")!.Value, world.ComponentsOf(sprite));
        SceneEntity saved = Assert.Single(SceneFile.Capture(world, scene).Document.Entities);
        SceneField named = Assert.Single(Assert.Single(saved.Components, component => component.Name == "Animator").Fields, field => field.Name == "controller");
        Assert.Equal((FieldAsset.Controller, controllerId), (named.Reference!.Kind, named.Reference.Guid));
        Assert.Contains(slices[0].IdText, world.ChoicesIn(sprite, world.ComponentByName("Sprite")!.Value)["image"], StringComparison.Ordinal);

        // Listed in the Project panel, and offered to a controller's state beside models' clips.
        Assert.Contains("sprites/coins.anim", editor.Project.AnimationClips);
        Assert.Contains("sprites/coins.controller", editor.Project.Controllers);
        ClipChoice offered = Assert.Single(editor.Animator.Clips, choice => choice.Path == "sprites/coins.anim");
        Assert.Equal((database.IdOf("sprites/coins.anim"), "coins", "sprites/coins.anim"), (offered.Model, offered.Name, offered.ModelPath));

        // Again: the files numbered. An undo takes the sprite away and leaves what was written.
        Assert.True(editor.Animate(dragged, null));
        Assert.True(File.Exists(Path.Combine(Assets, "sprites", "coins1.anim")));
        Assert.True(File.Exists(Path.Combine(Assets, "sprites", "coins1.controller")));
        editor.Refresh();
        editor.Show();
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        editor.Refresh();
        editor.Show();
        Assert.Empty(SceneFile.Capture(world, scene).Document.Entities);
        Assert.True(File.Exists(Path.Combine(Assets, "sprites", "coins.anim")));

        // Nothing dropped is nothing made.
        Assert.False(editor.Animate([], null));
    }

    /// <summary>Whole images dragged together are a frame each, in the order of their names, the clip named after the first, a number at its end left off.</summary>
    [Fact]
    public void ImagesDroppedTogetherAreAFrameEach()
    {
        foreach (string name in new[] { "walk_10", "walk_2", "walk_1" })
        {
            SheetImage.Write(Path.Combine(Assets, "hero", name + ".tga"), 4, 4, (_, _) => [255, 255, 255, 255]);
        }

        (EditorViewModel editor, _, _) = Editor();
        DraggedFrame[] dragged = [.. new[] { "walk_10", "walk_2", "walk_1" }.Select(name => new DraggedFrame($"hero/{name}.tga", null))];
        Assert.True(editor.SceneActions.AnimateInScene(new Vector2(10, 10), new Vector2(400, 300), dragged));

        AnimationClipDocument clip = AnimationClipDocument.Parse(File.ReadAllText(Path.Combine(Assets, "hero", "walk.anim")));
        Assert.Equal(["hero/walk_1.tga", "hero/walk_2.tga", "hero/walk_10.tga"], clip.Frames.Select(frame => frame.Image));
        Assert.All(clip.Frames, frame => Assert.Null(frame.Slice));
        Assert.True(File.Exists(Path.Combine(Assets, "hero", "walk.controller")));
        editor.Refresh();
        editor.Show();
        Assert.Equal("walk_1", editor.Hierarchy.Selected?.Name);
    }

    /// <summary>
    /// A clip file is listed as one, made from the Create menu with nothing on it, and shown in the
    /// Inspector: how many frames, how long, how many samples a second and whether it loops; one
    /// that cannot be read says why.
    /// </summary>
    [Fact]
    public void AClipFileIsListedMadeAndInspected()
    {
        (EditorViewModel editor, _, _) = Editor();
        Assert.True(editor.Animate([.. editor.SpriteEditor.Slices.Take(3).Select(slice => new DraggedFrame(Coins, slice))], null));
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/sprites")!);
        AssetEntryViewModel clip = Assert.Single(project.Contents.OfType<AssetEntryViewModel>(), entry => entry.IsAnimationClip);
        Assert.Equal((AssetFlavor.AnimationClip, true), (clip.Flavor, clip.Usable));
        Assert.Equal(["AnimationClip", "Animation"], clip.Kinds);
        Assert.Equal("an animation clip: a controller's state plays it, and a sprite shows its frames", clip.Report);

        project.Click(clip, false, false);
        AnimationClipFileViewModel shown = Assert.IsType<AnimationClipFileViewModel>(project.Inspected);
        Assert.Equal(("Animation Clip", "3 frames", "0.25 s", "12", true, null), (shown.Kind, shown.Frames, shown.Length, shown.Samples, shown.Loops, shown.Problem));
        Assert.NotNull(shown.Address);
        project.Activate(clip);
        Assert.Same(clip, project.Picked);

        // From the Create menu: nothing on it yet, its name being typed.
        Assert.Null(project.Making.WhyNoAnimationClip);
        FileChange made = Assert.IsType<FileChange>(project.Making.NewAnimationClip());
        Assert.True(made.Done);
        Assert.Equal("assets/sprites/NewAnimation.anim", made.To);
        Assert.Equal(AnimationClipFiles.New, File.ReadAllText(Path.Combine(Assets, "sprites", "NewAnimation.anim")));
        Assert.NotNull(project.Renaming);

        File.WriteAllText(Path.Combine(Assets, "sprites", "NewAnimation.anim"), "not json");
        var broken = new AnimationClipFileViewModel("sprites/NewAnimation.anim", Path.Combine(Assets, "sprites", "NewAnimation.anim"));
        Assert.StartsWith("It is not JSON", broken.Problem, StringComparison.Ordinal);
        Assert.Equal((string.Empty, string.Empty, string.Empty, false), (broken.Frames, broken.Length, broken.Samples, broken.Loops));

        project.OpenFolder(project.FolderAt("scripts")!);
        Assert.NotNull(project.Making.WhyNoAnimationClip);
        Assert.Null(project.Making.NewAnimationClip());
    }

    /// <summary>
    /// A clip file saved is read again by the world; one that cannot be read is said in the log, the
    /// clip read before kept.
    /// </summary>
    [Fact]
    public void AClipFileSavedIsReadAgain()
    {
        (EditorViewModel editor, World world, _) = Editor();
        Assert.True(editor.Animate([.. editor.SpriteEditor.Slices.Take(2).Select(slice => new DraggedFrame(Coins, slice))], null));
        ClipId clip = world.LoadClip("sprites/coins.anim");
        string file = Path.Combine(Assets, "sprites", "coins.anim");

        LogReader reader = LogReader.FromNow();
        File.WriteAllText(file, AnimationClipFiles.New);
        editor.AnimationClipSaved("sprites/coins.anim");
        var said = new List<LogEntry>();
        reader.Read(said);
        // Its own file's warnings: the log is the process's, which tests running beside it write to too.
        Assert.DoesNotContain(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.Contains("coins.anim", StringComparison.Ordinal));

        File.WriteAllText(file, "not json");
        editor.AnimationClipSaved("sprites/coins.anim");
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("sprites/coins.anim could not be read again", StringComparison.Ordinal));
        Assert.Equal(AssetState.Loaded, world.StateOf(clip));
    }

    /// <summary>
    /// Cut again, an image's slices are named after it and their place in the cut, each keeping the
    /// identity of the slice it covers; one whose name was typed keeps that name.
    /// </summary>
    [Fact]
    public void ACutNamesItsSlicesAfreshByTheirPlace()
    {
        (EditorViewModel editor, _, _) = Editor();
        SpriteEditorViewModel sheet = editor.SpriteEditor;
        (sheet.Kind, sheet.CellSize) = (SliceKind.GridByCellSize, new Vector2(16, 16));
        sheet.Slice();
        Assert.Equal(sheet.Slices.Select((_, at) => $"coins_{at}"), sheet.Slices.Select(slice => slice.Name));

        // Cells four times the size: each keeps an identity it covers, and is named by its place now.
        ulong[] ids = [.. sheet.Slices.Select(slice => slice.Id)];
        sheet.CellSize = new Vector2(32, 32);
        sheet.Slice();
        Assert.Equal(["coins_0", "coins_1", "coins_2", "coins_3", "coins_4", "coins_5"], sheet.Slices.Select(slice => slice.Name));
        Assert.All(sheet.Slices, slice => Assert.Contains(slice.Id, ids));

        // A name typed is kept; the rest named by their place.
        Assert.True(sheet.Change(sheet.Slices[1] with { Name = "gold" }));
        Assert.True(sheet.Change(sheet.Slices[2] with { Name = "coins_x" }));
        sheet.Kind = SliceKind.Automatic;
        sheet.Slice();
        Assert.Equal(["coins_0", "gold", "coins_x", "coins_3", "coins_4", "coins_5"], sheet.Slices.Select(slice => slice.Name));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
