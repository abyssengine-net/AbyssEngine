using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Turns the engine's input snapshot into the events Dear ImGui expects.
/// </summary>
/// <remarks>
/// <para>
/// <b>Keys come as a stream, and the mouse as a snapshot.</b> Dear ImGui wants events - this key
/// went down, the mouse moved there - and keeps its own idea of what is held. The mouse is taken
/// from the engine's snapshot, where a frame's worth of change is one event per button. Keys are
/// not: which keys moved during a frame is not the same as the order they moved in, and a shortcut
/// is an order. They come from <see cref="World.ReadKeys"/> instead, and the snapshot is only used
/// to let go of a key whose release went to another window.
/// </para>
/// <para>
/// <b>Text arrives separately and is not derived from the keys.</b> A character is not a key:
/// shift and a keyboard layout stand between the two, and a dead key or an input method can
/// produce a character with no key press at all. So the engine reports typing as its own ordered
/// stream, and this hands that stream straight over - the one thing it must not do is invent
/// characters from which keys are down, which is how an editor ends up unable to type in half of
/// Europe.
/// </para>
/// </remarks>
internal static class GuiInput
{
    /// <summary>Every key the engine names, paired with what Dear ImGui calls it.</summary>
    /// <remarks>
    /// <para>
    /// Written out rather than derived. Both enums are dense and both start at A, which makes
    /// arithmetic between them look tempting and makes it wrong the first time either list gains
    /// an entry - and the failure would be an editor where one key does another key's job.
    /// </para>
    /// <para>
    /// The engine's list is deliberately shorter than Dear ImGui's. Anything absent here is a key
    /// the engine does not report, not a key the interface cannot use.
    /// </para>
    /// </remarks>
    private static readonly (Key Engine, ImGuiKey Gui)[] Keys =
    [
        (Key.A, ImGuiKey.A), (Key.B, ImGuiKey.B), (Key.C, ImGuiKey.C), (Key.D, ImGuiKey.D),
        (Key.E, ImGuiKey.E), (Key.F, ImGuiKey.F), (Key.G, ImGuiKey.G), (Key.H, ImGuiKey.H),
        (Key.I, ImGuiKey.I), (Key.J, ImGuiKey.J), (Key.K, ImGuiKey.K), (Key.L, ImGuiKey.L),
        (Key.M, ImGuiKey.M), (Key.N, ImGuiKey.N), (Key.O, ImGuiKey.O), (Key.P, ImGuiKey.P),
        (Key.Q, ImGuiKey.Q), (Key.R, ImGuiKey.R), (Key.S, ImGuiKey.S), (Key.T, ImGuiKey.T),
        (Key.U, ImGuiKey.U), (Key.V, ImGuiKey.V), (Key.W, ImGuiKey.W), (Key.X, ImGuiKey.X),
        (Key.Y, ImGuiKey.Y), (Key.Z, ImGuiKey.Z),

        (Key.Digit0, ImGuiKey._0), (Key.Digit1, ImGuiKey._1), (Key.Digit2, ImGuiKey._2),
        (Key.Digit3, ImGuiKey._3), (Key.Digit4, ImGuiKey._4), (Key.Digit5, ImGuiKey._5),
        (Key.Digit6, ImGuiKey._6), (Key.Digit7, ImGuiKey._7), (Key.Digit8, ImGuiKey._8),
        (Key.Digit9, ImGuiKey._9),

        (Key.F1, ImGuiKey.F1), (Key.F2, ImGuiKey.F2), (Key.F3, ImGuiKey.F3),
        (Key.F4, ImGuiKey.F4), (Key.F5, ImGuiKey.F5), (Key.F6, ImGuiKey.F6),
        (Key.F7, ImGuiKey.F7), (Key.F8, ImGuiKey.F8), (Key.F9, ImGuiKey.F9),
        (Key.F10, ImGuiKey.F10), (Key.F11, ImGuiKey.F11), (Key.F12, ImGuiKey.F12),

        (Key.ArrowLeft, ImGuiKey.LeftArrow), (Key.ArrowRight, ImGuiKey.RightArrow),
        (Key.ArrowUp, ImGuiKey.UpArrow), (Key.ArrowDown, ImGuiKey.DownArrow),

        (Key.ShiftLeft, ImGuiKey.LeftShift), (Key.ShiftRight, ImGuiKey.RightShift),
        (Key.ControlLeft, ImGuiKey.LeftCtrl), (Key.ControlRight, ImGuiKey.RightCtrl),
        (Key.AltLeft, ImGuiKey.LeftAlt), (Key.AltRight, ImGuiKey.RightAlt),
        (Key.SuperLeft, ImGuiKey.LeftSuper), (Key.SuperRight, ImGuiKey.RightSuper),

        (Key.Space, ImGuiKey.Space), (Key.Enter, ImGuiKey.Enter), (Key.Escape, ImGuiKey.Escape),
        (Key.Tab, ImGuiKey.Tab), (Key.Backspace, ImGuiKey.Backspace),
        (Key.Delete, ImGuiKey.Delete), (Key.Insert, ImGuiKey.Insert), (Key.Home, ImGuiKey.Home),
        (Key.End, ImGuiKey.End), (Key.PageUp, ImGuiKey.PageUp), (Key.PageDown, ImGuiKey.PageDown),

        (Key.Minus, ImGuiKey.Minus), (Key.Equal, ImGuiKey.Equal),
        (Key.BracketLeft, ImGuiKey.LeftBracket), (Key.BracketRight, ImGuiKey.RightBracket),
        (Key.Backslash, ImGuiKey.Backslash), (Key.Semicolon, ImGuiKey.Semicolon),
        (Key.Quote, ImGuiKey.Apostrophe), (Key.Comma, ImGuiKey.Comma),
        (Key.Period, ImGuiKey.Period), (Key.Slash, ImGuiKey.Slash),
        (Key.Backquote, ImGuiKey.GraveAccent),

        (Key.Numpad0, ImGuiKey.Keypad0), (Key.Numpad1, ImGuiKey.Keypad1),
        (Key.Numpad2, ImGuiKey.Keypad2), (Key.Numpad3, ImGuiKey.Keypad3),
        (Key.Numpad4, ImGuiKey.Keypad4), (Key.Numpad5, ImGuiKey.Keypad5),
        (Key.Numpad6, ImGuiKey.Keypad6), (Key.Numpad7, ImGuiKey.Keypad7),
        (Key.Numpad8, ImGuiKey.Keypad8), (Key.Numpad9, ImGuiKey.Keypad9),

        (Key.NumpadAdd, ImGuiKey.KeypadAdd), (Key.NumpadSubtract, ImGuiKey.KeypadSubtract),
        (Key.NumpadMultiply, ImGuiKey.KeypadMultiply), (Key.NumpadDivide, ImGuiKey.KeypadDivide),
        (Key.NumpadDecimal, ImGuiKey.KeypadDecimal), (Key.NumpadEnter, ImGuiKey.KeypadEnter),

        (Key.CapsLock, ImGuiKey.CapsLock), (Key.NumLock, ImGuiKey.NumLock),
        (Key.ScrollLock, ImGuiKey.ScrollLock), (Key.PrintScreen, ImGuiKey.PrintScreen),
        (Key.Pause, ImGuiKey.Pause),
    ];

