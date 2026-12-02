using System.Globalization;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Project Settings pages that a game's and its packages' code declare (a struct marked
/// <see cref="ProjectSettingsAttribute"/>, such as Physics 2D's), one page each, edited with the
/// Inspector's rows; each edit is an undo step, written to its file at once and sent to the world.
/// </summary>
/// <remarks>
/// <para>
/// A page shows the project's file, <c>settings/&lt;file&gt;.json</c> over the struct's defaults, not
/// what a running game has done to the resource. Play and Stop send the file to the world again
/// (<see cref="Retell"/>), so a value a game set does not outlive its run. An unreadable file is left
/// alone, and its page says why and changes nothing.
/// </para>
/// <para>
/// The pages are what the world registered, sent with a capture when they change (the game's scripts
/// built or rebuilt), each keyed by its file, so a struct whose fields changed keeps its page and its
/// file's values.
/// </para>
/// <para>Interface thread, except for the work it posts to the engine.</para>
/// </remarks>
public sealed class SettingsPagesViewModel
{
    private const string Source = "settings";

    private readonly IEngineGateway _engine;
    private readonly List<SettingsPageViewModel> _pages = [];
    private string _home = string.Empty;

    /// <param name="engine">The world whose settings these are.</param>
    public SettingsPagesViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>A page's edit, made a change to undo; the editor does it and records it.</summary>
    public event Action<Change>? Changed;

    /// <summary>Where an asset a reference names is, which its file keeps beside its identity.</summary>
    public Func<AssetGuid, string?> PathOf { get; set; } = static _ => null;

    /// <summary>What a path names, for a reference whose identity its file does not know.</summary>
    public Func<string, AssetGuid> IdOf { get; set; } = static _ => AssetGuid.None;

    /// <summary>The pages, in the order of their titles.</summary>
    public IReadOnlyList<SettingsPageViewModel> Pages => _pages;

    /// <summary>
    /// The files, without <c>.json</c>, of the settings whose lists make keys the game's code names, so
    /// a change to one builds that code again. Replaced whole as the settings change, so the thread
    /// that watches the game's files reads it as it is.
    /// </summary>
    public IReadOnlySet<string> KeyedFiles { get; private set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a game is open, whose settings these are.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>
    /// The names of the keys the list marked <see cref="KeysAttribute"/> with <paramref name="of"/>
    /// makes, as its page shows it now, edits not yet told to the world included; null where no
    /// page's list makes them.
    /// </summary>
    public IReadOnlyList<string>? KeyNames(string of)
    {
        ArgumentNullException.ThrowIfNull(of);
        foreach (SettingsPageViewModel page in _pages)
        {
            if (page.Type.Shape?.Members.FirstOrDefault(member => member.Keys == of) is { } list)
            {
                return SettingsChecks.KeyNames(list, page.Values);
            }
        }

        return null;
    }

    /// <summary>The page of the settings kept in <paramref name="file"/>, which picks it in the categories' list; null for none.</summary>
    public SettingsPageViewModel? PageOf(string file) =>
        _pages.FirstOrDefault(page => string.Equals(page.Type.File, file, StringComparison.Ordinal));

    /// <summary>Reads each page's file from the game at <paramref name="home"/> and tells the world: what opening a game does.</summary>
    /// <param name="home">The game's folder; empty for none.</param>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);
        if (home == _home)
        {
            return;
        }

        _home = home;
        foreach (SettingsPageViewModel page in _pages)
        {
            page.Load(ReadFile(page.Type));
            Tell(page);
        }
    }

    /// <summary>
    /// The settings the world has registered: a page for each, one already shown kept by its file and
    /// given what it is now, each read from its file and told to the world, which has had what they
    /// start as since they were registered.
    /// </summary>
    public void Use(IReadOnlyList<SettingsType> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        KeyedFiles = types
            .Where(type => type.Shape?.Members.Any(member => member.Keys is not null) == true)
            .Select(type => type.File)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kept = _pages.ToDictionary(page => page.Type.File, StringComparer.Ordinal);
        _pages.Clear();
        foreach (SettingsType type in types.OrderBy(type => type.Title, StringComparer.OrdinalIgnoreCase))
        {
            SettingsPageViewModel page = kept.TryGetValue(type.File, out SettingsPageViewModel? held) && held.Type.Name == type.Name
                ? held.Retyped(type)
                : new SettingsPageViewModel(this, type);
            page.Load(ReadFile(type));
            _pages.Add(page);
            Tell(page);
        }
    }

    /// <summary>Tells the world every page's file again: what Play and Stop do, so a value a game set does not outlast its run.</summary>
    public void Retell()
    {
        foreach (SettingsPageViewModel page in _pages)
        {
            Tell(page);
        }
    }

    /// <summary>The file of each page there is, under the game's folder, for a pack to carry: those the project has.</summary>
    public IReadOnlyList<SettingsType> Kept => [.. _pages.Where(page => page.Text is not null).Select(page => page.Type)];

    /// <summary>Does or undoes a page's edit: its file written whole, or taken away where it had none, its page shown it, and the world told.</summary>
    internal void Apply(SettingsFileChange change, bool forward)
    {
        string? text = forward ? change.After : change.Before;
        if (_pages.FirstOrDefault(page => page.Type.File == change.File) is not { } page || !HasGame)
        {
            return;
        }

        string path = page.Type.FileIn(_home);
        try
        {
            if (text is null)
            {
                File.Delete(path);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
            }
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{page.Type.PathName} could not be written: {refused.Message}");
        }

        page.Load(text);
        Tell(page);
    }

    /// <summary>A page's edit, from what its file said to what it says now.</summary>
    internal void Edited(SettingsPageViewModel page, string? before, string after, string what) =>
        Changed?.Invoke(new SettingsFileChange(page.Type.File, before, after, what));

    private string? ReadFile(SettingsType type)
    {
        if (!HasGame)
        {
            return null;
        }

        string path = type.FileIn(_home);
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{type.PathName} could not be read: {refused.Message}");
            return null;
        }
    }

    /// <summary>What is wrong with each settings class's file, as the world last checked it: each page given its own.</summary>
    public void UseProblems(IReadOnlyDictionary<string, IReadOnlyList<SettingsProblem>> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        foreach (SettingsPageViewModel page in _pages)
        {
            page.Problems = problems.TryGetValue(page.Type.File, out IReadOnlyList<SettingsProblem>? found) ? found : [];
        }
    }

    /// <summary>
    /// What keeps Play and Build waiting: each page with problems, and how many, as one line; null where
    /// there are none.
    /// </summary>
    public string? Unsettled
    {
        get
        {
            string[] pages = [.. _pages.Where(page => page.Problems.Count > 0).Select(page => $"{page.Title} ({page.Problems.Count.ToString(CultureInfo.InvariantCulture)})")];
            return pages.Length == 0 ? null : $"Fix the problems in Project Settings first: {string.Join(", ", pages)}.";
        }
    }

    private void Tell(SettingsPageViewModel page)
    {
        string file = page.Type.File;
        string? text = page.Problem is null ? page.Text : null;
        _engine.Post(world =>
        {
            try
            {
                world.UseSettings(file, text);
                world.CheckSettings(file);
            }
            catch (KeyNotFoundException)
            {
                // The game's scripts were built again and these settings are no longer among them;
                // the next capture takes the page away.
            }

            // A key names an item of a list that may be in these settings, which may be read after
            // the key's own: pages are told in the order of their titles.
            foreach (SettingsType other in world.SettingsTypes().Where(other => other.File != file && other.Shape is { } shape && SettingsChecks.NamesKeys(shape)))
            {
                world.CheckSettings(other.File);
            }
        });
    }
}

