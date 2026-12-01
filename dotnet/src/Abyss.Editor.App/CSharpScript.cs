using System.Text;
using Abyss.Editor.ViewModels;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.Editor.App;

/// <summary>
/// What a script made in the Project panel holds, as <see cref="EditorPreferences.NewScripts"/> says,
/// named after its file: a component with a system and a plugin, a component alone, or an empty class.
/// </summary>
/// <remarks>
/// <para>
/// A component alone does nothing at Play, which leaves somebody new to the engine asking what to do
/// next; so by default the script also holds a system that moves what carries the component and says
/// where it is, and the plugin that adds the system. Its other types are named after the component -
/// <see cref="SystemOf"/>, <see cref="UpdateOf"/>, <see cref="PluginOf"/> - which is how renaming the
/// file finds them (<see cref="ComponentRenames.Plan"/>).
/// </para>
/// <para>
/// Each is written like the sample's <c>Wobble</c>, documentation included, since a game that builds
/// with warnings as errors, as the sample does, refuses an undocumented public type.
/// </para>
/// </remarks>
internal static class CSharpScript
{
    /// <summary>A script of <paramref name="kind"/> named <paramref name="name"/>, in <paramref name="namespace"/>.</summary>
    /// <param name="namespace">The game's namespace; see <see cref="GameBuild.RootNamespace"/>.</param>
    /// <param name="name">The file's name, which its component or class is called.</param>
    /// <param name="kind">What it holds.</param>
    public static string Text(string @namespace, string name, NewScriptKind kind)
    {
        ArgumentException.ThrowIfNullOrEmpty(@namespace);
        ArgumentException.ThrowIfNullOrEmpty(name);

        string text = kind switch
        {
            NewScriptKind.Component => $$"""
                using System.Runtime.InteropServices;
                using Abyss.Core;

                namespace {{@namespace}};

                /// <summary>A component of the game's own, which an entity can carry.</summary>
                /// <remarks>
                /// Each field is shown in the inspector and kept in a scene, and a system a plugin adds reads
                /// and writes it while the game plays.
                /// </remarks>
                [AbyssComponent]
                [StructLayout(LayoutKind.Sequential)]
                public partial struct {{name}}
                {
                    /// <summary>A number it holds.</summary>
                    public float Value;
                }

                """,
            NewScriptKind.EmptyClass => $$"""
                using Abyss.Core;

                namespace {{@namespace}};

                /// <summary>A class of the game's own.</summary>
                public class {{name}}
                {
                }

                """,
            _ => $$"""
                using System.Runtime.CompilerServices;
                using System.Runtime.InteropServices;
                using Abyss.Core;

                [assembly: AbyssPlugin<{{@namespace}}.{{PluginOf(name)}}>]

                namespace {{@namespace}};

                /// <summary>A component of the game's own: add it to an entity in the Inspector.</summary>
                [AbyssComponent]
                [StructLayout(LayoutKind.Sequential)]
                public partial struct {{name}}
                {
                    /// <summary>How fast it moves up, in units a second.</summary>
                    public float Speed = 1f;
                }

                /// <summary>What <see cref="{{name}}"/> does: runs every frame for each entity that carries one.</summary>
                public static partial class {{SystemOf(name)}}
                {
                    /// <summary>Moves the entity up, and says where it is.</summary>
                    [AbyssSystem]
                    [MethodImpl(MethodImplOptions.AggressiveInlining)]
                    private static void {{UpdateOf(name)}}(ref Transform transform, in {{name}} {{ParameterOf(name)}}, in SystemContext context)
                    {
                        transform.TranslationY += {{ParameterOf(name)}}.Speed * context.DeltaTime;
                        Log.Info($"Y = {transform.TranslationY}");
                    }
                }

                /// <summary>Adds <see cref="{{SystemOf(name)}}"/> to the game each time it starts playing.</summary>
                public sealed class {{PluginOf(name)}} : IPlugin
                {
                    /// <inheritdoc/>
                    public void Build(Schedule schedule)
                    {
                        World world = schedule.World;
                        {{SystemOf(name)}}.{{AddOf(name)}}(schedule, world.Transform(), world.Component<{{name}}>());
                    }
                }

                """,
        };

        return text.ReplaceLineEndings(Environment.NewLine);
    }

    /// <summary>The class holding the system of the component <paramref name="name"/>: <c>MoverSystem</c>.</summary>
    public static string SystemOf(string name) => name + "System";

    /// <summary>The system's method of the component <paramref name="name"/>: <c>UpdateMover</c>.</summary>
    public static string UpdateOf(string name) => "Update" + name;

    /// <summary>What the engine's source generator writes to add the system <see cref="UpdateOf"/> names: <c>AddUpdateMover</c>.</summary>
    public static string AddOf(string name) => "Add" + UpdateOf(name);

    /// <summary>The plugin adding the system of the component <paramref name="name"/>: <c>MoverPlugin</c>.</summary>
    public static string PluginOf(string name) => name + "Plugin";

    /// <summary>
    /// What the system calls the component <paramref name="name"/> it is given: the name with its first
    /// letter small, <c>mover</c>; or <c>component</c> where that is a keyword or no name at all.
    /// </summary>
    public static string ParameterOf(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        string small = char.ToLowerInvariant(name[0]) + name[1..];
        return SyntaxFacts.IsValidIdentifier(small) && SyntaxFacts.GetKeywordKind(small) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(small) == SyntaxKind.None
            ? small
            : "component";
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
