using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>What the editor's taskbar button, Dock tile or launcher shows of a build.</summary>
public sealed class BuildTaskbarTests
{
    /// <summary>With no build under way and none failed, it shows nothing.</summary>
    [Fact]
    public void NoBuildShowsNothing()
    {
        BuildTaskbar taskbar = new();

        Assert.Equal(TaskbarProgress.None, taskbar.Show(null, null, failed: false, null, null, focused: false));
        Assert.Equal(TaskbarProgress.None, taskbar.Show(null, null, failed: false, null, null, focused: true));
    }

    /// <summary>A build that says how far it is shows that, kept between nothing and all; one that cannot say shows it is working.</summary>
    [Fact]
    public void ABuildShowsHowFarItIsWhereItCanSay()
    {
        BuildTaskbar taskbar = new();

        Assert.Equal(new TaskbarProgress(TaskbarState.Progress, 0.25f), taskbar.Show("Building pack 1 of 4", 0.25f, false, null, null, false));
        Assert.Equal(new TaskbarProgress(TaskbarState.Progress, 1f), taskbar.Show("Building pack 4 of 4", 1.5f, false, null, null, false));
        Assert.Equal(new TaskbarProgress(TaskbarState.Progress, 0f), taskbar.Show("Building pack", -1f, false, null, null, false));
        Assert.Equal(new TaskbarProgress(TaskbarState.Working, 0f), taskbar.Show("Building the player · 0:42", null, false, null, null, false));
        Assert.Equal(new TaskbarProgress(TaskbarState.Working, 0f), taskbar.Show("Building pack", float.NaN, false, null, null, false));
    }

    /// <summary>A cloud build's files sent or its game fetched shows the same, where no build on this computer is under way.</summary>
    [Fact]
    public void ACloudBuildShowsWhereNoBuildHereIsUnderWay()
    {
        BuildTaskbar taskbar = new();

        Assert.Equal(new TaskbarProgress(TaskbarState.Progress, 0.5f), taskbar.Show(null, null, false, "Uploading", 0.5f, false));
        Assert.Equal(new TaskbarProgress(TaskbarState.Working, 0f), taskbar.Show(null, null, false, "Packing", null, false));
        Assert.Equal(new TaskbarProgress(TaskbarState.Progress, 0.1f), taskbar.Show("Building pack 1 of 10", 0.1f, false, "Uploading", 0.5f, false));
    }

    /// <summary>
    /// A build that fails while the editor is not in front shows failed until the editor is in front again, and the
    /// outcome said on after that shows nothing: the failure was seen.
    /// </summary>
    [Fact]
    public void AFailureUnseenShowsUntilTheEditorIsInFront()
    {
        BuildTaskbar taskbar = new();
        taskbar.Show("Building the player · 0:10", null, failed: false, null, null, focused: false);

        TaskbarProgress failed = new(TaskbarState.Failed, 0f);
        Assert.Equal(failed, taskbar.Show(null, null, failed: true, null, null, focused: false));
        Assert.Equal(failed, taskbar.Show(null, null, failed: true, null, null, focused: false));
        Assert.Equal(TaskbarProgress.None, taskbar.Show(null, null, failed: true, null, null, focused: true));
        Assert.Equal(TaskbarProgress.None, taskbar.Show(null, null, failed: true, null, null, focused: false));
    }

    /// <summary>A build that fails in front of the person shows nothing: the Build window says it where they look.</summary>
    [Fact]
    public void AFailureInFrontShowsNothing()
    {
        BuildTaskbar taskbar = new();
        taskbar.Show("Building pack 1 of 2", 0.5f, failed: false, null, null, focused: true);

        Assert.Equal(TaskbarProgress.None, taskbar.Show(null, null, failed: true, null, null, focused: true));
        Assert.Equal(TaskbarProgress.None, taskbar.Show(null, null, failed: true, null, null, focused: false));
    }

    /// <summary>
    /// A failure is told as a build ends, not by the outcome alone: one said from an earlier build shows nothing, and a
    /// build that succeeds or is stopped shows nothing once it ends.
    /// </summary>
    [Fact]
    public void OnlyABuildEndingInFailureShowsFailed()
    {
        BuildTaskbar earlier = new();
        Assert.Equal(TaskbarProgress.None, earlier.Show(null, null, failed: true, null, null, focused: false));

        BuildTaskbar ended = new();
        ended.Show("Building pack 1 of 2", 0.5f, failed: false, null, null, focused: false);
        Assert.Equal(TaskbarProgress.None, ended.Show(null, null, failed: false, null, null, focused: false));
    }

    /// <summary>A new build takes the place of a failure unseen, and shows failed again only if it fails too.</summary>
    [Fact]
    public void ANewBuildTakesThePlaceOfAFailure()
    {
        BuildTaskbar taskbar = new();
        taskbar.Show("Building pack 1 of 2", 0.5f, false, null, null, false);
        taskbar.Show(null, null, failed: true, null, null, focused: false);

        Assert.Equal(new TaskbarProgress(TaskbarState.Progress, 0.5f), taskbar.Show("Building pack 1 of 2", 0.5f, true, null, null, false));
        Assert.Equal(TaskbarProgress.None, taskbar.Show(null, null, failed: false, null, null, focused: false));
    }
}
