using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// <c>Actions</c>: a game's input actions named in its code from its <c>settings/input.json</c>, so
/// one mistyped is a compile error.
/// </summary>
public sealed class ActionsGeneratorTests
{
    private const string Input = """
        {
          "abyssInput": 1,
          "maps": [
            {
              "id": "00000000000000a1",
              "name": "Player",
              "actions": [
                { "id": "00000000000000b1", "name": "Jump", "type": "Button", "bindings": [{ "id": "00000000000000c1", "key": "Space" }] },
                { "id": "00000000000000b2", "name": "New Action 2", "type": "Button" },
                { "id": "00000000000000b3", "name": "class", "type": "Button" },
                { "id": "00000000000000b4", "name": "3D Look", "type": "Vector2" },
                { "id": "00000000000000b5", "name": "Player", "type": "Button" },
                { "id": "00000000000000b6", "name": "New-Action 2", "type": "Button" },
                { "id": "00000000000000b7", "name": "Say \"hi\" <now>", "type": "Button" },
                { "id": "00000000000000b9", "name": "dash left", "type": "Button" }
              ]
            },
            { "id": "00000000000000a2", "name": "Maps", "actions": [] },
            { "id": "00000000000000a3", "name": "Menu \u00e9", "priority": 10, "enabled": false, "actions": [{ "id": "00000000000000b8", "name": "Back", "type": "Button" }] }
          ]
        }
        """;

    /// <summary>
    /// Each map is a class of its actions, each an <c>ActionName</c> with its path and identity, and
    /// <c>Maps</c> names the maps: a name made an identifier word by word, a keyword escaped, a
    /// digit first given an underscore, and a name taken — or its class's own — numbered; and the
    /// whole compiles in the game's namespace, the code using it too.
    /// </summary>
    [Fact]
    public void AGamesActionsAreNamedInItsCode()
    {
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            """
            namespace Space.Game;

            internal static class Uses
            {
                internal static Abyss.Core.ActionName Jump => Actions.Player.Jump;

                internal static Abyss.Core.MapName Menu => Actions.Maps.MenuÉ;
            }
            """,
            Input,
            isGame: true);

        Assert.Empty(diagnostics);
        Assert.Contains("namespace Space.Game;", generated, StringComparison.Ordinal);
        Assert.Contains("internal static readonly global::Abyss.Core.ActionName Jump = new(\"Player/Jump\", 0x00000000000000B1UL);", generated, StringComparison.Ordinal);
        Assert.Contains("ActionName NewAction2 = new(\"Player/New Action 2\", 0x00000000000000B2UL);", generated, StringComparison.Ordinal);
        Assert.Contains("ActionName @class = new(\"Player/class\"", generated, StringComparison.Ordinal);
        Assert.Contains("ActionName _3DLook = new(\"Player/3D Look\"", generated, StringComparison.Ordinal);
        Assert.Contains("ActionName Player2 = new(\"Player/Player\"", generated, StringComparison.Ordinal);
        Assert.Contains("ActionName NewAction22 = new(\"Player/New-Action 2\"", generated, StringComparison.Ordinal);
        Assert.Contains("/// <summary>Player/Say \"hi\" &lt;now&gt;.</summary>", generated, StringComparison.Ordinal);
        Assert.Contains("ActionName dashLeft = new(\"Player/dash left\"", generated, StringComparison.Ordinal);
        Assert.Contains("internal static class Maps2", generated, StringComparison.Ordinal);
        Assert.Contains("MapName Maps2 = new(\"Maps\", 0x00000000000000A2UL);", generated, StringComparison.Ordinal);
        Assert.Contains("MapName MenuÉ = new(\"Menu \u00e9\", 0x00000000000000A3UL);", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
    }

    /// <summary>
    /// A file written by hand without identities has each map and action named with the identity the
    /// engine works out of where it is, so the code finds it as the game reads the same file.
    /// </summary>
    [Fact]
    public void AFileWithoutIdentitiesIsNamedWithTheOnesTheEngineGivesIt()
    {
        const string Hand = """{ "abyssInput": 1, "maps": [ { "name": "Player", "actions": [ { "name": "Jump", "type": "Button", "bindings": [ { "key": "Space" } ] } ] } ] }""";
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(string.Empty, Hand, isGame: true);
        Assert.Empty(diagnostics);

        Abyss.Core.InputMap player = Assert.Single(Abyss.Core.InputActions.Parse(Hand).Maps);
        static string Hex(ulong id) => $"0x{id.ToString("X16", System.Globalization.CultureInfo.InvariantCulture)}UL";
        Assert.Contains($"ActionName Jump = new(\"Player/Jump\", {Hex(player.Action("Jump")!.Id)});", generated, StringComparison.Ordinal);
        Assert.Contains($"MapName Player = new(\"Player\", {Hex(player.Id)});", generated, StringComparison.Ordinal);
    }

