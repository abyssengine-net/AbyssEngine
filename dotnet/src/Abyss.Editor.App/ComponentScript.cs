using System.Text;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.Editor.App;

/// <summary>
/// What a script made in the Project panel holds: a component declared like the game's own, named
/// after its file.
/// </summary>
/// <remarks>
/// A component, since what an entity carries is data and behavior is a system a plugin adds; one
/// field is enough for the Inspector to show it and a scene to keep it. It is written like the
/// sample's <c>Wobble</c>, documentation included, since a game that builds with warnings as errors,
/// as the sample does, refuses an undocumented public type.
/// </remarks>
internal static class ComponentScript
{
    /// <summary>A script declaring a component called <paramref name="name"/>, in <paramref name="namespace"/>.</summary>
    /// <param name="namespace">The game's namespace; see <see cref="GameBuild.RootNamespace"/>.</param>
    /// <param name="name">The component's name, which is the file's.</param>
    public static string Text(string @namespace, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(@namespace);
        ArgumentException.ThrowIfNullOrEmpty(name);

        string nl = Environment.NewLine;
        return new StringBuilder()
            .Append("using System.Runtime.InteropServices;").Append(nl)
            .Append("using Abyss.Core;").Append(nl)
            .Append(nl)
            .Append("namespace ").Append(@namespace).Append(';').Append(nl)
            .Append(nl)
            .Append("/// <summary>A component of the game's own, which an entity can carry.</summary>").Append(nl)
            .Append("/// <remarks>").Append(nl)
            .Append("/// Each field is shown in the inspector and kept in a scene, and a system a plugin adds reads").Append(nl)
            .Append("/// and writes it while the game plays.").Append(nl)
            .Append("/// </remarks>").Append(nl)
            .Append("[AbyssComponent]").Append(nl)
            .Append("[StructLayout(LayoutKind.Sequential)]").Append(nl)
            .Append("public partial struct ").Append(name).Append(nl)
            .Append('{').Append(nl)
            .Append("    /// <summary>A number it holds.</summary>").Append(nl)
            .Append("    public float Value;").Append(nl)
            .Append('}').Append(nl)
            .ToString();
    }

    /// <summary>
    /// The namespace a game called <paramref name="project"/> is in when its build has not said:
    /// its name, as the .NET SDK makes it (<c>Microsoft.NET.Sdk.props:42</c> in SDK 10.0.400), with
    /// whatever else a namespace cannot hold made an underscore too.
    /// </summary>
    /// <param name="project">The game's project's name.</param>
    public static string Namespace(string project)
    {
        ArgumentNullException.ThrowIfNull(project);

        IEnumerable<string> parts = project.Split('.').Select(part =>
        {
            var safe = new StringBuilder(part.Length + 1);
            foreach (char c in part)
            {
                safe.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
            }

            string made = safe.ToString();
            return made.Length == 0 || char.IsDigit(made[0]) || SyntaxFacts.GetKeywordKind(made) != SyntaxKind.None
                ? "_" + made
                : made;
        });

        return string.Join('.', parts);
    }
}
