using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Abyss.Tooling;

/// <summary>
/// A key packages' archives are signed with, by its public half: the website's, which signs every
/// version as it is uploaded, so a file it gave is known to hold what the website keeps.
/// </summary>
public sealed class PackageSigner
{
    /// <summary>What the variable naming another key to trust is called: a website run for development, whose own key signs.</summary>
    public const string Variable = "ABYSS_PACKAGE_KEY";

    // The public halves of abyssengine.net's keys, as GET /api/v1/packages/signing-key gives them: an ECDSA P-256
    // key in AWS's key service, which it never leaves. dotnet/build/AbyssRestorePackages.cs carries the same
    // (SiteKeys), which TheBuildTrustsTheEditorsKeys holds equal.
    private static readonly string[] SiteKeys = ["MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEHYEkO80/dQITRdPQRg5M/ODjGHfJlR51EZqvxBknagbJISGG9gBu0YZVw2lCg0Maw/bRcNskss33hrpPEWFJcg=="];

    private readonly byte[] _publicKey;

    /// <summary>A key, by the name a signature by it is said with and its public half.</summary>
    /// <param name="name">Who signs with it, as it is shown: <c>abyssengine.net</c>.</param>
    /// <param name="publicKey">Its public half: an ECDSA P-256 key's SubjectPublicKeyInfo, in base64.</param>
    /// <exception cref="FormatException">It is no P-256 public key.</exception>
    public PackageSigner(string name, string publicKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(publicKey);
        try
        {
            _publicKey = Convert.FromBase64String(publicKey.Trim());
            using ECDsa key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(_publicKey, out int read);
            if (read != _publicKey.Length || key.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            {
                throw new FormatException("it is no P-256 key");
            }
        }
        catch (CryptographicException unread)
        {
            throw new FormatException($"it is no public key: {unread.Message}", unread);
        }

        Name = name;
        Id = IdOf(_publicKey);
        PublicKey = Convert.ToBase64String(_publicKey);
    }

    /// <summary>Who signs with it, as a signature by it is shown.</summary>
    public string Name { get; }

    /// <summary>Its public half: the SubjectPublicKeyInfo, in base64.</summary>
    public string PublicKey { get; }

    /// <summary>What a signature calls it: the first 8 bytes of the SHA-256 of its public half, in lowercase hexadecimal.</summary>
    public string Id { get; }

    /// <summary>The website's keys: what abyssengine.net signs packages with.</summary>
    public static IReadOnlyList<PackageSigner> Site { get; } = [.. SiteKeys.Select(key => new PackageSigner("abyssengine.net", key))];

    /// <summary>
    /// The keys the editor and games' builds trust: the website's, and the one <see cref="Variable"/> gives, where it
    /// gives one that can be read.
    /// </summary>
    public static IReadOnlyList<PackageSigner> Trusted { get; } = TrustedNow();

    private static PackageSigner[] TrustedNow()
    {
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } named)
        {
            try
            {
                return [.. Site, new PackageSigner(Variable, named)];
            }
            catch (FormatException)
            {
                // Not trusted: what it signs is refused as signed by a key nobody named, which the refusal says.
            }
        }

        return [.. Site];
    }

    /// <summary>A key's id, as <see cref="Id"/> is made.</summary>
    internal static string IdOf(ReadOnlySpan<byte> publicKey) => Convert.ToHexStringLower(SHA256.HashData(publicKey)[..8]);

    /// <summary>Whether <paramref name="signature"/>, r and s of 32 bytes each, is this key's of <paramref name="digest"/>.</summary>
    internal bool Verifies(byte[] digest, byte[] signature)
    {
        using ECDsa key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(_publicKey, out _);
        return key.VerifyHash(digest, signature, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }
}

/// <summary>
/// Who signed an archive of a package: nobody, where it holds no <see cref="FileName"/>; a key the editor
/// trusts, <see cref="Signer"/>; or a key it does not know, by its id alone.
/// </summary>
/// <remarks>
/// What is signed is <see cref="PackageFiles.FileName"/>, byte for byte, which holds the hash of every other
/// file; the signature is ECDSA P-256 over the SHA-256 of <c>abyss-package-signature-1</c>, a line feed, and
/// those bytes. One that a trusted key does not verify is no signature at all: the archive is refused.
/// </remarks>
/// <param name="Key">The id of the key it is signed with; null where it is not signed.</param>
/// <param name="Signer">The trusted key that signed it; null where none did.</param>
public sealed record PackageSignature(string? Key, PackageSigner? Signer)
{
    /// <summary>What an archive keeps its signature as.</summary>
    public const string FileName = "package.signature.json";

