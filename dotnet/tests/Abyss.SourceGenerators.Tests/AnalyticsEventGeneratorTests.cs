using System.Collections;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// <c>[AnalyticsEvent]</c>: a type of a game's made an event the Analytics package sends, its name
/// and the code that hands each field over compiled and run here as a game would run them, against
/// a stand-in of the package's types that keeps what it is handed.
/// </summary>
public sealed class AnalyticsEventGeneratorTests
{
    /// <summary>The package's types the generated code names, keeping each field it is handed.</summary>
    private const string Package = """
        namespace Abyss.Analytics
        {
            [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct)]
            public sealed class AnalyticsEventAttribute : System.Attribute
            {
                public AnalyticsEventAttribute() { }
                public AnalyticsEventAttribute(string name) { }
            }

            public interface IAnalyticsEvent
            {
                string EventName { get; }
                void WriteFields(AnalyticsFields fields);
            }

            public sealed class AnalyticsFields
            {
                public System.Collections.Generic.List<object?[]> Written { get; } = new();
                public void Add(string name, string? value) => Written.Add(new object?[] { name, value });
                public void Add(string name, long? value) => Written.Add(new object?[] { name, value });
                public void Add(string name, double? value) => Written.Add(new object?[] { name, value });
                public void Add(string name, bool? value) => Written.Add(new object?[] { name, value });
            }
        }
        """;

    private const string Events = """
        namespace Space.Game
        {
            using Abyss.Analytics;

            public enum Difficulty { Easy, Hard, Brutal = 1 }

            [System.Flags]
            public enum Perks { None = 0, Fast = 1, Strong = 2 }

            [AnalyticsEvent]
            public readonly partial record struct LevelComplete(int Level, float Seconds, bool Won, string Name, Difficulty Difficulty, long? Coins, decimal Price, Difficulty? Spare, Perks Perks)
            {
                public byte Lives { get; init; }

                // Not public, static or readable: passed over without a word.
                private int Secret => 7;
                public static int Shared = 3;
                public const int Fixed = 4;
            }

            [AnalyticsEvent("boss_down")]
            public sealed partial class BossDefeated
            {
                public string Boss = "Wyrm";
                public double HPLeft { get; set; } = 0.5;
            }

            public static partial class Holder
            {
                [AnalyticsEvent]
                public partial struct HTTPError
                {
                    public int Code;
                }
            }
        }
        """;

    /// <summary>
    /// Every kind of field is handed over as the one of four a service is sent - text, a whole number,
    /// a number, a flag - an enum by its member's name, in the order the fields are written, and the
    /// event and its fields are named after the type and its members.
    /// </summary>
    [Fact]
    public void AnEventsFieldsAreHandedOverInOrderAsWhatAServiceIsSent()
    {
        (Assembly game, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Package + Events);
        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("partial record struct LevelComplete : global::Abyss.Analytics.IAnalyticsEvent", generated, StringComparison.Ordinal);

        Type type = game.GetType("Space.Game.LevelComplete")!;
        Type difficulty = game.GetType("Space.Game.Difficulty")!;
        Type perks = game.GetType("Space.Game.Perks")!;
        object sent = Activator.CreateInstance(
            type,
            3,
            42.5f,
            true,
            "Caves",
            Enum.ToObject(difficulty, 1),
            null,
            9.99m,
            null,
            Enum.ToObject(perks, 3))!;

        (string name, List<object?[]> fields) = Send(game, sent);
        Assert.Equal("level_complete", name);
        Assert.Equal(
            [
                ["level", 3L],
                ["seconds", 42.5],
                ["won", true],
                ["name", "Caves"],
                ["difficulty", "Hard"],
                ["coins", null],
                ["price", 9.99],
                ["spare", null],
                ["perks", "3"],
                ["lives", 0L],
            ],
            fields.Select(field => new object?[] { field[0], field[1] }).ToList());
    }

    /// <summary>A name the attribute gives is the event's; a class's fields and properties are both sent; and a type inside another is made one too.</summary>
    [Fact]
    public void TheAttributesNameIsTheEventsAndClassesAndNestedTypesAreEvents()
    {
        (Assembly game, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Package + Events);
        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);

        (string name, List<object?[]> fields) = Send(game, Activator.CreateInstance(game.GetType("Space.Game.BossDefeated")!)!);
        Assert.Equal("boss_down", name);
        Assert.Equal([["boss", "Wyrm"], ["hp_left", 0.5]], fields);

