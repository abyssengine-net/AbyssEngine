using System.Numerics;
using System.Text;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The engine's Spline: its knots, a line each - where it is and how the spline turns there - with
/// Edit Spline over the section to place them and their handles in the Scene view; and whether it
/// goes on from its last knot back to its first.
/// </summary>
public sealed class SplineEditor : ComponentEditor
{
    /// <summary>The engine's name for the component.</summary>
    public const string Component = "Spline";

    /// <summary>Where a Spline keeps its knots among its choices.</summary>
    public const string Knots = World.SplineKnots;

    /// <inheritdoc/>
    public override string Title => "Spline";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = [Component];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows)
    {
        FieldViewModel? closed = rows.FieldOf(Component, "closed").Field;
        bool Closed() => closed is { Values: [{ } value, ..] } && value.Value != 0;

        InspectorRow?[] made =
        [
            rows.ChoiceOf(Component, Knots) is { } knots ? new SplineKnotsRow("Knots", knots, Closed) : null,
            rows.Numbers(Component, "closed", "Closed"),
        ];

        return made.Any(row => row is null) ? null : [.. made.OfType<InspectorRow>()];
    }
}

/// <summary>
/// A Spline's knots as a list, one to a line - its X, its Y and its Z, and how the spline turns there -
/// added after the last and taken away, two at least.
/// </summary>
public sealed class SplineKnotsRow : InspectorRow
{
    /// <summary>The fewest knots a Spline has.</summary>
    public const int Fewest = 2;

    private readonly Func<bool> _closed;

    internal SplineKnotsRow(string label, ChoiceViewModel choice, Func<bool> closed)
        : base(label, SplineEditor.Knots)
    {
        Choice = choice;
        _closed = closed;
    }

    /// <summary>The Spline's list of knots, written whole.</summary>
    public ChoiceViewModel Choice { get; }

    /// <summary>Its knots, in order, in its entity's space.</summary>
    public IReadOnlyList<SplineKnot> Knots => Read(Choice.Value);

    /// <summary>Whether those picked hold other knots: shown and not edited while they do.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Whether a number is being dragged: held against the world meanwhile.</summary>
    public bool Editing
    {
        get => Choice.Editing;
        set => Choice.Editing = value;
    }

    /// <summary>Whether a knot can be taken away: more than <see cref="Fewest"/> are there.</summary>
    public bool Removable => Knots.Count > Fewest;

    /// <summary>Adds an Auto knot after the last, as far on from it, the way it goes, as it is from the one before.</summary>
    public void Add() => Edit(list => [.. list, new SplineKnot(Next(list))], "add knot");

    /// <summary>Takes the knot at <paramref name="index"/> away, where more than <see cref="Fewest"/> are there.</summary>
    public void Remove(int index) => Edit(list => list.Count > Fewest ? [.. list.Where((_, at) => at != index)] : list, "remove knot");

    /// <summary>Moves the knot at <paramref name="index"/> to <paramref name="position"/>, its handles with it.</summary>
    public void Set(int index, Vector3 position) =>
        Edit(list => [.. list.Select((each, at) => at == index ? each with { Position = position } : each)], "knot");

    /// <summary>
    /// Has the spline turn at the knot at <paramref name="index"/> as <paramref name="mode"/> says, its
    /// handles starting as its curve was drawn with them, so a knot made Mirrored or Broken keeps its
    /// curve until a handle is dragged.
    /// </summary>
    public void SetMode(int index, KnotMode mode) => Edit(
        list =>
        {
            if (index < 0 || index >= list.Count || list[index].Mode == mode)
            {
                return list;
            }

            (Vector3 handleIn, Vector3 handleOut) = World.SplineHandles(list, _closed())[index];
            return [.. list.Select((each, at) => at == index ? each with { Mode = mode, HandleIn = handleIn, HandleOut = handleOut } : each)];
        },
        "knot mode");

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<SplineKnotsRow>().Any(peer => !peer.Knots.SequenceEqual(Knots));
        if (mixed != Mixed)
        {
            Mixed = mixed;
        }
    }

    /// <summary>The knots a list's value holds; none for one that holds none.</summary>
    internal static IReadOnlyList<SplineKnot> Read(string value) => World.SplineKnotsOf(Encoding.UTF8.GetBytes(value)) ?? [];

    /// <summary>Where a new knot is put: a unit along X from the last where there is one alone, or as far on as the last span goes.</summary>
    private static Vector3 Next(IReadOnlyList<SplineKnot> knots) => knots.Count switch
    {
        0 => Vector3.Zero,
        1 => knots[0].Position + Vector3.UnitX,
        _ => knots[^1].Position + (knots[^1].Position - knots[^2].Position),
    };

    /// <summary>Writes what <paramref name="change"/> makes of each picked Spline's knots, where it makes them other than they are.</summary>
    private void Edit(Func<IReadOnlyList<SplineKnot>, IReadOnlyList<SplineKnot>> change, string what) =>
        Choice.Picked(each =>
        {
            IReadOnlyList<SplineKnot> was = Read(each.Value);
            IReadOnlyList<SplineKnot> now = change(was);
            if (!now.SequenceEqual(was))
            {
                each.Write(World.SplineKnotsWritten(now), what);
            }
        });
}
