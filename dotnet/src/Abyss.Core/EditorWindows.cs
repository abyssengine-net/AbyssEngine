using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// Marks a struct as an editor window's state (<see cref="Schedule.EditorWindow{T}"/>): its fields are
/// drawn with the Inspector's rows by <see cref="EditorUi.Fields{T}"/>, and the editor keeps it per
/// person in the project's cache across restarts. No entity has it, and Add Component does not offer
/// it.
/// </summary>
/// <remarks>
/// With nothing kept yet, fields start at their initializers; a kept field the struct no longer has
/// is skipped, and a renamed one is found through <see cref="FormerlySerializedAsAttribute"/>, as for
/// project settings.
/// </remarks>
/// <code>
/// [WindowState]
/// public partial struct LevelCheck
/// {
///     [Tooltip("The widest gap the knight jumps, in units.")]
///     public float MaxGap = 4f;
///     public bool IncludePrefabs = true;
///
///     public LevelCheck() { }
/// }
/// </code>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class WindowStateAttribute : Attribute;

/// <summary>A picture beside a row of an editor window (<see cref="EditorUi.Row"/>), drawn as the editor's own.</summary>
public enum EditorIcon
{
    /// <summary>None; the text alone.</summary>
    None,

    /// <summary>Something to know.</summary>
    Info,

    /// <summary>Something to look at.</summary>
    Warning,

    /// <summary>Something wrong.</summary>
    Error,

    /// <summary>Something right, or done.</summary>
    Check,

    /// <summary>An entity.</summary>
    Entity,

    /// <summary>A file.</summary>
    File,

    /// <summary>A folder.</summary>
    Folder,
}

/// <summary>
/// What a plugin's editor window is drawn with (<see cref="Schedule.EditorWindow(string, EditorWindowDraw)"/>):
/// the editor's own rows, buttons, headings and lists, each a line below the last, in the editor's
/// style. Called from the window's draw, once a frame while the window shows; the editor supplies it.
/// </summary>
/// <remarks>
/// <para>
/// The world is read while the window draws, on the same thread, between the editor's panels, and
/// changed with <see cref="Command"/>, whose work runs once the frame's panels are drawn and is one
/// undo step, as a Tools command's is. A change made mid-draw would show in the panels after this one
/// but not those before, and could not be undone.
/// </para>
/// <para>
/// A row's label is its identity within the window, as in Dear ImGui: two rows with the same label in
/// one window are told apart by <c>##</c> and a suffix, which is not shown.
/// </para>
/// </remarks>
public abstract class EditorUi
{
    /// <summary>The editor's to make.</summary>
    protected EditorUi()
    {
    }

    /// <summary>
    /// Every field of <paramref name="state"/>, each a row as the Inspector shows a component's - a
    /// number typed or dragged, a toggle, a color, a slot for an asset - with its tooltip and range:
    /// a struct whose fields the world has described, as a <see cref="WindowStateAttribute"/>'s are.
    /// </summary>
    /// <returns>Whether any of them was changed this frame.</returns>
    /// <exception cref="InvalidOperationException">The world has no description of <typeparamref name="T"/>.</exception>
    public abstract bool Fields<T>(ref T state)
        where T : unmanaged;

    /// <summary>A number, as the Inspector's rows show one: typed, or dragged on its label.</summary>
    /// <returns>Whether it was changed this frame.</returns>
    public abstract bool Number(string label, ref float value);

    /// <summary>A whole number, as the Inspector's rows show one: typed, or dragged on its label.</summary>
    /// <returns>Whether it was changed this frame.</returns>
    public abstract bool Number(string label, ref int value);

    /// <summary>A toggle.</summary>
    /// <returns>Whether it was changed this frame.</returns>
    public abstract bool Toggle(string label, ref bool value);

    /// <summary>A line of text, typed.</summary>
    /// <returns>Whether it was changed this frame.</returns>
    public abstract bool Text(string label, ref string value);

    /// <summary>A button. Its work changes nothing in the world: <see cref="Command"/> does that.</summary>
    /// <returns>Whether it was pressed this frame.</returns>
    public abstract bool Button(string label);

    /// <summary>
    /// A button that runs <paramref name="run"/> on the world once the frame's panels are drawn: one
    /// step of the undo, named as the button is, whatever it changed; none where it changed nothing.
    /// One that throws is said in the logs.
    /// </summary>
    public abstract void Command(string label, Action<World> run);

    /// <summary>A heading over what follows, with a line above it.</summary>
    public abstract void Heading(string text);

    /// <summary>Text, wrapped at the window's edge.</summary>
    public abstract void Label(string text);

