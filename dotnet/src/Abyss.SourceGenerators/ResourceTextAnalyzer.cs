using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Abyss.SourceGenerators;

/// <summary>
/// Refuses a resource whose struct holds a <c>SharedText</c> (<see cref="Diagnostics.SharedTextNotHeld"/>),
/// at the <c>RegisterResource</c> that registers it.
/// </summary>
/// <remarks>
/// A resource is registered by its size and alignment alone, with no table of its fields, so the
/// engine cannot see a text one holds: it would be let go of at a sweep and read as gone, with
/// nothing to say why. Components and lists' items are described, and hold their texts.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ResourceTextAnalyzer : DiagnosticAnalyzer
{
    private const string WorldName = "Abyss.Core.World";
    private const string SharedTextName = "Abyss.Core.SharedText";

    /// <summary>How deep into a resource's structs a text is looked for.</summary>
    private const int Deepest = 8;

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Diagnostics.SharedTextNotHeld);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(
            static operation =>
            {
                if (operation.Operation is not IInvocationOperation { TargetMethod: { Name: "RegisterResource", TypeArguments.Length: 1 } method }
                    || method.ContainingType?.ToDisplayString() != WorldName
                    || method.TypeArguments[0] is not INamedTypeSymbol resource
                    || TextIn(resource, string.Empty, 0) is not string field)
                {
                    return;
                }

                operation.ReportDiagnostic(Diagnostic.Create(
                    Diagnostics.SharedTextNotHeld,
                    operation.Operation.Syntax.GetLocation(),
                    field,
                    resource.Name));
            },
            OperationKind.Invocation);
    }

    /// <summary>The first field of <paramref name="type"/>, or of a struct inside it, that is a text; null for none.</summary>
    private static string? TextIn(INamedTypeSymbol type, string prefix, int depth)
    {
        if (depth > Deepest)
        {
            return null;
        }

        foreach (IFieldSymbol field in type.GetMembers().OfType<IFieldSymbol>().Where(field => !field.IsStatic && !field.IsConst))
        {
            string name = prefix + (field.AssociatedSymbol?.Name ?? field.Name);
            if (field.Type.ToDisplayString() == SharedTextName)
            {
                return name;
            }

            if (field.Type is INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } inner
                && TextIn(inner, name + ".", depth + 1) is string found)
            {
                return found;
            }
        }

        return null;
    }
}
