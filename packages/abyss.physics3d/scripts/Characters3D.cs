using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <remarks>
/// The characters: each entity with a Character Controller 3D and a Capsule or Box Collider 3D a character of
/// Jolt's, moved before the step as its velocity says; see <see cref="CharacterController3D"/>.
/// </remarks>
internal sealed partial class PhysicsWorld3D
{
    /// <summary>Each entity's Character Controller 3D, as the character system found it this step.</summary>
    internal Dictionary<ulong, CharacterController3D> Characters { get; } = [];

    /// <summary>How long the step under way is, which a force on a character changes its velocity over.</summary>
    private float _step = 1f / 60f;

    /// <summary>Each character's root motion taken since its last move, in the world: what it moves by besides its velocity in its next.</summary>
    private readonly Dictionary<ulong, RootMotionStep> _rooted = [];

    /// <summary>
    /// Root motion taken for <paramref name="entity"/>'s character — its animators', on it or under
    /// it — added to what it has yet to move by.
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
        controller.Ground = body.Standing is Jolt.Standing.OnGround or Jolt.Standing.OnSteepGround ? body.GroundEntity : 0;
        controller.OnWall = (body.Touching & 1u) != 0;
        controller.OnCeiling = (body.Touching & 2u) != 0;
    }

    /// <summary>
    /// An entity with a Rigidbody 3D as it is now, where it is a character — a Character Controller 3D
    /// and a Capsule or Box Collider 3D of its own — its character made, set again or put where code moved it,
    /// and its velocity taken as code set it; false where it is no character, its character let go of
    /// if it was one, for a body to be made of it as of any other.
    /// </summary>
    private unsafe bool CharacterMoved(World world, in Physics3DSettings settings, ulong entity, ref Transform transform, in Rigidbody3D rigidbody)
    {
        _bodies.TryGetValue(entity, out Body? body);
        List<ShapeSpec3D> triggers = [];
        ShapeSpec3D? capsule = null;
        if (Characters.TryGetValue(entity, out CharacterController3D controller))
        {
            capsule = Resolved(world, settings, entity, out triggers).Find(spec => spec.Collider == entity && spec.Kind is ShapeKind3D.Capsule or ShapeKind3D.Sphere or ShapeKind3D.Box);
        }

        if (capsule is null)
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
        Jolt.CharacterDef def = DefOf(capsule, controller, rigidbody, pose.Rotation);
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
            // is a Kinematic body: there at once.
            if (raw != body.Written || parent != body.Parent)
            {
                Vector3 position = pose.Position;
                Jolt.PlaceCharacter(_world, body.Character, &position);
                body.Written = raw;
                body.Previous = pose;
                body.Current = pose;
            }

            body.Current = body.Current with { Rotation = pose.Rotation };
            if (rigidbody.LinearVelocity != body.LinearWritten)
            {
                body.Linear = rigidbody.LinearVelocity;
                body.LinearWritten = rigidbody.LinearVelocity;
            }
        }

        body.Parent = parent;
        body.Interpolate = rigidbody.Interpolate == Interpolation3D.Interpolate;
        body.Settings = new BodySettings(BodyType3D.Kinematic, rigidbody.Mass, rigidbody.GravityScale, 0f, 0f, Freeze3D.None, false, false);
        Sensed(body, triggers);
        return true;
    }

    /// <summary>
    /// Each character moved for the step, before Jolt steps: its velocity, its gravity where it is not
    /// standing, and what it stands on moving carrying it, or, as it leaves it, giving it its speed;
    /// and the root motion taken for it, its travel moved as a velocity over the step, through Jolt so
    /// it collides and climbs, its turning about the up axis turning it. The travel is no speed it
    /// keeps: across the ground it keeps the velocity it had.
    /// </summary>
    private unsafe void MoveCharacters(in Physics3DSettings settings, float step)
    {
        foreach (Body body in _bodies.Values)
        {
            if (body.Character == 0)
            {
                continue;
            }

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
            if (_rooted.Remove(body.Entity, out RootMotionStep rooted) && step > 0f)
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
            Jolt.MoveCharacter(_world, body.Character, &moving, &pull, step, &state);
            body.Linear = state.Velocity - platform;
            if (root != Vector3.Zero)
            {
                Vector3 up = Up(settings.Gravity);
                body.Linear = (up * Vector3.Dot(body.Linear, up)) + (velocity - (up * Vector3.Dot(velocity, up)));
            }
            body.Current = body.Current with { Position = state.Position };
            body.Standing = state.Standing;
            body.GroundNormal = state.GroundNormal;
            body.GroundVelocity = state.GroundVelocity;
            body.GroundEntity = state.Ground;
            body.Touching = state.Touching;
        }

        // What no character moved by: an entity no longer one, or under no character this step.
        _rooted.Clear();
    }

    /// <summary>
    /// What a character is made of: its capsule standing up whatever its direction, or its box square
    /// to the world, its middle where its collider puts it, turned with its entity; its slope, steps
    /// and strength as its Character Controller 3D says, and its mass as its Rigidbody 3D's.
    /// </summary>
    private static Jolt.CharacterDef DefOf(ShapeSpec3D capsule, in CharacterController3D controller, in Rigidbody3D rigidbody, Quaternion rotation) => new(
        capsule.Kind == ShapeKind3D.Box ? 0f : capsule.Size.X,
        capsule.Kind == ShapeKind3D.Capsule ? capsule.Size.Y : 0f,
        Vector3.Transform(capsule.Position, rotation),
        Math.Clamp(controller.SlopeLimit, 0f, 90f) * (MathF.PI / 180f),
        rigidbody.Mass,
        MathF.Max(controller.MaxStrength, 0f),
        MathF.Max(controller.StepOffset, 0f),
        MathF.Max(controller.SnapToGround, 0f),
        capsule.Friction,
        capsule.Restitution,
        (uint)capsule.Layer,
        capsule.Collider,
        capsule.Kind == ShapeKind3D.Box ? capsule.Size : Vector3.Zero);

    /// <summary>
    /// What code asks of a character: an impulse, or a force over the step, its velocity changed by as
    /// its mass says; a move, put there at once; a turn, turned so. Torques turn nothing, its capsule
    /// standing up.
    /// </summary>
    private unsafe void Asked(Body body, Physics3D.Command command)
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
                Vector3 position = command.Vector;
                Jolt.PlaceCharacter(_world, body.Character, &position);
                body.Current = body.Current with { Position = position };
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
