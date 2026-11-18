using System.Globalization;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What an input action's value is.</summary>
public enum ActionType
{
    /// <summary>Pressed or not, with how far between zero and one: a key, a trigger.</summary>
    Button,

    /// <summary>One number, negative one to one: a stick's one direction, two keys for less and more.</summary>
    Axis,

    /// <summary>Two numbers, up positive: a stick, four keys, the mouse's motion.</summary>
    Vector2,
}

/// <summary>A gamepad's button, by where it is on the pad rather than what it is labeled.</summary>
/// <remarks>
/// <see cref="South"/> is A on one maker's pad and Cross on another's: where a button sits is what is
/// the same on every pad. <b>These numbers are the ABI</b>, matched by the engine's.
/// </remarks>
public enum GamepadButton : uint
{
#pragma warning disable CS1591 // The names say where each is.
    South = 0, East, West, North,
    LeftShoulder, RightShoulder, LeftTrigger, RightTrigger,
    Select, Start, LeftStickPress, RightStickPress,
    DPadUp, DPadDown, DPadLeft, DPadRight,
#pragma warning restore CS1591
}

/// <summary>One direction of a gamepad's stick, negative one to one, up and right positive.</summary>
/// <remarks>The triggers are buttons, <see cref="GamepadButton.LeftTrigger"/> and <see cref="GamepadButton.RightTrigger"/>, zero to one. <b>These numbers are the ABI.</b></remarks>
public enum GamepadAxis : uint
{
#pragma warning disable CS1591 // The names say which each is.
    LeftStickX = 0, LeftStickY, RightStickX, RightStickY,
#pragma warning restore CS1591
}

/// <summary>Both directions of a gamepad's stick at once.</summary>
public enum GamepadStick
{
    /// <summary>The left stick.</summary>
    Left,

    /// <summary>The right stick.</summary>
    Right,

    /// <summary>The pad's four arrows, as a stick.</summary>
    DPad,
}

/// <summary>What of the mouse a binding reads.</summary>
public enum MouseInput
{
    /// <summary>The left button.</summary>
    Left,

    /// <summary>The right button.</summary>
    Right,

    /// <summary>The middle button, usually the wheel.</summary>
    Middle,

    /// <summary>The back button, where a mouse has one.</summary>
    Back,

    /// <summary>The forward button, where a mouse has one.</summary>
    Forward,

    /// <summary>How far it moved this frame, up positive.</summary>
    Motion,

    /// <summary>How far its wheel turned this frame, in lines for a wheel.</summary>
    Scroll,

    /// <summary>Where the cursor is in the window, in its pixels from the top left; zero outside it.</summary>
    Position,
}

/// <summary>Which device a <see cref="BindingSource"/> is on, and what of it.</summary>
public enum SourceKind
{
    /// <summary>A key.</summary>
    Key,

    /// <summary>The mouse: a button, its motion, wheel or position.</summary>
    Mouse,

    /// <summary>A gamepad's button.</summary>
    Button,

    /// <summary>One direction of a gamepad's stick.</summary>
    Axis,

    /// <summary>A gamepad's stick, both directions.</summary>
    Stick,
}

