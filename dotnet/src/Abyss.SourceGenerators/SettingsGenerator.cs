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

        context.RegisterSourceOutput(settings, static (spc, results) =>
        {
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
            }
        });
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
        string title = (context.Attributes.FirstOrDefault()?.ConstructorArguments.FirstOrDefault().Value as string ?? string.Empty).Trim();
        string file = context.Attributes
            .SelectMany(attribute => attribute.NamedArguments)
            .Where(pair => pair.Key == "File")
            .Select(pair => pair.Value.Value as string)
            .FirstOrDefault() ?? Abyss.Core.ProjectSettingsNames.FileOf(title);
        // Written all the same, the error stopping the build: the game's registration names Register either way.
        if (Abyss.Core.ProjectSettingsNames.WhyNot(title, file) is { } why)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsMisnamed, location, type.Name, why));
        }

        if (!Makeable(type))
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.SettingsClassNotMakeable, location, type.ToDisplayString()));
            return new Result(ImmutableArray<(string, string)>.Empty, diagnostics.ToImmutableArray());
        }

        var classes = new List<ClassModel>();
        var described = new HashSet<string>(System.StringComparer.Ordinal);
        var holding = new HashSet<string>(System.StringComparer.Ordinal);
        ClassModel settings = Describe(type, location, classes, described, holding, diagnostics);
        var sources = new List<(string, string)> { (settings.HintName, Emit(settings, title, file)) };
        sources.AddRange(classes.Where(model => model != settings).Select(model => (model.HintName, Emit(model, null, null))));
        return new Result(sources.ToImmutableArray(), diagnostics.ToImmutableArray());
    }

    /// <summary>
    /// A class's members, described, and each class they hold described before it into
    /// <paramref name="classes"/>; <paramref name="holding"/> the classes being described around it, one
    /// of which it may not hold.
    /// </summary>
    private static ClassModel Describe(
        INamedTypeSymbol type,
        Location location,
        List<ClassModel> classes,
        HashSet<string> described,
        HashSet<string> holding,
        List<Diagnostic> diagnostics)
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

                // A class of this project's is said why it cannot be held; any other is a type settings do not keep.
                ITypeSymbol element = ElementOf(memberType, out bool isList);
                if (element is INamedTypeSymbol { TypeKind: TypeKind.Class, SpecialType: not SpecialType.System_String } held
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
                        Describe(held, at, classes, described, holding, diagnostics);
                    }
                }

                if (PreferencesGenerator.ShapeOf(memberType, static candidate => WhyNotHeld(candidate) is null) is not { } shape
                    || KindOf(element) is not { } kind)
                {
                    diagnostics.Add(Diagnostic.Create(Diagnostics.SettingNotKept, at, symbol.Name, memberType.ToDisplayString(), "its type is none settings keep: numbers, true or false, text, vectors, enums, classes of this project's, and lists of those"));
                    continue;
                }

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
                    RangeOf(symbol),
                    AttributeOf(symbol, HideName) is not null));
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

    /// <summary>A class's generated part: its reading, writing and description, and for the settings themselves (a title given) their registration.</summary>
    private static string Emit(ClassModel model, string? title, string? file)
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
        writer.Line($"partial {own.Keyword} {own.Name} : {Core}IPreferencesData");
        writer.Open();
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
        if (title is not null && file is not null)
        {
            writer.Blank();
            writer.Line("/// <summary>Registers these settings as the page and the file they are: what the game's registration calls.</summary>");
            writer.Line("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            writer.Line($"public static {Core}SettingsType Register({Core}World world, string? name = null) =>");
            writer.Indent();
            writer.Line($"world.RegisterSettings<{model.Spelled}>(name ?? {Literal(model.FullName)}, {Literal(title)}, {Literal(file)}, AbyssShape);");
            writer.Outdent();
        }

        writer.Close();
        for (int at = 0; at < model.Nesting.Length - 1; at++)
        {
            writer.Close();
        }

        return writer.ToString();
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
        bool Hidden);

    /// <summary>A class given a generated part: where it is, its names, its members, and its file's name.</summary>
    private sealed record ClassModel(
        string? Namespace,
        ImmutableArray<TypeNest> Nesting,
        string FullName,
        string Spelled,
        ImmutableArray<MemberModel> Members,
        string HintName);

    private sealed record Result(ImmutableArray<(string HintName, string Source)> Sources, ImmutableArray<Diagnostic> Diagnostics);
}
