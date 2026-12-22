using System.Numerics;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>The kinds of shape a collider is made into.</summary>
internal enum ShapeKind3D
{
    Box,
    Sphere,
    Capsule,

    /// <summary>An upright cylinder: its radius, and half its height along its own Y.</summary>
    Cylinder,

    /// <summary>A mesh's triangles.</summary>
    Mesh,

    /// <summary>A mesh's hull.</summary>
    Hull,

    /// <summary>A terrain's ground: Jolt's height field of its heights.</summary>
    Terrain,
}

/// <summary>
/// One shape of a body, in its body's own units - scaled, turned and moved to where its collider is
/// on the body - and what it is made of: a box's half sizes, a sphere's radius, a capsule's radius and
/// half the length of its middle, along its own Y, a cylinder's radius and half its height along its
/// own Y, a mesh's scale, a flip among it. Two say the same where every number does, so a body's
/// shapes are made again only where something about them changed.
/// </summary>
internal sealed record ShapeSpec3D(ShapeKind3D Kind, Vector3 Size, Vector3 Position, Quaternion Rotation, bool Sensor, AssetGuid Material)
{
    /// <summary>The mesh of a mesh's triangles or hull, or of a terrain's ground, as Jolt holds it; zero for any other shape.</summary>
    public nint Mesh { get; init; }

    /// <summary>
    /// Which mesh a mesh's triangles or hull are of, and the revision of its data they were made at, or
    /// which entity a terrain's ground is of, and the version of its ground: what tells one from another
    /// where Jolt's mesh of new data is made where an old one was let go of, at the same address. None
    /// for any other shape.
    /// </summary>
    public (ulong Mesh, ulong Revision) MeshMade { get; init; }

    /// <summary>The entity of the collider it is made of: its body's own, or one under it.</summary>
    public ulong Collider { get; init; }

    /// <summary>How it holds against sliding, resolved from its material as the step makes it.</summary>
    public float Friction { get; init; }

    /// <summary>How it bounces, resolved from its material as the step makes it.</summary>
    public float Restitution { get; init; }

    /// <summary>The layer its collider's entity is on, as the step makes it.</summary>
    public int Layer { get; init; }

    /// <summary>How heavy it is for its size, in kilograms a cubic meter: its collider's Density.</summary>
    public float Density { get; init; } = 1f;

    /// <summary>
    /// Turned by <paramref name="rotation"/> and moved by <paramref name="offset"/>: a shape in its
    /// collider's units put where that collider is in its body's.
    /// </summary>
    public ShapeSpec3D Placed(Quaternion rotation, Vector3 offset) =>
        rotation.IsIdentity && offset == Vector3.Zero
            ? this
            : this with { Position = Vector3.Transform(Position, rotation) + offset, Rotation = Quaternion.Normalize(rotation * Rotation) };

    /// <summary>The part Jolt is told of, its body's.</summary>
    public Jolt.Part Part() => new(
        Kind switch
        {
            ShapeKind3D.Sphere => Jolt.PartKind.Sphere,
            ShapeKind3D.Capsule => Jolt.PartKind.Capsule,
            ShapeKind3D.Cylinder => Jolt.PartKind.Cylinder,
            ShapeKind3D.Mesh => Jolt.PartKind.Mesh,
            ShapeKind3D.Hull => Jolt.PartKind.Hull,
            ShapeKind3D.Terrain => Jolt.PartKind.Heights,
            _ => Jolt.PartKind.Box,
        },
        Size,
        Position,
        Rotation,
        Density,
        Friction,
        Restitution,
        (uint)Layer,
        Collider,
        Mesh);
}

