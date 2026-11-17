using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What happens when a person is editing a number that the world is also writing.
/// </summary>
/// <remarks>
/// <para>
/// This is the part of an inspector that decides whether it can be used at all, and it is
/// invisible in every screenshot. A cube is spinning: its rotation is rewritten sixty times a
/// second and re-read ten times a second. Bound naively, the box cannot be typed into — each
/// keystroke is overwritten before the next arrives — and the bug reads as "the editor is broken"
/// rather than as anything a stack trace would point at.
/// </para>
/// <para>
/// The rule under test: an edited value is held until the world reports it back, and released
/// when it does or when patience runs out. Both halves matter. Without the first the panel cannot
/// be typed into; without the second a refused write leaves the panel showing a number that is not
/// in the world.
/// </para>
/// </remarks>
public sealed class HeldValueTests
{
    private const ulong Entity = 0x1_0000_0001;

    private static InspectorViewModel WithOneValue(FieldKind kind = FieldKind.F32, double value = 0) =>
        Applied(new InspectorViewModel(), 1, kind, value);

    private static InspectorViewModel Applied(InspectorViewModel inspector, long sequence, FieldKind kind, double value)
    {
        inspector.Apply(Snapshots.Of(
            sequence,
            [Snapshots.Entity(1)],
            selected: Entity,
            components: [Snapshots.Described(7, "Thing", 8, Snapshots.Field("amount", 0, value, kind))]));

        return inspector;
    }

    private static FieldValueViewModel Only(InspectorViewModel inspector) =>
        inspector.Components[0].Fields[0].Values[0];

    /// <summary>A value a person has edited is not pulled back by a stale capture.</summary>
    [Fact]
    public void AnEditedValueIsNotOverwrittenByTheWorld()
    {
        InspectorViewModel inspector = WithOneValue(value: 1);
        FieldValueViewModel value = Only(inspector);

        value.Value = 42;

        // The capture was taken before the write reached the world.
        Applied(inspector, 2, FieldKind.F32, 1);

        Assert.Equal(42, value.Value);
        Assert.True(value.Held);
    }

    /// <summary>Once the world reports the edited value, the field follows the world again.</summary>
    [Fact]
    public void TheHoldEndsWhenTheWriteLands()
    {
        InspectorViewModel inspector = WithOneValue(value: 1);
        FieldValueViewModel value = Only(inspector);

        value.Value = 42;
        Applied(inspector, 2, FieldKind.F32, 42);

        Assert.False(value.Held);

        // A system now owns the value, and the panel shows what the world says.
        Applied(inspector, 3, FieldKind.F32, 43);
        Assert.Equal(43, value.Value);
    }

    /// <summary>
    /// A write the engine refused does not leave the panel lying about the world.
    /// </summary>
    /// <remarks>
    /// The engine accepts a write only into a component it can vouch for, so an edit can simply be
    /// dropped. Holding forever would mean a panel that shows a number nothing in the world has.
    /// </remarks>
    [Fact]
    public void AnUnacknowledgedEditGivesUp()
    {
        InspectorViewModel inspector = WithOneValue(value: 1);
        FieldValueViewModel value = Only(inspector);

        value.Value = 42;

        for (int capture = 0; capture < FieldValueViewModel.Patience; capture++)
        {
            Applied(inspector, capture + 2, FieldKind.F32, 1);
        }

        Assert.False(value.Held);
        Assert.Equal(1, value.Value);
    }

    /// <summary>
    /// A float's own rounding is not mistaken for the write having failed.
    /// </summary>
    /// <remarks>
    /// 0.1 does not survive a round trip through an <c>f32</c>: it comes back as
    /// 0.100000001490116119384765625. Comparing what was typed against what the world reports
    /// would find them different, hold the value for three seconds and then snap it back — on
    /// every float field, which is nearly all of them.
    /// </remarks>
    [Fact]
    public void AFloatIsNotHeldByItsOwnRounding()
    {
        InspectorViewModel inspector = WithOneValue(value: 0);
        FieldValueViewModel value = Only(inspector);

        value.Value = 0.1;
        double stored = (float)0.1;

        Assert.NotEqual(0.1, stored);

        Applied(inspector, 2, FieldKind.F32, stored);

        Assert.False(value.Held);
        Assert.Equal(stored, value.Value);
    }

