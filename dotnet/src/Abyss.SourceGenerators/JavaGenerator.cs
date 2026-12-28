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
/// Writes the bodies of a package's <c>[JavaImport]</c> methods: on Android a call into the static
/// Java method of the same name, camel-cased, in the Java class named after the method's class in the
/// package's Android namespace; elsewhere the class's stand-in, or the result's default, said once.
/// And for its <c>[JavaExport]</c> methods, the entry points Java's native methods of the same names
/// are bound to on Android.
/// </summary>
/// <remarks>
/// <para>
/// No name is a string at a call site, as for <c>[JSImport]</c> (<see cref="JSGenerator"/>):
/// <c>Billing.PriceOf</c> in a package built in the Android namespace <c>acme.billing</c> calls
/// <c>acme.billing.Billing.priceOf</c>, and a class inside another is Java's nested class,
/// <c>Store$Billing</c>. The build gives the namespace (<c>AbyssAndroidNamespace</c>, written into
/// each package's project by <c>dotnet/build/AbyssWritePackageProjects.cs</c>).
/// </para>
/// <para>
/// The call is under <c>#if ABYSS_ANDROID</c>, which only a build for Android defines
/// (<c>dotnet/build/Abyss.Android.targets</c>); the editor and the other platforms call the stand-in.
/// </para>
/// <para>
/// An export's entry point is an <c>[UnmanagedCallersOnly]</c> method whose address is bound to the
/// Java method with RegisterNatives, which takes unsafe code: a package with an <c>android</c> folder
/// allows it (<c>dotnet/build/AbyssWritePackageProjects.cs</c>).
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class JavaGenerator : IIncrementalGenerator
{
    private const string ImportAttribute = "Abyss.Core.JavaImportAttribute";
    private const string ExportAttribute = "Abyss.Core.JavaExportAttribute";
    private const string StandInAttribute = "Abyss.Core.JavaStandInAttribute";
    private const string Calls = "global::Abyss.Core.JavaCalls";
    private const string Argument = "global::Abyss.Core.JavaArgument";
    private const string JS = "global::Abyss.Core.JSCalls";
    private const string JsonHelper = "global::__AbyssJavaJson";

    private static readonly SymbolDisplayFormat Emitted = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<JavaMethod> imports = context.SyntaxProvider.ForAttributeWithMetadataName(
            ImportAttribute,
            predicate: static (node, _) => node is MethodDeclarationSyntax,
            transform: static (ctx, _) => Interpret(ctx));
        IncrementalValuesProvider<StandIn> standIns = context.SyntaxProvider.ForAttributeWithMetadataName(
            StandInAttribute,
            predicate: static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax,
            transform: static (ctx, _) => InterpretStandIn(ctx));
        IncrementalValuesProvider<JavaExport> exports = context.SyntaxProvider.ForAttributeWithMetadataName(
            ExportAttribute,
            predicate: static (node, _) => node is MethodDeclarationSyntax,
            transform: static (ctx, _) => InterpretExport(ctx));
        IncrementalValueProvider<Project> project = context.AnalyzerConfigOptionsProvider
            .Combine(context.CompilationProvider.Select(static (compilation, _) => compilation.Options is CSharpCompilationOptions { AllowUnsafe: true }))
            .Select(static (input, _) => new Project(
                Projects.KindOf(input.Left.GlobalOptions),
                Projects.AndroidNamespaceOf(input.Left.GlobalOptions) ?? Projects.PackageIdOf(input.Left.GlobalOptions)?.Replace('-', '_'),
                input.Right));

        context.RegisterSourceOutput(imports.Collect().Combine(standIns.Collect()).Combine(exports.Collect()).Combine(project), static (spc, input) =>
        {
            (((ImmutableArray<JavaMethod> methods, ImmutableArray<StandIn> stand), ImmutableArray<JavaExport> exported), Project kind) = input;
            var shapes = new Dictionary<string, Shape>();
            Emit(spc, methods, stand, kind, shapes);
            EmitExports(spc, exported, kind, shapes);
            EmitJson(spc, shapes);
        });
    }

    private static JavaMethod Interpret(GeneratorAttributeSyntaxContext context)
    {
        var diagnostics = new List<Diagnostic>();
        var method = (IMethodSymbol)context.TargetSymbol;
        var syntax = (MethodDeclarationSyntax)context.TargetNode;
        Location location = method.Locations.FirstOrDefault() ?? syntax.GetLocation();
        INamedTypeSymbol type = method.ContainingType;
        string shown = type.Name + "." + method.Name;

        bool plain = method.IsStatic
            && !method.IsGenericMethod
            && !InGeneric(type)
            && method.Parameters.All(parameter => parameter.RefKind == RefKind.None);
        bool declaration = syntax.Modifiers.Any(SyntaxKind.PartialKeyword) && syntax.Body is null && syntax.ExpressionBody is null;
        ImmutableArray<TypeNest> nesting = plain && declaration ? Nesting(type) : default;
        if (nesting.IsDefault)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.JavaImportMustBePartial, location, shown));
            return JavaMethod.Failed(location, diagnostics);
        }

        // The result: nothing, a value, or a task Java's Reply finishes, of either.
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
                diagnostics.Add(Diagnostic.Create(Diagnostics.JavaTypeDoesNotCross, location, shown, "result", valued.ToDisplayString(), why));
                broken = true;
            }
        }

        var parameters = new List<JavaParameter>();
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (WayOf(parameter.Type, read: false, out string why) is not { } way || parameter.IsParams)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.JavaTypeDoesNotCross, parameter.Locations.FirstOrDefault() ?? location, shown, "parameter " + parameter.Name, parameter.Type.ToDisplayString(), why));
                broken = true;
                continue;
            }

            parameters.Add(new JavaParameter(parameter.Name, parameter.Type.ToDisplayString(Emitted), way));
        }

        // A string or an array it says is never null, which Java may still give: refused as Java's.
        bool nullable = valued?.NullableAnnotation != NullableAnnotation.NotAnnotated;
        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : null;
        return new JavaMethod(
            Display(type),
            type.Name,
            nesting,
            ns,
            method.Name,
            JSGenerator.Camel(method.Name),
            string.Join("$", nesting.Select(nest => nest.Name)),
            Keywords(method.DeclaredAccessibility),
            method.ReturnsVoid ? "void" : method.ReturnType.ToDisplayString(Emitted),
            valued?.ToDisplayString(Emitted),
            result,
            resultJson,
            later,
            nullable,
            parameters.ToImmutableArray(),
            Signature(method),
            location,
            broken,
            diagnostics.ToImmutableArray());
    }

    /// <summary>
    /// How a type crosses to Java: as Java's own of its kind, or a class, record, struct, array or list
    /// as JSON in a <c>String</c>, written and read as the web bridge's are; null, and
    /// <paramref name="why"/>, for one that does not, or that cannot be made from Java's where it is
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
            why = "bool, int, long, float, double, string and byte[] do, and so do classes, records, structs, arrays and lists, as JSON";
            return null;
        }

        if (read && !shape.Readable)
        {
            why = "it cannot be made from Java's JSON: it has no public constructor whose parameters are its members, and no parameterless one";
            return null;
        }

        return new Way(Crossing.Json, shape);
    }

    /// <summary>What a type crosses to Java as: Java's own of its kind; null for one that does not cross so.</summary>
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
            .Select(target => Display(target!))
            .FirstOrDefault();
        ImmutableArray<StandInMethod> methods = type.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(method => method.MethodKind == MethodKind.Ordinary && method.IsStatic
                && method.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)
            .Select(method => new StandInMethod(method.Name, Signature(method), method.Locations.FirstOrDefault() ?? Location.None))
            .ToImmutableArray();
        return new StandIn(of, Display(type), Reachable(type), methods);
    }

    private static JavaExport InterpretExport(GeneratorAttributeSyntaxContext context)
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
            && !InGeneric(type)
            && method.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal
            && Reachable(type)
            && method.Parameters.All(parameter => parameter.RefKind == RefKind.None);
        if (!plain)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.JavaExportMustBeStatic, location, shown));
            return JavaExport.Failed(location, diagnostics);
        }

        var parameters = new List<Way>();
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (WayOf(parameter.Type, read: true, out string why) is not { } way || parameter.IsParams)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.JavaTypeDoesNotCross, parameter.Locations.FirstOrDefault() ?? location, shown, "parameter " + parameter.Name, parameter.Type.ToDisplayString(), why));
                continue;
            }

            parameters.Add(way);
        }

        if (diagnostics.Count > 0)
        {
            return JavaExport.Failed(location, diagnostics);
        }

        return new JavaExport(
            Display(type) + "." + method.Name,
            shown,
            JSGenerator.Camel(method.Name),
            JavaClassOf(type),
            parameters.ToImmutableArray(),
            location,
            ImmutableArray<Diagnostic>.Empty);
    }

    /// <summary>A class's name as Java's binary name of a class inside another says it: <c>Store$Billing</c>.</summary>
    private static string JavaClassOf(INamedTypeSymbol type) =>
        type.ContainingType is { } outer ? JavaClassOf(outer) + "$" + type.Name : type.Name;

    private static void Emit(SourceProductionContext context, ImmutableArray<JavaMethod> methods, ImmutableArray<StandIn> standIns, Project project, Dictionary<string, Shape> shapes)
    {
        foreach (Diagnostic diagnostic in methods.SelectMany(method => method.Diagnostics))
        {
            context.ReportDiagnostic(diagnostic);
        }

        ImmutableArray<JavaMethod> imports = methods.Where(method => !method.Nesting.IsDefault).ToImmutableArray();
        if (imports.IsEmpty)
        {
            return;
        }

        // Only a package has Java of its own to call: its android folder.
        if (project.Kind != ProjectKind.Package || project.AndroidNamespace is null)
        {
            foreach (JavaMethod method in imports)
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JavaImportOutsidePackage, method.Location, method.ClassName + "." + method.Name, "JavaImport"));
            }

            return;
        }

        var w = new IndentedWriter();
        w.Line("// <auto-generated/>");
        w.Line("// The package's [JavaImport] methods, which call its Java on Android and their stand-ins elsewhere.");
        w.Line("#nullable enable");
        w.Line("#pragma warning disable CS1591");
        w.Blank();
        foreach (IGrouping<string, JavaMethod> owner in imports.GroupBy(method => method.Type))
        {
            JavaMethod first = owner.First();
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

            foreach (JavaMethod method in owner)
            {
                Body(w, method, project.AndroidNamespace + "." + method.JavaClass, StandInOf(context, method, standIns));
                if (!method.Broken)
                {
                    foreach (Shape shape in method.Parameters.Select(parameter => parameter.Way.Json).Append(method.ResultJson).OfType<Shape>())
                    {
                        JSGenerator.Gather(shape, shapes);
                    }
                }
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

        context.AddSource("JavaBridge.g.cs", w.ToString());
    }

    /// <summary>The method of a stand-in of the method's class that answers it, where one does; said where one differs.</summary>
    private static string? StandInOf(SourceProductionContext context, JavaMethod method, ImmutableArray<StandIn> standIns)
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
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JavaStandInDiffers, same.Location, standIn.Type.Replace("global::", string.Empty) + "." + same.Name, method.ClassName + "." + method.Name, same.Signature, method.Signature));
                continue;
            }

            return standIn.Type + "." + same.Name;
        }

        return null;
    }

    private static void Body(IndentedWriter w, JavaMethod method, string javaClass, string? standIn)
    {
        string parameters = string.Join(", ", method.Parameters.Select(parameter => parameter.Emitted + " " + Identifier(parameter.Name)));
        string arguments = string.Join(", ", method.Parameters.Select(parameter => Identifier(parameter.Name)));
        w.Line($"{method.Accessibility} static partial {method.ReturnEmitted} {method.Name}({parameters})");
        w.Open();
        if (method.Broken)
        {
            w.Line($"throw new global::System.NotSupportedException(\"{method.ClassName}.{method.Name} has what does not cross to Java: the build says what\");");
            w.Close();
            return;
        }

        w.Line("#if ABYSS_ANDROID");
        string given = "[" + string.Join(", ", method.Parameters.Select(Given)) + "]";
        string kind = method.Result == Crossing.Json ? "String" : method.Result.ToString();
        string call = $"{Calls}.Call{kind}{(method.Later ? "Async" : string.Empty)}({Literal(javaClass)}, {Literal(method.JavaName)}, {given})";
        string named = Literal(javaClass + "." + method.JavaName);
        bool refusesNull = method.Result is Crossing.String or Crossing.Bytes && !method.Nullable;
        bool gives = method.Later || method.Result != Crossing.Void;
        if (!gives)
        {
            w.Line(call + ";");
        }
        else if (method.Result == Crossing.Json)
        {
            // Java's null is JSON's null where the result may be null, and refused where it may not.
            string refusing = method.Nullable ? "null" : named;
            w.Line($"return {Calls}.ReadJson{(method.Later ? "Async" : string.Empty)}({call}, {JsonHelper}.Read_{method.ResultJson!.Key}, {refusing})!;");
        }
        else if (refusesNull && method.Later)
        {
            w.Line($"return {Calls}.NotNull({call}, {named});");
        }
        else if (refusesNull)
        {
            string type = method.Result == Crossing.String ? "string" : "byte[]";
            w.Line($"return {call} ?? {Calls}.ReturnedNull<{type}>({named});");
        }
        else
        {
            w.Line($"return {call};");
        }

        w.Line("#else");
        if (standIn is not null)
        {
            w.Line((gives ? "return " : string.Empty) + $"{standIn}({arguments});");
        }
        else
        {
            w.Line($"{Calls}.NotAnswered({Literal(method.ClassName + "." + method.Name)});");
            w.Line(!gives ? "return;"
                : !method.Later ? "return default!;"
                : method.ValueEmitted is null ? "return global::System.Threading.Tasks.Task.CompletedTask;"
                : $"return global::System.Threading.Tasks.Task.FromResult<{method.ValueEmitted}>(default!);");
        }

        w.Line("#endif");
        w.Close();
    }

    /// <summary>A parameter as its call gives it to Java: a value written as JSON, or Java's null for a null one.</summary>
    private static string Given(JavaParameter parameter)
    {
        string name = Identifier(parameter.Name);
        if (parameter.Way.Json is not { } shape)
        {
            return $"{Argument}.Of({name})";
        }

        string written = $"{JS}.Write(__writer => {JsonHelper}.Write_{shape.Key}(__writer, {name}))";
        return JSGenerator.IsReference(shape) || shape.Kind == ShapeKind.Nullable
            ? $"{Argument}.Of({name} is null ? null : {written})"
            : $"{Argument}.Of({written})";
    }

    private static void EmitExports(SourceProductionContext context, ImmutableArray<JavaExport> methods, Project project, Dictionary<string, Shape> shapes)
    {
        foreach (Diagnostic diagnostic in methods.SelectMany(method => method.Diagnostics))
        {
            context.ReportDiagnostic(diagnostic);
        }

        ImmutableArray<JavaExport> exports = methods.Where(method => method.Method.Length > 0).ToImmutableArray();
        if (exports.IsEmpty)
        {
            return;
        }

        if (project.Kind != ProjectKind.Package || project.AndroidNamespace is null)
        {
            foreach (JavaExport method in exports)
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JavaImportOutsidePackage, method.Location, method.Shown, "JavaExport"));
            }

            return;
        }

        if (!project.AllowsUnsafe)
        {
            foreach (JavaExport method in exports)
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JavaExportNeedsUnsafe, method.Location, method.Shown));
            }

            return;
        }

        var w = new IndentedWriter();
        w.Line("// <auto-generated/>");
        w.Line("// The package's [JavaExport] methods' entry points, which its Java's native methods are bound to on Android.");
        w.Line("#nullable enable");
        w.Line("#pragma warning disable CS1591, CA2255");
        w.Blank();
        w.Line("#if ABYSS_ANDROID");
        w.Line("internal static unsafe class __AbyssJava");
        w.Open();
        w.Line("/// <summary>The package's [JavaExport] methods, bound to their Java at the start of the game's first frame.</summary>");
        w.Line("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        w.Line("internal static void Exports()");
        w.Open();
        for (int i = 0; i < exports.Length; i++)
        {
            JavaExport method = exports[i];
            string pointer = "delegate* unmanaged<nint, nint, " + string.Concat(method.Parameters.Select(parameter => Native(parameter.Kind) + ", ")) + "void>";
            string descriptor = "(" + string.Concat(method.Parameters.Select(parameter => Descriptor(parameter.Kind))) + ")V";
            w.Line($"{Calls}.Export({Literal(project.AndroidNamespace + "." + method.JavaClass)}, {Literal(method.JavaName)}, {Literal(descriptor)}, (nint)({pointer})&Export{i});");
        }

        w.Close();
        for (int i = 0; i < exports.Length; i++)
        {
            w.Blank();
            EntryPoint(w, exports[i], i, project.AndroidNamespace + "." + exports[i].JavaClass);
            foreach (Shape shape in exports[i].Parameters.Select(parameter => parameter.Json).OfType<Shape>())
            {
                JSGenerator.Gather(shape, shapes);
            }
        }

        w.Close();
        w.Line("#endif");
        context.AddSource("JavaExports.g.cs", w.ToString());
    }

    /// <summary>How each value that crosses to Java as JSON is written and read, as the web bridge writes and reads it.</summary>
    private static void EmitJson(SourceProductionContext context, Dictionary<string, Shape> shapes)
    {
        if (shapes.Count == 0)
        {
            return;
        }

        var w = new IndentedWriter();
        w.Line("// <auto-generated/>");
        w.Line("// How what the package's Java takes and gives as JSON is written and read.");
        w.Line("#nullable enable");
        w.Line("#pragma warning disable CS0168, CS0219, CS1591, CS8600, CS8601, CS8602, CS8603, CS8604, CS8619, CS8625");
        w.Blank();
        w.Line("#if ABYSS_ANDROID");
        w.Line("internal static class __AbyssJavaJson");
        w.Open();
        foreach (Shape shape in shapes.Values.OrderBy(shape => shape.Key, StringComparer.Ordinal))
        {
            JSGenerator.Writer(w, shape);
            JSGenerator.Reader(w, shape);
        }

        w.Close();
        w.Line("#endif");
        context.AddSource("JavaJson.g.cs", w.ToString());
    }

    /// <summary>
    /// What Java's native method runs, on the thread Java called it on: its strings and arrays read there,
    /// while Java still holds them, and the method itself asked for at the next frame.
    /// </summary>
    private static void EntryPoint(IndentedWriter w, JavaExport method, int index, string javaClass)
    {
        string parameters = string.Concat(method.Parameters.Select((parameter, at) => $", {Native(parameter.Kind)} __a{at}"));
        w.Line("[global::System.Runtime.InteropServices.UnmanagedCallersOnly]");
        w.Line($"private static void Export{index}(nint __env, nint __class{parameters})");
        w.Open();
        w.Line("try");
        w.Open();
        var arguments = new List<string>();
        for (int at = 0; at < method.Parameters.Length; at++)
        {
            switch (method.Parameters[at].Kind)
            {
                case Crossing.Json:
                    w.Line($"var __v{at} = {Calls}.ReadJson({Calls}.ReadString(__env, __a{at}), {JsonHelper}.Read_{method.Parameters[at].Json!.Key}, null);");
                    arguments.Add($"__v{at}!");
                    break;
                case Crossing.String:
                    w.Line($"string? __v{at} = {Calls}.ReadString(__env, __a{at});");
                    arguments.Add($"__v{at}!");
                    break;
                case Crossing.Bytes:
                    w.Line($"byte[]? __v{at} = {Calls}.ReadBytes(__env, __a{at});");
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

        w.Line($"{Calls}.Later({Literal(method.Shown)}, () => {method.Method}({string.Join(", ", arguments)}));");
        w.Close();
        w.Line("catch (global::System.Exception __failed)");
        w.Open();
        w.Line($"{Calls}.Unread({Literal(javaClass + "." + method.JavaName)}, __failed);");
        w.Close();
        w.Close();
    }

    /// <summary>What a value is to a native method's entry point: JNI's <c>jboolean</c> a byte, a string or an array a local reference.</summary>
    private static string Native(Crossing crossing) => crossing switch
    {
        Crossing.Bool => "byte",
        Crossing.Int => "int",
        Crossing.Long => "long",
        Crossing.Float => "float",
        Crossing.Double => "double",
        _ => "nint",
    };

    /// <summary>A value's type as a JNI method descriptor says it.</summary>
    private static string Descriptor(Crossing crossing) => crossing switch
    {
        Crossing.Bool => "Z",
        Crossing.Int => "I",
        Crossing.Long => "J",
        Crossing.Float => "F",
        Crossing.Double => "D",
        Crossing.Bytes => "[B",
        _ => "Ljava/lang/String;",
    };

    // The rules a [JSImport] method's class and stand-in follow, which a [JavaImport] method's follow too.
    private static bool InGeneric(INamedTypeSymbol type) => JSGenerator.InGeneric(type);

    private static bool Reachable(INamedTypeSymbol type) => JSGenerator.Reachable(type);

    private static ImmutableArray<TypeNest> Nesting(INamedTypeSymbol type) => JSGenerator.Nesting(type);

    private static string Display(ITypeSymbol type) => JSGenerator.Display(type);

    private static string Signature(IMethodSymbol method) => JSGenerator.Signature(method);

    private static string Keywords(Accessibility accessibility) => JSGenerator.Keywords(accessibility);

    private static string Identifier(string name) => JSGenerator.Identifier(name);

    private static string Literal(string text) => JSGenerator.Literal(text);

    /// <summary>What a value crosses to Java as, named as the call for its result is: <c>CallString</c>.</summary>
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

    private sealed record JavaParameter(string Name, string Emitted, Way Way);

    private sealed record JavaMethod(
        string Type,
        string ClassName,
        ImmutableArray<TypeNest> Nesting,
        string? Namespace,
        string Name,
        string JavaName,
        string JavaClass,
        string Accessibility,
        string ReturnEmitted,
        string? ValueEmitted,
        Crossing Result,
        Shape? ResultJson,
        bool Later,
        bool Nullable,
        ImmutableArray<JavaParameter> Parameters,
        string Signature,
        Location Location,
        bool Broken,
        ImmutableArray<Diagnostic> Diagnostics)
    {
        public static JavaMethod Failed(Location location, List<Diagnostic> diagnostics) =>
            new(string.Empty, string.Empty, default, null, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, null, Crossing.Void, null, false, false, ImmutableArray<JavaParameter>.Empty, string.Empty, location, true, diagnostics.ToImmutableArray());
    }

    /// <summary>A <c>[JavaExport]</c> method: <see cref="Method"/> as its entry point calls it, empty where the build refused it.</summary>
    private sealed record JavaExport(
        string Method,
        string Shown,
        string JavaName,
        string JavaClass,
        ImmutableArray<Way> Parameters,
        Location Location,
        ImmutableArray<Diagnostic> Diagnostics)
    {
        public static JavaExport Failed(Location location, List<Diagnostic> diagnostics) =>
            new(string.Empty, string.Empty, string.Empty, string.Empty, ImmutableArray<Way>.Empty, location, diagnostics.ToImmutableArray());
    }

    private sealed record StandIn(string? Of, string Type, bool Reachable, ImmutableArray<StandInMethod> Methods);

    private sealed record StandInMethod(string Name, string Signature, Location Location);

    private sealed record Project(ProjectKind Kind, string? AndroidNamespace, bool AllowsUnsafe);
}
