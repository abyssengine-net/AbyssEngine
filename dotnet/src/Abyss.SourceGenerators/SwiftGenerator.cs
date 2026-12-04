using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes both halves of a package's <c>[SwiftImport]</c> methods: the C# body, which on iOS calls a C
/// entry point of the package's Swift module and elsewhere the class's stand-in, or the result's
/// default, said once; and the Swift of that entry point, which calls the static Swift function of the
/// method's name, camel-cased, of the Swift type named after its class, its parameters labeled with
/// their names.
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
/// it is given to; what Swift gives back it allocates, for the C# to free. The C# is under
/// <c>#if ABYSS_IOS</c>, which only a build for iOS defines; its pointers take unsafe code, which a
/// package with Swift allows (<c>dotnet/build/AbyssWritePackageProjects.cs</c>).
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
    private const string StandInAttribute = "Abyss.Core.SwiftStandInAttribute";
    private const string Calls = "global::Abyss.Core.SwiftCalls";
    private const string Entries = "global::__AbyssSwift";

    private static readonly SymbolDisplayFormat Emitted = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>
    /// Swift's words an argument's label cannot be without backticks; any other of its words can, and
    /// swiftc warns of backticks around one.
    /// </summary>
    private static readonly HashSet<string> LabelKeywords = ["inout", "var", "let"];

    /// <summary>Swift's words a member's name after a dot cannot be without backticks: <c>Billing.`init`()</c>.</summary>
    private static readonly HashSet<string> MemberKeywords = ["init", "self", "Type", "Protocol"];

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
        IncrementalValueProvider<Project> project = context.AnalyzerConfigOptionsProvider
            .Combine(context.CompilationProvider.Select(static (compilation, _) => compilation.Options is CSharpCompilationOptions { AllowUnsafe: true }))
            .Select(static (input, _) => new Project(
                Projects.KindOf(input.Left.GlobalOptions),
                Projects.SwiftModuleOf(input.Left.GlobalOptions) ?? Projects.NamespaceOf(input.Left.GlobalOptions)?.Replace(".", string.Empty),
                input.Right));

        context.RegisterSourceOutput(imports.Collect().Combine(standIns.Collect()).Combine(project), static (spc, input) =>
        {
            ((ImmutableArray<SwiftMethod> methods, ImmutableArray<StandIn> stand), Project kind) = input;
            Emit(spc, methods, stand, kind);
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

        bool broken = false;
        Crossing result = Crossing.Void;
        if (!method.ReturnsVoid)
        {
            if (CrossingOf(method.ReturnType) is { } crossing)
            {
                result = crossing;
            }
            else
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.SwiftTypeDoesNotCross, location, shown, "result", method.ReturnType.ToDisplayString(), Crossed));
                broken = true;
            }
        }

        var parameters = new List<SwiftParameter>();
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (CrossingOf(parameter.Type) is not { } crossing || parameter.IsParams)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.SwiftTypeDoesNotCross, parameter.Locations.FirstOrDefault() ?? location, shown, "parameter " + parameter.Name, parameter.Type.ToDisplayString(), Crossed));
                broken = true;
                continue;
            }

            // A string or an array it says is never null is Swift's String or Data; one that may be is an optional.
            parameters.Add(new SwiftParameter(parameter.Name, parameter.Type.ToDisplayString(Emitted), crossing, parameter.Type.NullableAnnotation != NullableAnnotation.NotAnnotated));
        }

        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : null;
        return new SwiftMethod(
            JSGenerator.Display(type),
            type.Name,
            nesting,
            ns,
            method.Name,
            JSGenerator.Camel(method.Name),
            string.Join(".", nesting.Select(nest => nest.Name)),
            JSGenerator.Keywords(method.DeclaredAccessibility),
            method.ReturnsVoid ? "void" : method.ReturnType.ToDisplayString(Emitted),
            result,
            method.ReturnType.NullableAnnotation != NullableAnnotation.NotAnnotated,
            parameters.ToImmutableArray(),
            JSGenerator.Signature(method),
            location,
            broken,
            diagnostics.ToImmutableArray());
    }

    /// <summary>What does cross, for a diagnostic that says what does not.</summary>
    private const string Crossed = "bool, int, long, float, double, string and byte[] do";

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

    private static void Emit(SourceProductionContext context, ImmutableArray<SwiftMethod> methods, ImmutableArray<StandIn> standIns, Project project)
    {
        foreach (Diagnostic diagnostic in methods.SelectMany(method => method.Diagnostics))
        {
            context.ReportDiagnostic(diagnostic);
        }

        ImmutableArray<SwiftMethod> imports = methods.Where(method => !method.Nesting.IsDefault).ToImmutableArray();
        if (project.Kind != ProjectKind.Package || project.Module is null)
        {
            // Only a package has Swift of its own to call: its ios folder.
            foreach (SwiftMethod method in imports)
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.SwiftImportOutsidePackage, method.Location, method.ClassName + "." + method.Name, "SwiftImport"));
            }

            return;
        }

        // Its strings cross by pointers, which only a package with Swift allows: one without has
        // nothing to call, and its methods throw.
        bool callable = project.AllowsUnsafe;
        if (!callable)
        {
            foreach (SwiftMethod method in imports)
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.SwiftWithoutSwift, method.Location, method.ClassName + "." + method.Name, "SwiftImport"));
            }
        }

        // Each entry point numbered; the Swift written for every package, even one with nothing to
        // call, so a build never takes what an earlier one wrote.
        var numbered = new List<(SwiftMethod Method, int Index)>();
        foreach (SwiftMethod method in imports.Where(method => callable && !method.Broken))
        {
            numbered.Add((method, numbered.Count));
        }

        var swift = new IndentedWriter();
        Glue(swift, numbered, project.Module);
        context.AddSource("SwiftGlue.g.cs", GlueSource(swift.ToString()));
        if (imports.IsEmpty)
        {
            return;
        }

        var w = new IndentedWriter();
        w.Line("// <auto-generated/>");
        w.Line("// The package's [SwiftImport] methods, which call its Swift on iOS and their stand-ins elsewhere.");
        w.Line("#nullable enable");
        w.Line("#pragma warning disable CS1591");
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

        if (numbered.Count == 0)
        {
            context.AddSource("SwiftBridge.g.cs", w.ToString());
            return;
        }

        // The entry points, as the C# calls them: straight, as a package's native library's are.
        w.Line("#if ABYSS_IOS");
        w.Line("internal static unsafe class __AbyssSwift");
        w.Open();
        foreach ((SwiftMethod method, int index) in numbered)
        {
            string parameters = string.Concat(method.Parameters.Select((parameter, at) => parameter.Kind is Crossing.String or Crossing.Bytes
                ? $"byte* __a{at}, int __l{at}, "
                : $"{Native(parameter.Kind)} __a{at}, "));
            string result = method.Result is Crossing.String or Crossing.Bytes ? "byte** __result, int* __resultLength, " : string.Empty;
            string returns = method.Result is Crossing.String or Crossing.Bytes or Crossing.Void ? "void" : Native(method.Result);
            w.Line($"[global::System.Runtime.InteropServices.DllImport({JSGenerator.Literal(project.Module)}, EntryPoint = {JSGenerator.Literal(EntryPoint(project.Module, index))})]");
            w.Line($"internal static extern {returns} Import{index}({parameters}{result}byte** __error, int* __errorLength);");
        }

        w.Close();
        w.Line("#endif");
        context.AddSource("SwiftBridge.g.cs", w.ToString());
    }

    /// <summary>The C# file that carries the Swift, as a comment between the marks a build for iOS takes it from.</summary>
    private static string GlueSource(string swift) =>
        "// <auto-generated/>\n"
        + "// The Swift half of the package's [SwiftImport] methods, which a build for iOS compiles with its own\n"
        + "// Swift (dotnet/build/Abyss.IOS.targets), taken from between the marks below.\n"
        + GlueStart + "\n" + swift + GlueEnd + "\n";

    /// <summary>An entry point's C name: the module's, and the method's number.</summary>
    private static string EntryPoint(string module, int index) => $"abyss_swift_{module}_{index}";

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

        bool gives = method.Result != Crossing.Void;
        w.Line("#if ABYSS_IOS");

        // A string or an array it says is never null, given null all the same: refused here, as Swift's
        // String and Data cannot be nil.
        foreach (SwiftParameter parameter in method.Parameters.Where(parameter => parameter.Kind is Crossing.String or Crossing.Bytes && !parameter.Nullable))
        {
            w.Line($"global::System.ArgumentNullException.ThrowIfNull({JSGenerator.Identifier(parameter.Name)});");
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
                case Crossing.Bool:
                    given.Add($"{name} ? (byte)1 : (byte)0");
                    break;
                default:
                    given.Add(name);
                    break;
            }
        }

        bool bytesOut = method.Result is Crossing.String or Crossing.Bytes;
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

        for (int at = 0; at < method.Parameters.Length; at++)
        {
            if (method.Parameters[at].Kind is Crossing.String or Crossing.Bytes)
            {
                w.Line($"fixed (byte* __p{at} = __b{at})");
            }
        }

        string call = $"{Entries}.Import{index}({string.Join(", ", given)})";
        w.Open();
        w.Line(gives && !bytesOut ? $"__value = {call};" : call + ";");
        w.Close();
        w.Line($"{Calls}.ThrowIfThrew(__error, __errorLength);");
        string named = JSGenerator.Literal(method.SwiftType + "." + method.SwiftName);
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
            case Crossing.Bool:
                w.Line("return __value != 0;");
                break;
            default:
                w.Line("return __value;");
                break;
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
            w.Line(gives ? "return default!;" : "return;");
        }

        w.Line("#endif");
        w.Close();
    }

    /// <summary>
    /// The Swift of the package's entry points: each a C function that reads what C# gave it, calls the
    /// package's Swift function, and gives back what it returned or what it threw.
    /// </summary>
    private static void Glue(IndentedWriter w, List<(SwiftMethod Method, int Index)> methods, string module)
    {
        // Nothing at all where nothing calls Swift, so the build compiles nothing of it.
        if (methods.Count == 0)
        {
            return;
        }

        w.Line("// <auto-generated/>");
        w.Line("// The C entry points of the package's [SwiftImport] methods, written by the engine.");
        w.Line("import Foundation");
        w.Blank();
        w.Line("// The function called whether or not it throws: the helper throws for it, so try is never said in vain.");
        w.Line("@inline(__always) fileprivate func __abyssCall<T>(_ body: @autoclosure () throws -> T) throws -> T { try body() }");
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
        w.Line("// What was thrown, as it describes itself: a LocalizedError's description, an NSError's, or its type and case.");
        w.Line("fileprivate func __abyssThrew(_ error: Error, _ data: UnsafeMutablePointer<UnsafeMutablePointer<UInt8>?>, _ length: UnsafeMutablePointer<Int32>) {");
        w.Line("    let message: String");
        w.Line("    if let described = (error as? LocalizedError)?.errorDescription {");
        w.Line("        message = described");
        w.Line("    } else if type(of: error) is NSError.Type {");
        w.Line("        message = (error as NSError).localizedDescription");
        w.Line("    } else {");
        w.Line("        message = \"\\(type(of: error)).\\(error)\"");
        w.Line("    }");
        w.Line("    __abyssGive(message.utf8, data, length)");
        w.Line("}");
        foreach ((SwiftMethod method, int index) in methods)
        {
            w.Blank();
            Entry(w, method, module, index);
        }
    }

    /// <summary>One entry point: its parameters as C gives them, the call, and what it gives back.</summary>
    private static void Entry(IndentedWriter w, SwiftMethod method, string module, int index)
    {
        var parameters = new List<string>();
        var arguments = new List<string>();
        for (int at = 0; at < method.Parameters.Length; at++)
        {
            SwiftParameter parameter = method.Parameters[at];
            string label = Label(parameter.Name) + ": ";
            switch (parameter.Kind)
            {
                case Crossing.String:
                    parameters.Add($"_ a{at}: UnsafePointer<UInt8>?, _ l{at}: Int32");
                    arguments.Add(label + (parameter.Nullable ? $"__abyssText(a{at}, l{at})" : $"__abyssText(a{at}, l{at}) ?? \"\""));
                    break;
                case Crossing.Bytes:
                    parameters.Add($"_ a{at}: UnsafePointer<UInt8>?, _ l{at}: Int32");
                    arguments.Add(label + (parameter.Nullable ? $"__abyssData(a{at}, l{at})" : $"__abyssData(a{at}, l{at}) ?? Data()"));
                    break;
                case Crossing.Bool:
                    parameters.Add($"_ a{at}: UInt8");
                    arguments.Add(label + $"a{at} != 0");
                    break;
                default:
                    parameters.Add($"_ a{at}: {SwiftType(parameter.Kind)}");
                    arguments.Add(label + $"a{at}");
                    break;
            }
        }

        bool bytesOut = method.Result is Crossing.String or Crossing.Bytes;
        if (bytesOut)
        {
            parameters.Add("_ result: UnsafeMutablePointer<UnsafeMutablePointer<UInt8>?>, _ resultLength: UnsafeMutablePointer<Int32>");
        }

        parameters.Add("_ __error: UnsafeMutablePointer<UnsafeMutablePointer<UInt8>?>, _ __errorLength: UnsafeMutablePointer<Int32>");
        string returns = method.Result switch
        {
            Crossing.Void or Crossing.String or Crossing.Bytes => string.Empty,
            Crossing.Bool => " -> UInt8",
            _ => " -> " + SwiftType(method.Result),
        };
        string call = $"{method.SwiftType}.{Name(method.SwiftName)}({string.Join(", ", arguments)})";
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
            case Crossing.String:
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
        if (method.Result is not (Crossing.Void or Crossing.String or Crossing.Bytes))
        {
            w.Line("        return 0");
        }

        w.Line("    }");
        w.Line("}");
    }

    /// <summary>A function's name after its type's, in backticks where Swift reads it as its own word there.</summary>
    private static string Name(string name) => MemberKeywords.Contains(name) ? "`" + name + "`" : name;

    /// <summary>An argument's label, in backticks where Swift reads it as its own word there.</summary>
    private static string Label(string name) => LabelKeywords.Contains(name) ? "`" + name + "`" : name;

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
    }

    private sealed record SwiftParameter(string Name, string Emitted, Crossing Kind, bool Nullable);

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
        Crossing Result,
        bool Nullable,
        ImmutableArray<SwiftParameter> Parameters,
        string Signature,
        Location Location,
        bool Broken,
        ImmutableArray<Diagnostic> Diagnostics)
    {
        public static SwiftMethod Failed(Location location, List<Diagnostic> diagnostics) =>
            new(string.Empty, string.Empty, default, null, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, Crossing.Void, false, ImmutableArray<SwiftParameter>.Empty, string.Empty, location, true, diagnostics.ToImmutableArray());
    }

    private sealed record StandIn(string? Of, string Type, bool Reachable, ImmutableArray<StandInMethod> Methods);

    private sealed record StandInMethod(string Name, string Signature, Location Location);

    private sealed record Project(ProjectKind Kind, string? Module, bool AllowsUnsafe);
}
