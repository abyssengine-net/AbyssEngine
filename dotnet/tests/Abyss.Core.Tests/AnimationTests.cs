using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A model's clips from C#: imported beside its meshes as their settings say, listed in its
/// description, its prefab given an animator, and a clip loaded, played, faded, read back and stopped
/// on an instance of it in a world, from the world and from a system's commands.
/// </summary>
/// <remarks>
/// The models are the sample's: the door the repository makes, and Khronos' Fox. Bevy's clock moves
/// as the real one does here, so a clip is waited for rather than stepped through.
/// </remarks>
public sealed class AnimationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-animation-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AnimationTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "models"));
        File.Copy(Sample("door.gltf"), Path.Combine(_root, "assets", "models", "door.gltf"));
    }

    private string Artifact => Path.Combine(_root, "cache", "models", "do", "door" + ModelImporter.Extension);

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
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

    /// <summary>A world reading the door out of its import, its prefab built in it: the door's root and its hinge.</summary>
    private (World World, ulong Door, ulong Hinge) Door(ClipSettings? clips = null)
    {
        ModelImporter.Import(Path.Combine(_root, "assets", "models", "door.gltf"), ImportSettings.NothingSaid, Artifact, clips);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        _worlds.Add(world);
        world.UseImportedModel("models/door.gltf", Artifact);

        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(Artifact));
        SceneDocument prefab = ModelPrefab.Build(described, "models/door.gltf", new AssetGuid(Guid.NewGuid()), keepHierarchy: false, _ => AssetGuid.None, []);
        SceneLoad load = SceneFile.Apply(world, prefab);
        return (world, load.Entities[0], load.Named["Hinge"]);
    }

    /// <summary>Runs frames, each with its tick, until <paramref name="done"/>, or long enough that it never will.</summary>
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

    /// <summary>How far round a hinge is, in degrees, the way the door opens.</summary>
    private static float Opened(World world, ulong hinge)
    {
        Quaternion turned = Assert.Single(world.Placements([hinge])).Rotation;
        return 2f * MathF.Asin(Math.Clamp(-turned.Y, -1f, 1f)) * 180f / MathF.PI;
    }

    /// <summary>
    /// The door's clips beside its meshes, Close looping as its settings say, and listed in its
    /// description with no skin; with its clips left out, none, and no file beside it. The Fox's skin
    /// of 24 joints, and its three clips; with its clips left out, its skin, which clips from another
    /// file can move, so it is still animated.
    /// </summary>
    [Fact]
    public void AModelsClipsAndSkinsAreImportedBesideItsMeshes()
    {
        string source = Path.Combine(_root, "assets", "models", "door.gltf");
        ModelImporter.Import(source, ImportSettings.NothingSaid, Artifact, ClipSettings.Default.WithLoop("Close", true));
        Assert.True(File.Exists(ModelImporter.AnimationOf(Artifact)));

        ModelDescription door = ModelDescription.Read(ModelImporter.DescriptionOf(Artifact));
        Assert.Equal([("Open", 0.8f, false, 1, 2), ("Close", 0.6f, true, 1, 2)], door.Clips.Select(clip => (clip.Name, MathF.Round(clip.Duration, 3), clip.Loops, clip.Channels, clip.Keys)));
        Assert.Empty(door.Skins);
        Assert.True(door.Animated);

        ModelImporter.Import(source, ImportSettings.NothingSaid, Artifact, new ClipSettings(false, []));
        Assert.False(File.Exists(ModelImporter.AnimationOf(Artifact)));
        Assert.False(ModelDescription.Read(ModelImporter.DescriptionOf(Artifact)).Animated);

        string fox = Path.Combine(_root, "cache", "fox" + ModelImporter.Extension);
        ModelImporter.Import(Sample(Path.Combine("fox", "fox.glb")), ImportSettings.NothingSaid, fox);
        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(fox));
        ModelSkin skin = Assert.Single(described.Skins);
        Assert.Equal((24, "Mesh0/Primitive0"), (skin.Joints, Assert.Single(skin.Meshes)));
        Assert.Equal(["Survey", "Walk", "Run"], described.Clips.Select(clip => clip.Name));

        ModelImporter.Import(Sample(Path.Combine("fox", "fox.glb")), ImportSettings.NothingSaid, fox, new ClipSettings(false, []));
        ModelDescription rigged = ModelDescription.Read(ModelImporter.DescriptionOf(fox));
        Assert.Empty(rigged.Clips);
        Assert.Single(rigged.Skins);
        Assert.True(rigged.Animated);
    }

    /// <summary>An animated model's prefab has an animator at its root, as it starts; one with neither clips nor a skin has none.</summary>
    [Fact]
    public void AnAnimatedModelsPrefabHasAnAnimatorAtItsRoot()
    {
        ModelImporter.Import(Path.Combine(_root, "assets", "models", "door.gltf"), ImportSettings.NothingSaid, Artifact);
        SceneDocument door = ModelPrefab.Build(ModelDescription.Read(ModelImporter.DescriptionOf(Artifact)), "models/door.gltf", new AssetGuid(Guid.NewGuid()), false, _ => AssetGuid.None, []);
        SceneComponent animator = Assert.Single(door.Entities[0].Components, component => component.Name == ModelPrefab.Animator);
        Assert.Empty(animator.Fields);
        Assert.All(door.Entities.Skip(1), entity => Assert.DoesNotContain(entity.Components, component => component.Name == ModelPrefab.Animator));

        string pyramid = Path.Combine(_root, "cache", "pyramid" + ModelImporter.Extension);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "models", "pyramid.gltf"), Path.Combine(_root, "assets", "models", "pyramid.gltf"));
        ModelImporter.Import(Path.Combine(_root, "assets", "models", "pyramid.gltf"), ImportSettings.NothingSaid, pyramid);
        SceneDocument still = ModelPrefab.Build(ModelDescription.Read(ModelImporter.DescriptionOf(pyramid)), "models/pyramid.gltf", new AssetGuid(Guid.NewGuid()), false, _ => AssetGuid.None, []);
        Assert.DoesNotContain(still.Entities[0].Components, component => component.Name == ModelPrefab.Animator);
    }

    /// <summary>
    /// A clip loaded by path and played on an instance's root turns its hinge a quarter round and is
    /// done; it is read back by its id, its length and its path; played with a fade another comes
    /// in as it goes, and neither Play's snapshot nor a save says it lost anything of the animator;
    /// and stopped, nothing plays. An entity with no animator says so.
    /// </summary>
    [Fact]
    public void AClipPlaysOnAnInstanceOfItsModel()
    {
        (World world, ulong door, ulong hinge) = Door();
        ClipId open = world.LoadClip("models/door.gltf#Open");
        Until(world, () => world.StateOf(open) == AssetState.Loaded);
        Assert.Equal("models/door.gltf#Open", world.PathOf(open));
        Assert.Equal("clip " + (open.Value & ((1UL << 56) - 1)), open.ToString());
        Assert.True(world.AnimatorOf(door).Idle);

        world.Play(door, open);
        Until(world, () => world.AnimatorOf(door).Finished);
        Assert.Equal(90f, Opened(world, hinge), 1f);

        AnimatorState state = world.AnimatorOf(door);
        Assert.Equal(open, state.Clip);
        PlayingClip main = Assert.Single(state.Clips);
        Assert.Equal((0.8f, true, false), (MathF.Round(main.Duration, 3), main.Main, main.Loops));

        ClipId close = world.LoadClip("models/door.gltf#Close");
        Until(world, () => world.StateOf(close) == AssetState.Loaded);
        world.Play(door, open, loop: true);
        world.Play(door, close, fade: 2f);
        world.RunBevyFrame();
        state = world.AnimatorOf(door);
        Assert.Equal(close, state.Clip);
        Assert.True(state.Plays(open) && state.Plays(close));

        // What the engine keeps of an animator it makes again: Play's snapshot and a save leave it
        // out without a word.
        using (WorldSnapshot snapshot = world.Snapshot())
        {
            Assert.DoesNotContain("Played", snapshot.Unkept);
        }

        SceneCapture saved = SceneFile.Save(world, [door, hinge], Path.Combine(_root, "door.scene"));
        Assert.DoesNotContain(saved.Notes, note => note.Contains("Played", StringComparison.Ordinal));

        world.Stop(door);
        Assert.True(world.AnimatorOf(door).Idle);
        Assert.Throws<AbyssException>(() => world.AnimatorOf(hinge));
        Assert.Throws<AbyssException>(() => world.Play(door, open, fade: -1f));
    }

    /// <summary>
    /// A system plays and stops a clip through its commands once it says it animates, getting the
    /// action each play is, and is refused where it does not.
    /// </summary>
    [Fact]
    public void ASystemPlaysAClipThroughItsCommands()
    {
        (World world, ulong door, ulong hinge) = Door();
        ClipId open = world.LoadClip("models/door.gltf#Open");
        Until(world, () => world.StateOf(open) == AssetState.Loaded);

        using var schedule = new Schedule(world);
        bool stop = false;
        bool loop = true;
        AnimationAction played = AnimationAction.None;
        schedule.Add("Opens", [world.Transform().Read()], context =>
        {
            if (stop)
            {
                context.Commands.Stop(door);
            }
            else
            {
                played = context.Commands.Play(door, open, fade: 0f, loop: loop);
            }
        }, structural: StructuralAccess.None.AndAnimate);
        schedule.Run(1f / 60f);
        Assert.True(world.AnimatorOf(door).Clips[0].Loops);
        AnimationAction first = played;
        Assert.Equal((door, ActionState.Playing), (first.Animator, world.StateOf(first)));

        // Played again while it plays, the clip carries on under a second action, which ends with the first.
        loop = false;
        schedule.Run(1f / 60f);
        Assert.False(world.AnimatorOf(door).Clips[0].Loops);
        Assert.NotEqual(first.Id, played.Id);
        Until(world, () => world.AnimatorOf(door).Finished);
        Assert.Equal(90f, Opened(world, hinge), 1f);
        Assert.Equal((ActionState.Played, ActionState.Played), (world.StateOf(first), world.StateOf(played)));

        stop = true;
        schedule.Run(1f / 60f);
        Assert.True(world.AnimatorOf(door).Idle);

        // Reported as a system's failure: one that did not say it animates, and a fade that is no time.
        var failures = new List<SystemFailure>();
        using var refused = new Schedule(world);
        refused.SystemFailed = failures.Add;
        refused.Add("Undeclared", [world.Transform().Read()], context => context.Commands.Play(door, open));
        refused.Add("Fades", [world.Transform().Read()], context => context.Commands.Play(door, open, fade: float.NaN), structural: StructuralAccess.None.AndAnimate);
        refused.Run(1f / 60f);
        Assert.Equal(2, failures.Count);
        Assert.Contains("playing a clip, which it did not declare", failures.Single(failure => failure.Exception is InvalidOperationException).Exception.Message, StringComparison.Ordinal);
        Assert.Contains("zero seconds or more", failures.Single(failure => failure.Exception is ArgumentOutOfRangeException).Exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A clip its model does not have fails, and the log lists the clips it has; a path naming no clip
    /// is refused.
    /// </summary>
    [Fact]
    public void AClipItsModelDoesNotHaveFails()
    {
        (World world, _, _) = Door();
        ClipId swing = world.LoadClip("models/door.gltf#Swing");
        Until(world, () => world.StateOf(swing) != AssetState.Loading);
        Assert.Equal(AssetState.Failed, world.StateOf(swing));
        Assert.Throws<AbyssException>(() => world.LoadClip("models/door.gltf"));
    }

    /// <summary>
    /// Clip settings: nothing to say for the defaults; the clips left out and those that loop, in
    /// their names' order, otherwise; a loop ticked and unticked; and two alike, list and all.
    /// </summary>
    [Fact]
    public void ClipSettingsSayWhatIsNotTheirDefaults()
    {
        Assert.Null(ClipSettings.Default.ToJson());
        Assert.True(ClipSettings.Default.SaysNothing);

        ClipSettings looped = ClipSettings.Default.WithLoop("Walk", true).WithLoop("Run", true);
        Assert.Equal(["Run", "Walk"], looped.Looped);
        Assert.Equal("""{"loop":["Run","Walk"]}""", looped.ToJson());
        Assert.True(looped.Loops("Walk"));
        Assert.Equal(["Run"], looped.WithLoop("Walk", false).Looped);
        Assert.Equal("""{"import":false}""", new ClipSettings(false, []).ToJson());

        Assert.Equal(looped, new ClipSettings(true, ["Run", "Walk"]));
        Assert.Equal(looped.GetHashCode(), new ClipSettings(true, ["Run", "Walk"]).GetHashCode());
        Assert.NotEqual(looped, new ClipSettings(false, ["Run", "Walk"]));
    }
}
