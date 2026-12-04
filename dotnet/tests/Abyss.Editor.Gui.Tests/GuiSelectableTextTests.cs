using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// Text picked out in part with the mouse and copied, as the message under the Logs panel's list
/// is; see <see cref="SelectableText"/>.
/// </summary>
/// <remarks>
/// The layout and the rules for words and lines on their own first, measured with characters of a
/// width chosen for the test; then the whole of it in a window, at the editor's size and with its
/// fonts, where what is drawn is found by the glyphs the library drew.
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed class GuiSelectableTextTests
{
    /// <summary>A log line's message: a headline, and a line of a stack trace under it. No capital C or S, which the menu's items are found by.</summary>
    private const string Said = "the key is gone\n   at Door.Open() in Door.cs:line 12";

    private static readonly Vector2 Corner = new(100f, 100f);

    private static string Fonts => Path.Combine(AppContext.BaseDirectory, "assets", "fonts");

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    private static GuiRuntime Start(World world, OwnClipboard? clipboard = null) =>
        GuiRuntime.Create(world, new GuiOptions
        {
            FontPath = Path.Combine(Fonts, "Roboto", "Roboto-VariableFont_wdth,wght.ttf"),
            IconFontPath = Path.Combine(Fonts, "Phosphor", "Phosphor-Fill.ttf"),
            FontSize = 15f,
            Clipboard = clipboard ?? new OwnClipboard(),
        });

    /// <summary>Each character as wide as the next, but a carriage return, which is nothing.</summary>
    private static float Unit(string text, int at) => text[at] == '\r' ? 0f : 1f;

    // -------------------------------------------------------------------------------------------
    // The layout and the rules, on their own
    // -------------------------------------------------------------------------------------------

    /// <summary>
    /// A line is wrapped after the spaces before the word that would not fit, and inside a word too
    /// long for a line; a line break starts a line, an empty one too; spaces at a line's end stay on
    /// it, past its width; and what moves the pen nowhere never makes a line too long.
    /// </summary>
    [Fact]
    public void TextIsWrappedAfterTheSpacesBeforeTheWordThatDoesNotFit()
    {
        Assert.Equal(
            [new TextLine(0, 8), new TextLine(8, 13), new TextLine(14, 14), new TextLine(15, 19)],
            SelectableText.Wrap("one two three\n\nfour", 7f, Unit));

        Assert.Equal([new TextLine(0, 4), new TextLine(4, 8), new TextLine(8, 10)], SelectableText.Wrap("abcdefghij", 4f, Unit));
        Assert.Equal([new TextLine(0, 1), new TextLine(1, 2)], SelectableText.Wrap("ab", 0.5f, Unit));
        Assert.Equal([new TextLine(0, 6), new TextLine(6, 8)], SelectableText.Wrap("ab    cd", 2f, Unit));
        Assert.Equal([new TextLine(0, 3), new TextLine(4, 6)], SelectableText.Wrap("ab\r\ncd", 2f, Unit));
        Assert.Equal([new TextLine(0, 0)], SelectableText.Wrap(string.Empty, 10f, Unit));

        // A tab is a space a line wraps after, as the library's own wrapping has it.
        Assert.Equal([new TextLine(0, 2), new TextLine(2, 4)], SelectableText.Wrap("a\tbc", 3f, Unit));
    }

    /// <summary>
    /// The pointer finds the gap nearest it, before the first character whose middle it is short of,
    /// and the character it is over; past a line's end, its end and its last character. The second
    /// of a pair of surrogates, which moves the pen nowhere, is never a gap of its own.
    /// </summary>
    [Fact]
    public void ThePointerFindsTheNearestGapAndTheCharacterUnderIt()
    {
        static float Ten(string text, int at) => char.IsLowSurrogate(text[at]) ? 0f : 10f;
        var hello = new TextLine(0, 5);

        Assert.Equal(0, SelectableText.Nearest("hello", hello, -3f, Ten));
        Assert.Equal(1, SelectableText.Nearest("hello", hello, 14f, Ten));
        Assert.Equal(2, SelectableText.Nearest("hello", hello, 15f, Ten));
        Assert.Equal(5, SelectableText.Nearest("hello", hello, 100f, Ten));

        Assert.Equal(0, SelectableText.Under("hello", hello, -3f, Ten));
        Assert.Equal(1, SelectableText.Under("hello", hello, 19f, Ten));
        Assert.Equal(2, SelectableText.Under("hello", hello, 20f, Ten));
        Assert.Equal(4, SelectableText.Under("hello", hello, 100f, Ten));
        Assert.Equal(3, SelectableText.Under("ab\n\ncd", new TextLine(3, 3), 50f, Ten));

        const string smile = "a\uD83D\uDE00b";
        var line = new TextLine(0, 4);
        Assert.Equal(1, SelectableText.Nearest(smile, line, 14f, Ten));
        Assert.Equal(3, SelectableText.Nearest(smile, line, 16f, Ten));
        Assert.Equal(1, SelectableText.Under(smile, line, 19f, Ten));
        Assert.Equal(3, SelectableText.Under(smile, line, 21f, Ten));
        Assert.Equal(15f, SelectableText.Measure(smile, 1, 3, (text, at) => at == 1 ? 15f : Ten(text, at)));
    }

    /// <summary>
    /// A double click's word is a run of one kind: letters, digits and apostrophes; other marks; or
    /// spaces. A line break is a word of nothing. A triple click's line is what is between two line
    /// breaks, without them.
    /// </summary>
    [Fact]
    public void AWordIsARunOfOneKindAndALineIsBetweenBreaks()
    {
        const string said = "bevy_render::batching don't  x\nnext";

        Assert.Equal((0, 4), SelectableText.WordAt(said, 1));
        Assert.Equal((4, 5), SelectableText.WordAt(said, 4));
        Assert.Equal((5, 11), SelectableText.WordAt(said, 5));
        Assert.Equal((11, 13), SelectableText.WordAt(said, 12));
        Assert.Equal((22, 27), SelectableText.WordAt(said, 24));
        Assert.Equal((27, 29), SelectableText.WordAt(said, 28));
        Assert.Equal((30, 30), SelectableText.WordAt(said, 30));
        Assert.Equal((31, 35), SelectableText.WordAt(said, 99));
        Assert.Equal((0, 0), SelectableText.WordAt(string.Empty, 0));

        Assert.Equal((0, 30), SelectableText.LineAt(said, 5));
        Assert.Equal((0, 30), SelectableText.LineAt(said, 30));
        Assert.Equal((31, 35), SelectableText.LineAt(said, 33));
        Assert.Equal((31, 35), SelectableText.LineAt(said, 35));
        Assert.Equal((0, 0), SelectableText.LineAt(string.Empty, 0));
    }

    /// <summary>
    /// A drag after a double click goes on by whole words, and after a triple click by whole lines,
    /// keeping what was picked first: back to the start of the word or line the gap is in, on to the
    /// end of the word before the gap, or of the line the gap is in.
    /// </summary>
    [Fact]
    public void ADragAfterADoubleClickGoesOnByWholeWords()
    {
        const string said = "alpha beta gamma";
        (int, int) beta = (6, 10);

        Assert.Equal((6, 16), SelectableText.Extend(said, true, beta, 13));
        Assert.Equal((10, 0), SelectableText.Extend(said, true, beta, 2));
        Assert.Equal((6, 10), SelectableText.Extend(said, true, beta, 8));
        Assert.Equal((6, 11), SelectableText.Extend(said, true, beta, 11));

        const string lines = "a\nbb\nccc";
        Assert.Equal((2, 8), SelectableText.Extend(lines, false, (2, 4), 7));
        Assert.Equal((2, 8), SelectableText.Extend(lines, false, (2, 4), 5));
        Assert.Equal((4, 0), SelectableText.Extend(lines, false, (2, 4), 1));
    }

    // -------------------------------------------------------------------------------------------
    // In a window
    // -------------------------------------------------------------------------------------------

    /// <summary>One frame of a window holding the text; says how far the window is scrolled.</summary>
    private static float Frame(GuiRuntime gui, SelectableText text, string said, in InputState input, KeyEvent[]? keys = null, float width = 400f)
    {
        gui.BeginFrame(1f / 60f, 1280f, 720f, input, default, keys ?? []);

        ImGui.SetNextWindowPos(Corner);
        ImGui.SetNextWindowSize(new Vector2(width, 200f));
        ImGui.Begin("Said", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        text.Draw("##said", said);
        float scrolled = ImGui.GetScrollY();
        ImGui.End();

        gui.EndFrame();
        return scrolled;
    }

    /// <summary>Frames with nothing happening, long enough that no click before them counts with one after.</summary>
    private static void Rest(GuiRuntime gui, SelectableText text, string said = Said, Vector2? at = null)
    {
        Vector2 pointer = at ?? new Vector2(1000f, 600f);
        for (int frame = 0; frame < 30; frame++)
        {
            Frame(gui, text, said, GuiInputProbe.At(pointer.X, pointer.Y));
        }
    }

    /// <summary>Presses at one point and lets go at another, a few pixels a frame between, with keys held through it.</summary>
    private static void Drag(GuiRuntime gui, SelectableText text, Vector2 from, Vector2 to, string said = Said, params Key[] held)
    {
        Frame(gui, text, said, GuiInputProbe.Held(GuiInputProbe.At(from.X, from.Y), held), [.. held.Select(key => new KeyEvent(key, true))]);
        Frame(gui, text, said, GuiInputProbe.Held(GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), held));

        const int Steps = 8;
        for (int step = 1; step <= Steps; step++)
        {
            Vector2 at = Vector2.Lerp(from, to, step / (float)Steps);
            Frame(gui, text, said, GuiInputProbe.Held(GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None), held));
        }

        Frame(gui, text, said, GuiInputProbe.Held(GuiInputProbe.At(to.X, to.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left), held));
        Frame(gui, text, said, GuiInputProbe.At(to.X, to.Y), [.. held.Select(key => new KeyEvent(key, false))]);
    }

    /// <summary>A click at a point, with keys held through it.</summary>
    private static void Click(GuiRuntime gui, SelectableText text, Vector2 at, params Key[] held) => Drag(gui, text, at, at, Said, held);

    /// <summary>Clicks one after another at a point, quickly enough to count as one double or triple click.</summary>
    private static void Clicks(GuiRuntime gui, SelectableText text, Vector2 at, int count)
    {
        Frame(gui, text, Said, GuiInputProbe.At(at.X, at.Y));
        for (int click = 0; click < count; click++)
        {
            Frame(gui, text, Said, GuiInputProbe.At(at.X, at.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
            Frame(gui, text, Said, GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        }
    }

    /// <summary>A chord pressed and let go, and a frame after it.</summary>
    private static void Keys(GuiRuntime gui, SelectableText text, params Key[] keys)
    {
        KeyEvent[] chord = [.. keys.Select(key => new KeyEvent(key, true)), .. keys.Reverse().Select(key => new KeyEvent(key, false))];
        Frame(gui, text, Said, GuiInputProbe.At(1000f, 600f), chord);
        Frame(gui, text, Said, GuiInputProbe.At(1000f, 600f));
    }

    /// <summary>Just inside the character after a gap, which a press there takes as the gap.</summary>
    private static Vector2 Before(SelectableText text, int index) => text.PointOf(index) + new Vector2(1f, 0f);

    /// <summary>Just inside the character before a gap, which a press there takes as the gap.</summary>
    private static Vector2 After(SelectableText text, int index) => text.PointOf(index) - new Vector2(1f, 0f);

    /// <summary>Where the pen was when a character was drawn, and the top of its line: one for each time it was drawn.</summary>
    private static List<Vector2> Pens(char character)
    {
        AtlasGlyph glyph = AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], character)!.Value;
        return [.. glyph.Places().Select(place => place.TopLeft - new Vector2(glyph.X0, glyph.Y0))];
    }

    /// <summary>
    /// Each character is drawn where the pointer finds it: a tab four spaces on, a carriage return
    /// nowhere, a pair of surrogates as the one replacement character the library draws for it, and
    /// each line a line's height under the last.
    /// </summary>
    [Fact]
    public void EachCharacterIsDrawnWhereThePointerFindsIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var text = new SelectableText();

        const string said = "a\tb\re\nc\uD83D\uDE00d";
        Rest(gui, text, said);

        float line = ImGui.GetFontSize();
        foreach ((char character, int index) in new[] { ('a', 0), ('b', 2), ('e', 4), ('c', 6), ('d', 9) })
        {
            Vector2 pen = Assert.Single(Pens(character));
            Vector2 found = text.PointOf(index) - new Vector2(0f, line / 2f);
            Assert.True(Vector2.Distance(pen, found) < 0.01f, $"'{character}' is drawn at {pen} and found at {found}");
        }

        ImFontBakedPtr face = ImGui.GetIO().Fonts.Fonts[0].GetFontBaked(line);
        Assert.Equal(face.GetCharAdvance(' ') * 4f, face.GetCharAdvance('\t'));
        Assert.Equal(text.PointOf(1).X + face.GetCharAdvance('\t'), text.PointOf(2).X, 3);
        Assert.Equal(text.PointOf(7).X + face.GetCharAdvance('\uFFFD'), text.PointOf(9).X, 3);
    }

    /// <summary>
    /// A line is wrapped again when its window narrows: too long for it, it is wrapped, no glyph
    /// past the window's room, and a word on a later line is drawn where the pointer finds it there.
    /// </summary>
    [Fact]
    public void ALongLineIsWrappedWhereItIsFound()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var text = new SelectableText();

        const float Width = 110f;
        const string said = "quick brown fox jumps over";
        for (int frame = 0; frame < 3; frame++)
        {
            Frame(gui, text, said, GuiInputProbe.At(1000f, 600f));
        }

        Assert.Equal(Assert.Single(Pens('q')).Y, Assert.Single(Pens('j')).Y);

        for (int frame = 0; frame < 3; frame++)
        {
            Frame(gui, text, said, GuiInputProbe.At(1000f, 600f), width: Width);
        }

        float line = ImGui.GetFontSize();
        Vector2 q = Assert.Single(Pens('q'));
        Vector2 j = Assert.Single(Pens('j'));
        Assert.True(j.Y >= q.Y + line, $"jumps is on the line of quick, at {j.Y} and {q.Y}");
        Assert.True(Vector2.Distance(j, text.PointOf(said.IndexOf('j')) - new Vector2(0f, line / 2f)) < 0.01f, "jumps is not where it is found");

        float room = Corner.X + Width - ImGui.GetStyle().WindowPadding.X;
        foreach (char character in said.Where(character => character != ' ').Distinct())
        {
            AtlasGlyph glyph = AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], character)!.Value;
            Assert.All(glyph.Places(), place => Assert.True(place.BottomRight.X <= room + 0.5f, $"'{character}' reaches {place.BottomRight.X}, past {room}"));
        }
    }

    /// <summary>
    /// A drag picks what it passes over, from the gap it started at to the gap it is at, and over a
    /// line break too, which shows past its line's end; Ctrl+C copies what is picked; and the pointer
    /// over it is the text cursor.
    /// </summary>
    [Fact]
    public void ADragPicksWhatItPassesOverAndControlCCopiesIt()
    {
        using World world = Painting();
        var clipboard = new OwnClipboard();
        using GuiRuntime gui = Start(world, clipboard);
        var text = new SelectableText();
        Rest(gui, text);

        Frame(gui, text, Said, GuiInputProbe.At(Before(text, 4).X, Before(text, 4).Y));
        Assert.Equal(ImGuiMouseCursor.TextInput, ImGui.GetMouseCursor());

        Drag(gui, text, Before(text, 4), After(text, 7));
        Assert.Equal((4, 7), text.Selection);
        Assert.Equal("key", text.Selected);
        Assert.True(text.HasKeyboard);

        Keys(gui, text, GuiInputProbe.Shortcut, Key.C);
        Assert.Equal("key", clipboard.Text);

        // From "gone" on the first line to "at" on the second, the break between them with them.
        Rest(gui, text);
        Drag(gui, text, Before(text, 11), After(text, 21));
        Assert.Equal("gone\n   at", text.Selected);

        uint picked = ImGui.GetColorU32(ImGuiCol.TextSelectedBg);
        float line = ImGui.GetFontSize();
        (float left, float right) first = Extent(picked, text.PointOf(11).Y - (line / 2f));
        (float left, float right) second = Extent(picked, text.PointOf(21).Y + (line / 2f));
        Assert.Equal(text.PointOf(11).X, first.left, 3);
        Assert.True(first.right > text.PointOf(15).X + 1f, $"the line break is not shown picked: {first.right} against {text.PointOf(15).X}");
        Assert.Equal(text.PointOf(16).X, second.left, 3);
        Assert.Equal(text.PointOf(21).X, second.right, 3);
        Assert.True(text.PointOf(21).Y - text.PointOf(11).Y >= line - 0.01f);
    }

    /// <summary>
    /// How far across the last frame's fill in <paramref name="color"/> reaches at a height: the top
    /// of the first line picked, or the bottom of the last, since one line ends where the next starts.
    /// </summary>
    /// <remarks>
    /// A fill whose edge is between pixels is drawn with it softened: its own vertices half a pixel in
    /// from the edge, and transparent ones half a pixel out (imgui_draw.cpp:1342-1343 at
    /// v1.93.1-docking), so the edge is midway between the two; on a pixel's edge, its own vertices
    /// are the edge.
    /// </remarks>
    private static (float Left, float Right) Extent(uint color, float y)
    {
        (float Left, float Right) inside = (float.MaxValue, float.MinValue);
        (float Left, float Right) outside = (float.MaxValue, float.MinValue);
        uint transparent = color & 0x00FFFFFFu;
        ImDrawDataPtr data = ImGui.GetDrawData();

        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                Vector2 at = vertices[vertex].pos;
                if (MathF.Abs(at.Y - y) > 0.51f)
                {
                    continue;
                }

                if (vertices[vertex].col == color)
                {
                    inside = (MathF.Min(inside.Left, at.X), MathF.Max(inside.Right, at.X));
                }
                else if (vertices[vertex].col == transparent)
                {
                    outside = (MathF.Min(outside.Left, at.X), MathF.Max(outside.Right, at.X));
                }
            }
        }

        return outside.Left == float.MaxValue ? inside : ((inside.Left + outside.Left) / 2f, (inside.Right + outside.Right) / 2f);
    }

    /// <summary>
    /// A double click picks the word under the pointer and a triple click its line; a drag after a
    /// double click goes on by whole words.
    /// </summary>
    [Fact]
    public void ADoubleClickPicksAWordAndATripleClickItsLine()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var text = new SelectableText();
        Rest(gui, text);

        // Over the first o of the first Door: the character under the pointer, not the gap nearest it.
        Vector2 door = After(text, 24);
        Clicks(gui, text, door, 2);
        Assert.Equal("Door", text.Selected);

        Rest(gui, text);
        Clicks(gui, text, door, 3);
        Assert.Equal("   at Door.Open() in Door.cs:line 12", text.Selected);

        // Two presses, the second held and dragged into Open.
        Rest(gui, text);
        Clicks(gui, text, door, 1);
        Frame(gui, text, Said, GuiInputProbe.At(door.X, door.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Vector2 open = Before(text, 29);
        Frame(gui, text, Said, GuiInputProbe.At(open.X, open.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Frame(gui, text, Said, GuiInputProbe.At(open.X, open.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Assert.Equal("Door.Open", text.Selected);
    }

    /// <summary>
    /// A click with Shift held goes on from where the last press started, while the text has the
    /// keys; without them it is a click like any other.
    /// </summary>
    [Fact]
    public void AShiftClickGoesOnFromThePress()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var text = new SelectableText();
        Rest(gui, text);

        Click(gui, text, Before(text, 4));
        Rest(gui, text);
        Click(gui, text, Before(text, 10), Key.ShiftLeft);
        Assert.Equal("key is", text.Selected);

        // A click away lets go, and the keys with it: a click with Shift then starts afresh.
        Click(gui, text, new Vector2(1000f, 600f));
        Click(gui, text, Before(text, 10), Key.ShiftLeft);
        Assert.Equal((10, 10), text.Selection);
    }

    /// <summary>
    /// Ctrl+A picks all of it while it has the keys; a click anywhere else lets go of what is picked
    /// and of the keys, after which Ctrl+A and Ctrl+C do nothing.
    /// </summary>
    [Fact]
    public void ControlAPicksAllAndAClickElsewhereLetsGo()
    {
        using World world = Painting();
        var clipboard = new OwnClipboard();
        using GuiRuntime gui = Start(world, clipboard);
        var text = new SelectableText();
        Rest(gui, text);

        Keys(gui, text, GuiInputProbe.Shortcut, Key.A);
        Assert.False(text.HasSelection);

        Click(gui, text, Before(text, 4));
        Keys(gui, text, GuiInputProbe.Shortcut, Key.A);
        Assert.Equal(Said, text.Selected);

        Click(gui, text, new Vector2(1000f, 600f));
        Assert.False(text.HasSelection);
        Assert.False(text.HasKeyboard);

        Keys(gui, text, GuiInputProbe.Shortcut, Key.A);
        Keys(gui, text, GuiInputProbe.Shortcut, Key.C);
        Assert.False(text.HasSelection);
        Assert.Null(clipboard.Text);

        // A right-click away lets go too.
        Click(gui, text, Before(text, 4));
        Keys(gui, text, GuiInputProbe.Shortcut, Key.A);
        RightClick(gui, text, new Vector2(1000f, 600f));
        Assert.False(text.HasSelection);
    }

    /// <summary>A right-click with nothing pressed before it, and frames after it for its menu to open.</summary>
    private static void RightClick(GuiRuntime gui, SelectableText text, Vector2 at)
    {
        Frame(gui, text, Said, GuiInputProbe.At(at.X, at.Y));
        Frame(gui, text, Said, GuiInputProbe.At(at.X, at.Y, MouseButtons.Right, MouseButtons.Right, MouseButtons.None));
        Frame(gui, text, Said, GuiInputProbe.At(at.X, at.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Right));
        Frame(gui, text, Said, GuiInputProbe.At(at.X, at.Y));
        Frame(gui, text, Said, GuiInputProbe.At(at.X, at.Y));
    }

    /// <summary>
    /// Where the last frame drew the first of a character, of those highest up the leftmost, and in
    /// what color.
    /// </summary>
    private static (Vector2 Middle, uint Color) Glyph(char character)
    {
        AtlasGlyph glyph = AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], character)!.Value;
        List<(Vector2 TopLeft, Vector2 BottomRight)> places = glyph.Places();
        List<uint> colors = glyph.Drawings();
        Assert.NotEmpty(places);
        float top = places.Min(place => place.TopLeft.Y);
        int first = Enumerable.Range(0, places.Count).Where(at => places[at].TopLeft.Y == top).MinBy(at => places[at].TopLeft.X);
        return ((places[first].TopLeft + places[first].BottomRight) / 2f, colors[first]);
    }

    /// <summary>
    /// A right-click opens Copy and Select All: Copy is grayed and does nothing while nothing is
    /// picked; Select All picks all of it and gives it the keys, so Ctrl+C copies it; and the
    /// right-click leaves what is picked as it was, Copy then copying it.
    /// </summary>
    [Fact]
    public void TheMenuCopiesAndPicksAll()
    {
        using World world = Painting();
        var clipboard = new OwnClipboard();
        using GuiRuntime gui = Start(world, clipboard);
        var text = new SelectableText();
        Rest(gui, text);

        RightClick(gui, text, Before(text, 4));
        Assert.Equal(ImGui.GetColorU32(ImGuiCol.Text, ImGui.GetStyle().DisabledAlpha), Glyph('C').Color);
        Click(gui, text, Glyph('C').Middle);
        Assert.Null(clipboard.Text);

        RightClick(gui, text, Before(text, 4));
        Click(gui, text, Glyph('S').Middle);
        Assert.Equal(Said, text.Selected);

        Keys(gui, text, GuiInputProbe.Shortcut, Key.C);
        Assert.Equal(Said, clipboard.Text);

        clipboard.Text = null;
        Rest(gui, text, Said, Before(text, 4));
        RightClick(gui, text, Before(text, 4));
        Assert.Equal(Said, text.Selected);
        Assert.Equal(ImGui.GetColorU32(ImGuiCol.Text), Glyph('C').Color);
        Click(gui, text, Glyph('C').Middle);
        Assert.Equal(Said, clipboard.Text);
    }

    /// <summary>
    /// A drag held below the window scrolls it, and goes on picking the lines that come into view.
    /// </summary>
    [Fact]
    public void ADragBelowTheWindowScrollsIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var text = new SelectableText();

        string said = string.Join('\n', Enumerable.Range(1, 40).Select(n => $"line {n}"));
        Rest(gui, text, said);

        Vector2 from = text.PointOf(0) + new Vector2(1f, 0f);
        Vector2 below = new(from.X, Corner.Y + 200f + 30f);
        Frame(gui, text, said, GuiInputProbe.At(from.X, from.Y));
        Frame(gui, text, said, GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));

        float scrolled = 0f;
        for (int frame = 0; frame < 60; frame++)
        {
            scrolled = Frame(gui, text, said, GuiInputProbe.At(below.X, below.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Assert.True(scrolled > 100f, $"scrolled {scrolled}");
        Assert.True(text.Selection.End > said.IndexOf("line 25", StringComparison.Ordinal), $"picked to {text.Selection.End}");
    }

    /// <summary>Another text, or the same after a frame it was not drawn in, starts with nothing picked.</summary>
    [Fact]
    public void AnotherTextStartsWithNothingPicked()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var text = new SelectableText();
        Rest(gui, text);

        Drag(gui, text, Before(text, 4), After(text, 7));
        Assert.Equal("key", text.Selected);

        Frame(gui, text, "something else", GuiInputProbe.At(1000f, 600f));
        Assert.False(text.HasSelection);
        Assert.False(text.HasKeyboard);

        Rest(gui, text);
        Drag(gui, text, Before(text, 4), After(text, 7));
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        gui.EndFrame();
        Frame(gui, text, Said, GuiInputProbe.At(1000f, 600f));
        Assert.False(text.HasSelection);

        // The same words in another string are the same text.
        Drag(gui, text, Before(text, 4), After(text, 7));
        Frame(gui, text, new string(Said.AsSpan()), GuiInputProbe.At(1000f, 600f));
        Assert.Equal("key", text.Selected);
    }
}
