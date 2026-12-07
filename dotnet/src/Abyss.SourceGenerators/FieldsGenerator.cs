using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes a game's <c>Fields</c>, and a package's: the fields of its components a tween moves, each typed by what it
/// holds - <c>Fields.Wobble.Offset</c>, a <c>Vector3</c> - beside those of the packages it uses,
/// <c>Fields.Rigidbody2D.LinearVelocity</c>, and the engine's, <c>Fields.Transform.Translation</c>, which it passes on
/// from <c>Abyss.Core.Fields</c>. Game code reaches them all through one class, its namespace's, which the compiler
/// finds before the engine's.
/// </summary>
/// <remarks>
/// <para>
/// A component's fields come flattened (<c>Offset.X</c>, <c>Offset.Y</c>, <c>Offset.Z</c>), as its field table has
/// them, and are put back together: a number of its own is a <c>float</c>; X and Y, X to Z, or X to W of 32-bit floats
/// under one name a <c>Vector2</c>, <c>Vector3</c> or <c>Vector4</c>; a turn (a quaternion's) a <c>Quaternion</c>,
/// turned whole. Anything else - a flag, an enum, a 64-bit whole number, an entity, an asset, a text, a list, a struct
/// of other fields - no tween moves.
/// </para>
/// <para>
/// The names are a clip's curves', the component's full name and the field's: <c>Abyss.Orbit.Wobble.Offset.X</c>. A
/// game's component called as one of a package's or the engine's takes its place in <c>Fields</c>, and a package's
/// called as one of the engine's takes the engine's; the engine's is then reached as <c>Abyss.Core.Fields</c>'. Of two
/// packages' components called the same, the one whose package's assembly is first by name is there.
/// </para>
/// <para>
/// A package's own <c>Fields</c> is internal to it, so its build says each field in an assembly attribute,
/// <c>Abyss.Core.PackageFieldAttribute</c>, which the build of a game using it reads. A component the game cannot
/// reach, as one internal to its package, is left out.
/// </para>
/// </remarks>
[Generator]
public sealed class FieldsGenerator : IIncrementalGenerator
{
    private const string EngineFields = "Abyss.Core.Fields";

    private const string FieldType = "global::Abyss.Core.Field";

