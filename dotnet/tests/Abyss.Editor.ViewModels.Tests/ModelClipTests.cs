using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A model's clips in the editor: listed in its inspector's Animation section with its rig, a clip's
/// Loop ticked and Import Animation turned off applied and imported again, Preserve Hierarchy making an
/// animated model's import again, the inspector saying what an animator plays, and a model's clips
/// packed beside it and played from the pack.
/// </summary>
/// <remarks>The models are the sample's: the door the repository makes, and Khronos' Fox.</remarks>
public sealed class ModelClipTests : IDisposable
{
    private const string DoorModel = "models/door.gltf";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-model-clips-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ModelClipTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "models", "fox"));
        Directory.CreateDirectory(Path.Combine(_game, "assets", "scenes"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.Copy(Sample("door.gltf"), Path.Combine(Assets, "models", "door.gltf"));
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

    private World Project(string? assets = null)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets ?? Assets) });
        _worlds.Add(world);
        return world;
    }

    private static EditorViewModel Editor(World world, string assets)
    {
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        return editor;
    }

    private static void Landed(EditorViewModel editor)
    {
        editor.Textures.Finish();
        editor.Models.Finish();
        editor.Variants.Finish();
        editor.Show();
    }

    private static ImportViewModel Inspector(EditorViewModel editor, string path)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/" + path[..path.LastIndexOf('/')])!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + path);
        return Assert.IsType<ImportViewModel>(project.Inspected);
    }

    private static void Until(World world, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never happened");
    }

    /// <summary>
    /// The door's Animation section: its clips imported, no skin, a row for each clip — its length,
    /// its keys, its curves and the path a game loads it by — and Loop off; Close's Loop ticked,
    /// applied, written to its sidecar and imported again so it loops; and its clips left out, none.
    /// </summary>
    [Fact]
    public void TheInspectorListsAModelsClipsAndAppliesTheirLoop()
    {
        EditorViewModel editor = Editor(Project(), Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor, DoorModel);
        import.Poll();

        Assert.True(import.ImportAnimation);
        Assert.Equal("No skin", import.Rig);
        Assert.Equal(["Open", "Close"], import.Clips.Select(clip => clip.Name));
        Assert.Equal(("0.80 s", "2 keys · 1 curve · models/door.gltf#Open"), import.Describe(import.Clips[0]));
        Assert.False(import.Loops("Close"));
        Assert.Equal(string.Empty, import.AnimationNote);

        import.SetLoop("Close", true);
        Assert.True(import.Changed);
        Assert.Empty(import.Note);
        Assert.True(import.Save());
        Assert.Empty(import.Note);
        Assert.True(editor.Models.IsImporting(DoorModel));
        Landed(editor);
        import.Poll();

        Assert.True(import.Clips.Single(clip => clip.Name == "Close").Loops);
        Assert.Equal(new ClipSettings(true, ["Close"]), AssetDatabase.Open(Assets).ClipsOf(DoorModel));
        Assert.Equal("""{"loop":["Close"]}""", editor.Models.Imported(DoorModel)!.Clips);

        import.ImportAnimation = false;
        import.Restore();
        Assert.True(import.ImportAnimation);
        import.ImportAnimation = false;
        Assert.True(import.Save());
        Landed(editor);
        import.Poll();
        Assert.Empty(import.Clips);
        Assert.False(File.Exists(ModelImporter.AnimationOf(editor.Models.ArtifactOf(DoorModel)!)));
    }

    /// <summary>
    /// Preserve Hierarchy applied to an animated model imports it again — its clips name what they
    /// move from the root its prefab has — where a model with no clips only has its prefab made again.
    /// </summary>
    [Fact]
    public void PreserveHierarchyImportsAnAnimatedModelAgain()
    {
        EditorViewModel editor = Editor(Project(), Assets);
        Landed(editor);
        string artifact = editor.Models.ArtifactOf(DoorModel)!;
        DateTime made = File.GetLastWriteTimeUtc(ModelImporter.AnimationOf(artifact));
        Thread.Sleep(20);

        ImportViewModel import = Inspector(editor, DoorModel);
        import.Poll();
        import.PreserveHierarchy = true;
        Assert.True(import.Save());
        Assert.Empty(import.Note);
        Landed(editor);

        Assert.NotEqual(made, File.GetLastWriteTimeUtc(ModelImporter.AnimationOf(artifact)));
        CachedModel held = editor.Models.Imported(DoorModel)!;
        Assert.True(held.KeepsHierarchy);
        Assert.True(held.Imports(AssetDatabase.Open(Assets).SettingsOf(DoorModel), ClipSettings.Default, animated: true));
        Assert.False(held.Imports(ImportSettings.NothingSaid, ClipSettings.Default, animated: true));
        Assert.True(held.Imports(ImportSettings.NothingSaid, ClipSettings.Default, animated: false), "a model with no clips keeps its meshes");
        Assert.False(held.Imports(AssetDatabase.Open(Assets).SettingsOf(DoorModel), new ClipSettings(false, []), animated: true));
    }

    /// <summary>The Fox's rig, one skin of 24 joints, and its three clips.</summary>
    [Fact]
    public void ASkinnedModelSaysItsRig()
    {
        File.Copy(Sample(Path.Combine("fox", "fox.glb")), Path.Combine(Assets, "models", "fox", "fox.glb"));
        EditorViewModel editor = Editor(Project(), Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor, "models/fox/fox.glb");
        import.Poll();

        Assert.Equal("1 skin · 24 joints", import.Rig);
        Assert.Equal(["Survey", "Walk", "Run"], import.Clips.Select(clip => clip.Name));
    }

    /// <summary>
    /// The Fox's skin gives the Scene panel its bones: its 24 joints, each once, all but its first
    /// under another of them, each in a place of its own but one, turned; and a bone for each of the
    /// rest but that one, which lies where the joint above it does.
    /// </summary>
    [Fact]
    public void ASkinnedModelGivesTheScenePanelItsBones()
    {
        const string Fox = "models/fox/fox.glb";
        File.Copy(Sample(Path.Combine("fox", "fox.glb")), Path.Combine(Assets, "models", "fox", "fox.glb"));
        World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(editor.Models.ArtifactOf(Fox)!));
        SceneFile.Apply(world, ModelPrefab.Build(described, Fox, editor.Project.Database.IdOf(Fox), false, _ => AssetGuid.None, []));
        Until(world, () => world.SceneBones().Length > 0);

        SceneBone[] joints = world.SceneBones();
        Assert.Equal(24, joints.Length);
        HashSet<ulong> known = [.. joints.Select(joint => joint.Entity)];
        Assert.Equal(24, known.Count);
        Assert.Single(joints, joint => joint.Parent == 0);
        Assert.All(joints.Where(joint => joint.Parent != 0), joint => Assert.Contains(joint.Parent, known));
        Assert.Equal(22, SceneBones.Bones(joints).Count);

        Assert.True(joints.Select(joint => joint.Position).Distinct().Count() == 23, "the joints are not each where they are");
        Assert.All(joints, joint => Assert.True(MathF.Abs(joint.Rotation.Length() - 1f) < 1e-4f, $"{joint.Rotation}"));
    }

    /// <summary>
    /// The inspector says what an animator plays: each clip by its name, the one last played first,
    /// how far into it it is; and nothing for an entity with no animator.
    /// </summary>
    [Fact]
    public void TheInspectorSaysWhatAnAnimatorPlays()
    {
        World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(editor.Models.ArtifactOf(DoorModel)!));
        SceneLoad load = SceneFile.Apply(world, ModelPrefab.Build(described, DoorModel, editor.Project.Database.IdOf(DoorModel), false, _ => AssetGuid.None, []));
        ulong door = load.Entities[0];
        ClipId open = world.LoadClip(DoorModel + "#Open");
        Until(world, () => world.StateOf(open) == AssetState.Loaded);
        world.Play(door, open, loop: true);
        world.RunBevyFrame();

        editor.Select(door);
        editor.Show();
        AnimatorSnapshot playing = Assert.IsType<AnimatorSnapshot>(editor.Inspector.Animator);
        AnimatorClip clip = Assert.Single(playing.Clips);
        Assert.Equal(("Open", DoorModel + "#Open"), (clip.Name, clip.Path));
        Assert.True(clip.State.Main && clip.State.Loops);

        editor.Select(load.Named["Hinge"]);
        editor.Show();
        Assert.Null(editor.Inspector.Animator);
    }

    /// <summary>
    /// A model's skins and clips go into the pack beside its meshes, and a world with nothing but the
    /// pack plays one; a model with neither has none there.
    /// </summary>
    [Fact]
    public void AModelsClipsArePackedBesideItAndPlayedFromThePack()
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "models", "pyramid.gltf"), Path.Combine(Assets, "models", "pyramid.gltf"));
        File.WriteAllText(Path.Combine(Assets, "scenes", "yard.scene"), """
            {
              "abyssScene": 14,
              "assets": [
                { "name": "door", "kind": "prefab", "path": "models/door.gltf" },
                { "name": "pyramid", "kind": "prefab", "path": "models/pyramid.gltf" }
              ],
              "entities": [ { "id": 1, "prefab": "door" }, { "id": 2, "prefab": "pyramid" } ]
            }
            """);
        new BuildSettings { Scenes = { new BuildScene("scenes/yard.scene", AssetGuid.None) } }.Write(_game);
        new PlayerSettings { Product = "Yard" }.Write(_game);

        EditorViewModel editor = Editor(Project(), Assets);
        Landed(editor);
        string packed = Path.Combine(_game, "build", Pack.Main);
        editor.Pack.Start(packed);
        Landed(editor);
        editor.Pack.Finish();
        Assert.True(editor.Pack.Last?.Written is not null, string.Join("; ", editor.Pack.Last?.Notes ?? []));

        using (Pack pack = Pack.Open(packed))
        {
            Assert.Equal(PackEntryKind.Animation, pack.Find(DoorModel + Pack.ModelAnimationLabel).Kind);
            Assert.Equal(PackEntryKind.None, pack.Find("models/pyramid.gltf" + Pack.ModelAnimationLabel).Kind);
        }

        World player = Project(Path.Combine(_game, "player", "assets"));
        player.MountPack(packed);
        ClipId open = player.LoadClip(DoorModel + "#Open");
        Until(player, () => player.StateOf(open) == AssetState.Loaded);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>
    /// The door's root motion: no bone, as it has no skin, until its hinge is picked from its nodes;
    /// Open's turning ticked, applied, written to its sidecar and imported again: the bone is named,
    /// the clip's part kept, and its row says how far its root bone turns, taken or not.
    /// </summary>
    [Fact]
    public void AClipsRootMotionIsPickedAndApplied()
    {
        EditorViewModel editor = Editor(Project(), Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor, DoorModel);
        import.Poll();
        Assert.Null(import.RootBone);
        Assert.Contains("Hinge", import.RootBoneChoices);
        Assert.Equal(string.Empty, ImportViewModel.RootTravel(import.Clips.Single(clip => clip.Name == "Open")));

        import.SetRootBone("Hinge");
        import.SetRootMotion("Open", new RootMotionParts(Moves: false, Turns: true, Height: false));
        Assert.True(import.Changed);
        Assert.True(import.Save());
        Landed(editor);
        import.Poll();

        Assert.Equal(["Hinge"], import.RootBone);
        Assert.True(import.RootBoneNamed);
        Assert.Equal(new RootMotionParts(false, true, false), import.RootMotionOf("Open"));
        ClipSettings kept = AssetDatabase.Open(Assets).ClipsOf(DoorModel);
        Assert.Equal(["Hinge"], kept.RootBone);
        Assert.Equal(new RootMotionParts(false, true, false), kept.RootMotionOf("Open"));
        Assert.StartsWith("turns 90°", ImportViewModel.RootTravel(import.Clips.Single(clip => clip.Name == "Open")), StringComparison.Ordinal);
        Assert.StartsWith("turns 90°", ImportViewModel.RootTravel(import.Clips.Single(clip => clip.Name == "Close")), StringComparison.Ordinal);

        import.SetRootBone(null);
        Assert.False(import.RootBoneNamed);
        Assert.True(import.Changed);
    }

    /// <summary>
    /// The door's Open renamed Swing, a name no other clip has and with no #, looping: applied, the
    /// project's controller that played the door's Open plays Swing, in a state and a blend space,
    /// and one playing another model's Open is left; the world is told; the clip is imported so. A
    /// clip added from Close, cut to 0.1–0.4 s, is imported beside the whole Close and taken away
    /// again; a take's only clip stays.
    /// </summary>
    [Fact]
    public void AClipIsRenamedAndCutAndTheControllersFollow()
    {
        string lamp = Path.Combine(Assets, "models", "lamp.gltf");
        File.Copy(Path.Combine(Assets, "models", "door.gltf"), lamp);
        EditorViewModel editor = Editor(Project(), Assets);
        Landed(editor);
        AssetDatabase database = AssetDatabase.Open(Assets);
        string door = database.IdOf(DoorModel).ToString();
        string other = database.IdOf("models/lamp.gltf").ToString();
        Directory.CreateDirectory(Path.Combine(Assets, "animators"));
        string controller = Path.Combine(Assets, "animators", "door.controller");
        File.WriteAllText(controller, $$$"""
            {"abyssController": 3, "layers": [{"name": "Base", "states": [
              {"name": "Opening", "clip": "models/door.gltf#Open", "model": "{{{door}}}"},
              {"name": "Lamp", "clip": "models/lamp.gltf#Open", "model": "{{{other}}}"},
              {"name": "Both", "blend": {"along": "Door.Pace", "points": [{"clip": "models/door.gltf#Open", "model": "{{{door}}}", "at": 1}]}}
            ]}]}
            """);
        var told = new List<(string, IReadOnlyDictionary<string, string>)>();
        editor.Project.ClipsRenamed += (model, renamed) => told.Add((model, renamed));

        ImportViewModel import = Inspector(editor, DoorModel);
        import.Poll();
        Assert.Equal(["Open", "Close"], import.ClipRows.Select(row => row.Name));
        Assert.NotNull(import.ClipNameProblem("Close", "Open"));
        Assert.NotNull(import.ClipNameProblem("Sw#ing", "Open"));
        Assert.NotNull(import.ClipNameProblem("  ", "Open"));
        Assert.False(import.RenameClip("Open", "Close"));
        Assert.True(import.RenameClip("Open", "Swing"));
        import.SetLoop("Swing", loops: true);
        Assert.Equal("Swing", import.ClipRows[0].Name);
        Assert.Equal("Open", import.ClipRows[0].Imported?.Name);
        Assert.NotNull(import.WhyNotRemoved("Swing"));

        Assert.True(import.Save());
        string written = File.ReadAllText(controller);
        Assert.Equal(2, written.Split("models/door.gltf#Swing").Length - 1);
        Assert.Contains("models/lamp.gltf#Open", written, StringComparison.Ordinal);
        Assert.DoesNotContain("models/door.gltf#Open", written, StringComparison.Ordinal);
        (string model, IReadOnlyDictionary<string, string> renamed) = Assert.Single(told);
        Assert.Equal(DoorModel, model);
        Assert.Equal("Swing", renamed["Open"]);

        Landed(editor);
        import.Poll();
        Assert.Equal(["Swing", "Close"], import.Clips.Select(clip => clip.Name));
        Assert.True(import.Loops("Swing"));
        Assert.Equal("Swing", import.ClipRows[0].Imported?.Name);

        string? added = import.AddClip("Close");
        Assert.Equal("Close 2", added);
        import.SetClipRange("Close 2", 0.1f, 0.4f);
        Assert.Equal(["Swing", "Close", "Close 2"], import.ClipRows.Select(row => row.Name));
        Assert.Null(import.ClipRows[2].Imported);
        Assert.True(import.Save());
        Landed(editor);
        import.Poll();
        Abyss.Core.Scenes.ModelClip piece = import.Clips.Single(clip => clip.Name == "Close 2");
        Assert.Equal(0.3f, piece.Duration, 3);
        Assert.Equal("Close", piece.Take);
        Assert.Equal(0.6f, import.Clips.Single(clip => clip.Name == "Close").Duration, 3);

        Assert.Null(import.WhyNotRemoved("Close 2"));
        import.RemoveClip("Close 2");
        Assert.Equal(["Swing", "Close"], import.ClipRows.Select(row => row.Name));
        Assert.True(import.Changed);
    }

    /// <summary>
    /// A file of clips alone with its hips at its top, made the model's root: its root bone is found,
    /// of no path, and named by its node; its Walk's row says how far it travels before its root
    /// motion is ticked.
    /// </summary>
    [Fact]
    public void AFileOfClipsAloneFindsTheHipsAtItsTop()
    {
        float[] floats = [0f, 1f, 0f, 1f, 0f, 0f, 1f, 2f];
        byte[] bytes = [.. floats.SelectMany(BitConverter.GetBytes)];
        File.WriteAllBytes(Path.Combine(Assets, "models", "hips.bin"), bytes);
        File.WriteAllText(Path.Combine(Assets, "models", "hips.gltf"), """
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],
             "nodes":[{"name":"Hips","translation":[0,1,0]}],
             "buffers":[{"uri":"hips.bin","byteLength":32}],
             "bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":8},{"buffer":0,"byteOffset":8,"byteLength":24}],
             "accessors":[{"bufferView":0,"componentType":5126,"count":2,"type":"SCALAR","min":[0],"max":[1]},
                          {"bufferView":1,"componentType":5126,"count":2,"type":"VEC3"}],
             "animations":[{"name":"Walk","samplers":[{"input":0,"output":1,"interpolation":"LINEAR"}],
                            "channels":[{"sampler":0,"target":{"node":0,"path":"translation"}}]}]}
            """);
        EditorViewModel editor = Editor(Project(), Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor, "models/hips.gltf");
        import.Poll();

        Assert.Equal([], import.RootBone!);
        Assert.False(import.RootBoneNamed);
        Assert.Equal("Hips", import.RootBoneName);
        Assert.Equal("travels 2 m", ImportViewModel.RootTravel(import.Clips.Single()));
        Assert.Equal(new RootMotionParts(false, false, false), import.RootMotionOf("Walk"));
    }
}
