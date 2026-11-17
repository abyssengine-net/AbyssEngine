# Ray3D

Record struct in `Abyss.Core`, from `Abyss.Core`.

A ray in a 3D world: where it starts, and the way it goes, a unit long. What a camera sees along through a point of the screen ([`World.ScreenRay`](abyss.core.world.md#screenray)), to cast into a world's colliders for what is under the pointer.

```csharp
public readonly record struct Ray3D
```

## Constructors

### Ray3D

```csharp
public Ray3D(Vector3 Origin, Vector3 Direction)
```

A ray in a 3D world: where it starts, and the way it goes, a unit long. What a camera sees along through a point of the screen ([`World.ScreenRay`](abyss.core.world.md#screenray)), to cast into a world's colliders for what is under the pointer.

**Parameters**

- `Origin`: Where it starts.
- `Direction`: The way it goes, a unit long.

## Properties

### Origin

```csharp
public Vector3 Origin { get; init; }
```

Where it starts.

### Direction

```csharp
public Vector3 Direction { get; init; }
```

The way it goes, a unit long.

## Methods

### At

```csharp
public Vector3 At(float distance)
```

The point `distance` along it.

**Parameters**

- `distance`
