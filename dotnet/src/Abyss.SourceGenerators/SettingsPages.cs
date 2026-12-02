using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Abyss.SourceGenerators;

/// <summary>
/// What a <c>[ProjectSettings]</c> struct's or class's page is called, the file it is kept in, and the
/// file of the settings whose page it is under: each found through the attributes of the settings above
/// it, which may be a package's, read from its assembly.
/// </summary>
internal static class SettingsPages
{
    internal const string AttributeName = "Abyss.Core.ProjectSettingsAttribute";

    /// <summary>
    /// The page of <paramref name="type"/>, which <paramref name="attribute"/> marks; why its Parent
    /// cannot be used where it cannot, which leaves it a page of its own.
    /// </summary>
    internal static (string Title, string File, string? Parent, string? Refused) Of(INamedTypeSymbol type, AttributeData? attribute)
    {
        string title = TitleOf(attribute);
        string? said = Named<string>(attribute, "File");
        if (Named<ITypeSymbol>(attribute, "Parent") is not { } parent)
        {
            return (title, said ?? Abyss.Core.ProjectSettingsNames.FileOf(title), null, null);
        }

        var above = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default) { type };
        string? refused = null;
        string? parentFile = FileOf(parent, type, above, ref refused);
        return parentFile is null
            ? (title, said ?? Abyss.Core.ProjectSettingsNames.FileOf(title), null, refused)
            : (title, said ?? parentFile + "-" + Abyss.Core.ProjectSettingsNames.FileOf(title), parentFile, null);
    }

    /// <summary>
    /// The file of <paramref name="settings"/>, the page above <paramref name="below"/>, walked up to the
    /// top so a Parent that is no settings, or pages that lead back to one under them, are refused
    /// anywhere above; null where they are, with why in <paramref name="refused"/>.
    /// </summary>
    private static string? FileOf(ITypeSymbol settings, INamedTypeSymbol below, HashSet<ITypeSymbol> above, ref string? refused)
    {
        AttributeData? attribute = settings.GetAttributes().FirstOrDefault(each => each.AttributeClass?.ToDisplayString() == AttributeName);
        if (attribute is null)
        {
            refused = $"{settings.ToDisplayString()} is no project settings, marked [ProjectSettings]";
            return null;
        }

        if (!above.Add(settings))
        {
            refused = $"the pages above {below.Name} lead back to {settings.Name}";
            return null;
        }

        string? top = null;
        if (Named<ITypeSymbol>(attribute, "Parent") is { } parent)
        {
            top = FileOf(parent, below, above, ref refused);
            if (top is null)
            {
                return null;
            }
        }

        string own = Abyss.Core.ProjectSettingsNames.FileOf(TitleOf(attribute));
        return Named<string>(attribute, "File") ?? (top is null ? own : top + "-" + own);
    }

    private static string TitleOf(AttributeData? attribute) =>
        (attribute?.ConstructorArguments.FirstOrDefault().Value as string ?? string.Empty).Trim();

    private static T? Named<T>(AttributeData? attribute, string name)
        where T : class =>
        attribute?.NamedArguments.Where(pair => pair.Key == name).Select(pair => pair.Value.Value as T).FirstOrDefault();
}
