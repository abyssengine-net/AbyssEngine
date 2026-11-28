using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// The engine's input snapshot reaching Dear ImGui.
/// </summary>
/// <remarks>
/// <para>
/// This is the half of the bridge that is not geometry, and it is the half that fails silently:
/// an interface that draws perfectly and does not respond looks like a rendering success. Nothing
/// in the drawing tests would notice.
/// </para>
/// <para>
/// A snapshot is not a stream, which is the awkward part - see <c>GuiInput</c>. What is checked
/// here is that the translation between them produces the behavior a person expects: hovering
/// lights a control, and pressing and releasing over one activates it.
/// </para>
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class GuiInputTests
{
    private static string FontPath =>
        Path.Combine(
            AppContext.BaseDirectory,
            "assets",
            "fonts",
            "Roboto",
            "Roboto-VariableFont_wdth,wght.ttf");

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    private static GuiRuntime Start(World world) =>
        GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, FontSize = 16f });

    /// <summary>
    /// Draws one frame with a button at a known place, and reports whether it was pressed.
    /// </summary>
    /// <remarks>
    /// The window is placed and sized rather than left to fit itself, so that the coordinates a
    /// test clicks at are the coordinates the button is at.
    /// </remarks>
    private static (bool Clicked, bool Hovered) Frame(GuiRuntime gui, in InputState input)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, input);

        ImGui.SetNextWindowPos(new Vector2(0f, 0f));
        ImGui.SetNextWindowSize(new Vector2(400f, 300f));
        ImGui.Begin(
            "Buttons",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings);

        bool clicked = ImGui.Button("Press me", new Vector2(200f, 40f));
        bool hovered = ImGui.IsItemHovered();

        ImGui.End();
        gui.EndFrame();

        return (clicked, hovered);
    }

    /// <summary>Where the button ends up, given the window and style above.</summary>
    private static readonly (float X, float Y) OnTheButton = (100f, 30f);

    /// <summary>Moving the cursor over a control lights it.</summary>
    /// <remarks>
    /// The cheapest end-to-end check there is: if this fails, nothing else about input can work,
    /// and the cause is the position rather than the buttons.
    /// </remarks>
    [Fact]
    public void TheCursorReachesTheInterface()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Frame(gui, default);
        Assert.False(Frame(gui, default).Hovered, "the cursor has not been anywhere");

        Frame(gui, GuiInputProbe.At(OnTheButton.X, OnTheButton.Y));
        Assert.True(
            Frame(gui, GuiInputProbe.At(OnTheButton.X, OnTheButton.Y)).Hovered,
            "the cursor is on the button");
    }

    /// <summary>
    /// Pressing and releasing over a control activates it.
    /// </summary>
    /// <remarks>
    /// The snapshot reports a press as a single frame in which the button "went down", and a
    /// release the same way. Dear ImGui wants those as events and keeps its own idea of what is
    /// held in between, so the two frames here are the whole of a click.
    /// </remarks>
    [Fact]
    public void AClickReachesAControl()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        (float x, float y) = OnTheButton;

        // Two settling frames, because a window that has just appeared has not been hit-tested.
        Frame(gui, GuiInputProbe.At(x, y));
        Frame(gui, GuiInputProbe.At(x, y));

        // Down.
        (bool clickedOnPress, _) = Frame(
            gui,
            GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));

        Assert.False(clickedOnPress, "a button reports on release, not on press");

        // Held, which the snapshot reports as neither pressed nor released.
        Frame(gui, GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));

        // Up.
        (bool clicked, _) = Frame(
            gui,
            GuiInputProbe.At(x, y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));

        Assert.True(clicked, "pressing and releasing over a button is a click");
    }

    private static KeyEvent Down(Key key) => new(key, true);

    private static KeyEvent Up(Key key) => new(key, false);

    /// <summary>Draws one empty frame and reports whether Ctrl+S was pressed during it.</summary>
    private static bool Saved(GuiRuntime gui, in InputState held, params KeyEvent[] keys)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, held, default, keys);
        bool pressed = ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.S);
        gui.EndFrame();
        return pressed;
    }

    /// <summary>A few more frames, which is how long the library can take to act on a quick one.</summary>
    /// <remarks>
    /// Dear ImGui spreads a key that went down and up in one frame over two, so a shortcut may land
    /// on the frame after the one that carried it.
    /// </remarks>
    private static bool SavedSoon(GuiRuntime gui, params KeyEvent[] keys)
    {
        bool saved = Saved(gui, default, keys);
        for (int frame = 0; frame < 4 && !saved; frame++)
        {
            saved = Saved(gui, default);
        }

        return saved;
    }

    /// <summary>A shortcut pressed and let go inside one frame is still a shortcut.</summary>
    /// <remarks>
    /// <para>
    /// A script types Ctrl+S the way a machine types - both keys down and both up again within a
    /// millisecond - so all four land in one frame. A snapshot records which keys moved but not in
    /// what order, and a bridge working from one could send the letter before the modifier: Dear
    /// ImGui would see an S with nothing held and save nothing.
    /// </para>
    /// <para>
    /// A person is slower than that, until the frame rate drops. At thirty frames a second a quick
    /// Ctrl+S fits in one frame easily, so this is a shortcut that would fail exactly when the editor
    /// is already struggling.
    /// </para>
    /// </remarks>
    [Fact]
    public void AShortcutInsideOneFrameKeepsItsModifier()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Assert.True(
            SavedSoon(gui, Down(GuiInputProbe.Shortcut), Down(Key.S), Up(Key.S), Up(GuiInputProbe.Shortcut)),
            "Ctrl and S together, however quickly, are Ctrl+S");

        Assert.False(
            SavedSoon(gui, Down(Key.S), Up(Key.S)),
            "and the Ctrl that went with the first S is not held for the next one");
    }

    /// <summary>A modifier that moves after a shortcut in the same frame is not part of it.</summary>
    /// <remarks>
    /// <para>
    /// A modifier touched anywhere in a frame is not held for every key in it: Ctrl+A and then a
    /// capital X, whose Shift lands in the same frame, would read as Ctrl+Shift+A, which is not
    /// select-all, and the word typed would be appended to the old one instead of replacing it.
    /// </para>
    /// <para>
    /// No rule about a frame's worth of snapshot gets both cases right, because the difference
    /// between them is the order, and the snapshot does not have one. The engine's messages do, which
    /// is why keys arrive as a stream.
    /// </para>
    /// </remarks>
    [Fact]
    public void AModifierAfterAShortcutIsNotPartOfIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        byte[] buffer = new byte[64];
        InputState still = GuiInputProbe.At(100f, 30f);

        // Two settling frames so the field exists and has the keyboard.
        TypeInto(gui, buffer, still, [], []);
        TypeInto(gui, buffer, still, [], []);

        TypeInto(gui, buffer, still, [], [(uint)'H', (uint)'i']);
        Assert.Equal("Hi", Text(buffer));

        // Ctrl+A, then the Shift of a capital X, all in one frame; the X's own character after it.
        InputState shifted = GuiInputProbe.Keys(held: [Key.ShiftLeft], pressed: [], released: []);
        TypeInto(
            gui,
            buffer,
            shifted,
            [Down(GuiInputProbe.Shortcut), Down(Key.A), Up(Key.A), Up(GuiInputProbe.Shortcut), Down(Key.ShiftLeft)],
            [(uint)'X']);

        for (int frame = 0; frame < 4; frame++)
        {
            TypeInto(gui, buffer, shifted, [], []);
        }

        Assert.Equal("X", Text(buffer));
    }

    /// <summary>A letter typed straight after a one-frame shortcut is typed.</summary>
    /// <remarks>
    /// <para>
    /// Characters are sent after the keys. Ctrl+A and then <i>Directional</i>, its <c>D</c> in the same
    /// frame as the shortcut and sent while Ctrl was still held, would be dropped by Dear ImGui as
    /// part of the shortcut, and the box would read <i>irectional</i>.
    /// </para>
    /// <para>
    /// The shortcut's own letter - Windows reports one, <c>ф</c> for Ctrl+A on a Russian layout -
    /// is the engine's to leave out, because only its messages know which side of the release a
    /// character fell on. See <c>TextStream</c> in the engine's input module.
    /// </para>
    /// </remarks>
    [Fact]
    public void ALetterTypedStraightAfterAShortcutIsTyped()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        byte[] buffer = new byte[64];
        InputState still = GuiInputProbe.At(100f, 30f);

        // Two settling frames so the field exists and has the keyboard.
        TypeInto(gui, buffer, still, [], []);
        TypeInto(gui, buffer, still, [], []);

        TypeInto(gui, buffer, still, [], [(uint)'H', (uint)'i']);
        Assert.Equal("Hi", Text(buffer));

        // Ctrl+A selects both letters, and the D typed in the same frame replaces them.
        TypeInto(
            gui,
            buffer,
            still,
            [Down(GuiInputProbe.Shortcut), Down(Key.A), Up(Key.A), Up(GuiInputProbe.Shortcut)],
            [(uint)'D']);

        for (int frame = 0; frame < 4; frame++)
        {
            TypeInto(gui, buffer, still, [], []);
        }

        Assert.Equal("D", Text(buffer));
    }

    /// <summary>A shortcut made the ordinary way, holding the modifier first, still works.</summary>
    [Fact]
    public void AShortcutWithTheModifierHeldFirstStillWorks()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Saved(gui, GuiInputProbe.Keys(held: [GuiInputProbe.Shortcut], pressed: [], released: []), Down(GuiInputProbe.Shortcut));

        bool saved = Saved(
            gui,
            GuiInputProbe.Keys(held: [GuiInputProbe.Shortcut, Key.S], pressed: [], released: []),
            Down(Key.S));

        Assert.True(saved);
    }

    /// <summary>A key whose release went to another window is let go of anyway.</summary>
    /// <remarks>
    /// Focus leaving with Ctrl held sends the release somewhere else, and the stream never sees it.
    /// The engine's held set does - Bevy lets go of everything when focus is lost - so a key the
    /// interface still thinks is down and the engine says is not is let go. Without it, the next S
    /// after coming back would be a Ctrl+S.
    /// </remarks>
    [Fact]
    public void AKeyWhoseReleaseWentElsewhereIsLetGo()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Saved(gui, GuiInputProbe.Keys(held: [GuiInputProbe.Shortcut], pressed: [], released: []), Down(GuiInputProbe.Shortcut));
        Assert.True(ImGui.GetIO().KeyCtrl);

        // Focus went elsewhere and came back: no release arrived, and nothing is held.
        Saved(gui, default);
        Saved(gui, default);

        Assert.False(ImGui.GetIO().KeyCtrl);
    }

    /// <summary>One frame of a window with a text field in it that has the keyboard.</summary>
    private static void TypeInto(
        GuiRuntime gui,
        byte[] buffer,
        in InputState held,
        KeyEvent[] keys,
        uint[] typed)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, held, typed, keys);

        ImGui.SetNextWindowPos(new Vector2(0f, 0f));
        ImGui.SetNextWindowSize(new Vector2(400f, 300f));
        ImGui.Begin("Typing", ImGuiWindowFlags.NoSavedSettings);

        ImGui.SetKeyboardFocusHere();
        ImGui.InputText("Name", buffer, (uint)buffer.Length);

        ImGui.End();
        gui.EndFrame();
    }

    private static string Text(byte[] buffer)
    {
        int end = Array.IndexOf(buffer, (byte)0);
        return System.Text.Encoding.UTF8.GetString(buffer, 0, end < 0 ? buffer.Length : end);
    }

    /// <summary>A click somewhere else does not activate the control.</summary>
    [Fact]
    public void AClickAwayFromAControlDoesNotActivateIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Frame(gui, GuiInputProbe.At(350f, 250f));
        Frame(gui, GuiInputProbe.At(350f, 250f));

        Frame(gui, GuiInputProbe.At(350f, 250f, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        (bool clicked, _) = Frame(
            gui,
            GuiInputProbe.At(350f, 250f, MouseButtons.None, MouseButtons.None, MouseButtons.Left));

        Assert.False(clicked);
    }

    /// <summary>
    /// Typing reaches a text field, in order.
    /// </summary>
    /// <remarks>
    /// The characters are a separate stream from the keys, so this is the check that the two
    /// arrive together and that the stream is not reordered on the way. Typing "Hi" and reading
    /// back "iH" would be a plausible bug and an infuriating one.
    /// </remarks>
    [Fact]
    public void TypingReachesATextFieldInOrder()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        byte[] buffer = new byte[64];
        string Field(ReadOnlySpan<uint> typed)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, GuiInputProbe.At(100f, 30f), typed);

            ImGui.SetNextWindowPos(new Vector2(0f, 0f));
            ImGui.SetNextWindowSize(new Vector2(400f, 300f));
            ImGui.Begin("Typing", ImGuiWindowFlags.NoSavedSettings);

            ImGui.SetKeyboardFocusHere();
            ImGui.InputText("Name", buffer, (uint)buffer.Length);

            ImGui.End();
            gui.EndFrame();

            int end = Array.IndexOf(buffer, (byte)0);
            return System.Text.Encoding.UTF8.GetString(buffer, 0, end < 0 ? buffer.Length : end);
        }

        // Two settling frames so the field exists and has focus.
        Field([]);
        Field([]);

        Field([(uint)'H', (uint)'i']);
        Assert.Equal("Hi", Field([]));
    }

    /// <summary>
    /// A character the engine never reports cannot be typed, which is the point of the two paths.
    /// </summary>
    /// <remarks>
    /// The engine leaves control characters out of the text stream on purpose - Enter moves on
    /// rather than inserting - and this is the managed half of that claim: nothing here invents a
    /// character out of a key being down.
    /// </remarks>
    [Fact]
    public void KeysAloneDoNotType()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        byte[] buffer = new byte[64];

        for (int frame = 0; frame < 4; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, GuiInputProbe.At(100f, 30f));

            ImGui.SetNextWindowPos(new Vector2(0f, 0f));
            ImGui.SetNextWindowSize(new Vector2(400f, 300f));
            ImGui.Begin("Typing", ImGuiWindowFlags.NoSavedSettings);
            ImGui.SetKeyboardFocusHere();
            ImGui.InputText("Name", buffer, (uint)buffer.Length);
            ImGui.End();

            gui.EndFrame();
        }

        Assert.Equal(0, buffer[0]);
    }

    /// <summary>
    /// The interface claims the mouse while the cursor is over a panel and lets go when it leaves.
    /// </summary>
    /// <remarks>
    /// With one window this is the only thing standing between clicking a slider and turning the
    /// game's camera at the same time.
    /// </remarks>
    [Fact]
    public void TheInterfaceClaimsAndReleasesTheMouse()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Frame(gui, GuiInputProbe.At(OnTheButton.X, OnTheButton.Y));
        Frame(gui, GuiInputProbe.At(OnTheButton.X, OnTheButton.Y));
        Assert.True(gui.WantsMouse, "the cursor is over the panel");

        // Well outside the four-hundred-pixel window.
        Frame(gui, GuiInputProbe.At(900f, 600f));
        Frame(gui, GuiInputProbe.At(900f, 600f));
        Assert.False(gui.WantsMouse, "and now it is over the game");
    }
}
