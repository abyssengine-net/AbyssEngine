// The engine's entry points into Jolt Physics, built into the same library as Jolt (see build.rs):
// what the Physics 3D package's C# calls, as C, since Jolt's own API is C++. They are shaped for the
// package rather than for Jolt: a body is made of the parts its colliders say, in one call, each part
// keeping its collider's entity, layer and material; and what a step left of every body is read back
// in one call.
//
// Layers. A body is on the layers its colliders are on — a body's own and those of the entities under
// it — so the object layer Jolt is told is a set of layers, numbered as it is first seen, its lowest
// bit whether it moves, which broad phase tree it is in: two bodies meet where a layer of one meets a
// layer of the other in the matrix, and Jolt itself never has two that do not move meet. Where a
// body's colliders are on more than one layer, a filter then asks the same of each two colliders that
// touch.
//
// Materials. Each collider says its own friction and bounciness; two that touch hold as the square
// root of their frictions multiplied, and bounce as the bouncier, as Box2D mixes them.
//
// Joints. Each joint is a constraint of Jolt's between the body it is on and another, or the world,
// made in world space where the bodies are as it is made: a hinge's angle and a slider's place are
// from there. Two bodies a joint holds that are not to meet are a pair counted for each joint that
// holds them, so the pairs code asks not to meet are left as they were.
//
// Meshes. A mesh colliders are made of is made once (abyss_jolt_create_mesh) and shared by each of
// them: its triangles one shape of Jolt's, scaled for each collider by a shape of its own that says
// which collider it is, so what a collider is is found by the first shape down the way from its
// body's to the sub-shape that says one; and its hull, a collider's own made of its corners scaled.
// A terrain's ground is such a mesh too (abyss_jolt_create_heights), its heights Jolt's height field.

#include <Jolt/Jolt.h>

#include <Jolt/Core/Factory.h>
#include <Jolt/Core/IssueReporting.h>
#include <Jolt/Core/JobSystemThreadPool.h>
#include <Jolt/Core/TempAllocator.h>
#include <Jolt/Physics/Body/BodyCreationSettings.h>
#include <Jolt/Physics/Body/BodyLock.h>
#include <Jolt/Physics/Character/CharacterVirtual.h>
#include <Jolt/Physics/Collision/CastResult.h>
#include <Jolt/Physics/Collision/CollidePointResult.h>
#include <Jolt/Physics/Collision/CollideShape.h>
#include <Jolt/Physics/Collision/CollisionCollectorImpl.h>
#include <Jolt/Physics/Collision/ContactListener.h>
#include <Jolt/Physics/Collision/EstimateCollisionResponse.h>
#include <Jolt/Physics/Collision/NarrowPhaseQuery.h>
#include <Jolt/Physics/Collision/RayCast.h>
#include <Jolt/Physics/Collision/ShapeCast.h>
#include <Jolt/Physics/Collision/Shape/BoxShape.h>
#include <Jolt/Physics/Collision/Shape/CapsuleShape.h>
#include <Jolt/Physics/Collision/Shape/ConvexHullShape.h>
#include <Jolt/Physics/Collision/Shape/CylinderShape.h>
#include <Jolt/Physics/Collision/Shape/EmptyShape.h>
#include <Jolt/Physics/Collision/Shape/HeightFieldShape.h>
#include <Jolt/Physics/Collision/Shape/MeshShape.h>
#include <Jolt/Physics/Collision/Shape/RotatedTranslatedShape.h>
#include <Jolt/Physics/Collision/Shape/ScaledShape.h>
#include <Jolt/Physics/Collision/Shape/SphereShape.h>
#include <Jolt/Physics/Collision/Shape/StaticCompoundShape.h>
#include <Jolt/Physics/Collision/SimShapeFilter.h>
#include <Jolt/Physics/Collision/TransformedShape.h>
#include <Jolt/Physics/Constraints/DistanceConstraint.h>
#include <Jolt/Physics/Constraints/FixedConstraint.h>
#include <Jolt/Physics/Constraints/HingeConstraint.h>
#include <Jolt/Physics/Constraints/PointConstraint.h>
#include <Jolt/Physics/Constraints/SliderConstraint.h>
#include <Jolt/Physics/Constraints/SwingTwistConstraint.h>
#include <Jolt/Physics/PhysicsSettings.h>
#include <Jolt/Physics/PhysicsSystem.h>
#include <Jolt/RegisterTypes.h>

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdarg>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <map>
#include <memory>
#include <mutex>
#include <tuple>
#include <unordered_map>
#include <unordered_set>
#include <utility>
#include <vector>

#if defined(_WIN32)
#define ABYSS_JOLT_API extern "C" __declspec(dllexport)
#else
#define ABYSS_JOLT_API extern "C" __attribute__((visibility("default")))
#endif

using namespace JPH;

// ---- What crosses, laid out as the package's C# lays it out (Jolt.cs) -------------------------------

struct abyss_jolt_vec3
{
    float x, y, z;
};

struct abyss_jolt_quat
{
    float x, y, z, w;
};

// The kinds of part a body is made of.
enum : int32_t
{
    ABYSS_JOLT_BOX = 0,
    ABYSS_JOLT_SPHERE = 1,
    ABYSS_JOLT_CAPSULE = 2,
    ABYSS_JOLT_MESH = 3,
    ABYSS_JOLT_HULL = 4,
    ABYSS_JOLT_CYLINDER = 5,
    ABYSS_JOLT_HEIGHTS = 6,
};

struct AbyssMesh;
struct AbyssCharacter;
struct AbyssJoint;

// One part of a body: one collider's shape, in the body's own space, what it is made of, and whose it
// is. A box's half sizes are x, y and z; a sphere's radius x; a capsule's radius x and half the length
// of its middle y, along its own Y; a cylinder's radius x and half its height y, along its own Y; a
// mesh's triangles or its hull, mesh, scaled by x, y and z; a terrain's ground, mesh as
// abyss_jolt_create_heights made it, scaled the same.
struct abyss_jolt_part
{
    int32_t kind;
    float x, y, z;
    abyss_jolt_vec3 position;
    abyss_jolt_quat rotation;
    float density;
    float friction;
    float restitution;
    uint32_t layer;
    uint64_t collider;
    AbyssMesh *mesh;
};

// How a body moves, and what moves it.
struct abyss_jolt_body_def
{
    int32_t motion;         // 0 static, 1 kinematic, 2 dynamic, as Jolt's EMotionType
    uint32_t allowed;       // which ways it may move and turn, as Jolt's EAllowedDOFs; never none
    float mass;             // its mass, in kilograms, where it is not worked out from its parts
    int32_t auto_mass;      // nonzero: its mass is its parts' volumes times their densities
    float gravity_factor;
    float linear_damping;
    float angular_damping;
    int32_t continuous;     // nonzero: swept between steps, so it does not pass through what is thin
    int32_t sensor;         // 0 a body; 1 the triggers of a body that moves; 2 those of ground
};

// Two colliders that began or stopped touching, or touch now, or a trigger and a collider that went
// into or came out of it or are in it: the bodies, a trigger's its own body's, and the colliders. Where
// they began touching or touch, the middle of their contact points, the normal from A into B, B's
// velocity there less A's, and as they began, the push B was given.
struct abyss_jolt_touch
{
    uint64_t bodyA;
    uint64_t bodyB;
    uint64_t colliderA;
    uint64_t colliderB;
    abyss_jolt_vec3 point;
    abyss_jolt_vec3 normal;
    abyss_jolt_vec3 relative;
    abyss_jolt_vec3 impulse;
    uint32_t sensor;        // 0 none; 1 A is the trigger; 2 B is
    uint32_t pad;
};

// What a ray or a swept shape hit: the body, its collider, where, the surface's normal there and how
// far along the way, from 0 to 1.
struct abyss_jolt_hit
{
    uint64_t entity;
    uint64_t collider;
    abyss_jolt_vec3 point;
    abyss_jolt_vec3 normal;
    float fraction;
    uint32_t pad;
};

// What a query finds: bit 0 triggers too, bit 1 what it starts inside of.
enum : uint32_t
{
    ABYSS_JOLT_HIT_TRIGGERS = 1,
    ABYSS_JOLT_START_INSIDE = 2,
};

// A body a player saw elsewhere than it is: where it is now, turned by turn about the world's origin and
// then moved by shift, is where the player saw it. What a query asks as a player saw the world.
struct abyss_jolt_seen
{
    uint32_t body;
    abyss_jolt_vec3 shift;
    abyss_jolt_quat turn;
};

// What a step left of a body.
struct abyss_jolt_state
{
    abyss_jolt_vec3 position;
    abyss_jolt_quat rotation;
    abyss_jolt_vec3 linear;
    abyss_jolt_vec3 angular;
    float mass;             // a dynamic body's; zero for any other
    uint32_t active;        // nonzero while it is awake
};

// ---- Jolt, once for the library -------------------------------------------------------------------

static void abyss_trace(const char *format, ...)
{
    va_list list;
    va_start(list, format);
    std::fputs("Jolt: ", stderr);
    std::vfprintf(stderr, format, list);
    std::fputc('\n', stderr);
    va_end(list);
}

#ifdef JPH_ENABLE_ASSERTS
// Said, never broken on: a debug build of the engine goes on as a release build would.
static bool abyss_assert_failed(const char *expression, const char *message, const char *file, uint line)
{
    std::fprintf(stderr, "Jolt: %s:%u: (%s) %s\n", file, line, expression, message != nullptr ? message : "");
    return false;
}
#endif

static void abyss_start()
{
    static std::once_flag started;
    std::call_once(started, [] {
        RegisterDefaultAllocator();
        Trace = abyss_trace;
        JPH_IF_ENABLE_ASSERTS(AssertFailed = abyss_assert_failed;)
        Factory::sInstance = new Factory();
        RegisterTypes();
    });
}

// ---- A world ---------------------------------------------------------------------------------------

// A collider a part was made of: what its shape's user data points at, for the filter and the
// materials to find.
struct AbyssCollider
{
    uint64_t entity;
    float friction;
    float restitution;
    uint32_t layer;
};

// What the shim keeps of a body: the colliders its shape's parts point at, and the layers they are on.
struct AbyssBody
{
    std::vector<std::unique_ptr<AbyssCollider>> colliders;
    uint32_t layers = 0;
};

// How many meshes are made and not let go of: abyss_jolt_meshes_alive.
static std::atomic<int32_t> abyssMeshesAlive{0};

// A mesh colliders are made of, the same for each: its corners and triangles, its triangles made one
// shape, and its hull, each worked out as a collider first asks for it, or ahead on the thread a game
// made it on. Let go of on the engine thread; the shapes it made are kept by the bodies made of them
// as long as they are.
struct AbyssMesh
{
    AbyssMesh() { abyssMeshesAlive.fetch_add(1, std::memory_order_relaxed); }
    ~AbyssMesh() { abyssMeshesAlive.fetch_sub(1, std::memory_order_relaxed); }
    AbyssMesh(const AbyssMesh &) = delete;
    AbyssMesh &operator=(const AbyssMesh &) = delete;

    VertexList positions;
    IndexedTriangleList triangles;
    RefConst<Shape> shape;
    Ref<ConvexHullShape> hull;
    bool shapeTried = false;
    bool hullTried = false;

    // What it is saved as, worked out the first time it is asked for: abyss_jolt_mesh_save.
    std::vector<uint8_t> saved;
    bool savedTried = false;
};

struct AbyssWorld;

// Two broad phase layers: what does not move, and what does.
class AbyssBroadPhaseLayers final : public BroadPhaseLayerInterface
{
public:
    uint GetNumBroadPhaseLayers() const override { return 2; }

    BroadPhaseLayer GetBroadPhaseLayer(ObjectLayer inLayer) const override { return BroadPhaseLayer(BroadPhaseLayer::Type(inLayer & 1)); }

#if defined(JPH_EXTERNAL_PROFILE) || defined(JPH_PROFILE_ENABLED)
    const char *GetBroadPhaseLayerName(BroadPhaseLayer inLayer) const override { return inLayer.GetValue() == 0 ? "Still" : "Moving"; }
#endif
};

// Each tree for every body: only a body that moves looks for what it meets, so what does not move is
// never asked about what does not move.
class AbyssObjectVsBroadPhase final : public ObjectVsBroadPhaseLayerFilter
{
public:
    bool ShouldCollide(ObjectLayer, BroadPhaseLayer) const override { return true; }
};

// Two bodies meet where a layer of one's meets a layer of the other's.
class AbyssLayerPairs final : public ObjectLayerPairFilter
{
public:
    explicit AbyssLayerPairs(const AbyssWorld &world) : mWorld(world) { }

    bool ShouldCollide(ObjectLayer inA, ObjectLayer inB) const override;

private:
    const AbyssWorld &mWorld;
};

// Two colliders meet where their layers do, and where no pair asked not to meet names either's body or
// collider: asked only where a body's colliders are on several layers, or a pair is asked not to meet.
class AbyssColliderFilter final : public SimShapeFilter
{
public:
    explicit AbyssColliderFilter(const AbyssWorld &world) : mWorld(world) { }

    bool ShouldCollide(const Body &inBody1, const Shape *inShape1, const SubShapeID &inSubShapeIDOfShape1,
                       const Body &inBody2, const Shape *inShape2, const SubShapeID &inSubShapeIDOfShape2) const override;

private:
    const AbyssWorld &mWorld;
};

// What Jolt said of a pair of sub-shapes during a step, in the order it said it: begun, still touching,
// or ended, with what the shim keeps of the two as it began or went on.
struct AbyssContact
{
    uint64_t bodyA = 0;
    uint64_t bodyB = 0;
    uint64_t colliderA = 0;
    uint64_t colliderB = 0;
    BodyID idA;
    BodyID idB;
    Vec3 point = Vec3::sZero();
    Vec3 normal = Vec3::sZero();
    Vec3 relative = Vec3::sZero();
    Vec3 impulse = Vec3::sZero();
    uint32_t sensor = 0;

    // Kept while a body of it sleeps: Jolt says a contact ended as a body of it goes to sleep.
    bool asleep = false;

    // How many steps it has not been found again since a body of it woke.
    int missed = 0;

    // Whether Jolt said it touches in the step just taken.
    bool found = false;
};

enum : uint8_t
{
    ABYSS_ADDED = 0,
    ABYSS_PERSISTED = 1,
    ABYSS_REMOVED = 2,
};

struct AbyssSaid
{
    uint64_t order;
    uint8_t kind;
    SubShapeIDPair key;
    AbyssContact contact;
};

// What touches, as Jolt says it from its threads: kept as said, and made sense of after the step.
class AbyssContacts final : public ContactListener
{
public:
    explicit AbyssContacts(AbyssWorld *world) : mWorld(*world) { }

    ValidateResult OnContactValidate(const Body &inBody1, const Body &inBody2, RVec3Arg inBaseOffset, const CollideShapeResult &inCollisionResult) override;

    void OnContactAdded(const Body &inBody1, const Body &inBody2, const ContactManifold &inManifold, ContactSettings &ioSettings) override { Say(inBody1, inBody2, inManifold, ioSettings, ABYSS_ADDED); }

    void OnContactPersisted(const Body &inBody1, const Body &inBody2, const ContactManifold &inManifold, ContactSettings &ioSettings) override { Say(inBody1, inBody2, inManifold, ioSettings, ABYSS_PERSISTED); }

    void OnContactRemoved(const SubShapeIDPair &inSubShapePair) override;

private:
    void Say(const Body &inBody1, const Body &inBody2, const ContactManifold &inManifold, const ContactSettings &ioSettings, uint8_t kind);

    AbyssWorld &mWorld;
};

struct AbyssWorld
{
    AbyssBroadPhaseLayers layers;
    AbyssObjectVsBroadPhase objectVsBroadPhase;
    AbyssLayerPairs pairs{*this};
    AbyssColliderFilter filter{*this};
    AbyssContacts listener;
    TempAllocatorImplWithMallocFallback temp{32 * 1024 * 1024};
    JobSystemThreadPool jobs{cMaxPhysicsJobs, cMaxPhysicsBarriers, -1};
    PhysicsSystem system;

    AbyssWorld() : listener(this) { }

    // Which layers each layer meets, a bit a layer.
    uint32_t matrix[32];

    // Each set of layers a body is on, by the number its object layer says, and which layers it meets.
    std::vector<uint32_t> sets;
    std::vector<uint32_t> met;

    std::unordered_map<uint32_t, AbyssBody> bodies;

    // How many bodies are on more than one layer, which the collider filter is set for.
    int mixed = 0;

    // How many bodies were added since the broad phase was last made over.
    int added = 0;

    // What Jolt said of contacts during a step, from its threads, in the order it said it.
    std::mutex saying;
    std::vector<AbyssSaid> said;
    uint64_t order = 0;

    // Every pair of sub-shapes touching, asleep or not, and what the last step began and ended.
    std::unordered_map<SubShapeIDPair, AbyssContact> contacts;
    std::vector<abyss_jolt_touch> began;
    std::vector<abyss_jolt_touch> ended;

    // The trigger bodies of ground, which find no ground.
    std::unordered_set<uint32_t> groundSensors;

    // The ball the engine's collider casts sweep, one across, scaled to each: made as it is first cast.
    RefConst<Shape> ball;

    // The pairs of entities — bodies or colliders — that do not meet, the lower first, sorted.
    std::vector<std::pair<uint64_t, uint64_t>> ignored;

    // The characters made in it, let go of before it is.
    std::unordered_set<AbyssCharacter *> characters;

    // The joints made in it, let go of before it is; and, for each two bodies held by joints that do
    // not have them meet, by their ids, the lower first, how many such joints hold them.
    std::unordered_set<AbyssJoint *> joints;
    std::map<std::pair<uint32_t, uint32_t>, int> jointed;

    // Whether a joint holding two bodies has them not meet.
    bool Jointed(const BodyID &a, const BodyID &b) const
    {
        if (jointed.empty())
        {
            return false;
        }

        uint32_t first = a.GetIndexAndSequenceNumber();
        uint32_t second = b.GetIndexAndSequenceNumber();
        return jointed.count(first < second ? std::make_pair(first, second) : std::make_pair(second, first)) != 0;
    }

    bool IgnoresPair(uint64_t a, uint64_t b) const
    {
        std::pair<uint64_t, uint64_t> pair = a < b ? std::make_pair(a, b) : std::make_pair(b, a);
        return std::binary_search(ignored.begin(), ignored.end(), pair);
    }

