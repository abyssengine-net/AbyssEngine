# ShaderKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What a shader draws: a mesh's surface, a UI element or a sprite.

```csharp
public enum ShaderKind
```

## Remarks

Each takes different inputs - Bevy's `VertexOutput`, its `UiVertexOutput` and its 2D meshes' `VertexOutput` - so a shader of one drawn as another draws magenta. A shader is a UI element's or a sprite's where it imports what Bevy gives one; see [`ShaderKinds.Of`](abyss.core.shaderkinds.md#of).

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Mesh` | 0 | A mesh's surface. |
| `Ui` | 1 | A UI element. |
| `Sprite` | 2 | A sprite, its values and textures from binding 20, past the sprite's own. |
