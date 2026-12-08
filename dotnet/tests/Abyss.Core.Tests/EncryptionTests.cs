using System.Text;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's data encrypted and decrypted: read back as it was, refused where it was changed or the
/// key is another, and the keys a secret makes the same in every version.
/// </summary>
public sealed class EncryptionTests
{
    private static readonly EncryptionKey Key = EncryptionKey.FromSecret("Prism's own secret");

    /// <summary>Data of any length, none included, comes back as it was, <see cref="Encryption.Overhead"/> bytes longer encrypted; text too.</summary>
    [Fact]
    public void DataComesBackAsItWas()
    {
        foreach (int length in (int[])[0, 1, 100, 70_000])
        {
            byte[] data = Enumerable.Range(0, length).Select(at => (byte)(at * 7 % 251)).ToArray();
            byte[] encrypted = Encryption.Encrypt(data, Key);
            Assert.Equal(length + Encryption.Overhead, encrypted.Length);
            Assert.Equal(data, Encryption.Decrypt(encrypted, Key));
            Assert.True(Encryption.TryDecrypt(encrypted, Key, out byte[]? again));
            Assert.Equal(data, again);
        }

        byte[] save = Encryption.EncryptText("{\"gold\":120,\"level\":7}", Key);
        Assert.DoesNotContain("gold", Encoding.UTF8.GetString(save), StringComparison.Ordinal);
        Assert.Equal("{\"gold\":120,\"level\":7}", Encryption.DecryptText(save, Key));
        Assert.NotEqual(save, Encryption.EncryptText("{\"gold\":120,\"level\":7}", Key));
    }

    /// <summary>A byte changed, data cut short and another key are refused: false from TryDecrypt, an exception from Decrypt.</summary>
    [Fact]
    public void DataChangedOrOfAnotherKeyIsRefused()
    {
        byte[] encrypted = Encryption.EncryptText("gold: 120", Key);
        byte[] changed = (byte[])encrypted.Clone();
        changed[^3] ^= 1;

        foreach ((byte[] data, EncryptionKey key) in (IEnumerable<(byte[], EncryptionKey)>)[
            (changed, Key),
            (encrypted[..^1], Key),
            (encrypted, EncryptionKey.FromSecret("another secret")),
            ([], Key)])
        {
            Assert.False(Encryption.TryDecrypt(data, key, out byte[]? none));
            Assert.Null(none);
            Assert.Throws<InvalidDataException>(() => Encryption.Decrypt(data, key));
        }
    }

    /// <summary>
    /// A secret makes the same key on every platform and in every version - a save kept by a game
    /// still opens after it moves to a newer engine - and another secret makes another; an empty one
    /// is refused.
    /// </summary>
    [Fact]
    public void ASecretMakesTheSameKeyInEveryVersion()
    {
        Assert.Equal("6bfe09f9d8fb33d4b638219d6b919af408a6a70d81f9bd295dc58795a9858410", Convert.ToHexStringLower(Key.ToArray()));
        Assert.Equal(Key.ToArray(), EncryptionKey.FromSecret("Prism's own secret").ToArray());
        Assert.NotEqual(Key.ToArray(), EncryptionKey.FromSecret("Prism's own secret ").ToArray());
        Assert.Throws<ArgumentException>(() => EncryptionKey.FromSecret(string.Empty));
    }

    /// <summary>What the engine's first format wrote is read: the engine's own sample, decrypted through the game's API.</summary>
    [Fact]
    public void WhatTheFirstFormatWroteIsRead()
    {
        EncryptionKey key = EncryptionKey.FromBytes(Enumerable.Range(0, EncryptionKey.Length).Select(at => (byte)at).ToArray());
        byte[] kept = Convert.FromHexString(
            "01404142434445464748494a4b4c4d4e4f505152535455565795197611a685597bee90e29ecde545e6fa"
            + "df8da27a2b20ee4a579237646557bec88a4d7d6a9d9d5f5904d21b4ab1ea70");
        Assert.Equal("A save made by the first format.", Encryption.DecryptText(kept, key));
    }

    /// <summary>A key drawn at random is new each time and kept by its bytes; a key of the wrong length is refused.</summary>
    [Fact]
    public void AKeyIsDrawnAtRandomAndKeptByItsBytes()
    {
        EncryptionKey first = EncryptionKey.Generate();
        Assert.Equal(EncryptionKey.Length, first.ToArray().Length);
        Assert.NotEqual(first.ToArray(), EncryptionKey.Generate().ToArray());

        EncryptionKey kept = EncryptionKey.FromBytes(first.ToArray());
        Assert.Equal("kept", Encryption.DecryptText(Encryption.EncryptText("kept", first), kept));
        Assert.Throws<ArgumentException>(() => EncryptionKey.FromBytes(new byte[31]));
    }

    /// <summary>
    /// Into a place of the caller's, with nothing made: as many bytes as each length says, a place too
    /// short or overlapping what is read refused, and what is refused written as zeros.
    /// </summary>
    [Fact]
    public void DataIsEncryptedIntoAPlaceOfTheCallers()
    {
        byte[] data = Encoding.UTF8.GetBytes("level 7");
        byte[] encrypted = new byte[64];
        int length = Encryption.Encrypt(data, encrypted, Key);
        Assert.Equal(Encryption.EncryptedLength(data.Length), length);

        byte[] decrypted = new byte[16];
        Assert.True(Encryption.TryDecrypt(encrypted.AsSpan(0, length), decrypted, Key, out int written));
        Assert.Equal(Encryption.DecryptedLength(length), written);
        Assert.Equal(data, decrypted[..written]);

        encrypted[5] ^= 1;
        decrypted.AsSpan().Fill(0xff);
        Assert.False(Encryption.TryDecrypt(encrypted.AsSpan(0, length), decrypted, Key, out written));
        Assert.Equal(0, written);
        Assert.All(decrypted[..data.Length], value => Assert.Equal(0, value));

        Assert.Throws<ArgumentException>(() => Encryption.Encrypt(data, new byte[length - 1], Key));
        byte[] both = new byte[128];
        Assert.Throws<ArgumentException>(() => Encryption.Encrypt(both.AsSpan(0, 10), both.AsSpan(5), Key));
    }
}
