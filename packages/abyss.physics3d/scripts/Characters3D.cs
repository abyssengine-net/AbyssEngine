using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <remarks>
/// <para>
/// The characters: each entity with a Character Controller 3D and a Capsule, Cylinder or Box Collider 3D a
/// character of Jolt's, moved before the step as its velocity says; see <see cref="CharacterController3D"/>.
/// </para>
/// <para>
/// In a networked game a character a player predicts is moved again alone as the player's game runs
/// its steps again (<see cref="Replayed"/>), the world as it is, as Jolt can step no world back, with
/// the root motion each step took; and one another copy of the game moves follows where its Transform
/// is, still found what it stands on, for what draws it.
/// </para>
/// </remarks>
internal sealed partial class PhysicsWorld3D
{
    /// <summary>
    /// How many steps back a character's root motion is kept for a step run again: as many as a player
    /// keeps of what it predicts (<c>abyss_core::net::prediction::KEPT_STEPS</c>).
    /// </summary>
    private const int RootsKept = 256;

    /// <summary>Each entity's Character Controller 3D, as the character system found it this step.</summary>
    internal Dictionary<ulong, CharacterController3D> Characters { get; } = [];

    /// <summary>How long the step under way is, which a force on a character changes its velocity over.</summary>
    private float _step = 1f / 60f;

    /// <summary>Each character's root motion taken since its last move, in the world: what it moves by besides its velocity in its next.</summary>
    private readonly Dictionary<ulong, RootMotionStep> _rooted = [];

    /// <summary>
    /// On a player, the root motion each character moved by in each of the last <see cref="RootsKept"/>
    /// steps, by the step's number, for a step run again to move it by as well.
    /// </summary>
    private readonly Dictionary<ulong, (long Step, RootMotionStep Rooted)[]> _roots = [];

    /// <summary>The number of the step under way, and whether a player's game runs it: whose characters' root motion is kept.</summary>
    private (long Number, bool Kept) _stepped;

    /// <summary>
    /// Root motion taken for <paramref name="entity"/>'s character - its animators', on it or under
    /// it - added to what it has yet to move by.
    /// </summary>
    internal void Rooted(ulong entity, RootMotionStep step)
    {
        if (!step.Any)
        {
            return;
        }

        RootMotionStep had = _rooted.GetValueOrDefault(entity);
        _rooted[entity] = new RootMotionStep(had.Moved + step.Moved, had.Turned + step.Turned);
    }

    /// <summary>
    /// What the last step left of <paramref name="entity"/>'s character, written to its Character
    /// Controller 3D: what it stands on and what it touches. Nothing for an entity that is no character.
    /// </summary>
    internal void Stood(ulong entity, ref CharacterController3D controller)
    {
        if (!_bodies.TryGetValue(entity, out Body? body) || body.Character == 0)
        {
            return;
        }

        controller.IsGrounded = body.Standing == Jolt.Standing.OnGround;
        controller.GroundNormal = controller.IsGrounded ? body.GroundNormal : Vector3.Zero;
        controller.Ground = new EntityRef(body.Standing is Jolt.Standing.OnGround or Jolt.Standing.OnSteepGround ? body.GroundEntity : 0);
        controller.OnWall = (body.Touching & 1u) != 0;
        controller.OnCeiling = (body.Touching & 2u) != 0;
    }

