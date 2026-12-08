using System.Diagnostics.CodeAnalysis;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A key data is encrypted and decrypted with: <see cref="Length"/> bytes, made from a secret of the
/// game's (<see cref="FromSecret"/>), drawn at random (<see cref="Generate"/>) or given whole
/// (<see cref="FromBytes"/>).
/// </summary>
/// <remarks>
/// A key kept in a game's code is read by anyone who takes the game apart: it stops a player opening
/// or editing a save, not someone set on breaking it.
/// </remarks>
public sealed class EncryptionKey
{
    /// <summary>How long a key is, in bytes.</summary>
    public const int Length = 32;

    /// <summary>What a secret is read after, so its key is none another use of the same text would make.</summary>
    private static readonly byte[] Label = "AbyssEngine.EncryptionKey\0"u8.ToArray();

    private readonly byte[] _bytes;

    private EncryptionKey(byte[] bytes) => _bytes = bytes;

    /// <summary>The key's bytes, read by the engine as they are.</summary>
    internal ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>The key made from <paramref name="secret"/>, a text of the game's own: the same text the same key, on every platform.</summary>
    /// <exception cref="ArgumentException">The secret is empty.</exception>
    public static EncryptionKey FromSecret(string secret)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);

        byte[] text = Encoding.UTF8.GetBytes(secret);
        byte[] labeled = new byte[Label.Length + text.Length];
        Label.CopyTo(labeled, 0);
        text.CopyTo(labeled, Label.Length);
        return new EncryptionKey(Digests.Sha256(labeled));
    }

    /// <summary>The key of <paramref name="bytes"/>, <see cref="Length"/> of them: one kept from <see cref="Generate"/>.</summary>
    /// <exception cref="ArgumentException">There are not <see cref="Length"/> bytes.</exception>
    public static EncryptionKey FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length)
        {
            throw new ArgumentException($"A key is {Length} bytes long, not {bytes.Length}.", nameof(bytes));
        }

        return new EncryptionKey(bytes.ToArray());
    }

    /// <summary>A new key, its bytes drawn at random from the platform, in a browser from the page's crypto.</summary>
    /// <exception cref="AbyssException">The platform gives no random bytes.</exception>
    public static unsafe EncryptionKey Generate()
    {
        byte[] bytes = new byte[Length];
        fixed (byte* pointer = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_random_fill(pointer, Length));
        }

        return new EncryptionKey(bytes);
    }

    /// <summary>A copy of the key's bytes, to keep and give <see cref="FromBytes"/> later.</summary>
    public byte[] ToArray() => (byte[])_bytes.Clone();
}

/// <summary>
/// Encrypts a game's data so a player can neither read it nor change it unseen - a save, a file of
/// its own - and decrypts it: the same on every platform, a browser's too.
/// </summary>
/// <remarks>
/// <para>
/// XChaCha20-Poly1305: what is encrypted is signed, so data changed by a byte, cut short or decrypted
/// with another key is refused (<see cref="TryDecrypt(ReadOnlySpan{byte}, EncryptionKey, out byte[])"/>
/// says false, <see cref="Decrypt(ReadOnlySpan{byte}, EncryptionKey)"/> throws), never read as nonsense.
/// The same data encrypts differently each time.
/// </para>
/// <para>
/// Data encrypted is <see cref="Overhead"/> bytes longer than the data, and is read by every later
/// version of the engine.
/// </para>
/// </remarks>
public static unsafe class Encryption
{
    /// <summary>How many bytes data encrypted is longer than the data.</summary>
    public const int Overhead = 41;

    /// <summary>How long <paramref name="length"/> bytes are encrypted.</summary>
    public static int EncryptedLength(int length) => checked(length + Overhead);

    /// <summary>How long data <paramref name="length"/> bytes long encrypted is decrypted; none for what is shorter than <see cref="Overhead"/>.</summary>
    public static int DecryptedLength(int length) => Math.Max(0, length - Overhead);

    /// <summary><paramref name="data"/> encrypted with <paramref name="key"/>.</summary>
    /// <exception cref="AbyssException">The platform gives no random bytes.</exception>
    public static byte[] Encrypt(ReadOnlySpan<byte> data, EncryptionKey key)
    {
        byte[] encrypted = new byte[EncryptedLength(data.Length)];
        Encrypt(data, encrypted, key);
        return encrypted;
    }

