using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// The engine's halves of a package's <c>[SwiftImport]</c> methods: on iOS a call into a C entry point
/// of the package's Swift module, whose Swift the generator writes too, and elsewhere its stand-in or
/// its result's default; and what the build says of what is wrong. On a Mac, the Swift written is
/// compiled with a package's own into a library the C# calls, as an iPhone's app does.
/// </summary>
public sealed class SwiftGeneratorTests
{
    private const string Billing = """
        using Abyss.Core;

        namespace Acme.Billing;

        public static partial class Billing
        {
            [SwiftImport]
            public static partial string? PriceOf(string product, int count);

            [SwiftImport]
            public static partial string Currency();

            [SwiftImport]
            internal static partial void Connect(bool test, int retries, long since, float scale, double rate, byte[]? key);

            [SwiftImport]
            public static partial string Connected();

            [SwiftImport]
            public static partial byte[]? Receipt(string? order);

            [SwiftImport]
            public static partial byte[] Echoed(byte[] data);

            [SwiftImport]
            public static partial string Echo(string text);

            [SwiftImport]
            public static partial int Owned();

            [SwiftImport]
            public static partial long Since(long at);

            [SwiftImport]
            public static partial float Scaled(float by);

            [SwiftImport]
            public static partial double Halved(double rate);

            [SwiftImport]
            public static partial bool Flipped(bool on);

            [SwiftImport]
            public static partial string Fails(string why);

            [SwiftImport]
            public static partial string Pick(string @default);

            public static partial class Store
            {
                [SwiftImport]
                public static partial bool Ready();
            }
        }

        [SwiftStandIn(typeof(Billing))]
        public static class BillingInEditor
        {
            public static string? Asked;

            public static string? PriceOf(string product, int count)
            {
                Asked = product;
                return "$0.99";
            }

            public static int Owned() => 3;
        }
        """;

    /// <summary>The package's own Swift that <see cref="Billing"/>'s methods call, as its author writes it.</summary>
    private const string BillingSwift = """
        import Foundation

        struct Described: LocalizedError {
            let errorDescription: String?
        }

        enum Refusal: Error {
            case refused(String)
        }

        enum Billing {
            static var lastConnect = ""

            static func priceOf(product: String, count: Int32) -> String? {
                product == "none" ? nil : "\(product) x\(count)"
            }

            static func currency() -> String? { nil }

            static func connect(test: Bool, retries: Int32, since: Int64, scale: Float, rate: Double, key: Data?) {
                lastConnect = "\(test) \(retries) \(since) \(scale) \(rate) \(key.map { [UInt8]($0) }.map { "\($0)" } ?? "nil")"
            }

            static func connected() -> String { lastConnect }

            static func receipt(order: String?) -> Data? { order.map { Data("receipt for \($0)".utf8) } }

            static func echoed(data: Data) -> Data { data }

            static func echo(text: String) -> String { text }

            static func owned() throws -> Int32 { 3 }

            static func since(at: Int64) -> Int64 { at - 1 }

            static func scaled(by: Float) -> Float { by * 2 }

            static func halved(rate: Double) -> Double { rate / 2 }

            static func flipped(on: Bool) -> Bool { !on }

            static func fails(why: String) throws -> String {
                switch why {
                case "described": throw Described(errorDescription: "no such product")
                case "ns": throw NSError(domain: "billing", code: 7, userInfo: [NSLocalizedDescriptionKey: "the store said no"])
                default: throw Refusal.refused(why)
                }
            }

            static func pick(default: String) -> String { "picked \(`default`)" }

            enum Store {
                static func ready() -> Bool { true }
            }
        }
        """;

    /// <summary>
    /// In the editor and elsewhere but on iOS, a <c>[SwiftImport]</c> method calls the method of its
    /// name on its class's stand-in, which gets its arguments and gives its result; one its stand-in
    /// has none for gives its result's default.
    /// </summary>
    [Fact]
    public void AnImportCallsItsStandInOffIOS()
    {
        (Assembly package, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Billing, ios: false);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);

