using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Text wrapped to the width it has, part of which can be picked out with the mouse and copied: the
/// whole message under the Logs panel's list.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read, and not typed into.</b> A double click picks a word and a triple click its line, and a
/// drag after either goes on by whole words or lines. A word is a run of letters, digits and
/// apostrophes, or of other marks, or of spaces, and a line is what is between two line breaks,
/// without them.
/// </para>
/// <para>
/// <b>A right-click's menu</b> of Copy, offered when something is picked, and Select All.
/// </para>
/// <para>
/// <b>Dear ImGui 1.91.6 has nothing that does this.</b> Its text cannot be picked, and its field
/// that can be read and not typed into does not wrap. So the text is laid out here a line at a
/// time and drawn a line at a time, measured by the advances the library draws with: the pen starts
/// on a whole pixel, a carriage return moves it nowhere, and every other character moves it by its
/// glyph's advance (Dear ImGui at <c>v1.91.6-docking</c>, <c>imgui_draw.cpp:4096</c>,
/// <c>:4193-4194</c> and <c>:4197-4201</c>). Where the pointer is and what is drawn there agree to
/// the pixel.
/// </para>
/// <para>
/// <b>It has the keyboard from a click on it until a click anywhere else</b>, which also lets go of
/// what was picked. While it has it, Ctrl+A picks all of it and Ctrl+C copies what is picked.
/// </para>
/// </remarks>
public sealed class SelectableText
{
    /// <summary>What the right-click menu is called, within the item.</summary>
    private const string MenuId = "##text-menu";

    private string _text = string.Empty;
    private int _anchor;
    private int _caret;
    private Snap _snap;
    private (int Start, int End) _first;
    private bool _keyboard;
    private int _drawnFrame = -2;

    // The layout, kept while the text, the width and the font stay as they are.
    private List<TextLine> _lines = [new TextLine(0, 0)];
    private string[] _lineTexts = [string.Empty];
    private string? _laidText;
    private float _laidWidth;
    private float _laidSize;
    private IntPtr _laidFont;

    // Where the last frame drew it, and how big, for the pointer and for PointOf.
    private Vector2 _origin;
    private float _lineHeight = 1f;
    private ImFontPtr _font;
    private float _scale = 1f;

    /// <summary>What a double or a triple click picked first, which a drag goes on from by the same.</summary>
    private enum Snap
    {
        None,
        Words,
        Lines,
    }

    /// <summary>What is picked, from its first character up to but not including its last.</summary>
    public (int Start, int End) Selection => (Math.Min(_anchor, _caret), Math.Max(_anchor, _caret));

    /// <summary>The characters picked, or nothing.</summary>
    public string Selected
    {
        get
        {
            (int start, int end) = Selection;
            return _text[start..end];
        }
    }

    /// <summary>Whether anything is picked.</summary>
    public bool HasSelection => _anchor != _caret;

    /// <summary>Whether the keys are its: it was clicked last.</summary>
    public bool HasKeyboard => _keyboard;

    /// <summary>
    /// Where the last frame drew the gap before the character at <paramref name="index"/>, on the
    /// screen: halfway down its line. The end of the text is after its last character.
    /// </summary>
    public Vector2 PointOf(int index)
    {
        index = Math.Clamp(index, 0, _text.Length);
        int row = 0;
        for (int at = 1; at < _lines.Count && _lines[at].Start <= index; at++)
        {
            row = at;
        }

        float across = Measure(_text, _lines[row].Start, index, Advance);
        return _origin + new Vector2(across, (row * _lineHeight) + (_lineHeight / 2f));
    }

    /// <summary>
    /// Draws <paramref name="text"/> from the cursor, as wide as the room there is and at least as
    /// tall, and does what the mouse and the keys ask of it.
    /// </summary>
    /// <param name="id">What tells it from the others in its window; not shown.</param>
    /// <param name="text">What it says.</param>
    public void Draw(string id, string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(text);

        // Another text, or this one again after a frame without it, starts with nothing picked.
        int frame = ImGui.GetFrameCount();
        if (!string.Equals(text, _text, StringComparison.Ordinal) || _drawnFrame != frame - 1)
        {
            _text = text;
            Forget();
            GuiRuntime.Want(text);
        }

        _drawnFrame = frame;

        _font = ImGui.GetFont();
        float size = ImGui.GetFontSize();
        _scale = size / _font.FontSize;
        _lineHeight = size;

        Vector2 room = ImGui.GetContentRegionAvail();
        LayOut(MathF.Max(1f, room.X), size);

        Vector2 corner = ImGui.GetCursorScreenPos();
        _origin = new Vector2(MathF.Floor(corner.X), MathF.Floor(corner.Y));

        ImGui.InvisibleButton(id, new Vector2(MathF.Max(1f, room.X), MathF.Max(1f, MathF.Max(room.Y, _lines.Count * _lineHeight))));
        Mouse();
        Keys();
        Menu();
        Paint();
    }

