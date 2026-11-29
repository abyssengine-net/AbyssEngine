# SceneId

Record struct in `Abyss.Core`, from `Abyss.Core`.

A scene: the entity that represents everything one load built, or one script made.

```csharp
public readonly record struct SceneId
```

## Remarks

A scene is an entity, named after its file, which it knows, and the world lists every scene ([`World.Scenes`](abyss.core.world.md#scenes)). Each entity in it records its scene, and the engine builds the scene's member list from that, so an entity a system spawns into the scene is in it and one that despawns is not, with no list to maintain. A child is always in its parent's scene; see [`CommandBuffer.MoveToScene`](abyss.core.commandbuffer.md#movetoscene).

It is never written to a file: an entity id means nothing outside the run that made it, so a saved scene omits it and a load makes a new one.

## Constructors

### SceneId

```csharp
public SceneId(ulong Value)
```

A scene: the entity that represents everything one load built, or one script made.

**Parameters**

- `Value`: The scene's entity.

A scene is an entity, named after its file, which it knows, and the world lists every scene ([`World.Scenes`](abyss.core.world.md#scenes)). Each entity in it records its scene, and the engine builds the scene's member list from that, so an entity a system spawns into the scene is in it and one that despawns is not, with no list to maintain. A child is always in its parent's scene; see [`CommandBuffer.MoveToScene`](abyss.core.commandbuffer.md#movetoscene).

It is never written to a file: an entity id means nothing outside the run that made it, so a saved scene omits it and a load makes a new one.

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

The scene's entity.

### None

```csharp
public static SceneId None { get; }
```

No scene: what an entity in none is in.
