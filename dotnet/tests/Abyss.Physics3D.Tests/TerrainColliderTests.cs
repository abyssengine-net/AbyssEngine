using System.Globalization;
using System.Numerics;
using System.Reflection;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Physics3D.Tests;

/// <summary>
/// Terrain Collider 3D: a crate resting on a terrain's hills where its entity puts them, and passing up
/// through its underside; a ray meeting it at its height; a character walking up a gentle slope of it
/// and not a steep one; its ground made again only as its file changes; one on a Kinematic body met,
/// on a Dynamic body not; what the Inspector says; a joint held to it; and its triangles given to a
/// navmesh's bake.
/// </summary>
public sealed partial class Physics3DTests
{
    /// <summary>How many samples a side each test's terrain has: the fewest a terrain has.</summary>
    private const int Samples = 129;

    /// <summary>The world's handle, which the engine's own terrain writer is reached through.</summary>
    private static readonly PropertyInfo HandleOf = typeof(World).GetProperty("CheckedHandle", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>
    /// A crate dropped on a hill's top rests on it, where its entity's place and scale put it, and so does
    /// one dropped in a hollow; one thrown up from under it passes through and lands on it, the ground
    /// meeting things from above alone. The ground is made a shape once.
    /// </summary>
    [Fact]
    public void ACrateRestsOnATerrainsHillsWhereItsEntityPutsThem()
    {
        ulong terrain = Terrain(new Vector3(10f, 2f, -5f), new Vector3(64f, 8f, 64f), Hills, new Vector3(1f, 1.5f, 1f));
        ulong top = Crate(new Vector3(10f, 16f, -5f));
        ulong hollow = Crate(new Vector3(10f + 16f, 8f, -5f));
        ulong thrown = Crate(new Vector3(10f - 16f, -1f, -5f));
        Write(thrown, Body(thrown) with { LinearVelocity = new Vector3(0f, 12f, 0f) });

        Run(30);
        Assert.True(Y(thrown) > 2f + 1f, $"up through the ground: {Y(thrown)}");

        Run(150);
        Assert.Equal(2f + 12f + 0.32f, Y(top), 0.03f);
        Assert.Equal(2f, _world.Terrains.HeightAt(terrain, Translation(hollow)), 0.001f);
        Assert.Equal(HighestUnder(terrain, hollow) + 0.32f, Y(hollow), 0.01f);
        Assert.Equal(HighestUnder(terrain, thrown) + 0.32f, Y(thrown), 0.01f);
        Assert.Equal((1, 1), (_physics.Bodies.GroundsMade, _physics.Bodies.GroundCount));
    }

    /// <summary>A ray down meets a terrain at its height, within a centimeter, and says its entity.</summary>
    [Fact]
    public void ARayDownMeetsATerrainAtItsHeight()
    {
        ulong terrain = Terrain(new Vector3(0f, -1f, 0f), new Vector3(64f, 8f, 64f), Hills);
        Run(1);

        foreach (Vector3 over in (Vector3[])[new(0f, 20f, 0f), new(7.3f, 20f, -11.9f), new(-30f, 20f, 25.4f), new(15.1f, 20f, 15.1f)])
        {
            RaycastHit3D hit = Assert.IsType<RaycastHit3D>(_physics.Raycast(over, -Vector3.UnitY));
            Assert.Equal((terrain, terrain), (hit.Entity, hit.Collider));
            Assert.Equal(_world.Terrains.HeightAt(terrain, over), hit.Point.Y, 0.011f);
            Assert.True(hit.Normal.Y > 0f, $"facing up at {over}");
        }
    }

    /// <summary>
    /// A character walks up a terrain's slope no steeper than its Slope Limit, and goes no higher up a
    /// slope too steep.
    /// </summary>
    [Fact]
    public void ACharacterWalksUpAGentleSlopeOfATerrainButNotASteepOne()
    {
        Terrain(Vector3.Zero, new Vector3(32f, 16f, 32f), Ramp(20f, 16f));
        Terrain(new Vector3(0f, 0f, 40f), new Vector3(32f, 16f, 32f), Ramp(60f, 16f));
        ulong walking = Character(new Vector3(-12f, Standing, 0f));
        ulong stopped = Character(new Vector3(-12f, Standing, 40f));
        Run(10);
        Write(walking, Body(walking) with { LinearVelocity = new Vector3(2f, 0f, 0f) });
        Write(stopped, Body(stopped) with { LinearVelocity = new Vector3(2f, 0f, 0f) });

        float highest = 0f;
        for (int step = 0; step < 240; step++)
        {
            Run(1);
            highest = MathF.Max(highest, Y(stopped));
        }

        // Up 4 meters of a slope of 20 degrees: 1.46 higher.
        Assert.True(X(walking) > -4.5f, $"along the gentle slope: {X(walking)}");
        Assert.True(Y(walking) > Standing + 1.2f, $"up the gentle slope: {Y(walking)}");
        Assert.True(highest < Standing + 0.3f, $"up the steep slope: {highest}");
    }

    /// <summary>
    /// A terrain's ground held anew, lower, is met as it now is from the next step: a crate on it falls
    /// to it, and the ground is made again once, and not again while it stays.
    /// </summary>
    [Fact]
    public void ATerrainsGroundIsMadeAgainOnlyAsItChanges()
    {
        AssetGuid file = NewFile();
        ulong terrain = Terrain(Vector3.Zero, new Vector3(32f, 8f, 32f), (_, _) => 0.5f, file: file);
        ulong crate = Crate(new Vector3(0f, 6f, 0f));
        Run(120);
        Assert.Equal(4.32f, Y(crate), 0.03f);
        Assert.Equal(1, _physics.Bodies.GroundsMade);

        HoldTerrain(file, (_, _) => 0.25f);
        Run(120);
        Assert.Equal(2.32f, Y(crate), 0.03f);
        Run(10);
        Assert.Equal(2, _physics.Bodies.GroundsMade);
        Assert.Equal(2f, _world.Terrains.HeightAt(terrain, Vector3.Zero), 0.001f);
    }

    /// <summary>
    /// A terrain collider on a Kinematic body is met; on a Dynamic body it meets nothing, and no ground
    /// is made of it; the Inspector says so, and that one whose entity has no Terrain meets nothing.
    /// </summary>
    [Fact]
    public void ATerrainColliderOnADynamicBodyMeetsNothing()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DNotes());
        ulong carried = Terrain(Vector3.Zero, new Vector3(16f, 8f, 16f), (_, _) => 0.5f);
        _world.AddComponent(carried, _rigidbody.Id);
        Write(carried, new Rigidbody3D { Type = BodyType3D.Kinematic });
        ulong thrown = Terrain(new Vector3(40f, 0f, 0f), new Vector3(16f, 8f, 16f), (_, _) => 0.5f);
        _world.AddComponent(thrown, _rigidbody.Id);
        Write(thrown, new Rigidbody3D { Type = BodyType3D.Dynamic, GravityScale = 0f });
        ulong bare = Spawn(new Vector3(-40f, 0f, 0f), (_terrainCollider, new TerrainCollider3D()));
        ulong held = Crate(new Vector3(0f, 6f, 0f));
        ulong fallen = Crate(new Vector3(40f, 6f, 0f));

