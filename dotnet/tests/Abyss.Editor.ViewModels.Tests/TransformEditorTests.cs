using System.Numerics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The transform as the inspector shows it: Position, Rotation in degrees, and Scale - and the
/// rotation that somebody typed staying the one they typed.
/// </summary>
public sealed class TransformEditorTests
{
    private const ulong Entity = 1;

    /// <summary>
    /// A transform as the engine describes it: rotation first, because rustc hoisted the quaternion
    /// to the front, then translation and scale.
    /// </summary>
    private static InspectionSnapshot Turned(long sequence, (double X, double Y, double Z, double W) rotation) =>
        Snapshots.Of(
            sequence,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    7,
                    "Transform",
                    40,
                    Snapshots.Field("rotation.x", 0, F32(rotation.X)),
                    Snapshots.Field("rotation.y", 4, F32(rotation.Y)),
                    Snapshots.Field("rotation.z", 8, F32(rotation.Z)),
                    Snapshots.Field("rotation.w", 12, F32(rotation.W)),
                    Snapshots.Field("translation.x", 16, 1),
                    Snapshots.Field("translation.y", 20, 2),
                    Snapshots.Field("translation.z", 24, 3),
                    Snapshots.Field("scale.x", 28, 1),
                    Snapshots.Field("scale.y", 32, 1),
                    Snapshots.Field("scale.z", 36, 1)),
            ]);

    /// <summary>What the engine would report back: the number as an <c>f32</c> holds it.</summary>
    private static double F32(double value) => (float)value;

    private static (double X, double Y, double Z, double W) Yaw(double degrees) =>
        EulerAngles.ToQuaternion([0, degrees, 0]);

    private static AnglesRow Rotation(InspectorViewModel inspector) =>
        Assert.IsType<AnglesRow>(Assert.Single(inspector.Sections).Rows?[1]);

    private static double[] Shown(AnglesRow row) => [row[0], row[1], row[2]];

    /// <summary>
    /// The section is Position, Rotation and Scale, over the fields the code calls translation,
    /// rotation and scale, and the rotation is in degrees.
    /// </summary>
    [Fact]
    public void TheTransformShowsPositionRotationInDegreesAndScale()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Turned(1, (0, Math.Sqrt(0.5), 0, Math.Sqrt(0.5))));

        InspectorSection transform = Assert.Single(inspector.Sections);
        Assert.IsType<TransformEditor>(transform.Editor);
        Assert.Equal(["Position", "Rotation", "Scale"], transform.Rows!.Select(row => row.Label));
        Assert.Equal(["translation", "rotation", "scale"], transform.Rows!.Select(row => row.Code));
        Assert.Equal("translation", Assert.IsType<FieldRow>(transform.Rows![0]).Field.Name);
        Assert.Equal([0d, 90d, 0d], Shown(Rotation(inspector)));
    }

    /// <summary>
    /// The angles turn about Z, then X, then Y, each about the world's axes - which is
    /// <see cref="Quaternion.CreateFromYawPitchRoll"/>, and turns +X to -Z at 90 about Y.
    /// </summary>
    [Fact]
    public void TheAnglesTurnAboutZThenXThenY()
    {
        (double x, double y, double z, double w) = EulerAngles.ToQuaternion([30, 45, 60]);
        Quaternion expected = Quaternion.CreateFromYawPitchRoll(
            float.DegreesToRadians(45), float.DegreesToRadians(30), float.DegreesToRadians(60));

        Assert.Equal(expected.X, x, 6);
        Assert.Equal(expected.Y, y, 6);
        Assert.Equal(expected.Z, z, 6);
        Assert.Equal(expected.W, w, 6);

        (x, y, z, w) = Yaw(90);
        Vector3 turned = Vector3.Transform(Vector3.UnitX, new Quaternion((float)x, (float)y, (float)z, (float)w));
        Assert.Equal(-1f, turned.Z, 5);
    }

    /// <summary>
    /// Angles read back out of their own rotation are the same angles, while about X stays within
    /// a quarter turn; at a quarter turn, about Z goes to nothing and the rotation is still the one.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(10, 20, 30)]
    [InlineData(-45, 170, -120)]
    [InlineData(89, -179, 179)]
    [InlineData(-30, 180, 0)]
    public void AnglesComeBackOutOfTheirOwnRotation(double x, double y, double z)
    {
        (double X, double Y, double Z, double W) rotation = EulerAngles.ToQuaternion([x, y, z]);
        (double rx, double ry, double rz) = EulerAngles.FromQuaternion(rotation.X, rotation.Y, rotation.Z, rotation.W);

        Assert.Equal(x, rx, 3);
        Assert.Equal(y, ry, 3);
        Assert.Equal(z, rz, 3);
    }

    /// <summary>Straight up, the three angles cannot all be recovered, but the rotation is.</summary>
    [Fact]
    public void StraightUpTheRotationIsStillTheOne()
    {
        (double X, double Y, double Z, double W) rotation = EulerAngles.ToQuaternion([90, 30, 20]);
        (double x, double y, double z) = EulerAngles.FromQuaternion(rotation.X, rotation.Y, rotation.Z, rotation.W);

        Assert.Equal(90d, x, 3);
        Assert.Equal(0d, z);
        Assert.True(EulerAngles.Same(rotation, EulerAngles.ToQuaternion([x, y, z])));
    }

    /// <summary>
    /// An angle set writes all four numbers of the quaternion as one change, with the four it
    /// replaced.
    /// </summary>
    [Fact]
    public void AnAngleSetWritesTheWholeQuaternionAsOneChange()
    {
        var inspector = new InspectorViewModel();
        List<Change> changes = Changes.All(inspector);
        inspector.Apply(Turned(1, (0, 0, 0, 1)));

        Rotation(inspector).Set(1, 45);

        FieldsChange change = Assert.IsType<FieldsChange>(Assert.Single(changes));
        (double X, double Y, double Z, double W) wanted = Yaw(45);

        Assert.Equal([0, 4, 8, 12], change.After.Select(edit => edit.Offset));
        Assert.Equal([wanted.X, wanted.Y, wanted.Z, wanted.W], change.After.Select(edit => edit.Value));
        Assert.Equal([0d, 0d, 0d, 1d], change.Before.Select(edit => edit.Value));
        Assert.All(change.After, edit => Assert.Equal(Entity, edit.Entity));
        Assert.Equal([0d, 45d, 0d], Shown(Rotation(inspector)));
    }

    /// <summary>
    /// Type 190 about Y and it stays 190 once the world has it - the quaternion alone reads back as
    /// -170 - until something else turns the entity, which is then shown as it is.
    /// </summary>
    [Fact]
    public void WhatSomebodyTypedStaysWhatTheyTyped()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Turned(1, (0, 0, 0, 1)));
        AnglesRow rotation = Rotation(inspector);

        rotation.Set(1, 190);

        // Before the write lands, and after.
        inspector.Apply(Turned(2, (0, 0, 0, 1)));
        Assert.Equal([0d, 190d, 0d], Shown(rotation));
        inspector.Apply(Turned(3, Yaw(190)));
        Assert.Equal([0d, 190d, 0d], Shown(rotation));

        // A script turns it.
        inspector.Apply(Turned(4, Yaw(10)));
        Assert.Equal([0d, 10d, 0d], Shown(rotation));

        // And a rotation nobody typed reads as its angles would: -170, not 190.
        inspector.Apply(Turned(5, Yaw(190)));
        Assert.Equal([0d, -170d, 0d], Shown(rotation));
    }

    /// <summary>Nothing a capture says moves the angles while somebody is dragging one.</summary>
    [Fact]
    public void NothingMovesTheAnglesWhileSomebodyDrags()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Turned(1, Yaw(30)));
        AnglesRow rotation = Rotation(inspector);

        rotation.Editing = true;
        inspector.Apply(Turned(2, Yaw(60)));
        Assert.Equal([0d, 30d, 0d], Shown(rotation));

        rotation.Editing = false;
        Assert.Equal([0d, 60d, 0d], Shown(rotation));
    }

    /// <summary>A transform without the fields this expects is shown as it comes, not half a section.</summary>
    [Fact]
    public void ATransformWithoutTheExpectedFieldsShowsItsFields()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components: [Snapshots.Described(7, "Transform", 12, Snapshots.Field("translation.x", 0, 1))]));

        InspectorSection transform = Assert.Single(inspector.Sections);
        Assert.Null(transform.Rows);
        Assert.Equal("Transform", transform.Title);
    }
}