/// <summary>
/// Where an entity's own axes and its middle land in another entity's units: its parent's, as its
/// Transform puts them, or its body's. Each axis is turned and scaled as the entity is.
/// </summary>
internal readonly record struct Frame3D(Vector3 X, Vector3 Y, Vector3 Z, Vector3 Origin)
{
    /// <summary>Nothing moved: an entity in its own units.</summary>
    public static Frame3D Identity => new(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);

    /// <summary>Scaled along each axis and nothing else: a body's own units in the units its shapes are made in.</summary>
    public static Frame3D Scaled(Vector3 scale) => new(Vector3.UnitX * scale.X, Vector3.UnitY * scale.Y, Vector3.UnitZ * scale.Z, Vector3.Zero);

    /// <summary>A Transform's: its axes turned and scaled, and its place.</summary>
    public static Frame3D Of(in Transform transform)
    {
        var rotation = new Quaternion(transform.RotationX, transform.RotationY, transform.RotationZ, transform.RotationW);
        return new(
            Vector3.Transform(Vector3.UnitX, rotation) * transform.ScaleX,
            Vector3.Transform(Vector3.UnitY, rotation) * transform.ScaleY,
            Vector3.Transform(Vector3.UnitZ, rotation) * transform.ScaleZ,
            new Vector3(transform.TranslationX, transform.TranslationY, transform.TranslationZ));
    }

    /// <summary>A GlobalTransform's: where it puts an entity in the world.</summary>
    public static Frame3D Of(in GlobalTransform global) =>
        new(Of(global.AxisX), Of(global.AxisY), Of(global.AxisZ), new Vector3(global.TranslationX, global.TranslationY, global.TranslationZ));

    /// <summary>Where <paramref name="point"/>, in this frame's units, is in the units it puts them in.</summary>
    public Vector3 Apply(Vector3 point) => (X * point.X) + (Y * point.Y) + (Z * point.Z) + Origin;

    /// <summary>A way, <paramref name="direction"/> in this frame's units, in the units it puts them in: turned and scaled, not moved.</summary>
    public Vector3 Direction(Vector3 direction) => Turn(direction);

    /// <summary>Where <paramref name="point"/>, in the units this frame puts its own in, is in its own; moved back only where it squashes an axis flat.</summary>
    public Vector3 Unapply(Vector3 point)
    {
        var matrix = new Matrix4x4(X.X, X.Y, X.Z, 0f, Y.X, Y.Y, Y.Z, 0f, Z.X, Z.Y, Z.Z, 0f, Origin.X, Origin.Y, Origin.Z, 1f);
        return Matrix4x4.Invert(matrix, out Matrix4x4 inverse) ? Vector3.Transform(point, inverse) : point - Origin;
    }

    /// <summary>This, then <paramref name="outer"/>: a point in this frame's units in the units <paramref name="outer"/> puts its own in.</summary>
    public Frame3D Then(in Frame3D outer) => new(outer.Turn(X), outer.Turn(Y), outer.Turn(Z), outer.Apply(Origin));

    /// <summary>Whether this frame mirrors what it puts in place: its axes the other way round.</summary>
    public bool Flips => Vector3.Dot(Vector3.Cross(X, Y), Z) < 0f;

    /// <summary>
    /// A pose in this frame's units, in the units it puts them in: its place put, and its turn after
    /// this frame's own (<see cref="Parts"/>), as Bevy turns a child by its parent. The pose as it is
    /// where this frame moves nothing.
    /// </summary>
    public Pose3D Place(Pose3D pose) =>
        this == Identity ? pose : new(Apply(pose.Position), Quaternion.Normalize(Parts().Rotation * pose.Rotation));

    /// <summary>A pose in the units this frame puts its own in, in its own: what <see cref="Place"/> undoes.</summary>
    public Pose3D Unplace(Pose3D pose) =>
        this == Identity ? pose : new(Unapply(pose.Position), Quaternion.Normalize(Quaternion.Inverse(Parts().Rotation) * pose.Rotation));

    /// <summary>
    /// This as a scale along the entity's own axes, then a turn, then a move: what a shape is made
    /// with. The scale is each axis's length, so a flip is the same shape as none, every shape here
    /// being the same either side of its middle; a skew - a turned child under a parent scaled more one
    /// way than another - is left out, as no shape of Jolt's has one.
    /// </summary>
    public (Vector3 Scale, Quaternion Rotation, Vector3 Offset) Parts()
    {
        var scale = new Vector3(X.Length(), Y.Length(), Z.Length());
        Vector3 x = scale.X > 0f ? X / scale.X : Vector3.UnitX;
        Vector3 y = Y - (Vector3.Dot(Y, x) * x);
        float across = y.Length();
        y = across > 1e-6f ? y / across : Perpendicular(x);
        Vector3 z = Vector3.Cross(x, y);
        var turn = new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, 0f, 0f, 0f, 1f);
        return (scale, Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(turn)), Origin);
    }

    /// <summary>
    /// As <see cref="Parts"/>, but a flip kept: the scale along Z made less than nothing where this
    /// mirrors what it puts in place, as a mesh, which is not the same either side of its middle, needs.
    /// </summary>
    public (Vector3 Scale, Quaternion Rotation, Vector3 Offset) SignedParts()
    {
        (Vector3 scale, Quaternion rotation, Vector3 offset) = Parts();
        if (Vector3.Dot(Vector3.Cross(X, Y), Z) < 0f)
        {
            scale.Z = -scale.Z;
        }

        return (scale, rotation, offset);
    }

    private static Vector3 Of(Vector128<float> axis) => new(axis.GetElement(0), axis.GetElement(1), axis.GetElement(2));

    private Vector3 Turn(Vector3 axis) => (X * axis.X) + (Y * axis.Y) + (Z * axis.Z);

    /// <summary>A unit direction square to <paramref name="x"/>, for an axis scaled to nothing.</summary>
    private static Vector3 Perpendicular(Vector3 x)
    {
        Vector3 other = MathF.Abs(x.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitZ;
        return Vector3.Normalize(other - (Vector3.Dot(other, x) * x));
    }
}

/// <summary>Where an entity is and how it is turned: what a body's place is.</summary>
internal readonly record struct Pose3D(Vector3 Position, Quaternion Rotation)
{
    /// <summary>Between <paramref name="from"/> and <paramref name="to"/>, <paramref name="t"/> of the way, turning the shorter way.</summary>
    public static Pose3D Lerp(Pose3D from, Pose3D to, float t) =>
        new(Vector3.Lerp(from.Position, to.Position, t), Quaternion.Slerp(from.Rotation, to.Rotation, t));
}

/// <summary>
/// The running game's Jolt world and its bodies, kept in sync with the entities: each fixed step it
/// reads the entities, creates, changes and removes bodies, applies code's requests, steps, and writes
/// back where the bodies went.
/// </summary>
/// <remarks>
/// Code's changes are detected by comparing with what was last written, since the engine has no change
/// filters: a body remembers the Transform and velocities it last wrote, and an entity holding
/// different values was moved or accelerated by the game's code (teleported, given a velocity), which
/// Jolt is told. Engine thread: every physics system writes one resource, so they run one at a time in
/// the order added, and Jolt is called from no other thread except for the work it does on its own
/// threads during a step.
/// </remarks>
internal sealed partial class PhysicsWorld3D : IDisposable
{
    /// <summary>The friction of a collider no material is given to, nor a default: Physics Material 3D's own.</summary>
    private const float DefaultFriction = 0.4f;

    /// <summary>How long a collision step is at most: Jolt's own, a sixtieth of a second; a longer step is cut into as many.</summary>
    private const float CollisionStep = 1f / 60f;

    /// <summary>
    /// How far a body another copy of the game moves goes in a step before it is put there rather than
    /// moved there, in meters: as far as the engine slides a predicted copy put right, past which it is
    /// a teleport.
    /// </summary>
    private const float Teleport = 2f;

    private readonly Dictionary<ulong, Body> _bodies = [];
    private readonly HashSet<ulong> _seen = [];
    private readonly List<Body> _steered = [];
    private readonly List<Body> _moving = [];
    private readonly uint[] _matrix = new uint[32];
    private uint[] _ids = new uint[64];
    private Jolt.State[] _states = new Jolt.State[64];
    private nint _world;
    private Vector3 _gravity;
    private (int Velocity, int Position, float Penetration) _solver;
    private bool _overflowSaid;

    /// <summary>The colliders particles and cameras meet, last handed this world: left as it goes, as they hold it itself.</summary>
    private ColliderCasts3D? _casts;

    /// <summary>
    /// Each body's shapes, as the collider systems found them this step - its own colliders' and those
    /// of the entities under it that are on no body nearer - before materials and layers.
    /// </summary>
    internal Dictionary<ulong, List<ShapeSpec3D>> Shapes { get; } = [];

    /// <summary>Where each entity with a collider and no body at or above it is, as its GlobalTransform says: ground's place.</summary>
    internal Dictionary<ulong, Pose3D> Placed { get; } = [];

    /// <summary>The layer of each entity not on Default, as the layer system found it this step.</summary>
    internal Dictionary<ulong, int> Layers { get; } = [];

    /// <summary>Each entity with a Rigidbody 3D, and its Transform's scale: the body's own units in its shapes'.</summary>
    internal Dictionary<ulong, Vector3> Bodies { get; } = [];

    /// <summary>Each entity with a parent, the parent, and where its Transform puts it in the parent's units.</summary>
    internal Dictionary<ulong, (ulong Parent, Frame3D Local)> Parents { get; } = [];

