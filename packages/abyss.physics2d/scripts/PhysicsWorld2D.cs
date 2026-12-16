using System.Numerics;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>The kinds of shape a collider is made into.</summary>
internal enum ShapeKind
{
    Box,
    Circle,
    Capsule,
    Polygon,
    Edge,
}

/// <summary>
/// One shape of a body, in its body's own units - scaled, turned and moved to where its collider is
/// on the body - and what it is made of: a box's half sizes, middle, turn and radius; a circle's
/// middle and radius; a capsule's two middles and radius; a polygon's or an edge's points. Two say
/// the same where every number does, so a body's shapes are made again only where something about
/// them changed.
/// </summary>
internal sealed record ShapeSpec(ShapeKind Kind, float A, float B, float C, float D, float Radius, bool Sensor, AssetGuid Material, Vector2[] Points)
{
    /// <summary>How a box is turned on its body, in radians anticlockwise.</summary>
    public float Angle { get; init; }

    /// <summary>The entity of the collider it is made of: its body's own, or one under it.</summary>
    public ulong Collider { get; init; }

    /// <summary>How it holds against sliding, resolved from its material as the step makes it.</summary>
    public float Friction { get; init; }

    /// <summary>How it bounces, resolved from its material as the step makes it.</summary>
    public float Restitution { get; init; }

    /// <summary>The layer its collider's entity is on, as a bit, as the step makes it.</summary>
    public ulong Category { get; init; }

    /// <summary>The layers that layer meets, as the step makes it.</summary>
    public ulong Mask { get; init; }

    /// <summary>How heavy it is for its size, in kilograms a square meter: its collider's Density.</summary>
    public float Density { get; init; } = 1f;

    /// <summary>The one-way platform it is part of, as its slot and one more, or 0: what its Box2D material says.</summary>
    public int OneWay { get; init; }

    /// <summary>
    /// Turned by <paramref name="angle"/> radians anticlockwise and moved by <paramref name="offset"/>:
    /// a shape in its collider's units put where that collider is in its body's.
    /// </summary>
    public ShapeSpec Placed(float angle, Vector2 offset)
    {
        if (angle == 0f && offset == Vector2.Zero)
        {
            return this;
        }

        float cos = MathF.Cos(angle);
        float sin = MathF.Sin(angle);
        switch (Kind)
        {
            case ShapeKind.Box:
                Vector2 middle = On(new Vector2(C, D));
                return this with { C = middle.X, D = middle.Y, Angle = Angle + angle };
            case ShapeKind.Circle:
                Vector2 center = On(new Vector2(A, B));
                return this with { A = center.X, B = center.Y };
            case ShapeKind.Capsule:
                Vector2 from = On(new Vector2(A, B));
                Vector2 to = On(new Vector2(C, D));
                return this with { A = from.X, B = from.Y, C = to.X, D = to.Y };
            default:
                var points = new Vector2[Points.Length];
                for (int at = 0; at < points.Length; at++)
                {
                    points[at] = On(Points[at]);
                }

                return this with { Points = points };
        }

        Vector2 On(Vector2 point) => new((cos * point.X) - (sin * point.Y) + offset.X, (sin * point.X) + (cos * point.Y) + offset.Y);
    }

    /// <inheritdoc/>
    public bool Equals(ShapeSpec? other) =>
        other is not null && Kind == other.Kind && A == other.A && B == other.B && C == other.C && D == other.D && Radius == other.Radius
        && Angle == other.Angle && Sensor == other.Sensor && Material == other.Material && Collider == other.Collider
        && Friction == other.Friction && Restitution == other.Restitution && Category == other.Category && Mask == other.Mask
        && Density == other.Density && OneWay == other.OneWay
        && Points.AsSpan().SequenceEqual(other.Points);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Kind, A, B, C, D, Radius, Collider, Points.Length);
}

/// <summary>
/// Where an entity's own X and Y axes and its middle land in another entity's units, across X and Y:
/// its parent's, as its Transform puts them, or its body's.
/// </summary>
internal readonly record struct Frame2D(float Xx, float Xy, float Yx, float Yy, float X, float Y)
{
    /// <summary>Nothing moved: an entity in its own units.</summary>
    public static Frame2D Identity => new(1f, 0f, 0f, 1f, 0f, 0f);

    /// <summary>Scaled across X and Y and nothing else: a body's own units in the units its shapes are made in.</summary>
    public static Frame2D Scaled(Vector2 scale) => new(scale.X, 0f, 0f, scale.Y, 0f, 0f);

    /// <summary>
    /// A Transform across X and Y: its X and Y axes turned and scaled, as they fall on the plane, and
    /// its place.
    /// </summary>
    public static Frame2D Of(in Transform transform)
    {
        float x = transform.RotationX;
        float y = transform.RotationY;
        float z = transform.RotationZ;
        float w = transform.RotationW;

        // The first two columns of the turn's matrix, across X and Y.
        float xx = 1f - (2f * ((y * y) + (z * z)));
        float xy = 2f * ((x * y) + (w * z));
        float yx = 2f * ((x * y) - (w * z));
        float yy = 1f - (2f * ((x * x) + (z * z)));
        return new(xx * transform.ScaleX, xy * transform.ScaleX, yx * transform.ScaleY, yy * transform.ScaleY, transform.TranslationX, transform.TranslationY);
    }

    /// <summary>A GlobalTransform across X and Y: where it puts an entity in the world.</summary>
    public static Frame2D Of(in GlobalTransform global) =>
        new(global.AxisX.GetElement(0), global.AxisX.GetElement(1), global.AxisY.GetElement(0), global.AxisY.GetElement(1), global.TranslationX, global.TranslationY);

    /// <summary>Where <paramref name="point"/>, in this frame's units, is in the units it puts them in.</summary>
    public Vector2 Apply(Vector2 point) => new((Xx * point.X) + (Yx * point.Y) + X, (Xy * point.X) + (Yy * point.Y) + Y);

    /// <summary>A way, <paramref name="direction"/> in this frame's units, in the units it puts them in: turned and scaled, not moved.</summary>
    public Vector2 Direction(Vector2 direction) => new((Xx * direction.X) + (Yx * direction.Y), (Xy * direction.X) + (Yy * direction.Y));

    /// <summary>Whether this frame mirrors what it puts in place: its axes the other way round.</summary>
    public bool Flips => (Xx * Yy) - (Yx * Xy) < 0f;

    /// <summary>Where <paramref name="point"/>, in the units this frame puts its own in, is in its own; the point less the move where the frame flattens it to nothing.</summary>
    public Vector2 Unapply(Vector2 point)
    {
        float determinant = (Xx * Yy) - (Yx * Xy);
        float x = point.X - X;
        float y = point.Y - Y;
        return determinant == 0f
            ? new Vector2(x, y)
            : new Vector2(((Yy * x) - (Yx * y)) / determinant, ((-Xy * x) + (Xx * y)) / determinant);
    }

    /// <summary>
    /// A pose in this frame's units, in the units it puts them in: its place put, and its turn the way
    /// its X axis lands, so a parent's turn adds to it and a parent's flip turns it the other way. The
    /// pose as it is where this frame moves nothing.
    /// </summary>
    public Pose2D Place(Pose2D pose)
    {
        if (this == Identity)
        {
            return pose;
        }

        Vector2 at = Apply(new Vector2(pose.X, pose.Y));
        (float sine, float cosine) = MathF.SinCos(pose.Angle);
        float x = (Xx * cosine) + (Yx * sine);
        float y = (Xy * cosine) + (Yy * sine);
        return new Pose2D(at.X, at.Y, x == 0f && y == 0f ? pose.Angle : MathF.Atan2(y, x));
    }

    /// <summary>A pose in the units this frame puts its own in, in its own: what <see cref="Place"/> undoes.</summary>
    public Pose2D Unplace(Pose2D pose)
    {
        if (this == Identity)
        {
            return pose;
        }

        Vector2 at = Unapply(new Vector2(pose.X, pose.Y));
        (float sine, float cosine) = MathF.SinCos(pose.Angle);
        Vector2 along = Unapply(new Vector2(cosine + X, sine + Y));
        return new Pose2D(at.X, at.Y, along == Vector2.Zero ? pose.Angle : MathF.Atan2(along.Y, along.X));
    }

    /// <summary>This, then <paramref name="outer"/>: a point in this frame's units in the units <paramref name="outer"/> puts its own in.</summary>
    public Frame2D Then(in Frame2D outer) => new(
        (outer.Xx * Xx) + (outer.Yx * Xy),
        (outer.Xy * Xx) + (outer.Yy * Xy),
        (outer.Xx * Yx) + (outer.Yx * Yy),
        (outer.Xy * Yx) + (outer.Yy * Yy),
        (outer.Xx * X) + (outer.Yx * Y) + outer.X,
        (outer.Xy * X) + (outer.Yy * Y) + outer.Y);

    /// <summary>
    /// This as a scale across the entity's own X and Y, then a turn, then a move: what a shape is made
    /// with. Unturned, it is the numbers as they are, a flip a scale below zero; a skew - a turned child
    /// under a parent scaled more one way than the other - is left out, as no Box2D shape has one.
    /// </summary>
    public (Vector2 Scale, float Angle, Vector2 Offset) Parts()
    {
        if (Xy == 0f && Yx == 0f)
        {
            return (new Vector2(Xx, Yy), 0f, new Vector2(X, Y));
        }

        float across = MathF.Sqrt((Xx * Xx) + (Xy * Xy));
        if (across == 0f)
        {
            return (new Vector2(0f, MathF.Sqrt((Yx * Yx) + (Yy * Yy))), 0f, new Vector2(X, Y));
        }

        // Its Y scale signed by which way round the axes are, so a flip is a flip and not a half turn.
        return (new Vector2(across, ((Xx * Yy) - (Xy * Yx)) / across), MathF.Atan2(Xy, Xx), new Vector2(X, Y));
    }
}

