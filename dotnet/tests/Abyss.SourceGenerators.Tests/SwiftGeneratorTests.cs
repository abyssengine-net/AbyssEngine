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

    private const string Purchases = """
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Abyss.Core;

        namespace Acme.Billing;

        public static partial class Purchases
        {
            public static readonly List<string> Heard = [];

            public static readonly List<int> Threads = [];

            [SwiftImport]
            public static partial Task<string> Fetch(string id);

            [SwiftImport]
            public static partial Task<string?> Maybe(string? id);

            [SwiftImport]
            public static partial Task<bool> Buy(string product);

            [SwiftImport]
            public static partial Task<int> Count();

            [SwiftImport]
            public static partial Task<long> Big();

            [SwiftImport]
            public static partial Task<float> Scale();

            [SwiftImport]
            public static partial Task<double> Rate();

            [SwiftImport]
            public static partial Task<byte[]?> Receipt();

            [SwiftImport]
            public static partial Task Acknowledge(string token);

            [SwiftImport]
            public static partial Task<string> Nothing();

            [SwiftImport]
            public static partial void Announce(int times);

            [SwiftExport]
            internal static void Bought(string purchase, int count, bool restored, long at, float scale, double rate, byte[]? receipt, string? note)
            {
                Heard.Add($"{purchase} {count} {restored} {at} {scale} {rate} {(receipt is null ? "null" : string.Join(",", receipt))} {note ?? "null"}");
                Threads.Add(Environment.CurrentManagedThreadId);
            }

            public static class Store
            {
                [SwiftExport]
                public static void Counted(int count)
                {
                    Heard.Add($"counted {count}");
                    Threads.Add(Environment.CurrentManagedThreadId);
                }
            }
        }
        """;

    /// <summary>The package's own Swift that <see cref="Purchases"/>' imports call and that calls its exports.</summary>
    private const string PurchasesSwift = """
        import Foundation

        enum Refusal: Error {
            case empty
        }

        enum Purchases {
            static func fetch(id: String) async throws -> String {
                try await Task.sleep(nanoseconds: 10_000_000)
                if id == "bad" {
                    throw NSError(domain: "billing", code: 1, userInfo: [NSLocalizedDescriptionKey: "no such product"])
                }
                return "product \(id) 💎"
            }

            static func maybe(id: String?) async -> String? { id }

            static func buy(product: String) async throws -> Bool { product == "gems" }

            static func count() async -> Int32 { 42 }

            static func big() async -> Int64 { Int64.min }

            static func scale() async -> Float { 1.5 }

            static func rate() async -> Double { 0.25 }

            static func receipt() async -> Data? { Data([1, 2, 3]) }

            static func acknowledge(token: String) async throws {
                if token.isEmpty {
                    throw Refusal.empty
                }
            }

            static func nothing() async -> String? { nil }

            // One export called from inside this import, then one from each of other threads, in turn.
            static func announce(times: Int32) {
                Purchases.bought(purchase: "inside", count: 0, restored: false, at: 0, scale: 0, rate: 0, receipt: nil, note: nil)
                for i in 1...times {
                    let done = DispatchSemaphore(value: 0)
                    Thread {
                        Purchases.bought(purchase: "thread \(i)", count: i, restored: true, at: Int64(i) * 1_000_000_000_000, scale: Float(i) / 2, rate: Double(i) / 4, receipt: Data([UInt8(i)]), note: "ü \(i)")
                        done.signal()
                    }.start()
                    done.wait()
                }
                Purchases.Store.counted(count: times)
            }

            enum Store {}
        }
        """;

    /// <summary>
    /// Built for iOS, a task import's C# numbers its call and gives Swift the engine's function to
    /// settle it with, its result read as it crosses, nil refused by the function's name; an export's
    /// Swift is a function of its name on the Swift type of its class, labeled as it is, which calls the
    /// C# entry point given as the game starts. Off iOS, a task import without a stand-in finishes with
    /// its result's default.
    /// </summary>
    [Fact]
    public async Task BuiltForIOSATaskIsSettledAndAnExportIsSwifts()
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Purchases, ios: true);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("long __call = global::Abyss.Core.SwiftCalls.Later<string>(static __settled => global::Abyss.Core.SwiftCalls.Text(__settled.Bytes) ?? global::Abyss.Core.SwiftCalls.ReturnedNull<string>(\"Purchases.fetch\"), out global::System.Threading.Tasks.Task<string> __task);", generated, StringComparison.Ordinal);
        Assert.Contains("global::__AbyssSwift.Import0(__p0, global::Abyss.Core.SwiftCalls.LengthOf(__b0), __call, global::Abyss.Core.SwiftCalls.Settle);", generated, StringComparison.Ordinal);
        Assert.Contains("long __call = global::Abyss.Core.SwiftCalls.Later<object?>(static __settled => (object?)null, out global::System.Threading.Tasks.Task<object?> __task);", generated, StringComparison.Ordinal);

        string swift = Glue(generated);
        Assert.Contains("let value: String? = try await __abyssLater(await Purchases.fetch(id: v0))", swift, StringComparison.Ordinal);
        Assert.Contains("let value: Bool = try await __abyssLater(await Purchases.buy(product: v0))", swift, StringComparison.Ordinal);
        Assert.Contains("extension Purchases {\n    static func bought(purchase: String, count: Int32, restored: Bool, at: Int64, scale: Float, rate: Double, receipt: Data?, note: String?) {", swift, StringComparison.Ordinal);
        Assert.Contains("extension Purchases.Store {\n    static func counted(count: Int32) {", swift, StringComparison.Ordinal);
        Assert.Contains("@_cdecl(\"abyss_swift_AcmeBilling_export_0\")", swift, StringComparison.Ordinal);

        (Assembly package, _, _) = Build(Purchases, ios: false);
        Assert.Null(await (Task<string>)package.GetType("Acme.Billing.Purchases")!.GetMethod("Fetch")!.Invoke(null, ["gold"])!);
    }

    /// <summary>
    /// On a Mac, a task import's Swift runs in a Swift task of its own, which settles the call: the C#
    /// task finishes only at the next step, as at a game's next frame, with every kind's value, nil, or
    /// a SwiftException with what Swift threw, a nil refused by name. And Swift's calls to the
    /// package's exports - one from inside an import, three from other threads - run at the next step,
    /// in the order Swift called, on the thread that steps, with what Swift gave. A task function that
    /// gives another kind stops the build at swiftc.
    /// </summary>
    [Fact]
    public async Task OnAMacSwiftSettlesTasksAndCallsExports()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        (Assembly package, string generated, _) = Build(Purchases, ios: true);
        string folder = Path.Combine(Path.GetTempPath(), "abyss-swift-" + Guid.NewGuid().ToString("N"));
        try
        {
            string library = Compile(folder, Glue(generated), PurchasesSwift);
            NativeLibrary.SetDllImportResolver(package, (name, _, _) => name == "AcmeBilling" ? NativeLibrary.Load(library) : 0);
            Type purchases = package.GetType("Acme.Billing.Purchases")!;
            Task Call(string method, params object?[] arguments) => (Task)Called(purchases, method, arguments)!;

            // Settled by Swift on a thread of its own, and finished only as the next frame starts.
            var fetched = (Task<string>)Call("Fetch", "gold");
            await Task.Delay(200);
            Assert.False(fetched.IsCompleted);
            Assert.Equal("product gold 💎", await Stepped(fetched));

            Assert.Equal("no such product", (await Assert.ThrowsAsync<SwiftException>(() => Stepped((Task<string>)Call("Fetch", "bad")))).Message);
            Assert.Null(await Stepped((Task<string?>)Call("Maybe", [null])));
            Assert.Equal("x", await Stepped((Task<string?>)Call("Maybe", "x")));
            Assert.True(await Stepped((Task<bool>)Call("Buy", "gems")));
            Assert.Equal(42, await Stepped((Task<int>)Call("Count")));
            Assert.Equal(long.MinValue, await Stepped((Task<long>)Call("Big")));
            Assert.Equal(1.5f, await Stepped((Task<float>)Call("Scale")));
            Assert.Equal(0.25, await Stepped((Task<double>)Call("Rate")));
            Assert.Equal(new byte[] { 1, 2, 3 }, await Stepped((Task<byte[]?>)Call("Receipt")));
            await Stepped((Task<object?>)Call("Acknowledge", "token"));
            Assert.Equal("Refusal.empty", (await Assert.ThrowsAsync<SwiftException>(() => Stepped((Task<object?>)Call("Acknowledge", string.Empty)))).Message);
            Assert.Contains("Purchases.nothing returned nil", (await Assert.ThrowsAsync<SwiftException>(() => Stepped((Task<string>)Call("Nothing")))).Message, StringComparison.Ordinal);

            // Swift's calls to the exports, asked for and run at the next step, on this thread.
            var heard = (List<string>)purchases.GetField("Heard")!.GetValue(null)!;
            var threads = (List<int>)purchases.GetField("Threads")!.GetValue(null)!;
            Called(purchases, "Announce", 3);
            Assert.Empty(heard);
            Step();
            Assert.Equal(
                [
                    "inside 0 False 0 0 0 null null",
                    "thread 1 1 True 1000000000000 0.5 0.25 1 ü 1",
                    "thread 2 2 True 2000000000000 1 0.5 2 ü 2",
                    "thread 3 3 True 3000000000000 1.5 0.75 3 ü 3",
                    "counted 3",
                ],
                heard);
            Assert.All(threads, thread => Assert.Equal(Environment.CurrentManagedThreadId, thread));

            // A function that gives another kind than its task waits for: swiftc says so.
            string other = PurchasesSwift.Replace("static func buy(product: String) async throws -> Bool { product == \"gems\" }", "static func buy(product: String) async throws -> Int32 { 1 }", StringComparison.Ordinal);
            Assert.Matches(@"__AbyssGlue\.swift:\d+:\d+: error: .*Int32", Refused(Path.Combine(folder, "other"), Glue(generated), other));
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

    private const string Catalog = """
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Abyss.Core;

        namespace Acme.Billing;

        public enum Kind
        {
            Consumable,
            NonConsumable,
        }

        public sealed record Product(string Id, string? Price, Kind Kind, int[] Counts);

        public readonly record struct Spot(int X, int Y);

        public static partial class Catalog
        {
            public static readonly List<string> Heard = [];

            [SwiftImport]
            public static partial Product[] Products(string[] ids);

            [SwiftImport]
            public static partial Product? Find(string id);

            [SwiftImport]
            public static partial Product First();

            [SwiftImport]
            public static partial List<Spot> Moved(List<Spot> spots);

            [SwiftImport]
            public static partial Spot? Maybe(Spot? spot);

            [SwiftImport]
            public static partial Task<Product[]> Later(string[] ids);

            [SwiftImport]
            public static partial Product Broken();

            [SwiftImport]
            public static partial void Announce();

            [SwiftExport]
            internal static void Bought(Product product, List<int> counts) => Heard.Add($"{product.Id} {product.Kind} {string.Join(",", counts)}");
        }
        """;

    /// <summary>The package's own Swift for <see cref="Catalog"/>, reading and writing its JSON with Codable types.</summary>
    private const string CatalogSwift = """
        import Foundation

        enum Kind: String, Codable {
            case consumable, nonConsumable
        }

        struct Product: Codable {
            let id: String
            let price: String?
            let kind: Kind
            let counts: [Int32]
        }

        struct Spot: Codable {
            let x: Int32
            let y: Int32
        }

        enum Catalog {
            static func products(ids: String) throws -> String {
                let asked = try JSONDecoder().decode([String].self, from: Data(ids.utf8))
                let found = asked.map { Product(id: $0, price: $0 == "gems" ? "$0.99" : nil, kind: $0 == "gems" ? .consumable : .nonConsumable, counts: [1, 2]) }
                return String(decoding: try JSONEncoder().encode(found), as: UTF8.self)
            }

            static func find(id: String) -> String? { nil }

            static func first() -> String? { nil }

            static func moved(spots: String) throws -> String {
                let moved = try JSONDecoder().decode([Spot].self, from: Data(spots.utf8)).map { Spot(x: $0.x + 1, y: $0.y) }
                return String(decoding: try JSONEncoder().encode(moved), as: UTF8.self)
            }

            static func maybe(spot: String?) -> String? { spot }

            static func later(ids: String) async throws -> String { try products(ids: ids) }

            static func broken() -> String { "{\"id\": 3" }

            static func announce() {
                let product = Product(id: "gems", price: nil, kind: .nonConsumable, counts: [])
                Catalog.bought(product: String(decoding: try! JSONEncoder().encode(product), as: UTF8.self), counts: "[4,5]")
            }
        }
        """;

    /// <summary>
    /// On a Mac, a class, record, struct, array or list crosses as JSON in a String both ways, read and
    /// written by Swift's Codable types as by the web bridge's shapes: member and enum names
    /// camel-cased, a member Swift leaves out read as its default, a nullable one's nil as null, nil
    /// refused for a result that is not nullable, JSON that is no such value refused with what it was, a
    /// task's read when it finishes, and an export's read before it is asked for.
    /// </summary>
    [Fact]
    public async Task OnAMacClassesCrossAsJson()
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Build(Catalog, ios: true);
        Assert.DoesNotContain(diagnostics, found => found.Severity >= DiagnosticSeverity.Warning);
        Assert.Contains("global::Abyss.Core.JSCalls.Write(__writer => global::__AbyssSwiftJson.Write_", generated, StringComparison.Ordinal);
        Assert.Contains("Catalog.products(ids: __abyssText(a0, l0) ?? \"\")", Glue(generated), StringComparison.Ordinal);
        Assert.Contains("static func bought(product: String, counts: String) {", Glue(generated), StringComparison.Ordinal);
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        (Assembly package, _, _) = Build(Catalog, ios: true);
        string folder = Path.Combine(Path.GetTempPath(), "abyss-swift-" + Guid.NewGuid().ToString("N"));
        try
        {
            string library = Compile(folder, Glue(generated), CatalogSwift);
            NativeLibrary.SetDllImportResolver(package, (name, _, _) => name == "AcmeBilling" ? NativeLibrary.Load(library) : 0);
            Type catalog = package.GetType("Acme.Billing.Catalog")!;
            object? Call(string method, params object?[] arguments) => Called(catalog, method, arguments);
            string Shown(object? product) => product is null ? "null" : $"{product}".Replace("System.Int32[]", string.Join(",", (int[])product.GetType().GetProperty("Counts")!.GetValue(product)!), StringComparison.Ordinal);

            var products = (Array)Call("Products", [new[] { "gems", "coins" }])!;
            Assert.Equal(
                ["Product { Id = gems, Price = $0.99, Kind = Consumable, Counts = 1,2 }", "Product { Id = coins, Price = , Kind = NonConsumable, Counts = 1,2 }"],
                products.Cast<object>().Select(Shown));
            Assert.Null(Call("Find", "x"));
            Assert.Contains("Catalog.first returned nil", Assert.IsType<SwiftException>(Thrown(() => Call("First"))).Message, StringComparison.Ordinal);

            Type spot = package.GetType("Acme.Billing.Spot")!;
            object spots = Activator.CreateInstance(typeof(List<>).MakeGenericType(spot))!;
            spots.GetType().GetMethod("Add")!.Invoke(spots, [Activator.CreateInstance(spot, 1, 2)]);
            Assert.Equal("Spot { X = 2, Y = 2 }", Assert.Single(((System.Collections.IEnumerable)Call("Moved", spots)!).Cast<object>()).ToString());
            Assert.Null(Call("Maybe", [null]));
            Assert.Equal("Spot { X = 3, Y = 4 }", Call("Maybe", Activator.CreateInstance(spot, 3, 4))!.ToString());

            var later = (Task)Call("Later", [new[] { "gems" }])!;
            await StepUntil(later);
            Assert.Equal("Product { Id = gems, Price = $0.99, Kind = Consumable, Counts = 1,2 }", Shown(((Array)later.GetType().GetProperty("Result")!.GetValue(later)!).GetValue(0)));

            Assert.StartsWith("Swift gave {\"id\": 3, which is no Product", Assert.IsType<SwiftException>(Thrown(() => Call("Broken"))).Message, StringComparison.Ordinal);

            var heard = (List<string>)catalog.GetField("Heard")!.GetValue(null)!;
            Call("Announce");
            Step();
            Assert.Equal(["gems NonConsumable 4,5"], heard);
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
    /// not cross, a stand-in that differs, an import outside a package, one of a package with no Swift,
    /// which allows no unsafe code, and an export that is no static method returning nothing.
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

                [SwiftImport]
                public static partial Opaque Made();
            }

            public sealed class Opaque
            {
                private Opaque()
                {
                }

                public int Size { get; }
            }

            [SwiftStandIn(typeof(Billing))]
            public static class BillingInEditor
            {
                public static List<int> Counts(string what) => [];
            }
            """;

        (_, _, IReadOnlyList<Diagnostic> diagnostics) = Build(Wrong, ios: true);
        Assert.Contains(diagnostics, found => found.Id == "ABYSS063" && found.GetMessage().StartsWith("Billing.Whole is marked [SwiftImport]", StringComparison.Ordinal));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS064" && found.GetMessage().Contains("Billing.Counts's parameter what is object", StringComparison.Ordinal));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS064" && found.GetMessage().Contains("Billing.Made's result is Acme.Billing.Opaque, which does not cross to Swift: it cannot be made from Swift's JSON", StringComparison.Ordinal));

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
        Assert.Contains(diagnostics, found => found.Id == "ABYSS067" && found.GetMessage() == "Billing.Owned is marked [SwiftImport], and its package has no Swift in ios/swift for it to cross to");

        const string Exports = """
            using System.Collections.Generic;
            using Abyss.Core;

            namespace Acme.Billing;

            public class Purchases
            {
                [SwiftExport]
                public void Bought(string purchase) { }

                [SwiftExport]
                public static int Counted(int count) => count;

                [SwiftExport]
                public static void Listed(object counts) { }

                [SwiftExport]
                public static void Fine(string purchase) { }
            }
            """;
        (_, _, diagnostics) = Build(Exports, ios: true);
        Assert.Contains(diagnostics, found => found.Id == "ABYSS068" && found.GetMessage().StartsWith("Purchases.Bought is marked [SwiftExport], so Swift calls it", StringComparison.Ordinal));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS068" && found.GetMessage().StartsWith("Purchases.Counted is marked [SwiftExport]", StringComparison.Ordinal));
        Assert.Contains(diagnostics, found => found.Id == "ABYSS064" && found.GetMessage().Contains("Purchases.Listed's parameter counts is object", StringComparison.Ordinal));
        (_, _, diagnostics) = Build(Exports, ios: true, game: true);
        Assert.Contains(diagnostics, found => found.Id == "ABYSS066" && found.GetMessage().StartsWith("Purchases.Fine is marked [SwiftExport], and only a package has Swift", StringComparison.Ordinal));
    }

    /// <summary>What Swift settled and called taken, as a game's frame takes it.</summary>
    private static void Step() =>
        typeof(SwiftCalls).GetMethod("Step", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);

    /// <summary>A task stepped until Swift has settled it, as frames go by.</summary>
    private static async Task<T> Stepped<T>(Task<T> task)
    {
        var waited = Stopwatch.StartNew();
        while (!task.IsCompleted && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(5);
            Step();
        }

        Assert.True(task.IsCompleted, "Swift settled nothing");
        return await task;
    }

    /// <summary>A task stepped until Swift has settled it, of whatever result.</summary>
    private static async Task StepUntil(Task task)
    {
        var waited = Stopwatch.StartNew();
        while (!task.IsCompleted && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(5);
            Step();
        }

        Assert.True(task.IsCompleted, "Swift settled nothing");
        await task;
    }

    /// <summary>The Swift between the marks of SwiftGlue.g.cs, as a build for iOS takes it.</summary>
    private static string Glue(string generated)
    {
        int start = generated.IndexOf(SwiftGenerator.GlueStart, StringComparison.Ordinal);
        Assert.True(start >= 0, generated);
        start += SwiftGenerator.GlueStart.Length + 1;
        // Its lines end as the machine that ran the generator ends them: Windows' \r\n there.
        return generated[start..generated.IndexOf(SwiftGenerator.GlueEnd, start, StringComparison.Ordinal)].ReplaceLineEndings("\n");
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
        _ = typeof(System.Text.Json.Utf8JsonWriter).Assembly;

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
