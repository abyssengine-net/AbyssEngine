using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>One action of one player's this frame, as the engine works it out from every device.</summary>
/// <remarks>
/// Read in a fixed step, what happened since the step before began: <see cref="Pressed"/> and
/// <see cref="Released"/> are true for the one step after a press, however many frames come
/// between steps or steps in a frame, and a value the mouse's motion or wheel gives is how far
/// they went since then. Laid out as <c>abyss_core::input::actions::ActionState</c> is, which is
/// checked at startup.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct InputActionState
{
    private readonly float _x;
    private readonly float _y;
    private readonly float _heldFor;
    private readonly float _heldBefore;
    private readonly uint _flags;

    /// <summary>Its value: how far a button is pressed, zero to one; an axis's, negative one to one; a vector's x.</summary>
    public float Value => _x;

    /// <summary>A vector's value, up positive; for a button or an axis, its value and zero.</summary>
    public Vector2 Vector => new(_x, _y);

    /// <summary>Whether it is held: a button pressed past halfway, an axis or vector off zero.</summary>
    public bool Held => (_flags & 1) != 0;

    /// <summary>Whether it went from not held to held this frame; in a fixed step, since the step before.</summary>
    public bool Pressed => (_flags & 2) != 0;

    /// <summary>Whether it went from held to not held this frame; in a fixed step, since the step before.</summary>
    public bool Released => (_flags & 4) != 0;

    /// <summary>
    /// Whether its value is an amount, how far the mouse moved or its wheel turned this frame (in a fixed step, since the
    /// step before), not a position such as a stick's: a view turned by it turns by the amount, and by a stick's value
    /// times the frame's seconds.
    /// </summary>
    public bool IsAmount => (_flags & 8) != 0;

    /// <summary>Seconds since it was pressed, by the game's clock: zero the frame it is pressed, and on the frame it is let go, how long it was held.</summary>
    public float HeldFor => _heldFor;

    /// <summary>What <see cref="HeldFor"/> was the frame before, in a fixed step the step before: zero where it was not held.</summary>
    public float HeldBefore => _heldBefore;
}

/// <summary>One finger on a touch screen, as <see cref="PlayerInput.Touches"/> reads it.</summary>
/// <remarks>Laid out as <c>abyss_core::input::touch::TouchReading</c> is, 40 bytes.</remarks>
[StructLayout(LayoutKind.Sequential, Size = 40)]
public readonly struct Touch
{
    private readonly ulong _id;
    private readonly Vector2 _position;
    private readonly Vector2 _start;
    private readonly Vector2 _delta;
    private readonly uint _flags;

    /// <summary>The finger's number, the same from the frame it comes down until it lifts.</summary>
    public ulong Id => _id;

    /// <summary>
    /// Where it is over the game's picture, in logical pixels from its top left, as <see cref="PlayerInput.Pointer"/>
    /// is; beyond the picture's edges where it was dragged off them.
    /// </summary>
    public Vector2 Position => _position;

    /// <summary>Where it came down.</summary>
    public Vector2 Start => _start;

    /// <summary>How far it moved this frame; in a fixed step, since the step before.</summary>
    public Vector2 Delta => _delta;

    /// <summary>Whether it came down this frame; in a fixed step, since the step before.</summary>
    public bool Pressed => (_flags & 1) != 0;

    /// <summary>Whether it lifted this frame, its last in the list; in a fixed step, since the step before.</summary>
    public bool Released => (_flags & 2) != 0;

    /// <summary>Whether the system took it rather than it lifting, as a phone does for a call; <see cref="Released"/> too.</summary>
    public bool Canceled => (_flags & 4) != 0;
}

/// <summary>What a finger does, as <see cref="World.SimulateTouch"/> writes it.</summary>
public enum TouchPhase
{
    /// <summary>It comes down.</summary>
    Started = 0,

    /// <summary>It moves.</summary>
    Moved = 1,

    /// <summary>It lifts.</summary>
    Ended = 2,

    /// <summary>The system takes it, as a phone does for a call.</summary>
    Canceled = 3,
}

