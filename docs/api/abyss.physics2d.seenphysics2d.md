# SeenPhysics2D

Struct in `Abyss.Physics2D`, from `Abyss.Physics2D`.

Physics 2D's queries as a player saw the world as they set their inputs for the step being taken: [`Physics2D.AsSeenBy`](abyss.physics2d.physics2d.md#asseenby). Each entity the player saw elsewhere is found where they saw it, every collider of its bodies with it; the rest where it is.

```csharp
public readonly struct SeenPhysics2D
```

## Properties

### Player

```csharp
public NetPlayer Player { get; }
```

Whose screen the queries ask of.

## Methods

### Raycast

```csharp
public RaycastHit2D? Raycast(Vector2 origin, Vector2 direction, float distance = Infinity, LayerMask? layers = null)
```

What a ray from `origin` along `direction` hits first, within `distance` meters, on `layers`: null where it hits nothing.

**Parameters**

- `origin`: Where the ray starts, in world space.
- `direction`: Which way it goes, of any length; none hits nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can hit; every layer, left out.

### RaycastAll

```csharp
public RaycastHit2D[] RaycastAll(Vector2 origin, Vector2 direction, float distance = Infinity, LayerMask? layers = null)
```

Every body a ray hits within `distance` meters on `layers`, the nearest first, each once where it is first hit.

**Parameters**

- `origin`: Where the ray starts, in world space.
- `direction`: Which way it goes, of any length; none hits nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can hit; every layer, left out.

### CircleCast

```csharp
public RaycastHit2D? CircleCast(Vector2 origin, float radius, Vector2 direction, float distance = Infinity, LayerMask? layers = null)
```

What a circle of `radius` swept from `origin` along `direction` meets first, within `distance` meters: the circle stops a hit's [`RaycastHit2D.Distance`](abyss.physics2d.raycasthit2d.md#distance) along, touching it there. Null where it meets nothing.

**Parameters**

- `origin`: Where the circle's middle starts, in world space.
- `radius`: Its radius, in meters.
- `direction`: Which way it goes, of any length; none meets nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can meet; every layer, left out.

### BoxCast

```csharp
public RaycastHit2D? BoxCast(Vector2 origin, Vector2 size, float angle, Vector2 direction, float distance = Infinity, LayerMask? layers = null)
```

What a box of `size`, turned `angle` degrees anticlockwise, swept from `origin` along `direction` meets first: as [`Physics2D.CircleCast`](abyss.physics2d.physics2d.md#circlecast).

**Parameters**

- `origin`: Where the box's middle starts, in world space.
- `size`: How wide and high it is, in meters.
- `angle`: How far it is turned, in degrees anticlockwise.
- `direction`: Which way it goes, of any length; none meets nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can meet; every layer, left out.

### CapsuleCast

```csharp
public RaycastHit2D? CapsuleCast(Vector2 origin, Vector2 size, CapsuleDirection2D capsuleDirection, float angle, Vector2 direction, float distance = Infinity, LayerMask? layers = null)
```

What a capsule of `size`, its length along `capsuleDirection` and turned `angle` degrees anticlockwise, swept from `origin` along `direction` meets first: as [`Physics2D.CircleCast`](abyss.physics2d.physics2d.md#circlecast).

**Parameters**

- `origin`: Where the capsule's middle starts, in world space.
- `size`: How wide and high it is, in meters, its rounded ends among it, as a Capsule Collider 2D's.
- `capsuleDirection`: Which way it is long, as a Capsule Collider 2D's.
- `angle`: How far it is turned, in degrees anticlockwise.
- `direction`: Which way it goes, of any length; none meets nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can meet; every layer, left out.

### OverlapPoint

```csharp
public ulong[] OverlapPoint(Vector2 point, LayerMask? layers = null)
```

The bodies whose colliders on `layers` are at `point`, each once.

**Parameters**

- `point`: Where, in world space.
- `layers`: The layers whose colliders are found; every layer, left out.

### OverlapCircle

```csharp
public ulong[] OverlapCircle(Vector2 center, float radius, LayerMask? layers = null)
```

The bodies whose colliders on `layers` are in or touch a circle, each once.

**Parameters**

- `center`: The circle's middle, in world space.
- `radius`: Its radius, in meters.
- `layers`: The layers whose colliders are found; every layer, left out.

### OverlapBox

```csharp
public ulong[] OverlapBox(Vector2 center, Vector2 size, float angle = 0, LayerMask? layers = null)
```

The bodies whose colliders on `layers` are in or touch a box, each once.

**Parameters**

- `center`: The box's middle, in world space.
- `size`: How wide and high it is, in meters.
- `angle`: How far it is turned, in degrees anticlockwise.
- `layers`: The layers whose colliders are found; every layer, left out.

### OverlapCapsule

```csharp
public ulong[] OverlapCapsule(Vector2 center, Vector2 size, CapsuleDirection2D capsuleDirection, float angle = 0, LayerMask? layers = null)
```

The bodies whose colliders on `layers` are in or touch a capsule, each once.

**Parameters**

- `center`: The capsule's middle, in world space.
- `size`: How wide and high it is, in meters, its rounded ends among it, as a Capsule Collider 2D's.
- `capsuleDirection`: Which way it is long, as a Capsule Collider 2D's.
- `angle`: How far it is turned, in degrees anticlockwise.
- `layers`: The layers whose colliders are found; every layer, left out.
