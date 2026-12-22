using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// Jolt Physics, Jorrit Rouwe's 3D physics engine (MIT), as the package's native folder carries it
/// for each platform - <c>native/win-x64/jolt.dll</c>, <c>native/linux-x64/libjolt.so</c>,
/// <c>native/osx-arm64/libjolt.dylib</c> - which the game's build puts beside the game. Jolt's own API
/// is C++, so what is called here is the engine's entry points built into the same library
/// (<c>abyss_jolt_*</c>, <c>rust/crates/abyss-jolt/shim/abyss_jolt.cpp</c>), shaped for the package: a
/// body made of its colliders' parts in one call, and what a step left of every body read back in one.
/// </summary>
/// <remarks>
/// <para>
/// What crosses is laid out here as the shim lays it out. A world is a pointer the shim made; a body,
/// Jolt's id for it, its index and sequence number in one.
/// </para>
/// <para>
/// A joint's state read back each step, and whether a mesh's shape is worked out yet, are called
/// without .NET's GC transition (<c>[SuppressGCTransition]</c>): each reads what it was asked of and
/// returns, taking no lock, making nothing and calling nothing back, as such a call must. Every
/// body's state is read in one call a step, which a world of many bodies makes long, so it keeps the
/// transition, as everything that writes does.
/// </para>
/// </remarks>
internal static partial class Jolt
{
    /// <summary>The library's name, by which each platform's file is found.</summary>
    public const string Library = "jolt";

    /// <summary>What Jolt says of a body it had no room for.</summary>
    public const uint NoBody = 0xFFFF_FFFF;

    /// <summary>The kinds of part a body is made of.</summary>
    public enum PartKind
    {
        Box = 0,
        Sphere = 1,
        Capsule = 2,
        Mesh = 3,
        Hull = 4,
        Cylinder = 5,

        /// <summary>A terrain's ground, its mesh made by <see cref="CreateHeights(TerrainGround)"/>.</summary>
        Heights = 6,
    }

    /// <summary>How a body moves, as Jolt's <c>EMotionType</c>.</summary>
    public enum Motion
    {
        Static = 0,
        Kinematic = 1,
        Dynamic = 2,
    }

    /// <summary>What code asks of a body, for the next step.</summary>
    public enum Push
    {
        Force = 0,
        ForceAtPoint = 1,
        Torque = 2,
        Impulse = 3,
        ImpulseAtPoint = 4,
        AngularImpulse = 5,
    }

