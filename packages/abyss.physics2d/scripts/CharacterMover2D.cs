using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <remarks>
/// <para>
/// Characters: the Kinematic body of an entity with a Character Controller 2D, moved by its velocity
/// as Box2D's own mover moves a capsule (gathering the planes it meets, solving the move against them
/// and sweeping it, a few times over, then clipping its velocity: Box2D 3.1.1's mover sample,
/// <c>samples/sample_character.cpp:371-407</c>), and set as the body's target for the step's end, so
/// what it pushes and what rests on it behave as with a Kinematic body.
/// </para>
/// <para>
/// Its own body's shapes are excluded from what it meets, which Box2D's mover cast cannot do, and its
/// body's shape is two slops smaller than the capsule it moves as, so what the move keeps it a slop
/// inside is not shoved away as a Kinematic body shoves what it overlaps. A Tilemap edge met from
/// inside the tiles (a hair past a column's corner) is ignored, since a polygon's inside is no surface
/// (<see cref="InsideTiles"/>); standing on it would pin a character against the column's side.
/// </para>
/// <para>
/// In a networked game a character a player predicts is moved again alone as the player's game runs
/// its steps again (<see cref="Replayed"/>), the world as it is, as Box2D can step no world back; and
/// one another copy of the game moves follows where its Transform is, still found what it stands on,
/// for what draws it.
/// </para>
/// </remarks>
internal sealed partial class PhysicsWorld2D
{
    /// <summary>Box2D's linear slop, a world unit a meter: how far shapes are let into each other (<c>constants.h:23</c>).</summary>
    private const float Slop = 0.005f;

    /// <summary>The most planes a character is kept out of at once.</summary>
    private const int MostPlanes = 16;

    /// <summary>How many times a character slides along what it meets in a step: Box2D's mover sample's five.</summary>
    private const int Slides = 5;

    /// <summary>How short a slide is the last: Box2D's mover sample's centimeter.</summary>
    private const float SlideDone = 0.01f;

    /// <summary>How near a shape is to a character's capsule to hold it off before it touches: four slops.</summary>
    private const float Near = 4f * Slop;

    /// <summary>The bodies a character pushed this step, each once however many of its shapes it met.</summary>
    private readonly List<Body> _pushed = [];

    /// <summary>Each entity with a Character Controller 2D, as the character system found it this step.</summary>
    internal Dictionary<ulong, CharacterController2D> Characters { get; } = [];

    /// <summary>
    /// What the last step left of a character, written into its Character Controller 2D: whether it
    /// stands on ground, on what, and what it touches; false for an entity that is no character.
    /// </summary>
    internal bool Stood(ulong entity, ref CharacterController2D controller)
    {
        if (!_bodies.TryGetValue(entity, out Body? body) || body.Mover is not { } mover)
        {
            return false;
        }

        controller.IsGrounded = mover.Grounded;
        controller.GroundNormal = mover.GroundNormal;
        controller.Ground = new EntityRef(mover.Ground);
        controller.OnWall = mover.OnWall;
        controller.OnCeiling = mover.OnCeiling;
        return true;
    }

    /// <summary>
    /// The capsule a character moves as: the Capsule Collider 2D on its own entity - or the
    /// circle one too short is - in its body's units, and its body's shape of it made two slops smaller.
    /// </summary>
    private static void Fitted(Mover mover, ulong entity, List<ShapeSpec> made)
    {
        mover.Shaped = false;
        for (int at = 0; at < made.Count; at++)
        {
            ShapeSpec spec = made[at];
            if (spec.Collider != entity || spec.Kind is not (ShapeKind.Capsule or ShapeKind.Circle))
            {
                continue;
            }

            mover.Center1 = new Vector2(spec.A, spec.B);
            mover.Center2 = spec.Kind == ShapeKind.Capsule ? new Vector2(spec.C, spec.D) : mover.Center1;
            mover.Radius = spec.Radius;
            mover.Shaped = true;
            made[at] = spec with { Radius = MathF.Max(spec.Radius - (2f * Slop), Slop) };
            return;
        }
    }

