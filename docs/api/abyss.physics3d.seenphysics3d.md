# SeenPhysics3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Physics 3D's queries as a player saw the world as they set their inputs for the step being taken: [`Physics3D.AsSeenBy`](abyss.physics3d.physics3d.md#asseenby). Each entity the player saw elsewhere is found where they saw it, every collider of its bodies with it; the rest where it is.

```csharp
public readonly struct SeenPhysics3D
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
public RaycastHit3D? Raycast(Vector3 origin, Vector3 direction, float distance = Infinity, LayerMask? layers = null)
```

What a ray from `origin` along `direction` hits first, within `distance` meters, on `layers`: null where it hits nothing.

**Parameters**

- `origin`: Where the ray starts, in world space.
- `direction`: Which way it goes, of any length; none hits nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can hit; every layer, left out.

### RaycastAll

```csharp
public RaycastHit3D[] RaycastAll(Vector3 origin, Vector3 direction, float distance = Infinity, LayerMask? layers = null)
```

Every body a ray hits within `distance` meters on `layers`, the nearest first, each once where it is first hit.

**Parameters**

- `origin`: Where the ray starts, in world space.
- `direction`: Which way it goes, of any length; none hits nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can hit; every layer, left out.

### SphereCast

```csharp
public RaycastHit3D? SphereCast(Vector3 origin, float radius, Vector3 direction, float distance = Infinity, LayerMask? layers = null)
```

What a ball of `radius` swept from `origin` along `direction` meets first, within `distance` meters: the ball stops a hit's [`RaycastHit3D.Distance`](abyss.physics3d.raycasthit3d.md#distance) along, touching it there. Null where it meets nothing.

**Parameters**

- `origin`: Where the ball's middle starts, in world space.
- `radius`: Its radius, in meters.
- `direction`: Which way it goes, of any length; none meets nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can meet; every layer, left out.

### BoxCast

```csharp
public RaycastHit3D? BoxCast(Vector3 origin, Vector3 size, Quaternion rotation, Vector3 direction, float distance = Infinity, LayerMask? layers = null)
```

What a box of `size`, turned by `rotation`, swept from `origin` along `direction` meets first: as [`Physics3D.SphereCast`](abyss.physics3d.physics3d.md#spherecast).

**Parameters**

- `origin`: Where the box's middle starts, in world space.
- `size`: How wide, high and deep it is, in meters.
- `rotation`: How it is turned.
- `direction`: Which way it goes, of any length; none meets nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can meet; every layer, left out.

### CapsuleCast

```csharp
public RaycastHit3D? CapsuleCast(Vector3 origin, float radius, float height, Quaternion rotation, Vector3 direction, float distance = Infinity, LayerMask? layers = null)
```

What a capsule of `radius` and `height` end to end, upright along its own Y as `rotation` turns it, swept from `origin` along `direction` meets first: as [`Physics3D.SphereCast`](abyss.physics3d.physics3d.md#spherecast).

**Parameters**

- `origin`: Where the capsule's middle starts, in world space.
- `radius`: Its radius, in meters.
- `height`: How long it is end to end, its round ends among it, as a Capsule Collider 3D's.
- `rotation`: How it is turned from upright.
- `direction`: Which way it goes, of any length; none meets nothing.
- `distance`: How far it goes, in meters; as far as there is, left out.
- `layers`: The layers whose colliders it can meet; every layer, left out.

### OverlapPoint

```csharp
public ulong[] OverlapPoint(Vector3 point, LayerMask? layers = null)
```

The bodies whose colliders on `layers` are at `point`, each once.

**Parameters**

- `point`: Where, in world space.
- `layers`: The layers whose colliders are found; every layer, left out.

### OverlapSphere

```csharp
public ulong[] OverlapSphere(Vector3 center, float radius, LayerMask? layers = null)
```

The bodies whose colliders on `layers` are in or touch a ball, each once.

**Parameters**

- `center`: The ball's middle, in world space.
- `radius`: Its radius, in meters.
- `layers`: The layers whose colliders are found; every layer, left out.

### OverlapBox

```csharp
public ulong[] OverlapBox(Vector3 center, Vector3 size, Quaternion? rotation = null, LayerMask? layers = null)
```

The bodies whose colliders on `layers` are in or touch a box, each once.

**Parameters**

- `center`: The box's middle, in world space.
- `size`: How wide, high and deep it is, in meters.
- `rotation`: How it is turned; not at all, left out.
- `layers`: The layers whose colliders are found; every layer, left out.

### OverlapCapsule

```csharp
public ulong[] OverlapCapsule(Vector3 center, float radius, float height, Quaternion? rotation = null, LayerMask? layers = null)
```

The bodies whose colliders on `layers` are in or touch a capsule, each once.

**Parameters**

- `center`: The capsule's middle, in world space.
- `radius`: Its radius, in meters.
- `height`: How long it is end to end, its round ends among it.
- `rotation`: How it is turned from upright; not at all, left out.
- `layers`: The layers whose colliders are found; every layer, left out.