    /// <summary>Each entity with children, and where its Transform puts it: the top of a hierarchy, a body's parent's place reached from.</summary>
    internal Dictionary<ulong, Frame3D> Holders { get; } = [];

    /// <summary>
    /// Each networked body this copy of the game does not move, as the network system found it this
    /// step: a Kinematic body where its Transform puts it, written by the network, not by physics.
    /// </summary>
    internal HashSet<ulong> Followers { get; } = [];

    /// <summary>How many bodies there are: those with a Rigidbody 3D and ground.</summary>
    internal int BodyCount => _bodies.Count;

    /// <summary>How many times a body's shapes have been made, or made again: what a change that changes nothing must not add to.</summary>
    internal int ShapesMade { get; private set; }

    /// <summary>Whether the body of <paramref name="entity"/> was awake as the last step left it: false for none, and for ground.</summary>
    internal bool IsAwake(ulong entity) => _bodies.TryGetValue(entity, out Body? body) && body.Awake;

    /// <summary>Has the engine's casts meet this world's colliders, <paramref name="colliders"/> left meeting nothing as it goes.</summary>
    internal void Offer(ColliderCasts3D colliders)
    {
        _casts = colliders;
        colliders.Use(_world);
    }

    /// <summary>
    /// One fixed step: the bodies of <paramref name="chunks"/> - Transform and Rigidbody 3D, written -
    /// and ground made, changed and taken away as the entities are now, what <paramref name="asked"/>
    /// done, Jolt stepped by <paramref name="step"/>, and where each body went written back.
    /// </summary>
    internal void Step(World world, in Physics3DSettings settings, ChunkCollection chunks, float step, Physics3D asked)
    {
        Begin(settings);

        // A player of a server elsewhere runs its steps again, its characters' root motion with them.
        GameNetwork network = world.Network;
        _stepped = (world.Time.FixedSteps, network.IsActive && !network.IsServer);

        // The world particles and cameras meet while the game plays.
        Offer(ColliderCasts3D.Of(world));

        _seen.Clear();
        foreach (Chunk chunk in chunks)
        {
            Span<Transform> transforms = chunk.GetSpan<Transform>(0);
            Span<Rigidbody3D> rigidbodies = chunk.GetSpan<Rigidbody3D>(1);
            ReadOnlySpan<ulong> entities = chunk.Entities;
            for (int row = 0; row < entities.Length; row++)
            {
                Moved(world, settings, entities[row], ref transforms[row], rigidbodies[row]);
            }
        }

        Placing(world, settings);
        Stepping(settings, chunks, step, asked);
        SayUnheld(world);
        Forget();
    }

    /// <summary>
    /// The bodies of <paramref name="chunks"/> - Transform and Rigidbody 3D, read - and ground made,
    /// changed and taken away as the entities are now, as a step does, and nothing more: nothing done
    /// that code asked, no step, nothing written back and nothing told. What particles and cameras
    /// meet while the game is edited; see <see cref="ColliderCasts3DEditing"/>.
    /// </summary>
    internal void Sync(World world, in Physics3DSettings settings, ChunkCollection chunks)
    {
        Begin(settings);
        _seen.Clear();
        foreach (Chunk chunk in chunks)
        {
            ReadOnlySpan<Transform> transforms = chunk.GetReadOnlySpan<Transform>(0);
            ReadOnlySpan<Rigidbody3D> rigidbodies = chunk.GetReadOnlySpan<Rigidbody3D>(1);
            ReadOnlySpan<ulong> entities = chunk.Entities;
            for (int row = 0; row < entities.Length; row++)
            {
                Transform transform = transforms[row];
                Moved(world, settings, entities[row], ref transform, rigidbodies[row]);
            }
        }

        Placing(world, settings);
        Forget();
    }

    /// <summary>Lets go of what the systems found this step, which the next finds again, and of the meshes and grounds no collider asked for.</summary>
    internal void Forget()
    {
        Shapes.Clear();
        Placed.Clear();
        Layers.Clear();
        Bodies.Clear();
        Dynamic.Clear();
        Parents.Clear();
        Holders.Clear();
        Characters.Clear();
        Followers.Clear();
        Joints.Clear();
        GroundScales.Clear();
        ForgetMeshesUnasked();
        ForgetGroundsUnasked();
    }

    /// <summary>The Jolt world made where there is none, with what the settings say of it.</summary>
    private void Begin(in Physics3DSettings settings)
    {
        if (_world == 0)
        {
            _world = Jolt.CreateWorld(settings.Gravity.X, settings.Gravity.Y, settings.Gravity.Z);
            _gravity = settings.Gravity;
            _solver = default;
            Array.Fill(_matrix, uint.MaxValue);
        }
        else if (settings.Gravity != _gravity)
        {
            // What rests sleeps, and Jolt wakes nothing for the pull changing.
            Jolt.SetGravity(_world, settings.Gravity.X, settings.Gravity.Y, settings.Gravity.Z);
            Jolt.WakeAll(_world);
            _gravity = settings.Gravity;
        }

        if (_solver != (settings.VelocitySteps, settings.PositionSteps, settings.AllowedPenetration))
        {
            Jolt.SetSolver(_world, settings.VelocitySteps, settings.PositionSteps, settings.AllowedPenetration);
            _solver = (settings.VelocitySteps, settings.PositionSteps, settings.AllowedPenetration);
        }

        Matrix(settings);
        Tell();
        _queryFlags = (settings.QueriesHitTriggers ? Jolt.QueryFlags.HitTriggers : Jolt.QueryFlags.None)
            | (settings.QueriesStartInColliders ? Jolt.QueryFlags.StartInside : Jolt.QueryFlags.None);
    }

    /// <summary>Ground made and placed, and what is no longer a body, or no longer there, taken away.</summary>
    private void Placing(World world, in Physics3DSettings settings)
    {
        // Ground: what has colliders and no Rigidbody 3D.
        foreach ((ulong entity, Pose3D placed) in Placed)
        {
            if (!_seen.Contains(entity))
            {
                Grounded(world, settings, entity, placed);
            }
        }

        // What is no longer a body, or no longer there, what rested on it woken, as Jolt wakes nothing
        // for a body taken away.
        foreach (ulong gone in _bodies.Keys.Where(entity => !_seen.Contains(entity)).ToList())
        {
            Forget(_bodies[gone]);
        }
    }

