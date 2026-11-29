# MeshShape3D

Class in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A Mesh Collider 3D's shape computed in advance from a mesh's data, on whatever thread the game generates on, and handed to Physics 3D with the mesh in one call ([`Physics3D.CreateMesh`](abyss.physics3d.physics3d.md#createmesh), [`Physics3D.UpdateMesh`](abyss.physics3d.physics3d.md#updatemesh)), so the physics step builds nothing: a block world's chunk built whole, mesh and collider, away from the game thread.

```csharp
public sealed class MeshShape3D : IDisposable
```

## Remarks

Without one, a Mesh Collider 3D's shape is built from its mesh's data in the first physics step that needs it, on the engine thread: about a millisecond for a chunk. The triangles are always computed, for a collider on ground or a Static or Kinematic body; the hull, the smallest convex shape around it, only when `hull` says so, for a Convex collider, a trigger, or one on a Dynamic body. A part not computed is built when a collider first needs it. Once handed over it belongs to Physics 3D; one never handed over is released by [`MeshShape3D.Dispose`](abyss.physics3d.meshshape3d.md#dispose) or the garbage collector.

## Properties

### IsHandedOver

```csharp
public bool IsHandedOver { get; }
```

Whether it has been handed over to Physics 3D, or let go of: either way it is no longer the caller's to hand.

## Methods

### Prepare

```csharp
public static MeshShape3D Prepare(in MeshData data, bool hull = false)
```

The shape of `data`'s triangles, worked out now, on this thread - and its hull too, where `hull` says so. Any thread, as many at once as there are threads.

**Parameters**

- `data`: The mesh's corners and triangles, as [`World.CreateMesh`](abyss.core.world.md#createmesh) takes them; its normals and texture coordinates play no part.
- `hull`: Whether its hull is worked out too, for a collider that is Convex, a trigger, or on a Dynamic body.

**Exceptions**

- `ArgumentException`: The data is not whole triples, names a corner it does not have, or its triangles make no shape.

### Dispose

```csharp
public void Dispose()
```

Lets go of it, where it was never handed over.
