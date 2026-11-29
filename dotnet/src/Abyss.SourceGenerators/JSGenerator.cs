using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes what a game's <c>[JSImport]</c> and <c>[JSExport]</c> methods are: the bodies of the
/// first, which call the page in a browser and the class's stand-in elsewhere; the second given to
/// the page; the JSON each type that crosses is written and read as; and the page's half, the
/// <c>game.js</c> and <c>game.d.ts</c> a web build writes beside the page.
/// </summary>
/// <remarks>
/// <para>
/// <b>No name is a string where a call is made.</b> A method's function is its own name camel-cased
/// in the script named after its class, <c>web/Ads.js</c>; the game's scripts are given to the
/// generator (<c>dotnet/build/Abyss.Game.targets</c>), which says where one does not export a
/// function a method calls (ABYSS035).
/// </para>
/// <para>
/// <b>Written out, not found by reflection</b>, as <c>[Preferences]</c> are: a game for the web is
/// compiled ahead of time and trimmed, so each type's members are named here as code.
/// </para>
/// <para>
/// <b>Both halves in one body</b>, under <c>#if ABYSS_WEB</c>, which only a web build defines
/// (<c>dotnet/build/Abyss.Web.targets</c>): the editor's and a desktop build's call the stand-in.
/// </para>
/// <para>
/// <b>The page's half is text in a comment</b> of <c>AbyssGameScript.g.cs</c>: a generator writes
/// only C#, so a web build has the compiler write its sources to disk and takes the text from there.
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class JSGenerator : IIncrementalGenerator
{
    private const string ImportAttribute = "Abyss.Core.JSImportAttribute";
    private const string ExportAttribute = "Abyss.Core.JSExportAttribute";
    private const string StandInAttribute = "Abyss.Core.JSStandInAttribute";
    private const string ExportsAttribute = "Abyss.Core.JSExportsAttribute";

    /// <summary>The step the referenced packages' exports come out of, named for the tests that check it is cached.</summary>
    private const string ReferencedStep = "Referenced";
    private const string Calls = "global::Abyss.Core.JSCalls";
    private const string Json = "global::System.Text.Json";
    private const string Helper = "global::__AbyssJS";

    /// <summary>The marks around the page's half in <c>AbyssGameScript.g.cs</c>, which a web build looks for.</summary>
    public const string ScriptStart = "/*abyss:game.js";
    public const string ScriptEnd = "abyss:game.js*/";
    public const string TypesStart = "/*abyss:game.d.ts";
    public const string TypesEnd = "abyss:game.d.ts*/";

    /// <summary>How deep a type's members go before it is taken for one that holds itself.</summary>
    private const int MaximumDepth = 8;

    private static readonly HashSet<string> JsReserved =
    [
        "arguments", "await", "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete",
        "do", "else", "enum", "eval", "export", "extends", "false", "finally", "for", "function", "if", "implements",
        "import", "in", "instanceof", "interface", "let", "new", "null", "package", "private", "protected", "public",
        "return", "static", "super", "switch", "this", "throw", "true", "try", "typeof", "var", "void", "while", "with", "yield",
    ];

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<MethodModel> imports = context.SyntaxProvider.ForAttributeWithMetadataName(
            ImportAttribute,
            predicate: static (node, _) => node is MethodDeclarationSyntax,
            transform: static (ctx, _) => Interpret(ctx, import: true));
        IncrementalValuesProvider<MethodModel> exports = context.SyntaxProvider.ForAttributeWithMetadataName(
            ExportAttribute,
            predicate: static (node, _) => node is MethodDeclarationSyntax,
            transform: static (ctx, _) => Interpret(ctx, import: false));
        IncrementalValuesProvider<StandIn> standIns = context.SyntaxProvider.ForAttributeWithMetadataName(
            StandInAttribute,
            predicate: static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax,
            transform: static (ctx, _) => InterpretStandIn(ctx));
        IncrementalValuesProvider<Script> scripts = context.AdditionalTextsProvider
            .Where(static text => text.Path.EndsWith(".js", StringComparison.OrdinalIgnoreCase))
            .Select(static (text, token) => new Script(
                Path.GetFileNameWithoutExtension(text.Path),
                Exported(text.GetText(token)?.ToString() ?? string.Empty)));
        IncrementalValueProvider<Project> project = context.AnalyzerConfigOptionsProvider
            .Select(static (options, _) => new Project(Projects.KindOf(options.GlobalOptions), Projects.PackageIdOf(options.GlobalOptions)));
        // Read from the whole compilation, so asked again at every edit, and compared by its items.
        IncrementalValueProvider<ImmutableArray<Referenced>> referenced = context.CompilationProvider
            .Select(static (compilation, _) => ReferencedExports(compilation))
            .WithComparer(SameItems<Referenced>.Instance)
            .WithTrackingName(ReferencedStep);

        var all = imports.Collect()
            .Combine(exports.Collect())
            .Combine(standIns.Collect())
            .Combine(scripts.Collect())
            .Combine(project)
            .Combine(referenced);
        context.RegisterSourceOutput(all, static (spc, input) =>
        {
            (((((ImmutableArray<MethodModel> imported, ImmutableArray<MethodModel> exported), ImmutableArray<StandIn> stand), ImmutableArray<Script> js), Project kind), ImmutableArray<Referenced> packages) = input;
            Emit(spc, imported, exported, stand, js, kind, packages);
        });
    }

    /// <summary>
    /// The <c>[JSExport]</c> methods of the packages a game references, as each package's own
    /// generator wrote them into it (<c>JSExportsAttribute</c>), for the game's <c>game.js</c>.
    /// </summary>
    private static ImmutableArray<Referenced> ReferencedExports(Compilation compilation)
    {
        var found = new List<Referenced>();
        foreach (IAssemblySymbol assembly in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            foreach (AttributeData attribute in assembly.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() == ExportsAttribute
                    && attribute.ConstructorArguments.Length == 3
                    && attribute.ConstructorArguments.All(argument => argument.Value is string))
                {
                    found.Add(new Referenced(
                        assembly.Name,
                        (string)attribute.ConstructorArguments[0].Value!,
                        (string)attribute.ConstructorArguments[1].Value!,
                        (string)attribute.ConstructorArguments[2].Value!));
                }
            }
        }

        return found.OrderBy(each => each.Assembly, StringComparer.Ordinal).ToImmutableArray();
    }

    // -----------------------------------------------------------------------------------------
    // Interpretation
    // -----------------------------------------------------------------------------------------

    private static MethodModel Interpret(GeneratorAttributeSyntaxContext context, bool import)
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
        ImmutableArray<TypeNest> nesting = default;
        if (import)
        {
            bool declaration = syntax.Modifiers.Any(SyntaxKind.PartialKeyword) && syntax.Body is null && syntax.ExpressionBody is null;
            nesting = plain && declaration ? Nesting(type) : default;
            if (nesting.IsDefault)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.JSImportMustBePartial, location, shown));
                return MethodModel.Failed(import, diagnostics);
            }
        }
        else if (!plain || method.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal) || !Reachable(type))
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.JSExportMustBeStatic, location, shown));
            return MethodModel.Failed(import, diagnostics);
        }

        // The result: nothing, a value, or a task of either.
        ITypeSymbol returned = method.ReturnType;
        ReturnKind returns;
        ITypeSymbol? valued = null;
        if (method.ReturnsVoid)
        {
            returns = ReturnKind.Void;
        }
        else if (returned is INamedTypeSymbol { Name: "Task", ContainingNamespace: { } taskSpace } task
            && taskSpace.ToDisplayString() == "System.Threading.Tasks")
        {
            returns = task.TypeArguments.Length == 0 ? ReturnKind.Task : ReturnKind.TaskOf;
            valued = task.TypeArguments.Length == 1 ? task.TypeArguments[0] : null;
        }
        else
        {
            returns = ReturnKind.Value;
            valued = returned;
        }

        bool broken = false;
        Shape? result = null;
        if (valued is not null)
        {
            result = ShapeOf(valued, 0, ImmutableHashSet<string>.Empty);
            if (result is null || (import && !result.Readable))
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.JSTypeDoesNotCross, location, shown, "result", valued.ToDisplayString(), Why(result, import)));
                broken = true;
            }
        }

        var parameters = new List<Parameter>();
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            Shape? shape = ShapeOf(parameter.Type, 0, ImmutableHashSet<string>.Empty);
            if (shape is null || (!import && !shape.Readable))
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.JSTypeDoesNotCross, parameter.Locations.FirstOrDefault() ?? location, shown, "parameter " + parameter.Name, parameter.Type.ToDisplayString(), Why(shape, !import)));
                broken = true;
                continue;
            }

            parameters.Add(new Parameter(
                parameter.Name,
                Escaped(parameter.Name),
                parameter.Type.ToDisplayString(Emitted),
                Display(parameter.Type),
                parameter.IsParams,
                shape));
        }

        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : null;
        return new MethodModel(
            import,
            Display(type),
            type.Name,
            nesting,
            ns,
            method.Name,
            Camel(method.Name),
            Keywords(method.DeclaredAccessibility),
            method.ReturnsVoid ? "void" : returned.ToDisplayString(Emitted),
            returns,
            result,
            parameters.ToImmutableArray(),
            Signature(method),
            location,
            broken,
            diagnostics.ToImmutableArray());
    }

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

    /// <summary>Why a type does not cross: none of the kinds that do, or none the page's value can be made into.</summary>
    private static string Why(Shape? shape, bool read) =>
        shape is null
            ? "only bool, numbers, string, enums, arrays and lists, nullable values, and classes, records and structs of those cross"
            : read
                ? "it cannot be made from what the page gives: it has no public constructor whose parameters are its members, and no parameterless one"
                : "it cannot be written";

    /// <summary>What a value of <paramref name="type"/> is written and read as; null for what does not cross.</summary>
    private static Shape? ShapeOf(ITypeSymbol type, int depth, ImmutableHashSet<string> holding)
    {
        if (depth > MaximumDepth)
        {
            return null;
        }

        bool nullableReference = type.IsReferenceType && type.NullableAnnotation == NullableAnnotation.Annotated;
        string display = Display(type);
        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean:
                return Shape.Simple(ShapeKind.Bool, display, "Bool", "boolean");
            case SpecialType.System_Byte:
            case SpecialType.System_SByte:
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
            case SpecialType.System_Int64:
            case SpecialType.System_UInt64:
            case SpecialType.System_Single:
            case SpecialType.System_Double:
                return Shape.Simple(ShapeKind.Number, display, type.SpecialType.ToString().Replace("System_", string.Empty), "number");
            case SpecialType.System_String:
                return Shape.Simple(ShapeKind.String, display, "String", nullableReference ? "string | null" : "string");
        }

        if (type is IArrayTypeSymbol { Rank: 1 } array)
        {
            return ShapeOf(array.ElementType, depth + 1, holding) is { } element
                ? Shape.Of(ShapeKind.Array, display, "Array_" + element.Key, element, element.Ts + "[]")
                : null;
        }

        if (type is not INamedTypeSymbol named || InGeneric(named) && named.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T && !IsList(named))
        {
            return null;
        }

        if (named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return ShapeOf(named.TypeArguments[0], depth + 1, holding) is { } inner
                ? Shape.Of(ShapeKind.Nullable, display, "Nullable_" + inner.Key, inner, inner.Ts + " | null")
                : null;
        }

        if (IsList(named))
        {
            if (ShapeOf(named.TypeArguments[0], depth + 1, holding) is not { } element)
            {
                return null;
            }

            return Shape.Of(ShapeKind.List, display, (named.Name == "List" ? "List_" : "ReadOnlyList_") + element.Key, element, element.Ts + "[]");
        }

        if (named.TypeKind == TypeKind.Enum)
        {
            ImmutableArray<string> names = named.GetMembers().OfType<IFieldSymbol>()
                .Where(field => field.HasConstantValue).Select(field => field.Name).ToImmutableArray();
            return new Shape(ShapeKind.Enum, display, Key(named), null, ImmutableArray<ShapeMember>.Empty, names, ImmutableArray<string>.Empty, true, named.Name);
        }

        if (named.TypeKind is not (TypeKind.Class or TypeKind.Struct) || named.IsAbstract || named.IsStatic
            || named.SpecialType != SpecialType.None || holding.Contains(display) || !Reachable(named))
        {
            return null;
        }

        // A class, record or struct: its public members, each of what crosses.
        ImmutableHashSet<string> inside = holding.Add(display);
        var members = new List<ShapeMember>();
        var seen = new HashSet<string>();
        for (INamedTypeSymbol? current = named; current is not null && current.SpecialType != SpecialType.System_Object && current.SpecialType != SpecialType.System_ValueType; current = current.BaseType)
        {
            foreach (ISymbol symbol in current.GetMembers())
            {
                if (symbol.IsStatic || symbol.DeclaredAccessibility != Accessibility.Public || symbol.IsImplicitlyDeclared || !seen.Add(symbol.Name))
                {
                    continue;
                }

                (ITypeSymbol? memberType, bool settable, bool initOnly) = symbol switch
                {
                    IFieldSymbol field when !field.IsConst => (field.Type, !field.IsReadOnly, false),
                    IPropertySymbol property when !property.IsIndexer && property.GetMethod is { DeclaredAccessibility: Accessibility.Public } =>
                        (property.Type, property.SetMethod is { DeclaredAccessibility: Accessibility.Public }, property.SetMethod is { IsInitOnly: true }),
                    _ => (null, false, false),
                };
                if (memberType is null)
                {
                    continue;
                }

                if (ShapeOf(memberType, depth + 1, inside) is not { } shape)
                {
                    return null;
                }

                members.Add(new ShapeMember(symbol.Name, Camel(symbol.Name), memberType.ToDisplayString(Emitted), shape, settable, initOnly));
            }
        }

        // Made by the public constructor whose parameters are most of its members, or none.
        ImmutableArray<string> made = ImmutableArray<string>.Empty;
        bool readable = false;
        foreach (IMethodSymbol constructor in named.InstanceConstructors
            .Where(constructor => constructor.DeclaredAccessibility == Accessibility.Public)
            .OrderByDescending(constructor => constructor.Parameters.Length))
        {
            var order = new List<string>();
            foreach (IParameterSymbol parameter in constructor.Parameters)
            {
                ShapeMember? member = members.FirstOrDefault(each => string.Equals(each.Name, parameter.Name, StringComparison.OrdinalIgnoreCase));
                if (member is null || Display(parameter.Type) != member.Shape.Type)
                {
                    order = null;
                    break;
                }

                order.Add(member.Name);
            }

            if (order is not null && (order.Count > 0 || constructor.Parameters.Length == 0))
            {
                made = order.ToImmutableArray();
                readable = true;
                break;
            }
        }

        // A struct can always be made with none.
        readable |= named.TypeKind == TypeKind.Struct;
        return new Shape(ShapeKind.Object, display, Key(named), null, members.ToImmutableArray(), ImmutableArray<string>.Empty, made, readable && members.All(member => member.Shape.Readable), named.Name)
        {
            IsStruct = named.TypeKind == TypeKind.Struct,
        };
    }

    private static bool IsList(INamedTypeSymbol type) =>
        type.TypeArguments.Length == 1
        && type.ContainingNamespace?.ToDisplayString() == "System.Collections.Generic"
        && type.Name is "List" or "IReadOnlyList";

    private static bool InGeneric(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
        {
            if (current.IsGenericType)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the generated code, in the same assembly, can name the type: no part of it private or protected.</summary>
    private static bool Reachable(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal or Accessibility.NotApplicable))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The type and those it is inside, outermost first; default where one is not partial.</summary>
    private static ImmutableArray<TypeNest> Nesting(INamedTypeSymbol type)
    {
        ImmutableArray<TypeNest> nesting = Abyss.SourceGenerators.Nesting.Of(type, out ImmutableArray<INamedTypeSymbol> notPartial);
        return notPartial.IsEmpty && !nesting.Any(nest => nest.Keyword == "interface") ? nesting : default;
    }

    private static readonly SymbolDisplayFormat Emitted = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static string Display(ITypeSymbol type) => type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    /// <summary>What a method takes and gives, as two methods must have alike to stand in for each other.</summary>
    private static string Signature(IMethodSymbol method) =>
        (method.ReturnsVoid ? "void" : Display(method.ReturnType)) + "(" + string.Join(", ", method.Parameters.Select(parameter => Display(parameter.Type))) + ")";

    private static string Key(INamedTypeSymbol type)
    {
        string full = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Replace("global::", string.Empty);
        var key = new StringBuilder();
        foreach (char c in full)
        {
            key.Append(char.IsLetterOrDigit(c) ? c : '_');
        }

        return key.ToString();
    }

    private static string Keywords(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => "public",
        Accessibility.Internal => "internal",
        Accessibility.Protected => "protected",
        Accessibility.ProtectedOrInternal => "protected internal",
        Accessibility.ProtectedAndInternal => "private protected",
        _ => "private",
    };

    /// <summary>A name camel-cased, as JavaScript's are: <c>ShowRewarded</c> as <c>showRewarded</c>, <c>URLText</c> as <c>urlText</c>.</summary>
    internal static string Camel(string name)
    {
        if (name.Length == 0 || !char.IsUpper(name[0]))
        {
            return name;
        }

        char[] letters = name.ToCharArray();
        for (int i = 0; i < letters.Length && char.IsUpper(letters[i]); i++)
        {
            // The last capital of a run before a small letter starts the next word, and keeps.
            if (i > 0 && i + 1 < letters.Length && char.IsLower(letters[i + 1]))
            {
                break;
            }

            letters[i] = char.ToLowerInvariant(letters[i]);
        }

        return new string(letters);
    }

    private static string Escaped(string name) => JsReserved.Contains(name) ? "_" + name : name;

    /// <summary>What a script exports by name: its functions and values, and the names in its export lists.</summary>
    internal static ImmutableArray<string> Exported(string text)
    {
        var names = new HashSet<string>();
        foreach (Match match in Regex.Matches(text, @"\bexport\s+(?:async\s+)?function\s*\*?\s*([A-Za-z_$][\w$]*)"))
        {
            names.Add(match.Groups[1].Value);
        }

        foreach (Match match in Regex.Matches(text, @"\bexport\s+(?:const|let|var|class)\s+([A-Za-z_$][\w$]*)"))
        {
            names.Add(match.Groups[1].Value);
        }

        foreach (Match match in Regex.Matches(text, @"\bexport\s*\{([^}]*)\}"))
        {
            foreach (string part in match.Groups[1].Value.Split(','))
            {
                string[] words = part.Trim().Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0)
                {
                    names.Add(words[words.Length - 1]);
                }
            }
        }

        return names.OrderBy(name => name, StringComparer.Ordinal).ToImmutableArray();
    }

    // -----------------------------------------------------------------------------------------
    // Emission
    // -----------------------------------------------------------------------------------------

    private static void Emit(
        SourceProductionContext context,
        ImmutableArray<MethodModel> imported,
        ImmutableArray<MethodModel> exported,
        ImmutableArray<StandIn> standIns,
        ImmutableArray<Script> scripts,
        Project project,
        ImmutableArray<Referenced> packages)
    {
        foreach (MethodModel method in imported.Concat(exported))
        {
            foreach (Diagnostic diagnostic in method.Diagnostics)
            {
                context.ReportDiagnostic(diagnostic);
            }
        }

        ImmutableArray<MethodModel> imports = imported.Where(method => method.Nesting is { IsDefault: false }).ToImmutableArray();
        ImmutableArray<MethodModel> exports = exported.Where(method => method.Name.Length > 0 && !method.Broken).ToImmutableArray();
        bool game = project.Kind == ProjectKind.Game;
        if (imports.IsEmpty && exports.IsEmpty && !(game && packages.Length > 0))
        {
            return;
        }

        // Where a script does not export what a method calls: in a game or a package, whose scripts
        // the build gives.
        if (project.Kind is ProjectKind.Game or ProjectKind.Package)
        {
            foreach (MethodModel method in imports)
            {
                Script? script = scripts.FirstOrDefault(each => each.Name == method.ClassName);
                if (script is null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JSFunctionMissing, method.Location, method.ClassName + "." + method.Name, method.JsName, method.ClassName, "is not there"));
                }
                else if (!script.Exports.Contains(method.JsName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JSFunctionMissing, method.Location, method.ClassName + "." + method.Name, method.JsName, method.ClassName, "exports no " + method.JsName));
                }
            }
        }

        // Two exports the page would call by one name.
        var named = new Dictionary<string, MethodModel>();
        var given = new List<MethodModel>();
        foreach (MethodModel method in exports)
        {
            string name = method.ClassName + "." + method.JsName;
            if (named.TryGetValue(name, out MethodModel? first))
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JSExportTwice, method.Location, first.Type + "." + first.Name, method.Type + "." + method.Name, name));
                continue;
            }

            named[name] = method;
            given.Add(method);
        }

        // Each import's stand-in method, where its class has one.
        var standing = new Dictionary<MethodModel, string?>();
        foreach (MethodModel method in imports)
        {
            string? call = null;
            foreach (StandIn standIn in standIns.Where(each => each.Of == method.Type))
            {
                StandInMethod? same = standIn.Methods.FirstOrDefault(each => each.Name == method.Name);
                if (same is null)
                {
                    continue;
                }

                if (same.Signature != method.Signature || !standIn.Reachable)
                {
                    context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JSStandInDiffers, same.Location, standIn.Type.Replace("global::", string.Empty) + "." + same.Name, method.ClassName + "." + method.Name, same.Signature, method.Signature));
                    continue;
                }

                call = standIn.Type + "." + same.Name;
                break;
            }

            standing[method] = call;
        }

        var shapes = new Dictionary<string, Shape>();
        foreach (MethodModel method in imports.Concat(given).Where(method => !method.Broken))
        {
            foreach (Shape shape in method.Parameters.Select(parameter => parameter.Shape).Concat(method.Result is null ? [] : [method.Result]))
            {
                Gather(shape, shapes);
            }
        }

        // A package's scripts are its own, in a folder of its id beside the game's: its methods call
        // them there, so two packages' Ads.js never meet.
        string? package = project.Kind == ProjectKind.Package ? project.PackageId : null;
        string ScriptOf(MethodModel method) => package is null ? method.ClassName : $"{package}/{method.ClassName}";

        // A class the page calls by its name, exported by the game and a package or by two packages:
        // the page could reach only one of them, so the build stops, naming both.
        var classes = given.GroupBy(method => method.ClassName).ToDictionary(owner => owner.Key, owner => $"the game's {owner.First().Type.Replace("global::", string.Empty)}");
        var mine = new List<Referenced>();
        if (game)
        {
            foreach (Referenced referenced in packages)
            {
                bool clashes = false;
                foreach (string type in referenced.Names.Select(name => name.Split('.')[0]).Distinct())
                {
                    if (classes.TryGetValue(type, out string? first))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(Diagnostics.JSExportTwice, Location.None, first, $"{referenced.Assembly}'s {type}", type));
                        clashes = true;
                    }
                    else
                    {
                        classes[type] = $"{referenced.Assembly}'s {type}";
                    }
                }

                if (!clashes)
                {
                    mine.Add(referenced);
                }
            }
        }

        string? exportsAttribute = null;
        if (package is not null && given.Count > 0)
        {
            string names = string.Join("\n", given.Select(method => method.ClassName + "." + method.JsName));
            exportsAttribute = $"[assembly: global::Abyss.Core.JSExports({Literal(names)}, {Literal(ScriptBlocks(given))}, {Literal(TypeBlocks(given, shapes.Values))})]";
        }

        context.AddSource("JSBridge.g.cs", Bridge(imports, given, standing, shapes.Values, ScriptOf, exportsAttribute));
        if (game)
        {
            context.AddSource("AbyssGameScript.g.cs", GameScript(given, shapes.Values, mine));
        }
    }

    private static void Gather(Shape shape, Dictionary<string, Shape> shapes)
    {
        if (shapes.ContainsKey(shape.Key))
        {
            return;
        }

        shapes[shape.Key] = shape;
        if (shape.Element is not null)
        {
            Gather(shape.Element, shapes);
        }

        foreach (ShapeMember member in shape.Members)
        {
            Gather(member.Shape, shapes);
        }
    }

    private static string Bridge(ImmutableArray<MethodModel> imports, List<MethodModel> exports, Dictionary<MethodModel, string?> standing, IEnumerable<Shape> shapes, Func<MethodModel, string> scriptOf, string? exportsAttribute)
    {
        var w = new IndentedWriter();
        w.Line("// <auto-generated/>");
        w.Line("// The game's [JSImport] methods, which call its page in a browser and their stand-ins elsewhere,");
        w.Line("// its [JSExport] methods given to the page, and the JSON what crosses is written and read as.");
        w.Line("#nullable enable");
        w.Line("#pragma warning disable CS0168, CS0219, CS1591, CS8600, CS8601, CS8602, CS8603, CS8604, CS8619, CS8625, CA2255");
        w.Blank();
        if (exportsAttribute is not null)
        {
            w.Line("// What the package's [JSExport] methods are to the page, for the game's game.js.");
            w.Line(exportsAttribute);
            w.Blank();
        }


        foreach (IGrouping<string, MethodModel> owner in imports.GroupBy(method => method.Type))
        {
            MethodModel first = owner.First();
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

            foreach (MethodModel method in owner)
            {
                ImportBody(w, method, scriptOf(method), standing.TryGetValue(method, out string? call) ? call : null);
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

        w.Line("internal static class __AbyssJS");
        w.Open();
        if (exports.Count > 0)
        {
            w.Line("#if ABYSS_WEB");
            w.Line("/// <summary>The game's [JSExport] methods, given to the page as the game starts.</summary>");
            w.Line("[global::System.Runtime.CompilerServices.ModuleInitializer]");
            w.Line("internal static void Exports()");
            w.Open();
            foreach (MethodModel method in exports)
            {
                ExportRegistration(w, method);
            }

            w.Close();
            w.Line("#endif");
            w.Blank();
        }

        foreach (Shape shape in shapes.OrderBy(shape => shape.Key, StringComparer.Ordinal))
        {
            Writer(w, shape);
            Reader(w, shape);
        }

        w.Close();
        return w.ToString();
    }

    private static void ImportBody(IndentedWriter w, MethodModel method, string scriptName, string? standIn)
    {
        string parameters = string.Join(", ", method.Parameters.Select(parameter => (parameter.IsParams ? "params " : string.Empty) + parameter.Emitted + " " + Identifier(parameter.Name)));
        string arguments = string.Join(", ", method.Parameters.Select(parameter => Identifier(parameter.Name)));
        w.Line($"{method.Accessibility} static partial {method.ReturnEmitted} {method.Name}({parameters})");
        w.Open();
        if (method.Broken)
        {
            w.Line($"throw new global::System.NotSupportedException(\"{method.ClassName}.{method.Name} has what does not cross to the page: the build says what\");");
            w.Close();
            return;
        }

        w.Line("#if ABYSS_WEB");
        if (method.Parameters.Length == 0)
        {
            w.Line("string __args = \"[]\";");
        }
        else
        {
            w.Line($"string __args = {Calls}.Write(__writer =>");
            w.Open();
            w.Line("__writer.WriteStartArray();");
            foreach (Parameter parameter in method.Parameters)
            {
                w.Line($"{Helper}.Write_{parameter.Shape.Key}(__writer, {Identifier(parameter.Name)});");
            }

            w.Line("__writer.WriteEndArray();");
            w.Close();
            w.Line(");");
        }

        string script = Literal(scriptName);
        string function = Literal(method.JsName);
        switch (method.Returns)
        {
            case ReturnKind.Void:
                w.Line($"{Calls}.Call({script}, {function}, __args);");
                break;
            case ReturnKind.Value:
                w.Line($"return {Calls}.Read({Calls}.Call({script}, {function}, __args), {Helper}.Read_{method.Result!.Key})!;");
                break;
            case ReturnKind.Task:
                w.Line($"return {Calls}.Done({Calls}.CallAsync({script}, {function}, __args));");
                break;
            case ReturnKind.TaskOf:
                w.Line($"return {Calls}.ReadAsync({Calls}.CallAsync({script}, {function}, __args), {Helper}.Read_{method.Result!.Key})!;");
                break;
        }

        w.Line("#else");
        if (standIn is not null)
        {
            w.Line((method.Returns == ReturnKind.Void ? string.Empty : "return ") + $"{standIn}({arguments});");
        }
        else
        {
            w.Line($"{Calls}.NotAnswered({Literal(method.ClassName + "." + method.Name)});");
            w.Line(method.Returns switch
            {
                ReturnKind.Void => "return;",
                ReturnKind.Value => "return default!;",
                ReturnKind.Task => "return global::System.Threading.Tasks.Task.CompletedTask;",
                _ => $"return global::System.Threading.Tasks.Task.FromResult<{method.ReturnEmitted.Substring(method.ReturnEmitted.IndexOf('<') + 1, method.ReturnEmitted.Length - method.ReturnEmitted.IndexOf('<') - 2)}>(default!);",
            });
        }

        w.Line("#endif");
        w.Close();
    }

    private static void ExportRegistration(IndentedWriter w, MethodModel method)
    {
        bool waits = method.Returns is ReturnKind.Task or ReturnKind.TaskOf;
        w.Line($"{Calls}.{(waits ? "ExportAsync" : "Export")}({Literal(method.ClassName)}, {Literal(method.JsName)}, static __args =>");
        w.Open();
        w.Line($"{Json}.Utf8JsonReader __reader = {Calls}.Args(__args);");
        for (int i = 0; i < method.Parameters.Length; i++)
        {
            Parameter parameter = method.Parameters[i];
            w.Line($"{parameter.Emitted} __{i} = {Calls}.Present(ref __reader) ? {Helper}.Read_{parameter.Shape.Key}(ref __reader)! : default!;");
            w.Line($"{Calls}.Next(ref __reader);");
        }

        string call = $"{method.Type}.{method.Name}({string.Join(", ", method.Parameters.Select((_, i) => "__" + i))})";
        switch (method.Returns)
        {
            case ReturnKind.Void:
                w.Line(call + ";");
                w.Line("return \"null\";");
                break;
            case ReturnKind.Value:
                w.Line($"var __result = {call};");
                w.Line($"return {Calls}.Write(__writer => {Helper}.Write_{method.Result!.Key}(__writer, __result));");
                break;
            case ReturnKind.Task:
                w.Line($"return {Calls}.Then({call});");
                break;
            case ReturnKind.TaskOf:
                w.Line($"return {Calls}.Then({call}, {Helper}.Write_{method.Result!.Key});");
                break;
        }

        w.Close();
        w.Line(");");
    }

    private static void Writer(IndentedWriter w, Shape shape)
    {
        w.Line($"internal static void Write_{shape.Key}({Json}.Utf8JsonWriter writer, {shape.Type}{(shape.Kind is ShapeKind.Nullable ? string.Empty : IsReference(shape) ? "?" : string.Empty)} value)");
        w.Open();
        switch (shape.Kind)
        {
            case ShapeKind.Bool:
                w.Line("writer.WriteBooleanValue(value);");
                break;
            case ShapeKind.Number:
                w.Line(shape.Key is "Byte" or "SByte" or "Int16" or "UInt16" ? "writer.WriteNumberValue((int)value);" : "writer.WriteNumberValue(value);");
                break;
            case ShapeKind.String:
                w.Line("if (value is null) { writer.WriteNullValue(); } else { writer.WriteStringValue(value); }");
                break;
            case ShapeKind.Enum:
                foreach (string name in shape.EnumNames)
                {
                    w.Line($"if (value == {shape.Type}.{name}) {{ writer.WriteStringValue({Literal(Camel(name))}); return; }}");
                }

                w.Line("writer.WriteNumberValue(global::System.Convert.ToInt64(value));");
                break;
            case ShapeKind.Nullable:
                w.Line($"if (value is {{ }} held) {{ Write_{shape.Element!.Key}(writer, held); }} else {{ writer.WriteNullValue(); }}");
                break;
            case ShapeKind.Array:
            case ShapeKind.List:
                w.Line("if (value is null) { writer.WriteNullValue(); return; }");
                w.Line("writer.WriteStartArray();");
                w.Line($"foreach (var each in value) {{ Write_{shape.Element!.Key}(writer, each); }}");
                w.Line("writer.WriteEndArray();");
                break;
            case ShapeKind.Object:
                if (IsReference(shape))
                {
                    w.Line("if (value is null) { writer.WriteNullValue(); return; }");
                }

                w.Line("writer.WriteStartObject();");
                foreach (ShapeMember member in shape.Members)
                {
                    w.Line($"writer.WritePropertyName({Literal(member.JsName)});");
                    w.Line($"Write_{member.Shape.Key}(writer, value.{Identifier(member.Name)});");
                }

                w.Line("writer.WriteEndObject();");
                break;
        }

        w.Close();
        w.Blank();
    }

    private static void Reader(IndentedWriter w, Shape shape)
    {
        if (!shape.Readable)
        {
            return;
        }

        string nullable = shape.Kind is ShapeKind.Nullable ? string.Empty : IsReference(shape) ? "?" : string.Empty;
        w.Line($"internal static {shape.Type}{nullable} Read_{shape.Key}(ref {Json}.Utf8JsonReader reader)");
        w.Open();
        switch (shape.Kind)
        {
            case ShapeKind.Bool:
                w.Line($"return {Calls}.ReadBool(ref reader);");
                break;
            case ShapeKind.Number:
                w.Line(shape.Key switch
                {
                    "Int32" => $"return {Calls}.ReadInt(ref reader);",
                    "Int64" => $"return {Calls}.ReadLong(ref reader);",
                    "Single" => $"return {Calls}.ReadFloat(ref reader);",
                    "Double" => $"return {Calls}.ReadDouble(ref reader);",
                    _ => $"return ({shape.Type}){Calls}.ReadLong(ref reader);",
                });
                break;
            case ShapeKind.String:
                w.Line($"return {Calls}.ReadString(ref reader);");
                break;
            case ShapeKind.Enum:
                w.Line($"if (reader.TokenType == {Json}.JsonTokenType.Number) {{ return ({shape.Type})reader.GetInt64(); }}");
                w.Line("string? name = reader.GetString();");
                foreach (string name in shape.EnumNames)
                {
                    w.Line($"if (name == {Literal(Camel(name))} || name == {Literal(name)}) {{ return {shape.Type}.{name}; }}");
                }

                w.Line($"throw new {Json}.JsonException($\"'{{name}}' is no {shape.Ts}\");");
                break;
            case ShapeKind.Nullable:
                w.Line($"return reader.TokenType == {Json}.JsonTokenType.Null ? null : Read_{shape.Element!.Key}(ref reader);");
                break;
            case ShapeKind.Array:
            case ShapeKind.List:
                w.Line($"if (reader.TokenType == {Json}.JsonTokenType.Null) {{ return null; }}");
                w.Line($"if (reader.TokenType != {Json}.JsonTokenType.StartArray) {{ throw new {Json}.JsonException($\"{{reader.TokenType}} is no array\"); }}");
                w.Line($"var items = new global::System.Collections.Generic.List<{shape.Element!.Type}>();");
                w.Line($"while (reader.Read() && reader.TokenType != {Json}.JsonTokenType.EndArray) {{ items.Add(Read_{shape.Element.Key}(ref reader)!); }}");
                w.Line(shape.Kind == ShapeKind.Array ? "return items.ToArray();" : "return items;");
                break;
            case ShapeKind.Object:
                w.Line($"if (reader.TokenType == {Json}.JsonTokenType.Null) {{ return default; }}");
                w.Line($"if (reader.TokenType != {Json}.JsonTokenType.StartObject) {{ throw new {Json}.JsonException($\"{{reader.TokenType}} is no {shape.Ts}\"); }}");
                for (int i = 0; i < shape.Members.Length; i++)
                {
                    w.Line($"{shape.Members[i].Emitted} __{i} = default!;");
                    w.Line($"bool __has{i} = false;");
                }

                w.Line($"while (reader.Read() && reader.TokenType != {Json}.JsonTokenType.EndObject)");
                w.Open();
                w.Line("string? name = reader.GetString();");
                w.Line("reader.Read();");
                w.Line("switch (name)");
                w.Open();
                for (int i = 0; i < shape.Members.Length; i++)
                {
                    w.Line($"case {Literal(shape.Members[i].JsName)}: __{i} = Read_{shape.Members[i].Shape.Key}(ref reader)!; __has{i} = true; break;");
                }

                w.Line("default: reader.Skip(); break;");
                w.Close();
                w.Close();
                // Made with what its constructor takes and its members set only as it is made; then each
                // member the page gave of the rest, so one it left out keeps what the type starts it with.
                string made = string.Join(", ", shape.Made.Select(name => "__" + IndexOf(shape, name)));
                var later = shape.Members
                    .Select((member, i) => (member, i))
                    .Where(pair => pair.member.Settable && !shape.Made.Contains(pair.member.Name))
                    .ToList();
                IEnumerable<string> set = later.Where(pair => pair.member.InitOnly).Select(pair => $"{Identifier(pair.member.Name)} = __{pair.i}");
                string initializer = set.Any() ? " { " + string.Join(", ", set) + " }" : string.Empty;
                w.Line($"var __made = new {shape.Type}({made}){initializer};");
                foreach ((ShapeMember member, int i) in later.Where(pair => !pair.member.InitOnly))
                {
                    w.Line($"if (__has{i}) {{ __made.{Identifier(member.Name)} = __{i}; }}");
                }

                w.Line("return __made;");
                break;
        }

        w.Close();
        w.Blank();
    }

    private static int IndexOf(Shape shape, string name)
    {
        for (int i = 0; i < shape.Members.Length; i++)
        {
            if (shape.Members[i].Name == name)
            {
                return i;
            }
        }

        return -1;
    }

    private static bool IsReference(Shape shape) => shape.Kind is ShapeKind.String or ShapeKind.Array or ShapeKind.List || (shape.Kind == ShapeKind.Object && !shape.IsStruct);

    /// <summary>What game.js holds of <paramref name="exports"/>: an object for each class, a function for each method.</summary>
    private static string ScriptBlocks(List<MethodModel> exports)
    {
        var js = new StringBuilder();
        foreach (IGrouping<string, MethodModel> owner in exports.GroupBy(method => method.ClassName))
        {
            js.AppendLine();
            js.AppendLine($"export const {owner.Key} = Object.freeze({{");
            foreach (MethodModel method in owner)
            {
                string names = string.Join(", ", method.Parameters.Select(parameter => parameter.JsName));
                js.AppendLine($"    {method.JsName}: ({names}) => callGame({Quoted(method.ClassName)}, {Quoted(method.JsName)}, [{names}]),");
            }

            js.AppendLine("});");
        }

        return js.ToString();
    }

    /// <summary>What game.d.ts holds of <paramref name="exports"/>: the types that cross, and each class's methods.</summary>
    private static string TypeBlocks(List<MethodModel> exports, IEnumerable<Shape> shapes)
    {
        var ts = new StringBuilder();
        foreach (Shape shape in shapes.Where(shape => shape.Kind is ShapeKind.Enum or ShapeKind.Object).OrderBy(shape => shape.Ts, StringComparer.Ordinal))
        {
            ts.AppendLine();
            if (shape.Kind == ShapeKind.Enum)
            {
                ts.AppendLine($"export type {shape.Ts} = {string.Join(" | ", shape.EnumNames.Select(name => Quoted(Camel(name))))};");
                continue;
            }

            ts.AppendLine($"export interface {shape.Ts} {{");
            foreach (ShapeMember member in shape.Members)
            {
                ts.AppendLine($"    {member.JsName}: {member.Shape.Ts};");
            }

            ts.AppendLine("}");
        }

        foreach (IGrouping<string, MethodModel> owner in exports.GroupBy(method => method.ClassName))
        {
            ts.AppendLine();
            ts.AppendLine($"export declare const {owner.Key}: {{");
            foreach (MethodModel method in owner)
            {
                string result = method.Result?.Ts ?? "void";
                ts.AppendLine($"    {method.JsName}({string.Join(", ", method.Parameters.Select(parameter => parameter.JsName + ": " + parameter.Shape.Ts))}): Promise<{result}>;");
            }

            ts.AppendLine("};");
        }

        return ts.ToString();
    }

    /// <summary>The page's half of the game's <c>[JSExport]</c> methods and its packages', game.js and game.d.ts, between the marks a web build takes them from.</summary>
    private static string GameScript(List<MethodModel> exports, IEnumerable<Shape> shapes, List<Referenced> packages)
    {
        var js = new StringBuilder();
        js.AppendLine("// Written by the build: the game's [JSExport] methods and its packages', for its scripts. Each gives a");
        js.AppendLine("// promise of what its method gives, since the game runs it at the start of its next frame.");
        js.AppendLine("import { callGame } from \"./abyss-web.js\";");
        js.Append(ScriptBlocks(exports));

        var ts = new StringBuilder();
        ts.AppendLine("// Written by the build: what game.js gives the game's scripts, and the types that cross.");
        ts.Append(TypeBlocks(exports, shapes));

        foreach (Referenced package in packages)
        {
            js.AppendLine();
            js.AppendLine($"// {package.Assembly}'s");
            js.Append(package.Script);
            ts.AppendLine();
            ts.AppendLine($"// {package.Assembly}'s");
            ts.Append(package.Types);
        }

        var file = new StringBuilder();
        file.AppendLine("// <auto-generated/>");
        file.AppendLine("// The page's half of the game's [JSExport] methods: game.js and game.d.ts, which a web build writes");
        file.AppendLine("// beside its page from between these marks.");
        file.AppendLine(ScriptStart);
        file.Append(js);
        file.AppendLine(ScriptEnd);
        file.AppendLine(TypesStart);
        file.Append(ts);
        file.AppendLine(TypesEnd);
        return file.ToString();
    }

    private static string Identifier(string name) => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None ? "@" + name : name;

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);

    private static string Quoted(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    // -----------------------------------------------------------------------------------------
    // Models
    // -----------------------------------------------------------------------------------------

    private enum ReturnKind
    {
        Void,
        Value,
        Task,
        TaskOf,
    }

    private enum ShapeKind
    {
        Bool,
        Number,
        String,
        Enum,
        Nullable,
        Array,
        List,
        Object,
    }

    /// <summary>What a value is written and read as: its kind, its type, the name of its JSON methods, and TypeScript's name for it.</summary>
    private sealed record Shape(
        ShapeKind Kind,
        string Type,
        string Key,
        Shape? Element,
        ImmutableArray<ShapeMember> Members,
        ImmutableArray<string> EnumNames,
        ImmutableArray<string> Made,
        bool Readable,
        string Ts)
    {
        public bool IsStruct { get; init; }

        public static Shape Simple(ShapeKind kind, string type, string key, string ts) => new(kind, type, key, null, ImmutableArray<ShapeMember>.Empty, ImmutableArray<string>.Empty, ImmutableArray<string>.Empty, true, ts);

        public static Shape Of(ShapeKind kind, string type, string key, Shape element, string ts) => new(kind, type, key, element, ImmutableArray<ShapeMember>.Empty, ImmutableArray<string>.Empty, ImmutableArray<string>.Empty, element.Readable, ts);
    }

    private sealed record ShapeMember(string Name, string JsName, string Emitted, Shape Shape, bool Settable, bool InitOnly);

    private sealed record Parameter(string Name, string JsName, string Emitted, string Type, bool IsParams, Shape Shape);

    private sealed record MethodModel(
        bool Import,
        string Type,
        string ClassName,
        ImmutableArray<TypeNest> Nesting,
        string? Namespace,
        string Name,
        string JsName,
        string Accessibility,
        string ReturnEmitted,
        ReturnKind Returns,
        Shape? Result,
        ImmutableArray<Parameter> Parameters,
        string Signature,
        Location Location,
        bool Broken,
        ImmutableArray<Diagnostic> Diagnostics)
    {
        public static MethodModel Failed(bool import, List<Diagnostic> diagnostics) =>
            new(import, string.Empty, string.Empty, default, null, string.Empty, string.Empty, string.Empty, string.Empty, ReturnKind.Void, null, ImmutableArray<Parameter>.Empty, string.Empty, Location.None, true, diagnostics.ToImmutableArray());
    }

    private sealed record StandIn(string? Of, string Type, bool Reachable, ImmutableArray<StandInMethod> Methods);

    private sealed record StandInMethod(string Name, string Signature, Location Location);

    private sealed record Script(string Name, ImmutableArray<string> Exports);

    /// <summary>What the project is: a game, a package and its id, or neither.</summary>
    private sealed record Project(ProjectKind Kind, string? PackageId);

    /// <summary>A referenced package's <c>[JSExport]</c> methods, as its generator wrote them: by assembly, <c>Class.method</c> a line each, and its parts of game.js and game.d.ts.</summary>
    private sealed record Referenced(string Assembly, string Lines, string Script, string Types)
    {
        /// <summary>Its methods, <c>Class.method</c> each.</summary>
        public IEnumerable<string> Names => Lines.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Arrays equal when their items are, in order: what a step building a new array at each edit is
    /// compared by, so one equal to the last leaves what follows it cached.
    /// </summary>
    private sealed class SameItems<T> : IEqualityComparer<ImmutableArray<T>>
    {
        public static readonly SameItems<T> Instance = new();

        public bool Equals(ImmutableArray<T> x, ImmutableArray<T> y) => x.SequenceEqual(y);

        public int GetHashCode(ImmutableArray<T> obj) => obj.Length;
    }
}
