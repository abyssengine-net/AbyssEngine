# Encryption

Class in `Abyss.Core`, from `Abyss.Core`.

Encrypts a game's data so a player can neither read it nor change it unseen - a save, a file of its own - and decrypts it: the same on every platform, a browser's too.

```csharp
public static class Encryption
```

## Remarks

XChaCha20-Poly1305: what is encrypted is signed, so data changed by a byte, cut short or decrypted with another key is refused ([`TryDecrypt`](abyss.core.encryption.md#trydecrypt) says false, [`Decrypt`](abyss.core.encryption.md#decrypt) throws), never read as nonsense. The same data encrypts differently each time.

Data encrypted is [`Encryption.Overhead`](abyss.core.encryption.md#overhead) bytes longer than the data, and is read by every later version of the engine.

## Methods

### EncryptedLength

```csharp
public static int EncryptedLength(int length)
```

How long `length` bytes are encrypted.

**Parameters**

- `length`

### DecryptedLength

```csharp
public static int DecryptedLength(int length)
```

How long data `length` bytes long encrypted is decrypted; none for what is shorter than [`Encryption.Overhead`](abyss.core.encryption.md#overhead).

**Parameters**

- `length`

### Encrypt

```csharp
public static byte[] Encrypt(ReadOnlySpan<byte> data, EncryptionKey key)
```

`data` encrypted with `key`.

**Parameters**

- `data`
- `key`

**Exceptions**

- `AbyssException`: The platform gives no random bytes.

### Encrypt

```csharp
public static int Encrypt(ReadOnlySpan<byte> data, Span<byte> destination, EncryptionKey key)
```

Encrypts `data` with `key` into the start of `destination`: how many bytes it wrote, [`Encryption.EncryptedLength`](abyss.core.encryption.md#encryptedlength).

**Parameters**

- `data`
- `destination`
- `key`

**Exceptions**

- `ArgumentException`: `destination` is shorter, or overlaps `data`.
- `AbyssException`: The platform gives no random bytes.

### EncryptText

```csharp
public static byte[] EncryptText(string text, EncryptionKey key)
```

`text` as UTF-8, encrypted with `key`.

**Parameters**

- `text`
- `key`

**Exceptions**

- `AbyssException`: The platform gives no random bytes.

### Decrypt

```csharp
public static byte[] Decrypt(ReadOnlySpan<byte> encrypted, EncryptionKey key)
```

`encrypted`, written by [`Encrypt`](abyss.core.encryption.md#encrypt), decrypted with `key`.

**Parameters**

- `encrypted`
- `key`

**Exceptions**

- `InvalidDataException`: It is not what was encrypted with this key: another key's, changed, or cut short.

### DecryptText

```csharp
public static string DecryptText(ReadOnlySpan<byte> encrypted, EncryptionKey key)
```

`encrypted`, written by [`Encryption.EncryptText`](abyss.core.encryption.md#encrypttext), decrypted with `key` as UTF-8 text.

**Parameters**

- `encrypted`
- `key`

**Exceptions**

- `InvalidDataException`: It is not what was encrypted with this key: another key's, changed, or cut short.

### TryDecrypt

```csharp
public static bool TryDecrypt(ReadOnlySpan<byte> encrypted, EncryptionKey key, out byte[]? data)
```

Decrypts `encrypted` with `key`: whether it was encrypted with it and left as it was, and the data where it was.

**Parameters**

- `encrypted`
- `key`
- `data`

### TryDecrypt

```csharp
public static bool TryDecrypt(ReadOnlySpan<byte> encrypted, Span<byte> destination, EncryptionKey key, out int written)
```

Decrypts `encrypted` with `key` into the start of `destination`: whether it was encrypted with it and left as it was, and how many bytes it wrote, [`Encryption.DecryptedLength`](abyss.core.encryption.md#decryptedlength). Where it was not, what it wrote is zeroed.

**Parameters**

- `encrypted`
- `destination`
- `key`
- `written`

**Exceptions**

- `ArgumentException`: `destination` is shorter, or overlaps `encrypted`.

## Constants

### Overhead

```csharp
public const int Overhead = 41
```

How many bytes data encrypted is longer than the data.