    // Whether either body or collider of one is asked not to meet either of the other's.
    bool Ignores(uint64_t bodyA, uint64_t colliderA, uint64_t bodyB, uint64_t colliderB) const
    {
        return !ignored.empty()
            && (IgnoresPair(bodyA, bodyB) || IgnoresPair(bodyA, colliderB) || IgnoresPair(colliderA, bodyB) || IgnoresPair(colliderA, colliderB));
    }

    // Which layers a set of them meets.
    uint32_t MetBy(uint32_t set) const
    {
        uint32_t meets = 0;
        for (uint32_t layer = 0; layer < 32; ++layer)
        {
            if ((set >> layer) & 1u)
            {
                meets |= matrix[layer];
            }
        }

        return meets;
    }

    // The object layer of a body on these layers that moves or does not.
    ObjectLayer LayerOf(uint32_t set, bool moving)
    {
        size_t at = 0;
        while (at < sets.size() && sets[at] != set)
        {
            ++at;
        }

        if (at == sets.size())
        {
            if (sets.size() >= 0x7FFF)
            {
                at = 0;
            }
            else
            {
                sets.push_back(set);
                met.push_back(MetBy(set));
            }
        }

        return ObjectLayer((at << 1) | (moving ? 1u : 0u));
    }
};

bool AbyssLayerPairs::ShouldCollide(ObjectLayer inA, ObjectLayer inB) const
{
    return (mWorld.met[inA >> 1] & mWorld.sets[inB >> 1]) != 0;
}

// The collider a sub-shape of a body's shape is part of: what the first shape down the way to it says,
// a part's own shape or the scaled shape a mesh's triangles are shared through; none for one that is
// no collider's. Jolt's own sub-shape user data is the innermost shape's, which a mesh's is not.
static const AbyssCollider *abyss_collider_at(const Shape *shape, SubShapeID id)
{
    for (;;)
    {
        if (shape->GetUserData() != 0)
        {
            return reinterpret_cast<const AbyssCollider *>(shape->GetUserData());
        }

        switch (shape->GetType())
        {
        case EShapeType::Compound:
        {
            const CompoundShape *compound = static_cast<const CompoundShape *>(shape);
            if (!compound->IsSubShapeIDValid(id))
            {
                return nullptr;
            }

            SubShapeID rest;
            uint index = compound->GetSubShapeIndexFromID(id, rest);
            shape = compound->GetSubShape(index).mShape;
            id = rest;
            break;
        }
        case EShapeType::Decorated:
            shape = static_cast<const DecoratedShape *>(shape)->GetInnerShape();
            break;
        default:
            return nullptr;
        }
    }
}

// The collider of the part of a body a contact or a hit is on, or none.
static const AbyssCollider *abyss_collider_of(const Body &inBody, const SubShapeID &inSubShape)
{
    return abyss_collider_at(inBody.GetShape(), inSubShape);
}

// The collider a shape a filter is asked of is, under the shape of its body: its own, or, for a mesh's
// triangles shared between colliders, the one above it on the way down; none for a compound's own
// shape or a part's turn and place, whose parts are asked after.
static const AbyssCollider *abyss_collider_asked(const Shape *body, const Shape *shape, const SubShapeID &id)
{
    if (shape->GetUserData() != 0)
    {
        return reinterpret_cast<const AbyssCollider *>(shape->GetUserData());
    }

    if (shape->GetType() == EShapeType::Compound || shape->GetType() == EShapeType::Decorated)
    {
        return nullptr;
    }

    return abyss_collider_at(body, id);
}

bool AbyssColliderFilter::ShouldCollide(const Body &inBody1, const Shape *inShape1, const SubShapeID &inSubShapeIDOfShape1, const Body &inBody2,
                                        const Shape *inShape2, const SubShapeID &inSubShapeIDOfShape2) const
{
    const AbyssCollider *a = abyss_collider_asked(inBody1.GetShape(), inShape1, inSubShapeIDOfShape1);
    const AbyssCollider *b = abyss_collider_asked(inBody2.GetShape(), inShape2, inSubShapeIDOfShape2);
    if (a == nullptr || b == nullptr)
    {
        return true;
    }

    return ((mWorld.matrix[a->layer] >> b->layer) & 1u) != 0
        && !mWorld.Ignores(inBody1.GetUserData(), a->entity, inBody2.GetUserData(), b->entity);
}

// A trigger never finds another, nor its own body, and ground's never finds ground.
ValidateResult AbyssContacts::OnContactValidate(const Body &inBody1, const Body &inBody2, RVec3Arg, const CollideShapeResult &)
{
    bool sensor1 = inBody1.IsSensor();
    bool sensor2 = inBody2.IsSensor();
    if (!sensor1 && !sensor2)
    {
        // Two bodies a joint holds, which it has not meet.
        return mWorld.Jointed(inBody1.GetID(), inBody2.GetID()) ? ValidateResult::RejectAllContactsForThisBodyPair : ValidateResult::AcceptAllContactsForThisBodyPair;
    }

    if (sensor1 && sensor2)
    {
        return ValidateResult::RejectAllContactsForThisBodyPair;
    }

    if (inBody1.GetUserData() == inBody2.GetUserData())
    {
        return ValidateResult::RejectAllContactsForThisBodyPair;
    }

    const Body &sensor = sensor1 ? inBody1 : inBody2;
    const Body &other = sensor1 ? inBody2 : inBody1;
    if (other.IsStatic() && mWorld.groundSensors.count(sensor.GetID().GetIndexAndSequenceNumber()) != 0)
    {
        return ValidateResult::RejectAllContactsForThisBodyPair;
    }

    return ValidateResult::AcceptAllContactsForThisBodyPair;
}

// A pair of sub-shapes found touching, as it began or goes on: its bodies' entities and its colliders',
// the middle of its contact points, the normal, and as it begins, how fast they hit and how hard.
void AbyssContacts::Say(const Body &inBody1, const Body &inBody2, const ContactManifold &inManifold, const ContactSettings &ioSettings, uint8_t kind)
{
    AbyssSaid said;
    said.kind = kind;
    said.key = SubShapeIDPair(inBody1.GetID(), inManifold.mSubShapeID1, inBody2.GetID(), inManifold.mSubShapeID2);
    AbyssContact &contact = said.contact;
    contact.idA = inBody1.GetID();
    contact.idB = inBody2.GetID();
    contact.bodyA = inBody1.GetUserData();
    contact.bodyB = inBody2.GetUserData();
    const AbyssCollider *a = abyss_collider_of(inBody1, inManifold.mSubShapeID1);
    const AbyssCollider *b = abyss_collider_of(inBody2, inManifold.mSubShapeID2);
    contact.colliderA = a != nullptr ? a->entity : contact.bodyA;
    contact.colliderB = b != nullptr ? b->entity : contact.bodyB;
    contact.sensor = inBody1.IsSensor() ? 1u : inBody2.IsSensor() ? 2u : 0u;

    Vec3 sum = Vec3::sZero();
    uint points = uint(inManifold.mRelativeContactPointsOn1.size());
    for (uint at = 0; at < points; ++at)
    {
        sum += inManifold.mRelativeContactPointsOn1[at] + inManifold.mRelativeContactPointsOn2[at];
    }

    RVec3 point = inManifold.mBaseOffset + (points > 0 ? sum / float(2 * points) : Vec3::sZero());
    contact.point = Vec3(point);
    contact.normal = inManifold.mWorldSpaceNormal;

    // How hard they hit, as they went into the step, before the solver: what the step that began it
    // gave B, estimated as Jolt estimates it.
    if (kind == ABYSS_ADDED && contact.sensor == 0)
    {
        contact.relative = inBody2.GetPointVelocity(point) - inBody1.GetPointVelocity(point);
        CollisionEstimationResult estimate;
        EstimateCollisionResponse(inBody1, inBody2, inManifold, estimate, ioSettings.mCombinedFriction, ioSettings.mCombinedRestitution,
                                  mWorld.system.GetPhysicsSettings().mMinVelocityForRestitution);
        Vec3 impulse = estimate.mTangent1 * estimate.mFrictionImpulse1 + estimate.mTangent2 * estimate.mFrictionImpulse2;
        for (uint at = 0; at < uint(estimate.mContactImpulse.size()); ++at)
        {
            impulse += inManifold.mWorldSpaceNormal * estimate.mContactImpulse[at];
        }

        contact.impulse = impulse;
    }

    std::lock_guard<std::mutex> lock(mWorld.saying);
    said.order = mWorld.order++;
    mWorld.said.push_back(said);
}

void AbyssContacts::OnContactRemoved(const SubShapeIDPair &inSubShapePair)
{
    AbyssSaid said;
    said.kind = ABYSS_REMOVED;
    said.key = inSubShapePair;
    std::lock_guard<std::mutex> lock(mWorld.saying);
    said.order = mWorld.order++;
    mWorld.said.push_back(said);
}

// A contact as it crosses.
static abyss_jolt_touch abyss_touch_of(const AbyssContact &contact, bool whole)
{
    abyss_jolt_touch touch{};
    touch.bodyA = contact.bodyA;
    touch.bodyB = contact.bodyB;
    touch.colliderA = contact.colliderA;
    touch.colliderB = contact.colliderB;
    touch.sensor = contact.sensor;
    if (whole)
    {
        touch.point = {contact.point.GetX(), contact.point.GetY(), contact.point.GetZ()};
        touch.normal = {contact.normal.GetX(), contact.normal.GetY(), contact.normal.GetZ()};
        touch.relative = {contact.relative.GetX(), contact.relative.GetY(), contact.relative.GetZ()};
        touch.impulse = {contact.impulse.GetX(), contact.impulse.GetY(), contact.impulse.GetZ()};
    }

    return touch;
}

// Touches in an order every run gives alike: by their bodies' entities, then their colliders'.
static bool abyss_touch_before(const abyss_jolt_touch &a, const abyss_jolt_touch &b)
{
    return std::tie(a.bodyA, a.bodyB, a.colliderA, a.colliderB, a.sensor) < std::tie(b.bodyA, b.bodyB, b.colliderA, b.colliderB, b.sensor);
}

// Whether a body of a contact is asleep: it moves, and is not awake.
static bool abyss_sleeps(const Body *body)
{
    return body != nullptr && !body->IsStatic() && !body->IsActive();
}

// Whether a body of a contact is awake.
static bool abyss_wakes(const Body *body)
{
    return body != nullptr && body->IsActive();
}

// What Jolt said in a step, made sense of: each pair of sub-shapes begun, gone on or ended, in the
// order said; a pair ended as one of its bodies went to sleep kept, asleep, and ended only once its
// bodies wake and do not find it again within two steps, or one of them is taken away; and what began
// and ended, each pair once, to be read.
static void abyss_settle(AbyssWorld &world)
{
    world.began.clear();
    world.ended.clear();
    for (auto &[key, contact] : world.contacts)
    {
        contact.found = false;
    }

    std::vector<AbyssSaid> said;
    {
        std::lock_guard<std::mutex> lock(world.saying);
        said.swap(world.said);
    }

    // Each pair in the order Jolt said it of that pair, pairs in the order of their sub-shapes.
    std::sort(said.begin(), said.end(), [](const AbyssSaid &a, const AbyssSaid &b) {
        if (a.key == b.key)
        {
            return a.order < b.order;
        }

        return a.key < b.key;
    });

    const BodyLockInterfaceNoLock &locks = world.system.GetBodyLockInterfaceNoLock();
    for (const AbyssSaid &one : said)
    {
        auto known = world.contacts.find(one.key);
        if (one.kind == ABYSS_REMOVED)
        {
            if (known == world.contacts.end())
            {
                continue;
            }

            const Body *a = locks.TryGetBody(known->second.idA);
            const Body *b = locks.TryGetBody(known->second.idB);
            if (a != nullptr && b != nullptr && (abyss_sleeps(a) || abyss_sleeps(b)))
            {
                known->second.asleep = true;
                known->second.missed = 0;
                known->second.found = false;
                continue;
            }

            world.ended.push_back(abyss_touch_of(known->second, false));
            world.contacts.erase(known);
            continue;
        }

        if (known == world.contacts.end())
        {
            AbyssContact &made = world.contacts[one.key];
            made = one.contact;
            made.found = true;
            world.began.push_back(abyss_touch_of(made, true));
            continue;
        }

        // The same sub-shapes may name other colliders once a body is made again: the old pair ends and
        // the new begins, which the package's counting by bodies makes neither.
        AbyssContact &was = known->second;
        if (was.colliderA != one.contact.colliderA || was.colliderB != one.contact.colliderB || was.bodyA != one.contact.bodyA || was.bodyB != one.contact.bodyB)
        {
            world.ended.push_back(abyss_touch_of(was, false));
            was = one.contact;
            world.began.push_back(abyss_touch_of(was, true));
        }
        else
        {
            was.point = one.contact.point;
            was.normal = one.contact.normal;
        }

        was.asleep = false;
        was.missed = 0;
        was.found = true;
    }

    // A pair kept asleep whose bodies woke and did not find it again, or one of whose bodies is gone.
    std::vector<SubShapeIDPair> gone;
    for (auto &[key, contact] : world.contacts)
    {
        if (!contact.asleep || contact.found)
        {
            continue;
        }

        const Body *a = locks.TryGetBody(contact.idA);
        const Body *b = locks.TryGetBody(contact.idB);
        if (a == nullptr || b == nullptr || ((abyss_wakes(a) || abyss_wakes(b)) && ++contact.missed >= 2))
        {
            gone.push_back(key);
        }
    }

    std::sort(gone.begin(), gone.end());
    for (const SubShapeIDPair &key : gone)
    {
        world.ended.push_back(abyss_touch_of(world.contacts[key], false));
        world.contacts.erase(key);
    }

}

static float abyss_combine_friction(const Body &inBody1, const SubShapeID &inSubShape1, const Body &inBody2, const SubShapeID &inSubShape2)
{
    const AbyssCollider *a = abyss_collider_of(inBody1, inSubShape1);
    const AbyssCollider *b = abyss_collider_of(inBody2, inSubShape2);
    float fa = a != nullptr ? a->friction : inBody1.GetFriction();
    float fb = b != nullptr ? b->friction : inBody2.GetFriction();
    return Sqrt(max(fa, 0.0f) * max(fb, 0.0f));
}

static float abyss_combine_restitution(const Body &inBody1, const SubShapeID &inSubShape1, const Body &inBody2, const SubShapeID &inSubShape2)
{
    const AbyssCollider *a = abyss_collider_of(inBody1, inSubShape1);
    const AbyssCollider *b = abyss_collider_of(inBody2, inSubShape2);
    float ra = a != nullptr ? a->restitution : inBody1.GetRestitution();
    float rb = b != nullptr ? b->restitution : inBody2.GetRestitution();
    return max(max(ra, rb), 0.0f);
}

// ---- Shapes -----------------------------------------------------------------------------------------

// How thin a box is made at the thinnest: a box with no depth, round a plane, is half a centimeter
// either side of it, which Jolt finds depths in reliably.
static constexpr float ABYSS_THINNEST = 0.005f;

static Vec3 abyss_vec3(const abyss_jolt_vec3 &v) { return Vec3(v.x, v.y, v.z); }

// A turn as given, made a unit long; none for one that is not a turn at all.
static Quat abyss_quat(const abyss_jolt_quat &q)
{
    Quat turn(q.x, q.y, q.z, q.w);
    float length = turn.Length();
    return length > 1.0e-6f && std::isfinite(length) ? turn / length : Quat::sIdentity();
}

// How flat a mesh is scaled at the flattest: a ten-thousandth along an axis scaled to nothing, as Jolt
// makes no shape scaled by nothing, so a floor flattened still holds.
static constexpr float ABYSS_FLATTEST = 1.0e-4f;

// A mesh's scale as a part says it, an axis scaled to nothing made the flattest; false for one that is
// not a number.
static bool abyss_mesh_scale(const abyss_jolt_part &part, Vec3 &scale)
{
    float axes[3] = {part.x, part.y, part.z};
    for (float &axis : axes)
    {
        if (!std::isfinite(axis))
        {
            return false;
        }

        if (std::abs(axis) < ABYSS_FLATTEST)
        {
            axis = axis < 0.0f ? -ABYSS_FLATTEST : ABYSS_FLATTEST;
        }
    }

    scale = Vec3(axes[0], axes[1], axes[2]);
    return true;
}

// A mesh's triangles as one shape, made the first time a collider asks; none where they make none.
static const Shape *abyss_triangles_of(AbyssMesh &mesh)
{
    if (!mesh.shapeTried)
    {
        mesh.shapeTried = true;
        MeshShapeSettings settings(mesh.positions, mesh.triangles);
        ShapeSettings::ShapeResult result = settings.Create();
        if (result.HasError())
        {
            abyss_trace("a mesh's triangles could not be made a collider: %s", result.GetError().c_str());
        }
        else
        {
            mesh.shape = result.Get();
        }
    }

    return mesh.shape;
}

// A mesh's hull, as it is, worked out the first time a collider asks: no more than Jolt's 256 corners,
// a mesh of more held by those furthest out; none where its corners are all on a line.
static const ConvexHullShape *abyss_hull_of(AbyssMesh &mesh)
{
    if (!mesh.hullTried)
    {
        mesh.hullTried = true;
        Array<Vec3> points;
        points.reserve(mesh.positions.size());
        for (const Float3 &position : mesh.positions)
        {
            points.push_back(Vec3(position));
        }

        ConvexHullShapeSettings settings(points);
        ShapeSettings::ShapeResult result = settings.Create();
        if (result.HasError())
        {
            abyss_trace("a mesh's hull could not be worked out: %s", result.GetError().c_str());
        }
        else
        {
            mesh.hull = static_cast<ConvexHullShape *>(result.Get().GetPtr());
        }
    }

    return mesh.hull;
}

