using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// <c>[Preferences]</c>: a class of a game's written and read as JSON by code the generator writes,
/// compiled and run here as a game would run it.
/// </summary>
public sealed class PreferencesGeneratorTests
{
    private const string Settings = """
        using System.Collections.Generic;
        using System.Numerics;
        using Abyss.Core;

        namespace Space.Game
        {
            public enum Quality { Low, Medium, High }

            [Preferences("graphics")]
            public sealed partial class GraphicsSettings
            {
                public float Brightness = 1f;
                public bool Fullscreen = true;
                public int Width = 1280;
                public long Played;
                public double Gamma { get; set; } = 2.2;
                public string Name = "Player";
                public string? Nickname;
                public Quality Quality = Quality.Medium;
                public Vector3 Tint = Vector3.One;
                public Quaternion Turn = Quaternion.Identity;
                public Color Crosshair = Color.White;
                public int[] Slots = [1, 2];
                public List<string> Recent = [];
                public List<Quality>? Tried = [Quality.Low];
                public AudioSettings Audio = new();
                public AudioSettings? Spare = new();
                public AudioSettings[] Channels = [];

                // Not public, or not anything kept: passed over without a word.
                private int _secret = 7;
                public static int Shared = 3;
                public const int Fixed = 4;
                public int Computed => _secret;
            }

            // Kept only inside another's.
            [Preferences]
            public sealed partial class AudioSettings
            {
                [FormerlySerializedAs("vol")]
                [FormerlySerializedAs("Loudness")]
                public float Volume = 0.8f;

                public bool Muted;
            }

            public static partial class Holder
            {
                [Preferences("saves/slot 1")]
                public partial class Slot
                {
                    public int Level;
                }
            }
        }
        """;

    /// <summary>
    /// Every kind of member a player's preferences keep is written and read back as it was: numbers,
    /// a flag, text and none, an enum by its name, vectors, a color, arrays and lists, and classes kept inside
    /// it; the class says its file's name; and what is not public, or not settable, is left out.
    /// </summary>
    [Fact]
    public void WhatIsWrittenIsReadBackAsItWas()
    {
        (Assembly game, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Settings);
        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("static string global::Abyss.Core.IPreferences.PreferencesName => \"graphics\";", generated, StringComparison.Ordinal);
        Assert.Contains("static string global::Abyss.Core.IPreferences.PreferencesName => \"saves/slot 1\";", generated, StringComparison.Ordinal);
        Assert.Contains("partial class AudioSettings : global::Abyss.Core.IPreferencesData", generated, StringComparison.Ordinal);

        dynamic written = Make(game, "Space.Game.GraphicsSettings");
        written.Brightness = 1.25f;
        written.Fullscreen = false;
        written.Width = 2560;
        written.Played = long.MaxValue;
        written.Gamma = 1.8;
        written.Name = "Ann \"the\" Quick";
        written.Nickname = null;
        ((object)written).GetType().GetField("Quality")!.SetValue(written, Enum.Parse(game.GetType("Space.Game.Quality")!, "High"));
        written.Tint = new Vector3(0.5f, 0.25f, 2f);
        written.Turn = new Quaternion(0f, 0.6f, 0f, 0.8f);
        written.Crosshair = new Color(1f, 0.5f, 0f, 0.75f);
        written.Slots = new[] { 3, 1, 4 };
        written.Recent.Add("forest");
        written.Recent.Add("cave");
        written.Audio.Volume = 0.3f;
        written.Audio.Muted = true;
        dynamic spare = Make(game, "Space.Game.AudioSettings");
        spare.Volume = 0.1f;
        written.Spare = spare;
        written.Tried = null;

        string json = Preferences.ToJson((IPreferencesData)written);
        Assert.DoesNotContain("_secret", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Computed", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Shared", json, StringComparison.Ordinal);
        Assert.Contains("\"Quality\": \"High\"", json, StringComparison.Ordinal);
        Assert.Contains("\"abyssPreferences\": 1", json, StringComparison.Ordinal);

        dynamic read = Read(game, "Space.Game.GraphicsSettings", json);
        Assert.Equal(1.25f, (float)read.Brightness);
        Assert.False((bool)read.Fullscreen);
        Assert.Equal(2560, (int)read.Width);
        Assert.Equal(long.MaxValue, (long)read.Played);
        Assert.Equal(1.8, (double)read.Gamma);
        Assert.Equal("Ann \"the\" Quick", (string)read.Name);
        Assert.Null((string?)read.Nickname);
        Assert.Equal("High", read.Quality.ToString());
        Assert.Equal(new Vector3(0.5f, 0.25f, 2f), (Vector3)read.Tint);
        Assert.Equal(new Quaternion(0f, 0.6f, 0f, 0.8f), (Quaternion)read.Turn);
        Assert.Equal(new Color(1f, 0.5f, 0f, 0.75f), (Color)read.Crosshair);
        Assert.Equal([3, 1, 4], (int[])read.Slots);
        Assert.Equal(["forest", "cave"], (List<string>)read.Recent);
        Assert.Null(read.Tried);
        Assert.Equal(0.3f, (float)read.Audio.Volume);
        Assert.True((bool)read.Audio.Muted);
        Assert.Equal(0.1f, (float)read.Spare.Volume);
    }

