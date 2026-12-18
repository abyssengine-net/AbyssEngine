using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Abyss.Analytics.GameAnalytics;

/// <summary>
/// What GameAnalytics checks each request by: the Base64 of the HMAC-SHA256 of its body, keyed with
/// the game's secret key, in its <c>Authorization</c> header.
/// </summary>
/// <remarks>
/// .NET has no cryptography in a browser, where <c>System.Security.Cryptography</c> throws
/// <see cref="PlatformNotSupportedException"/> for hashing too; there the HMAC is computed by the
/// SHA-256 here, which follows FIPS 180-4, as RFC 2104 builds an HMAC of it.
/// </remarks>
internal static class GameAnalyticsSigning
{
    private const int BlockLength = 64;

    /// <summary>The <c>Authorization</c> header of <paramref name="body"/>, signed with <paramref name="secretKey"/>.</summary>
    /// <param name="body">The request's body, as it is sent.</param>
    /// <param name="secretKey">The game's secret key.</param>
    /// <param name="managed">Whether to compute it with the SHA-256 here, as in a browser.</param>
    internal static string Sign(ReadOnlySpan<byte> body, string secretKey, bool managed)
    {
        byte[] key = Encoding.UTF8.GetBytes(secretKey);
        return Convert.ToBase64String(managed ? Hmac(key, body) : HMACSHA256.HashData(key, body));
    }

    /// <summary>HMAC-SHA256 as RFC 2104 builds it, of the SHA-256 here.</summary>
    internal static byte[] Hmac(ReadOnlySpan<byte> key, ReadOnlySpan<byte> message)
    {
        Span<byte> block = stackalloc byte[BlockLength];
        block.Clear();
        if (key.Length > BlockLength)
        {
            Sha256(key).CopyTo(block);
        }
        else
        {
            key.CopyTo(block);
        }

        byte[] inner = new byte[BlockLength + message.Length];
        byte[] outer = new byte[BlockLength + 32];
        for (int i = 0; i < BlockLength; i++)
        {
            inner[i] = (byte)(block[i] ^ 0x36);
            outer[i] = (byte)(block[i] ^ 0x5c);
        }

        message.CopyTo(inner.AsSpan(BlockLength));
        Sha256(inner).CopyTo(outer, BlockLength);
        return Sha256(outer);
    }

    private static readonly uint[] Rounds =
    [
        0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
        0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
        0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
        0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
        0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
        0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
        0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
        0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
    ];

    /// <summary>SHA-256 as FIPS 180-4 sets it out.</summary>
    internal static byte[] Sha256(ReadOnlySpan<byte> data)
    {
        Span<uint> state = [0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19];

        // The message, then a one bit, zeros to 56 bytes into a block, and its length in bits.
        int blocks = (data.Length + 9 + 63) / 64;
        byte[] padded = new byte[blocks * 64];
        data.CopyTo(padded);
        padded[data.Length] = 0x80;
        BinaryPrimitives.WriteUInt64BigEndian(padded.AsSpan(padded.Length - 8), (ulong)data.Length * 8);

        Span<uint> words = stackalloc uint[64];
        for (int block = 0; block < blocks; block++)
        {
            ReadOnlySpan<byte> chunk = padded.AsSpan(block * 64, 64);
            for (int i = 0; i < 16; i++)
            {
                words[i] = BinaryPrimitives.ReadUInt32BigEndian(chunk[(i * 4)..]);
            }

            for (int i = 16; i < 64; i++)
            {
                uint s0 = BitOperations.RotateRight(words[i - 15], 7) ^ BitOperations.RotateRight(words[i - 15], 18) ^ (words[i - 15] >> 3);
                uint s1 = BitOperations.RotateRight(words[i - 2], 17) ^ BitOperations.RotateRight(words[i - 2], 19) ^ (words[i - 2] >> 10);
                words[i] = words[i - 16] + s0 + words[i - 7] + s1;
            }

            uint a = state[0], b = state[1], c = state[2], d = state[3], e = state[4], f = state[5], g = state[6], h = state[7];
            for (int i = 0; i < 64; i++)
            {
                uint s1 = BitOperations.RotateRight(e, 6) ^ BitOperations.RotateRight(e, 11) ^ BitOperations.RotateRight(e, 25);
                uint choice = (e & f) ^ (~e & g);
                uint first = h + s1 + choice + Rounds[i] + words[i];
                uint s0 = BitOperations.RotateRight(a, 2) ^ BitOperations.RotateRight(a, 13) ^ BitOperations.RotateRight(a, 22);
                uint majority = (a & b) ^ (a & c) ^ (b & c);
                uint second = s0 + majority;

                h = g;
                g = f;
                f = e;
                e = d + first;
                d = c;
                c = b;
                b = a;
                a = first + second;
            }

            state[0] += a;
            state[1] += b;
            state[2] += c;
            state[3] += d;
            state[4] += e;
            state[5] += f;
            state[6] += g;
            state[7] += h;
        }

        byte[] digest = new byte[32];
        for (int i = 0; i < 8; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(digest.AsSpan(i * 4), state[i]);
        }

        return digest;
    }
}
