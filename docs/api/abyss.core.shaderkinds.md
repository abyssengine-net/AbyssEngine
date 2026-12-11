# ShaderKinds

Class in `Abyss.Core`, from `Abyss.Core`.

What a shader's text says it draws, read as the engine reads it.

```csharp
public static class ShaderKinds
```

## Methods

### Of

```csharp
public static ShaderKind Of(string source)
```

What the shader `source` draws: a UI element where it imports [`ShaderKinds.UiInput`](abyss.core.shaderkinds.md#uiinput) outside a comment, a text where it imports [`ShaderKinds.TextInput`](abyss.core.shaderkinds.md#textinput), a sprite where it imports [`ShaderKinds.SpriteInput`](abyss.core.shaderkinds.md#spriteinput), a mesh otherwise.

**Parameters**

- `source`

## Constants

### UiInput

```csharp
public const string UiInput = "bevy_ui_render::ui_vertex_output"
```

What a UI element's shader imports, and a mesh's does not.

### SpriteInput

```csharp
public const string SpriteInput = "bevy_sprite_render::mesh2d::vertex_output"
```

What a sprite's shader imports, and a mesh's does not.

### TextInput

```csharp
public const string TextInput = "abyss::text"
```

What a text's shader imports, and no other does.