    /// <summary>
    /// A row of a list, the whole width of the window, highlighted under the pointer as the editor's
    /// rows are: <paramref name="icon"/> before <paramref name="text"/>; clicked, it picks
    /// <paramref name="pick"/> in the Hierarchy, shown in the Inspector, where it names one.
    /// </summary>
    /// <returns>Whether it was clicked this frame.</returns>
    public abstract bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0);

    /// <summary>A line across the window.</summary>
    public abstract void Separator();
}

/// <summary>What an editor window draws, once a frame while it shows; see <see cref="Schedule.EditorWindow(string, EditorWindowDraw)"/>.</summary>
/// <param name="ui">What it is drawn with.</param>
/// <param name="world">The editor's world, to read as it draws.</param>
public delegate void EditorWindowDraw(EditorUi ui, World world);

/// <summary>What an editor window with a state draws, once a frame while it shows; see <see cref="Schedule.EditorWindow{T}"/>.</summary>
/// <typeparam name="T">Its state, a <see cref="WindowStateAttribute"/> struct.</typeparam>
/// <param name="ui">What it is drawn with.</param>
/// <param name="world">The editor's world, to read as it draws.</param>
/// <param name="state">Its state, as the editor keeps it, kept as this leaves it.</param>
public delegate void EditorWindowDraw<T>(EditorUi ui, World world, ref T state)
    where T : unmanaged;

/// <summary>
/// A window a plugin gave the editor: in the Window menu at its path - under the plugin's package's
/// name, the game's own first - opened in a window of its own and drawn as it says; see
/// <see cref="Schedule.EditorWindow(string, EditorWindowDraw)"/>.
/// </summary>
/// <param name="Path">Its folders and its name, between slashes: <c>Checks/Level Check</c>.</param>
/// <param name="Plugin">The plugin that gave it, or null for none.</param>
/// <param name="State">Its state's struct, as a component of the world; none for a window with none.</param>
/// <param name="Draw">What it draws, given its state's bytes, which it leaves as the state is after; empty for none.</param>
public sealed record EditorWindowItem(string Path, Type? Plugin, ComponentId State, Action<EditorUi, World, byte[]> Draw)
{
    /// <summary>What its tab and the menu read: the last part of its path.</summary>
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    /// <summary>The folders it is in, outermost first: the parts of its path before its name.</summary>
    public IReadOnlyList<string> Folders => Path.Split('/')[..^1];

    /// <summary>
    /// What it is known by from one start to the next, built again or not: the plugin's full name
    /// and its path - what the editor keeps it open by, where it was, and its state.
    /// </summary>
    public string Key => $"{Plugin?.FullName}/{Path}";

    /// <summary>How many bytes its state is; none for a window with none.</summary>
    public int StateSize { get; init; }
}

/// <remarks>Windows a plugin gives the editor; see <see cref="EditorWindow(string, EditorWindowDraw)"/>.</remarks>
public sealed partial class Schedule
{
    private readonly List<EditorWindowItem> _editorWindows = [];

    /// <summary>
    /// Gives the editor a window, in its Window menu under the plugin's package's name - the game's
    /// own first, outside any - at <paramref name="path"/>, its folders and its name between slashes:
    /// picked, it opens in a window of its own the first time, and wherever it was left after, and
    /// <paramref name="draw"/> draws it once a frame while it shows. For an
    /// <see cref="EditorOnlyAttribute"/> plugin's <see cref="IPlugin.Build"/>; let go of with this
    /// schedule.
    /// </summary>
    /// <remarks>One that throws is said in the logs, once, and in the window until it draws again.</remarks>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule EditorWindow(string path, EditorWindowDraw draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        return AddEditorWindow(path, default, 0, (ui, world, _) => draw(ui, world));
    }

    /// <summary>
    /// Gives the editor a window, as <see cref="EditorWindow(string, EditorWindowDraw)"/> does, with a
    /// state of its own: <typeparamref name="T"/>, a <see cref="WindowStateAttribute"/> struct, which
    /// the editor keeps for each person from one start to the next - its fields drawn with
    /// <see cref="EditorUi.Fields{T}"/> - and hands to <paramref name="draw"/> to read and change.
    /// </summary>
    /// <remarks>Its state is no part of the scene: changed, it is no step of the undo, and the scene is as it was saved.</remarks>
    /// <returns>This schedule, for chaining.</returns>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is no window's state registered in this world.</exception>
    public Schedule EditorWindow<T>(string path, EditorWindowDraw<T> draw)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(draw);
        ComponentId state = World.EditorWindowStateOf<T>()
            ?? throw new InvalidOperationException($"{typeof(T).Name} is no window's state registered in this world: mark it [WindowState], and build the game with the engine's source generator.");

        void Draw(EditorUi ui, World world, byte[] bytes)
        {
            T held = MemoryMarshal.Read<T>(bytes);
            draw(ui, world, ref held);
            MemoryMarshal.Write(bytes, in held);
        }

        return AddEditorWindow(path, state, ComponentType<T>.Size, Draw);
    }

    private Schedule AddEditorWindow(string path, ComponentId state, int size, Action<EditorUi, World, byte[]> draw)
    {
        Schedule root = _fixedOf ?? this;
        var window = new EditorWindowItem(MenuPath(path, "window"), root._building, state, draw) { StateSize = size };
        root._editorWindows.Add(window);
        World.AddEditorWindow(window);
        return this;
    }

    /// <summary>Takes this schedule's windows out of the editor, as it goes.</summary>
    private void ForgetEditorWindows()
    {
        foreach (EditorWindowItem window in _editorWindows)
        {
            World.RemoveEditorWindow(window);
        }

        _editorWindows.Clear();
    }
}

