using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What is picked on the Input page: a map, an action of it, a binding of that and a composite's part.</summary>
/// <param name="Map">The map, by its place among the maps.</param>
/// <param name="Action">The action, by its place in the map; null for the map itself.</param>
/// <param name="Binding">The binding, by its identity; null for the action itself.</param>
/// <param name="Part">A composite's part — <c>up</c>, <c>negative</c> — or null for the binding itself.</param>
public readonly record struct InputPick(int Map, int? Action = null, ulong? Binding = null, string? Part = null);

/// <summary>What a binding added on the Input page is.</summary>
public enum NewBinding
{
    /// <summary>One key, button or stick.</summary>
    Single,

    /// <summary>Two pressed things as an axis: Negative and Positive.</summary>
    AxisComposite,

    /// <summary>Four pressed things as a vector: Up, Down, Left and Right.</summary>
    VectorComposite,
}

/// <summary>
/// Project Settings' Input page: the game's maps, actions and bindings — <c>settings/input.json</c> —
/// read as a game opens and as the file changes on disk, changed a step of the editor's undo at a
/// time, and told to the world as each change is made, a playing game keeping what each player has.
/// </summary>
/// <remarks>
/// <para>
/// <b>A change is the file's text before and after</b> (<see cref="InputFileChange"/>), raised with
/// <see cref="Changed"/>; the editor does it — and undoes it — through <see cref="Write"/>, which
/// writes the file, reads it back and tells the world, as an animator controller's change is.
/// </para>
/// <para>
/// <b>Listen</b> (<see cref="Listen"/>) asks the world to hear the next key, mouse button, gamepad
/// button or stick pushed past halfway, and binds what it hears to the binding picked; each frame
/// <see cref="Step"/> asks whether it has.
/// </para>
/// </remarks>
public sealed class InputActionsViewModel
{
    private const string Source = "input";

    private readonly IEngineGateway _engine;
    private InputActions _actions = InputActions.Default();
    private string _home = string.Empty;
    private bool _opened;
    private DateTime? _stamp;
    private bool _asking;

    /// <summary>Creates the page, told to <paramref name="engine"/>'s world.</summary>
    public InputActionsViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>A change made on the page, which the editor does and records; see the remarks.</summary>
    public event Action<Change>? Changed;

    /// <summary>Whether a game is open, whose actions these are.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>Why the page cannot be changed, or null when it can.</summary>
    public string? WhyNot => !HasGame ? "There is no game open, whose input actions these would be" : Problem;

    /// <summary>Why the game's actions could not be read, said in amber on the page; null when they could.</summary>
    public string? Problem { get; private set; }

    /// <summary>What the last change said of itself — how many bindings a new type took away — or null.</summary>
    public string? Said { get; private set; }

    /// <summary>The actions, as the page shows them.</summary>
    public InputActions Actions => _actions;

    /// <summary>What is picked.</summary>
    public InputPick Picked { get; private set; }

    /// <summary>Whether the page is listening for what to bind to the binding picked.</summary>
    public bool Listening { get; private set; }

    /// <summary>The map picked, if there is one.</summary>
    public InputMap? PickedMap => Picked.Map >= 0 && Picked.Map < _actions.Maps.Count ? _actions.Maps[Picked.Map] : null;

    /// <summary>The action picked, if there is one.</summary>
    public InputAction? PickedAction => PickedMap is { } map && Picked.Action is int at && at >= 0 && at < map.Actions.Count ? map.Actions[at] : null;

    /// <summary>The binding picked, if there is one.</summary>
    public InputBinding? PickedBinding => PickedAction?.Bindings.FirstOrDefault(binding => binding.Id == Picked.Binding);

    /// <summary>
    /// What the game's code calls the action picked, or the map, as the build writes it —
    /// <c>Actions.Player.Jump</c>, <c>Actions.Maps.UI</c> — or null where neither is picked.
    /// </summary>
    public string? PickedCodeName => PickedAction is { } action ? _actions.CodeNameOf(action)
        : PickedMap is { } map ? _actions.CodeNameOf(map)
        : null;

    /// <summary>Whether the players of the game played in the editor have bound anything of their own, which the project's cache keeps.</summary>
    public bool HasPlayersBindings => HasGame && File.Exists(PlayersBindingsIn(_home));

