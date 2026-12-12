# Fields.BackdropFilter

Class in `Abyss.Core`, inside [Fields](abyss.core.fields.md), from `Abyss.Core`.

What a UI element does to the picture behind it: its backdrop filter.

```csharp
public static class Fields.BackdropFilter
```

## Properties

### Blur

```csharp
public static Field<float> Blur { get; }
```

How far the picture behind is blurred, in the interface's pixels, as far as a browser's `blur()` of the same length: 0 not at all.

### Saturation

```csharp
public static Field<float> Saturation { get; }
```

How colorful the picture behind is: 1 as it is, 0 gray.

### Brightness

```csharp
public static Field<float> Brightness { get; }
```

How bright the picture behind is: 1 as it is, less darker.

### Liquid

```csharp
public static Field<float> Liquid { get; }
```

How wide the rounded rim of liquid glass is, in the interface's pixels: 0 flat.