    /// <summary>
    /// An entity with a Rigidbody 3D as it is now, where it is a character - a Character Controller 3D
    /// and a Capsule, Cylinder or Box Collider 3D of its own - its character made, set again or put where
    /// code moved it, and its velocity taken as code set it; false where it is no character, its
    /// character let go of if it was one, for a body to be made of it as of any other.
    /// </summary>
    private unsafe bool CharacterMoved(World world, in Physics3DSettings settings, ulong entity, ref Transform transform, in Rigidbody3D rigidbody)
    {
        _bodies.TryGetValue(entity, out Body? body);
        List<ShapeSpec3D> triggers = [];
        ShapeSpec3D? shape = null;
        if (Characters.TryGetValue(entity, out CharacterController3D controller))
        {
            shape = Resolved(world, settings, entity, out triggers).Find(spec => spec.Collider == entity && spec.Kind is ShapeKind3D.Capsule or ShapeKind3D.Sphere or ShapeKind3D.Cylinder or ShapeKind3D.Box);
        }

        if (shape is null)
        {
            if (body is { Character: not 0 })
            {
                Forget(body);
            }

            return false;
        }

        // A body made a character: the body goes, and the character comes in its place.
        if (body is { Character: 0 })
        {
            Forget(body);
            body = null;
        }

        RawTransform raw = Raw(transform);
        Frame3D parent = ParentOf(entity);
        Pose3D pose = parent.Place(PoseOf(transform));
        Jolt.CharacterDef def = DefOf(shape, controller, rigidbody, pose.Rotation);

        // Another copy of the game moves it: sent where its Transform puts it, which the network
        // writes, drawn there, and none of what the step leaves of it written. Given back, it is where
        // its Transform and Rigidbody 3D say from then on.
        bool follows = Followers.Contains(entity);
        bool released = body is { Follows: true } && !follows;
        if (body is null)
        {
            Vector3 position = pose.Position;
            Vector3 up = Up(settings.Gravity);
            nint character = Jolt.CreateCharacter(_world, &def, &position, &up, entity);
            body = new Body(Jolt.CharacterBody(character), entity)
            {
                Character = character,
                CharacterMade = def,
                Type = BodyType3D.Kinematic,
                Ground = pose,
                Previous = pose,
                Current = pose,
                Written = raw,
                Linear = rigidbody.LinearVelocity,
                LinearWritten = rigidbody.LinearVelocity,
            };
            _bodies[entity] = body;
            ShapesMade++;
        }
        else
        {
            if (def != body.CharacterMade && Jolt.SetCharacter(_world, body.Character, &def) != 0)
            {
                body.CharacterMade = def;
                ShapesMade++;
            }

            // Moved by the game's code since physics wrote it, or carried by its parent, as a character
            // is a Kinematic body: there at once, standing on what is there. What code left as it was
            // stays as the character is: an interpolated one's Transform says where it is drawn.
            bool carried = parent != body.Parent;
            if (!follows && (raw != body.Written || body.Asked || carried || released))
            {
                Pose3D at = carried || released ? pose : Asked(body.Written, raw, pose, body.Current);
                Place(body, at.Position);
                body.Written = raw;
                body.Previous = at;
                body.Current = at;
                body.Asked = false;
            }

            if (!follows)
            {
                body.Current = body.Current with { Rotation = pose.Rotation };
            }

            if (!follows && (rigidbody.LinearVelocity != body.LinearWritten || released))
            {
                body.Linear = rigidbody.LinearVelocity;
                body.LinearWritten = rigidbody.LinearVelocity;
            }
        }

        body.Follows = follows;
        body.Following = pose;
        body.Parent = parent;
        body.Interpolate = !follows && rigidbody.Interpolate == Interpolation3D.Interpolate;
        body.Settings = new BodySettings(BodyType3D.Kinematic, rigidbody.Mass, rigidbody.GravityScale, 0f, 0f, Freeze3D.None, false, false);
        Sensed(body, triggers);
        return true;
    }

    /// <summary>
    /// A character put at <paramref name="position"/> at once - by code, or by its server - and what it
    /// stands on and touches found there, before it moves from it: what it stood on before is not.
    /// </summary>
    private unsafe void Place(Body body, Vector3 position)
    {
        Vector3 velocity = body.Linear;
        Jolt.CharacterState state;
        Jolt.PlaceCharacter(_world, body.Character, &position, &velocity, &state);
        Stand(body, state);
    }

    /// <summary>What a character stands on and touches, as Jolt found it, kept on its body.</summary>
    private static void Stand(Body body, in Jolt.CharacterState state)
    {
        body.Standing = state.Standing;
        body.GroundNormal = state.GroundNormal;
        body.GroundVelocity = state.GroundVelocity;
        body.GroundEntity = state.Ground;
        body.Touching = state.Touching;
    }

    /// <summary>
    /// Each character moved for the step, before Jolt steps: its velocity, its gravity where it is not
    /// standing, and what it stands on moving carrying it, or, as it leaves it, giving it its speed;
    /// and the root motion taken for it, its travel moved as a velocity over the step, through Jolt so
    /// it collides and climbs, its turning about the up axis turning it. The travel is no speed it
    /// keeps: across the ground it keeps the velocity it had.
    /// </summary>
    private void MoveCharacters(in Physics3DSettings settings, float step)
    {
        foreach (Body body in _bodies.Values)
        {
            if (body.Character == 0 || body.Follows)
            {
                continue;
            }

            _rooted.Remove(body.Entity, out RootMotionStep rooted);
            if (_stepped.Kept)
            {
                KeepRoot(body.Entity, rooted);
            }

            MoveCharacter(body, settings, step, rooted, again: false);
        }

        // What no character moved by: an entity no longer one, or under no character this step.
        _rooted.Clear();
    }

