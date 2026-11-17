using System.Globalization;
using System.Text;

namespace Abyss.Editor.Gui;

/// <summary>
/// A line of text as Dear ImGui must be given it to show Arabic and Hebrew: its Arabic letters in the
/// joined forms Unicode encodes for them, and its characters in the order they are seen, left to right.
/// </summary>
/// <remarks>
/// <para>
/// <b>Dear ImGui draws a character at a time, left to right, each as its own glyph.</b> Arabic's
/// letters change shape as they join the letters beside them, and Arabic and Hebrew are read right to
/// left, so drawn as typed a word comes out backwards in letters standing apart. A game's text is laid
/// out by parley, which shapes and orders it; the editor's is not, so the text is changed instead:
/// each letter to the form Unicode encodes for where it stands (Arabic Presentation Forms-A and -B,
/// which Noto Sans Arabic has glyphs of), then the line put in the order it is seen by the Unicode
/// Bidirectional Algorithm (UAX #9), so drawing it left to right shows it as it reads.
/// </para>
/// <para>
/// <b>The algorithm is UAX #9's for one line with no explicit embeddings</b>: the weak and neutral
/// rules W1-W7, N1-N2, I1-I2, then L1-L4, with a combining mark kept after its letter (L3), as Dear
/// ImGui draws a mark over the glyph before it. The embedding and isolate controls (U+202A-U+202E,
/// U+2066-U+2069) are passed over as text the editor shows does not use them, and so are bracket pairs
/// (N0), which only change which way a bracket's neutral contents go.
/// </para>
/// <para>
/// <b>For showing only.</b> What is typed into a text box stays in the order it is typed, which is the
/// order it is kept; the shown text has characters the stored one has not (a joined form, a mirrored
/// bracket) and has dropped the invisible ones.
/// </para>
/// </remarks>
public static partial class TextOrder
{
    private const char Lam = (char)0x0644;

    /// <summary>A character's bidirectional class, in UnicodeData.txt's names; the order tools/unicode-text.cs writes them in.</summary>
    private enum BidiClass : byte
    {
        L,
        R,
        AL,
        EN,
        ES,
        ET,
        AN,
        CS,
        NSM,
        BN,
        B,
        S,
        WS,
        ON,
        LRE,
        LRO,
        RLE,
        RLO,
        PDF,
        LRI,
        RLI,
        FSI,
        PDI,
    }

    /// <summary>How an Arabic character joins the letters beside it: ArabicShaping.txt's joining types.</summary>
    private enum Joining : byte
    {
        /// <summary>Joins neither side.</summary>
        U,

        /// <summary>Joins as the letters around it do, a mark.</summary>
        T,

        /// <summary>Joins the letter before it, which is on its right.</summary>
        R,

        /// <summary>Joins the letter after it.</summary>
        L,

        /// <summary>Joins both.</summary>
        D,

        /// <summary>Makes the letters around it join, as a tatweel does.</summary>
        C,
    }