    private const string PackageFieldName = "Abyss.Core.PackageFieldAttribute";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Tweened> components = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ComponentGenerator.AttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => ComponentGenerator.Interpret(ctx, DescribedKind.Component).Model)
            .Where(static model => model is { Kind: DescribedKind.Component })
            .Select(static (model, _) => Tweened.Of(model!));

        IncrementalValueProvider<(ProjectKind Kind, string? Namespace)> project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            (Projects.KindOf(options.GlobalOptions), Projects.NamespaceOf(options.GlobalOptions)));

        IncrementalValueProvider<Lines> engine = context.CompilationProvider.Select(static (compilation, _) => Engine(compilation));

        IncrementalValueProvider<Lines> packaged = context.CompilationProvider.Select(static (compilation, _) => Packaged(compilation));

        context.RegisterSourceOutput(
            components.Collect().Combine(project).Combine(packaged).Combine(engine),
            static (spc, all) =>
            {
                (((ImmutableArray<Tweened> found, (ProjectKind kind, string? ns)), Lines used), Lines forwarded) = all;
                if (kind is ProjectKind.Game or ProjectKind.Package)
                {
                    spc.AddSource("Fields.g.cs", Emit(ns, kind == ProjectKind.Package, found, used, forwarded));
                }
            });
    }

    /// <summary>The engine's fields: each of <c>Abyss.Core.Fields</c>' classes, and each field in it with its type.</summary>
    private static Lines Engine(Compilation compilation)
    {
        var lines = new List<string>();
        if (compilation.GetTypeByMetadataName(EngineFields) is not { } fields)
        {
            return new Lines(lines);
        }

        foreach (INamedTypeSymbol type in fields.GetTypeMembers().Where(type => type.DeclaredAccessibility == Accessibility.Public).OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            foreach (IPropertySymbol property in type.GetMembers().OfType<IPropertySymbol>().Where(property => property.IsStatic && property.DeclaredAccessibility == Accessibility.Public))
            {
                if (property.Type is INamedTypeSymbol { Name: "Field" } typed && typed.TypeArguments.Length == 1)
                {
                    ITypeSymbol held = typed.TypeArguments[0];
                    lines.Add($"{type.Name}\t{property.Name}\t{held.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}");
                }
            }
        }

        return new Lines(lines);
    }

    /// <summary>
    /// The fields the packages a project uses say of their components, each the class it is in, its name, its type, its
    /// names as a string's text in C#, and its component's full name: the packages by their assemblies' names, each
    /// one's fields in the order it says them.
    /// </summary>
    private static Lines Packaged(Compilation compilation)
    {
        var lines = new List<string>();
        foreach (IAssemblySymbol assembly in compilation.SourceModule.ReferencedAssemblySymbols.OrderBy(assembly => assembly.Name, StringComparer.Ordinal))
        {
            foreach (AttributeData said in assembly.GetAttributes())
            {
                if (said.AttributeClass?.ToDisplayString() != PackageFieldName
                    || said.ConstructorArguments.Length != 4
                    || said.ConstructorArguments[0].Value is not INamedTypeSymbol component
                    || said.ConstructorArguments[1].Value is not string field
                    || said.ConstructorArguments[2].Value is not ITypeSymbol value
                    || said.ConstructorArguments[3].Value is not string names
                    || !SyntaxFacts.IsValidIdentifier(field)
                    || !compilation.IsSymbolAccessibleWithin(component, compilation.Assembly))
                {
                    continue;
                }

                string type = value.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                string full = component.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                lines.Add($"{component.Name}\t{field}\t{type}\t{SymbolDisplay.FormatLiteral(names, quote: true)}\t{full}");
            }
        }

        return new Lines(lines);
    }

    /// <summary>
    /// The <c>Fields</c> class: the project's components' fields, then the packages' of those it has not called as one,
    /// then the engine's; for a package, its own fields said in its assembly's attributes before it.
    /// </summary>
    private static string Emit(string? ns, bool package, ImmutableArray<Tweened> found, Lines packaged, Lines engine)
    {
        var text = new StringBuilder();
        text.AppendLine("// <auto-generated/>");
        text.AppendLine("#nullable enable");
        if (package)
        {
            Said(text, found);
        }

        if (ns is not null)
        {
            text.Append("namespace ").Append(ns).AppendLine(";");
            text.AppendLine();
        }

        text.AppendLine("/// <summary>");
        text.AppendLine("/// The fields a tween moves (<c>World.Tween</c>), each typed by what it holds: the game's own components', the");
        text.AppendLine("/// packages' it uses, and the engine's, as <see cref=\"global::Abyss.Core.Fields\"/> has them.");
        text.AppendLine("/// </summary>");
        text.AppendLine("[global::System.CodeDom.Compiler.GeneratedCode(\"Abyss.SourceGenerators\", \"1.0\")]");
        text.AppendLine("internal static class Fields");
        text.AppendLine("{");

        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (Tweened component in found.OrderBy(component => component.Name, StringComparer.Ordinal))
        {
            if (component.Fields.Items.Count == 0 || !named.Add(component.Name))
            {
                continue;
            }

            text.Append("    /// <summary>The fields of <c>").Append(component.Full).AppendLine("</c> a tween moves.</summary>");
            text.Append("    internal static class ").AppendLine(component.Name);
            text.AppendLine("    {");
            foreach (string line in component.Fields.Items)
            {
                string[] parts = line.Split('\t');
                text.Append("        /// <summary><c>").Append(parts[0]).AppendLine("</c>.</summary>");
                text.Append("        internal static ").Append(FieldType).Append('<').Append(parts[1]).Append("> ").Append(parts[0])
                    .Append(" { get; } = ").Append(FieldType).Append('<').Append(parts[1]).Append(">.Of(\"").Append(parts[2]).AppendLine("\");");
            }

            text.AppendLine("    }");
            text.AppendLine();
        }

        foreach (IGrouping<string, string[]> component in packaged.Items.Select(line => line.Split('\t')).GroupBy(parts => parts[4]))
        {
            string name = component.First()[0];
            if (!named.Add(name))
            {
                continue;
            }

            text.Append("    /// <summary>The fields of <see cref=\"").Append(component.Key).AppendLine("\"/> a tween moves.</summary>");
            text.Append("    internal static class ").AppendLine(name);
            text.AppendLine("    {");
            foreach (string[] parts in component)
            {
                text.Append("        /// <summary><c>").Append(parts[1]).AppendLine("</c>.</summary>");
                text.Append("        internal static ").Append(FieldType).Append('<').Append(parts[2]).Append("> ").Append(parts[1])
                    .Append(" { get; } = ").Append(FieldType).Append('<').Append(parts[2]).Append(">.Of(").Append(parts[3]).AppendLine(");");
            }

            text.AppendLine("    }");
            text.AppendLine();
        }

        foreach (IGrouping<string, string[]> type in engine.Items.Select(line => line.Split('\t')).GroupBy(parts => parts[0]))
        {
            if (named.Contains(type.Key))
            {
                continue;
            }

            text.Append("    /// <summary>The engine's <c>").Append(type.Key).Append("</c>: <see cref=\"global::Abyss.Core.Fields.").Append(type.Key).AppendLine("\"/>.</summary>");
            text.Append("    internal static class ").AppendLine(type.Key);
            text.AppendLine("    {");
            foreach (string[] parts in type)
            {
                text.Append("        /// <inheritdoc cref=\"global::Abyss.Core.Fields.").Append(type.Key).Append('.').Append(parts[1]).AppendLine("\"/>");
                text.Append("        internal static ").Append(FieldType).Append('<').Append(parts[2]).Append("> ").Append(parts[1])
                    .Append(" => global::Abyss.Core.Fields.").Append(type.Key).Append('.').Append(parts[1]).AppendLine(";");
            }

            text.AppendLine("    }");
            text.AppendLine();
        }

        text.AppendLine("}");
        return text.ToString();
    }

    /// <summary>
    /// A package's components' fields, each in an assembly attribute for the build of a game using it to read, as its
    /// own <c>Fields</c> is internal. A component in a generic type, which no <c>typeof</c> names whole, is left out.
    /// </summary>
    private static void Said(StringBuilder text, ImmutableArray<Tweened> found)
    {
        foreach (Tweened component in found.OrderBy(component => component.Type, StringComparer.Ordinal))
        {
            if (component.Type.IndexOf('<') >= 0)
            {
                continue;
            }

            foreach (string line in component.Fields.Items)
            {
                string[] parts = line.Split('\t');
                text.Append("[assembly: global::Abyss.Core.PackageFieldAttribute(typeof(").Append(component.Type).Append("), \"").Append(parts[0])
                    .Append("\", typeof(").Append(parts[1]).Append("), \"").Append(parts[2]).AppendLine("\")]");
            }
        }

        text.AppendLine();
    }

    /// <summary>Lines of text, equal where they hold the same lines: what the generator's steps are told apart by.</summary>
    private sealed class Lines : IEquatable<Lines>
    {
        internal Lines(IReadOnlyList<string> items)
        {
            Items = items;
        }

        internal IReadOnlyList<string> Items { get; }

        public bool Equals(Lines? other) => other is not null && Items.SequenceEqual(other.Items, StringComparer.Ordinal);

        public override bool Equals(object? obj) => Equals(obj as Lines);

        public override int GetHashCode() => Items.Aggregate(17, (hash, item) => (hash * 31) + StringComparer.Ordinal.GetHashCode(item));
    }

    /// <summary>One component's fields a tween moves: each its name, its type and its numbers' names, a tab between.</summary>
    private sealed class Tweened : IEquatable<Tweened>
    {
        // By the field's own type, not its kind: an enum, an entity and a localized string are whole
        // numbers to the engine too. A 64-bit one is left out as well, as a tween's numbers are
        // 32-bit floats, which hold every whole number only up to 2 to the 24th.
        private static readonly string[] Numbers = ["float", "double", "sbyte", "byte", "short", "ushort", "int", "uint"];

        private Tweened(string name, string full, string type, Lines fields)
        {
            Name = name;
            Full = full;
            Type = type;
            Fields = fields;
        }

        /// <summary>Its struct's name: what its class in <c>Fields</c> is called.</summary>
        internal string Name { get; }

        /// <summary>Its full name, which a clip's curves name its fields under.</summary>
        internal string Full { get; }

        /// <summary>Its struct, as C# names it from anywhere: <c>global::Abyss.Orbit.Wobble</c>.</summary>
        internal string Type { get; }

        internal Lines Fields { get; }

        internal static Tweened Of(ComponentModel model)
        {
            string full = model.GameName;
            var turns = new HashSet<string>(model.Hints.Where(hint => hint.Turn).Select(hint => hint.Name), StringComparer.Ordinal);
            var lines = new List<string>();
            foreach (IGrouping<string, DescribedField> field in model.Fields.GroupBy(field => field.Name.Split('.')[0]))
            {
                // A list's items are named by their places, Points[3], which no member is called.
                string name = field.Key;
                if (!SyntaxFacts.IsValidIdentifier(name))
                {
                    continue;
                }

                DescribedField[] parts = [.. field];
                if (parts.Length == 1 && parts[0].Name == name)
                {
                    DescribedField single = parts[0];
                    if (single.Count == 1 && Numbers.Contains(single.TypeName))
                    {
                        lines.Add($"{name}\tfloat\t{full}.{name}");
                    }

                    continue;
                }

                if (turns.Contains(name))
                {
                    lines.Add($"{name}\tglobal::System.Numerics.Quaternion\t{full}.{name}");
                    continue;
                }

                string[] axes = [.. parts.Select(part => part.Name.Substring(name.Length + 1))];
                if (!parts.All(part => part.TypeName == "float" && part.Count == 1))
                {
                    continue;
                }

                string? vector = axes.SequenceEqual(["X", "Y"]) ? "Vector2"
                    : axes.SequenceEqual(["X", "Y", "Z"]) ? "Vector3"
                    : axes.SequenceEqual(["X", "Y", "Z", "W"]) ? "Vector4"
                    : null;
                if (vector is not null)
                {
                    lines.Add($"{name}\tglobal::System.Numerics.{vector}\t{string.Join("\\n", axes.Select(axis => $"{full}.{name}.{axis}"))}");
                }
            }

            string type = "global::" + string.Join(".", new[] { model.ContainingNamespace }.Concat(model.TypeNesting.Select(nest => nest.Name)).Where(part => part is { Length: > 0 }));
            return new Tweened(model.TypeName, full, type, new Lines(lines));
        }

        public bool Equals(Tweened? other) => other is not null && Name == other.Name && Full == other.Full && Type == other.Type && Fields.Equals(other.Fields);

        public override bool Equals(object? obj) => Equals(obj as Tweened);

        public override int GetHashCode() => (Name.GetHashCode() * 31) + Fields.GetHashCode();
    }
}