    /// <summary>
    /// The rest of a step: the joints, what code asked, Jolt stepped by <paramref name="step"/>, what
    /// touched told, and where each body went written back to <paramref name="chunks"/>.
    /// </summary>
    private unsafe void Stepping(in Physics3DSettings settings, ChunkCollection chunks, float step, Physics3D asked)
    {
        // The joints between them, now that every body there is this step is there.
        Join();

        _step = step;
        foreach (Physics3D.Command command in asked.Take())
        {
            Do(command);
        }

        // Where code asked a body to be by the end of the step, its place and its turn together: the
        // velocities that take it there, its own put back after, so it stops there.
        foreach (Body body in _steered)
        {
            body.HeldLinear = body.Linear;
            body.HeldAngular = body.Angular;
            Vector3 position = body.TargetPosition ?? body.Current.Position;
            Quaternion rotation = body.TargetRotation ?? body.Current.Rotation;
            Jolt.MoveTo(_world, body.Id, &position, &rotation, step);
        }

        foreach (Body body in _bodies.Values)
        {
            if (body.Interpolate)
            {
                body.Previous = body.Current;
            }
        }

        // Each body another copy of the game moves sent where the network put it, before the characters
        // move among them.
        foreach (Body body in _bodies.Values)
        {
            if (!body.Follows)
            {
                continue;
            }

            if (body.Character != 0)
            {
                FollowCharacter(body, step);
            }
            else
            {
                Follow(body, step);
            }
        }

        MoveCharacters(settings, step);

        // Each body's triggers where it is going into the step, found as it is: a sensor of Jolt's put there.
        foreach (Body body in _bodies.Values)
        {
            if (body.Sensor != Jolt.NoBody && body.SensorPose != body.Current)
            {
                Vector3 position = body.Current.Position;
                Quaternion rotation = body.Current.Rotation;
                Jolt.SetPose(_world, body.Sensor, &position, &rotation);
                body.SensorPose = body.Current;
            }
        }

        int collisionSteps = Math.Max(1, (int)MathF.Ceiling((step / CollisionStep) - 0.001f));
        int errors = Jolt.Step(_world, step, collisionSteps);
        if (errors != 0 && !_overflowSaid)
        {
            Log.Warning($"Physics 3D: more touched in a step than Jolt had room for, and some was left out (Jolt's EPhysicsUpdateError {errors}).");
            _overflowSaid = true;
        }

        Read();
        Steps++;
        Contacts3D touched = Touched();
        JointBroken3D[] broken = Broke(step);
        asked.Stepped(broken.Length == 0 ? touched : touched with { JointsBroken = broken });

        foreach (Body body in _steered)
        {
            Vector3 linear = body.HeldLinear;
            Vector3 angular = body.HeldAngular;
            Jolt.SetVelocity(_world, body.Id, &linear, &angular);
            body.Linear = linear;
            body.Angular = angular;
            body.TargetPosition = null;
            body.TargetRotation = null;
        }

        _steered.Clear();

        foreach (Chunk chunk in chunks)
        {
            Span<Transform> transforms = chunk.GetSpan<Transform>(0);
            Span<Rigidbody3D> rigidbodies = chunk.GetSpan<Rigidbody3D>(1);
            ReadOnlySpan<ulong> entities = chunk.Entities;
            for (int row = 0; row < entities.Length; row++)
            {
                if (_bodies.TryGetValue(entities[row], out Body? body) && body.Type != BodyType3D.Static && !body.Follows)
                {
                    WriteBack(body, ref transforms[row], ref rigidbodies[row]);
                }
            }
        }
    }

    /// <summary>
    /// The body a collider of <paramref name="entity"/> is on, as <see cref="Bodies"/> and
    /// <see cref="Parents"/> say this step: the nearest entity with a Rigidbody 3D at or above it, and
    /// where the collider's own units are in that body's shapes', from the Transforms between, never
    /// from the GlobalTransforms, whose numbers a turning body moves in the last place. False where
    /// there is none, and the collider is ground of its own.
    /// </summary>
    internal bool BodyOf(ulong entity, out ulong body, out Frame3D frame)
    {
        frame = Frame3D.Identity;
        ulong at = entity;

        // As far up as there are parents, so a loop in the hierarchy ends.
        for (int up = 0; up <= Parents.Count; up++)
        {
            if (Bodies.TryGetValue(at, out Vector3 scale))
            {
                body = at;
                frame = frame.Then(Frame3D.Scaled(scale));
                return true;
            }

            if (!Parents.TryGetValue(at, out (ulong Parent, Frame3D Local) above))
            {
                break;
            }

            frame = frame.Then(above.Local);
            at = above.Parent;
        }

        body = 0;
        frame = Frame3D.Identity;
        return false;
    }

    /// <summary>
    /// Where <paramref name="entity"/>'s parent puts its own units in the world, as <see cref="Parents"/>
    /// and <see cref="Holders"/> say this step: the Transforms above it put together, as Bevy makes a
    /// GlobalTransform; nothing moved for an entity with no parent. From the Transforms, as the
    /// parent's GlobalTransform is worked out only after the frame's steps, so a parent moved since is
    /// where its Transform puts it.
    /// </summary>
    internal Frame3D ParentOf(ulong entity)
    {
        Frame3D frame = Frame3D.Identity;
        if (!Parents.TryGetValue(entity, out (ulong Parent, Frame3D Local) above))
        {
            return frame;
        }

        // As far up as there are parents, so a loop in the hierarchy ends.
        ulong at = above.Parent;
        for (int up = 0; up <= Parents.Count; up++)
        {
            if (Parents.TryGetValue(at, out above))
            {
                frame = frame.Then(above.Local);
                at = above.Parent;
                continue;
            }

            if (Holders.TryGetValue(at, out Frame3D top))
            {
                frame = frame.Then(top);
            }

            break;
        }

        return frame;
    }

    /// <summary>
    /// The scale <paramref name="entity"/>'s shapes are made at as a body: its Transform's, and under a
    /// parent, each of its axes as long as the parent makes it in the world, as Bevy draws it; a
    /// parent's flip put in its Z, as <see cref="Frame3D.SignedParts"/> puts one. Its Transform's alone
    /// with no parent, a flip of its own kept where it is.
    /// </summary>
    internal Vector3 ScaleOf(ulong entity, in Transform transform)
    {
        var scale = new Vector3(transform.ScaleX, transform.ScaleY, transform.ScaleZ);
        Frame3D parent = ParentOf(entity);
        if (parent == Frame3D.Identity)
        {
            return scale;
        }

        Frame3D own = Frame3D.Of(transform);
        return new Vector3(
            MathF.CopySign(parent.Direction(own.X).Length(), scale.X),
            MathF.CopySign(parent.Direction(own.Y).Length(), scale.Y),
            MathF.CopySign(parent.Direction(own.Z).Length(), scale.Z) * (parent.Flips ? -1f : 1f));
    }

