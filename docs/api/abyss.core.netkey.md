# NetKey

Class in `Abyss.Core`, from `Abyss.Core`.

A server's key for connect tokens: [`NetKey.Length`](abyss.core.netkey.md#length) secret bytes that a server is given and the game's backend keeps, with which the backend makes each player it lets in a [`NetToken`](abyss.core.nettoken.md).

```csharp
public sealed class NetKey
```

## Remarks

A server given a key ([`GameNetwork.Serve`](abyss.core.gamenetwork.md#serve), [`GameNetwork.Host`](abyss.core.gamenetwork.md#host)) takes only players with a token made with it. Keep it out of the game a player has: whoever has the key lets in whoever they like. A token made with the key lets a player into any server that has it, so give each server its own key where a player must join only the one they were sent to.

## Methods

### Generate

```csharp
public static NetKey Generate()
```

A new key, its bytes drawn at random from the platform.

**Exceptions**

- `AbyssException`: The platform gives no random bytes.

### FromBytes

```csharp
public static NetKey FromBytes(ReadOnlySpan<byte> bytes)
```

The key of `bytes`, [`NetKey.Length`](abyss.core.netkey.md#length) of them: one kept from [`NetKey.Generate`](abyss.core.netkey.md#generate).

**Parameters**

- `bytes`

**Exceptions**

- `ArgumentException`: There are not [`NetKey.Length`](abyss.core.netkey.md#length) bytes.

### ToArray

```csharp
public byte[] ToArray()
```

A copy of the key's bytes, to keep and give [`FromBytes`](abyss.core.netkey.md#frombytes) later.

### ToString

```csharp
public override string ToString()
```

What it is, never its bytes: a key written in a log is a key anybody could use.

## Constants

### Length

```csharp
public const int Length = 32
```

How long a key is, in bytes.