    /// <summary>
    /// A character a player predicts moved again as a step moved it, while the player's game runs its
    /// steps again (<see cref="GameNetwork.IsReplaying"/>): from where its Transform puts it, at its
    /// Rigidbody 2D's velocity - the server's, or the step before's - through the world as it is now,
    /// which is not stepped again, and nothing pushed. What it stands on and touches is written into
    /// its controller, and where it went and its velocity back, as a step writes them.
    /// </summary>
    internal void Replayed(ulong entity, ref Transform transform, ref Rigidbody2D rigidbody, ref CharacterController2D controller, in Physics2DSettings settings, float step)
    {
        if (!_bodies.TryGetValue(entity, out Body? body) || body.Mover is not { } mover || body.Follows)
        {
            return;
        }

        mover.Settings = controller;
        mover.Velocity = rigidbody.LinearVelocity;
        if (Raw(transform) != body.Written)
        {
            Pose2D pose = body.Parent.Place(PoseOf(transform));
            Box2D.SetPose(body.Id, new Box2D.Vec2(pose.X, pose.Y), Box2D.Rot.Of(pose.Angle));
            body.Previous = pose;
            body.Current = pose;
            body.Asked = false;
            Landed(body, mover, settings);
        }
        else if (body.Asked)
        {
            // Moved by the game's code before the frame was drawn, where its Transform no longer says.
            Pose2D pose = body.Current;
            Box2D.SetPose(body.Id, new Box2D.Vec2(pose.X, pose.Y), Box2D.Rot.Of(pose.Angle));
            body.Previous = pose;
            body.Asked = false;
            Landed(body, mover, settings);
        }

        MoveCharacter(body, mover, settings, step, again: true);
        Probe(body, mover, settings);
        WriteBack(body, ref transform, ref rigidbody);
        Stood(entity, ref controller);
    }

    /// <summary>
    /// What a character put somewhere - by code, or by its server - stands on and touches there,
    /// before it moves from it: what it stood on before is not, and nothing carried it there.
    /// </summary>
    private void Landed(Body body, Mover mover, in Physics2DSettings settings)
    {
        mover.Teleported = false;
        mover.Platform = Vector2.Zero;
        Probe(body, mover, settings);
    }