// One part's shape, its collider kept as its user data; null for one with no size, and for a mesh
// that makes none.
static Ref<Shape> abyss_part_shape(const abyss_jolt_part &part, AbyssBody &record)
{
    Ref<Shape> shape;
    switch (part.kind)
    {
    case ABYSS_JOLT_BOX:
    {
        Vec3 half(max(part.x, ABYSS_THINNEST), max(part.y, ABYSS_THINNEST), max(part.z, ABYSS_THINNEST));
        if (!half.IsNaN() && part.x >= 0.0f && part.y >= 0.0f && part.z >= 0.0f && (part.x > 0.0f || part.y > 0.0f || part.z > 0.0f))
        {
            shape = new BoxShape(half);
        }

        break;
    }
    case ABYSS_JOLT_SPHERE:
        if (part.x > 0.0f && std::isfinite(part.x))
        {
            shape = new SphereShape(part.x);
        }

        break;
    case ABYSS_JOLT_CAPSULE:
        if (part.x > 0.0f && std::isfinite(part.x) && std::isfinite(part.y))
        {
            if (part.y > 1.0e-4f)
            {
                shape = new CapsuleShape(part.y, part.x);
            }
            else
            {
                shape = new SphereShape(part.x);
            }
        }

        break;
    case ABYSS_JOLT_CYLINDER:
        // One of no height is a disc as thin as the thinnest box. Jolt rounds its edges by its default
        // convex radius, less on a smaller cylinder (CylinderShape.cpp:121), within its size.
        if (part.x > 0.0f && part.y >= 0.0f && std::isfinite(part.x) && std::isfinite(part.y))
        {
            shape = new CylinderShape(max(part.y, ABYSS_THINNEST), part.x);
        }

        break;
    case ABYSS_JOLT_MESH:
    case ABYSS_JOLT_HEIGHTS:
    {
        // The mesh's triangles, or a terrain's height field, shared, scaled by a shape of the collider's
        // own, which says whose it is.
        Vec3 scale;
        const Shape *triangles = part.mesh != nullptr && abyss_mesh_scale(part, scale) ? abyss_triangles_of(*part.mesh) : nullptr;
        if (triangles != nullptr)
        {
            shape = new ScaledShape(triangles, scale);
        }

        break;
    }
    case ABYSS_JOLT_HULL:
    {
        // A hull of the collider's own, of the mesh's hull's corners scaled: its density and its user
        // data its own, and its edges as round whatever the scale.
        Vec3 scale;
        const ConvexHullShape *hull = part.mesh != nullptr && abyss_mesh_scale(part, scale) ? abyss_hull_of(*part.mesh) : nullptr;
        if (hull == nullptr)
        {
            break;
        }

        Array<Vec3> points;
        points.reserve(hull->GetNumPoints());
        Vec3 middle = hull->GetCenterOfMass();
        for (uint at = 0; at < hull->GetNumPoints(); ++at)
        {
            points.push_back((hull->GetPoint(at) + middle) * scale);
        }

        ConvexHullShapeSettings settings(points);
        ShapeSettings::ShapeResult result = settings.Create();
        if (result.HasError())
        {
            abyss_trace("a mesh's hull could not be scaled: %s", result.GetError().c_str());
        }
        else
        {
            shape = result.Get();
        }

        break;
    }
    default:
        break;
    }

    if (shape == nullptr)
    {
        return nullptr;
    }

    // A mesh's triangles weigh nothing: what moves is made of their hull.
    if (shape->GetType() == EShapeType::Convex)
    {
        static_cast<ConvexShape *>(shape.GetPtr())->SetDensity(max(part.density, 1.0e-6f));
    }

    record.colliders.push_back(std::make_unique<AbyssCollider>(AbyssCollider{part.collider, part.friction, part.restitution, part.layer & 31u}));
    shape->SetUserData(reinterpret_cast<uint64>(record.colliders.back().get()));
    return shape;
}

// A body's shape of its parts, each where it is on the body: none at all, one, one moved or turned,
// or a compound of them; the layers they are on kept.
static RefConst<Shape> abyss_body_shape(const abyss_jolt_part *parts, int32_t count, AbyssBody &record)
{
    record.colliders.clear();
    record.layers = 0;

    StaticCompoundShapeSettings compound;
    Ref<Shape> only;
    Vec3 onlyAt = Vec3::sZero();
    Quat onlyTurn = Quat::sIdentity();
    int made = 0;
    for (int32_t at = 0; at < count; ++at)
    {
        const abyss_jolt_part &part = parts[at];
        Ref<Shape> shape = abyss_part_shape(part, record);
        if (shape == nullptr)
        {
            continue;
        }

        record.layers |= 1u << (part.layer & 31u);
        Vec3 position = abyss_vec3(part.position);
        Quat rotation = abyss_quat(part.rotation);
        compound.AddShape(position, rotation, shape);
        only = shape;
        onlyAt = position;
        onlyTurn = rotation;
        ++made;
    }

    // A body of no parts meets nothing; it is on Default, which says nothing.
    if (made == 0)
    {
        record.layers = 1u;
        return new EmptyShape();
    }

    if (made == 1)
    {
        if (onlyAt.IsNearZero(0.0f) && onlyTurn.IsClose(Quat::sIdentity(), 0.0f))
        {
            return only;
        }

        return new RotatedTranslatedShape(onlyAt, onlyTurn, only);
    }

    ShapeSettings::ShapeResult result = compound.Create();
    if (result.HasError())
    {
        abyss_trace("a body's colliders could not be made one: %s", result.GetError().c_str());
        return new EmptyShape();
    }

    return result.Get();
}

// The mass a body is to have: its parts' as their volumes and densities make it, where it says so, or
// what it says, its parts' center and the way their mass lies scaled to it; and for a body of no
// parts, which Jolt's empty shape weighs as a kilogram, what it says, turned as a ball of it a meter
// across.
static MassProperties abyss_mass_of(const Shape *shape, const abyss_jolt_body_def &def)
{
    float wanted = def.mass > 1.0e-4f && std::isfinite(def.mass) ? def.mass : 1.0e-4f;
    MassProperties mass = shape->GetMassProperties();
    if (shape->GetSubType() == EShapeSubType::Empty || !(mass.mMass > 0.0f))
    {
        mass.mMass = wanted;
        mass.mInertia = Mat44::sScale(0.4f * wanted * 0.25f);
        return mass;
    }

    if (def.auto_mass == 0)
    {
        mass.ScaleToMass(wanted);
    }

    return mass;
}

static EMotionType abyss_motion(int32_t motion)
{
    switch (motion)
    {
    case 1:
        return EMotionType::Kinematic;
    case 2:
        return EMotionType::Dynamic;
    default:
        return EMotionType::Static;
    }
}

static EAllowedDOFs abyss_allowed(uint32_t allowed)
{
    EAllowedDOFs dofs = EAllowedDOFs(uint8(allowed & 0x3Fu));
    return dofs == EAllowedDOFs::None ? EAllowedDOFs::All : dofs;
}

// What a body's definition says of it, set: its layers, how it moves, its gravity, damping and mass.
static void abyss_apply(AbyssWorld &world, BodyID id, const AbyssBody &record, const abyss_jolt_body_def &def)
{
    if (def.sensor == 2)
    {
        world.groundSensors.insert(id.GetIndexAndSequenceNumber());
    }
    else
    {
        world.groundSensors.erase(id.GetIndexAndSequenceNumber());
    }

    BodyInterface &bodies = world.system.GetBodyInterfaceNoLock();
    EMotionType motion = abyss_motion(def.motion);
    bool moving = motion != EMotionType::Static;
    bodies.SetObjectLayer(id, world.LayerOf(record.layers, moving));

    // What it met last step is asked again: its layers, how it moves, a trigger's kind, may say otherwise
    // now, where Jolt would keep the pairs of what has not moved as they were.
    bodies.InvalidateContactCache(id);
    if (bodies.GetMotionType(id) != motion)
    {
        bodies.SetMotionType(id, motion, moving ? EActivation::Activate : EActivation::DontActivate);
    }

    bodies.SetMotionQuality(id, def.continuous != 0 ? EMotionQuality::LinearCast : EMotionQuality::Discrete);

    BodyLockWrite lock(world.system.GetBodyLockInterfaceNoLock(), id);
    if (!lock.Succeeded())
    {
        return;
    }

    Body &body = lock.GetBody();
    MotionProperties *properties = body.GetMotionPropertiesUnchecked();
    if (properties == nullptr)
    {
        return;
    }

    properties->SetGravityFactor(std::isfinite(def.gravity_factor) ? def.gravity_factor : 1.0f);
    properties->SetLinearDamping(max(def.linear_damping, 0.0f));
    properties->SetAngularDamping(max(def.angular_damping, 0.0f));
    properties->SetMassProperties(abyss_allowed(def.allowed), abyss_mass_of(body.GetShape(), def));
}

// ---- Entry points -----------------------------------------------------------------------------------

ABYSS_JOLT_API void abyss_jolt_destroy_character(AbyssWorld *world, AbyssCharacter *character);
static void abyss_unjoin_all(AbyssWorld &world);
static void abyss_unjoin_body(AbyssWorld &world, const BodyID &id);
static void abyss_reshaped(AbyssWorld &world, const BodyID &id, Vec3Arg delta);

// Jolt's version: 5.6.0 for the one built in.
ABYSS_JOLT_API void abyss_jolt_version(int32_t *major, int32_t *minor, int32_t *patch)
{
    *major = JPH_VERSION_MAJOR;
    *minor = JPH_VERSION_MINOR;
    *patch = JPH_VERSION_PATCH;
}

// A world pulled by this gravity, every layer meeting every layer, its steps worked out on every core
// but one as well as the caller's.
ABYSS_JOLT_API AbyssWorld *abyss_jolt_create_world(float gx, float gy, float gz)
{
    abyss_start();
    AbyssWorld *world = new AbyssWorld();
    for (uint32_t &row : world->matrix)
    {
        row = 0xFFFFFFFFu;
    }

    // As many bodies as a large level has, and the pairs and contacts of a busy one; Jolt keeps room
    // for them as it starts.
    world->system.Init(65536, 0, 65536, 20480, world->layers, world->objectVsBroadPhase, world->pairs);
    world->system.SetGravity(Vec3(gx, gy, gz));
    world->system.SetCombineFriction(abyss_combine_friction);
    world->system.SetCombineRestitution(abyss_combine_restitution);
    world->system.SetContactListener(&world->listener);
    return world;
}

// Lets go of a world and every body in it.
ABYSS_JOLT_API void abyss_jolt_destroy_world(AbyssWorld *world)
{
    if (world == nullptr)
    {
        return;
    }

    // Each character's inner body is taken away as the character is let go of, and each joint before
    // the bodies it holds.
    for (AbyssCharacter *character : std::vector<AbyssCharacter *>(world->characters.begin(), world->characters.end()))
    {
        abyss_jolt_destroy_character(world, character);
    }

    abyss_unjoin_all(*world);

    BodyInterface &bodies = world->system.GetBodyInterfaceNoLock();
    for (const auto &[index, record] : world->bodies)
    {
        BodyID id(index);
        bodies.RemoveBody(id);
        bodies.DestroyBody(id);
    }

    world->bodies.clear();
    delete world;
}

ABYSS_JOLT_API void abyss_jolt_set_gravity(AbyssWorld *world, float gx, float gy, float gz)
{
    world->system.SetGravity(Vec3(gx, gy, gz));
}

// How many times each step's velocities and places are worked out — more is steadier, and slower — and
// how far bodies may sink into each other before they are pushed apart, in meters.
ABYSS_JOLT_API void abyss_jolt_set_solver(AbyssWorld *world, int32_t velocitySteps, int32_t positionSteps, float penetration)
{
    PhysicsSettings settings = world->system.GetPhysicsSettings();
    settings.mNumVelocitySteps = uint(max(velocitySteps, 2));
    settings.mNumPositionSteps = uint(max(positionSteps, 1));
    settings.mPenetrationSlop = std::isfinite(penetration) ? max(penetration, 0.0f) : settings.mPenetrationSlop;
    world->system.SetPhysicsSettings(settings);
}

// Which layers meet which: 32 rows, a bit a layer.
ABYSS_JOLT_API void abyss_jolt_set_matrix(AbyssWorld *world, const uint32_t *rows)
{
    for (uint32_t layer = 0; layer < 32; ++layer)
    {
        world->matrix[layer] = rows[layer];
    }

    for (size_t set = 0; set < world->sets.size(); ++set)
    {
        world->met[set] = world->MetBy(world->sets[set]);
    }
}

// Wakes every body that moves, and has what each met asked again: what rests sleeps, and Jolt wakes
// nothing for gravity or which layers meet changing, and keeps the pairs of what has not moved.
ABYSS_JOLT_API void abyss_jolt_wake_all(AbyssWorld *world)
{
    BodyInterface &bodies = world->system.GetBodyInterfaceNoLock();
    for (const auto &[index, record] : world->bodies)
    {
        BodyID id(index);
        bodies.InvalidateContactCache(id);
        if (bodies.GetMotionType(id) != EMotionType::Static)
        {
            bodies.ActivateBody(id);
        }
    }
}

// A body of these parts where it is, carrying its entity; Jolt's body id, or 0xFFFFFFFF where there is
// no room for one more.
ABYSS_JOLT_API uint32_t abyss_jolt_create_body(AbyssWorld *world, const abyss_jolt_part *parts, int32_t count, const abyss_jolt_body_def *def,
                                              const abyss_jolt_vec3 *position, const abyss_jolt_quat *rotation, uint64_t entity)
{
    AbyssBody record;
    RefConst<Shape> shape = abyss_body_shape(parts, count, record);
    EMotionType motion = abyss_motion(def->motion);
    BodyCreationSettings settings(shape, RVec3(abyss_vec3(*position)), abyss_quat(*rotation), motion, world->LayerOf(record.layers, motion != EMotionType::Static));
    settings.mUserData = entity;
    settings.mAllowDynamicOrKinematic = true;
    settings.mAllowedDOFs = abyss_allowed(def->allowed);
    settings.mOverrideMassProperties = EOverrideMassProperties::MassAndInertiaProvided;
    settings.mMassPropertiesOverride = abyss_mass_of(shape, *def);
    settings.mGravityFactor = std::isfinite(def->gravity_factor) ? def->gravity_factor : 1.0f;
    settings.mLinearDamping = max(def->linear_damping, 0.0f);
    settings.mAngularDamping = max(def->angular_damping, 0.0f);
    settings.mMotionQuality = def->continuous != 0 ? EMotionQuality::LinearCast : EMotionQuality::Discrete;

    // A body's triggers: a kinematic sensor, which finds what sleeps and what does not move.
    if (def->sensor != 0)
    {
        settings.mIsSensor = true;
        settings.mCollideKinematicVsNonDynamic = true;
        settings.mMotionQuality = EMotionQuality::Discrete;
    }

    BodyInterface &bodies = world->system.GetBodyInterfaceNoLock();
    Body *body = bodies.CreateBody(settings);
    if (body == nullptr)
    {
        abyss_trace("no room for another body: %d is as many as a world has", 65536);
        return 0xFFFFFFFFu;
    }

    BodyID id = body->GetID();
    bodies.AddBody(id, motion == EMotionType::Static ? EActivation::DontActivate : EActivation::Activate);
    if (def->sensor == 2)
    {
        world->groundSensors.insert(id.GetIndexAndSequenceNumber());
    }

    world->mixed += (record.layers & (record.layers - 1)) != 0 ? 1 : 0;
    world->bodies.emplace(id.GetIndexAndSequenceNumber(), std::move(record));
    ++world->added;
    return id.GetIndexAndSequenceNumber();
}

// Takes a body away, and lets go of it.
ABYSS_JOLT_API void abyss_jolt_destroy_body(AbyssWorld *world, uint32_t body)
{
    auto found = world->bodies.find(body);
    if (found == world->bodies.end())
    {
        return;
    }

    world->mixed -= (found->second.layers & (found->second.layers - 1)) != 0 ? 1 : 0;
    world->groundSensors.erase(body);
    BodyInterface &bodies = world->system.GetBodyInterfaceNoLock();
    BodyID id(body);

    // Its joints go with it, what they held woken.
    abyss_unjoin_body(*world, id);
    bodies.RemoveBody(id);
    bodies.DestroyBody(id);
    world->bodies.erase(found);
}

// A body made of other parts, and what its definition says set again, its mass among it.
ABYSS_JOLT_API void abyss_jolt_set_parts(AbyssWorld *world, uint32_t body, const abyss_jolt_part *parts, int32_t count, const abyss_jolt_body_def *def)
{
    auto found = world->bodies.find(body);
    if (found == world->bodies.end())
    {
        return;
    }

    // The colliders the old shape points at are let go of once it is.
    AbyssBody record;
    RefConst<Shape> shape = abyss_body_shape(parts, count, record);
    BodyID id(body);
    BodyInterface &bodies = world->system.GetBodyInterfaceNoLock();
    bool moving = abyss_motion(def->motion) != EMotionType::Static;
    Vec3 middle = bodies.GetShape(id)->GetCenterOfMass();
    bodies.SetShape(id, shape, false, moving ? EActivation::Activate : EActivation::DontActivate);

    // Its joints hold it where they did: they keep their points from its middle, which moved.
    abyss_reshaped(*world, id, shape->GetCenterOfMass() - middle);
    world->mixed -= (found->second.layers & (found->second.layers - 1)) != 0 ? 1 : 0;
    world->mixed += (record.layers & (record.layers - 1)) != 0 ? 1 : 0;
    found->second = std::move(record);
    abyss_apply(*world, id, found->second, *def);
}

// What a body's definition says, set again: how it moves, its gravity, damping and mass.
ABYSS_JOLT_API void abyss_jolt_set_body(AbyssWorld *world, uint32_t body, const abyss_jolt_body_def *def)
{
    auto found = world->bodies.find(body);
    if (found != world->bodies.end())
    {
        abyss_apply(*world, BodyID(body), found->second, *def);
    }
}

// Puts a body somewhere at once, awake where it moves.
ABYSS_JOLT_API void abyss_jolt_set_pose(AbyssWorld *world, uint32_t body, const abyss_jolt_vec3 *position, const abyss_jolt_quat *rotation)
{
    BodyInterface &bodies = world->system.GetBodyInterfaceNoLock();
    BodyID id(body);
    bool moving = bodies.GetMotionType(id) != EMotionType::Static;
    bodies.SetPositionAndRotation(id, RVec3(abyss_vec3(*position)), abyss_quat(*rotation), moving ? EActivation::Activate : EActivation::DontActivate);
}

// Wakes what is in or touches a body's bounds — what rests on it is a little into it — such as what
// rests on ground that moved, or is where ground now is, which Jolt does not wake, ground being in no
// island.
ABYSS_JOLT_API void abyss_jolt_wake_around(AbyssWorld *world, uint32_t body)
{
    BodyLockRead lock(world->system.GetBodyLockInterfaceNoLock(), BodyID(body));
    if (!lock.Succeeded())
    {
        return;
    }

    world->system.GetBodyInterfaceNoLock().ActivateBodiesInAABox(lock.GetBody().GetWorldSpaceBounds(), BroadPhaseLayerFilter(), ObjectLayerFilter());
}

// Sets how fast a body moves, in meters a second, and turns, in radians a second about each axis.
ABYSS_JOLT_API void abyss_jolt_set_velocity(AbyssWorld *world, uint32_t body, const abyss_jolt_vec3 *linear, const abyss_jolt_vec3 *angular)
{
    world->system.GetBodyInterfaceNoLock().SetLinearAndAngularVelocity(BodyID(body), abyss_vec3(*linear), abyss_vec3(*angular));
}

