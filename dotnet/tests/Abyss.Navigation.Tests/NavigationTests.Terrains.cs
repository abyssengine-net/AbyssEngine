using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Navigation.Tests;

/// <summary>
/// Terrains baked from what is drawn: a surface on a Terrain baked from its ground, the navmesh on it
/// over its hills and in its hollows, and an agent sent across walking over them on it; a terrain's
/// triangles baked no finer than the cells the scene is sampled in.
/// </summary>
public sealed partial class NavigationTests
{
    /// <summary>How many samples a side each test's terrain has: the fewest a terrain has.</summary>
    private const int Samples = 129;

    /// <summary>
    /// How far, in meters, the navmesh may be above the ground, each a cell's height of a twelfth of a meter
    /// with the default cells: up to one of rounding up as the scene is sampled, a cell's rise across the
    /// steepest of the hills (0.07), one its surface may stray from the heights sampled, and one Recast
    /// lifts its detail by.
    /// </summary>
    private const float GroundError = 0.32f;

    /// <summary>The world's handle, which the engine's own terrain writer is reached through.</summary>
    private static readonly PropertyInfo HandleOf = typeof(World).GetProperty("CheckedHandle", BindingFlags.Instance | BindingFlags.NonPublic)!;

    /// <summary>
    /// A surface on a Terrain bakes its hills, the navmesh on the ground wherever it is asked, in a hollow
    /// as on a top; an agent sent from one side to the other walks over them on the ground to where it
    /// was sent.
    /// </summary>
    [Fact]
    public void ATerrainIsBakedFromItsGroundAndAnAgentWalksOverItsHills()
    {
        ulong terrain = Terrain(new Vector3(0f, 1f, 0f), new Vector3(64f, 4f, 64f));
        NavMeshSurface3D surface = Surface(terrain, new NavMeshSurface3D());
        Assert.True(NavigationEditing.Bake(_world, terrain, ref surface));
        Put(terrain, surface);
        Run();

        Navigation3D navigation = _world.Navigation3D();
        foreach (Vector3 over in (Vector3[])[new(0f, 0f, 0f), new(16f, 0f, 0f), new(8f, 0f, -8f), new(-20.5f, 0f, 13.25f)])
        {
            float ground = _world.Terrains.HeightAt(terrain, over);
            Assert.True(navigation.ClosestPoint(over with { Y = ground + 0.5f }, out Vector3 closest), $"no navmesh over {over}");
            Assert.Equal((over.X, over.Z), (closest.X, closest.Z));
            Assert.True(MathF.Abs(closest.Y - ground) < GroundError, $"the navmesh over {over} is at {closest.Y}, the ground at {ground}");
        }

        Assert.True(navigation.ClosestPoint(new Vector3(0f, 6f, 0f), out Vector3 top));
        Assert.Equal(5f, top.Y, 0.1f);

        (Schedule playing, _) = Playing();
        using (playing)
        {
            ulong walker = Agent("Walker", new Vector3(-24f, 2f, 0.5f), new NavMeshAgent3D { Destination = new Vector3(24f, 0f, 0.5f), HasDestination = true });
            float highest = float.MinValue;
            bool arrived = Play(playing, 1800, () =>
            {
                Vector3 at = Where(walker);
                Assert.True(navigation.ClosestPoint(at, out Vector3 on), $"off the navmesh at {at}");
                Assert.Equal(on.Y, at.Y, 0.1f);
                float ground = _world.Terrains.HeightAt(terrain, at);
                Assert.True(MathF.Abs(at.Y - ground) < GroundError, $"walking at {at}, the ground at {ground}");
                highest = MathF.Max(highest, at.Y);
                return AgentOf(walker).Arrived;
            });
            Assert.True(arrived, $"at {Where(walker)}, {AgentOf(walker).RemainingDistance} to go, on navmesh {AgentOf(walker).OnNavMesh}");

            Vector3 end = Where(walker);
            Assert.InRange(Vector2.Distance(new Vector2(end.X, end.Z), new Vector2(24f, 0.5f)), 0f, 0.35f);
            Assert.True(highest > 3.5f, $"over the hills: {highest}");
        }
    }

    /// <summary>
    /// A terrain's triangles are baked as many samples apart as fit in a cell along X and Z, a power of
    /// two, where its entity's scale puts them, and every sample apart where they are wider apart than one.
    /// </summary>
    [Fact]
    public void ATerrainIsBakedNoFinerThanItsCells()
    {
        ulong terrain = Terrain(Vector3.Zero, new Vector3(16f, 4f, 32f));
        TerrainGround ground = _world.Terrains.Ground(terrain);
        GlobalTransform placed = default;
        _world.ReadComponent(terrain, _world.GlobalTransform().Id, MemoryMarshal.AsBytes(new Span<GlobalTransform>(ref placed)));

        // Samples an eighth of a meter apart along X, a quarter along Z, which decides.
        Assert.Equal(4, NavigationEditing.Step(ground, placed, 1f));
        Assert.Equal(2, NavigationEditing.Step(ground, placed, 0.5f));
        Assert.Equal(1, NavigationEditing.Step(ground, placed, 0.3f));
        Assert.Equal(1, NavigationEditing.Step(ground, placed, 0.05f));
        Assert.Equal(64, NavigationEditing.Step(ground, placed, 1000f));

        placed.AxisX *= 2f;
        placed.AxisZ *= 2f;
        Assert.Equal(2, NavigationEditing.Step(ground, placed, 1f));
    }

    /// <summary>Hills every half of the way across, highest in the middle, lowest a quarter of the way from it along X or Z.</summary>
    private static float Hills(int i, int j) =>
        0.5f + (0.5f * MathF.Cos(2f * MathF.PI * (i - 64) / 64f) * MathF.Cos(2f * MathF.PI * (j - 64) / 64f));

    /// <summary>
    /// An entity of the scene <paramref name="at"/> with a Terrain <paramref name="size"/> wide, high and
    /// long, its heights <see cref="Hills"/>: its file held as the editor holds one it writes.
    /// </summary>
    private unsafe ulong Terrain(Vector3 at, Vector3 size)
    {
        AssetGuid file = AssetGuid.FromHalves((ulong)Random.Shared.NextInt64(1, long.MaxValue), (ulong)Random.Shared.NextInt64(1, long.MaxValue));
        ushort[] heights = new ushort[Samples * Samples];
        for (int j = 0; j < Samples; j++)
        {
            for (int i = 0; i < Samples; i++)
            {
                heights[(j * Samples) + i] = (ushort)MathF.Round(Hills(i, j) * ushort.MaxValue);
            }
        }

        // Made by the engine's own writer, from a flat terrain's file.
        SceneLoad flat = SceneFile.Apply(_world, SceneJson.Parse("""
            { "abyssScene": 1, "assets": [], "entities": [ { "name": "Flat", "transform": {}, "components": { "Terrain": {} } } ] }
            """));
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

        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse($$"""
            { "abyssScene": 1, "assets": [], "entities": [
              { "name": "Terrain", "transform": { "translation.x": {{F(at.X)}}, "translation.y": {{F(at.Y)}}, "translation.z": {{F(at.Z)}} },
                "components": { "Terrain": { "size.x": {{F(size.X)}}, "size.y": {{F(size.Y)}}, "size.z": {{F(size.Z)}}, "data": { "file": "Ground.abyterrain", "guid": "{{file}}" } } } }
            ] }
            """), _scene);
        _world.RunBevyFrame();
        return Assert.Single(loaded.Entities);
    }

    private static string F(float value) => value.ToString("R", CultureInfo.InvariantCulture);
}