    private static readonly byte[] Context = "abyss-package-signature-1\n"u8.ToArray();

    /// <summary>No signature.</summary>
    public static PackageSignature None { get; } = new(null, null);

    /// <summary>Whether a key the editor trusts signed it.</summary>
    public bool IsTrusted => Signer is not null;

    /// <summary>What the archive <paramref name="archive"/> is signed by, without checking its files against their hashes.</summary>
    /// <param name="archive">The archive.</param>
    /// <param name="signers">The keys trusted; <see cref="PackageSigner.Trusted"/> where none are given.</param>
    /// <exception cref="FormatException">It cannot be read, or its signature is not what a trusted key signed.</exception>
    public static PackageSignature Of(string archive, IReadOnlyList<PackageSigner>? signers = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(archive);
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(archive);
            ZipArchiveEntry files = zip.GetEntry(PackageFiles.FileName) ?? throw new FormatException($"it holds no {PackageFiles.FileName}");
            return Check(BytesOf(files), zip.GetEntry(FileName) is { } signature ? BytesOf(signature) : null, signers ?? PackageSigner.Trusted);
        }
        catch (Exception refused) when (refused is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new FormatException($"it cannot be read as an archive: {refused.Message}", refused);
        }
    }

    /// <summary>An entry's bytes, whole.</summary>
    internal static byte[] BytesOf(ZipArchiveEntry entry)
    {
        using Stream read = entry.Open();
        using var bytes = new MemoryStream();
        read.CopyTo(bytes);
        return bytes.ToArray();
    }

    /// <summary>What <paramref name="signature"/>, an archive's <see cref="FileName"/>, says of <paramref name="files"/>, its <see cref="PackageFiles.FileName"/>; none where it has none.</summary>
    /// <exception cref="FormatException">It is not a signature, or a trusted key did not sign those files.</exception>
    internal static PackageSignature Check(byte[] files, byte[]? signature, IReadOnlyList<PackageSigner> signers)
    {
        if (signature is null)
        {
            return None;
        }

        (string key, byte[] signed) = Parse(signature);
        if (signers.FirstOrDefault(signer => signer.Id == key) is not { } signer)
        {
            return new PackageSignature(key, null);
        }

        if (!signer.Verifies(DigestOf(files), signed))
        {
            throw new FormatException($"its signature is not {signer.Name}'s: it was changed after it was signed");
        }

        return new PackageSignature(key, signer);
    }

    /// <summary>What a key signs of an archive: the SHA-256 of the context and its hashes' bytes.</summary>
    internal static byte[] DigestOf(byte[] files) => SHA256.HashData([.. Context, .. files]);

    /// <summary>The key and the signature, r and s, that a <see cref="FileName"/> holds.</summary>
    private static (string Key, byte[] Signature) Parse(byte[] text)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(text);
            JsonElement root = read.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssPackageSignature", out JsonElement kind) || kind.ValueKind != JsonValueKind.Number || !kind.TryGetInt32(out int version) || version != 1)
            {
                throw new FormatException($"its {FileName} is not a signature this editor reads");
            }

            if (!root.TryGetProperty("key", out JsonElement key) || key.GetString() is not { Length: 16 } id || !id.All(char.IsAsciiHexDigitLower))
            {
                throw new FormatException($"its {FileName} names no key");
            }

            if (!root.TryGetProperty("signature", out JsonElement value) || value.ValueKind != JsonValueKind.String
                || !value.TryGetBytesFromBase64(out byte[]? signature) || signature.Length != 64)
            {
                throw new FormatException($"its {FileName} holds no signature");
            }

            return (id, signature);
        }
        catch (Exception unread) when (unread is JsonException or InvalidOperationException)
        {
            throw new FormatException($"its {FileName} cannot be read: {unread.Message}", unread);
        }
    }
}