/// <summary>Where an entity is across X and Y, turned in radians anticlockwise: what a body's place is.</summary>
internal readonly record struct Pose2D(float X, float Y, float Angle)
{
    /// <summary>Between <paramref name="from"/> and <paramref name="to"/>, <paramref name="t"/> of the way, turning the shorter way.</summary>
    public static Pose2D Lerp(Pose2D from, Pose2D to, float t)
    {
        float turn = MathF.IEEERemainder(to.Angle - from.Angle, MathF.Tau);
        return new Pose2D(from.X + ((to.X - from.X) * t), from.Y + ((to.Y - from.Y) * t), from.Angle + (turn * t));
    }
}

/// <summary>
/// The running game's Box2D world and its bodies, kept in sync with the entities: each fixed step it
/// reads the entities, creates, changes and removes bodies and shapes, applies code's requests, steps,
/// and writes back where the bodies went.
/// </summary>
/// <remarks>
/// Code's changes are detected by comparing with what was last written, since the engine has no change
/// filters: a body remembers the Transform and velocities it last wrote, and an entity holding
/// different values was moved or accelerated by the game's code (teleported, given a velocity), which
/// Box2D is told. Engine thread: every physics system writes one resource, so they run one at a time in
/// the order added, and Box2D is called from no other thread.
/// </remarks>
internal sealed partial class PhysicsWorld2D : IDisposable
{
    /// <summary>The friction of a collider no material is given to, nor a default: Physics Material 2D's own.</summary>
    private const float DefaultFriction = 0.4f;

    /// <summary>
    /// How far a body another copy of the game moves goes in a step before it is put there rather than
    /// moved there, in meters: as far as the engine slides a predicted copy put right, past which it is
    /// a teleport.
    /// </summary>
    private const float Teleport = 2f;

    private readonly Dictionary<ulong, Body> _bodies = [];

    /// <summary>What a query asked as a player saw the world hands Box2D, reused under the query lock.</summary>
    private Box2D.Seen[] _seenBodies = new Box2D.Seen[16];
    private readonly HashSet<ulong> _seen = [];
    private readonly List<Body> _steered = [];

    /// <summary>The body each shape is on and the collider it was made of, those taken away since the last step among them until its contacts are read.</summary>
    private readonly Dictionary<Box2D.ShapeId, Owner> _owners = [];

    /// <summary>The shapes taken away since the last step, whose contacts ending that step tells of.</summary>
    private readonly List<Box2D.ShapeId> _retired = [];

    /// <summary>How many pairs of shapes touch between each two bodies, the lower entity first.</summary>
    private readonly Dictionary<(ulong, ulong), int> _touching = [];

    /// <summary>How many shapes of a body are in each trigger, by the trigger's entity.</summary>
    private readonly Dictionary<(ulong Trigger, ulong Other), int> _inside = [];

    /// <summary>What Box2D is asked by queries, one at a time: systems ask from several threads.</summary>
    private readonly Lock _queries = new();

    private Box2D.Touch[] _touches = new Box2D.Touch[64];
    private Box2D.WorldId _world;
    private Vector2 _gravity;
    private bool _queriesHitTriggers = true;
    private bool _queriesStartInColliders = true;

    /// <summary>The colliders particles meet, last handed this world: left as it goes.</summary>
    private ColliderCasts2D? _casts;

    /// <summary>
    /// Each body's shapes, as the collider systems found them this step - its own colliders' and those
    /// of the entities under it that are on no body nearer - before materials and layers.
    /// </summary>
    internal Dictionary<ulong, List<ShapeSpec>> Shapes { get; } = [];

    /// <summary>Where each entity with a collider and no body at or above it is, as its GlobalTransform says: ground's place.</summary>
    internal Dictionary<ulong, Pose2D> Placed { get; } = [];

    /// <summary>The layer of each entity not on Default, as the layer system found it this step.</summary>
    internal Dictionary<ulong, int> Layers { get; } = [];

    /// <summary>Each entity with a Rigidbody 2D, and its Transform's scale across X and Y: the body's own units in its shapes'.</summary>
    internal Dictionary<ulong, Vector2> Bodies { get; } = [];

    /// <summary>Each entity with a parent, the parent, and where its Transform puts it in the parent's units.</summary>
    internal Dictionary<ulong, (ulong Parent, Frame2D Local)> Parents { get; } = [];

    /// <summary>Each entity with children, and where its Transform puts it: the top of a hierarchy, a body's parent's place reached from.</summary>
    internal Dictionary<ulong, Frame2D> Holders { get; } = [];

    /// <summary>
    /// Each networked body this copy of the game does not move, as the network system found it this
    /// step: a Kinematic body where its Transform puts it, written by the network, not by physics.
    /// </summary>
    internal HashSet<ulong> Followers { get; } = [];

    /// <summary>How many bodies there are: those with a Rigidbody 2D and ground.</summary>
    internal int BodyCount => _bodies.Count;

    /// <summary>How many shapes are kept by their ids: every body's, and those taken away until the step after.</summary>
    internal int ShapeCount => _owners.Count;

    /// <summary>How many times a body's shapes have been made, or made again: what a change that changes nothing must not add to.</summary>
    internal int ShapesMade { get; private set; }

    /// <summary>
    /// One fixed step: the bodies of <paramref name="chunks"/> - Transform and Rigidbody 2D, written -
    /// and ground made, changed and taken away as the entities are now, what <paramref name="asked"/>
    /// done, Box2D stepped by <paramref name="step"/>, where each body went written back, and what
    /// touched told to <paramref name="asked"/>.
    /// </summary>
    internal void Step(World world, in Physics2DSettings settings, ChunkCollection chunks, float step, Physics2D asked)
    {
        Begin(settings);

        // The world particles meet while the game plays.
        Offer(ColliderCasts2D.Of(world));

        _seen.Clear();
        foreach (Chunk chunk in chunks)
        {
            Span<Transform> transforms = chunk.GetSpan<Transform>(0);
            Span<Rigidbody2D> rigidbodies = chunk.GetSpan<Rigidbody2D>(1);
            ReadOnlySpan<ulong> entities = chunk.Entities;
            for (int row = 0; row < entities.Length; row++)
            {
                Moved(world, settings, entities[row], ref transforms[row], rigidbodies[row]);
            }
        }

        Placing(world, settings);
        Stepping(world, settings, chunks, step, asked);
        Forget();
    }

