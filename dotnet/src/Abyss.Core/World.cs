using System.Text;
using System.Text.Json;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>A Bevy ECS world that C# gameplay code operates on directly.</summary>
/// <remarks>
/// Component data lives in Bevy's native memory and is never copied: a query resolves to
/// <see cref="Chunk"/>s whose columns are <see cref="Span{T}"/>s over the real storage. Not
/// thread-safe: use a world from one thread at a time.
/// </remarks>
public sealed unsafe partial class World : IDisposable
{
    private nint _handle;
    private ulong _version;
    private bool _borrowChecking;

    /// <summary>
    /// Whether the managed transform mirrors were checked against the engine's field tables: once, as
    /// the tables are static, and what makes mirroring a <c>#[repr(Rust)]</c> component safe.
    /// </summary>
    private bool _transformChecked;
    private bool _globalTransformChecked;

    /// <summary>
    /// Held around every call that reaches the engine's assets: the one part of a world a system may
    /// call while systems run in parallel (<see cref="SystemContext.Assets"/>), as nothing a chunk
    /// points into shares the asset lists.
    /// </summary>
    private readonly Lock _assets = new();

    /// <summary>The two markers <see cref="SetActive"/> and its readers go by, found the first time asked.</summary>
    private ComponentId? _disabled;
    private ComponentId? _disabledByParent;
    private ComponentId? _visibility;

    /// <summary>What each component declared here said about showing its fields; see <see cref="HintsOf"/>.</summary>
    private readonly Dictionary<uint, FieldHint[]> _hints = [];

    /// <summary>
    /// A hint as the world keeps it: its lists copied into arrays of the engine's own. A list a
    /// collection expression made is a type the compiler wrote into the assembly with the
    /// expression - a game's, for what its generator wrote - and kept here it would hold that
    /// assembly loaded after the game is rebuilt.
    /// </summary>
    private static FieldHint Kept(FieldHint hint) =>
        hint with { Choices = hint.Choices.ToArray(), FormerNames = hint.FormerNames.ToArray() };

    /// <summary>What the rest say about their fields, asked of the engine once; see <see cref="HintsOf"/>.</summary>
    private readonly Dictionary<uint, FieldHint[]> _engineHints = [];

    /// <summary>The components declared here that a scene writes every field of; see <see cref="SerializesAllFields"/>.</summary>
    private readonly HashSet<uint> _serializesAllFields = [];

    /// <summary>What each C# type was first registered as, for <see cref="Component{T}"/>.</summary>
    private readonly Dictionary<Type, uint> _registered = [];

    /// <summary>The animation events registered, by name: their structs and components.</summary>
    private readonly Dictionary<string, (Type Type, ComponentId Component)> _animationEvents = new(StringComparer.Ordinal);

    /// <summary>What each C# type was registered as a resource as, under each name, for <see cref="Resource{T}"/>.</summary>
    private readonly Dictionary<(Type Type, string Name), uint> _resources = [];

    /// <summary>
    /// What the C# components registered here say they were called, by the old name; built when
    /// first asked after a registration; see <see cref="ComponentsFormerlyNamed"/>.
    /// </summary>
    private Dictionary<string, List<ComponentId>>? _formerlyDeclared;

    /// <summary>What the engine said a name was, asked once a name; see <see cref="ComponentsFormerlyNamed"/>.</summary>
    private readonly Dictionary<string, List<ComponentId>> _formerlyInRust = new(StringComparer.Ordinal);

    /// <summary>
    /// The names <see cref="SayRenamed"/> made one component's, each with every name of its
    /// component; see <see cref="ComponentsFormerlyNamed"/>.
    /// </summary>
    private readonly Dictionary<string, HashSet<string>> _renamed = new(StringComparer.Ordinal);

    /// <summary>The enums each component holds, asked once; see <see cref="ChoicesOf"/>.</summary>
    private readonly Dictionary<uint, IReadOnlyList<ComponentChoice>> _choices = [];

    /// <summary>The fields of each component Bevy works out, asked once; see <see cref="ComputedFieldsOf"/>.</summary>
    private readonly Dictionary<uint, IReadOnlyList<string>> _computedFields = [];

    private World(nint handle, ulong version)
    {
        _handle = handle;
        _version = version;
        SceneLoader = new Scenes.SceneLoader(this);
        StartInput();
        RegisterEngineLists();
    }

    /// <summary>
    /// Loads and unloads this world's scenes a slice at a time; a system reaches it through
    /// <see cref="SystemContext.Scenes"/>, and whatever runs the frames steps it once a frame.
    /// </summary>
    public Scenes.SceneLoader SceneLoader { get; }

