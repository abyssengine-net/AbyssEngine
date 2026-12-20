# Fields.SplineFollower

Class in `Abyss.Core`, inside [Fields](abyss.core.fields.md), from `Abyss.Core`.

What moves an entity along a spline while the game plays.

```csharp
public static class Fields.SplineFollower
```

## Properties

### Speed

```csharp
public static Field<float> Speed { get; }
```

How fast it goes along the spline, in units a second.

### Distance

```csharp
public static Field<float> Distance { get; }
```

How far along the spline it is, in units from the first knot.