    /// <summary>
    /// Forgets what the players of the game played in the editor bound of their own — kept in the
    /// project's cache, apart from the built game's — the playing game's players too: each has the
    /// game's bindings again.
    /// </summary>
    /// <returns>Whether there was anything to forget.</returns>
    public bool ForgetPlayersBindings()
    {
        if (!HasPlayersBindings)
        {
            return false;
        }

        try
        {
            File.Delete(PlayersBindingsIn(_home));
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Said = $"The players' bindings could not be forgotten: {refused.Message}";
            Log.Write(LogSeverity.Warning, Source, Said);
            return false;
        }

        _engine.Post(world =>
        {
            for (int player = 0; player < World.MaxPlayers; player++)
            {
                world.InputOf(player).ResetBindings();
            }
        });
        Said = "The players' bindings are forgotten: each has the game's again.";
        return true;
    }

    /// <summary>Where the editor keeps what the players of the game at <paramref name="home"/> bound.</summary>
    private static string PlayersBindingsIn(string home) => Path.Combine(Preferences.InProject(home), Preferences.InputBindingsName + ".json");

    /// <summary>
    /// Reads the actions of the game at <paramref name="home"/>: what opening a game does. The game
    /// open already is not read again; a game with no file shows the default actions and writes
    /// nothing until they are changed.
    /// </summary>
    /// <param name="home">The game's folder; empty for none.</param>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);
        if (_opened && home == _home)
        {
            return;
        }