/// <summary>One thing on a device that a binding reads, named as <c>settings/input.json</c> names it.</summary>
/// <param name="Kind">The device, and what of it.</param>
/// <param name="Name">Its name as its enum writes it: <c>Space</c>, <c>South</c>, <c>Motion</c>.</param>
public readonly record struct BindingSource(SourceKind Kind, string Name)
{
    /// <summary>A key.</summary>
    public static BindingSource Of(Key key) => new(SourceKind.Key, key.ToString());

    /// <summary>A mouse button, or the mouse's motion, wheel or position.</summary>
    public static BindingSource Of(MouseInput input) => new(SourceKind.Mouse, input.ToString());

    /// <summary>A gamepad's button.</summary>
    public static BindingSource Of(GamepadButton button) => new(SourceKind.Button, button.ToString());

    /// <summary>One direction of a gamepad's stick.</summary>
    public static BindingSource Of(GamepadAxis axis) => new(SourceKind.Axis, axis.ToString());

    /// <summary>A gamepad's stick.</summary>
    public static BindingSource Of(GamepadStick stick) => new(SourceKind.Stick, stick.ToString());

    /// <summary>Whether it is two numbers rather than one: a stick, the mouse's motion, wheel or position.</summary>
    public bool IsVector => Kind == SourceKind.Stick
        || (Kind == SourceKind.Mouse && Name is nameof(MouseInput.Motion) or nameof(MouseInput.Scroll) or nameof(MouseInput.Position));

    /// <summary>Whether it is something pressed, zero to one — a key, mouse button or gamepad button — which is what a composite is made of.</summary>
    public bool IsPressed => Kind is SourceKind.Key or SourceKind.Button || (Kind == SourceKind.Mouse && !IsVector);

    /// <summary>What it is called in the file: <c>key</c>, <c>mouse</c>, <c>button</c>, <c>axis</c> or <c>stick</c>.</summary>
    internal string Field => Kind switch
    {
        SourceKind.Key => "key",
        SourceKind.Mouse => "mouse",
        SourceKind.Button => "button",
        SourceKind.Axis => "axis",
        _ => "stick",
    };

    /// <summary>The fields the file names a source by, in the order they are looked for.</summary>
    internal static readonly string[] Fields = ["key", "mouse", "button", "axis", "stick"];

    /// <summary>The source <paramref name="field"/> names <paramref name="name"/>, or null where the name is none of its enum's.</summary>
    internal static BindingSource? Named(string field, string name) => field switch
    {
        "key" => Known<Key>(name) ? new(SourceKind.Key, name) : null,
        "mouse" => Known<MouseInput>(name) ? new(SourceKind.Mouse, name) : null,
        "button" => Known<GamepadButton>(name) ? new(SourceKind.Button, name) : null,
        "axis" => Known<GamepadAxis>(name) ? new(SourceKind.Axis, name) : null,
        "stick" => Known<GamepadStick>(name) ? new(SourceKind.Stick, name) : null,
        _ => null,
    };

    /// <summary>Whether <paramref name="name"/> is one of the enum's names as it writes them: never a number, and never another case.</summary>
    private static bool Known<T>(string name)
        where T : struct, Enum =>
        Enum.TryParse(name, ignoreCase: false, out T value) && value.ToString() == name;

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>One part of a composite binding: <c>up</c> of four keys, <c>negative</c> of two.</summary>
/// <param name="Name">Which part: <c>negative</c> or <c>positive</c> of an axis, <c>up</c>, <c>down</c>, <c>left</c> or <c>right</c> of a vector.</param>
/// <param name="Source">What drives it: something pressed.</param>
public readonly record struct CompositePart(string Name, BindingSource Source);

/// <summary>One way of driving an action, and what is done to its value; see <see cref="Bind"/> for making one.</summary>
public sealed record InputBinding
{
    /// <summary>Its identity, which stays with it as the file is edited; given when it is bound where it is zero.</summary>
    public ulong Id { get; init; }

    /// <summary>What it reads, or null for a composite.</summary>
    public BindingSource? Source { get; init; }

    /// <summary>A composite's parts — <c>negative</c> and <c>positive</c>, or <c>up</c>, <c>down</c>, <c>left</c> and <c>right</c> — or none.</summary>
    public IReadOnlyList<CompositePart> Parts { get; init; } = [];

    /// <summary>
    /// How far from zero it must go before it reads anything, zero to below one, past which the
    /// rest is scaled back up to one; null for the engine's own, 0.2 for a stick or axis and zero
    /// for the rest.
    /// </summary>
    public float? Deadzone { get; init; }

    /// <summary>What the value is multiplied by, last.</summary>
    public float Scale { get; init; } = 1f;

    /// <summary>Whether one number, or a vector's x, is turned the other way.</summary>
    public bool InvertX { get; init; }

    /// <summary>Whether a vector's y is turned the other way.</summary>
    public bool InvertY { get; init; }

    /// <summary>Whether it is a composite of several pressed things rather than one source.</summary>
    public bool IsComposite => Source is null;

    /// <summary>The engine's dead zone for a stick or axis whose binding says none.</summary>
    public const float StickDeadzone = 0.2f;

    /// <summary>What is wrong with it for an action of <paramref name="type"/>, as the engine says it; null for nothing.</summary>
    public string? Problem(ActionType type)
    {
        if (Source is { } source)
        {
            if (Parts.Count > 0)
            {
                return "names more than one thing to read";
            }

            bool fits = type == ActionType.Vector2 ? source.IsVector : !source.IsVector;
            if (!fits)
            {
                return source.IsVector
                    ? "reads two numbers, and its action wants one"
                    : "reads one number, and its action wants two";
            }
        }
        else
        {
            string[] wanted = type switch
            {
                ActionType.Axis => ["negative", "positive"],
                ActionType.Vector2 => ["up", "down", "left", "right"],
                _ => [],
            };
            if (wanted.Length == 0)
            {
                return "is a composite, and a button takes none";
            }

            foreach (string part in wanted)
            {
                if (!Parts.Any(found => found.Name == part))
                {
                    return $"has no {part}";
                }
            }

            foreach (CompositePart part in Parts)
            {
                if (!wanted.Contains(part.Name))
                {
                    return $"has a part {part.Name}, which its action has not";
                }

                if (!part.Source.IsPressed)
                {
                    return $"has a {part.Name} that is not a key, mouse button or gamepad button";
                }
            }
        }

        if (Deadzone is { } deadzone && !(deadzone >= 0f && deadzone < 1f))
        {
            return "has a dead zone that is not from zero to below one";
        }

        if (!float.IsFinite(Scale))
        {
            return "has a scale that is no number";
        }

        if (type != ActionType.Vector2 && InvertY)
        {
            return "reads one number, and has no y to turn over";
        }

        return null;
    }
}

/// <summary>Bindings made in code: <c>map.Add("Jump", ActionType.Button, Bind.Key(Key.Space), Bind.Button(GamepadButton.South))</c>.</summary>
/// <remarks>Each is an <see cref="InputBinding"/>, so <c>with</c> sets what is done to it: <c>Bind.Stick(GamepadStick.Left) with { Deadzone = 0.3f }</c>.</remarks>
public static class Bind
{
    /// <summary>A key.</summary>
    public static InputBinding Key(Key key) => new() { Source = BindingSource.Of(key) };

    /// <summary>A mouse button, or the mouse's motion, wheel or position.</summary>
    public static InputBinding Mouse(MouseInput input) => new() { Source = BindingSource.Of(input) };

    /// <summary>A gamepad's button.</summary>
    public static InputBinding Button(GamepadButton button) => new() { Source = BindingSource.Of(button) };

    /// <summary>One direction of a gamepad's stick.</summary>
    public static InputBinding Axis(GamepadAxis axis) => new() { Source = BindingSource.Of(axis) };

    /// <summary>A gamepad's stick.</summary>
    public static InputBinding Stick(GamepadStick stick) => new() { Source = BindingSource.Of(stick) };

    /// <summary>Two keys as an axis: the positive less the negative, <c>Bind.Keys(Key.A, Key.D)</c>.</summary>
    public static InputBinding Keys(Abyss.Core.Key negative, Abyss.Core.Key positive) =>
        Composite(BindingSource.Of(negative), BindingSource.Of(positive));

    /// <summary>Four keys as a vector at most one long, <c>Bind.Keys(Key.W, Key.S, Key.A, Key.D)</c>.</summary>
    public static InputBinding Keys(Abyss.Core.Key up, Abyss.Core.Key down, Abyss.Core.Key left, Abyss.Core.Key right) =>
        Composite(BindingSource.Of(up), BindingSource.Of(down), BindingSource.Of(left), BindingSource.Of(right));

    /// <summary>Two pressed things as an axis: the positive less the negative.</summary>
    public static InputBinding Composite(BindingSource negative, BindingSource positive) =>
        new() { Parts = [new("negative", negative), new("positive", positive)] };

    /// <summary>Four pressed things as a vector at most one long.</summary>
    public static InputBinding Composite(BindingSource up, BindingSource down, BindingSource left, BindingSource right) =>
        new() { Parts = [new("up", up), new("down", down), new("left", left), new("right", right)] };
}

/// <summary>One action of a game's: what its code asks about — whether Jump was pressed, which way Move points.</summary>
public sealed class InputAction
{
    private readonly List<InputBinding> _bindings = [];

    internal InputAction(InputMap map, ulong id, string name, ActionType type)
    {
        Map = map;
        Id = id;
        Name = name;
        Type = type;
    }

    /// <summary>Its identity, which stays with it as it is renamed and moved.</summary>
    public ulong Id { get; }

    /// <summary>What it is called, unique in its map.</summary>
    public string Name { get; internal set; }

    /// <summary>What its value is; see <see cref="ChangeType"/>.</summary>
    public ActionType Type { get; private set; }

    /// <summary>The map it is in.</summary>
    public InputMap Map { get; }

    /// <summary>Its map's name and its: <c>Player/Jump</c>.</summary>
    public string Path => $"{Map.Name}/{Name}";

    /// <summary>What drives it, the strongest winning each frame.</summary>
    public IReadOnlyList<InputBinding> Bindings => _bindings;

    /// <summary>Binds it to <paramref name="binding"/> as well, given an identity of its own where it has none.</summary>
    /// <returns>The binding as it is kept.</returns>
    /// <exception cref="ArgumentException">The binding does not fit the action, saying why, or its identity is taken.</exception>
    public InputBinding Bind(InputBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (binding.Problem(Type) is { } problem)
        {
            throw new ArgumentException($"{Path}'s binding {problem}", nameof(binding));
        }

        InputBinding kept = binding.Id == 0 ? binding with { Id = InputActions.NewId() } : binding;
        if (Map.Owner.Identities().Contains(kept.Id))
        {
            throw new ArgumentException($"{Path} cannot take a binding of the identity {kept.Id:x16}, which another has", nameof(binding));
        }

        _bindings.Add(kept);
        return kept;
    }

    /// <summary>Takes away the binding of identity <paramref name="id"/>.</summary>
    /// <returns>Whether it had one.</returns>
    public bool Unbind(ulong id) => _bindings.RemoveAll(binding => binding.Id == id) > 0;

    internal void Keep(InputBinding binding) => _bindings.Add(binding);

    /// <summary>
    /// Makes it of <paramref name="type"/>, taking away the bindings that do not fit it — a key from a
    /// vector, a stick from a button — which a binding of the right shape would have to replace.
    /// </summary>
    /// <returns>How many bindings were taken away.</returns>
    public int ChangeType(ActionType type)
    {
        Type = type;
        return _bindings.RemoveAll(binding => binding.Problem(type) is not null);
    }

    /// <summary>Puts <paramref name="binding"/> in the place of the binding of its identity.</summary>
    /// <returns>Whether it had a binding of that identity.</returns>
    /// <exception cref="ArgumentException">The binding does not fit the action, saying why.</exception>
    public bool Replace(InputBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        int at = _bindings.FindIndex(kept => kept.Id == binding.Id);
        if (at < 0)
        {
            return false;
        }

        if (binding.Problem(Type) is { } problem)
        {
            throw new ArgumentException($"{Path}'s binding {problem}", nameof(binding));
        }

        _bindings[at] = binding;
        return true;
    }

    /// <summary>Moves the binding of identity <paramref name="id"/> to <paramref name="to"/> among the bindings.</summary>
    /// <returns>Whether it moved.</returns>
    public bool MoveBinding(ulong id, int to) => InputActions.Move(_bindings, _bindings.FindIndex(binding => binding.Id == id), to);

    /// <summary>A copy of the binding of identity <paramref name="id"/> after it, an identity of its own; null for one it has not.</summary>
    public InputBinding? DuplicateBinding(ulong id)
    {
        int at = _bindings.FindIndex(binding => binding.Id == id);
        if (at < 0)
        {
            return null;
        }

        InputBinding copy = _bindings[at] with { Id = InputActions.NewId() };
        _bindings.Insert(at + 1, copy);
        return copy;
    }

    /// <summary>A copy of it, every binding with an identity of its own, for <paramref name="map"/>, called <paramref name="name"/>.</summary>
    internal InputAction CopyFor(InputMap map, string name)
    {
        var copy = new InputAction(map, InputActions.NewId(), name, Type);
        foreach (InputBinding binding in _bindings)
        {
            copy._bindings.Add(binding with { Id = InputActions.NewId() });
        }

        return copy;
    }

    /// <inheritdoc/>
    public override string ToString() => Path;
}

/// <summary>A map of actions, which a player has on or off as a whole: a game's, a menu's.</summary>
public sealed class InputMap
{
    private readonly List<InputAction> _actions = [];

    internal InputMap(InputActions owner, ulong id, string name, int priority, bool enabled)
    {
        Owner = owner;
        Id = id;
        Name = name;
        Priority = priority;
        Enabled = enabled;
    }

    /// <summary>Its identity, which stays with it as it is renamed and moved.</summary>
    public ulong Id { get; }

    /// <summary>What it is called, unique among the maps.</summary>
    public string Name { get; internal set; }

    /// <summary>Which of two maps that are on and bind one key has it: the higher, for as long as it is on.</summary>
    public int Priority { get; set; }

    /// <summary>Whether a player starts with it on.</summary>
    public bool Enabled { get; set; }

    /// <summary>Its actions, in order.</summary>
    public IReadOnlyList<InputAction> Actions => _actions;

    internal InputActions Owner { get; }

    /// <summary>Adds an action called <paramref name="name"/> after the others, bound as <paramref name="bindings"/> say.</summary>
    /// <returns>The action added.</returns>
    /// <exception cref="ArgumentException">The map has an action so called, the name is blank, or a binding does not fit.</exception>
    public InputAction Add(string name, ActionType type, params ReadOnlySpan<InputBinding> bindings)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Trim().Length == 0)
        {
            throw new ArgumentException("An action needs a name.", nameof(name));
        }

        if (Action(name) is not null)
        {
            throw new ArgumentException($"{Name} has an action called {name} already.", nameof(name));
        }

        var added = new InputAction(this, InputActions.NewId(), name, type);
        foreach (InputBinding binding in bindings)
        {
            if (binding.Problem(type) is { } problem)
            {
                throw new ArgumentException($"{Name}/{name}'s binding {problem}", nameof(bindings));
            }
        }

        _actions.Add(added);
        foreach (InputBinding binding in bindings)
        {
            added.Bind(binding);
        }

        return added;
    }

    /// <summary>Its action called <paramref name="name"/>, or null.</summary>
    public InputAction? Action(string name) => _actions.Find(action => action.Name == name);

    /// <summary>Takes away its action called <paramref name="name"/>.</summary>
    /// <returns>Whether it had one.</returns>
    public bool Remove(string name) => _actions.RemoveAll(action => action.Name == name) > 0;

    /// <summary>Adds an action after the others: New Action, numbered where that is taken, a <see cref="ActionType.Button"/> with no bindings.</summary>
    public InputAction AddAction() => Add(InputActions.Free("New Action", name => Action(name) is not null), ActionType.Button);

    /// <summary>
    /// Calls <paramref name="action"/> <paramref name="name"/>, trimmed and numbered where another
    /// of its actions is called that; a name of nothing but spaces leaves it as it was.
    /// </summary>
    /// <returns>What it is called now.</returns>
    public string Rename(InputAction action, string name)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(name);
        string trimmed = name.Trim();
        if (trimmed.Length > 0 && trimmed != action.Name)
        {
            action.Name = InputActions.Free(trimmed, taken => _actions.Exists(other => other != action && other.Name == taken));
        }

        return action.Name;
    }

    /// <summary>Moves <paramref name="action"/> to <paramref name="to"/> among its actions.</summary>
    /// <returns>Whether it moved.</returns>
    public bool Move(InputAction action, int to) => InputActions.Move(_actions, _actions.IndexOf(action), to);

    /// <summary>A copy of <paramref name="action"/> after it, its bindings copied, every identity its own, its name numbered.</summary>
    public InputAction Duplicate(InputAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        int at = _actions.IndexOf(action);
        if (at < 0)
        {
            throw new ArgumentException($"{action.Path} is not one of {Name}'s actions.", nameof(action));
        }

        InputAction copy = action.CopyFor(this, InputActions.Free(action.Name, taken => Action(taken) is not null));
        _actions.Insert(at + 1, copy);
        return copy;
    }

    /// <summary>Takes <paramref name="action"/> away.</summary>
    /// <returns>Whether it was one of its actions.</returns>
    public bool Remove(InputAction action) => _actions.Remove(action);

    internal void Keep(InputAction action) => _actions.Add(action);

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>
/// A game's input actions in their maps: <c>settings/input.json</c> beside the game's assets, which
/// a game's code reads through <see cref="World.Input"/>.
/// </summary>
/// <remarks>
/// <para>
/// A game asks whether Jump was pressed rather than whether Space or a gamepad's South button was.
/// Each action is a <see cref="ActionType.Button"/>, <see cref="ActionType.Axis"/> or
/// <see cref="ActionType.Vector2"/>, bound to keys, mouse, gamepad buttons and sticks, the strongest
/// binding winning each frame. Maps are switched on and off as a whole for each player; where two
/// that are on bind one key, the one of higher <see cref="InputMap.Priority"/> claims it, so a
/// menu's Cancel on Escape keeps a game's Pause on Escape from firing behind it.
/// </para>
/// <para>
/// A game with no <c>input.json</c> has <see cref="Default"/>: Player — Move, Look, Jump, Interact —
/// on, and UI — Navigate, Submit, Cancel, Point, Click, Scroll — off, above it. Every map, action
/// and binding keeps an identity of sixteen hexadecimal digits, which stays with it as it is renamed.
/// The engine checks a file as this does (<c>abyss_core::input::actions::ActionSet</c>).
/// </para>
/// </remarks>
public sealed class InputActions
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "input.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/input.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The game's map, which <see cref="Default"/> has on.</summary>
    public const string PlayerMap = "Player";

    /// <summary>The interface's map, which <see cref="Default"/> has off, above <see cref="PlayerMap"/>.</summary>
    public const string UiMap = "UI";

    /// <summary>The interface's map's priority in <see cref="Default"/>.</summary>
    public const int UiPriority = 10;

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly List<InputMap> _maps = [];

    /// <summary>No maps at all; see <see cref="Default"/> for what a game starts with.</summary>
    public InputActions()
    {
    }

    /// <summary>Its maps, in order.</summary>
    public IReadOnlyList<InputMap> Maps => _maps;

    /// <summary>Every map's actions, one map's after another's: the order the engine reads them in.</summary>
    public IEnumerable<InputAction> AllActions => _maps.SelectMany(map => map.Actions);

    /// <summary>
    /// What a game that has said nothing has: Player on — Move on W A S D, the arrows and the left
    /// stick; Look on the mouse and the right stick; Jump on Space and South; Interact on E and
    /// West — and UI off, above it — Navigate on the arrows, the left stick and the pad's arrows;
    /// Submit on Enter and South; Cancel on Escape and East; Point, Click and Scroll on the mouse.
    /// Its identities are the same every time, worked out from its names, so what a player rebinds
    /// of a game that says nothing is theirs again as the game starts again.
    /// </summary>
    public static InputActions Default()
    {
        var actions = new InputActions();
        InputMap player = actions.AddMap(PlayerMap);
        player.Add(
            "Move",
            ActionType.Vector2,
            Bind.Keys(Key.W, Key.S, Key.A, Key.D),
            Bind.Keys(Key.ArrowUp, Key.ArrowDown, Key.ArrowLeft, Key.ArrowRight),
            Bind.Stick(GamepadStick.Left) with { Deadzone = InputBinding.StickDeadzone });
        player.Add(
            "Look",
            ActionType.Vector2,
            Bind.Mouse(MouseInput.Motion),
            Bind.Stick(GamepadStick.Right) with { Deadzone = InputBinding.StickDeadzone });
        player.Add("Jump", ActionType.Button, Bind.Key(Key.Space), Bind.Button(GamepadButton.South));
        player.Add("Interact", ActionType.Button, Bind.Key(Key.E), Bind.Button(GamepadButton.West));

        InputMap ui = actions.AddMap(UiMap, UiPriority, enabled: false);
        ui.Add(
            "Navigate",
            ActionType.Vector2,
            Bind.Keys(Key.ArrowUp, Key.ArrowDown, Key.ArrowLeft, Key.ArrowRight),
            Bind.Stick(GamepadStick.Left) with { Deadzone = 0.5f },
            Bind.Stick(GamepadStick.DPad));
        ui.Add("Submit", ActionType.Button, Bind.Key(Key.Enter), Bind.Button(GamepadButton.South));
        ui.Add("Cancel", ActionType.Button, Bind.Key(Key.Escape), Bind.Button(GamepadButton.East));
        ui.Add("Point", ActionType.Vector2, Bind.Mouse(MouseInput.Position));
        ui.Add("Click", ActionType.Button, Bind.Mouse(MouseInput.Left));
        ui.Add("Scroll", ActionType.Vector2, Bind.Mouse(MouseInput.Scroll));
        return Steady(actions);
    }

    /// <summary>A copy of <paramref name="built"/> whose every identity is worked out from its names.</summary>
    private static InputActions Steady(InputActions built)
    {
        var steady = new InputActions();
        foreach (InputMap map in built._maps)
        {
            var kept = new InputMap(steady, SteadyId(map.Name), map.Name, map.Priority, map.Enabled);
            steady._maps.Add(kept);
            foreach (InputAction action in map.Actions)
            {
                var made = new InputAction(kept, SteadyId(action.Path), action.Name, action.Type);
                kept.Keep(made);
                for (int at = 0; at < action.Bindings.Count; at++)
                {
                    made.Keep(action.Bindings[at] with { Id = SteadyId(string.Create(CultureInfo.InvariantCulture, $"{action.Path}#{at}")) });
                }
            }
        }

        return steady;
    }

    private static ulong SteadyId(string name)
    {
        ulong id = BitConverter.ToUInt64(Digests.Sha256(Encoding.UTF8.GetBytes("abyss.input.default/" + name)));
        return id == 0 ? 1 : id;
    }

    /// <summary>Where a game keeps it: <c>settings/input.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's actions; <see cref="Default"/> for one with no <c>input.json</c>.</summary>
    /// <exception cref="FormatException">The file is not actions this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static InputActions Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : Default();
    }

    /// <summary>Actions from their text.</summary>
    /// <exception cref="FormatException">It is not actions this build reads, saying where and why.</exception>
    public static InputActions Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssInput", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of input actions it is (\"abyssInput\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            if (!root.TryGetProperty("maps", out JsonElement maps) || maps.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("they have no maps");
            }

            var read = new InputActions();
            var ids = new HashSet<ulong>();
            // One a file made by hand leaves out is worked out of where it is, so it is the same each
            // time the file is read and what a player rebound of it stays theirs; the editor writes
            // it into the file the next time it saves it.
            ulong Identity(JsonElement element, string what)
            {
                ulong id = !element.TryGetProperty("id", out JsonElement written)
                    ? IdOfPlace(what)
                    : (written.ValueKind == JsonValueKind.String ? ParseId(written.GetString()) : null)
                        ?? throw new FormatException($"{what} has an identity that is not sixteen hexadecimal digits");
                if (!ids.Add(id))
                {
                    throw new FormatException($"{what} has the identity {id:x16}, which another has");
                }

                return id;
            }

            int place = 0;
            foreach (JsonElement map in maps.EnumerateArray())
            {
                place++;
                string name = NameOf(map, $"map {place}");
                if (read.Map(name) is not null)
                {
                    throw new FormatException($"two maps are called {name}");
                }

                var kept = new InputMap(read, Identity(map, name), name, IntOr(map, "priority", 0, name), BoolOr(map, "enabled", true, name));
                read._maps.Add(kept);
                if (!map.TryGetProperty("actions", out JsonElement actions))
                {
                    continue;
                }

                int at = 0;
                foreach (JsonElement action in actions.EnumerateArray())
                {
                    at++;
                    string actionName = NameOf(action, $"{name}'s action {at}");
                    string path = $"{name}/{actionName}";
                    if (kept.Action(actionName) is not null)
                    {
                        throw new FormatException($"{name} has two actions called {actionName}");
                    }

                    ulong actionId = Identity(action, path);
                    ActionType type = (action.TryGetProperty("type", out JsonElement written) ? written.GetString() : null) switch
                    {
                        nameof(ActionType.Button) => ActionType.Button,
                        nameof(ActionType.Axis) => ActionType.Axis,
                        nameof(ActionType.Vector2) => ActionType.Vector2,
                        null => throw new FormatException($"{path} does not say its type"),
                        string other => throw new FormatException($"{path} is a {other}: Button, Axis or Vector2"),
                    };

                    var made = new InputAction(kept, actionId, actionName, type);
                    kept.Keep(made);
                    if (!action.TryGetProperty("bindings", out JsonElement bindings))
                    {
                        continue;
                    }

                    int binding = 0;
                    foreach (JsonElement element in bindings.EnumerateArray())
                    {
                        binding++;
                        string what = $"{path}'s binding {binding}";
                        InputBinding parsed = BindingOf(element, type, what) with { Id = Identity(element, what) };
                        if (parsed.Problem(type) is { } problem)
                        {
                            throw new FormatException($"{what} {problem}");
                        }

                        made.Keep(parsed);
                    }
                }
            }

            return read;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new FormatException($"it is not input actions: {refused.Message}", refused);
        }
    }

    /// <summary>The actions as their file holds them, which the engine reads as it is.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssInput", CurrentVersion);
            writer.WriteStartArray("maps");
            foreach (InputMap map in _maps)
            {
                writer.WriteStartObject();
                writer.WriteString("id", IdText(map.Id));
                writer.WriteString("name", map.Name);
                writer.WriteNumber("priority", map.Priority);
                writer.WriteBoolean("enabled", map.Enabled);
                writer.WriteStartArray("actions");
                foreach (InputAction action in map.Actions)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", IdText(action.Id));
                    writer.WriteString("name", action.Name);
                    writer.WriteString("type", action.Type.ToString());
                    writer.WriteStartArray("bindings");
                    foreach (InputBinding binding in action.Bindings)
                    {
                        WriteBinding(writer, binding, action.Type);
                    }

                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>Writes the actions into a game's folder.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>A copy, to change without changing this: every identity the same.</summary>
    public InputActions Copy() => Parse(ToJson());

    /// <summary>Adds a map called <paramref name="name"/> after the others.</summary>
    /// <returns>The map added.</returns>
    /// <exception cref="ArgumentException">There is a map so called, or the name is blank.</exception>
    public InputMap AddMap(string name, int priority = 0, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Trim().Length == 0)
        {
            throw new ArgumentException("A map needs a name.", nameof(name));
        }

        if (Map(name) is not null)
        {
            throw new ArgumentException($"There is a map called {name} already.", nameof(name));
        }

        var added = new InputMap(this, NewId(), name, priority, enabled);
        _maps.Add(added);
        return added;
    }

    /// <summary>The map called <paramref name="name"/>, or null.</summary>
    public InputMap? Map(string name) => _maps.Find(map => map.Name == name);

    /// <summary>Takes away the map called <paramref name="name"/> and its actions.</summary>
    /// <returns>Whether there was one.</returns>
    public bool RemoveMap(string name) => _maps.RemoveAll(map => map.Name == name) > 0;

    /// <summary>Takes <paramref name="map"/> away, and its actions.</summary>
    /// <returns>Whether it was one of its maps.</returns>
    public bool RemoveMap(InputMap map) => _maps.Remove(map);

    /// <summary>Adds a map after the others: New Map, numbered where that is taken, on at start, of priority zero.</summary>
    public InputMap AddMap() => AddMap(Free("New Map", name => Map(name) is not null));

    /// <summary>
    /// Calls <paramref name="map"/> <paramref name="name"/>, trimmed and numbered where another map is
    /// called that; a name of nothing but spaces leaves it as it was.
    /// </summary>
    /// <returns>What it is called now.</returns>
    public string RenameMap(InputMap map, string name)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(name);
        string trimmed = name.Trim();
        if (trimmed.Length > 0 && trimmed != map.Name)
        {
            map.Name = Free(trimmed, taken => _maps.Exists(other => other != map && other.Name == taken));
        }

        return map.Name;
    }

    /// <summary>Moves <paramref name="map"/> to <paramref name="to"/> among the maps.</summary>
    /// <returns>Whether it moved.</returns>
    public bool MoveMap(InputMap map, int to) => Move(_maps, _maps.IndexOf(map), to);

    /// <summary>A copy of <paramref name="map"/> after it, its actions and bindings copied, every identity its own, its name numbered.</summary>
    public InputMap DuplicateMap(InputMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        int at = _maps.IndexOf(map);
        if (at < 0)
        {
            throw new ArgumentException($"{map.Name} is not one of the maps.", nameof(map));
        }

        var copy = new InputMap(this, NewId(), Free(map.Name, taken => Map(taken) is not null), map.Priority, map.Enabled);
        foreach (InputAction action in map.Actions)
        {
            copy.Keep(action.CopyFor(copy, action.Name));
        }

        _maps.Insert(at + 1, copy);
        return copy;
    }

    /// <summary><paramref name="name"/>, or it and the first number after it that <paramref name="taken"/> says is free.</summary>
    internal static string Free(string name, Func<string, bool> taken)
    {
        string attempt = name;
        for (int number = 2; taken(attempt); number++)
        {
            attempt = string.Create(CultureInfo.InvariantCulture, $"{name} {number}");
        }

        return attempt;
    }

    /// <summary>Moves the item at <paramref name="at"/> of <paramref name="items"/> to <paramref name="to"/>.</summary>
    /// <returns>Whether it moved.</returns>
    internal static bool Move<T>(List<T> items, int at, int to)
    {
        if (at < 0 || to < 0 || to >= items.Count || to == at)
        {
            return false;
        }

        T moved = items[at];
        items.RemoveAt(at);
        items.Insert(to, moved);
        return true;
    }

    /// <summary>
    /// The action <paramref name="path"/> names — <c>Player/Jump</c>, or <c>Jump</c> where one map
    /// alone has an action so called — or null for none.
    /// </summary>
    /// <exception cref="ArgumentException">More than one map has an action of the name, and the path does not say which.</exception>
    public InputAction? Find(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        int slash = path.IndexOf('/');
        if (slash >= 0)
        {
            return Map(path[..slash])?.Action(path[(slash + 1)..]);
        }

        InputAction? found = null;
        foreach (InputAction action in AllActions)
        {
            if (action.Name == path)
            {
                if (found is not null)
                {
                    throw new ArgumentException(
                        $"{found.Map.Name} and {action.Map.Name} both have an action called {path}: say which, as {found.Path}.",
                        nameof(path));
                }

                found = action;
            }
        }

        return found;
    }

    /// <summary>What the game's code calls <paramref name="action"/>, as the build writes it from the file: <c>Actions.Player.Jump</c>.</summary>
    /// <exception cref="ArgumentException">It is none of these actions'.</exception>
    public string CodeNameOf(InputAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        (string Map, string[] Actions)[] names = CodeNames();
        for (int map = 0; map < _maps.Count; map++)
        {
            int at = _maps[map].Actions.ToList().IndexOf(action);
            if (at >= 0)
            {
                return $"{InputCodeNames.Root}.{names[map].Map}.{names[map].Actions[at]}";
            }
        }

        throw new ArgumentException($"{action.Path} is none of these actions.", nameof(action));
    }

    /// <summary>What the game's code calls <paramref name="map"/>, as the build writes it: <c>Actions.Maps.UI</c>.</summary>
    /// <exception cref="ArgumentException">It is none of these maps.</exception>
    public string CodeNameOf(InputMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        int at = _maps.IndexOf(map);
        return at >= 0
            ? $"{InputCodeNames.Root}.{InputCodeNames.Maps}.{CodeNames()[at].Map}"
            : throw new ArgumentException($"{map.Name} is none of these maps.", nameof(map));
    }

    private (string Map, string[] Actions)[] CodeNames() =>
        InputCodeNames.For([.. _maps.Select(map => (map.Name, map.Actions.Select(action => action.Name).ToArray()))]);

    /// <summary>A new identity no map, action or binding is likely ever to have had: random, and never zero.</summary>
    public static ulong NewId()
    {
        Span<byte> bytes = stackalloc byte[8];
        ulong id;
        do
        {
            Digests.Fill(bytes);
            id = BitConverter.ToUInt64(bytes);
        }
        while (id == 0);

        return id;
    }

    /// <summary>Every identity its maps, actions and bindings have.</summary>
    internal HashSet<ulong> Identities()
    {
        var ids = new HashSet<ulong>();
        foreach (InputMap map in _maps)
        {
            ids.Add(map.Id);
            foreach (InputAction action in map.Actions)
            {
                ids.Add(action.Id);
                foreach (InputBinding binding in action.Bindings)
                {
                    ids.Add(binding.Id);
                }
            }
        }

        return ids;
    }

    private static string IdText(ulong id) => id.ToString("x16", CultureInfo.InvariantCulture);

    /// <summary>
    /// The identity of a map, action or binding a file leaves without one, from where it is in the file
    /// (<c>Player/Jump's binding 2</c>): 64-bit FNV-1a of its UTF-8, never zero.
    /// </summary>
    private static ulong IdOfPlace(string place)
    {
        ulong hash = 14695981039346656037;
        foreach (byte octet in System.Text.Encoding.UTF8.GetBytes(place))
        {
            hash = unchecked((hash ^ octet) * 1099511628211);
        }

        return hash == 0 ? 1 : hash;
    }

    private static ulong? ParseId(string? text) =>
        text is { Length: 16 } && ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong id) && id != 0
            ? id
            : null;

    private static string NameOf(JsonElement element, string what) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty("name", out JsonElement name)
        && name.GetString() is { } text
        && text.Trim().Length > 0
            ? text
            : throw new FormatException($"{what} has no name");

    private static int IntOr(JsonElement element, string field, int fallback, string what) =>
        !element.TryGetProperty(field, out JsonElement value) ? fallback
        : value.TryGetInt32(out int number) ? number
        : throw new FormatException($"{what}'s {field} is no whole number");

    private static bool BoolOr(JsonElement element, string field, bool fallback, string what) =>
        !element.TryGetProperty(field, out JsonElement value) ? fallback
        : value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean()
        : throw new FormatException($"{what}'s {field} is not true or false");

    /// <summary>The source an object names by one of <see cref="BindingSource.Fields"/>, or null for one that names none.</summary>
    private static BindingSource? SourceOf(JsonElement element, string what)
    {
        BindingSource? found = null;
        foreach (string field in BindingSource.Fields)
        {
            if (!element.TryGetProperty(field, out JsonElement value))
            {
                continue;
            }

            if (found is not null)
            {
                throw new FormatException($"{what} names more than one thing to read");
            }

            string name = value.GetString() ?? throw new FormatException($"{what}'s {field} is no name");
            found = BindingSource.Named(field, name) ?? throw new FormatException($"{what} names no {field} {name}");
        }

        return found;
    }

    private static InputBinding BindingOf(JsonElement element, ActionType type, string what)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException($"{what} is no object");
        }

        BindingSource? source = SourceOf(element, what);
        var parts = new List<CompositePart>();
        if (element.TryGetProperty("composite", out JsonElement composite))
        {
            if (source is not null)
            {
                throw new FormatException($"{what} names more than one thing to read");
            }

            if (composite.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException($"{what}'s composite is no object");
            }

            foreach (JsonProperty part in composite.EnumerateObject())
            {
                BindingSource named = SourceOf(part.Value, $"{what}'s {part.Name}")
                    ?? throw new FormatException($"{what}'s {part.Name} names nothing to read");
                parts.Add(new CompositePart(part.Name, named));
            }
        }
        else if (source is null)
        {
            throw new FormatException($"{what} names nothing to read");
        }

        float? deadzone = element.TryGetProperty("deadzone", out JsonElement zone)
            ? zone.TryGetDouble(out double value) ? (float)value : throw new FormatException($"{what}'s dead zone is no number")
            : null;
        float scale = element.TryGetProperty("scale", out JsonElement scaled)
            ? scaled.TryGetDouble(out double by) ? (float)by : throw new FormatException($"{what}'s scale is no number")
            : 1f;

        bool invertX;
        bool invertY;
        if (type == ActionType.Vector2)
        {
            if (element.TryGetProperty("invert", out _))
            {
                throw new FormatException($"{what} reads two numbers: invertX and invertY, not invert");
            }

            invertX = BoolOr(element, "invertX", false, what);
            invertY = BoolOr(element, "invertY", false, what);
        }
        else
        {
            if (element.TryGetProperty("invertX", out _) || element.TryGetProperty("invertY", out _))
            {
                throw new FormatException($"{what} reads one number: invert, not invertX or invertY");
            }

            invertX = BoolOr(element, "invert", false, what);
            invertY = false;
        }

        return new InputBinding
        {
            Source = source,
            Parts = parts,
            Deadzone = deadzone,
            Scale = scale,
            InvertX = invertX,
            InvertY = invertY,
        };
    }

    private static void WriteBinding(Utf8JsonWriter writer, InputBinding binding, ActionType type)
    {
        writer.WriteStartObject();
        writer.WriteString("id", IdText(binding.Id));
        if (binding.Source is { } source)
        {
            writer.WriteString(source.Field, source.Name);
        }
        else
        {
            writer.WriteStartObject("composite");
            foreach (CompositePart part in binding.Parts)
            {
                writer.WriteStartObject(part.Name);
                writer.WriteString(part.Source.Field, part.Source.Name);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        if (binding.Deadzone is { } deadzone)
        {
            writer.WriteNumber("deadzone", deadzone);
        }

        if (binding.Scale != 1f)
        {
            writer.WriteNumber("scale", binding.Scale);
        }

        if (type == ActionType.Vector2)
        {
            if (binding.InvertX)
            {
                writer.WriteBoolean("invertX", true);
            }

            if (binding.InvertY)
            {
                writer.WriteBoolean("invertY", true);
            }
        }
        else if (binding.InvertX)
        {
            writer.WriteBoolean("invert", true);
        }

        writer.WriteEndObject();
    }
}
