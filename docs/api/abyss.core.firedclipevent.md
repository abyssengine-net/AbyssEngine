# FiredClipEvent

Record struct in `Abyss.Core`, from `Abyss.Core`.

One event a clip fired on an animator, before its struct is made of its fields.

```csharp
public readonly record struct FiredClipEvent
```

## Constructors

### FiredClipEvent

```csharp
public FiredClipEvent(ulong Animator, ClipId Clip, int Index, float Time, float Weight)
```

One event a clip fired on an animator, before its struct is made of its fields.

**Parameters**

- `Animator`: The animator: an entity with an `Animator`.
- `Clip`: The clip that fired it.
- `Index`: Which of the clip's events, in the order of their times; see [`World.EventsOf`](abyss.core.world.md#eventsof).
- `Time`: Its time on the clip, in seconds.
- `Weight`: How much of what is drawn the clip was: 1 alone.

## Properties

### Animator

```csharp
public ulong Animator { get; init; }
```

The animator: an entity with an `Animator`.

### Clip

```csharp
public ClipId Clip { get; init; }
```

The clip that fired it.

### Index

```csharp
public int Index { get; init; }
```

Which of the clip's events, in the order of their times; see [`World.EventsOf`](abyss.core.world.md#eventsof).

### Time

```csharp
public float Time { get; init; }
```

Its time on the clip, in seconds.

### Weight

```csharp
public float Weight { get; init; }
```

How much of what is drawn the clip was: 1 alone.
