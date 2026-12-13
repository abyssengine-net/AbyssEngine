// AbyssEngine's own entry points into Box2D, compiled into the same library: what the Physics 2D
// package's C# calls where Box2D's would take a definition struct. A definition is filled here from
// Box2D's own defaults (b2DefaultWorldDef, b2DefaultBodyDef, b2DefaultShapeDef), so C# never has to
// mirror one — they hold C's bool, function pointers and a cookie Box2D checks — and is given
// numbers alone. Queries are asked here too, their callbacks C's, and what they find and what a
// step's contacts and triggers were is copied out flat, so C# mirrors no manifold and is called back
// from none. Everything else the package calls is Box2D's API as it is.
//
// © Null Software LLC, 2026. MIT OR Apache-2.0, as the engine is; Box2D is MIT, © Erin Catto.

#include "box2d/box2d.h"

#include <math.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

// The two mask bits past the 32 layers a query is told apart by: every shape's mask has the first,
// a shape that is no trigger's the second too. No layer's category is either, so they change what
// meets nothing; a query, its category one of them, is met by every shape or by the solid ones, and
// Box2D's own filter leaves out the rest before a shape is tested.
#define ABYSS_QUERIED_ANY ( (uint64_t)1 << 62 )
#define ABYSS_QUERIED_SOLID ( (uint64_t)1 << 63 )

// How far into a one-way platform something may be and still be met by it: what rests on one is a
// slop or so in, and what is passing up through it far more.
#define ABYSS_ONE_WAY_DEPTH 0.05f

// How far inside a one-way platform's arc a normal is to be to be met: a side square to the up passes,
// as does one a turn in floats tips a hair either way.
#define ABYSS_ONE_WAY_SLACK 0.0001f

// One way a one-way platform is met: along its up, in the world, from no further from it than the
// cosine of half its arc; unused where its slot is free or the platform is not one-way now.
typedef struct abyss_one_way
{
	float upX;
	float upY;
	float least;
	bool used;
} abyss_one_way;

// What the engine keeps of a world beside Box2D, as its user data: the pairs of entities — bodies or
// colliders — that do not meet, each lower first, in order; and the one-way platforms, a shape's
// material id naming its slot and one more.
typedef struct abyss_world_extra
{
	uint64_t* ignored;
	int ignoredCount;
	int ignoredCapacity;
	abyss_one_way* oneWays;
	int oneWayCapacity;
} abyss_world_extra;

static abyss_world_extra* abyss_extra( b2WorldId worldId )
{
	return (abyss_world_extra*)b2World_GetUserData( worldId );
}

// Where a pair is in the ignored ones, in order, or where it would go.
static int abyss_ignored_at( const abyss_world_extra* extra, uint64_t low, uint64_t high, bool* found )
{
	int first = 0;
	int last = extra->ignoredCount;
	while ( first < last )
	{
		int middle = ( first + last ) / 2;
		uint64_t a = extra->ignored[2 * middle];
		uint64_t b = extra->ignored[2 * middle + 1];
		if ( a < low || ( a == low && b < high ) )
		{
			first = middle + 1;
		}
		else
		{
			last = middle;
		}
	}

	*found = first < extra->ignoredCount && extra->ignored[2 * first] == low && extra->ignored[2 * first + 1] == high;
	return first;
}

static bool abyss_ignored( const abyss_world_extra* extra, uint64_t a, uint64_t b )
{
	if ( extra == NULL || extra->ignoredCount == 0 || a == 0 || b == 0 )
	{
		return false;
	}

	bool found;
	abyss_ignored_at( extra, a < b ? a : b, a < b ? b : a, &found );
	return found;
}

// Whether two shapes' bodies or colliders, either of each, are a pair that does not meet.
static bool abyss_shapes_ignored( const abyss_world_extra* extra, b2ShapeId shapeA, b2ShapeId shapeB )
{
	if ( extra == NULL || extra->ignoredCount == 0 )
	{
		return false;
	}

	uint64_t bodyA = (uint64_t)(uintptr_t)b2Body_GetUserData( b2Shape_GetBody( shapeA ) );
	uint64_t bodyB = (uint64_t)(uintptr_t)b2Body_GetUserData( b2Shape_GetBody( shapeB ) );
	uint64_t colliderA = (uint64_t)(uintptr_t)b2Shape_GetUserData( shapeA );
	uint64_t colliderB = (uint64_t)(uintptr_t)b2Shape_GetUserData( shapeB );
	return abyss_ignored( extra, bodyA, bodyB ) || abyss_ignored( extra, bodyA, colliderB ) || abyss_ignored( extra, colliderA, bodyB ) ||
		   abyss_ignored( extra, colliderA, colliderB );
}

// The one-way platform a shape is, or null.
static const abyss_one_way* abyss_one_way_of( const abyss_world_extra* extra, b2ShapeId shapeId )
{
	int material = b2Shape_GetMaterial( shapeId );
	if ( extra == NULL || material <= 0 || material > extra->oneWayCapacity || extra->oneWays[material - 1].used == false )
	{
		return NULL;
	}

	return extra->oneWays + material - 1;
}

// Whether a one-way platform meets what is against it this far in, the normal out of the platform
// toward it: inside its arc of its up — a side square to the up passes, as the bottom does — and not
// deep inside it, as what passes up through it is.
static bool abyss_one_way_meets( const abyss_one_way* way, b2Vec2 normal, float depth )
{
	return normal.x * way->upX + normal.y * way->upY > way->least + ABYSS_ONE_WAY_SLACK && depth <= ABYSS_ONE_WAY_DEPTH;
}

// Before a contact is solved: none between a pair that does not meet, nor where a one-way platform
// is met from outside its arc or from deep inside it. Box2D's manifold normal goes from the first
// shape to the second; a point's separation is below zero where the two overlap.
static bool abyss_presolve( b2ShapeId shapeIdA, b2ShapeId shapeIdB, b2Manifold* manifold, void* context )
{
	const abyss_world_extra* extra = context;
	if ( abyss_shapes_ignored( extra, shapeIdA, shapeIdB ) )
	{
		return false;
	}

	const abyss_one_way* wayA = abyss_one_way_of( extra, shapeIdA );
	const abyss_one_way* wayB = abyss_one_way_of( extra, shapeIdB );
	if ( wayA == NULL && wayB == NULL )
	{
		return true;
	}

	float deepest = 0.0f;
	for ( int i = 0; i < manifold->pointCount; ++i )
	{
		deepest = manifold->points[i].separation < deepest ? manifold->points[i].separation : deepest;
	}

	b2Vec2 normal = manifold->normal;
	if ( wayA != NULL && abyss_one_way_meets( wayA, normal, -deepest ) == false )
	{
		return false;
	}

	return wayB == NULL || abyss_one_way_meets( wayB, ( b2Vec2 ){ -normal.x, -normal.y }, -deepest );
}

// A world with this gravity, Box2D's defaults otherwise, its lengths in units of which this many
// make a meter: Box2D is told before the world is made, as b2SetLengthUnitsPerMeter asks. And what
// the engine keeps beside it, which every contact is asked of before it is solved.
B2_API b2WorldId abyss_b2_create_world( float gravityX, float gravityY, float lengthUnitsPerMeter )
{
	b2SetLengthUnitsPerMeter( lengthUnitsPerMeter );
	b2WorldDef def = b2DefaultWorldDef();
	def.gravity = ( b2Vec2 ){ gravityX, gravityY };
	b2WorldId worldId = b2CreateWorld( &def );
	abyss_world_extra* extra = calloc( 1, sizeof( abyss_world_extra ) );
	b2World_SetUserData( worldId, extra );
	b2World_SetPreSolveCallback( worldId, abyss_presolve, extra );
	return worldId;
}