    /// <summary>
    /// A character moved where its velocity takes it in this step, and told to Box2D to be there by
    /// the step's end: pulled by gravity off the ground, slid along what it meets, stepped up onto a
    /// ledge, kept to the ground going down, carried by what it stands on, and what it walks into pushed.
    /// Moved <paramref name="again"/>, in a step run again, it pushes nothing and nothing bears its
    /// weight, as the step did both as it was first run, and it is put where it goes at once, as no
    /// Box2D step follows.
    /// </summary>
    private void MoveCharacter(Body body, Mover mover, in Physics2DSettings settings, float step, bool again)
    {
        Box2D.Pose pose = Box2D.GetPose(body.Id);
        var start = new Vector2(pose.Position.X, pose.Position.Y);
        Vector2 up = Up(settings.Gravity);
        CharacterController2D controller = mover.Settings;
        float walkable = Walkable(controller);
        ulong layers = settings.Collisions.MetBy(body.Layer).Bits;
        Vector2 velocity = mover.Velocity;
        Vector2 gravity = settings.Gravity * body.Settings.GravityScale;

        // On the ground and going along it rather than off it, it stands, and the ground holds its weight.
        bool standing = mover.Grounded && Standing(velocity, mover.GroundNormal, up);
        if (!standing)
        {
            velocity += gravity * step;
        }

        // What it stood on moving, it is carried with that standing, and jumping off keeps its speed;
        // standing on a dynamic body, its weight is borne by it first, as by the two together, so it
        // is carried at the speed that gives the body.
        mover.Platform = Vector2.Zero;
        Body? ground = mover.Grounded && _bodies.TryGetValue(mover.Ground, out Body? under) && under.Type != BodyType2D.Static ? under : null;
        var foot = new Box2D.Vec2(mover.GroundPoint.X, mover.GroundPoint.Y);
        if (!again && standing && ground is { Type: BodyType2D.Dynamic })
        {
            float mine = MathF.Max(body.Settings.Mass, 0f);
            float theirs = Box2D.GetMassData(ground.Id).Mass;
            float reduced = theirs > 0f ? mine * theirs / (mine + theirs) : mine;
            Vector2 weight = gravity * (reduced * step);
            Box2D.ApplyImpulseAt(ground.Id, new Box2D.Vec2(weight.X, weight.Y), foot, true);
        }

        if (ground is not null)
        {
            Box2D.Vec2 carried = Box2D.GetPointVelocity(ground.Id, foot);
            if (standing)
            {
                mover.Platform = new Vector2(carried.X, carried.Y);
            }
            else
            {
                velocity += new Vector2(carried.X, carried.Y);
            }
        }

        Vector2 at = start + (velocity * step);
        if (mover.Shaped)
        {
            var shape = new Moving(this, body, mover, pose.Rotation, layers);
            Span<Box2D.CollisionPlane> planes = stackalloc Box2D.CollisionPlane[MostPlanes];
            Span<Box2D.MoverPlane> met = stackalloc Box2D.MoverPlane[MostPlanes];
            Vector2 delta = velocity * step;
            var footing = new Ground(up, walkable, shape.Floor(start, up));
            int count = shape.Slide(start, delta, footing, planes, met, out at);
            bool stepped = standing && controller.StepOffset > 0f && Blocked(met[..count], delta, up, walkable)
                && shape.SteppedUp(start, delta, at, up, walkable, controller.StepOffset, ref at);

            if (!again)
            {
                Push(body, met[..count], velocity);
            }

            // Its speed into a wall or a ceiling taken away; the ground takes nothing, its speed down
            // taken where it stands after the step, so going up a slope or over an edge sends it no
            // higher and landing on a slope starts no slide. Stepped up a ledge, it goes on as it went.
            if (!stepped)
            {
                for (int plane = 0; plane < count; plane++)
                {
                    if (shape.Underfoot(met[plane].Point, new Vector2(met[plane].Normal.X, met[plane].Normal.Y), at, footing, out _))
                    {
                        planes[plane].ClipVelocity = 0;
                    }
                    else
                    {
                        // A slope too steep to stand on takes its speed across into it, whichever way
                        // the move slid along it: pressed into one, it would be given speed up.
                        planes[plane].Normal = Levelled(met[plane].Normal, footing);
                    }
                }

                velocity = Clipped(velocity, planes[..count]);
            }

            if (standing && controller.SnapToGround > 0f && Vector2.Dot(velocity, up) <= 0f)
            {
                at = shape.Snapped(at, footing, controller.SnapToGround);
            }

            // Carried along with what it stands on, which the step moves too, that left out of what it meets.
            if (standing && ground is not null && mover.Platform != Vector2.Zero)
            {
                at = shape.Carried(at, mover.Platform * step, ground.Id, footing);
            }
        }

        mover.Velocity = velocity;
        if (again)
        {
            Box2D.SetPose(body.Id, new Box2D.Vec2(at.X, at.Y), pose.Rotation);
            return;
        }

        // There by the step's end at the speed that takes it there, which a Kinematic body keeps to;
        // Box2D's own target pose leaves a body as it was where that speed would be a sleeping one's
        // (b2Body_SetTargetTransform, body.c:845-849), and one standing still would drift on.
        Vector2 going = (at - start) / step;
        Box2D.SetLinearVelocity(body.Id, new Box2D.Vec2(going.X, going.Y));
        Box2D.SetAngularVelocity(body.Id, 0f);
    }