    /// <summary>
    /// A file written before the class changed reads what it can: a member renamed is found by its
    /// old names, one it has not keeps what the class starts with, one of the wrong kind too, and
    /// one the class has not is passed over; a number that is none was written as null, and read
    /// as nothing; a null where none can go, and an array with one wrong item, keep what was there.
    /// </summary>
    [Fact]
    public void AFileWrittenBeforeTheClassChangedStillReads()
    {
        (Assembly game, _, _) = Build(Settings);

        dynamic read = Read(game, "Space.Game.GraphicsSettings", """
            {
              "abyssPreferences": 1,
              "Width": "wide",
              "Brightness": null,
              "Name": null,
              "Quality": "7",
              "Spare": null,
              "Slots": [5, "six"],
              "Tint": [1, 2],
              "Removed": 12,
              "Audio": { "Loudness": 0.2, "vol": 0.9 },
              "Channels": [{ "Loudness": 0.4 }, { "Volume": 0.6, "Muted": true }]
            }
            """);

        Assert.Equal(1280, (int)read.Width);
        Assert.Equal(1f, (float)read.Brightness);
        Assert.Equal("Player", (string)read.Name);
        Assert.Equal("Medium", read.Quality.ToString());
        Assert.Null(read.Spare);
        Assert.Equal([1, 2], (int[])read.Slots);
        Assert.Equal(Vector3.One, (Vector3)read.Tint);
        Assert.True((bool)read.Fullscreen);
        Assert.Equal(0.9f, (float)read.Audio.Volume);
        Assert.Equal(2, ((Array)read.Channels).Length);
        Assert.Equal(0.4f, (float)read.Channels[0].Volume);
        Assert.True((bool)read.Channels[1].Muted);

        dynamic odd = Make(game, "Space.Game.GraphicsSettings");
        odd.Brightness = float.NaN;
        odd.Gamma = double.PositiveInfinity;
        string json = Preferences.ToJson((IPreferencesData)odd);
        Assert.Contains("\"Brightness\": null", json, StringComparison.Ordinal);
        dynamic back = Read(game, "Space.Game.GraphicsSettings", json);
        Assert.Equal(1f, (float)back.Brightness);
        Assert.Equal(2.2, (double)back.Gamma);
    }