// A world let go of, and what the engine kept beside it.
B2_API void abyss_b2_destroy_world( b2WorldId worldId )
{
	abyss_world_extra* extra = abyss_extra( worldId );
	b2DestroyWorld( worldId );
	if ( extra != NULL )
	{
		free( extra->ignored );
		free( extra->oneWays );
		free( extra );
	}
}

// Whether two entities — bodies or colliders, each its own or one of a body's — meet, from the next
// step: what an ignored pair does not do is touch, push or be pushed by each other.
B2_API void abyss_b2_ignore( b2WorldId worldId, uint64_t a, uint64_t b, bool ignore )
{
	abyss_world_extra* extra = abyss_extra( worldId );
	if ( extra == NULL || a == 0 || b == 0 )
	{
		return;
	}

	uint64_t low = a < b ? a : b;
	uint64_t high = a < b ? b : a;
	bool found;
	int at = abyss_ignored_at( extra, low, high, &found );
	if ( ignore == found )
	{
		return;
	}

	if ( ignore == false )
	{
		memmove( extra->ignored + 2 * at, extra->ignored + 2 * at + 2, sizeof( uint64_t ) * 2 * ( extra->ignoredCount - at - 1 ) );
		extra->ignoredCount -= 1;
		return;
	}

	if ( extra->ignoredCount == extra->ignoredCapacity )
	{
		int capacity = extra->ignoredCapacity == 0 ? 16 : 2 * extra->ignoredCapacity;
		uint64_t* grown = realloc( extra->ignored, sizeof( uint64_t ) * 2 * capacity );
		if ( grown == NULL )
		{
			return;
		}

		extra->ignored = grown;
		extra->ignoredCapacity = capacity;
	}

	memmove( extra->ignored + 2 * at + 2, extra->ignored + 2 * at, sizeof( uint64_t ) * 2 * ( extra->ignoredCount - at ) );
	extra->ignored[2 * at] = low;
	extra->ignored[2 * at + 1] = high;
	extra->ignoredCount += 1;
}

// What a one-way platform's slot says, the shapes whose material id is the slot and one more: its up
// in the world, the cosine of half its arc, and whether it is one-way now.
B2_API void abyss_b2_set_one_way( b2WorldId worldId, int slot, float upX, float upY, float least, bool used )
{
	abyss_world_extra* extra = abyss_extra( worldId );
	if ( extra == NULL || slot < 0 )
	{
		return;
	}

	if ( slot >= extra->oneWayCapacity )
	{
		int capacity = extra->oneWayCapacity == 0 ? 8 : extra->oneWayCapacity;
		while ( capacity <= slot )
		{
			capacity *= 2;
		}

		abyss_one_way* grown = realloc( extra->oneWays, sizeof( abyss_one_way ) * capacity );
		if ( grown == NULL )
		{
			return;
		}

		memset( grown + extra->oneWayCapacity, 0, sizeof( abyss_one_way ) * ( capacity - extra->oneWayCapacity ) );
		extra->oneWays = grown;
		extra->oneWayCapacity = capacity;
	}

	extra->oneWays[slot] = ( abyss_one_way ){ upX, upY, least, used };
}

// A body of this type — 0 static, 1 kinematic, 2 dynamic — where it is and turned this many
// radians, carrying the entity it is as its user data.
B2_API b2BodyId abyss_b2_create_body( b2WorldId worldId, int type, float x, float y, float angle, uint64_t entity )
{
	b2BodyDef def = b2DefaultBodyDef();
	def.type = (b2BodyType)type;
	def.position = ( b2Vec2 ){ x, y };
	def.rotation = ( b2Rot ){ cosf( angle ), sinf( angle ) };
	def.userData = (void*)(uintptr_t)entity;
	return b2CreateBody( worldId, &def );
}

// What every shape is given: its density, what it is made of, the layers it is on and meets,
// whether it is a trigger, which meets nothing and is told of what enters it, and the entity of the
// collider it is made of as its user data: the body's own, or one under it. Each of its contacts is
// asked of before it is solved (abyss_presolve), for a pair that does not meet and a one-way platform.
static b2ShapeDef abyss_shape_def( float density, float friction, float restitution, uint64_t category, uint64_t mask, bool sensor,
									  uint64_t collider )
{
	b2ShapeDef def = b2DefaultShapeDef();
	def.userData = (void*)(uintptr_t)collider;
	def.density = density;
	def.material.friction = friction;
	def.material.restitution = restitution;
	def.filter.categoryBits = category;
	def.filter.maskBits = mask | ABYSS_QUERIED_ANY | ( sensor ? 0 : ABYSS_QUERIED_SOLID );
	def.isSensor = sensor;
	def.enableSensorEvents = true;
	def.enableContactEvents = true;
	def.enablePreSolveEvents = true;
	return def;
}

// A box, half this wide and high, its middle here and turned this many radians on the body, its
// corners rounded by a radius.
B2_API b2ShapeId abyss_b2_create_box( b2BodyId bodyId, float halfWidth, float halfHeight, float centerX, float centerY, float angle,
									  float radius, float density, float friction, float restitution, uint64_t category, uint64_t mask,
									  bool sensor, uint64_t collider )
{
	b2ShapeDef def = abyss_shape_def( density, friction, restitution, category, mask, sensor, collider );
	b2Rot rotation = { cosf( angle ), sinf( angle ) };
	b2Vec2 center = { centerX, centerY };
	b2Polygon box = radius > 0.0f ? b2MakeOffsetRoundedBox( halfWidth, halfHeight, center, rotation, radius )
								  : b2MakeOffsetBox( halfWidth, halfHeight, center, rotation );
	return b2CreatePolygonShape( bodyId, &def, &box );
}

// A circle of this radius, its middle here on the body.
B2_API b2ShapeId abyss_b2_create_circle( b2BodyId bodyId, float centerX, float centerY, float radius, float density, float friction,
										 float restitution, uint64_t category, uint64_t mask, bool sensor, uint64_t collider )
{
	b2ShapeDef def = abyss_shape_def( density, friction, restitution, category, mask, sensor, collider );
	b2Circle circle = { { centerX, centerY }, radius };
	return b2CreateCircleShape( bodyId, &def, &circle );
}

// A capsule between these two middles, of this radius.
B2_API b2ShapeId abyss_b2_create_capsule( b2BodyId bodyId, float x1, float y1, float x2, float y2, float radius, float density,
										  float friction, float restitution, uint64_t category, uint64_t mask, bool sensor, uint64_t collider )
{
	b2ShapeDef def = abyss_shape_def( density, friction, restitution, category, mask, sensor, collider );
	b2Capsule capsule = { { x1, y1 }, { x2, y2 }, radius };
	return b2CreateCapsuleShape( bodyId, &def, &capsule );
}

// The convex hull of these points on the body, rounded by a radius: a null shape where the points
// make no hull — fewer than three, all on a line, or more than eight.
B2_API b2ShapeId abyss_b2_create_polygon( b2BodyId bodyId, const b2Vec2* points, int count, float radius, float density, float friction,
										  float restitution, uint64_t category, uint64_t mask, bool sensor, uint64_t collider )
{
	b2Hull hull = b2ComputeHull( points, count );
	if ( hull.count == 0 )
	{
		return b2_nullShapeId;
	}

	b2ShapeDef def = abyss_shape_def( density, friction, restitution, category, mask, sensor, collider );
	b2Polygon polygon = b2MakePolygon( &hull, radius );
	return b2CreatePolygonShape( bodyId, &def, &polygon );
}

