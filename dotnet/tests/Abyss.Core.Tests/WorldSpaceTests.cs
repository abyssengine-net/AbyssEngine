using System.Numerics;
using System.Runtime.Intrinsics;

namespace Abyss.Core.Tests;

/// <summary>
/// Covers taking a world transform apart into a scale, a rotation and a position, which has to give
/// glam's numbers, so a game and the engine agree on how something is turned.
/// </summary>
/// <remarks>
/// The expected numbers are glam 0.32.1's own <c>Affine3A::to_scale_rotation_translation</c> of the
/// same matrices, printed to seven places.
/// </remarks>
public sealed class WorldSpaceTests
{
    private static readonly Quaternion Turned = Quaternion.CreateFromYawPitchRoll(0.4f, -0.3f, 0.2f);

    /// <summary>A scaled, turned and moved transform comes apart into what made it.</summary>
    [Fact]
    public void AScaledTurnedTransformComesApartIntoWhatMadeIt()
    {
        GlobalTransform placed = Placed(new Vector3(2f, 3f, 0.5f), Turned, new Vector3(1f, 2f, 3f));

        WorldSpace.Decompose(placed, out Vector3 scale, out Quaternion rotation, out Vector3 position);

        AssertNear(new Vector3(2f, 3f, 0.5f), scale);
        AssertNear(new Quaternion(-0.1261165f, 0.2100787f, 0.1262852f, 0.9612562f), rotation);
        Assert.Equal(new Vector3(1f, 2f, 3f), position);
        Assert.Equal(scale, WorldSpace.Scale(placed));
        Assert.Equal(rotation, WorldSpace.Rotation(placed));
        Assert.Equal(position, WorldSpace.Position(placed));
    }

    /// <summary>
    /// Mirrored on any axis, the minus is on X and the rotation makes up for it, as glam has them,
    /// and every point is where the transform puts it.
    /// </summary>
    [Theory]
    [InlineData(-2f, 1f, 1f, -2f, 1f, 1f, -0.1261165f, 0.2100787f, 0.1262852f, 0.9612562f)]
    [InlineData(1f, -2f, 1f, -1f, 2f, 1f, 0.2100787f, 0.1261165f, 0.9612562f, -0.1262852f)]
    [InlineData(-1f, -1f, -1f, -1f, 1f, 1f, 0.9612562f, 0.1262852f, -0.2100787f, 0.1261165f)]
    public void AMirrorPutsTheMinusOnX(
        float madeX, float madeY, float madeZ,
        float scaleX, float scaleY, float scaleZ,
        float x, float y, float z, float w)
    {
        GlobalTransform placed = Placed(new Vector3(madeX, madeY, madeZ), Turned, Vector3.Zero);

        WorldSpace.Decompose(placed, out Vector3 scale, out Quaternion rotation, out _);

        AssertNear(new Vector3(scaleX, scaleY, scaleZ), scale);
        AssertNear(new Quaternion(x, y, z, w), rotation);
        AssertPlacesTheSame(placed, scale, rotation);
    }

    /// <summary>
    /// Of a quaternion and its negative, which turn alike, the one read is the one glam picks, by
    /// glam's branches: between a quarter and a third of a turn the X or Y part comes out positive,
    /// where taking the largest part of the trace would make W positive.
    /// </summary>
    [Theory]
    [InlineData(0.9968650f, 0f, 0f, -0.0791209f, 0.9968651f, 0f, 0f, -0.0791209f)]
    [InlineData(0f, 0.9968650f, 0f, -0.0791209f, 0f, 0.9968651f, 0f, -0.0791209f)]
    [InlineData(0f, 0f, 0.9968650f, -0.0791209f, 0f, 0f, 0.9968651f, -0.0791209f)]
    [InlineData(0.1f, 0.2f, 0.3f, -0.9273618f, -0.1f, -0.2f, -0.3f, 0.9273619f)]
    [InlineData(-0.7833269f, 0f, 0f, 0.6216100f, 0.7833270f, 0f, 0f, -0.6216100f)]
    [InlineData(0f, -0.7833269f, 0f, 0.6216100f, 0f, 0.7833270f, 0f, -0.6216100f)]
    public void TheSignOfARotationIsGlams(float x, float y, float z, float w, float readX, float readY, float readZ, float readW)
    {
        GlobalTransform placed = Placed(Vector3.One, Quaternion.Normalize(new Quaternion(x, y, z, w)), Vector3.Zero);

        AssertNear(new Quaternion(readX, readY, readZ, readW), WorldSpace.Rotation(placed));
    }

    /// <summary>
    /// Flattened along one axis it is still turned, the flat axis taken as square to the others; with
    /// no size along two there is nothing to turn.
    /// </summary>
    [Fact]
    public void AFlattenedEntityIsStillTurned()
    {
        foreach (Vector3 flat in new[] { new Vector3(0f, 2f, 3f), new Vector3(2f, 0f, 3f), new Vector3(2f, 3f, 0f) })
        {
            GlobalTransform placed = Placed(flat, Turned, Vector3.Zero);

            AssertNear(flat, WorldSpace.Scale(placed));
            AssertNear(new Quaternion(-0.1261165f, 0.2100787f, 0.1262852f, 0.9612562f), WorldSpace.Rotation(placed));
        }

        Assert.Equal(Quaternion.Identity, WorldSpace.Rotation(Placed(new Vector3(0f, 0f, 3f), Turned, Vector3.Zero)));
        Assert.Equal(Quaternion.Identity, WorldSpace.Rotation(default));
        Assert.Equal(Vector3.Zero, WorldSpace.Scale(default));
    }

