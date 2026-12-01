using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A C# component's enum, shown as its values by name and set by one, a [Flags] one as its bits to
/// tick; and its fixed list, one list with its size and the items it holds, made bigger with a copy
/// of the last, smaller with what it drops zeroed, and an item taken out with those after it moved
/// down - each one change, written as the numbers the fields hold.
/// </summary>
public sealed class InspectorChoiceAndListTests
{
    private const ulong Entity = 0x1_0000_0001;

    private static readonly FieldHint[] Hints =
    [
        new("Kind") { Choices = [new FieldChoice("Static", 0), new FieldChoice("Kinematic", 1), new FieldChoice("Dynamic", 4)] },
        new("Touching") { Choices = [new FieldChoice("None", 0), new FieldChoice("Ground", 1), new FieldChoice("Wall", 2), new FieldChoice("Ceiling", 4), new FieldChoice("Sides", 6)], Flags = true },
        new("Points") { List = 3, Tooltip = "Its outline." },
    ];

    private static InspectionSnapshot Body(int kind, byte touching, int count, params double[] points) => Snapshots.Of(
        1,
        [Snapshots.Entity(1)],
        selected: Entity,
        components:
        [
            Snapshots.Described(
                12,
                "Body",
                40,
                [
                    Snapshots.Field("Kind", 0, kind, FieldKind.I32),
                    Snapshots.Field("Touching", 4, touching, FieldKind.U8),
                    Snapshots.Field("Points.Count", 8, count, FieldKind.I32),
                    .. Enumerable.Range(0, 3).SelectMany(at => new[]
                    {
                        Snapshots.Field($"Points[{at}].X", 12 + (at * 8), points.ElementAtOrDefault(at * 2)),
                        Snapshots.Field($"Points[{at}].Y", 16 + (at * 8), points.ElementAtOrDefault((at * 2) + 1)),
                    }),
                ]) with { Hints = Hints },
        ]);

    /// <summary>Every write a panel asked for, each change's and each in a change of several, and the title of each change.</summary>
    private static (List<FieldEdit> Edits, List<string> Titles) Gathered(InspectorViewModel inspector)
    {
        List<FieldEdit> edits = [];
        List<string> titles = [];
        inspector.Changed += change =>
        {
            titles.Add(change is ManyChange many ? many.Title : change.GetType().Name);
            foreach (Change one in change is ManyChange several ? several.Changes : [change])
            {
                if (one is FieldChange field)
                {
                    edits.Add(field.After);
                }
            }
        };

        return (edits, titles);
    }