    /// <summary>Has the engine's casts meet this world's colliders, <paramref name="colliders"/> left meeting nothing as it goes.</summary>
    internal void Offer(ColliderCasts2D colliders)
    {
        _casts = colliders;
        colliders.Use(_world);
    }

    /// <summary>
    /// The bodies of <paramref name="chunks"/> - Transform and Rigidbody 2D, read - and ground made,
    /// changed and taken away as the entities are now, as a step does, and nothing more: nothing done
    /// that code asked, no step, nothing written back and nothing told. What particles meet in the
    /// Scene panel while the game is edited; see <see cref="Particles2DEditing"/>.
    /// </summary>
    internal void Sync(World world, in Physics2DSettings settings, ChunkCollection chunks)
    {
        Begin(settings);
        _seen.Clear();
        foreach (Chunk chunk in chunks)
        {
            ReadOnlySpan<Transform> transforms = chunk.GetReadOnlySpan<Transform>(0);
            ReadOnlySpan<Rigidbody2D> rigidbodies = chunk.GetReadOnlySpan<Rigidbody2D>(1);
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

    /// <summary>Lets go of what the systems found this step, which the next finds again.</summary>
    internal void Forget()
    {
        Shapes.Clear();
        Placed.Clear();
        Layers.Clear();
        Bodies.Clear();
        Parents.Clear();
        Holders.Clear();
        Characters.Clear();
        Followers.Clear();
        Joints.Clear();
        GroundScales.Clear();
        Effectors.Clear();
    }

    /// <summary>The Box2D world made where there is none, with what the settings say of it.</summary>
    private void Begin(in Physics2DSettings settings)
    {
        _queriesHitTriggers = settings.QueriesHitTriggers;
        _queriesStartInColliders = settings.QueriesStartInColliders;
        if (!_world.Known)
        {
            // A world unit is a meter, which Box2D is tuned for; said at every world, as Box2D keeps it
            // for every world it has.
            _world = Box2D.CreateWorld(settings.Gravity.X, settings.Gravity.Y, 1f);
            _gravity = settings.Gravity;
        }
        else if (settings.Gravity != _gravity)
        {
            Box2D.SetGravity(_world, new Box2D.Vec2(settings.Gravity.X, settings.Gravity.Y));
            _gravity = settings.Gravity;

            // What rests sleeps, and Box2D wakes nothing for the pull changing.
            foreach (Body body in _bodies.Values)
            {
                if (body.Type != BodyType2D.Static)
                {
                    Box2D.SetAwake(body.Id, true);
                }
            }
        }
    }

    /// <summary>Ground made and placed, and what is no longer a body, or no longer there, taken away.</summary>
    private void Placing(World world, in Physics2DSettings settings)
    {
        // Ground: what has colliders and no Rigidbody 2D.
        foreach ((ulong entity, Pose2D placed) in Placed)
        {
            if (!_seen.Contains(entity))
            {
                Grounded(world, settings, entity, placed);
            }
        }

        // What is no longer a body, or no longer there, its joints going with it.
        foreach (ulong gone in _bodies.Keys.Where(entity => !_seen.Contains(entity)).ToList())
        {
            Box2D.DestroyBody(_bodies[gone].Id);
            _retired.AddRange(_bodies[gone].ShapeIds);
            _bodies.Remove(gone);
        }
    }

    /// <summary>
    /// The rest of a step: the joints, what code asked, Box2D stepped by <paramref name="step"/>, where
    /// each body went written back to <paramref name="chunks"/>, and what touched told.
    /// </summary>
    private void Stepping(World world, in Physics2DSettings settings, ChunkCollection chunks, float step, Physics2D asked)
    {
        // The joints between them, now that every body there is this step is there; and the one-way
        // platforms and the pairs that do not meet, as the shim asks them of each contact.
        Join();
        SayUnheld(world);
        Tell();

        foreach (Physics2D.Command command in asked.Take())
        {
            Do(command);
        }

        // Where code asked a body to be by the end of the step, its place and its turn together: the
        // velocities that take it there, its own put back after, so it stops there.
        foreach (Body body in _steered)
        {
            Box2D.Pose now = Box2D.GetPose(body.Id);
            var target = new Box2D.Pose(
                body.TargetPosition is { } position ? new Box2D.Vec2(position.X, position.Y) : now.Position,
                body.TargetAngle is { } angle ? Box2D.Rot.Of(angle) : now.Rotation);
            body.HeldLinear = Box2D.GetLinearVelocity(body.Id);
            body.HeldAngular = Box2D.GetAngularVelocity(body.Id);
            Box2D.SetTargetPose(body.Id, target, step);
        }

        // Each body another copy of the game moves sent where the network put it, before what stands on
        // it is carried with it.
        foreach (Body body in _bodies.Values)
        {
            if (body.Follows)
            {
                Follow(body, step);
            }
        }

        // Each character slid to where it goes, after code's asking and what it stands on is set going;
        // one put somewhere since the last step from what it stands on there.
        foreach (Body body in _bodies.Values)
        {
            if (body.Mover is { } mover && !body.Follows)
            {
                if (mover.Teleported)
                {
                    Landed(body, mover, settings);
                }

                MoveCharacter(body, mover, settings, step, again: false);
            }
        }

        foreach (Body body in _bodies.Values)
        {
            if (body.Interpolate)
            {
                body.Previous = body.Current;
            }
        }

        // How fast each body went into the step, which a collision it begins says it hit at.
        foreach (Body body in _bodies.Values)
        {
            if (body.Type != BodyType2D.Static)
            {
                body.LinearBefore = Box2D.GetLinearVelocity(body.Id);
                body.AngularBefore = Box2D.GetAngularVelocity(body.Id);
            }
        }

        Drive();
        Box2D.Step(_world, step, Math.Max(settings.SubSteps, 1));
        Steps++;
        JointBroken2D[] broken = Broke();
        Contacts touched = Touched();
        asked.Stepped(broken.Length == 0 ? touched : touched with { JointsBroken = broken });

        // And what each stands on and touches, where the step left it and everything else.
        foreach (Body body in _bodies.Values)
        {
            if (body.Mover is { } mover)
            {
                Probe(body, mover, settings);
            }
        }

        foreach (Body body in _steered)
        {
            Box2D.SetLinearVelocity(body.Id, body.HeldLinear);
            Box2D.SetAngularVelocity(body.Id, body.HeldAngular);
            body.TargetPosition = null;
            body.TargetAngle = null;
        }

        _steered.Clear();

        foreach (Chunk chunk in chunks)
        {
            Span<Transform> transforms = chunk.GetSpan<Transform>(0);
            Span<Rigidbody2D> rigidbodies = chunk.GetSpan<Rigidbody2D>(1);
            ReadOnlySpan<ulong> entities = chunk.Entities;
            for (int row = 0; row < entities.Length; row++)
            {
                if (_bodies.TryGetValue(entities[row], out Body? body) && body.Type != BodyType2D.Static && !body.Follows)
                {
                    WriteBack(body, ref transforms[row], ref rigidbodies[row]);
                }
            }
        }
    }

    /// <summary>
    /// The body a collider of <paramref name="entity"/> is on, as <see cref="Bodies"/> and
    /// <see cref="Parents"/> say this step: the nearest entity with a Rigidbody 2D at or above it, and
    /// where the collider's own units are in that body's shapes', from the Transforms between, never
    /// from the GlobalTransforms, whose numbers a turning body moves in the last place. False where
    /// there is none, and the collider is ground of its own.
    /// </summary>
    internal bool BodyOf(ulong entity, out ulong body, out Frame2D frame)
    {
        frame = Frame2D.Identity;
        ulong at = entity;

        // As far up as there are parents, so a loop in the hierarchy ends.
        for (int up = 0; up <= Parents.Count; up++)
        {
            if (Bodies.TryGetValue(at, out Vector2 scale))
            {
                body = at;
                frame = frame.Then(Frame2D.Scaled(scale));
                return true;
            }

            if (!Parents.TryGetValue(at, out (ulong Parent, Frame2D Local) above))
            {
                break;
            }

            frame = frame.Then(above.Local);
            at = above.Parent;
        }

        body = 0;
        frame = Frame2D.Identity;
        return false;
    }

    /// <summary>
    /// Where <paramref name="entity"/>'s parent puts its own units in the world, as <see cref="Parents"/>
    /// and <see cref="Holders"/> say this step: the Transforms above it put together, as Bevy makes a
    /// GlobalTransform; nothing moved for an entity with no parent. From the Transforms, as the
    /// parent's GlobalTransform is worked out only after the frame's steps, so a parent moved since is
    /// where its Transform puts it.
    /// </summary>
    internal Frame2D ParentOf(ulong entity)
    {
        Frame2D frame = Frame2D.Identity;
        if (!Parents.TryGetValue(entity, out (ulong Parent, Frame2D Local) above))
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

            if (Holders.TryGetValue(at, out Frame2D top))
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
    /// parent's flip put in its Y, as <see cref="Frame2D.Parts"/> puts one. Its Transform's alone with
    /// no parent, a flip of its own kept where it is.
    /// </summary>
    internal Vector2 ScaleOf(ulong entity, in Transform transform)
    {
        var scale = new Vector2(transform.ScaleX, transform.ScaleY);
        Frame2D parent = ParentOf(entity);
        if (parent == Frame2D.Identity)
        {
            return scale;
        }

        Frame2D own = Frame2D.Of(transform);
        float across = parent.Direction(new Vector2(own.Xx, own.Xy)).Length();
        float up = parent.Direction(new Vector2(own.Yx, own.Yy)).Length();
        return new Vector2(MathF.CopySign(across, scale.X), MathF.CopySign(up, scale.Y) * (parent.Flips ? -1f : 1f));
    }

    /// <summary>The shapes found of <paramref name="body"/> this step, made a list where it has none.</summary>
    internal List<ShapeSpec> ShapesOf(ulong body)
    {
        if (!Shapes.TryGetValue(body, out List<ShapeSpec>? shapes))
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
        if (!_bodies.TryGetValue(entity, out Body? body) || !body.Interpolate || body.Type == BodyType2D.Static || body.Follows)
        {
            return false;
        }

        // Moved or turned by the game's code since physics wrote it, as its fixed systems do after the
        // step: what code changed is drawn where code put it at once, and the next step puts it there,
        // as the Transform written here no longer says it.
        RawTransform raw = Raw(transform);
        if (raw != body.Written)
        {
            Pose2D pose = body.Parent.Place(PoseOf(transform));
            body.Previous = Asked(body.Written, raw, pose, body.Previous);
            body.Current = Asked(body.Written, raw, pose, body.Current);
            body.Asked = true;
        }

        Write(body.Parent.Unplace(Pose2D.Lerp(body.Previous, body.Current, Math.Clamp(between, 0f, 1f))), ref transform);
        body.Written = Raw(transform);
        return true;
    }

    /// <summary>
    /// Whether the colliders of two entities touch, or one is in the other's trigger, as the last step
    /// left them; see <see cref="Physics2D.IsTouching"/>.
    /// </summary>
    internal bool IsTouching(ulong a, ulong b) =>
        _touching.ContainsKey(Pair(a, b)) || _inside.ContainsKey((a, b)) || _inside.ContainsKey((b, a));

    /// <summary>The nearest collider on <paramref name="layers"/> a ray from <paramref name="origin"/> along <paramref name="translation"/> hits.</summary>
    internal unsafe RaycastHit2D? CastRay(Vector2 origin, Vector2 translation, LayerMask layers, ReadOnlySpan<NetSeen> seen)
    {
        Box2D.Hit hit;
        bool found;
        lock (_queries)
        {
            if (!_world.Known)
            {
                return null;
            }

            int bodies = SeenBodies(seen);
            fixed (Box2D.Seen* elsewhere = _seenBodies)
            {
                found = Box2D.CastRay(_world, origin.X, origin.Y, translation.X, translation.Y, layers.Bits, _queriesHitTriggers, _queriesStartInColliders, elsewhere, bodies, &hit);
            }
        }

        return found ? HitOf(hit, translation) : null;
    }

    /// <summary>Every entity a ray hits on <paramref name="layers"/>, the nearest first, each once where it is first hit.</summary>
    internal unsafe RaycastHit2D[] CastRayAll(Vector2 origin, Vector2 translation, LayerMask layers, ReadOnlySpan<NetSeen> seen)
    {
        var hits = new Box2D.Hit[16];
        int count;
        lock (_queries)
        {
            if (!_world.Known)
            {
                return [];
            }

            int bodies = SeenBodies(seen);
            fixed (Box2D.Seen* elsewhere = _seenBodies)
            {
                fixed (Box2D.Hit* first = hits)
                {
                    count = Box2D.CastRayAll(_world, origin.X, origin.Y, translation.X, translation.Y, layers.Bits, _queriesHitTriggers, _queriesStartInColliders, elsewhere, bodies, first, hits.Length);
                }

                if (count > hits.Length)
                {
                    hits = new Box2D.Hit[count];
                    fixed (Box2D.Hit* first = hits)
                    {
                        count = Box2D.CastRayAll(_world, origin.X, origin.Y, translation.X, translation.Y, layers.Bits, _queriesHitTriggers, _queriesStartInColliders, elsewhere, bodies, first, hits.Length);
                    }
                }
            }
        }

        var nearest = new Dictionary<ulong, Box2D.Hit>();
        foreach (Box2D.Hit hit in hits.AsSpan(0, Math.Min(count, hits.Length)))
        {
            if (!nearest.TryGetValue(hit.Entity, out Box2D.Hit kept) || hit.Fraction < kept.Fraction)
            {
                nearest[hit.Entity] = hit;
            }
        }

        return [.. nearest.Values.OrderBy(hit => hit.Fraction).Select(hit => HitOf(hit, translation))];
    }

    /// <summary>
    /// The nearest collider on <paramref name="layers"/> a shape - the hull of <paramref name="points"/>
    /// in world space, rounded by <paramref name="radius"/> - meets swept along <paramref name="translation"/>.
    /// </summary>
    internal unsafe RaycastHit2D? CastShape(ReadOnlySpan<Vector2> points, float radius, Vector2 translation, LayerMask layers, ReadOnlySpan<NetSeen> seen)
    {
        Span<Box2D.Vec2> corners = stackalloc Box2D.Vec2[points.Length];
        for (int at = 0; at < points.Length; at++)
        {
            corners[at] = new Box2D.Vec2(points[at].X, points[at].Y);
        }

        Box2D.Hit hit;
        bool found;
        lock (_queries)
        {
            if (!_world.Known)
            {
                return null;
            }

            int bodies = SeenBodies(seen);
            fixed (Box2D.Seen* elsewhere = _seenBodies)
            fixed (Box2D.Vec2* first = corners)
            {
                found = Box2D.CastShape(_world, first, corners.Length, radius, translation.X, translation.Y, layers.Bits, _queriesHitTriggers, _queriesStartInColliders, elsewhere, bodies, &hit);
            }
        }

        return found ? HitOf(hit, translation) : null;
    }

    /// <summary>
    /// The entities whose colliders on <paramref name="layers"/> are in or touch a shape - the hull of
    /// <paramref name="points"/> in world space, rounded by <paramref name="radius"/> - each once.
    /// </summary>
    internal unsafe ulong[] Overlap(ReadOnlySpan<Vector2> points, float radius, LayerMask layers, ReadOnlySpan<NetSeen> seen)
    {
        Span<Box2D.Vec2> corners = stackalloc Box2D.Vec2[points.Length];
        for (int at = 0; at < points.Length; at++)
        {
            corners[at] = new Box2D.Vec2(points[at].X, points[at].Y);
        }

        var found = new ulong[16];
        int count;
        lock (_queries)
        {
            if (!_world.Known)
            {
                return [];
            }

            int bodies = SeenBodies(seen);
            fixed (Box2D.Seen* elsewhere = _seenBodies)
            fixed (Box2D.Vec2* first = corners)
            {
                fixed (ulong* entities = found)
                {
                    count = Box2D.Overlap(_world, first, corners.Length, radius, layers.Bits, _queriesHitTriggers, elsewhere, bodies, entities, found.Length);
                }

                if (count > found.Length)
                {
                    found = new ulong[count];
                    fixed (ulong* entities = found)
                    {
                        count = Box2D.Overlap(_world, first, corners.Length, radius, layers.Bits, _queriesHitTriggers, elsewhere, bodies, entities, found.Length);
                    }
                }
            }
        }

        return [.. found.Take(Math.Min(count, found.Length)).Distinct()];
    }

    /// <summary>
    /// The bodies of the entities a player saw elsewhere, into <see cref="_seenBodies"/>, each moved as its entity
    /// moved from where the last step left it to where the player saw it: how many. Under the query lock.
    /// </summary>
    private int SeenBodies(ReadOnlySpan<NetSeen> seen)
    {
        int count = 0;
        foreach (NetSeen entity in seen)
        {
            if (!_bodies.TryGetValue(entity.Entity, out Body? body))
            {
                continue;
            }

            // Moved as its entity moved since, whatever stands between the two; turned about Z alone, as every
            // pose here is.
            float angle = 2f * MathF.Atan2(entity.Rotation.Z, entity.Rotation.W);
            Box2D.Rot turn = Box2D.Rot.Of(angle - body.Current.Angle);
            Vector2 now = new(body.Current.X, body.Current.Y);
            Vector2 turned = new((turn.Cos * now.X) - (turn.Sin * now.Y), (turn.Sin * now.X) + (turn.Cos * now.Y));
            if (count == _seenBodies.Length)
            {
                Array.Resize(ref _seenBodies, _seenBodies.Length * 2);
            }

            _seenBodies[count++] = new Box2D.Seen
            {
                Body = body.Id,
                Shift = new Box2D.Vec2(entity.Position.X - turned.X, entity.Position.Y - turned.Y),
                Turn = turn,
            };
        }

        return count;
    }

    /// <summary>Lets go of the Box2D world, and every body in it, particles left meeting it first.</summary>
    public void Dispose()
    {
        lock (_queries)
        {
            if (_world.Known)
            {
                _casts?.Leave(_world);
                Box2D.DestroyWorld(_world);
                _world = default;
            }
        }

        _casts = null;

        _bodies.Clear();
        _owners.Clear();
        _retired.Clear();
        _touching.Clear();
        _inside.Clear();
        ForgetJoints();
        ForgetOneWays();
        ForgetTileOutlines();
    }

    /// <summary>
    /// A hit as a query gives it back, how far along in meters: where it started inside what it hit,
    /// which Box2D gives no normal, its normal back along the way it was going.
    /// </summary>
    private static RaycastHit2D HitOf(in Box2D.Hit hit, Vector2 translation)
    {
        var normal = new Vector2(hit.Normal.X, hit.Normal.Y);
        return new RaycastHit2D(
            hit.Entity,
            hit.Collider,
            new Vector2(hit.Point.X, hit.Point.Y),
            normal == Vector2.Zero ? -Vector2.Normalize(translation) : normal,
            hit.Fraction * translation.Length());
    }

    /// <summary>
    /// What touched in the step just taken, body by body: two bodies enter as the first pair of their
    /// shapes begins touching and exit as the last ends, and a body enters a trigger as the first of its
    /// shapes goes in and exits as the last comes out, so shapes made again as a collider changes, which
    /// end and begin in one step, neither exit nor enter. What began is counted before what ended, so a
    /// touch that began and ended in the step is both.
    /// </summary>
    private unsafe Contacts Touched()
    {
        List<Collision2D>? entered = null;
        List<Collision2D>? exited = null;
        List<Trigger2D>? went = null;
        List<Trigger2D>? came = null;

        // A contact is Box2D's only where one of its bodies is dynamic (b2ShouldBodiesCollide, body.c),
        // so every one that ends began, and none is ground in ground; and never between two shapes of
        // one body (b2PairQueryCallback, broad_phase.c).
        int began = Read(&Box2D.ContactsBegan);
        for (int at = 0; at < began; at++)
        {
            Box2D.Touch touch = _touches[at];
            if (Owners(touch, out Owner a, out Owner b) && Counted(_touching, Pair(a.Body.Entity, b.Body.Entity), +1) == 1)
            {
                var point = new Vector2(touch.Point.X, touch.Point.Y);
                (entered ??= []).Add(new Collision2D(a.Body.Entity, b.Body.Entity, a.Collider, b.Collider, point, new Vector2(touch.Normal.X, touch.Normal.Y))
                {
                    RelativeVelocity = Before(b.Body, point) - Before(a.Body, point),
                });
            }
        }

        int ended = Read(&Box2D.ContactsEnded);
        for (int at = 0; at < ended; at++)
        {
            Box2D.Touch touch = _touches[at];
            if (Owners(touch, out Owner a, out Owner b) && Counted(_touching, Pair(a.Body.Entity, b.Body.Entity), -1) == 0)
            {
                (exited ??= []).Add(new Collision2D(a.Body.Entity, b.Body.Entity, a.Collider, b.Collider, default, default));
            }
        }

        // A trigger finds every shape over it, ground in ground among them, which is no trigger's
        // entering and so none's leaving; never one of its own body's (b2SensorQueryCallback, sensor.c).
        int into = Read(&Box2D.SensorsBegan);
        for (int at = 0; at < into; at++)
        {
            Box2D.Touch touch = _touches[at];
            if (Owners(touch, out Owner trigger, out Owner other) && Moves(trigger.Body, other.Body) && !Ignores(trigger, other) && Counted(_inside, (trigger.Collider, other.Body.Entity), +1) == 1)
            {
                (went ??= []).Add(new Trigger2D(trigger.Collider, other.Body.Entity, other.Collider));
            }
        }

        int outOf = Read(&Box2D.SensorsEnded);
        for (int at = 0; at < outOf; at++)
        {
            Box2D.Touch touch = _touches[at];
            if (Owners(touch, out Owner trigger, out Owner other) && _inside.ContainsKey((trigger.Collider, other.Body.Entity)) && Counted(_inside, (trigger.Collider, other.Body.Entity), -1) == 0)
            {
                (came ??= []).Add(new Trigger2D(trigger.Collider, other.Body.Entity, other.Collider));
            }
        }

        // What was taken away has told of its last contacts.
        foreach (Box2D.ShapeId shape in _retired)
        {
            _owners.Remove(shape);
        }

        _retired.Clear();

        return entered is null && exited is null && went is null && came is null
            ? Contacts.None
            : new Contacts([.. entered ?? []], [.. exited ?? []], [.. went ?? []], [.. came ?? []]);
    }

    /// <summary>One of Box2D's lists of the last step's touches, copied into the buffer, which is made room for: how many there are.</summary>
    private unsafe int Read(delegate*<Box2D.WorldId, Box2D.Touch*, int, int> read)
    {
        int count;
        fixed (Box2D.Touch* first = _touches)
        {
            count = read(_world, first, _touches.Length);
        }

        if (count > _touches.Length)
        {
            _touches = new Box2D.Touch[count];
            fixed (Box2D.Touch* first = _touches)
            {
                count = read(_world, first, _touches.Length);
            }
        }

        return count;
    }

    /// <summary>The bodies and colliders of a touch's two shapes: false where either is no shape of this world's.</summary>
    private bool Owners(in Box2D.Touch touch, out Owner a, out Owner b) =>
        _owners.TryGetValue(touch.A, out a) & _owners.TryGetValue(touch.B, out b);

    /// <summary>Whether either of two bodies is not ground: ground in ground touches nothing.</summary>
    private static bool Moves(Body a, Body b) => a.Type != BodyType2D.Static || b.Type != BodyType2D.Static;

    /// <summary>A count moved by <paramref name="by"/>, gone at zero: what it is now.</summary>
    private static int Counted<TKey>(Dictionary<TKey, int> counts, TKey key, int by)
        where TKey : notnull
    {
        int now = counts.GetValueOrDefault(key) + by;
        if (now <= 0)
        {
            counts.Remove(key);
            return 0;
        }

        counts[key] = now;
        return now;
    }

    /// <summary>Two entities, the lower first, as a pair is kept whichever way Box2D names it.</summary>
    private static (ulong, ulong) Pair(ulong a, ulong b) => a < b ? (a, b) : (b, a);

    /// <summary>An entity with a Rigidbody 2D, as it is now: its body made or changed to be it.</summary>
    private void Moved(World world, in Physics2DSettings settings, ulong entity, ref Transform transform, in Rigidbody2D rigidbody)
    {
        _seen.Add(entity);
        RawTransform raw = Raw(transform);
        Frame2D parent = ParentOf(entity);
        Pose2D pose = parent.Place(PoseOf(transform));
        Body body = Made(entity, rigidbody.Type, pose);

        // Another copy of the game moves it: a Kinematic body sent where its Transform puts it, which
        // the network writes, drawn there, and none of what the step leaves of it written. Given back,
        // it is where its Transform and Rigidbody 2D say from then on.
        bool follows = Followers.Contains(entity);
        bool released = body.Follows && !follows;
        body.Follows = follows;
        body.Following = pose;
        body.Layer = Layers.GetValueOrDefault(entity, LayerSettings.Default);
        body.Interpolate = !follows && rigidbody.Interpolate == Interpolation2D.Interpolate;

        // Its parent moved, turned or scaled since the last step: a Kinematic or Static body goes with
        // it, as its Transform puts it; a Dynamic one stays where the world has it, as no parent
        // carries one, its Transform written to say so after the step.
        bool carried = parent != body.Parent && body.Type != BodyType2D.Dynamic;
        body.Parent = parent;

        // A character is moved as a Kinematic body whatever its Type says; where it goes is its velocity,
        // which it is moved by below rather than Box2D, never turned.
        bool character = Characters.TryGetValue(entity, out CharacterController2D controller);
        body.Mover = character ? body.Mover ?? new Mover() : null;
        if (body.Mover is { } mover)
        {
            mover.Settings = controller;
            mover.Velocity = rigidbody.LinearVelocity;
        }

        var held = new BodySettings(character || follows ? BodyType2D.Kinematic : rigidbody.Type, rigidbody.Mass, rigidbody.GravityScale, rigidbody.LinearDamping, rigidbody.AngularDamping, rigidbody.FreezeRotation, rigidbody.CollisionDetection == CollisionDetection2D.Continuous, rigidbody.UseAutoMass);
        bool reshaped = Shaped(world, settings, entity, body);
        if (held.Type != body.Type)
        {
            Box2D.SetType(body.Id, TypeOf(held.Type));
            body.Type = held.Type;
            reshaped = true;
        }

        if (held != body.Settings)
        {
            Box2D.SetGravityScale(body.Id, held.GravityScale);
            Box2D.SetLinearDamping(body.Id, MathF.Max(held.LinearDamping, 0f));
            Box2D.SetAngularDamping(body.Id, MathF.Max(held.AngularDamping, 0f));
            Box2D.SetFixedRotation(body.Id, held.FreezeRotation);
            Box2D.SetBullet(body.Id, held.Continuous);
            Box2D.SetAwake(body.Id, true);
            body.Settings = held;
            reshaped = true;
        }

        if (reshaped)
        {
            Weigh(body);
        }

        if (follows)
        {
            return;
        }

        // Moved by the game's code since physics wrote it: there at once, and awake, as Box2D sets a
        // body somewhere without waking it; awake, it wakes what rests on it and what it now meets.
        if (raw != body.Written || body.Asked || carried || released)
        {
            // What code left as it was stays as the body is: an interpolated body's Transform says
            // where it is drawn, behind where it is.
            if (!carried && !released)
            {
                pose = Asked(body.Written, raw, pose, body.Current);
            }

            Box2D.SetPose(body.Id, new Box2D.Vec2(pose.X, pose.Y), Box2D.Rot.Of(pose.Angle));
            Box2D.SetAwake(body.Id, true);
            body.Written = raw;
            body.Previous = pose;
            body.Current = pose;
            body.Asked = false;
            if (body.Mover is { } put)
            {
                put.Teleported = true;
            }
        }

        // Sped up or stopped by the game's code since physics wrote it.
        if (rigidbody.LinearVelocity != body.LinearWritten || rigidbody.AngularVelocity != body.AngularWritten || released)
        {
            Box2D.SetLinearVelocity(body.Id, new Box2D.Vec2(rigidbody.LinearVelocity.X, rigidbody.LinearVelocity.Y));
            Box2D.SetAngularVelocity(body.Id, rigidbody.AngularVelocity * (MathF.PI / 180f));
            body.LinearWritten = rigidbody.LinearVelocity;
            body.AngularWritten = rigidbody.AngularVelocity;
        }
    }

    /// <summary>An entity with colliders and no Rigidbody 2D: ground, a static body where its GlobalTransform puts it.</summary>
    private void Grounded(World world, in Physics2DSettings settings, ulong entity, Pose2D placed)
    {
        _seen.Add(entity);
        Body body = Made(entity, BodyType2D.Static, placed);
        if (body.Type != BodyType2D.Static)
        {
            Box2D.SetType(body.Id, TypeOf(BodyType2D.Static));
            body.Type = BodyType2D.Static;
            body.Settings = default;
        }

        Shaped(world, settings, entity, body);
        if (placed != body.Ground)
        {
            // Ground is in no island, so what rested on it where it was, and what sleeps where it is put,
            // is woken by hand.
            Box2D.WakeAround(body.Id);
            Box2D.SetPose(body.Id, new Box2D.Vec2(placed.X, placed.Y), Box2D.Rot.Of(placed.Angle));
            Box2D.WakeAround(body.Id);
            body.Ground = placed;
        }
    }

    /// <summary>The body of <paramref name="entity"/>, made where it has none.</summary>
    private Body Made(ulong entity, BodyType2D type, Pose2D pose)
    {
        if (_bodies.TryGetValue(entity, out Body? body))
        {
            return body;
        }

        body = new Body(Box2D.CreateBody(_world, TypeOf(type), pose.X, pose.Y, pose.Angle, entity), entity)
        {
            Type = type,
            Ground = pose,
            Previous = pose,
            Current = pose,
            Settings = new BodySettings(type, 1f, 1f, 0f, 0f, false, false, false),
        };

        // As Box2D starts one, so the first step sets what the entity says.
        Box2D.SetGravityScale(body.Id, 1f);
        _bodies[entity] = body;
        return body;
    }

    /// <summary>
    /// A body's shapes made again where what its colliders say - sizes, places on it, materials, each
    /// collider's layer and what that meets - is not what they were made of.
    /// </summary>
    /// <returns>Whether they were made again, and its mass is to be worked out again.</returns>
    private bool Shaped(World world, in Physics2DSettings settings, ulong entity, Body body)
    {
        List<ShapeSpec> found = Shapes.TryGetValue(entity, out List<ShapeSpec>? listed) ? listed : [];
        var made = new List<ShapeSpec>(found.Count);
        foreach (ShapeSpec spec in found)
        {
            (float friction, float restitution) = MaterialOf(world, settings, spec.Material);
            int layer = Layers.GetValueOrDefault(spec.Collider, LayerSettings.Default);
            made.Add(spec with { Friction = friction, Restitution = restitution, Category = 1ul << layer, Mask = settings.Collisions.MetBy(layer).Bits });
        }

        if (body.Mover is { } mover)
        {
            Fitted(mover, entity, made);
        }

        if (body.Made is not null && made.SequenceEqual(body.Made))
        {
            return false;
        }

        foreach (Box2D.ShapeId shape in body.ShapeIds)
        {
            Box2D.DestroyShape(shape, false);
        }

        _retired.AddRange(body.ShapeIds);
        body.ShapeIds.Clear();
        ShapesMade++;
        foreach (ShapeSpec spec in made)
        {
            Make(body, spec);
        }

        body.Made = made;

        // What it touched Box2D wakes as the old shapes go; what it now meets, and did not before, not.
        Box2D.WakeAround(body.Id);
        return true;
    }

    /// <summary>One shape on a body, its body and its collider's entity kept as its owner.</summary>
    private unsafe void Make(Body body, ShapeSpec spec)
    {
        float density = MathF.Max(spec.Density, 0f);
        ulong category = spec.Category;
        ulong mask = spec.Mask;
        ulong collider = spec.Collider;
        switch (spec.Kind)
        {
            case ShapeKind.Box:
                Keep(Box2D.CreateBox(body.Id, spec.A, spec.B, spec.C, spec.D, spec.Angle, spec.Radius, density, spec.Friction, spec.Restitution, category, mask, spec.Sensor, collider));
                break;
            case ShapeKind.Circle:
                Keep(Box2D.CreateCircle(body.Id, spec.A, spec.B, spec.Radius, density, spec.Friction, spec.Restitution, category, mask, spec.Sensor, collider));
                break;
            case ShapeKind.Capsule:
                Keep(Box2D.CreateCapsule(body.Id, spec.A, spec.B, spec.C, spec.D, spec.Radius, density, spec.Friction, spec.Restitution, category, mask, spec.Sensor, collider));
                break;
            case ShapeKind.Polygon:
                // One shape of each convex piece, Box2D's polygons being convex and eight corners at most.
                Span<Box2D.Vec2> corners = stackalloc Box2D.Vec2[ConvexPieces.Most];
                foreach (Vector2[] piece in ConvexPieces.Of(spec.Points))
                {
                    for (int at = 0; at < piece.Length; at++)
                    {
                        corners[at] = new Box2D.Vec2(piece[at].X, piece[at].Y);
                    }

                    fixed (Box2D.Vec2* first = corners)
                    {
                        Keep(Box2D.CreatePolygon(body.Id, first, piece.Length, spec.Radius, density, spec.Friction, spec.Restitution, category, mask, spec.Sensor, collider));
                    }
                }

                break;
            case ShapeKind.Edge:
                for (int at = 1; at < spec.Points.Length; at++)
                {
                    Vector2 from = spec.Points[at - 1];
                    Vector2 to = spec.Points[at];
                    if (from != to)
                    {
                        Keep(Box2D.CreateSegment(body.Id, from.X, from.Y, to.X, to.Y, spec.Friction, spec.Restitution, category, mask, spec.Sensor, collider));
                    }
                }

                break;
        }

        void Keep(Box2D.ShapeId shape)
        {
            if (shape.Known)
            {
                body.ShapeIds.Add(shape);
                _owners[shape] = new Owner(body, collider);

                // A one-way platform's, by its slot, which every contact and the mover look up.
                if (spec.OneWay > 0)
                {
                    Box2D.SetMaterial(shape, spec.OneWay);
                }
            }
        }
    }

    /// <summary>
    /// A dynamic body's mass made what its Rigidbody 2D says, whatever its shapes' sizes: their center
    /// and the way their mass lies kept, scaled to it; or, where it uses auto mass, what its shapes'
    /// areas and densities make it, as Box2D works it out.
    /// </summary>
    private static void Weigh(Body body)
    {
        if (body.Type != BodyType2D.Dynamic)
        {
            return;
        }

        if (body.Settings.AutoMass)
        {
            Box2D.ApplyMassFromShapes(body.Id);
            return;
        }

        Box2D.MassData shaped = Box2D.GetMassData(body.Id);
        float mass = MathF.Max(body.Settings.Mass, 0.0001f);
        Box2D.SetMassData(body.Id, shaped.Mass > 0f
            ? new Box2D.MassData(mass, shaped.Center, shaped.RotationalInertia * (mass / shaped.Mass))
            : new Box2D.MassData(mass, default, 0f));
    }

    /// <summary>What a shape is made of: its own material, the settings' default, or a new Physics Material 2D's.</summary>
    private static (float Friction, float Restitution) MaterialOf(World world, in Physics2DSettings settings, AssetGuid material)
    {
        if (material.Known && world.TryData(new AssetRef<PhysicsMaterial2D>(material), out PhysicsMaterial2D own))
        {
            return (own.Friction, own.Bounciness);
        }

        return !settings.DefaultMaterial.IsNone && world.TryData(settings.DefaultMaterial, out PhysicsMaterial2D fallback)
            ? (fallback.Friction, fallback.Bounciness)
            : (DefaultFriction, 0f);
    }

    /// <summary>Does what code asked of a body, if it has one that this copy of the game moves.</summary>
    private void Do(Physics2D.Command command)
    {
        if (!_bodies.TryGetValue(command.Entity, out Body? body) || body.Type == BodyType2D.Static || body.Follows)
        {
            return;
        }

        switch (command.Kind)
        {
            case Physics2D.CommandKind.Force:
                Box2D.ApplyForce(body.Id, new Box2D.Vec2(command.Vector.X, command.Vector.Y), true);
                break;
            case Physics2D.CommandKind.Impulse:
                Box2D.ApplyImpulse(body.Id, new Box2D.Vec2(command.Vector.X, command.Vector.Y), true);
                break;
            case Physics2D.CommandKind.Torque:
                Box2D.ApplyTorque(body.Id, command.Amount, true);
                break;
            case Physics2D.CommandKind.AngularImpulse:
                Box2D.ApplyAngularImpulse(body.Id, command.Amount, true);
                break;
            case Physics2D.CommandKind.MovePosition:
                Steer(body);
                body.TargetPosition = command.Vector;
                break;
            case Physics2D.CommandKind.MoveRotation:
                Steer(body);
                body.TargetAngle = command.Amount * (MathF.PI / 180f);
                break;
        }
    }

    /// <summary>
    /// A body another copy of the game moves, sent where its Transform puts it by the step's end at the
    /// speed that takes it there, as a Kinematic body is moved, so what it meets is pushed and what
    /// stands on it carried; put there at once where that is further than a teleport.
    /// </summary>
    private static void Follow(Body body, float step)
    {
        Box2D.Pose now = Box2D.GetPose(body.Id);
        Pose2D to = body.Following;
        var going = new Vector2(to.X - now.Position.X, to.Y - now.Position.Y);
        if (going.LengthSquared() > Teleport * Teleport)
        {
            Box2D.SetPose(body.Id, new Box2D.Vec2(to.X, to.Y), Box2D.Rot.Of(to.Angle));
            Box2D.SetLinearVelocity(body.Id, default);
            Box2D.SetAngularVelocity(body.Id, 0f);
            return;
        }

        float turning = MathF.IEEERemainder(to.Angle - now.Rotation.Angle, MathF.Tau);
        Box2D.SetLinearVelocity(body.Id, new Box2D.Vec2(going.X / step, going.Y / step));
        Box2D.SetAngularVelocity(body.Id, turning / step);
    }

    /// <summary>A body among those code asked to be somewhere by the end of this step, once.</summary>
    private void Steer(Body body)
    {
        if (body.TargetPosition is null && body.TargetAngle is null)
        {
            _steered.Add(body);
        }
    }

    /// <summary>Where a step left a body, written to its Transform and its velocities to its Rigidbody 2D, and kept.</summary>
    private static void WriteBack(Body body, ref Transform transform, ref Rigidbody2D rigidbody)
    {
        Box2D.Pose pose = Box2D.GetPose(body.Id);
        body.Current = new Pose2D(pose.Position.X, pose.Position.Y, pose.Rotation.Angle);
        Write(body.Parent.Unplace(body.Current), ref transform);
        body.Written = Raw(transform);

        // A character's velocity is its own, less what it met, not how fast Box2D took it there.
        Box2D.Vec2 velocity = body.Mover is { } mover ? new Box2D.Vec2(mover.Velocity.X, mover.Velocity.Y) : Box2D.GetLinearVelocity(body.Id);
        rigidbody.LinearVelocity = new Vector2(velocity.X, velocity.Y);
        rigidbody.AngularVelocity = Box2D.GetAngularVelocity(body.Id) * (180f / MathF.PI);
        if (body.Settings.AutoMass && body.Type == BodyType2D.Dynamic)
        {
            rigidbody.Mass = Box2D.GetMass(body.Id);
        }

        body.LinearWritten = rigidbody.LinearVelocity;
        body.AngularWritten = rigidbody.AngularVelocity;
    }

    /// <summary>A Transform's place across X and Y, turned about Z, as a body's pose.</summary>
    internal static Pose2D PoseOf(in Transform transform) =>
        new(transform.TranslationX, transform.TranslationY, 2f * MathF.Atan2(transform.RotationZ, transform.RotationW));

    /// <summary>
    /// Puts a body's pose, in its parent's units, in a Transform: its X and Y, and its turn about Z;
    /// Z and scale as they are. A Transform turned about X or Y too, a sprite turned to face the
    /// other way, keeps those turns: it is turned about Z by as much as the body turned, which
    /// <see cref="PoseOf"/> reads back as the pose's angle.
    /// </summary>
    private static void Write(Pose2D pose, ref Transform transform)
    {
        transform.TranslationX = pose.X;
        transform.TranslationY = pose.Y;
        float x = transform.RotationX;
        float y = transform.RotationY;
        if (x == 0f && y == 0f)
        {
            (float sine, float cosine) = MathF.SinCos(pose.Angle * 0.5f);
            transform.Rotation = new Quaternion(0f, 0f, sine, cosine);
            return;
        }

        float z = transform.RotationZ;
        float w = transform.RotationW;
        (float s, float c) = MathF.SinCos((pose.Angle - PoseOf(transform).Angle) * 0.5f);

        // The turn about Z by that much, then the Transform's own: (0, 0, s, c) * (x, y, z, w).
        var turned = new Quaternion((c * x) - (s * y), (c * y) + (s * x), (c * z) + (s * w), (c * w) - (s * z));
        turned = Quaternion.Normalize(turned);
        transform.Rotation = turned;
    }

    private static RawTransform Raw(in Transform transform) =>
        new(transform.TranslationX, transform.TranslationY, transform.RotationZ, transform.RotationW, transform.RotationX, transform.RotationY);

    /// <summary>
    /// Where the game's code put a body by a Transform that says <paramref name="raw"/>, or <paramref name="pose"/> in
    /// the world, where physics last wrote <paramref name="written"/>: its place if code moved it, its turn if code
    /// turned it, and the rest as <paramref name="was"/>.
    /// </summary>
    private static Pose2D Asked(RawTransform written, RawTransform raw, Pose2D pose, Pose2D was)
    {
        bool moved = raw.X != written.X || raw.Y != written.Y;
        bool turned = raw.RotationZ != written.RotationZ || raw.RotationW != written.RotationW || raw.RotationX != written.RotationX || raw.RotationY != written.RotationY;
        return new Pose2D(moved ? pose.X : was.X, moved ? pose.Y : was.Y, turned ? pose.Angle : was.Angle);
    }

    private static int TypeOf(BodyType2D type) => type switch
    {
        BodyType2D.Dynamic => 2,
        BodyType2D.Kinematic => 1,
        _ => 0,
    };

    /// <summary>What a Transform said as physics last wrote it, number for number: what tells a move by the game's code from none.</summary>
    private readonly record struct RawTransform(float X, float Y, float RotationZ, float RotationW, float RotationX, float RotationY);

    /// <summary>The body a shape is on, and the entity of the collider it was made of: the body's own, or one under it.</summary>
    private readonly record struct Owner(Body Body, ulong Collider);

    /// <summary>What a Rigidbody 2D says of a body, but its velocities: what changing makes Box2D told again.</summary>
    private readonly record struct BodySettings(BodyType2D Type, float Mass, float GravityScale, float LinearDamping, float AngularDamping, bool FreezeRotation, bool Continuous, bool AutoMass);

    /// <summary>A body, and what it was last made of and last wrote.</summary>
    private sealed class Body(Box2D.BodyId id, ulong entity)
    {
        public Box2D.BodyId Id { get; } = id;

        public ulong Entity { get; } = entity;

        public BodyType2D Type { get; set; }

        public BodySettings Settings { get; set; }

        /// <summary>What its shapes were last made of; null before its first step, when they are made whatever they are.</summary>
        public List<ShapeSpec>? Made { get; set; }

        /// <summary>How it moves as a character, where its entity has a Character Controller 2D; null otherwise.</summary>
        public Mover? Mover { get; set; }

        /// <summary>Whether another copy of the game moves it, as the last step found: a Kinematic body sent where <see cref="Following"/> is.</summary>
        public bool Follows { get; set; }

        /// <summary>Where its Transform put it as the last step began: where a body another copy moves is sent.</summary>
        public Pose2D Following { get; set; }

        /// <summary>The layer its entity is on, as the last step found: what it moves among as a character.</summary>
        public int Layer { get; set; }

        public List<Box2D.ShapeId> ShapeIds { get; } = [];

        public RawTransform Written { get; set; }

        public Vector2 LinearWritten { get; set; }

        public float AngularWritten { get; set; }

        /// <summary>Its velocity going into the step, as Box2D had it.</summary>
        public Box2D.Vec2 LinearBefore { get; set; }

        /// <summary>How fast it was turning going into the step, in radians a second.</summary>
        public float AngularBefore { get; set; }

        public bool Interpolate { get; set; }

        /// <summary>
        /// Whether the game's code moved or turned it since the last step, where <see cref="Current"/> says, which its
        /// Transform, drawn between steps since, no longer does.
        /// </summary>
        public bool Asked { get; set; }

        public Pose2D Previous { get; set; }

        public Pose2D Current { get; set; }

        /// <summary>Where its parent put its units in the world last step, which its poses, the world's, are written back through: nothing moved for a body with no parent.</summary>
        public Frame2D Parent { get; set; } = Frame2D.Identity;

        public Pose2D Ground { get; set; }

        /// <summary>Where code asked it to be by the end of this step, if it did.</summary>
        public Vector2? TargetPosition { get; set; }

        /// <summary>How code asked it to be turned by the end of this step, in radians, if it did.</summary>
        public float? TargetAngle { get; set; }

        /// <summary>Its own velocities while it is steered to where code asked, put back after the step.</summary>
        public Box2D.Vec2 HeldLinear { get; set; }

        /// <inheritdoc cref="HeldLinear"/>
        public float HeldAngular { get; set; }
    }
}
