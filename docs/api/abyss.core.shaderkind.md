# ShaderKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What a shader draws: a mesh's surface, a UI element, a sprite or a UI text's letters.

```csharp
public enum ShaderKind
```

## Remarks

Each takes different inputs - Bevy's `VertexOutput`, its `UiVertexOutput`, its 2D meshes' `VertexOutput` and the engine's `TextVertexOutput` - so a shader of one drawn as another draws magenta. A shader is a UI element's, a sprite's or a text's where it imports what it is given; see [`ShaderKinds.Of`](abyss.core.shaderkinds.md#of).

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Mesh` | 0 | A mesh's surface. |
| `Ui` | 1 | A UI element. |
| `Sprite` | 2 | A sprite, its values and textures from binding 20, past the sprite's own. |
| `Text` | 3 | A UI text's letters, given to the text as its material. |
