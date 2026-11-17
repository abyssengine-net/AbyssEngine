using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A clip's timeline: which clip is picked, where its playhead is and whether it plays, kept by the
/// clip's name as its model is imported again, and the ruler's steps.
/// </summary>
public sealed class ClipTimelineTests
{
    private static readonly ModelClip Walk = new("Walk", 0.71f, true, 21, 18);
    private static readonly ModelClip Run = new("Run", 1.16f, true, 21, 25);

    /// <summary>
    /// A clip picked starts at its beginning, stopped; another picked starts again; the one picked,
    /// picked again, picks none; and with none, Play does nothing.
    /// </summary>
    [Fact]
    public void AClipIsPickedFromItsRowAndPickedAgainForNone()
    {
        var timeline = new ClipTimeline();
        Assert.Null(timeline.Clip);
        Assert.Equal("0.00 / 0.00 s", timeline.TimeText);
        timeline.TogglePlay();
        Assert.False(timeline.Playing, "nothing to play");

        timeline.Pick(Walk);
        Assert.Equal((Walk, 0f, false), (timeline.Clip, timeline.Time, timeline.Playing));
        timeline.Seek(0.3f);
        timeline.TogglePlay();
        Assert.Equal("0.30 / 0.71 s", timeline.TimeText);

        timeline.Pick(Run);
        Assert.Equal((Run, 0f, false), (timeline.Clip, timeline.Time, timeline.Playing));

        timeline.Pick(Run);
        Assert.Null(timeline.Clip);
        Assert.Equal(0f, timeline.Duration);
    }

    /// <summary>
    /// The playhead is moved within the clip, to its start, and on while it plays only, from the
    /// start again at the clip's end; a step that is no time moves nothing.
    /// </summary>
    [Fact]
    public void ThePlayheadMovesWithinTheClipAndRoundAgainWhileItPlays()
    {
        var timeline = new ClipTimeline();
        timeline.Pick(Walk);

        timeline.Seek(5f);
        Assert.Equal(0.71f, timeline.Time);
        timeline.Seek(-1f);
        Assert.Equal(0f, timeline.Time);
        timeline.Seek(float.NaN);
        Assert.Equal(0f, timeline.Time);

        timeline.Advance(0.2f);
        Assert.Equal(0f, timeline.Time);

        timeline.TogglePlay();
        timeline.Advance(0.5f);
        Assert.Equal(0.5f, timeline.Time, 1e-5f);
        timeline.Advance(0.3f);
        Assert.Equal(0.09f, timeline.Time, 1e-5f);
        timeline.Advance(float.NaN);
        timeline.Advance(-1f);
        Assert.Equal(0.09f, timeline.Time, 1e-5f);

        timeline.ToStart();
        Assert.Equal(0f, timeline.Time);
        Assert.True(timeline.Playing, "going to the start does not stop it");
    }

    /// <summary>
    /// Imported again, the clip picked is kept by its name at its new length, the playhead within
    /// it; gone, none is picked.
    /// </summary>
    [Fact]
    public void ThePickedClipIsKeptByItsNameAsItsModelIsImportedAgain()
    {
        var timeline = new ClipTimeline();
        timeline.Refresh([Walk]);
        Assert.Null(timeline.Clip);

        timeline.Pick(Walk);
        timeline.Seek(0.7f);
        ModelClip shorter = Walk with { Duration = 0.5f };
        timeline.Refresh([Run, shorter]);
        Assert.Equal((shorter, 0.5f), (timeline.Clip, timeline.Time));

        timeline.Refresh([Run]);
        Assert.Null(timeline.Clip);
    }

    /// <summary>The ruler's step is the finest that leaves its marks far enough apart, and one second for no ruler.</summary>
    [Theory]
    [InlineData(0.71f, 300f, 0.2f)]
    [InlineData(0.71f, 1000f, 0.05f)]
    [InlineData(3.42f, 300f, 1f)]
    [InlineData(60f, 300f, 10f)]
    [InlineData(0f, 300f, 1f)]
    [InlineData(1f, 0f, 1f)]
    public void TheRulerIsMarkedFinelyButNotCrowded(float duration, float width, float step) =>
        Assert.Equal(step, ClipTimeline.StepOf(duration, width));
}
