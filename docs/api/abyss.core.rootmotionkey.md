# RootMotionKey

Record struct in `Abyss.Core`, from `Abyss.Core`.

One key of a clip's root motion: a time on the clip, how far the root has travelled by then, and how far it has turned.

```csharp
public readonly record struct RootMotionKey
```

## Constructors

### RootMotionKey

```csharp
public RootMotionKey(float Time, Vector3 Move, float Turn)
```

One key of a clip's root motion: a time on the clip, how far the root has travelled by then, and how far it has turned.

**Parameters**

- `Time`: Seconds from the clip's start.
- `Move`: How far the root has travelled since the clip's start, in the animator's space as it stood then.
- `Turn`: How far it has turned about the up axis since then, in radians, going on past a whole turn.

## Properties

### Time

```csharp
public float Time { get; init; }
```

Seconds from the clip's start.

### Move

```csharp
public Vector3 Move { get; init; }
```

How far the root has travelled since the clip's start, in the animator's space as it stood then.

### Turn

```csharp
public float Turn { get; init; }
```

How far it has turned about the up axis since then, in radians, going on past a whole turn.