        Run(120);
        Assert.Equal(4.32f, Y(held), 0.03f);
        Assert.True(Y(fallen) < 0f, $"through the Dynamic body's ground: {Y(fallen)}");
        Assert.Equal(1, _physics.Bodies.GroundCount);

        Assert.Equal("", _world.NoteInEditor(carried, _terrainCollider.Id));
        Assert.Contains("Dynamic", _world.NoteInEditor(thrown, _terrainCollider.Id));
        Assert.Contains("no Terrain", _world.NoteInEditor(bare, _terrainCollider.Id));
    }

    /// <summary>A joint whose Connected Body is a terrain holds to its ground, as to any ground, and the Inspector says nothing of it.</summary>
    [Fact]
    public void AJointToATerrainHoldsToItsGround()
    {
        ulong terrain = Terrain(Vector3.Zero, new Vector3(16f, 8f, 16f), (_, _) => 0.25f);
        ComponentType<BallJoint3D> ball = _world.Component<BallJoint3D>();
        ulong crate = Crate(new Vector3(0f, 6f, 0f));
        Join(crate, ball, new BallJoint3D { ConnectedBody = new EntityRef(terrain) });
        Run(60);
        Assert.Equal(1, _physics.Bodies.JointCount);
        Assert.Equal(6f, Y(crate), 0.05f);

        using var editing = new Schedule(_world);
        editing.AddPlugin(new Joints3DEditing());
        Assert.Equal("", _world.NoteInEditor(crate, ball.Id));
    }

    /// <summary>
    /// A terrain collider is given to a navmesh's bake as two triangles a cell, every one facing up,
    /// where its entity puts them; one on a Kinematic body is left out.
    /// </summary>
    [Fact]
    public void ATerrainIsGivenAsItsTrianglesToANavmesh()
    {
        using var editing = new Schedule(_world);
        editing.AddPlugin(new Colliders3DGeometry());
        ulong ground = Terrain(new Vector3(5f, 1f, 0f), new Vector3(64f, 8f, 64f), Hills);
        ulong moving = Terrain(new Vector3(100f, 0f, 0f), new Vector3(64f, 8f, 64f), Hills);
        _world.AddComponent(moving, _rigidbody.Id);
        Write(moving, new Rigidbody3D { Type = BodyType3D.Kinematic });

        MeshGeometry still = _world.Services.Get<IStaticGeometry3D>().StaticGeometry(_world, [ground, moving]);
        Assert.Equal((Samples - 1) * (Samples - 1) * 2, still.Triangles);
        Assert.Equal((-27f, 37f), (still.Positions.Min(point => point.X), still.Positions.Max(point => point.X)), new Within(1e-4f));
        Assert.Equal(9f, still.Positions.Max(point => point.Y), 3);
        for (int at = 0; at < still.Indices.Length; at += 3)
        {
            Vector3 a = still.Positions[still.Indices[at]];
            Vector3 up = Vector3.Cross(still.Positions[still.Indices[at + 1]] - a, still.Positions[still.Indices[at + 2]] - a);
            Assert.True(up.Y > 0f, $"triangle {at / 3} faces up");
        }
    }

    /// <summary>Hills every half of the way across, highest in the middle, lowest a quarter of the way from it along X or Z, smooth everywhere.</summary>
    private static float Hills(int i, int j) =>
        0.5f + (0.5f * MathF.Cos(2f * MathF.PI * (i - 64) / 64f) * MathF.Cos(2f * MathF.PI * (j - 64) / 64f));

    /// <summary>
    /// Flat ground at its lowest from -X to a quarter of the way along, then up at
    /// <paramref name="degrees"/>, on a terrain 32 wide and <paramref name="high"/> high.
    /// </summary>
    private static Func<int, int, float> Ramp(float degrees, float high) =>
        (i, _) => Math.Clamp((i - 32) * (32f / (Samples - 1)) * MathF.Tan(degrees * MathF.PI / 180f) / high, 0f, 1f);

    /// <summary>
    /// The highest ground of <paramref name="terrain"/> under a corner of <paramref name="crate"/>: what
    /// it rests on in a hollow, which rises from its middle to its corners.
    /// </summary>
    private float HighestUnder(ulong terrain, ulong crate)
    {
        float half = CrateBox.Size.X / 2f;
        Vector3 middle = Translation(crate);
        return ((Vector3[])[new(-half, 0f, -half), new(half, 0f, -half), new(-half, 0f, half), new(half, 0f, half)])
            .Max(corner => _world.Terrains.HeightAt(terrain, middle + corner));
    }

    /// <summary>A file's identity no other test's has.</summary>
    private static AssetGuid NewFile() => AssetGuid.FromHalves((ulong)Random.Shared.NextInt64(1, long.MaxValue), (ulong)Random.Shared.NextInt64(1, long.MaxValue));

    /// <summary>
    /// An entity <paramref name="at"/>, scaled by <paramref name="scale"/>, with a Terrain
    /// <paramref name="size"/> wide, high and long and a Terrain Collider 3D: its heights those
    /// <paramref name="height"/> gives each sample, held as what <paramref name="file"/> holds.
    /// </summary>
    private ulong Terrain(Vector3 at, Vector3 size, Func<int, int, float> height, Vector3? scale = null, AssetGuid? file = null)
    {
        AssetGuid named = file ?? NewFile();
        HoldTerrain(named, height);
        Vector3 scaled = scale ?? Vector3.One;
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse($$"""
            { "abyssScene": 1, "assets": [], "entities": [
              { "name": "Terrain", "transform": {
                  "translation.x": {{F(at.X)}}, "translation.y": {{F(at.Y)}}, "translation.z": {{F(at.Z)}},
                  "scale.x": {{F(scaled.X)}}, "scale.y": {{F(scaled.Y)}}, "scale.z": {{F(scaled.Z)}} },
                "components": {
                  "Terrain": { "size.x": {{F(size.X)}}, "size.y": {{F(size.Y)}}, "size.z": {{F(size.Z)}}, "data": { "file": "Ground.abyterrain", "guid": "{{named}}" } },
                  "TerrainCollider3D": {} } }
            ] }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        _world.RunBevyFrame();
        return Assert.Single(loaded.Entities);
    }

    /// <summary>
    /// Hands the world a terrain's file of 129 heights a side, those <paramref name="height"/> gives each
    /// sample along X and Z, 0 for its lowest ground to 1 for its highest, as what <paramref name="file"/>
    /// holds: made by the engine's own writer, from a flat terrain's, and held as the editor holds a file
    /// it writes.
    /// </summary>
    private unsafe void HoldTerrain(AssetGuid file, Func<int, int, float> height)
    {
        ushort[] heights = new ushort[Samples * Samples];
        for (int j = 0; j < Samples; j++)
        {
            for (int i = 0; i < Samples; i++)
            {
                heights[(j * Samples) + i] = (ushort)MathF.Round(Math.Clamp(height(i, j), 0f, 1f) * ushort.MaxValue);
            }
        }

        SceneLoad flat = SceneFile.Apply(_world, SceneJson.Parse("""
            { "abyssScene": 1, "assets": [], "entities": [ { "name": "Flat", "transform": {}, "components": { "Terrain": {} } } ] }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        ulong maker = Assert.Single(flat.Entities);
        nint handle = (nint)HandleOf.GetValue(_world)!;
        byte* made;
        ulong length;
        fixed (ushort* first = heights)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_terrains_with_heights(handle, maker, (byte*)first, (ulong)(heights.Length * sizeof(ushort)), 1, &made, &length));
        }

        byte[] bytes = new ReadOnlySpan<byte>(made, checked((int)length)).ToArray();
        fixed (byte* first = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_terrains_hold(handle, file.Low, file.High, first, (ulong)bytes.Length));
        }

        CommandBuffer commands = _world.CreateCommandBuffer();
        commands.Despawn(maker);
        _world.Apply(commands);
    }

    private static string F(float value) => value.ToString("R", CultureInfo.InvariantCulture);
}