// A segment between these two points on the body: one edge of an edge collider.
B2_API b2ShapeId abyss_b2_create_segment( b2BodyId bodyId, float x1, float y1, float x2, float y2, float friction, float restitution,
										  uint64_t category, uint64_t mask, bool sensor, uint64_t collider )
{
	b2ShapeDef def = abyss_shape_def( 0.0f, friction, restitution, category, mask, sensor, collider );
	b2Segment segment = { { x1, y1 }, { x2, y2 } };
	return b2CreateSegmentShape( bodyId, &def, &segment );
}

// The entity a body carries as its user data.
B2_API uint64_t abyss_b2_body_entity( b2BodyId bodyId )
{
	return (uint64_t)(uintptr_t)b2Body_GetUserData( bodyId );
}

// Wakes the body a shape is on, unless it is static.
static bool abyss_wake_shape( b2ShapeId shapeId, void* context )
{
	(void)context;
	b2BodyId body = b2Shape_GetBody( shapeId );
	if ( b2Body_GetType( body ) != b2_staticBody )
	{
		b2Body_SetAwake( body, true );
	}

	return true;
}

// Wakes every body with a shape over this body's, five centimeters around, the body among them.
// Box2D lets what has rested half a second sleep, and wakes it for nothing but a contact that
// changes or what code does to that body itself: so as a body's shapes are made again, or it is put
// somewhere, what rested on it would hang in the air where it was. A query that wakes alters no tree.
B2_API void abyss_b2_wake_around( b2BodyId bodyId )
{
	b2AABB bounds = b2Body_ComputeAABB( bodyId );
	float margin = 0.05f * b2GetLengthUnitsPerMeter();
	bounds.lowerBound.x -= margin;
	bounds.lowerBound.y -= margin;
	bounds.upperBound.x += margin;
	bounds.upperBound.y += margin;
	b2QueryFilter everything = { UINT64_MAX, UINT64_MAX };
	b2World_OverlapAABB( b2Body_GetWorld( bodyId ), bounds, everything, abyss_wake_shape, NULL );
}

// What a query on these layers is, triggers among what it can hit or not.
static b2QueryFilter abyss_query_filter( uint64_t layers, bool triggers )
{
	b2QueryFilter filter = { triggers ? ABYSS_QUERIED_ANY : ABYSS_QUERIED_SOLID, layers };
	return filter;
}

// What a ray or a swept shape hit: the body's entity and its collider's, where, the surface's normal
// there, and how far along.
typedef struct abyss_b2_hit
{
	uint64_t entity;
	uint64_t collider;
	b2Vec2 point;
	b2Vec2 normal;
	float fraction;
} abyss_b2_hit;

// Whether Box2D found a ray or a swept shape starting inside what it hit: there at once, and given no
// normal (b2RayCastPolygon, b2ShapeCast).
static bool abyss_started_inside( b2Vec2 normal, float fraction )
{
	return fraction == 0.0f && normal.x == 0.0f && normal.y == 0.0f;
}

// A body a player saw elsewhere than it is: where it is now, turned by turn about the world's origin
// and then moved by shift, is where the player saw it. What a query asks as a player saw the world.
typedef struct abyss_b2_seen
{
	b2BodyId body;
	b2Vec2 shift;
	b2Rot turn;
} abyss_b2_seen;

// The bodies a player saw elsewhere than they are: a query asks of each where the player saw it, and
// not where it is.
typedef struct abyss_elsewhere
{
	const abyss_b2_seen* seen;
	int count;
} abyss_elsewhere;

static bool abyss_is_elsewhere( abyss_elsewhere elsewhere, b2BodyId body )
{
	for ( int i = 0; i < elsewhere.count; ++i )
	{
		b2BodyId seen = elsewhere.seen[i].body;
		if ( seen.index1 == body.index1 && seen.world0 == body.world0 && seen.generation == body.generation )
		{
			return true;
		}
	}

	return false;
}

// Where the player saw a body: its transform now, turned and moved as it says. A body moves whole,
// every shape of it with it.
static b2Transform abyss_seen_transform( const abyss_b2_seen* seen )
{
	b2Transform now = b2Body_GetTransform( seen->body );
	b2Transform then = { b2Add( b2RotateVector( seen->turn, now.p ), seen->shift ), b2NormalizeRot( b2MulRot( seen->turn, now.q ) ) };
	return then;
}

// Whether a query of this filter asks of a shape: Box2D's own test (b2ShouldQueryCollide, shape.h).
static bool abyss_queries( b2ShapeId shapeId, b2QueryFilter filter )
{
	b2Filter shape = b2Shape_GetFilter( shapeId );
	return ( shape.categoryBits & filter.maskBits ) != 0 && ( shape.maskBits & filter.categoryBits ) != 0;
}

// What is asked of a shape of a body a player saw elsewhere, with the body's transform where the
// player saw it.
typedef void abyss_seen_ask( b2ShapeId shapeId, b2Transform transform, void* context );

// Asks ask of each shape a query of this filter asks of, of each body a player saw elsewhere that
// is in the world, where the player saw it.
static void abyss_ask_elsewhere( abyss_elsewhere elsewhere, b2QueryFilter filter, abyss_seen_ask* ask, void* context )
{
	b2ShapeId some[16];
	for ( int i = 0; i < elsewhere.count; ++i )
	{
		const abyss_b2_seen* seen = elsewhere.seen + i;
		if ( b2Body_IsValid( seen->body ) == false || b2Body_IsEnabled( seen->body ) == false )
		{
			continue;
		}

		int count = b2Body_GetShapeCount( seen->body );
		b2ShapeId* shapes = count <= 16 ? some : malloc( (size_t)count * sizeof( b2ShapeId ) );
		if ( shapes == NULL )
		{
			continue;
		}

		count = b2Body_GetShapes( seen->body, shapes, count );
		b2Transform transform = abyss_seen_transform( seen );
		for ( int k = 0; k < count; ++k )
		{
			if ( abyss_queries( shapes[k], filter ) )
			{
				ask( shapes[k], transform, context );
			}
		}

		if ( shapes != some )
		{
			free( shapes );
		}
	}
}

// A ray asked of one shape where its body has this transform: Box2D's own cast of one shape
// (b2RayCastShape, shape.c), in the shape's space, given back in the world's.
static b2CastOutput abyss_ray_shape( b2ShapeId shapeId, const b2RayCastInput* input, b2Transform transform )
{
	b2RayCastInput local = *input;
	local.origin = b2InvTransformPoint( transform, input->origin );
	local.translation = b2InvRotateVector( transform.q, input->translation );
	b2CastOutput output = { 0 };
	switch ( b2Shape_GetType( shapeId ) )
	{
		case b2_capsuleShape:
		{
			b2Capsule capsule = b2Shape_GetCapsule( shapeId );
			output = b2RayCastCapsule( &local, &capsule );
			break;
		}
		case b2_circleShape:
		{
			b2Circle circle = b2Shape_GetCircle( shapeId );
			output = b2RayCastCircle( &local, &circle );
			break;
		}
		case b2_polygonShape:
		{
			b2Polygon polygon = b2Shape_GetPolygon( shapeId );
			output = b2RayCastPolygon( &local, &polygon );
			break;
		}
		case b2_segmentShape:
		{
			b2Segment segment = b2Shape_GetSegment( shapeId );
			output = b2RayCastSegment( &local, &segment, false );
			break;
		}
		case b2_chainSegmentShape:
		{
			b2ChainSegment chain = b2Shape_GetChainSegment( shapeId );
			output = b2RayCastSegment( &local, &chain.segment, true );
			break;
		}
		default:
			return output;
	}

	output.point = b2TransformPoint( transform, output.point );
	output.normal = b2RotateVector( transform.q, output.normal );
	return output;
}

