using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Makes a struct marked <c>[NetMessage]</c> a message the game sends over the network: its number, the same in
/// every copy of the game, and its channel, as <c>INetMessage</c> asks.
/// </summary>
/// <remarks>
/// A message crosses as its bytes, so it is to hold no reference (refused), and a field holding a number that means
/// something only in this running copy of the game - a type marked <c>[ProcessLocal]</c>, or a field marked so - is
/// warned of, since the other side reads it as something else. A component marked <c>[Replicated]</c> crosses the same
/// way, and is warned of the same, but for an <c>EntityRef</c>, which replication names on the other side as its copy.
/// A struct marked <c>[NetInput]</c>, a player's controls, is made an <c>INetInput</c>, and warned of as a replicated
/// component is.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class NetMessageGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Abyss.Core.NetMessageAttribute";

    private const string ProcessLocalName = "Abyss.Core.ProcessLocalAttribute";

    private const string ReplicatedName = "Abyss.Core.ReplicatedAttribute";

    private const string NetInputName = "Abyss.Core.NetInputAttribute";

    private const string EntityRefName = "Abyss.Core.EntityRef";

    /// <summary>How deep nested structs are looked in for a local number.</summary>
    private const int MaximumDepth = 8;

    /// <summary>The channel a message is sent on unless it says: surely, and in order.</summary>
    private const int ReliableOrdered = 2;

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Result> messages = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax or RecordDeclarationSyntax,
                transform: static (ctx, _) => Interpret(ctx));

        context.RegisterSourceOutput(messages, static (spc, result) => Report(spc, result));

        IncrementalValuesProvider<Result> inputs = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                NetInputName,
                predicate: static (node, _) => node is StructDeclarationSyntax or RecordDeclarationSyntax,
                transform: static (ctx, _) => Input(ctx));

        context.RegisterSourceOutput(inputs, static (spc, result) => Report(spc, result));

        IncrementalValuesProvider<Result> replicated = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ReplicatedName,
                predicate: static (node, _) => node is StructDeclarationSyntax or RecordDeclarationSyntax,
                transform: static (ctx, _) => Replicated(ctx));

        context.RegisterSourceOutput(replicated, static (spc, result) =>
        {
            foreach (Diagnostic diagnostic in result.Diagnostics)
            {
                spc.ReportDiagnostic(diagnostic);
            }
        });
    }

    private static void Report(SourceProductionContext context, Result result)
    {
        foreach (Diagnostic diagnostic in result.Diagnostics)
        {
            context.ReportDiagnostic(diagnostic);
        }

        if (result.Source is { } source)
        {
            context.AddSource(result.HintName, source);
        }
    }

    /// <summary>A player's controls: made an <c>INetInput</c>, and warned of each local number it holds, as a replicated component is.</summary>
    private static Result Input(GeneratorAttributeSyntaxContext context)
    {
        var diagnostics = new List<Diagnostic>();
        if (context.TargetSymbol is not INamedTypeSymbol { TypeKind: TypeKind.Struct } type)
        {
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        Location location = context.TargetNode.GetLocation();
        ImmutableArray<TypeNest> nesting = Nesting.Of(type, out ImmutableArray<INamedTypeSymbol> notPartial);
        if (!notPartial.IsEmpty || type.IsGenericType)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.NetInputNotPartial, location, type.ToDisplayString()));
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        WarnOfLocal(type, prefix: string.Empty, depth: 0, type, location, diagnostics, Diagnostics.NetInputHoldsLocalNumber, entitiesCross: true);

        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : null;
        string hint = (ns is null ? string.Empty : ns + ".") + string.Join(".", nesting.Select(nest => nest.Name)) + ".netinput.g.cs";
        return new Result(hint, Emit(ns, nesting, "global::Abyss.Core.INetInput", []), diagnostics.ToImmutableArray());
    }

    /// <summary>A component a server copies to its players: warned of each local number it holds, as a message is.</summary>
    private static Result Replicated(GeneratorAttributeSyntaxContext context)
    {
        var diagnostics = new List<Diagnostic>();
        if (context.TargetSymbol is INamedTypeSymbol { TypeKind: TypeKind.Struct } type)
        {
            WarnOfLocal(type, prefix: string.Empty, depth: 0, type, context.TargetNode.GetLocation(), diagnostics, Diagnostics.ReplicatedHoldsLocalNumber, entitiesCross: true);
        }

        return new Result(string.Empty, null, diagnostics.ToImmutableArray());
    }

    private static Result Interpret(GeneratorAttributeSyntaxContext context)
    {
        var diagnostics = new List<Diagnostic>();
        if (context.TargetSymbol is not INamedTypeSymbol { TypeKind: TypeKind.Struct } type)
        {
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        Location location = context.TargetNode.GetLocation();
        ImmutableArray<TypeNest> nesting = Nesting.Of(type, out ImmutableArray<INamedTypeSymbol> notPartial);
        if (!notPartial.IsEmpty || type.IsGenericType)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.NetMessageNotPartial, location, type.ToDisplayString()));
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        if (!type.IsUnmanagedType)
        {
            diagnostics.Add(Diagnostic.Create(Diagnostics.NetMessageHoldsReference, location, type.ToDisplayString()));
            return new Result(string.Empty, null, diagnostics.ToImmutableArray());
        }

        int channel = context.Attributes
            .SelectMany(attribute => attribute.NamedArguments)
            .Where(argument => argument.Key == "Channel" && argument.Value.Value is not null)
            .Select(argument => System.Convert.ToInt32(argument.Value.Value, CultureInfo.InvariantCulture))
            .DefaultIfEmpty(ReliableOrdered)
            .First();

        WarnOfLocal(type, prefix: string.Empty, depth: 0, type, location, diagnostics, Diagnostics.NetMessageHoldsLocalNumber, entitiesCross: false);

        string? ns = type.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : null;
        string hint = (ns is null ? string.Empty : ns + ".") + string.Join(".", nesting.Select(nest => nest.Name)) + ".netmessage.g.cs";
        string[] members =
        [
            $"static ulong global::Abyss.Core.INetMessage.NetMessageId => 0x{Fnv1a(type.ToDisplayString()).ToString("X16", CultureInfo.InvariantCulture)}UL;",
            $"static global::Abyss.Core.NetChannel global::Abyss.Core.INetMessage.NetMessageChannel => (global::Abyss.Core.NetChannel){channel.ToString(CultureInfo.InvariantCulture)};",
        ];
        return new Result(hint, Emit(ns, nesting, "global::Abyss.Core.INetMessage", members), diagnostics.ToImmutableArray());
    }

    /// <summary>
    /// Warns of each field that holds a number of this running copy of the game alone, in nested structs too, with
    /// <paramref name="warning"/>; not of an <c>EntityRef</c> where <paramref name="entitiesCross"/>.
    /// </summary>
    private static void WarnOfLocal(INamedTypeSymbol type, string prefix, int depth, INamedTypeSymbol message, Location location, List<Diagnostic> diagnostics, DiagnosticDescriptor warning, bool entitiesCross)
    {
        foreach (IFieldSymbol field in type.GetMembers().OfType<IFieldSymbol>())
        {
            if (field.IsStatic || field.IsConst || (entitiesCross && field.Type.ToDisplayString() == EntityRefName))
            {
                continue;
            }

            string name = field.IsImplicitlyDeclared ? prefix.TrimEnd('.') : prefix + field.Name;
            if (IsLocal(field.Type) || Marked(field))
            {
                diagnostics.Add(Diagnostic.Create(
                    warning,
                    field.Locations.FirstOrDefault() ?? location,
                    name.Length == 0 ? field.Name : name,
                    message.Name,
                    field.Type.ToDisplayString()));
                continue;
            }

            if (depth < MaximumDepth && field.Type is INamedTypeSymbol { TypeKind: TypeKind.Struct } nested && nested.SpecialType == SpecialType.None)
            {
                WarnOfLocal(nested, name + ".", depth + 1, message, location, diagnostics, warning, entitiesCross);
            }
        }
    }

    private static bool IsLocal(ITypeSymbol type) =>
        type.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == ProcessLocalName);

    private static bool Marked(IFieldSymbol field) =>
        field.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == ProcessLocalName);

    /// <summary>The struct, inside its own types, made <paramref name="implemented"/> by <paramref name="members"/>, each a line apart.</summary>
    private static string Emit(string? ns, ImmutableArray<TypeNest> nesting, string implemented, string[] members)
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
        writer.Line($"partial {own.Keyword} {own.Name} : {implemented}");
        writer.Open();
        for (int at = 0; at < members.Length; at++)
        {
            if (at > 0)
            {
                writer.Blank();
            }

            writer.Line(members[at]);
        }

        writer.Close();

        for (int at = 0; at < nesting.Length - 1; at++)
        {
            writer.Close();
        }

        return writer.ToString();
    }

    /// <summary>FNV-1a, 64 bits, of <paramref name="text"/>'s UTF-16, as <c>GameNetwork</c> makes its protocol.</summary>
    private static ulong Fnv1a(string text)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in text)
        {
            hash = (hash ^ (byte)c) * 1099511628211UL;
            hash = (hash ^ (byte)(c >> 8)) * 1099511628211UL;
        }

        return hash;
    }

    private sealed record Result(string HintName, string? Source, ImmutableArray<Diagnostic> Diagnostics);
}