    /// <summary>A class the engine cannot make, or give its part, is refused where it is declared.</summary>
    [Theory]
    [InlineData("[Preferences(\"a\")] public sealed class NotPartial { }")]
    [InlineData("[Preferences(\"a\")] public abstract partial class Abstract { }")]
    [InlineData("[Preferences(\"a\")] public abstract partial class Opened { public Opened() { } }")]
    [InlineData("[Preferences(\"a\")] public sealed partial class NoEmpty { public NoEmpty(int x) { } }")]
    [InlineData("[Preferences(\"a\")] public sealed partial class Generic<T> { }")]
    [InlineData("[Preferences(\"a\")] public sealed partial class Hidden { private Hidden() { } }")]
    [InlineData("public class Outer { [Preferences(\"a\")] public sealed partial class Inner { } }")]
    public void AClassTheEngineCannotMakeIsRefused(string declaration)
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build("using Abyss.Core; " + declaration, emit: false);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "ABYSS019");
        Assert.DoesNotContain("IPreferences", generated, StringComparison.Ordinal);
    }

    /// <summary>A name the engine would refuse as a file's, or keeps for itself, is refused.</summary>
    [Theory]
    [InlineData("\"\"", "empty")]
    [InlineData("null", "empty")]
    [InlineData("\"input-bindings\"", "players' bindings")]
    [InlineData("\"Language\"", "language each player chose")]
    [InlineData("\"Input-Bindings\"", "players' bindings")]
    [InlineData("\"a:b\"", "':'")]
    [InlineData("\"a\\\\b\"", "'\\'")]
    [InlineData("\"a//b\"", "empty part")]
    [InlineData("\"/a\"", "empty part")]
    [InlineData("\"a/../b\"", "'..'")]
    [InlineData("\"a.\"", "ending in a dot")]
    [InlineData("\"a \"", "ending in a dot or a space")]
    [InlineData("\"packages/settings\"", "each package's own files")]
    [InlineData("\"Packages/acme.inventory/settings\"", "each package's own files")]
    public void ANameThatIsNoFileIsRefused(string name, string says)
    {
        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Build($"using Abyss.Core; [Preferences({name})] public sealed partial class Named {{ }}", emit: false);
        Diagnostic refused = Assert.Single(diagnostics, diagnostic => diagnostic.Id == "ABYSS021");
        Assert.Contains(says, refused.GetMessage(), StringComparison.Ordinal);
    }

    /// <summary>A public member of a type no player's preferences keep, or one that cannot be set as the file is read, is warned of, and the rest are kept.</summary>
    [Fact]
    public void AMemberNotKeptIsWarnedOf()
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build("""
            using System.Collections.Generic;
            using Abyss.Core;
            [Preferences("a")]
            public sealed partial class Odd
            {
                public Dictionary<string, int> Table = new();
                public object Anything = new();
                public readonly int Fixed = 1;
                public int Started { get; init; }
                public int Guarded { get; private set; }
                public int Worked => Kept * 2;
                public int Kept;
            }
            """, emit: false);

        string[] warned = [.. diagnostics.Where(diagnostic => diagnostic.Id == "ABYSS020").Select(diagnostic => diagnostic.GetMessage())];
        Assert.Equal(5, warned.Length);
        Assert.Contains(warned, message => message.StartsWith("'Table'", StringComparison.Ordinal) && message.Contains("its type", StringComparison.Ordinal));
        Assert.Contains(warned, message => message.StartsWith("'Fixed'", StringComparison.Ordinal) && message.Contains("cannot be set", StringComparison.Ordinal));
        Assert.Contains(warned, message => message.StartsWith("'Started'", StringComparison.Ordinal));
        Assert.Contains(warned, message => message.StartsWith("'Guarded'", StringComparison.Ordinal));
        Assert.DoesNotContain(warned, message => message.StartsWith("'Worked'", StringComparison.Ordinal));
        Assert.Contains("\"Kept\"", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Table\"", generated, StringComparison.Ordinal);
    }

    /// <summary>A class marked <c>Protected</c> says it is, compiled and asked as the engine asks it; any other says nothing and is not.</summary>
    [Fact]
    public void AProtectedClassSaysItIs()
    {
        (Assembly game, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build("""
            using Abyss.Core;
            [Preferences("auth", Protected = true)]
            public sealed partial class Auth
            {
                public string Token = "";
            }

            [Preferences("graphics", Protected = false)]
            public sealed partial class Graphics
            {
                public float Brightness = 1f;
            }

            public static class Ask
            {
                public static bool IsProtected<T>() where T : IPreferences => T.PreferencesProtected;
            }
            """);
        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
        Assert.Single(generated.Split('\n'), line => line.Contains("PreferencesProtected => true", StringComparison.Ordinal));

        MethodInfo ask = game.GetType("Ask", throwOnError: true)!.GetMethod("IsProtected")!;
        Assert.True((bool)ask.MakeGenericMethod(game.GetType("Auth", throwOnError: true)!).Invoke(null, null)!);
        Assert.False((bool)ask.MakeGenericMethod(game.GetType("Graphics", throwOnError: true)!).Invoke(null, null)!);
    }

    /// <summary>
    /// A package's class is kept in its own folder under the packages folder, named by its id, and a game's of the
    /// same name where it is: neither is the other's file, whoever names it first.
    /// </summary>
    [Fact]
    public void APackagesClassIsKeptInAFolderOfItsOwn()
    {
        const string source = """
            using Abyss.Core;
            [Preferences("settings")]
            public sealed partial class Settings
            {
                public float Volume = 1f;
            }

            [Preferences("auth", Protected = true)]
            public sealed partial class Auth
            {
                public string Token = "";
            }

            [Preferences("packages")]
            public sealed partial class Beside
            {
            }

            public static class Ask
            {
                public static string NameOf<T>() where T : IPreferences => T.PreferencesName;
            }
            """;

        (Assembly package, _, IReadOnlyList<Diagnostic> made) = Build(source, project: Project.Package);
        (Assembly game, _, IReadOnlyList<Diagnostic> found) = Build(source, project: Project.Game);
        Assert.DoesNotContain(made.Concat(found), diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);

        Assert.Equal($"{Preferences.PackagesFolder}/acme.inventory/settings", NameOf(package, "Settings"));
        Assert.Equal($"{Preferences.PackagesFolder}/acme.inventory/auth", NameOf(package, "Auth"));
        Assert.Equal($"{Preferences.PackagesFolder}/acme.inventory/packages", NameOf(package, "Beside"));
        Assert.Equal("settings", NameOf(game, "Settings"));
        Assert.Equal("auth", NameOf(game, "Auth"));
        // A file beside the packages' folder, not in it.
        Assert.Equal("packages", NameOf(game, "Beside"));

        static string NameOf(Assembly built, string type) =>
            (string)built.GetType("Ask", throwOnError: true)!.GetMethod("NameOf")!
                .MakeGenericMethod(built.GetType(type, throwOnError: true)!).Invoke(null, null)!;
    }

    private static dynamic Make(Assembly game, string type) => Activator.CreateInstance(game.GetType(type, throwOnError: true)!)!;

    private static dynamic Read(Assembly game, string type, string json)
    {
        dynamic made = Make(game, type);
        using JsonDocument document = JsonDocument.Parse(json);
        ((IPreferencesData)made).ReadPreferences(document.RootElement);
        return made;
    }

    /// <summary>Runs the generator over the source, as the build of <paramref name="project"/> runs it, and, where asked, compiles and loads the result.</summary>
    private static (Assembly Game, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Build(string source, bool emit = true, Project project = Project.Other)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "PreferencesGeneratorTests" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var global = new Dictionary<string, string>();
        if (project == Project.Game)
        {
            global["build_property.AbyssGame"] = "true";
        }
        else if (project == Project.Package)
        {
            global["build_property.AbyssPackage"] = "true";
            global["build_property.AbyssPackageId"] = "acme.inventory";
        }

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create([new PreferencesGenerator().AsSourceGenerator()], optionsProvider: new Options(global))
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
        _ = typeof(PreferencesAttribute).Assembly;
        _ = typeof(JsonElement).Assembly;
        _ = typeof(Vector3).Assembly;
        _ = typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }

    /// <summary>What the build says the project being compiled is.</summary>
    private enum Project
    {
        /// <summary>Neither a game nor a package, as a test's or the engine's own library.</summary>
        Other,

        /// <summary>A game.</summary>
        Game,

        /// <summary>The package <c>acme.inventory</c>.</summary>
        Package,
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
