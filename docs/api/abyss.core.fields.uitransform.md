# Fields.UiTransform

Class in `Abyss.Core`, inside [Fields](abyss.core.fields.md), from `Abyss.Core`.

How a UI element is moved, scaled and turned once laid out, pushing nothing else.

```csharp
public static class Fields.UiTransform
```

## Properties

### Translation

```csharp
public static Field<Vector2> Translation { get; }
```

How far it is moved, in pixels.

### Scale

```csharp
public static Field<Vector2> Scale { get; }
```

How big it is drawn, on each axis.

### Rotation

```csharp
public static Field<float> Rotation { get; }
```

How far it is turned, in degrees.
