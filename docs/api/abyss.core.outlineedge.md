# OutlineEdge

Struct in `Abyss.Core`, from `Abyss.Core`.

One edge of an outline, on the screen.

```csharp
public readonly struct OutlineEdge
```

## Remarks

Laid out as `abyss_core::gizmo::OutlineEdge` is, 28 bytes.

## Properties

### Child

```csharp
public bool Child { get; }
```

Whether it is an edge of what is under what is picked, rather than of what is picked.

## Fields

### From

```csharp
public readonly Vector2 From
```

Where it starts, from the view's top-left corner, down being down, in the lens's units.

### To

```csharp
public readonly Vector2 To
```

Where it ends.

### Outward

```csharp
public readonly Vector2 Outward
```

Which way is out of the shape it goes round, of length one.