    /// <summary>
    /// What a character stands on and touches where the step left it, a slop and more around its
    /// capsule: the most level ground no steeper than its Slope Limit, a wall, a ceiling. Leaving what
    /// carried it, it keeps that body's velocity.
    /// </summary>
    private void Probe(Body body, Mover mover, in Physics2DSettings settings)
    {
        bool carried = mover.Platform != Vector2.Zero;
        mover.Grounded = false;
        mover.GroundNormal = Vector2.Zero;
        mover.Ground = 0;
        mover.OnWall = false;
        mover.OnCeiling = false;
        if (mover.Shaped)
        {
            Box2D.Pose pose = Box2D.GetPose(body.Id);
            Vector2 up = Up(settings.Gravity);
            float walkable = Walkable(mover.Settings);
            ulong layers = settings.Collisions.MetBy(body.Layer).Bits;
            var shape = new Moving(this, body, mover, pose.Rotation, layers);
            var at = new Vector2(pose.Position.X, pose.Position.Y);
            var ground = new Ground(up, walkable, shape.Floor(at, up));
            Span<Box2D.MoverPlane> met = stackalloc Box2D.MoverPlane[MostPlanes];
            int count = shape.Collide(at, 2f * Slop, default, met);
            float level = walkable;
            foreach (Box2D.MoverPlane plane in met[..count])
            {
                var normal = new Vector2(plane.Normal.X, plane.Normal.Y);
                float facing = Vector2.Dot(normal, up);
                if (shape.Underfoot(plane.Point, normal, at, ground, out Vector2 surface))
                {
                    float upward = Vector2.Dot(surface, up);
                    if (!mover.Grounded || upward > level)
                    {
                        mover.Grounded = true;
                        mover.GroundNormal = surface;
                        mover.GroundPoint = new Vector2(plane.Point.X, plane.Point.Y);
                        mover.Ground = _owners.TryGetValue(plane.Shape, out Owner owner) ? owner.Body.Entity : 0;
                        level = upward;
                    }
                }
                else if (-facing >= walkable)
                {
                    mover.OnCeiling = true;
                }
                else
                {
                    mover.OnWall = true;
                }
            }
        }

        if (carried && !mover.Grounded)
        {
            mover.Velocity += mover.Platform;
            mover.Platform = Vector2.Zero;
        }

        // Standing, it goes no faster into the ground than the ground lets it, though the step left it
        // a hair above, which the next puts it down from.
        if (mover.Grounded)
        {
            Vector2 up = Up(settings.Gravity);
            mover.Velocity -= up * MathF.Min(Vector2.Dot(mover.Velocity, up), 0f);
        }
    }

    /// <summary>Whether a character on ground of this normal goes along it rather than off it: what a jump is not.</summary>
    private static bool Standing(Vector2 velocity, Vector2 ground, Vector2 up)
    {
        // As much upward as going along the slope gives it, and no more.
        var along = new Vector2(ground.Y, -ground.X);
        float climbing = MathF.Max(Vector2.Dot(along * Vector2.Dot(velocity, along), up), 0f);
        return Vector2.Dot(velocity, up) <= climbing + 0.001f;
    }