/// <summary>
/// One page of Project Settings that code declares: its fields as the Inspector's rows show a
/// component's, what its file says over what the struct starts as, each edit made a change.
/// </summary>
public sealed class SettingsPageViewModel : IComponentHost
{
    private readonly SettingsPagesViewModel _owner;
    private byte[] _bytes;
    private int _gathering;
    private string? _gatheredBefore;
    private string? _gatheredWhat;
    private bool _gatheredAny;

    internal SettingsPageViewModel(SettingsPagesViewModel owner, SettingsType type)
    {
        _owner = owner;
        Type = type;
        _bytes = (byte[])type.Start.Clone();
        Component = new ComponentViewModel(this, Snapshot());
    }

    /// <summary>The settings, as the world registered them.</summary>
    public SettingsType Type { get; private set; }

    /// <summary>The page's name in Project Settings.</summary>
    public string Title => Type.Title;

    /// <summary>The page's fields, as the Inspector's rows show a component's: what the panel draws.</summary>
    public ComponentViewModel Component { get; private set; }

    /// <summary>What the file says now; null where the project has none, and the settings are what they start as.</summary>
    public string? Text { get; private set; }

    /// <summary>Why the file could not be read, which leaves it as it is and the page unchanged; null when it could.</summary>
    public string? Problem { get; private set; }