// A swept shape asked of one shape where its body has this transform: Box2D's own cast of one shape
// (b2ShapeCastShape, shape.c), in the shape's space, given back in the world's.
static b2CastOutput abyss_cast_shape( b2ShapeId shapeId, const b2ShapeCastInput* input, b2Transform transform )
{
	b2ShapeCastInput local = *input;
	for ( int i = 0; i < local.proxy.count; ++i )
	{
		local.proxy.points[i] = b2InvTransformPoint( transform, input->proxy.points[i] );
	}

	local.translation = b2InvRotateVector( transform.q, input->translation );
	b2CastOutput output = { 0 };
	switch ( b2Shape_GetType( shapeId ) )
	{
		case b2_capsuleShape:
		{
			b2Capsule capsule = b2Shape_GetCapsule( shapeId );
			output = b2ShapeCastCapsule( &local, &capsule );
			break;
		}
		case b2_circleShape:
		{
			b2Circle circle = b2Shape_GetCircle( shapeId );
			output = b2ShapeCastCircle( &local, &circle );
			break;
		}
		case b2_polygonShape:
		{
			b2Polygon polygon = b2Shape_GetPolygon( shapeId );
			output = b2ShapeCastPolygon( &local, &polygon );
			break;
		}
		case b2_segmentShape:
		{
			b2Segment segment = b2Shape_GetSegment( shapeId );
			output = b2ShapeCastSegment( &local, &segment );
			break;
		}
		case b2_chainSegmentShape:
		{
			b2ChainSegment chain = b2Shape_GetChainSegment( shapeId );
			output = b2ShapeCastSegment( &local, &chain.segment );
			break;
		}
		default:
			return output;
	}

	output.point = b2TransformPoint( transform, output.point );
	output.normal = b2RotateVector( transform.q, output.normal );
	return output;
}

// A shape as Box2D measures how far it is from another (b2MakeShapeDistanceProxy, shape.c).
static b2ShapeProxy abyss_shape_proxy( b2ShapeId shapeId )
{
	switch ( b2Shape_GetType( shapeId ) )
	{
		case b2_capsuleShape:
		{
			b2Capsule capsule = b2Shape_GetCapsule( shapeId );
			return b2MakeProxy( &capsule.center1, 2, capsule.radius );
		}
		case b2_circleShape:
		{
			b2Circle circle = b2Shape_GetCircle( shapeId );
			return b2MakeProxy( &circle.center, 1, circle.radius );
		}
		case b2_polygonShape:
		{
			b2Polygon polygon = b2Shape_GetPolygon( shapeId );
			return b2MakeProxy( polygon.vertices, polygon.count, polygon.radius );
		}
		case b2_segmentShape:
		{
			b2Segment segment = b2Shape_GetSegment( shapeId );
			return b2MakeProxy( &segment.point1, 2, 0.0f );
		}
		case b2_chainSegmentShape:
		{
			b2ChainSegment chain = b2Shape_GetChainSegment( shapeId );
			return b2MakeProxy( &chain.segment.point1, 2, 0.0f );
		}
		default:
		{
			b2ShapeProxy none = { 0 };
			return none;
		}
	}
}

// A query's own answer, asked of what Box2D finds but the bodies a player saw elsewhere, which are
// asked of where the player saw them instead.
typedef struct abyss_not_elsewhere
{
	abyss_elsewhere elsewhere;
	b2CastResultFcn* fcn;
	void* context;
} abyss_not_elsewhere;

static float abyss_cast_not_elsewhere( b2ShapeId shapeId, b2Vec2 point, b2Vec2 normal, float fraction, void* context )
{
	abyss_not_elsewhere* query = context;
	if ( abyss_is_elsewhere( query->elsewhere, b2Shape_GetBody( shapeId ) ) )
	{
		return -1.0f;
	}

	return query->fcn( shapeId, point, normal, fraction, query->context );
}

// A ray or a swept shape asked of the shapes of the bodies a player saw elsewhere, each hit given to
// the query's own answer as Box2D gives the world's, the cast clipped to what that returns
// (RayCastCallback, world.c).
typedef struct abyss_seen_cast
{
	b2RayCastInput ray;
	b2ShapeCastInput shape;
	b2CastResultFcn* fcn;
	void* context;
} abyss_seen_cast;

static void abyss_answer_seen( abyss_seen_cast* cast, b2ShapeId shapeId, b2CastOutput output )
{
	if ( output.hit == false )
	{
		return;
	}

	float fraction = cast->fcn( shapeId, output.point, output.normal, output.fraction, cast->context );
	if ( 0.0f <= fraction && fraction <= 1.0f )
	{
		cast->ray.maxFraction = fraction;
		cast->shape.maxFraction = fraction;
	}
}

static void abyss_ray_seen( b2ShapeId shapeId, b2Transform transform, void* context )
{
	abyss_seen_cast* cast = context;
	abyss_answer_seen( cast, shapeId, abyss_ray_shape( shapeId, &cast->ray, transform ) );
}

static void abyss_cast_seen( b2ShapeId shapeId, b2Transform transform, void* context )
{
	abyss_seen_cast* cast = context;
	abyss_answer_seen( cast, shapeId, abyss_cast_shape( shapeId, &cast->shape, transform ) );
}

// A ray asked of the world, the bodies a player saw elsewhere where the player saw them.
static void abyss_cast_ray_seen( b2WorldId worldId, b2Vec2 origin, b2Vec2 translation, b2QueryFilter filter, abyss_elsewhere elsewhere,
								 b2CastResultFcn* fcn, void* context, float* reached )
{
	abyss_not_elsewhere here = { elsewhere, fcn, context };
	b2World_CastRay( worldId, origin, translation, filter, abyss_cast_not_elsewhere, &here );
	abyss_seen_cast cast = { { origin, translation, reached != NULL && *reached < 1.0f ? *reached : 1.0f }, { 0 }, fcn, context };
	abyss_ask_elsewhere( elsewhere, filter, abyss_ray_seen, &cast );
}

// The nearest hit so far, and whether what a query starts inside is hit.
typedef struct abyss_nearest_query
{
	abyss_b2_hit* hit;
	bool inside;
} abyss_nearest_query;

// The nearest hit so far, the ray clipped to it so only nearer ones are tested; what it starts inside
// passed over unless it is to be hit.
static float abyss_nearest( b2ShapeId shapeId, b2Vec2 point, b2Vec2 normal, float fraction, void* context )
{
	abyss_nearest_query* query = context;
	if ( query->inside == false && abyss_started_inside( normal, fraction ) )
	{
		return -1.0f;
	}

	abyss_b2_hit* hit = query->hit;
	hit->entity = abyss_b2_body_entity( b2Shape_GetBody( shapeId ) );
	hit->collider = (uint64_t)(uintptr_t)b2Shape_GetUserData( shapeId );
	hit->point = point;
	hit->normal = normal;
	hit->fraction = fraction;
	return fraction;
}