    /// <summary>Whether what stopped a move across is a wall facing it: what stepping up is for.</summary>
    private static bool Blocked(ReadOnlySpan<Box2D.MoverPlane> met, Vector2 delta, Vector2 up, float walkable)
    {
        Vector2 across = delta - (up * Vector2.Dot(delta, up));
        if (across.LengthSquared() <= Slop * Slop)
        {
            return false;
        }

        Vector2 way = Vector2.Normalize(across);
        foreach (Box2D.MoverPlane plane in met)
        {
            var normal = new Vector2(plane.Normal.X, plane.Normal.Y);
            if (Vector2.Dot(normal, up) < walkable && Vector2.Dot(normal, way) < -0.1f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Each dynamic body a character's move meets, going into it, pushed once along the plane by an
    /// impulse as the two masses say: what a crate of its own mass is pushed by, half the closing speed.
    /// </summary>
    private void Push(Body body, ReadOnlySpan<Box2D.MoverPlane> met, Vector2 velocity)
    {
        _pushed.Clear();
        float mine = MathF.Max(body.Settings.Mass, 0f);
        foreach (Box2D.MoverPlane plane in met)
        {
            if (!_owners.TryGetValue(plane.Shape, out Owner owner) || owner.Body.Type != BodyType2D.Dynamic || _pushed.Contains(owner.Body))
            {
                continue;
            }

            // Its own going into the body, faster than the body goes away: what falls on it is held up
            // as a Kinematic body holds it, and not pushed.
            var normal = new Vector2(plane.Normal.X, plane.Normal.Y);
            Box2D.Vec2 theirs = Box2D.GetPointVelocity(owner.Body.Id, plane.Point);
            float closing = Vector2.Dot(new Vector2(theirs.X, theirs.Y) - velocity, normal);
            if (Vector2.Dot(velocity, normal) >= 0f || closing <= 0f)
            {
                continue;
            }

            float mass = Box2D.GetMassData(owner.Body.Id).Mass;
            float reduced = mass > 0f ? mine * mass / (mine + mass) : mine;
            Vector2 impulse = -normal * (reduced * closing);
            Box2D.ApplyImpulseAt(owner.Body.Id, new Box2D.Vec2(impulse.X, impulse.Y), plane.Point, true);
            _pushed.Add(owner.Body);
        }
    }

    /// <summary>A velocity less what goes into the planes that held a character out: Box2D's <c>b2ClipVector</c>.</summary>
    private static unsafe Vector2 Clipped(Vector2 velocity, Span<Box2D.CollisionPlane> planes)
    {
        fixed (Box2D.CollisionPlane* first = planes)
        {
            Box2D.Vec2 clipped = Box2D.ClipVector(new Box2D.Vec2(velocity.X, velocity.Y), first, planes.Length);
            return new Vector2(clipped.X, clipped.Y);
        }
    }

    /// <summary>Up, against gravity; +Y where there is none.</summary>
    private static Vector2 Up(Vector2 gravity) => gravity.LengthSquared() > 0f ? -Vector2.Normalize(gravity) : Vector2.UnitY;

    /// <summary>How much a surface's normal faces up at the steepest a character stands on.</summary>
    private static float Walkable(in CharacterController2D controller) =>
        MathF.Cos(Math.Clamp(controller.SlopeLimit, 0f, 90f) * (MathF.PI / 180f));

    /// <summary>
    /// A normal as a wall it is: a face too steep to stand on and too steep to be a ceiling, leaning
    /// back or over, made level, as a wall takes only the speed across into it and gives none up or
    /// down; ground and a ceiling as they are.
    /// </summary>
    private static Box2D.Vec2 Levelled(Box2D.Vec2 normal, Ground ground)
    {
        var facing = new Vector2(normal.X, normal.Y);
        float up = Vector2.Dot(facing, ground.Up);
        Vector2 level = facing - (ground.Up * up);
        if (up == 0f || MathF.Abs(up) >= ground.Walkable || level.LengthSquared() < 1e-8f)
        {
            return normal;
        }

        level = Vector2.Normalize(level);
        return new Box2D.Vec2(level.X, level.Y);
    }

    /// <summary>
    /// Which way is up for a character, how level ground it stands on is, and how high the floor it set
    /// out from is, which an edge it steps onto is no higher above than its Step Offset.
    /// </summary>
    private readonly record struct Ground(Vector2 Up, float Walkable, float Floor);

    /// <summary>A character's capsule, turned as its body is, asked of Box2D wherever it is put.</summary>
    private readonly ref struct Moving(PhysicsWorld2D physics, Body body, Mover mover, Box2D.Rot rotation, ulong layers)
    {
        /// <summary>
        /// Slid along what it meets from <paramref name="from"/> toward <paramref name="delta"/> further,
        /// as Box2D's mover sample slides one: where it ends, and the planes it last met and how much each
        /// pushed, for its velocity to be clipped by.
        /// </summary>
        public unsafe int Slide(Vector2 from, Vector2 delta, Ground ground, Span<Box2D.CollisionPlane> planes, Span<Box2D.MoverPlane> met, out Vector2 at, Box2D.BodyId also = default)
        {
            at = from;
            Vector2 target = from + delta;
            int count = 0;
            for (int slide = 0; slide < Slides; slide++)
            {
                // What is near as well as what it is in: a sweep passes over what it starts within a
                // slop of, so what it ends a slop short of is held off as a plane instead.
                count = Collide(at, Near, also, met);
                for (int plane = 0; plane < count; plane++)
                {
                    float offset = met[plane].Offset - Near;

                    // A dynamic body over it rests on its body's shape, two slops smaller, and presses
                    // nothing down.
                    if (physics._owners.TryGetValue(met[plane].Shape, out Owner owner) && owner.Body.Type == BodyType2D.Dynamic
                        && Vector2.Dot(new Vector2(met[plane].Normal.X, met[plane].Normal.Y), ground.Up) < 0f)
                    {
                        offset -= 2f * Slop;
                    }

                    planes[plane] = new Box2D.CollisionPlane
                    {
                        Normal = Held(met[plane], at, ground),
                        Offset = offset,
                        PushLimit = float.MaxValue,
                        ClipVelocity = 1,
                    };
                }

                Box2D.PlaneSolverResult solved;
                fixed (Box2D.CollisionPlane* first = planes)
                {
                    Vector2 left = target - at;
                    solved = Box2D.SolvePlanes(new Box2D.Vec2(left.X, left.Y), first, count);
                }

                Vector2 translation = new(solved.Translation.X, solved.Translation.Y);
                Vector2 moved = translation * Cast(at, translation, also).Fraction;
                at += moved;
                if (moved.LengthSquared() < SlideDone * SlideDone)
                {
                    break;
                }
            }

            return count;
        }

        /// <summary>
        /// Up a ledge no higher than <paramref name="height"/> that stopped a move across: raised by it,
        /// slid across, and slid down onto what is there, into <paramref name="at"/>, where that is further
        /// than it got; whether it was.
        /// </summary>
        public bool SteppedUp(Vector2 start, Vector2 delta, Vector2 got, Vector2 up, float walkable, float height, ref Vector2 at)
        {
            Vector2 across = delta - (up * Vector2.Dot(delta, up));
            Vector2 way = Vector2.Normalize(across);
            float rise = height * Cast(start, up * height, default).Fraction;
            Vector2 raised = start + (up * rise);
            Span<Box2D.CollisionPlane> planes = stackalloc Box2D.CollisionPlane[MostPlanes];
            Span<Box2D.MoverPlane> met = stackalloc Box2D.MoverPlane[MostPlanes];
            var floor = new Ground(up, walkable, Floor(start, up));
            Slide(raised, across, floor, planes, met, out Vector2 over);

            // Put down by a slide too, not a sweep, which would pass over a wall it starts touching -
            // one leaning back, further off a step higher up - and land it inside.
            Slide(over, -up * (rise + (2f * Slop)), floor, planes, met, out Vector2 landed);
            if (Vector2.Dot(landed - start, way) <= Vector2.Dot(got - start, way) + Slop)
            {
                return false;
            }

            at = landed;
            return true;
        }

        /// <summary>
        /// A plane's normal as it holds the character out: a face too steep to stand on is a wall, level,
        /// that it walks or jumps into - slid along one leaning back it would be sent higher each step,
        /// and along one leaning over, lower - and falling against one it is pushed off it, which lets
        /// it down; but a ledge's edge under its foot is what it stands on.
        /// </summary>
        public Box2D.Vec2 Held(in Box2D.MoverPlane plane, Vector2 at, Ground ground) =>
            Underfoot(plane.Point, new Vector2(plane.Normal.X, plane.Normal.Y), at, ground, out _) ? plane.Normal : Levelled(plane.Normal, ground);

        /// <summary>
        /// Whether what the character's capsule at <paramref name="at"/> touches at <paramref name="point"/>
        /// is ground it stands on, and the surface's normal there: a surface no steeper than its Slope
        /// Limit; or an edge under its foot whose top is, no higher than it steps up - a ledge's corner,
        /// which a round foot meets at a slant - told from a steep slope and a wall by a ray down past it.
        /// </summary>
        public unsafe bool Underfoot(Box2D.Vec2 point, Vector2 normal, Vector2 at, Ground ground, out Vector2 surface)
        {
            surface = normal;
            if (Vector2.Dot(normal, ground.Up) >= ground.Walkable)
            {
                return true;
            }

            (Box2D.Vec2 first, Box2D.Vec2 second) = Centers(at);
            var foot = new Vector2(first.X, first.Y);
            var other = new Vector2(second.X, second.Y);
            if (Vector2.Dot(other - foot, ground.Up) < 0f)
            {
                foot = other;
            }

            // Below its foot's middle: a ledge's edge, or a steep slope's or a wall's face.
            var touched = new Vector2(point.X, point.Y);
            Vector2 away = touched - foot;
            if (Vector2.Dot(away, ground.Up) >= 0f)
            {
                return false;
            }

            away -= ground.Up * Vector2.Dot(away, ground.Up);
            if (away.LengthSquared() < 1e-10f)
            {
                return false;
            }

            // A ray down from just over and past the touch, the character's own body left out of it: a
            // ledge's top, level enough and no higher over the floor it set out from than it steps up,
            // it meets; a steep slope it meets as steep; and a wall's face, a wall leaning back under
            // the character's foot among them, it starts inside, where it is given no normal.
            Vector2 from = touched + (Vector2.Normalize(away) * (2f * Slop)) + (ground.Up * (4f * Slop));
            Vector2 down = -ground.Up * (8f * Slop);
            Box2D.Hit hit;
            if (!Box2D.CastMoverRay(physics._world, new Box2D.Vec2(from.X, from.Y), new Box2D.Vec2(down.X, down.Y), layers, body.Id, &hit))
            {
                return false;
            }

            // A Tilemap's edges are lines, which the ray meets from inside its tiles too: under the
            // corner of a column it is against, it met the edge under the column and stood it there.
            if (physics._bodies.TryGetValue(hit.Entity, out Body? struck) && physics.InsideTiles(hit.Collider, struck.Id, from))
            {
                return false;
            }

            var top = new Vector2(hit.Normal.X, hit.Normal.Y);
            if (Vector2.Dot(top, ground.Up) < ground.Walkable
                || Vector2.Dot(new Vector2(hit.Point.X, hit.Point.Y), ground.Up) - ground.Floor > mover.Settings.StepOffset + Slop)
            {
                return false;
            }

            surface = top;
            return true;
        }

        /// <summary>Put down on ground within <paramref name="reach"/> below, where it touches none: walked off what it stood on, or left a hair above.</summary>
        public Vector2 Snapped(Vector2 at, Ground ground, float reach)
        {
            // Not where it already touches ground, a ledge's edge among it, which a sweep down would pass.
            Span<Box2D.MoverPlane> met = stackalloc Box2D.MoverPlane[MostPlanes];
            int count = Collide(at, 0f, default, met);
            foreach (Box2D.MoverPlane plane in met[..count])
            {
                if (Underfoot(plane.Point, new Vector2(plane.Normal.X, plane.Normal.Y), at, ground, out _))
                {
                    return at;
                }
            }

            Box2D.MoverHit hit = Cast(at, -ground.Up * reach, default);
            return hit.Fraction < 1f && Vector2.Dot(new Vector2(hit.Normal.X, hit.Normal.Y), ground.Up) >= ground.Walkable
                ? at - (ground.Up * (reach * hit.Fraction))
                : at;
        }

        /// <summary>Slid by <paramref name="translation"/> along what it meets, <paramref name="also"/> left out of that.</summary>
        public Vector2 Carried(Vector2 at, Vector2 translation, Box2D.BodyId also, Ground ground)
        {
            Span<Box2D.CollisionPlane> planes = stackalloc Box2D.CollisionPlane[MostPlanes];
            Span<Box2D.MoverPlane> met = stackalloc Box2D.MoverPlane[MostPlanes];
            Slide(at, translation, ground, planes, met, out Vector2 carried, also);
            return carried;
        }

        /// <summary>How high, along <paramref name="up"/>, the bottom of its foot is with the capsule at <paramref name="at"/>.</summary>
        public float Floor(Vector2 at, Vector2 up)
        {
            (Box2D.Vec2 first, Box2D.Vec2 second) = Centers(at);
            return MathF.Min(Vector2.Dot(new Vector2(first.X, first.Y), up), Vector2.Dot(new Vector2(second.X, second.Y), up)) - mover.Radius;
        }

        /// <summary>
        /// The planes it meets at <paramref name="at"/>, its radius grown by <paramref name="grow"/>: how
        /// many. A Tilemap's edge met from inside its tiles is left out.
        /// </summary>
        public unsafe int Collide(Vector2 at, float grow, Box2D.BodyId also, Span<Box2D.MoverPlane> met)
        {
            (Box2D.Vec2 first, Box2D.Vec2 second) = Centers(at);
            int count;
            fixed (Box2D.MoverPlane* planes = met)
            {
                count = Math.Min(Box2D.CollideMover(physics._world, first, second, mover.Radius + grow, layers, body.Id, also, planes, met.Length), met.Length);
            }

            int kept = 0;
            for (int plane = 0; plane < count; plane++)
            {
                Box2D.MoverPlane found = met[plane];
                var beside = new Vector2(found.Point.X + (found.Normal.X * 2f * Slop), found.Point.Y + (found.Normal.Y * 2f * Slop));
                if (physics._owners.TryGetValue(found.Shape, out Owner owner) && physics.InsideTiles(owner.Collider, owner.Body.Id, beside))
                {
                    continue;
                }

                met[kept++] = found;
            }

            return kept;
        }

        /// <summary>Where it first meets something swept by <paramref name="translation"/> from <paramref name="at"/>.</summary>
        public unsafe Box2D.MoverHit Cast(Vector2 at, Vector2 translation, Box2D.BodyId also)
        {
            (Box2D.Vec2 first, Box2D.Vec2 second) = Centers(at);
            Box2D.MoverHit hit;
            Box2D.CastMover(physics._world, first, second, mover.Radius, new Box2D.Vec2(translation.X, translation.Y), layers, body.Id, also, &hit);
            return hit;
        }

        private (Box2D.Vec2, Box2D.Vec2) Centers(Vector2 at) => (Placed(mover.Center1, at), Placed(mover.Center2, at));

        private Box2D.Vec2 Placed(Vector2 local, Vector2 at) =>
            new(at.X + (rotation.Cos * local.X) - (rotation.Sin * local.Y), at.Y + (rotation.Sin * local.X) + (rotation.Cos * local.Y));
    }

    /// <summary>A character: what its Character Controller 2D says, the capsule it moves as, and what the last step left of it.</summary>
    private sealed class Mover
    {
        public CharacterController2D Settings { get; set; }

        /// <summary>Whether its entity has a solid capsule or circle to move as; one with none goes through everything.</summary>
        public bool Shaped { get; set; }

        public Vector2 Center1 { get; set; }

        public Vector2 Center2 { get; set; }

        public float Radius { get; set; }

        /// <summary>Its velocity: what code set, less what it met.</summary>
        public Vector2 Velocity { get; set; }

        public bool Grounded { get; set; }

        public Vector2 GroundNormal { get; set; }

        /// <summary>The entity of the body it stands on, or 0.</summary>
        public ulong Ground { get; set; }

        /// <summary>Where on the ground it stands, in world space.</summary>
        public Vector2 GroundPoint { get; set; }

        public bool OnWall { get; set; }

        public bool OnCeiling { get; set; }

        /// <summary>The velocity of what carried it in the last step, kept as it leaves that.</summary>
        public Vector2 Platform { get; set; }

        /// <summary>Whether it was put somewhere since the last step, where what it stands on is to be found again before it moves.</summary>
        public bool Teleported { get; set; }
    }
}