    /// <summary>What the page's fields are called, which the search finds it by: a class's members.</summary>
    public IReadOnlyList<string> FieldNames => Type.Shape is { } shape
        ? [.. shape.Members.Select(member => Words.Of(member.Name))]
        : [.. Component.Fields.Select(row => Words.Of(row.Name))];

    IReadOnlySet<string> IComponentHost.Animated => NothingAnimated;

    /// <summary>What a clip's curves write of settings: nothing, which no clip reaches.</summary>
    private static readonly HashSet<string> NothingAnimated = new(StringComparer.Ordinal);

    /// <summary>
    /// The same settings, as the world registered them again: their fields may be others now, so
    /// its rows are made again - a field gone, as a package updated took one away, goes with its row,
    /// where a row kept would be shown and written as it was.
    /// </summary>
    internal SettingsPageViewModel Retyped(SettingsType type)
    {
        Type = type;
        _bytes = (byte[])type.Start.Clone();
        Component = new ComponentViewModel(this, Snapshot());
        return this;
    }

    /// <summary>Shows what <paramref name="text"/> says, over what the settings start as.</summary>
    internal void Load(string? text)
    {
        Text = text;
        if (IsClass)
        {
            (JsonObject values, IReadOnlyList<string> said) = ProjectSettingsFile.ReadValues(Type, text);
            Values = values;
            Problem = said.Count == 0 ? null : string.Join(" ", said) + " The file is left as it is.";
            return;
        }

        (byte[] bytes, IReadOnlyList<string> problems) = ProjectSettingsFile.Read(Type, text, _owner.IdOf);
        _bytes = bytes;
        Problem = problems.Count == 0 ? null : string.Join(" ", problems) + " The file is left as it is.";
        Component.Push(Snapshot());
    }

    /// <summary>Whether the settings are a class: their values a tree of members edited by path, where a struct's are the Inspector's rows.</summary>
    public bool IsClass => Type.Shape is not null;

    /// <summary>What is wrong with a class's values, as the world last checked them: what its attributes ask and its rules say.</summary>
    public IReadOnlyList<SettingsProblem> Problems { get; internal set; } = [];

    /// <summary>What is wrong with the member at <paramref name="path"/> itself.</summary>
    public IEnumerable<string> ProblemsAt(string path) =>
        Problems.Where(problem => problem.Path == path).Select(problem => problem.Message);

    /// <summary>Whether anything at <paramref name="path"/>, or inside it, is wrong: what a list's item shown closed marks.</summary>
    public bool HasProblemsUnder(string path) =>
        Problems.Any(problem => problem.Path == path || problem.Path.StartsWith(path + "/", StringComparison.Ordinal));

    /// <summary>A class's values, what its file says over what a new one is, every member there; null for a struct.</summary>
    public JsonObject? Values { get; private set; }

    /// <summary>The items of a class's lists shown open, by their paths: <c>Products/2</c>.</summary>
    public IReadOnlySet<string> Opened => _opened;

    /// <summary>The value at <paramref name="path"/>: members by their names and items by their numbers, joined by slashes, <c>Products/2/Name</c>; null for none.</summary>
    public JsonNode? ValueAt(string path) => Values is null ? null : At(Values, path);

