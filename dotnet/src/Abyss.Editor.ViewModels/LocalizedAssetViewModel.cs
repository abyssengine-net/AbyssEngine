using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A localized asset's file, <c>name.localized</c>, in the inspector: its default, and a file for
/// each of the game's other languages, each a slot taking a file of the default's kind; each edit a
/// change to undo, written to the file at once.
/// </summary>
/// <remarks>
/// <para>
/// A row for each of the game's languages but the default, which the default is shown in, and for a
/// language the file names that the game no longer has, so it can be emptied.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class LocalizedAssetViewModel : InspectedFileViewModel
{
    private readonly AssetDatabase _database;
    private readonly Action<Change> _edited;
    private readonly IReadOnlyList<Language> _gameLanguages;

    /// <param name="path">The file, as the Project panel names it.</param>
    /// <param name="asset">The file under the asset root, which its changes name it by.</param>
    /// <param name="text">What it says now.</param>
    /// <param name="languages">The game's languages, its default first; none where it is not localized.</param>
    /// <param name="database">The project's files, which each file is named by its identity in.</param>
    /// <param name="edited">Told each edit, made a change, for the editor to write and keep for an undo.</param>
    public LocalizedAssetViewModel(string path, string asset, string text, IReadOnlyList<Language> languages, AssetDatabase database, Action<Change> edited)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(edited);
        Path = path;
        Asset = asset;
        _gameLanguages = languages;
        _database = database;
        _edited = edited;
        Reread(text);
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <summary>The file under the asset root.</summary>
    public string Asset { get; }

    /// <inheritdoc/>
    public override string Kind => Localized?.Kind is { } kind ? "Localized " + Words.Of(LocalizedAsset.NameOf(kind)) : "Localized Asset";

    /// <summary>What its file says now.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>What its file says, read; null for one that cannot be read, <see cref="Problem"/> saying why.</summary>
    public LocalizedAsset? Localized { get; private set; }

    /// <summary>Why its file cannot be read, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>Why the last file given to a slot was not taken, or null: of another kind than the default, or a localized asset itself.</summary>
    public string? Refused { get; private set; }

    /// <summary>
    /// The languages it has a row for: the game's but its default, then each the file names that the
    /// game does not have.
    /// </summary>
    public IReadOnlyList<Language> Languages
    {
        get
        {
            List<Language> rows = [.. _gameLanguages.Skip(1)];
            if (Localized is { } localized)
            {
                rows.AddRange(localized.Languages.Keys
                    .Where(code => !_gameLanguages.Any(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase)))
                    .Select(Language.Of));
            }

            return rows;
        }
    }

    /// <summary>Whether a language of its rows is not one of the game's.</summary>
    public bool IsGameLanguage(Language language) =>
        _gameLanguages.Any(known => string.Equals(known.Code, language.Code, StringComparison.OrdinalIgnoreCase));

    /// <summary>The file it shows by default, by its path under the assets, where it is now; null for a file that cannot be read.</summary>
    public string? Default => Localized is { } localized ? Where(localized.Default) : null;

    /// <summary>The file a language has of its own, by its path under the assets, where it is now; null for none.</summary>
    public string? FileOf(Language language) =>
        Localized?.Languages.TryGetValue(language.Code, out LocalizedFile file) == true ? Where(file) : null;

    /// <summary>Whether the file a slot names is not in the project.</summary>
    public bool IsMissing(string path) => !_database.IdOf(path).Known;

    /// <summary>Makes <paramref name="path"/> the file it shows by default; one of another kind than the files it has is refused, said in <see cref="Refused"/>.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetDefault(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (Localized is not { } localized)
        {
            return false;
        }

        Refused = Why(path, localized.Languages.Count == 0 ? null : localized.Languages.Values.First().Path);
        if (Refused is not null || string.Equals(Default, path, StringComparison.Ordinal))
        {
            return false;
        }

        return Edit(asset => asset.Default = File(path), $"{Name} default");
    }

    /// <summary>Gives <paramref name="language"/> <paramref name="path"/> as its own file, or none for null, so it shows the default; one of another kind is refused, said in <see cref="Refused"/>.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetFile(Language language, string? path)
    {
        if (Localized is not { } localized)
        {
            return false;
        }

        Refused = path is null ? null : Why(path, localized.Default.Path);
        if (Refused is not null || string.Equals(FileOf(language), path, StringComparison.Ordinal))
        {
            return false;
        }

        return Edit(
            asset =>
            {
                if (path is null)
                {
                    asset.Languages.Remove(language.Code);
                }
                else
                {
                    asset.Languages[language.Code] = File(path);
                }
            },
            $"{Name} {language.EnglishName}");
    }

    /// <summary>
    /// Gives each language with no file of its own the project's file named after the default and the
    /// language's code, of the default's kind - beside it, <c>flag-ru.png</c> or <c>flag.ru.png</c>, or
    /// in a folder of the code's name, <c>ru/flag.png</c> - as one change.
    /// </summary>
    /// <returns>How many languages were given one.</returns>
    public int FindByName()
    {
        if (Localized is not { Kind: { } kind } localized)
        {
            return 0;
        }

        string shown = localized.Default.Path;
        string folder = System.IO.Path.GetDirectoryName(shown)?.Replace('\\', '/') ?? string.Empty;
        string stem = System.IO.Path.GetFileNameWithoutExtension(shown);
        string extension = System.IO.Path.GetExtension(shown);
        string Beside(string name) => folder.Length == 0 ? name : $"{folder}/{name}";

        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Language language in Languages.Where(language => FileOf(language) is null))
        {
            string[] codes = [language.Code, language.Code.Replace('-', '_')];
            List<string> names = [.. codes.SelectMany(code => new[] { Beside($"{stem}-{code}"), Beside($"{stem}.{code}"), Beside($"{stem}_{code}"), Beside($"{code}/{stem}") })];

            // The default's extension first, then any of its kind.
            string? match = _database.Files
                .Select(file => file.Path)
                .Where(path => !LocalizedAsset.Is(path) && LocalizedAsset.KindOf(path) == kind)
                .Where(path => names.Any(name => string.Equals(System.IO.Path.ChangeExtension(path, null), name, StringComparison.OrdinalIgnoreCase)))
                .OrderBy(path => string.Equals(System.IO.Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(path => path, StringComparer.Ordinal)
                .FirstOrDefault();
            if (match is not null)
            {
                found[language.Code] = match;
            }
        }

        if (found.Count == 0)
        {
            return 0;
        }

        Edit(
            asset =>
            {
                foreach ((string code, string path) in found)
                {
                    asset.Languages[code] = File(path);
                }
            },
            $"{Name} files by name");
        return found.Count;
    }

    /// <summary>Reads what its file says again: as it is undone, or written by something else.</summary>
    public void Reread(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        try
        {
            Localized = LocalizedAsset.Parse(text);
            Problem = null;
        }
        catch (FormatException refused)
        {
            Localized = null;
            Problem = refused.Message;
        }

        Notify(nameof(Localized));
    }

    /// <summary>Why a file cannot be one of its files beside <paramref name="other"/>, one it has; null where it can.</summary>
    private string? Why(string path, string? other)
    {
        if (LocalizedAsset.Is(path))
        {
            return $"{System.IO.Path.GetFileName(path)} is a localized asset itself";
        }

        if (LocalizedAsset.KindOf(path) is not { } kind)
        {
            return $"{System.IO.Path.GetFileName(path)} is not an image, a sound or a font";
        }

        return other is not null && LocalizedAsset.KindOf(other) is { } own && own != kind
            ? $"{System.IO.Path.GetFileName(path)} is a {LocalizedAsset.NameOf(kind)}, and this is a localized {LocalizedAsset.NameOf(own)}"
            : null;
    }

    /// <summary>A file by its path and identity.</summary>
    private LocalizedFile File(string path) => new(path, _database.IdOf(path));

    /// <summary>Where a file it names is now, found by its identity.</summary>
    private string Where(LocalizedFile file) => _database.Resolve(file.Id, file.Path) ?? file.Path;

    /// <summary>Changes what it says as <paramref name="edit"/> does, and tells it as a change named <paramref name="what"/>.</summary>
    private bool Edit(Action<LocalizedAsset> edit, string what)
    {
        string before = Text;
        LocalizedAsset changed = LocalizedAsset.Parse(before).Resolved(_database);
        edit(changed);
        string after = changed.ToJson();
        if (after == before)
        {
            return false;
        }

        Reread(after);
        _edited(new LocalizedFileChange(Asset, before, after, what));
        return true;
    }
}
