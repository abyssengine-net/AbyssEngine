# NetToken

Class in `Abyss.Core`, from `Abyss.Core`.

A connect token: what lets a player join a server that takes only the players the game's backend lets in. The backend makes it ([`Create`](abyss.core.nettoken.md#create)) and hands it to the player, who joins with it ([`GameNetwork.Join`](abyss.core.gamenetwork.md#join)).

```csharp
public sealed class NetToken
```

## Remarks

Part of a token is sealed with the server's [`NetKey`](abyss.core.netkey.md), so only a server with the key reads it and nobody changes it unseen: the player's account and the backend's data, which the server reads as the player joins ([`NetServer.AccountOf`](abyss.core.netserver.md#accountof), [`NetServer.TokenDataOf`](abyss.core.netserver.md#tokendataof)), and the keys the connection is encrypted with. A token is good until it [`NetToken.Expires`](abyss.core.nettoken.md#expires), and for one seat: once it took one, it is spent until then, though its player leaves.

A backend written in another language makes tokens as the manual's Multiplayer pages describe them, with any XChaCha20-Poly1305.

## Properties

### Expires

```csharp
public DateTimeOffset Expires { get; }
```

When it stops letting a player in: a server refuses it from then on.

## Methods

### Create

```csharp
public static NetToken Create(NetKey key, TimeSpan lifetime, ulong account = 0, ReadOnlySpan<byte> data = null)
```

Makes a token for a server with `key`, letting in the player whose `account` the backend names, carrying `data` to the server, good for `lifetime` from now.

**Parameters**

- `key`: The server's key.
- `lifetime`: How long it lets the player in: long enough for the player to have it and join, and for the server's clock to differ from this one's; a minute, say.
- `account`: The backend's number for the player, which the server reads as it joins; 0 for none.
- `data`: What else the server is to know of the player: a team, a match, a name; [`NetToken.MaxData`](abyss.core.nettoken.md#maxdata) bytes at most.

**Exceptions**

- `ArgumentOutOfRangeException`: A lifetime not more than nothing.
- `ArgumentException`: More than [`NetToken.MaxData`](abyss.core.nettoken.md#maxdata) bytes of data.
- `AbyssException`: The platform gives no random bytes.

### FromBytes

```csharp
public static NetToken FromBytes(ReadOnlySpan<byte> bytes)
```

The token of `bytes`, as a backend handed them to the player.

**Parameters**

- `bytes`

**Exceptions**

- `FormatException`: They are no token: of another length or format.

### ToArray

```csharp
public byte[] ToArray()
```

A copy of the token's bytes, to hand the player and give [`FromBytes`](abyss.core.nettoken.md#frombytes) there.

### ToString

```csharp
public override string ToString()
```

What it is and when it expires, never its bytes: a token written in a log is a seat anybody could take.

## Constants

### Length

```csharp
public const int Length = 446
```

How long a token is, in bytes.

### MaxData

```csharp
public const int MaxData = 256
```

The most bytes of the backend's own a token carries to the server.