// Has a body moved by a step to where it is told, and turned as it is told, by the velocities that
// take it there.
ABYSS_JOLT_API void abyss_jolt_move_to(AbyssWorld *world, uint32_t body, const abyss_jolt_vec3 *position, const abyss_jolt_quat *rotation, float step)
{
    world->system.GetBodyInterfaceNoLock().MoveKinematic(BodyID(body), RVec3(abyss_vec3(*position)), abyss_quat(*rotation), step);
}

// What code asked of a body, for the next step: kind 0 a force, 1 a force at a point, 2 a torque,
// 3 an impulse, 4 an impulse at a point, 5 an angular impulse.
ABYSS_JOLT_API void abyss_jolt_push(AbyssWorld *world, uint32_t body, int32_t kind, const abyss_jolt_vec3 *vector, const abyss_jolt_vec3 *point)
{
    BodyInterface &bodies = world->system.GetBodyInterfaceNoLock();
    BodyID id(body);
    Vec3 v = abyss_vec3(*vector);
    switch (kind)
    {
    case 0:
        bodies.AddForce(id, v);
        break;
    case 1:
        bodies.AddForce(id, v, RVec3(abyss_vec3(*point)));
        break;
    case 2:
        bodies.AddTorque(id, v);
        break;
    case 3:
        bodies.AddImpulse(id, v);
        bodies.ActivateBody(id);
        break;
    case 4:
        bodies.AddImpulse(id, v, RVec3(abyss_vec3(*point)));
        bodies.ActivateBody(id);
        break;
    case 5:
        bodies.AddAngularImpulse(id, v);
        bodies.ActivateBody(id);
        break;
    default:
        break;
    }
}

// What the last step left of each of these bodies, into states as many.
ABYSS_JOLT_API void abyss_jolt_read(AbyssWorld *world, const uint32_t *ids, int32_t count, abyss_jolt_state *states)
{
    const BodyLockInterfaceNoLock &locks = world->system.GetBodyLockInterfaceNoLock();
    for (int32_t at = 0; at < count; ++at)
    {
        abyss_jolt_state &state = states[at];
        const Body *body = locks.TryGetBody(BodyID(ids[at]));
        if (body == nullptr)
        {
            state = abyss_jolt_state{};
            state.rotation.w = 1.0f;
            continue;
        }

        RVec3 position = body->GetPosition();
        Quat rotation = body->GetRotation();
        Vec3 linear = body->GetLinearVelocity();
        Vec3 angular = body->GetAngularVelocity();
        state.position = {float(position.GetX()), float(position.GetY()), float(position.GetZ())};
        state.rotation = {rotation.GetX(), rotation.GetY(), rotation.GetZ(), rotation.GetW()};
        state.linear = {linear.GetX(), linear.GetY(), linear.GetZ()};
        state.angular = {angular.GetX(), angular.GetY(), angular.GetZ()};
        const MotionProperties *properties = body->GetMotionPropertiesUnchecked();
        float inverse = body->IsDynamic() && properties != nullptr ? properties->GetInverseMassUnchecked() : 0.0f;
        state.mass = inverse > 0.0f ? 1.0f / inverse : 0.0f;
        state.active = body->IsActive() ? 1u : 0u;
    }
}

// One step of this many seconds, in as many collision steps; what went wrong, as Jolt's
// EPhysicsUpdateError bits, or 0.
ABYSS_JOLT_API int32_t abyss_jolt_step(AbyssWorld *world, float step, int32_t collisionSteps)
{
    // After many bodies were added, the broad phase made over at once, rather than slowly as it goes.
    if (world->added > 256)
    {
        world->system.OptimizeBroadPhase();
    }

    world->added = 0;
    world->system.SetSimShapeFilter(world->mixed > 0 || !world->ignored.empty() ? &world->filter : nullptr);
    EPhysicsUpdateError errors = world->system.Update(step, max(collisionSteps, 1), &world->temp, &world->jobs);
    abyss_settle(*world);
    return int32_t(errors);
}

// Wakes a body that moves, and has what it met asked again: what a pair asked not to meet changes,
// which Jolt would not ask again of what has not moved.
ABYSS_JOLT_API void abyss_jolt_wake(AbyssWorld *world, uint32_t body)
{
    BodyInterface &bodies = world->system.GetBodyInterfaceNoLock();
    BodyID id(body);
    if (!bodies.IsAdded(id))
    {
        return;
    }

    bodies.InvalidateContactCache(id);
    if (bodies.GetMotionType(id) != EMotionType::Static)
    {
        bodies.ActivateBody(id);
    }
}

// Has two entities — bodies or colliders — not meet from the next step, or meet again.
ABYSS_JOLT_API void abyss_jolt_ignore(AbyssWorld *world, uint64_t a, uint64_t b, int32_t ignore)
{
    std::pair<uint64_t, uint64_t> pair = a < b ? std::make_pair(a, b) : std::make_pair(b, a);
    auto at = std::lower_bound(world->ignored.begin(), world->ignored.end(), pair);
    bool there = at != world->ignored.end() && *at == pair;
    if (ignore != 0 && !there)
    {
        world->ignored.insert(at, pair);
    }
    else if (ignore == 0 && there)
    {
        world->ignored.erase(at);
    }
}

// What the last step began (kind 0) or ended (kind 1), into touches as many as there is room for: how
// many there are.
ABYSS_JOLT_API int32_t abyss_jolt_touches(AbyssWorld *world, int32_t kind, abyss_jolt_touch *touches, int32_t capacity)
{
    const std::vector<abyss_jolt_touch> &list = kind == 0 ? world->began : world->ended;
    int32_t count = int32_t(list.size());
    for (int32_t at = 0; at < count && at < capacity; ++at)
    {
        touches[at] = list[at];
    }

    return count;
}

// Every pair of sub-shapes touching as the last step left them, asleep or not, each with how fast B
// goes against A at its point now, into touches as many as there is room for: how many there are.
ABYSS_JOLT_API int32_t abyss_jolt_contacts(AbyssWorld *world, abyss_jolt_touch *touches, int32_t capacity)
{
    std::vector<abyss_jolt_touch> list;
    list.reserve(world->contacts.size());
    const BodyLockInterfaceNoLock &locks = world->system.GetBodyLockInterfaceNoLock();
    for (const auto &[key, contact] : world->contacts)
    {
        abyss_jolt_touch touch = abyss_touch_of(contact, true);
        const Body *a = locks.TryGetBody(contact.idA);
        const Body *b = locks.TryGetBody(contact.idB);
        RVec3 point(contact.point);
        Vec3 relative = (b != nullptr ? b->GetPointVelocity(point) : Vec3::sZero()) - (a != nullptr ? a->GetPointVelocity(point) : Vec3::sZero());
        touch.relative = {relative.GetX(), relative.GetY(), relative.GetZ()};
        touch.impulse = {};
        list.push_back(touch);
    }

    std::sort(list.begin(), list.end(), abyss_touch_before);
    int32_t count = int32_t(list.size());
    for (int32_t at = 0; at < count && at < capacity; ++at)
    {
        touches[at] = list[at];
    }

    return count;
}

// ---- Queries ----------------------------------------------------------------------------------------

// The bodies a query asks of: those on a layer of the mask.
class AbyssQueryLayers final : public ObjectLayerFilter
{
public:
    AbyssQueryLayers(const AbyssWorld &world, uint32_t mask) : mWorld(world), mMask(mask) { }

    bool ShouldCollide(ObjectLayer inLayer) const override { return (mWorld.sets[inLayer >> 1] & mMask) != 0; }

private:
    const AbyssWorld &mWorld;
    uint32_t mMask;
};

// The bodies a player saw elsewhere than they are, in the order of their ids: a query asks of each where
// the player saw it, and not where it is.
class AbyssSeenBodies
{
public:
    AbyssSeenBodies(const abyss_jolt_seen *seen, int32_t count)
    {
        if (seen != nullptr && count > 0)
        {
            mSeen.assign(seen, seen + count);
            std::sort(mSeen.begin(), mSeen.end(), [](const abyss_jolt_seen &a, const abyss_jolt_seen &b) { return a.body < b.body; });
        }
    }

    bool Has(const BodyID &id) const
    {
        uint32_t wanted = id.GetIndexAndSequenceNumber();
        return std::binary_search(mSeen.begin(), mSeen.end(), abyss_jolt_seen{wanted, {}, {}},
                                  [](const abyss_jolt_seen &a, const abyss_jolt_seen &b) { return a.body < b.body; });
    }

    // Where the player saw a body: its pose now, turned and moved as it says. A body moves whole, every
    // collider of it with it; a character's inner body, which Jolt keeps upright, turned only as far as
    // its entity turned since.
    TransformedShape ShapeOf(const Body &body, const abyss_jolt_seen &seen) const
    {
        Quat turn = abyss_quat(seen.turn);
        RVec3 center = RVec3(turn * Vec3(body.GetCenterOfMassPosition())) + RVec3(abyss_vec3(seen.shift));
        return TransformedShape(center, (turn * body.GetRotation()).Normalized(), body.GetShape(), body.GetID());
    }

    // The shape of a body where the player saw it, where the player saw it: false where it is not seen.
    bool Find(const BodyLockInterfaceNoLock &locks, const BodyID &id, TransformedShape &shape) const
    {
        for (const abyss_jolt_seen &seen : mSeen)
        {
            if (seen.body == id.GetIndexAndSequenceNumber())
            {
                const Body *body = locks.TryGetBody(id);
                if (body == nullptr)
                {
                    return false;
                }

                shape = ShapeOf(*body, seen);
                return true;
            }
        }

        return false;
    }

    std::vector<abyss_jolt_seen> mSeen;
};

// Triggers, where a query finds them; a body a player saw elsewhere is asked of where it saw it, alone.
class AbyssQueryBodies final : public BodyFilter
{
public:
    explicit AbyssQueryBodies(bool triggers, const AbyssSeenBodies *seen = nullptr) : mTriggers(triggers), mSeen(seen) { }

    bool ShouldCollideLocked(const Body &inBody) const override { return Finds(inBody) && (mSeen == nullptr || !mSeen->Has(inBody.GetID())); }

    // Whether a query finds the body wherever it is.
    bool Finds(const Body &inBody) const { return mTriggers || !inBody.IsSensor(); }

private:
    bool mTriggers;
    const AbyssSeenBodies *mSeen;
};

// Asks ask of each body a player saw elsewhere that the query finds, its shape where the player saw it.
template <class Ask>
static void abyss_ask_seen(AbyssWorld &world, const AbyssSeenBodies &seen, const AbyssQueryLayers &layers, const AbyssQueryBodies &bodies, Ask ask)
{
    const BodyLockInterfaceNoLock &locks = world.system.GetBodyLockInterfaceNoLock();
    for (const abyss_jolt_seen &entry : seen.mSeen)
    {
        const Body *body = locks.TryGetBody(BodyID(entry.body));
        if (body == nullptr || !body->IsInBroadPhase() || !layers.ShouldCollide(body->GetObjectLayer()) || !bodies.Finds(*body))
        {
            continue;
        }

        const TransformedShape shape = seen.ShapeOf(*body, entry);
        ask(shape);
    }
}

// Each collider on a layer of the mask: what a body on several layers is asked of part by part. A
// mesh's triangles, shared, say no collider, but a query is asked of the scaled shape above them first.
class AbyssQueryShapes final : public ShapeFilter
{
public:
    explicit AbyssQueryShapes(uint32_t mask) : mMask(mask) { }

    bool ShouldCollide(const Shape *inShape2, const SubShapeID &) const override { return Meets(inShape2); }

    bool ShouldCollide(const Shape *, const SubShapeID &, const Shape *inShape2, const SubShapeID &) const override { return Meets(inShape2); }

private:
    bool Meets(const Shape *shape) const
    {
        const AbyssCollider *collider = reinterpret_cast<const AbyssCollider *>(shape->GetUserData());
        return collider == nullptr || ((mMask >> collider->layer) & 1u) != 0;
    }

    uint32_t mMask;
};

// A hit: its body's entity and its collider's, where, the surface's normal and how far along.
static void abyss_hit_of(AbyssWorld &world, const BodyID &id, const SubShapeID &sub, RVec3Arg point, Vec3Arg normal, float fraction, abyss_jolt_hit &hit)
{
    hit = abyss_jolt_hit{};
    BodyLockRead lock(world.system.GetBodyLockInterfaceNoLock(), id);
    if (!lock.Succeeded())
    {
        return;
    }

    const Body &body = lock.GetBody();
    hit.entity = body.GetUserData();
    const AbyssCollider *collider = abyss_collider_of(body, sub);
    hit.collider = collider != nullptr ? collider->entity : hit.entity;
    hit.point = {float(point.GetX()), float(point.GetY()), float(point.GetZ())};
    hit.normal = {normal.GetX(), normal.GetY(), normal.GetZ()};
    hit.fraction = fraction;
}

// A ray from an origin along a translation: the nearest hit (all 0), or every hit, nearest first (all
// 1), into hits as many as there is room for: how many there are. A ray that starts inside a collider
// hits it there, at no distance, or passes over it to what is beyond.
// Bodies in seen are hit where a player saw them, not where they are.
ABYSS_JOLT_API int32_t abyss_jolt_cast_ray(AbyssWorld *world, const abyss_jolt_vec3 *origin, const abyss_jolt_vec3 *translation, uint32_t mask, uint32_t flags,
                                          const abyss_jolt_seen *seen, int32_t seen_count, abyss_jolt_hit *hits, int32_t capacity, int32_t all)
{
    RRayCast ray(RVec3(abyss_vec3(*origin)), abyss_vec3(*translation));
    RayCastSettings settings;
    settings.SetBackFaceMode(EBackFaceMode::IgnoreBackFaces);
    settings.mTreatConvexAsSolid = (flags & ABYSS_JOLT_START_INSIDE) != 0;
    AbyssSeenBodies elsewhere(seen, seen_count);
    AbyssQueryLayers layers(*world, mask);
    AbyssQueryBodies bodies((flags & ABYSS_JOLT_HIT_TRIGGERS) != 0, &elsewhere);
    AbyssQueryShapes shapes(mask);
    const NarrowPhaseQuery &query = world->system.GetNarrowPhaseQueryNoLock();

    auto fill = [&](const RayCastResult &result, abyss_jolt_hit &hit) {
        RVec3 point = ray.GetPointOnRay(result.mFraction);
        Vec3 normal = Vec3::sZero();
        TransformedShape there;
        if (result.mFraction > 0.0f && elsewhere.Find(world->system.GetBodyLockInterfaceNoLock(), result.mBodyID, there))
        {
            normal = there.GetWorldSpaceSurfaceNormal(result.mSubShapeID2, point);
        }
        else
        {
            BodyLockRead lock(world->system.GetBodyLockInterfaceNoLock(), result.mBodyID);
            if (lock.Succeeded() && result.mFraction > 0.0f)
            {
                normal = lock.GetBody().GetWorldSpaceSurfaceNormal(result.mSubShapeID2, point);
            }
        }

        abyss_hit_of(*world, result.mBodyID, result.mSubShapeID2, point, normal, result.mFraction, hit);
    };

    if (all == 0)
    {
        ClosestHitCollisionCollector<CastRayCollector> collector;
        query.CastRay(ray, settings, collector, BroadPhaseLayerFilter(), layers, bodies, shapes);
        abyss_ask_seen(*world, elsewhere, layers, bodies, [&](const TransformedShape &shape) { shape.CastRay(ray, settings, collector, shapes); });
        if (!collector.HadHit() || capacity < 1)
        {
            return collector.HadHit() ? 1 : 0;
        }

        fill(collector.mHit, hits[0]);
        return 1;
    }

    AllHitCollisionCollector<CastRayCollector> collector;
    query.CastRay(ray, settings, collector, BroadPhaseLayerFilter(), layers, bodies, shapes);
    abyss_ask_seen(*world, elsewhere, layers, bodies, [&](const TransformedShape &shape) { shape.CastRay(ray, settings, collector, shapes); });
    collector.Sort();
    int32_t count = int32_t(collector.mHits.size());
    for (int32_t at = 0; at < count && at < capacity; ++at)
    {
        fill(collector.mHits[at], hits[at]);
    }

    return count;
}

// The shape a query sweeps or puts somewhere: a box of these half sizes, a ball of this radius (x), a
// capsule of a radius (x) and half the length of its middle (y), along its own Y.
static RefConst<Shape> abyss_query_shape(int32_t kind, const abyss_jolt_vec3 &size)
{
    switch (kind)
    {
    case ABYSS_JOLT_BOX:
    {
        Vec3 half(max(size.x, ABYSS_THINNEST), max(size.y, ABYSS_THINNEST), max(size.z, ABYSS_THINNEST));
        return new BoxShape(half);
    }
    case ABYSS_JOLT_CAPSULE:
        if (size.y > 1.0e-4f)
        {
            return new CapsuleShape(size.y, max(size.x, 1.0e-4f));
        }

        return new SphereShape(max(size.x, 1.0e-4f));
    default:
        return new SphereShape(max(size.x, 1.0e-4f));
    }
}

// The nearest hit of what never stops at what it starts in, and only that.
class AbyssClosestCast final : public CastShapeCollector
{
public:
    explicit AbyssClosestCast(bool startInside) : mStartInside(startInside) { }

    void AddHit(const ShapeCastResult &inResult) override
    {
        if (!mStartInside && inResult.mFraction <= 0.0f)
        {
            return;
        }

        if (!mHad || inResult.mFraction < mHit.mFraction)
        {
            mHit = inResult;
            mHad = true;
            UpdateEarlyOutFraction(inResult.mFraction);
        }
    }

    bool mHad = false;
    ShapeCastResult mHit;

private:
    bool mStartInside;
};

