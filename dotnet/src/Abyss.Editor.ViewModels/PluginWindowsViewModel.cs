using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>Some of the Window menu's windows from plugins: the game's own, with no package, or one package's, by its name.</summary>
/// <param name="Package">The package's name, as its manifest says it; null for the game's own.</param>
/// <param name="Windows">Its windows, in the order they were given.</param>
public sealed record PluginWindowGroup(string? Package, IReadOnlyList<EditorWindowItem> Windows);

/// <summary>
/// The windows the game's plugins and its packages' give the editor (<see cref="Schedule.EditorWindow(string, EditorWindowDraw)"/>):
/// listed in the Window menu, the game's own first, then each package's under its name; which are
/// open; and each one's state — kept for this person in the project's <c>cache/windows.json</c>, as
/// the Scene camera's place is, so a window opens again as it was left, from one start to the next and
/// across the scripts built again.
/// </summary>
/// <remarks>
/// <para>
/// <b>By its key</b> (<see cref="EditorWindowItem.Key"/>), the plugin's full name and its path, and
/// each state by its fields' names, as a project's settings are kept (<see cref="ProjectSettingsFile"/>):
/// a field gone is passed over, one new starts as its initializer says. Nothing of the game's code is
/// held between its builds but the windows the world gives, read again as they change.
/// </para>
/// <para>
/// <b>A file that cannot be read</b> is no record: every window is closed and starts as its state's
/// initializers say, and what was wrong is said.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class PluginWindowsViewModel
{
    /// <summary>Its file's name, in the cache folder.</summary>
    public const string FileName = "windows.json";

    private const int FileVersion = 1;

    private readonly PluginMenusViewModel _packages;
    private readonly HashSet<string> _open = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _kept = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _states = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _written = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SettingsType> _described = new(StringComparer.Ordinal);
    private readonly HashSet<string> _focus = new(StringComparer.Ordinal);
    private IReadOnlyList<EditorWindowItem> _windows = [];
    private string _file = string.Empty;

    /// <param name="packages">The menus' plugins, which say whose package each window is.</param>
    public PluginWindowsViewModel(PluginMenusViewModel packages)
    {
        ArgumentNullException.ThrowIfNull(packages);
        _packages = packages;
    }

    /// <summary>Every window, in the order they were given.</summary>
    public IReadOnlyList<EditorWindowItem> Windows => _windows;

    /// <summary>The windows open, in the order they were given.</summary>
    public IEnumerable<EditorWindowItem> Showing => _windows.Where(window => _open.Contains(window.Key));

    /// <summary>Whether what is kept has changed since it was last written.</summary>
    public bool Changed { get; private set; }

    /// <summary>Why the file could not be read or written, to be said once; null when it could.</summary>
    public string? Problem { get; private set; }

    /// <summary>Where an asset a state names is, which its record keeps beside its identity.</summary>
    public Func<AssetGuid, string?> PathOf { get; set; } = static _ => null;

    /// <summary>What a path names, for a reference whose identity its record does not know.</summary>
    public Func<string, AssetGuid> IdOf { get; set; } = static _ => AssetGuid.None;

    /// <summary>
    /// Takes the world's windows (<see cref="World.EditorWindows"/>), each state made of what is kept
    /// of it, or what it starts as.
    /// </summary>
    /// <param name="windows">The world's windows.</param>
    /// <param name="describe">A state's struct, described (<see cref="World.EditorWindowStateOf"/>).</param>
    public void Use(IReadOnlyList<EditorWindowItem> windows, Func<ComponentId, SettingsType?> describe)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(describe);
        _windows = [.. windows];
        _states.Clear();
        _written.Clear();
        _described.Clear();
        foreach (EditorWindowItem window in _windows)
        {
            if (window.StateSize == 0 || describe(window.State) is not { } type || type.Start.Length != window.StateSize)
            {
                continue;
            }

            byte[] bytes = _kept.TryGetValue(window.Key, out string? text)
                ? ProjectSettingsFile.Read(type, text, IdOf).Bytes
                : (byte[])type.Start.Clone();
            _described[window.Key] = type;
            _states[window.Key] = bytes;
            _written[window.Key] = (byte[])bytes.Clone();
        }
    }

    /// <summary>The windows of the Window menu, the game's own first, then each package's by its name.</summary>
    public IReadOnlyList<PluginWindowGroup> Groups() =>
        [.. _windows
            .GroupBy(window => _packages.PackageOf(window.Plugin))
            .OrderBy(group => group.Key is not null)
            .ThenBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => new PluginWindowGroup(group.Key, [.. group]))];

    /// <summary>Whether <paramref name="window"/> is open.</summary>
    public bool IsOpen(EditorWindowItem window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return _open.Contains(window.Key);
    }

    /// <summary>Opens <paramref name="window"/>, or brings it forward where it is open: what its menu item does.</summary>
    public void Open(EditorWindowItem window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (_open.Add(window.Key))
        {
            Changed = true;
        }

        _focus.Add(window.Key);
    }

    /// <summary>Closes <paramref name="window"/>: what the button on its tab does.</summary>
    public void Close(EditorWindowItem window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (_open.Remove(window.Key))
        {
            Changed = true;
        }

        _focus.Remove(window.Key);
    }

    /// <summary>Whether <paramref name="window"/> is to be brought forward this frame, once, as it was opened.</summary>
    public bool TakeFocus(EditorWindowItem window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return _focus.Remove(window.Key);
    }

    /// <summary>
    /// What <paramref name="window"/>'s state is, as bytes its draw is handed and leaves as it changes
    /// them; none for a window with none, or one whose state the world does not describe.
    /// </summary>
    public byte[] StateOf(EditorWindowItem window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return _states.TryGetValue(window.Key, out byte[]? bytes) ? bytes : [];
    }

    /// <summary>Keeps what <paramref name="window"/>'s draw made of its state, where it changed it.</summary>
    public void Drawn(EditorWindowItem window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!_states.TryGetValue(window.Key, out byte[]? bytes)
            || bytes.AsSpan().SequenceEqual(_written[window.Key])
            || !_described.TryGetValue(window.Key, out SettingsType? type))
        {
            return;
        }

        bytes.CopyTo(_written[window.Key], 0);
        _kept[window.Key] = ProjectSettingsFile.Write(type, bytes, PathOf);
        Changed = true;
    }

    /// <summary>
    /// Reads what a project's cache folder keeps, making the folder where it is not there; every
    /// window closed first.
    /// </summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none, which keeps nothing.</param>
    /// <returns>Whether there is a file to keep it in.</returns>
    public bool Load(string home)
    {
        ArgumentNullException.ThrowIfNull(home);
        _open.Clear();
        _kept.Clear();
        _focus.Clear();
        _file = string.Empty;
        Changed = false;
        Problem = null;
        if (home.Length == 0)
        {
            return false;
        }

        if (TextureCache.MakeFolder(home, out string? problem) is not { } root)
        {
            Problem = problem;
            return false;
        }

        _file = Path.Combine(root, FileName);
        Read();
        return true;
    }

    /// <summary>Writes what is kept where it has changed; nothing with no project.</summary>
    public void Save()
    {
        if (!Changed || _file.Length == 0)
        {
            return;
        }

        try
        {
            File.WriteAllText(_file, Text());
            Changed = false;
            Problem = null;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            Problem = $"{_file} could not be written: {failed.Message}";
        }
    }

    private void Read()
    {
        if (!File.Exists(_file))
        {
            return;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(_file));
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssWindows", out JsonElement version)
                || !version.TryGetInt32(out int number)
                || number < 1
                || number > FileVersion)
            {
                Problem = $"{_file} is no record of windows this build reads, so every window starts as it would at first.";
                return;
            }

            if (root.TryGetProperty("open", out JsonElement open) && open.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement key in open.EnumerateArray())
                {
                    if (key.GetString() is { Length: > 0 } named)
                    {
                        _open.Add(named);
                    }
                }
            }

            if (root.TryGetProperty("states", out JsonElement states) && states.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty state in states.EnumerateObject())
                {
                    if (state.Value.ValueKind == JsonValueKind.Object)
                    {
                        _kept[state.Name] = state.Value.GetRawText();
                    }
                }
            }
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or JsonException)
        {
            _open.Clear();
            _kept.Clear();
            Problem = $"{_file} could not be read, so every window starts as it would at first: {failed.Message}";
        }
    }

    private string Text()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssWindows", FileVersion);
            writer.WriteStartArray("open");
            foreach (string key in _open.Order(StringComparer.Ordinal))
            {
                writer.WriteStringValue(key);
            }

            writer.WriteEndArray();
            writer.WriteStartObject("states");
            foreach ((string key, string text) in _kept.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WritePropertyName(key);
                writer.WriteRawValue(text);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }
}
