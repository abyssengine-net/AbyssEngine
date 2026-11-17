# RootMotionParts

Record struct in `Abyss.Core`, from `Abyss.Core`.

What a clip's root motion takes out of its root bone and gives its animator's entity; each part off stays in the clip, on the bone.

```csharp
public readonly record struct RootMotionParts
```

## Constructors

### RootMotionParts

```csharp
public RootMotionParts(bool Moves, bool Turns, bool Height)
```

What a clip's root motion takes out of its root bone and gives its animator's entity; each part off stays in the clip, on the bone.

**Parameters**

- `Moves`: Its travel along the ground.
- `Turns`: Its turning about the up axis.
- `Height`: Its rising and falling.

## Properties

### Moves

```csharp
public bool Moves { get; init; }
```

Its travel along the ground.

### Turns

```csharp
public bool Turns { get; init; }
```

Its turning about the up axis.

### Height

```csharp
public bool Height { get; init; }
```

Its rising and falling.

### Any

```csharp
public bool Any { get; }
```

Whether it takes anything out.
