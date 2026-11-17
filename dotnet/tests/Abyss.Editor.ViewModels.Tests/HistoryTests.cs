using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Taking back what somebody did.
/// </summary>
/// <remarks>
/// <para>
/// <b>Neither of the editor's writes needed a command object, and that is the whole design.</b>
/// Both are "set this thing to that value", so the thing that undoes one is the same write with
/// the value it had before — which means an entry is plain data, and a test can read exactly what
/// would be posted rather than running it to find out.
/// </para>
/// <para>
/// The other half of these is about where the "before" comes from, because getting that wrong is
/// silent: an undo that put back the wrong number would look like an undo.
/// </para>
/// </remarks>
public sealed class HistoryTests
{
    private const uint Component = 7;
    private const ulong Entity = 1;

    private static FieldEdit Write(double value, int offset = 16) =>
        new(Entity, new ComponentId(Component), offset, FieldKind.F32, value);

    private static FieldChange Moved(double before, double after) =>
        new(Write(before), Write(after), "Transform.translation.x");

    /// <summary>Recording something makes it undoable and nothing redoable.</summary>
    [Fact]
    public void RecordingMakesSomethingUndoable()
    {
        var history = new History();

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal("Undo", history.UndoName);

        history.Record(Moved(1, 2));

        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal("Undo Transform.translation.x", history.UndoName);
        Assert.Equal(1, history.Count);
    }

    /// <summary>Undoing replays the change backwards, and redoing replays it forwards.</summary>
    /// <remarks>
    /// The direction is the whole of the event: what to post is already in the entry, and
    /// whichever of its two writes is wanted depends only on which way somebody is going.
    /// </remarks>
    [Fact]
    public void UndoingReplaysTheChangeBackwards()
    {
        var history = new History();
        List<(Change Change, bool Forward)> replayed = [];
        history.Replay += (change, forward) => replayed.Add((change, forward));

        FieldChange moved = Moved(1, 2);
        history.Record(moved);

        history.Undo.Execute(null);

        Assert.Equal((moved, false), Assert.Single(replayed));
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);
        Assert.Equal("Redo Transform.translation.x", history.RedoName);

        history.Redo.Execute(null);

