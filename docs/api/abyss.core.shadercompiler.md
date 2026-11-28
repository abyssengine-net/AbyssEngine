# ShaderCompiler

Class in `Abyss.Core`, from `Abyss.Core`.

A game's shaders and Bevy's shader library as they were when it was made, ready to compile variants of the game's shaders to SPIR-V from.

```csharp
public sealed class ShaderCompiler : IDisposable
```

## Remarks

**Made where the world is, used anywhere** - on a thread of its own, say, while the editor draws - but by one thread at a time. See [`World.ShaderCompiler`](abyss.core.world.md#shadercompiler).

## Methods

### VariantsFor

```csharp
public static IReadOnlyList<string> VariantsFor(ShaderTarget target, string variant)
```

The variants `target` asks a shader for where the GPU a variant was collected on asked for `variant`, worked out by rule rather than collected, as the editor draws on no phone and no browser: for a desktop, itself and what a GPU with no binding arrays asks for instead; for a phone, those and each without MSAA, as a phone's cameras draw unless the game says; for WebGL2 and WebGPU, what a browser asks for.

**Parameters**

- `target`: What it is compiled for.
- `variant`: Its switches, as [`DrawnVariant.Variant`](abyss.core.drawnvariant.md#variant) has them.

**Exceptions**

- `AbyssException`: A word of it is not a switch.

### Stamp

```csharp
public string Stamp(string path)
```

What a shader's variants are compiled from, as one hash: this compiler, the GPU, Bevy's library, the shader's file and every file of the game's it imports. A variant compiled under another stamp is out of date.

**Parameters**

- `path`: The shader, relative to the `shaders` folder.

**Exceptions**

- `AbyssException`: No file in the folder has that path.

### Compile

```csharp
public CompiledShader Compile(string path, string variant, string artifact)
```

Compiles one variant of a shader into a SPIR-V file, and says how big it is.

**Parameters**

- `path`: The shader, relative to the `shaders` folder.
- `variant`: Its switches, as [`DrawnVariant.Variant`](abyss.core.drawnvariant.md#variant) has them.
- `artifact`: Where to write it, its whole path; its folder is made.

**Exceptions**

- `AbyssException`: The shader is not in the folder, has a mistake - said with its file, line and column - or the file cannot be written.

### Dispose

```csharp
public void Dispose()
```
