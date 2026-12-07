# Fields.Transform

Class in `Abyss.Core`, inside [Fields](abyss.core.fields.md), from `Abyss.Core`.

Where an entity is, how it is turned, and how big it is.

```csharp
public static class Fields.Transform
```

## Properties

### Translation

```csharp
public static Field<Vector3> Translation { get; }
```

Where it is, from its parent's place.

### Rotation

```csharp
public static Field<Quaternion> Rotation { get; }
```

How it is turned, turned whole, the shorter way round.

### Scale

```csharp
public static Field<Vector3> Scale { get; }
```

How big it is, on each axis.