        Assert.Equal(2, replayed.Count);
        Assert.Equal((moved, true), replayed[1]);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);
    }

    /// <summary>Several changes come back in the order they were made, last first.</summary>
    [Fact]
    public void ChangesComeBackLastFirst()
    {
        var history = new History();
        List<Change> replayed = [];
        history.Replay += (change, _) => replayed.Add(change);

        FieldChange first = Moved(1, 2);
        FieldChange second = Moved(2, 3);
        FieldChange third = Moved(3, 4);

        history.Record(first);
        history.Record(second);
        history.Record(third);

        history.Undo.Execute(null);
        history.Undo.Execute(null);
        history.Undo.Execute(null);

        Assert.Equal([third, second, first], replayed);
        Assert.False(history.CanUndo);
    }

    /// <summary>Doing something new throws away what was undone.</summary>
    /// <remarks>
    /// The ordinary rule, and worth a test because the alternative is a branching history nobody
    /// asked for: once somebody has undone three things and then done something else, those three
    /// are not a future any more.
    /// </remarks>
    [Fact]
    public void DoingSomethingNewThrowsAwayWhatWasUndone()
    {
        var history = new History();
        history.Record(Moved(1, 2));
        history.Undo.Execute(null);

        Assert.True(history.CanRedo);

        history.Record(Moved(5, 6));

        Assert.False(history.CanRedo);
        Assert.True(history.CanUndo);
    }

    /// <summary>Undoing or redoing nothing does nothing.</summary>
    [Fact]
    public void UndoingNothingDoesNothing()
    {
        var history = new History();
        int replayed = 0;
        history.Replay += (_, _) => replayed++;

        history.Undo.Execute(null);
        history.Redo.Execute(null);

        Assert.Equal(0, replayed);
        Assert.False(history.Undo.CanExecute(null));
        Assert.False(history.Redo.CanExecute(null));
    }

    /// <summary>The oldest change is forgotten rather than the list growing for ever.</summary>
    [Fact]
    public void TheOldestChangeIsForgotten()
    {
        var history = new History();

        for (int i = 0; i < History.Depth + 10; i++)
        {
            history.Record(Moved(i, i + 1));
        }

        Assert.Equal(History.Depth, history.Count);
    }

    /// <summary>Opening a different scene forgets everything.</summary>
    /// <remarks>
    /// An entry names an entity and a component id, and both mean something only in the world that
    /// issued them. Undoing into a replaced scene would write at an entity that no longer exists —
    /// refused if you are lucky, and aimed at whatever reused the slot if you are not.
    /// </remarks>
    [Fact]
    public void ClearingForgetsEverything()
    {
        var history = new History();
        history.Record(Moved(1, 2));
        history.Record(Moved(2, 3));
        history.Undo.Execute(null);

        history.Clear();

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal(0, history.Count);
    }

    /// <summary>The menu items tell bindings to ask again as the stacks change.</summary>
    /// <remarks>
    /// Without this a grayed-out Undo stays grayed out after the first edit, which reads as the
    /// feature not being there at all.
    /// </remarks>
    [Fact]
    public void TheCommandsSayWhenTheyBecomeAvailable()
    {
        var history = new History();
        int asked = 0;
        history.Undo.CanExecuteChanged += (_, _) => asked++;

        history.Record(Moved(1, 2));

        Assert.True(asked > 0);
        Assert.True(history.Undo.CanExecute(null));
    }

    /// <summary>
    /// Going back to a mark forgets what was done since and brings back what could be redone then:
    /// what Stop does with the changes made while the game played.
    /// </summary>
    [Fact]
    public void GoingBackToAMarkForgetsWhatCameSince()
    {
        var history = new History();
        history.Record(Moved(1, 2));
        history.Record(Moved(2, 3));
        history.Undo.Execute(null);

        History.Bookmark mark = history.Mark();

        history.Record(Moved(2, 9));
        history.Record(Moved(9, 10));
        Assert.False(history.CanRedo, "recording cleared what could be redone");

        List<bool> replayed = [];
        history.Replay += (_, forwards) => replayed.Add(forwards);
        history.ReturnTo(mark);

        Assert.Empty(replayed);
        Assert.Equal(1, history.Count);
        Assert.Equal("Redo Transform.translation.x", history.RedoName);
        Assert.True(history.Redo.CanExecute(null));
    }

    /// <summary>
    /// Going back to a mark keeps what was done since to a material file, which Stop does not put
    /// back, after what was there and in the order it was done, and nothing can be redone then; a
    /// surface of no file is forgotten as everything else is.
    /// </summary>
    [Fact]
    public void GoingBackToAMarkKeepsWhatWasDoneToAMaterialFile()
    {
        var material = new MaterialId(5);
        SurfaceChange Surface(float before, float after, string file) => new(
            new MaterialEdit(material, MaterialSpec.Default with { Metallic = before }),
            new MaterialEdit(material, MaterialSpec.Default with { Metallic = after }),
            "metallic",
            file);

        var history = new History();
        SurfaceChange first = Surface(0, 0.1f, "materials/Red.mat");
        history.Record(first);
        history.Record(Moved(5, 6));
        history.Undo.Execute(null);

        History.Bookmark mark = history.Mark();

        SurfaceChange playing = Surface(0.1f, 0.2f, "materials/Red.mat");
        history.Record(playing);
        history.Record(Moved(2, 9));
        history.Record(Surface(0, 1, string.Empty));
        var picked = new MaterialFileChange("materials/Red.mat", "{}", "{ }", "Red.mat shader");
        history.Record(picked);

        history.ReturnTo(mark);

        Assert.False(history.CanRedo, "what could be redone at the mark");
        Assert.Equal([first, playing, picked], Undone(history));
    }

    /// <summary>A change still held at a mark is not added to after it.</summary>
    [Fact]
    public void AMarkClosesTheEntryStillHeld()
    {
        var history = new History();
        history.Record(Moved(1, 2));
        history.Hold(Box);

        _ = history.Mark();
        history.Record(Moved(2, 3));
        history.Hold(Box);

        Assert.Equal([Moved(1, 2), Moved(2, 3)], Undone(history));
    }

    /// <summary>The number a panel gives the box being dragged.</summary>
    private const uint Box = 11;

    /// <summary>Another control's number.</summary>
    private const uint Other = 12;

    /// <summary>
    /// A number dragged is one entry: every change made while the box stays held folds into the
    /// first, which keeps what the first replaced and takes what the last asked for.
    /// </summary>
    /// <remarks>
    /// Each frame of a drag writes, so that the world moves with it, and ends with the box held —
    /// the panel says which control is held once a frame, after everything is drawn.
    /// </remarks>
    [Fact]
    public void ADragIsOneEntry()
    {
        var history = new History();
        List<(Change Change, bool Forward)> replayed = [];
        history.Replay += (change, forward) => replayed.Add((change, forward));

        for (int frame = 0; frame < 30; frame++)
        {
            history.Record(Moved(frame, frame + 1));
            history.Hold(Box);
        }

        Assert.Equal(1, history.Count);
        Assert.Equal("Undo Transform.translation.x", history.UndoName);

        history.Undo.Execute(null);

        Assert.Equal((Moved(0, 30), false), Assert.Single(replayed));
        Assert.False(history.CanUndo);
    }

    /// <summary>
    /// A slider writes in the frame it is pressed, before anything could have said it was held, and
    /// that write is the start of its drag: the frame's end says which control made it.
    /// </summary>
    [Fact]
    public void AChangeMadeInTheFrameAControlIsTakenIsTheStartOfItsDrag()
    {
        var history = new History();
        history.Hold(0);

        history.Record(Moved(0, 5));
        history.Hold(Box);
        history.Record(Moved(5, 6));
        history.Hold(Box);

        Assert.Equal([Moved(0, 6)], Undone(history));
    }

    /// <summary>Letting go ends a drag, so dragging the same box again is another entry.</summary>
    [Fact]
    public void LettingGoEndsTheDrag()
    {
        var history = new History();

        history.Record(Moved(0, 1));
        history.Hold(Box);
        history.Record(Moved(1, 2));
        history.Hold(Box);

        // A frame that ends with nothing held: the box was let go. Then it is pressed again, which
        // changes nothing until the pointer has moved far enough to be a drag.
        history.Hold(0);
        history.Hold(Box);

        history.Record(Moved(2, 3));
        history.Hold(Box);
        history.Record(Moved(3, 4));
        history.Hold(Box);

        Assert.Equal([Moved(0, 2), Moved(2, 4)], Undone(history));
    }

    /// <summary>Taking another control ends the drag, even to the same number.</summary>
    [Fact]
    public void TakingAnotherControlEndsTheDrag()
    {
        var history = new History();

        history.Record(Moved(0, 1));
        history.Hold(Box);
        history.Hold(Other);
        history.Record(Moved(1, 2));
        history.Hold(Other);

        Assert.Equal([Moved(0, 1), Moved(1, 2)], Undone(history));
    }

    /// <summary>
    /// What is changed while nothing is held is an entry each — a menu, a key — and so is what one
    /// frame changes before its end has said which control made it.
    /// </summary>
    [Fact]
    public void ChangesMadeWithNothingHeldAreAnEntryEach()
    {
        var history = new History();

        history.Record(Moved(0, 1));
        history.Hold(0);
        history.Record(Moved(1, 2));
        history.Record(Moved(2, 3));
        history.Hold(0);

        Assert.Equal([Moved(0, 1), Moved(1, 2), Moved(2, 3)], Undone(history));
    }

    /// <summary>
    /// A change to another number is not folded in: another entity's, another component's, another
    /// field's, or the same bytes read as another kind.
    /// </summary>
    /// <remarks>Each differs from the one before it in one way only.</remarks>
    [Fact]
    public void AChangeToAnotherNumberIsAnotherEntry()
    {
        FieldChange At(ulong entity, uint component, int offset, FieldKind kind)
        {
            var write = new FieldEdit(entity, new ComponentId(component), offset, kind, 0);
            return new FieldChange(write, write with { Value = 1 }, "a number");
        }

        Change[] each =
        [
            At(1, 7, 16, FieldKind.F32),
            At(2, 7, 16, FieldKind.F32),
            At(2, 8, 16, FieldKind.F32),
            At(2, 8, 20, FieldKind.F32),
            At(2, 8, 20, FieldKind.I32),
        ];

        Assert.Equal(each, Dragged(each));
    }

    /// <summary>
    /// Undoing or redoing in the middle of a drag ends it: what is changed next is an entry of its
    /// own, not a change to the one just redone.
    /// </summary>
    [Fact]
    public void UndoingOrRedoingEndsTheDrag()
    {
        var history = new History();

        history.Record(Moved(0, 1));
        history.Hold(Box);
        history.Undo.Execute(null);
        history.Redo.Execute(null);
        history.Record(Moved(1, 2));
        history.Hold(Box);

        Assert.Equal([Moved(0, 1), Moved(1, 2)], Undone(history));
    }

    /// <summary>Going back to a mark ends a drag too, as Stop does it.</summary>
    [Fact]
    public void GoingBackToAMarkEndsTheDrag()
    {
        var history = new History();

        history.Record(Moved(0, 1));
        history.Hold(Box);
        history.ReturnTo(history.Mark());
        history.Record(Moved(1, 2));
        history.Hold(Box);

        Assert.Equal(2, history.Count);
    }

    /// <summary>
    /// A rotation's angle dragged is several numbers at every frame, and folds as one does; four
    /// numbers elsewhere do not.
    /// </summary>
    [Fact]
    public void SeveralNumbersChangedTogetherFoldAsOneDoes()
    {
        FieldEdit[] Turned(double by) => [Write(by, 28), Write(by, 32), Write(by, 36), Write(by, 40)];
        FieldsChange Turn(double from, double to) => new(Turned(from), Turned(to), "Transform.rotation");

        FieldsChange drag = Assert.IsType<FieldsChange>(Assert.Single(Dragged(Turn(0, 1), Turn(1, 2), Turn(2, 3))));
        Assert.Equal(Turned(0), drag.Before);
        Assert.Equal(Turned(3), drag.After);

        static FieldEdit[] Along(FieldEdit[] edits) => [.. edits.Select(edit => edit with { Offset = edit.Offset + 4 })];
        FieldsChange shifted = new(Along(Turned(1)), Along(Turned(2)), "Transform.rotation");
        Assert.Equal(2, Dragged(Turn(0, 1), shifted).Length);
    }

    /// <summary>
    /// A number in an enum's variant dragged is the enum changed at every frame, and folds the same
    /// way; an enum elsewhere in the component does not.
    /// </summary>
    [Fact]
    public void AnEnumChangedAtEveryFrameFolds()
    {
        ChoiceChange Set(string path, string before, string after) =>
            new(Entity, new ComponentId(Component), path, before, after, "Light.shadow");

        Assert.Equal(
            [Set("shadow", """{"Soft":1.0}""", """{"Soft":3.0}""")],
            Dragged(Set("shadow", """{"Soft":1.0}""", """{"Soft":2.0}"""), Set("shadow", """{"Soft":2.0}""", """{"Soft":3.0}""")));

        Assert.Equal(
            2,
            Dragged(Set("shadow", "1", "2"), Set("falloff", "2", "3")).Length);
    }

    /// <summary>A surface's number dragged folds; another surface's does not.</summary>
    [Fact]
    public void ASurfaceChangedAtEveryFrameFolds()
    {
        SurfaceChange Shine(uint material, float from, float to) => new(
            new MaterialEdit(new MaterialId(material), MaterialSpec.Default with { Metallic = from }),
            new MaterialEdit(new MaterialId(material), MaterialSpec.Default with { Metallic = to }),
            "metallic");

        Assert.Equal([Shine(3, 0f, 0.5f)], Dragged(Shine(3, 0f, 0.25f), Shine(3, 0.25f, 0.5f)));
        Assert.Equal(2, Dragged(Shine(3, 0f, 0.25f), Shine(4, 0.25f, 0.5f)).Length);
    }

    /// <summary>A rename, a switch, an add and a removal are each a thing done once, held or not.</summary>
    [Fact]
    public void WhatIsNotASetValueNeverFolds()
    {
        Change[] once =
        [
            new NameChange(Entity, "Cube", "Crate"),
            new NameChange(Entity, "Crate", "Box"),
            new ActiveChange(Entity, true, false),
            new ActiveChange(Entity, false, true),
            new AddComponentChange(Entity, "PointLight", new AddedComponents()),
            new AddComponentChange(Entity, "PointLight", new AddedComponents()),
            new RemoveComponentChange(Entity, [new ComponentId(Component)], [], "Transform", 1),
            new RemoveComponentChange(Entity, [new ComponentId(Component)], [], "Transform", 2),
        ];

        Assert.Equal(once, Dragged(once));
    }

    /// <summary>
    /// A handle dragged is one entry, keeping each transform before and taking the latest after,
    /// for as long as it moves the same entities; another set of them is another entry; and one
    /// that ends where it began is none.
    /// </summary>
    [Fact]
    public void AHandleDraggedIsOneEntryForTheSameEntities()
    {
        static Placed At(ulong entity, float x) => new(entity, new System.Numerics.Vector3(x, 0f, 0f), System.Numerics.Quaternion.Identity, System.Numerics.Vector3.One);

        Placed[] before = [At(1, 0f), At(2, 0f)];

        TransformChange one = Assert.IsType<TransformChange>(Assert.Single(
            Dragged(
                new TransformChange(before, [At(1, 1f), At(2, 1f)], "move 2 entities"),
                new TransformChange(before, [At(1, 2f), At(2, 2f)], "move 2 entities"),
                new TransformChange(before, [At(1, 3f), At(2, 3f)], "move 2 entities"))));
        Assert.Equal(before, one.Before);
        Assert.Equal([At(1, 3f), At(2, 3f)], one.After);
        Assert.Equal("move 2 entities", one.Name);

        Assert.Equal(2, Dragged(
            new TransformChange(before, [At(1, 1f), At(2, 1f)], "move 2 entities"),
            new TransformChange([At(1, 0f)], [At(1, 2f)], "move one")).Length);

        Assert.Empty(Dragged(
            new TransformChange(before, [At(1, 1f), At(2, 1f)], "move 2 entities"),
            new TransformChange(before, before, "move 2 entities")));
    }

    /// <summary>Records every change as a frame of one drag of <see cref="Box"/>, and returns what is undone, oldest first.</summary>
    private static Change[] Dragged(params Change[] changes)
    {
        var history = new History();

        foreach (Change change in changes)
        {
            history.Record(change);
            history.Hold(Box);
        }

        return Undone(history);
    }

    /// <summary>Undoes everything a history holds, and returns what was undone, oldest first.</summary>
    private static Change[] Undone(History history)
    {
        List<Change> undone = [];
        history.Replay += (change, _) => undone.Add(change);

        while (history.CanUndo)
        {
            history.Undo.Execute(null);
        }

        undone.Reverse();
        return [.. undone];
    }
}
