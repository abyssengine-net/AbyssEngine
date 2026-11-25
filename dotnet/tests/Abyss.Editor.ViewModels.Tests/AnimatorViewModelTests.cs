using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>A hero's movement, as a game's component a condition reads.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Stride
{
    /// <summary>How fast it goes.</summary>
    public float Speed;

    /// <summary>Whether it stands on something.</summary>
    public bool Grounded;
}

/// <summary>
/// The Animator panel's view model: a controller followed from a file or an entity, its states and
/// its layer edited — each edit the file before and after, written and shown — rows a state that
/// always holds hides, a file changed elsewhere read again, conditions checked by the world and
/// fields suggested, blend spaces made, placed and given points, and what the animator followed
/// plays shown only while the game plays.
/// </summary>
public sealed class AnimatorViewModelTests : IDisposable
{
    private const string Path = "animators/hero.controller";

    private const string Hero = """
        { "abyssController": 1, "layers": [ { "name": "Base", "fade": 0.25, "fades": [ { "from": "Jump", "to": "Fall", "seconds": 0.1 }, { "to": "Jump", "seconds": 0.05 } ],
          "states": [
            { "name": "Fall", "when": "!Stride.Grounded && Stride.Speed < -2", "clip": "models/hero.glb#Fall" },
            { "name": "Jump", "when": "!Stride.Grounded", "clip": "models/hero.glb#Jump" },
            { "name": "Idle", "clip": "models/hero.glb#Idle" } ] } ] }
        """;

