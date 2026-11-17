using System.Text;

namespace Abyss.Editor.App;

/// <summary>
/// What the script holding a UI document's half of its class holds when the Inspector makes it: the
/// class, partial, with the handlers the document's elements can call listed in it to implement.
/// </summary>
/// <remarks>
/// The build writes the class's other half from the document; the two meet by the class's name, in
/// the game's namespace, so this one is declared there with no access of its own to disagree with.
/// Each handler is written as a comment: one implemented is one heard, and an empty one heard for
/// nothing.
/// </remarks>
internal static class UiDocumentScript
{
    /// <summary>
    /// A script declaring the half of <paramref name="name"/> the game writes, for the document at
    /// <paramref name="document"/>, its <paramref name="handlers"/> listed.
    /// </summary>
    /// <param name="namespace">The game's namespace; see <see cref="GameBuild.RootNamespace"/>.</param>
    /// <param name="name">The class's name, as the document keeps it.</param>
    /// <param name="document">The document's path under the asset folder.</param>
    /// <param name="handlers">The handlers it can implement, each a <c>partial void</c> as it is declared: <c>OnMusicToggled(bool on)</c>.</param>
    public static string Text(string @namespace, string name, string document, IReadOnlyList<string> handlers)
    {
        ArgumentException.ThrowIfNullOrEmpty(@namespace);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(handlers);

        string nl = Environment.NewLine;
        var text = new StringBuilder()
            .Append("namespace ").Append(@namespace).Append(';').Append(nl)
            .Append(nl)
            .Append("/// <summary>The code of the UI document ").Append(document).Append(".</summary>").Append(nl)
            .Append("/// <remarks>").Append(nl)
            .Append("/// The build writes the other half of this class from the document: each element by its name,").Append(nl)
            .Append("/// and a partial void for each thing it can do, which this half implements where it wants to").Append(nl)
            .Append("/// hear it.").Append(nl)
            .Append("/// </remarks>").Append(nl)
            .Append("partial class ").Append(name).Append(nl)
            .Append('{').Append(nl);

        for (int at = 0; at < handlers.Count; at++)
        {
            if (at > 0)
            {
                text.Append(nl);
            }

            text.Append("    // partial void ").Append(handlers[at]).Append(" { }").Append(nl);
        }

        return text.Append('}').Append(nl).ToString();
    }
}
