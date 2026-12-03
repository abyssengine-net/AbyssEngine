# ShaderLayout

Record in `Abyss.Core`, from `Abyss.Core`.

What a shader takes: its values, and the names of its textures.

```csharp
public record ShaderLayout
```

## Remarks

Read out of the shader's own file - the struct at its material binding 0, and the textures at bindings 1, 3, 5 and 7; in a sprite's shader 20, and 21, 23, 25 and 27 - so a script sets a value by the name the shader gave it, and nothing declares the shader's values twice. See [`World.LoadShader`](abyss.core.world.md#loadshader).

## Constructors

### ShaderLayout

```csharp
public ShaderLayout(IReadOnlyList<ShaderValue> Values, IReadOnlyList<string?> Textures, int Size, ShaderKind Draws = Mesh)
```

What a shader takes: its values, and the names of its textures.

**Parameters**

- `Values`: Its values, in the order its struct declares them.
- `Textures`: The texture at each of the four slots, or null where it has none.
- `Size`: How many bytes its values take, at most 256.
- `Draws`: What it draws: a mesh's surface, a UI element or a sprite.

Read out of the shader's own file - the struct at its material binding 0, and the textures at bindings 1, 3, 5 and 7; in a sprite's shader 20, and 21, 23, 25 and 27 - so a script sets a value by the name the shader gave it, and nothing declares the shader's values twice. See [`World.LoadShader`](abyss.core.world.md#loadshader).

## Properties

### Values

```csharp
public IReadOnlyList<ShaderValue> Values { get; init; }
```

Its values, in the order its struct declares them.

### Textures

```csharp
public IReadOnlyList<string?> Textures { get; init; }
```

The texture at each of the four slots, or null where it has none.

### Size

```csharp
public int Size { get; init; }
```

How many bytes its values take, at most 256.

### Draws

```csharp
public ShaderKind Draws { get; init; }
```

What it draws: a mesh's surface, a UI element or a sprite.

## Methods

### Value

```csharp
public ShaderValue? Value(string name)
```

The value called `name`, or null if the shader takes none.

**Parameters**

- `name`
