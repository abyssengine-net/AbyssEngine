using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Makes a type marked <c>[AnalyticsEvent]</c>, of the Analytics package, an event a game sends:
/// its name and the code that hands each of its fields to the services, as <c>IAnalyticsEvent</c>
/// asks.
/// </summary>
/// <remarks>
/// <para>
/// The fields are written out as code, not found by reflection, since a built game is compiled ahead
/// of time and trimmed. A field of a type no service can send fails the build, as does a name a
/// service would refuse, so a mistake is found as the game is written and not in a dashboard weeks
/// later.
/// </para>
/// <para>
/// The names are the strictest every service takes: lowercase letters, digits and <c>_</c>, a letter
/// first, at most 40 long (Firebase's, where GameAnalytics takes 64), and at most 25 fields
/// (Firebase's, where GameAnalytics takes 50). An event is named after its type, <c>LevelComplete</c>
/// sent as <c>level_complete</c>, unless the attribute names it, so renaming the type need not split
/// a dashboard; a field after its member.
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class AnalyticsEventGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Abyss.Analytics.AnalyticsEventAttribute";

    private const string Interface = "global::Abyss.Analytics.IAnalyticsEvent";

    /// <summary>The longest name an event or a field may have.</summary>
    internal const int LongestName = 40;

    /// <summary>The most fields an event may have.</summary>
    internal const int MostFields = 25;

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Result> events = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeName,
                predicate: static (node, _) => node is TypeDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx));

        context.RegisterSourceOutput(events, static (spc, result) =>
        {
            foreach (Diagnostic diagnostic in result.Diagnostics)
            {
                spc.ReportDiagnostic(diagnostic);
            }

            if (result.Source is { } source)
            {
                spc.AddSource(result.HintName, source);
            }
        });
    }

    // -----------------------------------------------------------------------------------------
    // Interpretation
    // -----------------------------------------------------------------------------------------

    private static Result Interpret(GeneratorAttributeSyntaxContext context)
    {
        var diagnostics = new List<Diagnostic>();
        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        Location location = context.TargetNode.GetLocation();
        ImmutableArray<TypeNest> nesting = Abyss.SourceGenerators.Nesting.Of(type, out ImmutableArray<INamedTypeSymbol> notPartial);
        if (!notPartial.IsEmpty || type.IsGenericType || type.IsStatic || type.TypeKind is not (TypeKind.Class or TypeKind.Struct))
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.AnalyticsEventNotPartial, location, type.ToDisplayString()));
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        bool named = context.Attributes.Any(attribute => attribute.ConstructorArguments.Length == 1);
        string name = named
            ? context.Attributes.Select(attribute => attribute.ConstructorArguments.FirstOrDefault().Value as string).FirstOrDefault(found => found is not null) ?? string.Empty
            : SnakeCase(type.Name);
        if (Problem(name) is { } problem)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.AnalyticsNameRefused, location, name, type.ToDisplayString(), problem));
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        var fields = new List<Field>();
        var taken = new HashSet<string>();
        bool whole = true;
        foreach (ISymbol symbol in MembersOf(type))
        {
            ITypeSymbol? memberType = symbol switch
            {
                IFieldSymbol field when !field.IsConst => field.Type,
                IPropertySymbol property when !property.IsIndexer && property.GetMethod is { DeclaredAccessibility: Accessibility.Public } => property.Type,
                _ => null,
            };
            if (memberType is null)
            {
                continue;
            }

            Location at = symbol.Locations.FirstOrDefault() ?? location;
            if (KindOf(memberType) is not { } kind)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.AnalyticsFieldNotSent, at, symbol.Name, type.ToDisplayString(), memberType.ToDisplayString()));
                whole = false;
                continue;
            }

            string fieldName = SnakeCase(symbol.Name);
            if (Problem(fieldName) is { } refused)
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.AnalyticsNameRefused, at, fieldName, type.ToDisplayString() + "." + symbol.Name, refused));
                whole = false;
                continue;
            }

            if (!taken.Add(fieldName))
            {
                diagnostics.Add(Diagnostic.Create(Diagnostics.AnalyticsNameRefused, at, fieldName, type.ToDisplayString() + "." + symbol.Name, "another of its members is sent by that name"));
                whole = false;
                continue;
            }

            bool nullable = memberType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };
            fields.Add(new Field(fieldName, symbol.Name, kind, EnumNames(memberType), nullable));
        }

        if (fields.Count > MostFields)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.AnalyticsEventTooManyFields, location, type.ToDisplayString(), fields.Count));
            whole = false;
        }

        if (!whole)
        {
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : null;
        string hint = (ns is null ? string.Empty : ns + ".") + string.Join(".", nesting.Select(nest => nest.Name)) + ".analytics.g.cs";
        return new Result(hint, Emit(ns, nesting, name, fields), diagnostics.ToImmutableArray());
    }

    /// <summary>
    /// The public instance fields and properties a service is sent, its base types' first, each in the
    /// order it is written: a positional record's in its parameters' order, as they come first.
    /// </summary>
    private static IEnumerable<ISymbol> MembersOf(INamedTypeSymbol type)
    {
        var chain = new List<INamedTypeSymbol>();
        for (INamedTypeSymbol? current = type; current is not null && current.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType); current = current.BaseType)
        {
            chain.Insert(0, current);
        }

        var seen = new HashSet<string>();
        foreach (INamedTypeSymbol owner in chain)
        {
            IEnumerable<ISymbol> members = owner.GetMembers()
                .Where(symbol => !symbol.IsStatic && symbol.DeclaredAccessibility == Accessibility.Public && symbol is IFieldSymbol or IPropertySymbol)
                .OrderBy(symbol => symbol.Locations.FirstOrDefault()?.SourceTree?.FilePath ?? string.Empty, System.StringComparer.Ordinal)
                .ThenBy(symbol => symbol.Locations.FirstOrDefault()?.SourceSpan.Start ?? 0);
            foreach (ISymbol symbol in members)
            {
                if (seen.Add(symbol.Name))
                {
                    yield return symbol;
                }
            }
        }
    }

    /// <summary>How a value of <paramref name="type"/> is sent, or null for a type no service takes.</summary>
    private static FieldKind? KindOf(ITypeSymbol type)
    {
        ITypeSymbol value = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;
        if (value.TypeKind == TypeKind.Enum)
        {
            return FieldKind.Enum;
        }

        return value.SpecialType switch
        {
            SpecialType.System_String => FieldKind.Text,
            SpecialType.System_Boolean => FieldKind.Flag,
            SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
                or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 => FieldKind.Integer,
            SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal => FieldKind.Number,
            _ => null,
        };
    }

    /// <summary>An enum's members by the name each value is sent as, the first of those with one value; empty for no enum.</summary>
    private static ImmutableArray<(string Member, string Spelled)> EnumNames(ITypeSymbol type)
    {
        ITypeSymbol value = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;
        if (value is not INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType)
        {
            return ImmutableArray<(string, string)>.Empty;
        }

        string spelled = enumType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var seen = new HashSet<object?>();
        return enumType.GetMembers()
            .OfType<IFieldSymbol>()
            .Where(member => member.HasConstantValue && seen.Add(member.ConstantValue))
            .Select(member => (member.Name, spelled + "." + member.Name))
            .ToImmutableArray();
    }

    /// <summary>
    /// <paramref name="name"/> as a service is sent it: <c>LevelComplete</c> is <c>level_complete</c>,
    /// <c>HTTPError</c> <c>http_error</c>, <c>Level2Boss</c> <c>level2_boss</c>.
    /// </summary>
    internal static string SnakeCase(string name)
    {
        var text = new StringBuilder(name.Length + 8);
        for (int at = 0; at < name.Length; at++)
        {
            char c = name[at];
            if (char.IsUpper(c))
            {
                bool afterLower = at > 0 && (char.IsLower(name[at - 1]) || char.IsDigit(name[at - 1]));
                bool endsCapitals = at > 0 && char.IsUpper(name[at - 1]) && at + 1 < name.Length && char.IsLower(name[at + 1]);
                if ((afterLower || endsCapitals) && text.Length > 0 && text[text.Length - 1] != '_')
                {
                    text.Append('_');
                }

                text.Append(char.ToLowerInvariant(c));
            }
            else
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }

    /// <summary>Why <paramref name="name"/> is no name a service takes; null for none.</summary>
    internal static string? Problem(string name)
    {
        if (name.Length == 0)
        {
            return "it is empty";
        }

        if (name.Length > LongestName)
        {
            return $"it is {name.Length} long, and a service takes at most {LongestName}";
        }

        if (name[0] is < 'a' or > 'z')
        {
            return "it must start with a lowercase letter";
        }

        foreach (char c in name)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
            {
                return $"it has a '{c}', where a service takes only lowercase letters, digits and '_'";
            }
        }

        return null;
    }

    // -----------------------------------------------------------------------------------------
    // Emission
    // -----------------------------------------------------------------------------------------

    private static string Emit(string? ns, ImmutableArray<TypeNest> nesting, string name, List<Field> fields)
    {
        var writer = new IndentedWriter();
        writer.Line("// <auto-generated/>");
        writer.Line("#nullable enable");
        writer.Blank();
        if (ns is not null)
        {
            writer.Line($"namespace {ns};");
            writer.Blank();
        }

        for (int at = 0; at < nesting.Length - 1; at++)
        {
            writer.Line($"partial {nesting[at].Keyword} {nesting[at].Name}");
            writer.Open();
        }

        TypeNest own = nesting[nesting.Length - 1];
        writer.Line($"partial {own.Keyword} {own.Name} : {Interface}");
        writer.Open();
        writer.Line($"string {Interface}.EventName => {Literal(name)};");
        writer.Blank();
        writer.Line($"void {Interface}.WriteFields(global::Abyss.Analytics.AnalyticsFields fields)");
        writer.Open();
        foreach (Field field in fields)
        {
            writer.Line($"fields.Add({Literal(field.Name)}, {ValueOf(field)});");
        }

        writer.Close();
        writer.Close();
        for (int at = 0; at < nesting.Length - 1; at++)
        {
            writer.Close();
        }

        return writer.ToString();
    }

    /// <summary>The expression a field's value is added as: one of the four a service is sent, null for none.</summary>
    private static string ValueOf(Field field)
    {
        string member = "this." + field.Member;
        return field.Kind switch
        {
            FieldKind.Text => $"(string?){member}",
            FieldKind.Flag => $"(bool?){member}",
            FieldKind.Integer => $"(long?){member}",
            FieldKind.Number => $"(double?){member}",

            // By its member's name, written out so a trimmed game needs no reflection; a value no
            // member has, as flags together make, by its number.
            _ => $"{member} switch {{ {string.Concat(field.EnumNames.Select(each => $"{each.Spelled} => (string?){Literal(each.Member)}, "))}{(field.Nullable ? "null => null, " : string.Empty)}{{ }} other => ((long)other).ToString(global::System.Globalization.CultureInfo.InvariantCulture) }}",
        };
    }

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);

    private enum FieldKind
    {
        Text,
        Flag,
        Integer,
        Number,
        Enum,
    }

    private sealed record Field(string Name, string Member, FieldKind Kind, ImmutableArray<(string Member, string Spelled)> EnumNames, bool Nullable);

    private sealed record Result(string HintName, string? Source, ImmutableArray<Diagnostic> Diagnostics);
}
