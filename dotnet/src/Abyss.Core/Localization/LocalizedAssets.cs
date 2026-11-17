using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Which file each localized asset shows (<see cref="LocalizedAsset"/>): chosen here, where the
/// language in use, the packs mounted and the add-ons the editor plays without are known, and told
/// to the engine, which shows it in place under the id it has.
/// </summary>
/// <remarks>
/// <para>
/// A built game's localized assets are the ones its packs hold, each listed in its pack's catalog; a
/// game played from its folders, and the editor, are given the project's
/// (<see cref="UseLocalized"/>). Each is chosen again as the language changes, as a pack is mounted or
/// taken away, and as an add-on is attached or detached as the editor plays the game.
/// </para>
/// <para>
/// A file is there to be shown where a pack mounted holds it, in a built game; as the editor plays
/// the game with its add-ons, a language's file of a localized asset in an add-on group is there once
/// the add-on of that language is attached, as its pack would hold it; and otherwise it is there.
/// </para>
/// </remarks>
public sealed unsafe partial class World
{
    private readonly Lock _localizedLock = new();
    private IReadOnlyList<(string Path, AssetGuid Id, LocalizedAsset Asset)> _localizedGiven = [];
    private readonly Dictionary<string, string> _localizedShown = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Uses the project's localized assets, each by its path and identity: what the editor does, and a
    /// game played from its folders; a built game reads its packs'. Each is shown in the file its
    /// language is, at once; one no longer given shows its default.
    /// </summary>
    public void UseLocalized(IReadOnlyList<(string Path, AssetGuid Id, LocalizedAsset Asset)> assets)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ThrowIfDisposed();
        lock (_localizedLock)
        {
            _localizedGiven = [.. assets];
        }

        Relocalize();
    }

    /// <summary>The file the localized asset at <paramref name="path"/> shows now; null where none is known by it.</summary>
    public string? LocalizedFileOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        lock (_localizedLock)
        {
            return _localizedShown.GetValueOrDefault(path);
        }
    }

    /// <summary>Chooses again the file each localized asset shows, and tells the engine of each that changed.</summary>
    internal void Relocalize()
    {
        if (_handle == 0)
        {
            return;
        }

        // The language first, outside the locks, as it takes the localization's.
        string? language = null;
        string? defaulted = null;
        if (_localization is { Enabled: true } localization)
        {
            language = localization.Language.Code;
            defaulted = localization.Default.Code;
        }

        lock (_localizedLock)
        {
            var known = new Dictionary<string, (AssetGuid Id, LocalizedAsset Asset)>(StringComparer.OrdinalIgnoreCase);
            foreach ((string path, AssetGuid id, LocalizedAsset asset) in _localizedGiven)
            {
                known[path] = (id, asset);
            }

            foreach ((string path, AssetGuid id, LocalizedAsset asset) in PackedLocalized())
            {
                known[path] = (id, asset);
            }

            var told = new List<(string Path, string? File)>();
            foreach ((string path, (AssetGuid id, LocalizedAsset asset)) in known)
            {
                string file = asset.FileFor(language, defaulted, shown => Shown(id, asset, shown, defaulted));
                if (!_localizedShown.TryGetValue(path, out string? was) || !string.Equals(was, file, StringComparison.Ordinal))
                {
                    _localizedShown[path] = file;
                    told.Add((path, file));
                }
            }

            foreach (string gone in _localizedShown.Keys.Where(path => !known.ContainsKey(path)).ToList())
            {
                _localizedShown.Remove(gone);
                told.Add((gone, null));
            }

            foreach ((string path, string? file) in told)
            {
                try
                {
                    lock (_assets)
                    {
                        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_localized_use(_handle, path, file), nameof(AbyssFfi.abyss_localized_use));
                    }
                }
                catch (AbyssException refused)
                {
                    Log.Write(LogSeverity.Warning, "localization", $"{path} could not show {file ?? "its default"}: {refused.Message}");
                }
            }
        }
    }

    /// <summary>Whether a localized asset's file is there to be shown; see the remarks on this part of the class.</summary>
    private bool Shown(AssetGuid id, LocalizedAsset asset, string file, string? defaulted)
    {
        if (_packs.Count > 0)
        {
            return Packed(file) is not null;
        }

        if (!Simulating || !id.Known || _localization is not { Enabled: true } localization)
        {
            return true;
        }

        // A language's pack holds the file that language is shown in.
        foreach (Language language in localization.Languages)
        {
            if (!HidesStrings(id, language.Code) && string.Equals(asset.FileFor(language.Code, defaulted, _ => true), file, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return !localization.Languages.Any(language => HidesStrings(id, language.Code));
    }

    /// <summary>The localized assets the packs mounted hold, as their catalogs list them, a pack mounted later over one before.</summary>
    private List<(string Path, AssetGuid Id, LocalizedAsset Asset)> PackedLocalized()
    {
        List<(string, AssetGuid, LocalizedAsset)> found = [];
        for (int at = 0; at < _packs.Count && at < _catalogs.Count; at++)
        {
            foreach (CatalogEntry entry in _catalogs[at].Entries.Where(entry => LocalizedAsset.Is(entry.Path)))
            {
                if (_packs[at].Find(entry.Path).Kind != PackEntryKind.Localized || _packs[at].Read(entry.Path) is not { } bytes)
                {
                    continue;
                }

                try
                {
                    found.Add((entry.Path, entry.Id, LocalizedAsset.Parse(System.Text.Encoding.UTF8.GetString(bytes))));
                }
                catch (FormatException refused)
                {
                    Log.Write(LogSeverity.Warning, "localization", $"{entry.Path} in {_packs[at].Path} cannot be read: {refused.Message}");
                }
            }
        }

        return found;
    }
}
