namespace Abyss.Core;

/// <summary>
/// What a game's code calls its input maps and actions: <c>Actions.Player.Jump</c> and
/// <c>Actions.Maps.UI</c>, written by the build from <c>settings/input.json</c>.
/// </summary>
/// <remarks>
/// One file, compiled into the engine and into its source generator alike, so what the editor's
/// Input page says an action is called in code is what the build writes. A name becomes an
/// identifier word by word — <c>New Action 2</c> is <c>NewAction2</c> — one starting with a digit
/// takes an underscore before it, a keyword an <c>@</c>, and one taken already, or its class's own,
/// a number after it.
/// </remarks>
internal static class InputCodeNames
{
    /// <summary>The class the names are in.</summary>
    internal const string Root = "Actions";

    /// <summary>The class inside it the maps are named in.</summary>
    internal const string Maps = "Maps";

    /// <summary>C#'s reserved words, which a name written as one is given an <c>@</c> before, here and for a game's strings.</summary>
    internal static readonly System.Collections.Generic.HashSet<string> Keywords = new(System.StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
        "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
        "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
        "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
    };

    /// <summary>
    /// Each map's class and each of its actions' field, in their order: <paramref name="maps"/>
    /// holds each map's name and its actions' names.
    /// </summary>
    internal static (string Map, string[] Actions)[] For(System.Collections.Generic.IReadOnlyList<(string Map, string[] Actions)> maps)
    {
        var taken = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal) { Root, Maps };
        var named = new (string Map, string[] Actions)[maps.Count];
        for (int at = 0; at < maps.Count; at++)
        {
            string map = AddressCodeNames.Free(Identifier(maps[at].Map), taken);
            var inMap = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal) { map };
            string[] actions = new string[maps[at].Actions.Length];
            for (int action = 0; action < actions.Length; action++)
            {
                actions[action] = AddressCodeNames.Free(Identifier(maps[at].Actions[action]), inMap);
            }

            named[at] = (map, actions);
        }

        return named;
    }

    /// <summary><paramref name="text"/> as an identifier, word by word.</summary>
    internal static string Identifier(string text)
    {
        var built = new System.Text.StringBuilder(text.Length);
        bool next = false;
        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c) || c == '_')
            {
                built.Append(next && built.Length > 0 ? char.ToUpperInvariant(c) : c);
                next = false;
            }
            else
            {
                next = true;
            }
        }

        if (built.Length == 0 || char.IsDigit(built[0]))
        {
            built.Insert(0, '_');
        }

        string name = built.ToString();
        return Keywords.Contains(name) ? "@" + name : name;
    }

    /// <summary>
    /// The identity of an input map, action or binding a file leaves without one, from where it is in the file
    /// (<c>Player/Jump's binding 2</c>): the 64-bit FNV-1a hash of its UTF-8, never 0, the same for the engine and
    /// the build.
    /// </summary>
    internal static ulong IdOfPlace(string place)
    {
        ulong hash = 14695981039346656037;
        foreach (byte octet in System.Text.Encoding.UTF8.GetBytes(place))
        {
            hash = unchecked((hash ^ octet) * 1099511628211);
        }

        return hash == 0 ? 1 : hash;
    }
}
