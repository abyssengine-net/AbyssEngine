# ImportedImageInfo

Record in `Abyss.Core`, from `Abyss.Core`.

What the editor keeps of an image an importer made, beside it in the cache: its size, the settings it was imported with, and what a sprite draws of it - what the world is told, the Inspector shows and a build packs it with.

```csharp
public record ImportedImageInfo
```

## Constructors

### ImportedImageInfo

```csharp
public ImportedImageInfo(int Width, int Height, ImportSettings Settings, SpriteSheet Sheet, ImportedTexture? Made = null)
```

What the editor keeps of an image an importer made, beside it in the cache: its size, the settings it was imported with, and what a sprite draws of it - what the world is told, the Inspector shows and a build packs it with.

**Parameters**

- `Width`: How many pixels across.
- `Height`: How many down.
- `Settings`: How it was imported.
- `Sheet`: Its Pixels Per Unit and its slices.
- `Made`: What its import for this computer's GPUs made - its size, mipmaps and format - which its preview says; null where it was not kept.

## Properties

### Width

```csharp
public int Width { get; init; }
```

How many pixels across.

### Height

```csharp
public int Height { get; init; }
```

How many down.

### Settings

```csharp
public ImportSettings Settings { get; init; }
```

How it was imported.

### Sheet

```csharp
public SpriteSheet Sheet { get; init; }
```

Its Pixels Per Unit and its slices.

### Made

```csharp
public ImportedTexture? Made { get; init; }
```

What its import for this computer's GPUs made - its size, mipmaps and format - which its preview says; null where it was not kept.

### SheetJson

```csharp
public string SheetJson { get; }
```

What the world is told of it as a sprite: what [`World.UseSpriteSheet`](abyss.core.world.md#usespritesheet) takes.

## Methods

### ToJson

```csharp
public string ToJson()
```

It as JSON, as [`ImportedImageInfo.Read`](abyss.core.importedimageinfo.md#read) reads it.

### Read

```csharp
public static ImportedImageInfo? Read(string json, string path)
```

What [`ImportedImageInfo.ToJson`](abyss.core.importedimageinfo.md#tojson) wrote, or null where `json` is not that.

**Parameters**

- `json`: The JSON.
- `path`: The image's path, `art/hero.ase#Sheet`, which what is said of its slices names.
