using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The pages of Project Settings that a game's and its packages' code declare — a struct marked
/// <see cref="ProjectSettingsAttribute"/>, Physics 2D's — a page each, its fields edited with the
/// Inspector's own rows, each edit a step of the undo, written to its file at once and told to the
/// world.
/// </summary>
/// <remarks>
/// <para>
/// <b>The file is the project's</b>: what a page shows is what <c>settings/&lt;file&gt;.json</c>
/// says over what the struct starts as, not what a playing game has made the resource since; Play
/// and Stop tell the world the file again (<see cref="Retell"/>), so a value a game set does not
/// outlive its run. A file that cannot be read is left as it is: its page says why and changes
/// nothing.
/// </para>
/// <para>
/// <b>What pages there are</b> is what the world registered, told with a capture as it changes —
/// the game's scripts built, or built again — each kept by its file, so a struct whose fields
/// changed keeps its page and what its file says.
/// </para>
/// <para>Interface thread, but for the work it posts to the engine.</para>
/// </remarks>
public sealed class SettingsPagesViewModel : ObservableObject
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

    /// <summary>Whether a game is open, whose settings these are.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>The page called <paramref name="title"/>, or null for none.</summary>
    public SettingsPageViewModel? PageTitled(string title) =>
        _pages.FirstOrDefault(page => string.Equals(page.Title, title, StringComparison.Ordinal));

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

        Notify(nameof(Pages));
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

    private void Tell(SettingsPageViewModel page)
    {
        string file = page.Type.File;
        string? text = page.Problem is null ? page.Text : null;
        _engine.Post(world =>
        {
            try
            {
                world.UseSettings(file, text);
            }
            catch (KeyNotFoundException)
            {
                // The game's scripts were built again and these settings are no longer among them;
                // the next capture takes the page away.
            }
        });
    }
}

/// <summary>
/// One page of Project Settings that code declares: its fields as the Inspector's rows show a
/// component's, what its file says over what the struct starts as, each edit made a change.
/// </summary>
public sealed class SettingsPageViewModel : ObservableObject, IComponentHost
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

    /// <summary>What the page's fields are called, which the search finds it by.</summary>
    public IReadOnlyList<string> FieldNames => [.. Component.Fields.Select(row => Words.Of(row.Name))];

    IReadOnlySet<string> IComponentHost.Animated => NothingAnimated;

    /// <summary>What a clip's curves write of settings: nothing, which no clip reaches.</summary>
    private static readonly HashSet<string> NothingAnimated = new(StringComparer.Ordinal);

    /// <summary>
    /// The same settings, as the world registered them again: their fields may be others now, so
    /// its rows are made again — a field gone, as a package updated took one away, goes with its row,
    /// where a row kept would be shown and written as it was.
    /// </summary>
    internal SettingsPageViewModel Retyped(SettingsType type)
    {
        Type = type;
        _bytes = (byte[])type.Start.Clone();
        Component = new ComponentViewModel(this, Snapshot());
        Notify(nameof(Component));
        Notify(nameof(FieldNames));
        return this;
    }

    /// <summary>Shows what <paramref name="text"/> says, over what the settings start as.</summary>
    internal void Load(string? text)
    {
        (byte[] bytes, IReadOnlyList<string> problems) = ProjectSettingsFile.Read(Type, text, _owner.IdOf);
        _bytes = bytes;
        Text = text;
        Problem = problems.Count == 0 ? null : string.Join(" ", problems) + " The file is left as it is.";
        Component.Push(Snapshot());
        Notify(nameof(Text));
        Notify(nameof(Problem));
    }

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
