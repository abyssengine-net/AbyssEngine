using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes a game's layers into its code by name: <c>Layers.Player</c>, each the layer's number, from
/// its <c>settings/layers.json</c>, so a layer renamed or taken away is a compile error rather than a
/// name looked for and not found as the game plays — <c>LayerMask.Of(Layers.Player, Layers.Enemy)</c>.
/// </summary>
/// <remarks>
/// A game with no file has Default alone. Each layer's name in code is
/// <see cref="LayerCodeNames"/>'s, which the Layers page shows too. The file is read by a
/// small reader of its own, as <see cref="ActionsGenerator"/>'s is.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class LayersGenerator : IIncrementalGenerator
{
    private const string GameProperty = "build_property.AbyssGame";

    private const string NamespaceProperty = "build_property.RootNamespace";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<(bool Game, string? Namespace)> project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
        {
            bool game = options.GlobalOptions.TryGetValue(GameProperty, out string? value)
                && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
            options.GlobalOptions.TryGetValue(NamespaceProperty, out string? ns);
            return (game, string.IsNullOrWhiteSpace(ns) ? null : ns!.Trim());
        });

        IncrementalValueProvider<ImmutableArray<(string Path, string? Text)>> files = context.AdditionalTextsProvider
            .Where(static file => IsLayersFile(file.Path))
            .Select(static (file, cancel) => (file.Path, file.GetText(cancel)?.ToString()))
            .Collect();

        context.RegisterSourceOutput(project.Combine(files), static (spc, both) =>
        {
            ((bool game, string? ns), ImmutableArray<(string Path, string? Text)> found) = both;
            if (!game)
            {
                return;
            }

            if (found.IsEmpty)
            {
                spc.AddSource("Layers.g.cs", Emit(ns, [(0, "Default")]));
                return;
            }

            (string path, string? text) = found[0];
            try
            {
                spc.AddSource("Layers.g.cs", Emit(ns, Read(text ?? throw new FormatException("it could not be read"))));
            }
            catch (FormatException unread)
            {
                spc.AddSource("Layers.g.cs", Emit(ns, [(0, "Default")]));
                spc.ReportDiagnostic(Diagnostic.Create(
                    Diagnostics.LayersUnread,
                    Location.Create(path, default(TextSpan), default(LinePositionSpan)),
                    unread.Message));
            }
        });
    }

    /// <summary>Whether <paramref name="path"/> is a game's <c>settings/layers.json</c>.</summary>
    private static bool IsLayersFile(string path)
    {
        string normal = path.Replace('\\', '/');
        return normal.EndsWith("/settings/layers.json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normal, "settings/layers.json", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Each named layer <paramref name="text"/> has, Default first.</summary>
    /// <exception cref="FormatException">It is not layers, saying why.</exception>
    private static List<(int Layer, string Name)> Read(string text)
    {
        if (MiniJson.Read(text) is not Dictionary<string, object?> root || !root.ContainsKey("abyssLayers"))
        {
            throw new FormatException("it does not say which version of layers it is (\"abyssLayers\")");
        }

        var named = new List<(int Layer, string Name)> { (0, "Default") };
        if (root.TryGetValue("layers", out object? layers) && layers is List<object?> list)
        {
            foreach (object? item in list)
            {
                if (item is not Dictionary<string, object?> layer
                    || !layer.TryGetValue("layer", out object? number) || number is not double at
                    || at < 1 || at > 31 || at != Math.Floor(at)
                    || !layer.TryGetValue("name", out object? name) || name is not string { Length: > 0 } called)
                {
                    throw new FormatException("a layer is not a number from 1 to 31 and a name");
                }

                // As the game reads them: a layer named once, and two never called the same.
                string trimmed = called.Trim();
                if (named.Exists(other => other.Layer == (int)at || string.Equals(other.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new FormatException($"layer {(int)at} is named twice, or called what another layer is");
                }

                named.Add(((int)at, trimmed));
            }
        }

        return named;
    }

    /// <summary>The <c>Layers</c> class: a constant for each named layer.</summary>
    private static string Emit(string? ns, List<(int Layer, string Name)> named)
    {
        var text = new StringBuilder();
        text.AppendLine("// <auto-generated/>");
        text.AppendLine("#nullable enable");
        if (ns is not null)
        {
            text.Append("namespace ").Append(ns).AppendLine(";");
            text.AppendLine();
        }

        Dictionary<int, string> names = named.ToDictionary(layer => layer.Layer, layer => layer.Name);
        text.AppendLine("/// <summary>");
        text.AppendLine("/// The game's layers, by the names Project Settings' Layers gives them: each the layer's");
        text.AppendLine("/// number, for <c>World.SetLayer</c> and <c>Abyss.Core.LayerMask.Of</c>.");
        text.AppendLine("/// </summary>");
        text.AppendLine("[global::System.CodeDom.Compiler.GeneratedCode(\"Abyss.SourceGenerators\", \"1.0\")]");
        text.AppendLine("internal static class Layers");
        text.AppendLine("{");
        foreach ((int layer, string code) in LayerCodeNames.Of(named))
        {
            string said = names[layer].Replace("\r", " ").Replace("\n", " ").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
            text.Append("    /// <summary>Layer ").Append(layer.ToString(CultureInfo.InvariantCulture)).Append(", ").Append(said).AppendLine(".</summary>");
            text.Append("    public const int ").Append(code).Append(" = ").Append(layer.ToString(CultureInfo.InvariantCulture)).AppendLine(";");
        }

        text.AppendLine("}");
        return text.ToString();
    }
}