// A shape, where it is and how it is turned, swept along a translation: the nearest hit, false where it
// meets nothing. One that starts inside a collider hits it there, at no distance, or passes over it.
// Bodies in seen are met where a player saw them, not where they are.
ABYSS_JOLT_API int32_t abyss_jolt_cast_shape(AbyssWorld *world, int32_t kind, const abyss_jolt_vec3 *size, const abyss_jolt_vec3 *position, const abyss_jolt_quat *rotation,
                                            const abyss_jolt_vec3 *translation, uint32_t mask, uint32_t flags, const abyss_jolt_seen *seen, int32_t seen_count,
                                            abyss_jolt_hit *hit)
{
    RefConst<Shape> shape = abyss_query_shape(kind, *size);
    RMat44 transform = RMat44::sRotationTranslation(abyss_quat(*rotation), RVec3(abyss_vec3(*position)));
    RShapeCast cast = RShapeCast::sFromWorldTransform(shape, Vec3::sOne(), transform, abyss_vec3(*translation));
    ShapeCastSettings settings;
    settings.SetBackFaceMode(EBackFaceMode::IgnoreBackFaces);

    // Where it starts inside a collider, that is a hit, whichever way it goes out of it: Jolt leaves out
    // a start inside it moves out of as a back face.
    if ((flags & ABYSS_JOLT_START_INSIDE) != 0)
    {
        settings.mBackFaceModeConvex = EBackFaceMode::CollideWithBackFaces;
    }

    // The whole shape swept, its corners square, not its rounded inside with its radius added after.
    settings.mUseShrunkenShapeAndConvexRadius = false;
    settings.mReturnDeepestPoint = true;
    AbyssSeenBodies elsewhere(seen, seen_count);
    AbyssQueryLayers layers(*world, mask);
    AbyssQueryBodies bodies((flags & ABYSS_JOLT_HIT_TRIGGERS) != 0, &elsewhere);
    AbyssQueryShapes shapes(mask);
    AbyssClosestCast collector((flags & ABYSS_JOLT_START_INSIDE) != 0);
    world->system.GetNarrowPhaseQueryNoLock().CastShape(cast, settings, RVec3::sZero(), collector, BroadPhaseLayerFilter(), layers, bodies, shapes);
    abyss_ask_seen(*world, elsewhere, layers, bodies, [&](const TransformedShape &there) { there.CastShape(cast, settings, RVec3::sZero(), collector, shapes); });
    if (!collector.mHad)
    {
        return 0;
    }

    const ShapeCastResult &found = collector.mHit;
    Vec3 normal = -found.mPenetrationAxis.NormalizedOr(Vec3::sZero());
    abyss_hit_of(*world, found.mBodyID2, found.mSubShapeID2, RVec3(found.mContactPointOn2), normal, found.mFraction, *hit);
    return 1;
}

// The bodies whose colliders are at a point (kind 3), or in or touching a shape where it is, into
// entities as many as there is room for, a body once for each collider found: how many there are.
// Bodies in seen are found where a player saw them, not where they are.
ABYSS_JOLT_API int32_t abyss_jolt_overlap(AbyssWorld *world, int32_t kind, const abyss_jolt_vec3 *size, const abyss_jolt_vec3 *position, const abyss_jolt_quat *rotation,
                                         uint32_t mask, uint32_t flags, const abyss_jolt_seen *seen, int32_t seen_count, uint64_t *entities, int32_t capacity)
{
    AbyssSeenBodies elsewhere(seen, seen_count);
    AbyssQueryLayers layers(*world, mask);
    AbyssQueryBodies bodies((flags & ABYSS_JOLT_HIT_TRIGGERS) != 0, &elsewhere);
    AbyssQueryShapes shapes(mask);
    const NarrowPhaseQuery &query = world->system.GetNarrowPhaseQueryNoLock();
    std::vector<BodyID> found;
    if (kind == 3)
    {
        AllHitCollisionCollector<CollidePointCollector> collector;
        query.CollidePoint(RVec3(abyss_vec3(*position)), collector, BroadPhaseLayerFilter(), layers, bodies, shapes);
        abyss_ask_seen(*world, elsewhere, layers, bodies, [&](const TransformedShape &there) { there.CollidePoint(RVec3(abyss_vec3(*position)), collector, shapes); });
        for (const CollidePointResult &result : collector.mHits)
        {
            found.push_back(result.mBodyID);
        }
    }
    else
    {
        RefConst<Shape> shape = abyss_query_shape(kind, *size);
        RMat44 transform = RMat44::sRotationTranslation(abyss_quat(*rotation), RVec3(abyss_vec3(*position)));
        CollideShapeSettings settings;
        settings.mBackFaceMode = EBackFaceMode::IgnoreBackFaces;
        AllHitCollisionCollector<CollideShapeCollector> collector;
        query.CollideShape(shape, Vec3::sOne(), transform, settings, RVec3::sZero(), collector, BroadPhaseLayerFilter(), layers, bodies, shapes);
        abyss_ask_seen(*world, elsewhere, layers, bodies,
                       [&](const TransformedShape &there) { there.CollideShape(shape, Vec3::sOne(), transform, settings, RVec3::sZero(), collector, shapes); });
        for (const CollideShapeResult &result : collector.mHits)
        {
            found.push_back(result.mBodyID2);
        }
    }

    int32_t count = int32_t(found.size());
    const BodyLockInterfaceNoLock &locks = world->system.GetBodyLockInterfaceNoLock();
    for (int32_t at = 0; at < count && at < capacity; ++at)
    {
        const Body *body = locks.TryGetBody(found[at]);
        entities[at] = body != nullptr ? body->GetUserData() : 0;
    }

    return count;
}

// ---- Collider casts ---------------------------------------------------------------------------------

// The engine's collider casts, version 1 of their contract (abyss_core::colliders), as particles and
// cameras sweep balls: a move, from where to where in the world, and how wide; and what it met
// first along it.
struct abyss_collider_cast
{
    float from[3];
    float to[3];
    float radius;
};

struct abyss_collider_hit
{
    float fraction;
    float point[3];
    float normal[3];
    uint32_t met;
    uint64_t entity;
};

static_assert(sizeof(abyss_collider_cast) == 28 && sizeof(abyss_collider_hit) == 40, "the contract's moves and hits as the engine lays them out");

// How far into a collider a ball may begin its move and still meet it there, put back onto it: a
// particle that crept in, under gravity or as the collider moved, rather than one that began deeper,
// born inside it, or a camera cast from inside its player, which goes on out of it. Jolt's own allowed
// penetration (PhysicsSettings).
static constexpr float ABYSS_CAST_REACH = 0.02f;

// How far off what it met a ball is left: a cast stops where the two touch, within Jolt's tolerance
// (cDefaultCollisionTolerance), and a particle left touching would begin its next move in it.
static constexpr float ABYSS_CAST_CLEAR = 0.002f;

// What a ball meets first: what it begins over within reach and is not going out of, at no
// distance, the deepest of those first, or else what it meets first along its move; never what it
// begins deeper in.
class AbyssBallCast final : public CastShapeCollector
{
public:
    void AddHit(const ShapeCastResult &inResult) override
    {
        if (inResult.mFraction <= 0.0f && inResult.mPenetrationDepth > ABYSS_CAST_REACH)
        {
            return;
        }

        float early = inResult.GetEarlyOutFraction();
        if (!mHad || early < mHit.GetEarlyOutFraction())
        {
            mHit = inResult;
            mHad = true;
            UpdateEarlyOutFraction(early);
        }
    }

    bool mHad = false;
    ShapeCastResult mHit;
};

// What each of a batch of moves meets first among the solid colliders on these layers, as a
// ball its radius across swept along it, or a ray where it has none: in the world whose AbyssWorld
// pointer the context holds, none where it holds none. Where it met, its middle as it met it, left
// clear of the surface; one that began within reach of a collider and is not going out of it, put
// back out onto it from its deepest point, which the way out is from. Triangles are met from their
// front alone, as bodies and queries meet them. -1 where there is no world.
ABYSS_JOLT_API int32_t abyss_jolt_collider_cast(void *context, const abyss_collider_cast *casts, uint32_t count, uint32_t layers, abyss_collider_hit *hits)
{
    AbyssWorld *world = context != nullptr ? *static_cast<AbyssWorld *const *>(context) : nullptr;
    if (world == nullptr)
    {
        return -1;
    }

    if (world->ball == nullptr)
    {
        world->ball = new SphereShape(1.0f);
    }

    // A ball that begins in a convex collider meets it there going into it or along it, and not going
    // out of it, which Jolt leaves out as a back face (ConvexShape::sCastConvexVsConvex): one leaving
    // what it was born in meets nothing as it leaves. Its whole shape, not its rounded inside with its
    // radius after.
    ShapeCastSettings swept;
    swept.SetBackFaceMode(EBackFaceMode::IgnoreBackFaces);
    swept.mUseShrunkenShapeAndConvexRadius = false;
    swept.mReturnDeepestPoint = true;
    RayCastSettings rayed;
    rayed.SetBackFaceMode(EBackFaceMode::IgnoreBackFaces);
    rayed.mTreatConvexAsSolid = false;
    AbyssQueryLayers onLayers(*world, layers);
    AbyssQueryBodies solid(false);
    AbyssQueryShapes shapes(layers);
    const NarrowPhaseQuery &query = world->system.GetNarrowPhaseQueryNoLock();
    const BodyLockInterfaceNoLock &locks = world->system.GetBodyLockInterfaceNoLock();
    for (uint32_t i = 0; i < count; ++i)
    {
        const abyss_collider_cast &cast = casts[i];
        abyss_collider_hit &out = hits[i];
        out = abyss_collider_hit{};
        Vec3 from(cast.from[0], cast.from[1], cast.from[2]);
        Vec3 move = Vec3(cast.to[0], cast.to[1], cast.to[2]) - from;
        if (move == Vec3::sZero())
        {
            continue;
        }

        float along;
        Vec3 middle;
        Vec3 normal;
        BodyID body;
        if (cast.radius > 0.0f)
        {
            RShapeCast ball = RShapeCast::sFromWorldTransform(world->ball, Vec3::sReplicate(cast.radius), RMat44::sTranslation(RVec3(from)), move);
            AbyssBallCast collector;
            query.CastShape(ball, swept, RVec3::sZero(), collector, BroadPhaseLayerFilter(), onLayers, solid, shapes);
            if (!collector.mHad)
            {
                continue;
            }

            const ShapeCastResult &found = collector.mHit;
            normal = -found.mPenetrationAxis.NormalizedOr(move.Normalized());
            along = max(found.mFraction, 0.0f);
            middle = found.mFraction <= 0.0f ? found.mContactPointOn2 + normal * (cast.radius + ABYSS_CAST_CLEAR)
                                             : from + move * along + normal * ABYSS_CAST_CLEAR;
            body = found.mBodyID2;
        }
        else
        {
            RRayCast ray(RVec3(from), move);
            ClosestHitCollisionCollector<CastRayCollector> collector;
            query.CastRay(ray, rayed, collector, BroadPhaseLayerFilter(), onLayers, solid, shapes);
            if (!collector.HadHit())
            {
                continue;
            }

            along = collector.mHit.mFraction;
            Vec3 point(ray.GetPointOnRay(along));
            const Body *surface = locks.TryGetBody(collector.mHit.mBodyID);
            normal = surface != nullptr ? surface->GetWorldSpaceSurfaceNormal(collector.mHit.mSubShapeID2, RVec3(point)) : -move.Normalized();
            middle = point + normal * ABYSS_CAST_CLEAR;
            body = collector.mHit.mBodyID;
        }

        const Body *met = locks.TryGetBody(body);
        out.fraction = along;
        out.point[0] = middle.GetX();
        out.point[1] = middle.GetY();
        out.point[2] = middle.GetZ();
        out.normal[0] = normal.GetX();
        out.normal[1] = normal.GetY();
        out.normal[2] = normal.GetZ();
        out.met = 1;
        out.entity = met != nullptr ? met->GetUserData() : 0;
    }

    return 0;
}

// Where the function above is, for the package to hand the engine as its colliders.
ABYSS_JOLT_API void *abyss_jolt_collider_cast_address(void)
{
    return reinterpret_cast<void *>(&abyss_jolt_collider_cast);
}

// ---- Meshes -----------------------------------------------------------------------------------------

// A mesh colliders can be made of, of its corners and its triangles, three indices into them each, as
// a mesh holds them, its triangles' corners counter-clockwise from their front: kept until let go of,
// shared by every collider made of it, in any world. Null where an index is out of range.
ABYSS_JOLT_API AbyssMesh *abyss_jolt_create_mesh(const abyss_jolt_vec3 *positions, int32_t count, const uint32_t *indices, int32_t indexCount)
{
    abyss_start();
    if (count < 0 || indexCount < 0 || indexCount % 3 != 0)
    {
        return nullptr;
    }

    auto mesh = std::make_unique<AbyssMesh>();
    mesh->positions.reserve(size_t(count));
    for (int32_t at = 0; at < count; ++at)
    {
        mesh->positions.push_back(Float3(positions[at].x, positions[at].y, positions[at].z));
    }

    mesh->triangles.reserve(size_t(indexCount / 3));
    for (int32_t at = 0; at < indexCount; at += 3)
    {
        if (indices[at] >= uint32_t(count) || indices[at + 1] >= uint32_t(count) || indices[at + 2] >= uint32_t(count))
        {
            return nullptr;
        }

        mesh->triangles.push_back(IndexedTriangle(indices[at], indices[at + 1], indices[at + 2]));
    }

    return mesh.release();
}

// How far a terrain's ground may be from its heights as Jolt keeps them, in the terrain's own units: a
// centimeter, well within a character's skin. Jolt packs each sample in as few bits as keep it this
// close (HeightFieldShapeSettings::CalculateBitsPerSampleForError).
static constexpr float ABYSS_GROUND_ERROR = 0.01f;

// A terrain's ground, as a mesh colliders are made of, shared as one's triangles are: its heights,
// resolution a side, row by row from its corner toward -X and -Z, each row along X, each 0 to 65535
// from its ground to size's y; size's x wide and its z long about its entity's origin, in the middle
// of its lowest ground. One shape of Jolt's, a height field, whose samples lie as the engine's do and
// whose cells are parted by the same diagonal, from (x, y) to (x + 1, y + 1) (HeightFieldShape.cpp,
// the picture in CalculateActiveEdges), so it is the ground as drawn up close. Jolt pads a side to its
// block size with samples that meet nothing. Null for fewer than two samples a side, or a size that
// is none.
ABYSS_JOLT_API AbyssMesh *abyss_jolt_create_heights(const uint16_t *heights, int32_t resolution, const abyss_jolt_vec3 *size)
{
    abyss_start();
    if (heights == nullptr || size == nullptr || resolution < 2 || !(size->x > 0.0f) || !(size->z > 0.0f) || !(size->y >= 0.0f)
        || !std::isfinite(size->x) || !std::isfinite(size->y) || !std::isfinite(size->z))
    {
        return nullptr;
    }

    // Filled in place, as a sample list of the largest terrain is 16 MB of floats.
    uint32 count = uint32(resolution);
    float cells = float(count - 1);
    HeightFieldShapeSettings settings;
    settings.mOffset = Vec3(-size->x / 2.0f, 0.0f, -size->z / 2.0f);
    settings.mScale = Vec3(size->x / cells, 1.0f, size->z / cells);
    settings.mSampleCount = count;
    settings.mHeightSamples.resize(size_t(count) * count);
    float rise = size->y / 65535.0f;
    for (size_t at = 0; at < settings.mHeightSamples.size(); ++at)
    {
        settings.mHeightSamples[at] = float(heights[at]) * rise;
    }

    settings.mBitsPerSample = settings.CalculateBitsPerSampleForError(ABYSS_GROUND_ERROR);
    ShapeSettings::ShapeResult result = settings.Create();
    if (result.HasError())
    {
        abyss_trace("a terrain's ground could not be made a collider: %s", result.GetError().c_str());
        return nullptr;
    }

    // Nothing else to work out: it has no hull, and is never saved.
    auto mesh = std::make_unique<AbyssMesh>();
    mesh->shape = result.Get();
    mesh->shapeTried = true;
    mesh->hullTried = true;
    return mesh.release();
}

// Lets go of a mesh: the bodies made of it keep what they were made of.
ABYSS_JOLT_API void abyss_jolt_destroy_mesh(AbyssMesh *mesh)
{
    delete mesh;
}

// Works out a mesh's triangles' shape (hull 0) or its hull (1) now, rather than as a collider first
// asks for it: what a game does on a thread of its own as it builds a mesh, before the mesh is any
// collider's (MeshShape3D). Whether it could be made. One mesh is worked on by one thread at a time.
ABYSS_JOLT_API int32_t abyss_jolt_prepare_mesh(AbyssMesh *mesh, int32_t hull)
{
    return (hull != 0 ? static_cast<const Shape *>(abyss_hull_of(*mesh)) : abyss_triangles_of(*mesh)) != nullptr ? 1 : 0;
}

// Whether a mesh's triangles, or its hull where hull is not zero, have been worked out yet.
ABYSS_JOLT_API int32_t abyss_jolt_mesh_worked_out(const AbyssMesh *mesh, int32_t hull)
{
    return (hull != 0 ? mesh->hullTried : mesh->shapeTried) ? 1 : 0;
}

// How many meshes are made and not let go of, in every world and none.
ABYSS_JOLT_API int32_t abyss_jolt_meshes_alive()
{
    return abyssMeshesAlive.load(std::memory_order_relaxed);
}

// The edges of a mesh's triangles (hull 0), each once, or of its hull (1), as it is, unscaled: two ends
// each, into ends as many as there is room for, what is drawn of a collider of it. How many ends there
// are; none for a hull that could not be worked out.
ABYSS_JOLT_API int32_t abyss_jolt_mesh_edges(AbyssMesh *mesh, int32_t hull, abyss_jolt_vec3 *ends, int32_t capacity)
{
    std::vector<std::pair<uint32_t, uint32_t>> edges;
    std::vector<Vec3> corners;
    if (hull == 0)
    {
        for (const Float3 &position : mesh->positions)
        {
            corners.push_back(Vec3(position));
        }

        for (const IndexedTriangle &triangle : mesh->triangles)
        {
            for (int side = 0; side < 3; ++side)
            {
                uint32_t a = triangle.mIdx[side];
                uint32_t b = triangle.mIdx[(side + 1) % 3];
                if (a != b)
                {
                    edges.emplace_back(min(a, b), max(a, b));
                }
            }
        }
    }
    else if (const ConvexHullShape *shape = abyss_hull_of(*mesh))
    {
        Vec3 middle = shape->GetCenterOfMass();
        for (uint at = 0; at < shape->GetNumPoints(); ++at)
        {
            corners.push_back(shape->GetPoint(at) + middle);
        }

        std::vector<uint> face(shape->GetNumPoints());
        for (uint at = 0; at < shape->GetNumFaces(); ++at)
        {
            uint around = shape->GetFaceVertices(at, uint(face.size()), face.data());
            for (uint side = 0; side < around; ++side)
            {
                uint32_t a = face[side];
                uint32_t b = face[(side + 1) % around];
                edges.emplace_back(min(a, b), max(a, b));
            }
        }
    }

    std::sort(edges.begin(), edges.end());
    edges.erase(std::unique(edges.begin(), edges.end()), edges.end());
    int32_t count = int32_t(edges.size() * 2);
    for (int32_t at = 0; at + 1 < capacity && at / 2 < int32_t(edges.size()); at += 2)
    {
        Vec3 a = corners[edges[size_t(at / 2)].first];
        Vec3 b = corners[edges[size_t(at / 2)].second];
        ends[at] = {a.GetX(), a.GetY(), a.GetZ()};
        ends[at + 1] = {b.GetX(), b.GetY(), b.GetZ()};
    }

    return count;
}

