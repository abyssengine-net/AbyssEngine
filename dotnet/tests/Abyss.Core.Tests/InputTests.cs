namespace Abyss.Core.Tests;

/// <summary>
/// Covers the input snapshot, which is what a frame reads instead of asking the engine questions.
/// </summary>
/// <remarks>
/// <para>
/// No test here can press a key: the state comes from a window's event loop, and a test harness
/// does not have one. What can be tested is everything around that — the mirror agreeing with the
/// engine, the key numbering being the same on both sides, and a headless world reporting nothing
/// rather than failing.
/// </para>
/// <para>
/// The part that cannot be tested is the part `Abyss.WindowDemo` demonstrates by hand.
/// </para>
/// </remarks>
public sealed class InputTests
{
    /// <summary>
    /// The mirror is checked against the engine's on every world creation, so this passing at all
    /// is the check passing.
    /// </summary>
    /// <remarks>
    /// Worth asserting directly anyway: if it ever fails, the failure should name input rather
    /// than appearing as every other test in the suite breaking at once.
    /// </remarks>
    [Fact]
    public void TheSnapshotMirrorAgreesWithTheEngine()
    {
        using var world = World.Create();

        // Creating the world ran the check. Reading a snapshot proves the call itself works.
        InputState state = world.ReadInput();

        Assert.False(state.HasWindow);
    }

    /// <summary>
    /// The window's own reads, which an editor draws its interface from, are there beside the game's,
    /// and as empty with no window.
    /// </summary>
    [Fact]
    public void TheWindowsOwnReadsAreThereAndEmptyWithNoWindow()
    {
        using var world = World.Create();

        Assert.False(world.ReadWindowInput().HasWindow);
        Assert.True(world.ReadWindowText().IsEmpty);
        Assert.True(world.ReadWindowKeys().IsEmpty);
        Assert.True(world.ReadText().IsEmpty);
        Assert.True(world.ReadKeys().IsEmpty);
    }

    /// <summary>A headless world has no keyboard, and says so rather than failing.</summary>
    [Fact]
    public void AHeadlessWorldReportsNothingPressed()
    {
        using var world = World.Create();
        InputState state = world.ReadInput();

        Assert.False(state.IsDown(Key.Space));
        Assert.False(state.WasPressed(Key.A));
        Assert.False(state.WasReleased(Key.Escape));
        Assert.Equal(MouseButtons.None, state.MouseHeld);
        Assert.False(state.CursorInWindow);
        Assert.Equal(0f, state.MotionX);
        Assert.Equal(0f, state.ScrollY);
    }

    /// <summary>
    /// The key numbering is the ABI, so the ends of every block are pinned on this side too.
    /// </summary>
    /// <remarks>
    /// The engine asserts the same numbers in its own tests. Two independent assertions of one
    /// contract is the point: a renumbering that changed both would still be caught by the key
    /// count check at startup, and a renumbering that changed one is caught here.
    /// </remarks>
    [Fact]
    public void TheKeyNumberingIsTheOneTheEngineHas()
    {
        Assert.Equal(0u, (uint)Key.A);
        Assert.Equal(25u, (uint)Key.Z);
        Assert.Equal(26u, (uint)Key.Digit0);
        Assert.Equal(36u, (uint)Key.F1);
        Assert.Equal(60u, (uint)Key.Space);
        Assert.Equal(82u, (uint)Key.Numpad0);
        Assert.Equal(102u, (uint)Key.Pause);
    }

    /// <summary>
    /// A key in the second word of the bitset reads from the second word.
    /// </summary>
    /// <remarks>
    /// The indexing is <c>word = k / 64</c>, done by pointer arithmetic over adjacent fields, and
    /// getting it wrong would make every key past 63 read the wrong bit — which on a world with no
    /// input looks exactly like a world with no input.
    /// </remarks>
    [Fact]
    public void KeysPastTheFirstWordAreStillAddressable()
    {
        using var world = World.Create();
        InputState state = world.ReadInput();

        // Nothing is pressed, so the interesting property is that asking does not read out of
        // bounds or throw for a key whose index is past 64.
        Assert.False(state.IsDown(Key.Numpad9));
        Assert.False(state.IsDown(Key.Pause));
        Assert.False(state.WasPressed(Key.NumpadEnter));
    }

