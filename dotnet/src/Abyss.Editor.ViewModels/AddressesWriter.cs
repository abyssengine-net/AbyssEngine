using System.Text;
using Abyss.SourceGenerators;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Keeps a game's keys - <c>Addresses</c>, <c>Labels</c>, <c>Shaders</c> - written to its
/// <c>obj/abyss/Addresses.g.cs</c> while the editor has it open, from its sidecars, shaders and localized
/// assets as they are now: as the editor opens it, and again a moment after any of them is made,
/// changed, renamed or deleted. Written only where it would say something else.
/// </summary>
/// <remarks>
/// <b>Why the editor writes them</b>: a code editor reads a file of the project's as it changes, where
/// it may run the engine's source generator only as the project is saved or built - Visual Studio's
/// Balanced mode, its default. The game's build writes the same text before it compiles the file in
/// place of the generator's keys (<c>dotnet/build/AbyssWriteAddresses.cs</c>), both from
/// <see cref="AddressesSource"/>.
/// </remarks>
public sealed class AddressesWriter : IDisposable
{
    /// <summary>How long after the last change it is written: long enough for an Apply's several files to be one write.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);

    /// <summary>How many writes in a row may be refused, a <see cref="Settle"/> apart, before the log says so and the next change is waited for.</summary>
    private const int Retries = 10;

    private readonly string _assets;
    private readonly string _shaders;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly Timer _timer;
    private readonly object _writing = new();
    private string _namespace;
    private bool _disposed;

    /// <summary>How many writes in a row were refused; held under the lock on <see cref="_writing"/>.</summary>
    private int _refused;

