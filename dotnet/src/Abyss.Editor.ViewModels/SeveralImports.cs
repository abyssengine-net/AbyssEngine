namespace Abyss.Editor.ViewModels;

/// <summary>
/// Several files of one kind edited at once in the Inspector, each by its own view model, the first
/// read: their settings written down and put back together.
/// </summary>
public abstract class SeveralImports : InspectedFileViewModel
{
    private string _note = string.Empty;

    /// <summary>Edits <paramref name="files"/> together, each one that <paramref name="ofKind"/> says is of the kind.</summary>
    /// <param name="files">The files picked, the first read.</param>
    /// <param name="ofKind">Whether a file is of the kind edited.</param>
    /// <param name="refused">What is said where there are fewer than two, or one is not of the kind.</param>
    /// <exception cref="ArgumentException">Fewer than two, or one that is not of the kind.</exception>
    private protected SeveralImports(IReadOnlyList<ImportViewModel> files, Func<ImportViewModel, bool> ofKind, string refused)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count < 2 || files.Any(file => !ofKind(file)))
        {
            throw new ArgumentException(refused, nameof(files));
        }

        Files = files;
        Apply = new RelayCommand(() => Save(), () => Changed);
        Revert = new RelayCommand(Restore, () => Changed);
    }

    /// <summary>Each file's own view model, the first read.</summary>
    public IReadOnlyList<ImportViewModel> Files { get; }

    /// <summary>The first file's, as the settings read it.</summary>
    public override string Path => Files[0].Path;

    /// <summary>How many files are edited.</summary>
    public int Count => Files.Count;

    /// <summary>The files' names, as the Project panel shows them, the first <paramref name="most"/> and how many more.</summary>
    public string NamesShown(int most = 6)
    {
        IEnumerable<string> names = Files.Take(most).Select(file => file.ShownName);
        int more = Files.Count - most;
        return more > 0 ? $"{string.Join(", ", names)} and {more} more" : string.Join(", ", names);
    }

    /// <summary>Whether every file is there.</summary>
    public bool Present => Files.All(file => file.Present);

    /// <summary>Whether any file's settings changed and are not written yet.</summary>
    public bool Changed => Files.Any(file => file.Changed);

    /// <summary>Writes every file's changed settings down; see <see cref="Save"/>.</summary>
    public RelayCommand Apply { get; }

    /// <summary>Puts every file's controls back; see <see cref="Restore"/>.</summary>
    public RelayCommand Revert { get; }

    /// <summary>What the last Apply, Revert or edit left to say, or empty.</summary>
    public string Note
    {
        get => _note;
        protected set => Set(ref _note, value);
    }

    /// <summary>Whether any of them is importing now.</summary>
    public bool Importing => Files.Any(file => file.Importing);

    /// <summary>Has each file's view model look at its import, as the inspector does a frame at a time.</summary>
    public void Poll()
    {
        foreach (ImportViewModel file in Files)
        {
            file.Poll();
        }
    }

    /// <summary>Writes down every file's settings that changed. The same thing Apply does.</summary>
    /// <returns>How many were written.</returns>
    public int Save()
    {
        List<ImportViewModel> changed = [.. Files.Where(file => file.Changed)];
        List<ImportViewModel> written = [.. changed.Where(file => file.Save())];

        // Why one was not written, where one was not; applied, Apply and Revert gray say it.
        Note = changed.Except(written).FirstOrDefault() is { } failed
            ? $"{written.Count} of {changed.Count} written; {failed.Note}"
            : string.Empty;

        Refresh();
        return written.Count;
    }

    /// <summary>Puts every file's controls back to what its file says. The same thing Revert does.</summary>
    public void Restore()
    {
        foreach (ImportViewModel file in Files)
        {
            file.Restore();
        }

        Note = string.Empty;
        Refresh();
    }

    /// <summary>Whether the files differ in what <paramref name="read"/> reads of each.</summary>
    protected bool Differ<T>(Func<ImportViewModel, T> read)
    {
        T first = read(Files[0]);
        return Files.Skip(1).Any(file => !EqualityComparer<T>.Default.Equals(read(file), first));
    }

    /// <summary>Makes <paramref name="edit"/> to every file.</summary>
    protected void Each(Action<ImportViewModel> edit)
    {
        foreach (ImportViewModel file in Files)
        {
            edit(file);
        }

        Note = string.Empty;
        Refresh();
    }

    /// <summary>Says every value may have changed.</summary>
    protected void Refresh()
    {
        Notify(string.Empty);
    }
}
