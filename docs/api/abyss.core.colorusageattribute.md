# ColorUsageAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Says how the Inspector picks a [`Color`](abyss.core.color.md) field: with or without its alpha, and whether it is an HDR color. A Color field without it shows as a swatch with its alpha and no intensity.

```csharp
public sealed class ColorUsageAttribute : Attribute
```

## Remarks

The Debug view still shows the numbers.

## Constructors

### ColorUsageAttribute

```csharp
public ColorUsageAttribute(bool showAlpha = true, bool hdr = false)
```

Says how the Inspector picks a [`Color`](abyss.core.color.md) field: with or without its alpha, and whether it is an HDR color. A Color field without it shows as a swatch with its alpha and no intensity.

**Parameters**

- `showAlpha`: Whether its alpha is shown and picked; true unless said not.
- `hdr`: Whether it is an HDR color, picked with an intensity past 1.

The Debug view still shows the numbers.

## Properties

### ShowAlpha

```csharp
public bool ShowAlpha { get; }
```

Whether its alpha is shown and picked.

### Hdr

```csharp
public bool Hdr { get; }
```

Whether it is an HDR color.
