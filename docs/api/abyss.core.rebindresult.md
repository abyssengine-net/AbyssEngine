# RebindResult

Record in `Abyss.Core`, from `Abyss.Core`.

What [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind) did.

```csharp
public record RebindResult
```

## Constructors

### RebindResult

```csharp
public RebindResult(BindingSource Source, BindingSource Previous, IReadOnlyList<InputAction> Clashes)
```

What [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind) did.

**Parameters**

- `Source`: What the binding reads now.
- `Previous`: What it read before.
- `Clashes`: The other actions of its map the player has on `Source` too, which the game may move or tell them of.

## Properties

### Source

```csharp
public BindingSource Source { get; init; }
```

What the binding reads now.

### Previous

```csharp
public BindingSource Previous { get; init; }
```

What it read before.

### Clashes

```csharp
public IReadOnlyList<InputAction> Clashes { get; init; }
```

The other actions of its map the player has on `Source` too, which the game may move or tell them of.
