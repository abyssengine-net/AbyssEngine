# EncryptionKey

Class in `Abyss.Core`, from `Abyss.Core`.

A key data is encrypted and decrypted with: [`EncryptionKey.Length`](abyss.core.encryptionkey.md#length) bytes, made from a secret of the game's ([`EncryptionKey.FromSecret`](abyss.core.encryptionkey.md#fromsecret)), drawn at random ([`EncryptionKey.Generate`](abyss.core.encryptionkey.md#generate)) or given whole ([`FromBytes`](abyss.core.encryptionkey.md#frombytes)).

```csharp
public sealed class EncryptionKey
```

## Remarks

A key kept in a game's code is read by anyone who takes the game apart: it stops a player opening or editing a save, not someone set on breaking it.

## Methods

### FromSecret

```csharp
public static EncryptionKey FromSecret(string secret)
```

The key made from `secret`, a text of the game's own: the same text the same key, on every platform.

**Parameters**

- `secret`

**Exceptions**

- `ArgumentException`: The secret is empty.

### FromBytes

```csharp
public static EncryptionKey FromBytes(ReadOnlySpan<byte> bytes)
```

The key of `bytes`, [`EncryptionKey.Length`](abyss.core.encryptionkey.md#length) of them: one kept from [`EncryptionKey.Generate`](abyss.core.encryptionkey.md#generate).

**Parameters**

- `bytes`

**Exceptions**

- `ArgumentException`: There are not [`EncryptionKey.Length`](abyss.core.encryptionkey.md#length) bytes.

### Generate

```csharp
public static EncryptionKey Generate()
```

A new key, its bytes drawn at random from the platform, in a browser from the page's crypto.

**Exceptions**

- `AbyssException`: The platform gives no random bytes.

### ToArray

```csharp
public byte[] ToArray()
```

A copy of the key's bytes, to keep and give [`FromBytes`](abyss.core.encryptionkey.md#frombytes) later.

## Constants

### Length

```csharp
public const int Length = 32
```

How long a key is, in bytes.
