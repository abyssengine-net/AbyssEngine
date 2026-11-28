# Rebinding

Record struct in `Abyss.Core`, from `Abyss.Core`.

A player's own binding, in place of the game's: what [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind) puts there.

```csharp
public readonly record struct Rebinding
```

## Constructors

### Rebinding

```csharp
public Rebinding(ulong Binding, string? Part, BindingSource Source)
```

A player's own binding, in place of the game's: what [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind) puts there.

**Parameters**

- `Binding`: The identity of the game's binding it is in place of.
- `Part`: Which part of a composite - `up`, `negative` - or null for the whole binding.
- `Source`: What it reads.

## Properties

### Binding

```csharp
public ulong Binding { get; init; }
```

The identity of the game's binding it is in place of.

### Part

```csharp
public string? Part { get; init; }
```

Which part of a composite - `up`, `negative` - or null for the whole binding.

### Source

```csharp
public BindingSource Source { get; init; }
```

What it reads.