    /// <summary>
    /// A character moved for a step, by its velocity, its gravity where it is not standing, what it
    /// stands on, and <paramref name="rooted"/>, the root motion taken for it: up steps and kept to the
    /// ground only standing, never in the air, where a step's height climbed in one step is a jolt. Moved
    /// <paramref name="again"/>, in a step run again, it pushes nothing and nothing bears its weight, as
    /// the step did both as it was first run.
    /// </summary>
    private unsafe void MoveCharacter(Body body, in Physics3DSettings settings, float step, RootMotionStep rooted, bool again)
    {
        Vector3 pull = settings.Gravity * body.Settings.GravityScale;
        Vector3 velocity = body.Linear;
        bool supported = body.Standing is Jolt.Standing.OnGround or Jolt.Standing.OnSteepGround;
        bool standing = body.Standing == Jolt.Standing.OnGround && Vector3.Dot(velocity, body.GroundNormal) <= 1e-4f;
        if (!standing)
        {
            velocity += pull * step;
        }

        Vector3 platform = Vector3.Zero;
        if (supported && body.GroundVelocity != Vector3.Zero)
        {
            if (standing)
            {
                platform = body.GroundVelocity;
            }
            else
            {
                velocity += body.GroundVelocity;
            }
        }

        Vector3 root = Vector3.Zero;
        if (rooted.Any && step > 0f)
        {
            root = rooted.Moved / step;
            if (rooted.Turned != 0f)
            {
                Quaternion turned = Quaternion.CreateFromAxisAngle(Up(settings.Gravity), rooted.Turned);
                body.Current = body.Current with { Rotation = Quaternion.Normalize(turned * body.Current.Rotation) };
            }
        }

        Vector3 moving = velocity + platform + root;
        Jolt.CharacterState state;
        Jolt.MoveCharacter(_world, body.Character, &moving, &pull, step, standing ? 1 : 0, again ? 1 : 0, &state);
        body.Linear = state.Velocity - platform;
        if (root != Vector3.Zero)
        {
            Vector3 up = Up(settings.Gravity);
            body.Linear = (up * Vector3.Dot(body.Linear, up)) + (velocity - (up * Vector3.Dot(velocity, up)));
        }

        body.Current = body.Current with { Position = state.Position };
        Stand(body, state);
    }

    /// <summary>
    /// Each character another copy of the game moves sent where its Transform puts it by the step's
    /// end, through the step, as a Kinematic body is moved; put there at once where that is further than
    /// a teleport. What it stands on and touches there is found, for what draws it.
    /// </summary>
    private unsafe void FollowCharacter(Body body, float step)
    {
        Vector3 to = body.Following.Position;
        if (Vector3.DistanceSquared(to, body.Current.Position) > Teleport * Teleport)
        {
            body.Linear = Vector3.Zero;
            Place(body, to);
        }
        else
        {
            Jolt.CharacterState state;
            Jolt.FollowCharacter(_world, body.Character, &to, step, &state);
            Stand(body, state);
        }

        body.Current = body.Following;
    }

    /// <summary>
    /// A character a player predicts moved again as the step numbered <paramref name="number"/> moved it,
    /// while the player's game runs its steps again (<see cref="GameNetwork.IsReplaying"/>): from where
    /// its Transform puts it, at its Rigidbody 3D's velocity - the server's, or the step before's - by
    /// the root motion that step took, through the world as it is now, which is not stepped again, and
    /// nothing pushed. What it stands on and touches is written into its controller, and where it went
    /// and its velocity back, as a step writes them. It is as its character was last made: its
    /// controller's slope, steps and strength as the last step found them.
    /// </summary>
    internal void Replayed(ulong entity, ref Transform transform, ref Rigidbody3D rigidbody, ref CharacterController3D controller, in Physics3DSettings settings, float step, long number)
    {
        if (!_bodies.TryGetValue(entity, out Body? body) || body.Character == 0 || body.Follows)
        {
            return;
        }

        Pose3D pose = body.Parent.Place(PoseOf(transform));
        body.Linear = rigidbody.LinearVelocity;
        if (Raw(transform) != body.Written)
        {
            Place(body, pose.Position);
            body.Previous = pose;
            body.Current = pose;
            body.Asked = false;
        }
        else if (body.Asked)
        {
            // Moved by the game's code before the frame was drawn, where its Transform no longer says.
            Place(body, body.Current.Position);
            body.Previous = body.Current;
            body.Asked = false;
        }

        body.Current = body.Current with { Rotation = pose.Rotation };
        MoveCharacter(body, settings, step, RootOf(entity, number), again: true);
        WriteBack(body, ref transform, ref rigidbody);
        Stood(entity, ref controller);
    }

