using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Several models picked in the Project panel, edited at once: their settings a dash where they
/// differ and changed in every one, applied and reverted together; the Skeleton given to a model and
/// the files of its clips at once, the model taking its own; Loop for every clip of each; and each
/// one's materials extracted.
/// </summary>
public sealed partial class ModelPartsTests
{
    /// <summary>The models picked together, by their paths under the assets, and what the inspector shows of them.</summary>
    private static ModelImportsViewModel Several(EditorViewModel editor, params string[] paths)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/models")!);
        project.Click(Entry(editor, paths[0]));
        foreach (string path in paths.Skip(1))
        {
            project.Click(Entry(editor, path), toggle: true);
        }

        ModelImportsViewModel several = Assert.IsType<ModelImportsViewModel>(project.Inspected);
        several.Poll();
        return several;
    }

    /// <summary>
    /// The door's Scale Factor 2 and the others' 1: a dash; 0.5 given, every one 0.5 and no dash,
    /// written by Apply, each imported again; Normals changed and reverted, every one back as its file
    /// says.
    /// </summary>
    [Fact]
    public void SeveralModelsSettingsAreEditedTogether()
    {
        (World _, EditorViewModel editor) = Project();
        ImportViewModel door = Inspector(editor, DoorModel);
        door.ScaleFactor = 2f;
        Assert.True(door.Save());
        editor.Models.Finish();
        editor.Show();

        ModelImportsViewModel several = Several(editor, DoorModel, Walk, Rig);
        Assert.Equal((3, "3 model importers"), (several.Count, several.Kind));
        Assert.Equal("door, walk, rig", several.NamesShown());
        Assert.True(several.Differs(ModelSetting.ScaleFactor));
        Assert.False(several.Differs(ModelSetting.Normals));
        Assert.False(several.Changed);

        several.ScaleFactor = 0.5f;
        Assert.False(several.Differs(ModelSetting.ScaleFactor));
        Assert.True(several.Changed);
        Assert.Empty(several.Note);
        Assert.Equal(3, several.Save());
        AssetDatabase read = AssetDatabase.Open(Assets);
        Assert.All(new[] { DoorModel, Walk, Rig }, path => Assert.Equal(0.5f, read.SettingsOf(path).ScaleFactor));
        Assert.All(new[] { DoorModel, Walk, Rig }, path => Assert.True(editor.Models.IsImporting(path), path));
        Assert.False(several.Changed);

        several.Normals = ImportNormals.Calculate;
        Assert.True(several.SmoothingApplies);
        Assert.True(several.Changed);
        several.Restore();
        Assert.False(several.Changed);
        Assert.Equal(ImportNormals.Import, several.Normals);
        Assert.All(several.Files, file => Assert.Equal(ImportNormals.Import, file.Normals));
    }

    /// <summary>
    /// The rig and the clip file picked together, the rig given as their Skeleton: the clip file's
    /// is the rig and the rig its own, shown as one Skeleton, not a dash; applied with nothing imported
    /// again; then the door picked with the clip file, the door's own and the clip file's the rig, a dash.
    /// </summary>
    [Fact]
    public void AModelAndTheFilesOfItsClipsAreGivenItsSkeletonTogether()
    {
        (World _, EditorViewModel editor) = Project();
        ModelImportsViewModel several = Several(editor, Rig, Walk);
        Assert.Null(several.Skeleton);
        Assert.Equal([DoorModel, Rig, Walk], several.SkeletonChoices);

        several.SetSkeleton(Rig);
        Assert.Equal(Rig, several.Files.Single(file => file.Path == Walk).Skeleton);
        Assert.Null(several.Files.Single(file => file.Path == Rig).Skeleton);
        Assert.Equal(Rig, several.Skeleton);
        Assert.False(several.Differs(ModelSetting.Skeleton));
        Assert.Equal(1, several.Save());
        Assert.False(editor.Models.IsImporting(Walk), "the import never reads it");
        Assert.False(editor.Models.IsImporting(Rig));
        AssetDatabase read = AssetDatabase.Open(Assets);
        Assert.Equal(read.IdOf(Rig), read.ClipsOf(Walk).Skeleton);
        Assert.False(read.ClipsOf(Rig).Skeleton.Known);

        several = Several(editor, DoorModel, Walk);
        Assert.True(several.Differs(ModelSetting.Skeleton));
    }

    /// <summary>
    /// The door and the clip file: none of their three clips loops; Loop ticked, Open, Close and Walk
    /// all loop, written by Apply; one unticked alone, a dash.
    /// </summary>
    [Fact]
    public void LoopIsTickedForEveryClipOfEach()
    {
        (World _, EditorViewModel editor) = Project();
        ModelImportsViewModel several = Several(editor, DoorModel, Walk);
        Assert.True(several.HasClips);
        Assert.Equal(3, several.ClipCount);
        Assert.False(several.ClipsLoop);
        Assert.False(several.ClipsLoopDiffer);

        several.ClipsLoop = true;
        Assert.True(several.ClipsLoop);
        Assert.Equal(2, several.Save());
        editor.Models.Finish();
        editor.Show();
        AssetDatabase read = AssetDatabase.Open(Assets);
        Assert.Equal(["Close", "Open"], read.ClipsOf(DoorModel).Looped.Order(StringComparer.Ordinal));
        Assert.Equal(["Walk"], read.ClipsOf(Walk).Looped);

        several = Several(editor, DoorModel, Walk);
        Assert.True(several.ClipsLoop);
        several.Files[0].SetLoop("Close", false);
        Assert.True(several.ClipsLoopDiffer);
        Assert.False(several.ClipsLoop);
    }

    /// <summary>
    /// The door and the clip file: Extract Materials writes the door's, the one with materials, beside
    /// it and gives them to it; the clip file, which has none, is passed over.
    /// </summary>
    [Fact]
    public void EachOnesMaterialsAreExtracted()
    {
        (World _, EditorViewModel editor) = Project();
        ModelImportsViewModel several = Several(editor, DoorModel, Walk);
        Assert.True(several.Extract.CanExecute(null));

        Assert.Equal(1, several.ExtractAll());
        Assert.Equal("the materials of 1 model written beside it", several.Note);
        string folder = Path.Combine(Assets, MaterialExtraction.FolderOf(DoorModel));
        Assert.Equal(["Stone.mat", "Wood.mat"], Directory.GetFiles(folder, "*.mat").Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(2, AssetDatabase.Open(Assets).MaterialsOf(DoorModel).Materials.Count);
        Assert.Empty(AssetDatabase.Open(Assets).MaterialsOf(Walk).Materials);
    }
}
