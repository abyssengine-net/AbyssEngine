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

Records instantiating a prefab and returns its top entity: at `position` with `rotation`, relative to `parent` when given, at the prefab's scale.

**Parameters**

- `prefab`: A prefab loaded or loading, and not released.
- `position`: Its position, relative to its parent if it has one.
- `rotation`: Its rotation, relative to its parent if it has one.
- `parent`: Its parent; zero for none.
- `scene`: The scene it belongs to and is unloaded with; [`SceneId.None`](abyss.core.sceneid.md#none) for none.

**Exceptions**

- `InvalidOperationException`: The prefab was released or never loaded, or the system did not declare [`StructuralAccess.AndInstantiate`](abyss.core.structuralaccess.md#andinstantiate).

It is built when the buffer applies, at its place in the recording, so later commands find it. A prefab still loading is built once loaded, and commands on the top entity before then are skipped. The instance holds the prefab until built, so releasing the prefab at once is safe. See [`World.LoadPrefab`](abyss.core.world.md#loadprefab).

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
public AnimationAction Play(ulong entity, ClipId clip, float fade = 0, bool? loop = null, string? layer = null, int priority = 0)
```

Records playing a clip on an animator, and returns the action it plays as: faded in from what it was playing over `fade` seconds, or cut to at once for zero; looping or once as `loop` says, or as the clip's own Loop setting says for null.

**Parameters**

- `entity`: The animator.
- `clip`: The clip.
- `fade`: The fade-in time in seconds; zero or more.
- `loop`: Whether it loops; null for the clip's setting.
- `layer`: The controller layer it plays on, by name; null for the first.
- `priority`: Its priority: a clip playing on its layer is replaced only by one of equal or higher priority.

**Exceptions**

- `ArgumentOutOfRangeException`: The fade is negative or not a number.

Playing what is already playing continues it, so a system may record it every frame. A removed animator is skipped, and one that does not exist yet (a prefab instance made this frame) plays it once it does. Under a controller it plays on `layer` at `priority` ([`World.Play`](abyss.core.world.md#play)). The action is [`ActionState.Unknown`](abyss.core.actionstate.md) to [`World.StateOf`](abyss.core.world.md#stateof-1) until the buffer applies, and a flow waits for it with `Ended`. Needs [`StructuralAccess.AndAnimate`](abyss.core.structuralaccess.md#andanimate).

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

Discards everything recorded without applying it, releasing reserved entity ids, though Bevy 0.20.1 does not reuse them (`command::release` in the Rust core).

### Tween\<T\>

```csharp
public void Tween<T>(MaterialId material, ShaderParameter<T> value, T to, float seconds, Ease ease = OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null) where T : unmanaged
```

Records starting a tween of a material's value as [`World.Tween`](abyss.core.world.md#tweent) does, once the buffer is applied. A material gone by then is skipped, and a tween the engine refuses, a value the material does not have, is said in the log. Needs [`StructuralAccess.AndAnimate`](abyss.core.structuralaccess.md#andanimate).

**Type parameters**

- `T`

**Parameters**

- `material`: The material whose value it moves.
- `value`: The value, by its key.
- `to`: Where it goes.
- `seconds`: How long one way takes; 0 goes there at once.
- `ease`: How it eases.
- `delay`: How long it waits before it starts, in seconds.
- `loops`: How many times it goes, each way of a ping-pong one; [`Loops.Forever`](abyss.core.loops.md#forever) on and on.
- `pingPong`: Whether every other time it goes back, from where it went to where it came from.
- `unscaled`: Whether it moves by the real clock, on while the game is paused or slowed.
- `from`: Where it starts; null for what the material holds once its delay is over.

**Exceptions**

- `ArgumentOutOfRangeException`: The seconds or the delay are less than 0 or not numbers, or the loops less than 0.
- `NotSupportedException`: The value is a matrix, which a tween does not move.

The material itself changes, for everything drawn with it: to tween one entity's alone, give it a copy first with [`World.CopyMaterial`](abyss.core.world.md#copymaterial). A value of a game's shader is named by the key the build writes for it, `Shaders.Glow.Speed`; one of Bevy's own surface by `Shaders.Standard`'s. A whole number moves through the numbers between and is rounded.

A new tween of the same value of the same material takes the place of the one running; the same tween asked for again goes on as it was. Played in the editor, Stop puts the material back as it was: see [`SnapshotForPlay`](abyss.core.world.md#snapshotforplay). From a system, [`CommandBuffer.Tween`](abyss.core.commandbuffer.md#tweent).

```csharp
world.Tween(glow, Shaders.Glow.Speed, to: 6f, seconds: 0.5f);
world.Tween(coin, Shaders.Standard.Color, to: Color.Hex("#FFCC00"), seconds: 0.3f);
```

### Tween\<T\>

```csharp
public void Tween<T>(ulong entity, Field<T> field, T to, float seconds, Ease ease = OutQuad, float delay = 0, int loops = 1, bool pingPong = false, bool unscaled = false, T? from = null) where T : unmanaged
```

Records starting a tween as [`World.Tween`](abyss.core.world.md#tweent-1) does, once the buffer is applied: what a system starts one with. An entity gone by then is skipped, and a tween the engine refuses, a field the entity does not carry, is said in the log. Needs [`StructuralAccess.AndAnimate`](abyss.core.structuralaccess.md#andanimate).

**Type parameters**

- `T`

**Parameters**

- `entity`: The entity whose field it moves.
- `field`: The field, as `Fields` names it.
- `to`: Where it goes.
- `seconds`: How long one way takes; 0 goes there at once.
- `ease`: How it eases.
- `delay`: How long it waits before it starts, in seconds.
- `loops`: How many times it goes, each way of a ping-pong one; [`Loops.Forever`](abyss.core.loops.md#forever) on and on.
- `pingPong`: Whether every other time it goes back, from where it went to where it came from.
- `unscaled`: Whether it moves by the real clock, on while the game is paused or slowed.
- `from`: Where it starts; null for where the field is once its delay is over.

**Exceptions**

- `ArgumentOutOfRangeException`: The seconds or the delay are less than 0 or not numbers, or the loops less than 0.

A tween is data on the entity, which goes with it; it moves after the clips, and after a UI document's style sheets, so it holds the field while it runs, and what it wrote stays once it ends. What it leaves of a UI element's style stays over the element's stylesheets, as a style a page's script sets, through a hover or a class that restyles it, until [`UiElement.ClearStyle`](abyss.core.uielement.md#clearstylet) gives it back. A new tween of the same field takes the place of the one running, from where that one left it; the same tween asked for again, as a game asking every frame does, goes on as it was, so asking again changes nothing and makes nothing.

Not from a system, whose frame may be running: there, [`CommandBuffer.Tween`](abyss.core.commandbuffer.md#tweent-1). A flow waits for one with [`GameCode.Tween`](abyss.core.gamecode.md#tweent-1).

```csharp
world.Tween(door, Fields.Transform.Translation, to: open, seconds: 0.4f, ease: Ease.OutCubic);
world.Tween(coin, Fields.Sprite.Color, to: Color.Transparent, seconds: 0.3f);
```