    /// <summary>Keeps the root motion <paramref name="entity"/>'s character moved by in the step under way.</summary>
    private void KeepRoot(ulong entity, RootMotionStep rooted)
    {
        if (!_roots.TryGetValue(entity, out (long Step, RootMotionStep Rooted)[]? kept))
        {
            if (!rooted.Any)
            {
                return;
            }

            kept = new (long, RootMotionStep)[RootsKept];
            _roots[entity] = kept;
        }

        kept[(int)(_stepped.Number % RootsKept)] = (_stepped.Number, rooted);
    }

    /// <summary>The root motion <paramref name="entity"/>'s character moved by in the step numbered <paramref name="number"/>, if it was kept.</summary>
    private RootMotionStep RootOf(ulong entity, long number)
    {
        if (!_roots.TryGetValue(entity, out (long Step, RootMotionStep Rooted)[]? kept))
        {
            return RootMotionStep.None;
        }

        (long step, RootMotionStep rooted) = kept[(int)(number % RootsKept)];
        return step == number ? rooted : RootMotionStep.None;
    }

    /// <summary>
    /// What a character is made of: its capsule or cylinder standing up whatever its direction, or its
    /// box square to the world, its middle where its collider puts it, turned with its entity; its
    /// slope, steps and strength as its Character Controller 3D says, and its mass as its Rigidbody 3D's.
    /// </summary>
    private static Jolt.CharacterDef DefOf(ShapeSpec3D shape, in CharacterController3D controller, in Rigidbody3D rigidbody, Quaternion rotation) => new(
        shape.Kind == ShapeKind3D.Box ? 0f : shape.Size.X,
        shape.Kind is ShapeKind3D.Capsule or ShapeKind3D.Cylinder ? shape.Size.Y : 0f,
        Vector3.Transform(shape.Position, rotation),
        Math.Clamp(controller.SlopeLimit, 0f, 90f) * (MathF.PI / 180f),
        rigidbody.Mass,
        MathF.Max(controller.MaxStrength, 0f),
        MathF.Max(controller.StepOffset, 0f),
        MathF.Max(controller.SnapToGround, 0f),
        shape.Friction,
        shape.Restitution,
        (uint)shape.Layer,
        shape.Collider,
        shape.Kind == ShapeKind3D.Box ? shape.Size : Vector3.Zero,
        shape.Kind == ShapeKind3D.Cylinder ? 1 : 0);

    /// <summary>
    /// What code asks of a character: an impulse, or a force over the step, its velocity changed by as
    /// its mass says; a move, put there at once; a turn, turned so. Torques turn nothing, its capsule
    /// standing up.
    /// </summary>
    private void Asked(Body body, Physics3D.Command command)
    {
        float mass = MathF.Max(body.Settings.Mass, 1e-3f);
        switch (command.Kind)
        {
            case Physics3D.CommandKind.Impulse or Physics3D.CommandKind.ImpulseAtPosition:
                body.Linear += command.Vector / mass;
                break;
            case Physics3D.CommandKind.Force or Physics3D.CommandKind.ForceAtPosition:
                body.Linear += command.Vector * (_step / mass);
                break;
            case Physics3D.CommandKind.MovePosition:
                Place(body, command.Vector);
                body.Current = body.Current with { Position = command.Vector };
                break;
            case Physics3D.CommandKind.MoveRotation:
                body.Current = body.Current with { Rotation = Quaternion.Normalize(command.Rotation) };
                break;
        }
    }

    /// <summary>Up, against the pull of gravity; the world's up where there is none.</summary>
    private static Vector3 Up(Vector3 gravity) => gravity.LengthSquared() > 1e-12f ? -Vector3.Normalize(gravity) : Vector3.UnitY;

    /// <summary>A body or a character let go of, with its triggers; what rested on a body woken, as Jolt wakes nothing for a body taken away.</summary>
    private void Forget(Body body)
    {
        if (body.Character != 0)
        {
            Jolt.DestroyCharacter(_world, body.Character);
            _roots.Remove(body.Entity);
        }
        else
        {
            Jolt.WakeAround(_world, body.Id);
            Jolt.DestroyBody(_world, body.Id);
        }

        if (body.Sensor != Jolt.NoBody)
        {
            Jolt.DestroyBody(_world, body.Sensor);
        }

        _bodies.Remove(body.Entity);
    }
}
