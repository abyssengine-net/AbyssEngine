using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>Play, Pause and Step: what each asks for, and what they show.</summary>
public sealed class PlayViewModelTests
{
    /// <summary>Play asks to play from the scene and to stop while playing: one button does both.</summary>
    [Fact]
    public void PlayAsksToPlayAndThenToStop()
    {
        var play = new PlayViewModel();
        List<string> asked = [];
        play.PlayRequested += () => asked.Add("play");
        play.StopRequested += () => asked.Add("stop");

        play.Play.Execute(null);
        Assert.Equal(["play"], asked);
        Assert.False(play.IsPlaying, "asking is not playing: the buttons show what is reported");

        play.Report(PlayState.Playing);
        play.Play.Execute(null);

        Assert.Equal(["play", "stop"], asked);
    }

    /// <summary>Pause is offered only while the game plays, and asks for the opposite of what it shows.</summary>
    [Fact]
    public void PauseIsOfferedWhilePlayingAndToggles()
    {
        var play = new PlayViewModel();
        List<bool> asked = [];
        play.PauseRequested += asked.Add;

        Assert.False(play.Pause.CanExecute(null));

        play.Report(PlayState.Playing);
        Assert.True(play.Pause.CanExecute(null));
        play.Pause.Execute(null);

        play.Report(PlayState.Paused);
        Assert.True(play.IsPlaying && play.IsPaused);
        play.Pause.Execute(null);

        Assert.Equal([true, false], asked);
    }

    /// <summary>Step is offered from the scene as well, where it plays the game held.</summary>
    [Fact]
    public void StepIsAlwaysOffered()
    {
        var play = new PlayViewModel();
        int asked = 0;
        play.StepRequested += () => asked++;

        Assert.True(play.Step.CanExecute(null));
        play.Step.Execute(null);

        Assert.Equal(1, asked);
    }
}