    /// <summary>Picks all of it.</summary>
    public void SelectAll()
    {
        _anchor = 0;
        _caret = _text.Length;
        _snap = Snap.None;
    }

    /// <summary>Puts what is picked on the clipboard, if anything is.</summary>
    public void Copy()
    {
        if (HasSelection)
        {
            ImGui.SetClipboardText(Selected);
        }
    }

    /// <summary>Nothing picked, and the keys not its.</summary>
    private void Forget()
    {
        _anchor = _caret = 0;
        _snap = Snap.None;
        _keyboard = false;
    }

    /// <summary>A press picks a place, a word or a line, and a drag goes on from there; a click elsewhere lets go.</summary>
    private void Mouse()
    {
        bool hovered = ImGui.IsItemHovered();
        bool active = ImGui.IsItemActive();
        if (hovered || active)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.TextInput);
        }

        ImGuiIOPtr io = ImGui.GetIO();
        Vector2 at = io.MousePos - _origin;

        if (ImGui.IsItemActivated())
        {
            int gap = GapAt(at);
            int under = CharacterAt(at);

            switch (ImGui.GetMouseClickedCount(ImGuiMouseButton.Left))
            {
                case 2:
                    Pick(Snap.Words, WordAt(_text, under));
                    break;
                case 3:
                    Pick(Snap.Lines, LineAt(_text, under));
                    break;
                default:
                    // Shift goes on from where the last press started, while it still has the keys.
                    if (!(io.KeyShift && _keyboard))
                    {
                        _anchor = gap;
                    }

                    _caret = gap;
                    _snap = Snap.None;
                    break;
            }

            _keyboard = true;
        }
        else if (active)
        {
            int gap = GapAt(at);
            if (_snap == Snap.None)
            {
                _caret = gap;
            }
            else
            {
                (_anchor, _caret) = Extend(_text, _snap == Snap.Words, _first, gap);
            }

            ScrollWhileOutside(io);
        }
        else if (!hovered && !ImGui.IsPopupOpen(MenuId)
            && (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right)))
        {
            _caret = _anchor;
            _keyboard = false;
        }
    }

    /// <summary>A word or a line picked whole, and kept picked while a drag goes on from it.</summary>
    private void Pick(Snap snap, (int Start, int End) first)
    {
        _snap = snap;
        _first = first;
        (_anchor, _caret) = first;
    }

    /// <summary>While the button is held with the pointer above or below the window, the window scrolls that way.</summary>
    /// <remarks>Faster the further out the pointer is, as a text field scrolls under a drag.</remarks>
    private static void ScrollWhileOutside(ImGuiIOPtr io)
    {
        float top = ImGui.GetWindowPos().Y;
        float bottom = top + ImGui.GetWindowHeight();
        float past = io.MousePos.Y < top ? io.MousePos.Y - top : io.MousePos.Y > bottom ? io.MousePos.Y - bottom : 0f;

        if (past != 0f)
        {
            float scroll = ImGui.GetScrollY() + (past * MathF.Min(1f, io.DeltaTime * 20f));
            ImGui.SetScrollY(Math.Clamp(scroll, 0f, ImGui.GetScrollMaxY()));
        }
    }

    /// <summary>Ctrl+A and Ctrl+C, while it has the keys.</summary>
    private void Keys()
    {
        if (!_keyboard || ImGui.GetIO().WantTextInput)
        {
            return;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.A))
        {
            SelectAll();
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.C))
        {
            Copy();
        }
    }

    /// <summary>A right-click's menu: Copy, while something is picked, and Select All.</summary>
    private void Menu()
    {
        if (!ImGui.BeginPopupContextItem(MenuId))
        {
            return;
        }

        bool mac = OperatingSystem.IsMacOS();
        if (Menus.Item("Copy", Icons.Copy, mac ? "Cmd+C" : "Ctrl+C", enabled: HasSelection))
        {
            Copy();
        }

        if (Menus.Item("Select All", Icons.SelectionAll, mac ? "Cmd+A" : "Ctrl+A"))
        {
            SelectAll();
            _keyboard = true;
        }

        ImGui.EndPopup();
    }

    /// <summary>The lines on screen, and behind them what is picked of each, in the library's colors for a picked text.</summary>
    private void Paint()
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        float top = draw.GetClipRectMin().Y;
        float bottom = draw.GetClipRectMax().Y;
        int first = Math.Max(0, (int)MathF.Floor((top - _origin.Y) / _lineHeight));
        int last = Math.Min(_lines.Count - 1, (int)MathF.Floor((bottom - _origin.Y) / _lineHeight));

        (int from, int to) = Selection;
        uint picked = ImGui.GetColorU32(ImGuiCol.TextSelectedBg);
        uint color = ImGui.GetColorU32(ImGuiCol.Text);

        for (int row = first; row <= last; row++)
        {
            TextLine line = _lines[row];
            float y = _origin.Y + (row * _lineHeight);

            // A line break picked shows as a space after the line, so a picked empty line shows.
            int start = Math.Max(from, line.Start);
            int end = Math.Min(to, line.End);
            bool breakPicked = line.End < _text.Length && _text[line.End] == '\n' && from <= line.End && to > line.End;

            if (start < end || breakPicked)
            {
                float left = Measure(_text, line.Start, start, Advance);
                float right = Measure(_text, line.Start, Math.Max(start, end), Advance);
                if (breakPicked)
                {
                    right += _font.GetCharAdvance(' ') * _scale;
                }

                draw.AddRectFilled(new Vector2(_origin.X + left, y), new Vector2(_origin.X + right, y + _lineHeight), picked);
            }

            if (_lineTexts[row].Length > 0)
            {
                draw.AddText(_font, _lineHeight, new Vector2(_origin.X, y), color, _lineTexts[row]);
            }
        }
    }

    /// <summary>Wraps the text again if it, the width or the font has changed since it was last wrapped.</summary>
    private unsafe void LayOut(float width, float size)
    {
        if (ReferenceEquals(_laidText, _text) && _laidWidth == width && _laidSize == size && _laidFont == (IntPtr)_font.NativePtr)
        {
            return;
        }

        _lines = Wrap(_text, width, Advance);
        _lineTexts = [.. _lines.Select(line => _text[line.Start..line.End])];
        (_laidText, _laidWidth, _laidSize, _laidFont) = (_text, width, size, (IntPtr)_font.NativePtr);
    }

    /// <summary>The gap nearest the pointer, on the line it is level with, the first or the last if it is above or below them all.</summary>
    private int GapAt(Vector2 at)
    {
        TextLine line = _lines[Row(at.Y)];
        return Nearest(_text, line, at.X, Advance);
    }

    /// <summary>The character under the pointer, or the last of its line past the line's end.</summary>
    private int CharacterAt(Vector2 at)
    {
        TextLine line = _lines[Row(at.Y)];
        return Under(_text, line, at.X, Advance);
    }

    private int Row(float y) => Math.Clamp((int)MathF.Floor(y / _lineHeight), 0, _lines.Count - 1);

    /// <summary>How far the pen moves for the character at <paramref name="at"/>, as the library draws it.</summary>
    /// <remarks>
    /// A pair of surrogates is one character the library has no glyph for, past the sixteen bits it
    /// was built with, and draws as its replacement character (<c>imgui.cpp:2451</c> and
    /// <c>:2465</c>); the second of the pair moves nothing.
    /// </remarks>
    private float Advance(string text, int at)
    {
        char c = text[at];
        if (c == '\r' || (char.IsLowSurrogate(c) && at > 0 && char.IsHighSurrogate(text[at - 1])))
        {
            return 0f;
        }

        return _font.GetCharAdvance(char.IsSurrogate(c) ? '\uFFFD' : c) * _scale;
    }

    // -------------------------------------------------------------------------------------------
    // The layout and the picking, apart from the library, so they can be tried on their own
    // -------------------------------------------------------------------------------------------

    /// <summary>
    /// The text in lines no wider than <paramref name="width"/>: broken at each line break, and
    /// wrapped after the spaces before the word that would not fit, or inside a word too long for a
    /// line of its own. Spaces at the end of a line stay on it, past its width, where they show as
    /// nothing; a line break belongs to no line.
    /// </summary>
    internal static List<TextLine> Wrap(string text, float width, Func<string, int, float> advance)
    {
        var lines = new List<TextLine>();
        int start = 0;

        while (true)
        {
            int end = text.IndexOf('\n', start);
            if (end < 0)
            {
                end = text.Length;
            }

            WrapParagraph(text, start, end, width, advance, lines);
            if (end == text.Length)
            {
                return lines;
            }

            start = end + 1;
        }
    }

    private static void WrapParagraph(string text, int from, int to, float width, Func<string, int, float> advance, List<TextLine> lines)
    {
        int start = from;

        while (true)
        {
            float pen = 0f;
            int at = start;
            int wordStart = -1;

            for (; at < to; at++)
            {
                bool blank = IsBlank(text[at]);
                if (!blank)
                {
                    if (at > start && IsBlank(text[at - 1]))
                    {
                        wordStart = at;
                    }

                    if (at > start && pen + advance(text, at) > width)
                    {
                        break;
                    }
                }

                pen += advance(text, at);
            }

            if (at >= to)
            {
                lines.Add(new TextLine(start, to));
                return;
            }

            // Never between the halves of a pair of surrogates: the second moves the pen nowhere, so
            // it never overflows, and a word starts after a space.
            int end = wordStart > start ? wordStart : at;
            lines.Add(new TextLine(start, end));
            start = end;
        }
    }

    /// <summary>What a line wraps after: a space, a tab, or an ideographic space, as the library's own wrapping has it.</summary>
    private static bool IsBlank(char c) => c is ' ' or '\t' or '\u3000';

    /// <summary>How far along a line the gap before <paramref name="index"/> is.</summary>
    internal static float Measure(string text, int start, int index, Func<string, int, float> advance)
    {
        float pen = 0f;
        for (int at = start; at < index; at++)
        {
            pen += advance(text, at);
        }

        return pen;
    }

    /// <summary>The gap on a line nearest <paramref name="x"/>: before the first character whose middle is past it, or the line's end.</summary>
    internal static int Nearest(string text, TextLine line, float x, Func<string, int, float> advance)
    {
        float pen = 0f;
        for (int at = line.Start; at < line.End; at++)
        {
            float step = advance(text, at);
            if (step > 0f && x < pen + (step / 2f))
            {
                return at;
            }

            pen += step;
        }

        return line.End;
    }

    /// <summary>The character on a line under <paramref name="x"/>, or its last one past its end.</summary>
    internal static int Under(string text, TextLine line, float x, Func<string, int, float> advance)
    {
        float pen = 0f;
        for (int at = line.Start; at < line.End; at++)
        {
            float step = advance(text, at);
            if (step > 0f && x < pen + step)
            {
                return at;
            }

            pen += step;
        }

        return line.End > line.Start ? line.End - 1 : line.Start;
    }

    /// <summary>What kind of character a double click takes as one word with its neighbors.</summary>
    private enum Kind
    {
        LetterLike,
        Mark,
        Space,
        LineBreak,
    }

    private static Kind KindOf(char c) =>
        c == '\n' ? Kind.LineBreak
        : char.IsWhiteSpace(c) ? Kind.Space
        : char.IsLetterOrDigit(c) || c == '\'' ? Kind.LetterLike
        : Kind.Mark;

    /// <summary>
    /// The word the character at <paramref name="index"/> is in: it and its neighbors of its kind.
    /// A line break is a word of nothing, where it is.
    /// </summary>
    internal static (int Start, int End) WordAt(string text, int index)
    {
        if (text.Length == 0)
        {
            return (0, 0);
        }

        index = Math.Clamp(index, 0, text.Length - 1);
        Kind kind = KindOf(text[index]);
        if (kind == Kind.LineBreak)
        {
            return (index, index);
        }

        int start = index;
        while (start > 0 && KindOf(text[start - 1]) == kind)
        {
            start--;
        }

        int end = index + 1;
        while (end < text.Length && KindOf(text[end]) == kind)
        {
            end++;
        }

        return (start, end);
    }

    /// <summary>The line the character at <paramref name="index"/> is on, between line breaks, without them.</summary>
    internal static (int Start, int End) LineAt(string text, int index)
    {
        index = Math.Clamp(index, 0, text.Length);
        int start = index > 0 ? text.LastIndexOf('\n', index - 1) + 1 : 0;
        int end = index < text.Length ? text.IndexOf('\n', index) : -1;
        return (start, end < 0 ? text.Length : end);
    }

    /// <summary>
    /// What a drag to <paramref name="gap"/> picks after a double or triple click picked
    /// <paramref name="first"/>: that, and on by whole words or lines: back to the start of the word
    /// or line the gap is in, or on to the end of the word before the gap or of the line the gap is
    /// in.
    /// </summary>
    /// <returns>The end that stays, then the end that moves.</returns>
    internal static (int Anchor, int Caret) Extend(string text, bool words, (int Start, int End) first, int gap)
    {
        if (gap < first.Start)
        {
            return (first.End, (words ? WordAt(text, gap) : LineAt(text, gap)).Start);
        }

        if (gap > first.End)
        {
            return (first.Start, (words ? WordAt(text, gap - 1) : LineAt(text, gap)).End);
        }

        return first;
    }
}

/// <summary>A line of a <see cref="SelectableText"/> as laid out: its characters from <paramref name="Start"/> up to <paramref name="End"/>.</summary>
internal readonly record struct TextLine(int Start, int End);
