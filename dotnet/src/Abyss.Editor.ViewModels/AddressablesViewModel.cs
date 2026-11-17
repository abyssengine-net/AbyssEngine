using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One addressable entry, as Window ▸ Addressables lists it: a file, or a folder with what is inside it.</summary>
/// <param name="Address">What a game loads it by; a folder's is what the addresses inside it start with.</param>
/// <param name="Path">The file or folder, under the asset root.</param>
/// <param name="Labels">Its labels, in order.</param>
/// <param name="Repeated">Whether another file has the same address.</param>
public sealed record AddressRow(string Address, string Path, IReadOnlyList<string> Labels, bool Repeated)
{
    /// <summary>Whether it is a folder, which makes what is inside it addressable.</summary>
    public bool Folder { get; init; }

    /// <summary>For a folder, the files it makes addressable, each a row of its own; none for a file.</summary>
    public IReadOnlyList<AddressRow> Inside { get; init; } = [];
}

/// <summary>A group of addressable entries, as Window ▸ Addressables lists it: what it is called, its pack and what is in it.</summary>
/// <param name="Name">The group.</param>
/// <param name="Pack">The pack a build makes of it: <c>game.abypack</c> for the default group.</param>
/// <param name="Rows">What is in it, by address, then by path; what the search finds.</param>
public sealed record AddressGroup(string Name, string Pack, IReadOnlyList<AddressRow> Rows)
{
    /// <summary>Whether it is <see cref="AssetAddress.DefaultGroup"/>, which goes into the main pack and cannot be renamed or deleted.</summary>
    public bool IsDefault => Name == AssetAddress.DefaultGroup;

    /// <summary>Whether it is built into an add-on: a pack that does not ship with the game, which it attaches once it has it.</summary>
    public bool AddOn { get; init; }
}

/// <summary>
/// Every group of addressable entries in the project, with what is in each: Window ▸ Addressables,
/// searched by an address, a file, a label or a group, its groups made, renamed and deleted there, made
/// add-ons, and an entry moved into another by dragging it onto the group.
/// </summary>
/// <remarks>
/// <para>
/// Read from the project's files as they are now, and listed again whenever an address changes,
/// wherever it was changed. An address two files have is marked: a load finds the first by path.
/// </para>
/// <para>
/// <b>The groups are kept in <c>settings/addressables.json</c></b> (<see cref="AddressableSettings"/>),
/// and what is in one in each file's or folder's sidecar, so a group renamed or deleted writes the
/// sidecars of what was in it — a deleted group's go to <see cref="AssetAddress.DefaultGroup"/>.
/// </para>
/// </remarks>
public sealed class AddressablesViewModel : ObservableObject
{
    /// <summary>What a group made with New Group is called, numbered after the first.</summary>
    public const string NewGroupName = "New Group";

    private readonly Func<AssetDatabase> _database;
    private readonly Func<string> _home;
    private string _search = string.Empty;
    private IReadOnlyList<AddressGroup> _all = [];
    private IReadOnlyList<AddressGroup> _groups = [];
    private int _count;
    private AssetDatabase? _listed;
    private int _version = -1;
    private int _written;
    private int _listedWritten = -1;
    private string _searched = "\0";
    private string? _problem;

    /// <summary>The window over the project <paramref name="database"/> gives, whose groups are kept in <paramref name="home"/>.</summary>
    /// <param name="database">The project's files, which changes as projects are opened.</param>
    /// <param name="home">The game's folder; empty for none, where no group can be made.</param>
    public AddressablesViewModel(Func<AssetDatabase> database, Func<string>? home = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        _home = home ?? (() => string.Empty);
    }

    /// <summary>What the rows are narrowed to: those whose address, file, a label or group holds it, case aside.</summary>
    public string Search
    {
        get => _search;
        set => Set(ref _search, value ?? string.Empty);
    }

    /// <summary>Every group, <see cref="AssetAddress.DefaultGroup"/> first, with what the search finds in it.</summary>
    public IReadOnlyList<AddressGroup> Groups
    {
        get
        {
            Refresh();
            return _groups;
        }
    }

    /// <summary>How many files are addressable, through a folder or on their own, whatever the search.</summary>
    public int Count
    {
        get
        {
            Refresh();
            return _count;
        }
    }

    /// <summary>Why the last change asked of it was not made, or null.</summary>
    public string? Problem
    {
        get => _problem;
        private set => Set(ref _problem, value);
    }

    /// <summary>Every addressable entry's rows, groups aside: a file's and a folder's, a folder's files under it.</summary>
    public IEnumerable<AddressRow> Rows => Groups.SelectMany(group => group.Rows);

