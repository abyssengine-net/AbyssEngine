using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.App;

/// <summary>
/// A game's scripts loaded into the editor, rebuilt and reloaded when they change.
/// </summary>
/// <remarks>
/// <para>
/// A change to the game's C# marks the scripts stale, and they are built when the person comes back
/// to the editor (one of its windows taking the keyboard), not on every save, which would build a
/// half-written file; Ctrl+R builds them at any time.
/// </para>
/// <para>
/// The build runs on its own thread while the editor goes on, and its output is loaded on the engine
/// thread between frames, never during play, since what Stop restores was kept against the
/// components as they were at Play. A failed build loads nothing and the old scripts stay.
/// </para>
/// <para>
/// Loading keeps what the scripts held: each component the new build declares is registered again,
/// and every entity's value of the old one moves onto it by field name
/// (<see cref="World.MoveComponent"/>). A renamed component names its old name
/// (<see cref="FormerlySerializedAsAttribute"/>), and values under that name move onto it
/// (<see cref="Pair"/>). A component the new build lacks stays on its entities with its values and
/// is reported (<see cref="World.KeepMissing(ComponentId)"/>), and moves back once a component of its
/// name is declared again, in this build or a later one.
/// </para>
/// <para>
/// Every Play reloads the same build afresh (<see cref="LoadAgain"/>), so a game's static fields start
/// each play as in a standalone game, not as the last play left them; its types take over the old
/// load's registrations, so nothing is registered again.
/// </para>
/// <para>
/// Only the C# half reloads. A process runs the engine library it loaded first (the game's, with its
/// Rust plugins), and a library cannot be soundly loaded twice into one process (see
/// <c>abyss_core::game</c>), so a build whose native library changed says the Rust half loads at the
/// editor's next start.
/// </para>
/// </remarks>
internal sealed class GameScripts : IDisposable
{
    private readonly GameProject _game;

    /// <summary>
    /// The settings files, without <c>.json</c>, whose lists make keys the code names: read on the thread
    /// that watches the game's files, as a set replaced whole. The editor's to set; none until it does.
    /// </summary>
    public Func<IReadOnlySet<string>> KeyedSettings { get; set; } = static () => new HashSet<string>();
    private readonly FileSystemWatcher? _watcher;
    private readonly string? _library;

    private Task<GameBuild>? _building;
    private volatile bool _stale;

    /// <summary>The fresh load <see cref="ReadAgain"/> read, the game's and its packages', until <see cref="TakeAgain"/> takes it.</summary>
    private (Assembly Code, IReadOnlyList<Assembly> Packages)? _fresh;

    /// <summary>
    /// Each script as the last build found it, by its whole path: when it was written, and how long
    /// it was; see <see cref="Touched"/>.
    /// </summary>
    private volatile IReadOnlyDictionary<string, (DateTime Written, long Length)> _read =
        new Dictionary<string, (DateTime Written, long Length)>();

    /// <summary>
    /// What each sidecar gave the keys the last build wrote, by its whole path, for the sidecars that
    /// give one; see <see cref="KeysOf"/>.
    /// </summary>
    private volatile IReadOnlyDictionary<string, string> _keyed = new Dictionary<string, string>();

