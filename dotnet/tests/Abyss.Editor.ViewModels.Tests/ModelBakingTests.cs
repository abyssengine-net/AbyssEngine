using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A model baked by the bakers its sidecar ticks it for, as the editor imports it: baked once its
/// import is current and a plugin has registered the baker, recorded with the baker's version and
/// read back so, baked again as the version changes and let go of as it is unticked; ticked as a
/// plugin asks, through the capture; ticked in its import settings; and the tick kept in its sidecar.
/// </summary>
public sealed class ModelBakingTests : IDisposable
{
    private const string Pyramid = "models/pyramid.gltf";
    private const string Counting = "test.counting";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-model-baking-{Guid.NewGuid():N}");

    public ModelBakingTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "models"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "models", "pyramid.gltf"), Path.Combine(Assets, "models", "pyramid.gltf"));
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private static EditorViewModel Editor(World world, string assets)
    {
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        return editor;
    }

    /// <summary>Lets every import and bake under way land, and takes them, twice over: a bake starts as an import lands.</summary>
    private static void Landed(EditorViewModel editor)
    {
        for (int round = 0; round < 3; round++)
        {
            editor.Models.Finish();
            editor.Show();
        }
    }

    /// <summary>What the world says to the editor now: its bakers, and what its plugins asked to be baked.</summary>
    private static void Captured(EditorViewModel editor, World world, WorldInspector capture) => editor.Apply(capture.Capture(world));

    private string BakedFile(EditorViewModel editor, string baker = Counting) =>
        ModelImporter.BakedOf(editor.Models.ArtifactOf(Pyramid)!, baker);

    /// <summary>
    /// A model ticked for a baker is baked once its import is current and the capture says a plugin
    /// registered the baker: what it made beside the import, and its record saying the baker's version,
    /// read back as it was by an editor opened again; another version bakes it again; unticked, what it
    /// made is let go of.
    /// </summary>
    [Fact]
    public void AModelTickedForABakerIsBakedBesideItsImport()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        using var plugins = new Schedule(world);
        plugins.BakeInEditor(Counting, "Counting", "1", geometry => [(byte)geometry.Triangles]);
        var capture = new WorldInspector();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        Assert.False(File.Exists(BakedFile(editor)), "ticked for nothing");

        Captured(editor, world, capture);
        Assert.Equal([new BakerInfo(Counting, "Counting", "1")], editor.Models.Bakers);
        Assert.True(editor.Project.Database.SetBakes(Pyramid, [Counting]));
        editor.Models.Rebake(Pyramid);
        Assert.True(editor.Models.Busy, "baking");
        Landed(editor);
        Assert.False(editor.Models.Busy);
        Assert.Equal([6], BakedModel.Read(File.ReadAllBytes(BakedFile(editor)))!["Mesh0/Primitive0"]);
        Assert.Equal($"{Counting}\t1", editor.Models.Imported(Pyramid)!.Baked);
        Assert.Equal([(Counting, BakedFile(editor))], editor.Models.BakesOf(Pyramid));
        Assert.Contains("\"bake\"", File.ReadAllText(Path.Combine(Assets, "models", "pyramid.gltf" + AssetDatabase.Sidecar)));

        // Opened again: current, baked by what its record says, nothing baked again.
        EditorViewModel again = Editor(world, Assets);
        Assert.True(File.Exists(BakedFile(editor)), "kept while no plugin has registered its baker yet");
        Assert.Equal($"{Counting}\t1", again.Models.Imported(Pyramid)!.Baked);
        again.Models.Bakers = editor.Models.Bakers;
        Assert.False(again.Models.Busy, again.Models.Status);
        Assert.Equal($"{Counting}\t1", again.Models.Imported(Pyramid)!.Baked);

        // Another version: baked again.
        plugins.BakeInEditor(Counting, "Counting", "2", geometry => [(byte)(geometry.Triangles + 1)]);
        Captured(editor, world, capture);
        Landed(editor);
        Assert.Equal([7], BakedModel.Read(File.ReadAllBytes(BakedFile(editor)))!["Mesh0/Primitive0"]);
        Assert.Equal($"{Counting}\t2", editor.Models.Imported(Pyramid)!.Baked);

        // Unticked: what it made goes.
        Assert.True(editor.Project.Database.SetBakes(Pyramid, []));
        editor.Models.Rebake(Pyramid);
        Landed(editor);
        Assert.False(File.Exists(BakedFile(editor)));
        Assert.Equal(string.Empty, editor.Models.Imported(Pyramid)!.Baked);
        Assert.Empty(editor.Models.BakesOf(Pyramid));
    }

    /// <summary>
    /// What changes none of a model's meshes — its prefab made again — keeps its bakes, none baked
    /// again; and a bake whose baker is no longer registered stays recorded as another baker bakes
    /// the model again.
    /// </summary>
    [Fact]
    public void WhatChangesNoMeshKeepsTheBakesAndABakeKeptStaysRecorded()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        int counted = 0;
        using var counting = new Schedule(world);
        counting.BakeInEditor(Counting, "Counting", "1", geometry =>
        {
            Interlocked.Increment(ref counted);
            return [(byte)geometry.Triangles];
        });
        var later = new Schedule(world);
        later.BakeInEditor("test.later", "Later", "1", _ => [1]);
        var capture = new WorldInspector();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        Captured(editor, world, capture);
        Assert.True(editor.Project.Database.SetBakes(Pyramid, [Counting, "test.later"]));
        editor.Models.Rebake(Pyramid);
        Landed(editor);
        Assert.Equal((1, $"{Counting}\t1\ntest.later\t1"), (counted, editor.Models.Imported(Pyramid)!.Baked));

        // Its prefab made again, its meshes as they were: nothing baked again.
        ImportSettings keeps = ImportSettings.NothingSaid with { PreserveHierarchy = 1 };
        Assert.True(editor.Project.Database.Set(Pyramid, keeps));
        editor.Models.Applied(Pyramid, keeps);
        Landed(editor);
        Assert.Equal((1, $"{Counting}\t1\ntest.later\t1"), (counted, editor.Models.Imported(Pyramid)!.Baked));

        // Later's baker gone, Counting's of another version: Counting bakes it again, Later's kept.
        later.Dispose();
        counting.BakeInEditor(Counting, "Counting", "2", geometry => [(byte)(geometry.Triangles + 1)]);
        Captured(editor, world, capture);
        Landed(editor);
        Assert.Equal($"{Counting}\t2\ntest.later\t1", editor.Models.Imported(Pyramid)!.Baked);
        Assert.True(File.Exists(BakedFile(editor, "test.later")));
    }

    /// <summary>A model a plugin asks to be baked is ticked in its sidecar as the capture says so, and baked; asked again, it is not ticked twice.</summary>
    [Fact]
    public void AModelAPluginAsksToBeBakedIsTickedAndBaked()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        using var plugins = new Schedule(world);
        plugins.BakeInEditor(Counting, "Counting", "1", geometry => [(byte)geometry.Triangles]);
        var capture = new WorldInspector();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        Captured(editor, world, capture);

        MeshId mesh = world.LoadMesh(Pyramid + "#Mesh0/Primitive0");
        world.WantBaked(mesh, Counting);
        Captured(editor, world, capture);
        Assert.Equal([Counting], editor.Project.Database.BakesOf(Pyramid));
        Landed(editor);
        Assert.True(File.Exists(BakedFile(editor)));

        world.WantBaked(mesh, "test.other");
        Captured(editor, world, capture);
        Assert.Equal([Counting, "test.other"], editor.Project.Database.BakesOf(Pyramid));

        // Unticked by hand, it stays so: what was asked before is not asked again.
        Assert.True(editor.Project.Database.SetBakes(Pyramid, []));
        Captured(editor, world, capture);
        Assert.Empty(editor.Project.Database.BakesOf(Pyramid));
    }

    /// <summary>
    /// A model's import settings tick it for each baker a plugin registered: ticked, Apply writes it
    /// in its sidecar and bakes it; Revert puts the tick back as it was; and a file that is no model has none.
    /// </summary>
    [Fact]
    public void AModelIsTickedForABakerInItsImportSettings()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        using var plugins = new Schedule(world);
        plugins.BakeInEditor(Counting, "Counting", "1", geometry => [(byte)geometry.Triangles]);
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        Captured(editor, world, new WorldInspector());

        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/models")!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + Pyramid);
        ImportViewModel import = Assert.IsType<ImportViewModel>(project.Inspected);
        Assert.Equal([new BakerInfo(Counting, "Counting", "1")], import.Bakers);
        Assert.False(import.IsBaked(Counting));

        import.SetBaked(Counting, true);
        Assert.True(import.Changed);
        import.Restore();
        Assert.False(import.IsBaked(Counting));

        import.SetBaked(Counting, true);
        Assert.True(import.Save());
        Assert.Empty(import.Note);
        Assert.Equal([Counting], project.Database.BakesOf(Pyramid));
        Landed(editor);
        Assert.True(File.Exists(BakedFile(editor)));
    }

    /// <summary>
    /// What a model is baked by is kept in its sidecar beside its parts' names, each once and by name
    /// whatever order they are ticked in, and an import naming them again keeps it.
    /// </summary>
    [Fact]
    public void WhatAModelIsBakedByIsKeptInItsSidecar()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        Assert.True(database.SetBakes(Pyramid, ["test.other", Counting, Counting]));
        Assert.Equal([Counting, "test.other"], database.BakesOf(Pyramid));
        string sidecar = File.ReadAllText(Path.Combine(Assets, Pyramid + ".abyss"));
        Assert.True(sidecar.IndexOf(Counting, StringComparison.Ordinal) < sidecar.IndexOf("test.other", StringComparison.Ordinal), sidecar);
        File.WriteAllText(
            Path.Combine(Assets, Pyramid + ".abyss"),
            sidecar.Replace(Counting, "test.swapped", StringComparison.Ordinal).Replace("test.other", Counting, StringComparison.Ordinal).Replace("test.swapped", "test.other", StringComparison.Ordinal));
        Assert.Equal([Counting, "test.other"], AssetDatabase.Open(Assets).BakesOf(Pyramid));
        Assert.True(database.SetModelNames(Pyramid, ["Spin"], [], []));
        Assert.Equal([Counting, "test.other"], AssetDatabase.Open(Assets).BakesOf(Pyramid));
        Assert.Equal(["Spin"], AssetDatabase.Open(Assets).ClipNamesOf(Pyramid));
        Assert.True(database.SetBakes(Pyramid, []));
        Assert.Empty(AssetDatabase.Open(Assets).BakesOf(Pyramid));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
