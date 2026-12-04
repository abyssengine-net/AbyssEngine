using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// The engine's half of a package's <c>[JavaImport]</c> methods: on Android a call into the static Java
/// method its name and its class's name in the package's Android namespace say, and elsewhere its
/// stand-in or its result's default; and what the build says of what is wrong.
/// </summary>
public sealed class JavaGeneratorTests
{
    private const string Billing = """
        using System.Threading.Tasks;
        using Abyss.Core;

        namespace Acme.Billing;

        public static partial class Billing
        {
            [JavaImport]
            public static partial Task<string> Query(string products);

            [JavaImport]
            public static partial Task<bool> Buy(string product);

            [JavaImport]
            public static partial Task Acknowledge(string token);

            [JavaImport]
            public static partial string? PriceOf(string product);

            [JavaImport]
            public static partial string Currency();

            [JavaImport]
            internal static partial void Connect(bool test, int retries, long since, float scale, double rate, byte[]? key);

            [JavaImport]
            public static partial byte[]? Receipt(string? order);

            [JavaImport]
            public static partial int Owned();

            public static partial class Store
            {
                [JavaImport]
                public static partial bool Ready();
            }
        }

        [JavaStandIn(typeof(Billing))]
        public static class BillingInEditor
        {
            public static string? Asked;

            public static string? PriceOf(string product)
            {
                Asked = product;
                return "$0.99";
            }

            public static int Owned() => 3;

            public static Task<bool> Buy(string product) => Task.FromResult(product == "gems");
        }
        """;

    /// <summary>
    /// In the editor and elsewhere but on Android, a <c>[JavaImport]</c> method calls the method of its
    /// name on its class's stand-in, which gets its arguments and gives its result; one its stand-in
    /// has none for gives its result's default, a task's finished.
    /// </summary>
    [Fact]
    public async Task AnImportCallsItsStandInOffAndroid()
    {
        (Assembly package, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Billing, android: false);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);

        Type billing = package.GetType("Acme.Billing.Billing")!;
        Assert.Equal("$0.99", billing.GetMethod("PriceOf")!.Invoke(null, ["gems"]));
        Assert.Equal("gems", package.GetType("Acme.Billing.BillingInEditor")!.GetField("Asked")!.GetValue(null));
        Assert.Equal(3, billing.GetMethod("Owned")!.Invoke(null, null));
        Assert.Null(billing.GetMethod("Receipt")!.Invoke(null, ["order"]));
        Assert.False((bool)billing.GetNestedType("Store")!.GetMethod("Ready")!.Invoke(null, null)!);