    /// <summary>The mouse buttons, in the order Dear ImGui numbers them.</summary>
    private static readonly MouseButtons[] Buttons =
    [
        MouseButtons.Left,
        MouseButtons.Right,
        MouseButtons.Middle,
        MouseButtons.Back,
        MouseButtons.Forward,
    ];

    /// <summary>Each modifier's two keys, and the state Dear ImGui reads a shortcut from.</summary>
    private static readonly (Key Left, Key Right, ImGuiKey Mod)[] Modifiers =
    [
        (Key.ControlLeft, Key.ControlRight, ImGuiKey.ModCtrl),
        (Key.ShiftLeft, Key.ShiftRight, ImGuiKey.ModShift),
        (Key.AltLeft, Key.AltRight, ImGuiKey.ModAlt),
        (Key.SuperLeft, Key.SuperRight, ImGuiKey.ModSuper),
    ];

    /// <summary>The library's name for each engine key, by the engine's number.</summary>
    private static readonly ImGuiKey[] ByKey = Index();

    /// <summary>How many engine keys there are to keep track of.</summary>
    public static int KeyCount => ByKey.Length;

    private static ImGuiKey[] Index()
    {
        var map = new ImGuiKey[Keys.Max(pair => (int)pair.Engine) + 1];
        foreach ((Key engine, ImGuiKey gui) in Keys)
        {
            map[(int)engine] = gui;
        }

        return map;
    }