// ---- Saving a mesh ---------------------------------------------------------------------------------

// What a mesh is saved as, which a package bakes as the editor imports a model: little-endian,
// "AJMS", the format, Jolt's version — its major, minor and patch a byte each — then its triangles'
// shape and its hull, each as Jolt saves a shape with what it is made of, its length first, and none
// for one it has none of. A mesh restored from it is met as one made of its corners.
static constexpr uint32_t ABYSS_SAVED_FORMAT = 1;
static constexpr uint8_t ABYSS_SAVED_MAGIC[4] = {'A', 'J', 'M', 'S'};

static uint32_t abyss_jolt_version_number() { return (uint32_t(JPH_VERSION_MAJOR) << 16) | (uint32_t(JPH_VERSION_MINOR) << 8) | uint32_t(JPH_VERSION_PATCH); }

// Bytes written into a vector, as Jolt saves a shape.
class AbyssBytesOut final : public StreamOut
{
public:
    explicit AbyssBytesOut(std::vector<uint8_t> &bytes) : mBytes(bytes) { }

    void WriteBytes(const void *inData, size_t inNumBytes) override
    {
        const uint8_t *data = static_cast<const uint8_t *>(inData);
        mBytes.insert(mBytes.end(), data, data + inNumBytes);
    }

    bool IsFailed() const override { return false; }

private:
    std::vector<uint8_t> &mBytes;
};

// Bytes read out of a span, as Jolt restores a shape; reading past its end fails, and reads nothing.
class AbyssBytesIn final : public StreamIn
{
public:
    AbyssBytesIn(const uint8_t *bytes, size_t length) : mAt(bytes), mLeft(length) { }

    void ReadBytes(void *outData, size_t inNumBytes) override
    {
        if (inNumBytes > mLeft)
        {
            std::memset(outData, 0, inNumBytes);
            mLeft = 0;
            mPast = true;
            return;
        }

        std::memcpy(outData, mAt, inNumBytes);
        mAt += inNumBytes;
        mLeft -= inNumBytes;
    }

    bool IsEOF() const override { return mPast; }

    bool IsFailed() const override { return mPast; }

private:
    const uint8_t *mAt;
    size_t mLeft;
    bool mPast = false;
};

static void abyss_put32(std::vector<uint8_t> &bytes, uint32_t value)
{
    for (int at = 0; at < 4; ++at)
    {
        bytes.push_back(uint8_t(value >> (8 * at)));
    }
}

static void abyss_put64(std::vector<uint8_t> &bytes, uint64_t value)
{
    for (int at = 0; at < 8; ++at)
    {
        bytes.push_back(uint8_t(value >> (8 * at)));
    }
}

static bool abyss_take(const uint8_t *&at, size_t &left, uint64_t &value, int width)
{
    if (left < size_t(width))
    {
        return false;
    }

    value = 0;
    for (int byte = 0; byte < width; ++byte)
    {
        value |= uint64_t(at[byte]) << (8 * byte);
    }

    at += width;
    left -= size_t(width);
    return true;
}

// A shape as Jolt saves it with what it is made of, its length first; a length of none for none.
static void abyss_save_shape(std::vector<uint8_t> &bytes, const Shape *shape)
{
    std::vector<uint8_t> saved;
    if (shape != nullptr)
    {
        AbyssBytesOut out(saved);
        Shape::ShapeToIDMap shapes;
        Shape::MaterialToIDMap materials;
        shape->SaveWithChildren(out, shapes, materials);
    }

    abyss_put64(bytes, saved.size());
    bytes.insert(bytes.end(), saved.begin(), saved.end());
}

// The next shape saved, or none: false where the bytes end before it does, or it is not one Jolt restores.
static bool abyss_restore_shape(const uint8_t *&at, size_t &left, Ref<Shape> &shape)
{
    uint64_t length = 0;
    if (!abyss_take(at, left, length, 8) || length > left)
    {
        return false;
    }

    if (length > 0)
    {
        AbyssBytesIn in(at, size_t(length));
        Shape::IDToShapeMap shapes;
        Shape::IDToMaterialMap materials;
        Shape::ShapeResult result = Shape::sRestoreWithChildren(in, shapes, materials);
        if (result.HasError())
        {
            return false;
        }

        shape = result.Get();
    }

    at += length;
    left -= size_t(length);
    return true;
}

// A mesh saved, into out as much as there is room for: how many bytes it is. Its triangles' shape and
// its hull are worked out first where they have not been.
ABYSS_JOLT_API int64_t abyss_jolt_mesh_save(AbyssMesh *mesh, uint8_t *out, int64_t capacity)
{
    if (!mesh->savedTried)
    {
        mesh->savedTried = true;
        std::vector<uint8_t> &saved = mesh->saved;
        saved.insert(saved.end(), ABYSS_SAVED_MAGIC, ABYSS_SAVED_MAGIC + 4);
        abyss_put32(saved, ABYSS_SAVED_FORMAT);
        abyss_put32(saved, abyss_jolt_version_number());
        abyss_save_shape(saved, abyss_triangles_of(*mesh));
        abyss_save_shape(saved, abyss_hull_of(*mesh));
    }

    int64_t size = int64_t(mesh->saved.size());
    if (out != nullptr && capacity > 0)
    {
        std::memcpy(out, mesh->saved.data(), size_t(min(size, capacity)));
    }

    return size;
}

// A mesh restored from what abyss_jolt_mesh_save made, its triangles' shape and its hull as they were
// saved, shared by every collider made of it as one made of its corners is; null for bytes saved by
// another format or another version of Jolt, or not saved by it at all.
ABYSS_JOLT_API AbyssMesh *abyss_jolt_mesh_restore(const uint8_t *bytes, int64_t length)
{
    abyss_start();
    if (bytes == nullptr || length < 12 || std::memcmp(bytes, ABYSS_SAVED_MAGIC, 4) != 0)
    {
        return nullptr;
    }

    const uint8_t *at = bytes + 4;
    size_t left = size_t(length) - 4;
    uint64_t format = 0;
    uint64_t version = 0;
    if (!abyss_take(at, left, format, 4) || format != ABYSS_SAVED_FORMAT || !abyss_take(at, left, version, 4) || version != abyss_jolt_version_number())
    {
        return nullptr;
    }

    auto mesh = std::make_unique<AbyssMesh>();
    Ref<Shape> triangles;
    Ref<Shape> hull;
    if (!abyss_restore_shape(at, left, triangles) || !abyss_restore_shape(at, left, hull)
        || (hull != nullptr && hull->GetSubType() != EShapeSubType::ConvexHull))
    {
        return nullptr;
    }

    mesh->shape = triangles;
    mesh->shapeTried = true;
    mesh->hull = static_cast<ConvexHullShape *>(hull.GetPtr());
    mesh->hullTried = true;
    return mesh.release();
}

// ---- Characters ------------------------------------------------------------------------------------

// What a character is: an upright capsule or cylinder, or a box, where its middle is from its place,
// how steep a slope it stands on, how heavy it is and how hard it pushes, how high a step it walks up
// and how far down ground is looked for, and its collider — its entity, its material and its layer.
struct abyss_jolt_character_def
{
    float radius;
    float half_height;      // half the length of the capsule's middle, 0 for a ball; half a cylinder's height
    abyss_jolt_vec3 offset; // where its middle is from its place, along the world's axes
    float max_slope;        // radians
    float mass;
    float max_strength;     // newtons
    float step_up;          // meters
    float snap_down;        // meters
    float friction;
    float restitution;
    uint32_t layer;
    uint64_t collider;
    abyss_jolt_vec3 box;    // half its width, height and depth, for a box; zero for a capsule or a ball
    int32_t cylinder;       // nonzero for a cylinder, of the radius and half height above
};

// What moving a character left: where it is, how fast it goes, what it stands on — its normal, its
// velocity there and its body's entity — and how: 0 on ground, 1 on ground too steep, 2 touching what
// does not hold it up, 3 in the air; and bit 0 of touching whether a wall was beside it, bit 1 whether
// a ceiling was over it.
struct abyss_jolt_character_state
{
    abyss_jolt_vec3 position;
    abyss_jolt_vec3 velocity;
    abyss_jolt_vec3 ground_normal;
    abyss_jolt_vec3 ground_velocity;
    uint64_t ground;
    uint32_t standing;
    uint32_t touching;
};

// What a character does to the bodies it meets: pushes those that move, but not in a step taken again,
// as the world met it when the step was first taken (CharacterVirtual.cpp:765, the push given only
// where its settings let a body be pushed).
class AbyssCharacterContacts final : public CharacterContactListener
{
public:
    bool again = false;

    void OnContactAdded(const CharacterVirtual *, const CharacterContact &, CharacterContactSettings &ioSettings) override { ioSettings.mCanReceiveImpulses = !again; }

    void OnContactPersisted(const CharacterVirtual *, const CharacterContact &, CharacterContactSettings &ioSettings) override { ioSettings.mCanReceiveImpulses = !again; }
};

// A character of Jolt's, moved by queries rather than stepped, and its inner body, which the world
// meets as a kinematic body: rays, triggers and other characters find it there. Its contacts are
// declared first, so they outlast the character told of them.
struct AbyssCharacter
{
    AbyssCharacterContacts contacts;
    Ref<CharacterVirtual> character;
    std::unique_ptr<AbyssCollider> collider;
    uint64_t entity = 0;
    uint32_t layer = 0;
    float stepUp = 0.0f;
    float reach = 0.0f;     // how far below its middle its feet are
    float half = 0.0f;      // how far below its middle the middle of its lower end is
    float snapDown = 0.0f;
};

// What a character's queries meet: bodies on a layer its own meets.
class AbyssCharacterLayers final : public ObjectLayerFilter
{
public:
    AbyssCharacterLayers(const AbyssWorld &world, uint32_t layer) : mWorld(world), mMeets(world.matrix[layer & 31u]) { }

    bool ShouldCollide(ObjectLayer inLayer) const override { return (mWorld.sets[inLayer >> 1] & mMeets) != 0; }

private:
    const AbyssWorld &mWorld;
    uint32_t mMeets;
};

// What a character's queries meet: no body asked not to meet it.
class AbyssCharacterBodies final : public BodyFilter
{
public:
    AbyssCharacterBodies(const AbyssWorld &world, const AbyssCharacter &character) : mWorld(world), mCharacter(character) { }

    bool ShouldCollideLocked(const Body &inBody) const override
    {
        return !mWorld.Ignores(mCharacter.entity, mCharacter.collider->entity, inBody.GetUserData(), inBody.GetUserData());
    }

private:
    const AbyssWorld &mWorld;
    const AbyssCharacter &mCharacter;
};

// What a character's queries meet: each collider on a layer its own meets, and not asked not to meet it.
class AbyssCharacterShapes final : public ShapeFilter
{
public:
    AbyssCharacterShapes(const AbyssWorld &world, const AbyssCharacter &character) : mWorld(world), mCharacter(character) { }

    bool ShouldCollide(const Shape *inShape2, const SubShapeID &) const override { return Meets(inShape2); }

    bool ShouldCollide(const Shape *, const SubShapeID &, const Shape *inShape2, const SubShapeID &) const override { return Meets(inShape2); }

private:
    bool Meets(const Shape *shape) const
    {
        const AbyssCollider *collider = reinterpret_cast<const AbyssCollider *>(shape->GetUserData());
        return collider == nullptr
            || (((mWorld.matrix[mCharacter.layer] >> collider->layer) & 1u) != 0
                && !mWorld.Ignores(mCharacter.entity, mCharacter.collider->entity, collider->entity, collider->entity));
    }

    const AbyssWorld &mWorld;
    const AbyssCharacter &mCharacter;
};

// What a ray down from a character's middle meets: no trigger, nor its own inner body, nor what is asked
// not to meet it.
class AbyssCharacterRayBodies final : public BodyFilter
{
public:
    AbyssCharacterRayBodies(const AbyssWorld &world, const AbyssCharacter &character, BodyID inner) : mWorld(world), mCharacter(character), mInner(inner) { }

    bool ShouldCollide(const BodyID &inBodyID) const override { return inBodyID != mInner; }

    bool ShouldCollideLocked(const Body &inBody) const override
    {
        return !inBody.IsSensor() && !mWorld.Ignores(mCharacter.entity, mCharacter.collider->entity, inBody.GetUserData(), inBody.GetUserData());
    }

private:
    const AbyssWorld &mWorld;
    const AbyssCharacter &mCharacter;
    BodyID mInner;
};

// Whether a character is a box: each of its half sizes there and more than nothing.
static bool abyss_character_boxed(const abyss_jolt_character_def &def)
{
    return std::isfinite(def.box.x) && std::isfinite(def.box.y) && std::isfinite(def.box.z) && def.box.x > 1.0e-4f && def.box.y > 1.0e-4f
        && def.box.z > 1.0e-4f;
}

// Whether a character is a cylinder: not a box, and its radius and half height there and more than
// nothing.
static bool abyss_character_cylinder(const abyss_jolt_character_def &def)
{
    return def.cylinder != 0 && !abyss_character_boxed(def) && std::isfinite(def.radius) && std::isfinite(def.half_height) && def.radius > 1.0e-4f
        && def.half_height > 1.0e-4f;
}

// Whether a character is flat underneath: a box or a cylinder, which stands on an edge as far as any of
// it is over it, where a capsule's round foot rolls off it or up it.
static bool abyss_character_flat(const abyss_jolt_character_def &def)
{
    return abyss_character_boxed(def) || abyss_character_cylinder(def);
}

// How little a box or cylinder character's edges are rounded: a centimeter, or less on a thinner one,
// which Jolt's queries need some of and which a block's edge must not roll it over.
static float abyss_character_rounding(const abyss_jolt_character_def &def)
{
    return abyss_character_boxed(def) ? min(0.01f, 0.5f * min(def.box.x, min(def.box.y, def.box.z)))
                                      : min(0.01f, 0.5f * min(def.radius, def.half_height));
}

// How far below its middle a flat character's underside is: its box's half height, or its cylinder's.
static float abyss_character_flat_reach(const abyss_jolt_character_def &def)
{
    return abyss_character_boxed(def) ? def.box.y : def.half_height;
}

// A character's capsule, upright, saying its collider; a ball where it has no middle; its cylinder,
// upright; or its box: the two flat underneath, which stand on an edge as far as any of them is over
// it and meet a wall flat.
static Ref<Shape> abyss_character_shape(const abyss_jolt_character_def &def, AbyssCollider *collider)
{
    Ref<Shape> shape;
    if (abyss_character_boxed(def))
    {
        shape = new BoxShape(Vec3(def.box.x, def.box.y, def.box.z), abyss_character_rounding(def));
    }
    else if (abyss_character_cylinder(def))
    {
        shape = new CylinderShape(def.half_height, def.radius, abyss_character_rounding(def));
    }
    else
    {
        float radius = max(std::isfinite(def.radius) ? def.radius : 0.0f, 1.0e-3f);
        float half = std::isfinite(def.half_height) ? def.half_height : 0.0f;
        shape = half > 1.0e-4f ? Ref<Shape>(new CapsuleShape(half, radius)) : Ref<Shape>(new SphereShape(radius));
    }

    shape->SetUserData(reinterpret_cast<uint64>(collider));
    return shape;
}

// What of a character holds it up: what touches its capsule at or below the middle of its lower end, or
// its box or cylinder within its rounding and a centimeter of its underside — never what its sides meet.
static Plane abyss_character_support(const abyss_jolt_character_def &def, Vec3Arg up)
{
    float low = abyss_character_flat(def) ? abyss_character_flat_reach(def) - abyss_character_rounding(def) - 0.01f
                                          : (std::isfinite(def.half_height) ? max(def.half_height, 0.0f) : 0.0f);
    return Plane(up, -(abyss_vec3(def.offset).Dot(up) - low));
}

// How far below its middle a character's feet are: its box's or cylinder's half height, or its
// capsule's lower end.
static float abyss_character_reach(const abyss_jolt_character_def &def)
{
    return abyss_character_flat(def) ? abyss_character_flat_reach(def) : max(def.half_height, 0.0f) + max(def.radius, 0.0f);
}

// A character as its definition says, where it is, carrying its entity; its inner body on its
// collider's layer, as a body that moves.
ABYSS_JOLT_API AbyssCharacter *abyss_jolt_create_character(AbyssWorld *world, const abyss_jolt_character_def *def, const abyss_jolt_vec3 *position,
                                                           const abyss_jolt_vec3 *up, uint64_t entity)
{
    auto made = std::make_unique<AbyssCharacter>();
    made->entity = entity;
    made->layer = def->layer & 31u;
    made->stepUp = max(def->step_up, 0.0f);
    made->reach = abyss_character_reach(*def);
    made->half = max(def->half_height, 0.0f);
    made->snapDown = max(def->snap_down, 0.0f);
    made->collider = std::make_unique<AbyssCollider>(AbyssCollider{def->collider, def->friction, def->restitution, made->layer});

    Vec3 upward = abyss_vec3(*up);
    upward = upward.IsNearZero() ? Vec3::sAxisY() : upward.Normalized();
    Ref<Shape> shape = abyss_character_shape(*def, made->collider.get());
    CharacterVirtualSettings settings;
    settings.mShape = shape;
    settings.mInnerBodyShape = shape;
    settings.mInnerBodyLayer = world->LayerOf(1u << made->layer, true);
    settings.mUp = upward;
    settings.mShapeOffset = abyss_vec3(def->offset);
    settings.mSupportingVolume = abyss_character_support(*def, upward);
    settings.mMaxSlopeAngle = std::isfinite(def->max_slope) ? def->max_slope : DegreesToRadians(45.0f);
    settings.mMass = max(def->mass, 1.0e-3f);
    settings.mMaxStrength = max(def->max_strength, 0.0f);
    made->character = new CharacterVirtual(&settings, RVec3(abyss_vec3(*position)), Quat::sIdentity(), entity, &world->system);
    made->character->SetListener(&made->contacts);
    world->characters.insert(made.get());
    return made.release();
}

