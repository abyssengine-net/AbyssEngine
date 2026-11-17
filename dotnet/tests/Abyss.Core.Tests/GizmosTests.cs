using System.Numerics;

namespace Abyss.Core.Tests;

/// <summary>
/// What a system draws with its gizmos: Bevy's lines, rays, strips, loops, cubes, circles and
/// spheres, each in the color it names, kept for the editor by the schedule the system runs in.
/// </summary>
public sealed class GizmosTests
{
    private static readonly Vector4 Red = new(1f, 0f, 0f, 1f);
    private static readonly Vector4 Blue = new(0f, 0f, 1f, 1f);

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-4f, $"expected {expected}, got {actual}");

    /// <summary>
    /// What a system draws is kept by a schedule that draws gizmos, each line in the colors it was
    /// drawn in and as wide as Bevy's default group draws; a schedule that does not, as in a game on its
    /// own, keeps nothing, and its systems' gizmos say so.
    /// </summary>
    [Fact]
    public void WhatASystemDrawsIsKeptWhereTheScheduleDrawsGizmos()
    {
        using World world = World.Create();
        bool? enabled = null;

        void Draw(SystemContext context)
        {
            enabled = context.Gizmos.Enabled;
            context.Gizmos.Line(Vector3.Zero, Vector3.UnitX, Red);
            context.Gizmos.LineGradient(Vector3.UnitY, Vector3.UnitZ, Red, Blue);
        }

        using (var drawing = new Schedule(world) { DrawsGizmos = true })
        {
            drawing.Add("Draw", [world.Transform().Read()], Draw);
            drawing.Run(0.1f);

            Assert.True(enabled);
            List<GizmoSegment> lines = [];
            Assert.Equal(2, drawing.Drawn(lines));
            Assert.Equal(new GizmoSegment { From = Vector3.Zero, To = Vector3.UnitX, FromColor = Red, ToColor = Red, Width = 2f }, lines[0]);
            Assert.Equal(new GizmoSegment { From = Vector3.UnitY, To = Vector3.UnitZ, FromColor = Red, ToColor = Blue, Width = 2f }, lines[1]);

            // Switched off, what was kept goes with it.
            drawing.DrawsGizmos = false;
            Assert.Equal(0, drawing.Drawn([]));
        }

        using var plain = new Schedule(world);
        Assert.False(plain.DrawsGizmos);
        plain.Add("Draw", [world.Transform().Read()], Draw);
        plain.Run(0.1f);

        Assert.False(enabled);
        Assert.Equal(0, plain.Drawn([]));
    }

    /// <summary>
    /// What a system drew when it last ran is all that is kept of it, and the systems' lines come in
    /// the order the systems were added; what is asked for is added to what is there.
    /// </summary>
    [Fact]
    public void EachRunReplacesWhatASystemDrew()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world) { DrawsGizmos = true };
        int runs = 0;

        schedule.Add("Counting", [world.Transform().Read()], context =>
        {
            runs++;
            for (int i = 0; i < runs; i++)
            {
                context.Gizmos.Ray(new Vector3(runs, i, 0f), Vector3.UnitZ, Red);
            }
        });
        schedule.Add("Second", [world.Transform().Read()], context => context.Gizmos.Line(Vector3.Zero, -Vector3.UnitY, Blue));

        schedule.Run(0.1f);
        schedule.Run(0.1f);

        List<GizmoSegment> lines = [new GizmoSegment()];
        Assert.Equal(3, schedule.Drawn(lines));
        Assert.Equal(4, lines.Count);
        Assert.Equal([2f, 2f, 0f], lines.Skip(1).Select(line => line.From.X));
        Assert.Equal(new Vector3(2f, 1f, 1f), lines[2].To);
        Assert.Equal(Blue, lines[3].FromColor);
    }

    /// <summary>
    /// A system that throws keeps what it drew before it threw, and the systems after it still draw.
    /// </summary>
    [Fact]
    public void ASystemThatThrowsKeepsWhatItDrew()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world) { DrawsGizmos = true };
        schedule.SystemFailed = _ => { };

        schedule.Add("Throwing", [world.Transform().Read()], context =>
        {
            context.Gizmos.Line(Vector3.Zero, Vector3.One, Red);
            throw new InvalidOperationException("a gizmo that cannot be drawn");
        });
        schedule.Add("After", [world.Transform().Read()], context => context.Gizmos.Line(Vector3.One, Vector3.Zero, Blue));

        schedule.Run(0.1f);

        List<GizmoSegment> lines = [];
        Assert.Equal(2, schedule.Drawn(lines));
        Assert.Equal([Red, Blue], lines.Select(line => line.FromColor));
        Assert.Equal(1, schedule.FailureCount);
    }

    /// <summary>
    /// A ray is a line as long as its vector; a strip joins each point to the next; a loop joins the
    /// last back to the first, once there are more than two; fewer than two points draw nothing.
    /// </summary>
    [Fact]
    public void RaysStripsAndLoopsAreLines()
    {
        Vector3[] three = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY];

        List<GizmoSegment> lines = Drawn(gizmos =>
        {
            gizmos.Ray(Vector3.One, new Vector3(0f, 2f, 0f), Red);
            gizmos.Linestrip(three, Red);
            gizmos.Lineloop(three, Blue);
            gizmos.Lineloop(three.AsSpan(0, 2), Blue);
            gizmos.Linestrip(three.AsSpan(0, 1), Red);
            gizmos.Lineloop([], Red);
        });

        Assert.Equal(7, lines.Count);
        Assert.Equal((Vector3.One, new Vector3(1f, 3f, 1f)), (lines[0].From, lines[0].To));
        Assert.Equal(
            [(Vector3.Zero, Vector3.UnitX), (Vector3.UnitX, Vector3.UnitY)],
            lines[1..3].Select(line => (line.From, line.To)));
        Assert.Equal(
            [(Vector3.Zero, Vector3.UnitX), (Vector3.UnitX, Vector3.UnitY), (Vector3.UnitY, Vector3.Zero), (Vector3.Zero, Vector3.UnitX)],
            lines[3..].Select(line => (line.From, line.To)));
        Assert.Equal([Red, Red, Red, Blue, Blue, Blue, Blue], lines.Select(line => line.FromColor));
    }

    /// <summary>
    /// A cube is the twelve edges of one a unit across, its middle where it is, through its transform:
    /// scaled, turned and moved by it.
    /// </summary>
    [Fact]
    public void ACubeIsTheTwelveEdgesOfOneAUnitAcross()
    {
        var middle = new Vector3(1f, 2f, 3f);
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        Matrix4x4 transform = Matrix4x4.CreateScale(2f, 4f, 6f) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(middle);

        List<GizmoSegment> lines = Drawn(gizmos => gizmos.Cube(transform, Red));

        Assert.Equal(12, lines.Count);
        Vector3[] corners = [.. lines.SelectMany(line => new[] { line.From, line.To }).Distinct()];
        Assert.Equal(8, corners.Length);

        // Turned a quarter about Y, the cube's X across is along Z and its Z along X.
        Assert.All(corners, corner => AssertNear(new Vector3(3f, 2f, 1f), Vector3.Abs(corner - middle)));
        Assert.Equal([2f, 2f, 2f, 2f, 4f, 4f, 4f, 4f, 6f, 6f, 6f, 6f], lines.Select(line => MathF.Round(Vector3.Distance(line.From, line.To), 4)).Order());
    }

    /// <summary>
    /// A circle starts straight up its Y axis and goes round towards its X, in as many lines as it is
    /// told, or Bevy's thirty-two, ending where it started; it is turned by its rotation; and fewer than
    /// three lines is refused, drawn or not.
    /// </summary>
    [Fact]
    public void ACircleGoesRoundFromItsYAxisTowardsItsX()
    {
        var middle = new Vector3(1f, 2f, 3f);
        Quaternion tipped = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2f);

        List<GizmoSegment> lines = Drawn(gizmos =>
        {
            gizmos.Circle(middle, Quaternion.Identity, 2f, Red, resolution: 4);
            gizmos.Circle(middle, tipped, 2f, Blue, resolution: 4);
            gizmos.Circle(middle, Quaternion.Identity, 1f, Red);
        });

        Assert.Equal(4 + 4 + Gizmos.DefaultResolution, lines.Count);
        AssertNear(middle + new Vector3(0f, 2f, 0f), lines[0].From);
        AssertNear(middle + new Vector3(2f, 0f, 0f), lines[0].To);
        AssertNear(middle + new Vector3(0f, -2f, 0f), lines[1].To);
        AssertNear(lines[0].From, lines[3].To);

        // Tipped a quarter about X, up its Y is along the world's Z.
        AssertNear(middle + new Vector3(0f, 0f, 2f), lines[4].From);
        Assert.All(lines[8..], line => Assert.Equal(1f, Vector3.Distance(line.From, middle), 4));
        AssertNear(lines[8].From, lines[^1].To);

        Assert.Throws<ArgumentOutOfRangeException>(() => Drawn(gizmos => gizmos.Circle(middle, Quaternion.Identity, 1f, Red, resolution: 2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Gizmos().Circle(middle, Quaternion.Identity, 1f, Red, resolution: 2));
    }

    /// <summary>
    /// A sphere is three circles of its radius: round its X axis, then its Y, then its Z, as its
    /// rotation turns them.
    /// </summary>
    [Fact]
    public void ASphereIsACircleRoundEachOfItsAxes()
    {
        var middle = new Vector3(1f, 2f, 3f);
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);

        List<GizmoSegment> lines = Drawn(gizmos =>
        {
            gizmos.Sphere(middle, Quaternion.Identity, 2f, Red, resolution: 8);
            gizmos.Sphere(middle, turn, 2f, Blue, resolution: 8);
        });

        Assert.Equal(48, lines.Count);
        Assert.All(lines, line => Assert.Equal(2f, Vector3.Distance(line.From, middle), 4));

        // Round X its points have the middle's X, round Y its Y, round Z its Z; and each starts where
        // Bevy's does, turned from the circle across X and Y by the shortest way: round X from up
        // its Y, round Y from back along -Z, round Z from up its Y.
        for (int axis = 0; axis < 3; axis++)
        {
            Assert.All(lines.Skip(axis * 8).Take(8), line => Assert.Equal(middle[axis], line.From[axis], 4));
        }

        AssertNear(middle + new Vector3(0f, 2f, 0f), lines[0].From);
        AssertNear(middle + new Vector3(0f, 0f, -2f), lines[8].From);
        AssertNear(middle + new Vector3(0f, 2f, 0f), lines[16].From);

        // Turned a quarter about Z, what went round X goes round Y.
        Assert.All(lines.Skip(24).Take(8), line => Assert.Equal(middle.Y, line.From.Y, 4));
        Assert.All(lines.Skip(40), line => Assert.Equal(middle.Z, line.From.Z, 4));
    }

    /// <summary>What one system draws in a schedule that draws gizmos, run once.</summary>
    private static List<GizmoSegment> Drawn(Action<Gizmos> draw)
    {
        using World world = World.Create();
        using var schedule = new Schedule(world) { DrawsGizmos = true };
        Exception? failed = null;
        schedule.SystemFailed = failure => failed = failure.Exception;
        schedule.Add("Draw", [world.Transform().Read()], context => draw(context.Gizmos));
        schedule.Run(0.1f);

        if (failed is not null)
        {
            throw failed;
        }

        List<GizmoSegment> lines = [];
        schedule.Drawn(lines);
        return lines;
    }
}