/// <remarks>The windows plugins give the editor, and the structs their states are; see <see cref="Schedule.EditorWindow(string, EditorWindowDraw)"/>.</remarks>
public sealed partial class World
{
    private readonly List<EditorWindowItem> _editorWindows = [];

    /// <summary>The windows whose last draw threw, said once each until one draws again.</summary>
    private readonly HashSet<EditorWindowItem> _windowsFailing = [];

    /// <summary>The structs windows' states are, by their names; see <see cref="RegisterWindowState{T}"/>.</summary>
    private readonly Dictionary<string, RegisteredWindowState> _windowStates = new(StringComparer.Ordinal);

    /// <summary>The windows a plugin's code asked to show since the editor last took them; see <see cref="ShowEditorWindow"/>.</summary>
    private readonly List<EditorWindowItem> _windowsToShow = [];

    /// <summary>The windows plugins gave the editor, in the order they were given.</summary>
    public IReadOnlyList<EditorWindowItem> EditorWindows => _editorWindows;

    /// <summary>Moves on whenever a window is given or taken away: what the editor reads them again at.</summary>
    public int EditorWindowsVersion { get; private set; }

    internal void AddEditorWindow(EditorWindowItem window)
    {
        _editorWindows.Add(window);
        EditorWindowsVersion++;
    }

    internal void RemoveEditorWindow(EditorWindowItem window)
    {
        _windowsFailing.Remove(window);
        _windowsToShow.Remove(window);
        if (_editorWindows.Remove(window))
        {
            EditorWindowsVersion++;
        }
    }

    /// <summary>
    /// Opens the window <paramref name="plugin"/> gave the editor at <paramref name="path"/>, or brings
    /// it forward where it is open, as its Window menu item does: for a plugin's code that needs the
    /// person at the editor to answer there, as a test store does when the game buys. A game on its
    /// own has no editor, and no window to show.
    /// </summary>
    /// <remarks>Engine thread. Shown as the editor next reads the windows, before its next frame's panels.</remarks>
    /// <param name="plugin">The plugin whose <see cref="IPlugin.Build"/> gave it.</param>
    /// <param name="path">Its path, as it was given.</param>
    /// <returns>Whether such a window was given; false where none was, as in a game on its own.</returns>
    public bool ShowEditorWindow(Type plugin, string path)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(path);
        ThrowIfDisposed();

        // Trimmed part by part, as the path it was given with was (Schedule.MenuPath).
        string trimmed = string.Join('/', path.Split('/').Select(part => part.Trim()));
        EditorWindowItem? window = _editorWindows.FirstOrDefault(window => window.Plugin == plugin && window.Path == trimmed);
        if (window is null)
        {
            return false;
        }

        if (!_windowsToShow.Contains(window))
        {
            _windowsToShow.Add(window);
        }

