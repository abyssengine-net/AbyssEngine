using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Abyss.Tooling.Tests;

/// <summary>
/// Signing an archive as the website does (AbyssBackend's PackageSigning), with a key made for the tests
/// alone: <c>package.signature.json</c> added, holding ECDSA P-256 over the SHA-256 of
/// <c>abyss-package-signature-1</c>, a line feed and <c>package.files.json</c>'s bytes.
/// </summary>
internal static class TestSigning
{
    /// <summary>The tests' key, made once a run.</summary>
    public static ECDsa Key { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    /// <summary>Its public half, as the website gives one: a SubjectPublicKeyInfo in base64.</summary>
    public static string PublicKey { get; } = Convert.ToBase64String(Key.ExportSubjectPublicKeyInfo());

    /// <summary>The key, trusted as the website's is.</summary>
    public static PackageSigner Signer { get; } = new("abyss.test", PublicKey);

    /// <summary>The keys the tests trust: the tests' alone.</summary>
    public static IReadOnlyList<PackageSigner> Signers { get; } = [Signer];

    /// <summary>A key's id, as the website writes it.</summary>
    public static string IdOf(ECDsa key) => Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo())[..8]);

    /// <summary>Signs <paramref name="archive"/> in place with <paramref name="key"/>, the tests' where none is given, any signature it had replaced.</summary>
    public static void Sign(string archive, ECDsa? key = null)
    {
        key ??= Key;
        using ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Update);
        byte[] files;
        using (Stream read = zip.GetEntry("package.files.json")!.Open())
        using (var bytes = new MemoryStream())
        {
            read.CopyTo(bytes);
            files = bytes.ToArray();
        }

        byte[] digest = SHA256.HashData([.. "abyss-package-signature-1\n"u8, .. files]);
        byte[] signature = key.SignHash(digest, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        zip.GetEntry("package.signature.json")?.Delete();
        using var write = new StreamWriter(zip.CreateEntry("package.signature.json").Open(), new UTF8Encoding(false));
        write.Write(Json(IdOf(key), Convert.ToBase64String(signature)));
    }

    /// <summary>A signature's file as the website writes it.</summary>
    public static string Json(string key, string signature) =>
        $"{{\n  \"abyssPackageSignature\": 1,\n  \"key\": \"{key}\",\n  \"signature\": \"{signature}\"\n}}\n";
}
