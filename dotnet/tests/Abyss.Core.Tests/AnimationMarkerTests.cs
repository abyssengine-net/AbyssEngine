using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// A clip's sync markers from C#: a clip faded into started where the markers line it up with the
/// clip it fades from, and a cut at its beginning; kept in its settings and written as the importer
/// reads them; and what is not a marker left out and said.
/// </summary>
/// <remarks>The model is the sample's door. Bevy's clock moves as the real one does here.</remarks>
public sealed class AnimationMarkerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-animation-markers-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AnimationMarkerTests()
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

    /// <summary>How far into <paramref name="clip"/> the animator is, or null where it does not play it.</summary>
    private static float? TimeOf(World world, ulong animator, ClipId clip) =>
        world.AnimatorOf(animator).Clips.Where(playing => playing.Clip == clip).Select(playing => (float?)playing.Time).FirstOrDefault();

    /// <summary>
    /// Open marked Ajar at 0.2 s and Wide at 0.6, Close Ajar at 0.1 and Wide at 0.5: Close faded in
    /// while Open is between its two starts as far between its own, at once; cut to, it starts at
    /// its beginning.
    /// </summary>
    [Fact]
    public void AFadeStartsTheClipWhereItsMarkersLineItUp()
    {
        ClipSettings clips = ClipSettings.Default
            .WithLoop("Open", true)
            .WithMarkers("Open", [new ClipMarker(0.6f, "Wide"), new ClipMarker(0.2f, "Ajar")])
            .WithMarkers("Close", [new ClipMarker(0.1f, "Ajar"), new ClipMarker(0.5f, "Wide")]);
        ModelImporter.Import(Path.Combine(_root, "assets", "models", "door.gltf"), ImportSettings.NothingSaid, Artifact, clips);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
        _worlds.Add(world);
        world.UseImportedModel("models/door.gltf", Artifact);

        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(Artifact));
        SceneDocument prefab = ModelPrefab.Build(described, "models/door.gltf", new AssetGuid(Guid.NewGuid()), keepHierarchy: false, _ => AssetGuid.None, []);
        ulong door = SceneFile.Apply(world, prefab).Entities[0];
        ClipId open = world.LoadClip("models/door.gltf#Open");
        ClipId close = world.LoadClip("models/door.gltf#Close");
        for (int frame = 0; frame < 500 && (world.StateOf(open) != AssetState.Loaded || world.StateOf(close) != AssetState.Loaded); frame++)
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        float RunUntilBetweenTheMarkers()
        {
            world.Play(door, open);
            DateTime deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline && TimeOf(world, door, open) is not (> 0.25f and < 0.55f))
            {
                world.RunBevyFrame();
                world.Tick();
                Thread.Sleep(2);
            }

            return Assert.NotNull(TimeOf(world, door, open));
        }

        float at = RunUntilBetweenTheMarkers();
        world.Play(door, close, fade: 0.5f, loop: false);
        Assert.Equal(at - 0.1f, Assert.NotNull(TimeOf(world, door, close)), 1e-4f);

        world.Stop(door);
        RunUntilBetweenTheMarkers();
        world.Play(door, close, loop: false);
        Assert.Equal(0f, TimeOf(world, door, close));
    }

    /// <summary>
    /// A clip's sync markers in its settings: in the order of their times, written as the importer
    /// reads them; none says nothing; two alike, markers and all; and read back.
    /// </summary>
    [Fact]
    public void AClipsMarkersAreKeptInItsSettings()
    {
        ClipSettings marked = ClipSettings.Default.WithMarkers("Walk", [new ClipMarker(0.45f, "RightDown"), new ClipMarker(0.1f, "LeftDown")]);
        Assert.False(marked.SaysNothing);
        Assert.Equal([new ClipMarker(0.1f, "LeftDown"), new ClipMarker(0.45f, "RightDown")], marked.MarkersOf("Walk"));
        Assert.Empty(marked.MarkersOf("Run"));
        Assert.Equal(
            """{"markers":{"Walk":[{"time":0.1,"name":"LeftDown"},{"time":0.45,"name":"RightDown"}]}}""",
            marked.ToJson());
        Assert.Equal(marked, ClipSettings.Default.WithMarkers("Walk", [.. marked.MarkersOf("Walk").Reverse()]));
        Assert.NotEqual(marked, marked.WithMarkers("Walk", [new ClipMarker(0.1f, "LeftDown")]));
        Assert.True(marked.WithMarkers("Walk", []).SaysNothing);

        using JsonDocument written = JsonDocument.Parse(marked.ToJson()!);
        var notes = new List<string>();
        Assert.Equal(marked.Markers["Walk"], ClipSettings.ReadMarkers(written.RootElement.GetProperty("markers"), "models/fox.glb", notes)["Walk"]);
        Assert.Empty(notes);
    }

    /// <summary>
    /// What is not a sync marker — no name, a name of spaces, a time before the clip, a time that is
    /// not a number, no time, not an object — left out and said, the rest read in the order of their
    /// times; and markers not kept by clip, or not in a list, said.
    /// </summary>
    [Fact]
    public void WhatIsNotAMarkerIsLeftOutAndSaid()
    {
        using JsonDocument written = JsonDocument.Parse(
            """
            {
              "Walk": [
                {"time": 0.45, "name": "RightDown"},
                {"time": 0.1, "name": "LeftDown"},
                {"time": 0.2},
                {"time": 0.2, "name": "  "},
                {"time": -1, "name": "LeftDown"},
                {"time": "a", "name": "LeftDown"},
                {"name": "LeftDown"},
                3
              ],
              "Run": {}
            }
            """);
        var notes = new List<string>();
        Dictionary<string, IReadOnlyList<ClipMarker>> read = ClipSettings.ReadMarkers(written.RootElement, "models/fox.glb", notes);
        Assert.Equal(["Walk"], read.Keys);
        Assert.Equal([new ClipMarker(0.1f, "LeftDown"), new ClipMarker(0.45f, "RightDown")], read["Walk"]);
        Assert.Equal(7, notes.Count);

        notes.Clear();
        using JsonDocument listed = JsonDocument.Parse("[]");
        Assert.Empty(ClipSettings.ReadMarkers(listed.RootElement, "models/fox.glb", notes));
        Assert.Single(notes);
    }
}
