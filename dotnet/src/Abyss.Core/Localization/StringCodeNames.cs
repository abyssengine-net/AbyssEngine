namespace Abyss.Core;

/// <summary>
/// How a game's strings are named in its code, which the build writes and the editor shows alike:
/// <c>Strings.Menu.Play</c>, a class for each string table named for its file, in it a key for each
/// entry by its name.
/// </summary>
/// <remarks>
/// Compiled into the source generator too, so it keeps to what that builds with.
/// </remarks>
internal static class StringCodeNames
{
    /// <summary>The class every table's class is in.</summary>
    internal const string Root = "Strings";

    /// <summary>C#'s reserved words, which a key named as one is written with an <c>@</c> before.</summary>
    private static readonly System.Collections.Generic.HashSet<string> Keywords = new(System.StringComparer.Ordinal)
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
    /// Each table's class, by its path under the assets: its file's name as a word, <c>main menu</c>
    /// as <c>MainMenu</c>; where two tables have one name, the second by path has a number after it.
    /// </summary>
    internal static System.Collections.Generic.Dictionary<string, string> Tables(System.Collections.Generic.IEnumerable<string> paths)
    {
        var named = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);
        var taken = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal) { Root };
        foreach (string path in System.Linq.Enumerable.OrderBy(paths, path => path, System.StringComparer.OrdinalIgnoreCase))
        {
            int slash = path.LastIndexOf('/');
            string file = path.Substring(slash + 1);
            int dot = file.LastIndexOf('.');
            named[path] = AddressCodeNames.Free(AddressCodeNames.Word(dot > 0 ? file.Substring(0, dot) : file), taken);
        }

        return named;
    }

    /// <summary>
    /// An entry's key as code writes it in its table's class: its name, with an <c>@</c> before a
    /// reserved word, and an <c>_</c> after its table's own name, which no member of a class can have.
    /// </summary>
    internal static string Member(string key, string table)
    {
        if (key == table)
        {
            return key + "_";
        }

        return Keywords.Contains(key) ? "@" + key : key;
    }

    /// <summary>
    /// Whether a name is an entry's: a letter or <c>_</c>, then letters, digits and <c>_</c>, so code
    /// can name it as it is.
    /// </summary>
    internal static bool IsKey(string key)
    {
        if (key.Length == 0 || !(char.IsLetter(key[0]) || key[0] == '_'))
        {
            return false;
        }

        foreach (char c in key)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>How code names an entry: <c>Strings.Menu.Play</c>.</summary>
    internal static string Code(string table, string key) => Root + "." + table + "." + Member(key, table);
}
