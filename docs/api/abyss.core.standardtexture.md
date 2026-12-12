# StandardTexture

Enum in `Abyss.Core`, from `Abyss.Core`.

A texture slot of Bevy's own surface, the standard material, which an [`ImportedMaterial`](abyss.core.importedmaterial.md) of it fills.

```csharp
public enum StandardTexture
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Color` | 0 | The surface's color, which its color multiplies. |
| `Emissive` | 1 | What it gives off, which its emissive color multiplies. |
| `MetallicRoughness` | 2 | How metal (blue) and how rough (green) it is at each point. |
| `Normal` | 3 | Its normal map. |
| `Occlusion` | 4 | How much ambient light reaches each point (red). |
