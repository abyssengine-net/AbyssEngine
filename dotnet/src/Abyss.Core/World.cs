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

    /// <summary>Bevy's <c>Visibility</c>, which <see cref="VisibilityOf"/> reads, found the first time asked.</summary>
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
        hint with { Choices = hint.Choices.Select(static choice => choice with { FormerNames = choice.FormerNames.ToArray() }).ToArray(), FormerNames = hint.FormerNames.ToArray() };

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
    /// Creates a world with what <paramref name="setup"/> names, then adds the game's plugins.
    /// </summary>
    /// <param name="setup">
    /// Its window, assets and renderer, or <see langword="null"/> for none: a headless world. See
    /// <see cref="WorldSetup"/> for why they are given here and not later.
    /// </param>
    /// <exception cref="ArgumentException">The window has no title or no size.</exception>
    /// <exception cref="AbyssException">
    /// The native core refused to create the world: a GPU renderer without a window
    /// (<see cref="AbyssStatus.NoWindow"/>), or a window requested off the main thread.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The native library's ABI does not match; or, on Windows, a window is requested on a
    /// multithreaded-apartment thread, because the game's Main is not marked <c>[STAThread]</c>.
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
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_world_create(null, &handle));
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
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_world_create(&native, &handle));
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
            AbyssFfi.abyss_input_layout(&size, &align, &keyCount, &keyWords));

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
            AbyssFfi.abyss_input_action_layout(&stateSize, &padButtons, &padAxes));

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
                AbyssFfi.abyss_world_entity_count(_handle, &count));
            return (int)count;
        }
    }

    internal nint Handle
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _handle;
    }

    /// <summary>
    /// The native world for a call a facade such as <see cref="Audio"/> makes, checked as every call of the
    /// world's own is: not disposed, and not from inside a parallel body. <see cref="Handle"/> is for the hot
    /// paths that check once.
    /// </summary>
    internal nint CheckedHandle
    {
        get
        {
            ThrowIfDisposed();
            return _handle;
        }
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
                &id));

        NetInputKind<T>(id, name ?? typeof(T).Name, [], []);
        _registered.TryAdd(typeof(T), id);
        DeclaredVersion++;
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
                    &id));
        }

        // Which fields are turns, which the engine cannot tell from four numbers by the table: said
        // each time, so a component built again with its turn taken away has none.
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_component_set_turns(_handle, id, string.Join('\n', hints.ToArray().Where(hint => hint.Turn).Select(hint => hint.Field))));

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

        Replicated<T>(id, name ?? typeof(T).Name, fields, hints);
        NetInputKind<T>(id, name ?? typeof(T).Name, fields, hints);

        if (_registered.TryAdd(typeof(T), id))
        {
            _formerlyDeclared = null;
        }

        ComponentsVersion++;
        DeclaredVersion++;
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
            AbyssFfi.abyss_component_set_start(_handle, type.Id.Value, (byte*)&value, (uint)sizeof(T)));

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

        DeclaredVersion++;
    }

    /// <summary>A number that changes whenever a component is registered with a field table, for an editor to see what curves can name has.</summary>
    public int ComponentsVersion { get; private set; }

    /// <summary>
    /// A number that changes whenever what a component's name finds here, or how what it finds is laid
    /// out or starts, may have: a registration, a start said, a name kept missing or declared again, a
    /// rename, a type let go of or adopted. For what works a scene's components out once and keeps it,
    /// as a prefab's instances do, to see when it has to again.
    /// </summary>
    internal int DeclaredVersion { get; private set; }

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
            if (!IsFieldsOnly(name) && (!named.TryGetValue(name, out ComponentId kept) || kept.Value < id))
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
            AbyssFfi.abyss_engine_component_lookup(_handle, name, &id, &size, &align));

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
    /// (<c>#[reflect(Component)]</c>). Read the values with <see cref="Chunk.GetReadOnlyFieldView{T}"/> and
    /// write them with <see cref="Chunk.GetFieldView{T}"/>; a mirror (<see cref="EngineComponent{T}"/>) is
    /// faster where there is one. A component with nothing describable in it, such as a Rust enum, has no
    /// fields.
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
            AbyssFfi.abyss_component_lookup(_handle, name, &id, &size, &align));

        return ComponentLayout.LoadById(_handle, name, new ComponentId(id), (int)size);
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
            AbyssFfi.abyss_render_entities(_handle, &camera, &light, &found));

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
            AbyssFfi.abyss_render_visible_count(_handle, &count));

        return count;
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
            AbyssFfi.abyss_window_size(_handle, &width, &height, &scale, &found));

        return found != 0 ? (width, height, scale) : null;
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

    /// <summary>A call that writes up to <c>capacity</c> values into a buffer and says how many it wrote and how many there are.</summary>
    internal delegate int ArrayCall<T>(T* output, uint capacity, uint* written, uint* total)
        where T : unmanaged;

    /// <summary>Makes an <see cref="ArrayCall{T}"/> twice - once to ask how many, once to read them - and gives what it wrote.</summary>
    internal static T[] CallForArray<T>(ArrayCall<T> call, string name)
        where T : unmanaged
    {
        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(call(null, 0, &written, &total), name);
        if (total == 0)
        {
            return [];
        }

        var values = new T[total];
        fixed (T* buffer = values)
        {
            AbyssFfi.ThrowIfFailed(call(buffer, total, &written, &total), name);
        }

        return written == values.Length ? values : values[..(int)written];
    }

    /// <summary>Component ids as the engine writes them.</summary>
    private static ComponentId[] Components(uint[] ids) => Array.ConvertAll(ids, id => new ComponentId(id));

    /// <summary>
    /// Whether <paramref name="component"/> is registered only so its fields are described - an animation
    /// event, a project's settings, a kind of data asset, a window's state, an importer's settings - and is
    /// never one an entity carries.
    /// </summary>
    private bool IsFieldsOnly(string component) =>
        _animationEvents.ContainsKey(component) || IsSettingsComponent(component) || IsDataAssetComponent(component) || IsWindowStateComponent(component) || IsImportSettingsComponent(component);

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
                AbyssFfi.abyss_entity_spawn_batch(_handle, p, (uint)ids.Length, (uint)count));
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
                AbyssFfi.abyss_world_borrow_checking(_handle, &enabled));

            _borrowChecking = enabled != 0;
            return _borrowChecking;
        }

        set
        {
            ThrowIfDisposed();
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_set_borrow_checking(_handle, value ? 1u : 0u));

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
                AbyssFfi.abyss_archetype_register(_handle, pointer, (uint)ids.Length, &archetype));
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
                AbyssFfi.abyss_entities_reserve(_handle, (uint)entities.Length, pointer));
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
                AbyssFfi.abyss_entities_release(_handle, pointer, (uint)entities.Length));
        }
    }

    internal int ArchetypeComponentCount(Archetype archetype)
    {
        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_archetype_component_count(_handle, archetype.Value, &count));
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
                    &total));
        }

        return (int)total;
    }

    /// <summary>Number of systems registered with this world.</summary>
    public int SystemCount
    {
        get
        {
            ThrowIfDisposed();
            uint count;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_system_count(_handle, &count));
            return (int)count;
        }
    }

    /// <summary>Advances the world's change tick, delimiting one frame.</summary>
    public void Tick()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_world_tick(_handle));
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
            AbyssFfi.abyss_bevy_update(_handle, &ran));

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
            AbyssFfi.abyss_window_handle(_handle, &kind, &handle));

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
            AbyssFfi.abyss_render_adapter(_handle, null, 0, &needed));

        if (needed <= 1)
        {
            return string.Empty;
        }

        Span<byte> buffer = needed <= 256 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* target = buffer)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_render_adapter(_handle, target, needed, &needed));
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
            AbyssFfi.abyss_render_set_clear_color(_handle, rgba));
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
    /// Hands the frame loop to Bevy, whose windowing takes the thread, and calls <paramref name="frame"/>
    /// once a frame until it returns <c>true</c> or Bevy exits.
    /// </summary>
    /// <param name="frame">
    /// The game's frame, given the real seconds since the previous one; the game's own (paused, scaled)
    /// are <see cref="GameTime.DeltaTime"/> of <see cref="Time"/>, read as the frame starts. Everything a
    /// per-frame loop would do goes here, such as <see cref="Schedule.Run"/> and applying commands. Return
    /// <c>true</c> to stop the loop.
    /// </param>
    /// <param name="fixedStep">
    /// The game's fixed systems, if any (<see cref="Schedule.RunFixed"/>): called once per step of the
    /// game's fixed clock, from Bevy's <c>FixedUpdate</c>, before that frame's <paramref name="frame"/>,
    /// with the step. An exception from it stops the loop, as one from <paramref name="frame"/> does.
    /// </param>
    /// <returns>The process exit code Bevy chose; 0 for a clean exit.</returns>
    /// <remarks>
    /// It returns when the loop ends, and the world ends with it: Bevy's <c>App::run</c> never returns the
    /// app, so every later call fails with <see cref="AbyssStatus.AppExited"/> and only
    /// <see cref="Dispose"/> remains. An exception from <paramref name="frame"/> ends the loop and is
    /// rethrown here, since it must not unwind into Rust; a panic in the engine ends it after that frame
    /// and is thrown as <see cref="AbyssStatus.Poisoned"/> with the panic message. In a browser it returns
    /// 0 as soon as the loop starts (<see cref="LoopOnPage"/>), and a frame's exception is logged.
    /// </remarks>
    public unsafe int RunFrameLoop(Func<float, bool> frame, Action<float>? fixedStep = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ThrowIfDisposed();

        var state = new FrameLoopState(this, frame, fixedStep);
        GCHandle handle = GCHandle.Alloc(state);
        TakesFixedSteps |= fixedStep is not null;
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

            // The engine ending the loop for a reason of its own, as its renderer stopping for good: this frame is the
            // last, and the game quits in it as it would itself, its plugins told while the world is there.
            if (state.World.EngineEndsLoop())
            {
                state.World.Application.Quit();
            }

            // What arrived over the network before the game's systems read it, and what they sent after.
            state.World._network?.BeginFrame();
            bool stop = state.Frame(time->UnscaledDelta);
            state.World._network?.EndFrame();
            return stop ? 1 : 0;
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

    /// <summary>Whether the engine is ending the frame loop for a reason of its own: the frame that asks is the last.</summary>
    private unsafe bool EngineEndsLoop()
    {
        uint ending;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_app_ending(_handle, &ending));
        return ending != 0;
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
            state.World._network?.BeginStep();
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
            state.World._network?.EndStep();
            state.World.Time.EndStep();
        }
    }

    /// <summary>Re-reads the structural version from the native core, after Rust changed the world other than through this class.</summary>
    public void RefreshVersion()
    {
        ThrowIfDisposed();
        ulong version;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_world_version(_handle, &version));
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
        ReleaseNative();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases the native world if <see cref="Dispose"/> was never called. Only native memory: the packs have
    /// finalizers of their own, the sessions may be finalized already, and the garbage collector's thread is no
    /// place to save a player's settings.
    /// </summary>
    ~World() => ReleaseNative();

    /// <summary>Releases the shared texts and the native world.</summary>
    private void ReleaseNative()
    {
        LetGoOfTexts();
        if (_handle != 0)
        {
            AbyssFfi.abyss_world_destroy(_handle);
            _handle = 0;
        }
    }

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