// Every hit, as many as there is room for, all of them counted; what it starts inside passed over
// unless it is to be hit.
typedef struct abyss_hits
{
	abyss_b2_hit* hits;
	int capacity;
	int count;
	bool inside;
} abyss_hits;

static float abyss_every( b2ShapeId shapeId, b2Vec2 point, b2Vec2 normal, float fraction, void* context )
{
	abyss_hits* found = context;
	if ( found->inside == false && abyss_started_inside( normal, fraction ) )
	{
		return -1.0f;
	}

	if ( found->count < found->capacity )
	{
		abyss_b2_hit* hit = found->hits + found->count;
		hit->entity = abyss_b2_body_entity( b2Shape_GetBody( shapeId ) );
		hit->collider = (uint64_t)(uintptr_t)b2Shape_GetUserData( shapeId );
		hit->point = point;
		hit->normal = normal;
		hit->fraction = fraction;
	}

	found->count += 1;
	return 1.0f;
}

// The nearest shape on these layers a ray from here, this far along this translation, passes into,
// what it starts inside among them or not: false where it passes into none. The bodies in seen are
// passed into where a player saw them, not where they are.
B2_API bool abyss_b2_cast_ray( b2WorldId worldId, float x, float y, float dx, float dy, uint64_t layers, bool triggers, bool inside,
							   const abyss_b2_seen* seen, int seenCount, abyss_b2_hit* hit )
{
	abyss_nearest_query query = { hit, inside };
	hit->fraction = 2.0f;
	abyss_elsewhere elsewhere = { seen, seen != NULL ? seenCount : 0 };
	abyss_cast_ray_seen( worldId, ( b2Vec2 ){ x, y }, ( b2Vec2 ){ dx, dy }, abyss_query_filter( layers, triggers ), elsewhere, abyss_nearest,
						 &query, &hit->fraction );
	return hit->fraction <= 1.0f;
}

// Every shape on these layers a ray passes into, what it starts inside among them or not, in no
// order, as many as there is room for written: how many there are. The bodies in seen are passed
// into where a player saw them, not where they are.
B2_API int abyss_b2_cast_ray_all( b2WorldId worldId, float x, float y, float dx, float dy, uint64_t layers, bool triggers, bool inside,
								  const abyss_b2_seen* seen, int seenCount, abyss_b2_hit* hits, int capacity )
{
	abyss_hits found = { hits, capacity, 0, inside };
	abyss_elsewhere elsewhere = { seen, seen != NULL ? seenCount : 0 };
	abyss_cast_ray_seen( worldId, ( b2Vec2 ){ x, y }, ( b2Vec2 ){ dx, dy }, abyss_query_filter( layers, triggers ), elsewhere, abyss_every,
						 &found, NULL );
	return found.count;
}

// The nearest shape on these layers a shape swept along this translation meets - the hull of up to
// eight points where it starts, in world space, rounded by a radius - what it starts over among them
// or not: false where it meets none. The bodies in seen are met where a player saw them, not where
// they are.
B2_API bool abyss_b2_cast_shape( b2WorldId worldId, const b2Vec2* points, int count, float radius, float dx, float dy, uint64_t layers,
								 bool triggers, bool inside, const abyss_b2_seen* seen, int seenCount, abyss_b2_hit* hit )
{
	b2ShapeProxy proxy = b2MakeProxy( points, count, radius );
	abyss_nearest_query query = { hit, inside };
	hit->fraction = 2.0f;
	abyss_elsewhere elsewhere = { seen, seen != NULL ? seenCount : 0 };
	b2QueryFilter filter = abyss_query_filter( layers, triggers );
	abyss_not_elsewhere here = { elsewhere, abyss_nearest, &query };
	b2World_CastShape( worldId, &proxy, ( b2Vec2 ){ dx, dy }, filter, abyss_cast_not_elsewhere, &here );

	// As b2World_CastShape asks: no encroaching on what it starts touching.
	abyss_seen_cast cast = { { 0 }, { 0 }, abyss_nearest, &query };
	cast.shape.proxy = proxy;
	cast.shape.translation = ( b2Vec2 ){ dx, dy };
	cast.shape.maxFraction = hit->fraction < 1.0f ? hit->fraction : 1.0f;
	abyss_ask_elsewhere( elsewhere, filter, abyss_cast_seen, &cast );
	return hit->fraction <= 1.0f;
}

// The engine's particle colliders, version 1 of their contract (abyss_core::particles::colliders):
// a particle's move this frame, from where to where in the world, and how wide; and what it met
// first along it.
typedef struct abyss_particle_cast
{
	float from[3];
	float to[3];
	float radius;
} abyss_particle_cast;

typedef struct abyss_particle_hit
{
	float fraction;
	float point[3];
	float normal[3];
	uint32_t met;
	uint64_t entity;
} abyss_particle_hit;

// What a particle's move meets first: the hit, and whether it began over what it met, with the
// nearest point of that on its surface; and the move.
typedef struct abyss_particle_query
{
	b2Vec2 center;
	float radius;
	float slop;
	abyss_b2_hit* hit;
	bool over;
	b2Vec2 surface;
	b2Vec2 move;
} abyss_particle_query;

// The nearest shape a particle's move meets. A cast counts one it begins within a quarter of Box2D's
// slop of meeting as one it starts over (b2ShapeCast, distance.c), as a particle that crept onto it
// under gravity does, and gives it no way out: a particle within a few slops of its surface meets it
// there, the way out its middle's from the nearest point of it, unless it is going out that way, as
// one leaving what it was born in is; one deeper in goes on out of it.
static float abyss_particle_nearest( b2ShapeId shapeId, b2Vec2 point, b2Vec2 normal, float fraction, void* context )
{
	abyss_particle_query* query = context;
	bool over = abyss_started_inside( normal, fraction );
	b2Vec2 surface = point;
	if ( over )
	{
		surface = b2Shape_GetClosestPoint( shapeId, query->center );
		b2Vec2 out = b2Sub( query->center, surface );
		float distance = b2Length( out );
		if ( distance <= 0.0f || distance < query->radius - 4.0f * query->slop )
		{
			return -1.0f;
		}

		normal = b2MulSV( 1.0f / distance, out );
		if ( b2Dot( query->move, normal ) > 0.0f )
		{
			return -1.0f;
		}
	}

	abyss_b2_hit* hit = query->hit;
	hit->entity = abyss_b2_body_entity( b2Shape_GetBody( shapeId ) );
	hit->collider = (uint64_t)(uintptr_t)b2Shape_GetUserData( shapeId );
	hit->point = point;
	hit->normal = normal;
	hit->fraction = fraction;
	query->over = over;
	query->surface = surface;
	return fraction;
}

