using System.Globalization;
using System.Numerics;
using System.Text;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Spline's Inspector: its knots a line each, added after the last as far on as the last span
/// goes, moved, taken away while more than two are left, and turned another mode with their handles
/// starting where its curve was; then Closed. Each change written as its knots choice.
/// </summary>
public sealed class SplineEditorTests
{
    private const string Bent = """[{"position":[0,0,0],"mode":"Auto","handle_in":[0,0,0],"handle_out":[0,0,0]},{"position":[3,0,0],"mode":"Auto","handle_in":[0,0,0],"handle_out":[0,0,0]},{"position":[3,3,0],"mode":"Auto","handle_in":[0,0,0],"handle_out":[0,0,0]}]""";

    /// <summary>A Spline's snapshot holding the knots <paramref name="knots"/>, closed or not.</summary>
    private static ComponentSnapshot Spline(string knots, bool closed = false) =>
        Snapshots.Described(33, SplineEditor.Component, 32, Snapshots.Field("closed", 24, closed ? 1d : 0d, FieldKind.Bool)) with
        {
            Choices = [new ChoiceSnapshot(new ComponentChoice(SplineEditor.Knots, []), knots)],
        };

    private static (InspectorViewModel Inspector, List<string> Written) Inspecting(string knots = Bent, bool closed = false)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: 1, components: [Spline(knots, closed)]));
        List<string> written = [];
        inspector.Changed += change =>
        {
            foreach (Change each in change is ManyChange many ? many.Changes : [change])
            {
                if (each is ChoiceChange { Path: SplineEditor.Knots } chosen)
                {
                    written.Add(chosen.After);
                }
            }
        };
        return (inspector, written);
    }

    private static SplineKnotsRow Row(InspectorViewModel inspector) =>
        inspector.Sections.Single(section => section.Title == "Spline").Rows!.OfType<SplineKnotsRow>().Single();

    /// <summary>Its knots, then Closed.</summary>
    [Fact]
    public void ItShowsItsKnotsThenClosed()
    {
        (InspectorViewModel inspector, _) = Inspecting();
        Assert.Equal([SplineEditor.Knots, "closed"], inspector.Sections.Single(section => section.Title == "Spline").Rows!.Select(row => row.Code));
        Assert.Equal([new Vector3(0f, 0f, 0f), new Vector3(3f, 0f, 0f), new Vector3(3f, 3f, 0f)], Row(inspector).Knots.Select(knot => knot.Position));
    }

    /// <summary>
    /// A knot added after the last as far on as the last span goes, an Auto one; one moved, keeping its
    /// mode; one taken away while more than two are left, and none at two; each written whole as its
    /// knots, each edit from what the one before made.
    /// </summary>
    [Fact]
    public void ItsKnotsAreAddedMovedAndTakenAway()
    {
        (InspectorViewModel inspector, List<string> written) = Inspecting();
        SplineKnotsRow row = Row(inspector);
        Assert.True(row.Removable);

        row.Add();
        Assert.Equal(new SplineKnot(new Vector3(3f, 6f, 0f)), Read(written[^1])[^1]);
        row.SetMode(0, KnotMode.Corner);
        row.Set(0, new Vector3(-1f, 0f, 3f));
        SplineKnot moved = Read(written[^1])[0];
        Assert.Equal((new Vector3(-1f, 0f, 3f), KnotMode.Corner), (moved.Position, moved.Mode));
        row.Remove(1);
        Assert.Equal([new Vector3(-1f, 0f, 3f), new Vector3(3f, 3f, 0f), new Vector3(3f, 6f, 0f)], Read(written[^1]).Select(knot => knot.Position));

        (InspectorViewModel two, List<string> none) = Inspecting(
            """[{"position":[0,0,0],"mode":"Auto"},{"position":[1,0,0],"mode":"Auto"}]""");
        Assert.False(Row(two).Removable);
        Row(two).Remove(0);
        Assert.Empty(none);
    }

    /// <summary>
    /// A knot turned Mirrored or Broken starts with the handles its curve was drawn with, so the curve
    /// keeps its shape: between two knots along the way from the one before to the one after, a third
    /// of the way to each; a closed spline's first knot by its last and its second, an open one's by
    /// its second alone. The same mode again changes nothing.
    /// </summary>
    [Fact]
    public void AKnotTurnedAnotherModeKeepsItsCurve()
    {
        (InspectorViewModel inspector, List<string> written) = Inspecting();
        Row(inspector).SetMode(1, KnotMode.Mirrored);
        SplineKnot middle = Read(written[^1])[1];
        Vector3 way = Vector3.Normalize(new Vector3(1f, 1f, 0f));
        Assert.Equal(KnotMode.Mirrored, middle.Mode);
        AssertNear(-way, middle.HandleIn);
        AssertNear(way, middle.HandleOut);

        (InspectorViewModel round, List<string> closed) = Inspecting(closed: true);
        Row(round).SetMode(0, KnotMode.Broken);
        SplineKnot first = Read(closed[^1])[0];
        AssertNear(new Vector3(0f, MathF.Sqrt(2f), 0f), first.HandleIn);
        AssertNear(-Vector3.UnitY, first.HandleOut);

        (InspectorViewModel open, List<string> ended) = Inspecting();
        Row(open).SetMode(0, KnotMode.Broken);
        Assert.True(Read(ended[^1])[0].HandleOut.Y > -0.5f, $"{Read(ended[^1])[0].HandleOut}");

        int count = written.Count;
        Row(inspector).SetMode(1, KnotMode.Mirrored);
        Assert.Equal(count, written.Count);
    }

    private static List<SplineKnot> Read(string json) => World.SplineKnotsOf(Encoding.UTF8.GetBytes(json))!;

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-4f, string.Create(CultureInfo.InvariantCulture, $"expected {expected}, got {actual}"));
}