// Lets go of a character, its inner body taken away.
ABYSS_JOLT_API void abyss_jolt_destroy_character(AbyssWorld *world, AbyssCharacter *character)
{
    if (character == nullptr)
    {
        return;
    }

    world->characters.erase(character);
    character->character = nullptr;
    delete character;
}

// The id of a character's inner body, which the world meets.
ABYSS_JOLT_API uint32_t abyss_jolt_character_body(AbyssCharacter *character)
{
    return character->character->GetInnerBodyID().GetIndexAndSequenceNumber();
}

// What a character is, set again: its capsule, made again where it fits, its slope, mass and
// strength, its steps and its collider; false where the new capsule would sink into something.
ABYSS_JOLT_API int32_t abyss_jolt_set_character(AbyssWorld *world, AbyssCharacter *character, const abyss_jolt_character_def *def)
{
    CharacterVirtual &moved = *character->character;
    character->stepUp = max(def->step_up, 0.0f);
    character->reach = abyss_character_reach(*def);
    character->half = max(def->half_height, 0.0f);
    character->snapDown = max(def->snap_down, 0.0f);
    moved.SetMaxSlopeAngle(std::isfinite(def->max_slope) ? def->max_slope : DegreesToRadians(45.0f));
    moved.SetMass(max(def->mass, 1.0e-3f));
    moved.SetMaxStrength(max(def->max_strength, 0.0f));
    moved.SetSupportingVolume(abyss_character_support(*def, moved.GetUp()));

    // A new collider, its material and layer, for what the old capsule kept pointing at until now.
    auto collider = std::make_unique<AbyssCollider>(AbyssCollider{def->collider, def->friction, def->restitution, def->layer & 31u});
    Ref<Shape> shape = abyss_character_shape(*def, collider.get());
    AbyssCharacterLayers layers(*world, collider->layer);
    AbyssCharacterBodies bodies(*world, *character);
    AbyssCharacterShapes shapes(*world, *character);
    bool fits = moved.SetShape(shape, 1.5f * world->system.GetPhysicsSettings().mPenetrationSlop, BroadPhaseLayerFilter(), layers, bodies, shapes, world->temp);
    if (!fits)
    {
        return 0;
    }

    moved.SetShapeOffset(abyss_vec3(def->offset));
    moved.SetInnerBodyShape(shape);
    character->layer = collider->layer;
    character->collider = std::move(collider);
    BodyInterface &inner = world->system.GetBodyInterfaceNoLock();
    inner.SetObjectLayer(moved.GetInnerBodyID(), world->LayerOf(1u << character->layer, true));
    inner.InvalidateContactCache(moved.GetInnerBodyID());
    return 1;
}

// How high over a character's feet a point is.
static float abyss_above_feet(const AbyssCharacter &character, RVec3Arg point)
{
    const CharacterVirtual &moved = *character.character;
    Vec3 up = moved.GetUp();
    RVec3 feet = moved.GetPosition() + RVec3(moved.GetShapeOffset() - up * character.reach);
    return Vec3(point - feet).Dot(up);
}

// Whether a contact is one a character met: not a trigger, not one Jolt left out.
static bool abyss_met(const CharacterContact &contact)
{
    return contact.mHadCollision && !contact.mWasDiscarded && !contact.mIsSensorB;
}

// What a face too steep to stand on is to a character, as Physics 2D tells it: standing, a ledge's
// edge it steps onto, under its round foot, which it goes over as over the ground; else, and in the
// air, a level wall whatever way it leans, a slope too steep among them; or, facing down onto it, a
// level ceiling.
enum class AbyssFace
{
    Ground,
    Ledge,
    Wall,
    Ceiling,
};

// Whether a face too steep to stand on is a ledge's edge: a ray down just past where it touches, from
// the character's step over its feet, finds ground no steeper than its slope there — the ledge's top —
// as Physics 2D tells a ledge's corner from a slope or a wall. One that starts inside, higher than its
// step, finds nothing: a convex shape is not solid to it. `stepUp` is the step it walks up as it is
// now, none in the air, where an edge is a wall: rolled up, it would turn the speed it goes into the
// edge with into speed up, and send it over the ledge as if thrown.
static bool abyss_ledge(AbyssWorld &world, AbyssCharacter &character, const CharacterContact &contact, float stepUp, const ObjectLayerFilter &layers,
                        const ShapeFilter &shapes)
{
    CharacterVirtual &moved = *character.character;
    Vec3 up = moved.GetUp();
    Vec3 into = contact.mContactNormal.Dot(up) * up - contact.mContactNormal;
    float above = abyss_above_feet(character, contact.mPosition);
    if (stepUp <= 0.0f || into.IsNearZero(1.0e-8f) || above > stepUp + 1.0e-3f)
    {
        return false;
    }

    float top = stepUp + 1.0e-3f;
    RRayCast ray(contact.mPosition + RVec3(into.Normalized() * 0.02f + up * (top - above)), -up * top);
    AbyssCharacterRayBodies down(world, character, moved.GetInnerBodyID());
    RayCastSettings settings;
    settings.mTreatConvexAsSolid = false;
    ClosestHitCollisionCollector<CastRayCollector> closest;
    world.system.GetNarrowPhaseQuery().CastRay(ray, settings, closest, BroadPhaseLayerFilter(), layers, down, shapes);
    if (!closest.HadHit())
    {
        return false;
    }

    BodyLockRead lock(world.system.GetBodyLockInterfaceNoLock(), closest.mHit.mBodyID);
    return lock.Succeeded()
        && lock.GetBody().GetWorldSpaceSurfaceNormal(closest.mHit.mSubShapeID2, ray.GetPointOnRay(closest.mHit.mFraction)).Dot(up) >= moved.GetCosMaxSlopeAngle();
}

static AbyssFace abyss_face_of(AbyssWorld &world, AbyssCharacter &character, const CharacterContact &contact, float stepUp, const ObjectLayerFilter &layers,
                               const ShapeFilter &shapes)
{
    const CharacterVirtual &moved = *character.character;
    float facing = contact.mContactNormal.Dot(moved.GetUp());
    float walkable = moved.GetCosMaxSlopeAngle();
    if (facing >= walkable)
    {
        return AbyssFace::Ground;
    }

    if (facing < -walkable)
    {
        return AbyssFace::Ceiling;
    }

    return abyss_ledge(world, character, contact, stepUp, layers, shapes) ? AbyssFace::Ledge : AbyssFace::Wall;
}

// The ground a ray down from a character's middle finds within its snap, no steeper than its slope:
// what a round foot over an edge stands on, which Jolt takes for no ground.
static bool abyss_ground_under(AbyssWorld &world, AbyssCharacter &character, const ObjectLayerFilter &layers, const ShapeFilter &shapes, uint64_t &entity,
                               Vec3 &normal, Vec3 &velocity)
{
    CharacterVirtual &moved = *character.character;
    Vec3 up = moved.GetUp();
    RVec3 middle = moved.GetPosition() + RVec3(moved.GetShapeOffset());
    RRayCast ray(middle, -up * (character.reach + moved.GetCharacterPadding() + character.snapDown));
    AbyssCharacterRayBodies down(world, character, moved.GetInnerBodyID());
    ClosestHitCollisionCollector<CastRayCollector> closest;
    world.system.GetNarrowPhaseQuery().CastRay(ray, RayCastSettings(), closest, BroadPhaseLayerFilter(), layers, down, shapes);
    if (!closest.HadHit())
    {
        return false;
    }

    BodyLockRead lock(world.system.GetBodyLockInterfaceNoLock(), closest.mHit.mBodyID);
    if (!lock.Succeeded())
    {
        return false;
    }

    const Body &ground = lock.GetBody();
    RVec3 point = ray.GetPointOnRay(closest.mHit.mFraction);
    normal = ground.GetWorldSpaceSurfaceNormal(closest.mHit.mSubShapeID2, point);
    if (normal.Dot(up) < moved.GetCosMaxSlopeAngle())
    {
        return false;
    }

    entity = ground.GetUserData();
    velocity = ground.GetPointVelocity(point);
    return true;
}

// What a character touches and stands on, as it is now, and the velocity it moved at less what went
// into a wall or a ceiling and, standing, its speed down: never clipped by the ground or by a ledge's
// edge it steps onto, so walking up a slope or a step sends it no higher as it reaches the top, nor
// stops its climbing as it leaves the ground, and going into a wall leaning back or over sends it no
// higher or lower. A dynamic body is pushed rather than stood against: it goes on at its speed.
// `stepUp` is the step it walks up as it is now, which tells a ledge from a wall (abyss_ledge).
static void abyss_character_state(AbyssWorld &world, AbyssCharacter &character, Vec3Arg moving, float stepUp, const ObjectLayerFilter &layers, const ShapeFilter &shapes,
                                  abyss_jolt_character_state &state)
{
    const CharacterVirtual &moved = *character.character;
    Vec3 up = moved.GetUp();
    uint64_t ground = moved.IsSupported() ? moved.GetGroundUserData() : 0;
    Vec3 normal = moved.GetGroundNormal();
    Vec3 carried = moved.GetGroundVelocity();
    auto standing = moved.GetGroundState();

    // Touching what Jolt says holds it up not — a round foot over an edge — and going neither up nor
    // down, as it walks off what it stood on, it stands on the ground a ray down finds. Falling — in the
    // air, or down a wall it is pressed into — it falls on: the ray had it stand on the ground it was
    // still falling to, its snap over it.
    if ((standing == CharacterBase::EGroundState::NotSupported || standing == CharacterBase::EGroundState::OnSteepGround) && std::abs(moving.Dot(up)) <= 1.0e-4f
        && abyss_ground_under(world, character, layers, shapes, ground, normal, carried))
    {
        standing = CharacterBase::EGroundState::OnGround;
    }

    Vec3 velocity = moving;
    state.touching = 0;
    for (const CharacterContact &contact : moved.GetActiveContacts())
    {
        if (!abyss_met(contact))
        {
            continue;
        }

        AbyssFace face = abyss_face_of(world, character, contact, stepUp, layers, shapes);
        if (face == AbyssFace::Ground || face == AbyssFace::Ledge)
        {
            continue;
        }

        state.touching |= face == AbyssFace::Ceiling ? 2u : 1u;
        Vec3 level = face == AbyssFace::Ceiling ? -up : contact.mContactNormal - contact.mContactNormal.Dot(up) * up;
        if (contact.mMotionTypeB == EMotionType::Dynamic || level.IsNearZero(1.0e-8f))
        {
            continue;
        }

        level = level.Normalized();
        float into = velocity.Dot(level);
        if (into < 0.0f)
        {
            velocity -= into * level;
        }
    }

    if (standing == CharacterBase::EGroundState::OnGround && velocity.Dot(up) < 0.0f)
    {
        velocity -= velocity.Dot(up) * up;
    }

    RVec3 position = moved.GetPosition();
    state.position = {float(position.GetX()), float(position.GetY()), float(position.GetZ())};
    state.velocity = {velocity.GetX(), velocity.GetY(), velocity.GetZ()};
    state.ground_normal = {normal.GetX(), normal.GetY(), normal.GetZ()};
    state.ground_velocity = {carried.GetX(), carried.GetY(), carried.GetZ()};
    state.standing = uint32_t(standing);
    state.ground = standing == CharacterBase::EGroundState::OnGround || standing == CharacterBase::EGroundState::OnSteepGround ? ground : 0;
}

// A character put somewhere at once, what it touches found again there; then what it touches and
// stands on there, moving at the velocity given.
ABYSS_JOLT_API void abyss_jolt_place_character(AbyssWorld *world, AbyssCharacter *character, const abyss_jolt_vec3 *position, const abyss_jolt_vec3 *velocity,
                                              abyss_jolt_character_state *state)
{
    CharacterVirtual &moved = *character->character;
    moved.SetPosition(RVec3(abyss_vec3(*position)));

    // There at once, so its inner body is too, and not still moving as the last step left it.
    if (!moved.GetInnerBodyID().IsInvalid())
    {
        world->system.GetBodyInterfaceNoLock().SetLinearAndAngularVelocity(moved.GetInnerBodyID(), Vec3::sZero(), Vec3::sZero());
    }

    // Found again where it is, what is near enough to touch is what it stands on and touches
    // (CharacterVirtual.cpp:1258, UpdateSupportingContact after RefreshContacts).
    AbyssCharacterLayers layers(*world, character->layer);
    AbyssCharacterBodies bodies(*world, *character);
    AbyssCharacterShapes shapes(*world, *character);
    moved.RefreshContacts(BroadPhaseLayerFilter(), layers, bodies, shapes, world->temp);
    abyss_character_state(*world, *character, abyss_vec3(*velocity), character->stepUp, layers, shapes, *state);
}

// A character another copy of the game moves, sent where that copy has it by the step's end: its inner
// body moved there through the step, as a kinematic body is, so what it meets is pushed and what it
// carries goes with it; then what it touches and stands on there.
ABYSS_JOLT_API void abyss_jolt_follow_character(AbyssWorld *world, AbyssCharacter *character, const abyss_jolt_vec3 *position, float step,
                                               abyss_jolt_character_state *state)
{
    CharacterVirtual &moved = *character->character;
    BodyInterface &innerBodies = world->system.GetBodyInterfaceNoLock();
    BodyID inner = moved.GetInnerBodyID();
    RVec3 from = RVec3::sZero();
    Quat fromTurn = Quat::sIdentity();
    if (!inner.IsInvalid())
    {
        innerBodies.GetPositionAndRotation(inner, from, fromTurn);
    }

    RVec3 was = moved.GetPosition();
    RVec3 to = RVec3(abyss_vec3(*position));
    Vec3 moving = step > 0.0f ? Vec3(to - was) / step : Vec3::sZero();
    moved.SetLinearVelocity(moving);
    moved.SetPosition(to);

    // SetPosition put the inner body there at once (CharacterVirtual.h:309): back where it was, and
    // moved there through the step instead, as abyss_jolt_move_character moves it.
    if (!inner.IsInvalid())
    {
        RVec3 there;
        Quat thereTurn;
        innerBodies.GetPositionAndRotation(inner, there, thereTurn);
        innerBodies.SetPositionAndRotation(inner, from, fromTurn, EActivation::DontActivate);
        innerBodies.MoveKinematic(inner, there, thereTurn, step);
    }

    AbyssCharacterLayers layers(*world, character->layer);
    AbyssCharacterBodies bodies(*world, *character);
    AbyssCharacterShapes shapes(*world, *character);
    moved.RefreshContacts(BroadPhaseLayerFilter(), layers, bodies, shapes, world->temp);
    abyss_character_state(*world, *character, moving, character->stepUp, layers, shapes, *state);
}

// A character moved for a step at the velocity given, along what it meets, pushing what is dynamic in
// its way, its weight on what it stands on; then what it touches and stands on. Only `standing`, on
// ground it began the step on and not leaving it, does it walk up a step or keep to the ground going
// down: Jolt does both wherever it is supported (CharacterVirtual.cpp:1592 and 1809), and a round foot
// pressed into a wall in the air is supported on steep ground, so a jump at a ledge was lifted a step's
// height in one step, and a fall beside one pulled down as far. Moved `again`, in a step taken again,
// it pushes nothing and nothing bears its weight, as the world did both as the step was first taken,
// and its inner body is put where it goes, still, as no world's step follows.
ABYSS_JOLT_API void abyss_jolt_move_character(AbyssWorld *world, AbyssCharacter *character, const abyss_jolt_vec3 *velocity, const abyss_jolt_vec3 *gravity,
                                             float step, int32_t standing, int32_t again, abyss_jolt_character_state *state)
{
    CharacterVirtual &moved = *character->character;
    Vec3 pull = abyss_vec3(*gravity);
    if (!pull.IsNearZero())
    {
        moved.SetUp(-pull.Normalized());
    }

    // No push (AbyssCharacterContacts), and no weight: Jolt gives what a character stands on its weight
    // only where it has a mass (CharacterVirtual.cpp:1474).
    float mass = moved.GetMass();
    character->contacts.again = again != 0;
    if (again != 0)
    {
        moved.SetMass(0.0f);
    }

    // Where its inner body starts the step, which Jolt puts where the character goes at once and still.
    BodyInterface &innerBodies = world->system.GetBodyInterfaceNoLock();
    BodyID inner = moved.GetInnerBodyID();
    RVec3 from = RVec3::sZero();
    Quat fromTurn = Quat::sIdentity();
    if (!inner.IsInvalid())
    {
        innerBodies.GetPositionAndRotation(inner, from, fromTurn);
    }

    Vec3 up = moved.GetUp();
    Vec3 moving = abyss_vec3(*velocity);
    moved.SetLinearVelocity(moving);
    float stepUp = standing != 0 ? character->stepUp : 0.0f;
    CharacterVirtual::ExtendedUpdateSettings settings;
    settings.mStickToFloorStepDown = standing != 0 ? -up * character->snapDown : Vec3::sZero();
    settings.mWalkStairsStepUp = up * stepUp;
    AbyssCharacterLayers layers(*world, character->layer);
    AbyssCharacterBodies bodies(*world, *character);
    AbyssCharacterShapes shapes(*world, *character);
    moved.ExtendedUpdate(step, pull, settings, BroadPhaseLayerFilter(), layers, bodies, shapes, world->temp);

    // A step no higher than its step that Jolt did not walk up — its edge under the round foot, which
    // Jolt takes for ground — walked up here as Jolt walks stairs, where it stands and goes into it.
    Vec3 across = moving - moving.Dot(up) * up;
    uint64_t under = 0;
    Vec3 normal;
    Vec3 carried;
    if (stepUp > 0.0f && !across.IsNearZero(1.0e-8f)
        && (moved.GetGroundState() == CharacterBase::EGroundState::OnGround
            || (moved.GetGroundState() != CharacterBase::EGroundState::InAir && abyss_ground_under(*world, *character, layers, shapes, under, normal, carried))))
    {
        bool blocked = false;
        for (const CharacterContact &contact : moved.GetActiveContacts())
        {
            blocked |= abyss_met(contact) && contact.mMotionTypeB != EMotionType::Dynamic && abyss_face_of(*world, *character, contact, stepUp, layers, shapes) == AbyssFace::Ledge
                && contact.mContactNormal.Dot(across) < 0.0f && abyss_above_feet(*character, contact.mPosition) > 1.0e-3f;
        }

        if (blocked)
        {
            Vec3 ahead = across.Normalized();
            moved.WalkStairs(step, up * stepUp, ahead * max(across.Length() * step, settings.mWalkStairsMinStepForward), ahead * settings.mWalkStairsStepForwardTest,
                             Vec3::sZero(), BroadPhaseLayerFilter(), layers, bodies, shapes, world->temp);
        }
    }

    // Jolt put the inner body where the character went at once, standing still
    // (CharacterVirtual.cpp:172-176, UpdateInnerBodyTransform). It goes back to where it started and is
    // moved there through the coming step instead, at the velocity that takes it there, so a body a joint
    // holds to it, or one it runs into, meets it moving rather than jumping. Moved again, it stays there,
    // still: the next step moves it on from there.
    if (!inner.IsInvalid() && again != 0)
    {
        innerBodies.SetLinearAndAngularVelocity(inner, Vec3::sZero(), Vec3::sZero());
    }
    else if (!inner.IsInvalid())
    {
        RVec3 to;
        Quat toTurn;
        innerBodies.GetPositionAndRotation(inner, to, toTurn);
        innerBodies.SetPositionAndRotation(inner, from, fromTurn, EActivation::DontActivate);
        innerBodies.MoveKinematic(inner, to, toTurn, step);
    }

    character->contacts.again = false;
    moved.SetMass(mass);
    abyss_character_state(*world, *character, moving, stepUp, layers, shapes, *state);
}

