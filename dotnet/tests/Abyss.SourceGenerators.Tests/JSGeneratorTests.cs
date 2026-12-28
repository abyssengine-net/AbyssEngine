using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Abyss.Core;
using Abyss.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// The engine's half of a game's <c>[JSImport]</c> and <c>[JSExport]</c> methods: bodies that call a
/// stand-in outside a browser, the JSON what crosses is written and read as, the page's calls to the
/// game run, the page's half, and what the build says of what is wrong.
/// </summary>
public sealed class JSGeneratorTests
{
    private const string Wardrobe = """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Abyss.Core;

        namespace Space.Game;

        public enum AdResult { Completed, Cancelled }

        public sealed record AdRequest(string Placement, int Reward, int Consolation);

        public sealed class Outfit
        {
            public string? Hair { get; set; }
            public List<string> Worn { get; set; } = [];
            public int? Coins;
            public AdResult Last { get; init; }
        }

        public static partial class Ads
        {
            [JSImport]
            public static partial Task<AdResult> ShowRewarded(AdRequest request);

            [JSImport]
            internal static partial void Hide();
        }

        [JSStandIn(typeof(Ads))]
        public static class AdsInEditor
        {
            public static AdRequest? Asked;

            public static Task<AdResult> ShowRewarded(AdRequest request)
            {
                Asked = request;
                return Task.FromResult(AdResult.Cancelled);
            }
        }

        public static class Shop
        {
            public static int Coins = 300;

            [JSExport]
            public static int Buy(string item, int price) => Coins -= price;

            [JSExport]
            public static Outfit Worn(Outfit outfit) => outfit;

            [JSExport]
            public static async Task<AdResult> Later(AdResult result)
            {
                await Task.Yield();
                return result;
            }
        }
        """;

    private const string AdsScript = """
        import { Game } from "./game.js";
        export async function showRewarded(request) { return "completed"; }
        export { hide as hide, other };
        """;

    /// <summary>
    /// In the editor and a desktop build, a <c>[JSImport]</c> method calls the method of its name on
    /// its class's stand-in, which gets its arguments and gives its result.
    /// </summary>
    [Fact]
    public void AnImportCallsItsStandInOutsideABrowser()
    {
        (Assembly game, _, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Wardrobe, web: false, scripts: [(AdsPath, AdsScript)]);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);

