# CommandBuffer

Class in `Abyss.Core`, from `Abyss.Core`.

Records entity creation and removal for the engine to apply at the end of the frame.

```csharp
public sealed class CommandBuffer
```

## Remarks

A spawn moves entities between tables and can reallocate columns under the spans systems iterate, so commands are recorded and applied when no chunk pointer is out. The buffer is managed memory crossing once a frame, not once a spawn; each system has its own, applied in schedule order.

## Properties

### Count

```csharp
public int Count { get; }
```

Number of commands recorded and not yet applied.

### IsEmpty

```csharp
public bool IsEmpty { get; }
```

Whether anything has been recorded.

## Methods

### Spawn

```csharp
public SpawnBatch Spawn(Archetype archetype, int count)
```

Records the creation of `count` entities, returning spans to fill with their initial values: one command, one payload. The spans point into the buffer, valid until its next recording.

**Parameters**

- `archetype`: The component set the new entities will carry.
- `count`: How many to create.

### Spawn

```csharp
public SpawnBatch Spawn(Archetype archetype, int count, SceneId scene)
```

Records the creation of `count` entities in a scene, there from the frame they appear and gone when it is unloaded; a scene unloaded before the buffer applies leaves them in none. The spans are [`CommandBuffer.Spawn`](abyss.core.commandbuffer.md#spawn)'s, valid until the next recording.

**Parameters**

- `archetype`: The component set the new entities will carry.
- `count`: How many to create.
- `scene`: The scene they are in; [`SceneId.None`](abyss.core.sceneid.md#none) for none.

### Instantiate

```csharp
public ulong Instantiate(PrefabId prefab, Vector3 position, Quaternion rotation, ulong parent = 0, SceneId scene = default)
```

Records an instance of a prefab, and gives the entity at its top: at `position` and turned by `rotation`, under `parent`, relative to it, when one is given; its scale the prefab's.

**Parameters**

- `prefab`: A prefab loaded, or loading, and not given back.
- `position`: Where the instance is, relative to its parent if it has one.
- `rotation`: How it is turned, relative to its parent if it has one.
- `parent`: What it is put under; zero for nothing.
- `scene`: The scene it is in, and goes with when it is unloaded; [`SceneId.None`](abyss.core.sceneid.md#none) for none.

**Exceptions**

- `InvalidOperationException`: The prefab was given back, or never loaded; or the system did not declare [`StructuralAccess.AndInstantiate`](abyss.core.structuralaccess.md#andinstantiate).

Built as the buffer applies, where it was recorded, so what is recorded after it finds it; a prefab still loading is built once loaded, what was said of the top before passed over. The instance holds the prefab until built, so letting go of it at once is safe. See [`World.LoadPrefab`](abyss.core.world.md#loadprefab).

### MoveToScene

```csharp
public void MoveToScene(ulong entity, SceneId scene)
```

Records putting one entity with no parent, and everything under it, in a scene. One with a parent is skipped, as a child is in its parent's scene; so are an entity gone and a scene unloaded by then.

**Parameters**

- `entity`
- `scene`

### MoveToScene

```csharp
public void MoveToScene(ReadOnlySpan<ulong> entities, SceneId scene)
```

Records putting several entities with no parent, and everything under each, in a scene.

**Parameters**

- `entities`
- `scene`

### LeaveScene

```csharp
public void LeaveScene(ulong entity)
```

Records taking one entity with no parent, and everything under it, out of every scene, so no unload takes it.

**Parameters**

- `entity`

### AddComponents

```csharp
public ComponentBatch AddComponents(Archetype archetype, ReadOnlySpan<ulong> entities)
```

Records giving `entities` the archetype's components, returning spans to fill with the values: one an entity carries is overwritten, an entity gone is skipped ([`CommandOutcome.Added`](abyss.core.commandoutcome.md#added)). The spans are a spawn's, valid until the next recording.

**Parameters**

- `archetype`: The components to give them.
- `entities`: The entities to change.

### RemoveComponents

```csharp
public void RemoveComponents(Archetype archetype, ulong entity)
```

Records taking the archetype's components away from one entity.

**Parameters**

- `archetype`
- `entity`

### RemoveComponents

```csharp
public void RemoveComponents(Archetype archetype, ReadOnlySpan<ulong> entities)
```

Records taking the archetype's components away from several entities; a component one lacks, or an entity gone, is ignored, as several systems decide things independently in a frame.

**Parameters**

- `archetype`
- `entities`

### SetList\<T\>

```csharp
public void SetList<T>(ulong entity, ListType<T> list, ReadOnlySpan<T> items) where T : unmanaged
```

Records giving `entity`'s list `items`, in place of what it holds: what an entity spawned with a list, which is empty, is filled with. An entity that has gone by the time the buffer is applied, or carries no such list, is skipped.

**Type parameters**

- `T`

**Parameters**

- `entity`
- `list`
- `items`

### SetName

```csharp
public void SetName(ulong entity, ReadOnlySpan<char> name)
```

Records naming `entity` `name`, or taking its name away for an empty one, as a name given in place would move the entity under the spans held. An entity gone is skipped. Needs [`StructuralAccess.AndSetName`](abyss.core.structuralaccess.md#andsetname).

**Parameters**

- `entity`
- `name`

### SetParent

```csharp
public void SetParent(ulong child, ulong parent)
```

Records making `child` a child of `parent`.

**Parameters**

- `child`
- `parent`

### SetParent

```csharp
public void SetParent(ReadOnlySpan<ulong> children, ReadOnlySpan<ulong> parents)
```

Records making each of `children` a child of the matching parent, whose transform Bevy's propagation composes onto the child's ([`World.RunBevyFrame`](abyss.core.world.md#runbevyframe)). A pair naming a parent or child gone is skipped whole.

**Parameters**

- `children`
- `parents`

**Exceptions**

- `ArgumentException`: The two spans are different lengths.

### SetMesh

```csharp
public void SetMesh(ulong entity, MeshId mesh, MaterialId material)
```

Records giving one entity a mesh and a material.

**Parameters**

- `entity`
- `mesh`
- `material`

### SetMesh

```csharp
public void SetMesh(ReadOnlySpan<ulong> entities, MeshId mesh, MaterialId material)
```

Records giving several entities the same mesh and material, the common case.

**Parameters**

- `entities`
- `mesh`
- `material`

### SetMesh

```csharp
public void SetMesh(ReadOnlySpan<ulong> entities, ReadOnlySpan<ulong> meshes, ReadOnlySpan<ulong> materials)
```

Records giving each entity its own mesh and material.

**Parameters**

- `entities`
- `meshes`
- `materials`

**Exceptions**

- `ArgumentException`: The three spans are not the same length.

Not an [`AddComponents`](abyss.core.commandbuffer.md#addcomponents): the components hold asset handles, so the engine makes them from the ids. An entity gone is skipped; an id naming no asset is an error. A material of `default` keeps the entity's and changes only its mesh; a mesh of `default` leaves an empty `Mesh3d`. The mesh brings a transform, which `Mesh3d` requires, at the origin where there was none.

### Play

```csharp
public void Play(ulong entity, ClipId clip, float fade = 0, bool? loop = null, string? layer = null, int priority = 0)
```

Records playing a clip on an animator: faded in from what it was playing over `fade` seconds, or cut to at once for zero; looping, or once, as `loop` says, or as the clip's own Loop setting says for null.

**Parameters**

- `entity`: The animator.
- `clip`: The clip.
- `fade`: How long it takes to come in, in seconds; zero or more.
- `loop`: Whether it loops; null for as the clip says.
- `layer`: The controller's layer it plays on, by its name; null for the first.
- `priority`: How much it matters: one playing on its layer is replaced only by one as high or higher.

**Exceptions**

- `ArgumentOutOfRangeException`: The fade is negative, or not a number.

Playing what already plays carries it on, so a system may record it every frame. An animator gone is skipped; one not one yet, a prefab's instance this frame, plays it once it is. Under a controller, on `layer` at `priority` ([`World.Play`](abyss.core.world.md#play)). Needs [`StructuralAccess.AndAnimate`](abyss.core.structuralaccess.md#andanimate).

### Stop

```csharp
public void Stop(ulong entity, string? layer = null)
```

Records stopping every clip an animator plays, at once; on one a controller runs, what code played on `layer`, or on every layer for null. See [`World.Stop`](abyss.core.world.md#stop).

**Parameters**

- `entity`: The animator.
- `layer`: The controller's layer whose action is stopped, by its name; null for every layer's.

A system records it once it declares [`StructuralAccess.AndAnimate`](abyss.core.structuralaccess.md#andanimate).

### SetLayerWeight

```csharp
public void SetLayerWeight(ulong entity, string layer, float weight, float fade = 0)
```

Records laying a layer of an animator a controller runs over the layers under it as much as `weight`, going there over `fade` seconds. See [`World.SetLayerWeight`](abyss.core.world.md#setlayerweight).

**Parameters**

- `entity`: The animator.
- `layer`: The layer, by its name.
- `weight`: How much of it is laid over: held to 0 to 1.
- `fade`: How long it takes to get there, in seconds; zero or more.

**Exceptions**

- `ArgumentOutOfRangeException`: The weight is not a number, or the fade is negative or not a number.

A system records it once it declares [`StructuralAccess.AndAnimate`](abyss.core.structuralaccess.md#andanimate).

### SetMaterial

```csharp
public void SetMaterial(ulong entity, MaterialId material)
```

Records giving one entity a material, keeping its mesh: what a copy of a material is for ([`World.CopyMaterial`](abyss.core.world.md#copymaterial)). An entity gone is skipped, an id naming no material is an error, and one released this frame is still given, as nothing goes before the frame's commands run.

**Parameters**

- `entity`
- `material`

### SetMaterial

```csharp
public void SetMaterial(ReadOnlySpan<ulong> entities, MaterialId material)
```

Records giving several entities the same material, keeping their meshes.

**Parameters**

- `entities`
- `material`

### ClearParent

```csharp
public void ClearParent(ulong child)
```

Records detaching one entity from its parent.

**Parameters**

- `child`

### ClearParent

```csharp
public void ClearParent(ReadOnlySpan<ulong> children)
```

Records detaching several entities from their parents.

**Parameters**

- `children`

An entity that has no parent is reached and left alone, which is not an error.

### Despawn

```csharp
public void Despawn(ulong entity)
```

Records the removal of one entity; one already gone, as another system decided the same, is ignored.

**Parameters**

- `entity`

### Despawn

```csharp
public void Despawn(ReadOnlySpan<ulong> entities)
```

Records the removal of several entities in one command.

**Parameters**

- `entities`

### Clear

```csharp
public void Clear()
```

Discards everything recorded without applying it, releasing reserved entity ids, though Bevy 0.19.1 does not reuse them (`command::release` in the Rust core).
