using System.Text.Json;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What a game's folder tells VS Code: every engine file that is JSON mapped to JSON, and the
/// extensions its code wants, added to what is there and never in place of it.
/// </summary>
public sealed class CodeEditorSettingsTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), $"abyss-code-editor-{Guid.NewGuid():N}");

    public CodeEditorSettingsTests() => Directory.CreateDirectory(_home);

    private string Settings => Path.Combine(_home, ".vscode", "settings.json");

    private string Extensions => Path.Combine(_home, ".vscode", "extensions.json");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_home, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A game with neither file gets both: each JSON ending of the engine's mapped to JSON, and the C#
    /// extension suggested, rust-analyzer too once the game has Rust of its own.
    /// </summary>
    [Fact]
    public void AGameWithNoSettingsGetsBoth()
    {
        CodeEditorSettings.Write(_home);

        using (JsonDocument settings = JsonDocument.Parse(File.ReadAllText(Settings)))
        {
            JsonElement associations = settings.RootElement.GetProperty("files.associations");
            Assert.Equal(
                ["*.scene", "*.prefab", "*.ui", "*.anim", "*.controller", "*.mat", "*.asset", "*.strings", "*.localized", "*.abyss"],
                associations.EnumerateObject().Select(each => each.Name));
            Assert.All(associations.EnumerateObject(), each => Assert.Equal("json", each.Value.GetString()));
        }

        Assert.Equal([CodeEditorSettings.CSharp], Recommended());
        Assert.DoesNotContain("\r", File.ReadAllText(Settings), StringComparison.Ordinal);

        Directory.CreateDirectory(Path.Combine(_home, "rust"));
        CodeEditorSettings.Write(_home);
        Assert.Equal([CodeEditorSettings.CSharp, CodeEditorSettings.Rust], Recommended());
    }

    /// <summary>
    /// What a game's files say already is kept: another setting, an ending mapped to something else,
    /// an extension of its own and one it does not want, which is not suggested.
    /// </summary>
    [Fact]
    public void WhatIsThereIsKeptAndOnlyWhatIsMissingAdded()
    {
        Directory.CreateDirectory(Path.Combine(_home, ".vscode"));
        Directory.CreateDirectory(Path.Combine(_home, "rust"));
        File.WriteAllText(Settings, """{ "editor.tabSize": 2, "files.associations": { "*.ui": "jsonc", "*.txt": "markdown" }, }""");
        File.WriteAllText(Extensions, """{ "recommendations": ["acme.shaders"], "unwantedRecommendations": ["rust-lang.rust-analyzer"] }""");

        CodeEditorSettings.Write(_home);

        using (JsonDocument settings = JsonDocument.Parse(File.ReadAllText(Settings)))
        {
            Assert.Equal(2, settings.RootElement.GetProperty("editor.tabSize").GetInt32());
            JsonElement associations = settings.RootElement.GetProperty("files.associations");
            Assert.Equal("jsonc", associations.GetProperty("*.ui").GetString());
            Assert.Equal("markdown", associations.GetProperty("*.txt").GetString());
            Assert.Equal("json", associations.GetProperty("*.scene").GetString());
        }

        Assert.Equal(["acme.shaders", CodeEditorSettings.CSharp], Recommended());
    }

    /// <summary>
    /// A file with nothing missing is not written again; one with comments that is missing something
    /// is left as it is, as writing it would lose them; and one that is not JSON is left too.
    /// </summary>
    [Fact]
    public void AFileIsWrittenOnlyWhereSomethingIsMissingAndNothingIsLost()
    {
        CodeEditorSettings.Write(_home);
        DateTime written = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Settings, written);
        CodeEditorSettings.Write(_home);
        Assert.Equal(written, File.GetLastWriteTimeUtc(Settings));

        const string Commented = """
            {
                // the team's own
                "files.associations": { "*.scene": "json" }
            }
            """;
        File.WriteAllText(Settings, Commented);
        CodeEditorSettings.Write(_home);
        Assert.Equal(Commented, File.ReadAllText(Settings));

        File.WriteAllText(Extensions, "not json");
        CodeEditorSettings.Write(_home);
        Assert.Equal("not json", File.ReadAllText(Extensions));
    }

    private List<string> Recommended()
    {
        using JsonDocument extensions = JsonDocument.Parse(File.ReadAllText(Extensions));
        return [.. extensions.RootElement.GetProperty("recommendations").EnumerateArray().Select(each => each.GetString()!)];
    }
}
