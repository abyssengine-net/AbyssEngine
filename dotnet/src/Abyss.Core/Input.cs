using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A key, as AbyssEngine names it.
/// </summary>
/// <remarks>
/// <para>
/// Not Bevy's <c>KeyCode</c>, which is <c>#[non_exhaustive]</c> with no promised discriminants: a Bevy
/// upgrade could renumber every key.
/// </para>
/// <para>
/// <b>These numbers are the ABI</b>, matched value for value by the Rust side. Keys the engine does not
/// name (media keys, international layout keys, F13 and up) are not reported.
/// </para>
/// </remarks>
public enum Key : uint
{
#pragma warning disable CS1591 // A hundred key names document themselves.
    A = 0, B, C, D, E, F, G, H, I, J, K, L, M,
    N, O, P, Q, R, S, T, U, V, W, X, Y, Z,

    Digit0 = 26, Digit1, Digit2, Digit3, Digit4,
    Digit5, Digit6, Digit7, Digit8, Digit9,

    F1 = 36, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,

    ArrowLeft = 48, ArrowRight, ArrowUp, ArrowDown,

    ShiftLeft = 52, ShiftRight, ControlLeft, ControlRight,
    AltLeft, AltRight, SuperLeft, SuperRight,

    Space = 60, Enter, Escape, Tab, Backspace,
    Delete, Insert, Home, End, PageUp, PageDown,

    Minus = 71, Equal, BracketLeft, BracketRight, Backslash,
    Semicolon, Quote, Comma, Period, Slash, Backquote,

    Numpad0 = 82, Numpad1, Numpad2, Numpad3, Numpad4,
    Numpad5, Numpad6, Numpad7, Numpad8, Numpad9,

    NumpadAdd = 92, NumpadSubtract, NumpadMultiply, NumpadDivide,
    NumpadDecimal, NumpadEnter,

    CapsLock = 98, NumLock, ScrollLock, PrintScreen, Pause,
#pragma warning restore CS1591
}

/// <summary>A mouse button.</summary>
[Flags]
public enum MouseButtons : uint
{
    /// <summary>No button.</summary>
    None = 0,

    /// <summary>The left button.</summary>
    Left = 1 << 0,

    /// <summary>The right button.</summary>
    Right = 1 << 1,

    /// <summary>The middle button, usually the wheel.</summary>
    Middle = 1 << 2,

    /// <summary>The back button, where a mouse has one.</summary>
    Back = 1 << 3,

    /// <summary>The forward button, where a mouse has one.</summary>
    Forward = 1 << 4,
}

/// <summary>How far one unit of scroll goes.</summary>
/// <remarks>
/// Worth branching on rather than ignoring: a mouse wheel reports lines and a trackpad reports
/// pixels, so a game that treats them alike scrolls either imperceptibly or absurdly fast
/// depending on the hardware it is run on.
/// </remarks>
public enum ScrollUnit : uint
{
    /// <summary>Deltas are in lines of text - a mouse wheel.</summary>
    Lines = 0,

    /// <summary>Deltas are in pixels - a trackpad.</summary>
    Pixels = 1,
}

/// <summary>One key going down or coming up, as <see cref="World.ReadKeys"/> reports it.</summary>
/// <remarks>Laid out as <c>abyss_core::input::KeyEvent</c> is: the key, then one for down.</remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct KeyEvent
{
    // Declared in the engine's order, because sequential layout is declaration order.
    private readonly Key _key;
    private readonly uint _down;

    /// <summary>A key going down or coming up - which is what a test that plays keys wants.</summary>
    public KeyEvent(Key key, bool down)
    {
        _key = key;
        _down = down ? 1u : 0u;
    }

    /// <summary>Which key.</summary>
    public Key Key => _key;

    /// <summary>Whether it went down rather than came up.</summary>
    public bool Down => _down != 0;
}

/// <summary>What a file dragged in from the desktop is doing.</summary>
/// <remarks>The engine's numbers: <c>abyss_core::input::FileDropKind</c>.</remarks>
public enum FileDropKind : uint
{
    /// <summary>Dragged over a window, and not yet let go of.</summary>
    Hovered = 0,

    /// <summary>Let go of over a window.</summary>
    Dropped = 1,

    /// <summary>Dragged away again, or given up, with nothing dropped. It names no file.</summary>
    Canceled = 2,
}

/// <summary>A file dragged over a window or dropped on it, as <see cref="World.ReadFileDrops"/> reports it.</summary>
/// <param name="Kind">What it is doing.</param>
/// <param name="Path">
/// Where it is, as the platform named it: absolute, with the platform's separators. Empty for a
/// <see cref="FileDropKind.Canceled"/>, which names no file.
/// </param>
public readonly record struct FileDrop(FileDropKind Kind, string Path);