    /// <summary>Encrypts <paramref name="data"/> with <paramref name="key"/> into the start of <paramref name="destination"/>: how many bytes it wrote, <see cref="EncryptedLength"/>.</summary>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter, or overlaps <paramref name="data"/>.</exception>
    /// <exception cref="AbyssException">The platform gives no random bytes.</exception>
    public static int Encrypt(ReadOnlySpan<byte> data, Span<byte> destination, EncryptionKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        int length = EncryptedLength(data.Length);
        Span<byte> output = Place(destination, length, data);
        fixed (byte* keyBytes = key.Bytes)
        fixed (byte* input = data)
        fixed (byte* written = output)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_encrypt(keyBytes, EncryptionKey.Length, input, (uint)data.Length, written, (uint)length));
        }

        return length;
    }

    /// <summary><paramref name="text"/> as UTF-8, encrypted with <paramref name="key"/>.</summary>
    /// <exception cref="AbyssException">The platform gives no random bytes.</exception>
    public static byte[] EncryptText(string text, EncryptionKey key)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Encrypt(Encoding.UTF8.GetBytes(text), key);
    }

    /// <summary><paramref name="encrypted"/>, written by <see cref="Encrypt(ReadOnlySpan{byte}, EncryptionKey)"/>, decrypted with <paramref name="key"/>.</summary>
    /// <exception cref="InvalidDataException">It is not what was encrypted with this key: another key's, changed, or cut short.</exception>
    public static byte[] Decrypt(ReadOnlySpan<byte> encrypted, EncryptionKey key) =>
        TryDecrypt(encrypted, key, out byte[]? data) ? data : throw Refused();

    /// <summary><paramref name="encrypted"/>, written by <see cref="EncryptText"/>, decrypted with <paramref name="key"/> as UTF-8 text.</summary>
    /// <exception cref="InvalidDataException">It is not what was encrypted with this key: another key's, changed, or cut short.</exception>
    public static string DecryptText(ReadOnlySpan<byte> encrypted, EncryptionKey key) => Encoding.UTF8.GetString(Decrypt(encrypted, key));

    /// <summary>Decrypts <paramref name="encrypted"/> with <paramref name="key"/>: whether it was encrypted with it and left as it was, and the data where it was.</summary>
    public static bool TryDecrypt(ReadOnlySpan<byte> encrypted, EncryptionKey key, [NotNullWhen(true)] out byte[]? data)
    {
        byte[] decrypted = new byte[DecryptedLength(encrypted.Length)];
        if (TryDecrypt(encrypted, decrypted, key, out _))
        {
            data = decrypted;
            return true;
        }

        data = null;
        return false;
    }

    /// <summary>
    /// Decrypts <paramref name="encrypted"/> with <paramref name="key"/> into the start of <paramref name="destination"/>: whether it was encrypted with it
    /// and left as it was, and how many bytes it wrote, <see cref="DecryptedLength"/>. Where it was not, what it wrote is zeroed.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter, or overlaps <paramref name="encrypted"/>.</exception>
    public static bool TryDecrypt(ReadOnlySpan<byte> encrypted, Span<byte> destination, EncryptionKey key, out int written)
    {
        ArgumentNullException.ThrowIfNull(key);
        int length = DecryptedLength(encrypted.Length);
        Span<byte> output = Place(destination, length, encrypted);
        uint opened;
        fixed (byte* keyBytes = key.Bytes)
        fixed (byte* input = encrypted)
        fixed (byte* place = output)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_decrypt(keyBytes, EncryptionKey.Length, input, (uint)encrypted.Length, place, (uint)length, &opened));
        }

        written = opened != 0 ? length : 0;
        return opened != 0;
    }

    /// <summary>The first <paramref name="length"/> bytes of <paramref name="destination"/>, which the engine writes while it reads <paramref name="source"/>.</summary>
    private static Span<byte> Place(Span<byte> destination, int length, ReadOnlySpan<byte> source)
    {
        if (destination.Length < length)
        {
            throw new ArgumentException($"{length} bytes are written, more than the destination's {destination.Length}.", nameof(destination));
        }

        Span<byte> output = destination[..length];
        if (output.Overlaps(source))
        {
            throw new ArgumentException("The destination overlaps what is read.", nameof(destination));
        }

        return output;
    }

    private static InvalidDataException Refused() =>
        new("It is not what was encrypted with this key: it was encrypted with another, changed, or cut short.");
}
