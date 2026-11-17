using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The inspector: what an entity carries, and how a person changes it.
/// </summary>
/// <remarks>
/// <b>No component is named in this file by the code under test.</b> The names here are in the
/// captures the tests write, standing in for what the engine would have said. That is the whole
/// claim of the field tables, tested from the panel's side: a component invented in a test, which
/// no part of the editor has heard of, is laid out and edited exactly like a transform.
/// </remarks>
public sealed class InspectorViewModelTests
{
    private const ulong Entity = 0x1_0000_0001;

    private static InspectionSnapshot WithTransform(long sequence = 1) => Snapshots.Of(
        sequence,
        [Snapshots.Entity(1)],
        selected: Entity,
        components:
        [
            Snapshots.Described(
                7,
                "Transform",
                48,
                Snapshots.Field("translation.x", 16, 1),
                Snapshots.Field("translation.y", 20, 2),
                Snapshots.Field("translation.z", 24, 3),
                Snapshots.Field("rotation.w", 12, 1)),
            Snapshots.Undescribed(9, "Mesh3d", 8),
        ]);

    private static FieldValueViewModel Value(InspectorViewModel inspector, string row, string label)
    {
        foreach (ComponentViewModel component in inspector.Components)
        {
            foreach (FieldViewModel field in component.Fields)
            {
                if (field.Name != row)
                {
                    continue;
                }

                foreach (FieldValueViewModel value in field.Values)
                {
                    if (value.Label == label)
                    {
                        return value;
                    }
                }
            }
        }

        throw new Xunit.Sdk.XunitException($"no value called {row}.{label}");
    }

