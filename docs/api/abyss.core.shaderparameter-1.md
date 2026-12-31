# ShaderParameter\<T\>

Class in `Abyss.Core`, from `Abyss.Core`.

A value a game's shader takes, named by the build from the struct the shader's values are and typed by what it holds: `Shaders.Glow.Speed` is a `float`, `Shaders.Glow.GlowColor` a [`Color`](abyss.core.color.md). Set on a material running the shader with [`World.Set`](abyss.core.world.md#sett), so a value the shader does not take, or one of another type, is a build error.

```csharp
public sealed class ShaderParameter<T> where T : unmanaged
```

## Type parameters

- `T`: What it holds: a `float`, `int` or `uint`, a `Vector2`, `Vector3` or `Vector4` of floats, a [`Color`](abyss.core.color.md), or a `Matrix4x4`.

## Properties

### Name

```csharp
public string Name { get; }
```

What the shader calls it.

## Methods

### ToString

```csharp
public override string ToString()
```