// What each of a frame's particle moves meets first among the solid shapes on these layers, as a
// circle its radius across swept along it in X and Y, which are all Box2D has, or a point with no
// radius: in the world whose b2WorldId the context holds, none where it holds none. Where it met, its
// middle as it met it, Z along with the rest, moved off the surface by twice Box2D's slop: a shape
// cast stops a slop into what it meets (b2ShapeCast, distance.c), and a particle left there would
// begin its next move over it. -1 where the world is gone.
B2_API int32_t abyss_b2_particle_cast( void* context, const abyss_particle_cast* casts, uint32_t count, uint32_t layers,
									   abyss_particle_hit* hits )
{
	b2WorldId worldId = *(const b2WorldId*)context;
	if ( b2World_IsValid( worldId ) == false )
	{
		return -1;
	}

	for ( uint32_t i = 0; i < count; ++i )
	{
		const abyss_particle_cast* cast = casts + i;
		abyss_particle_hit* out = hits + i;
		b2Vec2 from = { cast->from[0], cast->from[1] };
		float dx = cast->to[0] - cast->from[0];
		float dy = cast->to[1] - cast->from[1];
		out->met = 0;
		if ( dx == 0.0f && dy == 0.0f )
		{
			continue;
		}

		// B2_LINEAR_SLOP, which Box2D keeps to itself (constants.h): 0.005 of its length unit.
		float slop = 0.005f * b2GetLengthUnitsPerMeter();
		float clear = 2.0f * slop;
		abyss_b2_hit hit = { 0 };
		abyss_particle_query query = { from, cast->radius, slop, &hit, false, from, { dx, dy } };
		bool met;
		if ( cast->radius > 0.0f )
		{
			b2ShapeProxy proxy = b2MakeProxy( &from, 1, cast->radius );
			hit.fraction = 2.0f;
			b2World_CastShape( worldId, &proxy, ( b2Vec2 ){ dx, dy }, abyss_query_filter( layers, false ), abyss_particle_nearest, &query );
			met = hit.fraction <= 1.0f;
		}
		else
		{
			met = abyss_b2_cast_ray( worldId, from.x, from.y, dx, dy, layers, false, false, NULL, 0, &hit );
		}

		if ( met )
		{
			float along = hit.fraction;
			b2Vec2 middle = query.over ? b2MulAdd( query.surface, cast->radius + clear, hit.normal )
									   : ( b2Vec2 ){ from.x + dx * along + hit.normal.x * clear, from.y + dy * along + hit.normal.y * clear };
			out->fraction = along;
			out->point[0] = middle.x;
			out->point[1] = middle.y;
			out->point[2] = cast->from[2] + ( cast->to[2] - cast->from[2] ) * along;
			out->normal[0] = hit.normal.x;
			out->normal[1] = hit.normal.y;
			out->normal[2] = 0.0f;
			out->met = 1;
			out->entity = hit.entity;
		}
	}

	return 0;
}

// Where the function above is, for the package to hand the engine as its particle colliders.
B2_API void* abyss_b2_particle_cast_address( void )
{
	return (void*)&abyss_b2_particle_cast;
}

// The entities a shape overlaps, as many as there is room for, all of them counted.
typedef struct abyss_overlaps
{
	uint64_t* entities;
	int capacity;
	int count;
} abyss_overlaps;

static bool abyss_overlapped( b2ShapeId shapeId, void* context )
{
	abyss_overlaps* found = context;
	if ( found->count < found->capacity )
	{
		found->entities[found->count] = abyss_b2_body_entity( b2Shape_GetBody( shapeId ) );
	}

	found->count += 1;
	return true;
}

// The entities a shape overlaps but the bodies a player saw elsewhere, which are asked of where the
// player saw them instead.
typedef struct abyss_overlaps_here
{
	abyss_elsewhere elsewhere;
	abyss_overlaps* found;
} abyss_overlaps_here;

static bool abyss_overlapped_here( b2ShapeId shapeId, void* context )
{
	abyss_overlaps_here* here = context;
	return abyss_is_elsewhere( here->elsewhere, b2Shape_GetBody( shapeId ) ) || abyss_overlapped( shapeId, here->found );
}

// A shape over or touching a shape of a body a player saw elsewhere, where the player saw it.
typedef struct abyss_seen_overlap
{
	b2ShapeProxy proxy;
	abyss_overlaps* found;
} abyss_seen_overlap;

static void abyss_overlap_seen( b2ShapeId shapeId, b2Transform transform, void* context )
{
	abyss_seen_overlap* overlap = context;
	b2DistanceInput input = { overlap->proxy, abyss_shape_proxy( shapeId ), b2Transform_identity, transform, true };
	b2SimplexCache cache = { 0 };
	b2DistanceOutput output = b2ShapeDistance( &input, &cache, NULL, 0 );

	// Box2D's own tolerance (TreeOverlapCallback, world.c): a tenth of B2_LINEAR_SLOP, which it keeps
	// to itself (constants.h), 0.005 of its length unit.
	if ( output.distance <= 0.1f * 0.005f * b2GetLengthUnitsPerMeter() )
	{
		abyss_overlapped( shapeId, overlap->found );
	}
}

// The entity of every shape on these layers over or touching a shape - the hull of up to eight
// points in world space, rounded by a radius - one for each shape, as many as there is room for
// written: how many there are. The bodies in seen are found where a player saw them, not where they
// are.
B2_API int abyss_b2_overlap( b2WorldId worldId, const b2Vec2* points, int count, float radius, uint64_t layers, bool triggers,
							 const abyss_b2_seen* seen, int seenCount, uint64_t* entities, int capacity )
{
	b2ShapeProxy proxy = b2MakeProxy( points, count, radius );
	abyss_overlaps found = { entities, capacity, 0 };
	abyss_elsewhere elsewhere = { seen, seen != NULL ? seenCount : 0 };
	b2QueryFilter filter = abyss_query_filter( layers, triggers );
	abyss_overlaps_here here = { elsewhere, &found };
	b2World_OverlapShape( worldId, &proxy, filter, abyss_overlapped_here, &here );
	abyss_seen_overlap overlap = { proxy, &found };
	abyss_ask_elsewhere( elsewhere, filter, abyss_overlap_seen, &overlap );
	return found.count;
}

// Two shapes that began or stopped touching, or a trigger and a shape that went into or out of it:
// for shapes that began touching, where — the middle of their contact points — and the normal from
// the first to the second; nothing for the rest.
typedef struct abyss_b2_touch
{
	b2ShapeId shapeA;
	b2ShapeId shapeB;
	b2Vec2 point;
	b2Vec2 normal;
} abyss_b2_touch;

// The shapes that began touching in the last step, as many as there is room for: how many there are.
B2_API int abyss_b2_contacts_began( b2WorldId worldId, abyss_b2_touch* touches, int capacity )
{
	b2ContactEvents events = b2World_GetContactEvents( worldId );
	for ( int i = 0; i < events.beginCount && i < capacity; ++i )
	{
		const b2ContactBeginTouchEvent* began = events.beginEvents + i;
		const b2Manifold* manifold = &began->manifold;
		b2Vec2 point = { 0.0f, 0.0f };
		for ( int k = 0; k < manifold->pointCount; ++k )
		{
			point.x += manifold->points[k].point.x / (float)manifold->pointCount;
			point.y += manifold->points[k].point.y / (float)manifold->pointCount;
		}

		touches[i] = ( abyss_b2_touch ){ began->shapeIdA, began->shapeIdB, point, manifold->normal };
	}

	return events.beginCount;
}

// The shapes that stopped touching in the last step, or as it was taken away or a shape of theirs:
// as many as there is room for, how many there are.
B2_API int abyss_b2_contacts_ended( b2WorldId worldId, abyss_b2_touch* touches, int capacity )
{
	b2ContactEvents events = b2World_GetContactEvents( worldId );
	for ( int i = 0; i < events.endCount && i < capacity; ++i )
	{
		touches[i] = ( abyss_b2_touch ){ events.endEvents[i].shapeIdA, events.endEvents[i].shapeIdB, { 0.0f, 0.0f }, { 0.0f, 0.0f } };
	}

	return events.endCount;
}