    /// <summary>Makes a group, <c>New Group</c> or the first number after it nothing has, at the end; null where it could not be.</summary>
    public string? NewGroup()
    {
        if (Settings() is not { } settings)
        {
            return null;
        }

        string name = NewGroupName;
        for (int number = 2; !settings.Add(name); number++)
        {
            name = $"{NewGroupName} {number}";
        }

        return Save(settings) ? name : null;
    }

    /// <summary>Why <paramref name="group"/> cannot be called <paramref name="name"/>, or null when it can.</summary>
    public string? WhyNotRenamed(string group, string name)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(name);

        string wanted = name.Trim();
        return group == AssetAddress.DefaultGroup ? "The default group is the main pack's, and keeps its name"
            : wanted.Length == 0 ? "A group needs a name"
            : wanted == group ? null
            : Groups.Any(held => held.Name == wanted) ? $"There is a group called {wanted} already"
            : null;
    }

    /// <summary>Renames a group, and what is in it with it; nothing where <see cref="WhyNotRenamed"/> says why not.</summary>
    /// <returns>Whether it is called <paramref name="name"/> now.</returns>
    public bool Rename(string group, string name)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(name);

        string wanted = name.Trim();
        if (WhyNotRenamed(group, name) is string why)
        {
            Problem = why;
            return false;
        }

        if (wanted == group || Settings() is not { } settings)
        {
            return wanted == group;
        }

        int at = settings.Groups.IndexOf(group);
        if (at < 0)
        {
            settings.Groups.Add(wanted);
        }
        else
        {
            settings.Groups[at] = wanted;
        }

        if (settings.AddOns.Remove(group))
        {
            settings.AddOns.Add(wanted);
        }

        if (!Save(settings))
        {
            return false;
        }

        _database().Regroup(group, wanted);
        return true;
    }

    /// <summary>Deletes a group, what was in it going to the default group; nothing for the default group.</summary>
    /// <returns>Whether it was deleted.</returns>
    public bool Delete(string group)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (group == AssetAddress.DefaultGroup)
        {
            Problem = "The default group is the main pack's, and cannot be deleted";
            return false;
        }

        if (Settings() is not { } settings)
        {
            return false;
        }

        settings.Groups.Remove(group);
        settings.AddOns.Remove(group);
        if (!Save(settings))
        {
            return false;
        }

        _database().Regroup(group, AssetAddress.DefaultGroup);
        return true;
    }

    /// <summary>
    /// Makes a group an add-on, built apart from the game for it to attach later, or a pack that
    /// ships with it again; nothing for the default group, whose pack is the main one.
    /// </summary>
    /// <returns>Whether it is as asked now.</returns>
    public bool SetAddOn(string group, bool addOn)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (group == AssetAddress.DefaultGroup)
        {
            Problem = "The default group is the main pack's, which ships with the game";
            return false;
        }

        if (Settings() is not { } settings)
        {
            return false;
        }

        settings.Add(group);
        if (settings.AddOns.Contains(group) == addOn)
        {
            return true;
        }

        if (addOn)
        {
            settings.AddOns.Add(group);
        }
        else
        {
            settings.AddOns.Remove(group);
        }

        return Save(settings);
    }

    /// <summary>Why the entry at <paramref name="path"/> cannot be moved into a group, or null when it can: a file inside an addressable folder goes with the folder.</summary>
    public string? WhyNotMoved(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        AssetDatabase database = _database();
        return database.FolderOf(path) is string folder ? $"{path} is in its group through its folder, {folder}"
            : database.AddressOf(path) is null ? $"{path} is not addressable"
            : null;
    }

    /// <summary>Moves a file or folder addressable on its own into <paramref name="group"/>.</summary>
    /// <returns>Whether it is in that group now.</returns>
    public bool Move(string path, string group)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentException.ThrowIfNullOrEmpty(group);

        if (WhyNotMoved(path) is string why)
        {
            Problem = why;
            return false;
        }

        AssetDatabase database = _database();
        AssetAddress held = database.AddressOf(path)!;
        if (held.Group == group)
        {
            return true;
        }

        if (!database.SetAddress(path, held.In(group)))
        {
            Problem = database.Notes.Count > 0 ? database.Notes[^1] : $"{path}'s sidecar could not be written";
            return false;
        }

        Problem = null;
        return true;
    }

    /// <summary>
    /// Makes a file or a folder addressable in <paramref name="group"/>, its path its address — what a
    /// file dropped on a group from the Project panel does — or moves it there if it is already.
    /// </summary>
    /// <param name="path">The file or folder, under the asset root.</param>
    /// <param name="group">The group it goes into.</param>
    /// <returns>Whether it is addressable in that group now.</returns>
    public bool Add(string path, string group)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentException.ThrowIfNullOrEmpty(group);

        AssetDatabase database = _database();
        if (database.FolderOf(path) is not null || database.AddressOf(path) is not null)
        {
            return Move(path, group);
        }

        if (!database.SetAddress(path, new AssetAddress(path, null, group)))
        {
            Problem = database.Notes.Count > 0 ? database.Notes[^1] : $"{path} could not be made addressable";
            return false;
        }

        Problem = null;
        return true;
    }

    /// <summary>The game's groups as its file holds them; null, said in <see cref="Problem"/>, where there is no game or it cannot be read.</summary>
    private AddressableSettings? Settings()
    {
        string home = _home();
        if (home.Length == 0)
        {
            Problem = "There is no game open, so it has no groups";
            return null;
        }

        try
        {
            return AddressableSettings.Read(home);
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            Problem = $"{AddressableSettings.PathName} could not be read: {refused.Message}";
            return null;
        }
    }

    private bool Save(AddressableSettings settings)
    {
        try
        {
            settings.Write(_home());
            Problem = null;
            _written++;
            return true;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Problem = $"{AddressableSettings.PathName} could not be written: {refused.Message}";
            return false;
        }
    }

    /// <summary>Lists the groups again if an address or a group has changed since, or the search has.</summary>
    private void Refresh()
    {
        AssetDatabase database = _database();
        if (database != _listed || database.AddressVersion != _version || _written != _listedWritten)
        {
            _listed = database;
            _version = database.AddressVersion;
            _listedWritten = _written;
            _all = List(database);
            _count = database.Addresses.Count;
            _searched = "\0";
        }

        if (_searched != _search)
        {
            _searched = _search;
            string wanted = _search.Trim();
            _groups = wanted.Length == 0
                ? _all
                : [.. _all.Select(group => group with { Rows = [.. group.Rows.Select(row => Found(row, group.Name, wanted)).OfType<AddressRow>()] })];
        }
    }

    /// <summary>A row as the search finds it: all of it where it, or its group, holds what is searched for; a folder's files that do otherwise; null for neither.</summary>
    private static AddressRow? Found(AddressRow row, string group, string wanted)
    {
        bool Holds(AddressRow each) =>
            each.Address.Contains(wanted, StringComparison.OrdinalIgnoreCase)
            || each.Path.Contains(wanted, StringComparison.OrdinalIgnoreCase)
            || each.Labels.Any(label => label.Contains(wanted, StringComparison.OrdinalIgnoreCase));

        if (Holds(row) || group.Contains(wanted, StringComparison.OrdinalIgnoreCase))
        {
            return row;
        }

        List<AddressRow> inside = [.. row.Inside.Where(Holds)];
        return inside.Count > 0 ? row with { Inside = inside } : null;
    }

    private IReadOnlyList<AddressGroup> List(AssetDatabase database)
    {
        IReadOnlyList<string> names;
        IReadOnlySet<string> addOns = new HashSet<string>();
        try
        {
            names = AddressableSettings.GroupsOf(_home(), database);
            if (_home() is { Length: > 0 } home)
            {
                addOns = AddressableSettings.Read(home).AddOns;
            }
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            Problem = $"{AddressableSettings.PathName} could not be read: {refused.Message}";
            names = [AssetAddress.DefaultGroup, .. database.Groups.Where(group => group != AssetAddress.DefaultGroup)];
        }

        IReadOnlyDictionary<string, string> packs = AddressableSettings.PackNames(names);
        IReadOnlyList<(string Path, AssetAddress Address)> files = database.Addresses;
        var counts = files.GroupBy(file => file.Address.Address, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        bool Repeated(string address) => counts.TryGetValue(address, out int count) && count > 1;

        var rows = new Dictionary<string, List<AddressRow>>(StringComparer.Ordinal);
        foreach ((string path, AssetAddress address, bool folder) in database.Entries)
        {
            AddressRow row = folder
                ? new AddressRow(address.Address, path, address.Labels, false)
                {
                    Folder = true,
                    Inside = [.. database.Inside(path).Select(inner => new AddressRow(inner.Address.Address, inner.Path, inner.Address.Labels, Repeated(inner.Address.Address)))],
                }
                : new AddressRow(address.Address, path, address.Labels, Repeated(address.Address));

            if (!rows.TryGetValue(address.Group, out List<AddressRow>? into))
            {
                into = [];
                rows[address.Group] = into;
            }

            into.Add(row);
        }

        return [.. names.Select(name => new AddressGroup(
            name,
            packs[name],
            [.. (rows.TryGetValue(name, out List<AddressRow>? held) ? held : [])
                .OrderBy(row => row.Address, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Path, StringComparer.OrdinalIgnoreCase)])
        {
            AddOn = addOns.Contains(name),
        })];
    }
}
