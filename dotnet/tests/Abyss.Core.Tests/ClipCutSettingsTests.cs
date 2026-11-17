namespace Abyss.Core.Tests;

/// <summary>
/// A model's clips named and cut in its clip settings: a rename taking the clip's loop, events,
/// curves, sync markers and root motion with it; a take cut into clips, kept beside its whole clip
/// when one is added; a take's whole clip named back as the file names it saying nothing; written as
/// the importer reads them and kept in the model's sidecar.
/// </summary>
public sealed class ClipCutSettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-clip-cuts-{Guid.NewGuid():N}");

    public ClipCutSettingsTests() => Directory.CreateDirectory(Path.Combine(_root, "models"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Take 001 renamed Walk: a cut of all of it named so, and what it had moves with it; named back,
    /// nothing is left said of it.
    /// </summary>
    [Fact]
    public void ARenameTakesTheClipsSettingsWithIt()
    {
        ClipSettings take = ClipSettings.Default.WithLoop("Take 001", loops: true)
            .WithEvents("Take 001", [new ClipEvent(0.5f, "Step", "{}")])
            .WithRootMotion("Take 001", new RootMotionParts(Moves: true, Turns: false, Height: false));

        ClipSettings walk = take.WithName("Take 001", "Walk");
        Assert.Equal([new ClipCut("Walk", "Take 001", null, null)], walk.Cuts);
        Assert.True(walk.Loops("Walk"));
        Assert.False(walk.Loops("Take 001"));
        Assert.Single(walk.EventsOf("Walk"));
        Assert.Empty(walk.EventsOf("Take 001"));
        Assert.True(walk.RootMotionOf("Walk").Moves);
        Assert.Equal(
            """{"loop":["Walk"],"events":{"Walk":[{"time":0.5,"type":"Step","fields":{}}]},"rootMotion":{"Walk":{"moves":true}},"clips":[{"name":"Walk","take":"Take 001"}]}""",
            walk.ToJson());

        Assert.Equal([new ClipCut("Stroll", "Take 001", null, null)], walk.WithName("Walk", "Stroll").Cuts);
        Assert.Equal(take, walk.WithName("Walk", "Take 001"));
    }

    /// <summary>
    /// A clip added from a take imported whole keeps the take's whole clip before it; a cut set on a
    /// clip replaces its own; a clip taken away goes with what it had, and a take left with only its
    /// whole clip by its own name says nothing.
    /// </summary>
    [Fact]
    public void ATakeIsCutIntoClips()
    {
        ClipSettings two = ClipSettings.Default.WithCut(null, new ClipCut("Take 001 2", "Take 001", null, null));
        Assert.Equal([new ClipCut("Take 001", "Take 001", null, null), new ClipCut("Take 001 2", "Take 001", null, null)], two.Cuts);

        ClipSettings cut = two.WithCut("Take 001", new ClipCut("Idle", "Take 001", null, 1f))
            .WithCut("Take 001 2", new ClipCut("Walk", "Take 001", 1f, null))
            .WithLoop("Walk", loops: true);
        Assert.Equal([new ClipCut("Idle", "Take 001", null, 1f), new ClipCut("Walk", "Take 001", 1f, null)], cut.Cuts);
        Assert.Equal(
            """{"loop":["Walk"],"clips":[{"name":"Idle","take":"Take 001","to":1},{"name":"Walk","take":"Take 001","from":1}]}""",
            cut.ToJson());

        ClipSettings back = cut.WithoutClip("Walk");
        Assert.Equal([new ClipCut("Idle", "Take 001", null, 1f)], back.Cuts);
        Assert.Empty(back.Looped);
        Assert.True(two.WithoutClip("Take 001 2").SaysNothing);
    }

    /// <summary>The model's sidecar keeps its clips, read back as written; a clip with no name or take, or a time that is none, is left out and said.</summary>
    [Fact]
    public void AModelsSidecarKeepsItsClips()
    {
        File.WriteAllText(Path.Combine(_root, "models", "fox.fbx"), "not read");
        AssetDatabase database = AssetDatabase.Open(_root);
        ClipSettings cut = ClipSettings.Default.WithName("Take 001", "Walk").WithCut("Walk", new ClipCut("Walk", "Take 001", 0.0333f, 2.2f));
        Assert.True(database.Set("models/fox.fbx", ImportSettings.NothingSaid, cut));
        Assert.Equal(cut, AssetDatabase.Open(_root).ClipsOf("models/fox.fbx"));

        string sidecar = Path.Combine(_root, "models", "fox.fbx.abyss");
        string text = File.ReadAllText(sidecar).Replace("\"name\":\"Walk\"", "\"name\":\"\"", StringComparison.Ordinal).Replace("\"name\": \"Walk\"", "\"name\": \"\"", StringComparison.Ordinal);
        File.WriteAllText(sidecar, text);
        AssetDatabase reread = AssetDatabase.Open(_root);
        Assert.Empty(reread.ClipsOf("models/fox.fbx").Cuts);
        Assert.Contains(reread.Notes, note => note.Contains("not a name, a take and times", StringComparison.Ordinal));
    }
}