        Assert.True(await (Task<bool>)billing.GetMethod("Buy")!.Invoke(null, ["gems"])!);
        Assert.Null(await (Task<string>)billing.GetMethod("Query")!.Invoke(null, ["gems,coins"])!);
        var acknowledged = (Task)billing.GetMethod("Acknowledge")!.Invoke(null, ["token"])!;
        Assert.True(acknowledged.IsCompletedSuccessfully);
    }

    /// <summary>
    /// Built for Android, each method calls the static Java method of its name, camel-cased, in the Java
    /// class named after its class in the package's Android namespace - Java's nested class for one
    /// inside another - with each argument as it crosses, for a result of its kind, now or in a task;
    /// one that says its string is never null refuses Java's null. Called off Android, it says there is
    /// no Java, a task by failing.
    /// </summary>
    [Fact]
    public async Task BuiltForAndroidAnImportCallsItsJava()
    {
        (Assembly package, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Billing, android: true, androidNamespace: "acme.billing");
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallString(\"acme.billing.Billing\", \"priceOf\", [global::Abyss.Core.JavaArgument.Of(product)]);", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallString(\"acme.billing.Billing\", \"currency\", []) ?? global::Abyss.Core.JavaCalls.ReturnedNull<string>(\"acme.billing.Billing.currency\");", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.JavaCalls.CallVoid(\"acme.billing.Billing\", \"connect\", [global::Abyss.Core.JavaArgument.Of(test), global::Abyss.Core.JavaArgument.Of(retries), global::Abyss.Core.JavaArgument.Of(since), global::Abyss.Core.JavaArgument.Of(scale), global::Abyss.Core.JavaArgument.Of(rate), global::Abyss.Core.JavaArgument.Of(key)]);", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallBytes(\"acme.billing.Billing\", \"receipt\"", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallInt(\"acme.billing.Billing\", \"owned\", []);", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallBool(\"acme.billing.Billing$Store\", \"ready\", []);", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.NotNull(global::Abyss.Core.JavaCalls.CallStringAsync(\"acme.billing.Billing\", \"query\", [global::Abyss.Core.JavaArgument.Of(products)]), \"acme.billing.Billing.query\");", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallBoolAsync(\"acme.billing.Billing\", \"buy\", [global::Abyss.Core.JavaArgument.Of(product)]);", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallVoidAsync(\"acme.billing.Billing\", \"acknowledge\", [global::Abyss.Core.JavaArgument.Of(token)]);", generated, StringComparison.Ordinal);

        Type billing = package.GetType("Acme.Billing.Billing")!;
        TargetInvocationException called = Assert.Throws<TargetInvocationException>(() => billing.GetMethod("Owned")!.Invoke(null, null));
        Assert.IsType<PlatformNotSupportedException>(called.InnerException);
        Assert.Contains("acme.billing.Billing.owned", called.InnerException!.Message, StringComparison.Ordinal);

        var bought = (Task<bool>)billing.GetMethod("Buy")!.Invoke(null, ["gems"])!;
        Assert.True(bought.IsFaulted);
        PlatformNotSupportedException refused = await Assert.ThrowsAsync<PlatformNotSupportedException>(() => bought);
        Assert.Contains("acme.billing.Billing.buy", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Built for Android, each <c>[JavaExport]</c> method has an entry point bound to the static native
    /// method of its name, camel-cased, of the Java class named after its class, by the JNI descriptor
    /// of what it takes, at the first frame; Java's call runs it at the next frame with what Java gave,
    /// and one whose arguments cannot be read is said, not run.
    /// </summary>
    [Fact]
    public void BuiltForAndroidAnExportIsBoundToItsJava()
    {
        const string purchases = """
            using Abyss.Core;

            namespace Acme.Billing;

            public static class Purchases
            {
                public static string Said = "";

                [JavaExport]
                internal static void Bought(string purchase, int count, bool restored, byte[]? receipt, long at, float scale, double rate) =>
                    Said = $"bought {purchase}";

                public static class Store
                {
                    [JavaExport]
                    public static void Counted(int count, bool restored, long at, float scale, double rate) =>
                        Said = System.FormattableString.Invariant($"counted {count} {restored} {at} {scale} {rate}");
                }
            }
            """;
        (Assembly package, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(purchases, android: true, androidNamespace: "acme.billing", allowUnsafe: true);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("global::Abyss.Core.JavaCalls.Export(\"acme.billing.Purchases\", \"bought\", \"(Ljava/lang/String;IZ[BJFD)V\", (nint)(delegate* unmanaged<nint, nint, nint, int, byte, nint, long, float, double, void>)&Export0);", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.JavaCalls.Export(\"acme.billing.Purchases$Store\", \"counted\", \"(IZJFD)V\", (nint)(delegate* unmanaged<nint, nint, int, byte, long, float, double, void>)&Export1);", generated, StringComparison.Ordinal);

        LogReader reader = LogReader.FromNow();
        Type entries = package.GetType("__AbyssJava")!;
        FieldInfo said = package.GetType("Acme.Billing.Purchases")!.GetField("Said")!;
        var counted = Marshal.GetDelegateForFunctionPointer<Counted>(entries.GetMethod("Export1", BindingFlags.NonPublic | BindingFlags.Static)!.MethodHandle.GetFunctionPointer());
        counted(0, 0, 3, 1, 9_000_000_000, 0.5f, 0.25);
        Assert.Equal(string.Empty, said.GetValue(null));

        // Off Android there is no Java to read a String from, as there is no Java to bind to.
        var bought = Marshal.GetDelegateForFunctionPointer<Bought>(entries.GetMethod("Export0", BindingFlags.NonPublic | BindingFlags.Static)!.MethodHandle.GetFunctionPointer());
        bought(0, 0, 0, 1, 0, 0, 0, 1, 1);
        Step();
        Assert.Equal("counted 3 True 9000000000 0.5 0.25", said.GetValue(null));

        List<LogEntry> logged = [];
        reader.Read(logged);
        Assert.Contains(logged, entry => entry.Message.StartsWith("acme.billing.Purchases.bought was called, and what Java gave it could not be read", StringComparison.Ordinal));
        Assert.Contains(logged, entry => entry.Message.StartsWith("acme.billing.Purchases.bought cannot call its [JavaExport] method", StringComparison.Ordinal));
        Assert.Contains(logged, entry => entry.Message.StartsWith("acme.billing.Purchases$Store.counted cannot call its [JavaExport] method", StringComparison.Ordinal));
    }

    /// <summary>A package that names no Android namespace builds in its id's, a hyphen an underscore.</summary>
    [Fact]
    public void APackageWithoutANamespaceUsesItsId()
    {
        (_, string generated, _) = Build(Billing, android: true, packageId: "acme.fx-billing");
        Assert.Contains("CallInt(\"acme.fx_billing.Billing\", \"owned\"", generated, StringComparison.Ordinal);
    }

    /// <summary>
    /// What is wrong is said: a method that is not static and partial with no body, what does not cross
    /// to Java, a stand-in that differs, and a method outside a package; an export that is not a static
    /// method returning nothing within reach, and one of a package without Java.
    /// </summary>
    [Fact]
    public void WhatIsWrongIsSaid()
    {
        const string wrong = """
            using System;
            using System.Collections.Generic;
            using Abyss.Core;

            namespace Acme.Billing;

            public static partial class Wrong
            {
                [JavaImport]
                public static string Bodied() => "";

                [JavaImport]
                public static partial void Taken(ref int count);

                [JavaImport]
                public static partial DateTime When();

                [JavaImport]
                public static partial void Products(List<string> ids);

                [JavaImport]
                public static partial int Count();
            }

            [JavaStandIn(typeof(Wrong))]
            public static class WrongInEditor
            {
                public static long Count() => 0;
            }

            public class WrongExports
            {
                [JavaExport]
                public void Instance() { }

                [JavaExport]
                public static int Valued() => 0;

                [JavaExport]
                private static void Hidden() { }

                [JavaExport]
                public static void Listed(List<string> ids) { }

                private static class Inner
                {
                    [JavaExport]
                    public static void Unreached() { }
                }
            }
            """;
        const string export = """
            using Abyss.Core;

            namespace Acme.Billing;

            public static class Purchases
            {
                [JavaExport]
                public static void Bought(string purchase) { }
            }
            """;
        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Build(wrong, android: false, androidNamespace: "acme.billing");
        string[] said = [.. diagnostics.Select(found => found.Id + " " + found.GetMessage()).Order(StringComparer.Ordinal)];
        Assert.Contains(said, line => line.StartsWith("ABYSS057 Wrong.Bodied is marked [JavaImport]", StringComparison.Ordinal));
        Assert.Contains(said, line => line.StartsWith("ABYSS057 Wrong.Taken is marked [JavaImport]", StringComparison.Ordinal));
        Assert.Contains("ABYSS058 Wrong.When's result is System.DateTime, which does not cross to Java: bool, int, long, float, double, string and byte[] do", said);
        Assert.Contains(said, line => line.StartsWith("ABYSS058 Wrong.Products's parameter ids is System.Collections.Generic.List<string>", StringComparison.Ordinal));
        Assert.Contains(said, line => line.StartsWith("ABYSS059 Acme.Billing.WrongInEditor.Count cannot stand in for Wrong.Count", StringComparison.Ordinal));
        foreach (string name in new[] { "Instance", "Valued", "Hidden" })
        {
            Assert.Contains(said, line => line.StartsWith($"ABYSS061 WrongExports.{name} is marked [JavaExport]", StringComparison.Ordinal));
        }

        Assert.Contains(said, line => line.StartsWith("ABYSS061 Inner.Unreached is marked [JavaExport]", StringComparison.Ordinal));
        Assert.Contains(said, line => line.StartsWith("ABYSS058 WrongExports.Listed's parameter ids is System.Collections.Generic.List<string>", StringComparison.Ordinal));

        (_, _, IReadOnlyList<Diagnostic> inGame) = Build(Billing, android: false, packageId: null, game: true);
        Assert.Contains(inGame, found => found.Id == "ABYSS060" && found.GetMessage().StartsWith("Billing.PriceOf is marked [JavaImport]", StringComparison.Ordinal));
        (_, _, IReadOnlyList<Diagnostic> exportInGame) = Build(export, android: false, packageId: null, game: true, allowUnsafe: true);
        Assert.Contains(exportInGame, found => found.Id == "ABYSS060" && found.GetMessage().StartsWith("Purchases.Bought is marked [JavaExport]", StringComparison.Ordinal));
        (_, _, IReadOnlyList<Diagnostic> noJava) = Build(export, android: false, androidNamespace: "acme.billing");
        Assert.Contains(noJava, found => found.Id == "ABYSS062" && found.GetMessage() == "Purchases.Bought is marked [JavaExport], and its package has no android folder for the Java that calls it");
    }

    /// <summary>Runs <c>JavaCalls.Step</c>, which a frame runs on Android: what Java settled, the exports to bind, and what Java called.</summary>
    private static void Step() =>
        typeof(JavaCalls).GetMethod("Step", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);

    /// <summary>The entry point of <c>Purchases.Bought</c>, as Java calls it: JNI's environment, the class, then its arguments.</summary>
    private delegate void Bought(nint env, nint type, nint purchase, int count, byte restored, nint receipt, long at, float scale, double rate);

    /// <summary>The entry point of <c>Purchases.Store.Counted</c>, as Java calls it.</summary>
    private delegate void Counted(nint env, nint type, int count, byte restored, long at, float scale, double rate);

    private static (Assembly Package, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Build(
        string source,
        bool android,
        string? androidNamespace = null,
        string? packageId = "acme.billing",
        bool game = false,
        bool allowUnsafe = false)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: android ? ["ABYSS_ANDROID"] : []);
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "JavaGeneratorTests" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, parse)],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: allowUnsafe));

        var global = new Dictionary<string, string> { ["build_property.RootNamespace"] = "Acme.Billing" };
        if (game)
        {
            global["build_property.AbyssGame"] = "true";
        }
        else
        {
            global["build_property.AbyssPackage"] = "true";
            global["build_property.AbyssPackageId"] = packageId!;
        }

        if (androidNamespace is not null)
        {
            global["build_property.AbyssAndroidNamespace"] = androidNamespace;
        }

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create([new JavaGenerator().AsSourceGenerator()], parseOptions: parse, optionsProvider: new Options(global))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        string generated = string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString()));
        List<Diagnostic> diagnostics = [.. run.Diagnostics];
        if (diagnostics.Any(found => found.Severity == DiagnosticSeverity.Error))
        {
            return (null!, generated, diagnostics);
        }

        diagnostics.AddRange(output.GetDiagnostics().Where(found => found.Severity >= DiagnosticSeverity.Warning));
        using var image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = output.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics) + "\n" + generated);
        return (Assembly.Load(image.ToArray()), generated, diagnostics);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(JavaImportAttribute).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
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
