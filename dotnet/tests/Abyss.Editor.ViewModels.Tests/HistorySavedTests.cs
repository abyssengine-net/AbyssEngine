using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Whether the world has changed since it was saved, which is where the history is rather than
/// whether anything was done: undoing back to the save is saved, and doing it again is not.
/// </summary>
public sealed class HistorySavedTests
{
    private const uint Component = 7;
    private const uint Box = 11;

    private static FieldChange Moved(double before, double after, uint component = Component) =>
        new(
            new FieldEdit(1, new ComponentId(component), 16, FieldKind.F32, before),
            new FieldEdit(1, new ComponentId(component), 16, FieldKind.F32, after),
            "Transform.translation.x");

    private static SurfaceChange FileSurface(float before, float after)
    {
        var material = new MaterialId(5);
        return new SurfaceChange(
            new MaterialEdit(material, MaterialSpec.Default with { Metallic = before }),
            new MaterialEdit(material, MaterialSpec.Default with { Metallic = after }),
            "metallic",
            "materials/Red.mat");
    }

    /// <summary>
    /// A change done is unsaved until a save; undone back to the save it is saved again, and done
    /// again it is not; and a change undone from before the save is unsaved too.
    /// </summary>
    [Fact]
    public void UndoingBackToTheSaveIsSaved()
    {
        var history = new History();
        List<string> told = [];
        history.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        Assert.False(history.Unsaved, "opened, nothing has changed");

        history.Record(Moved(1, 2));
        Assert.True(history.Unsaved);
        Assert.Contains(nameof(History.Unsaved), told);

        history.Saved();
        Assert.False(history.Unsaved);

        history.Record(Moved(5, 6));
        Assert.True(history.Unsaved);

        history.Undo.Execute(null);
        Assert.False(history.Unsaved, "back where it was saved");

        history.Undo.Execute(null);
        Assert.True(history.Unsaved, "before the save is not the save either");

        history.Redo.Execute(null);
        Assert.False(history.Unsaved);

        history.Redo.Execute(null);
        Assert.True(history.Unsaved);
    }

    /// <summary>
    /// Doing something new after undoing past the save throws away the way back to it, so it is
    /// unsaved whatever is undone or done again after that, until the next save.
    /// </summary>
    [Fact]
    public void DoingSomethingElseAfterUndoingPastTheSaveLosesIt()
    {
        var history = new History();
        history.Record(Moved(1, 2));
        history.Saved();

        history.Undo.Execute(null);
        history.Record(Moved(1, 3));
        history.Undo.Execute(null);

        Assert.True(history.Unsaved, "where the save was cannot be got back to");

        history.Saved();
        Assert.False(history.Unsaved);
    }

    /// <summary>
    /// A material file's change is saved to its file as it is made, so it does not make the scene
    /// unsaved, done or undone; nor does a drag that comes back to where it began.
    /// </summary>
    [Fact]
    public void WhatIsSavedAlreadyOrUndoneByItselfIsNotUnsaved()
    {
        var history = new History();

        history.Record(FileSurface(0, 0.5f));
        Assert.False(history.Unsaved);
        history.Undo.Execute(null);
        Assert.False(history.Unsaved);

        history.Record(Moved(1, 2));
        history.Hold(Box);
        history.Record(Moved(2, 1));
        history.Hold(Box);

        Assert.Equal(0, history.Count);
        Assert.False(history.Unsaved, "dragged and put back where it was");
    }

    /// <summary>A save in the middle of a drag closes it, so what the drag does after the save is unsaved.</summary>
    [Fact]
    public void ASaveClosesTheEntryStillHeld()
    {
        var history = new History();
        history.Record(Moved(1, 2));
        history.Hold(Box);

        history.Saved();
        history.Record(Moved(2, 3));
        history.Hold(Box);

        Assert.Equal(2, history.Count);
        Assert.True(history.Unsaved);
        history.Undo.Execute(null);
        Assert.False(history.Unsaved);
    }

