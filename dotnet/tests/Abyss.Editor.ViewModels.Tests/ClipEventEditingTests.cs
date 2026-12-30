using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A clip's events in its model's inspector: the game's event types captured from the world; one
/// put on the picked clip at its playhead and picked; its fields edited as a component's are and
/// written into the clip's settings; moved, kept picked in the order of their times; taken off;
/// applied into the model's sidecar; and one of a type no script declares shown with no fields.
/// </summary>
/// <remarks>The model is the sample's door.</remarks>
public sealed class ClipEventEditingTests : IDisposable
{
    private const string DoorModel = "models/door.gltf";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-clip-events-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ClipEventEditingTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "models"));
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

    /// <summary>A creak, as a game declares one, its field table written out as the generator would measure it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Creak
    {
        public float Loudness;
        public int Times;
    }

    /// <summary>The door's inspector in an editor whose world knows a Creak, captured as the editor captures it.</summary>
    private (World World, EditorViewModel Editor, ImportViewModel Import) Door()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        world.RegisterAnimationEvent<Creak>(
            [new ComponentFieldSpec("Loudness", 0, FieldKind.F32, 1), new ComponentFieldSpec("Times", 4, FieldKind.I32, 1)],
            [],
            "Creak");

        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.Models.Finish();
        editor.RequestCapture();
        editor.Show();

        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/models")!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + DoorModel);
        ImportViewModel import = Assert.IsType<ImportViewModel>(project.Inspected);
        import.Poll();
        return (world, editor, import);
    }

    /// <summary>
    /// Open picked and its playhead at 0.4 s: a Creak put there, picked, its fields what the struct
    /// starts as; Loudness set to a half, written with Times beside it; another put at 0.2 s goes
    /// first and is picked; the first moved past 0.6 s stays picked where it lands; taken off, none
    /// is picked; applied, the sidecar keeps what is left, which the import gives its clip.
    /// </summary>
    [Fact]
    public void AnEventIsPlacedEditedMovedTakenOffAndApplied()
    {
        (World world, EditorViewModel editor, ImportViewModel import) = Door();
        Assert.Equal(["Creak"], editor.Project.EventTypes.Select(type => type.Name));

        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Open"));
        import.Timeline.Seek(0.4f);
        import.Lanes.AddEvent("Creak");
        Assert.Equal([new ClipEvent(0.4f, "Creak", "{}")], import.Lanes.EventsOf("Open"));
        Assert.Equal(0, import.Timeline.PickedEvent);
        Assert.True(import.Changed);

        ClipEventViewModel picked = Assert.IsType<ClipEventViewModel>(import.Lanes.PickedEvent);
        Assert.True(picked.Known);
        Assert.Equal(["Loudness", "Times"], picked.Fields.Select(field => field.Name));
        Assert.Equal(0d, picked.Fields[0].Values[0].Value);

        picked.Fields[0].Values[0].Value = 0.5;
        Assert.Equal("""{"Loudness":0.5,"Times":0}""", import.Lanes.EventsOf("Open")[0].Fields);
        Assert.Same(picked, import.Lanes.PickedEvent);

        import.Timeline.Seek(0.2f);
        import.Lanes.AddEvent("Creak");
        Assert.Equal([0.2f, 0.4f], import.Lanes.EventsOf("Open").Select(placed => placed.Time));
        Assert.Equal(0, import.Timeline.PickedEvent);

        import.Timeline.PickEvent(1);
        import.Lanes.MoveEvent(1, 0.1f);
        Assert.Equal([(0.1f, 0.5)], import.Lanes.EventsOf("Open").Where(placed => placed.Fields.Contains("0.5", StringComparison.Ordinal)).Select(placed => (placed.Time, 0.5)));
        Assert.Equal(0, import.Timeline.PickedEvent);
        import.Lanes.MoveEvent(0, 5f);
        Assert.Equal([0.2f, 0.8f], import.Lanes.EventsOf("Open").Select(placed => placed.Time));
        Assert.Equal(1, import.Timeline.PickedEvent);

        import.Lanes.RemoveEvent(0);
        Assert.Null(import.Timeline.PickedEvent);
        Assert.Null(import.Lanes.PickedEvent);

        Assert.True(import.Save());
        editor.Models.Finish();
        editor.Show();
        Assert.Equal(
            [new ClipEvent(0.8f, "Creak", """{"Loudness":0.5,"Times":0}""")],
            AssetDatabase.Open(Assets).ClipsOf(DoorModel).EventsOf("Open"));
        Assert.Contains("\"events\"", editor.Models.Imported(DoorModel)!.Clips, StringComparison.Ordinal);
        _ = world;
    }

    /// <summary>
    /// An event type registered after the editor first heard of the game's - a script built again -
    /// is offered at the next capture; and a capture with nothing new leaves the list as it was.
    /// </summary>
    [Fact]
    public void AnEventTypeRegisteredLaterIsOfferedAtTheNextCapture()
    {
        (World world, EditorViewModel editor, ImportViewModel import) = Door();
        world.RegisterAnimationEvent<Creak>([new ComponentFieldSpec("Loudness", 0, FieldKind.F32, 1)], [], "Knock");
        editor.RequestCapture();
        editor.Show();
        Assert.Equal(["Creak", "Knock"], editor.Project.EventTypes.Select(type => type.Name));
        Assert.Equal(["Creak", "Knock"], import.EventTypes().Select(type => type.Name));

        editor.RequestCapture();
        editor.Show();
        Assert.Equal(["Creak", "Knock"], editor.Project.EventTypes.Select(type => type.Name));
    }

    /// <summary>
    /// An event is shown by its own name, the last of the full one clips keep it by, or by its full
    /// name where another of the game's events has the same own name, a package's beside the game's.
    /// </summary>
    [Fact]
    public void AnEventIsShownByItsOwnNameUnlessAnotherHasIt()
    {
        (World world, EditorViewModel editor, ImportViewModel import) = Door();
        foreach (string name in (string[])["Abyss.Orbit.Knock", "Acme.Doors.Knock", "Abyss.Orbit.Slam"])
        {
            world.RegisterAnimationEvent<Creak>([new ComponentFieldSpec("Loudness", 0, FieldKind.F32, 1)], [], name);
        }

        editor.RequestCapture();
        editor.Show();
        Assert.Equal(
            ["Creak", "Abyss.Orbit.Knock", "Acme.Doors.Knock", "Slam", "Ghost"],
            ((string[])["Creak", "Abyss.Orbit.Knock", "Acme.Doors.Knock", "Abyss.Orbit.Slam", "Game.Ghost"]).Select(import.Lanes.EventLabel));
    }

    /// <summary>An event of a type no script declares is shown with no fields, its own kept as they were written.</summary>
    [Fact]
    public void AnEventNoScriptDeclaresHasNoFields()
    {
        (World _, EditorViewModel editor, ImportViewModel import) = Door();
        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Close"));
        import.Lanes.AddEvent("Ghost");

        ClipEventViewModel picked = Assert.IsType<ClipEventViewModel>(import.Lanes.PickedEvent);
        Assert.False(picked.Known);
        Assert.Empty(picked.Fields);
        Assert.Equal("{}", picked.Event.Fields);
        Assert.Equal(["Creak"], editor.Project.EventTypes.Select(type => type.Name));
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
