# ModelCamera

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

A camera a model's node carries, in meters.

```csharp
public record ModelCamera
```

## Constructors

### ModelCamera

```csharp
public ModelCamera(float? FieldOfView, float Height, float Near, float Far)
```

A camera a model's node carries, in meters.

**Parameters**

- `FieldOfView`: The angle from the foot of its view to its head, in radians, for one seen in perspective; null for one seen orthographically.
- `Height`: How tall an orthographic one's view is.
- `Near`: The nearest it draws.
- `Far`: The farthest it draws.

## Properties

### FieldOfView

```csharp
public float? FieldOfView { get; init; }
```

The angle from the foot of its view to its head, in radians, for one seen in perspective; null for one seen orthographically.

### Height

```csharp
public float Height { get; init; }
```

How tall an orthographic one's view is.

### Near

```csharp
public float Near { get; init; }
```

The nearest it draws.

### Far

```csharp
public float Far { get; init; }
```

The farthest it draws.