        (string nested, List<object?[]> code) = Send(game, Activator.CreateInstance(game.GetType("Space.Game.Holder+HTTPError")!)!);
        Assert.Equal("http_error", nested);
        Assert.Equal([["code", 0L]], code);
    }

    /// <summary>A type the build cannot reopen is refused, saying so: not partial, inside one that is not, or generic.</summary>
    [Theory]
    [InlineData("[AnalyticsEvent] public record struct Closed(int Level);")]
    [InlineData("public static class Outer { [AnalyticsEvent] public partial record struct Inner(int Level); }")]
    [InlineData("[AnalyticsEvent] public partial record struct Generic<T>(int Level);")]
    public void ATypeTheBuildCannotReopenIsRefused(string declaration)
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Package + "namespace Space { using Abyss.Analytics; " + declaration + " }", emit: false);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "ABYSS080");
        Assert.DoesNotContain("IAnalyticsEvent", generated, StringComparison.Ordinal);
    }

    /// <summary>Each field of a type no service takes is refused by name, and the event is not made.</summary>
    [Fact]
    public void AFieldNoServiceTakesIsRefused()
    {
        const string Source = """
            namespace Space
            {
                using Abyss.Analytics;

                [AnalyticsEvent]
                public partial record struct Moved(int Steps, System.Numerics.Vector3 Where, System.Collections.Generic.List<int> Path, object Anything, ulong Huge);
            }
            """;

        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Package + Source, emit: false);
        Assert.Equal(
            ["Anything", "Huge", "Path", "Where"],
            diagnostics.Where(diagnostic => diagnostic.Id == "ABYSS082").Select(diagnostic => diagnostic.GetMessage().Split('\'')[1]).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("IAnalyticsEvent", generated, StringComparison.Ordinal);
    }

    /// <summary>A name a service would refuse is refused, for the event and for a field, and so are two fields sent by one name.</summary>
    [Theory]
    [InlineData("[AnalyticsEvent(\"Level-Done\")] public partial record struct Done(int Level);", "Level-Done")]
    [InlineData("[AnalyticsEvent(\"\")] public partial record struct Done(int Level);", "")]
    [InlineData("[AnalyticsEvent(\"2fast\")] public partial record struct Done(int Level);", "2fast")]
    [InlineData("[AnalyticsEvent] public partial record struct ThePlayerFinishedTheVeryLastLevelOfTheGame(int Level);", "the_player_finished_the_very_last_level_of_the_game")]
    [InlineData("[AnalyticsEvent] public partial record struct Done(int Level) { public int level; }", "level")]
    [InlineData("[AnalyticsEvent] public partial record struct Done(int _hidden);", "_hidden")]
    public void ANameAServiceRefusesIsRefused(string declaration, string refused)
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Package + "namespace Space { using Abyss.Analytics; " + declaration + " }", emit: false);
        Diagnostic found = Assert.Single(diagnostics, diagnostic => diagnostic.Id == "ABYSS081");
        Assert.StartsWith("'", found.GetMessage(), StringComparison.Ordinal);
        Assert.Contains($"as '{refused}'", found.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain("IAnalyticsEvent", generated, StringComparison.Ordinal);
    }

    /// <summary>More fields than a service takes in one event are refused; as many as it takes are not.</summary>
    [Theory]
    [InlineData(25, false)]
    [InlineData(26, true)]
    public void MoreFieldsThanAServiceTakesAreRefused(int count, bool refused)
    {
        string fields = string.Join(", ", Enumerable.Range(1, count).Select(at => $"int F{at}"));
        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Package + $"namespace Space {{ using Abyss.Analytics; [AnalyticsEvent] public partial record struct Wide({fields}); }}", emit: false);
        Assert.Equal(refused, diagnostics.Any(diagnostic => diagnostic.Id == "ABYSS083"));
    }

    /// <summary>A name is sent in lowercase with a <c>_</c> between its words, capitals in a run kept together and a digit ending a word.</summary>
    [Theory]
    [InlineData("LevelComplete", "level_complete")]
    [InlineData("HTTPError", "http_error")]
    [InlineData("Level2Boss", "level2_boss")]
    [InlineData("HPLeft", "hp_left")]
    [InlineData("coins", "coins")]
    [InlineData("Max_Score", "max_score")]
    [InlineData("A", "a")]
    public void ANameIsSentInLowercaseWithUnderscoresBetweenItsWords(string name, string sent)
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Package + $"namespace Space {{ using Abyss.Analytics; [AnalyticsEvent] public partial record struct {name}(int {name}Field); }}", emit: false);
        Assert.Empty(diagnostics);
        Assert.Contains($"EventName => \"{sent}\";", generated, StringComparison.Ordinal);
        Assert.Contains($"fields.Add(\"{sent}_field\",", generated, StringComparison.Ordinal);
    }

    /// <summary>What the event is called and the fields it hands over, through its interface as the package calls it.</summary>
    private static (string Name, List<object?[]> Fields) Send(Assembly game, object sent)
    {
        Type face = game.GetType("Abyss.Analytics.IAnalyticsEvent")!;
        Type fieldsType = game.GetType("Abyss.Analytics.AnalyticsFields")!;
        object fields = Activator.CreateInstance(fieldsType)!;
        string name = (string)face.GetProperty("EventName")!.GetValue(sent)!;
        face.GetMethod("WriteFields")!.Invoke(sent, [fields]);
        var written = (IEnumerable)fieldsType.GetProperty("Written")!.GetValue(fields)!;
        return (name, written.Cast<object?[]>().ToList());
    }

    private static (Assembly Game, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Build(string source, bool emit = true)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "AnalyticsEventGeneratorTests" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(new AnalyticsEventGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        string generated = string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString()));
        List<Diagnostic> diagnostics = [.. run.Diagnostics];
        if (!emit)
        {
            return (null!, generated, diagnostics);
        }

        diagnostics.AddRange(output.GetDiagnostics());
        using var image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = output.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics) + "\n" + generated);
        return (Assembly.Load(image.ToArray()), generated, diagnostics);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(System.Numerics.Vector3).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }
}
