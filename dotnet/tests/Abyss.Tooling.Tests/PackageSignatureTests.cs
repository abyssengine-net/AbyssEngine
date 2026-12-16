using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Abyss.Core;

namespace Abyss.Tooling.Tests;

/// <summary>
/// The website's signature on a package's archive: read as the website writes it, trusted where a trusted key
/// made it, refused where it does not hold for the files, and kept by the registry over an unsigned copy.
/// </summary>
public sealed class PackageSignatureTests : IDisposable
{
    // A signature the website's own code made (AbyssBackend's PackageSigning, with its tests' P-256 key), over
    // the archive below: what the editor and games' builds read must be what the website writes.
    private const string WebsiteKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEWXSpOW79E7ZDELkGxCCWXRpo9K08E5eykpqW8arZ3KaE56piUmqSl9lP0zSRQ3UCJUtKkSVsHMJqxtUbFPMfkQ==";
    private const string WebsiteKeyId = "1e9cc01b39caa87c";
    private const string WebsiteSignature = "bE5+KwYdpQnQAgOukTZ9UWQcUD5DgnVvi3ZcA1KQ857ITWIn2CNb6kegyyT7hpnVPUzMnTeSAcd26CiNdmYXYg==";
    private const string WebsiteManifest = "{\n  \"abyssPackage\": 1,\n  \"id\": \"acme.rock\",\n  \"version\": \"1.2.0\"\n}\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-signature-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private PackageRegistry Registry => new(Path.Combine(_root, "registry")) { Signers = TestSigning.Signers };

    /// <summary>A package made and exported into the registry: its archive, unsigned.</summary>
    private string Exported(string id = "acme.rocks", string version = "1.0.0")
    {
        string folder = Path.Combine(_root, "made", id);
        Directory.CreateDirectory(Path.Combine(folder, "scripts"));
        File.WriteAllText(Path.Combine(folder, "package.json"), $$"""{ "abyssPackage": 1, "id": "{{id}}", "version": "{{version}}" }""");
        File.WriteAllText(Path.Combine(folder, "scripts", "Rock.cs"), $"namespace {PackageManifest.NamespaceOf(id)};");
        return Registry.Export(folder, version);
    }

    /// <summary>A copy of an archive, elsewhere.</summary>
    private string Copy(string archive, string name)
    {
        string to = Path.Combine(_root, "files", name);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(archive, to, overwrite: true);
        return to;
    }