/// <summary>
/// An input action as code names it: <c>Actions.Player.Jump</c>, which the build writes from
/// <c>settings/input.json</c>; its path, <c>"Player/Jump"</c> or <c>"Jump"</c> where one map alone
/// has an action so called; or the <see cref="InputAction"/> itself.
/// </summary>
/// <remarks>
/// One the build wrote, or an <see cref="InputAction"/>, finds its action by its identity first, so
/// it is found renamed in the editor as the game plays; a path is looked for as it is written.
/// </remarks>
/// <param name="Path">Its map's name and its, or its own where one map alone has an action so called.</param>
/// <param name="Id">Its identity, or zero to find it by its path alone.</param>
public readonly record struct ActionName(string Path, ulong Id = 0)
{
    /// <summary>The action <paramref name="path"/> names.</summary>
    public static implicit operator ActionName(string path) => new(path);

    /// <summary>The action itself.</summary>
    public static implicit operator ActionName(InputAction action) => action is null ? new(null!) : new(action.Path, action.Id);

    /// <inheritdoc/>
    public override string ToString() => Path;
}

/// <summary>
/// An input map as code names it: <c>Actions.Maps.UI</c>, which the build writes; its name; or the
/// <see cref="InputMap"/> itself. Found by its identity first, as <see cref="ActionName"/> is.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="Id">Its identity, or zero to find it by its name alone.</param>
public readonly record struct MapName(string Name, ulong Id = 0)
{
    /// <summary>The map called <paramref name="name"/>.</summary>
    public static implicit operator MapName(string name) => new(name);

    /// <summary>The map itself.</summary>
    public static implicit operator MapName(InputMap map) => map is null ? new(null!) : new(map.Name, map.Id);

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>
/// One player's input actions, queried each frame: <c>context.Input.Pressed(Actions.Player.Jump)</c>,
/// <c>context.Input.Vector("Move")</c>.
/// </summary>
/// <remarks>
/// A frame's first query reads every action's state in one call to the engine, and later queries
/// answer from that, so querying is cheap from any system, including several at once. A fixed
/// system reads what happened since the step before began, so a press is seen by exactly one step
/// whether a frame runs none, one or several. Actions are
/// named as <see cref="ActionName"/> describes. Player zero reads every keyboard, mouse and gamepad; later
/// players read nothing until devices can be assigned to players. Each player has its own enabled
/// maps and its own bindings (<see cref="Rebind"/>).
/// </remarks>
public sealed partial class PlayerInput
{
    private readonly World _world;
    private readonly Lock _lock = new();
    private InputActionState[] _states = [];
    private InputDevice _device;
    private bool _deviceChanged;
    private bool _fresh;

    /// <summary>The states as a fixed step reads them, and which step (<see cref="GameTime.StepsBegun"/>) they are of.</summary>
    private InputActionState[] _stepStates = [];
    private long _stepRead = -1;

    private Vector2? _pointer;
    private bool _pointerFresh;

    /// <summary>This frame's fingers and the step's, as <see cref="Touches"/> read them, and which step the step's are of.</summary>
    private Touch[] _touches = [];
    private int _touchCount;
    private bool _touchesFresh;
    private Touch[] _stepTouches = [];
    private int _stepTouchCount;
    private long _stepTouchesRead = -1;

    internal PlayerInput(World world, int player)
    {
        _world = world;
        Player = player;
    }

    /// <summary>Which player it is, from zero.</summary>
    public int Player { get; }

    /// <summary>The action's state this frame.</summary>
    /// <exception cref="ArgumentException">No action in use is the one named, or more than one map has an action of the name its path says alone.</exception>
    public InputActionState State(ActionName action)
    {
        int index = _world.InputIndexOf(action);
        return Read()[index];
    }

    /// <summary>Whether it went down this frame; in a fixed step, since the step before.</summary>
    /// <inheritdoc cref="State" path="/exception"/>
    public bool Pressed(ActionName action) => State(action).Pressed;

    /// <summary>Whether it is held.</summary>
    /// <inheritdoc cref="State" path="/exception"/>
    public bool Held(ActionName action) => State(action).Held;

    /// <summary>Whether it came up this frame; in a fixed step, since the step before.</summary>
    /// <inheritdoc cref="State" path="/exception"/>
    public bool Released(ActionName action) => State(action).Released;

    /// <summary>Its value: a button's how far pressed, an axis's, a vector's x.</summary>
    /// <inheritdoc cref="State" path="/exception"/>
    public float Value(ActionName action) => State(action).Value;

    /// <summary>A vector's value, up positive.</summary>
    /// <inheritdoc cref="State" path="/exception"/>
    public Vector2 Vector(ActionName action) => State(action).Vector;

    /// <summary>Seconds it has been held: zero the frame it is pressed and while it is not held, and on the frame it is let go, how long it was.</summary>
    /// <inheritdoc cref="State" path="/exception"/>
    public float HeldTime(ActionName action) => State(action).HeldFor;

    /// <summary>
    /// Whether it has been held for <paramref name="seconds"/> as of this frame and had not been the
    /// frame before: true on the one frame the hold gets there, so <c>if (input.HeldFor("Interact",
    /// 0.5f)) OpenDoor();</c> opens it once.
    /// </summary>
    /// <inheritdoc cref="State" path="/exception"/>
    public bool HeldFor(ActionName action, float seconds) => Crossed(State(action), seconds);

    /// <summary>Whether it came up this frame after being held no longer than <paramref name="within"/> seconds: a tap.</summary>
    /// <inheritdoc cref="State" path="/exception"/>
    public bool Tapped(ActionName action, float within = 0.2f) => Tap(State(action), within);

    /// <summary>Switches the map on for this player from the next frame.</summary>
    /// <exception cref="ArgumentException">No map in use is the one named.</exception>
    public void Enable(MapName map) => _world.SetInputMapEnabled(Player, map, true);

    /// <summary>Switches the map off for this player from the next frame: its actions read zero, and one held comes up.</summary>
    /// <exception cref="ArgumentException">No map in use is the one named.</exception>
    public void Disable(MapName map) => _world.SetInputMapEnabled(Player, map, false);

    /// <summary>Whether this player has the map on.</summary>
    /// <exception cref="ArgumentException">No map in use is the one named.</exception>
    public bool IsEnabled(MapName map) => _world.InputMapEnabled(Player, map);

    /// <summary>
    /// The device this player last used, of what the game is given - a key or a mouse button
    /// pressed, the mouse moved further than it drifts, or a gamepad's button or stick pushed past
    /// halfway - and for a gamepad, whose: what <see cref="Prompt"/> names the buttons for.
    /// </summary>
    public InputDevice LastDevice
    {
        get
        {
            lock (_lock)
            {
                Read();
                return _device;
            }
        }
    }

    /// <summary>
    /// Where the mouse cursor is over the game's picture this frame, in logical pixels from its top left:
    /// the point <see cref="World.ScreenRay"/> and <see cref="World.ScreenToWorld"/> take; in the editor, in
    /// the Game panel's picture. Null while the cursor is off the picture or the mouse is not the game's,
    /// and for a player after the first, who reads no mouse.
    /// </summary>
    public Vector2? Pointer
    {
        get
        {
            lock (_lock)
            {
                if (!_pointerFresh)
                {
                    _pointer = _world.ReadPointer(Player);
                    _pointerFresh = true;
                }

                return _pointer;
            }
        }
    }

    /// <summary>
    /// The fingers on the game's picture this frame, and those that lifted this frame, in the order they came down; in a
    /// fixed step, as they did since the step before. In the editor, those that came down on the Game panel's picture while
    /// it has the mouse. None for a player after the first, who reads no touch screen.
    /// </summary>
    /// <remarks>
    /// The first finger is the mouse too: it moves <see cref="Pointer"/> and holds the left button, so the game's interface
    /// is tapped and dragged as it is clicked.
    /// </remarks>
    public ReadOnlySpan<Touch> Touches
    {
        get
        {
            if (Player != 0)
            {
                return [];
            }

            lock (_lock)
            {
                GameTime time = _world.Time;
                if (time.InFixedStep)
                {
                    if (_stepTouchesRead != time.StepsBegun)
                    {
                        _stepTouchCount = _world.ReadTouches(inStep: true, ref _stepTouches);
                        _stepTouchesRead = time.StepsBegun;
                    }

                    return _stepTouches.AsSpan(0, _stepTouchCount);
                }

                if (!_touchesFresh)
                {
                    _touchCount = _world.ReadTouches(inStep: false, ref _touches);
                    _touchesFresh = true;
                }

                return _touches.AsSpan(0, _touchCount);
            }
        }
    }

    /// <summary>
    /// Shakes this player's gamepads for <paramref name="seconds"/> of real time, in place of what they did. Asked again
    /// at the same strengths, as every frame a car drives over gravel, they shake until the later end, and nothing more is
    /// sent to them.
    /// </summary>
    /// <remarks>
    /// Gamepads shake on Windows and Linux; on macOS and the web nothing does, nor on phones, which read no gamepads. Player
    /// zero has every gamepad, and a player after it none. They stop as the game ends, and in the editor as Play stops.
    /// </remarks>
    /// <param name="strong">The strong motor's strength, zero to one: the low, heavy rumble.</param>
    /// <param name="weak">The weak motor's strength, zero to one: the light, quick buzz.</param>
    /// <param name="seconds">How long; zero, or zero for both strengths, stops them.</param>
    public void Rumble(float strong, float weak, float seconds) => _world.Rumble(Player, strong, weak, seconds);

    /// <summary>Stops this player's gamepads shaking.</summary>
    public void StopRumble() => _world.StopRumble(Player);

    /// <summary>Whether <see cref="LastDevice"/> changed this frame: the frame to show the other device's prompts.</summary>
    public bool DeviceChanged
    {
        get
        {
            lock (_lock)
            {
                Read();
                return _deviceChanged;
            }
        }
    }

    /// <summary>Lets go of this frame's states and the step's, so the next question reads them again.</summary>
    internal void Forget()
    {
        lock (_lock)
        {
            _fresh = false;
            _stepRead = -1;
            _pointerFresh = false;
            _touchesFresh = false;
            _stepTouchesRead = -1;
        }
    }

    private static bool Crossed(InputActionState state, float seconds) =>
        state.Held && state.HeldFor >= seconds && (state.Pressed || state.HeldBefore < seconds);

    private static bool Tap(InputActionState state, float within) => state.Released && state.HeldFor <= within;

    /// <summary>This frame's states, read from the engine once; in a fixed step, the step's, read once a step.</summary>
    private InputActionState[] Read()
    {
        lock (_lock)
        {
            GameTime time = _world.Time;
            if (time.InFixedStep)
            {
                if (_stepRead != time.StepsBegun)
                {
                    _stepStates = _world.ReadActionStates(Player, _stepStates, inStep: true, out _device, out _deviceChanged);
                    _stepRead = time.StepsBegun;
                }

                return _stepStates;
            }

            if (!_fresh)
            {
                _states = _world.ReadActionStates(Player, _states, inStep: false, out _device, out _deviceChanged);
                _fresh = true;
            }

            return _states;
        }
    }
}

/// <summary>A gamepad that is not there, for a test of a game's input: what it is written as pressing is read on the next frame.</summary>
public sealed class SimulatedGamepad
{
    private readonly World _world;

    internal SimulatedGamepad(World world, ulong entity)
    {
        _world = world;
        Entity = entity;
    }

    /// <summary>The entity the engine keeps it as.</summary>
    public ulong Entity { get; }

    /// <summary>Writes <paramref name="button"/> at <paramref name="value"/>, zero to one: one for pressed, between for a trigger part way.</summary>
    public void Press(GamepadButton button, float value = 1f) => _world.SimulatePadButton(Entity, button, value);

    /// <summary>Writes <paramref name="button"/> let go.</summary>
    public void Release(GamepadButton button) => Press(button, 0f);

    /// <summary>Writes <paramref name="axis"/> at <paramref name="value"/>, negative one to one.</summary>
    public void Move(GamepadAxis axis, float value) => _world.SimulatePadAxis(Entity, axis, value);

    /// <summary>Unplugs it.</summary>
    public void Disconnect() => _world.SimulatePadGone(Entity);
}

/// <summary>
/// Where a game's picture is: a rectangle of one of the engine's windows, in its logical pixels; and
/// the size of the game it shows, which a cursor over it is measured in, where the game is drawn at a
/// size of its own and scaled to fit, as an editor's Game view set to a resolution draws it.
/// </summary>
/// <param name="Window">The window it is in.</param>
/// <param name="X">Its left edge, from the window's.</param>
/// <param name="Y">Its top edge, from the window's.</param>
/// <param name="Width">How wide it is.</param>
/// <param name="Height">How tall it is.</param>
/// <param name="GameWidth">How wide the game it shows is, in the game's logical pixels; zero for the picture's own width.</param>
/// <param name="GameHeight">How tall the game it shows is, in the game's logical pixels; zero for the picture's own height.</param>
public readonly record struct GamePictureArea(WindowId Window, float X, float Y, float Width, float Height, float GameWidth = 0f, float GameHeight = 0f);

/// <summary>What of the devices a game has; see <see cref="World.SetGameInput"/>.</summary>
/// <param name="KeyboardMouse">Whether it reads the keyboard and the mouse; a key held as it is given them stays the editor's until it is let go.</param>
/// <param name="Gamepads">Whether it reads gamepads.</param>
/// <param name="PutsCursor">Whether the engine puts the game's <see cref="World.Cursor"/> on the primary window itself, as for a game on its own; the editor holds it itself.</param>
/// <param name="Picture">Where its picture is, which <c>Point</c> is measured in; null for the whole primary window.</param>
public readonly record struct GameInput(bool KeyboardMouse, bool Gamepads, bool PutsCursor = true, GamePictureArea? Picture = null);

/// <summary>What <see cref="HeardInput"/> heard.</summary>
public enum HeardKind
{
    /// <summary>A key.</summary>
    Key = 1,

    /// <summary>A mouse button.</summary>
    MouseButton = 2,

    /// <summary>A gamepad's button.</summary>
    GamepadButton = 3,

    /// <summary>A gamepad's stick pushed one way.</summary>
    GamepadAxis = 4,
}

/// <summary>What <see cref="World.ListenForInput"/> heard first: a key, mouse button, gamepad button or stick's direction.</summary>
/// <param name="Kind">Which of them.</param>
/// <param name="Number">The key's, button's or axis's number; a mouse button's bit.</param>
/// <param name="Sign">For a stick, which way it was pushed: one or negative one.</param>
public readonly record struct HeardInput(HeardKind Kind, uint Number, int Sign)
{
    /// <summary>
    /// What a binding of an action of <paramref name="type"/> reads for it: the key or button; a
    /// stick pushed, for a vector, as the whole stick, and otherwise as its one axis.
    /// </summary>
    public BindingSource ToSource(ActionType type) => Kind switch
    {
        HeardKind.Key => BindingSource.Of((Key)Number),
        HeardKind.MouseButton => BindingSource.Of((MouseButtons)Number switch
        {
            MouseButtons.Right => MouseInput.Right,
            MouseButtons.Middle => MouseInput.Middle,
            MouseButtons.Back => MouseInput.Back,
            MouseButtons.Forward => MouseInput.Forward,
            _ => MouseInput.Left,
        }),
        HeardKind.GamepadButton => BindingSource.Of((GamepadButton)Number),
        _ when type == ActionType.Vector2 => BindingSource.Of((GamepadAxis)Number is GamepadAxis.LeftStickX or GamepadAxis.LeftStickY ? GamepadStick.Left : GamepadStick.Right),
        _ => BindingSource.Of((GamepadAxis)Number),
    };
}

/// <summary>
/// The cursor as a game asks for it: <see cref="Lock"/> holds it still for a camera turned by the
/// mouse - whose motion still arrives - and <see cref="Hide"/> hides it.
/// </summary>
/// <remarks>
/// A game on its own holds it inside its window, while that window is in front. In the editor it is
/// held in the Game panel while the panel has focus; Escape lets it go there, and a click into the
/// panel takes it again. Play starts with it free and shown.
/// </remarks>
public sealed class GameCursor
{
    private readonly World _world;

    internal GameCursor(World world) => _world = world;

    /// <summary>Whether the game has asked for it held.</summary>
    public bool IsLocked => _world.CursorWish.Locked;

    /// <summary>Whether the game has asked for it hidden.</summary>
    public bool IsHidden => _world.CursorWish.Hidden;

    /// <summary>Holds it where it is, from the next frame.</summary>
    public void Lock() => _world.CursorWish = (true, IsHidden);

    /// <summary>Lets it go.</summary>
    public void Unlock() => _world.CursorWish = (false, IsHidden);

    /// <summary>Hides it over the game, from the next frame.</summary>
    public void Hide() => _world.CursorWish = (IsLocked, true);

    /// <summary>Shows it again.</summary>
    public void Show() => _world.CursorWish = (IsLocked, false);
}

public sealed unsafe partial class World
{
    private readonly PlayerInput?[] _playerInputs = new PlayerInput?[MaxPlayers];
    private GameCursor? _cursor;
    private readonly Lock _inputLock = new();
    private InputActions? _inputActions;
    private Dictionary<ulong, int> _actionIndex = [];

    /// <summary>How many players a game can have.</summary>
    public const int MaxPlayers = 8;

    /// <summary>The input actions in use: what <see cref="UseInputActions"/> was last given, or <see cref="InputActions.Default"/> from when the world was made.</summary>
    /// <remarks>A copy of what the world was given: changing it changes nothing until it is given again.</remarks>
    public InputActions InputActions => InUse().Copy();

    /// <summary>Player zero's input actions, to ask about each frame; see <see cref="PlayerInput"/>.</summary>
    public PlayerInput Input => InputOf(0);

    /// <summary>
    /// Uses <paramref name="actions"/> from the next frame - what the editor tells the world as a
    /// game plays, and a game as it starts - every player starting again: its maps on as the actions
    /// say, nothing held, and its own bindings as the player's folder keeps them, where there is one.
    /// </summary>
    /// <exception cref="AbyssException">The engine cannot use them, saying why; it keeps the ones it had.</exception>
    public void UseInputActions(InputActions actions)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(actions);

        InputActions kept = actions.Copy();
        lock (_inputLock)
        {
            Tell(kept, keep: false);
            ForgetBindings();
        }

        // Outside the lock, which a player's question takes inside its own.
        ForgetInput();
        RestoreBindings();
    }

    /// <summary>
    /// Changes to <paramref name="actions"/> from the next frame as the game plays - what the editor
    /// tells the world as its Input page changes them - each player keeping the maps it has on, what
    /// it holds and its own bindings that still fit, by their identities; a map or action new to them
    /// starts as they say.
    /// </summary>
    /// <exception cref="AbyssException">The engine cannot use them, saying why; it keeps the ones it had.</exception>
    public void ChangeInputActions(InputActions actions)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(actions);

        InputActions kept = actions.Copy();
        lock (_inputLock)
        {
            Tell(kept, keep: true);
            KeepFittingBindings();
        }

        ForgetInput();
    }

    /// <summary>
    /// The cursor as the game asks for it: held for a camera turned by the mouse, and hidden. A game
    /// on its own has it on its window; the editor holds it in the Game panel while the panel has
    /// focus, and Escape lets it go there until a click into the panel takes it again.
    /// </summary>
    public GameCursor Cursor => _cursor ??= new GameCursor(this);

    /// <summary>
    /// Says what of the devices the game has and where its picture is: what the editor says each
    /// frame - the keyboard and mouse only while its Game panel has focus - and a game on its own
    /// never does, having all of them in its window.
    /// </summary>
    /// <exception cref="AbyssException">The picture's window is none of the engine's.</exception>
    public void SetGameInput(GameInput input)
    {
        ThrowIfDisposed();

        GamePictureArea picture = input.Picture ?? default;
        lock (_inputLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_input_set_gate(
                    _handle,
                    input.KeyboardMouse ? 1u : 0u,
                    input.Gamepads ? 1u : 0u,
                    input.PutsCursor ? 1u : 0u,
                    input.Picture is null ? 0u : 1u,
                    picture.Window.Value,
                    picture.X,
                    picture.Y,
                    picture.Width,
                    picture.Height,
                    picture.GameWidth,
                    picture.GameHeight));
        }
    }

    /// <summary>
    /// Starts listening for the next key, gamepad button, stick pushed past halfway or mouse button
    /// of <paramref name="mouse"/> (any where it says nothing), or stops; see <see cref="HeardInput"/>.
    /// </summary>
    /// <remarks>
    /// Heard whatever devices the game has, and only what goes down after it begins: not a key held, nor
    /// the click that began it. The editor's Input page hears the middle and side buttons alone, as its
    /// left and right clicks stop it listening.
    /// </remarks>
    public void ListenForInput(bool on, MouseButtons? mouse = null)
    {
        ThrowIfDisposed();
        uint heard = (uint)(mouse ?? (MouseButtons.Left | MouseButtons.Right | MouseButtons.Middle | MouseButtons.Back | MouseButtons.Forward));
        lock (_inputLock)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_listen(_handle, on ? 1u : 0u, heard));
        }
    }

    /// <summary>What has been heard since <see cref="ListenForInput"/> began, or null for nothing yet.</summary>
    public HeardInput? HeardInput
    {
        get
        {
            ThrowIfDisposed();
            uint kind;
            uint number;
            int sign;
            lock (_inputLock)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_listened(_handle, &kind, &number, &sign));
            }

            return kind == 0 ? null : new HeardInput((HeardKind)kind, number, sign);
        }
    }

    internal (bool Locked, bool Hidden) CursorWish
    {
        get
        {
            ThrowIfDisposed();
            uint locked;
            uint hidden;
            lock (_inputLock)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_cursor(_handle, &locked, &hidden));
            }

            return (locked != 0, hidden != 0);
        }

        set
        {
            ThrowIfDisposed();
            lock (_inputLock)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_set_cursor(_handle, value.Locked ? 1u : 0u, value.Hidden ? 1u : 0u));
            }
        }
    }

    /// <summary>A player's input actions, to ask about each frame; see <see cref="PlayerInput"/>.</summary>
    /// <param name="player">Which player, from zero to below <see cref="MaxPlayers"/>.</param>
    public PlayerInput InputOf(int player)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(player);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(player, MaxPlayers);

        lock (_inputLock)
        {
            return _playerInputs[player] ??= new PlayerInput(this, player);
        }
    }

    /// <summary>Writes a key going down or up, as a keyboard would: read on the next frame. For a test of a game's input.</summary>
    public void SimulateKey(Key key, bool down)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_inject_key(_handle, (uint)key, down ? 1u : 0u));
    }

    /// <summary>Writes a mouse button going down or up.</summary>
    /// <exception cref="AbyssException"><paramref name="button"/> is not one button.</exception>
    public void SimulateMouseButton(MouseButtons button, bool down)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_inject_mouse_button(_handle, (uint)button, down ? 1u : 0u));
    }

    /// <summary>Writes the mouse moving by <paramref name="x"/> and <paramref name="y"/> pixels, down positive as the screen's are.</summary>
    public void SimulateMouseMotion(float x, float y)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_inject_mouse_motion(_handle, x, y));
    }

    /// <summary>Writes the mouse's wheel turning by <paramref name="x"/> and <paramref name="y"/> lines.</summary>
    public void SimulateScroll(float x, float y)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_inject_scroll(_handle, x, y));
    }

    /// <summary>Writes a finger coming down, moving or lifting, as a touch screen would: read on the next frame. For a test of a game's input.</summary>
    /// <param name="finger">Its number, the same from when it comes down until it lifts.</param>
    /// <param name="phase">What it does.</param>
    /// <param name="position">Where, in the window's logical pixels from its top left.</param>
    public void SimulateTouch(ulong finger, TouchPhase phase, Vector2 position)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_inject_touch(_handle, finger, (uint)phase, position.X, position.Y));
    }

    /// <summary>
    /// Plays a key going down or up into the game alone, as an editor plays it for an AI agent: read as the next
    /// frame begins by the game's actions and its keyboard state, whatever has the keyboard, and by nothing else
    /// in the world - not the editor's own interface or shortcuts. A key let go of before a frame began is not seen.
    /// </summary>
    internal void PlayKey(Key key, bool down)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_play_key(_handle, (uint)key, down ? 1u : 0u));
    }

    /// <summary>Plays a mouse button going down or up into the game alone; see <see cref="PlayKey"/>.</summary>
    /// <exception cref="AbyssException"><paramref name="button"/> is not one button.</exception>
    internal void PlayMouseButton(MouseButtons button, bool down)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_play_mouse_button(_handle, (uint)button, down ? 1u : 0u));
    }

    /// <summary>Plays the mouse moving by <paramref name="x"/> and <paramref name="y"/> pixels into the game alone, down positive.</summary>
    internal void PlayMouseMotion(float x, float y)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_play_mouse_motion(_handle, x, y));
    }

    /// <summary>Plays the mouse's wheel turning by <paramref name="x"/> and <paramref name="y"/> lines into the game alone.</summary>
    internal void PlayScroll(float x, float y)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_play_scroll(_handle, x, y));
    }

    /// <summary>Lets go of every key and mouse button played into the game.</summary>
    internal void LetGoOfPlayed()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_play_let_go(_handle));
    }

    /// <summary>Connects a gamepad that is not there, a pad from the next frame.</summary>
    /// <param name="vendor">Its maker's number, as USB numbers them - 0x054C for one of Sony's - or zero for none.</param>
    public SimulatedGamepad SimulateGamepad(ushort vendor = 0)
    {
        ThrowIfDisposed();
        ulong pad;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_inject_pad(_handle, vendor, &pad));
        return new SimulatedGamepad(this, pad);
    }

    internal void SimulatePadButton(ulong pad, GamepadButton button, float value)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_inject_pad_button(_handle, pad, (uint)button, value));
    }

    internal void SimulatePadAxis(ulong pad, GamepadAxis axis, float value)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_inject_pad_axis(_handle, pad, (uint)axis, value));
    }

    internal void SimulatePadGone(ulong pad)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_inject_pad_gone(_handle, pad));
    }

    /// <summary>Where the action <paramref name="action"/> names is among the actions in use: by its identity where that is in use, else by its path.</summary>
    internal int InputIndexOf(ActionName action)
    {
        lock (_inputLock)
        {
            return action.Id != 0 && _actionIndex.TryGetValue(action.Id, out int index)
                ? index
                : _actionIndex[InputActionNamed(action).Id];
        }
    }

    /// <summary>The action in use <paramref name="action"/> names: by its identity where that is in use, else by its path.</summary>
    internal InputAction InputActionNamed(ActionName action)
    {
        InputActions inUse = InUse();
        if (action.Id != 0 && inUse.AllActions.FirstOrDefault(found => found.Id == action.Id) is { } byId)
        {
            return byId;
        }

        ArgumentNullException.ThrowIfNull(action.Path, nameof(action));
        return inUse.Find(action.Path) ?? throw new ArgumentException($"No input action in use is {action.Path}.", nameof(action));
    }

    internal InputActionState[] ReadActionStates(int player, InputActionState[] into, bool inStep, out InputDevice device, out bool changed)
    {
        ThrowIfDisposed();
        lock (_inputLock)
        {
            InputActionState[] states = into.Length == _actionIndex.Count ? into : new InputActionState[_actionIndex.Count];
            uint count;
            DeviceReading reading;
            fixed (InputActionState* pointer = states)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_input_action_states(_handle, (uint)player, inStep ? 1u : 0u, pointer, (uint)states.Length, &count, &reading));
            }

            device = new InputDevice((InputDeviceKind)reading.Kind, (ushort)reading.Vendor);
            changed = reading.Changed != 0;
            return states;
        }
    }

    internal Vector2? ReadPointer(int player)
    {
        ThrowIfDisposed();
        float* at = stackalloc float[2];
        uint on;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_pointer(_handle, (uint)player, at, &on));
        return on != 0 ? new Vector2(at[0], at[1]) : null;
    }

    /// <summary>Reads the frame's fingers, or the fixed step's, into <paramref name="into"/>, made bigger where they do not fit; how many there are.</summary>
    internal int ReadTouches(bool inStep, ref Touch[] into)
    {
        ThrowIfDisposed();
        uint count;
        fixed (Touch* at = into)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_touches(_handle, inStep ? 1u : 0u, at, (uint)into.Length, &count));
        }

        if (count > (uint)into.Length)
        {
            into = new Touch[Math.Max((int)count, into.Length * 2)];
            fixed (Touch* at = into)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_touches(_handle, inStep ? 1u : 0u, at, (uint)into.Length, &count));
            }
        }

        return (int)Math.Min(count, (uint)into.Length);
    }

    internal void Rumble(int player, float strong, float weak, float seconds)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_rumble(_handle, (uint)player, strong, weak, seconds));
    }

    internal void StopRumble(int player)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_stop_rumble(_handle, (uint)player));
    }

    internal void SetInputMapEnabled(int player, MapName map, bool enabled)
    {
        ThrowIfDisposed();
        lock (_inputLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_input_set_map_enabled(_handle, (uint)player, MapIndex(map), enabled ? 1u : 0u));
        }
    }

    internal bool InputMapEnabled(int player, MapName map)
    {
        ThrowIfDisposed();
        uint enabled;
        lock (_inputLock)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_input_map_enabled(_handle, (uint)player, MapIndex(map), &enabled));
        }

        return enabled != 0;
    }

    /// <summary>Lets go of every player's states, so the next question reads the next frame's.</summary>
    private void ForgetInput()
    {
        foreach (PlayerInput? input in _playerInputs)
        {
            input?.Forget();
        }
    }

    /// <summary>Where the map <paramref name="map"/> names is among the maps in use: by its identity where that is in use, else by its name.</summary>
    private uint MapIndex(MapName map)
    {
        IReadOnlyList<InputMap> maps = InUse().Maps;
        for (int at = 0; map.Id != 0 && at < maps.Count; at++)
        {
            if (maps[at].Id == map.Id)
            {
                return (uint)at;
            }
        }

        ArgumentNullException.ThrowIfNull(map.Name, nameof(map));
        for (int at = 0; at < maps.Count; at++)
        {
            if (maps[at].Name == map.Name)
            {
                return (uint)at;
            }
        }

        throw new ArgumentException($"No input map in use is called {map.Name}.", nameof(map));
    }

    /// <summary>The actions in use: the default ones from when the world was made, until it is told others.</summary>
    private InputActions InUse()
    {
        lock (_inputLock)
        {
            return _inputActions!;
        }
    }

    /// <summary>
    /// Tells the engine the default actions as the world is made, so what a device does before a
    /// game says its own is read; a game tells its own as it starts.
    /// </summary>
    private void StartInput()
    {
        lock (_inputLock)
        {
            Tell(InputActions.Default(), keep: false);
        }
    }

    /// <summary>Tells the engine <paramref name="kept"/> and keeps it, with where each action is; under <see cref="_inputLock"/>.</summary>
    private void Tell(InputActions kept, bool keep)
    {
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_use_actions(_handle, kept.ToJson(), keep ? 1u : 0u, &count));

        var index = new Dictionary<ulong, int>();
        foreach (InputAction action in kept.AllActions)
        {
            index[action.Id] = index.Count;
        }

        if (index.Count != count)
        {
            throw new InvalidOperationException($"The engine read {count} input actions where this build wrote {index.Count}; rebuild both sides.");
        }

        _inputActions = kept;
        _actionIndex = index;
    }
}
