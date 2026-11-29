using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Whether two pieces of JSON are the same value, whatever their spacing and however their numbers are written.</summary>
internal sealed class JsonText : IEqualityComparer<string>
{
    /// <summary>The one there is.</summary>
    internal static JsonText Same { get; } = new();

    public bool Equals(string? x, string? y)
    {
        if (string.Equals(x, y, StringComparison.Ordinal))
        {
            return true;
        }

        if (x is null || y is null)
        {
            return false;
        }

        try
        {
            using var left = JsonDocument.Parse(x);
            using var right = JsonDocument.Parse(y);
            return JsonElement.DeepEquals(left.RootElement, right.RootElement);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public int GetHashCode(string obj) => 0;
}
