using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>The types a generated file reopens to put members in one: the type, and every type it is inside.</summary>
internal static class Nesting
{
    /// <summary>
    /// <paramref name="type"/> and the types it is inside, outermost first, each with the keyword and
    /// name a partial declaration of it is written with; <paramref name="notPartial"/> holds those not
    /// declared partial, innermost first, which a generated file cannot reopen.
    /// </summary>
    internal static ImmutableArray<TypeNest> Of(INamedTypeSymbol type, out ImmutableArray<INamedTypeSymbol> notPartial)
    {
        var nesting = new List<TypeNest>();
        ImmutableArray<INamedTypeSymbol>.Builder closed = ImmutableArray.CreateBuilder<INamedTypeSymbol>();
        for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
        {
            bool partial = current.DeclaringSyntaxReferences
                .Select(reference => reference.GetSyntax())
                .OfType<TypeDeclarationSyntax>()
                .Any(declaration => declaration.Modifiers.Any(SyntaxKind.PartialKeyword));
            if (!partial)
            {
                closed.Add(current);
            }

            string keyword = current.TypeKind switch
            {
                TypeKind.Struct => current.IsRecord ? "record struct" : "struct",
                TypeKind.Interface => "interface",
                _ => current.IsRecord ? "record" : "class",
            };
            string name = current.TypeParameters.Length == 0
                ? current.Name
                : $"{current.Name}<{string.Join(", ", current.TypeParameters.Select(parameter => parameter.Name))}>";
            nesting.Insert(0, new TypeNest(keyword, name));
        }

        notPartial = closed.ToImmutable();
        return nesting.ToImmutableArray();
    }
}
