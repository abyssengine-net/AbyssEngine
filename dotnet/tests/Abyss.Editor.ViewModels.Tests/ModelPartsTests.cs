using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A model's clips for another model's skeleton, and a model's parts in the Project panel: a clip
/// file's Skeleton picked, its bones listed where they land on that skeleton, written to its sidecar
/// without importing it again, its clips grouped under that model and played on it in its picture;
/// and a model unfolded beside its tile into its meshes, its materials, its clips and its skeleton,
/// each picked showing the model's Inspector with that part first.
/// </summary>
/// <remarks>
/// The skeleton and the clip file are written here, as glTF files of nodes and a clip each: <c>rig</c>
/// two nodes at its top, <c>Body</c> and <c>Armature</c> over <c>Hips</c> over <c>Spine</c>, as an
/// exporter keeps an armature beside its meshes; <c>walk</c> only <c>Hips</c> over <c>Spine</c>, one node
/// at its top, which its import folds into the model, as an exporter writes a clip on its own. The
/// door is the sample's, which the repository makes.
/// </remarks>
public sealed partial class ModelPartsTests : IDisposable
{
    private const string DoorModel = "models/door.gltf";
    private const string Rig = "models/rig.gltf";
    private const string Walk = "models/walk.gltf";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-model-parts-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ModelPartsTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "models"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.Copy(Sample("door.gltf"), Path.Combine(Assets, "models", "door.gltf"));
        WriteModel(
            "rig",
            [new Node("Body", []), new Node("Armature", [2]), new Node("Hips", [3]), new Node("Spine", [])],
            [0, 1],
            "Pose",
            [(2, "rotation")]);
        WriteModel(
            "walk",
            [new Node("Hips", [1]), new Node("Spine", [])],
            [0],
            "Walk",
            [(0, "translation"), (1, "rotation")]);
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