        Type billing = package.GetType("Acme.Billing.Billing")!;
        Assert.Equal("$0.99", billing.GetMethod("PriceOf")!.Invoke(null, ["gems", 2]));
        Assert.Equal("gems", package.GetType("Acme.Billing.BillingInEditor")!.GetField("Asked")!.GetValue(null));
        Assert.Equal(3, billing.GetMethod("Owned")!.Invoke(null, null));
        Assert.Null(billing.GetMethod("Receipt")!.Invoke(null, ["order"]));
        Assert.False((bool)billing.GetNestedType("Store")!.GetMethod("Ready")!.Invoke(null, null)!);
        Assert.Equal(0L, billing.GetMethod("Since")!.Invoke(null, [5L]));
    }

    /// <summary>
    /// Built for iOS, the Swift written calls each method's Swift function of its name, camel-cased,
    /// of the Swift type named after its class - a nested type for a class inside another - with its
    /// parameters labeled by their names, from a C entry point named after
    /// the package's module and numbered; carried between the marks a build takes it from.
    /// </summary>
    [Fact]
    public void BuiltForIOSTheSwiftCallsThePackagesFunctions()
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Billing, ios: true);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);

        string swift = Glue(generated);
        Assert.Contains("@_cdecl(\"abyss_swift_AcmeBilling_0\")", swift, StringComparison.Ordinal);
        Assert.Contains("Billing.priceOf(product: __abyssText(a0, l0) ?? \"\", count: a1)", swift, StringComparison.Ordinal);
        Assert.Contains("Billing.receipt(order: __abyssText(a0, l0))", swift, StringComparison.Ordinal);
        Assert.Contains("Billing.connect(test: a0 != 0, retries: a1, since: a2, scale: a3, rate: a4, key: __abyssData(a5, l5))", swift, StringComparison.Ordinal);
        Assert.Contains("Billing.pick(default: __abyssText(a0, l0) ?? \"\")", swift, StringComparison.Ordinal);
        Assert.Contains("return try __abyssCall(Billing.Store.ready()) ? 1 : 0", swift, StringComparison.Ordinal);
        Assert.Contains("[global::System.Runtime.InteropServices.DllImport(\"AcmeBilling\", EntryPoint = \"abyss_swift_AcmeBilling_0\")]", generated, StringComparison.Ordinal);

        // A package whose methods call no Swift carries none, so its build compiles nothing of it.
        (_, string none, _) = Build("namespace Acme.Billing; public static class Nothing { }", ios: true);
        Assert.Equal(string.Empty, Glue(none).Trim());
    }

    /// <summary>
    /// On a Mac, the Swift written, compiled with the package's own into the module's library, answers
    /// the C# as an iPhone's app does: every value of every kind there and back, Unicode and a NUL
    /// within a string, empty strings and bytes, nil both ways; what Swift throws a SwiftException with
    /// what it says of itself; nil refused for a result that is not nullable, by the function's name,
    /// and null for a parameter that is not, by its name. A function the package does not have, or
    /// that gives another type, stops the build at swiftc.
    /// </summary>
    [Fact]
    public void OnAMacTheSwiftAnswersTheCSharp()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        (Assembly package, string generated, _) = Build(Billing, ios: true);
        string folder = Path.Combine(Path.GetTempPath(), "abyss-swift-" + Guid.NewGuid().ToString("N"));
        try
        {
            string library = Compile(folder, Glue(generated), BillingSwift);
            NativeLibrary.SetDllImportResolver(package, (name, _, _) => name == "AcmeBilling" ? NativeLibrary.Load(library) : 0);
            Type billing = package.GetType("Acme.Billing.Billing")!;
            object? Call(string method, params object?[] arguments) => Called(billing, method, arguments);

            Assert.Equal("gems x3", Call("PriceOf", "gems", 3));
            Assert.Null(Call("PriceOf", "none", 1));
            Assert.Equal("Grüße 💎 a\0b", Call("Echo", "Grüße 💎 a\0b"));
            Assert.Equal(string.Empty, Call("Echo", string.Empty));
            Assert.Equal(new byte[] { 0, 1, 255 }, (byte[])Call("Echoed", new byte[] { 0, 1, 255 })!);
            Assert.Empty((byte[])Call("Echoed", Array.Empty<byte>())!);
            Assert.Equal("receipt for o"u8.ToArray(), (byte[])Call("Receipt", "o")!);
            Assert.Null(Call("Receipt", [null]));
            Call("Connect", true, 4, long.MaxValue, 1.5f, 0.25, new byte[] { 7, 9 });
            Assert.Equal("true 4 9223372036854775807 1.5 0.25 [7, 9]", Call("Connected"));
            Call("Connect", false, -1, long.MinValue, -0.5f, double.MaxValue, null);
            Assert.Equal("false -1 -9223372036854775808 -0.5 1.7976931348623157e+308 nil", Call("Connected"));
            Assert.Equal(3, Call("Owned"));
            Assert.Equal(long.MaxValue - 1, Call("Since", long.MaxValue));
            Assert.Equal(-3f, Call("Scaled", -1.5f));
            Assert.Equal(0.125, Call("Halved", 0.25));
            Assert.False((bool)Call("Flipped", true)!);
            Assert.True((bool)Call("Flipped", false)!);
            Assert.Equal("picked x", Call("Pick", "x"));
            Assert.True((bool)Called(billing.GetNestedType("Store")!, "Ready")!);

            Assert.Equal("no such product", Assert.IsType<SwiftException>(Thrown(() => Call("Fails", "described"))).Message);
            Assert.Equal("the store said no", Assert.IsType<SwiftException>(Thrown(() => Call("Fails", "ns"))).Message);
            Assert.Equal("Refusal.refused(\"why\")", Assert.IsType<SwiftException>(Thrown(() => Call("Fails", "why"))).Message);
            Assert.Contains("Billing.currency returned nil", Assert.IsType<SwiftException>(Thrown(() => Call("Currency"))).Message, StringComparison.Ordinal);
            Assert.Equal("text", Assert.IsType<ArgumentNullException>(Thrown(() => Call("Echo", [null]))).ParamName);

            // A function the package does not have, or one that gives another type: swiftc says which.
            string missing = BillingSwift.Replace("static func owned() throws -> Int32 { 3 }", string.Empty, StringComparison.Ordinal);
            Assert.Contains("has no member 'owned'", Refused(Path.Combine(folder, "missing"), Glue(generated), missing), StringComparison.Ordinal);
            string other = BillingSwift.Replace("static func owned() throws -> Int32 { 3 }", "static func owned() throws -> String { \"3\" }", StringComparison.Ordinal);
            Assert.Contains("cannot convert", Refused(Path.Combine(folder, "other"), Glue(generated), other), StringComparison.Ordinal);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // The library stays loaded; a test that cannot tidy up is not a test that failed.
            }
        }
    }

    /// <summary>
    /// What the build refuses, by name: an import that is no static partial method, a type that does
    /// not cross, a stand-in that differs, an import outside a package, and one of a package with no
    /// Swift, which allows no unsafe code.
    /// </summary>
    [Fact]
    public void WhatCannotCrossIsRefusedByName()
    {
        const string Wrong = """
            using System.Collections.Generic;
            using Abyss.Core;

            namespace Acme.Billing;

            public static partial class Billing
            {
                [SwiftImport]
                public static string Whole() => "no";

                [SwiftImport]
                public static partial List<int> Counts(object what);
            }

            [SwiftStandIn(typeof(Billing))]
            public static class BillingInEditor
            {
                public static List<int> Counts(string what) => [];
            }
            """;

        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Wrong, ios: true);
        Assert.Contains(diagnostics, found => found.Id == "ABYSS063" && found.GetMessage().StartsWith("Billing.Whole is marked [SwiftImport]", StringComparison.Ordinal));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS064" && found.GetMessage().Contains("Billing.Counts's result is System.Collections.Generic.List<int>", StringComparison.Ordinal));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS064" && found.GetMessage().Contains("Billing.Counts's parameter what is object", StringComparison.Ordinal));

        const string Simple = """
            using Abyss.Core;

            namespace Acme.Billing;

            public static partial class Billing
            {
                [SwiftImport]
                public static partial int Owned();
            }

            [SwiftStandIn(typeof(Billing))]
            public static class BillingInEditor
            {
                public static long Owned() => 3;
            }
            """;
        (_, _, diagnostics) = Build(Simple, ios: true);
        Assert.Contains(diagnostics, found => found.Id == "ABYSS065" && found.GetMessage().StartsWith("Acme.Billing.BillingInEditor.Owned cannot stand in for Billing.Owned", StringComparison.Ordinal));

        (_, _, diagnostics) = Build(Simple.Replace("public static long Owned", "public static int Owned", StringComparison.Ordinal), ios: true, game: true);
        Assert.Contains(diagnostics, found => found.Id == "ABYSS066" && found.GetMessage().StartsWith("Billing.Owned is marked [SwiftImport], and only a package has Swift", StringComparison.Ordinal));

        (_, _, diagnostics) = Build(Simple.Replace("public static long Owned", "public static int Owned", StringComparison.Ordinal), ios: true, allowUnsafe: false);
        Assert.Contains(diagnostics, found => found.Id == "ABYSS067" && found.GetMessage() == "Billing.Owned is marked [SwiftImport], and its package has no Swift in ios/swift for it to call");
    }

    /// <summary>The Swift between the marks of SwiftGlue.g.cs, as a build for iOS takes it.</summary>
    private static string Glue(string generated)
    {
        int start = generated.IndexOf(SwiftGenerator.GlueStart, StringComparison.Ordinal);
        Assert.True(start >= 0, generated);
        start += SwiftGenerator.GlueStart.Length + 1;
        return generated[start..generated.IndexOf(SwiftGenerator.GlueEnd, start, StringComparison.Ordinal)];
    }

    /// <summary>The package's module compiled for this Mac, the Swift written and its own, as a library, swiftc warning of nothing: its path.</summary>
    private static string Compile(string folder, string glue, string swift)
    {
        (int exit, string said) = Swiftc(folder, glue, swift);
        Assert.True(exit == 0, said);
        Assert.DoesNotContain("warning:", said, StringComparison.Ordinal);
        return Path.Combine(folder, "libAcmeBilling.dylib");
    }

    /// <summary>What swiftc says, refusing the module.</summary>
    private static string Refused(string folder, string glue, string swift)
    {
        (int exit, string said) = Swiftc(folder, glue, swift);
        Assert.NotEqual(0, exit);
        return said;
    }

    private static (int Exit, string Said) Swiftc(string folder, string glue, string swift)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "__AbyssGlue.swift"), glue);
        File.WriteAllText(Path.Combine(folder, "Billing.swift"), swift);
        var start = new ProcessStartInfo("xcrun")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = folder,
        };
        foreach (string argument in (string[])["swiftc", "-parse-as-library", "-emit-library", "-swift-version", "5", "-diagnostic-style", "llvm", "-module-name", "AcmeBilling",
            "-o", "libAcmeBilling.dylib", "__AbyssGlue.swift", "Billing.swift"])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + errors.Result);
    }

    private static object? Called(Type type, string method, params object?[] arguments)
    {
        try
        {
            return type.GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, arguments);
        }
        catch (TargetInvocationException thrown) when (thrown.InnerException is not null)
        {
            throw thrown.InnerException;
        }
    }

    private static Exception Thrown(Action call)
    {
        try
        {
            call();
        }
        catch (Exception thrown)
        {
            return thrown;
        }

        throw new Xunit.Sdk.XunitException("nothing was thrown");
    }

    private static (Assembly Package, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Build(string source, bool ios, bool game = false, bool allowUnsafe = true)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: ios ? ["ABYSS_IOS"] : []);
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "SwiftGeneratorTests" + Guid.NewGuid().ToString("N"),
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, parse)],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: allowUnsafe));

        var global = new Dictionary<string, string> { ["build_property.RootNamespace"] = "Acme.Billing", ["build_property.AbyssSwiftModule"] = "AcmeBilling" };
        if (game)
        {
            global["build_property.AbyssGame"] = "true";
        }
        else
        {
            global["build_property.AbyssPackage"] = "true";
            global["build_property.AbyssPackageId"] = "acme.billing";
        }

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create([new SwiftGenerator().AsSourceGenerator()], parseOptions: parse, optionsProvider: new Options(global))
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
        _ = typeof(SwiftImportAttribute).Assembly;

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
