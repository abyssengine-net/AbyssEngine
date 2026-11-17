using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A UI element's transform as the inspector shows it: Translation, Rotation as one angle in degrees
/// and Scale — the angle written as the cosine and sine Bevy keeps, both at once.
/// </summary>
public sealed class UiTransformEditorTests
{
    private const ulong A = 1;
    private const ulong B = 2;

    /// <summary>A UI transform as the engine describes it, turned as <paramref name="cos"/> and <paramref name="sin"/> say.</summary>
    private static ComponentSnapshot Turned(double cos, double sin) =>
        new(
            new ComponentId(4),
            "UiTransform",
            16,
            true,
            true,
            [
                new FieldSnapshot("scale.x", 0, FieldKind.F32, [FieldValue.Of(1.0)]),
                new FieldSnapshot("scale.y", 4, FieldKind.F32, [FieldValue.Of(1.0)]),
                new FieldSnapshot("rotation.cos", 8, FieldKind.F32, [FieldValue.Of((float)cos)]),
                new FieldSnapshot("rotation.sin", 12, FieldKind.F32, [FieldValue.Of((float)sin)]),
            ],
            Choices:
            [
                new ChoiceSnapshot(new ComponentChoice("translation.x", []), """{"Px":0.0}"""),
                new ChoiceSnapshot(new ComponentChoice("translation.y", []), """{"Px":5.0}"""),
            ]);