    /// <summary>The shapes found of <paramref name="body"/> this step, made a list where it has none.</summary>
    internal List<ShapeSpec3D> ShapesOf(ulong body)
    {
        if (!Shapes.TryGetValue(body, out List<ShapeSpec3D>? shapes))
        {
            shapes = [];
            Shapes[body] = shapes;
        }

        return shapes;
    }

    /// <summary>
    /// Where an interpolated body is drawn this frame, <paramref name="between"/> of the way from where
    /// the last step but one left it to where the last left it, written to its Transform; false for an
    /// entity whose body is not interpolated.
    /// </summary>
    internal bool Interpolate(ulong entity, ref Transform transform, float between)
    {
        if (!_bodies.TryGetValue(entity, out Body? body) || !body.Interpolate || body.Type == BodyType3D.Static || body.Follows)
        {
            return false;
        }

        // Moved or turned by the game's code since physics wrote it, as its fixed systems do after the
        // step: what code changed is drawn where code put it at once, and the next step puts it there,
        // as the Transform written here no longer says it.
        RawTransform raw = Raw(transform);
        if (raw != body.Written)
        {
            Pose3D pose = body.Parent.Place(PoseOf(transform));
            body.Previous = Asked(body.Written, raw, pose, body.Previous);
            body.Current = Asked(body.Written, raw, pose, body.Current);
            body.Asked = true;
        }

        Write(body.Parent.Unplace(Pose3D.Lerp(body.Previous, body.Current, Math.Clamp(between, 0f, 1f))), ref transform);
        body.Written = Raw(transform);
        return true;
    }

    /// <summary>Lets go of the Jolt world, and every body in it, particles left meeting it first.</summary>
    public void Dispose()
    {
        lock (_queries)
        {
            if (_world != 0)
            {
                _casts?.Leave(_world);
                Jolt.DestroyWorld(_world);
                _world = 0;
            }
        }

        _casts = null;

        ForgetMeshes();
        ForgetGrounds();
        ForgetJoints();
        _bodies.Clear();
        _steered.Clear();
        _moving.Clear();
        _overflowSaid = false;
        ForgetContacts();
    }

    /// <summary>Which layers meet which, told to Jolt where it changed; what rests is woken, as it may now fall through what it rested on.</summary>
    private unsafe void Matrix(in Physics3DSettings settings)
    {
        Span<uint> rows = stackalloc uint[32];
        bool changed = false;
        for (int layer = 0; layer < 32; layer++)
        {
            rows[layer] = settings.Collisions.MetBy(layer).Bits;
            changed |= rows[layer] != _matrix[layer];
        }

        if (!changed)
        {
            return;
        }

        rows.CopyTo(_matrix);
        fixed (uint* first = rows)
        {
            Jolt.SetMatrix(_world, first);
        }

        Jolt.WakeAll(_world);
    }

    /// <summary>An entity with a Rigidbody 3D, as it is now: its body made or changed to be it.</summary>
    private unsafe void Moved(World world, in Physics3DSettings settings, ulong entity, ref Transform transform, in Rigidbody3D rigidbody)
    {
        _seen.Add(entity);
        if (CharacterMoved(world, settings, entity, ref transform, rigidbody))
        {
            return;
        }

        RawTransform raw = Raw(transform);
        Frame3D parent = ParentOf(entity);
        Pose3D pose = parent.Place(PoseOf(transform));

        // Frozen every way, it is moved by code alone, as a kinematic body is. Moved by another copy of
        // the game, it is moved by the network alone, as one too.
        bool follows = Followers.Contains(entity);
        bool frozen = (((int)rigidbody.Freeze & 0x3F) == 0x3F && rigidbody.Type == BodyType3D.Dynamic) || follows;
        var held = new BodySettings(
            frozen ? BodyType3D.Kinematic : rigidbody.Type,
            rigidbody.Mass,
            rigidbody.GravityScale,
            rigidbody.LinearDamping,
            rigidbody.AngularDamping,
            frozen ? Freeze3D.None : rigidbody.Freeze,
            rigidbody.CollisionDetection == CollisionDetection3D.Continuous,
            rigidbody.UseAutoMass);
        List<ShapeSpec3D> made = Resolved(world, settings, entity, out List<ShapeSpec3D> triggers);
        Body body = Made(entity, held, pose, made, out bool fresh);
        if (body.Id == Jolt.NoBody)
        {
            return;
        }

        // Another copy of the game moves it: a Kinematic body sent where its Transform puts it, which
        // the network writes, drawn there, and none of what the step leaves of it written. Given back,
        // it is where its Transform and Rigidbody 3D say from then on.
        bool released = body.Follows && !follows;
        body.Follows = follows;
        body.Following = pose;
        body.Interpolate = !follows && rigidbody.Interpolate == Interpolation3D.Interpolate;
        if (!fresh)
        {
            Changed(body, held, made);
        }

        // Its parent moved, turned or scaled since the last step: a Kinematic or Static body goes with
        // it, as its Transform puts it; a Dynamic one stays where the world has it, as no parent
        // carries one, its Transform written to say so after the step.
        bool carried = parent != body.Parent && body.Type != BodyType3D.Dynamic;
        body.Parent = parent;
        if (follows && !fresh)
        {
            Sensed(body, triggers);
            return;
        }

        // Moved by the game's code since physics wrote it: there at once, and awake; awake, it wakes
        // what rests on it and what it now meets.
        if (fresh || raw != body.Written || body.Asked || carried || released)
        {
            // What code left as it was stays as the body is: an interpolated body's Transform says
            // where it is drawn, behind where it is.
            if (!fresh && !carried && !released)
            {
                pose = Asked(body.Written, raw, pose, body.Current);
            }

            if (!fresh)
            {
                // A static body is in no island: what rested on it where it was, and what sleeps where
                // it is put, is woken by hand.
                Vector3 position = pose.Position;
                Quaternion rotation = pose.Rotation;
                bool still = body.Type == BodyType3D.Static;
                if (still)
                {
                    Jolt.WakeAround(_world, body.Id);
                }

                Jolt.SetPose(_world, body.Id, &position, &rotation);
                if (still)
                {
                    Jolt.WakeAround(_world, body.Id);
                }
            }

            body.Written = raw;
            body.Previous = pose;
            body.Current = pose;
            body.Asked = false;
        }

        Sensed(body, triggers);

        // Sped up or stopped by the game's code since physics wrote it.
        if (rigidbody.LinearVelocity != body.LinearWritten || rigidbody.AngularVelocity != body.AngularWritten || released)
        {
            Vector3 linear = rigidbody.LinearVelocity;
            Vector3 angular = rigidbody.AngularVelocity * (MathF.PI / 180f);
            Jolt.SetVelocity(_world, body.Id, &linear, &angular);
            body.Linear = linear;
            body.Angular = angular;
            body.LinearWritten = rigidbody.LinearVelocity;
            body.AngularWritten = rigidbody.AngularVelocity;
        }
    }

