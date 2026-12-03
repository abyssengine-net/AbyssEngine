using System.Diagnostics.CodeAnalysis;
using System.Reflection;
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
        using Abyss.Core;

        namespace Acme.Billing;

        public static partial class Billing
        {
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
        }
        """;

    /// <summary>
    /// In the editor and elsewhere but on Android, a <c>[JavaImport]</c> method calls the method of its
    /// name on its class's stand-in, which gets its arguments and gives its result; one its stand-in
    /// has none for gives its result's default.
    /// </summary>
    [Fact]
    public void AnImportCallsItsStandInOffAndroid()
    {
        (Assembly package, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Billing, android: false);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);

        Type billing = package.GetType("Acme.Billing.Billing")!;
        Assert.Equal("$0.99", billing.GetMethod("PriceOf")!.Invoke(null, ["gems"]));
        Assert.Equal("gems", package.GetType("Acme.Billing.BillingInEditor")!.GetField("Asked")!.GetValue(null));
        Assert.Equal(3, billing.GetMethod("Owned")!.Invoke(null, null));
        Assert.Null(billing.GetMethod("Receipt")!.Invoke(null, ["order"]));
        Assert.False((bool)billing.GetNestedType("Store")!.GetMethod("Ready")!.Invoke(null, null)!);
    }

    /// <summary>
    /// Built for Android, each method calls the static Java method of its name, camel-cased, in the Java
    /// class named after its class in the package's Android namespace - Java's nested class for one
    /// inside another - with each argument as it crosses, for a result of its kind; one that says its
    /// string is never null refuses Java's null. Called off Android, it says there is no Java.
    /// </summary>
    [Fact]
    public void BuiltForAndroidAnImportCallsItsJava()
    {
        (Assembly package, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Billing, android: true, androidNamespace: "acme.billing");
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallString(\"acme.billing.Billing\", \"priceOf\", [global::Abyss.Core.JavaArgument.Of(product)]);", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallString(\"acme.billing.Billing\", \"currency\", []) ?? global::Abyss.Core.JavaCalls.ReturnedNull<string>(\"acme.billing.Billing.currency\");", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.JavaCalls.CallVoid(\"acme.billing.Billing\", \"connect\", [global::Abyss.Core.JavaArgument.Of(test), global::Abyss.Core.JavaArgument.Of(retries), global::Abyss.Core.JavaArgument.Of(since), global::Abyss.Core.JavaArgument.Of(scale), global::Abyss.Core.JavaArgument.Of(rate), global::Abyss.Core.JavaArgument.Of(key)]);", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallBytes(\"acme.billing.Billing\", \"receipt\"", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallInt(\"acme.billing.Billing\", \"owned\", []);", generated, StringComparison.Ordinal);
        Assert.Contains("return global::Abyss.Core.JavaCalls.CallBool(\"acme.billing.Billing$Store\", \"ready\", []);", generated, StringComparison.Ordinal);

        TargetInvocationException called = Assert.Throws<TargetInvocationException>(() => package.GetType("Acme.Billing.Billing")!.GetMethod("Owned")!.Invoke(null, null));
        Assert.IsType<PlatformNotSupportedException>(called.InnerException);
        Assert.Contains("acme.billing.Billing.owned", called.InnerException!.Message, StringComparison.Ordinal);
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
    /// to Java, a stand-in that differs, and a method outside a package.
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
            """;
        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Build(wrong, android: false, androidNamespace: "acme.billing");
        string[] said = [.. diagnostics.Select(found => found.Id + " " + found.GetMessage()).Order(StringComparer.Ordinal)];
        Assert.Contains(said, line => line.StartsWith("ABYSS057 Wrong.Bodied is marked [JavaImport]", StringComparison.Ordinal));
        Assert.Contains(said, line => line.StartsWith("ABYSS057 Wrong.Taken is marked [JavaImport]", StringComparison.Ordinal));
        Assert.Contains("ABYSS058 Wrong.When's result is System.DateTime, which does not cross to Java: bool, int, long, float, double, string and byte[] do", said);
        Assert.Contains(said, line => line.StartsWith("ABYSS058 Wrong.Products's parameter ids is System.Collections.Generic.List<string>", StringComparison.Ordinal));
        Assert.Contains(said, line => line.StartsWith("ABYSS059 Acme.Billing.WrongInEditor.Count cannot stand in for Wrong.Count", StringComparison.Ordinal));

        (_, _, IReadOnlyList<Diagnostic> inGame) = Build(Billing, android: false, packageId: null, game: true);
        Assert.Contains(inGame, found => found.Id == "ABYSS060" && found.GetMessage().StartsWith("Billing.PriceOf is marked [JavaImport]", StringComparison.Ordinal));
    }

    private static (Assembly Package, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Build(
        string source,
        bool android,
        string? androidNamespace = null,
        string? packageId = "acme.billing",
        bool game = false)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: android ? ["ABYSS_ANDROID"] : []);
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "JavaGeneratorTests" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, parse)],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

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
