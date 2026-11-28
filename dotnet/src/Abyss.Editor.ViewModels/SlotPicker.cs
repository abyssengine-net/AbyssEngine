namespace Abyss.Editor.ViewModels;

/// <summary>
/// One choice of a slot's list: its key, what it is called, the folder it is in, the group it is
/// listed under, and for a nested list its parent and how deep it is.
/// </summary>
/// <param name="Key">What the slot is given when it is picked.</param>
/// <param name="Name">What its row calls it: a file's name without its extension, a model's part's own name, a bone's own name.</param>
/// <param name="Folder">Where it is, dimmed after its name: a file's folder, a model's part's model, a bone's parents; empty for none.</param>
/// <param name="Group">The heading it is listed under, or null.</param>
/// <param name="Parent">The key of the choice it is under in a nested list, or null for one at the top.</param>
/// <param name="Depth">How many choices it is under in a nested list.</param>
public sealed record SlotChoice(string Key, string Name, string Folder, string? Group, string? Parent, int Depth);

/// <summary>What a row of a slot's list is.</summary>
public enum SlotRowKind
{
    /// <summary>The choice of nothing - None, or what the slot calls holding nothing - always first.</summary>
    Empty,

    /// <summary>A group's heading, which cannot be picked.</summary>
    Heading,

    /// <summary>One of the choices.</summary>
    Choice,
}

/// <summary>One row of a slot's list as it is drawn.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Choice">The choice, for <see cref="SlotRowKind.Choice"/>.</param>
/// <param name="Heading">The heading, for <see cref="SlotRowKind.Heading"/>.</param>
/// <param name="Branch">Whether a nested list's choice has choices under it.</param>
/// <param name="Open">Whether those are shown.</param>
/// <param name="Level">How far in a nested list's row is set: how many rows above it in the tree it is under.</param>
public readonly record struct SlotRow(SlotRowKind Kind, SlotChoice? Choice, string? Heading, bool Branch, bool Open, int Level = 0)
{
    /// <summary>What picking it gives the slot: its key, empty for <see cref="SlotRowKind.Empty"/>, null for a heading.</summary>
    public string? Key => Kind switch
    {
        SlotRowKind.Empty => string.Empty,
        SlotRowKind.Choice => Choice!.Key,
        _ => null,
    };
}

/// <summary>
/// The list a slot's pick button opens, as it stands while it is open: a search that narrows it, the
/// row the keyboard is on, and for a nested list - a skeleton's bones - which branches are open.
/// </summary>
/// <remarks>
/// <para>
/// <b>Names.</b> A row names a choice by its own name and dims where it is beside it: a file by its
/// name without its extension, in its folder; a model's part - a key with a <c>#</c> - by the part's
/// name, in its model; a nested key by its last segment, under the segments before it. A name the
/// slot gives a choice is used as it is, but for a model's part only what follows its last
/// <see cref="PartMark"/>, the model being said by the folder.
/// </para>
/// <para>
/// <b>Search.</b> Every word typed must be in a choice's name or its folder - or its heading, where
/// <see cref="SearchesGroups"/> says so - in any case, as the Project panel's search reads words. A
/// search shows the choices it keeps flat, nested or not; the empty choice stays first whatever is
/// typed.
/// </para>
/// <para>
/// <b>A nested list</b> shows its choices as a tree, each under its parent - a key whose segments
/// but its last are another choice's key - in the order they were given among their siblings. It
/// opens with its two top levels open and every choice above the one the slot holds.
/// </para>
/// </remarks>
public sealed class SlotPicker
{
    /// <summary>What a slot's own name for a model's part puts between the model and the part: <c>fox › Walk</c>.</summary>
    public const string PartMark = " › ";

    private readonly string? _empty;
    private readonly string? _held;
    private readonly HashSet<string> _open = new(StringComparer.Ordinal);
    private readonly List<SlotRow> _rows = [];
    private List<string> _given = [];
    private List<SlotChoice> _choices = [];
    private Dictionary<string, List<SlotChoice>> _children = new(StringComparer.Ordinal);
    private string _search = string.Empty;
    private string[] _words = [];
    private bool _stale = true;
    private bool _opened;

    /// <summary>A list for a slot holding <paramref name="held"/>, nested or not.</summary>
    /// <param name="nested">Whether its keys are paths of segments joined by <c>/</c> to be shown as a tree.</param>
    /// <param name="empty">What it calls holding nothing, or null where the slot cannot be emptied.</param>
    /// <param name="held">The key the slot holds, marked and shown as it opens; null for none.</param>
    public SlotPicker(bool nested, string? empty, string? held)
    {
        Nested = nested;
        _empty = empty;
        _held = held;
    }