    /// <summary>An entry of an archive written over with <paramref name="text"/>, or added.</summary>
    private static void Put(string archive, string path, string text)
    {
        using ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Update);
        zip.GetEntry(path)?.Delete();
        using var write = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
        write.Write(text);
    }

    /// <summary>The signature the website's own code made is read and trusted with its key, and said to be by a key not known without it.</summary>
    [Fact]
    public void WhatTheWebsiteSignsIsReadAsItWritesIt()
    {
        string archive = Path.Combine(_root, "website.abypackage");
        Directory.CreateDirectory(_root);
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(WebsiteManifest)));
        using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            foreach ((string path, string text) in (ReadOnlySpan<(string, string)>)[
                ("package.json", WebsiteManifest),
                ("package.files.json", "{\n  \"abyssPackageFiles\": 1,\n  \"files\": {\n    \"package.json\": \"" + hash + "\"\n  }\n}\n"),
                ("package.signature.json", TestSigning.Json(WebsiteKeyId, WebsiteSignature))])
            {
                using var write = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                write.Write(text);
            }
        }

        var website = new PackageSigner("abyssengine.net", WebsiteKey);
        Assert.Equal(WebsiteKeyId, website.Id);
        PackageSignature signed = PackageArchive.Read(archive, [website]).Signature;
        Assert.Equal((WebsiteKeyId, website, true), (signed.Key, signed.Signer, signed.IsTrusted));
        Assert.Equal(new PackageSignature(WebsiteKeyId, null), PackageSignature.Of(archive, TestSigning.Signers));
    }

    /// <summary>An archive signed by a trusted key is read as signed; one with no signature as unsigned, which the registry still takes.</summary>
    [Fact]
    public void ASignedArchiveIsTrusted_AndAnUnsignedOneIsSaidToBe()
    {
        string archive = Exported();
        Assert.Equal(PackageSignature.None, PackageArchive.Read(archive, TestSigning.Signers).Signature);
        Assert.False(PackageSignature.None.IsTrusted);

        TestSigning.Sign(archive);
        PackageInArchive read = PackageArchive.Read(archive, TestSigning.Signers);
        Assert.Equal(TestSigning.Signer, read.Signature.Signer);
        Assert.Equal(read.Signature, PackageSignature.Of(archive, TestSigning.Signers));
        Assert.Equal(["package.json", "scripts/Rock.cs"], read.Files.Hashes.Keys);

        // Its signature stays in the archive: a game's copy is its own.
        string game = Path.Combine(_root, "game");
        Assert.Equal(["acme.rocks"], Registry.Install("acme.rocks", "1.0.0", game));
        string installed = Path.Combine(game, GamePackages.FolderName, "acme.rocks");
        Assert.False(File.Exists(Path.Combine(installed, PackageSignature.FileName)));
        Assert.False(PackageFiles.ChangesOf(installed)!.Any);
    }

    /// <summary>
    /// A signature a trusted key does not verify is refused, in reading, adding and installing alike: files changed
    /// with their hashes after it was signed, or a signature over other files. One by a key not trusted cannot be
    /// checked, and is read as such.
    /// </summary>
    [Fact]
    public void ASignatureThatDoesNotHold_IsRefusedEverywhere()
    {
        string archive = Exported();
        TestSigning.Sign(archive);
        string signature = ReadEntry(archive, PackageSignature.FileName);

        // A file changed, and its hash with it: the hashes are what is signed.
        string changed = Copy(archive, "changed.abypackage");
        string evil = "namespace Acme.Rocks; // changed";
        Put(changed, "scripts/Rock.cs", evil);
        string files = ReadEntry(changed, PackageFiles.FileName).Replace(
            PackageFiles.HashOf(new MemoryStream(Encoding.UTF8.GetBytes("namespace Acme.Rocks;"))),
            PackageFiles.HashOf(new MemoryStream(Encoding.UTF8.GetBytes(evil))),
            StringComparison.Ordinal);
        Put(changed, PackageFiles.FileName, files);
        Assert.Equal(signature, ReadEntry(changed, PackageSignature.FileName));
        Assert.Equal(
            "its signature is not abyss.test's: it was changed after it was signed",
            Assert.Throws<FormatException>(() => PackageArchive.Read(changed, TestSigning.Signers)).Message);
        Assert.Throws<FormatException>(() => PackageSignature.Of(changed, TestSigning.Signers));
        Assert.Throws<FormatException>(() => Registry.Add(changed));

        // The same, kept in the registry: nothing installs from it.
        File.Copy(changed, archive, overwrite: true);
        Assert.Throws<InvalidOperationException>(() => Registry.Install("acme.rocks", "1.0.0", Path.Combine(_root, "game")));
        Assert.False(Directory.Exists(Path.Combine(_root, "game", GamePackages.FolderName, "acme.rocks")));

        // Not trusted, it cannot be checked: said to be by a key nobody named.
        Assert.Equal(new PackageSignature(TestSigning.IdOf(TestSigning.Key), null), PackageArchive.Read(changed, []).Signature);
    }

    /// <summary>A signature that cannot be read, or is not the one this editor reads, is refused, saying why.</summary>
    [Theory]
    [InlineData("not json", "its package.signature.json cannot be read")]
    [InlineData("""{ "abyssPackageSignature": 2, "key": "0123456789abcdef", "signature": "" }""", "is not a signature this editor reads")]
    [InlineData("""{ "abyssPackageSignature": 1, "key": "0123", "signature": "" }""", "names no key")]
    [InlineData("""{ "abyssPackageSignature": 1, "key": "0123456789ABCDEF", "signature": "" }""", "names no key")]
    [InlineData("""{ "abyssPackageSignature": 1, "key": "0123456789abcdef", "signature": "AAAA" }""", "holds no signature")]
    [InlineData("""{ "abyssPackageSignature": 1, "key": "0123456789abcdef", "signature": "not base64!" }""", "holds no signature")]
    public void ASignatureThatCannotBeRead_IsRefused(string text, string said)
    {
        string archive = Exported();
        Put(archive, PackageSignature.FileName, text);
        Assert.Contains(said, Assert.Throws<FormatException>(() => PackageArchive.Read(archive, TestSigning.Signers)).Message, StringComparison.Ordinal);
    }

    /// <summary>An archive holding a path twice is refused: what is checked could differ from what is written out.</summary>
    [Fact]
    public void AnArchiveHoldingAPathTwice_IsRefused()
    {
        string archive = Exported();
        using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Update))
        {
            using var write = new StreamWriter(zip.CreateEntry("scripts/Rock.cs").Open());
            write.Write("namespace Acme.Rocks; // the second");
        }

        Assert.Equal("it holds scripts/Rock.cs more than once", Assert.Throws<FormatException>(() => PackageArchive.Read(archive, TestSigning.Signers)).Message);
    }

    /// <summary>
    /// A version the registry keeps unsigned is replaced by the same files signed, as the website gives them; one
    /// kept signed stays as it is when the same files come unsigned. Other files at that version are refused as ever.
    /// </summary>
    [Fact]
    public void TheRegistryKeepsTheSignedCopyOfAVersion()
    {
        string kept = Exported();
        string signed = Copy(kept, "signed.abypackage");
        TestSigning.Sign(signed);
        string unsigned = Copy(kept, "unsigned.abypackage");

        Assert.Equal(kept, Registry.Add(signed));
        Assert.True(PackageSignature.Of(kept, TestSigning.Signers).IsTrusted);
        Assert.Equal(kept, Registry.Add(unsigned));
        Assert.True(PackageSignature.Of(kept, TestSigning.Signers).IsTrusted);

        // Signed by a key the registry does not trust, it is no better than unsigned.
        using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string stranger = Copy(unsigned, "stranger.abypackage");
        TestSigning.Sign(stranger, other);
        File.Copy(unsigned, kept, overwrite: true);
        Assert.Equal(kept, Registry.Add(stranger));
        Assert.Equal(PackageSignature.None, PackageSignature.Of(kept, TestSigning.Signers));

        // The engine's own, offered as the editor starts, leaves a signed copy of the same files as it is.
        File.Copy(signed, kept, overwrite: true);
        Assert.False(Registry.Offer(Path.Combine(_root, "made", "acme.rocks")).Written);
        Assert.True(PackageSignature.Of(kept, TestSigning.Signers).IsTrusted);
    }

    /// <summary>A key is a P-256 public key, named by the start of its hash; any other is refused.</summary>
    [Fact]
    public void AKeyIsAP256PublicKey()
    {
        Assert.Equal(TestSigning.IdOf(TestSigning.Key), TestSigning.Signer.Id);
        Assert.Equal(TestSigning.PublicKey, new PackageSigner("abyss.test", " " + TestSigning.PublicKey + "\n").PublicKey);
        using ECDsa p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        Assert.Throws<FormatException>(() => new PackageSigner("abyss.test", Convert.ToBase64String(p384.ExportSubjectPublicKeyInfo())));
        using RSA rsa = RSA.Create(2048);
        Assert.Throws<FormatException>(() => new PackageSigner("abyss.test", Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo())));
        Assert.Throws<FormatException>(() => new PackageSigner("abyss.test", "not a key"));
        Assert.Throws<FormatException>(() => new PackageSigner("abyss.test", TestSigning.PublicKey + "AAAA"));
    }

    /// <summary>The build's restore trusts the same keys of the website as the editor does, as it cannot reference them.</summary>
    [Fact]
    public void TheBuildTrustsTheEditorsKeys()
    {
        Assert.Equal(PackageSigner.Site.Select(signer => signer.PublicKey), AbyssPackageRestore.SiteKeys);
        Assert.All(PackageSigner.Site, signer => Assert.Equal("abyssengine.net", signer.Name));
    }

    private static string ReadEntry(string archive, string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(archive);
        using var read = new StreamReader(zip.GetEntry(path)!.Open());
        return read.ReadToEnd();
    }
}
