using System.Runtime.InteropServices;

namespace Abyss.Physics2D;

/// <summary>
/// Box2D, Erin Catto's 2D physics engine (MIT), as the package's native folder carries it per
/// platform (<c>native/win-x64/box2d.dll</c>, <c>native/linux-x64/libbox2d.so</c>,
/// <c>native/osx-arm64/libbox2d.dylib</c>), which the game's build places beside the game: its C API
/// called directly, as 3.1.1's <c>box2d/include/box2d/box2d.h</c> declares it, plus the engine's own
/// entry points built into the same library (<c>abyss_b2_*</c>,
/// <c>rust/crates/abyss-box2d/shim/abyss_box2d.c</c>), which fill Box2D's definition structs from its own
/// defaults so none is mirrored here.
/// </summary>
/// <remarks>
/// <para>
/// Only what is mirrored here crosses: Box2D's ids, vectors, rotations, transforms, mass data and body
/// events, laid out as <c>id.h</c>, <c>math_functions.h</c>, <c>collision.h</c> and <c>types.h</c> lay them
/// out, and the buffers the engine's entry points copy query hits and step contacts into, laid out as
/// the shim lays them out.
/// </para>
/// <para>
/// A body's or a joint's state read back, which a step's every body is, is called without .NET's GC
/// transition (<c>[SuppressGCTransition]</c>): each reads Box2D's arrays and returns, taking no lock,
/// waking nothing and calling nothing back (<c>body.c</c>, <c>joint.c</c>), as such a call must. One
/// that wakes a body may move its whole island, so every setter keeps the transition.
/// </para>
/// </remarks>
internal static partial class Box2D
{
    /// <summary>The library's name, by which each platform's file is found.</summary>
    public const string Library = "box2d";

    /// <summary>A version of Box2D: <c>b2Version</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Version
    {
        /// <summary>Significant changes.</summary>
        public int Major;

        /// <summary>Incremental changes.</summary>
        public int Minor;

        /// <summary>Bug fixes.</summary>
        public int Revision;

        /// <inheritdoc/>
        public override readonly string ToString() => $"{Major}.{Minor}.{Revision}";
    }

    /// <summary>A world: <c>b2WorldId</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct WorldId(ushort Index, ushort Generation)
    {
        /// <summary>Whether it names a world; the default names none.</summary>
        public bool Known => Index != 0;
    }

    /// <summary>A body: <c>b2BodyId</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct BodyId(int Index, ushort World, ushort Generation);

    /// <summary>A shape: <c>b2ShapeId</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct ShapeId(int Index, ushort World, ushort Generation)
    {
        /// <summary>Whether it names a shape; Box2D's null shape names none.</summary>
        public bool Known => Index != 0;
    }

    /// <summary>A joint: <c>b2JointId</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct JointId(int Index, ushort World, ushort Generation)
    {
        /// <summary>Whether it names a joint; Box2D's null joint names none.</summary>
        public bool Known => Index != 0;
    }

    /// <summary>A point or a direction: <c>b2Vec2</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Vec2(float X, float Y);

    /// <summary>
    /// A body a player saw elsewhere than it is: <c>abyss_b2_seen</c>. Where it is now, turned by <see cref="Turn"/>
    /// about the world's origin and then moved by <see cref="Shift"/>, is where the player saw it.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Seen
    {
        public BodyId Body;
        public Vec2 Shift;
        public Rot Turn;
    }

    /// <summary>A rotation, its cosine and sine: <c>b2Rot</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Rot(float Cos, float Sin)
    {
        /// <summary>A rotation of <paramref name="radians"/>.</summary>
        public static Rot Of(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));

