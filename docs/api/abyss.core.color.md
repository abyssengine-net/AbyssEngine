# Color

Struct in `Abyss.Core`, from `Abyss.Core`.

A color as a screen shows it and a person picks it: red, green and blue in sRGB from 0 to 1, `#FF8000` as (1, 0.5, 0), and alpha last, 1 opaque. Past 1 is an HDR color's light. Every color the engine takes or gives is one.

```csharp
public struct Color
```

## Remarks

A component's [`Color`](abyss.core.color.md) field is shown in the Inspector as a swatch that opens the color picker; [`ColorUsageAttribute`](abyss.core.colorusageattribute.md) says whether its alpha is picked and whether it is HDR.

## Constructors

### Color

```csharp
public Color(float r, float g, float b, float a = 1)
```

A color of red, green and blue in sRGB from 0 to 1, and alpha, opaque unless said.

**Parameters**

- `r`
- `g`
- `b`
- `a`

## Properties

### White

```csharp
public static Color White { get; }
```

Opaque white.

### Black

```csharp
public static Color Black { get; }
```

Opaque black.

### Transparent

```csharp
public static Color Transparent { get; }
```

Black with no alpha: nothing shows.

## Methods

### Hex

```csharp
public static Color Hex(string hex)
```

The color a hex code writes: `#RGB`, `#RGBA`, `#RRGGBB` or `#RRGGBBAA`, the `#` optional, as a paint program or a stylesheet writes it.

**Parameters**

- `hex`

**Exceptions**

- `FormatException`: `hex` is none of those.

### ToLinear

```csharp
public readonly Vector4 ToLinear()
```

Its red, green and blue as light adds them up, linear, alpha unchanged: what a shader's own color values hold. Bevy's conversion, so the engine reaches the same numbers.

### FromLinear

```csharp
public static Color FromLinear(Vector4 linear)
```

The color whose linear red, green and blue are `linear`'s X, Y and Z, its W alpha.

**Parameters**

- `linear`

### Equals

```csharp
public readonly bool Equals(Color other)
```

**Parameters**

- `other`

### Equals

```csharp
public override readonly bool Equals(object? obj)
```

**Parameters**

- `obj`

### GetHashCode

```csharp
public override readonly int GetHashCode()
```

### ToString

```csharp
public override readonly string ToString()
```

Its four numbers, red first: `(1, 0.5, 0, 1)`.

## Operators

### operator ==

```csharp
public static bool operator ==(Color left, Color right)
```

Whether the two are the same color, number for number.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(Color left, Color right)
```

Whether the two differ in any number.

**Parameters**

- `left`
- `right`

## Fields

### R

```csharp
public float R
```

Red, sRGB, 0 to 1.

### G

```csharp
public float G
```

Green, sRGB, 0 to 1.

### B

```csharp
public float B
```

Blue, sRGB, 0 to 1.

### A

```csharp
public float A
```

Alpha: 0 see-through, 1 opaque.