// The triggers shapes went into in the last step, the trigger first: as many as there is room for,
// how many there are.
B2_API int abyss_b2_sensors_began( b2WorldId worldId, abyss_b2_touch* touches, int capacity )
{
	b2SensorEvents events = b2World_GetSensorEvents( worldId );
	for ( int i = 0; i < events.beginCount && i < capacity; ++i )
	{
		touches[i] = ( abyss_b2_touch ){ events.beginEvents[i].sensorShapeId, events.beginEvents[i].visitorShapeId, { 0.0f, 0.0f }, { 0.0f, 0.0f } };
	}

	return events.beginCount;
}

// The triggers shapes came out of in the last step, or were taken out of as one was taken away, the
// trigger first: as many as there is room for, how many there are.
B2_API int abyss_b2_sensors_ended( b2WorldId worldId, abyss_b2_touch* touches, int capacity )
{
	b2SensorEvents events = b2World_GetSensorEvents( worldId );
	for ( int i = 0; i < events.endCount && i < capacity; ++i )
	{
		touches[i] = ( abyss_b2_touch ){ events.endEvents[i].sensorShapeId, events.endEvents[i].visitorShapeId, { 0.0f, 0.0f }, { 0.0f, 0.0f } };
	}

	return events.endCount;
}

// The shapes of a body touching others now, as the last step left them — Box2D's contact data has
// only those — each with the other, where —
// the middle of their points — and the normal from the first to the second: as many as there is room
// for, how many there are.
B2_API int abyss_b2_body_touching( b2BodyId bodyId, abyss_b2_touch* touches, int capacity )
{
	int most = b2Body_GetContactCapacity( bodyId );
	if ( most == 0 )
	{
		return 0;
	}

	b2ContactData* contacts = malloc( sizeof( b2ContactData ) * most );
	if ( contacts == NULL )
	{
		return 0;
	}

	int count = b2Body_GetContactData( bodyId, contacts, most );
	int touching = 0;
	for ( int i = 0; i < count; ++i )
	{
		const b2Manifold* manifold = &contacts[i].manifold;
		if ( touching < capacity )
		{
			b2Vec2 point = { 0.0f, 0.0f };
			for ( int k = 0; k < manifold->pointCount; ++k )
			{
				point.x += manifold->points[k].point.x / (float)manifold->pointCount;
				point.y += manifold->points[k].point.y / (float)manifold->pointCount;
			}

			touches[touching] = ( abyss_b2_touch ){ contacts[i].shapeIdA, contacts[i].shapeIdB, point, manifold->normal };
		}

		touching += 1;
	}

	free( contacts );
	return touching;
}

// The shapes inside a trigger now, as the last step left them, the trigger first: as many as there
// is room for, how many there are.
B2_API int abyss_b2_sensor_inside( b2ShapeId sensorId, abyss_b2_touch* touches, int capacity )
{
	int most = b2Shape_GetSensorCapacity( sensorId );
	if ( most == 0 )
	{
		return 0;
	}

	b2ShapeId* inside = malloc( sizeof( b2ShapeId ) * most );
	if ( inside == NULL )
	{
		return 0;
	}

	int count = b2Shape_GetSensorOverlaps( sensorId, inside, most );
	for ( int i = 0; i < count && i < capacity; ++i )
	{
		touches[i] = ( abyss_b2_touch ){ sensorId, inside[i], { 0.0f, 0.0f }, { 0.0f, 0.0f } };
	}

	free( inside );
	return count;
}

// One plane a capsule mover meets where it is: the shape's, the normal out of the shape, how far the
// mover is into it, and the point of the shape nearest, in world space. Box2D gives that point in the
// shape's body's own space, turning the normal alone (b2CollideMover, shape.c:863-899).
typedef struct abyss_b2_mover_plane
{
	b2ShapeId shape;
	b2Vec2 normal;
	float offset;
	b2Vec2 point;
} abyss_b2_mover_plane;

// The planes found so far, as many as there is room for, all of them counted, and the bodies whose
// shapes are left out.
typedef struct abyss_mover_planes
{
	const abyss_world_extra* extra;
	b2BodyId self;
	b2BodyId also;
	abyss_b2_mover_plane* planes;
	int capacity;
	int count;
} abyss_mover_planes;

// Whether a shape is on a body a mover leaves out — its own, and the one it is carried by — or is
// one it does not meet, its body or its collider.
static bool abyss_left_out( const abyss_world_extra* extra, b2ShapeId shapeId, b2BodyId self, b2BodyId also )
{
	b2BodyId body = b2Shape_GetBody( shapeId );
	if ( B2_ID_EQUALS( body, self ) || B2_ID_EQUALS( body, also ) )
	{
		return true;
	}

	uint64_t mover = abyss_b2_body_entity( self );
	return abyss_ignored( extra, mover, abyss_b2_body_entity( body ) ) || abyss_ignored( extra, mover, (uint64_t)(uintptr_t)b2Shape_GetUserData( shapeId ) );
}

static bool abyss_mover_planed( b2ShapeId shapeId, const b2PlaneResult* result, void* context )
{
	abyss_mover_planes* found = context;
	if ( abyss_left_out( found->extra, shapeId, found->self, found->also ) )
	{
		return true;
	}

	// A one-way platform is a plane only along its up, to what is not deep inside it.
	const abyss_one_way* way = abyss_one_way_of( found->extra, shapeId );
	if ( way != NULL && abyss_one_way_meets( way, result->plane.normal, result->plane.offset ) == false )
	{
		return true;
	}

	if ( found->count < found->capacity )
	{
		b2Vec2 point = b2Body_GetWorldPoint( b2Shape_GetBody( shapeId ), result->point );
		found->planes[found->count] = ( abyss_b2_mover_plane ){ shapeId, result->plane.normal, result->plane.offset, point };
	}

	found->count += 1;
	return true;
}

// Every plane a capsule mover meets where it is, among shapes on these layers, triggers and the shapes
// of its own body and of one other left out, as many as there is room for written: how many there are.
B2_API int abyss_b2_collide_mover( b2WorldId worldId, b2Vec2 center1, b2Vec2 center2, float radius, uint64_t layers, b2BodyId self,
								   b2BodyId also, abyss_b2_mover_plane* planes, int capacity )
{
	b2Capsule mover = { center1, center2, radius };
	abyss_mover_planes found = { abyss_extra( worldId ), self, also, planes, capacity, 0 };
	b2World_CollideMover( worldId, &mover, abyss_query_filter( layers, false ), abyss_mover_planed, &found );
	return found.count;
}

// Where a capsule mover swept along a translation first meets a shape: the shape, the normal there,
// the point, and how far along, 1 where it meets none.
typedef struct abyss_b2_mover_hit
{
	b2ShapeId shape;
	b2Vec2 normal;
	b2Vec2 point;
	float fraction;
} abyss_b2_mover_hit;

typedef struct abyss_mover_sweep
{
	const abyss_world_extra* extra;
	b2BodyId self;
	b2BodyId also;
	abyss_b2_mover_hit* hit;
} abyss_mover_sweep;

static float abyss_mover_swept( b2ShapeId shapeId, b2Vec2 point, b2Vec2 normal, float fraction, void* context )
{
	abyss_mover_sweep* sweep = context;
	if ( fraction == 0.0f || abyss_left_out( sweep->extra, shapeId, sweep->self, sweep->also ) )
	{
		return -1.0f;
	}

	// A one-way platform met from below or the side stops a slide at it, and the next starts touching
	// it, which this passes over, and its planes leave it out: so it is passed through as a slide goes.

	*sweep->hit = ( abyss_b2_mover_hit ){ shapeId, normal, point, fraction };
	return fraction;
}

