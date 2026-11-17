using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Whether an asset or a folder is addressable, the address a game loads it by, its labels and its
/// group: the row under the inspector's header for a file a pack holds, and for a folder.
/// </summary>
/// <remarks>
/// <para>
/// <b>Written to the sidecar at once</b>, as each is changed: there is nothing to import again, so
/// no Apply. Ticked, an address is the path, which <see cref="Simplify"/> makes the name; unticked,
/// there is no address and no labels.
/// </para>
/// <para>
/// <b>A folder ticked makes every file inside it addressable</b>, each by the folder's address and
/// its path inside, with the folder's labels and group. A file inside one is shown ticked and is not
/// changed here (<see cref="Through"/>): the folder is.
/// </para>
/// <para>
/// <b>A label is any word a file is given</b>, and the project's labels are the ones its files and
/// folders have: <see cref="AllLabels"/>, which a new one joins by being given. The groups are the
/// project's (<see cref="AddressableSettings"/>), <see cref="AssetAddress.DefaultGroup"/> first.
/// </para>
/// </remarks>
public sealed class AddressViewModel : ObservableObject
{
    private readonly AssetDatabase _database;
    private readonly string _home;
    private string? _problem;

    /// <summary>The address row of the file or folder at <paramref name="path"/>.</summary>
    /// <param name="database">The project's files: each one's sidecar.</param>
    /// <param name="path">The file or folder, under the asset root.</param>
    /// <param name="home">The game's folder, whose groups are listed; empty for none.</param>
    public AddressViewModel(AssetDatabase database, string path, string home = "")
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(home);

