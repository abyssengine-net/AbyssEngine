using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A text file in the inspector, a <c>.txt</c> or a <c>.md</c>: what it is imported as — nothing, or a
/// license — and, for a license, what it covers, the license's name and where what it covers comes
/// from, written into its sidecar by Apply; and its text, under them.
/// </summary>
/// <remarks>
/// <para>
/// <b>A license</b> is written by every build into the third-party notices beside the game
/// (<see cref="ThirdPartyNotices.FromAssets"/>), under what it covers: the folder it is in until
/// something else is typed, so a font's <c>OFL.txt</c> beside it covers the font's folder.
/// </para>
/// <para>
/// A fresh one per selection, as every inspected file is, so a change made and not applied goes no
/// further than the file it was made on.
/// </para>
/// </remarks>
public sealed class TextFileViewModel : InspectedFileViewModel, IImportSettings
{
    private readonly AssetDatabase _database;
    private readonly string _asset;
    private TextImport _saved;
    private TextImportAs _as;
    private string _covers = string.Empty;
    private string _license = string.Empty;
    private string _url = string.Empty;
    private string _note = string.Empty;

    /// <summary>Shows what a text file's sidecar says of it, and its text.</summary>
    /// <param name="database">The project's database, which keeps the sidecar.</param>
    /// <param name="path">The file, as the Project panel names it.</param>
    /// <param name="asset">Its path under the asset root.</param>
    /// <param name="onDisk">The whole path to the file.</param>
    /// <param name="open">Opens the file, given its whole path, as a double-click on its row does.</param>
    public TextFileViewModel(AssetDatabase database, string path, string asset, string onDisk, Action<string> open)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(asset);

        _database = database;
        Path = path;
        _asset = asset;
        Text = new ScriptViewModel(path, onDisk, null, open, "text");
        _saved = database.TextImportOf(asset);
        Take(_saved);

        Apply = new RelayCommand(() => Save(), () => Changed);
        Revert = new RelayCommand(Restore, () => Changed);
    }

    /// <summary>What a text file can be imported as, in the order the list offers them.</summary>
    public static IReadOnlyList<TextImportAs> Imports { get; } = [TextImportAs.None, TextImportAs.License];

    /// <inheritdoc/>
    public override string Path { get; }

    /// <summary>The file, by its path under the asset root.</summary>
    public string Asset => _asset;

    /// <inheritdoc/>
    public override string Kind => "Text";

    /// <summary>The file's text.</summary>
    public ScriptViewModel Text { get; }

    /// <summary>What it is imported as, as the controls say.</summary>
    public TextImportAs ImportAs
    {
        get => _as;
        set => Change(ref _as, value);
    }

    /// <summary>Whether it is imported as a license, as the controls say: what shows its license's fields.</summary>
    public bool IsLicense => _as == TextImportAs.License;

    /// <summary>What the license covers, as typed; empty for the folder it is in.</summary>
    public string Covers
    {
        get => _covers;
        set => Change(ref _covers, value);
    }

    /// <summary>What the license covers while nothing is typed: the folder the file is in.</summary>
    public string CoversByDefault => TextImport.Default.CoversFor(_asset);

    /// <summary>The license's name, as typed: an SPDX name, <c>OFL-1.1</c>, or its own.</summary>
    public string License
    {
        get => _license;
        set => Change(ref _license, value);
    }

    /// <summary>Where what it covers comes from, as typed.</summary>
    public string Url
    {
        get => _url;
        set => Change(ref _url, value);
    }

    /// <summary>What the controls say it is imported as: nothing, or a license with what was typed.</summary>
    public TextImport Import => _as == TextImportAs.None
        ? TextImport.Default
        : new TextImport(_as, _covers.Trim(), _license.Trim(), _url.Trim());

    /// <inheritdoc/>
    public bool Present => _database.Located(_asset) is (var root, var inside) && File.Exists(System.IO.Path.Combine(root, inside));

    /// <summary>Whether the controls differ from what the sidecar says.</summary>
    public bool Changed => Import != _saved;

    /// <summary>What happened: one line under the controls.</summary>
    public string Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    /// <summary>The identity the file carries, or empty if it has none.</summary>
    public string Identity => _database.IdOf(_asset) is { Known: true } id ? id.ToString() : string.Empty;

    /// <summary>Writes what the controls say into the sidecar.</summary>
    public RelayCommand Apply { get; }

    /// <summary>Puts the controls back to what the sidecar says.</summary>
    public RelayCommand Revert { get; }

    /// <summary>What a text file is imported as, as the list names it.</summary>
    public static string NameOf(TextImportAs import) => import == TextImportAs.License ? "License" : "None";

    /// <summary>Writes what the controls say; false where the sidecar could not be written, which the note says.</summary>
    public bool Save()
    {
        TextImport wanted = Import;
        if (!_database.SetTextImport(_asset, wanted))
        {
            Note = _database.Notes.LastOrDefault() ?? "could not be written";
            return false;
        }

        _saved = wanted;
        Take(wanted);
        Notify(nameof(Covers));
        Notify(nameof(License));
        Notify(nameof(Url));
        Note = string.Empty;
        Touched();
        return true;
    }

    private void Take(TextImport import)
    {
        _as = import.As;
        _covers = import.Covers;
        _license = import.License;
        _url = import.Url;
    }

    private void Restore()
    {
        Take(_saved);
        Notify(nameof(ImportAs));
        Notify(nameof(Covers));
        Notify(nameof(License));
        Notify(nameof(Url));
        Note = string.Empty;
        Touched();
    }

    private void Change<T>(ref T field, T value)
    {
        if (Set(ref field, value))
        {
            Touched();
        }
    }

    private void Touched()
    {
        Notify(nameof(Changed));
        Notify(nameof(IsLicense));
        Apply.Revalidate();
        Revert.Revalidate();
    }
}