    /// <summary>Whether its keys are shown as a tree.</summary>
    public bool Nested { get; }

    /// <summary>The key the slot holds, as it was given; null for none.</summary>
    public string? Held => _held;

    /// <summary>What it calls holding nothing, or null where the slot cannot be emptied.</summary>
    public string? EmptyName => _empty;

    /// <summary>The choices, as last given to <see cref="Update(IReadOnlyList{string}, Func{string, string}?, Func{string, string}?)"/>.</summary>
    public IReadOnlyList<SlotChoice> Choices => _choices;

    /// <summary>
    /// What every choice's name starts with, up to and with its last <c>_</c> or <c>:</c>, which a row
    /// dims - <c>mixamorig:</c>, <c>rp_nathan_animated_003_walking_</c> - so each one's own part reads
    /// first; empty where fewer than two share one, or it would be a whole name.
    /// </summary>
    public string SharedPrefix { get; private set; } = string.Empty;

    /// <summary>
    /// Whether a word typed may be in the heading a choice is listed under, as well as in its name or
    /// its folder: an object's name over its values, in the Animation window's Add Property, so
    /// <c>hand rot</c> finds a hand's rotation.
    /// </summary>
    public bool SearchesGroups { get; set; }

    /// <summary>What is typed to narrow it; set, the keyboard goes to the first choice it keeps.</summary>
    public string Search
    {
        get => _search;
        set
        {
            value ??= string.Empty;
            if (value == _search)
            {
                return;
            }

            _search = value;
            _words = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            _stale = true;
            Rebuild();
            int first = _rows.FindIndex(row => row.Kind == SlotRowKind.Choice);
            Hot = _words.Length > 0 && first >= 0 ? first : FirstPickable();
        }
    }

    /// <summary>The rows, as drawn: the empty choice, then headings and choices.</summary>
    public IReadOnlyList<SlotRow> Rows
    {
        get
        {
            Rebuild();
            return _rows;
        }
    }

    /// <summary>The row the keyboard is on, by its place in <see cref="Rows"/>; -1 for none.</summary>
    public int Hot { get; set; } = -1;

    /// <summary>
    /// Gives it the slot's choices, by their keys, with what the slot calls each and the group each is
    /// under; a frame's choices the same as the last's change nothing. The first time, the keyboard is
    /// put on what the slot holds, or on the empty choice.
    /// </summary>
    /// <param name="keys">The choices, in the order they are listed.</param>
    /// <param name="named">What the slot calls each, or null for its own name; see the type's notes.</param>
    /// <param name="grouped">The heading each is listed under, or null for none.</param>
    public void Update(IReadOnlyList<string> keys, Func<string, string>? named, Func<string, string>? grouped)
    {
        ArgumentNullException.ThrowIfNull(keys);
        Take(keys, () => [.. keys.Select(key => Describe(key, named, grouped, Nested))]);
    }

    /// <summary>
    /// Gives it the slot's choices as they are to be shown - a scene's entities, each by its id, its
    /// name and its parent's id - where no key says them; see <see cref="Update(IReadOnlyList{string}, Func{string, string}?, Func{string, string}?)"/>.
    /// Choices the same as the last, key and name, change nothing.
    /// </summary>
    /// <param name="choices">The choices, a parent before what is under it.</param>
    public void Update(IReadOnlyList<SlotChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        Take([.. choices.Select(choice => string.Join('\u0001', choice.Key, choice.Name, choice.Parent))], () => [.. choices]);
    }

    private void Take(IReadOnlyList<string> keys, Func<List<SlotChoice>> described)
    {
        if (!_opened || !Same(keys))
        {
            _given = [.. keys];
            _choices = described();
            var known = new HashSet<string>(_choices.Select(choice => choice.Key), StringComparer.Ordinal);
            SharedPrefix = PrefixOf(_choices.Select(choice => choice.Name).ToList());
            _children = new Dictionary<string, List<SlotChoice>>(StringComparer.Ordinal);
            foreach (SlotChoice choice in _choices)
            {
                string under = choice.Parent is { } parent && known.Contains(parent) ? parent : string.Empty;
                if (!_children.TryGetValue(under, out List<SlotChoice>? siblings))
                {
                    _children[under] = siblings = [];
                }

                siblings.Add(choice);
            }

            _stale = true;
        }

        if (!_opened)
        {
            _opened = true;
            if (Nested)
            {
                foreach (SlotChoice choice in _choices.Where(choice => choice.Depth < 2))
                {
                    _open.Add(choice.Key);
                }

                for (string? at = _choices.FirstOrDefault(choice => choice.Key == _held)?.Parent; at is not null; at = ParentOf(at))
                {
                    _open.Add(at);
                }
            }

            Rebuild();
            int held = _held is null ? -1 : _rows.FindIndex(row => row.Kind == SlotRowKind.Choice && row.Choice!.Key == _held);
            Hot = held >= 0 ? held : FirstPickable();
        }
    }