    /// <summary>An entity with colliders and no Rigidbody 3D: ground, a static body where its GlobalTransform puts it.</summary>
    private unsafe void Grounded(World world, in Physics3DSettings settings, ulong entity, Pose3D placed)
    {
        _seen.Add(entity);

        // A character whose Rigidbody 3D was taken off: let go of, as its character would go on moving it, and ground
        // made in its place.
        if (_bodies.TryGetValue(entity, out Body? character) && character.Character != 0)
        {
            Forget(character);
        }

        var held = new BodySettings(BodyType3D.Static, 1f, 1f, 0f, 0f, Freeze3D.None, false, false);
        List<ShapeSpec3D> made = Resolved(world, settings, entity, out List<ShapeSpec3D> triggers);
        Body body = Made(entity, held, placed, made, out bool fresh);
        if (body.Id == Jolt.NoBody)
        {
            return;
        }

        if (!fresh)
        {
            Changed(body, held, made);
        }

        if (placed != body.Ground)
        {
            // Ground is in no island, so what rested on it where it was, and what sleeps where it is put,
            // is woken by hand.
            Vector3 position = placed.Position;
            Quaternion rotation = placed.Rotation;
            Jolt.WakeAround(_world, body.Id);
            Jolt.SetPose(_world, body.Id, &position, &rotation);
            Jolt.WakeAround(_world, body.Id);
            body.Ground = placed;
            body.Current = placed;
        }

        Sensed(body, triggers);
    }

    /// <summary>
    /// What a body's colliders say this step, its shapes' materials and layers resolved: what its
    /// shapes are made of where they are made again, and its triggers', which meet nothing and are a
    /// sensor of their own.
    /// </summary>
    private List<ShapeSpec3D> Resolved(World world, in Physics3DSettings settings, ulong entity, out List<ShapeSpec3D> triggers)
    {
        List<ShapeSpec3D> found = Shapes.TryGetValue(entity, out List<ShapeSpec3D>? listed) ? listed : [];
        var made = new List<ShapeSpec3D>(found.Count);
        triggers = [];
        foreach (ShapeSpec3D spec in found)
        {
            int layer = Layers.GetValueOrDefault(spec.Collider, LayerSettings.Default);
            if (spec.Sensor)
            {
                triggers.Add(spec with { Layer = layer });
                continue;
            }

            (float friction, float restitution) = MaterialOf(world, settings, spec.Material);
            made.Add(spec with { Friction = friction, Restitution = restitution, Layer = layer });
        }

        return made;
    }

    /// <summary>
    /// A body's triggers: a sensor of Jolt's of them, made, made again or let go of as they are now -
    /// kinematic and never asleep, so it finds what sleeps in it, and ground's finding no ground - which
    /// follows its body each step.
    /// </summary>
    private unsafe void Sensed(Body body, List<ShapeSpec3D> triggers)
    {
        if (triggers.Count == 0)
        {
            if (body.Sensor != Jolt.NoBody)
            {
                Jolt.DestroyBody(_world, body.Sensor);
                body.Sensor = Jolt.NoBody;
                body.SensorMade = null;
            }

            return;
        }

        int kind = body.Type == BodyType3D.Static ? 2 : 1;
        var def = new Jolt.BodyDef(Jolt.Motion.Kinematic, 0x3Fu, 1f, 0, 0f, 0f, 0f, 0, kind);
        Span<Jolt.Part> parts = Parts(triggers);
        if (body.Sensor == Jolt.NoBody)
        {
            Vector3 position = body.Current.Position;
            Quaternion rotation = body.Current.Rotation;
            fixed (Jolt.Part* first = parts)
            {
                body.Sensor = Jolt.CreateBody(_world, first, parts.Length, &def, &position, &rotation, body.Entity);
            }

            body.SensorMade = triggers;
            body.SensorKind = kind;
            body.SensorPose = body.Current;
            return;
        }

        if (body.SensorMade is null || !triggers.SequenceEqual(body.SensorMade))
        {
            fixed (Jolt.Part* first = parts)
            {
                Jolt.SetParts(_world, body.Sensor, first, parts.Length, &def);
            }

            body.SensorMade = triggers;
            body.SensorKind = kind;
        }
        else if (kind != body.SensorKind)
        {
            Jolt.SetBody(_world, body.Sensor, &def);
            body.SensorKind = kind;
        }
    }

    /// <summary>The body of <paramref name="entity"/>, made of <paramref name="made"/> where it has none.</summary>
    private unsafe Body Made(ulong entity, BodySettings held, Pose3D pose, List<ShapeSpec3D> made, out bool fresh)
    {
        if (_bodies.TryGetValue(entity, out Body? body))
        {
            fresh = false;
            return body;
        }

        Span<Jolt.Part> parts = Parts(made);
        Jolt.BodyDef def = DefOf(held);
        Vector3 position = pose.Position;
        Quaternion rotation = pose.Rotation;
        uint id;
        fixed (Jolt.Part* first = parts)
        {
            id = Jolt.CreateBody(_world, first, parts.Length, &def, &position, &rotation, entity);
        }

        ShapesMade++;
        body = new Body(id, entity)
        {
            Type = held.Type,
            Settings = held,
            Made = made,
            Ground = pose,
            Previous = pose,
            Current = pose,
        };

        fresh = true;
        if (id == Jolt.NoBody)
        {
            // No room for it: it is no body this step, and is asked again the next.
            _seen.Remove(entity);
            return body;
        }

        _bodies[entity] = body;

        // What was resting where ground is now made is woken, as Jolt wakes nothing for ground.
        if (held.Type == BodyType3D.Static)
        {
            Jolt.WakeAround(_world, id);
        }

        return body;
    }