    private readonly string _assets = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"abyss-animator-vm-{Guid.NewGuid():N}", "assets");
    private readonly List<World> _worlds = [];
    private readonly List<Change> _changes = [];
    private readonly List<InspectedFileViewModel?> _picked = [];
    private bool _playing;

    public AnimatorViewModelTests()
    {
        Directory.CreateDirectory(System.IO.Path.Combine(_assets, "animators"));
        File.WriteAllText(System.IO.Path.Combine(_assets, Path), Hero);
    }

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(System.IO.Path.GetDirectoryName(_assets)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private AnimatorViewModel Animator(IEngineGateway? engine = null, AssetDatabase? database = null)
    {
        var animator = new AnimatorViewModel(
            engine ?? new Nowhere(),
            () => _assets,
            () => database ?? AssetDatabase.Empty,
            () => [new ClipChoice("models/hero.glb#Run", AssetGuid.Parse("6d33cf113bfc4cd183855291b38be3c0"), "Run")],
            () => _playing,
            () => [new ModelChoice("models/hero.glb", HeroModel)],
            model => model == "models/hero.glb" ? HeroBones : []);
        // Each change written as it is made, as the editor writes it on its way to the history.
        animator.Changed += change =>
        {
            _changes.Add(change);
            if (change is ControllerFileChange written)
            {
                Assert.True(animator.Write(written.Path, written.After));
            }
        };
        animator.PickedChanged += _picked.Add;
        return animator;
    }

    private static readonly AssetGuid HeroModel = AssetGuid.Parse("6d33cf113bfc4cd183855291b38be3c0");

    /// <summary>The hero's bones, in its tree's order: its hips, its spine with a neck and head and an arm on it, and its legs.</summary>
    private static readonly MaskBone[] HeroBones =
    [
        new("Hips", 0, 7),
        new("Spine", 1, 5),
        new("Neck", 2, 4),
        new("Head", 3, 4),
        new("Arm", 2, 5),
        new("Leg.L", 1, 6),
        new("Leg.R", 1, 7),
    ];

    private string OnDisk => File.ReadAllText(System.IO.Path.Combine(_assets, Path));

    private void Commit() => _changes.Clear();

    /// <summary>A file followed shows its layer and states; a state or the layer picked is what the Inspector shows, and either let go of says so.</summary>
    [Fact]
    public void AFileFollowedShowsItsStatesAndAPickIsWhatTheInspectorShows()
    {
        AnimatorViewModel animator = Animator();
        Assert.Null(animator.Document);
        Assert.Equal("Nothing is followed.", animator.WhyNot);

        animator.FollowFile(Path);
        Assert.Equal(Path, animator.Path);
        Assert.Null(animator.WhyNot);
        Assert.Equal(["Fall", "Jump", "Idle"], animator.Shown!.States.Select(state => state.Name));

        animator.PickState(1);
        Assert.Equal(1, animator.Picked);
        Assert.Same(animator.StateInspection, Assert.Single(_picked));
        Assert.Equal(("Jump", "Animator State", Path), (animator.StateInspection.State?.Name, animator.StateInspection.Kind, animator.StateInspection.Path));

        animator.PickLayer(0);
        Assert.Null(animator.Picked);
        Assert.True(animator.LayerPicked);
        Assert.Same(animator.LayerInspection, _picked[^1]);
        Assert.Equal("Base", animator.LayerInspection.Layer?.Name);

        animator.Unpick();
        Assert.Null(_picked[^1]);
        animator.PickState(9);
        Assert.Null(animator.Picked);
    }

    /// <summary>
    /// An edit raises the file's text before and after, named for what it did, and shows the copy at
    /// once; writing a change's text — done or undone — writes the file and shows it.
    /// </summary>
    [Fact]
    public void AnEditIsTheFileBeforeAndAfterAndWritingOneShowsIt()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);
        string before = OnDisk;

        Assert.True(animator.SetWhen(2, "  Stride.Speed > 0.1  "));
        ControllerFileChange change = Assert.IsType<ControllerFileChange>(Assert.Single(_changes));
        Assert.Equal((Path, "Idle condition"), (change.Path, change.Name));
        Assert.Equal(ControllerDocument.Parse(before).Text(), change.Before);
        Assert.Contains("\"when\": \"Stride.Speed > 0.1\"", change.After);
        Assert.Equal("Stride.Speed > 0.1", animator.Shown!.States[2].When);
        Assert.Equal(change.After, OnDisk);

        // Undone.
        Assert.True(animator.Write(change.Path, change.Before));
        Assert.Equal(string.Empty, animator.Shown.States[2].When);

        Assert.False(animator.SetWhen(2, string.Empty), "nothing changed");
        Assert.Single(_changes);
    }

    /// <summary>
    /// A state is added at the end, called New State and picked; copied under itself as a duplicate
    /// is named; moved with the pick following it; renamed with the fades naming it, though not to
    /// nothing or another's name; and deleted with the fades naming it.
    /// </summary>
    [Fact]
    public void StatesAreAddedDuplicatedMovedRenamedAndDeleted()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);

        Assert.True(animator.AddState());
        Assert.True(animator.AddState());
        Commit();
        Assert.Equal(["Fall", "Jump", "Idle", "New State", "New State 1"], animator.Shown!.States.Select(state => state.Name));
        Assert.Equal(4, animator.Picked);

        Assert.True(animator.DuplicateState(1));
        Assert.True(animator.DuplicateState(2));
        Commit();
        Assert.Equal(["Fall", "Jump", "Jump (1)", "Jump (2)"], animator.Shown.States.Take(4).Select(state => state.Name));
        Assert.Equal(3, animator.Picked);
        Assert.Equal("!Stride.Grounded", animator.Shown.States[3].When);

        animator.PickState(0);
        Assert.True(animator.MoveState(0, 2));
        Commit();
        Assert.Equal(["Jump", "Jump (1)", "Fall"], animator.Shown.States.Take(3).Select(state => state.Name));
        Assert.Equal(2, animator.Picked);
        Assert.True(animator.MoveState(1, 4));
        Commit();
        Assert.Equal(1, animator.Picked); // The pick moved up as one above it went down.
        Assert.False(animator.MoveState(1, 1));

        Assert.Equal("A state needs a name.", animator.WhyNotName(0, "  "));
        Assert.Equal("Another state is called Idle.", animator.WhyNotName(0, "Idle"));
        Assert.False(animator.RenameState(0, "Idle"));
        Assert.True(animator.RenameState(0, " Leap "));
        Commit();
        Assert.Equal("Leap", animator.Shown.States[0].Name);
        Assert.Equal(["Fall", "Leap"], animator.Shown.Fades.Select(rule => rule.To).Order());
        Assert.Equal("Leap", animator.Shown.Fades.Single(rule => rule.To == "Fall").From);

        animator.PickState(animator.Shown.States.FindIndex(state => state.Name == "Fall"));
        Assert.True(animator.RemoveState(animator.Picked!.Value));
        Commit();
        Assert.Null(animator.Picked);
        Assert.Equal(["Leap"], animator.Shown.Fades.Select(rule => rule.To));
        Assert.DoesNotContain(animator.Shown.States, state => state.Name == "Fall");
    }

    /// <summary>A state under one that always holds — no condition, or <c>true</c> — is never reached.</summary>
    [Fact]
    public void AStateUnderOneThatAlwaysHoldsIsNeverReached()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);
        Assert.True(animator.Reached(0) && animator.Reached(1) && animator.Reached(2));
        Assert.True(animator.AddState());
        Commit();
        Assert.False(animator.Reached(3), "under Idle, which always holds");

        Assert.True(animator.SetWhen(1, "true"));
        Commit();
        Assert.False(animator.Reached(2));
        Assert.True(animator.Reached(1));
    }

    /// <summary>A state's clip — and its model's identity — speed and leaving are set; a speed or a time out of range is held to it, and one that is no number refused.</summary>
    [Fact]
    public void AStatesClipSpeedAndLeavingAreSet()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);

        ClipChoice run = Assert.Single(animator.Clips);
        Assert.Equal(("models/hero.glb", "Run"), (run.ModelPath, run.Name));
        Assert.True(animator.SetClip(2, run));
        Assert.True(animator.SetSpeed(2, 250f));
        Assert.True(animator.SetLeaves(1, Leaving.After, 0.3f));
        Assert.False(animator.SetSpeed(2, float.NaN));
        Commit();
        ControllerState idle = animator.Shown!.States[2];
        Assert.Equal(("models/hero.glb#Run", run.Model, 100f), (idle.Clip, idle.Model, idle.Speed));
        Assert.Equal((Leaving.After, 0.3f), (animator.Shown.States[1].Leaves, animator.Shown.States[1].After));

        Assert.True(animator.SetLeaves(1, Leaving.End, 5f));
        Assert.True(animator.SetClip(2, null));
        Commit();
        Assert.Equal((Leaving.End, 0f), (animator.Shown.States[1].Leaves, animator.Shown.States[1].After));
        Assert.Equal((string.Empty, AssetGuid.None), (animator.Shown.States[2].Clip, animator.Shown.States[2].Model));
    }

    /// <summary>The layer's name, fade and curve, and its fades added, set and taken away.</summary>
    [Fact]
    public void ALayersFadeAndItsFadesAreSet()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);

        Assert.False(animator.RenameLayer(" "));
        Assert.True(animator.RenameLayer("Legs"));
        Assert.True(animator.SetFade(0.4f, FadeCurve.Smooth));
        Assert.True(animator.AddFade());
        Commit();
        ControllerLayer layer = animator.Shown!;
        Assert.Equal(("Legs", 0.4f, FadeCurve.Smooth), (layer.Name, layer.Fade, layer.Curve));
        FadeRule added = layer.Fades[^1];
        Assert.Equal((null, "Fall", 0.4f, FadeCurve.Smooth), (added.From, added.To, added.Seconds, added.Curve));

        Assert.True(animator.SetFadeRule(2, "Idle", "Jump", 0.2f, FadeCurve.Linear));
        Assert.True(animator.RemoveFade(0));
        Assert.False(animator.RemoveFade(5));
        Commit();
        Assert.Equal([("Jump", 0.05f), ("Jump", 0.2f)], animator.Shown!.Fades.Select(rule => (rule.To, rule.Seconds)));
        Assert.Equal("Idle", animator.Shown.Fades[1].From);
    }

    /// <summary>A file written by something else is read again; one the editor wrote, as it is, is not.</summary>
    [Fact]
    public void AFileWrittenElsewhereIsReadAgainAndOneTheEditorWroteIsNot()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);
        Assert.True(animator.AddState());
        Commit();
        Assert.False(animator.Saved(Path), "the editor's own write");

        File.WriteAllText(System.IO.Path.Combine(_assets, Path), """{ "abyssController": 1, "layers": [ { "name": "Base", "states": [ { "name": "Only" } ] } ] }""");
        Assert.True(animator.Saved(Path));
        Assert.Equal(["Only"], animator.Shown!.States.Select(state => state.Name));
    }

    /// <summary>A file that cannot be read says why, and nothing can be changed.</summary>
    [Fact]
    public void AFileThatCannotBeReadSaysWhyAndIsNotChanged()
    {
        File.WriteAllText(System.IO.Path.Combine(_assets, Path), """{ "abyssController": 7 }""");
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);
        Assert.Null(animator.Document);
        Assert.Contains("cannot be read: It is version 7", animator.WhyNot);
        Assert.False(animator.AddState());
        Assert.Empty(_changes);
    }

    /// <summary>
    /// An entity picked whose Animator names a controller is followed, with the controller; one naming
    /// none, or a file the project does not have, leaves it as it was; a file picked lets the entity go
    /// unless it names the same.
    /// </summary>
    [Fact]
    public void AnEntityNamingAControllerIsFollowed()
    {
        AssetDatabase database = AssetDatabase.Open(_assets);
        AssetGuid hero = database.IdOf(Path);
        AnimatorViewModel animator = Animator(database: database);

        animator.FollowEntity(42, "Hero", hero);
        Assert.Equal((42UL, "Hero", Path), (animator.Entity, animator.EntityName, animator.Path));
        animator.FollowEntity(43, "Rock", AssetGuid.None);
        animator.FollowEntity(44, "Ghost", AssetGuid.Parse("0123456789abcdef0123456789abcdef"));
        Assert.Equal(42UL, animator.Entity);

        animator.FollowFile(Path);
        Assert.Equal(42UL, animator.Entity); // The file it names.
        File.WriteAllText(System.IO.Path.Combine(_assets, "animators", "other.controller"), ControllerFiles.New);
        animator.FollowFile("animators/other.controller");
        Assert.Equal(0UL, animator.Entity);
    }

    /// <summary>A condition is checked by the world and kept; the fields it can read are what is suggested, a component's first and its fields after its dot.</summary>
    [Fact]
    public void AConditionIsCheckedByTheWorldAndItsFieldsAreSuggested()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_assets) });
        _worlds.Add(world);
        world.RegisterComponent<Stride>([new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Grounded", 4, FieldKind.Bool, 1)], "Stride");
        var engine = new Counting(world);
        AnimatorViewModel animator = Animator(engine);
        animator.FollowFile(Path);

        Assert.Null(animator.MistakeOf("Stride.Speed > 1", out bool known));
        Assert.True(known, "the engine thread is this one, so it was said at once");
        ConditionMistake? typo = animator.MistakeOf("Stride.Sped > 1", out known);
        Assert.True(known);
        Assert.Equal("Stride has no field called Sped. It has Speed, Grounded", typo?.Message);
        int posted = engine.Posted;
        animator.MistakeOf("Stride.Sped > 1", out _);
        Assert.Equal(posted, engine.Posted); // Kept, not asked again.

        Assert.Contains(new ConditionField("Stride.Grounded", true), animator.Fields);
        Assert.Equal([("Stride.", "component")], animator.Suggestions("!Str", 4));
        Assert.Equal([("Stride.Speed", "number")], animator.Suggestions("Stride.Sp > 1", 9));
        Assert.Equal([("Stride.Speed", "number"), ("Stride.Grounded", "true or false")], animator.Suggestions("x && Stride.", 12));
        Assert.Empty(animator.Suggestions("Stride.Speed > 1", 16));
        Assert.Empty(animator.Suggestions("12", 2));
        Assert.Empty(animator.Suggestions("Strid.", 6));
    }

    /// <summary>
    /// A game's component is named in full: it is suggested by its full name, found as it is typed by its
    /// name's last word or its start, and its fields by either; a condition holds the full name alone.
    /// </summary>
    [Fact]
    public void AComponentNamedInFullIsSuggestedInFull()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_assets) });
        _worlds.Add(world);
        world.RegisterComponent<Stride>([new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Grounded", 4, FieldKind.Bool, 1)], "Acme.Game.Stride");
        AnimatorViewModel animator = Animator(new Counting(world));
        animator.FollowFile(Path);

        Assert.Null(animator.MistakeOf("Acme.Game.Stride.Speed > 1 && Acme.Game.Stride.Grounded", out bool known));
        Assert.True(known);
        Assert.NotNull(animator.MistakeOf("Stride.Grounded", out _));
        Assert.Equal([("Acme.Game.Stride.", "component")], animator.Suggestions("Str", 3));
        Assert.Equal([("Acme.Game.Stride.", "component")], animator.Suggestions("acme.G", 6));
        Assert.Equal([("Acme.Game.Stride.Speed", "number")], animator.Suggestions("Stride.Sp", 9));
        Assert.Equal([("Acme.Game.Stride.Grounded", "true or false")], animator.Suggestions("x || Acme.Game.Stride.G", 23));
        Assert.Equal([("Acme.Game.Stride.Speed", "number")], animator.Suggestions("Acme.Game.Stride.", 17, numbers: true));
        Assert.Empty(animator.Suggestions("Acme.Game.Stride.Speed", 22));
    }

    /// <summary>What the animator followed plays is asked for and shown only while the game plays, and forgotten once it is not.</summary>
    [Fact]
    public void WhatTheAnimatorFollowedPlaysIsShownWhileTheGamePlays()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_assets) });
        _worlds.Add(world);
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        Assert.True(world.AddComponent(entity, world.ComponentByName("Animator")!.Value));
        AssetDatabase database = AssetDatabase.Open(_assets);
        var engine = new Counting(world);
        AnimatorViewModel animator = Animator(engine, database);
        animator.FollowEntity(entity, "Hero", database.IdOf(Path));

        animator.Listen();
        animator.Advance();
        Assert.Equal(1, engine.Posted); // Only the fields asked for while not playing.
        Assert.Null(animator.Live);

        _playing = true;
        animator.Listen();
        animator.Advance();
        Assert.NotNull(animator.Live);
        Assert.Empty(animator.Live!);

        _playing = false;
        animator.Advance();
        Assert.Null(animator.Live);
    }

    /// <summary>The clip a game's code plays over a layer of the animator followed is named by its name in its model, beside its priority.</summary>
    [Fact]
    public void AClipPlayedFromCodeOverALayerIsNamed()
    {
        string models = System.IO.Path.Combine(_assets, "models");
        Directory.CreateDirectory(models);
        File.Copy(SampleDoor(), System.IO.Path.Combine(models, "door.gltf"));
        const string Controller = "animators/door.controller";
        File.WriteAllText(System.IO.Path.Combine(_assets, Controller), """{ "abyssController": 1, "layers": [ { "name": "Base", "fade": 0, "states": [ { "name": "Close", "clip": "models/door.gltf#Close" } ] } ] }""");
        string artifact = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_assets)!, "cache", "door" + ModelImporter.Extension);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(artifact)!);
        ModelImporter.Import(System.IO.Path.Combine(models, "door.gltf"), ImportSettings.NothingSaid, artifact, ClipSettings.Default with { Looped = ["Open", "Close"] });

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_assets) });
        _worlds.Add(world);
        world.UseImportedModel("models/door.gltf", artifact);
        AssetDatabase database = AssetDatabase.Open(_assets);
        world.UseAssetIndex(database);
        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(artifact));
        ulong door = SceneFile.Apply(world, ModelPrefab.Build(described, "models/door.gltf", database.IdOf("models/door.gltf"), keepHierarchy: false, _ => AssetGuid.None, [])).Entities[0];
        ComponentId slot = world.ComponentByName("Animator")!.Value;
        var held = new PrefabRef(database.IdOf(Controller));
        world.WriteComponent(door, slot, world.LayoutOf(slot)!["controller"].Offset, [.. BitConverter.GetBytes(held.Low), .. BitConverter.GetBytes(held.High)]);

        ClipId open = world.LoadClip("models/door.gltf#Open");
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && (world.StateOf(open) == AssetState.Loading || world.LayersOf(door).Count == 0))
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        world.Play(door, open, loop: true, priority: 3);
        world.RunBevyFrame();
        world.Tick();

        AnimatorViewModel animator = Animator(new Counting(world), database);
        animator.FollowEntity(door, "Door", database.IdOf(Controller));
        _playing = true;
        animator.Listen();
        animator.Advance();
        Assert.Equal(["Open"], animator.LiveActions);
        Assert.Equal(3, animator.Live![0].ActionPriority);

        _playing = false;
        animator.Advance();
        Assert.Empty(animator.LiveActions);
    }

    /// <summary>The door the sample's tools make, which the repository holds.</summary>
    private static string SampleDoor()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(System.IO.Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return System.IO.Path.Combine(folder.FullName, "dotnet", "samples", "Abyss.Orbit", "assets", "models", "door.gltf");
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }

    /// <summary>
    /// A state plays a clip or a blend space: its clip the blend space's first point, a line's points
    /// put on a plane and back, and the blend space's first clip the state's again; each one change.
    /// </summary>
    [Fact]
    public void AStatePlaysAClipOrABlendSpace()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);
        ControllerState Idle() => animator.Shown!.States[2];
        Assert.Equal(StateMotion.Clip, AnimatorViewModel.MotionOf(Idle()));

        Assert.True(animator.SetMotion(2, StateMotion.BlendSpace1D));
        Assert.Equal(StateMotion.BlendSpace1D, AnimatorViewModel.MotionOf(Idle()));
        Assert.Equal(string.Empty, Idle().Clip);
        BlendPoint first = Assert.Single(Idle().Blend!.Points);
        Assert.Equal(("models/hero.glb#Idle", 0f, 0f), (first.Clip, first.X, first.Y));
        Assert.Equal([string.Empty], Idle().Blend!.Along);
        Assert.Contains("\"blend\"", OnDisk);
        Assert.Equal("Idle plays", Assert.IsType<ControllerFileChange>(Assert.Single(_changes)).Name);
        Assert.False(animator.SetMotion(2, StateMotion.BlendSpace1D), "already");

        Assert.True(animator.SetAlong(2, 0, " Stride.Speed "));
        Assert.True(animator.SetMotion(2, StateMotion.BlendSpace2D));
        Assert.Equal(["Stride.Speed", string.Empty], Idle().Blend!.Along);
        Assert.True(animator.MovePoint(2, 0, 1f, 2f));
        Assert.Equal((1f, 2f), (Idle().Blend!.Points[0].X, Idle().Blend!.Points[0].Y));

        Assert.True(animator.SetMotion(2, StateMotion.BlendSpace1D));
        Assert.Equal(["Stride.Speed"], Idle().Blend!.Along);
        Assert.Equal((1f, 0f), (Idle().Blend!.Points[0].X, Idle().Blend!.Points[0].Y));

        Assert.True(animator.SetMotion(2, StateMotion.Clip));
        Assert.Null(Idle().Blend);
        Assert.Equal("models/hero.glb#Idle", Idle().Clip);
        Assert.DoesNotContain("\"blend\"", OnDisk);
        Assert.Equal(6, _changes.Count);
    }

    /// <summary>
    /// A blend space's points are added — on a line one on from the last, on a plane at the middle,
    /// then round it — given clips, placed and taken away; and its fields set.
    /// </summary>
    [Fact]
    public void ABlendSpacesPointsAreAddedPlacedAndTakenAway()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);
        Assert.False(animator.AddPoint(2), "a clip has no points");
        animator.SetMotion(2, StateMotion.BlendSpace1D);
        BlendSpace Space() => animator.Shown!.States[2].Blend!;

        Assert.True(animator.AddPoint(2));
        Assert.True(animator.AddPoint(2));
        Assert.Equal([0f, 1f, 2f], Space().Points.Select(point => point.X));
        Assert.Equal(string.Empty, Space().Points[1].Clip);

        Assert.True(animator.SetPointClip(2, 1, animator.Clips[0]));
        Assert.Equal(("models/hero.glb#Run", AssetGuid.Parse("6d33cf113bfc4cd183855291b38be3c0")), (Space().Points[1].Clip, Space().Points[1].Model));
        Assert.True(animator.SetPointClip(2, 1, null));
        Assert.Equal(string.Empty, Space().Points[1].Clip);
        Assert.False(animator.Shown!.States[2].Blend!.Points[1].Model.Known);

        Assert.True(animator.MovePoint(2, 2, 7.5f, 3f));
        Assert.Equal((7.5f, 0f), (Space().Points[2].X, Space().Points[2].Y));
        Assert.False(animator.MovePoint(2, 2, float.NaN, 0f));
        Assert.False(animator.MovePoint(2, 9, 1f, 0f));
        Assert.True(animator.MovePoint(2, 2, 5e9f, 0f));
        Assert.Equal(1e6f, Space().Points[2].X);

        Assert.True(animator.RemovePoint(2, 0));
        Assert.Equal([1f, 1e6f], Space().Points.Select(point => point.X));
        Assert.False(animator.RemovePoint(2, 5));

        // On a plane, the middle first, then the sides round it.
        animator.SetMotion(2, StateMotion.BlendSpace2D);
        animator.MovePoint(2, 1, 0f, 1f);
        animator.AddPoint(2);
        animator.AddPoint(2);
        animator.AddPoint(2);
        Assert.Equal([(1f, 0f), (0f, 1f), (0f, 0f), (0f, -1f), (-1f, 0f)], Space().Points.Select(point => (point.X, point.Y)));

        Assert.True(animator.SetAlong(2, 1, "Stride.Speed"));
        Assert.Equal([string.Empty, "Stride.Speed"], Space().Along);
        Assert.False(animator.SetAlong(2, 2, "Stride.Speed"));
        Assert.False(animator.SetAlong(0, 0, "Stride.Speed"), "Fall plays a clip");

        while (Space().Points.Count < BlendSpace.MostPoints)
        {
            Assert.True(animator.AddPoint(2));
        }

        Assert.False(animator.AddPoint(2), "no more than the engine reads");
    }

    /// <summary>A blend space's field is checked against what the world has — a number — and only numbers are suggested for it.</summary>
    [Fact]
    public void ABlendSpacesFieldIsCheckedAndOnlyNumbersAreSuggested()
    {
        AnimatorViewModel unknowing = Animator();
        unknowing.FollowFile(Path);
        Assert.Null(unknowing.WhyNotAlong("Stride.Anything"));
        Assert.Contains("no field yet", unknowing.WhyNotAlong("  "));

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_assets) });
        _worlds.Add(world);
        world.RegisterComponent<Stride>([new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Grounded", 4, FieldKind.Bool, 1)], "Stride");
        AnimatorViewModel animator = Animator(new Counting(world));
        animator.FollowFile(Path);

        Assert.Null(animator.WhyNotAlong(" Stride.Speed "));
        Assert.Equal("Stride.Grounded is true or false, and a blend space is placed along a number.", animator.WhyNotAlong("Stride.Grounded"));
        Assert.Equal("No component has a field called Stride.Sped.", animator.WhyNotAlong("Stride.Sped"));
        Assert.Equal([("Stride.Speed", "number")], animator.Suggestions("Stride.", 7, numbers: true));
        Assert.Equal([("Stride.", "component")], animator.Suggestions("Str", 3, numbers: true));
        Assert.Equal(2, animator.Suggestions("Stride.", 7).Count);
    }

    /// <summary>
    /// Layers are added over the others, each New Layer and numbered on, shown and picked; moved
    /// among themselves, never under the first; given a weight and a blending; and taken away, the
    /// first never.
    /// </summary>
    [Fact]
    public void LayersAreAddedMovedWeighedAndTakenAway()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);
        Assert.False(animator.SetLayerWeight(0.5f), "the first's weight is not read");
        Assert.False(animator.SetBlending(LayerBlending.Additive));

        Assert.True(animator.AddLayer());
        Assert.True(animator.AddLayer());
        Assert.Equal(["Base", AnimatorViewModel.NewLayerName, $"{AnimatorViewModel.NewLayerName} 1"], animator.Document!.Layers.Select(layer => layer.Name));
        Assert.Equal((2, true), (animator.Layer, animator.LayerPicked));

        Assert.True(animator.MoveLayer(2, 1));
        Assert.Equal(1, animator.Layer);
        Assert.Equal($"{AnimatorViewModel.NewLayerName} 1", animator.Shown!.Name);
        Assert.False(animator.MoveLayer(1, 0), "never under the first");
        Assert.False(animator.MoveLayer(0, 2));

        Assert.True(animator.SetLayerWeight(0.3f));
        Assert.True(animator.SetBlending(LayerBlending.Additive));
        Assert.True(animator.SetLayerWeight(7f));
        ControllerLayer written = ControllerDocument.Parse(OnDisk).Layers[1];
        Assert.Equal((1f, LayerBlending.Additive), (written.Weight, written.Blending));

        Assert.False(animator.RemoveLayer(0));
        animator.AddLayer();
        animator.PickLayer(1);
        Assert.True(animator.RemoveLayer(2));
        Assert.Equal((1, true), (animator.Layer, animator.LayerPicked)); // Another taken away: the one shown stays so.
        Assert.True(animator.RemoveLayer(1));
        Assert.Equal(["Base", $"{AnimatorViewModel.NewLayerName} 2"], ControllerDocument.Parse(OnDisk).Layers.Select(layer => layer.Name));
        Assert.Equal(0, animator.Layer);
    }

    /// <summary>
    /// A layer's mask ticked on a model: all its bones at first; a bone unticked with every bone
    /// under it, and ticked again the same, kept in the tree's order; and taken away, every bone.
    /// </summary>
    [Fact]
    public void AMasksBonesAreTickedOnAModelsTree()
    {
        AnimatorViewModel animator = Animator();
        animator.FollowFile(Path);
        animator.AddLayer();
        Assert.False(animator.ToggleBone(0), "no mask yet");

        Assert.True(animator.SetMaskModel("models/hero.glb", HeroModel));
        Assert.Equal(HeroBones.Select(bone => bone.Name), animator.Shown!.Mask!.Bones);
        Assert.Equal(("models/hero.glb", HeroModel), (animator.Shown.Mask.From, animator.Shown.Mask.Model));

        Assert.True(animator.ToggleBone(1));
        Assert.Equal(["Hips", "Leg.L", "Leg.R"], animator.Shown!.Mask!.Bones);
        Assert.True(animator.ToggleBone(2));
        Assert.Equal(["Hips", "Neck", "Head", "Leg.L", "Leg.R"], animator.Shown!.Mask!.Bones);
        Assert.False(animator.ToggleBone(9));

        Assert.True(animator.SetMaskModel(null, AssetGuid.None));
        Assert.Null(animator.Shown!.Mask);
        Assert.DoesNotContain("\"mask\"", OnDisk);
    }

    /// <summary>An engine thread that never runs anything.</summary>
    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }

    /// <summary>An engine thread that is this one, counting what it is given.</summary>
    private sealed class Counting(World world) : IEngineGateway
    {
        public int Posted { get; private set; }

        public void Post(Action<World> work)
        {
            Posted++;
            work(world);
        }
    }
}
