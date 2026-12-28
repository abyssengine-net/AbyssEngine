using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Shape = Abyss.SourceGenerators.JSGenerator.Shape;
using ShapeKind = Abyss.SourceGenerators.JSGenerator.ShapeKind;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes both halves of a package's <c>[SwiftImport]</c> methods: the C# body, which on iOS calls a C
/// entry point of the package's Swift module and elsewhere the class's stand-in, or the result's
/// default, said once; and the Swift of that entry point, which calls the static Swift function of the
/// method's name, camel-cased, of the Swift type named after its class, its parameters labeled with
/// their names. And both halves of its <c>[SwiftExport]</c> methods: the Swift function of the
/// method's name its Swift calls, and the C# entry point that function calls.
/// </summary>
/// <remarks>
/// <para>
/// No name is a string at a call site, as for <c>[JavaImport]</c> (<see cref="JavaGenerator"/>): the
/// Swift a method calls is written as Swift code and compiled with the package's own, so a function
/// that is not there, or takes or gives another type, stops the build at swiftc rather than the game.
/// A generator writes only C#: the Swift is the text of a comment of <c>SwiftGlue.g.cs</c>, between
/// <see cref="GlueStart"/> and <see cref="GlueEnd"/>, which a build for iOS has the compiler write to
/// disk and takes from there (<c>dotnet/build/Abyss.IOS.targets</c>).
/// </para>
/// <para>
/// An entry point is named after the package's Swift module, which the build gives
/// (<c>AbyssSwiftModule</c>, written into each package's project by
/// <c>dotnet/build/AbyssWritePackageProjects.cs</c>), and numbered: <c>abyss_swift_AcmeBilling_0</c>.
/// The C# calls it straight, as a package's native library is called, which the build links in.
/// </para>
/// <para>
/// A string or an array crosses as a pointer and a length, -1 for nil, read where it lies by the side
/// it is given to; what Swift gives back it allocates, for the C# to free. A class, record, struct,
/// array or list crosses as JSON in a string, which the C# writes and reads as the web bridge's shapes
/// do (<see cref="JSGenerator"/>) and Swift's are all strings. A <c>Task</c> import's entry
/// point starts a Swift task and returns, and the task settles the call through a C function of the
/// engine's it is given (<c>SwiftCalls.Settle</c>). An export's Swift calls a C# entry point whose
/// address the package's C# gives its Swift as the game starts, from a module initializer.
/// </para>
/// <para>
/// The C# is under <c>#if ABYSS_IOS</c>, which only a build for iOS defines; its pointers take unsafe
/// code, which a package with Swift allows (<c>dotnet/build/AbyssWritePackageProjects.cs</c>).
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class SwiftGenerator : IIncrementalGenerator
{
    /// <summary>Where the Swift of <c>SwiftGlue.g.cs</c> starts, which a build for iOS takes it from.</summary>
    public const string GlueStart = "/*abyss:swift";

    /// <summary>Where the Swift of <c>SwiftGlue.g.cs</c> ends.</summary>
    public const string GlueEnd = "abyss:swift*/";

    private const string ImportAttribute = "Abyss.Core.SwiftImportAttribute";
    private const string ExportAttribute = "Abyss.Core.SwiftExportAttribute";
    private const string StandInAttribute = "Abyss.Core.SwiftStandInAttribute";
    private const string Calls = "global::Abyss.Core.SwiftCalls";
    private const string Entries = "global::__AbyssSwift";
    private const string JS = "global::Abyss.Core.JSCalls";
    private const string JsonHelper = "global::__AbyssSwiftJson";

    /// <summary>The C function a Swift task settles a call with, as Swift spells its type: <c>SwiftCalls.Settle</c>'s.</summary>
    private const string SettleType = "@convention(c) (Int64, UInt8, Int64, Double, UnsafePointer<UInt8>?, Int32) -> Void";

    /// <summary>What does cross, for a diagnostic that says what does not.</summary>
    private const string Crossed = "bool, int, long, float, double, string and byte[] do, and so do classes, records, structs, arrays and lists, as JSON";

    private static readonly SymbolDisplayFormat Emitted = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>
    /// Swift's words an argument's label cannot be without backticks; any other of its words can, and
    /// swiftc warns of backticks around one.
    /// </summary>
    private static readonly HashSet<string> LabelKeywords = ["inout", "var", "let"];

    /// <summary>Swift's words a member's name after a dot cannot be without backticks: <c>Billing.`init`()</c>.</summary>
    private static readonly HashSet<string> MemberKeywords = ["init", "self", "Type", "Protocol"];

    /// <summary>Swift's words a value's name cannot be without backticks, as a parameter's is in a function's body.</summary>
    private static readonly HashSet<string> ValueKeywords =
    [
        "associatedtype", "class", "deinit", "enum", "extension", "fileprivate", "func", "import", "init", "inout", "internal",
        "let", "open", "operator", "private", "precedencegroup", "protocol", "public", "rethrows", "static", "struct",
        "subscript", "typealias", "var", "break", "case", "catch", "continue", "default", "defer", "do", "else",
        "fallthrough", "for", "guard", "if", "in", "repeat", "return", "throw", "switch", "where", "while", "Any", "as",
        "await", "false", "is", "nil", "self", "Self", "super", "throws", "true", "try",
    ];

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<SwiftMethod> imports = context.SyntaxProvider.ForAttributeWithMetadataName(
            ImportAttribute,
            predicate: static (node, _) => node is MethodDeclarationSyntax,
            transform: static (ctx, _) => Interpret(ctx));
        IncrementalValuesProvider<StandIn> standIns = context.SyntaxProvider.ForAttributeWithMetadataName(
            StandInAttribute,
            predicate: static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax,
            transform: static (ctx, _) => InterpretStandIn(ctx));
        IncrementalValuesProvider<SwiftExport> exports = context.SyntaxProvider.ForAttributeWithMetadataName(
            ExportAttribute,
            predicate: static (node, _) => node is MethodDeclarationSyntax,
            transform: static (ctx, _) => InterpretExport(ctx));
        IncrementalValueProvider<Project> project = context.AnalyzerConfigOptionsProvider
            .Combine(context.CompilationProvider.Select(static (compilation, _) => compilation.Options is CSharpCompilationOptions { AllowUnsafe: true }))
            .Select(static (input, _) => new Project(
                Projects.KindOf(input.Left.GlobalOptions),
                Projects.SwiftModuleOf(input.Left.GlobalOptions) ?? Projects.NamespaceOf(input.Left.GlobalOptions)?.Replace(".", string.Empty),
                input.Right));

        context.RegisterSourceOutput(imports.Collect().Combine(standIns.Collect()).Combine(exports.Collect()).Combine(project), static (spc, input) =>
        {
            (((ImmutableArray<SwiftMethod> methods, ImmutableArray<StandIn> stand), ImmutableArray<SwiftExport> exported), Project kind) = input;
            Emit(spc, methods, stand, exported, kind);
        });
    }

    private static SwiftMethod Interpret(GeneratorAttributeSyntaxContext context)
    {
        var diagnostics = new List<Diagnostic>();
        var method = (IMethodSymbol)context.TargetSymbol;
        var syntax = (MethodDeclarationSyntax)context.TargetNode;
        Location location = method.Locations.FirstOrDefault() ?? syntax.GetLocation();
        INamedTypeSymbol type = method.ContainingType;
        string shown = type.Name + "." + method.Name;

        bool plain = method.IsStatic
            && !method.IsGenericMethod
            && !JSGenerator.InGeneric(type)
            && method.Parameters.All(parameter => parameter.RefKind == RefKind.None);
        bool declaration = syntax.Modifiers.Any(SyntaxKind.PartialKeyword) && syntax.Body is null && syntax.ExpressionBody is null;
        ImmutableArray<TypeNest> nesting = plain && declaration ? JSGenerator.Nesting(type) : default;
        if (nesting.IsDefault)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.SwiftImportMustBePartial, location, shown));
            return SwiftMethod.Failed(location, diagnostics);
        }

        // The result: nothing, a value, or a task a Swift task settles, of either.
        bool broken = false;
        Crossing result = Crossing.Void;
        ITypeSymbol? valued = method.ReturnsVoid ? null : method.ReturnType;
        bool later = false;
        if (method.ReturnType is INamedTypeSymbol { Name: "Task", ContainingNamespace: { } taskSpace } task
            && taskSpace.ToDisplayString() == "System.Threading.Tasks")
        {
            later = true;
            valued = task.TypeArguments.Length == 1 ? task.TypeArguments[0] : null;
        }

        Shape? resultJson = null;
        if (valued is not null)
        {
            if (WayOf(valued, read: true, out string why) is { } way)
            {
                (result, resultJson) = (way.Kind, way.Json);
            }
            else
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.SwiftTypeDoesNotCross, location, shown, "result", valued.ToDisplayString(), why));
                broken = true;
            }
        }

        var parameters = new List<SwiftParameter>();
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (ParameterOf(parameter, read: false, out string why) is { } crossing)
            {
                parameters.Add(crossing);
            }
            else
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.SwiftTypeDoesNotCross, parameter.Locations.FirstOrDefault() ?? location, shown, "parameter " + parameter.Name, parameter.Type.ToDisplayString(), why));
                broken = true;
            }
        }

        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : null;
        return new SwiftMethod(
            JSGenerator.Display(type),
            type.Name,
            nesting,
            ns,
            method.Name,
            JSGenerator.Camel(method.Name),
            SwiftTypeOf(type),
            JSGenerator.Keywords(method.DeclaredAccessibility),
            method.ReturnsVoid ? "void" : method.ReturnType.ToDisplayString(Emitted),
            valued?.ToDisplayString(Emitted),
            result,
            resultJson,
            later,
            valued?.NullableAnnotation != NullableAnnotation.NotAnnotated,
            parameters.ToImmutableArray(),
            JSGenerator.Signature(method),
            location,
            broken,
            diagnostics.ToImmutableArray());
    }

    /// <summary>
    /// A parameter as it crosses to Swift, its JSON read where it comes from Swift; null, and
    /// <paramref name="why"/>, for one that does not. A string, an array or a value as JSON that it says
    /// is never null is Swift's <c>String</c> or <c>Data</c>; one that may be is an optional.
    /// </summary>
    private static SwiftParameter? ParameterOf(IParameterSymbol parameter, bool read, out string why)
    {
        if (WayOf(parameter.Type, read, out why) is not { } way || parameter.IsParams)
        {
            return null;
        }

        bool nullable = way.Json is { } shape
            ? shape.Kind == ShapeKind.Nullable || (JSGenerator.IsReference(shape) && parameter.Type.NullableAnnotation != NullableAnnotation.NotAnnotated)
            : parameter.Type.NullableAnnotation != NullableAnnotation.NotAnnotated;
        return new SwiftParameter(parameter.Name, parameter.Type.ToDisplayString(Emitted), way.Kind, nullable, way.Json);
    }

    /// <summary>
    /// How a type crosses to Swift: as Swift's own of its kind, or a class, record, struct, array or list
    /// as JSON in a <c>String</c>, written and read as the web bridge's are; null, and
    /// <paramref name="why"/>, for one that does not, or that cannot be made from Swift's where it is
    /// <paramref name="read"/>.
    /// </summary>
    private static Way? WayOf(ITypeSymbol type, bool read, out string why)
    {
        why = string.Empty;
        if (CrossingOf(type) is { } crossing)
        {
            return new Way(crossing, null);
        }

        Shape? shape = JSGenerator.ShapeOf(type, 0, ImmutableHashSet<string>.Empty);
        if (shape is not ({ Kind: ShapeKind.Object or ShapeKind.Array or ShapeKind.List } or { Kind: ShapeKind.Nullable, Element.Kind: ShapeKind.Object }))
        {
            why = Crossed;
            return null;
        }

        if (read && !shape.Readable)
        {
            why = "it cannot be made from Swift's JSON: it has no public constructor whose parameters are its members, and no parameterless one";
            return null;
        }

        return new Way(Crossing.Json, shape);
    }

    /// <summary>What a type crosses to Swift as; null for one that does not.</summary>
    private static Crossing? CrossingOf(ITypeSymbol type) => type switch
    {
        { SpecialType: SpecialType.System_Boolean } => Crossing.Bool,
        { SpecialType: SpecialType.System_Int32 } => Crossing.Int,
        { SpecialType: SpecialType.System_Int64 } => Crossing.Long,
        { SpecialType: SpecialType.System_Single } => Crossing.Float,
        { SpecialType: SpecialType.System_Double } => Crossing.Double,
        { SpecialType: SpecialType.System_String } => Crossing.String,
        IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte } => Crossing.Bytes,
        _ => null,
    };

    /// <summary>A class as Swift names its type: <c>Billing.Store</c> for a class inside another.</summary>
    private static string SwiftTypeOf(INamedTypeSymbol type) =>
        type.ContainingType is { } outer ? SwiftTypeOf(outer) + "." + type.Name : type.Name;

    private static StandIn InterpretStandIn(GeneratorAttributeSyntaxContext context)
    {
        var type = (INamedTypeSymbol)context.TargetSymbol;
        string? of = context.Attributes
            .Where(attribute => attribute.ConstructorArguments.Length == 1)
            .Select(attribute => attribute.ConstructorArguments[0].Value as INamedTypeSymbol)
            .Where(target => target is not null)
            .Select(target => JSGenerator.Display(target!))
            .FirstOrDefault();
        ImmutableArray<StandInMethod> methods = type.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(method => method.MethodKind == MethodKind.Ordinary && method.IsStatic
                && method.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)
            .Select(method => new StandInMethod(method.Name, JSGenerator.Signature(method), method.Locations.FirstOrDefault() ?? Location.None))
            .ToImmutableArray();
        return new StandIn(of, JSGenerator.Display(type), JSGenerator.Reachable(type), methods);
    }

    private static SwiftExport InterpretExport(GeneratorAttributeSyntaxContext context)
    {
        var diagnostics = new List<Diagnostic>();
        var method = (IMethodSymbol)context.TargetSymbol;
        Location location = method.Locations.FirstOrDefault() ?? context.TargetNode.GetLocation();
        INamedTypeSymbol type = method.ContainingType;
        string shown = type.Name + "." + method.Name;

        // Called by name from the generated entry point, outside its class: reachable from there.
        bool plain = method.IsStatic
            && method.ReturnsVoid
            && !method.IsGenericMethod
            && !JSGenerator.InGeneric(type)
            && method.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal
            && JSGenerator.Reachable(type)
            && method.Parameters.All(parameter => parameter.RefKind == RefKind.None);
        if (!plain)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.SwiftExportMustBeStatic, location, shown));
            return SwiftExport.Failed(location, diagnostics);
        }

        var parameters = new List<SwiftParameter>();
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (ParameterOf(parameter, read: true, out string why) is { } crossing)
            {
                parameters.Add(crossing);
            }
            else
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.SwiftTypeDoesNotCross, parameter.Locations.FirstOrDefault() ?? location, shown, "parameter " + parameter.Name, parameter.Type.ToDisplayString(), why));
            }
        }

        if (diagnostics.Count > 0)
        {
            return SwiftExport.Failed(location, diagnostics);
        }

        return new SwiftExport(
            JSGenerator.Display(type) + "." + method.Name,
            shown,
            JSGenerator.Camel(method.Name),
            SwiftTypeOf(type),
            parameters.ToImmutableArray(),
            location,
            ImmutableArray<Diagnostic>.Empty);
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<SwiftMethod> methods, ImmutableArray<StandIn> standIns, ImmutableArray<SwiftExport> exported, Project project)
    {
        foreach (Diagnostic diagnostic in methods.SelectMany(method => method.Diagnostics).Concat(exported.SelectMany(method => method.Diagnostics)))
        {
            context.ReportDiagnostic(diagnostic);
        }

        ImmutableArray<SwiftMethod> imports = methods.Where(method => !method.Nesting.IsDefault).ToImmutableArray();
        ImmutableArray<SwiftExport> exports = exported.Where(method => method.Method.Length > 0).ToImmutableArray();
        if (project.Kind != ProjectKind.Package || project.Module is null)
        {
            // Only a package has Swift of its own to call, and to call it: its ios folder.
            foreach ((Location location, string name, string attribute) in Marked(imports, exports))
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.SwiftImportOutsidePackage, location, name, attribute));
            }

            return;
        }

        // Its strings cross by pointers, which only a package with Swift allows: one without has
        // nothing to call, and its methods throw.
        bool callable = project.AllowsUnsafe;
        if (!callable)
        {
            foreach ((Location location, string name, string attribute) in Marked(imports, exports))
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.SwiftWithoutSwift, location, name, attribute));
            }

            exports = ImmutableArray<SwiftExport>.Empty;
        }

        // Each entry point numbered; the Swift written for every package, even one with nothing to
        // call, so a build never takes what an earlier one wrote.
        var numbered = new List<(SwiftMethod Method, int Index)>();
        foreach (SwiftMethod method in imports.Where(method => callable && !method.Broken))
        {
            numbered.Add((method, numbered.Count));
        }

        var swift = new IndentedWriter();
        Glue(swift, numbered, exports, project.Module);
        context.AddSource("SwiftGlue.g.cs", GlueSource(swift.ToString()));
        if (imports.IsEmpty && exports.IsEmpty)
        {
            return;
        }

        var w = new IndentedWriter();
        w.Line("// <auto-generated/>");
        w.Line("// The package's [SwiftImport] methods, which call its Swift on iOS and their stand-ins elsewhere,");
        w.Line("// and the entry points its Swift calls its [SwiftExport] methods by.");
        w.Line("#nullable enable");
        w.Line("#pragma warning disable CS1591, CA2255");
        w.Blank();
        foreach (IGrouping<string, SwiftMethod> owner in imports.GroupBy(method => method.Type))
        {
            SwiftMethod first = owner.First();
            if (first.Namespace is not null)
            {
                w.Line($"namespace {first.Namespace}");
                w.Open();
            }

            foreach (TypeNest nest in first.Nesting)
            {
                w.Line($"partial {nest.Keyword} {nest.Name}");
                w.Open();
            }

            foreach (SwiftMethod method in owner)
            {
                int index = numbered.FindIndex(each => ReferenceEquals(each.Method, method));
                Body(w, method, index < 0 ? -1 : numbered[index].Index, StandInOf(context, method, standIns));
            }

            foreach (TypeNest _ in first.Nesting)
            {
                w.Close();
            }

            if (first.Namespace is not null)
            {
                w.Close();
            }

            w.Blank();
        }

        if (numbered.Count == 0 && exports.IsEmpty)
        {
            context.AddSource("SwiftBridge.g.cs", w.ToString());
            return;
        }

        // How what crosses as JSON is written and read, each shape once, as the web bridge writes and reads it.
        var shapes = new Dictionary<string, Shape>();
        foreach (Shape shape in numbered.SelectMany(each => each.Method.Parameters.Select(parameter => parameter.Json).Append(each.Method.ResultJson))
            .Concat(exports.SelectMany(each => each.Parameters.Select(parameter => parameter.Json))).OfType<Shape>())
        {
            JSGenerator.Gather(shape, shapes);
        }

        EmitJson(context, shapes);

        // The entry points, as the C# calls them: straight, as a package's native library's are.
        w.Line("#if ABYSS_IOS");
        w.Line("internal static unsafe class __AbyssSwift");
        w.Open();
        foreach ((SwiftMethod method, int index) in numbered)
        {
            string parameters = string.Concat(method.Parameters.Select((parameter, at) => Pointed(parameter.Kind)
                ? $"byte* __a{at}, int __l{at}, "
                : $"{Native(parameter.Kind)} __a{at}, "));
            string ends;
            string returns = "void";
            if (method.Later)
            {
                ends = "long __call, nint __settle";
            }
            else
            {
                string result = Pointed(method.Result) ? "byte** __result, int* __resultLength, " : string.Empty;
                ends = result + "byte** __error, int* __errorLength";
                returns = Pointed(method.Result) || method.Result == Crossing.Void ? "void" : Native(method.Result);
            }

            w.Line($"[global::System.Runtime.InteropServices.DllImport({JSGenerator.Literal(project.Module)}, EntryPoint = {JSGenerator.Literal(EntryPoint(project.Module, index))})]");
            w.Line($"internal static extern {returns} Import{index}({parameters}{ends});");
        }

        for (int index = 0; index < exports.Length; index++)
        {
            w.Line($"[global::System.Runtime.InteropServices.DllImport({JSGenerator.Literal(project.Module)}, EntryPoint = {JSGenerator.Literal(ExportPoint(project.Module, index))})]");
            w.Line($"internal static extern void Bind{index}(nint function);");
        }

        w.Close();
        if (!exports.IsEmpty)
        {
            w.Blank();
            Exports(w, exports);
        }

        w.Line("#endif");
        context.AddSource("SwiftBridge.g.cs", w.ToString());
    }

    /// <summary>How each value that crosses to Swift as JSON is written and read, as the web bridge writes and reads it.</summary>
    private static void EmitJson(SourceProductionContext context, Dictionary<string, Shape> shapes)
    {
        if (shapes.Count == 0)
        {
            return;
        }

        var w = new IndentedWriter();
        w.Line("// <auto-generated/>");
        w.Line("// How what the package's Swift takes and gives as JSON is written and read.");
        w.Line("#nullable enable");
        w.Line("#pragma warning disable CS0168, CS0219, CS1591, CS8600, CS8601, CS8602, CS8603, CS8604, CS8619, CS8625");
        w.Blank();
        w.Line("#if ABYSS_IOS");
        w.Line("internal static class __AbyssSwiftJson");
        w.Open();
        foreach (Shape shape in shapes.Values.OrderBy(shape => shape.Key, StringComparer.Ordinal))
        {
            JSGenerator.Writer(w, shape);
            JSGenerator.Reader(w, shape);
        }

        w.Close();
        w.Line("#endif");
        context.AddSource("SwiftJson.g.cs", w.ToString());
    }

    /// <summary>Each method marked, by where it is, its name and its attribute's: for what refuses them all alike.</summary>
    private static IEnumerable<(Location Location, string Name, string Attribute)> Marked(ImmutableArray<SwiftMethod> imports, ImmutableArray<SwiftExport> exports) =>
        imports.Select(method => (method.Location, method.ClassName + "." + method.Name, "SwiftImport"))
            .Concat(exports.Select(method => (method.Location, method.Shown, "SwiftExport")));

    /// <summary>The C# file that carries the Swift, as a comment between the marks a build for iOS takes it from.</summary>
    private static string GlueSource(string swift) =>
        "// <auto-generated/>\n"
        + "// The Swift half of the package's [SwiftImport] and [SwiftExport] methods, which a build for iOS\n"
        + "// compiles with its own Swift (dotnet/build/Abyss.IOS.targets), taken from between the marks below.\n"
        + GlueStart + "\n" + swift + GlueEnd + "\n";

    /// <summary>An import's entry point's C name: the module's, and the method's number.</summary>
    private static string EntryPoint(string module, int index) => $"abyss_swift_{module}_{index}";

    /// <summary>The C name of what an export's C# entry point is given to its Swift by: the module's, and the method's number.</summary>
    private static string ExportPoint(string module, int index) => $"abyss_swift_{module}_export_{index}";

    /// <summary>The method of a stand-in of the method's class that answers it, where one does; said where one differs.</summary>
    private static string? StandInOf(SourceProductionContext context, SwiftMethod method, ImmutableArray<StandIn> standIns)
    {
        foreach (StandIn standIn in standIns.Where(each => each.Of == method.Type))
        {
            StandInMethod? same = standIn.Methods.FirstOrDefault(each => each.Name == method.Name && each.Signature == method.Signature)
                ?? standIn.Methods.FirstOrDefault(each => each.Name == method.Name);
            if (same is null)
            {
                continue;
            }

            if (same.Signature != method.Signature || !standIn.Reachable)
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.SwiftStandInDiffers, same.Location, standIn.Type.Replace("global::", string.Empty) + "." + same.Name, method.ClassName + "." + method.Name, same.Signature, method.Signature));
                continue;
            }

            return standIn.Type + "." + same.Name;
        }

        return null;
    }

    private static void Body(IndentedWriter w, SwiftMethod method, int index, string? standIn)
    {
        string parameters = string.Join(", ", method.Parameters.Select(parameter => parameter.Emitted + " " + JSGenerator.Identifier(parameter.Name)));
        string arguments = string.Join(", ", method.Parameters.Select(parameter => JSGenerator.Identifier(parameter.Name)));
        w.Line($"{method.Accessibility} static partial {method.ReturnEmitted} {method.Name}({parameters})");
        w.Open();
        if (method.Broken || index < 0)
        {
            w.Line($"throw new global::System.NotSupportedException(\"{method.ClassName}.{method.Name} has what does not cross to Swift: the build says what\");");
            w.Close();
            return;
        }

        bool gives = method.Later || method.Result != Crossing.Void;
        w.Line("#if ABYSS_IOS");

        // A string, an array or a value as JSON it says is never null, given null all the same: refused
        // here, as Swift's String and Data cannot be nil.
        foreach (SwiftParameter parameter in method.Parameters.Where(parameter => Pointed(parameter.Kind) && !parameter.Nullable && (parameter.Json is null || JSGenerator.IsReference(parameter.Json))))
        {
            w.Line($"global::System.ArgumentNullException.ThrowIfNull({JSGenerator.Identifier(parameter.Name)});");
        }

        string named = JSGenerator.Literal(method.SwiftType + "." + method.SwiftName);
        if (method.Later)
        {
            // Numbered before it is called: Swift may settle it before the call returns.
            string value = method.ValueEmitted ?? "object?";
            w.Line($"long __call = {Calls}.Later<{value}>(static __settled => {Read(method, named)}, out global::System.Threading.Tasks.Task<{value}> __task);");
        }

        w.Line("unsafe");
        w.Open();
        var given = new List<string>();
        for (int at = 0; at < method.Parameters.Length; at++)
        {
            SwiftParameter parameter = method.Parameters[at];
            string name = JSGenerator.Identifier(parameter.Name);
            switch (parameter.Kind)
            {
                case Crossing.String:
                    w.Line($"byte[]? __b{at} = {Calls}.Utf8({name});");
                    given.Add($"__p{at}, {Calls}.LengthOf(__b{at})");
                    break;
                case Crossing.Bytes:
                    w.Line($"byte[]? __b{at} = {name};");
                    given.Add($"__p{at}, {Calls}.LengthOf(__b{at})");
                    break;
                case Crossing.Json:
                    string written = $"{JS}.Write(__writer => {JsonHelper}.Write_{parameter.Json!.Key}(__writer, {name}))";
                    w.Line($"byte[]? __b{at} = {Calls}.Utf8({(parameter.Nullable ? $"{name} is null ? null : {written}" : written)});");
                    given.Add($"__p{at}, {Calls}.LengthOf(__b{at})");
                    break;
                case Crossing.Bool:
                    given.Add($"{name} ? (byte)1 : (byte)0");
                    break;
                default:
                    given.Add(name);
                    break;
            }
        }

        bool bytesOut = !method.Later && Pointed(method.Result);
        if (method.Later)
        {
            given.Add($"__call, {Calls}.Settle");
        }
        else
        {
            if (bytesOut)
            {
                w.Line("byte* __result = null;");
                w.Line("int __resultLength = -1;");
                given.Add("&__result, &__resultLength");
            }

            w.Line("byte* __error = null;");
            w.Line("int __errorLength = 0;");
            given.Add("&__error, &__errorLength");
            if (gives && !bytesOut)
            {
                w.Line($"{Native(method.Result)} __value;");
            }
        }

        for (int at = 0; at < method.Parameters.Length; at++)
        {
            if (Pointed(method.Parameters[at].Kind))
            {
                w.Line($"fixed (byte* __p{at} = __b{at})");
            }
        }

        string call = $"{Entries}.Import{index}({string.Join(", ", given)})";
        w.Open();
        w.Line(!method.Later && gives && !bytesOut ? $"__value = {call};" : call + ";");
        w.Close();
        if (method.Later)
        {
            w.Line("return __task;");
        }
        else
        {
            w.Line($"{Calls}.ThrowIfThrew(__error, __errorLength);");
            switch (method.Result)
            {
                case Crossing.Void:
                    break;
                case Crossing.String:
                    w.Line(method.Nullable
                        ? $"return {Calls}.TakeString(__result, __resultLength);"
                        : $"return {Calls}.TakeString(__result, __resultLength) ?? {Calls}.ReturnedNull<string>({named});");
                    break;
                case Crossing.Bytes:
                    w.Line(method.Nullable
                        ? $"return {Calls}.TakeBytes(__result, __resultLength);"
                        : $"return {Calls}.TakeBytes(__result, __resultLength) ?? {Calls}.ReturnedNull<byte[]>({named});");
                    break;
                case Crossing.Json:
                    // Swift's nil is JSON's null where the result may be null, and refused where it may not.
                    w.Line($"return {Calls}.ReadJson({Calls}.TakeString(__result, __resultLength), {JsonHelper}.Read_{method.ResultJson!.Key}, {(method.Nullable ? "null" : named)})!;");
                    break;
                case Crossing.Bool:
                    w.Line("return __value != 0;");
                    break;
                default:
                    w.Line("return __value;");
                    break;
            }
        }

        w.Close();
        w.Line("#else");
        if (standIn is not null)
        {
            w.Line((gives ? "return " : string.Empty) + $"{standIn}({arguments});");
        }
        else
        {
            w.Line($"{Calls}.NotAnswered({JSGenerator.Literal(method.ClassName + "." + method.Name)});");
            w.Line(!gives ? "return;"
                : !method.Later ? "return default!;"
                : method.ValueEmitted is null ? "return global::System.Threading.Tasks.Task.CompletedTask;"
                : $"return global::System.Threading.Tasks.Task.FromResult<{method.ValueEmitted}>(default!);");
        }

        w.Line("#endif");
        w.Close();
    }

    /// <summary>What a task's result is read from of what Swift settled it with: Swift's nil refused where the result is not nullable.</summary>
    private static string Read(SwiftMethod method, string named) => method.Result switch
    {
        Crossing.Void => "(object?)null",
        Crossing.Bool => "__settled.Integer != 0",
        Crossing.Int => "(int)__settled.Integer",
        Crossing.Long => "__settled.Integer",
        Crossing.Float => "(float)__settled.Real",
        Crossing.Double => "__settled.Real",
        Crossing.String => method.Nullable
            ? $"{Calls}.Text(__settled.Bytes)"
            : $"{Calls}.Text(__settled.Bytes) ?? {Calls}.ReturnedNull<string>({named})",
        Crossing.Json => $"{Calls}.ReadJson({Calls}.Text(__settled.Bytes), {JsonHelper}.Read_{method.ResultJson!.Key}, {(method.Nullable ? "null" : named)})!",
        _ => method.Nullable
            ? "__settled.Bytes"
            : $"__settled.Bytes ?? {Calls}.ReturnedNull<byte[]>({named})",
    };

    /// <summary>
    /// The C# entry points of the package's <c>[SwiftExport]</c> methods, given to its Swift as the game
    /// starts: each reads what Swift gave it, on the thread Swift called on, and asks for the method at
    /// the next frame.
    /// </summary>
    private static void Exports(IndentedWriter w, ImmutableArray<SwiftExport> exports)
    {
        w.Line("internal static unsafe class __AbyssSwiftExports");
        w.Open();
        w.Line("/// <summary>The package's [SwiftExport] methods' entry points, given to its Swift as the game starts.</summary>");
        w.Line("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        w.Line("internal static void Exports()");
        w.Open();
        for (int index = 0; index < exports.Length; index++)
        {
            string pointer = "delegate* unmanaged<" + string.Concat(exports[index].Parameters.Select(parameter => Pointed(parameter.Kind) ? "byte*, int, " : Native(parameter.Kind) + ", ")) + "void>";
            w.Line($"{Entries}.Bind{index}((nint)({pointer})&Export{index});");
        }

        w.Close();
        for (int index = 0; index < exports.Length; index++)
        {
            SwiftExport method = exports[index];
            string parameters = string.Join(", ", method.Parameters.Select((parameter, at) => Pointed(parameter.Kind)
                ? $"byte* __a{at}, int __l{at}"
                : $"{Native(parameter.Kind)} __a{at}"));
            w.Blank();
            w.Line("[global::System.Runtime.InteropServices.UnmanagedCallersOnly]");
            w.Line($"private static void Export{index}({parameters})");
            w.Open();
            w.Line("try");
            w.Open();
            var arguments = new List<string>();
            for (int at = 0; at < method.Parameters.Length; at++)
            {
                switch (method.Parameters[at].Kind)
                {
                    case Crossing.String:
                        w.Line($"string? __v{at} = {Calls}.ReadString(__a{at}, __l{at});");
                        arguments.Add($"__v{at}!");
                        break;
                    case Crossing.Bytes:
                        w.Line($"byte[]? __v{at} = {Calls}.ReadBytes(__a{at}, __l{at});");
                        arguments.Add($"__v{at}!");
                        break;
                    case Crossing.Json:
                        // Read on Swift's thread, while Swift holds its bytes, before the method is asked for.
                        w.Line($"var __v{at} = {Calls}.ReadJson({Calls}.ReadString(__a{at}, __l{at}), {JsonHelper}.Read_{method.Parameters[at].Json!.Key}, null);");
                        arguments.Add($"__v{at}!");
                        break;
                    case Crossing.Bool:
                        arguments.Add($"__a{at} != 0");
                        break;
                    default:
                        arguments.Add($"__a{at}");
                        break;
                }
            }

            w.Line($"{Calls}.Later({JSGenerator.Literal(method.Shown)}, () => {method.Method}({string.Join(", ", arguments)}));");
            w.Close();
            w.Line("catch (global::System.Exception __failed)");
            w.Open();
            w.Line($"{Calls}.Unread({JSGenerator.Literal(method.SwiftType + "." + method.SwiftName)}, __failed);");
            w.Close();
            w.Close();
        }

        w.Close();
    }

    /// <summary>
    /// The Swift of the package's entry points: each import's a C function that reads what C# gave it,
    /// calls the package's Swift function, and gives back what it returned or what it threw, a task's
    /// later; and each export's Swift function, which calls the C# entry point it was given.
    /// </summary>
    private static void Glue(IndentedWriter w, List<(SwiftMethod Method, int Index)> methods, ImmutableArray<SwiftExport> exports, string module)
    {
        // Nothing at all where nothing crosses, so the build compiles nothing of it.
        if (methods.Count == 0 && exports.IsEmpty)
        {
            return;
        }

        w.Line("// <auto-generated/>");
        w.Line("// The C entry points of the package's [SwiftImport] methods, and its [SwiftExport] methods' Swift, written by the engine.");
        w.Line("import Foundation");
        w.Blank();
        w.Line("// The function called whether or not it throws: the helper throws for it, so try is never said in vain.");
        w.Line("@inline(__always) fileprivate func __abyssCall<T>(_ body: @autoclosure () throws -> T) throws -> T { try body() }");
        w.Line("@inline(__always) fileprivate func __abyssLater<T>(_ body: @autoclosure () async throws -> T) async throws -> T { try await body() }");
        w.Blank();
        w.Line("fileprivate func __abyssText(_ data: UnsafePointer<UInt8>?, _ length: Int32) -> String? {");
        w.Line("    length < 0 ? nil : String(decoding: UnsafeBufferPointer(start: data, count: Int(length)), as: UTF8.self)");
        w.Line("}");
        w.Blank();
        w.Line("fileprivate func __abyssData(_ data: UnsafePointer<UInt8>?, _ length: Int32) -> Data? {");
        w.Line("    length < 0 ? nil : length == 0 ? Data() : Data(bytes: data!, count: Int(length))");
        w.Line("}");
        w.Blank();
        w.Line("// Bytes for C# to take and free: malloc's, as C# frees them.");
        w.Line("fileprivate func __abyssGive<C: Collection>(_ bytes: C?, _ data: UnsafeMutablePointer<UnsafeMutablePointer<UInt8>?>, _ length: UnsafeMutablePointer<Int32>) where C.Element == UInt8 {");
        w.Line("    guard let bytes else {");
        w.Line("        data.pointee = nil");
        w.Line("        length.pointee = -1");
        w.Line("        return");
        w.Line("    }");
        w.Line("    let copy = malloc(max(bytes.count, 1))!.assumingMemoryBound(to: UInt8.self)");
        w.Line("    _ = UnsafeMutableBufferPointer(start: copy, count: bytes.count).initialize(from: bytes)");
        w.Line("    data.pointee = copy");
        w.Line("    length.pointee = Int32(bytes.count)");
        w.Line("}");
        w.Blank();
        w.Line("// Bytes C# reads while the call lasts, a length of -1 for nil.");
        w.Line("fileprivate func __abyssWith<C: Collection>(_ bytes: C?, _ body: (UnsafePointer<UInt8>?, Int32) -> Void) where C.Element == UInt8 {");
        w.Line("    guard let bytes else {");
        w.Line("        body(nil, -1)");
        w.Line("        return");
        w.Line("    }");
        w.Line("    Array(bytes).withUnsafeBufferPointer { body($0.baseAddress, Int32($0.count)) }");
        w.Line("}");
        w.Blank();
        w.Line("// What was thrown, as it describes itself: a LocalizedError's description, an NSError's, or its type and case.");
        w.Line("fileprivate func __abyssMessage(_ error: Error) -> String {");
        w.Line("    if let described = (error as? LocalizedError)?.errorDescription {");
        w.Line("        return described");
        w.Line("    }");
        w.Line("    if type(of: error) is NSError.Type {");
        w.Line("        return (error as NSError).localizedDescription");
        w.Line("    }");
        w.Line("    return \"\\(type(of: error)).\\(error)\"");
        w.Line("}");
        w.Blank();
        w.Line("fileprivate func __abyssThrew(_ error: Error, _ data: UnsafeMutablePointer<UnsafeMutablePointer<UInt8>?>, _ length: UnsafeMutablePointer<Int32>) {");
        w.Line("    __abyssGive(__abyssMessage(error).utf8, data, length)");
        w.Line("}");
        w.Blank();
        w.Line($"fileprivate typealias __AbyssSettle = {SettleType}");
        w.Blank();
        w.Line("// A task's call settled with bytes or nil, or with what was thrown, for C# to copy before it returns.");
        w.Line("fileprivate func __abyssSettle<C: Collection>(_ settle: __AbyssSettle, _ call: Int64, _ bytes: C?) where C.Element == UInt8 {");
        w.Line("    __abyssWith(bytes) { data, length in settle(call, 1, 0, 0, data, length) }");
        w.Line("}");
        w.Blank();
        w.Line("fileprivate func __abyssFailed(_ settle: __AbyssSettle, _ call: Int64, _ error: Error) {");
        w.Line("    __abyssWith(__abyssMessage(error).utf8) { data, length in settle(call, 0, 0, 0, data, length) }");
        w.Line("}");
        foreach ((SwiftMethod method, int index) in methods)
        {
            w.Blank();
            if (method.Later)
            {
                LaterEntry(w, method, module, index);
            }
            else
            {
                Entry(w, method, module, index);
            }
        }

        for (int index = 0; index < exports.Length; index++)
        {
            w.Blank();
            ExportSwift(w, exports[index], module, index);
        }
    }

    /// <summary>An import's entry point's parameters as C gives them, and the Swift function's arguments made of them, each labeled.</summary>
    private static (List<string> Parameters, List<(string Label, string Value)> Arguments) Given(SwiftMethod method)
    {
        var parameters = new List<string>();
        var arguments = new List<(string Label, string Value)>();
        for (int at = 0; at < method.Parameters.Length; at++)
        {
            SwiftParameter parameter = method.Parameters[at];
            string label = Label(parameter.Name);
            switch (parameter.Kind)
            {
                case Crossing.String or Crossing.Json:
                    parameters.Add($"_ a{at}: UnsafePointer<UInt8>?, _ l{at}: Int32");
                    arguments.Add((label, parameter.Nullable ? $"__abyssText(a{at}, l{at})" : $"__abyssText(a{at}, l{at}) ?? \"\""));
                    break;
                case Crossing.Bytes:
                    parameters.Add($"_ a{at}: UnsafePointer<UInt8>?, _ l{at}: Int32");
                    arguments.Add((label, parameter.Nullable ? $"__abyssData(a{at}, l{at})" : $"__abyssData(a{at}, l{at}) ?? Data()"));
                    break;
                case Crossing.Bool:
                    parameters.Add($"_ a{at}: UInt8");
                    arguments.Add((label, $"a{at} != 0"));
                    break;
                default:
                    parameters.Add($"_ a{at}: {SwiftType(parameter.Kind)}");
                    arguments.Add((label, $"a{at}"));
                    break;
            }
        }

        return (parameters, arguments);
    }

    /// <summary>One import's entry point: its parameters as C gives them, the call, and what it gives back.</summary>
    private static void Entry(IndentedWriter w, SwiftMethod method, string module, int index)
    {
        (List<string> parameters, List<(string Label, string Value)> arguments) = Given(method);
        bool bytesOut = Pointed(method.Result);
        if (bytesOut)
        {
            parameters.Add("_ result: UnsafeMutablePointer<UnsafeMutablePointer<UInt8>?>, _ resultLength: UnsafeMutablePointer<Int32>");
        }

        parameters.Add("_ __error: UnsafeMutablePointer<UnsafeMutablePointer<UInt8>?>, _ __errorLength: UnsafeMutablePointer<Int32>");
        string returns = method.Result switch
        {
            Crossing.Void or Crossing.String or Crossing.Bytes or Crossing.Json => string.Empty,
            Crossing.Bool => " -> UInt8",
            _ => " -> " + SwiftType(method.Result),
        };
        string call = $"{method.SwiftType}.{Name(method.SwiftName)}({string.Join(", ", arguments.Select(argument => argument.Label + ": " + argument.Value))})";
        w.Line($"// {method.ClassName}.{method.Name}");
        w.Line($"@_cdecl(\"{EntryPoint(module, index)}\")");

        // Public, so it is a symbol the module's library gives, static as an iPhone's app links it or
        // dynamic as a test loads it.
        w.Line($"public func __abyssImport{index}({string.Join(", ", parameters)}){returns} {{");
        w.Line("    do {");
        switch (method.Result)
        {
            case Crossing.Void:
                w.Line($"        try __abyssCall({call})");
                break;
            case Crossing.String or Crossing.Json:
                w.Line($"        let value: String? = try __abyssCall({call})");
                w.Line("        __abyssGive(value?.utf8, result, resultLength)");
                break;
            case Crossing.Bytes:
                w.Line($"        let value: Data? = try __abyssCall({call})");
                w.Line("        __abyssGive(value, result, resultLength)");
                break;
            case Crossing.Bool:
                w.Line($"        return try __abyssCall({call}) ? 1 : 0");
                break;
            default:
                w.Line($"        return try __abyssCall({call})");
                break;
        }

        w.Line("    } catch {");
        w.Line("        __abyssThrew(error, __error, __errorLength)");
        if (method.Result is not (Crossing.Void or Crossing.String or Crossing.Bytes or Crossing.Json))
        {
            w.Line("        return 0");
        }

        w.Line("    }");
        w.Line("}");
    }

    /// <summary>
    /// One task import's entry point: what C# gave read before it returns, as C#'s bytes are its only
    /// while the call lasts, then the function awaited in a Swift task of its own, which settles the call.
    /// </summary>
    private static void LaterEntry(IndentedWriter w, SwiftMethod method, string module, int index)
    {
        (List<string> parameters, List<(string Label, string Value)> arguments) = Given(method);
        parameters.Add($"_ __call: Int64, _ __settle: {SettleType}");
        w.Line($"// {method.ClassName}.{method.Name}");
        w.Line($"@_cdecl(\"{EntryPoint(module, index)}\")");
        w.Line($"public func __abyssImport{index}({string.Join(", ", parameters)}) {{");
        for (int at = 0; at < arguments.Count; at++)
        {
            w.Line($"    let v{at} = {arguments[at].Value}");
        }

        string call = $"await {method.SwiftType}.{Name(method.SwiftName)}({string.Join(", ", arguments.Select((argument, at) => argument.Label + ": v" + at))})";
        w.Line("    Task {");
        w.Line("        do {");
        switch (method.Result)
        {
            case Crossing.Void:
                w.Line($"            try await __abyssLater({call})");
                w.Line("            __settle(__call, 1, 0, 0, nil, -1)");
                break;
            case Crossing.Bool:
                w.Line($"            let value: Bool = try await __abyssLater({call})");
                w.Line("            __settle(__call, 1, value ? 1 : 0, 0, nil, -1)");
                break;
            case Crossing.Int or Crossing.Long:
                w.Line($"            let value: {SwiftType(method.Result)} = try await __abyssLater({call})");
                w.Line("            __settle(__call, 1, Int64(value), 0, nil, -1)");
                break;
            case Crossing.Float or Crossing.Double:
                w.Line($"            let value: {SwiftType(method.Result)} = try await __abyssLater({call})");
                w.Line("            __settle(__call, 1, 0, Double(value), nil, -1)");
                break;
            case Crossing.String or Crossing.Json:
                w.Line($"            let value: String? = try await __abyssLater({call})");
                w.Line("            __abyssSettle(__settle, __call, value?.utf8)");
                break;
            default:
                w.Line($"            let value: Data? = try await __abyssLater({call})");
                w.Line("            __abyssSettle(__settle, __call, value)");
                break;
        }

        w.Line("        } catch {");
        w.Line("            __abyssFailed(__settle, __call, error)");
        w.Line("        }");
        w.Line("    }");
        w.Line("}");
    }

    /// <summary>
    /// One export's Swift: the C# entry point kept as C# gives it at the start, and the function of the
    /// method's name on the Swift type of its class, which calls it with what it is given.
    /// </summary>
    private static void ExportSwift(IndentedWriter w, SwiftExport method, string module, int index)
    {
        var types = new List<string>();
        var declared = new List<string>();
        foreach (SwiftParameter parameter in method.Parameters)
        {
            types.Add(Pointed(parameter.Kind) ? "UnsafePointer<UInt8>?, Int32" : parameter.Kind == Crossing.Bool ? "UInt8" : SwiftType(parameter.Kind));
            string type = parameter.Kind switch
            {
                Crossing.String or Crossing.Json => parameter.Nullable ? "String?" : "String",
                Crossing.Bytes => parameter.Nullable ? "Data?" : "Data",
                Crossing.Bool => "Bool",
                _ => SwiftType(parameter.Kind),
            };
            declared.Add($"{Label(parameter.Name)}: {type}");
        }

        string function = $"@convention(c) ({string.Join(", ", types)}) -> Void";
        w.Line($"// {method.Shown}");
        w.Line($"nonisolated(unsafe) fileprivate var __abyssExport{index}: ({function})?");
        w.Blank();
        w.Line($"@_cdecl(\"{ExportPoint(module, index)}\")");
        w.Line($"public func __abyssBind{index}(_ function: {function}) {{");
        w.Line($"    __abyssExport{index} = function");
        w.Line("}");
        w.Blank();
        w.Line($"extension {method.SwiftType} {{");
        w.Line($"    static func {Name(method.SwiftName)}({string.Join(", ", declared)}) {{");

        // Each string's and each array's bytes held while the call lasts, one inside another.
        var given = new List<string>();
        string indent = "        ";
        int opened = 0;
        for (int at = 0; at < method.Parameters.Length; at++)
        {
            SwiftParameter parameter = method.Parameters[at];
            string name = Value(parameter.Name);
            switch (parameter.Kind)
            {
                case Crossing.String or Crossing.Bytes or Crossing.Json:
                    string bytes = parameter.Kind == Crossing.Bytes ? name : parameter.Nullable ? name + "?.utf8" : name + ".utf8";
                    w.Line($"{indent}__abyssWith({bytes}) {{ a{at}, l{at} in");
                    indent += "    ";
                    opened++;
                    given.Add($"a{at}, l{at}");
                    break;
                case Crossing.Bool:
                    given.Add($"{name} ? 1 : 0");
                    break;
                default:
                    given.Add(name);
                    break;
            }
        }

        w.Line($"{indent}__abyssExport{index}?({string.Join(", ", given)})");
        for (int at = 0; at < opened; at++)
        {
            indent = indent.Substring(4);
            w.Line($"{indent}}}");
        }

        w.Line("    }");
        w.Line("}");
    }

    /// <summary>A function's name after its type's, in backticks where Swift reads it as its own word there.</summary>
    private static string Name(string name) => MemberKeywords.Contains(name) ? "`" + name + "`" : name;

    /// <summary>An argument's label, in backticks where Swift reads it as its own word there.</summary>
    private static string Label(string name) => LabelKeywords.Contains(name) ? "`" + name + "`" : name;

    /// <summary>A parameter's name as a value in a function's body, in backticks where it is one of Swift's words.</summary>
    private static string Value(string name) => ValueKeywords.Contains(name) ? "`" + name + "`" : name;

    /// <summary>Whether a value crosses as a pointer and a length: a string, an array, or JSON.</summary>
    private static bool Pointed(Crossing crossing) => crossing is Crossing.String or Crossing.Bytes or Crossing.Json;

    /// <summary>What a value is to C#'s side of an entry point: Swift's Bool a byte.</summary>
    private static string Native(Crossing crossing) => crossing switch
    {
        Crossing.Bool => "byte",
        Crossing.Int => "int",
        Crossing.Long => "long",
        Crossing.Float => "float",
        Crossing.Double => "double",
        _ => "nint",
    };

    /// <summary>What a value is to Swift's side of an entry point.</summary>
    private static string SwiftType(Crossing crossing) => crossing switch
    {
        Crossing.Int => "Int32",
        Crossing.Long => "Int64",
        Crossing.Float => "Float",
        Crossing.Double => "Double",
        _ => "UInt8",
    };

    /// <summary>What a value crosses to Swift as.</summary>
    private enum Crossing
    {
        Void,
        Bool,
        Int,
        Long,
        Float,
        Double,
        String,
        Bytes,

        /// <summary>A class, record, struct, array or list, as JSON in a <c>String</c>.</summary>
        Json,
    }

    /// <summary>How a value crosses: its kind, and for JSON the shape it is written and read as.</summary>
    private sealed record Way(Crossing Kind, Shape? Json);

    private sealed record SwiftParameter(string Name, string Emitted, Crossing Kind, bool Nullable, Shape? Json);

    private sealed record SwiftMethod(
        string Type,
        string ClassName,
        ImmutableArray<TypeNest> Nesting,
        string? Namespace,
        string Name,
        string SwiftName,
        string SwiftType,
        string Accessibility,
        string ReturnEmitted,
        string? ValueEmitted,
        Crossing Result,
        Shape? ResultJson,
        bool Later,
        bool Nullable,
        ImmutableArray<SwiftParameter> Parameters,
        string Signature,
        Location Location,
        bool Broken,
        ImmutableArray<Diagnostic> Diagnostics)
    {
        public static SwiftMethod Failed(Location location, List<Diagnostic> diagnostics) =>
            new(string.Empty, string.Empty, default, null, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, null, Crossing.Void, null, false, false, ImmutableArray<SwiftParameter>.Empty, string.Empty, location, true, diagnostics.ToImmutableArray());
    }

    /// <summary>A <c>[SwiftExport]</c> method: <see cref="Method"/> as its entry point calls it, empty where the build refused it.</summary>
    private sealed record SwiftExport(
        string Method,
        string Shown,
        string SwiftName,
        string SwiftType,
        ImmutableArray<SwiftParameter> Parameters,
        Location Location,
        ImmutableArray<Diagnostic> Diagnostics)
    {
        public static SwiftExport Failed(Location location, List<Diagnostic> diagnostics) =>
            new(string.Empty, string.Empty, string.Empty, string.Empty, ImmutableArray<SwiftParameter>.Empty, location, diagnostics.ToImmutableArray());
    }

    private sealed record StandIn(string? Of, string Type, bool Reachable, ImmutableArray<StandInMethod> Methods);

    private sealed record StandInMethod(string Name, string Signature, Location Location);

    private sealed record Project(ProjectKind Kind, string? Module, bool AllowsUnsafe);
}
