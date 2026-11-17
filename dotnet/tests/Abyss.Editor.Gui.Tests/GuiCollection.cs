using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// Everything that creates a Dear ImGui context, run one at a time.
/// </summary>
/// <remarks>
/// <para>
/// The library keeps a single <i>current context</i> in a global, which every call reads. Two
/// tests running side by side would each set it and then draw into the other's, and the failures
/// would be sporadic and would look like corruption rather than like a race.
/// </para>
/// <para>
/// This is a real constraint of the library rather than a shortcoming of the tests, and it is the
/// same reason the editor will only ever have one.
/// </para>
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GuiCollection
{
    /// <summary>What to put in <c>[Collection]</c>.</summary>
    public const string Name = "dear imgui";
}

/// <summary>
/// Builds an <see cref="InputState"/> for a test to feed in.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="InputState"/>'s fields are private, because a game reads it through properties and
/// the engine is what fills it. A test that wants to pretend the mouse is somewhere therefore
/// writes the bytes.
/// </para>
/// <para>
/// That is less fragile than it looks: the layout is already a contract — it is the one the engine
/// writes across the ABI, mirrored in Rust — so it cannot drift quietly. The size is asserted here
/// anyway, so that a field added to the middle of it fails as this helper rather than as an
/// interface that thinks the cursor is somewhere else.
/// </para>
/// </remarks>
internal static class GuiInputProbe
{
    /// <summary>Six eight-byte key bitsets, then three mouse masks, then the flags.</summary>
    private const int FlagsOffset = (6 * 8) + (3 * 4);

    /// <summary>The cursor sits immediately after the flags.</summary>
    private const int CursorOffset = FlagsOffset + 4;

    /// <summary>The bit in the flags that says the cursor is inside the window.</summary>
    private const uint CursorInWindow = 1;

    /// <summary>Where the three mouse masks sit, after the six key bitsets.</summary>
    private const int HeldOffset = 6 * 8;

    /// <summary>The scroll sits after the cursor and the motion, two floats each: across, then up.</summary>
    private const int ScrollOffset = CursorOffset + 16;

    /// <summary>The key a shortcut is held with: Command on a Mac, Ctrl elsewhere.</summary>
    /// <remarks>
    /// Dear ImGui built for a Mac swaps the two as each key arrives (<c>io.ConfigMacOSXBehaviors</c>), so the Ctrl of
    /// a shortcut it reads, Ctrl+S or Ctrl+A, is the Command key there, as a Mac's shortcuts are.
    /// </remarks>
    public static Key Shortcut => OperatingSystem.IsMacOS() ? Key.SuperLeft : Key.ControlLeft;

    /// <summary>An input snapshot whose cursor is at a point inside the window.</summary>
    public static InputState At(float x, float y) => At(x, y, MouseButtons.None, MouseButtons.None, MouseButtons.None);

    /// <summary>An input snapshot with the cursor somewhere and the mouse doing something.</summary>
    public static InputState At(
        float x,
        float y,
        MouseButtons held,
        MouseButtons pressed,
        MouseButtons released)
    {
        InputState state = default;

        Span<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref state, 1));

        // Asserted rather than assumed, for the reason in the class docs.
        if (bytes.Length != 96)
        {
            throw new InvalidOperationException(
                $"InputState is {bytes.Length} bytes and this helper was written for 96. " +
                "Check the field order before changing the number.");
        }

        BitConverter.TryWriteBytes(bytes[HeldOffset..], (uint)held);
        BitConverter.TryWriteBytes(bytes[(HeldOffset + 4)..], (uint)pressed);
        BitConverter.TryWriteBytes(bytes[(HeldOffset + 8)..], (uint)released);
        BitConverter.TryWriteBytes(bytes[FlagsOffset..], CursorInWindow);
        BitConverter.TryWriteBytes(bytes[CursorOffset..], x);
        BitConverter.TryWriteBytes(bytes[(CursorOffset + 4)..], y);

        return state;
    }

    /// <summary>An input snapshot like another, with the wheel rolled some lines: positive away from the person, as a wheel's are.</summary>
    /// <remarks>Lines, which is the unit left at zero, and what a mouse wheel reports.</remarks>
    public static InputState Scrolled(InputState state, float lines)
    {
        Span<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref state, 1));
        BitConverter.TryWriteBytes(bytes[(ScrollOffset + 4)..], lines);
        return state;
    }

    /// <summary>An input snapshot like another, with keys held down, as the engine says of a key between going down and coming up.</summary>
    public static InputState Held(InputState state, params Key[] keys)
    {
        Span<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref state, 1));
        Span<ulong> held = MemoryMarshal.Cast<byte, ulong>(bytes[..16]);

        foreach (Key key in keys)
        {
            held[(int)((uint)key / 64)] |= 1UL << (int)((uint)key % 64);
        }

        return state;
    }

    /// <summary>An input snapshot in which keys are held, went down, or came up.</summary>
    /// <remarks>
    /// Three key bitsets of two words each — held, pressed, released — which is the order the
    /// engine writes them in and the order <see cref="InputState"/> reads them in.
    /// </remarks>
    public static InputState Keys(Key[] held, Key[] pressed, Key[] released)
    {
        InputState state = At(0f, 0f);
        Span<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref state, 1));
        Span<ulong> words = MemoryMarshal.Cast<byte, ulong>(bytes[..HeldOffset]);

        Set(words[0..2], held);
        Set(words[2..4], pressed);
        Set(words[4..6], released);

        return state;

        static void Set(Span<ulong> set, Key[] keys)
        {
            foreach (Key key in keys)
            {
                set[(int)((uint)key / 64)] |= 1UL << (int)((uint)key % 64);
            }
        }
    }
}
