using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A model's parts in the Project panel, as the editor shows them: unfolded by the arrow on its tile,
/// each part a tile of its own with an icon the atlas bakes big, picked into the model's Inspector
/// with its section first, and a clip dragged onto a controller's state; and the Skeleton slot of a
/// model's clips, whose bones are listed against the model picked.
/// </summary>
public sealed partial class PanelsTests
{
    private const string DoorController = """
        { "abyssController": 1, "layers": [ { "name": "Base", "states": [ { "name": "Opening" } ] } ] }
        """;

    /// <summary>
    /// The door and a twin of it, imported, with a controller of one state; the Project panel open on
    /// the models.
    /// </summary>
    private static (EditorViewModel Editor, Panels Panels) Doors(World world, GuiRuntime gui, Folders folder)
    {
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "door.gltf"));
        File.Copy(SampleDoor(), Path.Combine(folder.Root, "models", "twin.gltf"));
        File.WriteAllText(Path.Combine(folder.Root, "animators", "door.controller"), DoorController);

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts"]);
        var panels = new Panels(editor) { BottomShare = 0.6f };
        editor.Project.OpenFolder(editor.Project.FolderAt("assets/models")!);
        editor.Models.Finish();
        editor.Show();
        Settle(gui, panels);
        return (editor, panels);
    }

    /// <summary>
    /// The door's arrow unfolds it: a tile for each mesh, material, clip and its skeleton after it. Its
    /// material Wood picked shows the door's Inspector with Wood first, its color among what the model
    /// says of it; its skeleton picked, its tree first; and the arrow again folds them away.
    /// </summary>
    [Fact]
    public void AModelsArrowUnfoldsItsPartsAndOnePickedIsFirstInTheInspector()
    {
        using var folder = new Folders("models/", "animators/");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Doors(world, gui, folder);

        Assert.Null(panels.PlaceOfProjectItem("assets/models/door.gltf#Clip:Open"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfProjectItem("assets/models/door.gltf:fold"))));
        Settle(gui, panels);
        Assert.True(editor.Project.IsUnfolded(editor.Project.Entries.Single(entry => entry.Path == "assets/models/door.gltf")));
        foreach (string part in new[] { "Mesh:Mesh0/Primitive0", "Mesh:Mesh1/Primitive0", "Material:Material0", "Material:Material1", "Clip:Open", "Clip:Close", "Skeleton:" })
        {
            Assert.NotNull(panels.PlaceOfProjectItem($"assets/models/door.gltf#{part}"));
        }

        ClickOn(gui, panels, "assets/models/door.gltf#Material:Material1");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Assert.Equal((ModelPartKind.Material, "Material1"), import.Focused);
        Settle(gui, panels);
        Assert.NotNull(panels.PlaceOfInspectorItem("part-color"));
        Assert.Null(panels.PlaceOfInspectorItem("part-node:0"));

        ClickOn(gui, panels, "assets/models/door.gltf#Skeleton:");
        Settle(gui, panels);
        Assert.Equal((ModelPartKind.Skeleton, string.Empty), Assert.IsType<ImportViewModel>(editor.Inspector.File).Focused);
        Assert.NotNull(panels.PlaceOfInspectorItem("part-node:0"));
        Assert.NotNull(panels.PlaceOfInspectorItem("part-node:3"));
        Assert.Null(panels.PlaceOfInspectorItem("part-color"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfProjectItem("assets/models/door.gltf:fold"))));
        Settle(gui, panels);
        Assert.Null(panels.PlaceOfProjectItem("assets/models/door.gltf#Clip:Open"));
    }

    /// <summary>
    /// The door's clip Open, unfolded beside it, dragged onto the Inspector's Clip slot of a controller's
    /// state, picked in the Animator panel: the state plays it.
    /// </summary>
    [Fact]
    public void AModelsClipIsDraggedOntoAStatesClipSlot()
    {
        using var folder = new Folders("models/", "animators/");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Doors(world, gui, folder);

        editor.Project.Unfold(editor.Project.Entries.Single(entry => entry.Path == "assets/models/door.gltf"), true);
        editor.Animator.FollowFile("animators/door.controller");
        panels.Show(Panels.Animator);
        Settle(gui, panels);
        Click(gui, panels, AnimatorItem(panels, "state:0"));
        ControllerStateViewModel state = Assert.IsType<ControllerStateViewModel>(editor.Inspector.File);
        Assert.Equal(string.Empty, state.State?.Clip);

        panels.Show(Panels.Project);
        Settle(gui, panels);
        DragTo(gui, panels, Middle(panels, "assets/models/door.gltf#Clip:Open"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("clip-slot"))));
        Assert.Equal("models/door.gltf#Open", Assert.IsType<ControllerStateViewModel>(editor.Inspector.File).State?.Clip);
    }

    /// <summary>
    /// The door's Skeleton slot: its own at first; the twin picked from its list, each bone of Open,
    /// picked, listed against the twin's, where every one lands.
    /// </summary>
    [Fact]
    public void AModelsClipsSkeletonIsPickedAndTheirBonesListedAgainstIt()
    {
        using var folder = new Folders("models/", "animators/");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Doors(world, gui, folder);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ImportViewModel import = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        ShowModelTab(gui, panels, "Animation");
        Assert.Null(import.Skeleton);
        Click(gui, panels, Center(Reveal(gui, panels, "skeleton:pick")));
        Assert.Null(panels.PlaceOfInspectorItem("skeleton:models/door.gltf"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("skeleton:models/twin.gltf"))));
        Settle(gui, panels);
        Assert.Equal("models/twin.gltf", import.Skeleton);
        Assert.True(import.Changed);

        Click(gui, panels, Center(Reveal(gui, panels, "clip:Open")));
        Assert.Equal("Open", import.Timeline.Clip?.Name);
        Click(gui, panels, Center(Reveal(gui, panels, "clip-bones")));
        Settle(gui, panels);
        Assert.All(import.BonesOf("Open"), bone => Assert.NotNull(bone.LandsOn));
        Reveal(gui, panels, $"bone:{import.BonesOf("Open")[0].Bone}");
    }

    /// <summary>
    /// The door and its twin picked with Ctrl+click: one inspector of both, headed 2 models; the door
    /// picked as their Skeleton from its slot, the twin's clips for the door and the door its own, shown
    /// as the door; Loop ticked for every clip of both.
    /// </summary>
    [Fact]
    public void SeveralModelsPickedAreEditedInOneInspector()
    {
        using var folder = new Folders("models/", "animators/");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Doors(world, gui, folder);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ClickAt(gui, panels, Middle(panels, "assets/models/twin.gltf"), GuiInputProbe.Shortcut);
        Settle(gui, panels);
        ModelImportsViewModel several = Assert.IsType<ModelImportsViewModel>(editor.Inspector.File);
        Assert.Equal(2, several.Count);
        Assert.NotNull(panels.PlaceOfInspectorItem("scale-factor"));
        ShowModelTab(gui, panels, "Materials");
        Assert.NotNull(panels.PlaceOfInspectorItem("extract-all"));
        ShowModelTab(gui, panels, "Animation");

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("skeleton:pick"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("skeleton:models/door.gltf"))));
        Settle(gui, panels);
        Assert.Equal("models/door.gltf", several.Files.Single(file => file.Path == "models/twin.gltf").Skeleton);
        Assert.Equal("models/door.gltf", several.Skeleton);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("loop-all"))));
        Settle(gui, panels);
        Assert.True(several.ClipsLoop);
        Assert.All(several.Files, file => Assert.True(file.Loops("Open") && file.Loops("Close")));
        Assert.True(several.Changed);
    }

    /// <summary>
    /// A model's settings are three tabs, Model first: its Scale Factor on Model, its clips on
    /// Animation, its Extract Materials on Materials, each on its own alone; the tab picked is kept
    /// for the next model picked; and Apply stays between the settings and the picture, where it
    /// was, however far the settings are scrolled.
    /// </summary>
    [Fact]
    public void AModelsSettingsAreTabbedAndApplyStaysInSight()
    {
        using var folder = new Folders("models/", "animators/");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Doors(world, gui, folder);

        ClickOn(gui, panels, "assets/models/door.gltf");
        Assert.IsType<ImportViewModel>(editor.Inspector.File);
        Settle(gui, panels);
        Assert.Equal(Panels.ModelTab.Model, panels.ShownModelTab);
        Assert.NotNull(panels.PlaceOfInspectorItem("scale-factor"));
        Assert.Null(panels.PlaceOfInspectorItem("clip:Open"));
        Assert.Null(panels.PlaceOfInspectorItem("extract"));

        var apply = Assert.NotNull(panels.PlaceOfInspectorItem("apply-row"));
        var settings = Assert.NotNull(panels.PlaceOfInspectorItem("settings"));
        var pane = Assert.NotNull(panels.PlaceOfInspectorItem("preview-pane"));
        Assert.InRange(apply.Min.Y, settings.Max.Y - 1f, pane.Min.Y);
        Assert.InRange(apply.Max.Y, settings.Max.Y, pane.Min.Y + 1f);
        Reveal(gui, panels, "blend-shape-normals");
        Assert.Equal(apply, panels.PlaceOfInspectorItem("apply-row"));

        ShowModelTab(gui, panels, "Animation");
        Assert.NotNull(panels.PlaceOfInspectorItem("clip:Open"));
        Assert.Null(panels.PlaceOfInspectorItem("scale-factor"));
        Assert.Equal(apply, panels.PlaceOfInspectorItem("apply-row"));

        ShowModelTab(gui, panels, "Materials");
        Assert.NotNull(panels.PlaceOfInspectorItem("extract"));
        Assert.Null(panels.PlaceOfInspectorItem("clip:Open"));

        ClickOn(gui, panels, "assets/models/twin.gltf");
        Settle(gui, panels);
        Settle(gui, panels);
        Assert.Equal("models/twin.gltf", Assert.IsType<ImportViewModel>(editor.Inspector.File).Path);
        Assert.Equal(Panels.ModelTab.Materials, panels.ShownModelTab);
        Assert.NotNull(panels.PlaceOfInspectorItem("extract"));
        Assert.Null(panels.PlaceOfInspectorItem("scale-factor"));
    }

    /// <summary>
    /// The door's Scale Factor changed and the twin clicked: the question is up over the twin; Cancel
    /// shows the door again with its change, and Revert, after the twin is clicked again, lets it go.
    /// Changed again and left, Enter applies it.
    /// </summary>
    [Fact]
    public void LeavingSettingsNotAppliedAsksAboutThem()
    {
        using var folder = new Folders("models/", "animators/");
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Doors(world, gui, folder);

        ClickOn(gui, panels, "assets/models/door.gltf");
        ImportViewModel door = Assert.IsType<ImportViewModel>(editor.Inspector.File);
        door.ScaleFactor = 2f;
        Settle(gui, panels);
        Assert.False(panels.ApplyShown);

        ClickOn(gui, panels, "assets/models/twin.gltf");
        Assert.True(panels.ApplyShown);
        Assert.Equal("models/twin.gltf", Assert.IsType<ImportViewModel>(editor.Inspector.File).Path);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfApplyButton("cancel"))));
        Settle(gui, panels);
        Assert.False(panels.ApplyShown);
        Assert.Same(door, editor.Inspector.File);
        Assert.True(door.Changed);

        ClickOn(gui, panels, "assets/models/twin.gltf");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfApplyButton("revert"))));
        Settle(gui, panels);
        Assert.Null(editor.Questions.ApplyQuestion);
        Assert.Equal(1f, AssetDatabase.Open(folder.Root).SettingsOf("models/door.gltf").ScaleFactor);

        ClickOn(gui, panels, "assets/models/door.gltf");
        Assert.IsType<ImportViewModel>(editor.Inspector.File).ScaleFactor = 3f;
        ClickOn(gui, panels, "assets/models/twin.gltf");
        Assert.True(panels.ApplyShown);
        Keys(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Null(editor.Questions.ApplyQuestion);
        Assert.Equal(3f, AssetDatabase.Open(folder.Root).SettingsOf("models/door.gltf").ScaleFactor);
    }

    /// <summary>Each kind of a model's part has a tile icon the atlas bakes big.</summary>
    [Fact]
    public void EveryKindOfModelPartsTileIconIsBakedBig()
    {
        Assert.All(new[] { Icons.Cube, Icons.Sphere, Icons.FilmStrip, Icons.Bone }, icon => Assert.Contains(icon, Icons.Large));
    }
}