        return true;
    }

    /// <summary>
    /// The windows <see cref="ShowEditorWindow"/> asked for since this was last called, in the order
    /// they were asked for: the editor's to open. Each is handed over once.
    /// </summary>
    public IReadOnlyList<EditorWindowItem> TakeEditorWindowsToShow()
    {
        ThrowIfDisposed();
        if (_windowsToShow.Count == 0)
        {
            return [];
        }

        EditorWindowItem[] taken = [.. _windowsToShow];
        _windowsToShow.Clear();
        return taken;
    }

    /// <summary>
    /// Draws a plugin's window with <paramref name="ui"/>, its state the bytes of
    /// <paramref name="state"/>, which are left as its state is after. One that throws is said in the
    /// logs, once until it draws again. Engine thread, while the editor's panels are drawn.
    /// </summary>
    /// <returns>Whether it drew through; false where it threw.</returns>
    /// <exception cref="ArgumentException"><paramref name="state"/> is not as long as its state.</exception>
    public bool DrawEditorWindow(EditorWindowItem window, EditorUi ui, byte[] state)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(state);
        ThrowIfDisposed();
        if (state.Length != window.StateSize)
        {
            throw new ArgumentException($"{window.Name}'s state is {window.StateSize} bytes, not {state.Length}.", nameof(state));
        }

        try
        {
            window.Draw(ui, this, state);
            _windowsFailing.Remove(window);
            return true;
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            if (_windowsFailing.Add(window))
            {
                Log.Write(LogSeverity.Warning, "editor", $"{window.Name} could not be drawn: {failed.Message}");
            }

            return false;
        }
    }

    /// <summary>
    /// Registers a window's state struct: as a component nothing carries, so its fields are described
    /// and shown as a component's are. What the generator behind <see cref="WindowStateAttribute"/>
    /// calls; a game's or a package's registration calls that.
    /// </summary>
    /// <remarks>The same struct again is the registration it had.</remarks>
    /// <typeparam name="T">The struct.</typeparam>
    /// <param name="fields">Where its fields are, measured.</param>
    /// <param name="hints">What its fields' attributes say of showing them.</param>
    /// <param name="name">Its full name, which its component is registered by.</param>
    /// <param name="start">What it starts as.</param>
    /// <returns>The struct, as a component of this world.</returns>
    public ComponentType<T> RegisterWindowState<T>(
        ReadOnlySpan<ComponentFieldSpec> fields,
        ReadOnlySpan<FieldHint> hints,
        string name,
        in T start)
        where T : unmanaged
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (_windowStates.TryGetValue(name, out RegisteredWindowState? held) && held.Type == typeof(T))
        {
            return new ComponentType<T>(held.Component.Value);
        }

        ComponentType<T> described = RegisterComponent<T>(fields, hints, name, start);

        // Described as a project's settings are, which is what keeps them: their file's fields by name.
        var type = new SettingsType(
            typeof(T).Name,
            name,
            name,
            LayoutOf(described.Id)?.Fields ?? [],
            HintsOf(described.Id),
            StartOf(described.Id));
        _windowStates[name] = new RegisteredWindowState(typeof(T), type, described.Id);
        return described;
    }

    /// <summary>
    /// A window's state struct, described: its fields, how to show them and what it starts as, kept as
    /// a project's settings are (<see cref="ProjectSettingsFile"/>); null where
    /// <paramref name="component"/> is none.
    /// </summary>
    public SettingsType? EditorWindowStateOf(ComponentId component) =>
        _windowStates.Values.FirstOrDefault(held => held.Component == component)?.Described;

    /// <summary><typeparamref name="T"/> as a window's state, or null where it is none registered here.</summary>
    internal ComponentId? EditorWindowStateOf<T>()
        where T : unmanaged =>
        _windowStates.Values.FirstOrDefault(held => held.Type == typeof(T))?.Component;

    /// <summary>Whether <paramref name="component"/> names a window's state struct, which no entity carries.</summary>
    internal bool IsWindowStateComponent(string component) => _windowStates.ContainsKey(component);

    /// <summary>Lets go of the window states an assembly declared, so it can be unloaded; see <see cref="ForgetTypesFrom"/>.</summary>
    private void ForgetWindowStatesFrom(System.Reflection.Assembly assembly)
    {
        foreach (string name in _windowStates.Where(pair => pair.Value.Type.Assembly == assembly).Select(pair => pair.Key).ToList())
        {
            _windowStates.Remove(name);
        }
    }

    /// <summary>The types of the window states an assembly declared.</summary>
    private IEnumerable<Type> WindowStatesDeclaredBy(System.Reflection.Assembly assembly) =>
        [.. _windowStates.Values.Select(held => held.Type).Where(type => type.Assembly == assembly)];

    /// <summary>Window states found by the types of the same build loaded again from now on; see <see cref="AdoptTypes"/>.</summary>
    private void AdoptWindowStates(Dictionary<Type, Type> twins)
    {
        foreach ((string name, RegisteredWindowState held) in _windowStates.Where(pair => twins.ContainsKey(pair.Value.Type)).ToList())
        {
            _windowStates[name] = held with { Type = twins[held.Type] };
        }
    }

    /// <summary>A window's state struct as this world registered it.</summary>
    private sealed record RegisteredWindowState(Type Type, SettingsType Described, ComponentId Component);
}
