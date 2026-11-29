# MaterialFiles

Class in `Abyss.Core`, from `Abyss.Core`.

A material as a file of its own: a `.mat` in a game's assets, which says what shader the material runs and what its values are.

```csharp
public static class MaterialFiles
```

## Remarks

It is loaded like any material, by [`World.LoadMaterial`](abyss.core.world.md#loadmaterial) with its path under the asset root, and known by that path from then on: a scene names the file, and loading it twice gives one material. It is JSON, read as soon as it is requested:

```csharp
{
  "abyssMaterial": 1,
  "ids": { "base_texture": "6d33cf113bfc4cd183855291b38be3c0", "shader": "b612f1ee9f5e49a0b04e2e28e9f37485" },
  "shader": "shaders/glow.wesl",
  "textures": { "base_texture": "textures/stone.png" },
  "values": { "glow_color": [1, 0.55, 0.15, 1], "speed": 2 }
}
```

`shader` is `standard`, Bevy's own surface, whose values are a [`MaterialSpec`](abyss.core.materialspec.md)'s fields by their engine names (`base_color`, `perceptual_roughness`), or a file in the game's `shaders` folder, whose values use the shader's names. Values the file omits start at the shader's defaults, and values the shader does not take are kept, so switching to another shader and back restores them.

Each file it names is also named by identity, under `ids`, so a moved or renamed image or shader is still found: the engine looks the identity up in the world's index ([`World.UseAssetIndex`](abyss.core.world.md#useassetindex)) and falls back to the path when the identity is unknown.

## Methods

### Is

```csharp
public static bool Is(string path)
```

Whether a path names a material file, by its extension.

**Parameters**

- `path`

### ShaderOf

```csharp
public static (string? Path, AssetGuid Id) ShaderOf(string json)
```

The shader a material file's text says it runs, by its path in the game's folder - `shaders/glow.wesl` - and its identity where the file gives one; a null path for Bevy's own surface, and for text that is no material file.

**Parameters**

- `json`

## Constants

### Extension

```csharp
public const string Extension = ".mat"
```

The extension a material file has.

### Standard

```csharp
public const string Standard = "standard"
```

What a material file's `shader` says for Bevy's own surface.

### Version

```csharp
public const int Version = 1
```

The version of a material file this build writes; it reads this and every one before it.

### New

```csharp
public const string New = "{\n  \"abyssMaterial\": 1,\n  \"shader\": \"standard\"\n}\n"
```

What a new material file says: Bevy's own surface, as it starts - white.
