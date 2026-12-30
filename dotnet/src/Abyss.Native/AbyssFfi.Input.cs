using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Reports the shape of the input snapshot, so a mirror can be checked.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_layout(
        uint* outSize,
        uint* outAlign,
        uint* outKeyCount,
        uint* outKeyWords);

    /// <summary>Writes the keyboard and mouse state as the game has them; with <paramref name="inStep"/> non-zero, pressed and released since the fixed step before began.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_read(nint world, uint inStep, void* outState);

    /// <summary>Begins a fixed step no engine's clock takes, for what the step reads of the keyboard, the mouse and the actions.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_begin_step(nint world);

    /// <summary>Writes the primary window's keyboard and mouse state, whoever it is for.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_read_window(nint world, void* outState);

    /// <summary>Reports the size of an action's state and how many gamepad buttons and axes there are, so a mirror can be checked.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_action_layout(uint* outSize, uint* outPadButtons, uint* outPadAxes);

    /// <summary>Uses the game's input actions, the text of <c>settings/input.json</c>, from the next frame, every player starting again or, with <paramref name="keep"/>, keeping its maps and what it holds; says how many actions there are.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_use_actions(nint world, string json, uint keep, uint* outCount);

    /// <summary>Says what of the devices the game has, whether the engine puts its cursor on the window, and where its picture is and the size of the game it shows (its own where either is zero).</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_set_gate(nint world, uint keyboardMouse, uint pads, uint cursor, uint hasPicture, ulong window, float x, float y, float width, float height, float gameWidth, float gameHeight);

    /// <summary>Starts listening for the next key, mouse button, gamepad button or stick pushed past halfway, or stops.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_listen(nint world, uint on, uint mouse);

    /// <summary>What has been heard since listening began: a kind (zero for nothing), a number and, for a stick, a sign.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_listened(nint world, uint* outKind, uint* outNumber, int* outSign);

    /// <summary>Says what the game asks of the cursor: held, and hidden.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_set_cursor(nint world, uint locked, uint hidden);

    /// <summary>What the game asks of the cursor.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_cursor(nint world, uint* outLocked, uint* outHidden);

    /// <summary>Copies a player's actions this frame, or as a fixed step reads them with <paramref name="inStep"/> non-zero, as many as <paramref name="capacity"/> holds, says how many there are, and the device the player last used.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_action_states(nint world, uint player, uint inStep, void* outStates, uint capacity, uint* outCount, void* outDevice);

    /// <summary>Where the mouse's cursor is over the game's picture for a player, in the game's logical pixels, and whether it is over it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_pointer(nint world, uint player, float* outAt, uint* outOn);

    /// <summary>
    /// Copies the fingers on the game's picture this frame, and those that lifted, as <c>Touch</c> lays them out, at most
    /// so many of them, and writes how many there are; in a fixed step, as it reads them.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_touches(nint world, uint inStep, void* outTouches, uint capacity, uint* outCount);

    /// <summary>Shakes a player's gamepads at two strengths, zero to one, for seconds of real time, in place of what they did.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_rumble(nint world, uint player, float strong, float weak, float seconds);

    /// <summary>Stops a player's gamepads shaking.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_stop_rumble(nint world, uint player);

    /// <summary>Puts a player's own bindings in place of the game's from the next frame, as JSON says them.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_set_overrides(nint world, uint player, string json);

    /// <summary>Whether a player has a map, numbered as the maps are written, on.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_map_enabled(nint world, uint player, uint map, uint* outEnabled);

    /// <summary>Switches a player's map on or off from the next frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_set_map_enabled(nint world, uint player, uint map, uint enabled);

    /// <summary>Writes a key going down or up, as a keyboard would; read on the next frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_key(nint world, uint key, uint down);

    /// <summary>Writes a mouse button, by its bit, going down or up.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_mouse_button(nint world, uint button, uint down);

    /// <summary>Writes the mouse moving, down positive.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_mouse_motion(nint world, float x, float y);

    /// <summary>Writes a finger coming down (0), moving (1), lifting (2) or taken by the system (3), in the primary window's logical pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_touch(nint world, ulong finger, uint phase, float x, float y);

    /// <summary>Writes the mouse's wheel turning, in lines.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_scroll(nint world, float x, float y);

    /// <summary>Plays a key going down or up into the game alone, whatever has the keyboard; read as the next frame begins.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_play_key(nint world, uint key, uint down);

    /// <summary>Plays a mouse button, by its bit, going down or up into the game alone.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_play_mouse_button(nint world, uint button, uint down);

    /// <summary>Plays the mouse moving into the game alone, down positive.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_play_mouse_motion(nint world, float x, float y);

    /// <summary>Plays the mouse's wheel turning into the game alone, in lines.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_play_scroll(nint world, float x, float y);

    /// <summary>Lets go of every key and mouse button played into the game.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_play_let_go(nint world);

    /// <summary>Connects a gamepad that is not there, made by a maker where it says one (zero for none), and says its entity.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_pad(nint world, uint vendor, ulong* outPad);

    /// <summary>Disconnects a gamepad.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_pad_gone(nint world, ulong pad);

    /// <summary>Writes a gamepad's button at a value, zero to one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_pad_button(nint world, ulong pad, uint button, float value);

    /// <summary>Writes a gamepad's stick axis at a value, negative one to one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_pad_axis(nint world, ulong pad, uint axis, float value);

    /// <summary>Reports everything typed for the game since the last call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_text(nint world, uint** outCharacters, uint* outCount);

    /// <summary>Reports everything typed into the primary window since the last call, whoever it is for.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_text_window(nint world, uint** outCharacters, uint* outCount);

    /// <summary>Reports every key that went down or came up for the game since the last call, in order.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_keys(nint world, void** outEvents, uint* outCount);

    /// <summary>Reports every key that went down or came up in the primary window since the last call, in order.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_keys_window(nint world, void** outEvents, uint* outCount);

    /// <summary>
    /// Reports every file dragged over a window or dropped on it since the last call, in order, and
    /// the UTF-8 their paths are in; each entry is a <see cref="NativeFileDrop"/>.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_file_drops(
        nint world,
        NativeFileDrop** outDrops,
        uint* outCount,
        byte** outPaths,
        uint* outPathsLength);
}