    /// <summary>A model of the sample's, by its path under its models folder.</summary>
    private static string Sample(string model)
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return Path.Combine(folder.FullName, "dotnet", "samples", "Abyss.Orbit", "assets", "models", model);
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }

    private sealed record Node(string Name, int[] Children);

    /// <summary>
    /// Writes <c>models/{name}.gltf</c>: its nodes, those at its top, and one clip of a second moving
    /// each channel's node, from nothing at the start to something at its end.
    /// </summary>
    private void WriteModel(string name, Node[] nodes, int[] top, string clip, (int Node, string Path)[] channels)
    {
        float[] floats = [0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0.7071f, 0f, 0.7071f];
        byte[] bytes = new byte[floats.Length * sizeof(float)];
        Buffer.BlockCopy(floats, 0, bytes, 0, bytes.Length);
        var gltf = new Dictionary<string, object>
        {
            ["asset"] = new { version = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new[] { new { nodes = top } },
            ["nodes"] = nodes.Select(node => node.Children.Length == 0 ? (object)new { name = node.Name } : new { name = node.Name, children = node.Children }).ToArray(),
            ["buffers"] = new[] { new { uri = "data:application/octet-stream;base64," + Convert.ToBase64String(bytes), byteLength = bytes.Length } },
            ["bufferViews"] = new[]
            {
                new { buffer = 0, byteOffset = 0, byteLength = 8 },
                new { buffer = 0, byteOffset = 8, byteLength = 24 },
                new { buffer = 0, byteOffset = 32, byteLength = 32 },
            },
            ["accessors"] = new object[]
            {
                new { bufferView = 0, componentType = 5126, count = 2, type = "SCALAR", min = new[] { 0f }, max = new[] { 1f } },
                new { bufferView = 1, componentType = 5126, count = 2, type = "VEC3" },
                new { bufferView = 2, componentType = 5126, count = 2, type = "VEC4" },
            },
            ["animations"] = new[]
            {
                new
                {
                    name = clip,
                    samplers = new[]
                    {
                        new { input = 0, output = 1, interpolation = "LINEAR" },
                        new { input = 0, output = 2, interpolation = "LINEAR" },
                    },
                    channels = channels.Select(channel => new { sampler = channel.Path == "rotation" ? 1 : 0, target = new { node = channel.Node, path = channel.Path } }).ToArray(),
                },
            },
        };
        File.WriteAllText(Path.Combine(Assets, "models", name + ".gltf"), JsonSerializer.Serialize(gltf));
    }

    private (World World, EditorViewModel Editor) Project()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.Models.Finish();
        editor.Show();
        return (world, editor);
    }

    private static ImportViewModel Inspector(EditorViewModel editor, string path)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/" + path[..path.LastIndexOf('/')])!);
        project.Picked = Entry(editor, path);
        ImportViewModel import = Assert.IsType<ImportViewModel>(project.Inspected);
        import.Poll();
        return import;
    }

    private static AssetEntryViewModel Entry(EditorViewModel editor, string path) =>
        editor.Project.Entries.Single(entry => entry.Path == "assets/" + path);

    private static void Frames(World world, int count)
    {
        for (int i = 0; i < count; i++)
        {
            world.RunBevyFrame();
            world.Tick();
        }
    }

    /// <summary>
    /// The clip file's bones on its own: its folded top the model's root, its Spine its own. Its
    /// Skeleton the rig, picked among every other model: its top Hips and its Spine land a level down
    /// in the rig, under the Armature the rig kept. Applied, the rig is in the sidecar by its identity
    /// and nothing is imported again; read again, it is the rig still.
    /// </summary>
    [Fact]
    public void AClipFilesBonesLandOnTheSkeletonItIsFor()
    {
        (World _, EditorViewModel editor) = Project();
        ImportViewModel walk = Inspector(editor, Walk);

        Assert.Equal(["Walk"], walk.Clips.Select(clip => clip.Name));
        Assert.Null(walk.Skeleton);
        Assert.Equal([new ClipBone("the model's root", "the model's root"), new ClipBone("Spine", "Spine")], walk.BonesOf("Walk"));
        Assert.Equal([DoorModel, Rig], walk.SkeletonChoices);

        walk.SetSkeleton(Rig);
        Assert.Equal(Rig, walk.Skeleton);
        Assert.True(walk.Changed);
        Assert.Equal([new ClipBone("Hips", "Armature/Hips"), new ClipBone("Spine", "Armature/Hips/Spine")], walk.BonesOf("Walk"));

        // The door has no Hips nor Spine: neither lands.
        walk.SetSkeleton(DoorModel);
        Assert.Equal([new ClipBone("Hips", null), new ClipBone("Spine", null)], walk.BonesOf("Walk"));

        walk.SetSkeleton(Rig);
        Assert.True(walk.Save());
        Assert.False(editor.Models.IsImporting(Walk), "the import never reads it");
        AssetDatabase read = AssetDatabase.Open(Assets);
        Assert.Equal(read.IdOf(Rig), read.ClipsOf(Walk).Skeleton);
        Assert.Equal(Rig, Inspector(editor, Walk).Skeleton);

        walk = Inspector(editor, Walk);
        walk.SetSkeleton(null);
        Assert.Null(walk.Skeleton);
        Assert.True(walk.Save());
        Assert.False(AssetDatabase.Open(Assets).ClipsOf(Walk).Skeleton.Known);
    }

    /// <summary>
    /// A state's clips are grouped under the model each is for: the clip file's under its own until its
    /// Skeleton is the rig, then under the rig beside the rig's own.
    /// </summary>
    [Fact]
    public void AClipIsOfferedUnderTheModelItIsFor()
    {
        (World _, EditorViewModel editor) = Project();
        Assert.Equal(Walk, editor.Animator.Clips.Single(clip => clip.Path == $"{Walk}#Walk").For);
        Assert.Equal(Rig, editor.Animator.Clips.Single(clip => clip.Path == $"{Rig}#Pose").For);

        ImportViewModel walk = Inspector(editor, Walk);
        walk.SetSkeleton(Rig);
        Assert.True(walk.Save());
        Assert.Equal(Rig, editor.Animator.Clips.Single(clip => clip.Path == $"{Walk}#Walk").For);
    }

    /// <summary>
    /// The clip file's picture is the rig once its Skeleton is: Walk picked and its playhead at half
    /// a second holds the rig's instance there; back to its own, it is its own again.
    /// </summary>
    [Fact]
    public void AClipFilesPictureIsTheSkeletonItIsFor()
    {
        (World world, EditorViewModel editor) = Project();
        ImportViewModel walk = Inspector(editor, Walk);
        editor.Preview.Follow(walk);
        Assert.Equal(Walk, editor.Preview.Shown);

        walk.SetSkeleton(Rig);
        walk.Timeline.Pick(walk.Clips.Single());
        walk.Timeline.Seek(0.5f);
        editor.Preview.Follow(walk);
        Assert.Equal(Rig, editor.Preview.Shown);
        ulong root = editor.Preview.Instance;
        Frames(world, 3);
        Assert.Equal(($"{Walk}#Walk", 0.5f), world.AnimatorOf(root).Clips is [var main, ..] ? (world.PathOf(main.Clip), main.Time) : default);

        walk.SetSkeleton(null);
        editor.Preview.Follow(walk);
        Assert.Equal(Walk, editor.Preview.Shown);
        Assert.NotEqual(root, editor.Preview.Instance);
    }

    /// <summary>
    /// The door's parts: its two meshes, its two materials, its two clips and its skeleton, each named
    /// as a slot names it; the clip file only its clip and its skeleton; a model unfolded shows them
    /// after it and folded again does not.
    /// </summary>
    [Fact]
    public void AModelUnfoldsIntoItsParts()
    {
        (World _, EditorViewModel editor) = Project();
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/models")!);
        AssetEntryViewModel door = Entry(editor, DoorModel);

        IReadOnlyList<ModelPartViewModel> parts = project.PartsOf(door);
        Assert.Equal(
            [ModelPartKind.Mesh, ModelPartKind.Mesh, ModelPartKind.Material, ModelPartKind.Material, ModelPartKind.Clip, ModelPartKind.Clip, ModelPartKind.Skeleton],
            parts.Select(part => part.Kind));
        Assert.Equal(["Frame", "Panel", "Stone", "Wood", "Open", "Close", "Skeleton"], parts.Select(part => part.Name));
        Assert.Equal(
            [$"{DoorModel}#Meshes/Frame", $"{DoorModel}#Meshes/Panel", $"{DoorModel}#Materials/Stone", $"{DoorModel}#Materials/Wood", $"{DoorModel}#Open", $"{DoorModel}#Close", null],
            parts.Select(part => part.Reference));
        Assert.Equal([ModelPartKind.Clip, ModelPartKind.Skeleton], project.PartsOf(Entry(editor, Walk)).Select(part => part.Kind));
        Assert.True(project.CanUnfold(door));

        Assert.False(project.IsUnfolded(door));
        int folded = project.Contents.Count;
        project.Unfold(door, true);
        Assert.Equal(folded + parts.Count, project.Contents.Count);
        int at = project.Contents.ToList().IndexOf(door);
        Assert.Equal(parts, project.Contents.Skip(at + 1).Take(parts.Count));

        project.Unfold(door, false);
        Assert.Equal(folded, project.Contents.Count);
    }

    /// <summary>
    /// A part picked shows the model's Inspector with the part first: a mesh and its counts, a material
    /// and what the model's file says of it, the skeleton and its tree; a clip picked on its timeline;
    /// the model picked itself, no part; and a part is neither renamed nor dropped on a folder.
    /// </summary>
    [Fact]
    public void APartPickedIsFirstInItsModelsInspector()
    {
        (World _, EditorViewModel editor) = Project();
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/models")!);
        AssetEntryViewModel door = Entry(editor, DoorModel);
        project.Unfold(door, true);
        IReadOnlyList<ModelPartViewModel> parts = project.PartsOf(door);

        project.Picked = parts[1];
        ImportViewModel import = Assert.IsType<ImportViewModel>(project.Inspected);
        import.Poll();
        Assert.Equal(DoorModel, import.Path);
        Assert.Equal((ModelPartKind.Mesh, "Meshes/Panel"), import.Focused);
        Assert.Equal("Panel", import.MeshOf("Meshes/Panel")?.Name);

        project.Picked = parts[3];
        import = Assert.IsType<ImportViewModel>(project.Inspected);
        import.Poll();
        Assert.Equal((ModelPartKind.Material, "Materials/Wood"), import.Focused);
        ModelMaterialFacts wood = Assert.IsType<ModelMaterialFacts>(import.FactsOf("Materials/Wood"));
        Assert.Equal("Wood", wood.Name);
        Assert.Contains(import.MaterialSlots, slot => slot.Name == "Wood");

        project.Picked = parts[^1];
        import = Assert.IsType<ImportViewModel>(project.Inspected);
        import.Poll();
        Assert.Equal((ModelPartKind.Skeleton, string.Empty), import.Focused);
        Assert.Equal([("Door", 0, false), ("Frame", 1, true), ("Hinge", 1, false), ("Panel", 2, true)], import.Tree);

        project.Picked = parts[5];
        import = Assert.IsType<ImportViewModel>(project.Inspected);
        import.Poll();
        Assert.Null(import.Focused);
        Assert.Equal("Close", import.Timeline.Clip?.Name);

        project.Picked = door;
        import = Assert.IsType<ImportViewModel>(project.Inspected);
        Assert.Null(import.Focused);

        Assert.Equal("A part of a model is named in the model's own file", project.WhyNotRenamed(parts[0]));
    }

    /// <summary>
    /// A model's clip duplicated is copied out into a clip file of its own beside the model, named after
    /// the clip and picked: the hinge's turns as orientations, as long as the clip, read as any clip file
    /// is; again, it is numbered; a mesh of the model is not duplicated, saying why.
    /// </summary>
    [Fact]
    public void AModelsClipIsDuplicatedIntoAClipFileOfItsOwn()
    {
        (World _, EditorViewModel editor) = Project();
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/models")!);
        AssetEntryViewModel door = Entry(editor, DoorModel);
        project.Unfold(door, true);
        IReadOnlyList<ModelPartViewModel> parts = project.PartsOf(door);

        Assert.Equal("Frame is part of door.gltf, which only its clips are duplicated out of", project.WhyNotDuplicated(parts[0]));
        Assert.Null(project.Duplicate(parts[0]));

        project.Picked = parts[4];
        Assert.Equal("Open", parts[4].Name);
        Assert.Null(project.WhyNotDuplicated());
        FileChange change = Assert.Single(project.Duplicate());
        Assert.True(change.Done, change.Said);
        Assert.Equal(("assets/models/door.gltf", "assets/models/Open.anim"), (change.From, change.To));
        Assert.Equal(change.To, project.Picked?.Path);

        AnimationClipDocument copy = AnimationClipDocument.Parse(File.ReadAllText(Path.Combine(_game, change.To)));
        ClipOrientation hinge = Assert.Single(copy.Orientations);
        Assert.Equal("Hinge", hinge.Path);
        Assert.True(hinge.Keys.Count >= 2);
        Assert.InRange(copy.Length, 0.5f, 10f);
        Assert.Empty(copy.Frames);

        Assert.Equal("assets/models/Open1.anim", project.Duplicate(parts[4])?.To);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
