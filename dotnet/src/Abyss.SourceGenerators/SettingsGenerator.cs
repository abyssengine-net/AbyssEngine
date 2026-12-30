using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Gives project settings that are a class (<c>[ProjectSettings]</c> on a class) what a struct's get
/// from the component generator: how it is written and read, a description of its members for
/// Project Settings and a pack, and its <c>Register</c>, which the game's registration calls. Each
/// class the settings hold, in a list or alone, is given the same but <c>Register</c>.
/// </summary>
/// <remarks>
/// Members are written out as code, not found by reflection: a built game is compiled ahead of time
/// and trimmed. The reading and writing are a player's preferences' (<see cref="PreferencesGenerator"/>),
/// forgiving member by member, so a file written before the class changed still reads.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class SettingsGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Abyss.Core.ProjectSettingsAttribute";
    private const string PreferencesAttributeName = "Abyss.Core.PreferencesAttribute";
    private const string DataInterfaceName = "Abyss.Core.IPreferencesData";
    private const string TooltipName = "Abyss.Core.TooltipAttribute";
    private const string RangeName = "Abyss.Core.RangeAttribute";
    private const string HideName = "Abyss.Core.HideInInspectorAttribute";
    private const string FormerlyName = "Abyss.Core.FormerlySerializedAsAttribute";
    private const string RequiredName = "Abyss.Core.RequiredAttribute";
    private const string UniqueName = "Abyss.Core.UniqueAttribute";
    private const string PatternName = "Abyss.Core.PatternAttribute";
    private const string RulesName = "Abyss.Core.SettingsRules<T>";
    private const string KeysName = "Abyss.Core.KeysAttribute";
    private const string KeyNameName = "Abyss.Core.KeyNameAttribute";
    private const string SettingsKeysName = "Abyss.Core.SettingsKeysAttribute";
    private const string Core = "global::Abyss.Core.";

    /// <summary>What each value a member holds is, as <c>SettingsValueKind</c> names it, by its type's full name.</summary>
    private static readonly Dictionary<string, string> Kinds = new()
    {
        ["bool"] = "Bool", ["sbyte"] = "SByte", ["byte"] = "Byte", ["short"] = "Short", ["ushort"] = "UShort",
        ["int"] = "Int", ["uint"] = "UInt", ["long"] = "Long", ["ulong"] = "ULong", ["float"] = "Float",
        ["double"] = "Double", ["string"] = "Text", ["System.Numerics.Vector2"] = "Vector2",
        ["System.Numerics.Vector3"] = "Vector3", ["System.Numerics.Vector4"] = "Vector4",
        ["System.Numerics.Quaternion"] = "Quaternion",
    };

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<ImmutableArray<Result>> settings = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeName,
                predicate: static (node, _) => node is ClassDeclarationSyntax
                    || (node is RecordDeclarationSyntax record && !record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword)),
                transform: static (ctx, _) => Interpret(ctx))
            .Collect();

        // What checks settings past their attributes: a class deriving from SettingsRules<T>.
        IncrementalValueProvider<ImmutableArray<RulesModel>> rules = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is ClassDeclarationSyntax { BaseList: not null },
                transform: static (ctx, _) => RulesOf(ctx))
            .Where(static model => model is not null)
            .Select(static (model, _) => model!)
            .Collect();

        context.RegisterSourceOutput(settings.Combine(rules), static (spc, both) =>
        {
            (ImmutableArray<Result> results, ImmutableArray<RulesModel> checkers) = both;
            var registered = new HashSet<string>(results.Where(result => result.Registered is not null).Select(result => result.Registered!.Settings.FullName), System.StringComparer.Ordinal);
            var said = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (RulesModel checker in checkers)
            {
                string? problem = checker.Problem ?? (registered.Contains(checker.Settings)
                    ? null
                    : $"{checker.Settings} is no settings class of this project's: mark it [ProjectSettings], in the same game or package");
                if (problem is not null && said.Add(checker.Name))
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.SettingsRulesNotUsable, checker.Location, checker.Name, problem));
                }
            }

            // A class two settings hold is written once.
            var written = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (Result result in results)
            {
                foreach (Diagnostic diagnostic in result.Diagnostics)
                {
                    spc.ReportDiagnostic(diagnostic);
                }

                foreach ((string hint, string source) in result.Sources)
                {
                    if (written.Add(hint))
                    {
                        spc.AddSource(hint, source);
                    }
                }

                if (result.Registered is { } registration)
                {
                    ImmutableArray<string> checks = checkers
                        .Where(checker => checker.Problem is null && checker.Settings == registration.Settings.FullName)
                        .Select(checker => checker.Spelled)
                        .Distinct()
                        .OrderBy(name => name, System.StringComparer.Ordinal)
                        .ToImmutableArray();
                    spc.AddSource(registration.Settings.HintName.Replace(".settings.g.cs", ".register.g.cs"), EmitRegister(registration, checks));

                    // Each list that makes keys, said of the assembly, for a game's build to read from a package's.
                    string[] keyed = [.. registration.Settings.Members.Where(member => member.Keyed is not null).Select(member =>
                        $"[assembly: {Core}SettingsKeysAttribute({Literal(registration.File)}, {Literal(member.Kept.Name)}, {Literal(member.Keyed!.NamedBy)}, {Literal(member.Keyed.Name)}, typeof({member.Keyed.Key}))]")];
                    if (keyed.Length > 0)
                    {
                        spc.AddSource(registration.Settings.HintName.Replace(".settings.g.cs", ".keys.g.cs"), "// <auto-generated/>\n" + string.Join("\n", keyed) + "\n");
                    }
                }
            }
        });
    }

    /// <summary>A class deriving from <c>SettingsRules&lt;T&gt;</c>: its name, the settings it checks, and why it cannot be made, if it cannot; null for any other class.</summary>
    private static RulesModel? RulesOf(GeneratorSyntaxContext context)
    {
        if (context.SemanticModel.GetDeclaredSymbol(context.Node) is not INamedTypeSymbol type
            || type.BaseType is not { IsGenericType: true } based
            || based.ConstructedFrom.ToDisplayString() != RulesName
            || based.TypeArguments[0] is not INamedTypeSymbol settings)
        {
            return null;
        }

        string? problem = type.IsAbstract || type.IsGenericType
            ? "it must not be abstract or generic"
            : !type.InstanceConstructors.Any(constructor => constructor.Parameters.Length == 0 && constructor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)
                ? "it needs a constructor that takes nothing"
                : Hidden(type)
                    ? "it must not be private or protected, so its settings' registration can make it"
                    : null;
        return new RulesModel(
            type.ToDisplayString(),
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            settings.ToDisplayString(),
            problem,
            context.Node.GetLocation());
    }

    private static bool Hidden(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? at = type; at is not null; at = at.ContainingType)
        {
            if (at.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="type"/> can be made and given a generated part: a non-generic partial class, inside partial types, with a constructor that takes nothing.</summary>
    internal static bool Makeable(INamedTypeSymbol type) =>
        type.TypeKind == TypeKind.Class
        && !type.IsAbstract
        && !type.IsStatic
        && !type.IsGenericType
        && type.InstanceConstructors.Any(constructor => constructor.Parameters.Length == 0
            && constructor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)
        && Nesting.Of(type, out ImmutableArray<INamedTypeSymbol> notPartial).Length > 0
        && notPartial.IsEmpty;

    private static Result Interpret(GeneratorAttributeSyntaxContext context)
    {
        var diagnostics = new List<Diagnostic>();
        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return new Result(ImmutableArray<(string, string)>.Empty, diagnostics.ToImmutableArray());
        }

        Location location = context.TargetNode.GetLocation();
        (string title, string file, string? parent, string? refused) = SettingsPages.Of(type, context.Attributes.FirstOrDefault());
        // Written all the same, the error stopping the build: the game's registration names Register either way.
        if (Abyss.Core.ProjectSettingsNames.WhyNot(title, file) is { } why)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsMisnamed, location, type.Name, why));
        }

        if (refused is not null)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsParentUnusable, location, type.Name, refused));
        }

        if (!Makeable(type))
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsClassNotMakeable, location, type.ToDisplayString()));
            return new Result(ImmutableArray<(string, string)>.Empty, diagnostics.ToImmutableArray());
        }

        var classes = new List<ClassModel>();
        var described = new HashSet<string>(System.StringComparer.Ordinal);
        var holding = new HashSet<string>(System.StringComparer.Ordinal);
        ClassModel settings = Describe(type, location, context.SemanticModel.Compilation, classes, described, holding, diagnostics, root: true);
        var sources = classes.Select(model => (model.HintName, Emit(model))).ToImmutableArray();
        return new Result(sources, diagnostics.ToImmutableArray()) { Registered = new Registration(settings, title, file, parent) };
    }

    /// <summary>
    /// A class's members, described, and each class they hold described before it into
    /// <paramref name="classes"/>; <paramref name="holding"/> the classes being described around it, one
    /// of which it may not hold. A key is found among the lists of <paramref name="compilation"/>'s
    /// settings and of the packages it references.
    /// </summary>
    private static ClassModel Describe(
        INamedTypeSymbol type,
        Location location,
        Compilation compilation,
        List<ClassModel> classes,
        HashSet<string> described,
        HashSet<string> holding,
        List<Diagnostic> diagnostics,
        bool root = false)
    {
        string full = type.ToDisplayString();
        holding.Add(full);
        described.Add(full);
        var members = new List<MemberModel>();
        var seen = new HashSet<string>(System.StringComparer.Ordinal);
        for (INamedTypeSymbol? current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
        {
            foreach (ISymbol symbol in current.GetMembers())
            {
                if (symbol.IsStatic || symbol.DeclaredAccessibility != Accessibility.Public || symbol.IsImplicitlyDeclared || !seen.Add(symbol.Name))
                {
                    continue;
                }

                // A property with no setter at all is worked out from the rest, and passed over.
                (ITypeSymbol? memberType, bool settable) = symbol switch
                {
                    IFieldSymbol field when !field.IsConst => (field.Type, !field.IsReadOnly),
                    IPropertySymbol property when !property.IsIndexer && property.SetMethod is not null => (
                        property.Type,
                        property.GetMethod is { DeclaredAccessibility: Accessibility.Public }
                            && property.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false }),
                    _ => (null, false),
                };

                if (memberType is null)
                {
                    continue;
                }

                Location at = symbol.Locations.FirstOrDefault() ?? location;
                if (!settable)
                {
                    diagnostics.Add(Diagnostic.Create(Diagnostics.SettingNotKept, at, symbol.Name, memberType.ToDisplayString(), "it cannot be set again as the file is read"));
                    continue;
                }

                // A key a list makes, of these settings or a package's, a struct or a class: kept as its name,
                // and left out where its type says it may be, as a key struct's T? does.
                ITypeSymbol element = ElementOf(memberType, out bool isList);
                ITypeSymbol keyElement = PreferencesGenerator.KeyOfNullable(element) ?? element;
                string? keyOf = keyElement is INamedTypeSymbol { TypeKind: TypeKind.Struct or TypeKind.Class, SpecialType: SpecialType.None } keyType
                    && !Kinds.ContainsKey(keyElement.ToDisplayString())
                        ? KeysOf(keyType, compilation)
                        : null;
                string? keyText = keyOf is not null ? KeyText((INamedTypeSymbol)keyElement) : null;
                if (keyOf is not null && keyText is null)
                {
                    diagnostics.Add(Diagnostic.Create(Diagnostics.SettingNotKept, at, symbol.Name, memberType.ToDisplayString(), $"{keyElement.Name} needs a public string property named as what its constructor takes, which keeps the key's name"));
                    continue;
                }

                // A class of this project's is said why it cannot be held; any other is a type settings do not keep.
                if (keyOf is null
                    && element is INamedTypeSymbol { TypeKind: TypeKind.Class, SpecialType: not SpecialType.System_String } held
                    && held.Locations.Any(found => found.IsInSource))
                {
                    string heldName = held.ToDisplayString();
                    if (WhyNotHeld(held) is { } refused)
                    {
                        diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsDataNotMakeable, at, heldName, symbol.Name, refused));
                        continue;
                    }

                    if (holding.Contains(heldName))
                    {
                        diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsDataNotMakeable, at, heldName, symbol.Name, "it holds itself, which a file cannot keep"));
                        continue;
                    }

                    if (!described.Contains(heldName))
                    {
                        Describe(held, at, compilation, classes, described, holding, diagnostics);
                    }
                }

                if (PreferencesGenerator.ShapeOf(memberType, static candidate => WhyNotHeld(candidate) is null, candidate => keyText is not null && SymbolEqualityComparer.Default.Equals(candidate, keyElement) ? keyText : null) is not { } shape
                    || (keyText is not null ? "Key" : KindOf(element)) is not { } kind)
                {
                    diagnostics.Add(Diagnostic.Create(Diagnostics.SettingNotKept, at, symbol.Name, memberType.ToDisplayString(), "its type is none settings keep: numbers, true or false, text, vectors, enums, keys a [Keys] list makes, classes of this project's, and lists of those"));
                    continue;
                }

                // What its attributes ask, each refused where it cannot be asked of this member.
                bool required = AttributeOf(symbol, RequiredName) is not null;
                bool unique = AttributeOf(symbol, UniqueName) is not null;
                string? pattern = AttributeOf(symbol, PatternName)?.ConstructorArguments.FirstOrDefault().Value as string;
                (double Minimum, double Maximum)? range = RangeOf(symbol);
                bool number = kind is "SByte" or "Byte" or "Short" or "UShort" or "Int" or "UInt" or "Long" or "ULong" or "Float" or "Double";
                foreach ((string attribute, string why) in Misplaced(kind, isList, root, required, unique, pattern, range is not null, number))
                {
                    diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsAttributeMisplaced, at, attribute, symbol.Name, why));
                }

                // A key's name is text; a list that makes keys is the settings' own, of a class with one.
                bool keyName = AttributeOf(symbol, KeyNameName) is not null;
                if (keyName && (kind != "Text" || isList))
                {
                    diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsKeysMisplaced, at, "KeyName", symbol.Name, "it holds no text"));
                    keyName = false;
                }

                KeyedList? keyed = AttributeOf(symbol, KeysName) is { ConstructorArguments.Length: 2 } keys
                    ? Keyed(keys, symbol.Name, kind, isList, root, element, classes, at, diagnostics)
                    : null;

                members.Add(new MemberModel(
                    new PreferencesGenerator.Member(symbol.Name, shape, Former(symbol)),
                    kind,
                    isList,
                    shape.Nullable || (!isList && shape.Element.Nullable),
                    element.TypeKind == TypeKind.Enum
                        ? element.GetMembers().OfType<IFieldSymbol>().Where(field => field.HasConstantValue).Select(field => field.Name).ToImmutableArray()
                        : ImmutableArray<string>.Empty,
                    kind == "Object" ? element.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : null,
                    AttributeOf(symbol, TooltipName)?.ConstructorArguments.FirstOrDefault().Value as string,
                    range,
                    AttributeOf(symbol, HideName) is not null,
                    required,
                    unique,
                    pattern,
                    keyed,
                    keyName,
                    keyOf)
                {
                    Flags = element.TypeKind == TypeKind.Enum && element.GetAttributes().Any(static attribute => attribute.AttributeClass?.ToDisplayString() == "System.FlagsAttribute"),
                    Renamed = element.TypeKind == TypeKind.Enum ? PreferencesGenerator.RenamesOf(element) : null,
                });
            }
        }

        holding.Remove(full);
        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : null;
        ImmutableArray<TypeNest> nesting = Nesting.Of(type, out _);
        var model = new ClassModel(
            ns,
            nesting,
            full,
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            members.ToImmutableArray(),
            (ns is null ? string.Empty : ns + ".") + string.Join(".", nesting.Select(nest => nest.Name)) + ".settings.g.cs");
        classes.Add(model);
        return model;
    }

    /// <summary>
    /// A list that makes keys, as its <c>[Keys]</c> says: the class of keys, what each is, and the
    /// member of its items that names it; null, said why, where it cannot make them.
    /// </summary>
    private static KeyedList? Keyed(
        AttributeData keys,
        string member,
        string kind,
        bool isList,
        bool root,
        ITypeSymbol element,
        List<ClassModel> classes,
        Location at,
        List<Diagnostic> diagnostics)
    {
        string? why = null;
        string name = keys.ConstructorArguments[0].Value as string ?? string.Empty;
        INamedTypeSymbol? key = keys.ConstructorArguments[1].Value as INamedTypeSymbol;
        ClassModel? items = classes.FirstOrDefault(model => model.FullName == element.ToDisplayString());
        MemberModel[] names = items is null ? [] : [.. items.Members.Where(held => held.KeyName)];
        if (!root)
        {
            why = "keys are made of a settings class's own lists, not of a class it holds";
        }
        else if (!isList || kind != "Object" || items is null)
        {
            why = "it is no list of a class of this project's";
        }
        else if (names.Length != 1)
        {
            why = $"{items.FullName} must have one text member marked [KeyName], which names each key; it has {names.Length.ToString(CultureInfo.InvariantCulture)}";
        }
        else if (!SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
        {
            why = $"{name} is no name a class can have";
        }
        else if (key is null || !key.InstanceConstructors.Any(constructor => constructor.DeclaredAccessibility == Accessibility.Public
            && constructor.Parameters.Length == 1
            && constructor.Parameters[0].Type.SpecialType == SpecialType.System_String))
        {
            why = $"{key?.ToDisplayString() ?? "the key's type"} needs a public constructor that takes the key's name, a string";
        }

        if (why is not null)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsKeysMisplaced, at, "Keys", member, why));
            return null;
        }

        return new KeyedList(name, key!.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), names[0].Kept.Name);
    }

    /// <summary>
    /// The class of keys a <c>[Keys]</c> list makes of <paramref name="key"/> - <c>Rewards</c> for
    /// <c>RewardKey</c> - said of a package's assembly, or on a list of this project's settings; null
    /// for none.
    /// </summary>
    private static string? KeysOf(INamedTypeSymbol key, Compilation compilation)
    {
        foreach (IAssemblySymbol assembly in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            foreach (AttributeData said in assembly.GetAttributes())
            {
                if (said.AttributeClass?.ToDisplayString() == SettingsKeysName
                    && said.ConstructorArguments.Length == 5
                    && SymbolEqualityComparer.Default.Equals(said.ConstructorArguments[4].Value as ITypeSymbol, key))
                {
                    return said.ConstructorArguments[3].Value as string;
                }
            }
        }

        foreach (INamedTypeSymbol type in TypesIn(compilation.Assembly.GlobalNamespace))
        {
            foreach (ISymbol member in type.GetMembers())
            {
                if (AttributeOf(member, KeysName) is { ConstructorArguments.Length: 2 } keys
                    && SymbolEqualityComparer.Default.Equals(keys.ConstructorArguments[1].Value as ITypeSymbol, key))
                {
                    return keys.ConstructorArguments[0].Value as string;
                }
            }
        }

        return null;
    }

    /// <summary>Every type declared in <paramref name="space"/>, those inside others too.</summary>
    private static IEnumerable<INamedTypeSymbol> TypesIn(INamespaceSymbol space)
    {
        foreach (INamespaceOrTypeSymbol member in space.GetMembers())
        {
            IEnumerable<INamedTypeSymbol> found = member switch
            {
                INamespaceSymbol inner => TypesIn(inner),
                INamedTypeSymbol type => new[] { type }.Concat(NestedIn(type)),
                _ => Enumerable.Empty<INamedTypeSymbol>(),
            };
            foreach (INamedTypeSymbol type in found)
            {
                yield return type;
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> NestedIn(INamedTypeSymbol type) =>
        type.GetTypeMembers().SelectMany(nested => new[] { nested }.Concat(NestedIn(nested)));

    /// <summary>
    /// The public string property of a key that holds its name: named as the parameter of its
    /// constructor that takes the name, as a record's is; null where it has none.
    /// </summary>
    private static string? KeyText(INamedTypeSymbol key)
    {
        IMethodSymbol? made = key.InstanceConstructors.FirstOrDefault(constructor => constructor.DeclaredAccessibility == Accessibility.Public
            && constructor.Parameters.Length == 1
            && constructor.Parameters[0].Type.SpecialType == SpecialType.System_String);
        return made is null
            ? null
            : key.GetMembers().OfType<IPropertySymbol>().FirstOrDefault(property => !property.IsStatic
                && property.Type.SpecialType == SpecialType.System_String
                && property.GetMethod is { DeclaredAccessibility: Accessibility.Public }
                && string.Equals(property.Name, made.Parameters[0].Name, System.StringComparison.OrdinalIgnoreCase))?.Name;
    }

    /// <summary>Each attribute a member has that cannot check it, and why: one a kind of value cannot be held to.</summary>
    private static IEnumerable<(string Attribute, string Why)> Misplaced(string kind, bool isList, bool root, bool required, bool unique, string? pattern, bool ranged, bool number)
    {
        if (required && !isList && kind is not ("Text" or "Object"))
        {
            yield return ("Required", "it always holds a value; it is for text, a class held, or a list");
        }

        if (pattern is not null && kind != "Text")
        {
            yield return ("Pattern", "it holds no text");
        }
        else if (pattern is not null && Regexes.Why(pattern) is { } broken)
        {
            yield return ("Pattern", $"{pattern} is no regular expression: {broken}");
        }

        if (ranged && !number)
        {
            yield return ("Range", "it holds no number");
        }

        if (unique && root && !isList)
        {
            yield return ("Unique", "settings are no item of a list; mark a member of a class a list holds, or a list of values");
        }
        else if (unique && isList && kind == "Object")
        {
            yield return ("Unique", "a list of classes is told apart by their members; mark the member no two items may share");
        }
    }

    /// <summary>What a list or an array holds, or the type itself.</summary>
    private static ITypeSymbol ElementOf(ITypeSymbol type, out bool isList)
    {
        isList = true;
        if (type is IArrayTypeSymbol { Rank: 1 } array)
        {
            return array.ElementType;
        }

        if (type is INamedTypeSymbol { IsGenericType: true } generic
            && generic.ConstructedFrom.ToDisplayString() == "System.Collections.Generic.List<T>")
        {
            return generic.TypeArguments[0];
        }

        isList = false;
        return type;
    }

    /// <summary>Why settings cannot hold <paramref name="type"/>, which this generator gives its reading and its description; null where they can.</summary>
    private static string? WhyNotHeld(INamedTypeSymbol type)
    {
        if (!type.Locations.Any(location => location.IsInSource))
        {
            return "it is not this project's, so it cannot be given its reading and its description";
        }

        if (type.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == PreferencesAttributeName)
            || type.AllInterfaces.Any(found => found.ToDisplayString() == DataInterfaceName))
        {
            return "it reads and writes itself, as a player's preferences do, so it has no description for Project Settings";
        }

        return Makeable(type)
            ? null
            : "it must be a partial class, not abstract, static or generic, inside partial types, with a constructor that takes nothing";
    }

    /// <summary>The name <c>SettingsValueKind</c> gives one value of <paramref name="type"/>, or null for none settings keep.</summary>
    private static string? KindOf(ITypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Enum)
        {
            return "Enum";
        }

        if (type is INamedTypeSymbol { TypeKind: TypeKind.Class, SpecialType: not SpecialType.System_String } held)
        {
            return WhyNotHeld(held) is null ? "Object" : null;
        }

        return Kinds.TryGetValue(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(), out string? kind) ? kind : null;
    }

    private static AttributeData? AttributeOf(ISymbol symbol, string name) =>
        symbol.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == name);

    private static (double Minimum, double Maximum)? RangeOf(ISymbol symbol) =>
        AttributeOf(symbol, RangeName) is { ConstructorArguments.Length: 2 } range
        && range.ConstructorArguments[0].Value is double minimum
        && range.ConstructorArguments[1].Value is double maximum
            ? (minimum, maximum)
            : null;

    private static ImmutableArray<string> Former(ISymbol symbol) => symbol.GetAttributes()
        .Where(attribute => attribute.AttributeClass?.ToDisplayString() == FormerlyName
            && attribute.ConstructorArguments.Length == 1
            && attribute.ConstructorArguments[0].Value is string { Length: > 0 } old
            && old != symbol.Name)
        .Select(attribute => (string)attribute.ConstructorArguments[0].Value!)
        .ToImmutableArray();

    // -----------------------------------------------------------------------------------------
    // Emission
    // -----------------------------------------------------------------------------------------

    /// <summary>The settings' registration, and what checks them: what the game's registration calls.</summary>
    private static string EmitRegister(Registration registration, ImmutableArray<string> checks)
    {
        ClassModel model = registration.Settings;
        IndentedWriter writer = Opened(model, string.Empty);
        writer.Line("/// <summary>Registers these settings as the page and the file they are, and what checks them: what the game's registration calls.</summary>");
        writer.Line("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
        writer.Line($"public static {Core}SettingsType Register({Core}World world, string? name = null)");
        writer.Open();
        writer.Line($"{Core}SettingsType type = world.RegisterSettings<{model.Spelled}>(name ?? {Literal(model.FullName)}, {Literal(registration.Title)}, {Literal(registration.File)}, AbyssShape{(registration.Parent is null ? string.Empty : $", parent: {Literal(registration.Parent)}")});");
        foreach (string check in checks)
        {
            writer.Line($"world.RegisterSettingsRules<{model.Spelled}>(new {check}());");
        }

        writer.Line("return type;");
        writer.Close();
        return Closed(model, writer);
    }

    /// <summary>A file of a class's generated part, opened inside its namespace and the types it is in, the class itself declared as <paramref name="faces"/>.</summary>
    private static IndentedWriter Opened(ClassModel model, string faces)
    {
        var writer = new IndentedWriter();
        writer.Line("// <auto-generated/>");
        writer.Line("#nullable enable");
        writer.Blank();
        if (model.Namespace is not null)
        {
            writer.Line($"namespace {model.Namespace};");
            writer.Blank();
        }

        for (int at = 0; at < model.Nesting.Length - 1; at++)
        {
            writer.Line($"partial {model.Nesting[at].Keyword} {model.Nesting[at].Name}");
            writer.Open();
        }

        TypeNest own = model.Nesting[model.Nesting.Length - 1];
        writer.Line($"partial {own.Keyword} {own.Name}{faces}");
        writer.Open();
        return writer;
    }

    private static string Closed(ClassModel model, IndentedWriter writer)
    {
        writer.Close();
        for (int at = 0; at < model.Nesting.Length - 1; at++)
        {
            writer.Close();
        }

        return writer.ToString();
    }

    /// <summary>A class's generated part: its reading, writing, walk and description.</summary>
    private static string Emit(ClassModel model)
    {
        IndentedWriter writer = Opened(model, $" : {Core}ISettingsData");
        writer.Line("/// <summary>Its members, described, and what a new one is: what Project Settings and a pack read it by.</summary>");
        writer.Line("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
        writer.Line($"public static {Core}SettingsShape AbyssShape {{ get; }} = new {Core}SettingsShape(");
        writer.Indent();
        writer.Line($"{Literal(model.FullName)},");
        writer.Line($"new {Core}SettingsMember[]");
        writer.Open();
        foreach (MemberModel member in model.Members)
        {
            writer.Line(MemberLine(member) + ",");
        }

        writer.Outdent();
        writer.Line("})");
        writer.Outdent();
        writer.Open();
        writer.Line($"Start = {Core}PreferencesFields.Written(new {model.Spelled}()),");
        writer.Outdent();
        writer.Line("};");
        writer.Blank();

        writer.Line($"void {Core}IPreferencesData.WritePreferences(global::System.Text.Json.Utf8JsonWriter writer)");
        writer.Open();
        foreach (MemberModel member in model.Members)
        {
            writer.Line($"writer.WritePropertyName({Literal(member.Kept.Name)});");
            PreferencesGenerator.EmitWrite(writer, member.Kept);
        }

        writer.Close();
        writer.Blank();
        writer.Line($"void {Core}IPreferencesData.ReadPreferences(global::System.Text.Json.JsonElement element)");
        writer.Open();
        if (model.Members.Length > 0)
        {
            writer.Line("global::System.Text.Json.JsonElement found;");
        }

        foreach (MemberModel member in model.Members)
        {
            PreferencesGenerator.EmitRead(writer, member.Kept);
        }

        writer.Close();
        writer.Blank();

        // Each class held, with its path, so a problem said of it is shown where it is.
        writer.Line($"void {Core}ISettingsData.VisitSettings(string path, global::System.Action<object, string> visit)");
        writer.Open();
        writer.Line("visit(this, path);");
        foreach (MemberModel member in model.Members.Where(member => member.Kind == "Object"))
        {
            string name = member.Kept.Name;
            string at = $"(path.Length == 0 ? {Literal(name)} : path + {Literal("/" + name)})";
            if (!member.IsList)
            {
                writer.Line($"if (this.{name} is {Core}ISettingsData held{name})");
                writer.Open();
                writer.Line($"held{name}.VisitSettings({at}, visit);");
                writer.Close();
                continue;
            }

            writer.Line($"if (this.{name} is {{ }} items{name})");
            writer.Open();
            writer.Line("int index = 0;");
            writer.Line($"foreach (var item in items{name})");
            writer.Open();
            writer.Line($"if (item is {Core}ISettingsData held)");
            writer.Open();
            writer.Line($"held.VisitSettings({at} + \"/\" + index.ToString(global::System.Globalization.CultureInfo.InvariantCulture), visit);");
            writer.Close();
            writer.Blank();
            writer.Line("index++;");
            writer.Close();
            writer.Close();
        }

        writer.Close();
        return Closed(model, writer);
    }

    /// <summary>A member's description as code: <c>new SettingsMember(...) { ... }</c>.</summary>
    private static string MemberLine(MemberModel member)
    {
        string line = $"new {Core}SettingsMember({Literal(member.Kept.Name)}, {Core}SettingsValueKind.{member.Kind}, {Bool(member.IsList)}, {Bool(member.Nullable)})";
        var init = new List<string>();
        if (member.Choices.Length > 0)
        {
            init.Add($"Choices = new string[] {{ {string.Join(", ", member.Choices.Select(Literal))} }}");
        }

        if (member.Flags)
        {
            init.Add("Flags = true");
        }

        if (member.Renamed is { } renamed)
        {
            IEnumerable<string> pairs = renamed.Split(',').Select(pair => pair.Split(':')).Select(pair => $"[{Literal(pair[0])}] = {Literal(pair[1])}");
            init.Add($"FormerChoices = new global::System.Collections.Generic.Dictionary<string, string> {{ {string.Join(", ", pairs)} }}");
        }

        if (member.Object is not null)
        {
            init.Add($"Object = {member.Object}.AbyssShape");
        }

        if (member.Tooltip is not null)
        {
            init.Add($"Tooltip = {Literal(member.Tooltip)}");
        }

        if (member.Range is { } range)
        {
            init.Add($"Minimum = {Number(range.Minimum)}");
            init.Add($"Maximum = {Number(range.Maximum)}");
        }

        if (member.Hidden)
        {
            init.Add("Hidden = true");
        }

        if (member.Kept.Former.Length > 0)
        {
            init.Add($"FormerNames = new string[] {{ {string.Join(", ", member.Kept.Former.Select(Literal))} }}");
        }

        if (member.Required)
        {
            init.Add("Required = true");
        }

        if (member.Unique)
        {
            init.Add("Unique = true");
        }

        if (member.Pattern is not null)
        {
            init.Add($"Pattern = {Literal(member.Pattern)}");
        }

        if (member.Keyed is { } keyed)
        {
            init.Add($"Keys = {Literal(keyed.Name)}");
        }

        if (member.KeyName)
        {
            init.Add("KeyName = true");
        }

        if (member.KeyOf is not null)
        {
            init.Add($"KeyOf = {Literal(member.KeyOf)}");
        }

        return init.Count == 0 ? line : line + " { " + string.Join(", ", init) + " }";
    }

    private static string Bool(bool value) => value ? "true" : "false";

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture) + "d";

    private static string Literal(string text) => PreferencesGenerator.Literal(text);

    /// <summary>A member: how it is kept, and what its description says.</summary>
    private sealed record MemberModel(
        PreferencesGenerator.Member Kept,
        string Kind,
        bool IsList,
        bool Nullable,
        ImmutableArray<string> Choices,
        string? Object,
        string? Tooltip,
        (double Minimum, double Maximum)? Range,
        bool Hidden,
        bool Required,
        bool Unique,
        string? Pattern,
        KeyedList? Keyed,
        bool KeyName,
        string? KeyOf)
    {
        /// <summary>Whether its enum is <c>[Flags]</c>.</summary>
        public bool Flags { get; init; }

        /// <summary>The names its enum's members had, as <see cref="PreferencesGenerator.RenamesOf"/> writes them; null for none.</summary>
        public string? Renamed { get; init; }
    }

    /// <summary>A list that makes keys: the class of keys, what each is as code spells it, and the member of its items that names it.</summary>
    private sealed record KeyedList(string Name, string Key, string NamedBy);

    /// <summary>The settings themselves: their class, their page's title, their file, and the file of the settings their page is under.</summary>
    private sealed record Registration(ClassModel Settings, string Title, string File, string? Parent);

    /// <summary>A class that checks settings: its name, as written and as code outside spells it, the settings' full name, why it cannot be used, and where it is.</summary>
    private sealed record RulesModel(string Name, string Spelled, string Settings, string? Problem, Location Location);

    /// <summary>Why a pattern is no regular expression, as .NET reads one; null where it is.</summary>
    private static class Regexes
    {
        internal static string? Why(string pattern)
        {
            try
            {
                _ = new System.Text.RegularExpressions.Regex(pattern);
                return null;
            }
            catch (System.ArgumentException refused)
            {
                return refused.Message;
            }
        }
    }

    /// <summary>A class given a generated part: where it is, its names, its members, and its file's name.</summary>
    private sealed record ClassModel(
        string? Namespace,
        ImmutableArray<TypeNest> Nesting,
        string FullName,
        string Spelled,
        ImmutableArray<MemberModel> Members,
        string HintName);

    private sealed record Result(ImmutableArray<(string HintName, string Source)> Sources, ImmutableArray<Diagnostic> Diagnostics)
    {
        /// <summary>The settings to register; null where they cannot be made.</summary>
        public Registration? Registered { get; init; }
    }
}