    /// <summary>A body's shapes made again where what its colliders say is not what they were made of, and what its Rigidbody 3D says set again where it changed.</summary>
    private unsafe void Changed(Body body, BodySettings held, List<ShapeSpec3D> made)
    {
        Jolt.BodyDef def = DefOf(held);
        if (body.Made is null || !made.SequenceEqual(body.Made))
        {
            Span<Jolt.Part> parts = Parts(made);
            if (body.Type == BodyType3D.Static)
            {
                Jolt.WakeAround(_world, body.Id);
            }

            fixed (Jolt.Part* first = parts)
            {
                Jolt.SetParts(_world, body.Id, first, parts.Length, &def);
            }

            // What it touched, and what it now meets, is woken.
            Jolt.WakeAround(_world, body.Id);
            body.Made = made;
            body.Type = held.Type;
            body.Settings = held;
            ShapesMade++;
            return;
        }

        // A body made to move wakes what it touches as it does; one made still holds what it held.
        if (held != body.Settings)
        {
            Jolt.SetBody(_world, body.Id, &def);
            body.Type = held.Type;
            body.Settings = held;
        }
    }

    private static Jolt.Part[] Parts(List<ShapeSpec3D> made)
    {
        var parts = new Jolt.Part[made.Count];
        for (int at = 0; at < parts.Length; at++)
        {
            parts[at] = made[at].Part();
        }

        return parts;
    }

    private static Jolt.BodyDef DefOf(BodySettings held) => new(
        held.Type switch
        {
            BodyType3D.Dynamic => Jolt.Motion.Dynamic,
            BodyType3D.Kinematic => Jolt.Motion.Kinematic,
            _ => Jolt.Motion.Static,
        },
        ~(uint)held.Freeze & 0x3Fu,
        held.Mass,
        held.AutoMass ? 1 : 0,
        held.GravityScale,
        held.LinearDamping,
        held.AngularDamping,
        held.Continuous ? 1 : 0);

    /// <summary>What a shape is made of: its own material, the settings' default, or a new Physics Material 3D's.</summary>
    private static (float Friction, float Restitution) MaterialOf(World world, in Physics3DSettings settings, AssetGuid material)
    {
        if (material.Known && world.TryData(new AssetRef<PhysicsMaterial3D>(material), out PhysicsMaterial3D own))
        {
            return (own.Friction, own.Bounciness);
        }

        return !settings.DefaultMaterial.IsNone && world.TryData(settings.DefaultMaterial, out PhysicsMaterial3D fallback)
            ? (fallback.Friction, fallback.Bounciness)
            : (DefaultFriction, 0f);
    }

    /// <summary>Does what code asked of a body, if it has one that moves and that this copy of the game moves.</summary>
    private unsafe void Do(Physics3D.Command command)
    {
        if (!_bodies.TryGetValue(command.Entity, out Body? body) || body.Type == BodyType3D.Static || body.Follows)
        {
            return;
        }

        Vector3 vector = command.Vector;
        Vector3 point = command.Point;
        if (body.Character != 0)
        {
            Asked(body, command);
            return;
        }

        switch (command.Kind)
        {
            case Physics3D.CommandKind.Force:
                Jolt.Apply(_world, body.Id, Jolt.Push.Force, &vector, &point);
                break;
            case Physics3D.CommandKind.ForceAtPosition:
                Jolt.Apply(_world, body.Id, Jolt.Push.ForceAtPoint, &vector, &point);
                break;
            case Physics3D.CommandKind.Torque:
                Jolt.Apply(_world, body.Id, Jolt.Push.Torque, &vector, &point);
                break;
            case Physics3D.CommandKind.Impulse:
                Jolt.Apply(_world, body.Id, Jolt.Push.Impulse, &vector, &point);
                break;
            case Physics3D.CommandKind.ImpulseAtPosition:
                Jolt.Apply(_world, body.Id, Jolt.Push.ImpulseAtPoint, &vector, &point);
                break;
            case Physics3D.CommandKind.AngularImpulse:
                Jolt.Apply(_world, body.Id, Jolt.Push.AngularImpulse, &vector, &point);
                break;
            case Physics3D.CommandKind.MovePosition:
                Steer(body);
                body.TargetPosition = command.Vector;
                break;
            case Physics3D.CommandKind.MoveRotation:
                Steer(body);
                body.TargetRotation = Quaternion.Normalize(command.Rotation);
                break;
        }
    }

    /// <summary>
    /// A body another copy of the game moves, sent where its Transform puts it by the step's end at the
    /// speed that takes it there, as a Kinematic body is moved, so what it meets is pushed and what
    /// rests on it carried; put there at once where that is further than a teleport.
    /// </summary>
    private unsafe void Follow(Body body, float step)
    {
        Vector3 position = body.Following.Position;
        Quaternion rotation = body.Following.Rotation;
        if (Vector3.DistanceSquared(position, body.Current.Position) > Teleport * Teleport)
        {
            Vector3 still = Vector3.Zero;
            Jolt.SetPose(_world, body.Id, &position, &rotation);
            Jolt.SetVelocity(_world, body.Id, &still, &still);
            return;
        }

        Jolt.MoveTo(_world, body.Id, &position, &rotation, step);
    }

    /// <summary>A body among those code asked to be somewhere by the end of this step, once.</summary>
    private void Steer(Body body)
    {
        if (body.TargetPosition is null && body.TargetRotation is null)
        {
            _steered.Add(body);
        }
    }

    /// <summary>What the step left of every body that moves, read in one call and kept on each.</summary>
    private unsafe void Read()
    {
        _moving.Clear();
        foreach (Body body in _bodies.Values)
        {
            if (body.Type != BodyType3D.Static && body.Character == 0)
            {
                _moving.Add(body);
            }
        }

        if (_moving.Count > _ids.Length)
        {
            _ids = new uint[Math.Max(_moving.Count, _ids.Length * 2)];
            _states = new Jolt.State[_ids.Length];
        }

        for (int at = 0; at < _moving.Count; at++)
        {
            _ids[at] = _moving[at].Id;
        }

        fixed (uint* ids = _ids)
        {
            fixed (Jolt.State* states = _states)
            {
                Jolt.Read(_world, ids, _moving.Count, states);
            }
        }

        for (int at = 0; at < _moving.Count; at++)
        {
            Body body = _moving[at];
            ref readonly Jolt.State state = ref _states[at];
            body.Current = new Pose3D(state.Position, state.Rotation);
            body.Linear = state.Linear;
            body.Angular = state.Angular;
            body.Mass = state.Mass;
            body.Awake = state.Active != 0;
        }
    }