    /// <summary>Hands one frame's input to the interface.</summary>
    /// <param name="io">The interface's input state.</param>
    /// <param name="input">What the engine saw: keys, buttons, the cursor and the wheel.</param>
    /// <param name="typed">
    /// What was typed, in order, from <see cref="World.ReadText"/>. Separate from
    /// <paramref name="input"/> because typing is a sequence and the rest is a state.
    /// </param>
    /// <param name="keys">
    /// The keys that went down and came up, in order, from <see cref="World.ReadKeys"/>.
    /// </param>
    /// <param name="sent">
    /// Which keys the library has been told are down, by the engine's number. The caller's to keep
    /// from one frame to the next; this is where it is kept up to date.
    /// </param>
    /// <param name="pointer">
    /// Where the cursor is in the interface's own coordinates, when that is not simply the
    /// snapshot's position in the main window - which it is not once panels can be in windows of
    /// their own, where Dear ImGui measures everything from the desktop's corner. Null means use
    /// the snapshot's.
    /// </param>
    public static void Feed(
        ImGuiIOPtr io,
        in InputState input,
        ReadOnlySpan<uint> typed,
        ReadOnlySpan<KeyEvent> keys,
        bool[] sent,
        Vector2? pointer = null)
    {
        // A cursor that has left the window is reported as being nowhere rather than at its last
        // position, which is what stops a panel staying lit after the pointer has gone.
        if (pointer is { } at)
        {
            io.AddMousePosEvent(at.X, at.Y);
        }
        else if (input.CursorInWindow)
        {
            io.AddMousePosEvent(input.CursorX, input.CursorY);
        }
        else
        {
            io.AddMousePosEvent(float.MinValue, float.MinValue);
        }

        for (int button = 0; button < Buttons.Length; button++)
        {
            MouseButtons mask = Buttons[button];

            if ((input.MousePressed & mask) != 0)
            {
                io.AddMouseButtonEvent(button, true);
            }

            if ((input.MouseReleased & mask) != 0)
            {
                io.AddMouseButtonEvent(button, false);
            }
        }

        if (input.ScrollX != 0f || input.ScrollY != 0f)
        {
            // Dear ImGui counts a wheel notch as one. A trackpad reports pixels, which would
            // otherwise scroll a list by a hundred lines in a flick.
            float step = input.ScrollUnit == ScrollUnit.Lines ? 1f : 1f / 24f;
            io.AddMouseWheelEvent(input.ScrollX * step, input.ScrollY * step);
        }

        // In the order they moved, which is the whole point of reading them as a stream.
        //
        // The snapshot says which keys moved during a frame, not in what order: Ctrl+A followed at
        // once by a capital X would put the X's Shift in the same frame, held for the A, and the
        // library would see Ctrl+Shift+A, which is not select-all. Only the engine's messages know
        // the order, so they are what is sent.
        foreach (KeyEvent moved in keys)
        {
            Send(io, sent, moved.Key, moved.Down);
        }

        // A key the library believes is held and the engine says is not had its release go to
        // another window - focus left while it was down. Letting go of it here is what stops a
        // Ctrl held on the way out to another application being held for ever on the way back.
        for (int key = 0; key < sent.Length; key++)
        {
            if (sent[key] && !input.IsDown((Key)key))
            {
                Send(io, sent, (Key)key, false);
            }
        }

        // Last, and in order. The interface hands each character to whatever has focus, so the
        // order here is the order the letters appear in the field.
        //
        // After the keys, because a letter typed straight after a shortcut is typing. The
        // shortcut's own letter never gets this far: the engine leaves out a character that
        // arrived while Ctrl was held.
        foreach (uint character in typed)
        {
            io.AddInputCharacter(character);
        }
    }

    /// <summary>Tells the library a key moved, and its modifier state with it if it is one.</summary>
    private static void Send(ImGuiIOPtr io, bool[] sent, Key key, bool down)
    {
        int index = (int)key;
        if ((uint)index >= (uint)ByKey.Length || ByKey[index] == ImGuiKey.None || sent[index] == down)
        {
            return;
        }

        sent[index] = down;
        io.AddKeyEvent(ByKey[index], down);

        // The modifiers are sent as their own state as well as as keys, because that is how the
        // library asks about a shortcut - and at the moment the key moves, so the state is right
        // for every key after it in the same frame and wrong for none before it.
        foreach ((Key left, Key right, ImGuiKey mod) in Modifiers)
        {
            if (key == left || key == right)
            {
                io.AddKeyEvent(mod, sent[(int)left] || sent[(int)right]);
            }
        }
    }
}
