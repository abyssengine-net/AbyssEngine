# LayeredIcon

Class in `Abyss.Core`, from `Abyss.Core`.

A game's icon in layers made as a platform takes it; see [`IconLayers`](abyss.core.iconlayers.md).

```csharp
public static class LayeredIcon
```

## Properties

### AndroidSizes

```csharp
public static IReadOnlyList<(string Density, int Size)> AndroidSizes { get; }
```

The sizes an Android app's layers are written at, by density: 108 dp at each.

## Methods

### MacPng

```csharp
public static byte[] MacPng(string? background, uint color, string? foreground, int size)
```

A Mac app's icon `size` pixels square, as a PNG: the background and the foreground on Apple's plate, its shadow under it.

**Parameters**

- `background`: The background's image, its whole path; null for `color`.
- `color`: The background's color, `0xRRGGBBAA`, where there is no image.
- `foreground`: The foreground's image, its whole path; null for none.
- `size`: How many pixels square, 1 to 1024.

**Exceptions**

- `AbyssException`: An image cannot be read, or the size is none an icon has.

### MacPixels

```csharp
public static byte[] MacPixels(string? background, uint color, string? foreground, int size)
```

The same icon as [`LayeredIcon.MacPng`](abyss.core.layeredicon.md#macpng) makes, as its pixels, four bytes each: what the editor shows.

**Parameters**

- `background`
- `color`
- `foreground`
- `size`

**Exceptions**

- `AbyssException`: As [`LayeredIcon.MacPng`](abyss.core.layeredicon.md#macpng).

### MacLayerPng

```csharp
public static byte[] MacLayerPng(string path, int size, bool foreground)
```

One layer of a Mac app's icon of Apple's newer layers, `size` pixels square, as a PNG, for the Icon Composer file Xcode compiles for macOS 26's Liquid Glass: a background's image filling it, or a foreground's fitted in it, its shape kept, as [`LayeredIcon.MacPng`](abyss.core.layeredicon.md#macpng) puts each on the plate, whose whole the file's canvas is.

**Parameters**

- `path`
- `size`
- `foreground`

**Exceptions**

- `AbyssException`: The image cannot be read, or the size is none an icon has.

### IOSPng

```csharp
public static byte[] IOSPng(string? background, uint color, string? foreground, int size)
```

An iOS app's icon `size` pixels square, as a PNG: the background filling the square and the foreground over it, opaque, white where they leave it clear, as iOS cuts it to its own shape and takes no transparency in it.

**Parameters**

- `background`: The background's image, its whole path; null for `color`.
- `color`: The background's color, `0xRRGGBBAA`, where there is no image.
- `foreground`: The foreground's image, its whole path; null for none.
- `size`: How many pixels square, 1 to 1024.

**Exceptions**

- `AbyssException`: An image cannot be read, or the size is none an icon has.

### IOSPixels

```csharp
public static byte[] IOSPixels(string? background, uint color, string? foreground, int size)
```

The icon [`LayeredIcon.IOSPng`](abyss.core.layeredicon.md#iospng) makes as a home screen shows it, cut by its rounded shape, as its pixels, four bytes each: what the editor shows.

**Parameters**

- `background`
- `color`
- `foreground`
- `size`

**Exceptions**

- `AbyssException`: As [`LayeredIcon.IOSPng`](abyss.core.layeredicon.md#iospng).

### AndroidLayerPng

```csharp
public static byte[] AndroidLayerPng(string path, int size, bool inset)
```

One layer of an Android app's adaptive icon, `size` pixels square, as a PNG: the image filling it, or, `inset`, its middle 72 dp, which a launcher shows.

**Parameters**

- `path`
- `size`
- `inset`

**Exceptions**

- `AbyssException`: The image cannot be read, or the size is none an icon has.

### AndroidPixels

```csharp
public static byte[] AndroidPixels(string? background, uint color, bool inset, string? foreground, int size)
```

An Android app's adaptive icon as a launcher shows it, cut by a circle, as its pixels: what the editor shows.

**Parameters**

- `background`
- `color`
- `inset`
- `foreground`
- `size`

**Exceptions**

- `AbyssException`: An image cannot be read, or the size is none an icon has.

## Constants

### IOSSize

```csharp
public const int IOSSize = 1024
```

The size an iOS app's icon is made at, in pixels: the one image Xcode makes every size an iPhone and an iPad show from.