    /// <summary>
    /// What changes the world without being an entry keeps it unsaved whatever is undone, until the
    /// next save; and opening another scene, which clears the history, is saved.
    /// </summary>
    [Fact]
    public void ChangedOutsideTheHistoryIsUnsavedUntilASave()
    {
        var history = new History();
        history.MarkUnsaved();
        Assert.True(history.Unsaved);

        history.Record(Moved(1, 2));
        history.Undo.Execute(null);
        Assert.True(history.Unsaved);

        history.Saved();
        Assert.False(history.Unsaved);

        history.MarkUnsaved();
        history.Clear();
        Assert.False(history.Unsaved, "another scene, as it was opened");

        history.MarkUnsaved();
        history.Record(Moved(1, 2));
        history.Clear();
        Assert.False(history.Unsaved);
    }

    /// <summary>
    /// Stop goes back to how far from the save the scene was when Play was pressed, whatever was
    /// done while it played; a material file changed then stays changed and is not counted.
    /// </summary>
    [Fact]
    public void StopGoesBackToWhetherItWasSavedAtPlay()
    {
        var history = new History();
        history.Record(Moved(1, 2));
        history.Saved();

        History.Bookmark clean = history.Mark();
        Assert.False(clean.Unsaved);
        history.Record(Moved(2, 3));
        history.Record(FileSurface(0, 1));
        history.ReturnTo(clean);
        Assert.False(history.Unsaved);

        history.Record(Moved(5, 6));
        History.Bookmark changed = history.Mark();
        Assert.True(changed.Unsaved);
        history.Undo.Execute(null);
        history.ReturnTo(changed);
        Assert.True(history.Unsaved);

        // Still one away from the save, so one undo after Stop reaches it.
        history.Undo.Execute(null);
        Assert.False(history.Unsaved);

        // The way back to the save lost while the game played is not lost after Stop.
        History.Bookmark saved = history.Mark();
        history.Undo.Execute(null);
        history.Record(Moved(1, 4));
        Assert.True(history.Unsaved);
        history.ReturnTo(saved);
        Assert.False(history.Unsaved);
    }

    /// <summary>
    /// Saved with nothing done, and then more done than the history remembers, the oldest is
    /// forgotten and can never be undone, so undoing all that is left is not the save.
    /// </summary>
    [Fact]
    public void ForgettingTheWayBackToTheSaveLeavesItUnsaved()
    {
        var history = new History();

        for (int at = 0; at <= History.Depth; at++)
        {
            history.Record(Moved(at, at + 1, Component + (uint)at));
        }

        while (history.CanUndo)
        {
            history.Undo.Execute(null);
        }

        Assert.True(history.Unsaved);
    }

    /// <summary>
    /// The scripts loaded again, what led forward to the save from where the history is may be
    /// forgotten; then the save cannot be got back to. What was forgotten behind does not matter.
    /// </summary>
    [Fact]
    public void ForgettingWhatLedForwardToTheSaveLosesIt()
    {
        var history = new History();
        history.Record(Moved(1, 2, 3));
        history.Record(Moved(1, 2));
        history.Saved();
        history.Undo.Execute(null);

        Assert.Equal(1, history.Move([], [new ComponentId(3)]));
        history.Redo.Execute(null);
        Assert.False(history.Unsaved, "what was forgotten was behind, not on the way");

        history.Undo.Execute(null);
        Assert.Equal(1, history.Move([], [new ComponentId(Component)]));
        Assert.False(history.CanRedo);
        Assert.True(history.Unsaved);
    }

    /// <summary>What is forgotten ahead past the save leaves the way to it, which is still saved when it is redone.</summary>
    [Fact]
    public void ForgettingWhatIsPastTheSaveKeepsTheWayToIt()
    {
        var history = new History();
        history.Record(Moved(1, 2));
        history.Saved();
        history.Record(Moved(1, 2, 3));
        history.Undo.Execute(null);
        history.Undo.Execute(null);

        Assert.Equal(1, history.Move([], [new ComponentId(3)]));
        history.Redo.Execute(null);

        Assert.False(history.Unsaved);
        Assert.False(history.CanRedo);
    }
}