    /// <summary>
    /// One part of a body: one collider's shape in the body's own space, what it is made of and whose
    /// it is: <c>abyss_jolt_part</c>. A box's half sizes are <see cref="Size"/>; a sphere's radius its
    /// X; a capsule's radius its X and half the length of its middle its Y, along the part's own Y; a
    /// mesh's triangles or its hull, <see cref="Mesh"/>, scaled by it, and a terrain's ground the same.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Part(
        PartKind Kind,
        Vector3 Size,
        Vector3 Position,
        Quaternion Rotation,
        float Density,
        float Friction,
        float Restitution,
        uint Layer,
        ulong Collider,
        nint Mesh = 0);

    /// <summary>
    /// How a body moves, and what moves it: <c>abyss_jolt_body_def</c>. <see cref="Sensor"/> is 0 for a
    /// body; 1 for the triggers of a body that moves, a kinematic sensor never asleep; 2 for those of
    /// ground, which find no ground.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct BodyDef(
        Motion Motion,
        uint Allowed,
        float Mass,
        int AutoMass,
        float GravityFactor,
        float LinearDamping,
        float AngularDamping,
        int Continuous,
        int Sensor = 0);

    /// <summary>What a query finds besides solid colliders: the shim's flags.</summary>
    [Flags]
    public enum QueryFlags : uint
    {
        None = 0,
        HitTriggers = 1,
        StartInside = 2,
    }

    /// <summary>
    /// Two colliders that began or stopped touching, or touch now, or a trigger and a collider that went
    /// into, came out of or are in it: <c>abyss_jolt_touch</c>. A trigger's body is its own body; where
    /// they touch, the middle of their contact points, the normal from A into B, B's velocity there
    /// less A's, and as they began, the push B was given.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Touch
    {
        public readonly ulong BodyA;
        public readonly ulong BodyB;
        public readonly ulong ColliderA;
        public readonly ulong ColliderB;
        public readonly Vector3 Point;
        public readonly Vector3 Normal;
        public readonly Vector3 Relative;
        public readonly Vector3 Impulse;

        /// <summary>0 for no trigger; 1 where A is the trigger; 2 where B is.</summary>
        public readonly uint Sensor;
        private readonly uint _pad;
    }

    /// <summary>What a ray or a swept shape hit: <c>abyss_jolt_hit</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Hit
    {
        /// <summary>The entity of the body hit: a trigger's own body's.</summary>
        public readonly ulong Entity;

        /// <summary>The entity of the collider hit.</summary>
        public readonly ulong Collider;

        /// <summary>Where, in world space.</summary>
        public readonly Vector3 Point;

        /// <summary>The surface's normal there; none where it started inside.</summary>
        public readonly Vector3 Normal;

        /// <summary>How far along the translation, from 0 to 1.</summary>
        public readonly float Fraction;
        private readonly uint _pad;
    }

    /// <summary>
    /// A body a player saw elsewhere than it is: <c>abyss_jolt_seen</c>. Where it is now, turned by <see cref="Turn"/>
    /// about the world's origin and then moved by <see cref="Shift"/>, is where the player saw it.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Seen
    {
        public uint Body;
        public Vector3 Shift;
        public Quaternion Turn;
    }

    /// <summary>What a step left of a body: <c>abyss_jolt_state</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct State
    {
        /// <summary>Where it is.</summary>
        public readonly Vector3 Position;

        /// <summary>How it is turned.</summary>
        public readonly Quaternion Rotation;

        /// <summary>How fast it moves, in meters a second.</summary>
        public readonly Vector3 Linear;

        /// <summary>How fast it turns about each axis, in radians a second.</summary>
        public readonly Vector3 Angular;

        /// <summary>A dynamic body's mass, in kilograms; zero for any other.</summary>
        public readonly float Mass;

        /// <summary>Whether it is awake: nonzero.</summary>
        public readonly uint Active;
    }

    [LibraryImport(Library, EntryPoint = "abyss_jolt_version")]
    public static partial void Version(out int major, out int minor, out int patch);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_create_world")]
    public static partial nint CreateWorld(float gravityX, float gravityY, float gravityZ);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_destroy_world")]
    public static partial void DestroyWorld(nint world);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_set_gravity")]
    public static partial void SetGravity(nint world, float gravityX, float gravityY, float gravityZ);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_set_solver")]
    public static partial void SetSolver(nint world, int velocitySteps, int positionSteps, float penetration);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_set_matrix")]
    public static unsafe partial void SetMatrix(nint world, uint* rows);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_wake_all")]
    public static partial void WakeAll(nint world);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_create_body")]
    public static unsafe partial uint CreateBody(nint world, Part* parts, int count, BodyDef* def, Vector3* position, Quaternion* rotation, ulong entity);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_destroy_body")]
    public static partial void DestroyBody(nint world, uint body);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_set_parts")]
    public static unsafe partial void SetParts(nint world, uint body, Part* parts, int count, BodyDef* def);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_set_body")]
    public static unsafe partial void SetBody(nint world, uint body, BodyDef* def);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_set_pose")]
    public static unsafe partial void SetPose(nint world, uint body, Vector3* position, Quaternion* rotation);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_wake_around")]
    public static partial void WakeAround(nint world, uint body);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_set_velocity")]
    public static unsafe partial void SetVelocity(nint world, uint body, Vector3* linear, Vector3* angular);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_move_to")]
    public static unsafe partial void MoveTo(nint world, uint body, Vector3* position, Quaternion* rotation, float step);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_push")]
    public static unsafe partial void Apply(nint world, uint body, Push kind, Vector3* vector, Vector3* point);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_read")]
    public static unsafe partial void Read(nint world, uint* bodies, int count, State* states);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_step")]
    public static partial int Step(nint world, float step, int collisionSteps);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_wake")]
    public static partial void Wake(nint world, uint body);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_ignore")]
    public static partial void Ignore(nint world, ulong a, ulong b, int ignore);

    /// <summary>What the last step began (<paramref name="kind"/> 0) or ended (1): how many there are, as many as fit copied.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_touches")]
    public static unsafe partial int Touches(nint world, int kind, Touch* touches, int capacity);

    /// <summary>Every pair of colliders touching as the last step left them: how many there are, as many as fit copied.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_contacts")]
    public static unsafe partial int Contacts(nint world, Touch* touches, int capacity);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_cast_ray")]
    public static unsafe partial int CastRay(nint world, Vector3* origin, Vector3* translation, uint mask, QueryFlags flags, Seen* seen, int seenCount, Hit* hits, int capacity, int all);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_cast_shape")]
    public static unsafe partial int CastShape(nint world, PartKind kind, Vector3* size, Vector3* position, Quaternion* rotation, Vector3* translation, uint mask, QueryFlags flags, Seen* seen, int seenCount, Hit* hit);

    /// <summary>The bodies whose colliders are at a point (<paramref name="kind"/> 3) or in a shape: how many found, as many as fit copied.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_overlap")]
    public static unsafe partial int Overlap(nint world, int kind, Vector3* size, Vector3* position, Quaternion* rotation, uint mask, QueryFlags flags, Seen* seen, int seenCount, ulong* entities, int capacity);

    /// <summary>Where the library's collider cast is, the function the engine is handed with a cell holding the world: see <see cref="ColliderCasts3D"/>.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_collider_cast_address")]
    public static partial nint ColliderCastAddress();

    /// <summary>
    /// A mesh colliders can be made of, of its corners and its triangles, three indices into the
    /// corners each: shared by every collider made of it, in any world, until let go of. Zero where an
    /// index is out of range.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_create_mesh")]
    public static unsafe partial nint CreateMesh(Vector3* positions, int count, uint* indices, int indexCount);

    /// <summary>
    /// A terrain's ground as a mesh colliders are made of, shared as one's triangles are: its heights,
    /// <paramref name="resolution"/> a side, row by row from its corner toward -X and -Z, each 0 to 65535
    /// from its ground to <paramref name="size"/>'s Y; its size's X wide and Z long about its origin.
    /// Let go of as a mesh is. Zero for fewer than two samples a side, or a size that is none.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_create_heights")]
    public static unsafe partial nint CreateHeights(ushort* heights, int resolution, Vector3* size);

    /// <summary>Lets go of a mesh; the bodies made of it keep what they were made of.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_destroy_mesh")]
    public static partial void DestroyMesh(nint mesh);

    /// <summary>
    /// Works out a mesh's triangles' shape (<paramref name="hull"/> 0) or its hull (1) now, rather than as
    /// a collider first asks for it: nonzero where it could be made. On any one thread at a time, before
    /// the mesh is any collider's.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_prepare_mesh")]
    public static partial int PrepareMesh(nint mesh, int hull);

    /// <summary>Whether a mesh's triangles' shape (<paramref name="hull"/> 0) or its hull (1) has been worked out yet.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_mesh_worked_out")]
    [SuppressGCTransition]
    public static partial int MeshWorkedOut(nint mesh, int hull);

    /// <summary>How many meshes are made and not let go of, in every world and none.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_meshes_alive")]
    public static partial int MeshesAlive();

    /// <summary>
    /// The edges of a mesh's triangles, each once (<paramref name="hull"/> 0), or of its hull (1), in
    /// its own units: two ends each, as many as fit copied. How many ends there are.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_mesh_edges")]
    public static unsafe partial int MeshEdges(nint mesh, int hull, Vector3* ends, int capacity);

    /// <summary>
    /// A mesh saved - its triangles' shape and its hull, worked out where they have not been, as Jolt
    /// saves a shape - into as many bytes as fit: how many bytes it is. What Physics 3D bakes of a
    /// model's mesh as the editor imports it.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_mesh_save")]
    public static unsafe partial long MeshSave(nint mesh, byte* saved, long capacity);

    /// <summary>A mesh restored from what <see cref="MeshSave"/> made; zero for bytes another format or version of Jolt saved.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_mesh_restore")]
    public static unsafe partial nint MeshRestore(byte* saved, long length);

    /// <summary>A mesh saved, whole: see <see cref="MeshSave"/>.</summary>
    public static unsafe byte[] Save(nint mesh)
    {
        long length = MeshSave(mesh, null, 0);
        var saved = new byte[length];
        fixed (byte* into = saved)
        {
            MeshSave(mesh, into, saved.Length);
        }

        return saved;
    }

    /// <summary>A mesh restored from what <see cref="Save"/> made; zero for bytes another format or version of Jolt saved.</summary>
    public static unsafe nint Restore(byte[] saved)
    {
        fixed (byte* from = saved)
        {
            return MeshRestore(from, saved.Length);
        }
    }

    /// <summary>A mesh made of <paramref name="geometry"/>; zero where it names a corner it does not have.</summary>
    public static unsafe nint CreateMesh(MeshGeometry geometry)
    {
        fixed (Vector3* positions = geometry.Positions)
        fixed (uint* indices = geometry.Indices)
        {
            return CreateMesh(positions, geometry.Positions.Length, indices, geometry.Indices.Length);
        }
    }

    /// <summary>A terrain's ground as a mesh of its heights; zero for a ground Jolt cannot make one of.</summary>
    public static unsafe nint CreateHeights(TerrainGround ground)
    {
        Vector3 size = ground.Size;
        fixed (ushort* heights = ground.Heights)
        {
            return CreateHeights(heights, ground.Resolution, &size);
        }
    }

    /// <summary>The edges of a mesh's triangles, or of its hull, in its own units: two ends each.</summary>
    public static unsafe Vector3[] EdgesOf(nint mesh, bool hull)
    {
        int count = MeshEdges(mesh, hull ? 1 : 0, null, 0);
        var ends = new Vector3[count];
        fixed (Vector3* first = ends)
        {
            MeshEdges(mesh, hull ? 1 : 0, first, ends.Length);
        }

        return ends;
    }

    /// <summary>
    /// What a character is: <c>abyss_jolt_character_def</c>. An upright capsule - its radius and half
    /// the length of its middle, none for a ball - an upright cylinder where <see cref="Cylinder"/> is
    /// nonzero, its radius and half its height, or a box, <see cref="Box"/> its half sizes, its middle
    /// <see cref="Offset"/> from its place along the world's axes; the steepest slope it stands on, in
    /// radians; its mass and the most it pushes with, in newtons; the highest step it walks up and how
    /// far down it looks for ground, in meters; and its collider's material, layer and entity.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct CharacterDef(
        float Radius,
        float HalfHeight,
        Vector3 Offset,
        float MaxSlope,
        float Mass,
        float MaxStrength,
        float StepUp,
        float SnapDown,
        float Friction,
        float Restitution,
        uint Layer,
        ulong Collider,
        Vector3 Box,
        int Cylinder);

    /// <summary>How a character stands, as Jolt's <c>EGroundState</c>.</summary>
    public enum Standing : uint
    {
        OnGround = 0,
        OnSteepGround = 1,
        NotSupported = 2,
        InAir = 3,
    }

    /// <summary>What moving a character left: <c>abyss_jolt_character_state</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct CharacterState
    {
        /// <summary>Where it is.</summary>
        public readonly Vector3 Position;

        /// <summary>How fast it goes, after what it met.</summary>
        public readonly Vector3 Velocity;

        /// <summary>The normal of what it stands on; zero in the air.</summary>
        public readonly Vector3 GroundNormal;

        /// <summary>How fast what it stands on goes where it stands.</summary>
        public readonly Vector3 GroundVelocity;

        /// <summary>The entity of the body it stands on, or 0.</summary>
        public readonly ulong Ground;

        /// <summary>How it stands.</summary>
        public readonly Standing Standing;

        /// <summary>Bit 0, a wall beside it; bit 1, a ceiling over it.</summary>
        public readonly uint Touching;
    }

    [LibraryImport(Library, EntryPoint = "abyss_jolt_create_character")]
    public static unsafe partial nint CreateCharacter(nint world, CharacterDef* def, Vector3* position, Vector3* up, ulong entity);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_destroy_character")]
    public static partial void DestroyCharacter(nint world, nint character);

    /// <summary>The id of a character's inner body, which the world meets.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_character_body")]
    public static partial uint CharacterBody(nint character);

    /// <summary>A character as <paramref name="def"/> says, set again; zero where its new capsule would sink into something, and it is as it was.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_set_character")]
    public static unsafe partial int SetCharacter(nint world, nint character, CharacterDef* def);

    /// <summary>A character put at <paramref name="position"/> at once, and what it touches and stands on there, moving at <paramref name="velocity"/>.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_place_character")]
    public static unsafe partial void PlaceCharacter(nint world, nint character, Vector3* position, Vector3* velocity, CharacterState* state);

    /// <summary>A character another copy of the game moves, sent to <paramref name="position"/> through the step, and what it touches and stands on there.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_follow_character")]
    public static unsafe partial void FollowCharacter(nint world, nint character, Vector3* position, float step, CharacterState* state);

    /// <summary>
    /// A character moved for a step: up a step and kept to the ground only where <paramref name="standing"/> is
    /// nonzero, as it began the step on ground and is not leaving it; <paramref name="again"/> nonzero in a step
    /// taken again, where it pushes nothing and weighs on nothing.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_move_character")]
    public static unsafe partial void MoveCharacter(nint world, nint character, Vector3* velocity, Vector3* gravity, float step, int standing, int again, CharacterState* state);

    /// <summary>
    /// What a joint is made of, in world space as its bodies are now: <c>abyss_jolt_joint_def</c>. Which
    /// joint it is, as <see cref="Joint3DKind"/> numbers them; whether its bodies meet; where it holds its
    /// first body - the other, or the world - and its second, its own; its axis, and a direction square
    /// to it, which a hinge's angle is measured from and a ragdoll joint swings toward as far as its swing
    /// angle.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct JointDef(Joint3DKind Kind, int Collide, Vector3 Point1, Vector3 Point2, Vector3 Axis, Vector3 Normal);

    /// <summary>
    /// What a joint does that is set as it changes: <c>abyss_jolt_joint_tuning</c>. A hinge's and a
    /// slider's motor - off, to a speed, or to a target as a spring of its frequency and damping - and
    /// the most it may push with, and its limits, in radians or meters from where it was made; a
    /// distance joint's length, a rope's or a spring's; a ragdoll joint's swings and its twist's range,
    /// in radians.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct JointTuning(
        JointMotor3D Motor,
        float Speed,
        float Target,
        float MaxMotor,
        float MotorFrequency,
        float MotorDamping,
        int Limits,
        float Lower,
        float Upper,
        float Swing,
        float SwingAcross,
        float Distance,
        int MaxOnly,
        float Frequency,
        float Damping);

    /// <summary>What a joint held with in the last step, and where a hinge or a slider is: <c>abyss_jolt_joint_state</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct JointState
    {
        /// <summary>The force it held with, in newtons.</summary>
        public readonly float Force;

        /// <summary>The torque it held with, in newton meters.</summary>
        public readonly float Torque;

        /// <summary>A hinge's angle, in radians, or a slider's place, in meters, from where it was made.</summary>
        public readonly float Position;

        /// <summary>Nonzero while it holds its bodies; zero once a body of it was taken away.</summary>
        public readonly int Alive;
    }

    /// <summary>A joint holding <paramref name="body1"/> - <see cref="NoBody"/> for the world - and <paramref name="body2"/>; zero where it cannot be made.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_jolt_create_joint")]
    public static unsafe partial nint CreateJoint(nint world, JointDef* def, uint body1, uint body2);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_destroy_joint")]
    public static partial void DestroyJoint(nint world, nint joint);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_joint_collide")]
    public static partial void JointCollide(nint world, nint joint, int collide);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_tune_joint")]
    public static unsafe partial void TuneJoint(nint world, nint joint, JointTuning* tuning);

    [LibraryImport(Library, EntryPoint = "abyss_jolt_joint_read")]
    [SuppressGCTransition]
    public static unsafe partial void JointRead(nint world, nint joint, float step, JointState* state);

    /// <summary>The version of Jolt the library was built of, as Jolt says it.</summary>
    public static string GetVersion()
    {
        Version(out int major, out int minor, out int patch);
        return $"{major}.{minor}.{patch}";
    }
}
