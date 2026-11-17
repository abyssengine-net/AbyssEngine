# HeardInput

Record struct in `Abyss.Core`, from `Abyss.Core`.

What [`World.ListenForInput`](abyss.core.world.md#listenforinput) heard first: a key, mouse button, gamepad button or stick's direction.

```csharp
public readonly record struct HeardInput
```

## Constructors

### HeardInput

```csharp
public HeardInput(HeardKind Kind, uint Number, int Sign)
```

What [`World.ListenForInput`](abyss.core.world.md#listenforinput) heard first: a key, mouse button, gamepad button or stick's direction.

**Parameters**

- `Kind`: Which of them.
- `Number`: The key's, button's or axis's number; a mouse button's bit.
- `Sign`: For a stick, which way it was pushed: one or negative one.

## Properties

### Kind

```csharp
public HeardKind Kind { get; init; }
```

Which of them.

### Number

```csharp
public uint Number { get; init; }
```

The key's, button's or axis's number; a mouse button's bit.

### Sign

```csharp
public int Sign { get; init; }
```

For a stick, which way it was pushed: one or negative one.

## Methods

### ToSource

```csharp
public BindingSource ToSource(ActionType type)
```

What a binding of an action of `type` reads for it: the key or button; a stick pushed, for a vector, as the whole stick, and otherwise as its one axis.

**Parameters**

- `type`