    /// <summary>
    /// Whether <paramref name="text"/> has anything this changes: a letter written right to left, an
    /// Arabic digit, or a direction control. Most text has none and is shown as it is.
    /// </summary>
    public static bool NeedsOrder(ReadOnlySpan<char> text)
    {
        foreach (char each in text)
        {
            if (each >= 0x0590 && ClassOf(each) is BidiClass.R or BidiClass.AL or BidiClass.AN or BidiClass.LRE or BidiClass.LRO or BidiClass.RLE or BidiClass.RLO or BidiClass.PDF or BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="text"/> reads right to left: its first letter with a direction is
    /// Hebrew's or Arabic's (UAX #9, P2 and P3), so a line of it is set against the right.
    /// </summary>
    public static bool IsRightToLeft(ReadOnlySpan<char> text)
    {
        foreach (char each in text)
        {
            switch (ClassOf(each))
            {
                case BidiClass.L:
                    return false;
                case BidiClass.R or BidiClass.AL:
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// <paramref name="text"/> as it is seen, for drawing left to right: Arabic letters joined, and
    /// the line in the order it reads. Text with nothing right to left in it is given back as it is.
    /// </summary>
    /// <param name="text">One line, in the order it was typed.</param>
    /// <param name="rightToLeft">
    /// Whether the line reads right to left, as a cell of an Arabic column does whatever word it starts
    /// with; by its first letter with a direction when not given.
    /// </param>
    public static string Visual(string text, bool? rightToLeft = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!NeedsOrder(text))
        {
            return text;
        }

        char[] shaped = Joined(text);
        var seen = new StringBuilder(shaped.Length);

        // L4, and the invisible characters left out: Dear ImGui would draw each as a box.
        foreach ((int at, int level) in Order(shaped, rightToLeft ?? IsRightToLeft(shaped), marksAfterLetters: true))
        {
            char each = shaped[at];
            if (char.GetUnicodeCategory(each) != UnicodeCategory.Format)
            {
                seen.Append((level & 1) == 1 ? MirrorOf(each) : each);
            }
        }

        return seen.ToString();
    }

    /// <summary>
    /// The characters of one line in the order they are seen, left to right, as indices into it, each
    /// with its resolved level; the embedding controls and boundary neutrals left out (X9).
    /// </summary>
    /// <param name="text">The line, in the order it was typed.</param>
    /// <param name="rightToLeft">Whether the paragraph's level is one.</param>
    /// <param name="marksAfterLetters">Whether a combining mark is kept after its letter (L3).</param>
    internal static (int At, int Level)[] Order(ReadOnlySpan<char> text, bool rightToLeft, bool marksAfterLetters)
    {
        int length = text.Length;
        var original = new BidiClass[length];
        for (int at = 0; at < length; at++)
        {
            original[at] = ClassOf(text[at]);
        }

        int paragraph = rightToLeft ? 1 : 0;
        BidiClass edge = rightToLeft ? BidiClass.R : BidiClass.L;

        // X9: the embedding controls and the boundary neutrals take no part; the isolates are kept as
        // neutrals, there being no isolating run sequences here.
        var kept = new List<int>(length);
        for (int at = 0; at < length; at++)
        {
            if (original[at] is not (BidiClass.BN or BidiClass.LRE or BidiClass.LRO or BidiClass.RLE or BidiClass.RLO or BidiClass.PDF))
            {
                kept.Add(at);
            }
        }

        int count = kept.Count;
        var types = new BidiClass[count];
        for (int at = 0; at < count; at++)
        {
            types[at] = original[kept[at]] is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI ? BidiClass.ON : original[kept[at]];
        }

        ResolveWeak(types, edge);
        ResolveNeutral(types, edge);

        // I1 and I2.
        var levels = new int[count];
        for (int at = 0; at < count; at++)
        {
            levels[at] = (paragraph, types[at]) switch
            {
                (0, BidiClass.R) => 1,
                (0, BidiClass.AN or BidiClass.EN) => 2,
                (1, BidiClass.L or BidiClass.EN or BidiClass.AN) => 2,
                _ => paragraph,
            };
        }

        // L1: separators, and the spaces before them and at the end, at the paragraph's level.
        bool trailing = true;
        for (int at = count - 1; at >= 0; at--)
        {
            BidiClass type = original[kept[at]];
            if (type is BidiClass.S or BidiClass.B)
            {
                levels[at] = paragraph;
                trailing = true;
            }
            else if (trailing && type is BidiClass.WS or BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI)
            {
                levels[at] = paragraph;
            }
            else
            {
                trailing = false;
            }
        }

        // L3: a mark goes with the letter before it, as one, so it stays after it.
        var units = new List<(int First, int Last, int Level)>(count);
        for (int at = 0; at < count; at++)
        {
            if (marksAfterLetters && original[kept[at]] == BidiClass.NSM && units.Count > 0 && units[^1].Last == at - 1)
            {
                units[^1] = (units[^1].First, at, units[^1].Level);
            }
            else
            {
                units.Add((at, at, levels[at]));
            }
        }

        // L2: from the highest level down to the lowest odd one, every run at that level or higher
        // turned round.
        int highest = 0;
        int lowestOdd = int.MaxValue;
        foreach ((_, _, int level) in units)
        {
            highest = Math.Max(highest, level);
            if ((level & 1) == 1)
            {
                lowestOdd = Math.Min(lowestOdd, level);
            }
        }

        for (int level = highest; level >= lowestOdd; level--)
        {
            for (int at = 0; at < units.Count;)
            {
                if (units[at].Level < level)
                {
                    at++;
                    continue;
                }

                int end = at;
                while (end < units.Count && units[end].Level >= level)
                {
                    end++;
                }

                units.Reverse(at, end - at);
                at = end;
            }
        }

        var order = new (int At, int Level)[count];
        int next = 0;
        foreach ((int first, int last, int level) in units)
        {
            for (int at = first; at <= last; at++)
            {
                order[next++] = (kept[at], levels[at]);
            }
        }

        return order;
    }

    /// <summary>W1 to W7, over the whole line as one run with <paramref name="edge"/> at both ends.</summary>
    private static void ResolveWeak(BidiClass[] types, BidiClass edge)
    {
        int count = types.Length;

        // W1: a mark takes the class of what it is on.
        for (int at = 0; at < count; at++)
        {
            if (types[at] == BidiClass.NSM)
            {
                types[at] = at == 0 ? edge : types[at - 1];
            }
        }

        // W2 and W3: a European digit after Arabic letters is an Arabic one; an Arabic letter is a
        // right-to-left one.
        BidiClass strong = edge;
        for (int at = 0; at < count; at++)
        {
            switch (types[at])
            {
                case BidiClass.L or BidiClass.R:
                    strong = types[at];
                    break;
                case BidiClass.AL:
                    strong = BidiClass.AL;
                    types[at] = BidiClass.R;
                    break;
                case BidiClass.EN when strong == BidiClass.AL:
                    types[at] = BidiClass.AN;
                    break;
            }
        }

        // W4: one separator between two numbers of a kind joins them.
        for (int at = 1; at < count - 1; at++)
        {
            BidiClass before = types[at - 1];
            BidiClass after = types[at + 1];
            if (types[at] == BidiClass.ES && before == BidiClass.EN && after == BidiClass.EN)
            {
                types[at] = BidiClass.EN;
            }
            else if (types[at] == BidiClass.CS && before == after && before is BidiClass.EN or BidiClass.AN)
            {
                types[at] = before;
            }
        }

        // W5: terminators beside a European number are part of it.
        for (int at = 0; at < count; at++)
        {
            if (types[at] != BidiClass.ET)
            {
                continue;
            }

            int end = at;
            while (end < count && types[end] == BidiClass.ET)
            {
                end++;
            }

            bool number = (at > 0 && types[at - 1] == BidiClass.EN) || (end < count && types[end] == BidiClass.EN);
            for (int each = at; each < end; each++)
            {
                types[each] = number ? BidiClass.EN : BidiClass.ET;
            }

            at = end - 1;
        }

        // W6: the separators and terminators left are neutral. W7: a European number after
        // left-to-right letters is one of them.
        strong = edge;
        for (int at = 0; at < count; at++)
        {
            if (types[at] is BidiClass.ES or BidiClass.ET or BidiClass.CS)
            {
                types[at] = BidiClass.ON;
            }
            else if (types[at] is BidiClass.L or BidiClass.R)
            {
                strong = types[at];
            }
            else if (types[at] == BidiClass.EN && strong == BidiClass.L)
            {
                types[at] = BidiClass.L;
            }
        }
    }

    /// <summary>N1 and N2: a run of neutrals takes the direction around it where both sides agree, else the line's.</summary>
    private static void ResolveNeutral(BidiClass[] types, BidiClass edge)
    {
        int count = types.Length;
        for (int at = 0; at < count; at++)
        {
            if (!IsNeutral(types[at]))
            {
                continue;
            }

            int end = at;
            while (end < count && IsNeutral(types[end]))
            {
                end++;
            }

            BidiClass before = at == 0 ? edge : Direction(types[at - 1]);
            BidiClass after = end == count ? edge : Direction(types[end]);
            BidiClass resolved = before == after ? before : edge;
            for (int each = at; each < end; each++)
            {
                types[each] = resolved;
            }

            at = end - 1;
        }
    }

    private static bool IsNeutral(BidiClass type) => type is BidiClass.B or BidiClass.S or BidiClass.WS or BidiClass.ON;

    /// <summary>The direction a number counts as beside neutrals: right to left.</summary>
    private static BidiClass Direction(BidiClass type) => type is BidiClass.EN or BidiClass.AN ? BidiClass.R : type;

    /// <summary>
    /// <paramref name="text"/> with each Arabic letter in the form for where it stands, and lam then
    /// alef as their one letter; still in the order it was typed.
    /// </summary>
    private static char[] Joined(string text)
    {
        var joined = new List<char>(text.Length);
        for (int at = 0; at < text.Length; at++)
        {
            char each = text[at];
            Joining type = JoiningOf(each);
            if (type is not (Joining.R or Joining.L or Joining.D))
            {
                joined.Add(each);
                continue;
            }

            bool before = type is Joining.R or Joining.D && JoiningOf(Neighbor(text, at, -1)) is Joining.D or Joining.L or Joining.C;
            if (each == Lam && at + 1 < text.Length && LamAlefOf(text[at + 1], before) is { } ligature)
            {
                joined.Add(ligature);
                at++;
                continue;
            }

            bool after = type is Joining.L or Joining.D && JoiningOf(Neighbor(text, at, 1)) is Joining.D or Joining.R or Joining.C;
            joined.Add(FormOf(each, (before, after) switch
            {
                (false, false) => 0,
                (true, false) => 1,
                (false, true) => 2,
                (true, true) => 3,
            }));
        }

        return [.. joined];
    }

    /// <summary>The nearest character on one side that is not a mark, or a space where there is none.</summary>
    private static char Neighbor(string text, int at, int step)
    {
        for (int each = at + step; each >= 0 && each < text.Length; each += step)
        {
            if (JoiningOf(text[each]) != Joining.T)
            {
                return text[each];
            }
        }

        return ' ';
    }

    /// <summary>A letter's isolated (0), final (1), initial (2) or medial (3) form, or the letter where Unicode encodes none.</summary>
    private static char FormOf(char letter, int form)
    {
        ReadOnlySpan<ushort> forms = Forms;
        int low = 0;
        int high = (forms.Length / 5) - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            ushort at = forms[middle * 5];
            if (at == letter)
            {
                ushort shaped = forms[(middle * 5) + 1 + form];
                return shaped != 0 ? (char)shaped : letter;
            }

            if (at < letter)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return letter;
    }

    /// <summary>Lam joined with the alef after it, alone or joined to the letter before; null where that is no alef it joins.</summary>
    private static char? LamAlefOf(char alef, bool joinedBefore)
    {
        ReadOnlySpan<ushort> ligatures = LamAlefs;
        for (int row = 0; row < ligatures.Length; row += 3)
        {
            if (ligatures[row] == alef)
            {
                return (char)ligatures[row + (joinedBefore ? 2 : 1)];
            }
        }

        return null;
    }

    private static Joining JoiningOf(char each)
    {
        int found = Joiners.BinarySearch((ushort)each);
        if (found >= 0)
        {
            return (Joining)JoinerTypes[found];
        }

        return char.GetUnicodeCategory(each) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format
            ? Joining.T
            : Joining.U;
    }

    private static BidiClass ClassOf(char each)
    {
        int found = ClassRuns.BinarySearch((ushort)each);
        return (BidiClass)ClassOfRuns[found >= 0 ? found : ~found - 1];
    }

    private static char MirrorOf(char each)
    {
        ReadOnlySpan<ushort> mirrors = Mirrors;
        int low = 0;
        int high = (mirrors.Length / 2) - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            ushort at = mirrors[middle * 2];
            if (at == each)
            {
                return (char)mirrors[(middle * 2) + 1];
            }

            if (at < each)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return each;
    }
}
