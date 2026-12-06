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

    /// <summary>The most arguments code fills a string in with by name, each a parameter of its method.</summary>
    internal const int MostArguments = 8;

    /// <summary>The argument an entry's plural forms are picked by where it names none.</summary>
    internal const string Count = "count";

    /// <summary>The plural forms a language's text of an entry can have, in the order they are read.</summary>
    internal static readonly string[] Forms = ["zero", "one", "two", "few", "many", "other"];

    /// <summary>The braces an argument's place starts and ends with.</summary>
    private static readonly char[] Braces = ['{', '}'];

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

        return InputCodeNames.Keywords.Contains(key) ? "@" + key : key;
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

    /// <summary>
    /// How code names an entry filled in with <paramref name="arguments"/>: <c>Strings.Hud.Coins(count)</c>,
    /// its method; its key where it has none, or more than code fills in by name.
    /// </summary>
    internal static string Code(string table, string key, System.Collections.Generic.IReadOnlyList<string> arguments) =>
        Typed(arguments.Count) ? Code(table, key) + "(" + string.Join(", ", Parameters(arguments)) + ")" : Code(table, key);

    /// <summary>
    /// Whether code fills an entry of so many arguments in through a method of its own, taking each:
    /// one with none is a key, and so is one with more than <see cref="MostArguments"/>.
    /// </summary>
    internal static bool Typed(int arguments) => arguments > 0 && arguments <= MostArguments;

    /// <summary>
    /// The arguments <paramref name="texts"/> name, each once, in the order they first come: what is in
    /// braces, <c>{count}</c>, up to a style after a colon, <c>{price:0.00}</c>, as the engine fills them
    /// in; braces written twice are a brace. <paramref name="plural"/>, the argument an entry's forms are
    /// picked by, comes first where no text names it.
    /// </summary>
    internal static System.Collections.Generic.List<string> Arguments(System.Collections.Generic.IEnumerable<string> texts, string? plural)
    {
        var named = new System.Collections.Generic.List<string>();
        foreach (string text in texts)
        {
            int at = 0;
            while (at < text.Length)
            {
                char brace = text[at];
                if (brace != '{' && brace != '}')
                {
                    at++;
                    continue;
                }

                if (at + 1 < text.Length && text[at + 1] == brace)
                {
                    at += 2;
                    continue;
                }

                int end = brace == '{' ? text.IndexOfAny(Braces, at + 1) : -1;
                if (end < 0 || text[end] != '}')
                {
                    at++;
                    continue;
                }

                string inside = text.Substring(at + 1, end - at - 1);
                int colon = inside.IndexOf(':');
                string name = colon >= 0 ? inside.Substring(0, colon) : inside;
                if (name.Length > 0 && !named.Contains(name))
                {
                    named.Add(name);
                }

                at = end + 1;
            }
        }

        if (plural is { Length: > 0 } by && !named.Contains(by))
        {
            named.Insert(0, by);
        }

        return named;
    }

    /// <summary>
    /// Each argument's parameter in an entry's method, in their order: its name as a word of code that
    /// starts small - <c>count</c>, <c>Player Name</c> as <c>playerName</c>, <c>HP</c> as <c>hp</c> - one
    /// starting with a digit with an <c>_</c> before it, a reserved word an <c>@</c>, and one taken
    /// already a number after it.
    /// </summary>
    internal static string[] Parameters(System.Collections.Generic.IReadOnlyList<string> arguments)
    {
        var taken = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        string[] parameters = new string[arguments.Count];
        for (int at = 0; at < parameters.Length; at++)
        {
            parameters[at] = AddressCodeNames.Free(Parameter(arguments[at]), taken);
        }

        return parameters;
    }

    /// <summary>An argument's name as a parameter's, before another is given it.</summary>
    private static string Parameter(string argument)
    {
        string word = InputCodeNames.Identifier(argument).TrimStart('@');

        // The capitals it starts with are small, but for the last of several before a small letter,
        // which starts the next word: XMLFile is xmlFile.
        int capitals = 0;
        while (capitals < word.Length && char.IsUpper(word[capitals]))
        {
            capitals++;
        }

        if (capitals > 1 && capitals < word.Length && char.IsLower(word[capitals]))
        {
            capitals--;
        }

        word = word.Substring(0, capitals).ToLowerInvariant() + word.Substring(capitals);
        return InputCodeNames.Keywords.Contains(word) ? "@" + word : word;
    }
}
