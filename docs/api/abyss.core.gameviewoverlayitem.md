# GameViewOverlayItem

Record in `Abyss.Core`, from `Abyss.Core`.

A drawing a plugin gave the editor's Game view; see [`Schedule.GameViewOverlay`](abyss.core.schedule.md#gameviewoverlay).

```csharp
public record GameViewOverlayItem
```

## Constructors

### GameViewOverlayItem

```csharp
public GameViewOverlayItem(Type? Plugin, GameViewDraw Draw)
```

A drawing a plugin gave the editor's Game view; see [`Schedule.GameViewOverlay`](abyss.core.schedule.md#gameviewoverlay).

**Parameters**

- `Plugin`: The plugin that gave it, or null for none.
- `Draw`: What it draws.

## Properties

### Plugin

```csharp
public Type? Plugin { get; init; }
```

The plugin that gave it, or null for none.

### Draw

```csharp
public GameViewDraw Draw { get; init; }
```

What it draws.
