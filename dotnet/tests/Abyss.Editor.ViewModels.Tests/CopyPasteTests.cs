using System.Globalization;
using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A value copied as text on the clipboard, and pasted back: a row whole from its name, a number
/// from its box, and on every entity picked as one change.
/// </summary>
public sealed class CopyPasteTests
{
    private const ulong A = 1;
    private const ulong B = 2;

    private static readonly ComponentChoice Shown = new(
        string.Empty,
        [new ChoiceVariant("Inherited", "\"Inherited\""), new ChoiceVariant("Hidden", "\"Hidden\""), new ChoiceVariant("WindowSize", null)]);

    private static readonly ComponentChoice Color = new(
        "color",
        [new ChoiceVariant("Srgba", "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":0.0}}")]);

    private static readonly ComponentChoice Projections = new(
        string.Empty,
        [
            new ChoiceVariant("Perspective", """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.0,"near":0.1,"far":1000.0}}"""),
            new ChoiceVariant(
                "Orthographic",
                """{"Orthographic":{"near":0.0,"far":1000.0,"viewport_origin":[0.5,0.5],"scaling_mode":"WindowSize","scale":1.0,"area":{"min":[-1.0,-1.0],"max":[1.0,1.0]}}}"""),
        ]);

    private static ComponentSnapshot Transform(double x, (double X, double Y, double Z, double W)? rotation = null)
    {
        (double X, double Y, double Z, double W) turned = rotation ?? (0, 0, 0, 1);
        return Snapshots.Described(
            10,
            "Transform",
            40,
            Snapshots.Field("rotation.x", 0, (float)turned.X),
            Snapshots.Field("rotation.y", 4, (float)turned.Y),
            Snapshots.Field("rotation.z", 8, (float)turned.Z),
            Snapshots.Field("rotation.w", 12, (float)turned.W),
            Snapshots.Field("translation.x", 16, x),
            Snapshots.Field("translation.y", 20, 2.5),
            Snapshots.Field("translation.z", 24, -3),
            Snapshots.Field("scale.x", 28, 1),
            Snapshots.Field("scale.y", 32, 1),
            Snapshots.Field("scale.z", 36, 1));
    }

    private static ComponentSnapshot Thing(double amount, FieldKind kind = FieldKind.F32) =>
        Snapshots.Described(7, "Thing", 16, Snapshots.Field("amount", 0, amount, kind), Snapshots.Field("span.start", 8, 1), Snapshots.Field("span.end", 12, 2));

    private static ComponentSnapshot Worked() =>
        Snapshots.Described(8, "Worked", 4, Snapshots.Field("x", 0, 1)) with { Computed = true };

    private static ComponentSnapshot Visibility(string value) =>
        Snapshots.Undescribed(6, "Visibility", 1) with { Choices = [new ChoiceSnapshot(Shown, value)] };

    private static ComponentSnapshot Light(double red) =>
        Snapshots.Described(11, "PointLight", 64, Snapshots.Field("intensity", 0, 1000)) with
        {
            Choices = [new ChoiceSnapshot(Color, "{\"Srgba\":{\"red\":" + red.ToString("0.0###", CultureInfo.InvariantCulture) + ",\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}")],
        };

    private static ComponentSnapshot[] Camera() =>
    [
        Snapshots.Described(3, "Camera", 16, Snapshots.Field("order", 0, 0, FieldKind.I64)) with { Required = true, RequiredBy = ["Camera3d"] },
        Snapshots.Described(4, "Camera3d", 0),
        Snapshots.Undescribed(5, "Projection", 48) with
        {
            Choices = [new ChoiceSnapshot(Projections, Projections.Variants[0].Value)],
            ComputedFields = ["Perspective.aspect_ratio", "Orthographic.area"],
            Required = true,
            RequiredBy = ["Camera3d"],
        },
    ];

    /// <summary>An inspector showing <see cref="A"/>, and with <paramref name="other"/> given, <see cref="B"/> picked with it.</summary>
    private static InspectorViewModel Picking(ComponentSnapshot[] components, ComponentSnapshot[]? other = null)
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, other is null ? [] : [B]);
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2)], selected: A, components: components) with
        {
            Also = other is null ? null : [new InspectionSnapshot(1, B, 2, 0, [], other)],
        });

        return inspector;
    }

    private static FieldViewModel Row(InspectorViewModel inspector, string component, string field) =>
        inspector.Components.Single(each => each.Name == component).Fields.Single(row => row.Name == field);

    private static ChoiceViewModel Choice(InspectorViewModel inspector, string component) =>
        Assert.Single(inspector.Components.Single(each => each.Name == component).Choices);

    /// <summary>What is written for each kind of value, a number as short as reads back the same.</summary>
    [Fact]
    public void EachKindOfValueIsWrittenInItsOwnForm()
    {
        Assert.Equal("0.1", CopiedText.Number((float)0.1, FieldKind.F32));
        Assert.Equal("0", CopiedText.Number(-0.0, FieldKind.F32));
        Assert.Equal("0.1", CopiedText.Number(0.1, FieldKind.F64));
        Assert.Equal("-3", CopiedText.Number(-3, FieldKind.I32));
        Assert.Equal("0", CopiedText.Number(-0.2, FieldKind.I64));
        Assert.Equal("18446744073709551615", CopiedText.Number(ulong.MaxValue, FieldKind.U64));
        Assert.Equal("True", CopiedText.Number(1, FieldKind.Bool));
        Assert.Equal("False", CopiedText.Number(0, FieldKind.Bool));

        Assert.Equal("Vector3(1,2.5,-3)", CopiedText.Vector(["1", "2.5", "-3"]));
        Assert.Equal("Vector2(1,2)", CopiedText.Vector(["1", "2"]));
        Assert.Null(CopiedText.Vector(["1"]));
        Assert.Null(CopiedText.Vector(["1", "2", "3", "4", "5"]));
        Assert.Equal("Quaternion(0,0.70710677,0,0.70710677)", CopiedText.Quaternion(0, Math.Sqrt(0.5), 0, Math.Sqrt(0.5)));
        Assert.Equal("Enum:Window Size", CopiedText.Enum("Window Size"));
    }

    /// <summary>
    /// What Paste reads: the kind it expects and nothing else - a whole number is whole, a switch is
    /// True or False - with spaces about a vector's numbers let be.
    /// </summary>
    [Fact]
    public void OnlyTheKindExpectedIsRead()
    {
        Assert.True(CopiedText.TryNumber("1e3", FieldKind.F32, out FieldValue number));
        Assert.Equal(1000, number.Number);
        Assert.False(CopiedText.TryNumber("NaN", FieldKind.F32, out _));
        Assert.False(CopiedText.TryNumber("Infinity", FieldKind.F64, out _));
        Assert.False(CopiedText.TryNumber("", FieldKind.F32, out _));
        Assert.False(CopiedText.TryNumber(null, FieldKind.F32, out _));

        Assert.True(CopiedText.TryNumber("-12", FieldKind.I32, out number));
        Assert.Equal(-12, number.ToInt64());
        Assert.False(CopiedText.TryNumber("1.5", FieldKind.I32, out _));
        Assert.True(CopiedText.TryNumber("18446744073709551615", FieldKind.U64, out number));
        Assert.Equal(ulong.MaxValue, number.ToUInt64());
        Assert.True(number.IsWhole, "every digit of it, which a double does not hold");

        Assert.True(CopiedText.TryNumber("true", FieldKind.Bool, out number));
        Assert.Equal(1, number.Number);
        Assert.True(CopiedText.TryNumber("False", FieldKind.Bool, out number));
        Assert.Equal(0, number.Number);
        Assert.False(CopiedText.TryNumber("1", FieldKind.Bool, out _));

        Assert.True(CopiedText.TryVector("Vector3(1, 2.5, -3) and more", 3, out double[] vector));
        Assert.Equal([1, 2.5, -3], vector);
        Assert.False(CopiedText.TryVector("Vector2(1,2)", 3, out _));
        Assert.False(CopiedText.TryVector("vector3(1,2,3)", 3, out _));
        Assert.False(CopiedText.TryVector("Vector3(1,2)", 3, out _));
        Assert.False(CopiedText.TryVector("Vector3(1,2,3,4)", 3, out _));
        Assert.False(CopiedText.TryVector("Vector3(1,2,x)", 3, out _));
        Assert.False(CopiedText.TryVector("Vector3(1,2,3", 3, out _));

        Assert.True(CopiedText.TryQuaternion("Quaternion(0,0,0,1)", out double[] quaternion));
        Assert.Equal([0, 0, 0, 1], quaternion);

        Assert.True(CopiedText.TryEnum("Enum:Window Size", out string name));
        Assert.Equal("Window Size", name);
        Assert.False(CopiedText.TryEnum("Enum:", out _));
        Assert.False(CopiedText.TryEnum("Window Size", out _));
    }

    /// <summary>
    /// A color is written in hexadecimal, as a person sees it, with its alpha only when it is not
    /// opaque - which is every color between 0 and 1 - and as four numbers past either end; each
    /// form is read back to the color it was.
    /// </summary>
    [Fact]
    public void AColorIsWrittenInHexadecimalUnlessItIsPastEitherEnd()
    {
        Assert.Equal("#FFFFFF", CopiedText.Color(new LinearColor(1, 1, 1, 1)));
        Assert.Equal("#FF000080", CopiedText.Color(new LinearColor(1, 0, 0, 0.5)));
        Assert.Equal("#800000", CopiedText.Color(new LinearColor(ColorSpace.ToLinear(0.5), 0, 0, 1)));
        Assert.Equal("#808080", CopiedText.Color(new LinearColor(ColorSpace.ToLinear(128 / 255.0), ColorSpace.ToLinear(128 / 255.0), ColorSpace.ToLinear(128 / 255.0), 1)));

        // Past 1, as HDR is: the numbers, each as a person sees it, up the curve.
        string bright = CopiedText.Color(new LinearColor(4, 1, 0.5, 1));
        Assert.StartsWith("Color(", bright);
        Assert.True(CopiedText.TryColor(bright, out LinearColor back));
        Assert.Equal(4, back.R, 4);
        Assert.Equal(0.5, back.B, 4);
        Assert.StartsWith("Color(0,0,0,", CopiedText.Color(new LinearColor(0, 0, 0, -0.5)));

        Assert.True(CopiedText.TryColor("#F80", out LinearColor orange));
        Assert.Equal((1, ColorSpace.ToLinear(0x88 / 255.0), 0, 1), (orange.R, orange.G, orange.B, orange.A));
        Assert.True(CopiedText.TryColor("#F808", out LinearColor clear));
        Assert.Equal(0x88 / 255.0, clear.A);
        Assert.True(CopiedText.TryColor(" #FF880080 ", out LinearColor hex));
        Assert.Equal((1, ColorSpace.ToLinear(0x88 / 255.0), 0, 0x80 / 255.0), (hex.R, hex.G, hex.B, hex.A));
        Assert.True(CopiedText.TryColor("Color(1,0.5,0,1)", out LinearColor typed));
        Assert.Equal(ColorSpace.ToLinear(0.5), typed.G, 12);

        Assert.False(CopiedText.TryColor("red", out _));
        Assert.False(CopiedText.TryColor("FF8800", out _));
        Assert.False(CopiedText.TryColor("#FF880", out _));
        Assert.False(CopiedText.TryColor("#GG8800", out _));
        Assert.False(CopiedText.TryColor(null, out _));
    }

    /// <summary>
    /// A row's name copies the row, and a box copies its own number; a row whose numbers are not a
    /// vector's has none of its own.
    /// </summary>
    [Fact]
    public void ARowCopiesItsNumbersAndABoxItsOwn()
    {
        InspectorViewModel inspector = Picking([Transform(1), Thing(0.5)]);

        FieldViewModel position = Row(inspector, "Transform", "translation");
        Assert.True(position.HasText);
        Assert.Equal("Vector3(1,2.5,-3)", position.Copied);
        Assert.Equal("2.5", position.Values[1].Copied);

        // Four numbers are the engine's rotation as the Debug view shows it, which takes a quaternion too.
        FieldViewModel rotation = Row(inspector, "Transform", "rotation");
        Assert.Equal("Vector4(0,0,0,1)", rotation.Copied);
        Assert.Null(rotation.WhyNotPasted("Quaternion(0,0,0,1)"));
        Assert.Null(rotation.WhyNotPasted("Vector4(0,0,0,1)"));

        Assert.Equal("0.5", Row(inspector, "Thing", "amount").Copied);

        FieldViewModel span = Row(inspector, "Thing", "span");
        Assert.False(span.HasText);
        Assert.Null(span.Copied);
        Assert.Equal("Its numbers are copied and pasted one at a time.", span.WhyNotPasted("Vector2(1,2)"));
        Assert.Equal("1", span.Values[0].Copied);
    }

    /// <summary>
    /// A row pasted whole is one change, named for the row, and each number is on screen at once;
    /// one pasted where only one number differs is that number's change alone.
    /// </summary>
    [Fact]
    public void ARowPastedIsOneChangeNamedForIt()
    {
        InspectorViewModel inspector = Picking([Transform(1)]);
        FieldViewModel position = Row(inspector, "Transform", "translation");
        List<Change> changes = Changes.All(inspector);

        Assert.Null(position.WhyNotPasted("Vector3(4, 5, 6)"));
        Assert.True(position.Paste("Vector3(4, 5, 6)"));

        ManyChange pasted = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("Transform.translation", pasted.Name);
        Assert.Equal([4.0, 5, 6], pasted.Changes.Cast<FieldChange>().Select(each => each.After.Value));
        Assert.Equal([1.0, 2.5, -3], pasted.Changes.Cast<FieldChange>().Select(each => each.Before.Value));
        Assert.Equal([4.0, 5, 6], position.Values.Select(value => value.Value));

        Assert.True(position.Paste("Vector3(4,5,7)"));
        FieldChange one = Assert.IsType<FieldChange>(changes[1]);
        Assert.Equal(("Transform.translation.z", 7.0), (one.Name, one.After.Value));
    }

    /// <summary>
    /// A number pasted into its box is held as a number typed is: a whole-number field refuses a
    /// fraction, and one of several on a row is that number alone.
    /// </summary>
    [Fact]
    public void ANumberIsPastedIntoItsBox()
    {
        InspectorViewModel inspector = Picking([Transform(1), Thing(3, FieldKind.I64)]);
        List<Change> changes = Changes.All(inspector);

        FieldValueViewModel y = Row(inspector, "Transform", "translation").Values[1];
        Assert.True(y.Paste("0.25"));
        Assert.Equal(("Transform.translation.y", 0.25), (Assert.IsType<FieldChange>(Assert.Single(changes)).Name, y.Value));

        FieldViewModel amount = Row(inspector, "Thing", "amount");
        Assert.Equal("3", amount.Copied);
        Assert.Equal("The clipboard holds no whole number.", amount.WhyNotPasted("1.5"));
        Assert.False(amount.Paste("1.5"));
        Assert.True(amount.Paste("12"));
        Assert.Equal(12, amount.Values[0].Value);
        Assert.Equal(2, changes.Count);
    }

    /// <summary>
    /// What is not the row's text, or no text at all, is not pasted, and says why; nor is anything
    /// into what Bevy works out, which is still copied.
    /// </summary>
    [Fact]
    public void WhatIsNotItsTextIsNotPasted()
    {
        InspectorViewModel inspector = Picking([Transform(1), Worked()]);
        FieldViewModel position = Row(inspector, "Transform", "translation");
        List<Change> changes = Changes.All(inspector);

        Assert.Equal("The clipboard holds no Vector3: it takes one as Vector3(x,y,z).", position.WhyNotPasted("Vector2(1,2)"));
        Assert.Equal("The clipboard holds no text.", position.WhyNotPasted(null));
        Assert.Equal("The clipboard holds no number.", position.Values[0].WhyNotPasted("one"));
        Assert.False(position.Paste("Vector2(1,2)"));
        Assert.False(position.Values[0].Paste("one"));

        FieldViewModel worked = Row(inspector, "Worked", "x");
        Assert.Equal("1", worked.Copied);
        Assert.Equal("It is shown here and not set.", worked.WhyNotPasted("2"));
        Assert.False(worked.Paste("2"));

        // Kept for a component nothing declares any more: shown, copied, and not set.
        InspectorViewModel kept = Picking([Snapshots.Described(9, "Gone", 4, Snapshots.Field("x", 0, 1)) with { Missing = true }]);
        Assert.Equal("It is shown here and not set.", Row(kept, "Gone", "x").WhyNotPasted("2"));

        Assert.Empty(changes);
    }

    /// <summary>
    /// With several picked, what they differ in is not copied, which grays Copy, and what is pasted
    /// reaches each of them, as one change named for the row and for how many.
    /// </summary>
    [Fact]
    public void SeveralPickedArePastedInto()
    {
        InspectorViewModel inspector = Picking([Transform(1)], [Transform(9)]);
        FieldViewModel position = Row(inspector, "Transform", "translation");
        Assert.Null(position.Copied);
        Assert.Null(position.Values[0].Copied);
        Assert.Equal("2.5", position.Values[1].Copied);

        List<Change> changes = Changes.All(inspector);
        Assert.True(position.Paste("Vector3(0,0,0)"));

        ManyChange pasted = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("Transform.translation on 2 entities", pasted.Name);
        FieldChange[] each = [.. pasted.Changes.Cast<FieldChange>()];
        Assert.Equal([A, B], each.Select(change => change.Entity).Distinct());
        Assert.All(each, change => Assert.Equal(0, change.After.Value));
        Assert.Equal(6, each.Length);
        Assert.Equal("Vector3(0,0,0)", position.Copied);

        // What is done next is named for itself, not for the paste before it.
        position.Values[1].Value = 9;
        Assert.Equal("Transform.translation.y on 2 entities", changes[^1].Name);
    }

    /// <summary>
    /// A rotation the entities picked differ in is not copied, a box of it either where they differ
    /// about its axis, and a rotation pasted turns each of them to it, as one change; a quaternion is
    /// written as it was copied, to the last digit.
    /// </summary>
    [Fact]
    public void SeveralTurnedDifferentlyArePastedOneRotation()
    {
        InspectorViewModel inspector = Picking([Transform(1, EulerAngles.ToQuaternion([0, 30, 0]))], [Transform(1, EulerAngles.ToQuaternion([0, 30, 20]))]);
        AnglesRow rotation = Assert.IsType<AnglesRow>(Assert.Single(inspector.Sections).Rows?[1]);
        Assert.Null(rotation.CopiedAngles);
        Assert.Null(rotation.Copied);
        Assert.Null(rotation.Axis(2).Copied);
        Assert.Equal("0", rotation.Axis(0).Copied);

        List<Change> changes = Changes.All(inspector);
        Assert.True(rotation.Paste("Quaternion(0.1,0.2,0.3,0.9)"));

        ManyChange pasted = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("Transform.rotation on 2 entities", pasted.Name);
        double length = Math.Sqrt(0.01 + 0.04 + 0.09 + 0.81);
        double[] unit = [0.1 / length, 0.2 / length, 0.3 / length, 0.9 / length];
        Assert.All(pasted.Changes.Cast<FieldsChange>(), each => Assert.Equal(unit, each.After.Select(edit => edit.Value.Number)));
        Assert.Equal([A, B], pasted.Changes.Cast<FieldsChange>().Select(each => each.Entity));
    }

    /// <summary>
    /// A rotation copies its angles or its quaternion, and takes either; a quaternion is written as
    /// it was copied, made one long, and one of no length is no rotation. A box copies the angle it
    /// shows.
    /// </summary>
    [Fact]
    public void ARotationCopiesItsAnglesOrItsQuaternionAndTakesEither()
    {
        InspectorViewModel inspector = Picking([Transform(1)]);
        AnglesRow rotation = Assert.IsType<AnglesRow>(Assert.Single(inspector.Sections).Rows?[1]);
        Assert.Equal("Vector3(0,0,0)", rotation.CopiedAngles);
        Assert.Equal("Quaternion(0,0,0,1)", rotation.Copied);

        // The rotation it already is: nothing to ask, and nothing to undo.
        List<Change> changes = Changes.All(inspector);
        Assert.True(rotation.Paste("Quaternion(0,0,0,1)"));
        Assert.Empty(changes);

        rotation.Set(1, 30);
        Assert.Equal("Vector3(0,30,0)", rotation.CopiedAngles);
        Assert.Equal("30", rotation.Axis(1).Copied);
        (double X, double Y, double Z, double W) thirty = EulerAngles.ToQuaternion([0, 30, 0]);
        Assert.Equal(CopiedText.Quaternion(thirty.X, thirty.Y, thirty.Z, thirty.W), rotation.Copied);

        Assert.True(rotation.Paste("Quaternion(0,0,0,2)"));
        FieldsChange quaternion = Assert.IsType<FieldsChange>(changes[^1]);
        Assert.Equal([0.0, 0, 0, 1], quaternion.After.Select(edit => edit.Value));
        Assert.Equal("Vector3(0,0,0)", rotation.CopiedAngles);

        Assert.True(rotation.Paste("Vector3(0,90,0)"));
        (double X, double Y, double Z, double W) ninety = EulerAngles.ToQuaternion([0, 90, 0]);
        Assert.Equal([ninety.X, ninety.Y, ninety.Z, ninety.W], Assert.IsType<FieldsChange>(changes[^1]).After.Select(edit => edit.Value));
        Assert.Equal("Vector3(0,90,0)", rotation.CopiedAngles);

        Assert.True(rotation.Axis(0).Paste("45"));
        Assert.Equal("Vector3(45,90,0)", rotation.CopiedAngles);

        Assert.Equal("A quaternion of no length is no rotation.", rotation.WhyNotPasted("Quaternion(0,0,0,0)"));
        Assert.Equal(
            "The clipboard holds no rotation: it takes one as Quaternion(x,y,z,w), or as angles as Vector3(x,y,z).",
            rotation.WhyNotPasted("Vector4(0,0,0,1)"));
        Assert.Equal("The clipboard holds no number.", rotation.Axis(2).WhyNotPasted("north"));
    }

    /// <summary>
    /// A variant is copied by the name the list shows, and pasted by that name or the code's; one
    /// that is not a variant, or cannot be chosen, is not.
    /// </summary>
    [Fact]
    public void AVariantIsCopiedByTheNameShownAndPastedByEither()
    {
        InspectorViewModel inspector = Picking([Visibility("\"Hidden\"")]);
        ChoiceViewModel visibility = Choice(inspector, "Visibility");
        Assert.Equal("Enum:Hidden", visibility.Copied);

        List<Change> changes = Changes.All(inspector);
        Assert.True(visibility.Paste("Enum:Inherited"));
        Assert.Equal("\"Inherited\"", Assert.IsType<ChoiceChange>(Assert.Single(changes)).After);

        Assert.Equal("Nope is not one of its variants.", visibility.WhyNotPasted("Enum:Nope"));
        Assert.Equal("Window Size cannot be chosen: a field of it has no value to start from.", visibility.WhyNotPasted("Enum:Window Size"));
        Assert.Equal(visibility.WhyNotPasted("Enum:Window Size"), visibility.WhyNotPasted("Enum:WindowSize"));
        Assert.Equal("The clipboard holds none of its variants: it takes one as Enum:Inherited.", visibility.WhyNotPasted("Hidden"));
        Assert.False(visibility.Paste("Enum:Nope"));
        Assert.Single(changes);

        InspectorViewModel both = Picking([Visibility("\"Hidden\"")], [Visibility("\"Inherited\"")]);
        Assert.Null(Choice(both, "Visibility").Copied);
    }

    /// <summary>
    /// A color is copied in hexadecimal and pasted in the space it is kept in; one that shows no
    /// alpha keeps its own.
    /// </summary>
    [Fact]
    public void AColorIsCopiedAndPasted()
    {
        InspectorViewModel inspector = Picking([Light(0.5)]);
        ColorViewModel color = Choice(inspector, "PointLight").Color!;
        Assert.Equal("#80FFFF", color.Copied);

        List<Change> changes = Changes.All(inspector);
        Assert.True(color.Paste("#FF000080"));

        JsonElement srgba = JsonDocument.Parse(Assert.IsType<ChoiceChange>(Assert.Single(changes)).After).RootElement.GetProperty("Srgba");
        Assert.Equal((1.0, 0.0, 0.0), (srgba.GetProperty("red").GetDouble(), srgba.GetProperty("green").GetDouble(), srgba.GetProperty("blue").GetDouble()));
        Assert.Equal(0x80 / 255.0, srgba.GetProperty("alpha").GetDouble(), 6);

        Assert.Equal(
            "The clipboard holds no color: it takes one as #RRGGBB, #RRGGBBAA or Color(r,g,b,a).",
            color.WhyNotPasted("red"));
        Assert.Null(Choice(Picking([Light(0.5)], [Light(0.25)]), "PointLight").Color!.Copied);
    }

    /// <summary>
    /// A camera's list is copied as its enum is, and each of its numbers as a number, in the units
    /// shown; each is pasted as it would be set.
    /// </summary>
    [Fact]
    public void ACamerasProjectionIsCopiedAPartAtATime()
    {
        InspectorViewModel inspector = Picking(Camera());
        ProjectionRow row = Assert.IsType<ProjectionRow>(Assert.Single(inspector.Sections).Rows?[0]);
        Assert.Equal("Enum:Perspective", row.Projection.Copied);
        Assert.True(CopiedText.TryNumber(row.FieldOfViewPart.Copied, FieldKind.F32, out FieldValue fov));
        Assert.Equal(45, fov.Number, 4);
        Assert.Equal("0.1", row.NearPart.Copied);
        Assert.Equal("The camera is not the projection that holds it.", row.SizePart.WhyNotPasted("5"));

        List<Change> changes = Changes.All(inspector);
        Assert.True(row.FieldOfViewPart.Paste("60"));
        Assert.True(row.NearPart.Paste("0.5"));
        Assert.True(row.Projection.Paste("Enum:Orthographic"));

        string[] after = [.. changes.Cast<ChoiceChange>().Select(change => change.After)];
        Assert.Equal(60 * Math.PI / 180, JsonDocument.Parse(after[0]).RootElement.GetProperty("Perspective").GetProperty("fov").GetDouble(), 5);
        Assert.Equal(0.5, JsonDocument.Parse(after[1]).RootElement.GetProperty("Perspective").GetProperty("near").GetDouble(), 6);
        Assert.True(JsonDocument.Parse(after[2]).RootElement.TryGetProperty("Orthographic", out _));
        Assert.Equal("The clipboard holds no projection: it takes one as Enum:Orthographic.", row.Projection.WhyNotPasted("Orthographic"));
    }

    /// <summary>The line picked in the log is copied whole, with a line break after it.</summary>
    [Fact]
    public void ThePickedLineIsCopiedWhole()
    {
        var logs = new LogViewModel();
        logs.Add([new LogEntry(1, LogSeverity.Error, DateTimeOffset.UtcNow, "game", "it broke\n   at Wobble.Update()")]);
        Assert.Null(logs.Copied);

        logs.Click(logs.Shown[0]);
        Assert.Equal("it broke\n   at Wobble.Update()" + Environment.NewLine, logs.Copied);
    }
}
