# NetPlayer

Record struct in `Abyss.Core`, from `Abyss.Core`.

A player, by the server's number for it: the same on the server and on every player's machine.

```csharp
public readonly record struct NetPlayer
```

## Constructors

### NetPlayer

```csharp
public NetPlayer(ulong Id)
```

A player, by the server's number for it: the same on the server and on every player's machine.

**Parameters**

- `Id`: The server's number for the player; 0 for none.

## Properties

### Id

```csharp
public ulong Id { get; init; }
```

The server's number for the player; 0 for none.

### None

```csharp
public static NetPlayer None { get; }
```

No player.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether it names no player.