    /// <summary>
    /// Creates a world with what <paramref name="setup"/> names, and then the game's plugins.
    /// </summary>
    /// <param name="setup">
    /// Its window, assets and renderer, or <see langword="null"/> for none of them: a headless
    /// world. See <see cref="WorldSetup"/> for why they are named here and nowhere later.
    /// </param>
    /// <exception cref="ArgumentException">The window has no title, or no size.</exception>
    /// <exception cref="AbyssException">
    /// The native core refused to create the world: a renderer with a GPU and no window
    /// (<see cref="AbyssStatus.NoWindow"/>), or a window asked for off the main thread.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The native library's ABI does not match; or, on Windows, a window is asked for on a thread in
    /// a multithreaded apartment, a game's Main not marked <c>[STAThread]</c>.
    /// </exception>
    public static World Create(WorldSetup? setup = null)
    {
        CheckAbi();
        CheckInputMirror();
        CheckUiMirror();

        nint handle = Made(setup);

        ulong version;
        int status = AbyssFfi.abyss_world_version(handle, &version);
        if (status != AbyssStatus.Ok)
        {
            AbyssFfi.abyss_world_destroy(handle);
            AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_world_version));
        }

        return new World(handle, version)
        {
            // Bevy's own default when none is named: `assets` beside the executable.
            AssetRoot = setup?.Assets is { } assets
                ? Path.GetFullPath(assets.Root ?? Path.Combine(AppContext.BaseDirectory, "assets"))
                : null,
        };
    }

    /// <summary>
    /// The folder the world's assets are read from, as <see cref="AssetSetup"/> named it, which a scene's
    /// path is under (<c>scenes/level.scene</c>); null for a world made without assets.
    /// </summary>
    public string? AssetRoot { get; private init; }

    /// <summary>Makes the native world, handing the setup across as the engine lays it out.</summary>
    private static nint Made(WorldSetup? setup)
    {
        nint handle;

        if (setup is null)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_world_create(null, &handle), nameof(AbyssFfi.abyss_world_create));
            return handle;
        }

        NativeWorldSetup native = default;
        byte[]? title = null;
        byte[]? root = null;

        if (setup.Window is { } window)
        {
            ArgumentException.ThrowIfNullOrEmpty(window.Title, nameof(setup));
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window.Width, nameof(setup));
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window.Height, nameof(setup));

            // Windows' drag and drop, which the window library sets up for every window, needs a
            // single-threaded apartment and panics in a multithreaded one (.NET's unless Main is [STAThread]),
            // so it is said here instead. A thread in no apartment, a built game's, is the window library's.
            if (OperatingSystem.IsWindows() && Apartment.IsMultithreaded())
            {
                throw new InvalidOperationException(
                    "A world with a window is made on a thread in a multithreaded apartment, where Windows' drag and drop, " +
                    "which every window has, cannot work: a game's Main is to be marked [STAThread], and a thread made " +
                    "for a window given SetApartmentState(ApartmentState.STA) before it starts.");
            }

            native.Parts |= NativeWorldSetup.Window;
            native.Parts |= window.VSync ? NativeWorldSetup.VSync : 0;
            native.Parts |= window.Embedded ? NativeWorldSetup.Embedded : 0;
            // Exclusive opens borderless across the screen, and takes the screen as the display starts (GameDisplay.Start).
            native.Parts |= window.Fullscreen != FullscreenMode.Windowed ? NativeWorldSetup.Borderless : 0;
            native.Parts |= window.Resizable ? 0 : NativeWorldSetup.FixedSize;
            native.Width = (uint)window.Width;
            native.Height = (uint)window.Height;
            if (window.Place is { } place)
            {
                native.Parts |= NativeWorldSetup.Placed;
                (native.X, native.Y) = place;
            }

            native.Parts |= window.Maximized ? NativeWorldSetup.Maximized : 0;
            title = NullTerminated(window.Title);
        }

        if (setup.Assets is { } assets)
        {
            native.Parts |= NativeWorldSetup.Assets;
            root = assets.Root is { } path ? NullTerminated(path) : null;
        }

        native.Parts |= setup.Audio ? NativeWorldSetup.Audio : 0;

        if (setup.Rendering is { } rendering)
        {
            native.Parts |= NativeWorldSetup.Rendering;
            if (!rendering.Gpu)
            {
                native.Parts |= NativeWorldSetup.NoGpu;
            }

            if (rendering.ClearColor is { } color)
            {
                native.Parts |= NativeWorldSetup.ClearColor;
                native.Clear[0] = color.R;
                native.Clear[1] = color.G;
                native.Clear[2] = color.B;
                native.Clear[3] = color.A;
            }

            if (rendering.CameraMsaa is { } samples)
            {
                if (samples is not (1 or 2 or 4 or 8))
                {
                    throw new ArgumentOutOfRangeException(nameof(setup), samples, "a camera draws with 1, 2, 4 or 8 samples");
                }

                native.Parts |= NativeWorldSetup.CameraSamples;
                native.CameraMsaa = (uint)samples;
            }
        }

        // A null array pins as a null pointer, which is what the engine reads as "not given".
        fixed (byte* titleText = title)
        fixed (byte* rootText = root)
        {
            native.Title = titleText;
            native.AssetRoot = rootText;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_world_create(&native, &handle), nameof(AbyssFfi.abyss_world_create));
        }

        return handle;
    }

    /// <summary>UTF-8 with the terminating zero C reads to.</summary>
    private static byte[] NullTerminated(string text) => Encoding.UTF8.GetBytes(text + '\0');

    /// <summary>
    /// Refuses a native library built for different bindings: here and before the first call that needs
    /// no world (<see cref="Log"/>'s), so a mismatch is reported as one, not as a missing entry point.
    /// </summary>
    /// <exception cref="InvalidOperationException">The native library's ABI does not match.</exception>
    internal static void CheckAbi()
    {
        uint abi = AbyssFfi.abyss_abi_version();
        if (abi != AbyssFfi.ExpectedAbiVersion)
        {
            throw new InvalidOperationException(
                $"abyss_ffi reports ABI version {abi}, but these bindings were built against " +
                $"{AbyssFfi.ExpectedAbiVersion}. The native library and the managed assembly are " +
                "out of step; rebuild both.");
        }
    }

    /// <summary>
    /// Checks the managed <see cref="InputState"/> against the engine's, its key count with it: the
    /// snapshot crosses by value, so a mirror that drifted would misread every field rather than fail.
    /// </summary>
    private static void CheckInputMirror()
    {
        uint size;
        uint align;
        uint keyCount;
        uint keyWords;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_layout(&size, &align, &keyCount, &keyWords),
            nameof(AbyssFfi.abyss_input_layout));

        if (size != (uint)sizeof(InputState) || keyWords != (uint)InputState.WordsPerBitset)
        {
            throw new InvalidOperationException(
                $"The engine's input snapshot is {size} bytes with {keyWords} words per key " +
                $"bitset, but this build's mirror is {sizeof(InputState)} bytes with " +
                $"{InputState.WordsPerBitset}. Reading input through it would misread every " +
                "field; rebuild both sides.");
        }

        if (keyCount != (uint)Key.Pause + 1)
        {
            throw new InvalidOperationException(
                $"The engine names {keyCount} keys and this build's Key enum names " +
                $"{(uint)Key.Pause + 1}. One side has had a key appended and the other has not.");
        }

        uint stateSize;
        uint padButtons;
        uint padAxes;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_action_layout(&stateSize, &padButtons, &padAxes),
            nameof(AbyssFfi.abyss_input_action_layout));

        if (stateSize != (uint)sizeof(InputActionState)
            || padButtons != (uint)GamepadButton.DPadRight + 1
            || padAxes != (uint)GamepadAxis.RightStickY + 1)
        {
            throw new InvalidOperationException(
                $"The engine's input action state is {stateSize} bytes with {padButtons} gamepad " +
                $"buttons and {padAxes} axes, but this build's is {sizeof(InputActionState)} bytes with " +
                $"{(uint)GamepadButton.DPadRight + 1} and {(uint)GamepadAxis.RightStickY + 1}; rebuild both sides.");
        }
    }

    /// <summary>
    /// The world's structural version, cached on this side so a chunk's staleness check is a field
    /// comparison, not a call. A spawn or despawn may move Bevy's tables and so invalidates chunks;
    /// refreshed after every mutating call here, and by <see cref="RefreshVersion"/> after any other.
    /// </summary>
    public ulong Version
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _version;
    }

    /// <summary>Number of live entities. Diagnostic only: this walks entity metadata.</summary>
    public int EntityCount
    {
        get
        {
            ThrowIfDisposed();
            uint count;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_entity_count(_handle, &count),
                nameof(AbyssFfi.abyss_world_entity_count));
            return (int)count;
        }
    }

    internal nint Handle
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _handle;
    }

    /// <summary>
    /// Registers <typeparamref name="T"/> as a component type, its size and alignment from the CLR layout.
    /// </summary>
    /// <typeparam name="T">
    /// A plain-data struct, <c>[StructLayout(LayoutKind.Sequential)]</c>: the native side never runs a
    /// destructor, so a component owning memory or a handle would leak it.
    /// </typeparam>
    /// <param name="name">Display name; defaults to the type name.</param>
    public ComponentType<T> RegisterComponent<T>(string? name = null)
        where T : unmanaged
    {
        ThrowIfDisposed();

        uint id;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_register(
                _handle,
                name ?? typeof(T).Name,
                (uint)sizeof(T),
                (uint)AlignmentOf<T>(),
                &id),
            nameof(AbyssFfi.abyss_component_register));

        _registered.TryAdd(typeof(T), id);
        return new ComponentType<T>(id);
    }

    /// <summary>
    /// Registers an animation event's struct: as a component nothing carries, so its fields are
    /// described and shown as a component's are, and listed among the world's
    /// <see cref="AnimationEvents"/> rather than its <see cref="AddableComponents"/>. What the generator
    /// behind <see cref="AnimationEventAttribute"/> calls.
    /// </summary>
    /// <typeparam name="T">The struct.</typeparam>
    /// <param name="fields">Where its fields are, measured.</param>
    /// <param name="hints">What its fields' attributes say of showing them.</param>
    /// <param name="name">The name clips' events name it by; the type's own name for null.</param>
    /// <returns>The struct, as a component of this world.</returns>
    public ComponentType<T> RegisterAnimationEvent<T>(
        ReadOnlySpan<ComponentFieldSpec> fields,
        ReadOnlySpan<FieldHint> hints,
        string? name = null)
        where T : unmanaged
    {
        string named = name ?? typeof(T).Name;
        ComponentType<T> type = RegisterComponent<T>(fields, hints, named);
        _animationEvents[named] = (typeof(T), type.Id);
        AnimationEventsVersion++;
        return type;
    }

    /// <summary>The animation events registered with this world, by the names clips' events name them by.</summary>
    public IReadOnlyCollection<string> AnimationEvents => _animationEvents.Keys;

    /// <summary>A number that changes whenever an animation event is registered, for an editor to see the list has.</summary>
    public int AnimationEventsVersion { get; private set; }

    /// <summary>
    /// Each animation event registered, described for an editor: its fields as its layout has them,
    /// what its hints say of showing them, and the bytes it starts as, in the order of its name.
    /// </summary>
    public IReadOnlyList<AnimationEventType> AnimationEventTypes()
    {
        ThrowIfDisposed();
        var described = new List<AnimationEventType>(_animationEvents.Count);
        foreach ((string name, (Type _, ComponentId component)) in _animationEvents.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            described.Add(new AnimationEventType(
                name,
                LayoutOf(component)?.Fields ?? [],
                HintsOf(component),
                StartOf(component)));
        }

        return described;
    }

    /// <summary>
    /// The component <typeparamref name="T"/>, as this world first registered it: for what needs one it
    /// did not register, a game's plugin above all, since registering again declares a second component.
    /// The engine's own are asked for by name: <see cref="Transform()"/> and the rest.
    /// </summary>
    /// <typeparam name="T">A component declared from C#.</typeparam>
    /// <exception cref="InvalidOperationException">Nothing has registered it in this world.</exception>
    public ComponentType<T> Component<T>()
        where T : unmanaged
    {
        ThrowIfDisposed();

        if (_registered.TryGetValue(typeof(T), out uint list) && _lists.Contains(list))
        {
            throw new InvalidOperationException(
                $"{typeof(T).Name} is a list's item, not a component: reach the list with world.List<{typeof(T).Name}>().");
        }

        return _registered.TryGetValue(typeof(T), out uint id)
            ? new ComponentType<T>(id)
            : throw new InvalidOperationException(
                $"{typeof(T).Name} is not registered in this world: register it before anything asks for it " +
                $"— {typeof(T).Name}.Register(world) for a component marked [AbyssComponent].");
    }

    /// <summary>
    /// Registers a component with a table of where its fields are, so it is inspected as the engine's
    /// are. The table is copied, and refused where a field runs past the component or two overlap.
    /// Prefer <see cref="AbyssComponentAttribute"/>, which writes the table from the fields' addresses.
    /// </summary>
    /// <typeparam name="T">The plain-data struct to store. See <see cref="RegisterComponent{T}(string?)"/>.</typeparam>
    /// <param name="fields">Where the fields are. May be empty, which is the undescribed case.</param>
    /// <param name="name">Display name; defaults to the type name.</param>
    /// <exception cref="AbyssException">The table does not fit the component it describes.</exception>
    public ComponentType<T> RegisterComponent<T>(ReadOnlySpan<ComponentFieldSpec> fields, string? name = null)
        where T : unmanaged =>
        RegisterComponent<T>(fields, [], name);

    /// <summary>
    /// Registers a component with its field table and how an inspector shows the fields: what
    /// <see cref="AbyssComponentAttribute"/>'s generator calls, with <see cref="RangeAttribute"/>,
    /// <see cref="TooltipAttribute"/> and <see cref="HideInInspectorAttribute"/>. The hints stay on this
    /// side (<see cref="HintsOf"/>), checked first: one naming no field, or a range on no number, is refused.
    /// </summary>
    /// <typeparam name="T">The plain-data struct to store. See <see cref="RegisterComponent{T}(string?)"/>.</typeparam>
    /// <param name="fields">Where the fields are. May be empty, which is the undescribed case.</param>
    /// <param name="hints">How to show them. May be empty.</param>
    /// <param name="name">Display name; defaults to the type name.</param>
    /// <exception cref="ArgumentException">A hint does not fit the fields.</exception>
    /// <exception cref="AbyssException">The table does not fit the component it describes.</exception>
    public ComponentType<T> RegisterComponent<T>(
        ReadOnlySpan<ComponentFieldSpec> fields,
        ReadOnlySpan<FieldHint> hints,
        string? name = null)
        where T : unmanaged
    {
        ThrowIfDisposed();
        CheckHints(fields, hints);

        // Every name in one buffer rather than one allocation each: the engine reads them all
        // during the call and copies what it keeps, so they only have to survive until it returns.
        byte[] names = new byte[fields.Length == 0 ? 1 : NamesLength(fields)];
        var descriptors = new NativeFieldDescriptor[fields.Length];

        uint id;
        fixed (byte* held = names)
        fixed (NativeFieldDescriptor* table = descriptors)
        {
            FillTable(fields, held, table);
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_component_register_described(
                    _handle,
                    name ?? typeof(T).Name,
                    (uint)sizeof(T),
                    (uint)AlignmentOf<T>(),
                    table,
                    (uint)fields.Length,
                    &id),
                nameof(AbyssFfi.abyss_component_register_described));
        }

        // Which fields are turns, which the engine cannot tell from four numbers by the table: said
        // each time, so a component built again with its turn taken away has none.
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_set_turns(_handle, id, string.Join('\n', hints.ToArray().Where(hint => hint.Turn).Select(hint => hint.Field))),
            nameof(AbyssFfi.abyss_component_set_turns));

        if (hints.Length > 0)
        {
            _hints[id] = [.. hints.ToArray().Select(Kept)];
        }

        // Read off the type as it is registered, so a component built again with the attribute
        // added or taken away is registered as it now says.
        if (typeof(T).IsDefined(typeof(SerializeAllFieldsAttribute), inherit: false))
        {
            _serializesAllFields.Add(id);
        }

        if (_registered.TryAdd(typeof(T), id))
        {
            _formerlyDeclared = null;
        }

        ComponentsVersion++;
        return new ComponentType<T>(id);
    }

    /// <summary>
    /// Registers <typeparamref name="T"/> with a field table, hints, and what a new value starts as:
    /// <paramref name="start"/>, made by the struct's constructor, so its field initializers are what
    /// Add Component, a scene load and a spawn give it.
    /// </summary>
    /// <typeparam name="T">The plain-data struct to store.</typeparam>
    /// <param name="fields">Where the fields are.</param>
    /// <param name="hints">How to show them.</param>
    /// <param name="name">Display name; defaults to the type name.</param>
    /// <param name="start">A new value of it, as it starts.</param>
    /// <exception cref="ArgumentException">A hint does not fit the fields.</exception>
    /// <exception cref="AbyssException">The table does not fit the component it describes.</exception>
    public ComponentType<T> RegisterComponent<T>(
        ReadOnlySpan<ComponentFieldSpec> fields,
        ReadOnlySpan<FieldHint> hints,
        string? name,
        in T start)
        where T : unmanaged
    {
        ComponentType<T> type = RegisterComponent<T>(fields, hints, name);
        SetComponentStart(type, start);
        return type;
    }

    /// <summary>
    /// Says what a new value of a component declared from C# starts as: <paramref name="start"/>,
    /// from then on; all zero is the same as saying nothing. See
    /// <see cref="RegisterComponent{T}(ReadOnlySpan{ComponentFieldSpec}, ReadOnlySpan{FieldHint}, string?, in T)"/>.
    /// </summary>
    /// <exception cref="AbyssException">The component is the engine's, whose start its own type makes.</exception>
    public void SetComponentStart<T>(ComponentType<T> type, in T start)
        where T : unmanaged
    {
        ThrowIfDisposed();
        T value = start;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_set_start(_handle, type.Id.Value, (byte*)&value, (uint)sizeof(T)),
            nameof(AbyssFfi.abyss_component_set_start));

        // Kept on this side too, for the spawns and adds a command buffer fills before the engine sees them.
        ReadOnlySpan<byte> bytes = new(&value, sizeof(T));
        if (bytes.ContainsAnyExcept((byte)0))
        {
            _starts[type.Id.Value] = bytes.ToArray();
        }
        else
        {
            _starts.Remove(type.Id.Value);
        }
    }

    /// <summary>A number that changes whenever a component is registered with a field table, for an editor to see what curves can name has.</summary>
    public int ComponentsVersion { get; private set; }

    /// <summary>
    /// The fields a clip's curve can write, each <c>Component.Field</c>: every number and flag of a
    /// component declared from C# with a field table - the newest registration of each name, an
    /// animation event's struct and a project's settings left out - in the order of their names. A
    /// turn (<see cref="FieldHint.Turn"/>) is its X, Y and Z, its angles in degrees, and never its W: a
    /// number of a quaternion keyed alone is no turn. See <see cref="CurveTurns"/>.
    /// </summary>
    public IReadOnlyList<string> CurveFields()
    {
        ThrowIfDisposed();
        var fields = new List<string>();
        foreach ((string name, ComponentId component) in CurveComponents())
        {
            if (LayoutOf(component) is not { } layout)
            {
                continue;
            }

            IReadOnlyList<FieldHint> hints = HintsOf(component);
            fields.AddRange(layout.Fields
                .Where(field => field.Count == 1 && field.Kind != FieldKind.Text
                    && !hints.Any(hint => hint.Turn && field.Name == hint.Field + ".W"))
                .Select(field => $"{name}.{field.Name}"));
        }

        return fields;
    }

    /// <summary>
    /// The game's turns a clip's curves key, each <c>Component.Field</c> (<see cref="FieldHint.Turn"/>):
    /// every Quaternion field of a component <see cref="CurveFields"/> lists, keyed by its X, Y and Z
    /// there, its angles in degrees, or by orientations naming it; in the order of their names.
    /// </summary>
    public IReadOnlyList<string> CurveTurns()
    {
        ThrowIfDisposed();
        return [.. CurveComponents().SelectMany(each => HintsOf(each.Value).Where(hint => hint.Turn).Select(hint => $"{each.Key}.{hint.Field}"))];
    }

    /// <summary>
    /// The components a clip's curves can write, by name, the newest registration of each: those declared
    /// from C#, but an animation event's struct, a project's settings, a data asset's and a window's state,
    /// and the engine's own, a scene file's bookkeeping (<see cref="Scenes.SceneEntityId"/>), which no
    /// clip animates.
    /// </summary>
    private SortedDictionary<string, ComponentId> CurveComponents()
    {
        var named = new SortedDictionary<string, ComponentId>(StringComparer.Ordinal);
        foreach ((Type type, uint id) in _registered)
        {
            if (type.Assembly == typeof(World).Assembly)
            {
                continue;
            }

            var component = new ComponentId(id);
            string name = NameOf(component);
            if (!_animationEvents.ContainsKey(name) && !IsSettingsComponent(name) && !IsDataAssetComponent(name) && !IsWindowStateComponent(name) && (!named.TryGetValue(name, out ComponentId kept) || kept.Value < id))
            {
                named[name] = component;
            }
        }

        return named;
    }

    /// <summary>
    /// What a component's author said about its fields, how they are shown and what they were called
    /// before: C# attributes on one declared here, Bevy custom attributes on a Rust one
    /// (<c>#[reflect(@Range(0.0, 1.0))]</c>); empty for one that said nothing. See <see cref="FieldHint"/>.
    /// </summary>
    /// <param name="component">Which component.</param>
    /// <exception cref="AbyssException">The id names no component.</exception>
    public IReadOnlyList<FieldHint> HintsOf(ComponentId component)
    {
        ThrowIfDisposed();

        if (_hints.TryGetValue(component.Value, out FieldHint[]? hints))
        {
            return hints;
        }

        if (_engineHints.TryGetValue(component.Value, out FieldHint[]? known))
        {
            return known;
        }

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_component_hints(_handle, component.Value, output, capacity, written),
            nameof(AbyssFfi.abyss_component_hints));

        FieldHint[] said = FieldHint.FromEngine(text);
        _engineHints[component.Value] = said;
        return said;
    }

    /// <summary>
    /// Takes <paramref name="hints"/> as what the engine says of a component's fields: for tests, as the
    /// engine's own library declares no Rust component whose fields say anything.
    /// </summary>
    internal void SayHints(ComponentId component, params FieldHint[] hints) =>
        _engineHints[component.Value] = hints;

    /// <summary>Refuses a hint the fields cannot bear, before anything is registered.</summary>
    private static void CheckHints(ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints)
    {
        foreach (FieldHint hint in hints)
        {
            ArgumentNullException.ThrowIfNull(hint, nameof(hints));

            ComponentFieldSpec? exact = null;
            bool covers = false;
            foreach (ComponentFieldSpec field in fields)
            {
                if (hint.Covers(field.Name))
                {
                    covers = true;
                    if (field.Name.Length == hint.Field.Length)
                    {
                        exact = field;
                    }
                }
            }

            if (!covers)
            {
                throw new ArgumentException($"A hint names '{hint.Field}', which is no field and no part of one.", nameof(hints));
            }

            ArgumentNullException.ThrowIfNull(hint.FormerNames, nameof(hints));
            foreach (string former in hint.FormerNames)
            {
                // A name the field had, which a file or an older build of the component may hold:
                // nothing a load could look for is no rename.
                if (string.IsNullOrEmpty(former) || former.StartsWith('.') || former.EndsWith('.'))
                {
                    throw new ArgumentException($"'{hint.Field}' says it was called '{former}', which is no name.", nameof(hints));
                }
            }

            // A fixed list has a count, and room for at least one item.
            if (hint.List != 0)
            {
                string count = FieldHint.CountOf(hint.Field);
                if (hint.List < 0 || exact is not null || !fields.ToArray().Any(field => field.Name == count && field is { Kind: FieldKind.I32, Count: 1 }))
                {
                    throw new ArgumentException($"'{hint.Field}' says it is a list of {hint.List} but has no count, '{count}', of its own.", nameof(hints));
                }
            }

            // An entity is one number of eight bytes, as an EntityRef holds it.
            if (hint.Entity && exact is not { Kind: FieldKind.U64, Count: 1 })
            {
                throw new ArgumentException($"'{hint.Field}' says it names an entity but is not one whole number of eight bytes.", nameof(hints));
            }

            // A string of the game's is three numbers of eight bytes, as a LocalizedString holds it.
            if (hint.Localized && exact is not { Kind: FieldKind.U64, Count: 3 })
            {
                throw new ArgumentException($"'{hint.Field}' says it names a string of the game's but is not three whole numbers of eight bytes.", nameof(hints));
            }

            // An enum's values are a whole number's, one of them, each with a name.
            ArgumentNullException.ThrowIfNull(hint.Choices, nameof(hints));
            if (hint.Choices.Count > 0 || hint.Flags)
            {
                if (exact is not { } held || held.Kind is FieldKind.Bool or FieldKind.F32 or FieldKind.F64 || held.Count != 1)
                {
                    throw new ArgumentException($"'{hint.Field}' names values to choose from but is not a whole number.", nameof(hints));
                }

                if (hint.Choices.Any(choice => string.IsNullOrEmpty(choice.Name)))
                {
                    throw new ArgumentException($"'{hint.Field}' has a value to choose from with no name.", nameof(hints));
                }
            }

            if (hint.Range is not { } range)
            {
                continue;
            }

            if (exact is not { } number || number.Kind is FieldKind.Bool or FieldKind.Text || number.Count != 1)
            {
                throw new ArgumentException($"'{hint.Field}' has a range but is not a number.", nameof(hints));
            }

            if (!range.IsValid || range.For(number.Kind) is null)
            {
                throw new ArgumentException(
                    $"'{hint.Field}' has a range from {range.Min} to {range.Max}, which holds no value a {number.Kind} field can.",
                    nameof(hints));
            }
        }
    }

    /// <summary>
    /// Binds a component the engine declares in Rust, checking this side's mirror has its size and
    /// alignment. Not enough for a <c>#[repr(Rust)]</c> type of Bevy's, which the compiler reorders: its
    /// caller checks the offsets too, as <see cref="Transform"/> does against <see cref="LayoutOf(string)"/>.
    /// </summary>
    /// <typeparam name="T">The mirror struct. Must match the engine's layout exactly.</typeparam>
    /// <param name="name">The name the engine registered it under.</param>
    /// <exception cref="InvalidOperationException">The mirror does not match.</exception>
    public ComponentType<T> EngineComponent<T>(string name)
        where T : unmanaged
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        uint id;
        uint size;
        uint align;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_engine_component_lookup(_handle, name, &id, &size, &align),
            nameof(AbyssFfi.abyss_engine_component_lookup));

        if (size != (uint)sizeof(T) || align != (uint)AlignmentOf<T>())
        {
            throw new InvalidOperationException(
                $"The engine's '{name}' is {size} bytes aligned to {align}, but {typeof(T).Name} " +
                $"is {sizeof(T)} bytes aligned to {AlignmentOf<T>()}. The managed mirror has " +
                "drifted from the Rust declaration.");
        }

        return new ComponentType<T>(id);
    }

    /// <summary>
    /// Finds a component by name and reads where its fields sit, as the Rust compiler laid them out: any
    /// component, the engine's, one declared from C#, or any Bevy's type registry knows
    /// (<c>#[reflect(Component)]</c>). Read and write the values with <see cref="Chunk.GetFieldView{T}"/>;
    /// a mirror (<see cref="EngineComponent{T}"/>) is faster where there is one. A component with nothing
    /// describable in it, such as a Rust enum, has no fields.
    /// </summary>
    /// <param name="name">
    /// The component's name: the engine's, a declared one, Bevy's short name, or the full Rust type
    /// path where two types share a short one.
    /// </param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ComponentNotFound"/> when nothing answers to the name.
    /// </exception>
    public ComponentLayout LayoutOf(string name)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        uint id;
        uint size;
        uint align;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_lookup(_handle, name, &id, &size, &align),
            nameof(AbyssFfi.abyss_component_lookup));

        return ComponentLayout.LoadById(_handle, name, new ComponentId(id), (int)size);
    }

    /// <summary>
    /// Reads the keyboard and mouse as the game has them into one snapshot, once a frame: reading it
    /// twice in a frame gives the same answer, as "pressed this frame" is Bevy's own bookkeeping. All
    /// zero with no window.
    /// </summary>
    /// <remarks>
    /// A game on its own has them all, its cursor in its window. A game the editor plays has them only
    /// while the Game view has them - none of the keys typed into the editor's fields - and its cursor
    /// where it is over the game's picture, in the game's logical pixels, as its input actions and
    /// <see cref="PlayerInput.Pointer"/> do.
    /// </remarks>
    public InputState ReadInput()
    {
        ThrowIfDisposed();

        InputState state;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_read(_handle, &state),
            nameof(AbyssFfi.abyss_input_read));

        return state;
    }

    /// <summary>
    /// <see cref="ReadInput"/>, of the primary window's keyboard and mouse whoever they are for: what
    /// an editor drawing its own interface reads, its cursor in the window.
    /// </summary>
    public InputState ReadWindowInput()
    {
        ThrowIfDisposed();

        InputState state;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_read_window(_handle, &state),
            nameof(AbyssFfi.abyss_input_read_window));

        return state;
    }

    /// <summary>
    /// The camera and light the renderer spawned, or <c>null</c> if rendering is not enabled: ordinary
    /// entities, moved by writing their <see cref="Transform"/>.
    /// </summary>
    public (ulong Camera, ulong Light)? RenderEntities()
    {
        ThrowIfDisposed();

        ulong camera;
        ulong light;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_entities(_handle, &camera, &light, &found),
            nameof(AbyssFfi.abyss_render_entities));

        return found == 0 ? null : (camera, light);
    }

    /// <summary>
    /// How many entities the renderer drew on the last frame: those Bevy's <c>ViewVisibility</c> marks as
    /// passing culling for some view, a shadow-casting light's included.
    /// </summary>
    public uint VisibleCount()
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_visible_count(_handle, &count),
            nameof(AbyssFfi.abyss_render_visible_count));

        return count;
    }

    /// <summary>
    /// Has the engine's camera project as the Scene panel asks: in perspective, or orthographic for
    /// a field of view of zero. Writes nothing where it projects so already, so it may be asked
    /// every frame.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.NoRenderer"/> where nothing renders, and
    /// <see cref="AbyssStatus.InvalidProjection"/> for a projection that projects nothing.
    /// </exception>
    public void SetCameraProjection(in SceneProjection projection)
    {
        ThrowIfDisposed();

        fixed (SceneProjection* asked = &projection)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_render_set_projection(_handle, asked),
                nameof(AbyssFfi.abyss_render_set_projection));
        }
    }

    /// <summary>
    /// Has a camera of the game's - a scene's camera, an entity with a <c>Camera3d</c> or
    /// <c>Camera2d</c> - project as <paramref name="projection"/> says: its field of view, where it
    /// stops drawing near and far, or orthographic for a field of view of zero.
    /// <c>world.SetProjection(camera, SceneProjection.Perspective(70f, 0.05f, 600f))</c>. Writes
    /// nothing where it projects so already, so it may be asked every frame.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidProjection"/> for an entity that is no camera, or a projection
    /// that projects nothing: a field of view not between 0 and 180 degrees, a perspective near
    /// plane at or behind the camera, a far plane no further than the near one.
    /// </exception>
    public void SetProjection(ulong camera, in SceneProjection projection)
    {
        ThrowIfDisposed();

        fixed (SceneProjection* asked = &projection)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_camera_set_projection(_handle, camera, asked),
                nameof(AbyssFfi.abyss_camera_set_projection));
        }
    }

    /// <summary>How a camera of the game's projects; see <see cref="SetProjection(ulong, in SceneProjection)"/>.</summary>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidProjection"/> for an entity that is no camera.</exception>
    public SceneProjection ProjectionOf(ulong camera)
    {
        ThrowIfDisposed();

        SceneProjection projection;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_camera_projection(_handle, camera, &projection),
            nameof(AbyssFfi.abyss_camera_projection));
        return projection;
    }

    /// <summary>
    /// Confines the engine's camera to a rectangle of the window, or fills the window: what puts the
    /// game in the space an editor's panels leave rather than behind them. The interface still draws
    /// over the whole window.
    /// </summary>
    /// <param name="rect">
    /// Where the game is drawn, in physical pixels (a caller laying out in logical ones converts with
    /// <see cref="WindowSize"/>'s scale), or null to fill the window. One with no pixels is refused.
    /// </param>
    public void SetCameraViewport((uint X, uint Y, uint Width, uint Height)? rect)
    {
        ThrowIfDisposed();

        (uint x, uint y, uint width, uint height) = rect ?? (0u, 0u, 0u, 0u);

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_set_viewport(
                _handle,
                x,
                y,
                width,
                height,
                rect is null ? 0u : 1u),
            nameof(AbyssFfi.abyss_render_set_viewport));
    }

    /// <summary>Everything typed for the game since the last call: Unicode scalar values in the order they were typed.</summary>
    /// <remarks>
    /// Each character is reported once: the engine keeps a position, so a skipped frame's characters
    /// come with the next call. Enter, Tab and Backspace are not here but in <see cref="ReadInput"/>,
    /// where a text field handles them, so a confirmed name never gets a newline. A game the editor
    /// plays is typed nothing while the Game view does not have the keyboard, as <see cref="ReadInput"/>;
    /// what was typed then is not kept for it.
    /// </remarks>
    /// <returns>
    /// The characters, over memory the engine owns, valid until the next call or until the world is
    /// disposed: copy what you keep.
    /// </returns>
    public ReadOnlySpan<uint> ReadText()
    {
        ThrowIfDisposed();

        uint* characters;
        uint count;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_text(_handle, &characters, &count),
            nameof(AbyssFfi.abyss_input_text));

        return new ReadOnlySpan<uint>(characters, (int)count);
    }

    /// <summary>
    /// <see cref="ReadText"/>, of everything typed into the primary window whoever it is for: what an
    /// editor's own fields are typed into, read apart from the game's, so each has every character once.
    /// </summary>
    /// <returns>The characters, over memory the engine owns, valid until the next call or until the world is disposed.</returns>
    public ReadOnlySpan<uint> ReadWindowText()
    {
        ThrowIfDisposed();

        uint* characters;
        uint count;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_text_window(_handle, &characters, &count),
            nameof(AbyssFfi.abyss_input_text_window));

        return new ReadOnlySpan<uint>(characters, (int)count);
    }

    /// <summary>
    /// Every key that went down or came up for the game since the last call, in order: what
    /// <see cref="ReadInput"/>'s snapshot cannot say, as Ctrl+A then Shift+X in one frame reads there like
    /// Ctrl+Shift+A. Each once; repeats and keys the engine does not name are left out, and in a game the
    /// editor plays, those while the Game view does not have the keyboard.
    /// </summary>
    /// <returns>The events, over memory the engine owns, valid until the next call or until the world is disposed.</returns>
    public ReadOnlySpan<KeyEvent> ReadKeys()
    {
        ThrowIfDisposed();

        void* events;
        uint count;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_keys(_handle, &events, &count),
            nameof(AbyssFfi.abyss_input_keys));

        return new ReadOnlySpan<KeyEvent>(events, (int)count);
    }

    /// <summary>
    /// <see cref="ReadKeys"/>, of every key in the primary window whoever it is for: what an editor's
    /// shortcuts read, apart from the game's.
    /// </summary>
    /// <returns>The events, over memory the engine owns, valid until the next call or until the world is disposed.</returns>
    public ReadOnlySpan<KeyEvent> ReadWindowKeys()
    {
        ThrowIfDisposed();

        void* events;
        uint count;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_keys_window(_handle, &events, &count),
            nameof(AbyssFfi.abyss_input_keys_window));

        return new ReadOnlySpan<KeyEvent>(events, (int)count);
    }

    /// <summary>
    /// Every file dragged over one of the world's windows, or dropped on one, since the last call, in
    /// the platform's order: each file <see cref="FileDropKind.Hovered"/>, then <see cref="FileDropKind.Dropped"/>
    /// or one <see cref="FileDropKind.Canceled"/>. The platform does not say where a file was let go of
    /// (<c>abyss_core::input::FileDropStream</c>). Empty with no window.
    /// </summary>
    public IReadOnlyList<FileDrop> ReadFileDrops()
    {
        ThrowIfDisposed();

        NativeFileDrop* drops;
        uint count;
        byte* paths;
        uint length;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_file_drops(_handle, &drops, &count, &paths, &length),
            nameof(AbyssFfi.abyss_input_file_drops));

        return count == 0
            ? []
            : DecodeFileDrops(new ReadOnlySpan<NativeFileDrop>(drops, (int)count), new ReadOnlySpan<byte>(paths, (int)length));
    }

    /// <summary>What the engine's entries and the block of their paths say, as C# values.</summary>
    /// <remarks>Apart from the read so that it can be tested with entries a test wrote, as a window cannot be.</remarks>
    internal static FileDrop[] DecodeFileDrops(ReadOnlySpan<NativeFileDrop> drops, ReadOnlySpan<byte> paths)
    {
        var read = new FileDrop[drops.Length];
        for (int at = 0; at < read.Length; at++)
        {
            NativeFileDrop drop = drops[at];
            string path = Encoding.UTF8.GetString(paths.Slice((int)drop.PathStart, (int)drop.PathLength));
            read[at] = new FileDrop((FileDropKind)drop.Kind, path);
        }

        return read;
    }

    /// <summary>
    /// How big the window is in logical pixels, which layout and the cursor use, and how many physical
    /// pixels one of those is, which a font atlas is built at; null until the window exists, after the
    /// first frame.
    /// </summary>
    public (float Width, float Height, float Scale)? WindowSize()
    {
        ThrowIfDisposed();

        float width;
        float height;
        float scale;
        uint found;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_size(_handle, &width, &height, &scale, &found),
            nameof(AbyssFfi.abyss_window_size));

        return found != 0 ? (width, height, scale) : null;
    }

    /// <summary>
    /// Puts a PNG icon on the window, which is not the executable's icon a file browser shows. False
    /// before the window exists, the first frame, so a frame loop asks again next frame.
    /// </summary>
    /// <param name="path">The PNG to read.</param>
    /// <returns>Whether the window existed and took it.</returns>
    /// <exception cref="AbyssException">If the file cannot be read or decoded.</exception>
    public bool SetWindowIcon(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ThrowIfDisposed();

        uint applied;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_set_icon(_handle, path, &applied),
            nameof(AbyssFfi.abyss_window_set_icon));

        return applied != 0;
    }

    /// <summary>
    /// Puts the executable's own icon on the window - the one a build writes into a built game -
    /// at the title bar's size and the taskbar's. Returns whether it was set: false before the
    /// window exists, so it is asked again on a later frame; elsewhere than Windows there is nothing
    /// to set, and it is true.
    /// </summary>
    /// <exception cref="AbyssException">The executable carries no icon.</exception>
    public bool SetWindowIconFromExecutable()
    {
        ThrowIfDisposed();

        uint applied;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_set_icon_from_executable(_handle, &applied),
            nameof(AbyssFfi.abyss_window_set_icon_from_executable));

        return applied != 0;
    }

    // ---------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Installs the camera painted triangles are drawn by, and the white texture. Safe to call more than
    /// once; needs assets but not a renderer, so painting is testable without a window.
    /// </summary>
    /// <returns>The camera entity, an ordinary entity.</returns>
    public ulong EnablePainting()
    {
        ThrowIfDisposed();

        ulong camera;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_paint_enable(_handle, &camera),
            nameof(AbyssFfi.abyss_paint_enable));

        RefreshVersion();
        return camera;
    }

    /// <summary>
    /// Puts an RGBA image where batches naming <paramref name="id"/> find it; replacing an id keeps the
    /// image, so what was drawn with it needs no rebuilding, as a font atlas remade at another size.
    /// </summary>
    /// <param name="id">What batches name: any number but <see cref="uint.MaxValue"/>, the engine's.</param>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="pixels">Exactly <c>width * height * 4</c> bytes, red first; anything else is refused.</param>
    public void SetPaintTexture(uint id, uint width, uint height, ReadOnlySpan<byte> pixels) =>
        SetPaintTexture(id, width, height, pixels, nearest: false);

    /// <summary>
    /// <see cref="SetPaintTexture(uint, uint, uint, ReadOnlySpan{byte})"/>, its pixels drawn as
    /// squares however large it is drawn where <paramref name="nearest"/> says so, rather than
    /// smoothed: an image whose Filter Mode is Point, as the Sprite Editor draws it.
    /// </summary>
    public void SetPaintTexture(uint id, uint width, uint height, ReadOnlySpan<byte> pixels, bool nearest)
    {
        ThrowIfDisposed();

        fixed (byte* data = pixels)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_paint_texture_sampled(_handle, id, width, height, data, (uint)pixels.Length, nearest ? (byte)1 : (byte)0),
                nameof(AbyssFfi.abyss_paint_texture_sampled));
        }

        RefreshVersion();
    }

    /// <summary>Draws one frame of triangles, in one crossing however many controls it has.</summary>
    /// <param name="vertices">Every vertex of the frame.</param>
    /// <param name="indices">Triangle indices into <paramref name="vertices"/>.</param>
    /// <param name="batches">The draw commands, in the order they are drawn, which is the whole of the z order.</param>
    /// <returns>
    /// How many triangles reached a mesh, after clipping removed some and cut others: what tells a
    /// frame clipped away from one that never arrived.
    /// </returns>
    public uint Paint(
        ReadOnlySpan<PaintVertex> vertices,
        ReadOnlySpan<uint> indices,
        ReadOnlySpan<PaintBatch> batches)
    {
        ThrowIfDisposed();

        uint drawn;

        fixed (PaintVertex* vertex = vertices)
        fixed (uint* index = indices)
        fixed (PaintBatch* batch = batches)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_paint_submit(
                    _handle,
                    vertex,
                    (uint)vertices.Length,
                    index,
                    (uint)indices.Length,
                    batch,
                    (uint)batches.Length,
                    &drawn),
                nameof(AbyssFfi.abyss_paint_submit));
        }

        // A frame can add a pooled entity, which is a structural change like any other.
        RefreshVersion();
        return drawn;
    }

    /// <summary>
    /// How many draw calls the last painted frame needed: one for an interface with a single texture,
    /// one more for each texture added.
    /// </summary>
    public uint PaintDrawCalls()
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_paint_draw_calls(_handle, &count),
            nameof(AbyssFfi.abyss_paint_draw_calls));

        return count;
    }

    // ---------------------------------------------------------------------------------------
    // Inspection
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Fills <paramref name="into"/> with a page of this world's entities, in id order, the engine's own
    /// included. Walks and sorts every entity: not for every frame on a large world.
    /// </summary>
    /// <param name="skip">How many entities to pass over before filling the buffer.</param>
    /// <param name="into">Where the page goes. May be empty to ask only for the total.</param>
    /// <param name="total">How many entities the world holds altogether.</param>
    /// <returns>How many were written.</returns>
    public int Entities(int skip, Span<EntityRow> into, out int total)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(skip);

        uint written;
        uint all;
        fixed (EntityRow* buffer = into)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_entities(
                    _handle,
                    (uint)skip,
                    buffer,
                    (uint)into.Length,
                    &written,
                    &all),
                nameof(AbyssFfi.abyss_world_entities));
        }

        total = (int)all;
        return (int)written;
    }

    /// <summary>The components an entity carries, in a stable order.</summary>
    /// <exception cref="AbyssException">The entity is gone or never existed.</exception>
    public ComponentId[] ComponentsOf(ulong entity)
    {
        ThrowIfDisposed();

        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_components(_handle, entity, null, 0, &written, &total),
            nameof(AbyssFfi.abyss_entity_components));

        if (total == 0)
        {
            return [];
        }

        var ids = new uint[total];
        fixed (uint* buffer = ids)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_components(_handle, entity, buffer, total, &written, &total),
                nameof(AbyssFfi.abyss_entity_components));
        }

        var components = new ComponentId[written];
        for (int i = 0; i < written; i++)
        {
            components[i] = new ComponentId(ids[i]);
        }

        return components;
    }

    /// <summary>
    /// The components every entity in one archetype carries, in <see cref="ComponentsOf"/>'s order: what a
    /// list asks instead of <see cref="ComponentsOf"/> for each entity. Kept for the world's life, as Bevy
    /// never changes what an archetype holds.
    /// </summary>
    /// <param name="archetype">A number from <see cref="EntityRow.Archetype"/>.</param>
    /// <exception cref="AbyssException">The number names no archetype this world has built.</exception>
    public ComponentId[] ArchetypeComponents(uint archetype)
    {
        ThrowIfDisposed();

        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_archetype_components(_handle, archetype, null, 0, &written, &total),
            nameof(AbyssFfi.abyss_archetype_components));

        if (total == 0)
        {
            return [];
        }

        var ids = new uint[total];
        fixed (uint* buffer = ids)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_archetype_components(_handle, archetype, buffer, total, &written, &total),
                nameof(AbyssFfi.abyss_archetype_components));
        }

        var components = new ComponentId[written];
        for (int i = 0; i < written; i++)
        {
            components[i] = new ComponentId(ids[i]);
        }

        return components;
    }

    /// <summary>
    /// What Bevy puts on an entity along with a component: the components it requires, and theirs
    /// (a <c>Transform</c> brings <c>GlobalTransform</c>). The type's answer, the same for every entity.
    /// </summary>
    /// <exception cref="AbyssException">The id names nothing.</exception>
    public ComponentId[] Requires(ComponentId component)
    {
        ThrowIfDisposed();

        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_requires(_handle, component.Value, null, 0, &written, &total),
            nameof(AbyssFfi.abyss_component_requires));

        if (total == 0)
        {
            return [];
        }

        var ids = new uint[total];
        fixed (uint* buffer = ids)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_component_requires(_handle, component.Value, buffer, total, &written, &total),
                nameof(AbyssFfi.abyss_component_requires));
        }

        var required = new ComponentId[written];
        for (int i = 0; i < written; i++)
        {
            required[i] = new ComponentId(ids[i]);
        }

        return required;
    }

    /// <summary>
    /// What a load would give each of <paramref name="asked"/> by itself, field by field, were the entity
    /// built from <paramref name="roots"/> as a load builds it: what a scene need not write down.
    /// </summary>
    /// <remarks>
    /// Bevy is asked, not the types' defaults, as a requirement can give a value of its own: an empty
    /// entity is given the roots, compared field by field and enum by enum, and taken away again, its
    /// hooks run as for a load. Of an enum that differs, its variant with only the fields the load does
    /// not give (<see cref="ComponentGiven.Differences"/>). Structural: every chunk resolved before is stale.
    /// </remarks>
    /// <param name="entity">The entity whose values are asked about.</param>
    /// <param name="roots">What a load adds to it, in the order it adds them.</param>
    /// <param name="asked">What to answer for: any component, a root or what might come with one.</param>
    /// <returns>One answer for each of <paramref name="asked"/>, in order.</returns>
    /// <exception cref="AbyssException">The entity is gone, or an id names nothing.</exception>
    public ComponentGiven[] Given(ulong entity, ReadOnlySpan<ComponentId> roots, ReadOnlySpan<ComponentId> asked)
    {
        ThrowIfDisposed();

        if (asked.IsEmpty)
        {
            return [];
        }

        Span<uint> rootIds = roots.Length <= 64 ? stackalloc uint[roots.Length] : new uint[roots.Length];
        for (int i = 0; i < roots.Length; i++)
        {
            rootIds[i] = roots[i].Value;
        }

        // What the answer is laid out by: each component's fields and enums, in the engine's order.
        var names = new List<string>[asked.Length];
        uint[] askedIds = new uint[asked.Length];
        int length = 0;

        for (int i = 0; i < asked.Length; i++)
        {
            askedIds[i] = asked[i].Value;
            names[i] = [];

            if (LayoutOf(asked[i]) is ComponentLayout layout)
            {
                names[i].AddRange(layout.Fields.Select(static field => field.Name));
            }

            names[i].AddRange(ChoicesOf(asked[i]).Select(static choice => choice.Path));
            length += 1 + names[i].Count;
        }

        var answer = new byte[length];
        uint total = 0;

        // What differs of each enum comes as text beside the bytes, and seldom runs past this. A
        // longer one is asked for again with room for it, which asks Bevy again.
        var differences = new byte[1024];
        uint needed = 0;

        for (int asking = 0; asking < 2; asking++)
        {
            fixed (uint* rootBuffer = rootIds)
            fixed (uint* askedBuffer = askedIds)
            fixed (byte* written = answer)
            fixed (byte* text = differences)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_entity_given(
                        _handle,
                        entity,
                        rootBuffer,
                        (uint)roots.Length,
                        askedBuffer,
                        (uint)asked.Length,
                        written,
                        (uint)answer.Length,
                        &total,
                        text,
                        (uint)differences.Length,
                        &needed),
                    nameof(AbyssFfi.abyss_entity_given));
            }

            if (needed <= differences.Length)
            {
                break;
            }

            differences = new byte[needed];
        }

        RefreshVersion();

        if (total != answer.Length)
        {
            throw new InvalidOperationException(
                $"The engine answered {total} bytes about what a load gives, where the components' fields and enums make {answer.Length}.");
        }

        using var parts = JsonDocument.Parse(differences.AsMemory(0, (int)needed - 1));

        if (parts.RootElement.GetArrayLength() != asked.Length)
        {
            throw new InvalidOperationException(
                $"The engine answered what differs of {parts.RootElement.GetArrayLength()} components' enums, where {asked.Length} were asked about.");
        }

        var given = new ComponentGiven[asked.Length];
        int at = 0;

        for (int i = 0; i < asked.Length; i++)
        {
            bool brought = answer[at++] != 0;
            var same = new HashSet<string>(StringComparer.Ordinal);

            foreach (string name in names[i])
            {
                if (answer[at++] != 0)
                {
                    same.Add(name);
                }
            }

            // Each as the engine wrote it, so a variant's fields stay in the order its type
            // declares them.
            var differ = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (JsonProperty part in parts.RootElement[i].EnumerateObject())
            {
                differ[part.Name] = part.Value.GetRawText();
            }

            given[i] = new ComponentGiven(brought, same, differ);
        }

        return given;
    }

    /// <summary>
    /// What a new value of a component made from bytes starts as, which a scene load and
    /// <see cref="AddComponent"/> give it: the engine's default for its own (a transform's identity), the
    /// field initializers for one declared from C#, else zero.
    /// </summary>
    /// <param name="component">A component whose values are made from bytes, see <see cref="ComponentTraits.PlainData"/>; or a list, whose start is a new item's.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ComponentNotPlainData"/> for one that is not, whose own type makes it.
    /// </exception>
    public byte[] StartOf(ComponentId component)
    {
        ThrowIfDisposed();

        // An id that names nothing has no size, and the engine says why it has no start either. A
        // list's is a new item's.
        var bytes = new byte[ListLayoutOf(component)?.ItemSize ?? SizeOf(component) ?? 0];
        byte none = 0;

        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_component_start(_handle, component.Value, bytes.Length == 0 ? &none : buffer, (uint)bytes.Length),
                nameof(AbyssFfi.abyss_component_start));
        }

        return bytes;
    }

    /// <summary>
    /// Whether a scene writes every field of a component, even one a load would give the same
    /// value: it is marked <see cref="SerializeAllFieldsAttribute"/>, or its Rust type
    /// <c>#[reflect(SerializeAllFields)]</c>.
    /// </summary>
    /// <param name="component">Which component.</param>
    public bool SerializesAllFields(ComponentId component)
    {
        ThrowIfDisposed();
        return _serializesAllFields.Contains(component.Value)
            || (TraitsOf(component) & ComponentTraits.SerializesAllFields) != 0;
    }

    /// <summary>What an entity is called (Bevy's <c>Name</c>), or <c>null</c> if nothing named it. See <see cref="SetEntityName"/>.</summary>
    /// <exception cref="AbyssException">The world does not hold that entity.</exception>
    public string? EntityName(ulong entity)
    {
        ThrowIfDisposed();

        // Asked for with a buffer already in hand rather than probing first, because a hierarchy
        // panel asks this of every entity it lists, ten times a second. Almost every name fits,
        // so the second call is the rare path rather than half of them.
        uint needed;
        uint found;
        Span<byte> bytes = stackalloc byte[128];

        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_name(_handle, entity, buffer, (uint)bytes.Length, &needed, &found),
                nameof(AbyssFfi.abyss_entity_name));
        }

        if (found == 0)
        {
            return null;
        }

        if (needed <= 1)
        {
            return string.Empty;
        }

        if (needed > bytes.Length)
        {
            var longer = new byte[needed];
            fixed (byte* buffer = longer)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_entity_name(_handle, entity, buffer, needed, &needed, &found),
                    nameof(AbyssFfi.abyss_entity_name));
            }

            return Encoding.UTF8.GetString(longer.AsSpan(0, (int)(needed - 1)));
        }

        return Encoding.UTF8.GetString(bytes[..(int)(needed - 1)]);
    }

    /// <summary>
    /// Gives an entity a name, or takes it away for null. The engine owns the name, a string that cannot
    /// cross as bytes. Moves the entity between archetypes, so outstanding chunks are stale.
    /// </summary>
    /// <param name="entity">The entity to name.</param>
    /// <param name="name">What to call it, or null to remove the name.</param>
    /// <returns>Whether the entity was there to name.</returns>
    public bool SetEntityName(ulong entity, string? name)
    {
        ThrowIfDisposed();

        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_set_name(_handle, entity, name, &found),
            nameof(AbyssFfi.abyss_entity_set_name));

        RefreshVersion();
        return found != 0;
    }

    /// <summary>
    /// Gives an entity a name held as UTF-8 bytes with a zero after them, as a scene's image holds
    /// one: the bytes cross as they are, where a string would be made of them and encoded again.
    /// </summary>
    /// <param name="entity">The entity to name.</param>
    /// <param name="terminated">The name's bytes, the zero after them included.</param>
    /// <returns>Whether the entity was there to name.</returns>
    internal bool SetEntityNameUtf8(ulong entity, ReadOnlySpan<byte> terminated)
    {
        ThrowIfDisposed();

        if (terminated.IsEmpty || terminated[^1] != 0)
        {
            throw new ArgumentException("A name's bytes are passed with the zero after them.", nameof(terminated));
        }

        uint found;
        fixed (byte* name = terminated)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_set_name_utf8(_handle, entity, name, &found),
                nameof(AbyssFfi.abyss_entity_set_name));
        }

        RefreshVersion();
        return found != 0;
    }

    /// <summary>
    /// Finds the component registered under a name, as a file names it, or <c>null</c>: the engine's first,
    /// so a game's own <c>Transform</c> does not take the name over, then those declared from C#, then
    /// every one Bevy's type registry knows, by its short name or its full Rust path where two share one.
    /// </summary>
    public ComponentId? ComponentByName(string name)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        uint component;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_by_name(_handle, name, &component, &found),
            nameof(AbyssFfi.abyss_component_by_name));

        return found == 0 ? null : new ComponentId(component);
    }

    /// <summary>
    /// Every component that says it was called <paramref name="name"/> before, for a scene naming a
    /// component as it was: <see cref="FormerlySerializedAsAttribute"/> on a C# struct,
    /// <c>#[reflect(@FormerlySerializedAs("..."))]</c> on a Rust type. What an editor said
    /// (<see cref="SayRenamed"/>) first, then C#'s, then the engine's; more than one is the caller's to
    /// refuse. Only what the code declares now: a type let go of (<see cref="ForgetTypesFrom"/>) says nothing.
    /// </summary>
    /// <param name="name">The name a file holds.</param>
    public IReadOnlyList<ComponentId> ComponentsFormerlyNamed(string name)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        _formerlyDeclared ??= FormerlyDeclared();
        _formerlyDeclared.TryGetValue(name, out List<ComponentId>? declared);

        if (!_formerlyInRust.TryGetValue(name, out List<ComponentId>? rust))
        {
            uint written;
            uint total;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_component_formerly_named(_handle, name, null, 0, &written, &total),
                nameof(AbyssFfi.abyss_component_formerly_named));

            var ids = new uint[total];
            if (total > 0)
            {
                fixed (uint* buffer = ids)
                {
                    AbyssFfi.ThrowIfFailed(
                        AbyssFfi.abyss_component_formerly_named(_handle, name, buffer, total, &written, &total),
                        nameof(AbyssFfi.abyss_component_formerly_named));
                }
            }

            rust = [.. ids.Take((int)Math.Min(written, (uint)ids.Length)).Select(id => new ComponentId(id))];
            _formerlyInRust[name] = rust;
        }

        List<ComponentId> said = RenamedFrom(name);
        return [.. said, .. (declared ?? []).Except(said), .. rust.Except(said).Except(declared ?? [])];
    }

    /// <summary>
    /// Takes <paramref name="component"/> as a Rust component the engine says was called
    /// <paramref name="name"/>: for tests, as the engine's own library declares no component renamed.
    /// </summary>
    internal void SayFormerName(ComponentId component, string name)
    {
        _ = ComponentsFormerlyNamed(name);
        _formerlyInRust[name].Add(component);
    }

    /// <summary>
    /// Takes the components called <paramref name="was"/> and <paramref name="now"/> as one, as though its
    /// struct said <c>[FormerlySerializedAs(was)]</c>: for an editor that renamed a component in a game's
    /// code and files. Both ways, as the code is renamed before it is built again, and for the life of
    /// the world, so each earlier name finds it.
    /// </summary>
    /// <param name="was">What the component was called.</param>
    /// <param name="now">What it is called now.</param>
    public void SayRenamed(string was, string now)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(was);
        ArgumentException.ThrowIfNullOrEmpty(now);

        HashSet<string> names = new(StringComparer.Ordinal) { was, now };
        if (_renamed.TryGetValue(was, out HashSet<string>? before))
        {
            names.UnionWith(before);
        }

        foreach (string name in names)
        {
            _renamed[name] = names;
        }
    }

    /// <summary>The components by the other names <see cref="SayRenamed"/> gave <paramref name="name"/>'s, in name order.</summary>
    private List<ComponentId> RenamedFrom(string name)
    {
        List<ComponentId> found = [];

        if (_renamed.TryGetValue(name, out HashSet<string>? names))
        {
            foreach (string other in names.Where(other => other != name).Order(StringComparer.Ordinal))
            {
                if (ComponentByName(other) is ComponentId id)
                {
                    found.Add(id);
                }
            }
        }

        return found;
    }

    /// <summary>What each C# component registered here says it was called, from its struct.</summary>
    private Dictionary<string, List<ComponentId>> FormerlyDeclared()
    {
        var found = new Dictionary<string, List<ComponentId>>(StringComparer.Ordinal);

        foreach ((Type type, uint id) in _registered.OrderBy(pair => pair.Value))
        {
            foreach (string? old in System.Reflection.CustomAttributeExtensions.GetCustomAttributes<FormerlySerializedAsAttribute>(type, inherit: false)
                .Select(said => said.OldName))
            {
                if (string.IsNullOrEmpty(old))
                {
                    continue;
                }

                if (!found.TryGetValue(old, out List<ComponentId>? ids))
                {
                    ids = [];
                    found[old] = ids;
                }

                if (!ids.Contains(new ComponentId(id)))
                {
                    ids.Add(new ComponentId(id));
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Which entity this one is a child of, or <c>null</c> if it is a root. Bevy's <c>ChildOf</c> is read,
    /// never written: a parent is changed with <see cref="CommandBuffer.SetParent(ulong, ulong)"/>.
    /// </summary>
    public ulong? ParentOf(ulong entity)
    {
        ThrowIfDisposed();

        ulong parent;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_parent(_handle, entity, &parent, &found),
            nameof(AbyssFfi.abyss_entity_parent));

        return found == 0 ? null : parent;
    }

    /// <summary>
    /// Puts an entity somewhere else in the hierarchy, as a drag there does: under <paramref name="parent"/>,
    /// or among the entities with no parent for zero, before <paramref name="before"/>, or last for zero.
    /// </summary>
    /// <param name="entity">What to move.</param>
    /// <param name="parent">Where to put it, or zero for among the entities with no parent.</param>
    /// <param name="before">The sibling it goes before there, or zero for last.</param>
    /// <param name="keepWorld">Whether it keeps its position, rotation and scale in the world; otherwise its transform is kept as it is.</param>
    /// <returns>Where it was, which is what puts it back.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidPlacement"/> for a place it cannot go - under itself or
    /// anything under it, before itself or an entity that is not a sibling there, or the engine's
    /// own - and <see cref="AbyssStatus.EntityNotFound"/> for an entity that is not there. Nothing
    /// moves then.
    /// </exception>
    public Placement Place(ulong entity, ulong parent, ulong before, bool keepWorld)
    {
        ThrowIfDisposed();

        ulong wasParent;
        ulong wasBefore;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_place(_handle, entity, parent, before, keepWorld ? 1u : 0u, &wasParent, &wasBefore),
            nameof(AbyssFfi.abyss_entity_place));

        RefreshVersion();
        return new Placement(wasParent, wasBefore);
    }

    /// <summary>An entity's transform, or null for one with none.</summary>
    /// <exception cref="AbyssException">The entity is not there.</exception>
    public Transform? ReadTransform(ulong entity)
    {
        ThrowIfDisposed();

        ComponentId id = Transform().Id;
        if (!Array.Exists(ComponentsOf(entity), carried => carried == id))
        {
            return null;
        }

        var read = default(Transform);
        ReadComponent(entity, id, MemoryMarshal.AsBytes(new Span<Transform>(ref read)));
        return read;
    }

    /// <summary>
    /// Writes a whole transform onto an entity, one field at a time, as the engine lets a
    /// transform be written: see <see cref="WriteComponent"/>. What puts an entity's transform back
    /// as it was, after a <see cref="Place"/> that did not keep it.
    /// </summary>
    /// <exception cref="AbyssException">The entity is not there, or has no transform.</exception>
    public void WriteTransform(ulong entity, Transform transform)
    {
        ThrowIfDisposed();

        ComponentLayout layout = LayoutOf(Transform().Id)
            ?? throw new InvalidOperationException("The engine did not describe its own transform.");
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<Transform>(in transform));

        foreach (ComponentField field in layout.Fields)
        {
            WriteComponent(entity, layout.Id, field.Offset, bytes.Slice(field.Offset, field.Size));
        }
    }

    /// <summary>
    /// Puts <paramref name="entities"/>, each with no parent, after every other entity with no
    /// parent, in the order given: what a load does with a scene's, in the order its file lists
    /// them.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidPlacement"/> for one with a parent, or the engine's own, and
    /// <see cref="AbyssStatus.EntityNotFound"/> for one that is not there. Nothing is ordered then.
    /// </exception>
    public void OrderRoots(ReadOnlySpan<ulong> entities)
    {
        ThrowIfDisposed();

        fixed (ulong* first = entities)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entities_order_roots(_handle, first, (uint)entities.Length),
                nameof(AbyssFfi.abyss_entities_order_roots));
        }

        RefreshVersion();
    }

    /// <summary>
    /// Sorts <paramref name="entities"/> into the order a hierarchy lists them: depth first, each
    /// entity's children after it in their order, from the entities with no parent in theirs.
    /// </summary>
    public void SortAsHierarchy(Span<ulong> entities)
    {
        ThrowIfDisposed();

        fixed (ulong* first = entities)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entities_sort_as_hierarchy(_handle, first, (uint)entities.Length),
                nameof(AbyssFfi.abyss_entities_sort_as_hierarchy));
        }
    }

    /// <summary>
    /// What a component is called: the shortest name that finds it again, <c>Transform</c>, and the full
    /// Rust path only where the short one finds something else, as a scene writes it. Empty when the id
    /// names nothing.
    /// </summary>
    public string NameOf(ComponentId component)
    {
        ThrowIfDisposed();

        uint needed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_name(_handle, component.Value, null, 0, &needed),
            nameof(AbyssFfi.abyss_component_name));

        if (needed <= 1)
        {
            return string.Empty;
        }

        Span<byte> buffer = needed <= 128 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* target = buffer)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_component_name(_handle, component.Value, target, needed, &needed),
                nameof(AbyssFfi.abyss_component_name));
        }

        return System.Text.Encoding.UTF8.GetString(buffer[..(int)(needed - 1)]);
    }

    /// <summary>How big one value of a component is, or <c>null</c> if the id names nothing.</summary>
    public int? SizeOf(ComponentId component)
    {
        ThrowIfDisposed();

        uint size;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_size(_handle, component.Value, &size, &found),
            nameof(AbyssFfi.abyss_component_size));

        return found == 0 ? null : (int)size;
    }

    /// <summary>
    /// Where a component's fields sit, found by id, or <c>null</c>: the ordinary answer for most of what
    /// Bevy declares, which an inspector shows as a component it cannot read. See <see cref="LayoutOf(string)"/>.
    /// </summary>
    public ComponentLayout? LayoutOf(ComponentId component)
    {
        ThrowIfDisposed();

        int? size = SizeOf(component);
        if (size is null)
        {
            return null;
        }

        ComponentLayout layout = ComponentLayout.LoadById(_handle, NameOf(component), component, size.Value);
        return layout.Fields.Count == 0 ? null : layout;
    }

    /// <summary>Copies one entity's component into <paramref name="into"/>, in one crossing, as bytes.</summary>
    /// <returns>How many bytes were written.</returns>
    /// <exception cref="AbyssException">
    /// The entity is gone, does not carry the component, or the buffer is too small.
    /// </exception>
    public int ReadComponent(ulong entity, ComponentId component, Span<byte> into)
    {
        ThrowIfDisposed();

        uint written;
        fixed (byte* buffer = into)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_component_read(
                    _handle,
                    entity,
                    component.Value,
                    buffer,
                    (uint)into.Length,
                    &written),
                nameof(AbyssFfi.abyss_entity_component_read));
        }

        return (int)written;
    }

    /// <summary>Writes bytes into one entity's component at <paramref name="offset"/>.</summary>
    /// <remarks>
    /// Refused (<see cref="AbyssStatus.ComponentNotWritable"/>) unless the component is plain data
    /// (<see cref="RegisterComponent{T}(string?)"/>) or the write lies inside a field the engine described,
    /// where every bit pattern is valid: never over an <c>Entity</c> or a <c>Handle</c>. Published through
    /// Bevy's change detection, as a system's write is.
    /// </remarks>
    public void WriteComponent(ulong entity, ComponentId component, int offset, ReadOnlySpan<byte> bytes)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(offset);

        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_component_write(
                    _handle,
                    entity,
                    component.Value,
                    (uint)offset,
                    buffer,
                    (uint)bytes.Length),
                nameof(AbyssFfi.abyss_entity_component_write));
        }
    }

    /// <summary>Starts loading an image from a file, relative to the asset root.</summary>
    /// <remarks>
    /// Returns before the file is read: the id is usable at once, Bevy draws a fallback until the bytes
    /// arrive, and <see cref="StateOf(ImageId)"/> says how far it is. The same path gives the same id and
    /// loads once. A path leaving the asset root is refused, as a game may load a name a player typed.
    /// </remarks>
    /// <param name="path">Relative to the asset root, with <c>/</c> or <c>\</c> separators.</param>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, or the path would escape the asset root.
    /// </exception>
    public ImageId LoadImage(string path) => LoadImage(path, ImportSettings.NothingSaid);

    /// <summary>
    /// Starts loading an image by its key - <c>Addresses.Icons.Coin</c> - found by its identity
    /// wherever it is, then by its address, and read as its file says: a sprite's pixels per unit and
    /// filtering, as a scene that names it has them.
    /// </summary>
    /// <param name="image">The key the build wrote for an addressable image.</param>
    public ImageId LoadImage(ImageAddress image)
    {
        string path = PathOf(image);
        return LoadImage(path, SettingsOf(path));
    }

    /// <summary>
    /// Starts loading an image, read as its own file says (<see cref="ImportSettings"/>, kept beside the
    /// file): its color rule, filtering and wrap mode, the file's facts, never a call's, as Bevy loads a
    /// path once. <see cref="ImportSettings.NothingSaid"/> loads it as <see cref="LoadImage(string)"/> does.
    /// </summary>
    /// <param name="path">Relative to the asset root.</param>
    /// <param name="settings">How the file says it should be read.</param>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, the path would escape the asset root, or a setting is one this
    /// build does not name.
    /// </exception>
    public ImageId LoadImage(string path, ImportSettings settings)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_load_image(_handle, path, Said(&settings), &id),
                nameof(AbyssFfi.abyss_asset_load_image));
        }

        return new ImageId(id);
    }

    /// <summary>The pointer a load passes for its settings: null when the file said nothing, as the engine reads an all-zero struct.</summary>
    private static void* Said(ImportSettings* settings) =>
        settings->SaysNothing ? null : settings;

    /// <summary>Starts loading a mesh from a file and returns the id that will name it.</summary>
    /// <remarks>
    /// The path names a primitive, as an entity is drawn with one: <c>models/pyramid.gltf#Mesh0/Primitive0</c>.
    /// What comes back is an ordinary mesh, as <see cref="CreateMesh"/> makes; the file's nodes do not become
    /// entities. Returns before the mesh is read, from its model's import, never its source: one asked for
    /// before <see cref="UseImportedModel"/> waits for it. <see cref="StateOf(MeshId)"/> says how far it is.
    /// </remarks>
    /// <param name="path">A path under the asset root, with a sub-asset label.</param>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, or the path would leave the asset root.
    /// </exception>
    public MeshId LoadMesh(string path) => LoadMesh(path, ImportSettings.NothingSaid);

    /// <summary>
    /// Starts loading a part of a model's mesh by its key - <c>Addresses.Models.Door.Meshes.Frame</c> -
    /// its model found by its identity wherever it is, then by its address; see <see cref="LoadMesh(string)"/>.
    /// </summary>
    /// <param name="mesh">The key the build wrote for a mesh of an addressable model.</param>
    public MeshId LoadMesh(MeshAddress mesh)
    {
        string path = PathOf(mesh);
        return LoadMesh(path, SettingsOf(path));
    }

    /// <summary>
    /// Starts loading a mesh as <see cref="LoadMesh(string)"/> does; its settings are its model import's
    /// (<see cref="ModelImporter.Import"/>), so they are only checked.
    /// </summary>
    /// <param name="path">A path under the asset root, with a sub-asset label.</param>
    /// <param name="settings">How the file says it should be read.</param>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, the path would leave the asset root, or a setting is one this build
    /// does not name.
    /// </exception>
    public MeshId LoadMesh(string path, ImportSettings settings)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_load_mesh(_handle, path, Said(&settings), &id),
                nameof(AbyssFfi.abyss_asset_load_mesh));
        }

        return new MeshId(id);
    }

    /// <summary>Starts loading a material from a file, relative to the asset root.</summary>
    /// <remarks>
    /// The path names a material in a model, <c>models/pyramid.gltf#Material0</c>, described as its import
    /// describes it, so <see cref="SpecOf"/> describes it as a created one. Returns at once: the surface
    /// is Bevy's default white until the import lands (<see cref="StateOf(MaterialId)"/>), and
    /// <see cref="SpecOf"/> refuses one that has not.
    /// </remarks>
    /// <param name="path">Where the material is, relative to the asset root, with its label.</param>
    /// <returns>The id the material will be known by.</returns>
    public MaterialId LoadMaterial(string path) =>
        LoadMaterial(path, ImportSettings.NothingSaid);

    /// <summary>
    /// Starts loading a material by its key - a material file's, <c>Addresses.Materials.Stone</c>, or
    /// a model's, <c>Addresses.Models.Door.Materials.Wood</c> - found by its identity wherever it is,
    /// then by its address. A model's is what its prefab draws it as: the material file its Materials
    /// section gives it, where it gives one, which a built game's pack holds in its place.
    /// </summary>
    /// <param name="material">The key the build wrote for an addressable material, or a material of an addressable model.</param>
    public MaterialId LoadMaterial(MaterialAddress material)
    {
        string path = MaterialPathOf(material);
        return LoadMaterial(path, SettingsOf(path));
    }

    /// <summary>How the file at <paramref name="path"/> says it is read, as the project's sidecars say: what a load by key passes, as a scene's load does.</summary>
    private ImportSettings SettingsOf(string path) => SceneLoader.Database.SettingsOf(path);

    /// <summary>The file a material's key loads: its own, or, for a model's material its Materials section gives a material file of the project's, that file.</summary>
    internal string MaterialPathOf(MaterialAddress material)
    {
        string path = PathOf(material);
        int hash = path.IndexOf('#', StringComparison.Ordinal);
        if (hash <= 0)
        {
            return path;
        }

        // By the name the Materials section calls it by, which its sidecar keeps beside its label.
        AssetDatabase database = SceneLoader.Database;
        string model = path[..hash];
        string label = path[(hash + 1)..];
        return database.MaterialSlotsOf(model).FirstOrDefault(slot => slot.Label == label) is { } slot
            && database.MaterialsOf(model).Of(slot.Name ?? slot.Label) is { } remapped
            ? database.Resolve(remapped.Guid, remapped.Path) ?? remapped.Path
            : path;
    }

    /// <summary>
    /// Starts loading a material as <see cref="LoadMaterial(string)"/> does; no setting a file carries
    /// changes a material.
    /// </summary>
    /// <param name="path">Where the material is, relative to the asset root, with its label.</param>
    /// <param name="settings">How the file says it should be read.</param>
    /// <returns>The id the material will be known by.</returns>
    public MaterialId LoadMaterial(string path, ImportSettings settings)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_load_material(_handle, path, Said(&settings), &id),
                nameof(AbyssFfi.abyss_asset_load_material));
        }

        return new MaterialId(id);
    }

    /// <summary>How far along an image's load is.</summary>
    public AssetState StateOf(ImageId image) => StateOf(image.Value);

    /// <summary>
    /// How far along a mesh's load is, or <see cref="AssetState.NotLoaded"/> for one that was
    /// built rather than loaded.
    /// </summary>
    public AssetState StateOf(MeshId mesh) => StateOf(mesh.Value);

    /// <summary>
    /// How far along a material's description is loading, or <see cref="AssetState.NotLoaded"/> for one
    /// created from a <see cref="MaterialSpec"/>; the material itself exists and draws from the start.
    /// </summary>
    public AssetState StateOf(MaterialId material) => StateOf(material.Value);

    /// <summary>What file an image id was loaded from.</summary>
    public string PathOf(ImageId image) => PathOf(image.Value);

    /// <summary>
    /// What file a mesh was loaded from, or empty for one built from vertex data, which a scene can only
    /// name and its maker supply again.
    /// </summary>
    public string PathOf(MeshId mesh) => PathOf(mesh.Value);

    /// <summary>
    /// What file a material was loaded from, which a scene writes it as, or empty for one created from a
    /// <see cref="MaterialSpec"/>, which a scene writes as its numbers.
    /// </summary>
    public string PathOf(MaterialId material) => PathOf(material.Value);

    /// <summary>How far along any asset's load is, by its id whatever its kind.</summary>
    internal AssetState StateOfAsset(ulong asset) => StateOf(asset);

    /// <summary>Gives back one load of each asset a build or a prefab held; one gone already, Stop having put the world back, is passed over.</summary>
    internal void ReleaseHeld(IEnumerable<ulong> assets)
    {
        foreach (ulong asset in assets)
        {
            try
            {
                Release(asset);
            }
            catch (AbyssException)
            {
                // Let go of already: what Stop put back no longer counts this load.
            }
        }
    }

    private AssetState StateOf(ulong asset)
    {
        ThrowIfDisposed();

        uint state;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_state(_handle, asset, &state),
                nameof(AbyssFfi.abyss_asset_state));
        }

        return (AssetState)state;
    }

    private string PathOf(ulong asset)
    {
        ThrowIfDisposed();

        uint needed;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_path(_handle, asset, null, 0, &needed),
                nameof(AbyssFfi.abyss_asset_path));
        }

        if (needed <= 1)
        {
            return string.Empty;
        }

        Span<byte> bytes = needed <= 256 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* buffer = bytes)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_asset_path(_handle, asset, buffer, needed, &needed),
                    nameof(AbyssFfi.abyss_asset_path));
            }
        }

        // The engine reports the bytes needed including the terminator; the string is what is
        // before it.
        return Encoding.UTF8.GetString(bytes[..(int)(needed - 1)]);
    }

    /// <summary>
    /// Creates a mesh from vertex data, crossing as spans in one call, and returns the id that names it.
    /// Checked here, where an error names the caller, not frames later inside wgpu.
    /// </summary>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, or the vertex data cannot describe a mesh.
    /// </exception>
    public MeshId CreateMesh(in MeshData data)
    {
        ThrowIfDisposed();

        if (data.Positions.IsEmpty || data.Positions.Length % 3 != 0)
        {
            throw new ArgumentException(
                "Positions must be a whole number of x, y, z triples, and a mesh needs at least " +
                "one vertex.",
                nameof(data));
        }

        if (data.Normals.Length % 3 != 0 || data.Uvs.Length % 2 != 0 || data.Colors.Length % 4 != 0)
        {
            throw new ArgumentException(
                "Normals must be whole x, y, z triples, texture coordinates whole u, v pairs and colors whole r, g, b, a quadruples.",
                nameof(data));
        }

        ulong id;

        // Each attribute's count goes across with it: one vertex count for all would make a short
        // normals array an out-of-bounds read of managed memory, not an error.
        fixed (float* positions = data.Positions)
        fixed (float* normals = data.Normals)
        fixed (float* uvs = data.Uvs)
        fixed (float* colors = data.Colors)
        fixed (uint* colors32 = data.Colors32)
        fixed (uint* indices = data.Indices)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_mesh_create(
                        _handle,
                        positions,
                        (uint)(data.Positions.Length / 3),
                        normals,
                        (uint)(data.Normals.Length / 3),
                        uvs,
                        (uint)(data.Uvs.Length / 2),
                        colors,
                        (uint)(data.Colors.Length / 4),
                        colors32,
                        (uint)data.Colors32.Length,
                        indices,
                        (uint)data.Indices.Length,
                        &id),
                    nameof(AbyssFfi.abyss_mesh_create));
            }
        }

        return new MeshId(id);
    }

    /// <summary>
    /// Replaces a mesh made by code with other vertex data, whole, under the same <see cref="MeshId"/>:
    /// every entity drawing it draws the new data from the next frame, its bounds worked out again, and
    /// a Mesh Collider 3D of it is made again at the next physics step. Any thread.
    /// <see cref="MeshRevision"/> counts the replacements.
    /// </summary>
    /// <exception cref="ArgumentException">The vertex data is not whole triples or pairs.</exception>
    /// <exception cref="AbyssException">
    /// The vertex data cannot describe a mesh, <paramref name="mesh"/> names none, or it is read from
    /// a file or is one of the engine's own shapes, which only a mesh of one's own replaces.
    /// </exception>
    public void UpdateMesh(MeshId mesh, in MeshData data)
    {
        ThrowIfDisposed();

        if (data.Positions.IsEmpty || data.Positions.Length % 3 != 0)
        {
            throw new ArgumentException(
                "Positions must be a whole number of x, y, z triples, and a mesh needs at least " +
                "one vertex.",
                nameof(data));
        }

        if (data.Normals.Length % 3 != 0 || data.Uvs.Length % 2 != 0 || data.Colors.Length % 4 != 0)
        {
            throw new ArgumentException(
                "Normals must be whole x, y, z triples, texture coordinates whole u, v pairs and colors whole r, g, b, a quadruples.",
                nameof(data));
        }

        // Each attribute's own count crosses with it, as CreateMesh's does.
        fixed (float* positions = data.Positions)
        fixed (float* normals = data.Normals)
        fixed (float* uvs = data.Uvs)
        fixed (float* colors = data.Colors)
        fixed (uint* colors32 = data.Colors32)
        fixed (uint* indices = data.Indices)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_mesh_update(
                        _handle,
                        mesh.Value,
                        positions,
                        (uint)(data.Positions.Length / 3),
                        normals,
                        (uint)(data.Normals.Length / 3),
                        uvs,
                        (uint)(data.Uvs.Length / 2),
                        colors,
                        (uint)(data.Colors.Length / 4),
                        colors32,
                        (uint)data.Colors32.Length,
                        indices,
                        (uint)data.Indices.Length),
                    nameof(AbyssFfi.abyss_mesh_update));
            }
        }
    }

    /// <summary>
    /// How many times <paramref name="mesh"/>'s data has been replaced (<see cref="UpdateMesh"/>)
    /// since it was made: 0 for one never replaced, and for an id that names no mesh. Something made of
    /// a mesh at one revision - a collider's shape - is of another mesh at the next. Any thread.
    /// </summary>
    public uint MeshRevision(MeshId mesh)
    {
        ThrowIfDisposed();

        uint revision;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_mesh_revision(_handle, mesh.Value, &revision), nameof(AbyssFfi.abyss_mesh_revision));
        }

        return revision;
    }

    /// <summary>Creates a material and returns the id that names it.</summary>
    /// <remarks>
    /// Start from <see cref="MaterialSpec.Default"/>, not <c>default</c>: a zeroed material is
    /// black and fully transparent.
    /// </remarks>
    public MaterialId CreateMaterial(MaterialSpec spec)
    {
        ThrowIfDisposed();

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_create(_handle, &spec, &id),
                nameof(AbyssFfi.abyss_material_create));
        }

        return new MaterialId(id);
    }

    /// <summary>
    /// What mesh and material an entity is drawn with, or <c>null</c> if it has none, or one the engine
    /// did not create, such as a plugin's, which has no id here.
    /// </summary>
    public (MeshId Mesh, MaterialId Material)? MeshOf(ulong entity)
    {
        ThrowIfDisposed();

        ulong mesh;
        ulong material;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_mesh(_handle, entity, &mesh, &material, &found),
                nameof(AbyssFfi.abyss_entity_mesh));
        }

        return found == 0 ? null : (new MeshId(mesh), new MaterialId(material));
    }

    /// <summary>
    /// What a material was created from, as it was described: the caller's intent, kept by the engine,
    /// not whatever a system changed the material to since.
    /// </summary>
    /// <exception cref="AbyssException">No material has that id.</exception>
    public MaterialSpec SpecOf(MaterialId material)
    {
        ThrowIfDisposed();

        MaterialSpec spec;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_spec(_handle, material.Value, &spec),
                nameof(AbyssFfi.abyss_material_spec));
        }

        return spec;
    }

    /// <summary>Changes a material that already exists, for everything drawn with it at once, as they share it.</summary>
    /// <remarks>
    /// The whole spec crosses in one call: start from <see cref="SpecOf"/> and change what you mean to.
    /// A material read from a file stops being the file's: <see cref="PathOf(MaterialId)"/> answers empty,
    /// so a scene records the numbers, and a load still waiting is canceled so it cannot undo the edit.
    /// </remarks>
    /// <param name="material">Which material.</param>
    /// <param name="spec">What it should be from now on.</param>
    /// <exception cref="AbyssException">
    /// No material has that id, the spec names a texture that does not exist, or its
    /// <see cref="MaterialSpec.Transparency"/> is not a rule this build names.
    /// </exception>
    public void UpdateMaterial(MaterialId material, MaterialSpec spec)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_update(_handle, material.Value, &spec),
                nameof(AbyssFfi.abyss_material_update));
        }
    }

    /// <summary>
    /// Makes a material that starts as another is, textures shared, so one entity can look different:
    /// every entity drawn with a material shares it, so <see cref="UpdateMaterial"/> changes them all. A
    /// copy of a file's material keeps the file's path until it is changed.
    /// </summary>
    /// <remarks>
    /// <code>
    /// MaterialId shared = context.Assets.MaterialOf(cube)!.Value;
    /// MaterialId mine = context.Assets.CopyMaterial(shared);
    /// context.Assets.UpdateMaterial(mine, context.Assets.SpecOf(mine) with { Red = 1, Green = 0.2f, Blue = 0.2f });
    /// context.Commands.SetMaterial(cube, mine);
    /// context.Assets.Release(mine);   // the cube keeps it, and it goes when the cube does
    /// </code>
    /// </remarks>
    /// <param name="material">The material to start from.</param>
    /// <returns>The copy's id.</returns>
    /// <exception cref="AbyssException">No material has that id, or it was released and has gone.</exception>
    public MaterialId CopyMaterial(MaterialId material)
    {
        ThrowIfDisposed();

        ulong copy;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_copy(_handle, material.Value, &copy),
                nameof(AbyssFfi.abyss_material_copy));
        }

        return new MaterialId(copy);
    }

    /// <summary>
    /// What mesh an entity carries, material or no material, or <c>null</c> if it carries no
    /// <c>Mesh3d</c>: <c>default</c>, 0, for one holding a mesh the engine did not make, or none -
    /// as one added from Add Component holds.
    /// </summary>
    public MeshId? MeshCarried(ulong entity)
    {
        ThrowIfDisposed();

        ulong mesh;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_mesh_carried(_handle, entity, &mesh, &found),
                nameof(AbyssFfi.abyss_entity_mesh_carried));
        }

        return found == 0 ? null : new MeshId(mesh);
    }

    /// <summary>
    /// A mesh's corners and its triangles, three indices into them each, as the engine holds it,
    /// imported or made: what a collider of it is made of. <c>null</c> for a mesh not loaded yet, not
    /// drawn as a list of triangles, or whose data went to the renderer alone.
    /// </summary>
    /// <exception cref="AbyssException">The id names no mesh.</exception>
    public MeshGeometry? MeshGeometry(MeshId mesh)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            uint written;
            uint positionsTotal;
            uint indicesTotal;
            uint found;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_mesh_geometry(_handle, mesh.Value, null, 0, &written, &positionsTotal, null, 0, &written, &indicesTotal, &found),
                nameof(AbyssFfi.abyss_mesh_geometry));
            if (found == 0)
            {
                return null;
            }

            var positions = new System.Numerics.Vector3[positionsTotal];
            uint[] indices = new uint[indicesTotal];
            fixed (System.Numerics.Vector3* corners = positions)
            {
                fixed (uint* triangles = indices)
                {
                    AbyssFfi.ThrowIfFailed(
                        AbyssFfi.abyss_mesh_geometry(_handle, mesh.Value, (float*)corners, positionsTotal, &written, &positionsTotal, triangles, indicesTotal, &written, &indicesTotal, &found),
                        nameof(AbyssFfi.abyss_mesh_geometry));
                }
            }

            return new MeshGeometry(positions, indices);
        }
    }

    /// <summary>
    /// What material an entity is drawn with, mesh or no mesh, or <c>null</c> if it has none or one the
    /// engine did not make; see <see cref="MeshOf"/>.
    /// </summary>
    public MaterialId? MaterialOf(ulong entity)
    {
        ThrowIfDisposed();

        ulong material;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_material(_handle, entity, &material, &found),
                nameof(AbyssFfi.abyss_entity_material));
        }

        return found == 0 ? null : new MaterialId(material);
    }

    /// <summary>
    /// Makes an image from 8-bit RGBA pixels, row by row from the top left: a picture a game draws itself,
    /// an ordinary image a material can take, changed in place by <see cref="UpdateImage"/>. The pixels are
    /// copied.
    /// </summary>
    /// <param name="width">Pixels across, 1 to <see cref="Assets.LargestImage"/>.</param>
    /// <param name="height">Pixels down, 1 to <see cref="Assets.LargestImage"/>.</param>
    /// <param name="rgba">Four bytes a pixel: red, green, blue, alpha.</param>
    /// <param name="color">Whether the numbers are colors somebody sees or data.</param>
    /// <exception cref="AbyssException">
    /// The pixels are not four bytes for each of <paramref name="width"/> by
    /// <paramref name="height"/>, or a side is zero or larger than <see cref="Assets.LargestImage"/>.
    /// </exception>
    public ImageId CreateImage(int width, int height, ReadOnlySpan<byte> rgba, ImageColor color = ImageColor.Srgb)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);

        ulong image;
        fixed (byte* pixels = rgba)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_image_create(
                        _handle,
                        (uint)width,
                        (uint)height,
                        pixels,
                        (ulong)rgba.Length,
                        (uint)color,
                        &image),
                    nameof(AbyssFfi.abyss_image_create));
            }
        }

        return new ImageId(image);
    }

    /// <summary>
    /// Gives an image new 8-bit RGBA pixels, in place, for every material using it. The size may change;
    /// its color space and how it is drawn (<see cref="SetImageSampling"/>) stay, mipmaps made again. An
    /// image read from a file stops being the file's: <see cref="PathOf(ImageId)"/> answers empty.
    /// </summary>
    /// <exception cref="AbyssException">
    /// The pixels are not a whole image of that size, no image has that id, or it is a file still
    /// being read, whose bytes would land on top of these a frame later.
    /// </exception>
    public void UpdateImage(ImageId image, int width, int height, ReadOnlySpan<byte> rgba)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);

        fixed (byte* pixels = rgba)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_image_update(
                        _handle,
                        image.Value,
                        (uint)width,
                        (uint)height,
                        pixels,
                        (ulong)rgba.Length),
                    nameof(AbyssFfi.abyss_image_update));
            }
        }
    }

    /// <summary>
    /// Tells an image made from pixels how to be drawn: its filter and wrap, and mipmaps made of its
    /// pixels - each the average of the two by two above it, in light, weighted by how much shows,
    /// so a cut-out's clear texels do not darken its edges. Kept for every pixels
    /// <see cref="UpdateImage"/> gives it after, its mipmaps made of them again; an image made from
    /// pixels starts blended, tiled and with no mipmaps.
    /// </summary>
    /// <exception cref="AbyssException">
    /// No image has that id, it is a file still being read, it was read from a file (whose import
    /// settings say how it is drawn), or the filter, wrap or anisotropy is none there is.
    /// </exception>
    public void SetImageSampling(ImageId image, ImageSampling sampling)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(sampling.MipLevels, nameof(sampling));
        ArgumentOutOfRangeException.ThrowIfNegative(sampling.Anisotropy, nameof(sampling));

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_set_sampling(
                    _handle,
                    image.Value,
                    (uint)sampling.Filter,
                    (uint)sampling.Wrap,
                    (uint)sampling.Anisotropy,
                    (uint)sampling.MipLevels),
                nameof(AbyssFfi.abyss_image_set_sampling));
        }
    }

    /// <summary>
    /// An image's pixels, its first level, four bytes a texel: a texture a game composes into
    /// another, or reads a map out of. A compressed import is decoded from its blocks, so what is
    /// read is what is drawn, in the editor and in a built game alike - import a texture
    /// Uncompressed to read the very pixels it was painted with. One channel reads as its red.
    /// </summary>
    /// <exception cref="AbyssException">
    /// No image has that id, or it is still being read - await
    /// <see cref="GameCode.Loaded(ImageId)"/> first.
    /// </exception>
    public ImagePixels PixelsOf(ImageId image)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            uint needed;
            uint width;
            uint height;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_pixels(_handle, image.Value, null, 0, &needed, &width, &height),
                nameof(AbyssFfi.abyss_image_pixels));

            byte[] rgba = new byte[needed];
            fixed (byte* output = rgba)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_image_pixels(_handle, image.Value, output, needed, &needed, &width, &height),
                    nameof(AbyssFfi.abyss_image_pixels));
            }

            return new ImagePixels((int)width, (int)height, rgba);
        }
    }

    /// <summary>
    /// Lets go of a mesh: the world stops keeping it, and it goes as the frame ends once nothing is drawn
    /// with it, after which its id is refused and <see cref="StateOf(MeshId)"/> says
    /// <see cref="AssetState.Unloaded"/>. So a level lets go of what it loaded, and what another draws stays.
    /// </summary>
    /// <exception cref="AbyssException">It was let go of already, or the world never gave out that id.</exception>
    public void Release(MeshId mesh) => Release(mesh.Value);

    /// <summary>
    /// Lets go of a material, which stays while anything is drawn with it (<see cref="Release(MeshId)"/>):
    /// a copy put on an entity and let go of at once goes with the entity. See <see cref="CopyMaterial"/>.
    /// </summary>
    /// <exception cref="AbyssException">It was let go of already, or the world never gave out that id.</exception>
    public void Release(MaterialId material) => Release(material.Value);

    /// <summary>Lets go of an image: it stays while a material uses it. See <see cref="Release(MeshId)"/>.</summary>
    /// <exception cref="AbyssException">It was let go of already, or the world never gave out that id.</exception>
    public void Release(ImageId image) => Release(image.Value);

    private void Release(ulong asset)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_release(_handle, asset),
                nameof(AbyssFfi.abyss_asset_release));
        }
    }

    /// <summary>
    /// Gives a mesh a name, by which a scene refers to it from outside this process: a mesh made by code
    /// is in no file and its id means nothing elsewhere, so whoever assembles the world supplies it by name.
    /// </summary>
    /// <exception cref="AbyssException">
    /// No mesh has that id, or the name is empty, or it is one of the engine's own primitives' names -
    /// <c>Cube</c>, <c>Sphere</c>, <c>Capsule</c>, <c>Cylinder</c>, <c>Plane</c>, <c>Quad</c> - which a
    /// scene finds the engine's by (<see cref="MeshByName"/>).
    /// </exception>
    public void NameMesh(string name, MeshId mesh)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_mesh_set_name(_handle, name, mesh.Value),
                nameof(AbyssFfi.abyss_mesh_set_name));
        }
    }

    /// <summary>
    /// The mesh a name refers to, or <c>null</c>, which a scene's load reports. The engine's primitives,
    /// <c>Cube</c>, <c>Sphere</c>, <c>Capsule</c>, <c>Cylinder</c>, <c>Plane</c> and <c>Quad</c>, are always
    /// given in a world with assets, so a scene naming one opens anywhere.
    /// </summary>
    public MeshId? MeshByName(string name)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        ulong mesh;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_mesh_by_name(_handle, name, &mesh, &found),
                nameof(AbyssFfi.abyss_mesh_by_name));
        }

        return found == 0 ? null : new MeshId(mesh);
    }

    /// <summary>What a mesh is called, or <c>null</c> if nothing named it.</summary>
    public string? NameOfMesh(MeshId mesh)
    {
        ThrowIfDisposed();

        uint needed;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_mesh_name(_handle, mesh.Value, null, 0, &needed),
                nameof(AbyssFfi.abyss_mesh_name));
        }

        if (needed <= 1)
        {
            return null;
        }

        Span<byte> bytes = needed <= 256 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* buffer = bytes)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_mesh_name(_handle, mesh.Value, buffer, needed, &needed),
                    nameof(AbyssFfi.abyss_mesh_name));
            }
        }

        return Encoding.UTF8.GetString(bytes[..(int)(needed - 1)]);
    }

    /// <summary>
    /// The image of one of the engine's shapes, <c>Square</c>, <c>Circle</c>, <c>Capsule</c>, <c>Triangle</c>
    /// or <c>Hexagon</c>, white and 128 pixels across, made when first asked for; <c>null</c> for any other name.
    /// </summary>
    public ImageId? ImageByName(string name)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        ulong image;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_by_name(_handle, name, &image, &found),
                nameof(AbyssFfi.abyss_image_by_name));
        }

        return found == 0 ? null : new ImageId(image);
    }

    /// <summary>What an image is called - the name of the engine's shape it is - or <c>null</c>.</summary>
    public string? NameOfImage(ImageId image)
    {
        ThrowIfDisposed();

        uint needed;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_name(_handle, image.Value, null, 0, &needed),
                nameof(AbyssFfi.abyss_image_name));
        }

        if (needed <= 1)
        {
            return null;
        }

        Span<byte> bytes = needed <= 256 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* buffer = bytes)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_image_name(_handle, image.Value, buffer, needed, &needed),
                    nameof(AbyssFfi.abyss_image_name));
            }
        }

        return Encoding.UTF8.GetString(bytes[..(int)(needed - 1)]);
    }

    /// <summary>
    /// What image an entity's sprite draws, or <c>null</c> if it carries no <c>Sprite</c>:
    /// <c>default</c>, 0, for none, and for one the engine did not make or read.
    /// </summary>
    public ImageId? SpriteImage(ulong entity)
    {
        ThrowIfDisposed();

        ulong image;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_sprite_image(_handle, entity, &image, &found),
                nameof(AbyssFfi.abyss_entity_sprite_image));
        }

        return found == 0 ? null : new ImageId(image);
    }

    /// <summary>
    /// The size an entity's sprite takes from its image, in world units, whatever size it is given -
    /// the pixels of its rectangle of the image, its cell of an atlas, or the whole image, over the
    /// image's Pixels Per Unit; zero for an image not read yet - or <c>null</c> if it carries no
    /// <c>Sprite</c>.
    /// </summary>
    public System.Numerics.Vector2? SpriteSize(ulong entity)
    {
        ThrowIfDisposed();

        float* size = stackalloc float[2];
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_sprite_size(_handle, entity, size, &found),
                nameof(AbyssFfi.abyss_entity_sprite_size));
        }

        return found == 0 ? null : new System.Numerics.Vector2(size[0], size[1]);
    }

    /// <summary>
    /// Has an entity's sprite draw <paramref name="image"/>, <c>default</c> for none, giving it a
    /// <c>Sprite</c> if it carries none; the sprite's color, size and the rest stay. False where the
    /// entity is gone.
    /// </summary>
    public bool SetSpriteImage(ulong entity, ImageId image)
    {
        ThrowIfDisposed();

        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_set_sprite_image(_handle, entity, image.Value, &found),
                nameof(AbyssFfi.abyss_entity_set_sprite_image));
        }

        return found != 0;
    }

    /// <summary>
    /// Whether the component is one the engine declares itself, which <see cref="EngineComponent{T}"/> binds
    /// a mirror to; whether writes to it are published is <see cref="TraitsOf"/>'s answer.
    /// </summary>
    public bool IsEngineComponent(ComponentId component) =>
        (TraitsOf(component) & ComponentTraits.Engine) != 0;

    /// <summary>What a component is, in one crossing; <see cref="ComponentTraits.None"/> if the id names nothing.</summary>
    public ComponentTraits TraitsOf(ComponentId component)
    {
        ThrowIfDisposed();

        uint traits;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_traits(_handle, component.Value, &traits, &found),
            nameof(AbyssFfi.abyss_component_traits));

        return found == 0 ? ComponentTraits.None : (ComponentTraits)traits;
    }

    /// <summary>
    /// Puts a component on an entity with a starting value, as Add Component does: a Rust type's default,
    /// with what it requires (a light brings its transform), or zeroes for one declared from C#. How a
    /// Bevy or plugin component gets onto an entity from C#, as a spawn's bytes cannot hold a handle, an
    /// enum or a string. False where the entity has it already, which is left as it is. Structural.
    /// </summary>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ComponentHasNoDefault"/> for a Rust type without
    /// <c>#[reflect(Component, Default)]</c>, or the entity is gone.
    /// </exception>
    public bool AddComponent(ulong entity, ComponentId component)
    {
        ThrowIfDisposed();

        uint added;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_component_add(_handle, entity, component.Value, &added),
            nameof(AbyssFfi.abyss_entity_component_add));

        RefreshVersion();
        return added != 0;
    }

    /// <summary>
    /// Takes a component off an entity, and reports whether it was there to take. What it required stays,
    /// as something else may need it: taking <c>Transform</c> leaves <c>GlobalTransform</c>. Structural when
    /// it removed something.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone, or the id names a resource or nothing.</exception>
    public bool RemoveComponent(ulong entity, ComponentId component)
    {
        ThrowIfDisposed();

        uint removed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_component_remove(_handle, entity, component.Value, &removed),
            nameof(AbyssFfi.abyss_entity_component_remove));

        RefreshVersion();
        return removed != 0;
    }

    /// <summary>
    /// Every component Add Component offers, by the name that finds it again: those of Bevy and every
    /// plugin that Bevy's registry can make, and every one declared from C#, listed as <c>game</c>'s. Not
    /// what Bevy works out for itself. Sorted by name.
    /// </summary>
    public IReadOnlyList<AddableComponent> AddableComponents()
    {
        ThrowIfDisposed();

        uint needed;
        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_components_addable(_handle, null, 0, &needed, &count),
            nameof(AbyssFfi.abyss_components_addable));

        var bytes = new byte[needed];
        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_components_addable(_handle, buffer, needed, &needed, &count),
                nameof(AbyssFfi.abyss_components_addable));
        }

        string text = Encoding.UTF8.GetString(bytes, 0, (int)needed - 1);
        var addable = new List<AddableComponent>((int)count);

        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            int tab = line.IndexOf('\t', StringComparison.Ordinal);
            var component = tab < 0 ? new AddableComponent(line, string.Empty) : new AddableComponent(line[..tab], line[(tab + 1)..]);

            // An animation event, a project's settings, a kind of data asset and a window's state are
            // registered as components so their fields are described, and are never ones an entity
            // carries.
            if (!_animationEvents.ContainsKey(component.Name) && !IsSettingsComponent(component.Name) && !IsDataAssetComponent(component.Name) && !IsWindowStateComponent(component.Name))
            {
                addable.Add(component);
            }
        }

        return addable;
    }

    /// <summary>
    /// What the editor's Help > About says of the engine this world runs: the Bevy it is built on,
    /// and the graphics adapter its renderer chose and the API it draws through, none for a world
    /// that draws nothing.
    /// </summary>
    public EngineAbout About()
    {
        ThrowIfDisposed();

        string text = CallForText((output, capacity, written) => AbyssFfi.abyss_world_about(_handle, output, capacity, written), nameof(AbyssFfi.abyss_world_about));
        using var document = JsonDocument.Parse(text);
        JsonElement root = document.RootElement;
        string? Text(string name) => root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return new EngineAbout(Text("bevy") ?? string.Empty, Text("adapter"), Text("backend"));
    }

    /// <summary>
    /// The enums a component holds, which its layout cannot describe; empty for one declared from C#, or one
    /// Bevy's registry cannot reach. Never changes while the world lives. See <see cref="ComponentChoice"/>.
    /// </summary>
    /// <param name="component">Which component.</param>
    /// <exception cref="AbyssException">The id names no component.</exception>
    public IReadOnlyList<ComponentChoice> ChoicesOf(ComponentId component)
    {
        ThrowIfDisposed();

        if (_choices.TryGetValue(component.Value, out IReadOnlyList<ComponentChoice>? known))
        {
            return known;
        }

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_component_choices(_handle, component.Value, output, capacity, written),
            nameof(AbyssFfi.abyss_component_choices));

        using var document = JsonDocument.Parse(text);
        var choices = new List<ComponentChoice>();

        foreach (JsonElement choice in document.RootElement.EnumerateArray())
        {
            var variants = new List<ChoiceVariant>();
            foreach (JsonElement variant in choice.GetProperty("variants").EnumerateArray())
            {
                JsonElement value = variant.GetProperty("value");
                variants.Add(new ChoiceVariant(
                    variant.GetProperty("name").GetString() ?? string.Empty,
                    value.ValueKind == JsonValueKind.Null ? null : value.GetRawText()));
            }

            choices.Add(new ComponentChoice(choice.GetProperty("path").GetString() ?? string.Empty, variants));
        }

        _choices[component.Value] = choices;
        return choices;
    }

    /// <summary>
    /// The paths of the fields inside a component Bevy works out for itself, each covering what is under
    /// it (a camera's <c>computed</c>); one inside an enum named by the enum's path, the variant and the
    /// field, <c>Perspective.aspect_ratio</c>. A scene leaves them out and the inspector does not let them
    /// be edited, as <see cref="ComponentTraits.Computed"/> for a whole component. Kept: it never changes.
    /// </summary>
    /// <param name="component">Which component.</param>
    /// <exception cref="AbyssException">The id names no component.</exception>
    public IReadOnlyList<string> ComputedFieldsOf(ComponentId component)
    {
        ThrowIfDisposed();

        if (_computedFields.TryGetValue(component.Value, out IReadOnlyList<string>? known))
        {
            return known;
        }

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_component_computed_fields(_handle, component.Value, output, capacity, written),
            nameof(AbyssFfi.abyss_component_computed_fields));

        using var document = JsonDocument.Parse(text);
        string[] paths = [.. document.RootElement.EnumerateArray().Select(path => path.GetString() ?? string.Empty)];

        _computedFields[component.Value] = paths;
        return paths;
    }

    /// <summary>
    /// Whether a field of a component - a path its layout or its enums name, or one inside an
    /// enum's variant - is one Bevy works out for itself; see <see cref="ComputedFieldsOf"/>.
    /// </summary>
    /// <param name="component">Which component.</param>
    /// <param name="path">The field's path, dotted through any nesting.</param>
    public bool IsComputedField(ComponentId component, string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        foreach (string prefix in ComputedFieldsOf(component))
        {
            if (path.StartsWith(prefix, StringComparison.Ordinal)
                && (path.Length == prefix.Length || path[prefix.Length] == '.'))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The value of every enum an entity's component holds, by path, as JSON as Bevy's reflection writes
    /// it; one holding an asset handle is left out.
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <param name="component">Which of its components.</param>
    /// <exception cref="AbyssException">
    /// The entity is gone (<see cref="AbyssStatus.EntityNotFound"/>) or does not carry the component.
    /// </exception>
    public IReadOnlyDictionary<string, string> ChoicesIn(ulong entity, ComponentId component)
    {
        ThrowIfDisposed();

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_entity_choices(_handle, entity, component.Value, output, capacity, written),
            nameof(AbyssFfi.abyss_entity_choices));

        using var document = JsonDocument.Parse(text);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (JsonProperty value in document.RootElement.EnumerateObject())
        {
            values[value.Name] = value.Value.GetRawText();
        }

        return values;
    }

    /// <summary>
    /// Sets the enum at <paramref name="path"/> in an entity's component to a value written as JSON, as
    /// Bevy's reflection writes one, marking it changed as any write through Bevy does. The value may leave
    /// fields out, as a scene writes one: they keep what the variant held, or start as choosing it starts
    /// them (<see cref="ChoiceVariant.Value"/>).
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <param name="component">Which of its components.</param>
    /// <param name="path">Where the enum is, as <see cref="ComponentChoice.Path"/> says.</param>
    /// <param name="value">The value, as JSON.</param>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.ChoiceNotFound"/> for a path that names no enum,
    /// <see cref="AbyssStatus.InvalidChoice"/> for a value that is not one of it, or the entity
    /// errors.
    /// </exception>
    public void SetChoice(ulong entity, ComponentId component, string path, string value)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(value);

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_choice_set(_handle, entity, component.Value, path, value),
            nameof(AbyssFfi.abyss_entity_choice_set));
    }

    /// <summary>A call that writes text or bytes into a buffer and always says how many bytes it needs.</summary>
    internal delegate int TextCall(byte* output, uint capacity, uint* written);

    /// <summary>Makes a <see cref="TextCall"/> that writes null-terminated text twice - once to ask how much, once to read it.</summary>
    internal static string CallForText(TextCall call, string name)
    {
        byte[] bytes = CallForBytes(call, name);
        return Encoding.UTF8.GetString(bytes, 0, bytes.Length - 1);
    }

    /// <summary>Makes a <see cref="TextCall"/> twice, as <see cref="CallForText"/> does, and gives every byte it wrote.</summary>
    internal static byte[] CallForBytes(TextCall call, string name)
    {
        uint needed;
        AbyssFfi.ThrowIfFailed(call(null, 0, &needed), name);

        var bytes = new byte[needed];
        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(call(buffer, needed, &needed), name);
        }

        return needed == bytes.Length ? bytes : bytes[..(int)needed];
    }

    /// <summary>
    /// Takes components off an entity and keeps each whole, an asset handle's included, under
    /// <paramref name="token"/> for <see cref="PutBackComponents"/>: what an undo of Remove Component needs.
    /// Components it lacks are passed over; the same token again replaces what was kept. Structural.
    /// </summary>
    /// <returns>How many it took.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public int TakeComponents(ulong entity, ReadOnlySpan<ComponentId> components, ulong token)
    {
        ThrowIfDisposed();

        Span<uint> ids = components.Length <= 64 ? stackalloc uint[components.Length] : new uint[components.Length];
        for (int at = 0; at < components.Length; at++)
        {
            ids[at] = components[at].Value;
        }

        uint taken;
        fixed (uint* buffer = ids)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_components_take(_handle, entity, buffer, (uint)ids.Length, token, &taken),
                nameof(AbyssFfi.abyss_entity_components_take));
        }

        RefreshVersion();
        return (int)taken;
    }

    /// <summary>
    /// Puts back on an entity what <see cref="TakeComponents"/> kept under
    /// <paramref name="token"/>, as it was - and keeps it, so an undo can be redone and undone again.
    /// </summary>
    /// <returns>How many it put back: none for a token nothing is kept under.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public int PutBackComponents(ulong entity, ulong token)
    {
        ThrowIfDisposed();

        uint restored;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_components_restore(_handle, entity, token, &restored),
            nameof(AbyssFfi.abyss_entity_components_restore));

        RefreshVersion();
        return (int)restored;
    }

    /// <summary>
    /// Takes an entity and everything under it out of the world, each value kept whole under
    /// <paramref name="token"/> for <see cref="PutBackEntities"/>: what the hierarchy's Delete does. The
    /// same token again replaces what was kept. Structural.
    /// </summary>
    /// <returns>Where it was, and how many entities went.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidPlacement"/> for the engine's own, which nobody takes out of
    /// the world, and <see cref="AbyssStatus.EntityNotFound"/> for an entity that is not there.
    /// Nothing is taken then.
    /// </exception>
    public TakenEntities TakeEntities(ulong entity, ulong token)
    {
        ThrowIfDisposed();

        ulong parent;
        ulong before;
        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entities_take(_handle, entity, token, &parent, &before, &count),
            nameof(AbyssFfi.abyss_entities_take));

        RefreshVersion();
        return new TakenEntities(new Placement(parent, before), (int)count);
    }

    /// <summary>
    /// Keeps an entity and everything under it under <paramref name="token"/>, as <see cref="TakeEntities"/>
    /// does, and leaves them in the world: what <see cref="PutBackEntities"/> spawns then is a copy, what
    /// Duplicate makes, an entity inside a value pointing at its copy. Not structural.
    /// </summary>
    /// <returns>Where it is, and how many entities were kept.</returns>
    /// <exception cref="AbyssException">As <see cref="TakeEntities"/>; nothing is kept then.</exception>
    public TakenEntities KeepEntities(ulong entity, ulong token)
    {
        ThrowIfDisposed();

        ulong parent;
        ulong before;
        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entities_keep(_handle, entity, token, &parent, &before, &count),
            nameof(AbyssFfi.abyss_entities_keep));

        return new TakenEntities(new Placement(parent, before), (int)count);
    }

    /// <summary>
    /// Lets go of what <see cref="TakeEntities"/> or <see cref="KeepEntities"/> kept under
    /// <paramref name="token"/>, and of the assets its values held with it.
    /// </summary>
    /// <returns>Whether anything was kept under it.</returns>
    public bool ForgetEntities(ulong token)
    {
        ThrowIfDisposed();

        uint forgotten;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entities_forget(_handle, token, &forgotten),
            nameof(AbyssFfi.abyss_entities_forget));

        return forgotten != 0;
    }

    /// <summary>
    /// Puts back what <see cref="TakeEntities"/> kept under <paramref name="token"/>, each as a new
    /// entity, and keeps it, so it can be put back again.
    /// </summary>
    /// <remarks>
    /// Bevy gives an id out once, so each comes back as another entity; an entity inside a value that
    /// went with it, an <see cref="EntityRef"/> included, is the one it is now. What names one from outside
    /// still names what it did, which <see cref="Repoint"/> moves to them. The one taken first has no
    /// parent until <see cref="Place"/> gives it one. Structural.
    /// </remarks>
    /// <returns>
    /// Each as its old id and its new one, the one taken first first; none for a token nothing is
    /// kept under.
    /// </returns>
    public IReadOnlyList<(ulong Was, ulong Is)> PutBackEntities(ulong token)
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entities_put_back(_handle, token, null, 0, &count),
            nameof(AbyssFfi.abyss_entities_put_back));

        if (count == 0)
        {
            return [];
        }

        var pairs = new ulong[count * 2];
        fixed (ulong* buffer = pairs)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entities_put_back(_handle, token, buffer, count, &count),
                nameof(AbyssFfi.abyss_entities_put_back));
        }

        RefreshVersion();

        var back = new (ulong Was, ulong Is)[count];
        var made = new ulong[count];
        for (int at = 0; at < back.Length; at++)
        {
            back[at] = (pairs[at * 2], pairs[(at * 2) + 1]);
            made[at] = back[at].Is;
        }

        // An entity a C# component of one of them names, which went with it, is the one it is now too.
        Repoint(back, made);
        return back;
    }

    /// <summary>What <see cref="TakeEntities"/> keeps under <paramref name="token"/>; nothing for a token nothing is kept under.</summary>
    public TakenReport ReportTaken(ulong token)
    {
        ThrowIfDisposed();

        nint handle = _handle;
        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_entities_taken_report(handle, token, output, capacity, written),
            nameof(AbyssFfi.abyss_entities_taken_report));

        using var report = JsonDocument.Parse(text);
        JsonElement root = report.RootElement;

        return new TakenReport(
            [.. root.GetProperty("unkept").EnumerateArray().Select(name => name.GetString() ?? string.Empty)],
            [.. root.GetProperty("components").EnumerateArray().Select(id => new ComponentId(id.GetUInt32()))]);
    }

    /// <summary>
    /// Switches an entity on or off, and everything under it with it: off is Bevy's <c>Disabled</c>, which
    /// no query sees unless it asks, so nothing updates or draws it, and <c>DisabledByParent</c> on each
    /// descendant. Structural.
    /// </summary>
    /// <param name="entity">The entity to switch.</param>
    /// <param name="active">On, or off.</param>
    /// <returns>Whether that changed anything: false when it was already so.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool SetActive(ulong entity, bool active) =>
        active ? RemoveComponent(entity, Disabled) : AddComponent(entity, Disabled);

    /// <summary>
    /// Whether the entity itself is switched on, whatever is above it. What its checkbox shows.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool IsActiveSelf(ulong entity) => !ComponentsOf(entity).Contains(Disabled);

    /// <summary>
    /// Whether the entity is switched on and so is everything above it. Whether it is updated and
    /// drawn.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool IsActiveInHierarchy(ulong entity)
    {
        ComponentId[] carried = ComponentsOf(entity);
        return !carried.Contains(Disabled) && !carried.Contains(DisabledByParent);
    }

    /// <summary>
    /// Whether an entity is drawn, as Bevy's <c>Visibility</c> on it says: Inherited, Hidden or
    /// Visible; null for one that carries none, which Bevy draws as Inherited.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public EntityVisibility? VisibilityOf(ulong entity)
    {
        if (!ComponentsOf(entity).Contains(Visibility))
        {
            return null;
        }

        return ChoicesIn(entity, Visibility).TryGetValue(string.Empty, out string? value)
            && ComponentChoice.VariantOf(value) is { } variant
            && Enum.TryParse(variant, out EntityVisibility state)
                ? state
                : EntityVisibility.Inherited;
    }

    /// <summary>
    /// Sets whether an entity is drawn: Bevy's <c>Visibility</c>, given it where it has none, or taken off
    /// for null. Hidden hides it and what under it is Inherited; Visible draws it under a hidden parent.
    /// Its systems still update it, unlike one switched off (<see cref="SetActive"/>).
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <param name="visibility">Whether it is drawn, or null to take its <c>Visibility</c> off.</param>
    /// <returns>Whether that changed anything: false when it was already so.</returns>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public bool SetVisibility(ulong entity, EntityVisibility? visibility)
    {
        if (VisibilityOf(entity) == visibility)
        {
            return false;
        }

        if (visibility is not { } state)
        {
            return RemoveComponent(entity, Visibility);
        }

        AddComponent(entity, Visibility);
        SetChoice(entity, Visibility, string.Empty, $"\"{state}\"");
        return true;
    }

    /// <summary>
    /// What above an entity hides it: the nearest set Hidden, unless one set Visible comes first;
    /// null where nothing above it does. Whatever the entity itself is set to.
    /// </summary>
    /// <exception cref="AbyssException">The entity is gone.</exception>
    public ulong? HiddenBy(ulong entity)
    {
        for (ulong? above = ParentOf(entity); above is ulong at; above = ParentOf(at))
        {
            switch (VisibilityOf(at))
            {
                case EntityVisibility.Hidden:
                    return at;
                case EntityVisibility.Visible:
                    return null;
            }
        }

        return null;
    }

    /// <summary>Bevy's <c>Visibility</c>, which every world that can draw registers.</summary>
    private ComponentId Visibility => _visibility ??= ComponentByName("Visibility")
        ?? throw new InvalidOperationException("The engine did not register Bevy's Visibility.");

    /// <summary>Bevy's <c>Disabled</c>, which every world registers as it is made.</summary>
    private ComponentId Disabled => _disabled ??= ComponentByName("Disabled")
        ?? throw new InvalidOperationException("The engine did not register Bevy's Disabled.");

    /// <summary>The engine's <c>DisabledByParent</c>, which every world registers as it is made.</summary>
    private ComponentId DisabledByParent => _disabledByParent ??= ComponentByName("DisabledByParent")
        ?? throw new InvalidOperationException("The engine did not register DisabledByParent.");

    /// <summary>
    /// The local transform, Bevy's <c>Transform</c>, bound to this world, its mirror's offsets checked
    /// against the Rust compiler's on first call, as the type is <c>#[repr(Rust)]</c>. A spawned transform
    /// is zeroed, not the identity.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The managed mirror and the engine disagree about where a field is: a build to stop, as reading
    /// through the mirror would misread every entity.
    /// </exception>
    public ComponentType<Transform> Transform()
    {
        ComponentType<Transform> type = EngineComponent<Transform>("Transform");

        // Once per world rather than once per call: the table is static in the native library, so
        // the answer cannot change under a running process, and this is on the path every game
        // takes to reach its transforms.
        if (!_transformChecked)
        {
            Abyss.Core.Transform.CheckMirror(LayoutOf("Transform"));
            _transformChecked = true;
        }

        return type;
    }

    /// <summary>
    /// The world-space transform, Bevy's <c>GlobalTransform</c>, an affine matrix, bound to this world and
    /// checked as <see cref="Transform"/> is. Written by Bevy's propagation in <see cref="RunBevyFrame"/>:
    /// read it, do not write it.
    /// </summary>
    public ComponentType<GlobalTransform> GlobalTransform()
    {
        ComponentType<GlobalTransform> type = EngineComponent<GlobalTransform>("GlobalTransform");

        if (!_globalTransformChecked)
        {
            Abyss.Core.GlobalTransform.CheckMirror(LayoutOf("GlobalTransform"));
            _globalTransformChecked = true;
        }

        return type;
    }

    /// <summary>
    /// Spawns <paramref name="count"/> zero-initialized entities, each carrying every listed component; fill
    /// them through the chunk spans afterwards.
    /// </summary>
    public void Spawn(int count, params ReadOnlySpan<ComponentId> components)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (components.IsEmpty)
        {
            throw new ArgumentException("An entity must have at least one component.", nameof(components));
        }

        Span<uint> ids = components.Length <= 16
            ? stackalloc uint[components.Length]
            : new uint[components.Length];

        for (int i = 0; i < components.Length; i++)
        {
            ids[i] = components[i].Value;
        }

        fixed (uint* p = ids)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_spawn_batch(_handle, p, (uint)ids.Length, (uint)count),
                nameof(AbyssFfi.abyss_entity_spawn_batch));
        }

        RefreshVersion();
    }

    /// <summary>Creates a query over the given terms. Column order follows term order.</summary>
    public Query CreateQuery(params ReadOnlySpan<QueryTerm> terms)
        => Query.Create(this, terms, default);

    /// <summary>
    /// Creates a query over the given terms, narrowed by presence filters, which produce no columns but let
    /// two writers of a component be seen as disjoint (<see cref="QueryFilter"/>).
    /// </summary>
    public Query CreateQuery(ReadOnlySpan<QueryTerm> terms, ReadOnlySpan<QueryFilter> filters)
        => Query.Create(this, terms, filters);

    /// <summary>
    /// Whether development-time borrow checking is active; off by default. When on, resolving a query borrows
    /// the components its terms name, and a resolve aliasing an outstanding borrow fails: two queries writing
    /// one column at once. Costs a counter per component per resolve: for development builds.
    /// </summary>
    public bool BorrowChecking
    {
        get
        {
            ThrowIfDisposed();
            uint enabled;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_borrow_checking(_handle, &enabled),
                nameof(AbyssFfi.abyss_world_borrow_checking));

            _borrowChecking = enabled != 0;
            return _borrowChecking;
        }

        set
        {
            ThrowIfDisposed();
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_set_borrow_checking(_handle, value ? 1u : 0u),
                nameof(AbyssFfi.abyss_world_set_borrow_checking));

            _borrowChecking = value;
        }
    }

    /// <summary>
    /// The cached borrow-checking flag, so releasing a borrow with checking off is a field read, which keeps
    /// <c>using var chunks = query.Resolve();</c> free in release builds.
    /// </summary>
    internal bool BorrowCheckingCached
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _borrowChecking;
    }

    /// <summary>
    /// Registers a component set entities can be created with, given, or stripped of at runtime, validated
    /// once here rather than on every command.
    /// </summary>
    public Archetype CreateArchetype(params ReadOnlySpan<ComponentId> components)
    {
        ThrowIfDisposed();

        Span<uint> ids = components.Length <= 16
            ? stackalloc uint[components.Length]
            : new uint[components.Length];

        for (int i = 0; i < components.Length; i++)
        {
            ids[i] = components[i].Value;
        }

        uint archetype;
        fixed (uint* pointer = ids)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_archetype_register(_handle, pointer, (uint)ids.Length, &archetype),
                nameof(AbyssFfi.abyss_archetype_register));
        }

        _archetypeComponents[archetype] = components.ToArray();
        return new Archetype(archetype);
    }

    /// <summary>The components of each archetype registered, in the order of their columns in a spawn's payload.</summary>
    private readonly Dictionary<uint, ComponentId[]> _archetypeComponents = [];

    /// <summary>What a new value of a component declared from C# starts as, by its id, where that is not zero; see <see cref="SetComponentStart{T}"/>.</summary>
    private readonly Dictionary<uint, byte[]> _starts = [];

    /// <summary>
    /// Fills a spawn's or an add's payload, <paramref name="count"/> entities of
    /// <paramref name="archetype"/>, with what each component's new value starts as - a C# struct's
    /// field initializers - where it starts as anything but zero, as the payload is otherwise.
    /// </summary>
    internal void FillStarts(Archetype archetype, Span<byte> payload, ReadOnlySpan<uint> offsets, int count)
    {
        if (_starts.Count == 0 || !_archetypeComponents.TryGetValue(archetype.Value, out ComponentId[]? components))
        {
            return;
        }

        for (int column = 0; column < components.Length && column < offsets.Length; column++)
        {
            if (!_starts.TryGetValue(components[column].Value, out byte[]? start))
            {
                continue;
            }

            Span<byte> values = payload[(int)offsets[column]..];
            for (int entity = 0; entity < count; entity++)
            {
                start.CopyTo(values[(entity * start.Length)..]);
            }
        }
    }

    /// <summary>
    /// Creates a command buffer that records against this world, unrestricted: a system's own is held to
    /// what it declared.
    /// </summary>
    public CommandBuffer CreateCommandBuffer()
    {
        ThrowIfDisposed();
        return new CommandBuffer(this, "ad-hoc", StructuralAccess.Everything);
    }

    /// <summary>Applies a command buffer recorded outside a schedule, for setup code and tests; a system's is applied by the schedule.</summary>
    public CommandOutcome Apply(CommandBuffer commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ThrowIfDisposed();
        return commands.Apply();
    }

    /// <summary>Reserves entity ids that a later spawn will create.</summary>
    internal void ReserveEntities(Span<ulong> entities)
    {
        if (entities.IsEmpty)
        {
            return;
        }

        fixed (ulong* pointer = entities)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entities_reserve(_handle, (uint)entities.Length, pointer),
                nameof(AbyssFfi.abyss_entities_reserve));
        }
    }

    /// <summary>Hands reserved ids back, so abandoning a spawn does not consume them.</summary>
    internal void ReleaseEntities(ReadOnlySpan<ulong> entities)
    {
        if (entities.IsEmpty || _handle == 0)
        {
            return;
        }

        fixed (ulong* pointer = entities)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entities_release(_handle, pointer, (uint)entities.Length),
                nameof(AbyssFfi.abyss_entities_release));
        }
    }

    internal int ArchetypeComponentCount(Archetype archetype)
    {
        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_archetype_component_count(_handle, archetype.Value, &count),
            nameof(AbyssFfi.abyss_archetype_component_count));
        return (int)count;
    }

    /// <summary>
    /// Asks the native side where each component's column starts in a spawn payload: one side owns the rule,
    /// so the two cannot drift into misaligned data.
    /// </summary>
    internal int ArchetypeLayout(Archetype archetype, int entityCount, Span<uint> offsets)
    {
        uint total;
        fixed (uint* pointer = offsets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_archetype_layout(
                    _handle,
                    archetype.Value,
                    (uint)entityCount,
                    pointer,
                    &total),
                nameof(AbyssFfi.abyss_archetype_layout));
        }

        return (int)total;
    }

    /// <summary>
    /// Registers <typeparamref name="T"/> as a resource type, singleton data with no entity, plain data as a
    /// component is; <see cref="InsertResource{T}"/> gives it a value.
    /// </summary>
    /// <remarks>
    /// Once a type and a name: registering again gives back the same resource, so a plugin built at every Play
    /// keeps one, as Bevy never takes an id back (bevy_ecs 0.19.1, <c>src/component/register.rs:291</c>). A
    /// game's scripts built again are other types, so a resource whose fields changed is new.
    /// </remarks>
    /// <param name="name">What it is called; defaults to the type's name.</param>
    public ResourceType<T> RegisterResource<T>(string? name = null)
        where T : unmanaged
    {
        ThrowIfDisposed();

        string called = name ?? typeof(T).Name;
        if (_resources.TryGetValue((typeof(T), called), out uint known))
        {
            return new ResourceType<T>(known);
        }

        uint id;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_register(
                _handle,
                called,
                (uint)sizeof(T),
                (uint)AlignmentOf<T>(),
                &id),
            nameof(AbyssFfi.abyss_resource_register));

        _resources[(typeof(T), called)] = id;
        return new ResourceType<T>(id);
    }

    /// <summary>The resource <typeparamref name="T"/> was registered as under a name; see <see cref="RegisterResource{T}"/>.</summary>
    /// <param name="name">What it was called; defaults to the type's name.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not registered as a resource under that name in this world.</exception>
    public ResourceType<T> Resource<T>(string? name = null)
        where T : unmanaged
    {
        ThrowIfDisposed();

        return _resources.TryGetValue((typeof(T), name ?? typeof(T).Name), out uint id)
            ? new ResourceType<T>(id)
            : throw new InvalidOperationException(
                $"{typeof(T).Name} is not registered as a resource in this world: register it before anything " +
                $"asks for it, with RegisterResource<{typeof(T).Name}>().");
    }

    /// <summary>
    /// Gives the resource a zero-initialized value, replacing any existing one. The first insertion spawns the
    /// entity holding it, so outstanding chunks are stale.
    /// </summary>
    public void InsertResource<T>(ResourceType<T> resource)
        where T : unmanaged
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_insert(_handle, resource.Id.Value),
            nameof(AbyssFfi.abyss_resource_insert));

        RefreshVersion();
    }

    /// <summary>Removes the resource's value. Returns whether there was one.</summary>
    public bool RemoveResource<T>(ResourceType<T> resource)
        where T : unmanaged
    {
        ThrowIfDisposed();

        uint removed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_remove(_handle, resource.Id.Value, &removed),
            nameof(AbyssFfi.abyss_resource_remove));

        RefreshVersion();
        return removed != 0;
    }

    /// <summary>
    /// Takes away the resource's value and the entity it was held on, which a removal keeps for the
    /// next value: what a registration nothing will give a value again is let go of with, as the code
    /// that registered it is.
    /// </summary>
    private void ForgetResource(uint resource)
    {
        uint removed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_forget(_handle, resource, &removed),
            nameof(AbyssFfi.abyss_resource_forget));

        RefreshVersion();
    }

    /// <summary>Whether the resource currently holds a value.</summary>
    public bool HasResource<T>(ResourceType<T> resource)
        where T : unmanaged
    {
        ThrowIfDisposed();

        uint present;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_has(_handle, resource.Id.Value, &present),
            nameof(AbyssFfi.abyss_resource_has));

        return present != 0;
    }

    /// <summary>
    /// Reads and writes a resource outside a system, in place in native memory, valid until the world changes
    /// shape. A system declares its resources and takes <see cref="Res{T}"/>/<see cref="ResMut{T}"/> instead.
    /// </summary>
    /// <remarks>
    /// With <see cref="BorrowChecking"/> on, the borrow is checked at the call only, as a <c>ref T</c> outlives
    /// any scope: use <see cref="BorrowResource{T}"/> where the borrow must last as long as the reference.
    /// </remarks>
    /// <exception cref="AbyssException">
    /// Borrow checking is on and something else holds the resource.
    /// </exception>
    public ref T ResourceValue<T>(ResourceType<T> resource)
        where T : unmanaged
    {
        byte* pointer = FetchResource(resource.Id);
        ReleaseResource(resource.Id);
        return ref *(T*)pointer;
    }

    /// <summary>
    /// Takes an exclusive borrow of a resource and holds it until the borrow is disposed, the counterpart of
    /// <c>using var chunks = query.Resolve();</c>. Prefer it to <see cref="ResourceValue{T}"/> where the
    /// reference is kept for more than one statement.
    /// </summary>
    /// <exception cref="AbyssException">
    /// Borrow checking is on and something else holds the resource.
    /// </exception>
    public ResourceBorrow<T> BorrowResource<T>(ResourceType<T> resource)
        where T : unmanaged
        => new(this, resource.Id, FetchResource(resource.Id));

    /// <summary>Fetches one resource exclusively, taking the borrow that implies.</summary>
    private byte* FetchResource(ResourceId resource)
    {
        ThrowIfDisposed();

        NativeResourceTerm term = ExclusiveTerm(resource);
        byte* pointer;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_pointers(_handle, &term, 1, &pointer),
            nameof(AbyssFfi.abyss_resource_pointers));

        return pointer;
    }

    /// <summary>Gives back what <see cref="FetchResource"/> took.</summary>
    internal void ReleaseResource(ResourceId resource)
    {
        if (!_borrowChecking || _handle == 0)
        {
            return;
        }

        NativeResourceTerm term = ExclusiveTerm(resource);
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_release(_handle, &term, 1),
            nameof(AbyssFfi.abyss_resource_release));
    }

    private static NativeResourceTerm ExclusiveTerm(ResourceId resource)
        => new() { ResourceId = resource.Value, Access = (uint)ComponentAccess.Write };

    /// <summary>
    /// Fetches pointers for several resources in one crossing, taking their borrows, shared or exclusive by
    /// term. All or nothing: a missing resource leaves <paramref name="destination"/> untouched and takes none.
    /// </summary>
    internal void ResourcePointers(ReadOnlySpan<NativeResourceTerm> terms, Span<nint> destination)
    {
        if (terms.IsEmpty)
        {
            return;
        }

        fixed (NativeResourceTerm* termPointer = terms)
        fixed (nint* target = destination)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_resource_pointers(_handle, termPointer, (uint)terms.Length, (byte**)target),
                nameof(AbyssFfi.abyss_resource_pointers));
        }
    }

    /// <summary>Releases the borrows <see cref="ResourcePointers"/> took; no crossing at all with borrow checking off.</summary>
    internal void ReleaseResources(ReadOnlySpan<NativeResourceTerm> terms)
    {
        if (terms.IsEmpty || !_borrowChecking || _handle == 0)
        {
            return;
        }

        fixed (NativeResourceTerm* termPointer = terms)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_resource_release(_handle, termPointer, (uint)terms.Length),
                nameof(AbyssFfi.abyss_resource_release));
        }
    }

    /// <summary>Number of systems registered with this world.</summary>
    public int SystemCount
    {
        get
        {
            ThrowIfDisposed();
            uint count;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_system_count(_handle, &count),
                nameof(AbyssFfi.abyss_system_count));
            return (int)count;
        }
    }

    /// <summary>
    /// Declares a system by the access it will take, validated as a query's would be, so a shape a query
    /// would reject is refused here rather than mid-frame.
    /// </summary>
    /// <param name="name">Display name, used in conflict diagnostics.</param>
    /// <param name="terms">The components the system reads and writes.</param>
    /// <param name="filters">Presence constraints narrowing which entities it applies to.</param>
    /// <param name="resources">The resources the system reads and writes.</param>
    public SystemId RegisterSystem(
        string name,
        ReadOnlySpan<QueryTerm> terms,
        ReadOnlySpan<QueryFilter> filters = default,
        ReadOnlySpan<ResourceTerm> resources = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // A system touching only resources is legitimate - a clock advancing, say - but one
        // touching neither components nor resources does nothing at all.
        if (terms.IsEmpty && resources.IsEmpty)
        {
            throw new ArgumentException(
                "A system must declare at least one component or resource.",
                nameof(terms));
        }

        Span<NativeQueryTerm> nativeTerms = terms.Length <= 16
            ? stackalloc NativeQueryTerm[terms.Length]
            : new NativeQueryTerm[terms.Length];

        for (int i = 0; i < terms.Length; i++)
        {
            nativeTerms[i] = terms[i].ToNative();
        }

        Span<NativeQueryFilter> nativeFilters = filters.Length <= 16
            ? stackalloc NativeQueryFilter[filters.Length]
            : new NativeQueryFilter[filters.Length];

        for (int i = 0; i < filters.Length; i++)
        {
            nativeFilters[i] = filters[i].ToNative();
        }

        Span<NativeResourceTerm> nativeResources = resources.Length <= 16
            ? stackalloc NativeResourceTerm[resources.Length]
            : new NativeResourceTerm[resources.Length];

        for (int i = 0; i < resources.Length; i++)
        {
            nativeResources[i] = resources[i].ToNative();
        }

        uint id;
        fixed (NativeQueryTerm* t = nativeTerms)
        fixed (NativeQueryFilter* f = nativeFilters)
        fixed (NativeResourceTerm* r = nativeResources)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_system_register(
                    _handle,
                    name,
                    t,
                    (uint)terms.Length,
                    f,
                    (uint)filters.Length,
                    r,
                    (uint)resources.Length,
                    &id),
                nameof(AbyssFfi.abyss_system_register));
        }

        return new SystemId(id);
    }

    /// <summary>Removes every registered system. Ids are not stable across this call.</summary>
    public void ClearSystems()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_system_clear(_handle),
            nameof(AbyssFfi.abyss_system_clear));
    }

    /// <summary>
    /// Removes every system registered after the first <paramref name="count"/>, keeping those with their ids:
    /// what Stop does, the game's going and the engine's and what always runs staying. Take the count from
    /// <see cref="SystemCount"/> before registering what is to go.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public void ClearSystemsAfter(int count)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_system_clear_after(_handle, (uint)count),
            nameof(AbyssFfi.abyss_system_clear_after));
    }

    /// <summary>Whether two systems may be in flight at the same time.</summary>
    public bool AreCompatible(SystemId first, SystemId second)
    {
        ThrowIfDisposed();
        uint compatible;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_system_compatible(_handle, first.Value, second.Value, &compatible),
            nameof(AbyssFfi.abyss_system_compatible));
        return compatible != 0;
    }

    /// <summary>
    /// Computes the conflict graph over every registered system: systems no conflict joins may run
    /// concurrently. Allocates; for when the schedule is built, not every frame.
    /// </summary>
    public IReadOnlyList<SystemConflict> ComputeSystemConflicts()
    {
        ThrowIfDisposed();

        NativeSystemConflict* conflicts;
        uint count;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_schedule_conflicts(_handle, &conflicts, &count),
            nameof(AbyssFfi.abyss_schedule_conflicts));

        if (count == 0)
        {
            return [];
        }

        var result = new SystemConflict[count];
        for (uint i = 0; i < count; i++)
        {
            ref readonly NativeSystemConflict native = ref conflicts[i];

            var components = new ComponentId[native.ComponentCount];
            for (uint c = 0; c < native.ComponentCount; c++)
            {
                components[c] = new ComponentId(native.Components[c]);
            }

            result[i] = new SystemConflict(
                new SystemId(native.FirstSystem),
                new SystemId(native.SecondSystem),
                components,
                native.Total != 0);
        }

        return result;
    }

    /// <summary>Advances the world's change tick, delimiting one frame.</summary>
    public void Tick()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_world_tick(_handle), nameof(AbyssFfi.abyss_world_tick));
        ForgetSweptTexts();
        ForgetFired();
        ForgetInput();
    }

    /// <summary>
    /// Runs one frame of Bevy's schedule, everything Bevy's plugins install; not the managed
    /// <see cref="Schedule"/>, which a frame runs as well in the order the game wants. Every outstanding
    /// chunk is stale afterwards.
    /// </summary>
    /// <returns>
    /// <c>false</c> if a plugin, the renderer, is still starting up and no frame ran: try again next frame.
    /// </returns>
    public unsafe bool RunBevyFrame()
    {
        ThrowIfDisposed();

        int ran;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_bevy_update(_handle, &ran),
            nameof(AbyssFfi.abyss_bevy_update));

        RefreshVersion();
        ForgetFired();
        ForgetInput();
        return ran != 0;
    }

    /// <summary>The operating system's handle for this world's window, and which kind it is.</summary>
    /// <returns>The handle and its kind, or <c>null</c> until the loop has run a frame, when Bevy creates the window.</returns>
    public (WindowHandleKind Kind, ulong Handle)? WindowHandle()
    {
        ThrowIfDisposed();

        uint kind;
        ulong handle;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_handle(_handle, &kind, &handle),
            nameof(AbyssFfi.abyss_window_handle));

        return kind == 0 ? null : ((WindowHandleKind)kind, handle);
    }

    /// <summary>
    /// Describes the GPU the renderer runs on, or an empty string until its device is built: whether it got
    /// the real GPU or fell back to software, which a cleared window cannot tell.
    /// </summary>
    public string RendererDescription()
    {
        ThrowIfDisposed();

        uint needed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_adapter(_handle, null, 0, &needed),
            nameof(AbyssFfi.abyss_render_adapter));

        if (needed <= 1)
        {
            return string.Empty;
        }

        Span<byte> buffer = needed <= 256 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* target = buffer)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_render_adapter(_handle, target, needed, &needed),
                nameof(AbyssFfi.abyss_render_adapter));
        }

        // `needed` counts the trailing NUL, which a managed string does not want.
        return System.Text.Encoding.UTF8.GetString(buffer[..((int)needed - 1)]);
    }

    /// <summary>
    /// Changes the color the window is cleared to each frame: red, green, blue and alpha in sRGB, zero to one.
    /// The sky behind a scene; a camera's fog of the same color (<see cref="SetFog"/>) makes the two one.
    /// </summary>
    public void SetClearColor(float r, float g, float b, float a = 1f)
    {
        ThrowIfDisposed();

        float* rgba = stackalloc float[4] { r, g, b, a };
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_set_clear_color(_handle, rgba),
            nameof(AbyssFfi.abyss_render_set_clear_color));
    }

    /// <summary>
    /// Whether <see cref="RunFrameLoop"/> ran and ended, taking the world with it: every call on it
    /// fails with <see cref="AbyssStatus.AppExited"/> from then on, so what is let go of afterwards -
    /// a game stopped as the editor closes - asks nothing of it.
    /// </summary>
    public bool LoopEnded { get; private set; }

    /// <summary>
    /// Whether <see cref="RunFrameLoop"/> started the loop on a page's frames, in a browser, and
    /// returned as it did: the world is the page's from then on, run for as long as the page is
    /// open, and <see cref="Dispose"/> lets it be.
    /// </summary>
    public bool LoopOnPage { get; private set; }

    /// <summary>The frame loop's state on a page, held for as long as the page calls it.</summary>
    private GCHandle _pageLoop;

    /// <summary>
    /// Hands the frame loop to Bevy, whose windowing takes the thread, calling <paramref name="frame"/> once a
    /// frame until it returns <c>true</c> or Bevy exits.
    /// </summary>
    /// <param name="frame">
    /// The game's frame, receiving the seconds that really passed since the previous one; the
    /// game's own - paused, scaled - are <see cref="GameTime.DeltaTime"/> of <see cref="Time"/>,
    /// read as the frame starts. Everything a host-driven loop did per frame goes in here -
    /// <see cref="Schedule.Run"/>, command application, the lot. Return <c>true</c> to ask the loop
    /// to stop.
    /// </param>
    /// <param name="fixedStep">
    /// The game's fixed systems, if it has any: called once for each step of the game's fixed clock,
    /// from Bevy's <c>FixedUpdate</c>, before the frame's <paramref name="frame"/>, with the step -
    /// <see cref="Schedule.RunFixed"/>. An exception thrown by it stops the loop as one thrown by
    /// <paramref name="frame"/> does.
    /// </param>
    /// <returns>The process exit code Bevy settled on; 0 for a clean exit.</returns>
    /// <remarks>
    /// It returns when the loop ends, and the world is gone with it: Bevy's <c>App::run</c> never gives the
    /// app back, so every call fails with <see cref="AbyssStatus.AppExited"/> and only <see cref="Dispose"/>
    /// is left. An exception thrown by <paramref name="frame"/> ends the loop and is rethrown here, as it must
    /// not unwind into Rust; a panic in the engine ends it after that frame, thrown as
    /// <see cref="AbyssStatus.Poisoned"/> with the panic's message. In a browser it returns 0 as the loop
    /// starts (<see cref="LoopOnPage"/>), and a frame's exception is written to the log.
    /// </remarks>
    public unsafe int RunFrameLoop(Func<float, bool> frame, Action<float>? fixedStep = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ThrowIfDisposed();

        var state = new FrameLoopState(this, frame, fixedStep);
        GCHandle handle = GCHandle.Alloc(state);
        delegate* unmanaged[Cdecl]<nint, NativeFrameTime*, int> stepping = fixedStep is null ? null : &FixedThunk;

        try
        {
            int exitCode;
            int status = AbyssFfi.abyss_app_run(
                _handle,
                &FrameThunk,
                stepping,
                GCHandle.ToIntPtr(handle),
                &exitCode);

            // On a page: started, and the state the page's frames are given is theirs from now on.
            if (Browser.IsHost && status == AbyssStatus.Ok)
            {
                LoopOnPage = true;
                _pageLoop = handle;
                handle = default;
                return exitCode;
            }

            LoopEnded = true;

            // Except when the world was poisoned: a call from the frame panicked, the engine ended
            // the loop for it, and whatever the frame threw after was a call refused because of it.
            // The status says what the panic was.
            if (status == AbyssStatus.Poisoned)
            {
                AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_app_run));
            }

            // Otherwise the managed failure is the more useful one: a status of Ok with a stored
            // exception means the loop ended because the game's frame threw, and reporting the
            // status would say nothing about why.
            if (state.Failure is { } failure)
            {
                throw new InvalidOperationException(
                    "The frame loop stopped because the game's frame threw. See the inner exception.",
                    failure);
            }

            AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_app_run));

            // Deliberately no RefreshVersion(): there is no version left to read. The world went
            // with the runner, so asking for one fails with AppExited - which is how this was
            // found, by a test that expected AppExited from a later call and got it from here.
            return exitCode;
        }
        finally
        {
            if (handle.IsAllocated)
            {
                handle.Free();
            }
        }
    }

    /// <summary>The managed state one running frame loop needs, reached through a GC handle.</summary>
    private sealed class FrameLoopState(World world, Func<float, bool> frame, Action<float>? fixedStep)
    {
        public World World { get; } = world;

        public Func<float, bool> Frame { get; } = frame;

        public Action<float>? FixedStep { get; } = fixedStep;

        public Exception? Failure { get; set; }
    }

    /// <summary>
    /// The unmanaged entry point Bevy calls once a frame: static and <c>UnmanagedCallersOnly</c>, a plain
    /// function pointer NativeAOT can take, reaching the loop's state through the GC handle in
    /// <paramref name="userData"/>.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int FrameThunk(nint userData, NativeFrameTime* time)
    {
        var state = (FrameLoopState)GCHandle.FromIntPtr(userData).Target!;

        try
        {
            state.World.Time.Frame(*time);
            return state.Frame(time->UnscaledDelta) ? 1 : 0;
        }
        catch (Exception error)
        {
            // Never let this cross back into Rust. Stopping the loop and rethrowing from
            // `RunFrameLoop` puts the exception where a caller can actually catch it; on a page,
            // where it returned long ago, the log is where it goes.
            state.Failure = error;
            if (state.World.LoopOnPage)
            {
                Log.Write(LogSeverity.Error, "Abyss.Core", $"The game stopped: its frame threw. {error}");
            }

            return 1;
        }
    }

    /// <summary>The unmanaged entry point Bevy calls once per fixed step, as <see cref="FrameThunk"/> is called once per frame.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int FixedThunk(nint userData, NativeFrameTime* time)
    {
        var state = (FrameLoopState)GCHandle.FromIntPtr(userData).Target!;

        // A frame that threw has asked the loop to end; the steps before Bevy ends it are not taken.
        if (state.Failure is not null)
        {
            return 1;
        }

        try
        {
            state.World.Time.BeginStep(*time);
            state.FixedStep?.Invoke(time->Delta);
            return 0;
        }
        catch (Exception error)
        {
            state.Failure = error;
            return 1;
        }
        finally
        {
            state.World.Time.EndStep();
        }
    }

    /// <summary>Re-reads the structural version from the native core, after Rust changed the world other than through this class.</summary>
    public void RefreshVersion()
    {
        ThrowIfDisposed();
        ulong version;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_world_version(_handle, &version),
            nameof(AbyssFfi.abyss_world_version));
        _version = version;
    }

    /// <summary>Destroys the world. Every chunk pointer taken from it becomes dangling.</summary>
    public void Dispose()
    {
        // Its loop runs on a page's frames, which go on calling it; see LoopOnPage.
        if (LoopOnPage)
        {
            return;
        }

        _sessions.EndAll();
        if (_handle != 0)
        {
            _ui?.End(despawn: false);
            _preferences?.LetGo();
        }

        ClosePacks();
        LetGoOfTexts();

        if (_handle != 0)
        {
            AbyssFfi.abyss_world_destroy(_handle);
            _handle = 0;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the native world if <see cref="Dispose"/> was never called.</summary>
    ~World() => Dispose();

    /// <summary>
    /// Throws if the world is gone, or if this thread is running a slice of
    /// <see cref="SystemContext.ForEachChunkParallel"/>, where every call on the world is refused.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_handle == 0, typeof(World));
        ParallelBody.ThrowIfInside("The world");
    }

    /// <summary>
    /// The alignment the native side must use for <typeparamref name="T"/>: the offset the CLR gives the
    /// second field of a <c>struct { byte, T }</c>, as C# has no <c>alignof</c>.
    /// </summary>
    private static int AlignmentOf<T>()
        where T : unmanaged
        => sizeof(AlignmentProbe<T>) - sizeof(T);

    private struct AlignmentProbe<T>
        where T : unmanaged
    {
#pragma warning disable CS0649 // Never assigned: only the layout matters.
        public byte Padding;
        public T Value;
#pragma warning restore CS0649
    }
}
