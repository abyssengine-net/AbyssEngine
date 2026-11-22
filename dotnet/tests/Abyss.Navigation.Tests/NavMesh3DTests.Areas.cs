using System.Numerics;
using Abyss.Navigation;

namespace Abyss.Navigation.Tests;

/// <summary>
/// Areas and links on a navmesh: a floor that costs more gone around and one of an area a mask leaves
/// out not walked; a box of Not Walkable cut out of the floor; a triangle's floor of its area, and one
/// Not Walkable a wall; a gap a path crosses by a link both ways, or one way, and not without it; an
/// agent the crowd starts across the link told so, with its ends; and a bake with no links' count refused.
/// </summary>
public sealed partial class NavMesh3DTests
{
    /// <summary>The place of the first of the project's own areas.</summary>
    private const int Water = 2;

    /// <summary>
    /// A strip of water across most of a floor, a box of it: walked across near enough straight where it
    /// costs as little as the floor, gone around where it costs ten times as much, and gone around where
    /// the mask leaves it out, though it costs no more; its triangles drawn as water.
    /// </summary>
    [Fact]
    public void AnAreaThatCostsMoreIsGoneAroundAndOneTheMaskLeavesOutIsNotWalked()
    {
        var scene = new Scene().Floor(20f);
        byte[] baked = NavMesh3D.Bake([.. scene.Vertices], [.. scene.Triangles], [], [new NavMeshBakeVolume3D(new(0f, 0f, -1f), new(4f, 2f, 12f), Quaternion.Identity, Water)], [], new NavMeshBake3D());
        using NavMesh3D navmesh = NavMesh3D.Load(baked);

        Vector3 from = new(-8f, 0f, 0f);
        Vector3 to = new(8f, 0f, 0f);
        Assert.InRange(Length(navmesh.FindPath(from, to)), 16f, 16.5f);

        navmesh.SetAreaCosts([1f, 1f, 10f]);
        Assert.Contains(navmesh.FindPath(from, to).Corners, corner => corner.Z >= 4.9f);

        navmesh.SetAreaCosts([1f, 1f, 1f]);
        Assert.InRange(Length(navmesh.FindPath(from, to)), 16f, 16.5f);
        Assert.Contains(navmesh.FindPath(from, to, areaMask: 1).Corners, corner => corner.Z >= 4.9f);

        navmesh.Triangles(out byte[] areas);
        Assert.Contains((byte)Water, areas);
        Assert.Contains((byte)NavigationSettings.Walkable, areas);
    }

    /// <summary>A box of Not Walkable in the middle of a floor cuts it out, an agent's radius farther, and a path goes round it.</summary>
    [Fact]
    public void ANotWalkableBoxCutsTheFloorOut()
    {
        var scene = new Scene().Floor(20f);
        byte[] baked = NavMesh3D.Bake([.. scene.Vertices], [.. scene.Triangles], [], [new NavMeshBakeVolume3D(Vector3.Zero, new(4f, 2f, 4f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 4f), NavigationSettings.NotWalkable)], [], new NavMeshBake3D());
        using NavMesh3D navmesh = NavMesh3D.Load(baked);

        Vector3[] corners = navmesh.Triangles(out byte[] areas);
        Assert.DoesNotContain(NavigationSettings.NotWalkable, areas.Select(area => (int)area));
        for (int triangle = 0; triangle < corners.Length / 3; triangle++)
        {
            Vector3 middle = (corners[triangle * 3] + corners[(triangle * 3) + 1] + corners[(triangle * 3) + 2]) / 3f;
            Assert.False(MathF.Abs(middle.X) + MathF.Abs(middle.Z) < 2.5f, $"a triangle about {middle} is in the box, turned a quarter");
        }

        Assert.Contains(navmesh.FindPath(new(-8f, 0f, 0f), new(8f, 0f, 0f)).Corners, corner => MathF.Abs(corner.Z) >= 2.8f);
    }

    /// <summary>
    /// Each triangle's floor is of the area it was baked with: half a floor water, a mask of Walkable
    /// alone not reaching it; a strip of Not Walkable across the other half a wall nothing crosses.
    /// </summary>
    [Fact]
    public void ATrianglesFloorIsOfItsArea()
    {
        var scene = new Scene().Rect(-10f, 0f, -5f, 5f).Rect(0f, 10f, -5f, 5f);
        using NavMesh3D halves = NavMesh3D.Load(NavMesh3D.Bake([.. scene.Vertices], [.. scene.Triangles], [0, 0, Water, Water], [], [], new NavMeshBake3D()));
        halves.Triangles(out byte[] areas);
        Assert.Equal([NavigationSettings.Walkable, Water], areas.Distinct().Order().Select(area => (int)area));
        Assert.False(halves.FindPath(new(-8f, 0f, 0f), new(8f, 0f, 0f), areaMask: 1) is { Found: true, Partial: false });
        Assert.True(halves.FindPath(new(-8f, 0f, 0f), new(8f, 0f, 0f)) is { Found: true, Partial: false });

        var walled = new Scene().Rect(-10f, -1f, -5f, 5f).Rect(-1f, 1f, -5f, 5f).Rect(1f, 10f, -5f, 5f);
        using NavMesh3D wall = NavMesh3D.Load(NavMesh3D.Bake([.. walled.Vertices], [.. walled.Triangles], [0, 0, NavigationSettings.NotWalkable, NavigationSettings.NotWalkable, 0, 0], [], [], new NavMeshBake3D()));
        Assert.True(wall.FindPath(new(-8f, 0f, 0f), new(8f, 0f, 0f)).Partial);
    }

