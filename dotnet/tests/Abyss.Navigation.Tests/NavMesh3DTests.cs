using System.Numerics;
using Abyss.Navigation;

namespace Abyss.Navigation.Tests;

/// <summary>
/// A navmesh baked from a scene's triangles and asked of: a path around a box on a floor, a straight
/// walk the box stops, the floor's closest point to one above it; a ramp walked where it is gentle and
/// not where it is steep; the triangles and edges to draw; and what cannot be baked or loaded said.
/// </summary>
public sealed partial class NavMesh3DTests
{
    /// <summary>A scene's triangles, put together face by face.</summary>
    private sealed class Scene
    {
        public List<Vector3> Vertices { get; } = [];

        public List<int> Triangles { get; } = [];

        /// <summary>A four-cornered face, its triangles turned to face <paramref name="outward"/>.</summary>
        public Scene Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            int at = Vertices.Count;
            Vertices.AddRange([a, b, c, d]);
            bool turned = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f;
            Triangles.AddRange(turned ? [at, at + 2, at + 1, at, at + 3, at + 2] : [at, at + 1, at + 2, at, at + 2, at + 3]);
            return this;
        }

        /// <summary>A floor from <paramref name="x0"/> to <paramref name="x1"/> along X and <paramref name="z0"/> to <paramref name="z1"/> along Z, at height <paramref name="y"/>, facing up.</summary>
        public Scene Rect(float x0, float x1, float z0, float z1, float y = 0f) =>
            Face(new(x0, y, z0), new(x1, y, z0), new(x1, y, z1), new(x0, y, z1), Vector3.UnitY);

        /// <summary>A floor, <paramref name="size"/> meters across, at height 0, facing up.</summary>
        public Scene Floor(float size)
        {
            float h = size / 2f;
            return Face(new(-h, 0f, -h), new(h, 0f, -h), new(h, 0f, h), new(-h, 0f, h), Vector3.UnitY);
        }

        /// <summary>A box from <paramref name="min"/> to <paramref name="max"/>, each face facing out.</summary>
        public Scene Box(Vector3 min, Vector3 max)
        {
            Vector3 Corner(int x, int y, int z) => new(x == 0 ? min.X : max.X, y == 0 ? min.Y : max.Y, z == 0 ? min.Z : max.Z);
            Face(Corner(0, 1, 0), Corner(1, 1, 0), Corner(1, 1, 1), Corner(0, 1, 1), Vector3.UnitY);
            Face(Corner(0, 0, 0), Corner(1, 0, 0), Corner(1, 0, 1), Corner(0, 0, 1), -Vector3.UnitY);
            Face(Corner(0, 0, 0), Corner(0, 1, 0), Corner(0, 1, 1), Corner(0, 0, 1), -Vector3.UnitX);
            Face(Corner(1, 0, 0), Corner(1, 1, 0), Corner(1, 1, 1), Corner(1, 0, 1), Vector3.UnitX);
            Face(Corner(0, 0, 0), Corner(1, 0, 0), Corner(1, 1, 0), Corner(0, 1, 0), -Vector3.UnitZ);
            return Face(Corner(0, 0, 1), Corner(1, 0, 1), Corner(1, 1, 1), Corner(0, 1, 1), Vector3.UnitZ);
        }

        /// <summary>A ramp four meters wide rising from the floor at <paramref name="foot"/> toward +X at <paramref name="degrees"/>, <paramref name="length"/> meters along.</summary>
        public Scene Ramp(Vector3 foot, float degrees, float length)
        {
            float run = length * MathF.Cos(degrees * MathF.PI / 180f);
            float rise = length * MathF.Sin(degrees * MathF.PI / 180f);
            Vector3 up = Vector3.Normalize(new Vector3(-rise, run, 0f));
            return Face(foot + new Vector3(0f, 0f, -2f), foot + new Vector3(run, rise, -2f), foot + new Vector3(run, rise, 2f), foot + new Vector3(0f, 0f, 2f), up);
        }