        _database = database;
        _home = home;
        Path = path;
        IsFolder = database.FileOf(path) is { } folder && Directory.Exists(folder);
    }

    /// <summary>The file or folder, under the asset root.</summary>
    public string Path { get; }

    /// <summary>Whether it is a folder, which makes what is inside it addressable.</summary>
    public bool IsFolder { get; }

    /// <summary>
    /// The addressable folder it is inside and addressable through, which is where it is changed; null
    /// for one addressable on its own, or not at all.
    /// </summary>
    public string? Through => _database.FolderOf(Path);

    /// <summary>
    /// Whether a game can load it by its address — through its folder, or on its own; ticking gives
    /// it its path as one. Nothing changes for one addressable through its folder.
    /// </summary>
    public bool Addressable
    {
        get => _database.AddressOf(Path) is not null;
        set
        {
            if (value == Addressable || Through is not null)
            {
                return;
            }

            Write(value ? new AssetAddress(Path) : null);
        }
    }

    /// <summary>What a game loads it by: its address, its folder's and its path inside, or its path while it is not addressable.</summary>
    public string Address => _database.AddressOf(Path)?.Address ?? Path;

    /// <summary>
    /// What a game's code loads it by, as the build writes it: <c>Addresses.Scenes.Moons</c>. Null for
    /// a folder, a file that is not addressable or of a kind no key loads, or one whose address
    /// another file has before it.
    /// </summary>
    public string? Key => _database.KeyOf(Path);

    /// <summary>Its labels, in order; none while it is not addressable.</summary>
    public IReadOnlyList<string> Labels => _database.AddressOf(Path)?.Labels ?? [];

    /// <summary>The group it is built into the pack of; <see cref="AssetAddress.DefaultGroup"/> while it is not addressable.</summary>
    public string Group
    {
        get => _database.AddressOf(Path)?.Group ?? AssetAddress.DefaultGroup;
        set
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            if (Through is null && _database.AddressOf(Path) is { } held && held.Group != value)
            {
                Write(held.In(value));
            }
        }
    }

    /// <summary>Every label the project's files and folders have, in order: what the label list offers.</summary>
    public IReadOnlyList<string> AllLabels => _database.Labels;

    /// <summary>Every group of the project, <see cref="AssetAddress.DefaultGroup"/> first: what the group list offers.</summary>
    public IReadOnlyList<string> Groups
    {
        get
        {
            try
            {
                return AddressableSettings.GroupsOf(_home, _database);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                Problem = $"{AddressableSettings.PathName} could not be read: {refused.Message}";
                return [AssetAddress.DefaultGroup, .. _database.Groups.Where(group => group != AssetAddress.DefaultGroup)];
            }
        }
    }

    /// <summary>The files a folder makes addressable, by path and address, in order; none for a file, or a folder unticked.</summary>
    public IReadOnlyList<(string Path, AssetAddress Address)> Inside => IsFolder ? _database.Inside(Path) : [];

    /// <summary>Why the last change was not made — an address with <c>#</c> in it — or null.</summary>
    public string? Problem
    {
        get => _problem;
        private set => Set(ref _problem, value);
    }

    /// <summary>What Simplify would make the address: the name, its folders and extension taken off.</summary>
    public string Simplified => AssetAddress.Simplified(Path);

    /// <summary>Whether Simplify would change anything: it is addressable on its own, and its address is not its name already.</summary>
    public bool CanSimplify => Through is null && Addressable && Address != Simplified;

    /// <summary>
    /// The other files with the same address, which a load does not find while this one, the first by
    /// path, is there — or which find this one first; empty while the address is the file's alone, and
    /// for a folder, which is not loaded.
    /// </summary>
    public IReadOnlyList<string> SharedWith =>
        Addressable && !IsFolder
            ? [.. _database.Addresses.Where(held => held.Address.Address == Address && !held.Path.Equals(Path, StringComparison.OrdinalIgnoreCase)).Select(held => held.Path)]
            : [];

    /// <summary>What the load of the address finds: this file, or another with the same address before it by path.</summary>
    public string? Found => Addressable && !IsFolder ? _database.Addressed(Address) : null;

    /// <summary>
    /// Gives it another address: what is typed, trimmed; nothing typed puts its path back. One that
    /// cannot be used is refused, and <see cref="Problem"/> says why.
    /// </summary>
    /// <returns>Whether the address is what was asked for now.</returns>
    public bool Rename(string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (Through is not null || _database.AddressOf(Path) is not { } held)
        {
            return false;
        }

        string wanted = address.Trim();
        if (wanted.Length == 0)
        {
            wanted = Path;
        }

        if (AssetAddress.Problem(wanted) is string why)
        {
            Problem = $"'{wanted}' was not kept: {why}";
            return false;
        }

        return wanted == held.Address || Write(held.At(wanted));
    }

    /// <summary>Makes the address the name, its folders and extension taken off.</summary>
    public void Simplify() => Rename(Simplified);

    /// <summary>Gives it a label it does not have, or takes away one it does.</summary>
    public void Toggle(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);

        if (Through is not null || _database.AddressOf(Path) is not { } held)
        {
            return;
        }

        Write(held.With(held.Labels.Contains(label, StringComparer.Ordinal)
            ? held.Labels.Where(had => had != label)
            : [.. held.Labels, label]));
    }

    /// <summary>Gives it a label, a new one or one the project has; nothing for nothing typed.</summary>
    /// <returns>Whether it has the label now.</returns>
    public bool AddLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);

        string trimmed = label.Trim();
        if (trimmed.Length == 0 || Through is not null || _database.AddressOf(Path) is not { } held)
        {
            return false;
        }

        return held.Labels.Contains(trimmed, StringComparer.Ordinal) || Write(held.With([.. held.Labels, trimmed]));
    }

    private bool Write(AssetAddress? address)
    {
        if (!_database.SetAddress(Path, address))
        {
            Problem = _database.Notes.Count > 0 ? _database.Notes[^1] : $"{Path}'s sidecar could not be written";
            return false;
        }

        Problem = null;
        Notify(nameof(Addressable));
        Notify(nameof(Address));
        Notify(nameof(Labels));
        Notify(nameof(Group));
        return true;
    }
}

/// <summary>
/// A folder the inspector is showing: its Addressable row, and the files inside it, which ticking it
/// makes addressable.
/// </summary>
public sealed class FolderInspectionViewModel : InspectedFileViewModel
{
    private readonly AssetDatabase _database;

    /// <summary>The folder at <paramref name="path"/>, as the project browser names it, which is <paramref name="asset"/> under the asset root.</summary>
    public FolderInspectionViewModel(AssetDatabase database, string path, string asset, string home)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(asset);

        _database = database;
        Path = path;
        AssetPath = asset;
        Address = new AddressViewModel(database, asset, home);
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <summary>The folder under the asset root.</summary>
    public string AssetPath { get; }

    /// <inheritdoc/>
    public override string Kind => "Folder";

    /// <summary>Every file under the folder, by its path under the asset root, in order.</summary>
    public IReadOnlyList<string> Files =>
        [.. _database.Files.Select(file => file.Path).Where(file => file.StartsWith(AssetPath + "/", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)];
}
