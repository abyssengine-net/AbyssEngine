using System.Security.Cryptography;
using System.Text;

namespace Abyss.Core.Tests;

/// <summary>
/// The SHA-256 a game in a browser works its identities out with gives what .NET's does, for every
/// length a message's padding treats differently: none, within a block, up to and across the end of
/// one, and many blocks.
/// </summary>
public sealed class DigestsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(55)]
    [InlineData(56)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(119)]
    [InlineData(120)]
    [InlineData(1000)]
    public void TheBrowsersSha256IsDotNets(int length)
    {
        byte[] message = new byte[length];
        for (int i = 0; i < length; i++)
        {
            message[i] = (byte)((i * 31) + 7);
        }

        Assert.Equal(SHA256.HashData(message), Digests.Managed(message));
    }

    [Fact]
    public void ItGivesTheStandardsOwnAnswer()
    {
        // FIPS 180-4's example: "abc".
        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            Convert.ToHexStringLower(Digests.Managed(Encoding.ASCII.GetBytes("abc"))));
    }
}