    /// <summary>
    /// Two floors two meters apart: a path between them ends short without a link, crosses one both
    /// ways, crosses one of one way only that way, and does not cross one of an area its mask leaves out.
    /// </summary>
    [Fact]
    public void ALinkJoinsFloorsAPathCannotWalkBetween()
    {
        var scene = new Scene().Rect(-8f, -1f, -3f, 3f).Rect(1f, 8f, -3f, 3f);
        Vector3 west = new(-6f, 0f, 0f);
        Vector3 east = new(6f, 0f, 0f);
        NavMesh3D Baked(params NavMeshBakeLink3D[] links) =>
            NavMesh3D.Load(NavMesh3D.Bake([.. scene.Vertices], [.. scene.Triangles], [], [], links, new NavMeshBake3D()));

        using (NavMesh3D apart = Baked())
        {
            Assert.True(apart.FindPath(west, east).Partial);
        }

        using (NavMesh3D both = Baked(new NavMeshBakeLink3D(new(-1.6f, 0f, 0f), new(1.6f, 0f, 0f), 0.5f)))
        {
            NavPath3D across = both.FindPath(west, east);
            Assert.False(across.Partial);
            Assert.Contains(across.Corners, corner => corner.X is > -2f and < -1f);
            Assert.Contains(across.Corners, corner => corner.X is > 1f and < 2f);
            Assert.False(both.FindPath(east, west).Partial);
        }

        using (NavMesh3D oneWay = Baked(new NavMeshBakeLink3D(new(-1.6f, 0f, 0f), new(1.6f, 0f, 0f), 0.5f, BothWays: false)))
        {
            Assert.False(oneWay.FindPath(west, east).Partial);
            Assert.True(oneWay.FindPath(east, west).Partial);
        }

        using NavMesh3D jumped = Baked(new NavMeshBakeLink3D(new(-1.6f, 0f, 0f), new(1.6f, 0f, 0f), 0.5f, Area: Water));
        Assert.False(jumped.FindPath(west, east).Partial);
        Assert.True(jumped.FindPath(west, east, areaMask: 1).Partial);
    }

    /// <summary>
    /// An agent sent across the gap is started across the link by the crowd, and says which link, from
    /// its start to its end; and stays there, the crowd moving it no farther, until it is put down.
    /// </summary>
    [Fact]
    public void AnAgentTheCrowdStartsAcrossALinkSaysSo()
    {
        var scene = new Scene().Rect(-8f, -1f, -3f, 3f).Rect(1f, 8f, -3f, 3f);
        using NavMesh3D navmesh = NavMesh3D.Load(NavMesh3D.Bake([.. scene.Vertices], [.. scene.Triangles], [], [], [new NavMeshBakeLink3D(new(-1.6f, 0f, 0f), new(1.6f, 0f, 0.5f), 0.5f, Id: 7)], new NavMeshBake3D()));
        int agent = navmesh.AddAgent(new(-6f, 0f, 0f), Walker(avoidance: 4));
        Assert.True(navmesh.MoveAgent(agent, new(6f, 0f, 0f)));

        Recast.AgentState state = default;
        state.Link = -1;
        for (int frame = 0; frame < 300 && state.Link < 0; frame++)
        {
            navmesh.Update(1f / 30f);
            Assert.True(navmesh.ReadAgent(agent, out state));
            Assert.True(state.Link < 0 || frame > 0, "not crossing before it walked");
        }

        Assert.Equal(7, state.Link);
        Assert.InRange(state.LinkStart.X, -2f, -1f);
        Assert.InRange(state.LinkEnd.X, 1f, 2f);
        Assert.InRange(state.LinkEnd.Z, 0.3f, 0.7f);

        // The crowd's own hop stopped: it stays where it was, on the link, until it is put down.
        Vector3 stopped = state.Position;
        for (int frame = 0; frame < 90; frame++)
        {
            navmesh.Update(1f / 30f);
        }

        Assert.True(navmesh.ReadAgent(agent, out state));
        Assert.Equal(7, state.Link);
        Assert.InRange(Vector3.Distance(state.Position, stopped), 0f, 0.001f);
        Assert.True(navmesh.PlaceAgent(agent, new(3f, 0f, 0.5f)));
        Assert.True(navmesh.ReadAgent(agent, out state));
        Assert.Equal((-1, 1), (state.Link, state.OnNavMesh));
    }

    /// <summary>How long a path is, corner to corner.</summary>
    private static float Length(NavPath3D path) =>
        path.Corners.Zip(path.Corners.Skip(1), Vector3.Distance).Sum();

    /// <summary>A bake whose data ends after its layers, with no links' count, is refused as cut short; with it, it loads.</summary>
    [Fact]
    public void ABakeWithNoLinksCountIsRefused()
    {
        byte[] baked = new Scene().Floor(20f).Box(new(-2f, 0f, -2f), new(2f, 1.6f, 2f)).Bake();
        Assert.Equal(0, BitConverter.ToInt32(baked, baked.Length - 4));
        Assert.Contains("links are cut short", Assert.ThrowsAny<Exception>(() => NavMesh3D.Load(baked.AsSpan(0, baked.Length - 4)).Dispose()).Message, StringComparison.Ordinal);
        using NavMesh3D navmesh = NavMesh3D.Load(baked);
        Assert.True(navmesh.FindPath(new(-8f, 0f, 0.5f), new(8f, 0f, 0.5f)) is { Found: true, Partial: false });
    }
}