        /// <summary>
        /// A bowl <paramref name="size"/> meters across, a meter a face, its bottom at height 0 in the middle
        /// and its edges <paramref name="depth"/> above it halfway along each side.
        /// </summary>
        public Scene Bowl(int size, float depth)
        {
            float half = size / 2f;
            Vector3 At(int x, int z) => new(x - half, depth * (((x - half) * (x - half)) + ((z - half) * (z - half))) / (half * half), z - half);
            for (int z = 0; z < size; z++)
            {
                for (int x = 0; x < size; x++)
                {
                    Face(At(x, z), At(x + 1, z), At(x + 1, z + 1), At(x, z + 1), Vector3.UnitY);
                }
            }

            return this;
        }

        public byte[] Bake(NavMeshBake3D settings) => NavMesh3D.Bake([.. Vertices], [.. Triangles], settings);

        public byte[] Bake() => Bake(new NavMeshBake3D());
    }

    /// <summary>
    /// A path across a floor with a box in its way walks round the box, every corner clear of it by
    /// the agent's radius nearly; a straight walk stops at the box, short of it by the radius.
    /// </summary>
    [Fact]
    public void APathWalksRoundABoxAStraightWalkStopsAtIt()
    {
        byte[] baked = new Scene().Floor(20f).Box(new(-2f, 0f, -2f), new(2f, 1.6f, 2f)).Bake();
        using NavMesh3D navmesh = NavMesh3D.Load(baked);
        Assert.True(navmesh.Polygons > 2);

        NavPath3D path = navmesh.FindPath(new(-8f, 0f, 0.5f), new(8f, 0f, 0.5f));
        Assert.True(path.Found);
        Assert.False(path.Partial);
        Assert.True(path.Corners.Count > 2, "round the box, not through it");
        Assert.Equal(-8f, path.Corners[0].X, 1);
        Assert.Equal(8f, path.Corners[^1].X, 1);
        Assert.All(path.Corners, corner => Assert.False(MathF.Abs(corner.X) < 2.3f && MathF.Abs(corner.Z) < 2.3f, $"{corner} is in the box"));
        Assert.All(path.Corners, corner => Assert.InRange(corner.Y, -0.3f, 0.3f));

        Assert.True(navmesh.Raycast(new(-8f, 0f, 0f), new(8f, 0f, 0f), out Vector3 hit));
        Assert.InRange(hit.X, -2.9f, -2.2f);
        Assert.False(navmesh.Raycast(new(-8f, 0f, 6f), new(8f, 0f, 6f), out _), "clear of the box");
    }

    /// <summary>
    /// A point a meter above the floor finds the floor under it; one farther than the search reaches
    /// finds nothing, and a path from it is none.
    /// </summary>
    [Fact]
    public void TheClosestPointIsTheFloorUnderIt()
    {
        using NavMesh3D navmesh = NavMesh3D.Load(new Scene().Floor(20f).Bake());

        Assert.True(navmesh.ClosestPoint(new(3f, 1f, 3f), out Vector3 under));
        Assert.Equal(new Vector3(3f, 0f, 3f).X, under.X, 1);
        Assert.InRange(under.Y, -0.2f, 0.2f);
        Assert.Equal(3f, under.Z, 1);

        Assert.False(navmesh.ClosestPoint(new(3f, 30f, 3f), out _));
        Assert.False(navmesh.FindPath(new(3f, 30f, 3f), new(0f, 0f, 0f)).Found);
        navmesh.SearchExtents = new(2f, 40f, 2f);
        Assert.True(navmesh.ClosestPoint(new(3f, 30f, 3f), out _));
    }

    /// <summary>
    /// A navmesh follows a curved floor between its polygons' corners: the bottom of a bowl, which no
    /// corner is near, is found where it is within a short reach of it, and what is drawn goes down to it.
    /// </summary>
    [Fact]
    public void ANavmeshFollowsACurvedFloor()
    {
        using NavMesh3D navmesh = NavMesh3D.Load(new Scene().Bowl(32, 4f).Bake());
        navmesh.SearchExtents = new(0.5f, 0.5f, 0.5f);

        Assert.True(navmesh.ClosestPoint(new(0f, 0.1f, 0f), out Vector3 bottom), "nothing near the bottom");
        Assert.InRange(bottom.Y, 0f, 0.3f);
        Assert.True(navmesh.ClosestPoint(new(8f, 1.1f, 0f), out Vector3 side), "nothing near the side");
        Assert.InRange(side.Y, 1f, 1.3f);
        Assert.InRange(navmesh.Triangles().Min(corner => corner.Y), 0f, 0.3f);
    }

    /// <summary>A gentle ramp is walked up to its top; a steep one is not, and a path to its top ends short.</summary>
    [Theory]
    [InlineData(25f, true)]
    [InlineData(60f, false)]
    public void ARampIsWalkedAsItsSlopeAllows(float degrees, bool walked)
    {
        Scene scene = new Scene().Floor(30f).Ramp(new(0f, 0f, 0f), degrees, 4f);
        using NavMesh3D navmesh = NavMesh3D.Load(scene.Bake());
        float run = 4f * MathF.Cos(degrees * MathF.PI / 180f);
        float rise = 4f * MathF.Sin(degrees * MathF.PI / 180f);
        var top = new Vector3(run * 0.8f, rise * 0.8f, 0f);

        bool onIt = navmesh.ClosestPoint(top, out Vector3 found) && MathF.Abs(found.Y - top.Y) < 0.3f;
        Assert.Equal(walked, onIt);
    }

    /// <summary>What it is to draw: triangles three corners each, its outline and the edges inside two each.</summary>
    [Fact]
    public void ItsTrianglesAndEdgesAreThereToDraw()
    {
        using NavMesh3D navmesh = NavMesh3D.Load(new Scene().Floor(20f).Box(new(-2f, 0f, -2f), new(2f, 1.6f, 2f)).Bake());

        Vector3[] triangles = navmesh.Triangles();
        Assert.True(triangles.Length >= 6);
        Assert.Equal(0, triangles.Length % 3);
        Assert.Equal(0, navmesh.Outline().Length % 2);
        Assert.True(navmesh.Outline().Length >= 8, "the floor's edge and the box's");
        Assert.Equal(0, navmesh.InnerEdges().Length % 2);
        (Vector3 min, Vector3 max) = navmesh.Bounds;
        Assert.True(min.X < -9f && max.X > 9f);
    }

    /// <summary>
    /// Nothing walkable - a wall alone - is said as such; triangles that are not three corners each are
    /// refused; bytes that are no navmesh are said; and a navmesh let go of refuses to be asked.
    /// </summary>
    [Fact]
    public void WhatCannotBeBakedOrLoadedIsSaid()
    {
        Scene wall = new Scene().Face(new(0f, 0f, -5f), new(0f, 3f, -5f), new(0f, 3f, 5f), new(0f, 0f, 5f), Vector3.UnitX);
        InvalidOperationException nothing = Assert.Throws<InvalidOperationException>(() => wall.Bake());
        Assert.Contains("walkable", nothing.Message, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>(() => NavMesh3D.Bake([Vector3.Zero, Vector3.UnitX, Vector3.UnitZ], [0, 1], new NavMeshBake3D()));
        Assert.Throws<InvalidDataException>(() => NavMesh3D.Load([1, 2, 3, 4, 5, 6, 7, 8]));

        NavMesh3D navmesh = NavMesh3D.Load(new Scene().Floor(10f).Bake());
        navmesh.Dispose();
        Assert.Throws<ObjectDisposedException>(() => navmesh.FindPath(Vector3.Zero, Vector3.UnitX));
    }

    /// <summary>A larger agent keeps farther from the box: its path's corners stand off by its radius.</summary>
    [Fact]
    public void ALargerAgentKeepsFartherOff()
    {
        Scene scene = new Scene().Floor(24f).Box(new(-2f, 0f, -2f), new(2f, 1.6f, 2f));
        using NavMesh3D wide = NavMesh3D.Load(scene.Bake(new NavMeshBake3D { AgentRadius = 1.2f }));

        NavPath3D path = wide.FindPath(new(-9f, 0f, 0.5f), new(9f, 0f, 0.5f));
        Assert.True(path.Found);
        Assert.All(path.Corners, corner => Assert.False(MathF.Abs(corner.X) < 3f && MathF.Abs(corner.Z) < 3f, $"{corner} is within the radius of the box"));
    }

    /// <summary>
    /// A floor larger than a tile is many tiles, a path straight across them all; its outline is the
    /// floor's edge alone, the tiles' sides inside it no edge of it.
    /// </summary>
    [Fact]
    public void AFloorLargerThanATileIsTilesAPathCrossesStraight()
    {
        using NavMesh3D navmesh = NavMesh3D.Load(new Scene().Floor(120f).Bake());

        NavPath3D across = navmesh.FindPath(new(-55f, 0f, -55f), new(55f, 0f, 55f));
        Assert.False(across.Partial);

        // Straight: a corner where it crosses a tile's corner is on the line all the same.
        Vector3 from = across.Corners[0] with { Y = 0f };
        Vector3 way = Vector3.Normalize((across.Corners[^1] with { Y = 0f }) - from);
        Assert.All(across.Corners, corner => Assert.InRange(Vector3.Cross(way, (corner with { Y = 0f }) - from).Length(), 0f, 0.01f));
        Assert.InRange(navmesh.Polygons, 144, int.MaxValue);

        Vector3[] outline = navmesh.Outline();
        float around = 0f;
        for (int at = 0; at < outline.Length; at += 2)
        {
            around += Vector3.Distance(outline[at], outline[at + 1]);
        }

        // The floor less the agent's radius each side, a cell or so either way.
        Assert.InRange(around, 4f * 118.5f, 4f * 119.5f);
    }

    /// <summary>
    /// A box cut into the navmesh is gone around once its tiles are built again; taken out, the path is
    /// straight again. Turned a quarter, the same box blocks the other way.
    /// </summary>
    [Fact]
    public void AnObstacleCutIntoANavMeshIsGoneAroundAndTakenOutAgain()
    {
        using NavMesh3D navmesh = NavMesh3D.Load(new Scene().Floor(20f).Bake());
        Assert.Equal(2, navmesh.FindPath(new(-6f, 0f, 0f), new(6f, 0f, 0f)).Corners.Count);

        uint wall = navmesh.AddObstacle(cylinder: false, new(0f, 1f, 0f), new(0.5f, 1f, 4f), 0f);
        Assert.NotEqual(0u, wall);
        Settle(navmesh);
        NavPath3D around = navmesh.FindPath(new(-6f, 0f, 0f), new(6f, 0f, 0f));
        Assert.Contains(around.Corners, corner => MathF.Abs(corner.Z) >= 4f);
        Assert.Equal(2, navmesh.FindPath(new(0f, 0f, -6f), new(0f, 0f, -5f)).Corners.Count);

        Assert.True(navmesh.RemoveObstacle(wall));
        Settle(navmesh);
        Assert.Equal(2, navmesh.FindPath(new(-6f, 0f, 0f), new(6f, 0f, 0f)).Corners.Count);

        // A quarter turn about the up axis lays it along X: the way across Z is blocked instead.
        uint turned = navmesh.AddObstacle(cylinder: false, new(0f, 1f, 0f), new(0.5f, 1f, 4f), MathF.PI / 2f);
        Settle(navmesh);
        Assert.DoesNotContain(navmesh.FindPath(new(-6f, 0f, 0f), new(6f, 0f, 0f)).Corners, corner => MathF.Abs(corner.Z) >= 4f);
        Assert.Contains(navmesh.FindPath(new(0f, 0f, -6f), new(0f, 0f, 6f)).Corners, corner => MathF.Abs(corner.X) >= 4f);
        Assert.True(navmesh.RemoveObstacle(turned));

        uint post = navmesh.AddObstacle(cylinder: true, new(0f, 1f, 0f), new(2f, 1f, 2f), 0f);
        Settle(navmesh);
        Assert.Contains(navmesh.FindPath(new(-6f, 0f, 0f), new(6f, 0f, 0f)).Corners, corner => MathF.Abs(corner.Z) >= 2f);
        Assert.True(navmesh.RemoveObstacle(post));
    }

    /// <summary>An agent sent across the floor walks around the box on it to where it was sent, never through it.</summary>
    [Fact]
    public void AnAgentWalksAroundTheBoxToWhereItIsSent()
    {
        using NavMesh3D navmesh = NavMesh3D.Load(new Scene().Floor(20f).Box(new(-1f, 0f, -1f), new(1f, 2f, 1f)).Bake());
        int agent = navmesh.AddAgent(new(-6f, 0f, 0.2f), Walker(avoidance: 4));
        Assert.True(agent >= 0);
        Assert.True(navmesh.MoveAgent(agent, new(6f, 0f, 0.2f)));

        Recast.AgentState state = default;
        for (int frame = 0; frame < 600 && !(state.Position.X > 5.8f); frame++)
        {
            navmesh.Update(1f / 30f);
            Assert.True(navmesh.ReadAgent(agent, out state));
            Assert.False(MathF.Abs(state.Position.X) < 1.2f && MathF.Abs(state.Position.Z) < 1.2f, $"{state.Position} is in the box");
        }

        Assert.InRange(Vector3.Distance(state.Position, new(6f, 0f, 0.2f)), 0f, 0.3f);
        Assert.Equal((1, 0), (state.OnNavMesh, state.PathPending));
    }

    /// <summary>Two agents sent head on at each other pass, steering clear, never closer than a little short of their two radii.</summary>
    [Fact]
    public void TwoAgentsSentHeadOnPassEachOther()
    {
        using NavMesh3D navmesh = NavMesh3D.Load(new Scene().Floor(20f).Bake());
        int east = navmesh.AddAgent(new(-6f, 0f, 0f), Walker(avoidance: 4));
        int west = navmesh.AddAgent(new(6f, 0f, 0f), Walker(avoidance: 4));
        navmesh.MoveAgent(east, new(6f, 0f, 0f));
        navmesh.MoveAgent(west, new(-6f, 0f, 0f));

        float closest = float.MaxValue;
        Recast.AgentState a = default;
        Recast.AgentState b = default;
        for (int frame = 0; frame < 600 && !(a.Position.X > 5.5f && b.Position.X < -5.5f); frame++)
        {
            navmesh.Update(1f / 30f);
            navmesh.ReadAgent(east, out a);
            navmesh.ReadAgent(west, out b);
            closest = MathF.Min(closest, Vector3.Distance(a.Position, b.Position));
        }

        Assert.True(a.Position.X > 5.5f && b.Position.X < -5.5f, $"{a.Position} and {b.Position} did not pass");
        Assert.InRange(closest, 0.8f, float.MaxValue);
    }

    private static Recast.Agent Walker(int avoidance) => new()
    {
        Radius = 0.5f,
        Height = 2f,
        MaxSpeed = 3.5f,
        MaxAcceleration = 8f,
        SeparationWeight = 2f,
        Avoidance = avoidance,
        Areas = NavMesh3D.Flags(NavMesh3D.EveryArea),
    };

    /// <summary>Updates a navmesh until its tiles are built again as its obstacles now say.</summary>
    private static void Settle(NavMesh3D navmesh)
    {
        for (int at = 0; at < 64 && navmesh.Update(0f); at++)
        {
        }
    }
}
