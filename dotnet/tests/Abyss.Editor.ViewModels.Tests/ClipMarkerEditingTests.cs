using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A clip's sync markers in its model's inspector: one put on the picked clip at its playhead and
/// picked, named from the model's other markers; moved and renamed, kept picked in the order of
/// their times; taken off; a name of spaces putting none; and applied into the model's sidecar.
/// </summary>
/// <remarks>The model is the sample's door.</remarks>
public sealed class ClipMarkerEditingTests : IDisposable
{
    private const string DoorModel = "models/door.gltf";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-clip-markers-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ClipMarkerEditingTests()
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

    /// <summary>The door's inspector in an editor, captured as the editor captures it.</summary>
    private (EditorViewModel Editor, ImportViewModel Import) Door()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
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
        return (editor, import);
    }

    /// <summary>
    /// Open picked and its playhead at a half second: Wide put there, picked; Close given an Ajar,
    /// the names offered from both clips; Open given an Ajar before Wide, picked first; Wide moved
    /// before it and kept picked where it lands; Ajar renamed Shut, kept picked; a name of spaces
    /// putting none and renaming nothing; Shut taken off, none picked; applied, the sidecar keeps
    /// what is left, which the import gives its clips.
    /// </summary>
    [Fact]
    public void AMarkerIsPlacedNamedMovedTakenOffAndApplied()
    {
        (EditorViewModel editor, ImportViewModel import) = Door();
        ModelClip open = import.Clips.Single(clip => clip.Name == "Open");
        ModelClip close = import.Clips.Single(clip => clip.Name == "Close");

        import.Timeline.Pick(open);
        import.Timeline.Seek(0.5f);
        float end = import.Timeline.Duration;
        import.Lanes.AddMarker(" Wide ");
        Assert.Equal([new ClipMarker(0.5f, "Wide")], import.Lanes.MarkersOf("Open"));
        Assert.Equal(0, import.Timeline.PickedMarker);
        Assert.True(import.Changed);

        import.Timeline.Pick(close);
        import.Timeline.Seek(0.25f);
        import.Lanes.AddMarker("Ajar");
        Assert.Equal(["Ajar", "Wide"], import.Lanes.MarkerNames());

        import.Timeline.Pick(open);
        import.Timeline.Seek(0.25f);
        import.Lanes.AddMarker("Ajar");
        Assert.Equal([new ClipMarker(0.25f, "Ajar"), new ClipMarker(0.5f, "Wide")], import.Lanes.MarkersOf("Open"));
        Assert.Equal(0, import.Timeline.PickedMarker);
        Assert.Equal(["Ajar", "Wide"], import.Lanes.MarkerNames());

        import.Lanes.MoveMarker(1, 0.125f);
        Assert.Equal([new ClipMarker(0.125f, "Wide"), new ClipMarker(0.25f, "Ajar")], import.Lanes.MarkersOf("Open"));
        Assert.Equal(0, import.Timeline.PickedMarker);
        import.Lanes.MoveMarker(0, 5f);
        Assert.Equal(new ClipMarker(end, "Wide"), import.Lanes.MarkersOf("Open")[1]);
        Assert.Equal(1, import.Timeline.PickedMarker);
        import.Lanes.MoveMarker(1, float.NaN);
        Assert.Equal(end, import.Lanes.MarkersOf("Open")[1].Time);

        import.Lanes.RenameMarker(0, " Shut ");
        Assert.Equal([new ClipMarker(0.25f, "Shut"), new ClipMarker(end, "Wide")], import.Lanes.MarkersOf("Open"));
        Assert.Equal(0, import.Timeline.PickedMarker);
        import.Lanes.RenameMarker(0, "  ");
        import.Lanes.AddMarker("  ");
        Assert.Equal(["Shut", "Wide"], import.Lanes.MarkersOf("Open").Select(marker => marker.Name));

        import.Lanes.RemoveMarker(0);
        Assert.Null(import.Timeline.PickedMarker);
        Assert.Equal([new ClipMarker(end, "Wide")], import.Lanes.MarkersOf("Open"));

        Assert.True(import.Save());
        editor.Models.Finish();
        editor.Show();
        ClipSettings saved = AssetDatabase.Open(Assets).ClipsOf(DoorModel);
        Assert.Equal([new ClipMarker(end, "Wide")], saved.MarkersOf("Open"));
        Assert.Equal([new ClipMarker(0.25f, "Ajar")], saved.MarkersOf("Close"));
        Assert.Contains("\"markers\"", editor.Models.Imported(DoorModel)!.Clips, StringComparison.Ordinal);
    }

    /// <summary>
    /// Picking a marker picks no event or curve, and picking an event, a curve or another clip picks
    /// no marker.
    /// </summary>
    [Fact]
    public void AMarkerIsPickedAloneOnItsTimeline()
    {
        (EditorViewModel _, ImportViewModel import) = Door();
        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Close"));
        import.Lanes.AddMarker("Ajar");
        import.Timeline.PickEvent(0);
        Assert.Null(import.Timeline.PickedMarker);
        import.Timeline.PickMarker(0);
        Assert.Null(import.Timeline.PickedEvent);
        import.Timeline.PickCurve(0, 0);
        Assert.Null(import.Timeline.PickedMarker);
        import.Timeline.PickMarker(0);
        Assert.Equal(((int?)null, (int?)null), (import.Timeline.PickedCurve, import.Timeline.PickedKey));
        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Open"));
        Assert.Null(import.Timeline.PickedMarker);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
