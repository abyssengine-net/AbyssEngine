# StandardTextures

Enum in `Abyss.Core`, from `Abyss.Core`.

Texture slots of Bevy's own surface, the standard material, any of them together: those a [`MaterialSpec`](abyss.core.materialspec.md) lays by a mesh's second UV set.

```csharp
public enum StandardTextures : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | None of them. |
| `Color` | 1 | Its color texture. |
| `Emissive` | 2 | Its emissive texture. |
| `MetallicRoughness` | 4 | Its metallic-roughness texture. |
| `Normal` | 8 | Its normal map. |
| `Occlusion` | 16 | Its occlusion texture. |