    /// <summary>An empty combination is trivially down, so configuration can build one safely.</summary>
    [Fact]
    public void AnEmptyCombinationIsDown()
    {
        using var world = World.Create();
        InputState state = world.ReadInput();

        Assert.True(state.AllDown());
        Assert.False(state.AllDown(Key.ControlLeft, Key.S));
    }

    /// <summary>Scroll units are a distinction a game has to make, so they are exposed as one.</summary>
    [Fact]
    public void ScrollUnitsDefaultToLines()
    {
        using var world = World.Create();
        InputState state = world.ReadInput();

        Assert.Equal(ScrollUnit.Lines, state.ScrollUnit);
    }
    /// <summary>
    /// A world with no keyboard has nothing typed, and says so rather than failing.
    /// </summary>
    /// <remarks>
    /// The interesting half of the text stream is the ordering and the filtering, and both live in
    /// the engine where they can be tested against synthesised key messages. What is checked here
    /// is the crossing: an empty answer comes back as an empty span rather than as a null pointer
    /// somebody has to guard.
    /// </remarks>
    [Fact]
    public void AWorldWithNoKeyboardHasNothingTyped()
    {
        using World world = World.Create();

        Assert.True(world.ReadText().IsEmpty);
    }

    /// <summary>
    /// Reading twice is safe, and the second read is empty rather than a repeat.
    /// </summary>
    /// <remarks>
    /// The property the whole mechanism exists for: the engine keeps a position rather than a
    /// buffer. A per-frame buffer read twice would insert everything twice, and a frame loop that
    /// reads it once plus a panel that reads it again is not a strange thing to write.
    /// </remarks>
    [Fact]
    public void ReadingTypedTextTwiceDoesNotRepeatIt()
    {
        using World world = World.Create();

        Assert.True(world.ReadText().IsEmpty);
        Assert.True(world.ReadText().IsEmpty);
    }

    /// <summary>
    /// A world with no window has nothing dragged onto it, and says so with an empty list, the same
    /// one every time rather than a new one each frame.
    /// </summary>
    /// <remarks>
    /// The order, the paths and what is left out are the engine's, tested against Bevy's own
    /// messages there, and the crossing with them is tested at the boundary. This is the empty case
    /// as C# sees it, which is every frame of an editor but the one a file arrives in.
    /// </remarks>
    [Fact]
    public void AWorldWithNoWindowHasNothingDropped()
    {
        using World world = World.Create();

        IReadOnlyList<FileDrop> first = world.ReadFileDrops();

        Assert.Empty(first);
        Assert.Same(first, world.ReadFileDrops());
    }

    /// <summary>An entry is laid out as the engine's is: four numbers, sixteen bytes.</summary>
    [Fact]
    public void AFileDropIsTheSizeTheEngineWrites()
    {
        Assert.Equal(16, System.Runtime.CompilerServices.Unsafe.SizeOf<Abyss.Native.NativeFileDrop>());
        Assert.Equal([0u, 1u, 2u], [(uint)FileDropKind.Hovered, (uint)FileDropKind.Dropped, (uint)FileDropKind.Canceled]);
    }

    /// <summary>
    /// The engine's entries read as C# values: each kind as it is numbered, each path the UTF-8
    /// its entry points at in the block, and a cancel's empty.
    /// </summary>
    [Fact]
    public void TheEnginesEntriesAreReadWithTheirPaths()
    {
        byte[] paths = System.Text.Encoding.UTF8.GetBytes("C:/art/tile.png/home/анна/rock.png");
        Abyss.Native.NativeFileDrop[] drops =
        [
            new() { Kind = 0, PathStart = 0, PathLength = 15 },
            new() { Kind = 2 },
            new() { Kind = 1, PathStart = 15, PathLength = (uint)(paths.Length - 15) },
        ];

        Assert.Equal(
            [
                new FileDrop(FileDropKind.Hovered, "C:/art/tile.png"),
                new FileDrop(FileDropKind.Canceled, string.Empty),
                new FileDrop(FileDropKind.Dropped, "/home/анна/rock.png"),
            ],
            World.DecodeFileDrops(drops, paths));
    }
}
