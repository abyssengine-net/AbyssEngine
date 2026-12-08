# Encryption

`Encryption` encrypts bytes or text with a key, so a player can't read or edit what your game writes: a save file, a replay, a level they downloaded. Data changed by even one byte, or decrypted with another key, is refused rather than read as garbage. It works the same on every platform, including the browser.

## Encrypting a file

Make a key once, then encrypt what you write and decrypt what you read:

```csharp
static readonly EncryptionKey SaveKey = EncryptionKey.FromSecret("a secret of your game's");

void SaveGame(string path, byte[] save)
{
    File.WriteAllBytes(path, Encryption.Encrypt(save, SaveKey));
}

byte[]? LoadGame(string path)
{
    if (!File.Exists(path))
    {
        return null;
    }

    // False for a file that was edited, cut short or encrypted with another key.
    return Encryption.TryDecrypt(File.ReadAllBytes(path), SaveKey, out byte[]? save) ? save : null;
}
```

| Method | Description |
| --- | --- |
| `Encrypt`, `EncryptText` | Encrypts bytes or UTF-8 text. The same data encrypts differently each time. |
| `Decrypt`, `DecryptText` | Decrypts, and throws an `InvalidDataException` for data that was changed or encrypted with another key. |
| `TryDecrypt` | Decrypts, and says false instead of throwing. |

In a browser, files are kept between visits only in the player's folder, `world.Preferences.Folder`.

Encrypted data is 41 bytes longer than the data. Overloads that take a `Span<byte>` write into a buffer of yours and allocate nothing. Later versions of the engine decrypt what earlier ones encrypted, so files survive an engine update.

## Keys

| Method | Description |
| --- | --- |
| `EncryptionKey.FromSecret` | The key of a text: the same text always makes the same key, on every platform. |
| `EncryptionKey.Generate` | A new random key. |
| `EncryptionKey.FromBytes`, `ToArray` | A key kept as its 32 bytes. |

A key written in your game's code can be found by anyone who takes the game apart. Encryption stops players opening and editing your files, not a determined attacker. For a player's private settings, such as an account's sign-in, use [protected preferences](preferences.md#private-settings) instead: the platform keeps their key, not your code.

## In the Scripting API

- [Encryption](../../api/abyss.core.encryption.md): data encrypted and decrypted.
- [EncryptionKey](../../api/abyss.core.encryptionkey.md): the key it is encrypted with.

## See also

- [Player preferences](preferences.md)