    [Fact]
    public void AnEnumIsShownAndSetByItsValuesNames()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Body(kind: 4, touching: 0, count: 0));
        List<FieldEdit> edits = Changes.Fields(inspector);
        FieldViewModel kind = inspector.Components[0].Fields.Single(field => field.Name == "Kind");

        Assert.Equal(3, kind.Choices.Count);
        Assert.False(kind.IsFlags);
        Assert.Equal((4L, "Dynamic"), (kind.Choice!.Value, kind.ChoiceText));

        Assert.True(kind.UseChoice(1));
        Assert.Equal(new FieldEdit(Entity, new ComponentId(12), 0, FieldKind.I32, FieldValue.Whole(1L)), Assert.Single(edits));

        var unnamed = new InspectorViewModel();
        unnamed.Apply(Body(kind: 7, touching: 0, count: 0));
        Assert.Equal("7", unnamed.Components[0].Fields.Single(field => field.Name == "Kind").ChoiceText);
    }

    /// <summary>
    /// An enum stored as an sbyte or a short keeps its sign: one below zero is shown by its name and
    /// set as the number it is, and one stored as a ushort past a short's top is shown and set too.
    /// </summary>
    [Fact]
    public void AnEnumStoredAsASmallNumberKeepsItsSign()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    12,
                    "Step",
                    6,
                    [
                        new FieldSnapshot("Way", 0, FieldKind.I8, [FieldValue.Whole(-1L)]),
                        new FieldSnapshot("Depth", 2, FieldKind.I16, [FieldValue.Whole(1L)]),
                        new FieldSnapshot("Span", 4, FieldKind.U16, [FieldValue.Whole(60000UL)]),
                    ]) with
                {
                    Hints =
                    [
                        new("Way") { Choices = [new FieldChoice("Back", -1), new FieldChoice("Forward", 1)] },
                        new("Depth") { Choices = [new FieldChoice("Below", -2), new FieldChoice("Level", 1)] },
                        new("Span") { Choices = [new FieldChoice("Low", 0), new FieldChoice("High", 60000)] },
                    ],
                },
            ]));
        List<FieldEdit> edits = Changes.Fields(inspector);
        FieldViewModel way = inspector.Components[0].Fields.Single(field => field.Name == "Way");
        FieldViewModel depth = inspector.Components[0].Fields.Single(field => field.Name == "Depth");
        FieldViewModel span = inspector.Components[0].Fields.Single(field => field.Name == "Span");

        Assert.Equal((-1L, "Back"), (way.Choice!.Value, way.ChoiceText));
        Assert.Equal((60000L, "High"), (span.Choice!.Value, span.ChoiceText));

        Assert.True(depth.UseChoice(-2));
        Assert.True(span.UseChoice(0));
        Assert.Equal(
            [
                new FieldEdit(Entity, new ComponentId(12), 2, FieldKind.I16, FieldValue.Whole(-2L)),
                new FieldEdit(Entity, new ComponentId(12), 4, FieldKind.U16, FieldValue.Whole(0UL)),
            ],
            edits);
        Assert.Equal(-2, FieldKind.I16.Roundtrip(edits[0].Value).ToInt64());
    }

    /// <summary>An animation event's enum is picked by its values' names too, and written as its number.</summary>
    [Fact]
    public void AnEventsEnumIsPickedByName()
    {
        var type = new AnimationEventType(
            "Step",
            [new ComponentField(new ComponentId(30), "Foot", 0, FieldKind.I32, 1)],
            [new FieldHint("Foot") { Choices = [new FieldChoice("Left", 0), new FieldChoice("Right", 1)] }],
            new byte[4]);
        ClipEvent? written = null;
        var picked = new ClipEventViewModel(new ClipEvent(0.5f, "Step", "{}"), type, changed => written = changed);
        FieldViewModel foot = Assert.Single(picked.Fields);

        Assert.Equal("Left", foot.ChoiceText);
        Assert.True(foot.UseChoice(1));
        Assert.Equal("""{"Foot":1}""", written!.Fields);
    }

    [Fact]
    public void AFlagsEnumIsShownAsItsBits()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Body(kind: 0, touching: 3, count: 0));
        FieldViewModel touching = inspector.Components[0].Fields.Single(field => field.Name == "Touching");

        Assert.True(touching.IsFlags);
        Assert.Equal(["Ground", "Wall", "Ceiling"], touching.Bits.Select(bit => bit.Name));
        Assert.Equal(7L, touching.Everything);
        Assert.Equal("Ground, Wall", touching.ChoiceText);

        inspector.Apply(Body(kind: 0, touching: 0, count: 0).Again());
        Assert.Equal("Nothing", touching.ChoiceText);
        inspector.Apply(Body(kind: 0, touching: 7, count: 0).Again().Again());
        Assert.Equal("Everything", touching.ChoiceText);
    }

    /// <summary>
    /// A C# component's vector, its numbers labeled X, Y and Z, is read together, side by side and
    /// copied as one, as a Rust one labeled x, y and z is; a struct's other numbers fold out.
    /// </summary>
    [Fact]
    public void ACSharpVectorIsReadTogetherAndCopiedAsOne()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    14,
                    "Link",
                    20,
                    [
                        Snapshots.Field("Start.X", 0, 1),
                        Snapshots.Field("Start.Y", 4, 2),
                        Snapshots.Field("Start.Z", 8, 3),
                        Snapshots.Field("Grading.Exposure", 12, 0.5),
                        Snapshots.Field("Grading.Gamma", 16, 2.2),
                    ]),
            ]));
        FieldViewModel start = inspector.Components[0].Fields.Single(field => field.Name == "Start");
        FieldViewModel grading = inspector.Components[0].Fields.Single(field => field.Name == "Grading");

        Assert.True(FieldViewModel.ReadTogether(start.Shown));
        Assert.True(start.HasText);
        Assert.Equal("Vector3(1,2,3)", start.Copied);
        Assert.False(FieldViewModel.ReadTogether(grading.Shown));
        Assert.False(grading.HasText);
    }

    /// <summary>
    /// An item of a list that is a struct holding a vector beside its numbers is its rows together,
    /// its own and its vector's, in the component's order; made bigger, the new item is a copy of the
    /// last in every one of them, and made smaller, what it drops is zeroed in every one.
    /// </summary>
    [Fact]
    public void AStructItemIsEveryRowOfItAndCopiedWhole()
    {
        static InspectionSnapshot Areas(int count, double first, double second) => Snapshots.Of(
            1,
            [Snapshots.Entity(1)],
            selected: Entity,
            components:
            [
                Snapshots.Described(
                    16,
                    "Areas",
                    28,
                    [
                        Snapshots.Field("Areas.Count", 0, count, FieldKind.I32),
                        .. Enumerable.Range(0, 2).SelectMany(at => new[]
                        {
                            Snapshots.Field($"Areas[{at}].Cost", 4 + (at * 12), at == 0 ? first : second),
                            Snapshots.Field($"Areas[{at}].Color.X", 8 + (at * 12), at < count ? 0.5 : 0),
                            Snapshots.Field($"Areas[{at}].Color.Y", 12 + (at * 12), at < count ? 0.25 : 0),
                        }),
                    ]) with { Hints = [new FieldHint("Areas") { List = 2 }] },
            ]);

        var inspector = new InspectorViewModel();
        inspector.Apply(Areas(1, 3, 0));
        (List<FieldEdit> edits, _) = Gathered(inspector);
        FieldListViewModel areas = Assert.Single(inspector.Components[0].Lists);

        Assert.Equal(["Areas[0]", "Areas[0].Color"], areas.PartsOf(0).Select(part => part.Name));
        Assert.True(areas.Add());
        Assert.Equal(
            [(16, 3d), (20, 0.5), (24, 0.25), (0, 2d)],
            edits.Select(edit => (edit.Offset, Math.Round(edit.Value.Number, 3))));

        edits.Clear();
        inspector.Apply(Areas(2, 3, 3).Again());
        Assert.True(areas.Resize(1));
        Assert.Contains(edits, edit => edit.Offset == 20);
        Assert.Contains(edits, edit => edit.Offset == 16);
    }

    [Fact]
    public void AListIsOneRowWithItsSizeAndTheItemsItHolds()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Body(kind: 0, touching: 0, count: 2, 1, 2, 3, 4));
        ComponentViewModel body = inspector.Components[0];

        FieldListViewModel points = Assert.Single(body.Lists);
        Assert.Equal(("Points", 3, 2, "Its outline."), (points.Name, points.Capacity, points.Count, points.Tooltip));
        Assert.Same(points, body.ListNamed("Points"));
        FieldViewModel second = points.Item(1)!;
        Assert.Equal([3d, 4d], second.Values.Select(value => value.Value));
        Assert.Same(points, body.ListHolding(second));
        Assert.Null(body.ListHolding(body.Fields.Single(field => field.Name == "Kind")));
    }

    [Fact]
    public void AListMadeBiggerCopiesItsLastAndSmallerZeroesWhatItDrops()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Body(kind: 0, touching: 0, count: 2, 1, 2, 3, 4));
        (List<FieldEdit> edits, List<string> titles) = Gathered(inspector);
        FieldListViewModel points = inspector.Components[0].Lists[0];

        Assert.True(points.Add());
        Assert.Equal(
            [
                new FieldEdit(Entity, new ComponentId(12), 28, FieldKind.F32, FieldValue.Of(3)),
                new FieldEdit(Entity, new ComponentId(12), 32, FieldKind.F32, FieldValue.Of(4)),
                new FieldEdit(Entity, new ComponentId(12), 8, FieldKind.I32, FieldValue.Whole(3L)),
            ],
            edits);
        Assert.Equal(["Body.Points"], titles);
        Assert.Equal(3, points.Count);

        edits.Clear();
        inspector.Apply(Body(kind: 0, touching: 0, count: 3, 1, 2, 3, 4, 3, 4).Again());
        Assert.False(points.Add(), "full");
        Assert.True(points.Resize(1));
        Assert.Equal(
            [
                new FieldEdit(Entity, new ComponentId(12), 20, FieldKind.F32, FieldValue.Of(0)),
                new FieldEdit(Entity, new ComponentId(12), 24, FieldKind.F32, FieldValue.Of(0)),
                new FieldEdit(Entity, new ComponentId(12), 28, FieldKind.F32, FieldValue.Of(0)),
                new FieldEdit(Entity, new ComponentId(12), 32, FieldKind.F32, FieldValue.Of(0)),
                new FieldEdit(Entity, new ComponentId(12), 8, FieldKind.I32, FieldValue.Whole(1L)),
            ],
            edits);
    }

    [Fact]
    public void AnItemTakenOutMovesThoseAfterItDown()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Body(kind: 0, touching: 0, count: 3, 1, 2, 3, 4, 5, 6));
        (List<FieldEdit> edits, List<string> titles) = Gathered(inspector);
        FieldListViewModel points = inspector.Components[0].Lists[0];

        Assert.False(points.RemoveAt(3));
        Assert.True(points.RemoveAt(0));
        Assert.Equal(
            [
                new FieldEdit(Entity, new ComponentId(12), 12, FieldKind.F32, FieldValue.Of(3)),
                new FieldEdit(Entity, new ComponentId(12), 16, FieldKind.F32, FieldValue.Of(4)),
                new FieldEdit(Entity, new ComponentId(12), 20, FieldKind.F32, FieldValue.Of(5)),
                new FieldEdit(Entity, new ComponentId(12), 24, FieldKind.F32, FieldValue.Of(6)),
                new FieldEdit(Entity, new ComponentId(12), 28, FieldKind.F32, FieldValue.Of(0)),
                new FieldEdit(Entity, new ComponentId(12), 32, FieldKind.F32, FieldValue.Of(0)),
                new FieldEdit(Entity, new ComponentId(12), 8, FieldKind.I32, FieldValue.Whole(2L)),
            ],
            edits);
    }

    /// <summary>
    /// An item moved, as its dragged handle moves it, takes its place, those between it and where it
    /// was moving a place toward that, as one change; moved back, the list is as it was; and nothing
    /// moves to where it is, nor past the list's end.
    /// </summary>
    [Fact]
    public void AnItemMovedTakesItsPlaceAndThoseBetweenMakeRoom()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Body(kind: 0, touching: 0, count: 3, 1, 2, 3, 4, 5, 6));
        (List<FieldEdit> edits, List<string> titles) = Gathered(inspector);
        FieldListViewModel points = inspector.Components[0].Lists[0];

        Assert.False(points.Move(1, 1));
        Assert.False(points.Move(0, 3));
        Assert.False(points.Move(-1, 0));
        Assert.Empty(edits);

        Assert.True(points.Move(0, 2));
        Assert.Equal(
            [
                new FieldEdit(Entity, new ComponentId(12), 12, FieldKind.F32, FieldValue.Of(3)),
                new FieldEdit(Entity, new ComponentId(12), 16, FieldKind.F32, FieldValue.Of(4)),
                new FieldEdit(Entity, new ComponentId(12), 20, FieldKind.F32, FieldValue.Of(5)),
                new FieldEdit(Entity, new ComponentId(12), 24, FieldKind.F32, FieldValue.Of(6)),
                new FieldEdit(Entity, new ComponentId(12), 28, FieldKind.F32, FieldValue.Of(1)),
                new FieldEdit(Entity, new ComponentId(12), 32, FieldKind.F32, FieldValue.Of(2)),
            ],
            edits);
        Assert.Equal(["Body.Points"], titles);

        edits.Clear();
        inspector.Apply(Body(kind: 0, touching: 0, count: 3, 3, 4, 5, 6, 1, 2).Again());
        Assert.True(points.Move(2, 0));
        Assert.Equal(
            [
                new FieldEdit(Entity, new ComponentId(12), 28, FieldKind.F32, FieldValue.Of(5)),
                new FieldEdit(Entity, new ComponentId(12), 32, FieldKind.F32, FieldValue.Of(6)),
                new FieldEdit(Entity, new ComponentId(12), 20, FieldKind.F32, FieldValue.Of(3)),
                new FieldEdit(Entity, new ComponentId(12), 24, FieldKind.F32, FieldValue.Of(4)),
                new FieldEdit(Entity, new ComponentId(12), 12, FieldKind.F32, FieldValue.Of(1)),
                new FieldEdit(Entity, new ComponentId(12), 16, FieldKind.F32, FieldValue.Of(2)),
            ],
            edits);
    }
}