    /// <summary>Turned by <paramref name="degrees"/>, as the engine would report it back.</summary>
    private static ComponentSnapshot Degrees(double degrees) =>
        Turned(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));

    private static InspectionSnapshot Capture(long sequence, ComponentSnapshot transform) =>
        Snapshots.Of(sequence, [Snapshots.Entity(1)], selected: A, components: [transform]);

    private static InspectorViewModel Showing(ComponentSnapshot transform)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Capture(1, transform));
        return inspector;
    }

    private static TurnRow Rotation(InspectorViewModel inspector) =>
        Assert.IsType<TurnRow>(Assert.Single(inspector.Sections).Rows?[1]);

    /// <summary>
    /// The section is Translation, Rotation and Scale: the translation and the scale as the generic
    /// editor shows them, each alone, and the rotation one angle — what a cosine and a sine set apart
    /// make, 8.5 degrees for a sine of 0.15 beside a cosine of 1.
    /// </summary>
    [Fact]
    public void TheUiTransformShowsItsRotationAsOneAngle()
    {
        InspectorViewModel inspector = Showing(Turned(1, 0.15));

        InspectorSection section = Assert.Single(inspector.Sections);
        Assert.IsType<UiTransformEditor>(section.Editor);
        Assert.Equal("UI Transform", section.Header);
        Assert.Equal(["UiTransform", "rotation", "UiTransform"], section.Rows!.Select(row => row.Code));
        FieldsRow translation = Assert.IsType<FieldsRow>(section.Rows![0]);
        FieldsRow scale = Assert.IsType<FieldsRow>(section.Rows![2]);
        Assert.Equal([true, true, false, false], new[] { "translation.x", "translation.y", "scale", "rotation" }.Select(translation.Shows));
        Assert.Equal([false, true, false], new[] { "translation.x", "scale", "rotation" }.Select(scale.Shows));

        TurnRow rotation = Rotation(inspector);
        Assert.Equal("Rotation", rotation.Label);
        Assert.Equal(8.5308, rotation.Degrees, 3);
    }

    /// <summary>An angle set writes the cosine and the sine as one change, with the two it replaced.</summary>
    [Fact]
    public void AnAngleSetWritesTheCosineAndTheSineAsOneChange()
    {
        InspectorViewModel inspector = Showing(Turned(1, 0.15));
        List<Change> changes = Changes.All(inspector);

        Rotation(inspector).Set(30);

        FieldsChange change = Assert.IsType<FieldsChange>(Assert.Single(changes));
        Assert.Equal([8, 12], change.After.Select(edit => edit.Offset));
        Assert.Equal([Math.Cos(Math.PI / 6), 0.5], change.After.Select(edit => edit.Value.Number), new Near(1e-9));
        Assert.Equal([1, (double)0.15f], change.Before.Select(edit => edit.Value.Number));
        Assert.All(change.After, edit => Assert.Equal(A, edit.Entity));
        Assert.Equal(30, Rotation(inspector).Degrees);

        // Set to what the world has, as it shows it, nothing is asked.
        inspector.Apply(Capture(2, Degrees(30)));
        Rotation(inspector).Set(30);
        Assert.Single(changes);
    }

    /// <summary>
    /// Type 190 and it stays 190 once the world has it — its cosine and sine read back as −170 —
    /// until something else turns it; and nothing a capture says moves it while it is dragged.
    /// </summary>
    [Fact]
    public void WhatSomebodyTypedStaysWhatTheyTyped()
    {
        InspectorViewModel inspector = Showing(Degrees(0));
        TurnRow rotation = Rotation(inspector);

        rotation.Set(190);
        inspector.Apply(Capture(2, Degrees(0)));
        Assert.Equal(190, rotation.Degrees);
        inspector.Apply(Capture(3, Degrees(190)));
        Assert.Equal(190, rotation.Degrees);

        inspector.Apply(Capture(4, Degrees(10)));
        Assert.Equal(10, rotation.Degrees, 3);
        inspector.Apply(Capture(5, Degrees(190)));
        Assert.Equal(-170, rotation.Degrees, 3);

        rotation.Editing = true;
        inspector.Apply(Capture(6, Degrees(60)));
        Assert.Equal(-170, rotation.Degrees, 3);
        rotation.Editing = false;
        Assert.Equal(60, rotation.Degrees, 3);
    }

    /// <summary>
    /// With several picked, the angle is a dash where they differ, and one set turns each of them, as
    /// one change.
    /// </summary>
    [Fact]
    public void AnAngleSetTurnsEachPicked()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B]);
        inspector.Apply(Capture(1, Degrees(30)) with { Also = [new InspectionSnapshot(1, B, 3, 0, [], [Degrees(90)])] });
        TurnRow rotation = Rotation(inspector);
        Assert.True(rotation.Mixed);
        Assert.Null(rotation.Copied);

        List<Change> changes = Changes.All(inspector);
        rotation.Set(45);

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        FieldsChange[] turned = [.. many.Changes.Cast<FieldsChange>()];
        Assert.Equal([A, B], turned.Select(each => each.Entity));
        Assert.All(turned, each => Assert.Equal([Math.Sqrt(0.5), Math.Sqrt(0.5)], each.After.Select(edit => edit.Value.Number), new Near(1e-9)));
    }

    /// <summary>The angle is copied and pasted as a number of degrees; what is no number is refused.</summary>
    [Fact]
    public void TheAngleIsCopiedAndPastedInDegrees()
    {
        InspectorViewModel inspector = Showing(Degrees(30));
        TurnRow rotation = Rotation(inspector);
        Assert.Equal("30", rotation.Copied);

        List<Change> changes = Changes.All(inspector);
        Assert.NotNull(rotation.WhyNotPasted("Vector3(1,2,3)"));
        Assert.False(rotation.Paste("Vector3(1,2,3)"));
        Assert.True(rotation.Paste("-45"));
        FieldsChange change = Assert.IsType<FieldsChange>(Assert.Single(changes));
        Assert.Equal([Math.Sqrt(0.5), -Math.Sqrt(0.5)], change.After.Select(edit => edit.Value.Number), new Near(1e-9));
    }

    /// <summary>A UI transform without a cosine and a sine is shown as it comes, not half a section.</summary>
    [Fact]
    public void AUiTransformWithoutItsRotationShowsItsFields()
    {
        InspectorViewModel inspector = Showing(new ComponentSnapshot(
            new ComponentId(4),
            "UiTransform",
            8,
            true,
            true,
            [
                new FieldSnapshot("scale.x", 0, FieldKind.F32, [FieldValue.Of(1.0)]),
                new FieldSnapshot("scale.y", 4, FieldKind.F32, [FieldValue.Of(1.0)]),
            ]));

        Assert.Null(Assert.Single(inspector.Sections).Rows);
    }

    /// <summary>Two numbers are the same to within a tolerance.</summary>
    private sealed class Near(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance;

        public int GetHashCode(double obj) => 0;
    }
}
