# IconLayers

Record in `Abyss.Core`, from `Abyss.Core`.

A game's icon in layers on a platform that cuts it to a shape of its own: macOS, which puts it on its rounded plate; Android, whose launcher masks it to its own shape; and iOS, which rounds the corners of a square that it fills. A [`IconLayers.Background`](abyss.core.iconlayers.md#background) image, or a [`IconLayers.BackgroundColor`](abyss.core.iconlayers.md#backgroundcolor); a [`IconLayers.Foreground`](abyss.core.iconlayers.md#foreground) over it; and on Android a [`IconLayers.Monochrome`](abyss.core.iconlayers.md#monochrome) layer, which a themed launcher tints. Each image is a whole layer, as each platform's own tools make them, a foreground keeping its own margin.

```csharp
public record IconLayers
```

## Remarks

Until any layer is set, the platform's icon is the game's Default Icon filling its shape: the background, with nothing over it ([`IconLayers.For`](abyss.core.iconlayers.md#for)).

## Constructors

### IconLayers

```csharp
public IconLayers(SettingsImage? Background, string? BackgroundColor, SettingsImage? Foreground, SettingsImage? Monochrome = null)
```

A game's icon in layers on a platform that cuts it to a shape of its own: macOS, which puts it on its rounded plate; Android, whose launcher masks it to its own shape; and iOS, which rounds the corners of a square that it fills. A [`IconLayers.Background`](abyss.core.iconlayers.md#background) image, or a [`IconLayers.BackgroundColor`](abyss.core.iconlayers.md#backgroundcolor); a [`IconLayers.Foreground`](abyss.core.iconlayers.md#foreground) over it; and on Android a [`IconLayers.Monochrome`](abyss.core.iconlayers.md#monochrome) layer, which a themed launcher tints. Each image is a whole layer, as each platform's own tools make them, a foreground keeping its own margin.

**Parameters**

- `Background`: The image under the rest, filling the shape; null for [`IconLayers.BackgroundColor`](abyss.core.iconlayers.md#backgroundcolor).
- `BackgroundColor`: The color under the rest where there is no image, `#rrggbb`; null for white.
- `Foreground`: The image over the background; null for none.
- `Monochrome`: Android's layer a themed launcher tints, its alpha alone read; null for none.

Until any layer is set, the platform's icon is the game's Default Icon filling its shape: the background, with nothing over it ([`IconLayers.For`](abyss.core.iconlayers.md#for)).

## Properties

### Background

```csharp
public SettingsImage? Background { get; init; }
```

The image under the rest, filling the shape; null for [`IconLayers.BackgroundColor`](abyss.core.iconlayers.md#backgroundcolor).

### BackgroundColor

```csharp
public string? BackgroundColor { get; init; }
```

The color under the rest where there is no image, `#rrggbb`; null for white.

### Foreground

```csharp
public SettingsImage? Foreground { get; init; }
```

The image over the background; null for none.

### Monochrome

```csharp
public SettingsImage? Monochrome { get; init; }
```

Android's layer a themed launcher tints, its alpha alone read; null for none.

### None

```csharp
public static IconLayers None { get; }
```

No layer set.

### SaysNothing

```csharp
public bool SaysNothing { get; }
```

Whether no layer is set, so the platform's icon is the Default Icon.

### ColorValue

```csharp
public uint ColorValue { get; }
```

The background color as `0xRRGGBBAA`, opaque: [`IconLayers.BackgroundColor`](abyss.core.iconlayers.md#backgroundcolor), or white.

## Methods

### For

```csharp
public IconLayers? For(SettingsImage? icon, out bool inset)
```

The layers a platform's icon is made of: these where any is set; otherwise the Default Icon as the background, filling the shape, with nothing over it; none with no Default Icon either.

**Parameters**

- `icon`: The game's Default Icon; null for none.
- `inset`: Whether the Default Icon is the background as it stands in for layers, which Android shows the middle of.

### Parse

```csharp
public static uint? Parse(string? color)
```

A color as `#rrggbb` says it, `0xRRGGBBAA` and opaque; null for one that is not.

**Parameters**

- `color`

## Constants

### DefaultColor

```csharp
public const string DefaultColor = "#ffffff"
```

The color under the rest where nothing says one.