    /// <summary>Writes the keys of the game at <paramref name="game"/> now, and as its files change.</summary>
    /// <param name="game">The game's folder, where its project is.</param>
    /// <param name="assets">Its assets' folder.</param>
    /// <param name="shaders">Its shaders' folder.</param>
    /// <param name="ns">The namespace its keys are in: its project's <c>RootNamespace</c>.</param>
    public AddressesWriter(string game, string assets, string shaders, string ns)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);
        ArgumentException.ThrowIfNullOrEmpty(assets);
        ArgumentException.ThrowIfNullOrEmpty(shaders);
        ArgumentException.ThrowIfNullOrEmpty(ns);
        File = Path.Combine(game, "obj", "abyss", AddressesSource.FileName);
        _assets = assets;
        _shaders = shaders;
        _namespace = ns;
        _timer = new Timer(_ => Write(), null, Timeout.Infinite, Timeout.Infinite);

        foreach (string folder in (string[])[_assets, _shaders])
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Filters.Add("*" + Abyss.Core.AssetDatabase.Sidecar);
            watcher.Filters.Add("*" + Localized);

            // A data asset made says its kind, which its key is typed by.
            watcher.Filters.Add("*" + Abyss.Core.DataAssetFile.Extension);

            // A shader saved says again what values and textures it takes, which its key carries.
            foreach (string shader in Shaders)
            {
                watcher.Filters.Add("*" + shader);
            }

            watcher.Changed += (_, _) => Soon();
            watcher.Created += (_, _) => Soon();
            watcher.Deleted += (_, _) => Soon();
            watcher.Renamed += (_, _) => Soon();
            watcher.Error += (_, _) => Soon();
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }

        // A folder renamed or deleted takes its sidecars with it, which no filter of theirs hears.
        foreach (FileSystemWatcher watcher in _watchers.ToList())
        {
            var folders = new FileSystemWatcher(watcher.Path)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.DirectoryName,
            };
            folders.Deleted += (_, _) => Soon();
            folders.Renamed += (_, _) => Soon();
            folders.EnableRaisingEvents = true;
            _watchers.Add(folders);
        }

        Soon(TimeSpan.Zero);
    }

    /// <summary>What a localized asset's file ends in.</summary>
    private const string Localized = ".localized";

    /// <summary>What a shader's file ends in: WESL, or plain WGSL.</summary>
    private static readonly string[] Shaders = [".wesl", ".wgsl"];

    /// <summary>Where it writes them: the game's <c>obj/abyss/Addresses.g.cs</c>.</summary>
    public string File { get; }

    /// <summary>How many times it has written the file, which a test waits on.</summary>
    public int Writes { get; private set; }

    /// <summary>The namespace the keys are in, which a rebuild may change: written again at once when it does.</summary>
    public string Namespace
    {
        get
        {
            lock (_writing)
            {
                return _namespace;
            }
        }

        set
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            lock (_writing)
            {
                if (_namespace == value)
                {
                    return;
                }

                _namespace = value;
            }

            Soon(TimeSpan.Zero);
        }
    }

    /// <summary>Writes them now, where they would say something else; whether the file was written.</summary>
    public bool Write()
    {
        lock (_writing)
        {
            if (_disposed)
            {
                return false;
            }

            string text = AddressesSource.Write(Found(), _assets, _shaders, _namespace, package: false, packageId: null);
            string? partial = null;
            try
            {
                if (System.IO.File.Exists(File) && System.IO.File.ReadAllText(File) == text)
                {
                    _refused = 0;
                    return false;
                }

                // Whole or not at all: a code editor reads it the moment it changes, and the game's
                // build may be writing it too.
                Directory.CreateDirectory(Path.GetDirectoryName(File)!);
                partial = $"{File}.{Guid.NewGuid():N}.tmp";
                System.IO.File.WriteAllText(partial, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                System.IO.File.Move(partial, File, overwrite: true);
            }
            catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
            {
                // Windows refuses to replace a file anyone has open, as a code editor reading it does
                // for a moment.
                Forget(partial);
                if (++_refused < Retries)
                {
                    Soon();
                }
                else
                {
                    _refused = 0;
                    Abyss.Core.Log.Write(Abyss.Core.LogSeverity.Warning, "editor", $"The game's keys could not be written to {File}: {failed.Message}");
                }

                return false;
            }

            _refused = 0;
            Writes++;
            return true;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_writing)
        {
            _disposed = true;
        }

        foreach (FileSystemWatcher watcher in _watchers)
        {
            watcher.Dispose();
        }

        _timer.Dispose();
    }

    /// <summary>
    /// Every sidecar under the assets and the shaders, every shader, and every localized asset and data asset under the assets, by
    /// its path and its text, as the game's project hands them to the generator; a null text for one
    /// that cannot be read, as the generator has it.
    /// </summary>
    private List<(string Path, string? Text)> Found()
    {
        var found = new List<(string Path, string? Text)>();
        void Add(string folder, string pattern)
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories).ToList();
            }
            catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
            {
                return;
            }

            foreach (string file in files)
            {
                string? text;
                try
                {
                    text = System.IO.File.ReadAllText(file);
                }
                catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
                {
                    text = null;
                }

                found.Add((file, text));
            }
        }

        Add(_assets, "*" + Abyss.Core.AssetDatabase.Sidecar);
        Add(_assets, "*" + Localized);
        Add(_assets, "*" + Abyss.Core.DataAssetFile.Extension);
        Add(_shaders, "*" + Abyss.Core.AssetDatabase.Sidecar);
        foreach (string shader in Shaders)
        {
            Add(_shaders, "*" + shader);
        }

        return found;
    }

    /// <summary>Deletes a write's partial file, where it made one.</summary>
    private static void Forget(string? partial)
    {
        if (partial is null)
        {
            return;
        }

        try
        {
            System.IO.File.Delete(partial);
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            // Left in obj, which a clean empties.
        }
    }

    /// <summary>Writes them once the files have stopped changing for a moment.</summary>
    private void Soon(TimeSpan? after = null)
    {
        try
        {
            _timer.Change(after ?? Settle, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Closed meanwhile: nothing to write for.
        }
    }
}
