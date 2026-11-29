# EngineAbout

Record in `Abyss.Core`, from `Abyss.Core`.

What the editor's Help \> About says of the engine a world runs; see [`World.About`](abyss.core.world.md#about).

```csharp
public record EngineAbout
```

## Constructors

### EngineAbout

```csharp
public EngineAbout(string Bevy, string? Adapter, string? Backend)
```

What the editor's Help \> About says of the engine a world runs; see [`World.About`](abyss.core.world.md#about).

**Parameters**

- `Bevy`: The version of Bevy the engine is built on: `0.20.1`.
- `Adapter`: The graphics adapter its renderer chose, or null for a world that draws nothing.
- `Backend`: The graphics API it draws through - Vulkan, DirectX 12, Metal, OpenGL - or null.

## Properties

### Bevy

```csharp
public string Bevy { get; init; }
```

The version of Bevy the engine is built on: `0.20.1`.

### Adapter

```csharp
public string? Adapter { get; init; }
```

The graphics adapter its renderer chose, or null for a world that draws nothing.

### Backend

```csharp
public string? Backend { get; init; }
```

The graphics API it draws through - Vulkan, DirectX 12, Metal, OpenGL - or null.
