namespace Abyss.Core.Tests;

/// <summary>
/// What a text file is imported as, as its sidecar says: nothing until somebody says otherwise, which
/// writes no import block; a license, with what it covers, its name and its address, read back as the
/// project is opened again, kept beside what else the sidecar says and listed for a build; and what is
/// not either said in the notes.
/// </summary>
public sealed class TextImportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-text-import-{Guid.NewGuid():N}");

    public TextImportTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "fonts", "Bytesized"));
        File.WriteAllText(Path.Combine(_root, "fonts", "Bytesized", "OFL.txt"), "Copyright 2026 The Bytesized Authors");
        File.WriteAllText(Path.Combine(_root, "README.md"), "# Notes");
    }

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

    private string Sidecar(string path) => File.ReadAllText(Path.Combine(_root, path) + AssetDatabase.Sidecar);

    /// <summary>A text file is a <c>.txt</c> or a <c>.md</c>, whatever the case of the extension.</summary>
    [Fact]
    public void ATextFileIsKnownByItsExtension()
    {
        Assert.True(TextImport.IsText("fonts/OFL.txt"));
        Assert.True(TextImport.IsText("README.MD"));
        Assert.False(TextImport.IsText("a.json"));
        Assert.False(TextImport.IsText("a.txt.abyss"));
    }

    /// <summary>
    /// A license says what it covers as it was typed, or the folder it is in, or, in none, its own
    /// name; a package's in no folder of its own, its package.
    /// </summary>
    [Fact]
    public void ALicenseCoversItsFolderUntilTyped()
    {
        var license = new TextImport(TextImportAs.License, string.Empty, string.Empty, string.Empty);
        Assert.Equal("Bytesized", license.CoversFor("fonts/Bytesized/OFL.txt"));
        Assert.Equal("LICENSE", license.CoversFor("LICENSE.txt"));
        Assert.Equal("acme.demo", license.CoversFor("acme.demo://LICENSE.md"));
        Assert.Equal("Bytes", (license with { Covers = " Bytes " }).CoversFor("fonts/Bytesized/OFL.txt"));
    }

    /// <summary>
    /// A file is imported as nothing until it is said otherwise, which writes no import block; a
    /// license is written with what was typed and read back as the project is opened again; and
    /// nothing again takes the block away.
    /// </summary>
    [Fact]
    public void ALicenseIsWrittenAndReadBack()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf("fonts/Bytesized/OFL.txt");
        Assert.True(id.Known);
        Assert.Equal(TextImport.Default, database.TextImportOf("fonts/Bytesized/OFL.txt"));
        Assert.DoesNotContain("import", Sidecar("fonts/Bytesized/OFL.txt"), StringComparison.Ordinal);
        Assert.Empty(database.Licenses);

        var license = new TextImport(TextImportAs.License, string.Empty, "OFL-1.1", "https://example.net/bytesized");
        Assert.True(database.SetTextImport("fonts/Bytesized/OFL.txt", license));
        string written = Sidecar("fonts/Bytesized/OFL.txt");
        Assert.Contains("\"importAs\": \"License\"", written, StringComparison.Ordinal);
        Assert.Contains("\"licenseName\": \"OFL-1.1\"", written, StringComparison.Ordinal);
        Assert.Contains("\"licenseUrl\": \"https://example.net/bytesized\"", written, StringComparison.Ordinal);
        Assert.DoesNotContain("covers", written, StringComparison.Ordinal);

        AssetDatabase reopened = AssetDatabase.Open(_root);
        Assert.Equal(license, reopened.TextImportOf("fonts/Bytesized/OFL.txt"));
        Assert.Equal(id, reopened.IdOf("fonts/Bytesized/OFL.txt"));
        Assert.Equal([("fonts/Bytesized/OFL.txt", license)], reopened.Licenses);

        Assert.True(reopened.SetTextImport("fonts/Bytesized/OFL.txt", TextImport.Default));
        Assert.DoesNotContain("import", Sidecar("fonts/Bytesized/OFL.txt"), StringComparison.Ordinal);
        Assert.Empty(AssetDatabase.Open(_root).Licenses);
    }

    /// <summary>A license is kept when another setting of its sidecar is written, or its address, and copied with it to a copy of the file.</summary>
    [Fact]
    public void ALicenseIsKeptByOtherWritesAndCopies()
    {
        AssetDatabase database = AssetDatabase.Open(_root);
        var license = new TextImport(TextImportAs.License, "Notes", string.Empty, string.Empty);
        Assert.True(database.SetTextImport("README.md", license));
        Assert.True(database.Set("README.md", ImportSettings.NothingSaid));
        Assert.True(database.SetAddress("README.md", new AssetAddress("readme")));
        Assert.Equal(license, AssetDatabase.Open(_root).TextImportOf("README.md"));

        File.Copy(Path.Combine(_root, "README.md"), Path.Combine(_root, "README 1.md"));
        Assert.Null(AssetDatabase.CopySidecar(Path.Combine(_root, "README.md"), Path.Combine(_root, "README 1.md")));
        Assert.Equal(license, AssetDatabase.Open(_root).TextImportOf("README 1.md"));
    }

    /// <summary>What a file is imported as that is neither is read as nothing, and said in the notes; a number is not a name.</summary>
    [Fact]
    public void AnImportThatIsNotOneIsSaid()
    {
        foreach (string written in new[] { "\"Poem\"", "\"1\"", "1" })
        {
            File.WriteAllText(
                Path.Combine(_root, "README.md") + AssetDatabase.Sidecar,
                $$"""{ "version": 3, "guid": "{{Guid.NewGuid():N}}", "import": { "importAs": {{written}}, "covers": "Notes" } }""");

            AssetDatabase database = AssetDatabase.Open(_root);
            Assert.True(database.TextImportOf("README.md").SaysNothing, written);
            Assert.Contains(database.Notes, note => note.Contains("imported as", StringComparison.Ordinal) && note.Contains(written, StringComparison.Ordinal));
        }
    }
}