// ---- Joints ------------------------------------------------------------------------------------------

// What a joint is made of, in world space as its bodies are now: which it is; whether its bodies
// meet; where it holds its first body — the other, or the world — and its second, its own; and its
// axis and a direction square to it: a hinge's angle is measured about the axis from it, a slider's
// rotation kept about it, a ragdoll joint's swing toward it limited by its swing angle.
struct abyss_jolt_joint_def
{
    int32_t kind;
    int32_t collide;
    abyss_jolt_vec3 point1;
    abyss_jolt_vec3 point2;
    abyss_jolt_vec3 axis;
    abyss_jolt_vec3 normal;
};

enum : int32_t
{
    ABYSS_FIXED = 0,
    ABYSS_BALL = 1,
    ABYSS_HINGE = 2,
    ABYSS_SLIDER = 3,
    ABYSS_DISTANCE = 4,
    ABYSS_SPRING = 5,
    ABYSS_RAGDOLL = 6,
};

// What a joint does that is set as it changes, without making it again: a hinge's and a slider's motor
// — off, to a speed, or to a target as a spring of its frequency and damping would take it — and
// limits, from where it was made, radians or meters; a distance joint's length, a rope's or a spring's;
// and a ragdoll joint's swings and its twist's range.
struct abyss_jolt_joint_tuning
{
    int32_t motor;
    float speed;
    float target;
    float max_motor;
    float motor_frequency;
    float motor_damping;
    int32_t limits;
    float lower;
    float upper;
    float swing;
    float swing_across;
    float distance;
    int32_t max_only;
    float frequency;
    float damping;
};

// What a joint held with in the last step, in newtons and newton meters; a hinge's angle or a slider's
// place, from where it was made; and whether it is still there, which it is not once a body of it is
// taken away.
struct abyss_jolt_joint_state
{
    float force;
    float torque;
    float position;
    int32_t alive;
};

// A joint of the shim's: its constraint, none once a body it holds is taken away, the bodies it holds,
// the first none for the world, and whether they meet.
struct AbyssJoint
{
    int32_t kind = ABYSS_FIXED;
    Ref<TwoBodyConstraint> constraint;
    BodyID body1;
    BodyID body2;
    bool collide = false;
};

// Counts a joint holding its bodies apart from each other, or no longer: what they met is asked again,
// and they are woken.
static void abyss_pair_joint(AbyssWorld &world, const AbyssJoint &joint, int by)
{
    if (joint.body1.IsInvalid())
    {
        return;
    }

    uint32_t first = joint.body1.GetIndexAndSequenceNumber();
    uint32_t second = joint.body2.GetIndexAndSequenceNumber();
    std::pair<uint32_t, uint32_t> key = first < second ? std::make_pair(first, second) : std::make_pair(second, first);
    int &count = world.jointed[key];
    count += by;
    if (count <= 0)
    {
        world.jointed.erase(key);
    }

    BodyInterface &bodies = world.system.GetBodyInterfaceNoLock();
    for (const BodyID &id : {joint.body1, joint.body2})
    {
        if (bodies.IsAdded(id))
        {
            bodies.InvalidateContactCache(id);
            if (bodies.GetMotionType(id) != EMotionType::Static)
            {
                bodies.ActivateBody(id);
            }
        }
    }
}

// Takes a joint's constraint out of the world, what it held woken; the joint stays, holding nothing.
static void abyss_unjoin(AbyssWorld &world, AbyssJoint &joint)
{
    if (joint.constraint == nullptr)
    {
        return;
    }

    if (!joint.collide)
    {
        abyss_pair_joint(world, joint, -1);
    }

    world.system.GetBodyInterfaceNoLock().ActivateConstraint(joint.constraint);
    world.system.RemoveConstraint(joint.constraint);
    joint.constraint = nullptr;
}

// Every joint of a world let go of, as it goes.
static void abyss_unjoin_all(AbyssWorld &world)
{
    for (AbyssJoint *joint : world.joints)
    {
        if (joint->constraint != nullptr)
        {
            world.system.RemoveConstraint(joint->constraint);
        }

        delete joint;
    }

    world.joints.clear();
    world.jointed.clear();
}

// The joints holding a body taken out of the world, as it is taken away.
static void abyss_unjoin_body(AbyssWorld &world, const BodyID &id)
{
    for (AbyssJoint *joint : world.joints)
    {
        if (joint->body1 == id || joint->body2 == id)
        {
            abyss_unjoin(world, *joint);
        }
    }
}

// The joints holding a body told its middle moved by this much, in its own space, as its shape changed.
static void abyss_reshaped(AbyssWorld &world, const BodyID &id, Vec3Arg delta)
{
    if (delta.IsNearZero(1.0e-12f))
    {
        return;
    }

    for (AbyssJoint *joint : world.joints)
    {
        if (joint->constraint != nullptr && (joint->body1 == id || joint->body2 == id))
        {
            joint->constraint->NotifyShapeChanged(id, delta);
        }
    }
}

// A joint's axis a unit long, the world's up for none, and its direction square to it a unit long.
static void abyss_joint_axes(const abyss_jolt_joint_def &def, Vec3 &axis, Vec3 &normal)
{
    axis = abyss_vec3(def.axis);
    axis = axis.IsNearZero(1.0e-12f) ? Vec3::sAxisY() : axis.Normalized();
    normal = abyss_vec3(def.normal);
    normal -= normal.Dot(axis) * axis;
    normal = normal.IsNearZero(1.0e-12f) ? axis.GetNormalizedPerpendicular() : normal.Normalized();
}

// A joint holding body1 — 0xFFFFFFFF for the world — and body2 as def says; none where body2 is not in
// the world. Made in world space where the bodies are now, so a hinge's angle and a slider's place
// are nothing as it is made, and what it holds woken.
ABYSS_JOLT_API AbyssJoint *abyss_jolt_create_joint(AbyssWorld *world, const abyss_jolt_joint_def *def, uint32_t body1, uint32_t body2)
{
    BodyInterface &bodies = world->system.GetBodyInterfaceNoLock();
    BodyID id1 = body1 == 0xFFFFFFFFu ? BodyID() : BodyID(body1);
    BodyID id2(body2);
    if (!bodies.IsAdded(id2) || (!id1.IsInvalid() && !bodies.IsAdded(id1)) || id1 == id2)
    {
        return nullptr;
    }

    RVec3 point1(abyss_vec3(def->point1));
    RVec3 point2(abyss_vec3(def->point2));
    Vec3 axis;
    Vec3 normal;
    abyss_joint_axes(*def, axis, normal);

    Ref<TwoBodyConstraintSettings> settings;
    switch (def->kind)
    {
    case ABYSS_BALL:
    {
        PointConstraintSettings *ball = new PointConstraintSettings();
        ball->mPoint1 = point1;
        ball->mPoint2 = point2;
        settings = ball;
        break;
    }
    case ABYSS_HINGE:
    {
        HingeConstraintSettings *hinge = new HingeConstraintSettings();
        hinge->mPoint1 = point1;
        hinge->mPoint2 = point2;
        hinge->mHingeAxis1 = hinge->mHingeAxis2 = axis;
        hinge->mNormalAxis1 = hinge->mNormalAxis2 = normal;
        settings = hinge;
        break;
    }
    case ABYSS_SLIDER:
    {
        SliderConstraintSettings *slider = new SliderConstraintSettings();
        slider->mPoint1 = point1;
        slider->mPoint2 = point2;
        slider->mSliderAxis1 = slider->mSliderAxis2 = axis;
        slider->mNormalAxis1 = slider->mNormalAxis2 = normal;
        settings = slider;
        break;
    }
    case ABYSS_DISTANCE:
    case ABYSS_SPRING:
    {
        // As far apart as they are, until it is tuned.
        DistanceConstraintSettings *distance = new DistanceConstraintSettings();
        distance->mPoint1 = point1;
        distance->mPoint2 = point2;
        settings = distance;
        break;
    }
    case ABYSS_RAGDOLL:
    {
        SwingTwistConstraintSettings *ragdoll = new SwingTwistConstraintSettings();
        ragdoll->mPosition1 = point1;
        ragdoll->mPosition2 = point2;
        ragdoll->mTwistAxis1 = ragdoll->mTwistAxis2 = axis;
        ragdoll->mPlaneAxis1 = ragdoll->mPlaneAxis2 = normal;
        ragdoll->mSwingType = ESwingType::Cone;
        settings = ragdoll;
        break;
    }
    default:
    {
        // Held as they are now: the same axes of the world for each.
        FixedConstraintSettings *fixed = new FixedConstraintSettings();
        fixed->mPoint1 = point1;
        fixed->mPoint2 = point2;
        settings = fixed;
        break;
    }
    }

    TwoBodyConstraint *made = bodies.CreateConstraint(settings, id1, id2);
    if (made == nullptr)
    {
        return nullptr;
    }

    world->system.AddConstraint(made);
    AbyssJoint *joint = new AbyssJoint();
    joint->kind = def->kind;
    joint->constraint = made;
    joint->body1 = id1;
    joint->body2 = id2;
    joint->collide = def->collide != 0;
    world->joints.insert(joint);
    if (!joint->collide)
    {
        abyss_pair_joint(*world, *joint, 1);
    }

    bodies.ActivateConstraint(made);
    return joint;
}

// Lets go of a joint, its constraint taken out of the world where it is still there.
ABYSS_JOLT_API void abyss_jolt_destroy_joint(AbyssWorld *world, AbyssJoint *joint)
{
    if (joint == nullptr)
    {
        return;
    }

    abyss_unjoin(*world, *joint);
    world->joints.erase(joint);
    delete joint;
}

// Has a joint's bodies meet, or not, from the next step.
ABYSS_JOLT_API void abyss_jolt_joint_collide(AbyssWorld *world, AbyssJoint *joint, int32_t collide)
{
    bool wants = collide != 0;
    if (joint->collide == wants)
    {
        return;
    }

    if (joint->constraint != nullptr)
    {
        abyss_pair_joint(*world, *joint, wants ? -1 : 1);
    }

    joint->collide = wants;
}

// A motor's settings as the tuning says: the most it may push with, and the spring a target is driven
// as, of at least a hundredth of a bounce a second, as Jolt has a motor to a target need one.
static void abyss_motor(MotorSettings &motor, const abyss_jolt_joint_tuning &tuning, bool angular)
{
    float most = std::isnan(tuning.max_motor) ? 0.0f : min(max(tuning.max_motor, 0.0f), FLT_MAX);
    if (angular)
    {
        motor.SetTorqueLimits(-most, most);
    }
    else
    {
        motor.SetForceLimits(-most, most);
    }

    motor.mSpringSettings = SpringSettings(ESpringMode::FrequencyAndDamping, max(tuning.motor_frequency, 0.01f), max(tuning.motor_damping, 0.0f));
}

static EMotorState abyss_motor_state(int32_t motor)
{
    return motor == 1 ? EMotorState::Velocity : motor == 2 ? EMotorState::Position : EMotorState::Off;
}

// A number held finite, and within least and most.
static float abyss_within(float value, float least, float most)
{
    return std::isfinite(value) ? min(max(value, least), most) : (value > 0.0f ? most : least);
}

// Sets what a joint does as tuning says, and wakes what it holds.
ABYSS_JOLT_API void abyss_jolt_tune_joint(AbyssWorld *world, AbyssJoint *joint, const abyss_jolt_joint_tuning *tuning)
{
    if (joint->constraint == nullptr)
    {
        return;
    }

    switch (joint->kind)
    {
    case ABYSS_HINGE:
    {
        HingeConstraint &hinge = static_cast<HingeConstraint &>(*joint->constraint);
        bool limits = tuning->limits != 0;
        hinge.SetLimits(limits ? abyss_within(tuning->lower, -JPH_PI, 0.0f) : -JPH_PI, limits ? abyss_within(tuning->upper, 0.0f, JPH_PI) : JPH_PI);
        abyss_motor(hinge.GetMotorSettings(), *tuning, true);
        hinge.SetMotorState(abyss_motor_state(tuning->motor));
        hinge.SetTargetAngularVelocity(std::isfinite(tuning->speed) ? tuning->speed : 0.0f);
        hinge.SetTargetAngle(std::isfinite(tuning->target) ? tuning->target : 0.0f);
        break;
    }
    case ABYSS_SLIDER:
    {
        SliderConstraint &slider = static_cast<SliderConstraint &>(*joint->constraint);
        bool limits = tuning->limits != 0;
        slider.SetLimits(limits ? abyss_within(tuning->lower, -FLT_MAX, 0.0f) : -FLT_MAX, limits ? abyss_within(tuning->upper, 0.0f, FLT_MAX) : FLT_MAX);
        abyss_motor(slider.GetMotorSettings(), *tuning, false);
        slider.SetMotorState(abyss_motor_state(tuning->motor));
        slider.SetTargetVelocity(std::isfinite(tuning->speed) ? tuning->speed : 0.0f);
        slider.SetTargetPosition(std::isfinite(tuning->target) ? tuning->target : 0.0f);
        break;
    }
    case ABYSS_DISTANCE:
    {
        // A rod, or a rope: slack nearer than its length.
        float length = abyss_within(tuning->distance, 0.0f, FLT_MAX);
        DistanceConstraint &distance = static_cast<DistanceConstraint &>(*joint->constraint);
        distance.SetDistance(tuning->max_only != 0 ? 0.0f : length, length);
        distance.SetLimitsSpringSettings(SpringSettings());
        break;
    }
    case ABYSS_SPRING:
    {
        // Of no stiffness, the stiffest there is: a rod.
        float length = abyss_within(tuning->distance, 0.0f, FLT_MAX);
        DistanceConstraint &distance = static_cast<DistanceConstraint &>(*joint->constraint);
        distance.SetDistance(length, length);
        distance.SetLimitsSpringSettings(SpringSettings(ESpringMode::FrequencyAndDamping, max(tuning->frequency, 0.0f), max(tuning->damping, 0.0f)));
        break;
    }
    case ABYSS_RAGDOLL:
    {
        SwingTwistConstraint &ragdoll = static_cast<SwingTwistConstraint &>(*joint->constraint);
        float lower = abyss_within(tuning->lower, -JPH_PI, JPH_PI);
        float upper = abyss_within(tuning->upper, -JPH_PI, JPH_PI);
        // Jolt's constraint space is the twist, the normal, then the plane axis: a turn about the normal swings
        // the limb toward the plane axis, as far as the plane's half cone angle; one about the plane axis
        // swings it across, as far as the normal's.
        ragdoll.SetPlaneHalfConeAngle(abyss_within(tuning->swing, 0.0f, JPH_PI));
        ragdoll.SetNormalHalfConeAngle(abyss_within(tuning->swing_across, 0.0f, JPH_PI));
        ragdoll.SetTwistMinAngle(min(lower, upper));
        ragdoll.SetTwistMaxAngle(max(lower, upper));
        break;
    }
    default:
        break;
    }

    world->system.GetBodyInterfaceNoLock().ActivateConstraint(joint->constraint);
}

// What a joint held with in the last step of this many seconds, and where a hinge or a slider is.
ABYSS_JOLT_API void abyss_jolt_joint_read(AbyssWorld *, AbyssJoint *joint, float step, abyss_jolt_joint_state *state)
{
    *state = abyss_jolt_joint_state{};
    if (joint->constraint == nullptr)
    {
        return;
    }

    state->alive = 1;
    float per = step > 0.0f ? 1.0f / step : 0.0f;
    switch (joint->kind)
    {
    case ABYSS_BALL:
        state->force = static_cast<PointConstraint &>(*joint->constraint).GetTotalLambdaPosition().Length() * per;
        break;
    case ABYSS_HINGE:
    {
        HingeConstraint &hinge = static_cast<HingeConstraint &>(*joint->constraint);
        Vector<2> turn = hinge.GetTotalLambdaRotation();
        state->force = hinge.GetTotalLambdaPosition().Length() * per;
        state->torque = (std::sqrt(turn[0] * turn[0] + turn[1] * turn[1]) + std::abs(hinge.GetTotalLambdaRotationLimits())) * per;
        state->position = hinge.GetCurrentAngle();
        break;
    }
    case ABYSS_SLIDER:
    {
        SliderConstraint &slider = static_cast<SliderConstraint &>(*joint->constraint);
        Vector<2> across = slider.GetTotalLambdaPosition();
        state->force = (std::sqrt(across[0] * across[0] + across[1] * across[1]) + std::abs(slider.GetTotalLambdaPositionLimits())) * per;
        state->torque = slider.GetTotalLambdaRotation().Length() * per;
        state->position = slider.GetCurrentPosition();
        break;
    }
    case ABYSS_DISTANCE:
    case ABYSS_SPRING:
        state->force = std::abs(static_cast<DistanceConstraint &>(*joint->constraint).GetTotalLambdaPosition()) * per;
        break;
    case ABYSS_RAGDOLL:
    {
        SwingTwistConstraint &ragdoll = static_cast<SwingTwistConstraint &>(*joint->constraint);
        float twist = ragdoll.GetTotalLambdaTwist();
        float swingY = ragdoll.GetTotalLambdaSwingY();
        float swingZ = ragdoll.GetTotalLambdaSwingZ();
        state->force = ragdoll.GetTotalLambdaPosition().Length() * per;
        state->torque = std::sqrt(twist * twist + swingY * swingY + swingZ * swingZ) * per;
        break;
    }
    default:
    {
        FixedConstraint &fixed = static_cast<FixedConstraint &>(*joint->constraint);
        state->force = fixed.GetTotalLambdaPosition().Length() * per;
        state->torque = fixed.GetTotalLambdaRotation().Length() * per;
        break;
    }
    }
}