        Type ads = game.GetType("Space.Game.Ads")!;
        Type request = game.GetType("Space.Game.AdRequest")!;
        object asked = Activator.CreateInstance(request, "wardrobe", 500, 100)!;
        var shown = (Task)ads.GetMethod("ShowRewarded")!.Invoke(null, [asked])!;
        Assert.Equal("Cancelled", ((dynamic)shown).Result.ToString());
        Assert.Same(asked, game.GetType("Space.Game.AdsInEditor")!.GetField("Asked")!.GetValue(null));
    }

    /// <summary>
    /// A game built for the web compiles its bodies that call the page, and writes and reads what
    /// crosses as the page's JavaScript has it: members and enums camel-cased, lists as arrays, null
    /// as null; a member the page leaves out keeps its default, and one it adds is passed over.
    /// </summary>
    [Fact]
    public void WhatCrossesIsWrittenAndReadAsJavaScriptHasIt()
    {
        (Assembly game, string generated, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Wardrobe, web: true, scripts: [(AdsPath, AdsScript)]);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("CallAsync(\"Ads\", \"showRewarded\"", generated);

        Type json = game.GetType("__AbyssJS")!;
        Type request = game.GetType("Space.Game.AdRequest")!;
        object asked = Activator.CreateInstance(request, "wardrobe", 500, 100)!;
        Assert.Equal("""{"placement":"wardrobe","reward":500,"consolation":100}""", Write(json, request, asked));

        object read = Read(json, request, """{"consolation":100,"extra":[1,{"x":2}],"placement":"room","reward":500}""");
        Assert.Equal(Activator.CreateInstance(request, "room", 500, 100), read);

        Type outfit = game.GetType("Space.Game.Outfit")!;
        dynamic worn = Read(json, outfit, """{"hair":null,"worn":["tee","jeans"],"coins":300,"last":"cancelled"}""");
        Assert.Null(worn.Hair);
        Assert.Equal(["tee", "jeans"], (List<string>)worn.Worn);
        Assert.Equal(300, (int?)worn.Coins);
        Assert.Equal("Cancelled", worn.Last.ToString());
        Assert.Equal("""{"hair":null,"worn":["tee","jeans"],"coins":300,"last":"cancelled"}""", Write(json, outfit, (object)worn));

        dynamic bare = Read(json, outfit, "{}");
        Assert.Null((int?)bare.Coins);
        Assert.Throws<JSException>(() => Read(json, game.GetType("Space.Game.AdResult")!, "\"skipped\""));
    }

    /// <summary>
    /// The page's call to a <c>[JSExport]</c> method runs it with the arguments the page gave, read
    /// from their JSON array, and answers with what it gives - at once for a value, once it finishes
    /// for a task; arguments the page left out are their defaults.
    /// </summary>
    [Fact]
    public async Task ThePagesCallRunsAnExportedMethod()
    {
        (Assembly game, _, _, _) = Build(Wardrobe, web: true, scripts: [(AdsPath, AdsScript)]);
        RuntimeHelpers.RunModuleConstructor(game.ManifestModule.ModuleHandle);

        Assert.Equal("280", await Export("Shop", "buy")("[\"tee\", 20]"));
        Assert.Equal(280, game.GetType("Space.Game.Shop")!.GetField("Coins")!.GetValue(null));
        Assert.Equal("280", await Export("Shop", "buy")("[\"tee\"]"));
        Assert.Equal("\"completed\"", await Export("Shop", "later")("[\"completed\"]"));
        Assert.Equal("""{"hair":"bob","worn":[],"coins":null,"last":"completed"}""", await Export("Shop", "worn")("""[{"hair":"bob"}]"""));
    }

    /// <summary>
    /// The page's half: <c>game.js</c> giving the game's scripts each exported method as a promise,
    /// by its class and its camel-cased name, and <c>game.d.ts</c> typing them and what crosses.
    /// </summary>
    [Fact]
    public void ThePagesHalfNamesEachExportedMethod()
    {
        (_, _, string script, _) = Build(Wardrobe, web: true, scripts: [(AdsPath, AdsScript)]);
        string js = Between(script, JSGenerator.ScriptStart, JSGenerator.ScriptEnd);
        Assert.Contains("import { callGame } from \"./abyss-web.js\";", js);
        Assert.Contains("export const Shop = Object.freeze({", js);
        Assert.Contains("buy: (item, price) => callGame(\"Shop\", \"buy\", [item, price]),", js);

        string ts = Between(script, JSGenerator.TypesStart, JSGenerator.TypesEnd);
        Assert.Contains("export type AdResult = \"completed\" | \"cancelled\";", ts);
        Assert.Contains("export interface Outfit {", ts);
        Assert.Contains("    hair: string | null;", ts);
        Assert.Contains("    worn: string[];", ts);
        Assert.Contains("    coins: number | null;", ts);
        Assert.Contains("    buy(item: string, price: number): Promise<number>;", ts);
        Assert.Contains("    later(result: AdResult): Promise<AdResult>;", ts);
    }

    /// <summary>
    /// The build says where a method's function is not in its script: its script missing, or not
    /// exporting the function, whether as a function or in an export list.
    /// </summary>
    [Fact]
    public void ScriptsAreCheckedForTheFunctionsTheirMethodsCall()
    {
        const string source = """
            using Abyss.Core;
            namespace Space.Game;
            public static partial class Ads
            {
                [JSImport] public static partial void ShowRewarded();
                [JSImport] public static partial void Hide();
                [JSImport] public static partial void Other();
                [JSImport] public static partial void Missing();
            }
            public static partial class Scores
            {
                [JSImport] public static partial void Report(int score);
            }
            """;

        (_, _, _, IReadOnlyList<Diagnostic> diagnostics) = Build(source, web: false, scripts: [(AdsPath, AdsScript)]);
        string[] said = [.. diagnostics.Where(found => found.Id == "ABYSS035").Select(found => found.GetMessage())];
        Assert.Equal(2, said.Length);
        Assert.Contains(said, message => message.Contains("Ads.Missing calls missing in web/Ads.js, which exports no missing"));
        Assert.Contains(said, message => message.Contains("Scores.Report calls report in web/Scores.js, which is not there"));
    }

    /// <summary>What the engine cannot write the other half of is said: each mistake its own.</summary>
    [Fact]
    public void WhatCannotBeBridgedIsSaid()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Abyss.Core;
            namespace Space.Game;
            public static class Plain
            {
                [JSImport] public static void NotPartial() { }
            }
            public static partial class Ads
            {
                [JSImport] public static partial Task<int> Count(Dictionary<string, int> counts);
                [JSImport] public static partial void Show(string where);
            }
            [JSStandIn(typeof(Ads))]
            public static class AdsInEditor
            {
                public static void Show(int where) { }
            }
            public static class Game
            {
                [JSExport] private static void Hidden() { }
                [JSExport] public static void Pause() { }
                [JSExport] public static void Pause(int seconds) { }
            }
            """;

        (_, _, _, IReadOnlyList<Diagnostic> diagnostics) = Build(source, web: false);
        Assert.Contains(diagnostics, found => found.Id == "ABYSS034" && found.GetMessage().Contains("Plain.NotPartial"));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS037" && found.GetMessage().Contains("Ads.Count's parameter counts"));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS036" && found.GetMessage().Contains("Space.Game.AdsInEditor.Show cannot stand in for Ads.Show"));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS038" && found.GetMessage().Contains("Game.Hidden"));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS039" && found.GetMessage().Contains("Game.pause"));
    }

    private const string PortalAds = """
        using System.Threading.Tasks;
        using Abyss.Core;

        namespace Portal.Kit;

        public enum Outcome { Watched, Skipped }

        public static partial class Ads
        {
            [JSImport]
            public static partial Task<Outcome> Show(string placement);
        }

        public static class Portal
        {
            [JSExport]
            public static void Paused(bool paused) { }
        }
        """;

    /// <summary>
    /// A package's <c>[JSImport]</c> methods call its own scripts, in a folder of its id beside the
    /// game's, so two packages' Ads.js never meet; its scripts are checked as a game's are; and its
    /// <c>[JSExport]</c> methods are written into it for the game's game.js.
    /// </summary>
    [Fact]
    public void APackagesMethodsCallItsOwnScripts()
    {
        (Assembly package, string generated, string script, IReadOnlyList<Diagnostic> diagnostics) = Build(
            PortalAds, web: true, packageId: "portal.kit", scripts: [("C:/Games/Space/packages/portal.kit/web/Ads.js", "export async function show(placement) { return \"watched\"; }")]);

        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("CallAsync(\"portal.kit/Ads\", \"show\"", generated);
        Assert.Equal(string.Empty, script);
        JSExportsAttribute exports = package.GetCustomAttribute<JSExportsAttribute>()!;
        Assert.Equal("Portal.paused", exports.Names);
        Assert.Contains("paused: (paused) => callGame(\"Portal\", \"paused\", [paused]),", exports.Script, StringComparison.Ordinal);
        Assert.Contains("paused(paused: boolean): Promise<void>;", exports.Types, StringComparison.Ordinal);

        (_, _, _, IReadOnlyList<Diagnostic> missing) = Build(PortalAds, web: false, packageId: "portal.kit", scripts: [("C:/Games/Space/packages/portal.kit/web/Ads.js", "export function hide() { }")]);
        Assert.Contains(missing, found => found.Id == "ABYSS035" && found.GetMessage().Contains("Ads.Show calls show in web/Ads.js, which exports no show"));
    }

    /// <summary>
    /// The packages' exports are read from the whole compilation, so again at every edit, and an edit
    /// that leaves them as they were leaves what is made of them cached.
    /// </summary>
    [Fact]
    public void AnEditLeavesThePackagesExportsUnchanged()
    {
        (Assembly package, _, _, _) = Build(PortalAds, web: true, packageId: "portal.kit");
        MetadataReference reference = MetadataReference.CreateFromImage(Images.GetValue(package, _ => throw new InvalidOperationException("no image")));
        var parse = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: ["ABYSS_WEB"]);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "JSGeneratorTests" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText("public static class Game { }", parse)],
            [.. MetadataReferences, reference],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new JSGenerator().AsSourceGenerator()],
            parseOptions: parse,
            optionsProvider: new Options(new Dictionary<string, string> { ["build_property.RootNamespace"] = "Space.Game", ["build_property.AbyssGame"] = "true" }),
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);
        driver = driver.RunGenerators(compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public static class Elsewhere { }", parse)));

        IncrementalGeneratorRunStep step = Assert.Single(driver.GetRunResult().Results[0].TrackedSteps["Referenced"]);
        Assert.NotEmpty(((System.Collections.IEnumerable)Assert.Single(step.Outputs).Value).Cast<object>());
        Assert.All(step.Outputs, output => Assert.Contains(output.Reason, (IncrementalStepRunReason[])[IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged]));
    }

    /// <summary>
    /// A game's game.js names its packages' <c>[JSExport]</c> methods after its own; a class two of them
    /// export by one name stops the build, naming both, as the page could reach only one.
    /// </summary>
    [Fact]
    public void AGamesPageCallsItsPackagesMethodsAndNoTwoByOneName()
    {
        (Assembly package, _, _, _) = Build(PortalAds, web: true, packageId: "portal.kit");
        MetadataReference reference = MetadataReference.CreateFromImage(Images.GetValue(package, _ => throw new InvalidOperationException("no image")));

        (_, _, string script, IReadOnlyList<Diagnostic> diagnostics) = Build(Wardrobe, web: true, references: [reference], scripts: [(AdsPath, AdsScript)]);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);
        string js = Between(script, JSGenerator.ScriptStart, JSGenerator.ScriptEnd);
        Assert.Contains("export const Shop = Object.freeze({", js);
        Assert.Contains("export const Portal = Object.freeze({", js);
        Assert.Equal(1, js.Split("import { callGame }").Length - 1);
        Assert.Contains("paused(paused: boolean): Promise<void>;", Between(script, JSGenerator.TypesStart, JSGenerator.TypesEnd));

        const string clash = """
            using Abyss.Core;
            namespace Space.Game;
            public static class Portal
            {
                [JSExport] public static void Opened() { }
            }
            """;
        (_, _, string kept, IReadOnlyList<Diagnostic> twice) = Build(clash, web: true, references: [reference]);
        Assert.Contains(twice, found => found.Id == "ABYSS039" && found.GetMessage().Contains("the game's Space.Game.Portal and ") && found.GetMessage().Contains("'s Portal are both Portal"));
        Assert.DoesNotContain("paused", kept);
    }

    private const string AdsPath = "C:/Games/Space/web/Ads.js";

    private static Func<string, Task<string>> Export(string type, string function)
    {
        var exports = (System.Collections.IDictionary)typeof(JSCalls).GetField("s_exports", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        // Each with the name the Profiler times it under, which is the engine's own to read.
        return (Func<string, Task<string>>)((System.Runtime.CompilerServices.ITuple)exports[(type, function)]!)[0]!;
    }

    private static string Write(Type helper, Type type, object value)
    {
        MethodInfo write = helper.GetMethod("Write_" + Key(type), BindingFlags.NonPublic | BindingFlags.Static)!;
        return (string)typeof(JSGeneratorTests).GetMethod(nameof(WriteWith), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type).Invoke(null, [write, value])!;
    }

    private static object Read(Type helper, Type type, string json)
    {
        MethodInfo read = helper.GetMethod("Read_" + Key(type), BindingFlags.NonPublic | BindingFlags.Static)!;
        try
        {
            return typeof(JSGeneratorTests).GetMethod(nameof(ReadWith), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(type).Invoke(null, [read, json])!;
        }
        catch (TargetInvocationException thrown) when (thrown.InnerException is not null)
        {
            throw thrown.InnerException;
        }
    }

    private static string WriteWith<T>(MethodInfo write, T value)
    {
        var writer = (Action<Utf8JsonWriter, T>)Delegate.CreateDelegate(typeof(Action<Utf8JsonWriter, T>), write);
        return JSCalls.Write(json => writer(json, value));
    }

    private static T ReadWith<T>(MethodInfo read, string json) => JSCalls.Read(json, (JSRead<T>)Delegate.CreateDelegate(typeof(JSRead<T>), read));

    private static string Key(Type type) => type.FullName!.Replace('.', '_').Replace('+', '_');

    private static string Between(string text, string start, string end)
    {
        int from = text.IndexOf(start, StringComparison.Ordinal);
        int to = text.IndexOf(end, StringComparison.Ordinal);
        Assert.True(from >= 0 && to > from, text);
        return text[(from + start.Length)..to];
    }

    /// <summary>Runs the generator over the source and the game's scripts, as a game's build does, and compiles and loads the result.</summary>
    private static (Assembly Game, string Generated, string Script, IReadOnlyList<Diagnostic> Diagnostics) Build(
        string source,
        bool web,
        string? packageId = null,
        MetadataReference[]? references = null,
        (string Path, string Text)[]? scripts = null)
    {
        scripts ??= [];
        var parse = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: web ? ["ABYSS_WEB"] : []);
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: (packageId is null ? "JSGeneratorTests" : "PortalKit") + Guid.NewGuid().ToString("N"),
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, parse)],
            references: [.. MetadataReferences, .. references ?? []],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var global = packageId is null
            ? new Dictionary<string, string> { ["build_property.RootNamespace"] = "Space.Game", ["build_property.AbyssGame"] = "true" }
            : new Dictionary<string, string> { ["build_property.RootNamespace"] = "Portal.Kit", ["build_property.AbyssPackage"] = "true", ["build_property.AbyssPackageId"] = packageId };
        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(
                [new JSGenerator().AsSourceGenerator()],
                [.. scripts.Select(script => (AdditionalText)new File(script.Path, script.Text))],
                parseOptions: parse,
                optionsProvider: new Options(global))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        string generated = string.Join("\n", run.GeneratedSources.Where(found => found.HintName == "JSBridge.g.cs").Select(found => found.SourceText.ToString()));
        string script = string.Join("\n", run.GeneratedSources.Where(found => found.HintName == "AbyssGameScript.g.cs").Select(found => found.SourceText.ToString()));
        List<Diagnostic> diagnostics = [.. run.Diagnostics];
        if (diagnostics.Any(found => found.Severity == DiagnosticSeverity.Error))
        {
            return (null!, generated, script, diagnostics);
        }

        diagnostics.AddRange(output.GetDiagnostics().Where(found => found.Severity >= DiagnosticSeverity.Warning));
        using var image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = output.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics) + "\n" + generated);
        Assembly loaded = Assembly.Load(image.ToArray());
        Images.Add(loaded, image.ToArray());
        return (loaded, generated, script, diagnostics);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    /// <summary>Each assembly built's image, for a game to reference a package built before it.</summary>
    private static readonly ConditionalWeakTable<Assembly, byte[]> Images = new();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(JSImportAttribute).Assembly;
        _ = typeof(JsonElement).Assembly;
        _ = typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly;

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