    /// <summary>A game with no file has the engine's default actions named, found by their paths.</summary>
    [Fact]
    public void AGameWithNoFileHasTheDefaultActionsNamed()
    {
        (Compilation output, string generated, _) = Run("namespace Space.Game; internal static class Uses { internal static Abyss.Core.ActionName Move => Actions.Player.Move; internal static Abyss.Core.ActionName Cancel => Actions.UI.Cancel; }", null, isGame: true);

        Assert.Contains("ActionName Move = new(\"Player/Move\", 0x0000000000000000UL);", generated, StringComparison.Ordinal);
        Assert.Contains("ActionName Scroll = new(\"UI/Scroll\", 0x0000000000000000UL);", generated, StringComparison.Ordinal);
        Assert.Contains("MapName UI = new(\"UI\", 0x0000000000000000UL);", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);

        string[] written = [.. Abyss.Core.InputActions.Default().AllActions.Select(action => action.Path)];
        foreach (string path in written)
        {
            Assert.Contains($"new(\"{path}\"", generated, StringComparison.Ordinal);
        }
    }

    /// <summary>What is not a game gets nothing, its file or no.</summary>
    [Fact]
    public void WhatIsNotAGameIsWrittenNoActions()
    {
        (_, string generated, _) = Run("internal static class Nothing { }", Input, isGame: false);
        Assert.Equal(string.Empty, generated);
    }

    /// <summary>A file that is not input actions is said, where it is, and no actions are written.</summary>
    [Theory]
    [InlineData("{ \"maps\": [", "it ends early")]
    [InlineData("[1, 2]", "not an object")]
    [InlineData("{ \"abyssInput\": 1 }", "no maps")]
    [InlineData("{ \"maps\": [{ \"id\": \"00000000000000a1\" }] }", "a map has no name")]
    [InlineData("{ \"maps\": [{ \"name\": \"Player\", \"actions\": [{ \"name\": \"  \" }] }] }", "an action of Player has no name")]
    [InlineData("{ \"maps\": [] } x", "more after its end")]
    [InlineData("{ \"maps\": [], \"a\": tru }", "not true")]
    public void AFileThatIsNotInputActionsIsSaid(string text, string says)
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run("internal static class Nothing { }", text, isGame: true);

        Diagnostic said = Assert.Single(diagnostics);
        Assert.Equal("ABYSS022", said.Id);
        Assert.Contains(says, said.GetMessage(), StringComparison.Ordinal);
        Assert.EndsWith("input.json", said.Location.GetLineSpan().Path, StringComparison.Ordinal);
        Assert.Equal(string.Empty, generated);
    }

    /// <summary>Only a game's own settings file is read: one of another name, or another folder, is not, and the game has the default actions.</summary>
    [Theory]
    [InlineData(@"C:\Game\settings\input.json", true)]
    [InlineData("/home/game/settings/input.json", true)]
    [InlineData("settings/INPUT.json", true)]
    [InlineData(@"C:\Game\assets\input.json", false)]
    [InlineData(@"C:\Game\settings\input.json.bak", false)]
    [InlineData(@"C:\Game\mysettings\input.json", false)]
    public void OnlyTheSettingsFileIsRead(string path, bool read)
    {
        (_, string generated, _) = Run("internal static class Nothing { }", Input, isGame: true, path);
        Assert.Equal(read, generated.Contains("\"Player/New Action 2\"", StringComparison.Ordinal));
        Assert.Equal(!read, generated.Contains("\"Player/Look\"", StringComparison.Ordinal));
    }

    private static (Compilation Output, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Run(string source, string? input, bool isGame, string path = @"C:\Game\settings\input.json")
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "ActionsGeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var global = new Dictionary<string, string> { ["build_property.RootNamespace"] = "Space.Game" };
        if (isGame)
        {
            global["build_property.AbyssGame"] = "true";
        }

        AdditionalText[] files = input is null ? [] : [new File(path, input)];
        GeneratorDriver driver = CSharpGeneratorDriver
            .Create([new ActionsGenerator().AsSourceGenerator()], files, optionsProvider: new Options(global))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        return (output, string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString())), run.Diagnostics);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.ActionName).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }

    private sealed class File(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class Options(Dictionary<string, string> global) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(global);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values([]);
    }

    private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
    }
}
