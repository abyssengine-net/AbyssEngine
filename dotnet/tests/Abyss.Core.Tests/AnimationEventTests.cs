using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>A creak: an event these tests put on the door's Open.</summary>
[AnimationEvent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Creak
{
    /// <summary>How loud.</summary>
    [Range(0f, 1f)]
    public float Loudness;

    /// <summary>How many times over.</summary>
    public int Times;
}

/// <summary>
/// A clip's events from C#: kept in its model's import settings by clip, imported with it, listed
/// as written, and read by a system and awaited by a flow as their structs, made of their fields;
/// a struct marked as an event registered as one, and not offered as a component.
/// </summary>
/// <remarks>The model is the sample's door. Bevy's clock moves as the real one does here.</remarks>
public sealed class AnimationEventTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-animation-events-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AnimationEventTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets", "models"));
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
        File.Copy(Sample("door.gltf"), Path.Combine(_root, "assets", "models", "door.gltf"));
    }

    private string Artifact => Path.Combine(_root, "cache", "door" + ModelImporter.Extension);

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

    /// <summary>A world reading the door out of its import as <paramref name="clips"/> say, its prefab built in it: the door's root.</summary>
    private (World World, ulong Door) Door(ClipSettings clips)
    {
        ModelImporter.Import(Path.Combine(_root, "assets", "models", "door.gltf"), ImportSettings.NothingSaid, Artifact, clips);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        _worlds.Add(world);
        world.UseImportedModel("models/door.gltf", Artifact);

        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(Artifact));
        SceneDocument prefab = ModelPrefab.Build(described, "models/door.gltf", new AssetGuid(Guid.NewGuid()), keepHierarchy: false, _ => AssetGuid.None, []);
        return (world, SceneFile.Apply(world, prefab).Entities[0]);
    }

    /// <summary>
    /// Open given a creak at 0.25 s, half as loud and twice over, and an event no script declares:
    /// both listed as written; played, the creak read by a system as a Creak, its fields as set, on
    /// the door, from Open, at its time, the whole of what is drawn - once - and awaited by a flow;
    /// the other given to nothing. The struct is an event of the world's, and no component to add.
    /// </summary>
    [Fact]
    public void AClipsEventsReachSystemsAndFlowsAsTheirStructs()
    {
        ClipSettings clips = ClipSettings.Default.WithEvents(
            "Open",
            [new ClipEvent(0.3f, "Ghost", "{}"), new ClipEvent(0.25f, "Creak", """{"Loudness":0.5,"Times":2}""")]);
        (World world, ulong door) = Door(clips);
        Creak.Register(world);
        Assert.Contains("Creak", world.AnimationEvents);
        Assert.DoesNotContain(world.AddableComponents(), addable => addable.Name == "Creak");
        AnimationEventType described = Assert.Single(world.AnimationEventTypes());
        Assert.Equal("Creak", described.Name);
        Assert.Equal(["Loudness", "Times"], described.Fields.Select(field => field.Name));

        ClipId open = world.LoadClip("models/door.gltf#Open");
        for (int frame = 0; frame < 500 && world.StateOf(open) != AssetState.Loaded; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        Assert.Equal([("Creak", 0.25f), ("Ghost", 0.3f)], world.EventsOf(open).Select(placed => (placed.Type, placed.Time)));

        using var schedule = new Schedule(world);
        var heard = new List<Fired<Creak>>();
        schedule.Add("Listens", [world.Transform().Read()], context => heard.AddRange(context.Events<Creak>()));
        Fired<Creak>? awaited = null;
        schedule.AddFlow("Waits", async flow => awaited = await flow.AnimationEvent<Creak>(door));
        schedule.Started();

        world.Play(door, open);
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && (awaited is null || !world.AnimatorOf(door).Finished))
        {
            world.RunBevyFrame();
            world.StepAsync(1f / 60f);
            schedule.Run(1f / 60f);
            world.Tick();
            Thread.Sleep(2);
        }

        Fired<Creak> creak = Assert.Single(heard);
        Assert.Equal((door, open, 0.25f, 1f), (creak.Animator, creak.Clip, creak.Time, creak.Weight));
        Assert.Equal((0.5f, 2), (creak.Event.Loudness, creak.Event.Times));
        Assert.Equal(creak, awaited);
        Assert.Empty(world.FiredEvents<Creak>());
    }

    /// <summary>
    /// An event's fields, read and written as a scene keeps a component's: a number each, a list for
    /// several, true and false as one and zero, a whole number as its digits; what is no object is
    /// none, and a field that is no number is left out.
    /// </summary>
    [Fact]
    public void AnEventsFieldsAreReadAndWrittenAsASceneKeepsAComponents()
    {
        IReadOnlyList<(string Name, FieldValue[] Values)> read = ClipEventFields.Read(
            """{"Loudness": 0.5, "Times": 2, "Twice": [1, 2.5], "On": true, "Name": "creak"}""");
        Assert.Equal(["Loudness", "Times", "Twice", "On"], read.Select(field => field.Name));
        Assert.Equal(0.5, read[0].Values[0].Number);
        Assert.Equal(2, read[1].Values[0].ToInt64());
        Assert.Equal([1d, 2.5d], read[2].Values.Select(value => value.Number));
        Assert.Equal(1d, read[3].Values[0].Number);
        Assert.Empty(ClipEventFields.Read("[]"));
        Assert.Empty(ClipEventFields.Read("not json"));

        Assert.Equal(
            """{"Loudness":0.5,"Times":2,"Twice":[1,2.5]}""",
            ClipEventFields.Write([("Loudness", [0.5f]), ("Times", [FieldValue.Whole(2)]), ("Twice", [1d, 2.5d])]));
    }

    /// <summary>
    /// A clip's events in its settings: none says nothing; placed, kept in the order of their times,
    /// written into the import block and read back as they were, a clip with none taking its list
    /// away; and two alike, events and all.
    /// </summary>
    [Fact]
    public void AClipsEventsAreKeptInItsSettingsInTheOrderOfTheirTimes()
    {
        ClipSettings placed = ClipSettings.Default.WithEvents("Walk", [new ClipEvent(0.5f, "Footstep", """{"Foot":1}"""), new ClipEvent(0.1f, "Footstep", "{}")]);
        Assert.False(placed.SaysNothing);
        Assert.Equal([0.1f, 0.5f], placed.EventsOf("Walk").Select(one => one.Time));
        Assert.Empty(placed.EventsOf("Run"));
        Assert.Equal(
            """{"events":{"Walk":[{"time":0.1,"type":"Footstep","fields":{}},{"time":0.5,"type":"Footstep","fields":{"Foot":1}}]}}""",
            placed.ToJson());

        Assert.Equal(placed, ClipSettings.Default.WithEvents("Walk", [.. placed.EventsOf("Walk")]));
        Assert.NotEqual(placed, ClipSettings.Default);
        Assert.True(placed.WithEvents("Walk", []).SaysNothing);
    }
}
