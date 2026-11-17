# ShaderFiles

Class in `Abyss.Core`, from `Abyss.Core`.

A game's shader file, by its extension: `.wesl`, as Bevy 0.20's own shaders are written and a new one is made, or `.wgsl`, which is composed as WESL too, being WESL with no imports or switches.

```csharp
public static class ShaderFiles
```

## Properties

### Extensions

```csharp
public static IReadOnlyList<string> Extensions { get; }
```

The extensions a shader file has: [`ShaderFiles.Extension`](abyss.core.shaderfiles.md#extension), then plain WGSL's.

## Methods

### Is

```csharp
public static bool Is(string path)
```

Whether a path names a shader, by its extension.

**Parameters**

- `path`

## Constants

### Extension

```csharp
public const string Extension = ".wesl"
```

The extension a shader is made with.
