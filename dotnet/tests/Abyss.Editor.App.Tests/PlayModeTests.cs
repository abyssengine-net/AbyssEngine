using System.Numerics;
using System.Runtime.Intrinsics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Play, Pause, Step and Stop, on a grid of cubes that turn (<see cref="CubeGrid"/>).</summary>
[Collection(Abyss.Editor.Gui.Tests.GuiCollection.Name)]
public sealed class PlayModeTests
{
    private const float Frame = 1f / 60f;

    /// <summary>
    /// Nothing of the game runs while it is edited; a rotation set then is where Play turns the cube
    /// on from; and Stop puts it back where it was set.
    /// </summary>
    [Fact]
    public void NothingRunsWhileEditingPlayTurnsFromAnEditAndStopPutsItBack()
    {
        using World world = Made();
        (Scene scene, PlayMode play, Cube cube) = Open(world);

        Assert.Equal(GameMode.Editing, world.GameMode);

        // A quarter turn about X: nothing the spin would ever arrive at by itself.
        Quaternion set = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);
        cube.Rotation = set;

        Frames(world, scene, play, 3, Frame);
        Assert.Equal(set, cube.Rotation);

        List<string> notes = [];
        play.Play(notes);
        Assert.Empty(notes);
        Assert.Equal(PlayState.Playing, play.State);
        Assert.Equal(GameMode.Playing, world.GameMode);

        Frames(world, scene, play, 1, 0.25f);

        Quaternion expected = Quaternion.CreateFromAxisAngle(CubeGrid.Axis, 0.25f * cube.Speed) * set;
        Assert.True(
            MathF.Abs(Quaternion.Dot(expected, cube.Rotation)) > 0.99999f,
            $"turned to {cube.Rotation}, not on from the rotation set ({expected})");

        SnapshotRestore? restored = play.Stop();