// The nearest shape on these layers a capsule mover swept along a translation meets, triggers, the
// shapes of its own body and of one other, and what it starts over left out — as Box2D's own mover
// cast passes what it starts over (b2World_CastMover, world.c:2424-2428), which has no way to leave a
// body out.
B2_API void abyss_b2_cast_mover( b2WorldId worldId, b2Vec2 center1, b2Vec2 center2, float radius, b2Vec2 translation, uint64_t layers,
								 b2BodyId self, b2BodyId also, abyss_b2_mover_hit* hit )
{
	b2Capsule mover = { center1, center2, radius };
	b2ShapeProxy proxy = b2MakeProxy( &mover.center1, 2, mover.radius );
	*hit = ( abyss_b2_mover_hit ){ b2_nullShapeId, { 0.0f, 0.0f }, { 0.0f, 0.0f }, 1.0f };
	abyss_mover_sweep sweep = { abyss_extra( worldId ), self, also, hit };
	b2World_CastShape( worldId, &proxy, translation, abyss_query_filter( layers, false ), abyss_mover_swept, &sweep );
}

// The nearest solid shape on these layers a ray from a character's capsule meets, the shapes of its
// own body left out and what it starts inside met at once, there and with no normal: false where it
// meets none. How a ledge's top is told from a wall's face: a ray down from over the edge meets the
// one and starts inside the other.
typedef struct abyss_mover_ray
{
	const abyss_world_extra* extra;
	b2BodyId self;
	abyss_b2_hit* hit;
} abyss_mover_ray;

static float abyss_mover_rayed( b2ShapeId shapeId, b2Vec2 point, b2Vec2 normal, float fraction, void* context )
{
	abyss_mover_ray* ray = context;
	if ( abyss_left_out( ray->extra, shapeId, ray->self, ray->self ) )
	{
		return -1.0f;
	}

	// A one-way platform is ground only from along its up: not where the ray starts inside it, met
	// there with no normal.
	const abyss_one_way* way = abyss_one_way_of( ray->extra, shapeId );
	if ( way != NULL && abyss_one_way_meets( way, normal, 0.0f ) == false )
	{
		return -1.0f;
	}

	b2BodyId body = b2Shape_GetBody( shapeId );

	abyss_b2_hit* hit = ray->hit;
	hit->entity = abyss_b2_body_entity( body );
	hit->collider = (uint64_t)(uintptr_t)b2Shape_GetUserData( shapeId );
	hit->point = point;
	hit->normal = normal;
	hit->fraction = fraction;
	return fraction;
}

B2_API bool abyss_b2_cast_mover_ray( b2WorldId worldId, b2Vec2 origin, b2Vec2 translation, uint64_t layers, b2BodyId self, abyss_b2_hit* hit )
{
	abyss_mover_ray ray = { abyss_extra( worldId ), self, hit };
	hit->fraction = 2.0f;
	b2World_CastRay( worldId, origin, translation, abyss_query_filter( layers, false ), abyss_mover_rayed, &ray );
	return hit->fraction <= 1.0f;
}

// Joints, each between two bodies held at a point on each, in each body's own frame, and carrying
// the entity it is on as its user data; whether the two still collide with each other. What else
// makes the joint is given as it is made — the angle the bodies were at, the line a slider or a wheel
// moves along in the first body's frame — and its motor, its limits, its spring and a distance joint's
// length are set after with Box2D's own setters, from its defaults: off.
static void abyss_joined( b2BodyId* bodyIdA, b2BodyId* bodyIdB, b2Vec2* localAnchorA, b2Vec2* localAnchorB, bool* collideConnected,
						  void** userData, b2BodyId a, b2BodyId b, b2Vec2 anchorA, b2Vec2 anchorB, bool collide, uint64_t entity )
{
	*bodyIdA = a;
	*bodyIdB = b;
	*localAnchorA = anchorA;
	*localAnchorB = anchorB;
	*collideConnected = collide;
	*userData = (void*)(uintptr_t)entity;
}

// A hinge: the second body turning about the anchors, its turn from the first's counted from this
// many radians.
B2_API b2JointId abyss_b2_create_revolute( b2WorldId worldId, b2BodyId a, b2BodyId b, b2Vec2 anchorA, b2Vec2 anchorB,
										   float referenceAngle, bool collide, uint64_t entity )
{
	b2RevoluteJointDef def = b2DefaultRevoluteJointDef();
	abyss_joined( &def.bodyIdA, &def.bodyIdB, &def.localAnchorA, &def.localAnchorB, &def.collideConnected, &def.userData, a, b, anchorA,
				  anchorB, collide, entity );
	def.referenceAngle = referenceAngle;
	return b2CreateRevoluteJoint( worldId, &def );
}

// A slider: the second body sliding along this line of the first's, kept at this many radians from it.
B2_API b2JointId abyss_b2_create_prismatic( b2WorldId worldId, b2BodyId a, b2BodyId b, b2Vec2 anchorA, b2Vec2 anchorB, b2Vec2 axisA,
											float referenceAngle, bool collide, uint64_t entity )
{
	b2PrismaticJointDef def = b2DefaultPrismaticJointDef();
	abyss_joined( &def.bodyIdA, &def.bodyIdB, &def.localAnchorA, &def.localAnchorB, &def.collideConnected, &def.userData, a, b, anchorA,
				  anchorB, collide, entity );
	def.localAxisA = b2Normalize( axisA );
	def.referenceAngle = referenceAngle;
	return b2CreatePrismaticJoint( worldId, &def );
}

// A wheel: the second body turning freely, held to the first along this line of the first's.
B2_API b2JointId abyss_b2_create_wheel( b2WorldId worldId, b2BodyId a, b2BodyId b, b2Vec2 anchorA, b2Vec2 anchorB, b2Vec2 axisA, bool collide,
										uint64_t entity )
{
	b2WheelJointDef def = b2DefaultWheelJointDef();
	abyss_joined( &def.bodyIdA, &def.bodyIdB, &def.localAnchorA, &def.localAnchorB, &def.collideConnected, &def.userData, a, b, anchorA,
				  anchorB, collide, entity );
	def.localAxisA = b2Normalize( axisA );
	return b2CreateWheelJoint( worldId, &def );
}

// A distance joint: the anchors kept apart, rigidly, until its length, its spring and its limits are set.
B2_API b2JointId abyss_b2_create_distance( b2WorldId worldId, b2BodyId a, b2BodyId b, b2Vec2 anchorA, b2Vec2 anchorB, bool collide,
										   uint64_t entity )
{
	b2DistanceJointDef def = b2DefaultDistanceJointDef();
	abyss_joined( &def.bodyIdA, &def.bodyIdB, &def.localAnchorA, &def.localAnchorB, &def.collideConnected, &def.userData, a, b, anchorA,
				  anchorB, collide, entity );
	return b2CreateDistanceJoint( worldId, &def );
}

// A weld: the two held as they are, the second turned this many radians from the first.
B2_API b2JointId abyss_b2_create_weld( b2WorldId worldId, b2BodyId a, b2BodyId b, b2Vec2 anchorA, b2Vec2 anchorB, float referenceAngle,
									   bool collide, uint64_t entity )
{
	b2WeldJointDef def = b2DefaultWeldJointDef();
	abyss_joined( &def.bodyIdA, &def.bodyIdB, &def.localAnchorA, &def.localAnchorB, &def.collideConnected, &def.userData, a, b, anchorA,
				  anchorB, collide, entity );
	def.referenceAngle = referenceAngle;
	return b2CreateWeldJoint( worldId, &def );
}
