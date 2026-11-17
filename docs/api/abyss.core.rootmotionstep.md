# RootMotionStep

Record struct in `Abyss.Core`, from `Abyss.Core`.

How far root motion moves an entity: its travel and its turning about its up axis. An animator's own ([`World.RootMotionOf`](abyss.core.world.md#rootmotionof)) is in its own space as it stood; one given to an entity that takes it ([`World.TakeRootMotion`](abyss.core.world.md#takerootmotion)) is in the world.

```csharp
public readonly record struct RootMotionStep
```

## Constructors

### RootMotionStep

```csharp
public RootMotionStep(Vector3 Moved, float Turned)
```

How far root motion moves an entity: its travel and its turning about its up axis. An animator's own ([`World.RootMotionOf`](abyss.core.world.md#rootmotionof)) is in its own space as it stood; one given to an entity that takes it ([`World.TakeRootMotion`](abyss.core.world.md#takerootmotion)) is in the world.

**Parameters**

- `Moved`: How far it travels.
- `Turned`: How far it turns about its up axis, in radians, to the left for more than none.

## Properties

### Moved

```csharp
public Vector3 Moved { get; init; }
```

How far it travels.

### Turned

```csharp
public float Turned { get; init; }
```

How far it turns about its up axis, in radians, to the left for more than none.

### None

```csharp
public static RootMotionStep None { get; }
```

No motion at all.

### Any

```csharp
public bool Any { get; }
```

Whether it moves or turns at all.