    /// <summary>
    /// A child put together with its parents by Bevy's own propagation reads as turned by both, as
    /// large as both and where both put it; under a mirrored parent, with the minus on X.
    /// </summary>
    [Fact]
    public void AChildReadsAsTurnedAndScaledByItsParents()
    {
        using var world = World.Create();
        ComponentType<Transform> transform = world.Transform();
        ComponentType<GlobalTransform> global = world.GlobalTransform();
        Archetype node = world.CreateArchetype(transform.Id, global.Id);
        Quaternion own = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.7f);

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(node, 4);
        Span<Transform> locals = batch.GetSpan<Transform>(0);
        locals[0] = Local(new Vector3(2f), Turned, new Vector3(10f, 0f, 0f));
        locals[1] = Local(Vector3.One, own, new Vector3(1f, 0f, 0f));
        locals[2] = Local(new Vector3(1f, -1f, 1f), Quaternion.Identity, Vector3.Zero);
        locals[3] = Local(Vector3.One, Quaternion.Identity, Vector3.Zero);
        ulong[] entities = batch.Entities.ToArray();
        world.Apply(commands);

        commands.SetParent(entities[1], entities[0]);
        commands.SetParent(entities[3], entities[2]);
        world.Apply(commands);
        Assert.True(world.RunBevyFrame());

        Dictionary<ulong, GlobalTransform> globals = Globals(world, global);

        WorldSpace.Decompose(globals[entities[1]], out Vector3 scale, out Quaternion rotation, out Vector3 position);
        AssertNear(new Vector3(2f), scale);
        AssertSameTurn(Turned * own, rotation);
        AssertNear(new Vector3(10f, 0f, 0f) + Vector3.Transform(new Vector3(2f, 0f, 0f), Turned), position);

        GlobalTransform mirrored = globals[entities[3]];
        AssertNear(new Vector3(-1f, 1f, 1f), WorldSpace.Scale(mirrored));
        AssertSameTurn(new Quaternion(0f, 0f, 1f, 0f), WorldSpace.Rotation(mirrored));
        AssertPlacesTheSame(mirrored, WorldSpace.Scale(mirrored), WorldSpace.Rotation(mirrored));
    }

    private static Transform Local(Vector3 scale, Quaternion rotation, Vector3 position) => new()
    {
        Rotation = Vector128.Create(rotation.X, rotation.Y, rotation.Z, rotation.W),
        TranslationX = position.X,
        TranslationY = position.Y,
        TranslationZ = position.Z,
        ScaleX = scale.X,
        ScaleY = scale.Y,
        ScaleZ = scale.Z,
    };

    /// <summary>A world transform as Bevy composes one: scaled, then turned, then moved.</summary>
    private static GlobalTransform Placed(Vector3 scale, Quaternion rotation, Vector3 position) => new()
    {
        AxisX = Vector3.Transform(Vector3.UnitX * scale.X, rotation).AsVector128(),
        AxisY = Vector3.Transform(Vector3.UnitY * scale.Y, rotation).AsVector128(),
        AxisZ = Vector3.Transform(Vector3.UnitZ * scale.Z, rotation).AsVector128(),
        Translation = position.AsVector128(),
    };

    private static Dictionary<ulong, GlobalTransform> Globals(World world, ComponentType<GlobalTransform> global)
    {
        using Query query = world.CreateQuery(global.Read());
        using ChunkCollection chunks = query.Resolve();

        Dictionary<ulong, GlobalTransform> result = [];
        foreach (Chunk chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<GlobalTransform> values = chunk.GetReadOnlySpan<GlobalTransform>(0);
            for (int i = 0; i < entities.Length; i++)
            {
                result[entities[i]] = values[i];
            }
        }

        return result;
    }

    /// <summary>Scaling, turning and moving by what was read puts each axis where the transform has it.</summary>
    private static void AssertPlacesTheSame(GlobalTransform placed, Vector3 scale, Quaternion rotation)
    {
        GlobalTransform again = Placed(scale, rotation, placed.Translation.AsVector3());

        AssertNear(placed.AxisX.AsVector3(), again.AxisX.AsVector3());
        AssertNear(placed.AxisY.AsVector3(), again.AxisY.AsVector3());
        AssertNear(placed.AxisZ.AsVector3(), again.AxisZ.AsVector3());
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-5f, $"Expected {expected}, got {actual}.");

    /// <summary>The same quaternion, sign included.</summary>
    private static void AssertNear(Quaternion expected, Quaternion actual) =>
        Assert.True(Vector4.Distance(Of(expected), Of(actual)) < 1e-5f, $"Expected {expected}, got {actual}.");

    /// <summary>The same turn, which a quaternion and its negative both are.</summary>
    private static void AssertSameTurn(Quaternion expected, Quaternion actual) =>
        Assert.True(MathF.Abs(Quaternion.Dot(expected, actual)) > 1f - 1e-5f, $"Expected {expected}, got {actual}.");

    private static Vector4 Of(Quaternion quaternion) => new(quaternion.X, quaternion.Y, quaternion.Z, quaternion.W);
}
