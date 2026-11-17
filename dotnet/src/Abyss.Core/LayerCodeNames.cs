namespace Abyss.Core;

/// <summary>
/// What the build calls a project's layers in its code — <c>Layers.Player</c> — worked out here
/// once, for the source generator that writes them and for the Layers page that shows them.
/// </summary>
/// <remarks>
/// Each named layer is its name written as one word, each part starting with a capital, as an
/// address's key is (<c>player bullets</c> is <c>PlayerBullets</c>); one a name before it already
/// took has a number after it. Default, layer 0, is <c>Default</c>.
/// </remarks>
internal static class LayerCodeNames
{
    /// <summary>The name in code of each named layer, in the order of their numbers.</summary>
    /// <param name="named">Each named layer's number and name.</param>
    internal static System.Collections.Generic.List<(int Layer, string Code)> Of(System.Collections.Generic.IEnumerable<(int Layer, string Name)> named)
    {
        var sorted = new System.Collections.Generic.List<(int Layer, string Name)>(named);
        sorted.Sort((one, other) => one.Layer.CompareTo(other.Layer));

        var taken = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        var codes = new System.Collections.Generic.List<(int Layer, string Code)>(sorted.Count);
        foreach ((int layer, string name) in sorted)
        {
            codes.Add((layer, AddressCodeNames.Free(AddressCodeNames.Word(name), taken)));
        }

        return codes;
    }
}