    /// <summary>Where a step left a body, written to its Transform and its velocities to its Rigidbody 3D, and kept.</summary>
    private static void WriteBack(Body body, ref Transform transform, ref Rigidbody3D rigidbody)
    {
        Write(body.Parent.Unplace(body.Current), ref transform);
        body.Written = Raw(transform);
        rigidbody.LinearVelocity = body.Linear;
        rigidbody.AngularVelocity = body.Angular * (180f / MathF.PI);
        if (body.Settings.AutoMass && body.Type == BodyType3D.Dynamic && body.Mass > 0f)
        {
            rigidbody.Mass = body.Mass;
        }

        body.LinearWritten = rigidbody.LinearVelocity;
        body.AngularWritten = rigidbody.AngularVelocity;
    }

    /// <summary>A Transform's place and turn, as a body's pose.</summary>
    internal static Pose3D PoseOf(in Transform transform) =>
        new(
            new Vector3(transform.TranslationX, transform.TranslationY, transform.TranslationZ),
            Quaternion.Normalize(new Quaternion(transform.RotationX, transform.RotationY, transform.RotationZ, transform.RotationW)));

    /// <summary>Puts a body's pose in a Transform: its place and turn; its scale as it is.</summary>
    private static void Write(Pose3D pose, ref Transform transform)
    {
        transform.Translation = pose.Position;
        transform.Rotation = pose.Rotation;
    }

    private static RawTransform Raw(in Transform transform) =>
        new(transform.TranslationX, transform.TranslationY, transform.TranslationZ, transform.RotationX, transform.RotationY, transform.RotationZ, transform.RotationW);

    /// <summary>
    /// Where the game's code put a body by a Transform that says <paramref name="raw"/>, or <paramref name="pose"/> in
    /// the world, where physics last wrote <paramref name="written"/>: its place if code moved it, its turn if code
    /// turned it, and the rest as <paramref name="was"/>.
    /// </summary>
    private static Pose3D Asked(RawTransform written, RawTransform raw, Pose3D pose, Pose3D was)
    {
        bool moved = raw.X != written.X || raw.Y != written.Y || raw.Z != written.Z;
        bool turned = raw.RotationX != written.RotationX || raw.RotationY != written.RotationY || raw.RotationZ != written.RotationZ || raw.RotationW != written.RotationW;
        return new Pose3D(moved ? pose.Position : was.Position, turned ? pose.Rotation : was.Rotation);
    }

    /// <summary>What a Transform said as physics last wrote it, number for number: what tells a move by the game's code from none.</summary>
    private readonly record struct RawTransform(float X, float Y, float Z, float RotationX, float RotationY, float RotationZ, float RotationW);

    /// <summary>What a Rigidbody 3D says of a body, but its velocities: what changing makes Jolt told again.</summary>
    private readonly record struct BodySettings(BodyType3D Type, float Mass, float GravityScale, float LinearDamping, float AngularDamping, Freeze3D Freeze, bool Continuous, bool AutoMass);

    /// <summary>A body, and what it was last made of and last wrote.</summary>
    private sealed class Body(uint id, ulong entity)
    {
        public uint Id { get; } = id;

        public ulong Entity { get; } = entity;

        public BodyType3D Type { get; set; }

        public BodySettings Settings { get; set; }

        /// <summary>What its shapes were last made of.</summary>
        public List<ShapeSpec3D>? Made { get; set; }

        public RawTransform Written { get; set; }

        public Vector3 LinearWritten { get; set; }

        /// <summary>The angular velocity last written, in degrees a second, as the Rigidbody 3D says it.</summary>
        public Vector3 AngularWritten { get; set; }

        /// <summary>Its velocity as the last step left it, or as code last set it.</summary>
        public Vector3 Linear { get; set; }

        /// <summary>How fast it turns, in radians a second about each axis, as the last step left it or code set it.</summary>
        public Vector3 Angular { get; set; }

        /// <summary>A dynamic body's mass as the last step said it.</summary>
        public float Mass { get; set; }

        /// <summary>Whether it was awake as the last step left it.</summary>
        public bool Awake { get; set; }

        public bool Interpolate { get; set; }

        /// <summary>
        /// Whether the game's code moved or turned it since the last step, where <see cref="Current"/> says, which its
        /// Transform, drawn between steps since, no longer does.
        /// </summary>
        public bool Asked { get; set; }

        public Pose3D Previous { get; set; }

        public Pose3D Current { get; set; }

        /// <summary>Where its parent put its units in the world last step, which its poses, the world's, are written back through: nothing moved for a body with no parent.</summary>
        public Frame3D Parent { get; set; } = Frame3D.Identity;

        public Pose3D Ground { get; set; }

        /// <summary>The sensor of its triggers; none where it has none.</summary>
        public uint Sensor { get; set; } = Jolt.NoBody;

        /// <summary>What its sensor was last made of.</summary>
        public List<ShapeSpec3D>? SensorMade { get; set; }

        /// <summary>Whether its sensor is a moving body's, 1, or ground's, 2.</summary>
        public int SensorKind { get; set; }

        /// <summary>Where its sensor was last put.</summary>
        public Pose3D SensorPose { get; set; }

        /// <summary>Where code asked it to be by the end of this step, if it did.</summary>
        public Vector3? TargetPosition { get; set; }

        /// <summary>How code asked it to be turned by the end of this step, if it did.</summary>
        public Quaternion? TargetRotation { get; set; }

        /// <summary>Its own velocities while it is steered to where code asked, put back after the step.</summary>
        public Vector3 HeldLinear { get; set; }

        /// <inheritdoc cref="HeldLinear"/>
        public Vector3 HeldAngular { get; set; }

        /// <summary>Its character of Jolt's, where its entity is a character; zero for a body. <see cref="Id"/> is then its inner body's.</summary>
        public nint Character { get; init; }

        /// <summary>Whether another copy of the game moves it, as the last step found: a Kinematic body sent where <see cref="Following"/> is.</summary>
        public bool Follows { get; set; }

        /// <summary>Where its Transform put it as the last step began: where a body another copy moves is sent.</summary>
        public Pose3D Following { get; set; }

        /// <summary>What its character was last made of.</summary>
        public Jolt.CharacterDef CharacterMade { get; set; }

        /// <summary>How its character stood as the last step left it.</summary>
        public Jolt.Standing Standing { get; set; } = Jolt.Standing.InAir;

        /// <summary>The normal of what its character stood on.</summary>
        public Vector3 GroundNormal { get; set; }

        /// <summary>How fast what its character stood on went where it stood.</summary>
        public Vector3 GroundVelocity { get; set; }

        /// <summary>The entity of the body its character stood on, or 0.</summary>
        public ulong GroundEntity { get; set; }

        /// <summary>What its character touched: bit 0 a wall, bit 1 a ceiling.</summary>
        public uint Touching { get; set; }
    }
}
