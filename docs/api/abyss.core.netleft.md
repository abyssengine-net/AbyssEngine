# NetLeft

Record struct in `Abyss.Core`, from `Abyss.Core`.

A player who left a server this frame, and why.

```csharp
public readonly record struct NetLeft
```

## Constructors

### NetLeft

```csharp
public NetLeft(NetPlayer Player, NetLeaveReason Reason)
```

A player who left a server this frame, and why.

**Parameters**

- `Player`: Who.
- `Reason`: Why.

## Properties

### Player

```csharp
public NetPlayer Player { get; init; }
```

Who.

### Reason

```csharp
public NetLeaveReason Reason { get; init; }
```

Why.