/// <summary>
/// Everything the engine knows about the keyboard and mouse this frame.
/// </summary>
/// <remarks>
/// <para>
/// One value, read once: Bevy's input is hash sets and resources that cannot cross a C ABI, and a
/// crossing per <c>if (input.IsDown(Key.W))</c> is the per-item cost this engine avoids.
/// </para>
/// <para>
/// Get one with <see cref="World.ReadInput"/> at the top of the frame; all zero in a world with no
/// window. For a system, copy it into a resource of your own once a frame and declare
/// <c>Res&lt;InputState&gt;</c>.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct InputState
{
    private const int KeyWords = 2;

    private ulong _held0;
    private ulong _held1;
    private ulong _pressed0;
    private ulong _pressed1;
    private ulong _released0;
    private ulong _released1;

    private uint _mouseHeld;
    private uint _mousePressed;
    private uint _mouseReleased;
    private uint _flags;

    private float _cursorX;
    private float _cursorY;
    private float _motionX;
    private float _motionY;
    private float _scrollX;
    private float _scrollY;
    private uint _scrollUnit;

    /// <summary>Whether a key is currently down.</summary>
    public readonly bool IsDown(Key key) => Bit(in _held0, key);

    /// <summary>Whether a key went down this frame; read in a fixed step, since the step before began.</summary>
    public readonly bool WasPressed(Key key) => Bit(in _pressed0, key);

    /// <summary>Whether a key came up this frame; read in a fixed step, since the step before began.</summary>
    public readonly bool WasReleased(Key key) => Bit(in _released0, key);

    /// <summary>Whether every key in the combination is down.</summary>
    /// <remarks>
    /// The shape a shortcut wants: <c>input.AllDown(Key.ControlLeft, Key.S)</c>. An empty
    /// combination is trivially down, which is what makes it safe to build one from configuration.
    /// </remarks>
    public readonly bool AllDown(params ReadOnlySpan<Key> keys)
    {
        foreach (Key key in keys)
        {
            if (!IsDown(key))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Mouse buttons currently down.</summary>
    public readonly MouseButtons MouseHeld => (MouseButtons)_mouseHeld;

    /// <summary>Mouse buttons that went down this frame; read in a fixed step, since the step before began.</summary>
    public readonly MouseButtons MousePressed => (MouseButtons)_mousePressed;

    /// <summary>Mouse buttons that came up this frame; read in a fixed step, since the step before began.</summary>
    public readonly MouseButtons MouseReleased => (MouseButtons)_mouseReleased;

    /// <summary>Whether a window exists. Without one there is no input and every field is zero.</summary>
    public readonly bool HasWindow => (_flags & 2) != 0;

    /// <summary>
    /// Whether the cursor is inside the window, and therefore whether
    /// <see cref="CursorX"/> means anything.
    /// </summary>
    public readonly bool CursorInWindow => (_flags & 1) != 0;

    /// <summary>Cursor x in logical pixels from the window's top left.</summary>
    public readonly float CursorX => _cursorX;

    /// <summary>Cursor y in logical pixels from the window's top left.</summary>
    public readonly float CursorY => _cursorY;

    /// <summary>
    /// How far the mouse moved this frame, horizontally; read in a fixed step, since the step before began.
    /// </summary>
    /// <remarks>
    /// Not the same as the change in <see cref="CursorX"/>: motion keeps accumulating when the
    /// cursor is locked or has run off the edge of the screen, which is what a first-person camera
    /// wants and what a cursor position cannot give it.
    /// </remarks>
    public readonly float MotionX => _motionX;

    /// <summary>How far the mouse moved this frame, vertically; read in a fixed step, since the step before began.</summary>
    public readonly float MotionY => _motionY;

    /// <summary>Horizontal scroll this frame, in <see cref="ScrollUnit"/>s; read in a fixed step, since the step before began.</summary>
    public readonly float ScrollX => _scrollX;

    /// <summary>Vertical scroll this frame, in <see cref="ScrollUnit"/>s; read in a fixed step, since the step before began.</summary>
    public readonly float ScrollY => _scrollY;

    /// <summary>Whether the scroll deltas are lines or pixels; in a fixed step, pixels only when every turn since the step before was.</summary>
    public readonly ScrollUnit ScrollUnit => (ScrollUnit)_scrollUnit;

    /// <summary>
    /// Reads a key's bit out of one of the three bitsets.
    /// </summary>
    /// <remarks>
    /// The <c>in</c> reference is to the bitset's first word, and the second is read as the
    /// element after it - the two are adjacent by the sequential layout this struct declares, and
    /// the layout is checked against the engine's at startup.
    /// </remarks>
    private static bool Bit(ref readonly ulong first, Key key)
    {
        uint index = (uint)key;
        ref readonly ulong word = ref Unsafe.Add(ref Unsafe.AsRef(in first), (int)(index / 64));

        return (word & (1UL << (int)(index % 64))) != 0;
    }

    /// <summary>The number of 64-bit words in each key bitset, which the engine also knows.</summary>
    internal static int WordsPerBitset => KeyWords;
}

public sealed unsafe partial class World
{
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
    /// <para>
    /// Read in a fixed step (<see cref="GameTime.InFixedStep"/>), what went down and up, and how far
    /// the mouse moved and the wheel turned, are since the step before began rather than this frame:
    /// a frame takes no step or several, so a step would otherwise miss a press made in a frame that
    /// took none, and two steps in one frame would both take it.
    /// </para>
    /// </remarks>
    public InputState ReadInput()
    {
        ThrowIfDisposed();

        InputState state;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_input_read(_handle, Time.InFixedStep ? 1u : 0u, &state));

        return state;
    }

    /// <summary>
    /// A fixed step no engine's clock takes begins: what it reads of the keyboard, the mouse and the
    /// actions moves on to it, as the engine's fixed clock moves it on before its own steps.
    /// </summary>
    internal void BeginInputStep()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_begin_step(_handle));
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
            AbyssFfi.abyss_input_read_window(_handle, &state));

        return state;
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
            AbyssFfi.abyss_input_text(_handle, &characters, &count));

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
            AbyssFfi.abyss_input_text_window(_handle, &characters, &count));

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
            AbyssFfi.abyss_input_keys(_handle, &events, &count));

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
            AbyssFfi.abyss_input_keys_window(_handle, &events, &count));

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
            AbyssFfi.abyss_input_file_drops(_handle, &drops, &count, &paths, &length));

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
}
