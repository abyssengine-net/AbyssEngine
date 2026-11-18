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
/// Writes a game's input actions into its code by name: <c>Actions.Player.Jump</c> and
/// <c>Actions.Maps.UI</c>, from its <c>settings/input.json</c>, so an action mistyped is a compile
/// error rather than one thrown as the game plays.
/// </summary>
/// <remarks>
/// <para>
/// Each carries the action's identity as well as its path, so the engine finds it by that first:
/// an action renamed on the Input page as the game plays is still found, until the next build
/// writes its new name. A game with no file has the engine's default actions, and the names of
/// those, which are found by their paths.
/// </para>
/// <para>
/// The file is read by a small reader of its own, since a generator runs where System.Text.Json may
/// not be; it needs the maps' and actions' names and identities and nothing else.
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class ActionsGenerator : IIncrementalGenerator
{
    private const string GameProperty = "build_property.AbyssGame";

    private const string NamespaceProperty = "build_property.RootNamespace";

    /// <summary>What a game with no file has, as <c>InputActions.Default</c> makes them.</summary>
    private static readonly (string Map, string[] Actions)[] Defaults =
    [
        ("Player", ["Move", "Look", "Jump", "Interact"]),
        ("UI", ["Navigate", "Submit", "Cancel", "Point", "Click", "Scroll"]),
    ];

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
            .Where(static file => IsInputFile(file.Path))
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
                spc.AddSource("Actions.g.cs", Emit(ns, [.. Defaults.Select(map => new MapRead(map.Map, 0, [.. map.Actions.Select(action => (action, 0UL))]))]));
                return;
            }

            (string path, string? text) = found[0];
            try
            {
                spc.AddSource("Actions.g.cs", Emit(ns, Read(text ?? throw new FormatException("it could not be read"))));
            }
            catch (FormatException unread)
            {
                spc.ReportDiagnostic(Diagnostic.Create(
                    Diagnostics.InputActionsUnread,
                    Location.Create(path, default(TextSpan), default(LinePositionSpan)),
                    unread.Message));
            }
        });
    }

    /// <summary>Whether <paramref name="path"/> is a game's <c>settings/input.json</c>.</summary>
    private static bool IsInputFile(string path)
    {
        string normal = path.Replace('\\', '/');
        return normal.EndsWith("/settings/input.json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normal, "settings/input.json", StringComparison.OrdinalIgnoreCase);
    }

    // -----------------------------------------------------------------------------------------
    // Reading
    // -----------------------------------------------------------------------------------------

    /// <summary>The maps and actions <paramref name="text"/> has, by name and identity.</summary>
    /// <exception cref="FormatException">It is not input actions, saying why.</exception>
    private static List<MapRead> Read(string text)
    {
        if (MiniJson.Read(text) is not Dictionary<string, object?> root)
        {
            throw new FormatException("it is not an object");
        }

        if (!root.TryGetValue("maps", out object? maps) || maps is not List<object?> list)
        {
            throw new FormatException("it has no maps");
        }

        var read = new List<MapRead>();
        foreach (object? item in list)
        {
            if (item is not Dictionary<string, object?> map || NameOf(map) is not { } mapName)
            {
                throw new FormatException("a map has no name");
            }

            var actions = new List<(string Name, ulong Id)>();
            if (map.TryGetValue("actions", out object? written) && written is List<object?> actionList)
            {
                foreach (object? element in actionList)
                {
                    if (element is not Dictionary<string, object?> action || NameOf(action) is not { } actionName)
                    {
                        throw new FormatException($"an action of {mapName} has no name");
                    }

                    actions.Add((actionName, IdOf(action, $"{mapName}/{actionName}")));
                }
            }

            read.Add(new MapRead(mapName, IdOf(map, mapName), actions));
        }

        return read;
    }

    private static string? NameOf(Dictionary<string, object?> element) =>
        element.TryGetValue("name", out object? name) && name is string text && text.Trim().Length > 0 ? text : null;

    /// <summary>
    /// An element's identity: the one it is written with, zero for one this cannot read, which finds it
    /// by its path; or, where it is written with none, the one the engine works out of where it is,
    /// <c>Abyss.Core.InputActions</c>' 64-bit FNV-1a of <paramref name="place"/>.
    /// </summary>
    private static ulong IdOf(Dictionary<string, object?> element, string place)
    {
        if (!element.TryGetValue("id", out object? id))
        {
            ulong hash = 14695981039346656037;
            foreach (byte octet in Encoding.UTF8.GetBytes(place))
            {
                hash = unchecked((hash ^ octet) * 1099511628211);
            }

            return hash == 0 ? 1 : hash;
        }

        return id is string { Length: 16 } text
            && ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong value)
                ? value
                : 0;
    }

    // -----------------------------------------------------------------------------------------
    // Emission
    // -----------------------------------------------------------------------------------------

    private static string Emit(string? ns, List<MapRead> maps)
    {
        (string Map, string[] Actions)[] names = InputCodeNames.For([.. maps.Select(map => (map.Name, map.Actions.Select(action => action.Name).ToArray()))]);

        var writer = new IndentedWriter();
        writer.Line("// <auto-generated/>");
        writer.Line("#nullable enable");
        writer.Blank();
        if (ns is not null)
        {
            writer.Line($"namespace {ns};");
            writer.Blank();
        }

        writer.Line("/// <summary>The game's input actions by name, as settings/input.json has them: <c>input.Pressed(Actions.Player.Jump)</c>.</summary>");
        writer.Line($"internal static class {InputCodeNames.Root}");
        writer.Open();
        for (int at = 0; at < maps.Count; at++)
        {
            MapRead map = maps[at];
            writer.Line($"/// <summary>The actions of {Escape(map.Name)}.</summary>");
            writer.Line($"internal static class {names[at].Map}");
            writer.Open();
            for (int action = 0; action < map.Actions.Count; action++)
            {
                (string actionName, ulong id) = map.Actions[action];
                string path = map.Name + "/" + actionName;
                writer.Line($"/// <summary>{Escape(path)}.</summary>");
                writer.Line($"internal static readonly global::Abyss.Core.ActionName {names[at].Actions[action]} = new({Literal(path)}, {Hex(id)});");
                if (action < map.Actions.Count - 1)
                {
                    writer.Blank();
                }
            }

            writer.Close();
            writer.Blank();
        }

        writer.Line("/// <summary>The maps, to switch on and off for a player: <c>input.Enable(Actions.Maps.UI)</c>.</summary>");
        writer.Line($"internal static class {InputCodeNames.Maps}");
        writer.Open();
        for (int at = 0; at < maps.Count; at++)
        {
            writer.Line($"/// <summary>{Escape(maps[at].Name)}.</summary>");
            writer.Line($"internal static readonly global::Abyss.Core.MapName {names[at].Map} = new({Literal(maps[at].Name)}, {Hex(maps[at].Id)});");
            if (at < maps.Count - 1)
            {
                writer.Blank();
            }
        }

        writer.Close();
        writer.Close();
        return writer.ToString();
    }

    private static string Hex(ulong id) => "0x" + id.ToString("X16", CultureInfo.InvariantCulture) + "UL";

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);

    /// <summary>Text made safe for a documentation comment.</summary>
    private static string Escape(string text) => text
        .Replace("&", "&amp;")
        .Replace("<", "&lt;")
        .Replace(">", "&gt;")
        .Replace("\r", " ")
        .Replace("\n", " ");

    /// <summary>A map as the file has it: its name and identity, and its actions'.</summary>
    private sealed record MapRead(string Name, ulong Id, List<(string Name, ulong Id)> Actions);
}