    /// <summary>Whether a choice of a nested list shows the choices under it.</summary>
    /// <param name="key">The choice.</param>
    public bool IsOpen(string key) => _open.Contains(key);

    /// <summary>
    /// Shows or hides what is under a choice of a nested list - the other way from now for null -
    /// keeping the keyboard on the row it was on; whether it has anything under it.
    /// </summary>
    /// <param name="key">The choice.</param>
    /// <param name="open">Whether to show them; null to turn them over.</param>
    public bool Fold(string key, bool? open = null)
    {
        if (!_children.ContainsKey(key))
        {
            return false;
        }

        string? on = HotKey;
        bool show = open ?? !_open.Contains(key);
        if (show ? _open.Add(key) : _open.Remove(key))
        {
            _stale = true;
            Rebuild();
            int back = on is null ? -1 : _rows.FindIndex(row => row.Key == on);
            Hot = back >= 0 ? back : _rows.FindIndex(row => row.Key == key);
        }

        return true;
    }

    /// <summary>What picking the row the keyboard is on gives: a key, empty for the empty choice, null for none.</summary>
    public string? HotKey => Hot >= 0 && Hot < Rows.Count ? Rows[Hot].Key : null;

    /// <summary>Moves the keyboard <paramref name="by"/> rows down, up for less than none, over headings, stopping at either end.</summary>
    /// <param name="by">How many rows.</param>
    public void Move(int by)
    {
        IReadOnlyList<SlotRow> rows = Rows;
        if (rows.Count == 0)
        {
            return;
        }

        int step = Math.Sign(by);
        int at = Math.Clamp(Hot < 0 ? (step > 0 ? -1 : rows.Count) : Hot, -1, rows.Count);
        int left = Math.Abs(by);
        int last = Hot;
        while (left > 0)
        {
            at += step;
            if (at < 0 || at >= rows.Count)
            {
                break;
            }

            if (rows[at].Kind != SlotRowKind.Heading)
            {
                last = at;
                left--;
            }
        }

        Hot = last < 0 ? FirstPickable() : last;
    }

    /// <summary>
    /// The right arrow on a nested list's row: what is under it shown, or where it already is, the
    /// keyboard put on the first of them. Nothing while a search narrows the list.
    /// </summary>
    public void Right()
    {
        if (!Nested || _words.Length > 0 || Hot < 0 || Hot >= Rows.Count || Rows[Hot] is not { Kind: SlotRowKind.Choice, Branch: true } row)
        {
            return;
        }

        if (!row.Open)
        {
            Fold(row.Choice!.Key, open: true);
        }
        else
        {
            Move(1);
        }
    }

    /// <summary>
    /// The left arrow on a nested list's row: what is under it hidden, or where it already is, the
    /// keyboard put on the row above it in the tree. Nothing while a search narrows the list.
    /// </summary>
    public void Left()
    {
        if (!Nested || _words.Length > 0 || Hot < 0 || Hot >= Rows.Count || Rows[Hot] is not { Kind: SlotRowKind.Choice } row)
        {
            return;
        }

        if (row is { Branch: true, Open: true })
        {
            Fold(row.Choice!.Key, open: false);
        }
        else if (row.Choice!.Parent is { } parent && _rows.FindIndex(each => each.Key == parent) is >= 0 and var up)
        {
            Hot = up;
        }
    }

    /// <summary>Where in <paramref name="name"/> the words searched for are, each the first place it is, in any case.</summary>
    /// <param name="name">A choice's name.</param>
    public IReadOnlyList<(int Start, int Length)> Matched(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var found = new List<(int, int)>();
        foreach (string word in _words)
        {
            int at = name.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
            {
                found.Add((at, word.Length));
            }
        }

        return found;
    }

