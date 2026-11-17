using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Gives a class marked <c>[Preferences]</c> how it is written and read as JSON: what
/// <c>world.Preferences.Save</c> and <c>Load</c> call.
/// </summary>
/// <remarks>
/// <para>
/// <b>Written out, not found by reflection</b>, because a built game is compiled ahead of time and
/// trimmed: a serializer that looks for members as it runs finds what the trimmer left, which is not
/// always what the class has. Every member is named here, as code, and the compiler checks it.
/// </para>
/// <para>
/// <b>Reading is forgiving, member by member.</b> A file written before the class changed is the
/// common case — the game was updated, the player's settings were not — so a member the file does
/// not have, or has as something it cannot be, keeps the value the class starts it with, and the
/// rest are read. A member's old names, from <c>[FormerlySerializedAs]</c>, are looked for after
/// its own.
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class PreferencesGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Abyss.Core.PreferencesAttribute";

    private const string FormerlyAttributeName = "Abyss.Core.FormerlySerializedAsAttribute";

    private const string DataInterfaceName = "Abyss.Core.IPreferencesData";

    private const string Fields = "global::Abyss.Core.PreferencesFields";

    /// <summary>The engine's own file of players' bindings, which no class of a game's may take.</summary>
    private const string ReservedName = "input-bindings";

    /// <summary>The engine's own file of the language each player chose, which no class of a game's may take.</summary>
    private const string LanguageName = "language";

    /// <summary>What every member's value is written and read as, by its type's full name.</summary>
    private static readonly HashSet<string> Simple =
    [
        "bool", "sbyte", "byte", "short", "ushort", "int", "uint", "long", "ulong", "float", "double", "string",
        "System.Numerics.Vector2", "System.Numerics.Vector3", "System.Numerics.Vector4", "System.Numerics.Quaternion",
    ];

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Result> preferences = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeName,
                predicate: static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx));

        context.RegisterSourceOutput(preferences, static (spc, result) =>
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
        string? name = context.Attributes
            .Where(attribute => attribute.ConstructorArguments.Length == 1)
            .Select(attribute => attribute.ConstructorArguments[0].Value as string)
            .FirstOrDefault();
        bool named = context.Attributes.Any(attribute => attribute.ConstructorArguments.Length == 1);

        bool makeable = type.TypeKind == TypeKind.Class
            && !type.IsAbstract
            && !type.IsStatic
            && !type.IsGenericType
            && type.InstanceConstructors.Any(constructor => constructor.Parameters.Length == 0
                && constructor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal);
        ImmutableArray<TypeNest> nesting = makeable ? Nesting(type) : default;
        if (nesting.IsDefault)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.PreferencesMustBeMakeable, location, type.ToDisplayString()));
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        if (named && Problem(name) is { } problem)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.PreferencesNameRefused, location, name ?? "null", problem));
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        var members = new List<Member>();
        var seen = new HashSet<string>();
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
                    diagnostics.Add(Diagnostic.Create(Diagnostics.PreferenceNotKept, at, symbol.Name, memberType.ToDisplayString(), "it cannot be set again as the file is read"));
                    continue;
                }

                if (ShapeOf(memberType) is not { } shape)
                {
                    diagnostics.Add(Diagnostic.Create(Diagnostics.PreferenceNotKept, at, symbol.Name, memberType.ToDisplayString(), "its type is none a player's preferences keep"));
                    continue;
                }

                ImmutableArray<string> former = symbol.GetAttributes()
                    .Where(attribute => attribute.AttributeClass?.ToDisplayString() == FormerlyAttributeName
                        && attribute.ConstructorArguments.Length == 1
                        && attribute.ConstructorArguments[0].Value is string { Length: > 0 } old
                        && old != symbol.Name)
                    .Select(attribute => (string)attribute.ConstructorArguments[0].Value!)
                    .ToImmutableArray();
                members.Add(new Member(symbol.Name, shape, former));
            }
        }

        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : null;
        string hint = (ns is null ? string.Empty : ns + ".") + string.Join(".", nesting.Select(nest => nest.Name)) + ".preferences.g.cs";
        return new Result(hint, Emit(ns, nesting, name, members), diagnostics.ToImmutableArray());
    }

    /// <summary>The type and those it is inside, outermost first; default where one is not partial.</summary>
    private static ImmutableArray<TypeNest> Nesting(INamedTypeSymbol type)
    {
        var nesting = new List<TypeNest>();
        for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
        {
            bool partial = current.DeclaringSyntaxReferences
                .Select(reference => reference.GetSyntax())
                .OfType<TypeDeclarationSyntax>()
                .Any(declaration => declaration.Modifiers.Any(SyntaxKind.PartialKeyword));
            if (!partial)
            {
                return default;
            }

            string keyword = current.TypeKind switch
            {
                TypeKind.Struct => current.IsRecord ? "record struct" : "struct",
                TypeKind.Interface => "interface",
                _ => current.IsRecord ? "record" : "class",
            };
            nesting.Insert(0, new TypeNest(keyword, current.Name));
        }

        return nesting.ToImmutableArray();
    }

    /// <summary>
    /// Why <paramref name="name"/> is no file of a player's: what the engine refuses of a name, and
    /// the name the engine keeps its own file under; null for nothing.
    /// </summary>
    internal static string? Problem(string? name)
    {
        if (name is null || name.Length == 0)
        {
            return "it is empty";
        }

        if (string.Equals(name, ReservedName, System.StringComparison.OrdinalIgnoreCase))
        {
            return "the engine keeps the players' bindings under it";
        }

        if (string.Equals(name, LanguageName, System.StringComparison.OrdinalIgnoreCase))
        {
            return "the engine keeps the language each player chose under it";
        }

        foreach (char c in name)
        {
            if (char.IsControl(c) || "\\:*?\"<>|".IndexOf(c) >= 0)
            {
                return $"it has a '{c}', which a file's name cannot";
            }
        }

        foreach (string part in name.Split('/'))
        {
            if (part.Length == 0)
            {
                return "it has an empty part between its slashes";
            }

            if (part is "." or "..")
            {
                return "it has a part that is '.' or '..'";
            }

            if (part.EndsWith(".", System.StringComparison.Ordinal) || part.EndsWith(" ", System.StringComparison.Ordinal))
            {
                return "it has a part ending in a dot or a space";
            }
        }

        return null;
    }

    /// <summary>How a member of <paramref name="type"/> is written and read, or null for a type no player's preferences keep.</summary>
    private static Shape? ShapeOf(ITypeSymbol type)
    {
        if (type is IArrayTypeSymbol { Rank: 1 } array)
        {
            return ValueOf(array.ElementType) is { } element ? new Shape(Collection.Array, element, Nullable(type)) : null;
        }

        if (type is INamedTypeSymbol { IsGenericType: true } generic
            && generic.ConstructedFrom.ToDisplayString() == "System.Collections.Generic.List<T>")
        {
            return ValueOf(generic.TypeArguments[0]) is { } element ? new Shape(Collection.List, element, Nullable(type)) : null;
        }

        return ValueOf(type) is { } value ? new Shape(Collection.None, value, Nullable(type)) : null;
    }

    /// <summary>One value's kind and type, or null for none a player's preferences keep.</summary>
    private static Value? ValueOf(ITypeSymbol type)
    {
        string full = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString();
        string spelled = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        if (Simple.Contains(full))
        {
            return new Value(full == "string" ? ValueKind.Text : ValueKind.Simple, spelled, Nullable(type));
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            return new Value(ValueKind.Enum, spelled, false);
        }

        bool nested = type is INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false } named
            && (named.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == AttributeName)
                || named.AllInterfaces.Any(found => found.ToDisplayString() == DataInterfaceName));
        return nested ? new Value(ValueKind.Nested, spelled, Nullable(type)) : null;
    }

    private static bool Nullable(ITypeSymbol type) => type.IsReferenceType && type.NullableAnnotation == NullableAnnotation.Annotated;

    // -----------------------------------------------------------------------------------------
    // Emission
    // -----------------------------------------------------------------------------------------

    private static string Emit(string? ns, ImmutableArray<TypeNest> nesting, string? name, List<Member> members)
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
        string face = name is null ? "global::Abyss.Core.IPreferencesData" : "global::Abyss.Core.IPreferences";
        writer.Line($"partial {own.Keyword} {own.Name} : {face}");
        writer.Open();
        if (name is not null)
        {
            writer.Line($"static string global::Abyss.Core.IPreferences.PreferencesName => {Literal(name)};");
            writer.Blank();
        }

        writer.Line("void global::Abyss.Core.IPreferencesData.WritePreferences(global::System.Text.Json.Utf8JsonWriter writer)");
        writer.Open();
        foreach (Member member in members)
        {
            writer.Line($"writer.WritePropertyName({Literal(member.Name)});");
            EmitWrite(writer, member);
        }

        writer.Close();
        writer.Blank();
        writer.Line("void global::Abyss.Core.IPreferencesData.ReadPreferences(global::System.Text.Json.JsonElement element)");
        writer.Open();
        if (members.Count > 0)
        {
            writer.Line("global::System.Text.Json.JsonElement found;");
        }

        foreach (Member member in members)
        {
            EmitRead(writer, member);
        }

        writer.Close();
        writer.Close();
        for (int at = 0; at < nesting.Length - 1; at++)
        {
            writer.Close();
        }

        return writer.ToString();
    }

    private static void EmitWrite(IndentedWriter writer, Member member)
    {
        string target = "this." + member.Name;
        if (member.Shape.Collection == Collection.None)
        {
            writer.Line(WriteCall(member.Shape.Element, target));
            return;
        }

        writer.Line($"if ({target} is null)");
        writer.Open();
        writer.Line("writer.WriteNullValue();");
        writer.Close();
        writer.Line("else");
        writer.Open();
        writer.Line("writer.WriteStartArray();");
        writer.Line($"foreach (var item in {target})");
        writer.Open();
        writer.Line(WriteCall(member.Shape.Element, "item"));
        writer.Close();
        writer.Blank();
        writer.Line("writer.WriteEndArray();");
        writer.Close();
    }

    private static string WriteCall(Value value, string expression) => value.Kind switch
    {
        ValueKind.Enum => $"{Fields}.WriteEnum<{value.Type}>(writer, {expression});",
        ValueKind.Nested => $"{Fields}.WriteNested(writer, {expression});",
        _ => $"{Fields}.WriteValue(writer, {expression});",
    };

    private static void EmitRead(IndentedWriter writer, Member member)
    {
        var find = new StringBuilder($"{Fields}.Find(element, {Literal(member.Name)}, out found");
        foreach (string old in member.Former)
        {
            find.Append(", ").Append(Literal(old));
        }

        find.Append(')');
        string target = "this." + member.Name;
        string read = "read" + member.Name;
        Shape shape = member.Shape;
        if (shape.Collection == Collection.None)
        {
            (string condition, string value) = ReadCall(shape.Element, "found", read, target);
            writer.Line($"if ({find} && {condition})");
            writer.Open();
            writer.Line($"{target} = {value};");
            writer.Close();
            writer.Blank();
            return;
        }

        writer.Line($"if ({find})");
        writer.Open();
        writer.Line("if (found.ValueKind == global::System.Text.Json.JsonValueKind.Array)");
        writer.Open();
        writer.Line($"var {read} = new global::System.Collections.Generic.List<{shape.Element.Type}{(shape.Element.Nullable ? "?" : string.Empty)}>();");
        writer.Line("bool whole = true;");
        writer.Line("foreach (var item in found.EnumerateArray())");
        writer.Open();
        (string itemCondition, string itemValue) = ReadCall(shape.Element, "item", "value", null);
        writer.Line($"if (!({itemCondition}))");
        writer.Open();
        writer.Line("whole = false;");
        writer.Line("break;");
        writer.Close();
        writer.Blank();
        writer.Line($"{read}.Add({itemValue});");
        writer.Close();
        writer.Blank();
        writer.Line("if (whole)");
        writer.Open();
        writer.Line($"{target} = {(shape.Collection == Collection.Array ? read + ".ToArray()" : read)};");
        writer.Close();
        writer.Close();
        if (shape.Nullable)
        {
            writer.Line("else if (found.ValueKind == global::System.Text.Json.JsonValueKind.Null)");
            writer.Open();
            writer.Line($"{target} = null;");
            writer.Close();
        }

        writer.Close();
        writer.Blank();
    }

    /// <summary>
    /// What reads <paramref name="source"/> into a new local <paramref name="into"/>, true where it
    /// did, and the local that holds what was read: a null refused, by a pattern that gives the
    /// value as one that is none, where what it goes into cannot hold one. A class kept inside
    /// another's is read into the one <paramref name="current"/> holds, where there is one.
    /// </summary>
    private static (string Condition, string Value) ReadCall(Value value, string source, string into, string? current)
    {
        string call = value.Kind switch
        {
            ValueKind.Enum => $"{Fields}.TryReadEnum<{value.Type}>({source}, out {value.Type} {into})",
            ValueKind.Nested => $"{Fields}.TryReadNested<{value.Type}>({source}, {current ?? "null"}, out {value.Type}? {into})",
            ValueKind.Text => $"{Fields}.TryRead({source}, out string? {into})",
            _ => $"{Fields}.TryRead({source}, out {value.Type} {into})",
        };
        bool canBeNull = value.Kind is ValueKind.Nested or ValueKind.Text;
        return canBeNull && !value.Nullable ? ($"{call} && {into} is {{ }} {into}Kept", into + "Kept") : (call, into);
    }

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);

    private enum ValueKind
    {
        Simple,
        Text,
        Enum,
        Nested,
    }

    private enum Collection
    {
        None,
        Array,
        List,
    }

    /// <summary>One value's kind, its type as code spells it, and whether it may be null.</summary>
    private sealed record Value(ValueKind Kind, string Type, bool Nullable);

    /// <summary>A member's value, or its array or list of them, and whether it may be null.</summary>
    private sealed record Shape(Collection Collection, Value Element, bool Nullable);

    private sealed record Member(string Name, Shape Shape, ImmutableArray<string> Former);

    private sealed record Result(string HintName, string? Source, ImmutableArray<Diagnostic> Diagnostics);
}