        _opened = true;
        _home = home;
        Picked = default;
        Listening = false;
        Read();
    }

    /// <summary>Reads the file again where it has changed on disk since it was read or written, and tells the world; what the editor does every frame.</summary>
    /// <returns>Whether it was read again.</returns>
    public bool Poll()
    {
        if (!HasGame || Stamp() == _stamp)
        {
            return false;
        }

        Read();
        Tell();
        return true;
    }

    /// <summary>Picks <paramref name="pick"/>, stopping a Listen.</summary>
    public void Pick(InputPick pick)
    {
        StopListening();
        Picked = pick;
    }

    // ---- Maps ----

    /// <summary>Adds a map after the others, New Map, and picks it.</summary>
    public bool AddMap()
    {
        int at = _actions.Maps.Count;
        return Edit("Add Input Map", actions => actions.AddMap() is not null, new InputPick(at));
    }

    /// <summary>Renames the map at <paramref name="map"/>, numbered where the name is taken.</summary>
    public bool RenameMap(int map, string name) =>
        Edit("Rename Input Map", actions => Map(actions, map) is { } found && actions.RenameMap(found, name) is not null);

    /// <summary>Takes the map at <paramref name="map"/> away, and its actions.</summary>
    public bool RemoveMap(int map) =>
        Edit("Delete Input Map", actions => Map(actions, map) is { } found && actions.RemoveMap(found), new InputPick(Math.Max(0, map - 1)));

    /// <summary>A copy of the map at <paramref name="map"/> after it, every identity its own, and picks it.</summary>
    public bool DuplicateMap(int map) =>
        Edit("Duplicate Input Map", actions => Map(actions, map) is { } found && actions.DuplicateMap(found) is not null, new InputPick(map + 1));

    /// <summary>Moves the map at <paramref name="map"/> to <paramref name="to"/>, keeping it picked.</summary>
    public bool MoveMap(int map, int to) =>
        Edit("Move Input Map", actions => Map(actions, map) is { } found && actions.MoveMap(found, to), new InputPick(to));

    /// <summary>Sets the priority of the map at <paramref name="map"/>.</summary>
    public bool SetPriority(int map, int priority) =>
        Edit("Input Map Priority", actions => Map(actions, map) is { } found && Set(() => found.Priority = priority), sets: true);

    /// <summary>Sets whether a player starts with the map at <paramref name="map"/> on.</summary>
    public bool SetOnAtStart(int map, bool on) =>
        Edit("Input Map On at Start", actions => Map(actions, map) is { } found && Set(() => found.Enabled = on));

    // ---- Actions ----

    /// <summary>Adds an action to the map picked, New Action, and picks it.</summary>
    public bool AddAction()
    {
        if (PickedMap is not { } map)
        {
            return false;
        }

        int index = Picked.Map;
        int at = map.Actions.Count;
        return Edit("Add Input Action", actions => Map(actions, index)?.AddAction() is not null, new InputPick(index, at));
    }

    /// <summary>Renames the action picked, numbered where the name is taken in its map.</summary>
    public bool RenameAction(int map, int action, string name) =>
        Edit("Rename Input Action", actions => Map(actions, map) is { } found && Action(found, action) is { } named && found.Rename(named, name) is not null);

    /// <summary>Takes away the action at <paramref name="action"/> of the map at <paramref name="map"/>.</summary>
    public bool RemoveAction(int map, int action) =>
        Edit("Delete Input Action", actions => Map(actions, map) is { } found && Action(found, action) is { } gone && found.Remove(gone), new InputPick(map));

    /// <summary>A copy of the action after it, its bindings copied, and picks it.</summary>
    public bool DuplicateAction(int map, int action) =>
        Edit("Duplicate Input Action", actions => Map(actions, map) is { } found && Action(found, action) is { } copied && found.Duplicate(copied) is not null, new InputPick(map, action + 1));

    /// <summary>Moves the action to <paramref name="to"/> in its map, keeping it picked.</summary>
    public bool MoveAction(int map, int action, int to) =>
        Edit("Move Input Action", actions => Map(actions, map) is { } found && Action(found, action) is { } moved && found.Move(moved, to), new InputPick(map, to));

    /// <summary>
    /// Makes the action of <paramref name="type"/>, taking away the bindings that no longer fit,
    /// which <see cref="Said"/> counts.
    /// </summary>
    public bool SetType(int map, int action, ActionType type)
    {
        int gone = 0;
        bool done = Edit("Input Action Type", actions =>
        {
            if (Map(actions, map) is not { } found || Action(found, action) is not { } typed || typed.Type == type)
            {
                return false;
            }

            gone = typed.ChangeType(type);
            return true;
        });
        Said = done && gone > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{gone} binding{(gone == 1 ? string.Empty : "s")} that no longer fit a {type} taken away; Ctrl+Z puts {(gone == 1 ? "it" : "them")} back.")
            : null;
        return done;
    }

    // ---- Bindings ----

    /// <summary>
    /// Adds a binding of <paramref name="kind"/> to the action picked, picks it and listens for what
    /// it should be: a key for a button or an axis, the left stick for a vector, until something
    /// is heard.
    /// </summary>
    public bool AddBinding(NewBinding kind)
    {
        if (PickedAction is not { } action)
        {
            return false;
        }

        InputBinding binding = kind switch
        {
            NewBinding.AxisComposite => Bind.Keys(Key.A, Key.D),
            NewBinding.VectorComposite => Bind.Keys(Key.W, Key.S, Key.A, Key.D),
            _ when action.Type == ActionType.Vector2 => Bind.Stick(GamepadStick.Left),
            _ => Bind.Key(Key.Space),
        } with { Id = InputActions.NewId() };
        if (binding.Problem(action.Type) is not null)
        {
            Said = kind == NewBinding.AxisComposite
                ? "A Negative/Positive composite drives an Axis."
                : "An Up/Down/Left/Right composite drives a Vector2.";
            return false;
        }

        (int map, int at) = (Picked.Map, Picked.Action!.Value);
        string? part = kind == NewBinding.Single ? null : binding.Parts[0].Name;
        bool done = Edit("Add Input Binding", actions => Map(actions, map) is { } found && Action(found, at) is { } bound && bound.Bind(binding) is not null, new InputPick(map, at, binding.Id, part));
        if (done)
        {
            Listen();
        }

        return done;
    }

    /// <summary>
    /// Makes the binding picked — or its part — read <paramref name="source"/>; refused, and said,
    /// where it does not fit, as a stick in a composite.
    /// </summary>
    public bool SetSource(BindingSource source)
    {
        StopListening();
        if (PickedBinding is not { } binding || PickedAction is not { } action)
        {
            return false;
        }

        InputBinding changed;
        if (Picked.Part is { } part)
        {
            changed = binding with { Parts = [.. binding.Parts.Select(kept => kept.Name == part ? kept with { Source = source } : kept)] };
        }
        else if (binding.IsComposite)
        {
            return false;
        }
        else
        {
            changed = binding with { Source = source };
        }

        if (changed.Problem(action.Type) is { } problem)
        {
            Said = $"{Describe(source)} cannot be that: the binding {problem}.";
            return false;
        }

        Said = null;
        return Replace("Input Binding", changed);
    }

    /// <summary>Sets the dead zone of the binding picked: null for the engine's own.</summary>
    public bool SetDeadzone(float? deadzone) =>
        PickedBinding is { } binding && Replace("Input Binding Dead Zone", binding with { Deadzone = deadzone is { } given ? Math.Clamp(given, 0f, 0.99f) : null }, sets: true);

    /// <summary>Sets what the binding picked's value is multiplied by.</summary>
    public bool SetScale(float scale) =>
        PickedBinding is { } binding && float.IsFinite(scale) && Replace("Input Binding Scale", binding with { Scale = scale }, sets: true);

    /// <summary>Sets whether the binding picked turns its value, or a vector's x, the other way.</summary>
    public bool SetInvertX(bool invert) =>
        PickedBinding is { } binding && Replace("Input Binding Invert", binding with { InvertX = invert });

    /// <summary>Sets whether the binding picked turns a vector's y the other way.</summary>
    public bool SetInvertY(bool invert) =>
        PickedBinding is { } binding && Replace("Input Binding Invert", binding with { InvertY = invert });

    /// <summary>Takes the binding of identity <paramref name="id"/> away from the action at <paramref name="action"/>.</summary>
    public bool RemoveBinding(int map, int action, ulong id) =>
        Edit("Delete Input Binding", actions => Map(actions, map) is { } found && Action(found, action) is { } bound && bound.Unbind(id), new InputPick(map, action));

    /// <summary>A copy of the binding after it, and picks it.</summary>
    public bool DuplicateBinding(int map, int action, ulong id)
    {
        ulong? copied = null;
        bool done = Edit("Duplicate Input Binding", actions =>
        {
            copied = Map(actions, map) is { } found && Action(found, action) is { } bound ? bound.DuplicateBinding(id)?.Id : null;
            return copied is not null;
        });
        if (done)
        {
            Picked = new InputPick(map, action, copied);
        }

        return done;
    }

    /// <summary>Moves the binding to <paramref name="to"/> among its action's.</summary>
    public bool MoveBinding(int map, int action, ulong id, int to) =>
        Edit("Move Input Binding", actions => Map(actions, map) is { } found && Action(found, action) is { } bound && bound.MoveBinding(id, to));

    // ---- Listen ----

    /// <summary>
    /// Listens for what to bind to the binding picked, or its part: the next key, gamepad button,
    /// stick pushed past halfway, or the mouse's middle or side button. Not its left or right, since
    /// a click on the page is what stops it; those are picked from the menu.
    /// </summary>
    public bool Listen()
    {
        if (WhyNot is not null || PickedBinding is not { } binding || (binding.IsComposite && Picked.Part is null))
        {
            return false;
        }

        Listening = true;
        _asking = false;
        _engine.Post(world => world.ListenForInput(true, MouseButtons.Middle | MouseButtons.Back | MouseButtons.Forward));
        return true;
    }

    /// <summary>Stops listening, binding nothing.</summary>
    public void StopListening()
    {
        if (!Listening)
        {
            return;
        }

        Listening = false;
        _engine.Post(world => world.ListenForInput(false));
    }

    /// <summary>Asks the world, while listening, whether it has heard what to bind; what the editor does every frame.</summary>
    public void Step()
    {
        if (!Listening || _asking)
        {
            return;
        }

        _asking = true;
        _engine.Post(world =>
        {
            _asking = false;
            if (Listening && world.HeardInput is { } heard && PickedAction is { } action)
            {
                SetSource(heard.ToSource(action.Type));
            }
        });
    }

    // ---- Done and undone ----

    /// <summary>
    /// Writes <paramref name="text"/> as the game's actions — a change done or undone — reads it
    /// back, and tells the world, a playing game keeping what each player has.
    /// </summary>
    /// <returns>Whether it could be written.</returns>
    public bool Write(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!HasGame)
        {
            return false;
        }

        try
        {
            string file = InputActions.FileIn(_home);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
            _actions = InputActions.Parse(text);
            _stamp = Stamp();
            Problem = null;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException or FormatException)
        {
            Problem = $"{InputActions.PathName} could not be written: {refused.Message}";
            Log.Write(LogSeverity.Warning, Source, Problem);
            return false;
        }

        Tell();
        return true;
    }

    // ---- Names ----

    /// <summary>What a source is called on the page: <c>Space</c>, <c>Up Arrow</c>, <c>Left Stick</c>, <c>Mouse Motion</c>.</summary>
    public static string Describe(BindingSource source) => (source.Kind, source.Name) switch
    {
        // As Windows names them, which is what the mouse's maker prints beside them.
        (SourceKind.Mouse, "Back") => "Mouse Back Button (X1)",
        (SourceKind.Mouse, "Forward") => "Mouse Forward Button (X2)",
        _ => InputNames.Of(source),
    };

    /// <summary>Which device a source is on: Keyboard, Mouse or Gamepad.</summary>
    public static string DeviceOf(BindingSource source) => source.Kind switch
    {
        SourceKind.Key => "Keyboard",
        SourceKind.Mouse => "Mouse",
        _ => "Gamepad",
    };

    /// <summary>What a binding shows on its row: its source, or a composite's kind.</summary>
    public static string Describe(InputBinding binding) => binding.Source is { } source
        ? Describe(source)
        : binding.Parts.Count == 4 ? "Up/Down/Left/Right Composite" : "Negative/Positive Composite";

    /// <summary>A key's name as people say it: <c>ArrowUp</c> is Up Arrow, <c>ShiftLeft</c> Left Shift, <c>Digit1</c> 1.</summary>
    public static string KeyName(string name) => InputNames.Key(name);

    // ---- Within ----

    private static InputMap? Map(InputActions actions, int at) => at >= 0 && at < actions.Maps.Count ? actions.Maps[at] : null;

    private static InputAction? Action(InputMap map, int at) => at >= 0 && at < map.Actions.Count ? map.Actions[at] : null;

    private static bool Set(Action set)
    {
        set();
        return true;
    }

    /// <summary>The binding picked replaced by <paramref name="changed"/>.</summary>
    private bool Replace(string what, InputBinding changed, bool sets = false)
    {
        (int map, int? action) = (Picked.Map, Picked.Action);
        return action is int at && Edit(what, actions => Map(actions, map) is { } found && Action(found, at) is { } bound && bound.Replace(changed), sets: sets);
    }

    /// <summary>Changes a copy of the actions, raising the change for the editor to do; picks <paramref name="pick"/> once it is.</summary>
    private bool Edit(string what, Func<InputActions, bool> change, InputPick? pick = null, bool sets = false)
    {
        if (WhyNot is not null)
        {
            return false;
        }

        string before = _actions.ToJson();
        InputActions copy = _actions.Copy();
        bool changed;
        try
        {
            changed = change(copy);
        }
        catch (ArgumentException refused)
        {
            Said = refused.Message;
            return false;
        }

        string after = copy.ToJson();
        if (!changed || after == before)
        {
            return false;
        }

        if (what != "Input Action Type")
        {
            Said = null;
        }

        Changed?.Invoke(new InputFileChange(before, after, what, sets));
        if (pick is { } picked)
        {
            Picked = picked;
        }

        return true;
    }

    private void Read()
    {
        Problem = null;
        try
        {
            _actions = HasGame ? InputActions.Read(_home) : InputActions.Default();
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            _actions = InputActions.Default();
            Problem = $"{InputActions.PathName} could not be read, so it is left as it is and the game has the default input actions: {refused.Message}";
        }

        _stamp = Stamp();
    }

    private DateTime? Stamp()
    {
        string file = InputActions.FileIn(_home);
        return HasGame && File.Exists(file) ? File.GetLastWriteTimeUtc(file) : null;
    }

    /// <summary>Tells the world the actions, a playing game keeping what each player has.</summary>
    private void Tell()
    {
        if (Problem is not null)
        {
            return;
        }

        InputActions told = _actions.Copy();
        _engine.Post(world =>
        {
            try
            {
                world.ChangeInputActions(told);
            }
            catch (Native.AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"the world could not use the input actions: {refused.Message}");
            }
        });
    }
}