    private GameScripts(GameProject game, string? library, Assembly? code, IReadOnlyList<Assembly> packages, IReadOnlyList<(string Name, ComponentId Id)> components, string? built)
    {
        _game = game;
        _library = library;
        Code = code;
        Packages = packages;
        Built = built;
        Components = components;
        Documented = GameAssembly.Documented(code, packages);

        try
        {
            _watcher = new FileSystemWatcher(game.Folder)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };

            _watcher.Changed += Touched;
            _watcher.Created += Touched;
            _watcher.Deleted += Touched;
            _watcher.Renamed += Touched;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception error) when (error is IOException or ArgumentException or PlatformNotSupportedException)
        {
            // Without a watcher the scripts are built when asked, with Ctrl+R, and not by themselves.
            _watcher?.Dispose();
            _watcher = null;
        }
    }

    /// <summary>The game's assembly as it is loaded now, or null while none has built.</summary>
    public Assembly? Code { get; private set; }

    /// <summary>Its packages' assemblies as they are loaded now, each after the packages it needs; see <see cref="GameAssembly.PackagesOf"/>.</summary>
    public IReadOnlyList<Assembly> Packages { get; private set; }

    /// <summary>Where the loaded assembly was built to, which what it references is beside; null while none has built.</summary>
    public string? Built { get; private set; }

    /// <summary>The components the loaded assemblies declare, the packages' and the game's, by name, as this world registered them.</summary>
    public IReadOnlyList<(string Name, ComponentId Id)> Components { get; private set; }

    /// <summary>What declares each of <see cref="Components"/>, by its name: its type and the page it names; see <see cref="GameAssembly.Documented"/>.</summary>
    public IReadOnlyDictionary<string, (string Type, string? Page)> Documented { get; private set; }

    /// <summary>Whether the game's C# has changed since it was last built.</summary>
    public bool Stale => _stale;

    /// <summary>Whether a build is running.</summary>
    public bool Building => _building is not null;

    /// <summary>What the game is called.</summary>
    public string Name => _game.Name;

    /// <summary>
    /// Takes what the editor built as it started: loads the game's assembly, if it built, and
    /// registers the components it declares.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="built">What building it made, or null if it could not be built.</param>
    /// <param name="library">The native library the engine loaded, if it was the game's.</param>
    /// <param name="world">The editor's world, before any scene is opened.</param>
    /// <param name="notes">What did not go as it should.</param>
    public static GameScripts Open(GameProject game, GameBuild? built, string? library, World world, ICollection<string> notes)
    {
        Assembly? code = null;
        IReadOnlyList<Assembly> packages = [];
        IReadOnlyList<(string Name, ComponentId Id)> components = [];

        if (built is { Built: true, Assembly: { } path })
        {
            try
            {
                code = GameAssembly.Read(path);
                packages = GameAssembly.PackagesOf(code, notes);
                components = GameAssembly.RegisterAll(code, packages, world, notes);
            }
            catch (Exception error) when (error is IOException or BadImageFormatException or FileLoadException)
            {
                notes.Add($"{game.Name}'s assembly could not be loaded: {error.Message}");
                code = null;
                packages = [];
            }
        }

        return new GameScripts(game, library is null ? null : GameLibrary.Identity(library), code, packages, components, code is null ? null : built?.Assembly);
    }

    /// <summary>Starts building the game's scripts, unless a build is running already.</summary>
    /// <returns>Whether one started.</returns>
    public bool Refresh()
    {
        if (_building is not null)
        {
            return false;
        }

        Begin();
        _building = Task.Run(_game.Build);
        return true;
    }

    /// <summary>
    /// Takes the scripts as a build about to start will find them: not stale, and each as it is now;
    /// see <see cref="Touched"/>.
    /// </summary>
    /// <remarks>
    /// Before the build rather than after it, so a change made while it runs marks the scripts stale
    /// again and is built next.
    /// </remarks>
    internal void Begin()
    {
        _read = Scripts();
        _keyed = Keyed();
        _stale = false;
    }

    /// <summary>The build that finished since the last time this was asked, once; null while none has.</summary>
    public GameBuild? Finished()
    {
        if (_building is not { IsCompleted: true } done)
        {
            return null;
        }

        _building = null;

        return done.Status == TaskStatus.RanToCompletion
            ? done.Result
            : new GameBuild(null, null, [$"the .NET SDK could not be run: {done.Exception?.InnerException?.Message}"], TimeSpan.Zero);
    }

    /// <summary>
    /// Loads what a build made in place of what is loaded, moving every value of the game's
    /// components onto the components as they are now declared.
    /// </summary>
    /// <remarks>
    /// Between frames and while the game is not playing, and with no schedule holding anything of
    /// the old assembly's: its systems are the caller's to take away first.
    /// </remarks>
    /// <param name="world">The editor's world.</param>
    /// <param name="built">A build that built.</param>
    /// <returns>What moved, what is gone, and what else there is to say.</returns>
    public GameReload Reload(World world, GameBuild built)
    {
        ArgumentNullException.ThrowIfNull(built);

        List<string> notes = [];
        Assembly code;
        IReadOnlyList<Assembly> packages;
        IReadOnlyList<(string Name, ComponentId Id)> components;

        try
        {
            code = GameAssembly.Read(built.Assembly!);
            packages = GameAssembly.PackagesOf(code, notes);
            components = GameAssembly.RegisterAll(code, packages, world, notes);
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or FileLoadException)
        {
            notes.Add($"{_game.Name}'s rebuilt assembly could not be loaded, so what was loaded stays: {error.Message}");
            return new GameReload(false, [], [], notes, [], RustChanged(built));
        }

        List<string> told = [];
        (List<ComponentMove> moves, List<ComponentId> kept) = Carry(world, _game.Name, Components, components, notes, told);

        // The old game and its packages, one context, let go of together.
        foreach (Assembly package in Packages)
        {
            world.ForgetTypesFrom(package);
        }

        if (Code is { } old)
        {
            world.ForgetTypesFrom(old);
            (AssemblyLoadContext.GetLoadContext(old) as GameAssembly)?.Unload();
        }

        Code = code;
        Packages = packages;
        Built = built.Assembly;
        Components = components;
        Documented = GameAssembly.Documented(code, packages);

        return new GameReload(true, moves, kept, notes, told, RustChanged(built));
    }

    /// <summary>
    /// Reloads the loaded build afresh for a Play: its and its packages' static fields start as in a
    /// standalone game, and everything their types registered is handed to the same types of the new load
    /// (<see cref="World.AdoptTypes"/>), so nothing is registered again and no value moves.
    /// </summary>
    /// <remarks>
    /// Call between frames, while the game is not playing, with no schedule holding anything of the old
    /// load: the caller removes its systems and rebuilds them from the new one.
    /// </remarks>
    /// <param name="world">The editor's world.</param>
    /// <param name="notes">What went wrong, when nothing was reloaded.</param>
    /// <returns>
    /// Whether it was reloaded: not when nothing is loaded, or when the build on disk is no longer the
    /// loaded one (a rebuild, which loads in its place when it finishes); nothing changes then.
    /// </returns>
    public bool LoadAgain(World world, ICollection<string> notes)
    {
        if (!ReadAgain(notes))
        {
            return false;
        }

        TakeAgain(world, notes);
        return true;
    }

    /// <summary>
    /// Reads the loaded build afresh for a Play, changing nothing in the world: the first half of
    /// <see cref="LoadAgain"/>, so the caller can let go of what holds the old load before
    /// <see cref="TakeAgain"/> takes the fresh one.
    /// </summary>
    /// <param name="notes">What went wrong, when nothing was read.</param>
    /// <returns>Whether there is a fresh load to take: not when nothing is loaded, or when the build on disk is no longer the loaded one.</returns>
    public bool ReadAgain(ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        LetGoOfFresh();

        if (Code is not { } old || Built is not { } path)
        {
            return false;
        }

        Assembly code;
        IReadOnlyList<Assembly> packages;
        List<string> loading = [];
        try
        {
            code = GameAssembly.Read(path);
            packages = GameAssembly.PackagesOf(code, loading);
        }
        catch (Exception error) when (error is IOException or BadImageFormatException or FileLoadException)
        {
            notes.Add($"{_game.Name}'s scripts could not be loaded again, so it plays with what its last play left in them: {error.Message}");
            return false;
        }

        // The same build, the game's and each package's, or the fresh load is let go of unused.
        Assembly[] was = [old, .. Packages];
        Assembly[] now = [code, .. packages];
        if (loading.Count > 0 || was.Length != now.Length || was.Zip(now).Any(pair => pair.First.ManifestModule.ModuleVersionId != pair.Second.ManifestModule.ModuleVersionId))
        {
            (AssemblyLoadContext.GetLoadContext(code) as GameAssembly)?.Unload();
            return false;
        }

        _fresh = (code, packages);
        return true;
    }

    /// <summary>
    /// Takes what <see cref="ReadAgain"/> read in place of the loaded build: everything the old types registered
    /// handed to the same types of the fresh load, its documents' classes registered, and the old load unloaded.
    /// </summary>
    /// <remarks>
    /// Call between frames, while the game is not playing, with nothing holding anything of the old load: the
    /// caller has stopped the schedules built from it and ended the game (<see cref="World.EndGame"/>).
    /// </remarks>
    /// <param name="world">The editor's world.</param>
    /// <param name="notes">What did not go as it should: a document's class that could not be registered.</param>
    /// <exception cref="InvalidOperationException">Nothing was read again to take.</exception>
    public void TakeAgain(World world, ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(notes);
        if (_fresh is not (Assembly code, IReadOnlyList<Assembly> packages) || Code is not { } old)
        {
            throw new InvalidOperationException("Nothing was read again to take: ReadAgain first.");
        }

        _fresh = null;
        Assembly[] was = [old, .. Packages];
        Assembly[] now = [code, .. packages];
        foreach ((Assembly first, Assembly second) in was.Zip(now))
        {
            world.AdoptTypes(first, type => GameAssembly.TwinOf(type, first, second));
        }

        // Its documents' classes the new load's, which lets go of the old ones'.
        foreach (Assembly assembly in now)
        {
            GameAssembly.RegisterUi(assembly, world, notes);
        }

        (AssemblyLoadContext.GetLoadContext(old) as GameAssembly)?.Unload();
        Code = code;
        Packages = packages;
    }

    /// <summary>Unloads a fresh load read and never taken.</summary>
    private void LetGoOfFresh()
    {
        if (_fresh is (Assembly code, _))
        {
            (AssemblyLoadContext.GetLoadContext(code) as GameAssembly)?.Unload();
            _fresh = null;
        }
    }

    /// <summary>
    /// Moves the game's component values onto the components a rebuilt game declares, and keeps the values
    /// of any component it no longer declares where they are.
    /// </summary>
    /// <remarks>
    /// It covers what the last build declared and what an earlier build declared that no build has since:
    /// a component kept missing (<see cref="World.KeepMissing(ComponentId)"/>) moves back onto one declared
    /// by its name, or claiming its name, however many builds it waited through. A component the new build
    /// lacks stays on its entities with its values; it is reported once when it goes, not at every build
    /// it stays gone, and again when it returns.
    /// </remarks>
    /// <param name="world">The editor's world, with both builds' components registered.</param>
    /// <param name="game">The game's name, for the notes.</param>
    /// <param name="was">What the last build declared, by name.</param>
    /// <param name="now">What the new build declares, by name.</param>
    /// <param name="notes">Where lost values, or values kept for a missing component, are reported as warnings.</param>
    /// <param name="told">Where a component returning with its values is reported, not as a warning.</param>
    /// <returns>Each move made, and each component that went missing in this build.</returns>
    internal static (List<ComponentMove> Moves, List<ComponentId> Kept) Carry(
        World world,
        string game,
        IReadOnlyList<(string Name, ComponentId Id)> was,
        IReadOnlyList<(string Name, ComponentId Id)> now,
        List<string> notes,
        List<string> told)
    {
        List<ComponentMove> moves = [];
        List<ComponentId> kept = [];

        foreach ((string name, ComponentId old, ComponentId? id, string? why) in Pair(world, [.. was, .. world.Missing], now))
        {
            if (id is ComponentId to)
            {
                bool back = world.IsMissing(old);
                ComponentMove move = world.MoveComponent(old, to);
                moves.Add(move);

                if (back)
                {
                    told.Add(move.Entities == 0
                        ? $"'{name}' is in {game} again."
                        : $"'{name}' is in {game} again, with what it held on {Entities(move.Entities)}.");
                }

                foreach (string field in move.Dropped)
                {
                    notes.Add(move.Entities == 0
                        ? $"'{name}.{field}' is not in {game} any more."
                        : $"'{name}.{field}' is not in {game} any more, so what it held on {Entities(move.Entities)} is gone.");
                }

                continue;
            }

            if (world.IsMissing(old))
            {
                continue;
            }

            int carrying = world.KeepMissing(old);
            kept.Add(old);
            string missing = why ?? $"'{name}' is not in {game} any more";
            notes.Add(carrying == 0
                ? $"{missing}."
                : $"{missing}: what it holds on {Entities(carrying)} is kept until it is back.");
        }

        return (moves, kept);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        LetGoOfFresh();
        _watcher?.Dispose();
    }

    /// <summary>
    /// Which new component each of the old build's components becomes: the one with its name, else the one
    /// that claims that name as a former name, or none, with why not.
    /// </summary>
    /// <remarks>
    /// A renamed component names its old name with <see cref="FormerlySerializedAsAttribute"/>, and the
    /// old component's values move onto it, as a renamed field's do, by the same rule: a name the new
    /// build still has goes to that component first, and a former name is used only when the name is gone,
    /// and only for a component nothing moved onto by its own name. When two new components claim the
    /// name, nothing says which was meant, so the old component is kept missing and the reason given.
    /// </remarks>
    /// <param name="world">The editor's world, with both builds' components registered.</param>
    /// <param name="was">The old build's components, by name.</param>
    /// <param name="now">The new build's.</param>
    /// <returns>Each old component, in order, with the new one it becomes or why there is none.</returns>
    internal static List<(string Name, ComponentId Was, ComponentId? Now, string? Why)> Pair(
        World world,
        IReadOnlyList<(string Name, ComponentId Id)> was,
        IReadOnlyList<(string Name, ComponentId Id)> now)
    {
        Dictionary<string, ComponentId> named = now.ToDictionary(found => found.Name, found => found.Id, StringComparer.Ordinal);
        HashSet<ComponentId> taken = [.. was.Where(old => named.ContainsKey(old.Name)).Select(old => named[old.Name])];
        HashSet<ComponentId> declared = [.. now.Select(found => found.Id)];

        var paired = new List<(string Name, ComponentId Was, ComponentId? Now, string? Why)>(was.Count);

        foreach ((string name, ComponentId id) in was)
        {
            if (named.TryGetValue(name, out ComponentId same))
            {
                paired.Add((name, id, same, null));
                continue;
            }

            ComponentId[] claims = [.. world.ComponentsFormerlyNamed(name).Where(declared.Contains)];
            ComponentId[] free = [.. claims.Where(claim => !taken.Contains(claim))];

            if (free.Length == 1)
            {
                taken.Add(free[0]);
                paired.Add((name, id, free[0], null));
                continue;
            }

            paired.Add((name, id, null, claims.Length > 1
                ? $"'{name}' is what {string.Join(" and ", claims.Select(claim => $"'{world.NameOf(claim)}'"))} each say they were called"
                : null));
        }

        return paired;
    }

    /// <summary>Whether a build's native library is not the one the engine loaded.</summary>
    private bool RustChanged(GameBuild built) =>
        built.Library is { } library && File.Exists(library) && GameLibrary.Identity(library) != _library;

    private static string Entities(int count) => count == 1 ? "the one entity" : $"the {count:N0} entities";

    /// <summary>Marks the scripts stale when one of the game's C# files, or its project, changes.</summary>
    /// <remarks>
    /// <para>
    /// Runs on the watcher's own thread, so it only sets the flag. Build output (<c>bin</c>, <c>obj</c>) is
    /// not a script change, or every build would trigger the next.
    /// </para>
    /// <para>
    /// Nor is a write the build already read. The watcher reports a moment late, so a file written just
    /// before a build started can be reported after it, marking the scripts stale for a change the build
    /// has: the editor's own component rename writes its files and builds at once, and so does Ctrl+R
    /// straight after a save. So a written or created file that matches what the build saw (same write
    /// time and length) is ignored. A rename or delete always marks them, since nothing is left to
    /// compare.
    /// </para>
    /// </remarks>
    internal void Touched(object? sender, FileSystemEventArgs changed)
    {
        // A folder written to is one a file came or went in, which is said of the file itself.
        if (changed.ChangeType == WatcherChangeTypes.Changed && Directory.Exists(changed.FullPath))
        {
            return;
        }

        if (!IsScript(changed.FullPath) && !(changed is RenamedEventArgs renamed && IsScript(renamed.OldFullPath)))
        {
            // A sidecar the keys are written from, changed in what they are: ticked or unticked
            // Addressable, readdressed, labeled, a model's clips or meshes named again, a shader
            // made or gone. How it is imported is no key's, and builds nothing.
            if (KeyChanged(changed.FullPath) || (changed is RenamedEventArgs moved && KeyChanged(moved.OldFullPath)))
            {
                _stale = true;
            }

            return;
        }

        if (changed.ChangeType is WatcherChangeTypes.Changed or WatcherChangeTypes.Created
            && _read.TryGetValue(changed.FullPath, out (DateTime Written, long Length) found)
            && found == Now(changed.FullPath))
        {
            return;
        }

        _stale = true;
    }

    /// <summary>
    /// Whether a sidecar, or a string table, gives the keys something other than it gave the last
    /// build; nothing for any other file. A table gives its entries' names and identities, so a
    /// translation typed builds nothing, and an entry added, renamed or taken out does. A table that
    /// cannot be read as one now says nothing: the watcher reads it as it is written, half of it
    /// there, and the write's next change compares it whole.
    /// </summary>
    private bool KeyChanged(string path) =>
        (path.EndsWith(Sidecar, StringComparison.OrdinalIgnoreCase) || StringTable.Is(path))
        && KeysOf(path) is var keys
        && !string.Equals(keys, Unread, StringComparison.Ordinal)
        && !string.Equals(keys, _keyed.GetValueOrDefault(path), StringComparison.Ordinal);

    /// <summary>What a string table that cannot be read as one gives the keys.</summary>
    private const string Unread = "\u0001";

    private const string Sidecar = ".abyss";

    /// <summary>What every sidecar under the game's assets and shaders, and its packages', gives the keys now, as <see cref="Touched"/> compares them.</summary>
    private Dictionary<string, string> Keyed()
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (string path in Directory.EnumerateFiles(_game.Folder, "*" + Sidecar, SearchOption.AllDirectories)
                .Concat(Directory.EnumerateFiles(_game.Folder, "*" + StringTable.Extension, SearchOption.AllDirectories)))
            {
                if (KeysOf(path) is { } keys)
                {
                    found[path] = keys;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // What could not be looked at is compared with nothing, and any change to it builds.
        }

        return found;
    }

    /// <summary>
    /// What a sidecar gives the keys the build writes - its identity, its address and labels, and a
    /// model's clips and meshes, as it writes them - for a shader, every one of which has a key, and
    /// for an asset addressable itself or through a folder ticked Addressable; null for any other, and
    /// for a sidecar that is not there or cannot be read.
    /// </summary>
    private string? KeysOf(string sidecar)
    {
        if (StringTable.Is(sidecar))
        {
            return TableKeysOf(sidecar);
        }

        // A string table's sidecar gives its keys their table's identity, addressable or not: one
        // made after a build that found the table without it is a change to them.
        if (sidecar.EndsWith(StringTable.Extension + Sidecar, StringComparison.OrdinalIgnoreCase))
        {
            using JsonDocument? table = Read(sidecar);
            return table is { RootElement.ValueKind: JsonValueKind.Object } && table.RootElement.TryGetProperty("guid", out JsonElement guid) ? guid.GetRawText() : null;
        }

        string[] parts = Path.GetRelativePath(_game.Folder, sidecar).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string? top = parts.Length > 1 && parts[0] is "assets" or "shaders" ? parts[0]
            : parts.Length > 3 && parts[0].Equals(GamePackages.FolderName, StringComparison.OrdinalIgnoreCase) && parts[2] is "assets" or "shaders" ? parts[2]
            : null;
        if (top is null || Read(sidecar) is not { } root)
        {
            return null;
        }

        using (root)
        {
            JsonElement said = root.RootElement;
            if (said.ValueKind != JsonValueKind.Object
                || (top == "assets" && !said.TryGetProperty("address", out _) && !InAddressableFolder(sidecar, top)))
            {
                return null;
            }

            return string.Join('\n', ((string[])["guid", "address", "labels", "clips", "meshes"])
                .Select(name => said.TryGetProperty(name, out JsonElement value) ? value.GetRawText() : string.Empty));
        }
    }

    /// <summary>
    /// What a string table gives the keys the build writes: each entry's name and identity, in order;
    /// <see cref="Unread"/> where it cannot be read as one, so a build that found it so builds again
    /// once it can; null for one not there.
    /// </summary>
    private static string? TableKeysOf(string table)
    {
        string text;
        try
        {
            if (!File.Exists(table))
            {
                return null;
            }

            // Shared as a sidecar is read (see Read), so the editor writing the table as the watcher
            // reads it is not refused.
            using var read = new FileStream(table, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(read);
            text = reader.ReadToEnd();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Unread;
        }

        try
        {
            return string.Join('\n', StringTable.Parse(text).Entries.Select(entry => $"{entry.Key}:{entry.Id}"));
        }
        catch (FormatException)
        {
            return Unread;
        }
    }

    /// <summary>Whether a sidecar's file is inside a folder ticked Addressable, under the assets it is in.</summary>
    private static bool InAddressableFolder(string sidecar, string top)
    {
        for (string? folder = Path.GetDirectoryName(sidecar[..^Sidecar.Length]); folder is not null && !Path.GetFileName(folder).Equals(top, StringComparison.OrdinalIgnoreCase); folder = Path.GetDirectoryName(folder))
        {
            using JsonDocument? read = Read(folder + Sidecar);
            if (read is { RootElement.ValueKind: JsonValueKind.Object } && read.RootElement.TryGetProperty("address", out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A sidecar's JSON, or null for one that is not there or cannot be read - half written, as the watcher can find one.</summary>
    private static JsonDocument? Read(string sidecar)
    {
        try
        {
            if (!File.Exists(sidecar))
            {
                return null;
            }

            // Read on the watcher's thread as the file is renamed, written or deleted, by the
            // editor among others, which a read sharing it only to be read again would refuse.
            using var read = new FileStream(sidecar, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonDocument.Parse(read);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Every script of the game as it is now, as <see cref="Touched"/> compares them.</summary>
    private Dictionary<string, (DateTime Written, long Length)> Scripts()
    {
        var found = new Dictionary<string, (DateTime Written, long Length)>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (string path in Directory.EnumerateFiles(_game.Folder, "*", SearchOption.AllDirectories).Where(IsScript))
            {
                found[path] = Now(path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // What could not be looked at is compared with nothing, and any change to it marks the
            // scripts stale.
        }

        return found;
    }

    /// <summary>When a file was written, and how long it is; nothing for one that is not there.</summary>
    private static (DateTime Written, long Length) Now(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? (file.LastWriteTimeUtc, file.Length) : default;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    /// <summary>
    /// Whether <paramref name="path"/> is what the game's code is built from: its C# and its project
    /// files, outside its builds; its input actions, which the build names in its code
    /// (<c>Actions.Player.Jump</c>), so the code has an action as soon as the Input page does; its
    /// layers' names, which it names too (<c>Layers.Player</c>); and its UI documents and their
    /// identities, half of whose classes the build writes, so a document's
    /// element is in its class as soon as the document has it; a package's manifest, from which
    /// its project is written - its namespace and the packages it needs; and the Rust of the game and
    /// of its packages, whose build says the editor's next start is when it is loaded.
    /// </summary>
    private bool IsScript(string path)
    {
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(InputActions.FileIn(_game.Folder)), StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFullPath(path), Path.GetFullPath(LayerSettings.FileIn(_game.Folder)), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Settings whose lists make keys the code names: Products.Gems100.
        if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(Path.Combine(_game.Folder, BuildSettings.FolderName)), StringComparison.OrdinalIgnoreCase)
            && path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            && KeyedSettings().Contains(Path.GetFileNameWithoutExtension(path)))
        {
            return true;
        }

        // A package's manifest, and a package's folder coming or going whole - moved in by Install,
        // to the trash by Remove - which the platform says as the folder alone.
        string packages = Path.GetFullPath(Path.Combine(_game.Folder, GamePackages.FolderName));
        string? parent = Path.GetDirectoryName(Path.GetFullPath(path));
        if (string.Equals(parent, packages, StringComparison.OrdinalIgnoreCase)
            || (Path.GetFileName(path).Equals(PackageManifest.FileName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetDirectoryName(parent), packages, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (UiDocumentFiles.Is(path) || path.EndsWith(UiDocumentFiles.Extension + ".abyss", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string extension = Path.GetExtension(path);

        // The game's Rust and its packages', each a crate in a `rust` folder, which the build links
        // into the game's library, loaded at the editor's next start: its code and its manifest. Not
        // the workspace at the game's root, nor its lock, which the build and cargo write each time.
        string[] parts = Path.GetRelativePath(_game.Folder, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if ((extension.Equals(".rs", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).Equals("Cargo.toml", StringComparison.OrdinalIgnoreCase))
            && ((parts.Length > 1 && parts[0] == PackagePath.Rust)
                || (parts.Length > 3 && parts[0].Equals(GamePackages.FolderName, StringComparison.OrdinalIgnoreCase) && parts[2] == PackagePath.Rust)))
        {
            return true;
        }

        // A package's project, which the build writes in its folder from its manifest: the
        // manifest changed is the change, and the build writing it again is none.
        if (extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetDirectoryName(parent), packages, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".props", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".targets", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string relative = Path.GetRelativePath(_game.Folder, path);
        string first = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];

        return !first.Equals("bin", StringComparison.OrdinalIgnoreCase) && !first.Equals("obj", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>What loading a game's rebuilt scripts did; see <see cref="GameScripts.Reload"/>.</summary>
/// <param name="Loaded">Whether the new assembly was loaded; if not, what was loaded stays.</param>
/// <param name="Moves">Each component registered again, and where its values went.</param>
/// <param name="Kept">Each component the new build no longer declares, kept where it is; see <see cref="World.KeepMissing(ComponentId)"/>.</param>
/// <param name="Notes">What was lost, and anything else there is to say.</param>
/// <param name="Told">What came back, which is no warning: a component the code declares again.</param>
/// <param name="RustChanged">Whether the build's native library differs from the one the engine runs.</param>
internal sealed record GameReload(
    bool Loaded,
    IReadOnlyList<ComponentMove> Moves,
    IReadOnlyList<ComponentId> Kept,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Told,
    bool RustChanged);