    /// <summary>The names a key of <paramref name="of"/> can be, as the page whose list makes them shows it now; null where no page's list does.</summary>
    public IReadOnlyList<string>? KeyNames(string of) => _owner.KeyNames(of);

    /// <summary>The member a value at <paramref name="path"/> is of, a list's item its list's; null for none.</summary>
    public SettingsMember? MemberAt(string path)
    {
        SettingsShape? shape = Type.Shape;
        SettingsMember? member = null;
        foreach (string part in Parts(path))
        {
            if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                continue;
            }

            member = shape?.Members.FirstOrDefault(each => each.Name == part);
            shape = member?.Object;
        }

        return member;
    }

    /// <summary>Opens a list's item shown closed, and closes one shown open.</summary>
    public void Toggle(string item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!_opened.Remove(item))
        {
            _opened.Add(item);
        }
    }

    /// <summary>Makes the value at <paramref name="path"/> <paramref name="value"/>: one change, written to the file.</summary>
    public void Set(string path, JsonNode? value, string what) => Change(what, values =>
    {
        (JsonNode? parent, string last) = ParentOf(values, path);
        switch (parent)
        {
            case JsonObject members:
                members[last] = value;
                break;
            case JsonArray items when Index(last, items.Count) is { } index:
                items[index] = value;
                break;
        }
    });

    /// <summary>Adds a new item to the end of the list at <paramref name="list"/>, shown open: what a new value of its member is.</summary>
    public void Add(string list, string what)
    {
        if (MemberAt(list) is not { IsList: true } member)
        {
            return;
        }

        int added = -1;
        Change(what, values =>
        {
            if (At(values, list) is JsonArray items)
            {
                items.Add(ProjectSettingsFile.NewValueOf(member));
                added = items.Count - 1;
            }
            else if (member.Nullable)
            {
                (JsonNode? parent, string last) = ParentOf(values, list);
                if (parent is JsonObject members)
                {
                    members[last] = new JsonArray(ProjectSettingsFile.NewValueOf(member));
                    added = 0;
                }
            }
        });

        if (added >= 0)
        {
            _opened.Add(Path(list, added));
        }
    }

    /// <summary>Takes the item at <paramref name="index"/> out of the list at <paramref name="list"/>, those after it moving up a place.</summary>
    public void Remove(string list, int index, string what)
    {
        bool removed = false;
        Change(what, values =>
        {
            if (At(values, list) is JsonArray items && index >= 0 && index < items.Count)
            {
                items.RemoveAt(index);
                removed = true;
            }
        });

        if (removed)
        {
            Renumber(list, at => at == index ? null : at > index ? at - 1 : at);
        }
    }

    /// <summary>Moves the item at <paramref name="from"/> of the list at <paramref name="list"/> to <paramref name="to"/>, those between moving a place.</summary>
    public void Move(string list, int from, int to, string what)
    {
        if (from == to)
        {
            return;
        }

        bool moved = false;
        Change(what, values =>
        {
            if (At(values, list) is JsonArray items && from >= 0 && from < items.Count && to >= 0 && to < items.Count)
            {
                JsonNode? item = items[from];
                items.RemoveAt(from);
                items.Insert(to, item);
                moved = true;
            }
        });

        if (moved)
        {
            Renumber(list, at => at == from ? to
                : from < to && at > from && at <= to ? at - 1
                : to < from && at >= to && at < from ? at + 1
                : at);
        }
    }

    /// <summary>A class's edit: done to a copy of its values, written to the file whole as one change; nothing where its file could not be read.</summary>
    private void Change(string what, Action<JsonObject> edit)
    {
        if (Values is null || Problem is not null || !_owner.HasGame)
        {
            return;
        }

        var values = (JsonObject)Values.DeepClone();
        edit(values);
        string after = ProjectSettingsFile.WriteValues(Type, values);
        if (after == Text)
        {
            return;
        }

        _owner.Edited(this, Text, after, Title + "." + what);
    }

    /// <summary>The items shown open of the list at <paramref name="list"/>, and of the lists inside them, given their new numbers: null for one gone.</summary>
    private void Renumber(string list, Func<int, int?> number)
    {
        string prefix = list + "/";
        foreach (string open in _opened.Where(path => path.StartsWith(prefix, StringComparison.Ordinal)).ToList())
        {
            string rest = open[prefix.Length..];
            int slash = rest.IndexOf('/', StringComparison.Ordinal);
            string head = slash < 0 ? rest : rest[..slash];
            if (!int.TryParse(head, NumberStyles.None, CultureInfo.InvariantCulture, out int at))
            {
                continue;
            }

            _opened.Remove(open);
            if (number(at) is { } now)
            {
                _opened.Add(prefix + now.ToString(CultureInfo.InvariantCulture) + (slash < 0 ? string.Empty : rest[slash..]));
            }
        }
    }

    private readonly HashSet<string> _opened = new(StringComparer.Ordinal);

    /// <summary>The path of the item at <paramref name="index"/> of the list at <paramref name="list"/>.</summary>
    public static string Path(string list, int index) => list + "/" + index.ToString(CultureInfo.InvariantCulture);

    private static string[] Parts(string path) => path.Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static JsonNode? At(JsonNode root, string path)
    {
        JsonNode? node = root;
        foreach (string part in Parts(path))
        {
            node = node switch
            {
                JsonObject members => members[part],
                JsonArray items when Index(part, items.Count) is { } index => items[index],
                _ => null,
            };
        }

        return node;
    }

    private static (JsonNode? Parent, string Last) ParentOf(JsonNode root, string path)
    {
        string[] parts = Parts(path);
        return parts.Length == 0 ? (null, string.Empty) : (At(root, string.Join('/', parts[..^1])), parts[^1]);
    }

    private static int? Index(string part, int count) =>
        int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < count ? index : null;

    IDisposable IComponentHost.Together(string? title)
    {
        if (_gathering++ == 0)
        {
            _gatheredBefore = Text;
            _gatheredWhat = title;
            _gatheredAny = false;
        }

        return new Gathering(this);
    }

    void IComponentHost.Across(ComponentViewModel component, Action<ComponentViewModel> act) => act(component);

    void IComponentHost.Edited(ComponentId component, ValueEdit edit)
    {
        if (Problem is not null || !_owner.HasGame)
        {
            return;
        }

        int width = edit.Kind.SizeOf();
        if (edit.Offset < 0 || edit.Offset + width > _bytes.Length)
        {
            return;
        }

        string? before = Text;
        edit.Kind.Encode(edit.Value, _bytes.AsSpan(edit.Offset, width));
        string after = ProjectSettingsFile.Write(Type, _bytes, _owner.PathOf);
        if (_gathering > 0)
        {
            _gatheredAny = true;
            _gatheredWhat ??= edit.What;
            Text = after;
            return;
        }

        _owner.Edited(this, before, after, edit.What);
    }

    void IComponentHost.Chose(ComponentId component, string path, string before, string after, string what)
    {
        // A struct of C#'s holds no enum of Bevy's: its enums are numbers, with their names in the hints.
    }

    private void Gathered()
    {
        if (--_gathering > 0 || !_gatheredAny)
        {
            return;
        }

        string after = Text!;
        Text = _gatheredBefore;
        _owner.Edited(this, _gatheredBefore, after, _gatheredWhat ?? Title);
    }

    /// <summary>The settings as the Inspector's rows read a component: each field and its values, from the bytes they are now.</summary>
    private ComponentSnapshot Snapshot()
    {
        var fields = new List<FieldSnapshot>(Type.Fields.Count);
        foreach (ComponentField field in Type.Fields)
        {
            int width = field.Kind.SizeOf();
            var values = new FieldValue[field.Count];
            for (int i = 0; i < field.Count; i++)
            {
                values[i] = field.Kind.Decode(_bytes.AsSpan(field.Offset + (i * width), width));
            }

            fields.Add(new FieldSnapshot(field.Name, field.Offset, field.Kind, values));
        }

        return new ComponentSnapshot(new ComponentId(0), Type.Title, Type.Start.Length, Described: true, Readable: true, fields, Hints: Type.Hints);
    }

    private sealed class Gathering(SettingsPageViewModel page) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (!_done)
            {
                _done = true;
                page.Gathered();
            }
        }
    }
}
