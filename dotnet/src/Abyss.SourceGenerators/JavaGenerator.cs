using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes the bodies of a package's <c>[JavaImport]</c> methods: on Android a call into the static
/// Java method of the same name, camel-cased, in the Java class named after the method's class in the
/// package's Android namespace; elsewhere the class's stand-in, or the result's default, said once.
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
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class JavaGenerator : IIncrementalGenerator
{
    private const string ImportAttribute = "Abyss.Core.JavaImportAttribute";
    private const string StandInAttribute = "Abyss.Core.JavaStandInAttribute";
    private const string Calls = "global::Abyss.Core.JavaCalls";
    private const string Argument = "global::Abyss.Core.JavaArgument";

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
        IncrementalValueProvider<Project> project = context.AnalyzerConfigOptionsProvider
            .Select(static (options, _) => new Project(
                Projects.KindOf(options.GlobalOptions),
                Projects.AndroidNamespaceOf(options.GlobalOptions) ?? Projects.PackageIdOf(options.GlobalOptions)?.Replace('-', '_')));

        context.RegisterSourceOutput(imports.Collect().Combine(standIns.Collect()).Combine(project), static (spc, input) =>
        {
            ((ImmutableArray<JavaMethod> methods, ImmutableArray<StandIn> stand), Project kind) = input;
            Emit(spc, methods, stand, kind);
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
                diagnostics.Add(Diagnostic.Create(Diagnostics.JavaTypeDoesNotCross, location, shown, "result", method.ReturnType.ToDisplayString()));
                broken = true;
            }
        }

        var parameters = new List<JavaParameter>();
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (CrossingOf(parameter.Type) is null || parameter.IsParams)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.JavaTypeDoesNotCross, parameter.Locations.FirstOrDefault() ?? location, shown, "parameter " + parameter.Name, parameter.Type.ToDisplayString()));
                broken = true;
                continue;
            }

            parameters.Add(new JavaParameter(parameter.Name, parameter.Type.ToDisplayString(Emitted)));
        }

        // A string or an array it says is never null, which Java may still give: refused as Java's.
        bool nullable = method.ReturnType.NullableAnnotation != NullableAnnotation.NotAnnotated;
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
            result,
            nullable,
            parameters.ToImmutableArray(),
            Signature(method),
            location,
            broken,
            diagnostics.ToImmutableArray());
    }

    /// <summary>What a type crosses to Java as: Java's own of its kind; null for one that does not cross.</summary>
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

    private static void Emit(SourceProductionContext context, ImmutableArray<JavaMethod> methods, ImmutableArray<StandIn> standIns, Project project)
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
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JavaImportOutsidePackage, method.Location, method.ClassName + "." + method.Name));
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
        string given = "[" + string.Join(", ", method.Parameters.Select(parameter => $"{Argument}.Of({Identifier(parameter.Name)})")) + "]";
        string call = $"{Calls}.Call{method.Result}({Literal(javaClass)}, {Literal(method.JavaName)}, {given})";
        if (method.Result == Crossing.Void)
        {
            w.Line(call + ";");
        }
        else if (method.Result is Crossing.String or Crossing.Bytes && !method.Nullable)
        {
            string type = method.Result == Crossing.String ? "string" : "byte[]";
            w.Line($"return {call} ?? {Calls}.ReturnedNull<{type}>({Literal(javaClass + "." + method.JavaName)});");
        }
        else
        {
            w.Line($"return {call};");
        }

        w.Line("#else");
        if (standIn is not null)
        {
            w.Line((method.Result == Crossing.Void ? string.Empty : "return ") + $"{standIn}({arguments});");
        }
        else
        {
            w.Line($"{Calls}.NotAnswered({Literal(method.ClassName + "." + method.Name)});");
            w.Line(method.Result == Crossing.Void ? "return;" : "return default!;");
        }

        w.Line("#endif");
        w.Close();
    }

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
    }

    private sealed record JavaParameter(string Name, string Emitted);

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
        Crossing Result,
        bool Nullable,
        ImmutableArray<JavaParameter> Parameters,
        string Signature,
        Location Location,
        bool Broken,
        ImmutableArray<Diagnostic> Diagnostics)
    {
        public static JavaMethod Failed(Location location, List<Diagnostic> diagnostics) =>
            new(string.Empty, string.Empty, default, null, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, Crossing.Void, false, ImmutableArray<JavaParameter>.Empty, string.Empty, location, true, diagnostics.ToImmutableArray());
    }

    private sealed record StandIn(string? Of, string Type, bool Reachable, ImmutableArray<StandInMethod> Methods);

    private sealed record StandInMethod(string Name, string Signature, Location Location);

    private sealed record Project(ProjectKind Kind, string? AndroidNamespace);
}