    /// <summary>A key as its row shows it; see the type's notes.</summary>
    /// <param name="key">The choice's key.</param>
    /// <param name="named">What the slot calls it, or null for its own name.</param>
    /// <param name="grouped">The heading it is under, or null for none.</param>
    /// <param name="nested">Whether the key is a path of segments joined by <c>/</c>.</param>
    public static SlotChoice Describe(string key, Func<string, string>? named, Func<string, string>? grouped, bool nested)
    {
        ArgumentNullException.ThrowIfNull(key);
        string? group = grouped?.Invoke(key);
        if (nested)
        {
            int cut = key.LastIndexOf('/');
            string parent = cut < 0 ? string.Empty : key[..cut];
            return new SlotChoice(key, cut < 0 ? key : key[(cut + 1)..], parent, group, cut < 0 ? null : parent, key.Count(c => c == '/'));
        }

        int hash = key.IndexOf('#', StringComparison.Ordinal);
        string file = hash < 0 ? key : key[..hash];
        string folder = FolderOf(file);
        string stem = Path.GetFileNameWithoutExtension(file.Replace("://", "/", StringComparison.Ordinal));
        if (hash < 0)
        {
            return new SlotChoice(key, named?.Invoke(key) ?? (stem.Length > 0 ? stem : key), folder, group, null, 0);
        }

        string shown = named?.Invoke(key) ?? key[(hash + 1)..];
        int mark = shown.LastIndexOf(PartMark, StringComparison.Ordinal);
        string part = mark < 0 ? shown : shown[(mark + PartMark.Length)..];
        return new SlotChoice(key, part, folder.Length == 0 ? stem : $"{folder}/{stem}", group, null, 0);
    }

    /// <summary>The folder a file's path is in, with forward slashes, a package's id first for one of a package's; empty for none.</summary>
    private static string FolderOf(string file)
    {
        string path = file.Replace("://", "/", StringComparison.Ordinal).Replace('\\', '/');
        int cut = path.LastIndexOf('/');
        return cut < 0 ? string.Empty : path[..cut];
    }

    /// <summary>See <see cref="SharedPrefix"/>.</summary>
    private static string PrefixOf(List<string> names)
    {
        if (names.Count < 2)
        {
            return string.Empty;
        }

        string first = names[0];
        int length = first.Length;
        foreach (string name in names)
        {
            int at = 0;
            while (at < length && at < name.Length && name[at] == first[at])
            {
                at++;
            }

            length = at;
        }

        int end = Math.Max(first.LastIndexOf('_', Math.Max(0, length - 1)), first.LastIndexOf(':', Math.Max(0, length - 1)));
        if (length == 0 || end < 0)
        {
            return string.Empty;
        }

        string prefix = first[..(end + 1)];
        return names.All(name => name.Length > prefix.Length) ? prefix : string.Empty;
    }

    private bool Same(IReadOnlyList<string> keys)
    {
        if (keys.Count != _given.Count)
        {
            return false;
        }

        for (int at = 0; at < keys.Count; at++)
        {
            if (!string.Equals(keys[at], _given[at], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private string? ParentOf(string key) => _choices.FirstOrDefault(choice => choice.Key == key)?.Parent;

    private int FirstPickable() => _rows.FindIndex(row => row.Kind != SlotRowKind.Heading);

    private bool Kept(SlotChoice choice) => _words.All(word =>
        choice.Name.Contains(word, StringComparison.OrdinalIgnoreCase) || choice.Folder.Contains(word, StringComparison.OrdinalIgnoreCase)
        || (SearchesGroups && choice.Group is { } group && group.Contains(word, StringComparison.OrdinalIgnoreCase)));

    private void Rebuild()
    {
        if (!_stale)
        {
            return;
        }

        _stale = false;
        _rows.Clear();
        if (_empty is not null)
        {
            _rows.Add(new SlotRow(SlotRowKind.Empty, null, null, false, false));
        }

        if (Nested && _words.Length == 0)
        {
            Walk(string.Empty, 0);
            return;
        }

        string? group = null;
        foreach (SlotChoice choice in _choices)
        {
            if (!Kept(choice))
            {
                continue;
            }

            if (choice.Group is { } heading && heading != group)
            {
                group = heading;
                _rows.Add(new SlotRow(SlotRowKind.Heading, null, heading, false, false));
            }

            _rows.Add(new SlotRow(SlotRowKind.Choice, choice, null, false, false));
        }
    }

    /// <summary>The choices under <paramref name="under"/> as a tree, each followed by what is under it where that is shown.</summary>
    private void Walk(string under, int level)
    {
        if (!_children.TryGetValue(under, out List<SlotChoice>? siblings))
        {
            return;
        }

        foreach (SlotChoice choice in siblings)
        {
            bool branch = _children.ContainsKey(choice.Key);
            bool open = branch && _open.Contains(choice.Key);
            _rows.Add(new SlotRow(SlotRowKind.Choice, choice, null, branch, open, level));
            if (open)
            {
                Walk(choice.Key, level + 1);
            }
        }
    }
}