        /// <summary>Its angle in radians, from minus pi to pi.</summary>
        public float Angle => MathF.Atan2(Sin, Cos);
    }

    /// <summary>Where a body is and how it is turned: <c>b2Transform</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Pose(Vec2 Position, Rot Rotation);

    /// <summary>A body's mass, its center and how hard it is to turn: <c>b2MassData</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct MassData(float Mass, Vec2 Center, float RotationalInertia);

    /// <summary>A body moved by a step: <c>b2BodyMoveEvent</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct BodyMoveEvent
    {
        /// <summary>Where it is now.</summary>
        public readonly Pose Transform;

        /// <summary>Which body.</summary>
        public readonly BodyId Body;

        /// <summary>What it carries: its entity.</summary>
        public readonly nint UserData;

        /// <summary>Whether it fell asleep in the step.</summary>
        public readonly byte FellAsleep;
    }

    /// <summary>The bodies a step moved: <c>b2BodyEvents</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly unsafe struct BodyEvents
    {
        /// <summary>The first move.</summary>
        public readonly BodyMoveEvent* Moves;

        /// <summary>How many there are.</summary>
        public readonly int Count;
    }

    /// <summary>What a ray or a swept shape hit: <c>abyss_b2_hit</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Hit
    {
        /// <summary>The entity of the body whose shape it is.</summary>
        public readonly ulong Entity;

        /// <summary>The entity of the collider the shape was made of: the body's own, or one under it.</summary>
        public readonly ulong Collider;

        /// <summary>Where, in world space.</summary>
        public readonly Vec2 Point;

        /// <summary>The surface's normal there.</summary>
        public readonly Vec2 Normal;

        /// <summary>How far along the translation, from 0 to 1.</summary>
        public readonly float Fraction;
    }

    /// <summary>
    /// Two shapes that began or stopped touching, or a trigger and a shape that went into or out of it,
    /// the trigger first: <c>abyss_b2_touch</c>. Where shapes began touching, the middle of their
    /// contact points and the normal from the first into the second.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct Touch
    {
        /// <summary>The first shape.</summary>
        public readonly ShapeId A;

        /// <summary>The second.</summary>
        public readonly ShapeId B;

        /// <summary>Where they began touching.</summary>
        public readonly Vec2 Point;

        /// <summary>The normal from the first into the second.</summary>
        public readonly Vec2 Normal;
    }

    /// <summary>
    /// One plane a capsule mover meets where it is: <c>abyss_b2_mover_plane</c>. The shape's, the
    /// normal out of the shape, how far the mover is into it, and the shape's nearest point in world space.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct MoverPlane
    {
        /// <summary>The shape it is of.</summary>
        public readonly ShapeId Shape;

        /// <summary>The normal out of the shape, toward the mover.</summary>
        public readonly Vec2 Normal;

        /// <summary>How far the mover is into it.</summary>
        public readonly float Offset;

        /// <summary>The shape's point nearest the mover, in world space.</summary>
        public readonly Vec2 Point;
    }

    /// <summary>Where a swept capsule mover first meets a shape: <c>abyss_b2_mover_hit</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct MoverHit
    {
        /// <summary>The shape it meets; none where it meets nothing.</summary>
        public readonly ShapeId Shape;

        /// <summary>The surface's normal there.</summary>
        public readonly Vec2 Normal;

        /// <summary>Where, in world space.</summary>
        public readonly Vec2 Point;

        /// <summary>How far along the translation, 1 where it meets nothing.</summary>
        public readonly float Fraction;
    }

    /// <summary>
    /// A plane a mover is kept out of, and how much it pushed: <c>b2CollisionPlane</c>
    /// (<c>collision.h:797-811</c>), its bool a byte as C lays it out.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct CollisionPlane
    {
        /// <summary>The plane's normal.</summary>
        public Vec2 Normal;

        /// <summary>The plane's offset along its normal.</summary>
        public float Offset;

        /// <summary>How far the plane may push the mover; <see cref="float.MaxValue"/> as rigid as can be.</summary>
        public float PushLimit;

        /// <summary>How far it pushed, as the solver works it out.</summary>
        public float Push;

        /// <summary>Whether a velocity is clipped against it: 1 or 0.</summary>
        public byte ClipVelocity;
    }

    /// <summary>What the plane solver says: <c>b2PlaneSolverResult</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly struct PlaneSolverResult
    {
        /// <summary>How far the mover goes.</summary>
        public readonly Vec2 Translation;

        /// <summary>How many times the solver went round.</summary>
        public readonly int IterationCount;
    }

    /// <summary>The version of the library loaded: <c>b2GetVersion</c>.</summary>
    [LibraryImport(Library, EntryPoint = "b2GetVersion")]
    public static partial Version GetVersion();

    // The engine's own entry points, filling Box2D's definitions from its defaults.

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_world")]
    public static partial WorldId CreateWorld(float gravityX, float gravityY, float lengthUnitsPerMeter);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_body")]
    public static partial BodyId CreateBody(WorldId world, int type, float x, float y, float angle, ulong entity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_box")]
    public static partial ShapeId CreateBox(
        BodyId body, float halfWidth, float halfHeight, float centerX, float centerY, float angle, float radius,
        float density, float friction, float restitution, ulong category, ulong mask, [MarshalAs(UnmanagedType.U1)] bool sensor, ulong collider);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_circle")]
    public static partial ShapeId CreateCircle(
        BodyId body, float centerX, float centerY, float radius,
        float density, float friction, float restitution, ulong category, ulong mask, [MarshalAs(UnmanagedType.U1)] bool sensor, ulong collider);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_capsule")]
    public static partial ShapeId CreateCapsule(
        BodyId body, float x1, float y1, float x2, float y2, float radius,
        float density, float friction, float restitution, ulong category, ulong mask, [MarshalAs(UnmanagedType.U1)] bool sensor, ulong collider);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_polygon")]
    public static unsafe partial ShapeId CreatePolygon(
        BodyId body, Vec2* points, int count, float radius,
        float density, float friction, float restitution, ulong category, ulong mask, [MarshalAs(UnmanagedType.U1)] bool sensor, ulong collider);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_segment")]
    public static partial ShapeId CreateSegment(
        BodyId body, float x1, float y1, float x2, float y2,
        float friction, float restitution, ulong category, ulong mask, [MarshalAs(UnmanagedType.U1)] bool sensor, ulong collider);

    // Box2D's own.

    [LibraryImport(Library, EntryPoint = "abyss_b2_destroy_world")]
    public static partial void DestroyWorld(WorldId world);

    [LibraryImport(Library, EntryPoint = "abyss_b2_ignore")]
    public static partial void Ignore(WorldId world, ulong a, ulong b, [MarshalAs(UnmanagedType.U1)] bool ignore);

    [LibraryImport(Library, EntryPoint = "abyss_b2_set_one_way")]
    public static partial void SetOneWay(WorldId world, int slot, float upX, float upY, float least, [MarshalAs(UnmanagedType.U1)] bool used);

    [LibraryImport(Library, EntryPoint = "b2Shape_SetMaterial")]
    public static partial void SetMaterial(ShapeId shape, int material);

    [LibraryImport(Library, EntryPoint = "b2Body_ApplyMassFromShapes")]
    public static partial void ApplyMassFromShapes(BodyId body);

    [LibraryImport(Library, EntryPoint = "b2Body_GetMass")]
    [SuppressGCTransition]
    public static partial float GetMass(BodyId body);

    [LibraryImport(Library, EntryPoint = "b2Body_GetWorldCenterOfMass")]
    [SuppressGCTransition]
    public static partial Vec2 GetWorldCenterOfMass(BodyId body);

    [LibraryImport(Library, EntryPoint = "b2World_Step")]
    public static partial void Step(WorldId world, float timeStep, int subStepCount);

    [LibraryImport(Library, EntryPoint = "b2World_SetGravity")]
    public static partial void SetGravity(WorldId world, Vec2 gravity);

    [LibraryImport(Library, EntryPoint = "b2World_GetBodyEvents")]
    [SuppressGCTransition]
    public static partial BodyEvents GetBodyEvents(WorldId world);

    [LibraryImport(Library, EntryPoint = "b2DestroyBody")]
    public static partial void DestroyBody(BodyId body);

    [LibraryImport(Library, EntryPoint = "b2Body_SetType")]
    public static partial void SetType(BodyId body, int type);

    [LibraryImport(Library, EntryPoint = "b2Body_GetTransform")]
    [SuppressGCTransition]
    public static partial Pose GetPose(BodyId body);

    [LibraryImport(Library, EntryPoint = "b2Body_SetTransform")]
    public static partial void SetPose(BodyId body, Vec2 position, Rot rotation);

    [LibraryImport(Library, EntryPoint = "b2Body_SetTargetTransform")]
    public static partial void SetTargetPose(BodyId body, Pose target, float timeStep);

    [LibraryImport(Library, EntryPoint = "b2Body_GetLinearVelocity")]
    [SuppressGCTransition]
    public static partial Vec2 GetLinearVelocity(BodyId body);

    [LibraryImport(Library, EntryPoint = "b2Body_SetLinearVelocity")]
    public static partial void SetLinearVelocity(BodyId body, Vec2 velocity);

    [LibraryImport(Library, EntryPoint = "b2Body_GetAngularVelocity")]
    [SuppressGCTransition]
    public static partial float GetAngularVelocity(BodyId body);

    [LibraryImport(Library, EntryPoint = "b2Body_SetAngularVelocity")]
    public static partial void SetAngularVelocity(BodyId body, float velocity);

    [LibraryImport(Library, EntryPoint = "b2Body_ApplyForceToCenter")]
    public static partial void ApplyForce(BodyId body, Vec2 force, [MarshalAs(UnmanagedType.U1)] bool wake);

    [LibraryImport(Library, EntryPoint = "b2Body_ApplyTorque")]
    public static partial void ApplyTorque(BodyId body, float torque, [MarshalAs(UnmanagedType.U1)] bool wake);

    [LibraryImport(Library, EntryPoint = "b2Body_ApplyLinearImpulseToCenter")]
    public static partial void ApplyImpulse(BodyId body, Vec2 impulse, [MarshalAs(UnmanagedType.U1)] bool wake);

    [LibraryImport(Library, EntryPoint = "b2Body_ApplyLinearImpulse")]
    public static partial void ApplyImpulseAt(BodyId body, Vec2 impulse, Vec2 point, [MarshalAs(UnmanagedType.U1)] bool wake);

    [LibraryImport(Library, EntryPoint = "b2Body_GetWorldPointVelocity")]
    [SuppressGCTransition]
    public static partial Vec2 GetPointVelocity(BodyId body, Vec2 point);

    [LibraryImport(Library, EntryPoint = "b2Body_ApplyAngularImpulse")]
    public static partial void ApplyAngularImpulse(BodyId body, float impulse, [MarshalAs(UnmanagedType.U1)] bool wake);

    [LibraryImport(Library, EntryPoint = "b2Body_GetMassData")]
    [SuppressGCTransition]
    public static partial MassData GetMassData(BodyId body);

    [LibraryImport(Library, EntryPoint = "b2Body_SetMassData")]
    public static partial void SetMassData(BodyId body, MassData mass);

    [LibraryImport(Library, EntryPoint = "b2Body_SetLinearDamping")]
    public static partial void SetLinearDamping(BodyId body, float damping);

    [LibraryImport(Library, EntryPoint = "b2Body_SetAngularDamping")]
    public static partial void SetAngularDamping(BodyId body, float damping);

    [LibraryImport(Library, EntryPoint = "b2Body_SetGravityScale")]
    public static partial void SetGravityScale(BodyId body, float scale);

    [LibraryImport(Library, EntryPoint = "b2Body_SetFixedRotation")]
    public static partial void SetFixedRotation(BodyId body, [MarshalAs(UnmanagedType.U1)] bool fixedRotation);

    [LibraryImport(Library, EntryPoint = "b2Body_SetBullet")]
    public static partial void SetBullet(BodyId body, [MarshalAs(UnmanagedType.U1)] bool bullet);

    [LibraryImport(Library, EntryPoint = "b2Body_SetAwake")]
    public static partial void SetAwake(BodyId body, [MarshalAs(UnmanagedType.U1)] bool awake);

    /// <summary>Wakes every body with a shape over this one's, and it: what rested on it, asleep, falls or is pushed.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_b2_wake_around")]
    public static partial void WakeAround(BodyId body);

    [LibraryImport(Library, EntryPoint = "b2DestroyShape")]
    public static partial void DestroyShape(ShapeId shape, [MarshalAs(UnmanagedType.U1)] bool updateBodyMass);

    // Queries, on layers, triggers and what they start inside hit or passed over.

    [LibraryImport(Library, EntryPoint = "abyss_b2_cast_ray")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static unsafe partial bool CastRay(WorldId world, float x, float y, float dx, float dy, ulong layers, [MarshalAs(UnmanagedType.U1)] bool triggers, [MarshalAs(UnmanagedType.U1)] bool inside, Seen* seen, int seenCount, Hit* hit);

    [LibraryImport(Library, EntryPoint = "abyss_b2_cast_ray_all")]
    public static unsafe partial int CastRayAll(WorldId world, float x, float y, float dx, float dy, ulong layers, [MarshalAs(UnmanagedType.U1)] bool triggers, [MarshalAs(UnmanagedType.U1)] bool inside, Seen* seen, int seenCount, Hit* hits, int capacity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_collider_cast_address")]
    public static partial nint ColliderCastAddress();

    [LibraryImport(Library, EntryPoint = "abyss_b2_cast_shape")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static unsafe partial bool CastShape(WorldId world, Vec2* points, int count, float radius, float dx, float dy, ulong layers, [MarshalAs(UnmanagedType.U1)] bool triggers, [MarshalAs(UnmanagedType.U1)] bool inside, Seen* seen, int seenCount, Hit* hit);

    [LibraryImport(Library, EntryPoint = "abyss_b2_overlap")]
    public static unsafe partial int Overlap(WorldId world, Vec2* points, int count, float radius, ulong layers, [MarshalAs(UnmanagedType.U1)] bool triggers, Seen* seen, int seenCount, ulong* entities, int capacity);

    // A character's capsule moved: the planes it meets, swept, and the plane solver's, Box2D's own.

    [LibraryImport(Library, EntryPoint = "abyss_b2_collide_mover")]
    public static unsafe partial int CollideMover(WorldId world, Vec2 center1, Vec2 center2, float radius, ulong layers, BodyId self, BodyId also, MoverPlane* planes, int capacity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_cast_mover")]
    public static unsafe partial void CastMover(WorldId world, Vec2 center1, Vec2 center2, float radius, Vec2 translation, ulong layers, BodyId self, BodyId also, MoverHit* hit);

    [LibraryImport(Library, EntryPoint = "abyss_b2_cast_mover_ray")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static unsafe partial bool CastMoverRay(WorldId world, Vec2 origin, Vec2 translation, ulong layers, BodyId self, Hit* hit);

    [LibraryImport(Library, EntryPoint = "b2SolvePlanes")]
    public static unsafe partial PlaneSolverResult SolvePlanes(Vec2 targetDelta, CollisionPlane* planes, int count);

    [LibraryImport(Library, EntryPoint = "b2ClipVector")]
    public static unsafe partial Vec2 ClipVector(Vec2 vector, CollisionPlane* planes, int count);

    // What the last step's contacts and triggers were: how many, as many as there is room for copied.

    [LibraryImport(Library, EntryPoint = "abyss_b2_contacts_began")]
    public static unsafe partial int ContactsBegan(WorldId world, Touch* touches, int capacity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_contacts_ended")]
    public static unsafe partial int ContactsEnded(WorldId world, Touch* touches, int capacity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_sensors_began")]
    public static unsafe partial int SensorsBegan(WorldId world, Touch* touches, int capacity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_sensors_ended")]
    public static unsafe partial int SensorsEnded(WorldId world, Touch* touches, int capacity);

    // What touches now, as the last step left it: a body's contacts, and what is inside a trigger.

    [LibraryImport(Library, EntryPoint = "abyss_b2_body_touching")]
    public static unsafe partial int BodyTouching(BodyId body, Touch* touches, int capacity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_sensor_inside")]
    public static unsafe partial int SensorInside(ShapeId sensor, Touch* touches, int capacity);

    // Joints: made by the engine's entry points from Box2D's defaults, set and asked by Box2D's own.

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_revolute")]
    public static partial JointId CreateRevolute(WorldId world, BodyId a, BodyId b, Vec2 anchorA, Vec2 anchorB, float referenceAngle, [MarshalAs(UnmanagedType.U1)] bool collide, ulong entity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_prismatic")]
    public static partial JointId CreatePrismatic(WorldId world, BodyId a, BodyId b, Vec2 anchorA, Vec2 anchorB, Vec2 axisA, float referenceAngle, [MarshalAs(UnmanagedType.U1)] bool collide, ulong entity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_wheel")]
    public static partial JointId CreateWheel(WorldId world, BodyId a, BodyId b, Vec2 anchorA, Vec2 anchorB, Vec2 axisA, [MarshalAs(UnmanagedType.U1)] bool collide, ulong entity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_distance")]
    public static partial JointId CreateDistance(WorldId world, BodyId a, BodyId b, Vec2 anchorA, Vec2 anchorB, [MarshalAs(UnmanagedType.U1)] bool collide, ulong entity);

    [LibraryImport(Library, EntryPoint = "abyss_b2_create_weld")]
    public static partial JointId CreateWeld(WorldId world, BodyId a, BodyId b, Vec2 anchorA, Vec2 anchorB, float referenceAngle, [MarshalAs(UnmanagedType.U1)] bool collide, ulong entity);

    [LibraryImport(Library, EntryPoint = "b2DestroyJoint")]
    public static partial void DestroyJoint(JointId joint);

    [LibraryImport(Library, EntryPoint = "b2Joint_IsValid")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool JointIsValid(JointId joint);

    [LibraryImport(Library, EntryPoint = "b2Joint_SetCollideConnected")]
    public static partial void SetCollideConnected(JointId joint, [MarshalAs(UnmanagedType.U1)] bool collide);

    [LibraryImport(Library, EntryPoint = "b2Joint_WakeBodies")]
    public static partial void WakeBodies(JointId joint);

    [LibraryImport(Library, EntryPoint = "b2Joint_GetConstraintForce")]
    [SuppressGCTransition]
    public static partial Vec2 GetConstraintForce(JointId joint);

    [LibraryImport(Library, EntryPoint = "b2Joint_GetConstraintTorque")]
    [SuppressGCTransition]
    public static partial float GetConstraintTorque(JointId joint);

    [LibraryImport(Library, EntryPoint = "b2RevoluteJoint_EnableMotor")]
    public static partial void RevoluteEnableMotor(JointId joint, [MarshalAs(UnmanagedType.U1)] bool enable);

    [LibraryImport(Library, EntryPoint = "b2RevoluteJoint_SetMotorSpeed")]
    public static partial void RevoluteSetMotorSpeed(JointId joint, float speed);

    [LibraryImport(Library, EntryPoint = "b2RevoluteJoint_SetMaxMotorTorque")]
    public static partial void RevoluteSetMaxMotorTorque(JointId joint, float torque);

    [LibraryImport(Library, EntryPoint = "b2RevoluteJoint_EnableLimit")]
    public static partial void RevoluteEnableLimit(JointId joint, [MarshalAs(UnmanagedType.U1)] bool enable);

    [LibraryImport(Library, EntryPoint = "b2RevoluteJoint_SetLimits")]
    public static partial void RevoluteSetLimits(JointId joint, float lower, float upper);

    [LibraryImport(Library, EntryPoint = "b2RevoluteJoint_GetAngle")]
    [SuppressGCTransition]
    public static partial float RevoluteGetAngle(JointId joint);

    [LibraryImport(Library, EntryPoint = "b2PrismaticJoint_EnableMotor")]
    public static partial void PrismaticEnableMotor(JointId joint, [MarshalAs(UnmanagedType.U1)] bool enable);

    [LibraryImport(Library, EntryPoint = "b2PrismaticJoint_SetMotorSpeed")]
    public static partial void PrismaticSetMotorSpeed(JointId joint, float speed);

    [LibraryImport(Library, EntryPoint = "b2PrismaticJoint_SetMaxMotorForce")]
    public static partial void PrismaticSetMaxMotorForce(JointId joint, float force);

    [LibraryImport(Library, EntryPoint = "b2PrismaticJoint_EnableLimit")]
    public static partial void PrismaticEnableLimit(JointId joint, [MarshalAs(UnmanagedType.U1)] bool enable);

    [LibraryImport(Library, EntryPoint = "b2PrismaticJoint_SetLimits")]
    public static partial void PrismaticSetLimits(JointId joint, float lower, float upper);

    [LibraryImport(Library, EntryPoint = "b2PrismaticJoint_GetTranslation")]
    [SuppressGCTransition]
    public static partial float PrismaticGetTranslation(JointId joint);

    [LibraryImport(Library, EntryPoint = "b2WheelJoint_EnableSpring")]
    public static partial void WheelEnableSpring(JointId joint, [MarshalAs(UnmanagedType.U1)] bool enable);

    [LibraryImport(Library, EntryPoint = "b2WheelJoint_SetSpringHertz")]
    public static partial void WheelSetSpringHertz(JointId joint, float hertz);

    [LibraryImport(Library, EntryPoint = "b2WheelJoint_SetSpringDampingRatio")]
    public static partial void WheelSetSpringDampingRatio(JointId joint, float ratio);

    [LibraryImport(Library, EntryPoint = "b2WheelJoint_EnableMotor")]
    public static partial void WheelEnableMotor(JointId joint, [MarshalAs(UnmanagedType.U1)] bool enable);

    [LibraryImport(Library, EntryPoint = "b2WheelJoint_SetMotorSpeed")]
    public static partial void WheelSetMotorSpeed(JointId joint, float speed);

    [LibraryImport(Library, EntryPoint = "b2WheelJoint_SetMaxMotorTorque")]
    public static partial void WheelSetMaxMotorTorque(JointId joint, float torque);

    [LibraryImport(Library, EntryPoint = "b2DistanceJoint_SetLength")]
    public static partial void DistanceSetLength(JointId joint, float length);

    [LibraryImport(Library, EntryPoint = "b2DistanceJoint_EnableSpring")]
    public static partial void DistanceEnableSpring(JointId joint, [MarshalAs(UnmanagedType.U1)] bool enable);

    [LibraryImport(Library, EntryPoint = "b2DistanceJoint_SetSpringHertz")]
    public static partial void DistanceSetSpringHertz(JointId joint, float hertz);

    [LibraryImport(Library, EntryPoint = "b2DistanceJoint_SetSpringDampingRatio")]
    public static partial void DistanceSetSpringDampingRatio(JointId joint, float ratio);

    [LibraryImport(Library, EntryPoint = "b2DistanceJoint_EnableLimit")]
    public static partial void DistanceEnableLimit(JointId joint, [MarshalAs(UnmanagedType.U1)] bool enable);

    [LibraryImport(Library, EntryPoint = "b2DistanceJoint_SetLengthRange")]
    public static partial void DistanceSetLengthRange(JointId joint, float least, float most);

    [LibraryImport(Library, EntryPoint = "b2DistanceJoint_GetCurrentLength")]
    [SuppressGCTransition]
    public static partial float DistanceGetCurrentLength(JointId joint);

    [LibraryImport(Library, EntryPoint = "b2WeldJoint_SetLinearHertz")]
    public static partial void WeldSetLinearHertz(JointId joint, float hertz);

    [LibraryImport(Library, EntryPoint = "b2WeldJoint_SetAngularHertz")]
    public static partial void WeldSetAngularHertz(JointId joint, float hertz);

    [LibraryImport(Library, EntryPoint = "b2WeldJoint_SetLinearDampingRatio")]
    public static partial void WeldSetLinearDampingRatio(JointId joint, float ratio);

    [LibraryImport(Library, EntryPoint = "b2WeldJoint_SetAngularDampingRatio")]
    public static partial void WeldSetAngularDampingRatio(JointId joint, float ratio);
}