    /// <summary>
    /// An integer field holds the whole number it can store, rather than a fraction the world would
    /// cut off, and is released when the world reports it.
    /// </summary>
    [Fact]
    public void AnIntegerIsHeldAsTheWholeNumberItStores()
    {
        InspectorViewModel inspector = WithOneValue(FieldKind.I32, 0);
        FieldValueViewModel value = Only(inspector);

        value.Value = 3.7;
        Assert.Equal(4, value.Value);

        Applied(inspector, 2, FieldKind.I32, 4);

        Assert.False(value.Held);
        Assert.Equal(4, value.Value);
    }

    /// <summary>A boolean field is a toggle, and edits through it hold like anything else.</summary>
    [Fact]
    public void ABooleanFieldIsAToggle()
    {
        InspectorViewModel inspector = WithOneValue(FieldKind.Bool, 0);
        FieldValueViewModel value = Only(inspector);

        Assert.True(inspector.Components[0].Fields[0].IsFlag);
        Assert.False(value.Flag);

        List<FieldEdit> edits = Changes.Fields(inspector);
        value.Flag = true;

        Assert.Equal(1, Assert.Single(edits).Value);
        Assert.True(value.Flag);
        Assert.True(value.Held);
    }

    /// <summary>A value nobody has touched follows the world with no delay at all.</summary>
    [Fact]
    public void AnUntouchedValueFollowsTheWorld()
    {
        InspectorViewModel inspector = WithOneValue(value: 1);
        FieldValueViewModel value = Only(inspector);

        Applied(inspector, 2, FieldKind.F32, 5);
        Assert.Equal(5, value.Value);

        Applied(inspector, 3, FieldKind.F32, 6);
        Assert.Equal(6, value.Value);
        Assert.False(value.Held);
    }

    /// <summary>A box somebody is typing in is not rewritten by the world.</summary>
    /// <remarks>
    /// <b>The bug this exists for reads as "the inspector is read-only".</b> A value commits when
    /// the box loses focus, so while a person is still typing nothing has been written — there is
    /// no committed value to hold, and a capture ten times a second puts the world's number back
    /// under the caret. Every keystroke disappears and nothing in a stack trace says why.
    /// </remarks>
    [Fact]
    public void AFocusedValueIsNotRewrittenByTheWorld()
    {
        InspectorViewModel inspector = WithOneValue(value: 1);
        FieldValueViewModel value = Only(inspector);

        value.Editing = true;

        Applied(inspector, 2, FieldKind.F32, 7);
        Applied(inspector, 3, FieldKind.F32, 9);

        Assert.Equal(1, value.Value);
        Assert.False(value.Held, "nothing was committed, so nothing is waiting to be seen");
    }

    /// <summary>Leaving the box puts the world back at once, not at the next capture.</summary>
    /// <remarks>
    /// A tenth of a second of a panel showing a number that is not in the world is a tenth of a
    /// second a person is looking straight at it.
    /// </remarks>
    [Fact]
    public void LeavingAValueAloneLetsTheWorldBackIn()
    {
        InspectorViewModel inspector = WithOneValue(value: 1);
        FieldValueViewModel value = Only(inspector);

        value.Editing = true;
        Applied(inspector, 2, FieldKind.F32, 7);
        Assert.Equal(1, value.Value);

        value.Editing = false;

        Assert.Equal(7, value.Value);
    }

    /// <summary>A value typed and committed is still held after the box is left.</summary>
    /// <remarks>
    /// The two holds are separate on purpose: focus covers the typing and the committed hold
    /// covers the round trip, so somebody who types a number and tabs away can watch it take
    /// effect rather than seeing it flick back to the old value for a frame.
    /// </remarks>
    [Fact]
    public void ACommittedEditOutlivesTheFocus()
    {
        InspectorViewModel inspector = WithOneValue(value: 1);
        FieldValueViewModel value = Only(inspector);

        value.Editing = true;
        Applied(inspector, 2, FieldKind.F32, 1);

        // What a commit on losing focus does, in the order the toolkit does it.
        value.Value = 42;
        value.Editing = false;

        Assert.Equal(42, value.Value);
        Assert.True(value.Held);

        // And it is released when the world catches up, exactly as before.
        Applied(inspector, 3, FieldKind.F32, 42);

        Assert.Equal(42, value.Value);
        Assert.False(value.Held);
    }

    /// <summary>Focusing a box and leaving it alone changes nothing.</summary>
    [Fact]
    public void FocusAloneWritesNothing()
    {
        InspectorViewModel inspector = WithOneValue(value: 3);
        List<FieldEdit> edits = Changes.Fields(inspector);

        FieldValueViewModel value = Only(inspector);
        value.Editing = true;
        value.Editing = false;

        Assert.Empty(edits);
        Assert.Equal(3, value.Value);
    }
}
