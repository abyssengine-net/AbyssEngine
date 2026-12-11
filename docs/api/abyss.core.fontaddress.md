# FontAddress

Class in `Abyss.Core`, from `Abyss.Core`.

A font's key, which [`UiElement.SetFont`](abyss.core.uielement.md#setfont) takes: a `.ttf`'s or an `.otf`'s, or the file's an importer made a font of, a bitmap font's `.fnt`.

```csharp
public class FontAddress : AssetKey
```

## Constructors

### FontAddress

```csharp
public FontAddress(string address, string? id = null)
```

A key for the asset at `address`, of the identity `id`.

**Parameters**

- `address`: What it is loaded by: `scenes/moons.scene`, `fox#Walk`.
- `id`: Its identity, as its sidecar writes it; null for none, when it is found by its address alone.

## Methods

### FromId

```csharp
public static FontAddress FromId(AssetGuid id)
```

The key of the file of the identity `id`: one saved, made again.

**Parameters**

- `id`

**Exceptions**

- `ArgumentException`: The identity is none.