    /// <summary>
    /// A flattened vector is shown as one row of numbers rather than three rows of one.
    /// </summary>
    /// <remarks>
    /// Reflection hands back <c>translation.x</c>, <c>translation.y</c> and <c>translation.z</c> as
    /// separate fields, because that is what flattening a vector produces. Shown as they arrive,
    /// a transform is ten stacked boxes with long names; grouped, it is the three-across layout
    /// anybody who has used an editor expects.
    /// </remarks>
    [Fact]
    public void AFlattenedVectorBecomesOneRow()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());

        ComponentViewModel transform = inspector.Components[0];
        FieldViewModel translation = transform.Fields[0];

        Assert.Equal("translation", translation.Name);
        Assert.Equal(3, translation.Count);
        Assert.True(translation.IsVector);
        Assert.Equal(["x", "y", "z"], translation.Values.Select(value => value.Label));
        Assert.Equal([1d, 2d, 3d], translation.Values.Select(value => value.Value));
    }

    /// <summary>Every value keeps the offset the engine gave it, whatever row it is drawn on.</summary>
    /// <remarks>
    /// The grouping is presentation. The offsets are not: <c>Transform</c> stores its rotation at
    /// zero and its translation at sixteen, because a quaternion is a SIMD register and rustc
    /// hoisted it. A panel that derived an offset from a row's position would write a position
    /// into a rotation.
    /// </remarks>
    [Fact]
    public void GroupingDoesNotDisturbOffsets()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());

        Assert.Equal(16, Value(inspector, "translation", "x").Offset);
        Assert.Equal(20, Value(inspector, "translation", "y").Offset);
        Assert.Equal(24, Value(inspector, "translation", "z").Offset);
        Assert.Equal(12, Value(inspector, "rotation", "w").Offset);
    }

    /// <summary>An array field is one row, numbered from its own offset.</summary>
    [Fact]
    public void AnArrayFieldIsOneRowOfElements()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    3,
                    "Weights",
                    32,
                    Snapshots.Array("weights", 8, FieldKind.F64, 0.5, 0.25, 0.125)),
            ]));

        FieldViewModel row = inspector.Components[0].Fields[0];

        Assert.Equal("weights", row.Name);
        Assert.Equal([8, 16, 24], row.Values.Select(value => value.Offset));
        Assert.Equal([0.5, 0.25, 0.125], row.Values.Select(value => value.Value));
    }

    /// <summary>
    /// A component the engine cannot describe is listed anyway, with the reason.
    /// </summary>
    /// <remarks>
    /// Most of what an entity carries is Bevy's own and is not numbers at byte offsets:
    /// <c>Mesh3d</c> holds an asset handle, <c>ChildOf</c> holds a niche-packed entity. Hiding
    /// those would mean the panel was hiding what is actually on the entity, which is the one
    /// thing an inspector is for.
    /// </remarks>
    [Fact]
    public void AnUndescribedComponentIsListedWithItsSize()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());

        ComponentViewModel mesh = inspector.Components[1];

        Assert.Equal("Mesh3d", mesh.Name);
        Assert.False(mesh.HasFields);
        Assert.Equal("8 bytes, which the engine cannot describe", mesh.Note);
    }

    /// <summary>A component that could not be read this frame says that instead.</summary>
    [Fact]
    public void AnUnreadableComponentSaysSo()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components: [Snapshots.Unreadable(5, "Something", 24)]));

        Assert.Equal("could not be read this frame", inspector.Components[0].Note);
    }

    /// <summary>Rows and their values survive a refresh, so a panel can be typed into.</summary>
    [Fact]
    public void RowsSurviveARefresh()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());

        ComponentViewModel component = inspector.Components[0];
        FieldValueViewModel value = Value(inspector, "translation", "x");

        inspector.Apply(WithTransform(sequence: 2));

        Assert.Same(component, inspector.Components[0]);
        Assert.Same(value, Value(inspector, "translation", "x"));
    }

    /// <summary>Whether a component is expanded is remembered across refreshes.</summary>
    [Fact]
    public void ExpansionSurvivesARefresh()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());
        inspector.Components[0].Expanded = false;

        inspector.Apply(WithTransform(sequence: 2));

        Assert.False(inspector.Components[0].Expanded);
    }

    /// <summary>A new value read from the world reaches the panel.</summary>
    [Fact]
    public void ARefreshBringsNewValues()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());

        inspector.Apply(Snapshots.Of(
            2,
            [Snapshots.Entity(1)],
            selected: Entity,
            components: [Snapshots.Described(7, "Transform", 48, Snapshots.Field("translation.x", 16, 9))]));

        Assert.Equal(9, Value(inspector, "translation", "x").Value);
    }

    /// <summary>Selecting a different entity starts again, rather than reusing rows.</summary>
    /// <remarks>
    /// A different entity carries different components. Keeping a row to reuse it would mean
    /// showing one entity's values under another entity's name, which is worse than a flicker.
    /// </remarks>
    [Fact]
    public void SwitchingEntityReplacesEverything()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());
        ComponentViewModel before = inspector.Components[0];

        inspector.Apply(Snapshots.Of(
            2,
            [Snapshots.Entity(2)],
            selected: 0x2_0000_0002,
            components: [Snapshots.Described(7, "Transform", 48, Snapshots.Field("translation.x", 16, 0))]));

        Assert.NotSame(before, inspector.Components[0]);
        Assert.Single(inspector.Components);
    }

    /// <summary>A component removed from a live entity loses its rows.</summary>
    [Fact]
    public void ARemovedComponentLosesItsRows()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());
        Assert.Equal(2, inspector.Components.Count);

        inspector.Apply(Snapshots.Of(
            2,
            [Snapshots.Entity(1)],
            selected: Entity,
            components: [Snapshots.Described(7, "Transform", 48, Snapshots.Field("translation.x", 16, 1))]));

        Assert.Single(inspector.Components);
        Assert.Equal("Transform", inspector.Components[0].Name);
    }

    /// <summary>Nothing selected is a state the panel can describe.</summary>
    [Fact]
    public void NothingSelectedIsSaidPlainly()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)]));

        Assert.False(inspector.HasSelection);
        Assert.Equal("nothing selected", inspector.Header);
        Assert.Empty(inspector.Components);
    }

    /// <summary>The header counts what is there.</summary>
    [Fact]
    public void TheHeaderCountsComponents()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());

        Assert.True(inspector.HasSelection);
        Assert.Equal("2 components", inspector.Header);
        Assert.Equal(4, inspector.ValueCount);
    }

    /// <summary>An edit carries the entity, the component, the offset and the kind.</summary>
    /// <remarks>
    /// The offset is the interesting half. <c>translation.z</c> is written at 24 because that is
    /// where the engine said it lives, and the engine's write gate accepts the edit only because
    /// those four bytes lie entirely inside a described field.
    /// </remarks>
    [Fact]
    public void EditingAValueRaisesAnEditAtItsOffset()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());

        List<FieldEdit> edits = Changes.Fields(inspector);

        Value(inspector, "translation", "z").Value = 12.5;

        FieldEdit edit = Assert.Single(edits);
        Assert.Equal(Entity, edit.Entity);
        Assert.Equal(new ComponentId(7), edit.Component);
        Assert.Equal(24, edit.Offset);
        Assert.Equal(FieldKind.F32, edit.Kind);
        Assert.Equal(12.5, edit.Value);
    }

    /// <summary>A value Bevy works out is shown, says why it cannot be edited, and takes no edit.</summary>
    /// <remarks>
    /// The next frame would put it back, which looks like the editor failing rather than the truth
    /// about a value that is not the person's. The panel draws it grayed; the model refuses on its
    /// own account, so no panel built on it can post the write.
    /// </remarks>
    [Fact]
    public void AComputedComponentTakesNoEdits()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    8,
                    "GlobalTransform",
                    64,
                    Snapshots.Field("0.translation.x", 48, 1)) with { Computed = true },
            ]));

        List<FieldEdit> edits = Changes.Fields(inspector);
        ComponentViewModel component = Assert.Single(inspector.Components);

        Value(inspector, "0.translation", "x").Value = 9;

        Assert.True(component.Computed);
        Assert.Contains("worked out rather than set", component.Note, StringComparison.Ordinal);
        Assert.Empty(edits);
    }

    /// <summary>
    /// What Bevy works out inside a component somebody sets is shown and takes no edit, while what
    /// is somebody's beside it takes one.
    /// </summary>
    /// <remarks>
    /// A camera's <c>is_active</c> is somebody's; its projection matrix, in <c>computed</c> beside
    /// it, is Bevy's, and an edit to it would snap back on the next frame.
    /// </remarks>
    [Fact]
    public void AComputedFieldTakesNoEditsAndTheOnesBesideItDo()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    8,
                    "Camera",
                    96,
                    Snapshots.Field("computed.clip_from_view.x_axis.x", 0, 1),
                    Snapshots.Field("order", 64, 0, FieldKind.I64)) with { ComputedFields = ["computed"] },
            ]));

        List<FieldEdit> edits = Changes.Fields(inspector);
        ComponentViewModel component = Assert.Single(inspector.Components);

        Assert.False(component.Computed, "the component is somebody's");
        Assert.True(component.Fields.Single(field => field.Name == "computed.clip_from_view.x_axis").Computed);
        Assert.False(component.Fields.Single(field => field.Name == "order").Computed);

        Value(inspector, "computed.clip_from_view.x_axis", "x").Value = 9;
        Assert.Empty(edits);

        Value(inspector, "order", "order").Value = 3;
        Assert.Equal(3, Assert.Single(edits).Value);
    }

    /// <summary>
    /// A whole-number field holds only what it can store, however it is set: a fraction is rounded
    /// to the nearest whole number, half away from zero, and one within the same whole number is
    /// no edit at all; a byte stops at its ends. A float keeps its fraction.
    /// </summary>
    [Fact]
    public void AWholeNumberFieldHoldsWholeNumbers()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    9,
                    "Lives",
                    13,
                    Snapshots.Field("count", 0, 5, FieldKind.I32),
                    Snapshots.Field("mask", 4, 250, FieldKind.U8),
                    Snapshots.Field("pace", 8, 5, FieldKind.F32)),
            ]));

        List<FieldEdit> edits = Changes.Fields(inspector);
        FieldValueViewModel count = Value(inspector, "count", "count");
        FieldValueViewModel mask = Value(inspector, "mask", "mask");
        FieldValueViewModel pace = Value(inspector, "pace", "pace");

        Assert.True(count.IsWhole);
        Assert.True(mask.IsWhole);
        Assert.False(pace.IsWhole);

        count.Value = 5.3;
        Assert.Equal(5, count.Value);
        Assert.Empty(edits);

        count.Value = 5.5;
        count.Value = -2.5;
        count.Text = "7.6";
        mask.Value = 300;
        mask.Value = -4;
        pace.Value = 5.3;

        Assert.Equal([6, -3, 8, 255, 0, 5.3], edits.Select(edit => edit.Value));
        Assert.Equal((8, 0, 5.3), (count.Value, mask.Value, pace.Value));
    }

    /// <summary>
    /// A 64-bit field is shown, typed, copied, pasted and written as every one of its digits, past
    /// 2^53 where a double skips whole numbers, and a <c>u64</c> past the largest signed one.
    /// </summary>
    [Fact]
    public void A64BitFieldIsEditedAsEveryDigit()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    9,
                    "Tally",
                    16,
                    new FieldSnapshot("Balance", 0, FieldKind.I64, [FieldValue.Whole(9007199254740993L)]),
                    new FieldSnapshot("Serial", 8, FieldKind.U64, [FieldValue.Whole(ulong.MaxValue)])),
            ]));

        List<FieldEdit> edits = Changes.Fields(inspector);
        FieldValueViewModel balance = Value(inspector, "Balance", "Balance");
        FieldValueViewModel serial = Value(inspector, "Serial", "Serial");

        Assert.Equal("9007199254740993", balance.Text);
        Assert.Equal("18446744073709551615", serial.Text);
        Assert.Equal("9007199254740993", balance.Copied);

        balance.Text = "9007199254740995";
        serial.Exact = FieldValue.Whole(ulong.MaxValue - 1);
        Assert.True(serial.Paste("18446744073709551613"));

        Assert.Equal(9007199254740995L, edits[0].Value.ToInt64());
        Assert.Equal([ulong.MaxValue - 1, ulong.MaxValue - 2], edits.Skip(1).Select(edit => edit.Value.ToUInt64()));
        Assert.All(edits, edit => Assert.True(edit.Value.IsWhole));
        Assert.Equal("18446744073709551613", serial.Text);
    }

    /// <summary>Setting a value to what it already is is not an edit.</summary>
    /// <remarks>
    /// A control that writes its bound value back on focus, or on every keystroke that does not
    /// change anything, would otherwise post a write per frame into a running world.
    /// </remarks>
    [Fact]
    public void SettingAValueToWhatItAlreadyIsDoesNothing()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(WithTransform());

        int edits = 0;
        inspector.Changed += _ => edits++;

        FieldValueViewModel value = Value(inspector, "translation", "x");
        value.Value = value.Value;

        Assert.Equal(0, edits);
    }
}