        Assert.NotNull(restored);
        Assert.Equal(0, restored.Despawned);
        Assert.Equal(PlayState.Editing, play.State);
        Assert.Equal(GameMode.Editing, world.GameMode);
        Assert.Equal(set, cube.Rotation);
    }

    /// <summary>
    /// What a game made while it played and kept is let go of on Stop, and goes once nothing holds
    /// it; what it let go of of the scene's is kept again.
    /// </summary>
    /// <remarks>
    /// Without it every Play would leave behind every material its scripts copied, and a script that
    /// let go of the scene's own surface would leave the scene with one nothing kept.
    /// </remarks>
    [Fact]
    public void StopLetsGoOfWhatTheGameMadeAndKeepsWhatItLetGoOf()
    {
        using World world = Made();
        var made = new List<MaterialId>();
        var shared = new List<MaterialId>();
        (Scene scene, PlayMode play, _) = Open(world, [new PlayedPlugin("Tinting", () => new Tinting(made, shared))]);
        ulong cube;
        using (Query spinning = world.CreateQuery([world.Component<Spin>().Read()]))
        {
            cube = spinning.Resolve()[0].Entities[0];
        }

        MaterialId scenes = world.MaterialOf(cube)!.Value;

        play.Play([]);
        Frames(world, scene, play, 1, Frame);

        MaterialId copy = Assert.Single(made);
        Assert.Equal(copy, world.MaterialOf(cube));
        Assert.Equal(scenes, Assert.Single(shared));

        play.Stop();
        Frames(world, scene, play, 1, Frame);

        Assert.Equal(scenes, world.MaterialOf(cube));
        Assert.Equal(AssetState.Unloaded, world.StateOf(copy));
        Assert.Throws<Abyss.Native.AbyssException>(() => world.Release(copy));

        // Kept again: letting go of it now is the first time anybody has.
        world.Release(scenes);
    }

    /// <summary>Pause holds the game where it is, and Step gives it exactly one frame.</summary>
    [Fact]
    public void PauseHoldsTheGameAndStepGivesItOneFrame()
    {
        using World world = Made();
        (Scene scene, PlayMode play, Cube cube) = Open(world);

        play.Play([]);
        Frames(world, scene, play, 1, Frame);
        play.Pause(true);
        Assert.Equal(GameMode.Paused, world.GameMode);

        Quaternion held = cube.Rotation;
        Frames(world, scene, play, 3, Frame);
        Assert.Equal(held, cube.Rotation);

        play.Step([]);
        Assert.Equal(GameMode.Paused, world.GameMode);
        Frames(world, scene, play, 1, Frame);
        Assert.Equal(GameMode.Playing, world.GameMode);

        Quaternion stepped = cube.Rotation;
        Assert.NotEqual(held, stepped);
        Assert.Equal(PlayState.Paused, play.State);

        // Held again from the next frame on, both halves.
        Frames(world, scene, play, 3, Frame);
        Assert.Equal(stepped, cube.Rotation);
        Assert.Equal(GameMode.Paused, world.GameMode);
    }

    /// <summary>Step from the scene plays the game, held on its first frame.</summary>
    [Fact]
    public void StepFromTheScenePlaysTheGameHeld()
    {
        using World world = Made();
        (Scene scene, PlayMode play, Cube cube) = Open(world);
        Quaternion before = cube.Rotation;

        play.Step([]);
        Frames(world, scene, play, 2, Frame);

        Assert.Equal(PlayState.Paused, play.State);
        Assert.NotEqual(before, cube.Rotation);

        play.Stop();
        Assert.Equal(before, cube.Rotation);
    }

    /// <summary>A plugin that does not build is said, and the others play.</summary>
    [Fact]
    public void APluginThatDoesNotBuildIsSaidAndTheOthersPlay()
    {
        using World world = Made();

        var scene = new Scene(world);
        _ = new CubeGrid(world, scene.Id, 4);
        using var play = new PlayMode(
            world,
            [new PlayedPlugin("Broken", () => new Broken()), new PlayedPlugin("Spinning", () => new Spinning())],
            scene.Camera,
            []);
        var cube = new Cube(world);
        Quaternion before = cube.Rotation;

        List<string> notes = [];
        play.Play(notes);
        Frames(world, scene, play, 1, Frame);

        string note = Assert.Single(notes);
        Assert.StartsWith("Broken could not be built", note, StringComparison.Ordinal);
        Assert.NotEqual(before, cube.Rotation);
    }

    /// <summary>Stop with nothing playing does nothing.</summary>
    [Fact]
    public void StopWithNothingPlayingDoesNothing()
    {
        using World world = Made();
        (_, PlayMode play, _) = Open(world);

        Assert.Null(play.Stop());
        Assert.Equal(PlayState.Editing, play.State);
    }

    /// <summary>
    /// What always runs turns the cubes while the scene is edited, and on through Play; Stop puts
    /// back where they were at Play, takes away only what Play registered, and they go on turning.
    /// </summary>
    [Fact]
    public void WhatAlwaysRunsRunsWhileEditingAndStopKeepsIt()
    {
        using World world = Made();
        (Scene scene, PlayMode play, Cube cube) = Open(world, [Always()]);
        Quaternion opened = cube.Rotation;

        Frames(world, scene, play, 1, Frame);
        Quaternion edited = cube.Rotation;
        Assert.NotEqual(opened, edited);

        int registered = world.SystemCount;
        play.Play([]);
        Frames(world, scene, play, 2, Frame);
        Assert.NotEqual(edited, cube.Rotation);

        play.Stop();
        Assert.Equal(edited, cube.Rotation);
        Assert.Equal(registered, world.SystemCount);

        Frames(world, scene, play, 1, Frame);
        Assert.NotEqual(edited, cube.Rotation);
    }

    /// <summary>A pause holds what always runs with the rest of the game, and a step moves both.</summary>
    [Fact]
    public void APauseHoldsWhatAlwaysRunsToo()
    {
        using World world = Made();
        (Scene scene, PlayMode play, Cube cube) = Open(world, [Always()]);

        play.Play([]);
        play.Pause(true);
        Quaternion held = cube.Rotation;
        Frames(world, scene, play, 3, Frame);
        Assert.Equal(held, cube.Rotation);

        play.Step([]);
        Frames(world, scene, play, 1, Frame);
        Assert.NotEqual(held, cube.Rotation);
    }

    /// <summary>
    /// What always runs and did not build is said when the game is opened, since that is when it is
    /// built, and Play does not build it again.
    /// </summary>
    [Fact]
    public void WhatAlwaysRunsIsBuiltOnceWhenTheGameIsOpened()
    {
        using World world = Made();
        var scene = new Scene(world);
        _ = new CubeGrid(world, scene.Id, 4);
        int built = 0;

        List<string> opened = [];
        using var play = new PlayMode(
            world,
            [
                new PlayedPlugin("Broken", () => new Broken(), Always: true),
                new PlayedPlugin("Counted", () => new Counted(() => built++), Always: true),
            ],
            scene.Camera,
            opened);

        Assert.Equal("Broken could not be built, so it is not running: nothing to build", Assert.Single(opened));
        Assert.Equal(1, built);

        List<string> played = [];
        play.Play(played);
        play.Stop();
        play.Play(played);

        Assert.Empty(played);
        Assert.Equal(1, built);
    }

    /// <summary>
    /// A reload builds what always runs again from the plugins it is given and lets go of every
    /// system the old ones had - and is refused while the game plays.
    /// </summary>
    [Fact]
    public void AReloadBuildsWhatAlwaysRunsAgainFromTheNewPlugins()
    {
        using World world = Made();
        (Scene scene, PlayMode play, Cube cube) = Open(world, [Always()]);
        int spinning = world.SystemCount;
        int built = 0;

        List<string> notes = [];
        play.Reload([new PlayedPlugin("Counted", () => new Counted(() => built++), Always: true)], notes);

        Assert.Empty(notes);
        Assert.Equal(1, built);
        Assert.True(world.SystemCount < spinning, "the old spin's systems are let go of");

        Quaternion held = cube.Rotation;
        Frames(world, scene, play, 2, Frame);
        Assert.Equal(held, cube.Rotation);

        play.Play([]);
        Assert.Throws<InvalidOperationException>(() => play.Reload([], []));
    }

    /// <summary>
    /// Play starts the game in one order, a game on its own's, whatever order its parts joined in: where its
    /// files are, its code read afresh, what holds the old code stopped before the fresh one is taken and
    /// what always runs built from it, its settings, then its own plugins. Stop goes back the other way: its
    /// plugins stopped, then each part's put back, the last set up first. Step from editing starts it the
    /// same way, every part and the code, as Play does.
    /// </summary>
    [Fact]
    public void PlayAndStepStartTheGameInOneOrderAndStopGoesBackTheOtherWay()
    {
        using World world = Made();
        List<string> said = [];
        PlayedPlugin[] plugins =
        [
            new PlayedPlugin("Always", () => new Told("always", said), Always: true),
            new PlayedPlugin("Played", () => new Told("played", said)),
        ];
        (Scene scene, PlayMode play, _) = Open(world, plugins);
        play.Join(new PlayPart("Settings", PlayPhase.Settings, _ => said.Add("settings"), () => said.Add("settings back")));
        play.Join(new PlayPart("Files", PlayPhase.Assets, _ => said.Add("files"), () => said.Add("files back")));
        play.Join(new PlayPart("Clock", PlayPhase.Settings, _ => said.Add("clock"), () => said.Add("clock back")));
        play.Code = new PlayCode(
            _ =>
            {
                said.Add("read");
                return true;
            },
            _ =>
            {
                said.Add("taken");
                return plugins;
            });
        said.Clear();

        string[] started = ["files", "read", "always stopping", "taken", "always built", "settings", "clock", "played built"];
        List<string> notes = [];
        play.Play(notes);
        Assert.Empty(notes);
        Assert.Equal(started, said);

        said.Clear();
        Frames(world, scene, play, 2, Frame);
        play.Stop();
        Assert.Equal(["played stopping", "clock back", "settings back", "files back"], said);

        said.Clear();
        play.Step(notes);
        Assert.Empty(notes);
        Assert.Equal(started, said);
        Assert.Equal(PlayState.Paused, play.State);
    }

    /// <summary>
    /// A second Play starts the game as the first did, with its code taken afresh each time and with the code
    /// as it is: as many systems, the same entities - the one the game made gone - as many services, and what
    /// always runs built once a Play where the code is taken again; nothing of the first Play's left behind.
    /// </summary>
    [Fact]
    public void ASecondPlayStartsAsTheFirst()
    {
        foreach (bool afresh in new[] { false, true })
        {
            using World world = Made();
            List<string> said = [];
            PlayedPlugin[] plugins =
            [
                Always(),
                new PlayedPlugin("Always", () => new Told("always", said), Always: true),
                new PlayedPlugin("Spinning", () => new Spinning()),
                new PlayedPlugin("Leaving", () => new Leaving()),
            ];
            (Scene scene, PlayMode play, _) = Open(world, plugins);
            if (afresh)
            {
                play.Code = new PlayCode(_ => true, _ => plugins);
            }

            (int Systems, int Seen, int Services) Now() => (world.SystemCount, Seen(world), world.Services.Count);
            (int Systems, int Seen, int Services, int Built) Played()
            {
                said.Clear();
                play.Play([]);
                Frames(world, scene, play, 3, Frame);
                (int systems, int seen, int services) = Now();
                return (systems, seen, services, said.Count(line => line == "always built"));
            }

            (int Systems, int Seen, int Services) edited = Now();
            (int Systems, int Seen, int Services, int Built) first = Played();
            play.Stop();
            Assert.Equal(edited, Now());
            (int Systems, int Seen, int Services, int Built) second = Played();
            play.Stop();
            Assert.Equal(edited, Now());
            play.Dispose();

            Assert.Equal(first, second);
            Assert.Equal(afresh ? 1 : 0, second.Built);
        }
    }

    /// <summary>A plugin that says what happens to it, by its name: built, and stopping.</summary>
    private sealed class Told(string name, List<string> said) : IPlugin
    {
        public void Build(Schedule schedule) => said.Add($"{name} built");

        public void Stopping(World world) => said.Add($"{name} stopping");
    }

    /// <summary>A plugin that leaves things behind as the game starts, for Stop to take away: an entity, and a service.</summary>
    private sealed class Leaving : IPlugin
    {
        public void Build(Schedule schedule)
        {
        }

        public void Started(World world)
        {
            CommandBuffer commands = world.CreateCommandBuffer();
            SpawnBatch made = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
            made.GetSpan<Transform>(0)[0] = Transform.Identity;
            world.Apply(commands);
            world.Services.Add(new Left());
        }
    }

    /// <summary>A service the game added as it played.</summary>
    private sealed class Left;

    /// <summary>
    /// A plugin is said to run always when its type is marked so, and to be the editor's own when it is
    /// marked that, which it is alone even when it is marked to run always too.
    /// </summary>
    [Fact]
    public void APluginRunsAlwaysWhenItsTypeIsMarked()
    {
        Assert.True(PlayedPlugin.Named(new AbyssPluginAttribute<AlwaysSpinning>()).Always);
        Assert.False(PlayedPlugin.Named(new AbyssPluginAttribute<Spinning>()).Always);
        Assert.Equal(nameof(AlwaysSpinning), PlayedPlugin.Named(new AbyssPluginAttribute<AlwaysSpinning>()).Name);

        Assert.False(PlayedPlugin.Named(new AbyssPluginAttribute<AlwaysSpinning>()).EditorOnly);
        Assert.False(PlayedPlugin.Named(new AbyssPluginAttribute<Spinning>()).EditorOnly);
        Assert.Equal((false, true), Marks(PlayedPlugin.Named(new AbyssPluginAttribute<EditorSpinning>())));
        Assert.Equal((false, true), Marks(PlayedPlugin.Named(new AbyssPluginAttribute<EditorAlwaysSpinning>())));

        static (bool Always, bool EditorOnly) Marks(PlayedPlugin plugin) => (plugin.Always, plugin.EditorOnly);
    }

    /// <summary>
    /// The editor's own is built once, when the game is opened, and runs on every frame - while the
    /// game is edited, played and paused, and after Stop - and Stop leaves its systems; a plugin of
    /// its that does not build is said then, as not running.
    /// </summary>
    [Fact]
    public void TheEditorsOwnRunsWhetherTheGameIsEditedPlayedOrPaused()
    {
        using World world = Made();
        var scene = new Scene(world);
        _ = new CubeGrid(world, scene.Id, 4);
        int built = 0;
        int runs = 0;

        List<string> opened = [];
        using var play = new PlayMode(
            world,
            [
                new PlayedPlugin("Spinning", () => new Spinning()),
                new PlayedPlugin("Counting", () => new Drawing(Blue, () => built++, () => runs++), EditorOnly: true),
                new PlayedPlugin("Broken", () => new Broken(), EditorOnly: true),
            ],
            scene.Camera,
            opened);

        Assert.Equal("Broken could not be built, so it is not running: nothing to build", Assert.Single(opened));
        Assert.Equal(1, built);
        Assert.Equal(0, runs);

        Frames(world, scene, play, 1, Frame);
        Assert.Equal(1, runs);

        int registered = world.SystemCount;
        play.Play([]);
        Frames(world, scene, play, 2, Frame);
        Assert.Equal(3, runs);

        play.Pause(true);
        Frames(world, scene, play, 2, Frame);
        Assert.Equal(5, runs);

        play.Stop();
        Assert.Equal(registered, world.SystemCount);
        Frames(world, scene, play, 1, Frame);
        Assert.Equal(6, runs);

        play.Play([]);
        play.Stop();
        Assert.Equal(1, built);
    }

    /// <summary>
    /// What the game's C# draws is handed on: what always runs, then what Play built, then the
    /// editor's own, each as it last ran - so what the game drew is kept while it is paused, while the
    /// editor's own goes on drawing, and what Play built draws nothing after Stop.
    /// </summary>
    [Fact]
    public void WhatEachPartDrewIsHandedOnAsItLastRan()
    {
        using World world = Made();
        (Scene scene, PlayMode play, _) = Open(
            world,
            [
                new PlayedPlugin("Played", () => new Drawing(Red)),
                new PlayedPlugin("Always", () => new Drawing(Green), Always: true),
                new PlayedPlugin("Editor", () => new Drawing(Blue), EditorOnly: true),
            ]);

        Assert.Empty(Drawn(play));

        Frames(world, scene, play, 1, Frame);
        Assert.Equal([(Green, 1f), (Blue, 1f)], Drawn(play));

        play.Play([]);
        Frames(world, scene, play, 2, Frame);
        Assert.Equal([(Green, 3f), (Red, 2f), (Blue, 3f)], Drawn(play));

        play.Pause(true);
        Frames(world, scene, play, 2, Frame);
        Assert.Equal([(Green, 3f), (Red, 2f), (Blue, 5f)], Drawn(play));

        play.Stop();
        Frames(world, scene, play, 1, Frame);
        Assert.Equal([(Green, 4f), (Blue, 6f)], Drawn(play));

        List<GizmoSegment> into = [default];
        Assert.Equal(2, play.Drawn(into));
        Assert.Equal(3, into.Count);
    }

    /// <summary>
    /// A fixed step runs the fixed systems of what always runs unless the game is paused, of what Play
    /// built only while it plays, and of the editor's own whatever it does - each given the step, and
    /// each only once its schedule has run a frame.
    /// </summary>
    [Fact]
    public void AFixedStepRunsEachPartsFixedSystemsAsItsFramesRun()
    {
        using World world = Made();
        var steps = new List<(string Part, float Step)>();
        (Scene scene, PlayMode play, _) = Open(
            world,
            [
                new PlayedPlugin("Played", () => new Stepping("played", steps)),
                new PlayedPlugin("Always", () => new Stepping("always", steps), Always: true),
                new PlayedPlugin("Editor", () => new Stepping("editor", steps), EditorOnly: true),
            ]);

        play.Fixed(0.02f);
        Assert.Empty(steps);

        Frames(world, scene, play, 1, Frame);
        play.Fixed(0.02f);
        Assert.Equal([("always", 0.02f), ("editor", 0.02f)], steps);

        steps.Clear();
        play.Play([]);
        play.Fixed(0.02f);
        Assert.Equal([("always", 0.02f), ("editor", 0.02f)], steps);

        Frames(world, scene, play, 1, Frame);
        steps.Clear();
        play.Fixed(0.02f);
        Assert.Equal([("always", 0.02f), ("played", 0.02f), ("editor", 0.02f)], steps);

        steps.Clear();
        play.Pause(true);
        play.Fixed(0.02f);
        Assert.Equal([("editor", 0.02f)], steps);
    }

    /// <summary>
    /// Where the engine runs the world's frames, what the game plays runs on the game's time, which
    /// a time scale of zero holds, and the editor's own on the time that really passed.
    /// </summary>
    [Fact]
    public void TheGamePlaysOnItsOwnTimeAndTheEditorsOwnOnTheReal()
    {
        using World world = Made();
        var played = new List<float>();
        var edited = new List<float>();
        (_, PlayMode play, _) = Open(
            world,
            [
                new PlayedPlugin("Played", () => new Timed(played)),
                new PlayedPlugin("Editor", () => new Timed(edited), EditorOnly: true),
            ]);
        world.UseTimeSettings(new TimeSettings { TimeScale = 0 });
        play.Play([]);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        world.RunFrameLoop(delta =>
        {
            play.Frame(delta);
            return clock.ElapsedMilliseconds > 100;
        });

        Assert.NotEmpty(played);
        Assert.All(played, delta => Assert.Equal(0f, delta));
        Assert.True(edited.Sum() > 0.05f, $"{edited.Sum()} s for the editor's own");
    }

    /// <summary>
    /// A reload builds the editor's own again from the plugins it is given, and the old one's systems
    /// and what they drew are gone with it.
    /// </summary>
    [Fact]
    public void AReloadBuildsTheEditorsOwnAgain()
    {
        using World world = Made();
        int before = 0;
        int after = 0;
        (Scene scene, PlayMode play, _) = Open(world, [new PlayedPlugin("Old", () => new Drawing(Blue, () => before++), EditorOnly: true)]);

        Frames(world, scene, play, 1, Frame);
        Assert.Equal([(Blue, 1f)], Drawn(play));

        play.Reload([new PlayedPlugin("New", () => new Drawing(Red, () => after++), EditorOnly: true)], []);
        Assert.Equal((1, 1), (before, after));
        Assert.Empty(Drawn(play));

        Frames(world, scene, play, 1, Frame);
        Assert.Equal([(Red, 1f)], Drawn(play));
    }

    /// <summary>
    /// The overlay gives what the game's Rust drew with Bevy's gizmos, then what its C# drew with its
    /// own; and what it is told is picked is what both read, the C# from the frame after.
    /// </summary>
    [Fact]
    public void TheOverlayGivesWhatTheRustAndTheCSharpDrew()
    {
        using World world = Made();
        (Scene scene, PlayMode play, _) = Open(world, [new PlayedPlugin("Picked", () => new PickedDrawing(), EditorOnly: true)]);
        var overlay = new WorldOverlay(world) { Drawn = play.Drawn };
        ulong boxed = Boxed(world);

        Frames(world, scene, play, 2, Frame);
        Assert.Equal(12, overlay.GameGizmos([boxed]).Length);

        Frames(world, scene, play, 1, Frame);
        ReadOnlySpan<GizmoSegment> both = overlay.GameGizmos([boxed]);
        Assert.Equal(13, both.Length);
        Assert.Equal(new Vector3(2f), Vector3.Abs(both[0].From));
        Assert.Equal((Vector3.Zero, Vector3.UnitY, Red), (both[12].From, both[12].To, both[12].FromColor));

        Assert.Equal(13, overlay.GameGizmos([]).Length);
        Frames(world, scene, play, 1, Frame);
        Assert.Equal(12, overlay.GameGizmos([]).Length);

        Assert.Equal(12, new WorldOverlay(world).GameGizmos([]).Length);
    }

    private static readonly Vector4 Red = new(1f, 0f, 0f, 1f);
    private static readonly Vector4 Green = new(0f, 1f, 0f, 1f);
    private static readonly Vector4 Blue = new(0f, 0f, 1f, 1f);

    /// <summary>Each line handed on, as its color and how far along X it goes.</summary>
    private static List<(Vector4 Color, float Far)> Drawn(PlayMode play)
    {
        List<GizmoSegment> lines = [];
        play.Drawn(lines);
        return [.. lines.Select(line => (line.FromColor, line.To.X))];
    }

    /// <summary>
    /// An entity with Bevy's box for what it draws, seen, and asking for its box to be drawn, two
    /// across: what a renderer would have worked out for a mesh, written by hand.
    /// </summary>
    private static ulong Boxed(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        // Its ViewVisibility it has already, as every entity with a transform has a visibility.
        foreach (string component in new[] { "Aabb", "ShowAabbGizmo" })
        {
            Assert.True(world.AddComponent(entity, world.ComponentByName(component)!.Value), component);
        }

        ComponentLayout box = world.LayoutOf("Aabb");
        foreach (string half in new[] { "half_extents.x", "half_extents.y", "half_extents.z" })
        {
            world.WriteComponent(entity, box.Id, box[half].Offset, BitConverter.GetBytes(2f));
        }

        ComponentLayout seen = world.LayoutOf("ViewVisibility");
        world.WriteComponent(entity, seen.Id, seen.Fields[0].Offset, [1]);
        return entity;
    }

    /// <summary>
    /// A scene the game loads in place of the open one unloads that one; Stop takes away what the
    /// game loaded - shown or still loading - and puts the open scene back, as a new entity the
    /// editor follows, with everything that was in it, seen again. Whether the unload had finished
    /// or was halfway through.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StopPutsBackTheSceneAGameLoadedAnotherInPlaceOf(bool finished)
    {
        string assets = Path.Combine(Path.GetTempPath(), $"abyss-play-scenes-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(assets, "scenes"));
        File.WriteAllText(
            Path.Combine(assets, "scenes", "level.scene"),
            """{ "abyssScene": 1, "entities": [ { "name": "Floor", "transform": {} } ] }""");

        try
        {
            using World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
            (Scene scene, PlayMode play, Cube _) = Open(world);
            SceneId open = scene.Id;
            int inIt = world.EntitiesIn(open).Length;
            int seen = Seen(world);

            play.Play([]);
            world.SceneLoader.Budget = TimeSpan.Zero;
            SceneId level = world.SceneLoader.Load("scenes/level.scene");

            for (int step = 0; step < 10_000; step++)
            {
                world.SceneLoader.Step();
                SceneState state = world.SceneLoader.StateOf(open);
                if (finished ? state == SceneState.None : state == SceneState.Unloading && world.EntitiesIn(open).Length < inIt)
                {
                    break;
                }

                Thread.Sleep(0);
            }

            Assert.Equal(SceneState.Active, world.SceneLoader.StateOf(level));
            Assert.Equal(finished, !world.Scenes().Contains(open));

            // And one more the game asked for, not yet begun when it stops.
            world.SceneLoader.Load("scenes/level.scene", SceneMode.Additive);

            SnapshotRestore restored = Assert.IsType<SnapshotRestore>(play.Stop());
            scene.Respawned(restored.Respawned);

            Assert.False(world.SceneLoader.IsBusy);
            Assert.Equal([scene.Id], world.Scenes());
            Assert.Equal(finished, scene.Id != open);
            Assert.Equal(inIt, world.EntitiesIn(scene.Id).Length);
            Assert.False(world.IsSceneLoading(scene.Id));
            Assert.Equal(seen, Seen(world));
        }
        finally
        {
            Directory.Delete(assets, recursive: true);
        }
    }

    /// <summary>
    /// A plugin that keeps a resource registers it and gives it a value as it is built at every Play:
    /// the same resource each time, its value there to count with at every Play, and taken away at
    /// every Stop.
    /// </summary>
    /// <remarks>
    /// What the sample's moons do. The second Play's value was lost as it was given: the resource's
    /// entity kept Bevy's marker after Stop, and marking it again took the value off.
    /// </remarks>
    [Fact]
    public void AResourceAPluginKeepsIsThereAtEveryPlay()
    {
        using World world = Made();
        (Scene scene, PlayMode play, Cube _) = Open(world, [new PlayedPlugin("Counting", () => new Counting())]);

        for (int round = 0; round < 3; round++)
        {
            play.Play([]);
            Frames(world, scene, play, 2, Frame);

            ResourceType<Count> count = world.Resource<Count>();
            Assert.Equal(2, world.ResourceValue(count).Frames);

            play.Stop();
            Assert.False(world.HasResource(count), $"round {round}: the game's, so Stop takes it away");
        }
    }

    /// <summary>How many frames the game has played.</summary>
    private struct Count
    {
        public int Frames;
    }

    /// <summary>A plugin that counts the frames the game plays in a resource it registers as it is built.</summary>
    private sealed class Counting : IPlugin
    {
        public void Build(Schedule schedule)
        {
            ResourceType<Count> count = schedule.World.RegisterResource<Count>();
            schedule.World.InsertResource(count);
            schedule.Add("Count", [], default, [count.Write()], static context => context.ResourceMut<Count>(0).Value.Frames++);
        }
    }

    /// <summary>How many entities with a transform a game's system would see.</summary>
    private static int Seen(World world)
    {
        using Query query = world.CreateQuery(world.Transform().Read());
        return query.Resolve().EntityCount;
    }

    private static PlayedPlugin Always() => PlayedPlugin.Named(new AbyssPluginAttribute<AlwaysSpinning>());

    private static (Scene Scene, PlayMode Play, Cube Cube) Open(World world) =>
        Open(world, [new PlayedPlugin("Spinning", () => new Spinning())]);

    /// <summary>A world as the editor makes one, less the window and the renderer.</summary>
    private static World Made() => World.Create(new WorldSetup { Assets = new AssetSetup() });

    private static (Scene Scene, PlayMode Play, Cube Cube) Open(World world, IReadOnlyList<PlayedPlugin> plugins)
    {
        var scene = new Scene(world);
        _ = new CubeGrid(world, scene.Id, 4);

        var play = new PlayMode(world, plugins, scene.Camera, []);
        return (scene, play, new Cube(world));
    }

    /// <summary>Frames as the editor has them: Bevy's, whose <c>First</c> is where a step starts and ends, then the game's C#.</summary>
    private static void Frames(World world, Scene scene, PlayMode play, int count, float delta)
    {
        for (int frame = 0; frame < count; frame++)
        {
            Assert.True(world.RunBevyFrame());
            play.Frame(delta);
            scene.Step(new Vector3(0f, 0f, scene.Framed), Quaternion.Identity, new SceneProjection(MathF.PI / 4f, 0.1f, 1000f, 0f));
        }
    }

    /// <summary>
    /// A game's async code runs while it plays - its start, its flow going on over frames, its
    /// service found - and Stop ends it: its stop said, its flow going no further however many frames
    /// follow, and what it added beside the world taken away and disposed. Played again, it starts afresh.
    /// </summary>
    [Fact]
    public void StopEndsWhatTheGamesAsyncCodeWasDoing()
    {
        using World world = Made();
        var counted = new FlowCounted();
        (Scene scene, PlayMode play, _) = Open(world, [new PlayedPlugin("Counting", () => new FlowCounting(counted))]);

        Frames(world, scene, play, 3, Frame);
        Assert.Equal(0, counted.Frames);

        play.Play([]);
        Frames(world, scene, play, 5, Frame);
        Assert.True(counted.Frames >= 3, $"{counted.Frames} frames counted");
        Assert.Equal(["started"], counted.Said);
        Assert.True(world.Services.TryGet(out Tally? tally));

        play.Stop();
        int stopped = counted.Frames;
        Frames(world, scene, play, 5, Frame);

        Assert.Equal(stopped, counted.Frames);
        Assert.Equal(["started", "stopping"], counted.Said);
        Assert.True(tally.Disposed);
        Assert.False(world.Services.TryGet(out Tally? _));

        play.Play([]);
        Frames(world, scene, play, 3, Frame);
        Assert.True(counted.Frames > stopped);
        play.Stop();
    }

    private sealed class FlowCounted
    {
        public int Frames { get; set; }

        public List<string> Said { get; } = [];
    }

    private sealed class Tally : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }

    /// <summary>A game counting its frames in a flow, with a service of its own.</summary>
    private sealed class FlowCounting(FlowCounted counted) : IPlugin
    {
        public void Build(Schedule schedule)
        {
            schedule.World.Services.Add(new Tally());
            schedule.AddFlow("Count", async flow =>
            {
                while (true)
                {
                    await flow.NextFrame();
                    counted.Frames++;
                }
            });
        }

        public void Started(World world) => counted.Said.Add("started");

        public void Stopping(World world) => counted.Said.Add("stopping");
    }

    /// <summary>A plugin that throws as it is built.</summary>
    private sealed class Broken : IPlugin
    {
        public void Build(Schedule schedule) => throw new InvalidOperationException("nothing to build");
    }

    /// <summary>
    /// A plugin whose system, the first time it runs, gives the first spinning cube a copy of its
    /// material, keeps the copy, and lets go of the material the scene gave the cube.
    /// </summary>
    private sealed class Tinting(List<MaterialId> made, List<MaterialId> shared) : IPlugin
    {
        public void Build(Schedule schedule) =>
            schedule.Add(
                "Tinting",
                [schedule.World.Component<Spin>().Read()],
                context =>
                {
                    if (made.Count > 0)
                    {
                        return;
                    }

                    ulong cube = context.Chunks[0].Entities[0];
                    MaterialId scenes = context.Assets.MaterialOf(cube)!.Value;
                    MaterialId copy = context.Assets.CopyMaterial(scenes);

                    context.Commands.SetMaterial(cube, copy);
                    context.Assets.Release(scenes);
                    made.Add(copy);
                    shared.Add(scenes);
                },
                structural: StructuralAccess.None.AndSetMaterial);
    }

    /// <summary>A plugin that adds nothing, and says each time it is built.</summary>
    private sealed class Counted(Action built) : IPlugin
    {
        public void Build(Schedule schedule) => built();
    }

    /// <summary>The grid's spin, marked to run while the scene is edited too.</summary>
    [ExecuteAlways]
    private sealed class AlwaysSpinning : IPlugin
    {
        public void Build(Schedule schedule) => new Spinning().Build(schedule);
    }

    /// <summary>The grid's spin, marked the editor's alone.</summary>
    [EditorOnly]
    private sealed class EditorSpinning : IPlugin
    {
        public void Build(Schedule schedule) => new Spinning().Build(schedule);
    }

    /// <summary>The grid's spin, marked the editor's alone and to run always.</summary>
    [EditorOnly]
    [ExecuteAlways]
    private sealed class EditorAlwaysSpinning : IPlugin
    {
        public void Build(Schedule schedule) => new Spinning().Build(schedule);
    }

    /// <summary>
    /// A plugin whose one system draws a line from the middle of the world along X, as far as it has
    /// run; it says each time it is built and each time its system runs.
    /// </summary>
    private sealed class Drawing(Vector4 color, Action? built = null, Action? ran = null) : IPlugin
    {
        public void Build(Schedule schedule)
        {
            built?.Invoke();
            int runs = 0;
            schedule.Add("Drawing", [schedule.World.Transform().Read()], context =>
            {
                runs++;
                ran?.Invoke();
                context.Gizmos.Line(Vector3.Zero, new Vector3(runs, 0f, 0f), color);
            });
        }
    }

    /// <summary>A plugin whose one system says the time it was given each frame.</summary>
    private sealed class Timed(List<float> deltas) : IPlugin
    {
        public void Build(Schedule schedule) =>
            schedule.Add("Timed", [schedule.World.Transform().Read()], context => deltas.Add(context.DeltaTime));
    }

    /// <summary>A plugin whose one fixed system says which part it is of, and the step it was given.</summary>
    private sealed class Stepping(string part, List<(string Part, float Step)> steps) : IPlugin
    {
        public void Build(Schedule schedule) =>
            schedule.Fixed.Add(part, [schedule.World.Transform().Read()], context => steps.Add((part, context.DeltaTime)));
    }

    /// <summary>A plugin whose one system draws a red line up from the middle of the world for each entity picked.</summary>
    private sealed class PickedDrawing : IPlugin
    {
        public void Build(Schedule schedule) =>
            schedule.Add("Picked", [schedule.World.Transform().Read()], context =>
            {
                foreach (ulong _ in context.Selection.Selected)
                {
                    context.Gizmos.Line(Vector3.Zero, Vector3.UnitY, Red);
                }
            });
    }

    /// <summary>The first of the grid's cubes: its rotation, and how fast it turns.</summary>
    private sealed class Cube(World world)
    {
        private readonly Query _cubes = world.CreateQuery([world.Transform().Write(), world.Component<Spin>().Read()]);

        public Quaternion Rotation
        {
            get => _cubes.Resolve()[0].GetSpan<Transform>(0)[0].Rotation;
            set => _cubes.Resolve()[0].GetSpan<Transform>(0)[0].Rotation = value;
        }

        public float Speed => _cubes.Resolve()[0].GetReadOnlySpan<Spin>(1)[0].Speed;
    }
}
