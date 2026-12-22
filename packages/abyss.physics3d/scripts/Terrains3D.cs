using Abyss.Core;
using Abyss.Native;

namespace Abyss.Physics3D;

/// <remarks>
/// The grounds terrain colliders are made of; see <see cref="GroundOf"/>. A terrain's ground is the
/// engine's to keep (<see cref="WorldTerrains.Ground"/>): kept here by its version, which changes only
/// as the ground does, so a still terrain is asked one number a step and made a shape once.
/// </remarks>
internal sealed partial class PhysicsWorld3D
{
    private readonly Dictionary<ulong, (nint Made, ulong Version)> _grounds = [];
    private readonly HashSet<ulong> _groundsAsked = [];

    /// <summary>How many terrains' grounds Jolt holds for terrain colliders: one for each a collider asked for this step.</summary>
    internal int GroundCount => _grounds.Count;

    /// <summary>How many terrains' grounds were made shapes of their heights.</summary>
    internal int GroundsMade { get; private set; }

    /// <summary>
    /// The ground of the Terrain on <paramref name="entity"/> as Jolt holds it for its collider, and the
    /// version of the ground it is of: made the first step one asks for it, and again only as its
    /// version changes. Zero where the entity has no Terrain, or its file cannot be read, asked again
    /// the next step.
    /// </summary>
    internal (nint Made, ulong Version) GroundOf(World world, ulong entity)
    {
        _groundsAsked.Add(entity);
        bool held = _grounds.TryGetValue(entity, out (nint Made, ulong Version) kept);
        try
        {
            ulong version = world.Terrains.GroundVersion(entity);
            if (held && kept.Version == version)
            {
                return kept;
            }

            TerrainGround ground = world.Terrains.Ground(entity);
            nint made = Jolt.CreateHeights(ground);
            ForgetGround(entity, held, kept.Made);
            if (made != 0)
            {
                _grounds[entity] = (made, ground.Version);
                GroundsMade++;
            }

            return (made, ground.Version);
        }
        catch (AbyssException)
        {
            ForgetGround(entity, held, kept.Made);
            return (0, 0);
        }
    }

    /// <summary>The grounds no collider asked for this step let go of; a body made of one keeps what it was made of.</summary>
    private void ForgetGroundsUnasked()
    {
        foreach ((ulong entity, (nint made, _)) in _grounds)
        {
            if (!_groundsAsked.Contains(entity))
            {
                Jolt.DestroyMesh(made);
                _grounds.Remove(entity);
            }
        }

        _groundsAsked.Clear();
    }

    /// <summary>Lets go of every ground Jolt holds for terrain colliders.</summary>
    private void ForgetGrounds()
    {
        foreach ((nint made, _) in _grounds.Values)
        {
            Jolt.DestroyMesh(made);
        }

        _grounds.Clear();
        _groundsAsked.Clear();
    }

    /// <summary>The ground kept for <paramref name="entity"/>, where one is, let go of.</summary>
    private void ForgetGround(ulong entity, bool held, nint made)
    {
        if (held)
        {
            Jolt.DestroyMesh(made);
            _grounds.Remove(entity);
        }
    }
}
