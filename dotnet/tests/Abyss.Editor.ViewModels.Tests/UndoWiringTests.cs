using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Where an undo's "before" comes from, and what happens when one is replayed.
/// </summary>
/// <remarks>
/// <b>The failure this guards against is silent.</b> An undo that put back the wrong number would
/// look exactly like an undo working - the box changes, the world changes, and only the person who
/// remembers what the value used to be would know. So most of these read the recorded entry rather
/// than watching the panel move.
/// </remarks>
public sealed class UndoWiringTests
{
    private const ulong Entity = 1;

    private sealed class RecordingEngine : IEngineGateway
    {
        public List<Action<World>> Posted { get; } = [];

        public void Post(Action<World> work) => Posted.Add(work);
    }

    private static InspectionSnapshot WithTransform(long sequence = 1, double x = 6.5) =>
        Snapshots.Of(
            sequence,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    7,
                    "Transform",
                    48,
                    Snapshots.Field("translation.x", 16, x),
                    Snapshots.Field("translation.y", 20, 0)),
            ]);

    private static FieldValueViewModel Box(InspectorViewModel inspector, string label) =>
        inspector.Components[0].Fields
            .Single(row => row.Name == "translation")
            .Values.Single(value => value.Label == label);

    /// <summary>A change carries the number that was there and the number a person wrote.</summary>
    [Fact]
    public void AChangeCarriesWhatItReplaced()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(WithTransform());

        Box(inspector, "x").Value = 20;

        FieldChange change = Assert.IsType<FieldChange>(Assert.Single(changes));

        Assert.Equal(6.5, change.Before.Value);
        Assert.Equal(20, change.After.Value);
        Assert.Equal(16, change.Before.Offset);
        Assert.Equal(Entity, change.Before.Entity);
        Assert.Equal(new ComponentId(7), change.Before.Component);
    }

    /// <summary>The entry is named after the component, the row and the box.</summary>
    /// <remarks>
    /// Built on the way up, because each of the three is known in exactly one place - and it is
    /// what lets the menu read "Undo Transform.translation.x" rather than "Undo".
    /// </remarks>
    [Fact]
    public void TheEntryIsNamedAfterWhatWasChanged()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(WithTransform());

        Box(inspector, "y").Value = 3;

        Assert.Equal("Transform.translation.y", Assert.Single(changes).Name);
    }

    /// <summary>Two edits in a row step back one at a time rather than to the world's value.</summary>
    /// <remarks>
    /// <b>The "before" is whatever the box held an instant earlier, not what the world last
    /// said.</b> Typing 1 then 2 then 3 and undoing three times should walk back through 2 and 1;
    /// recording the world's value each time would jump straight to the start and lose two steps.
    /// </remarks>
    [Fact]
    public void EachEditStepsBackOnlyOneStep()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(WithTransform(x: 0));

        FieldValueViewModel box = Box(inspector, "x");
        box.Value = 1;
        box.Value = 2;
        box.Value = 3;

        Assert.Equal([0d, 1d, 2d], changes.Cast<FieldChange>().Select(change => change.Before.Value));
        Assert.Equal([1d, 2d, 3d], changes.Cast<FieldChange>().Select(change => change.After.Value));
    }

    /// <summary>A surface change carries the whole description it replaced.</summary>
    /// <remarks>
    /// Not the one field that moved: a material is rebuilt from a description rather than patched,
    /// so the smallest thing that can be put back is a whole description.
    /// </remarks>
    [Fact]
    public void ASurfaceChangeCarriesTheWholeDescription()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);

        MaterialSpec stone = MaterialSpec.Colored(0.8f, 0.75f, 0.7f);
        stone.Metallic = 0.25f;
        inspector.Apply(Snapshots.Of(1, [], Entity, material: Snapshots.Surface(spec: stone)));

        inspector.Material!.Unlit = true;

        SurfaceChange change = Assert.IsType<SurfaceChange>(Assert.Single(changes));

        Assert.True(change.Before.Spec.Matches(stone));
        Assert.Equal(1u, change.After.Spec.Unlit);
        Assert.Equal(0.25f, change.After.Spec.Metallic);
        Assert.Equal("material 0 unlit", change.Name);
    }

    /// <summary>An edit is posted and remembered in one step.</summary>
    /// <remarks>
    /// Which is the failure an undo stack actually has: not a wrong entry, but a write that
    /// happened and was never recorded, so the next undo takes back the wrong thing.
    /// </remarks>
    [Fact]
    public void AnEditIsPostedAndRememberedTogether()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);
        editor.Apply(WithTransform());

        Box(editor.Inspector, "x").Value = 20;

        Assert.Single(engine.Posted);
        Assert.Equal(1, editor.History.Count);
        Assert.Equal("Undo Transform.translation.x", editor.History.UndoName);
    }

    /// <summary>The world changing something does not go in the history.</summary>
    /// <remarks>
    /// <b>The test that decides whether the history is usable at all.</b> A spinning cube rewrites
    /// its transform sixty times a second and the panel re-reads it ten times a second, so a
    /// capture that recorded what it found would bury everything a person did under a thousand
    /// entries a minute - and Ctrl+Z would walk back through a cube's rotation instead. Nothing
    /// here is a decision: a capture pushes values in by a different path from the one a person
    /// types through, and this pins that they stay different.
    /// </remarks>
    [Fact]
    public void TheWorldChangingSomethingIsNotAChange()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);
        editor.Apply(WithTransform(x: 0));

        for (int capture = 2; capture < 40; capture++)
        {
            editor.Apply(WithTransform(sequence: capture, x: capture * 0.5));
        }

        Assert.Equal(0, editor.History.Count);
        Assert.False(editor.History.CanUndo);
        Assert.Equal(19.5, Box(editor.Inspector, "x").Value);
    }

    /// <summary>Undoing posts the write that puts it back.</summary>
    [Fact]
    public void UndoingPostsTheWriteThatPutsItBack()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);
        editor.Apply(WithTransform());

        Box(editor.Inspector, "x").Value = 20;
        engine.Posted.Clear();

        editor.History.Undo.Execute(null);

        Assert.Single(engine.Posted);
        Assert.False(editor.History.CanUndo);
        Assert.True(editor.History.CanRedo);
    }

    /// <summary>Undoing stops the panel holding what it asked for.</summary>
    /// <remarks>
    /// <b>Without this the panel argues with the undo for three seconds.</b> A committed value is
    /// held until the world reports it back, and an undo means the world is about to report
    /// something different on purpose - so the hold would refuse that correction until its
    /// patience ran out, showing a number that was deliberately taken away.
    /// </remarks>
    [Fact]
    public void UndoingStopsThePanelHoldingWhatItAskedFor()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);
        editor.Apply(WithTransform());

        FieldValueViewModel box = Box(editor.Inspector, "x");
        box.Value = 20;
        Assert.True(box.Held);

        editor.History.Undo.Execute(null);
        Assert.False(box.Held);

        // And the panel follows the world again on the very next capture, rather than in three
        // seconds' time.
        editor.Apply(WithTransform(sequence: 2, x: 6.5));
        Assert.Equal(6.5, box.Value);
    }

    /// <summary>Undoing shows the entity it happened to.</summary>
    /// <remarks>
    /// Undoing a change to something that is not on screen is indistinguishable from nothing
    /// happening, which is the whole reason the hierarchy learned to reveal a row.
    /// </remarks>
    [Fact]
    public void UndoingShowsWhatChanged()
    {
        var engine = new RecordingEngine();
        var editor = new EditorViewModel(engine);

        editor.Apply(Snapshots.Of(
            1,
            [Snapshots.Named(1, "Cube Grid"), Snapshots.Child(2, 1, "Cube")],
            selected: 2,
            components:
            [
                Snapshots.Described(7, "Transform", 48, Snapshots.Field("translation.x", 16, 4)),
            ]));

        editor.Inspector.Components[0].Fields[0].Values[0].Value = 9;

        // Somebody looks elsewhere, and closes the subtree the edited entity was in.
        EntityViewModel root = editor.Hierarchy.Entities.Single(row => row.Label == "Cube Grid");
        editor.Hierarchy.Selected = root;
        root.IsExpanded = false;
        Assert.Single(editor.Hierarchy.Entities);

        editor.History.Undo.Execute(null);

        Assert.True(root.IsExpanded);
        Assert.Equal(2ul, editor.Hierarchy.SelectedId);
    }
}
