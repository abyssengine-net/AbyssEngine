namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a click selects in a list of rows shown in order, by one rule for the hierarchy's rows and
/// the Project panel's items; and what a dragged rectangle selects, there and in the Scene panel.
/// </summary>
/// <remarks>
/// <para>
/// A plain click selects the row alone; Ctrl (Cmd on a Mac) toggles it. Shift selects from the anchor
/// (the row clicked last) to the row and, unlike Explorer, adds to the selection instead of replacing
/// it: with two rows selected apart, a row below both adds itself and the rows up to the lower one,
/// and a row between them adds the rows up to the one on the far side of the anchor, gaps kept.
/// Shift+Ctrl+click is a Shift+click.
/// </para>
/// <para>
/// A key selects like a click on the row it moves to, with Shift or Ctrl both acting as Shift, since a
/// key never toggles one row. A row reached by Up or Down does not add to rows selected apart: they
/// become one run instead.
/// </para>
/// </remarks>
internal static class Picking
{
    /// <summary>
    /// What a click on <paramref name="clicked"/> picks; with <paramref name="keep"/>, what is picked
    /// stays when it is one of it and neither key takes it away, as a press that may begin a drag or
    /// open a menu keeps it.
    /// </summary>
    /// <typeparam name="T">What a row is known by.</typeparam>
    /// <param name="shown">The rows on screen, in the order shown.</param>
    /// <param name="picked">What is picked, in the order it was.</param>
    /// <param name="anchor">The row clicked last, which a Shift+click picks from; one not shown for none.</param>
    /// <param name="clicked">The row clicked.</param>
    /// <param name="toggle">Whether Ctrl, or Cmd on a Mac, was held.</param>
    /// <param name="range">Whether Shift was held.</param>
    /// <param name="keep">Whether what is picked stays when the row is one of it.</param>
    /// <param name="arrow">Whether Up or Down reached the row, which makes what Shift picks one run of rows.</param>
    public static List<T> Clicked<T>(IReadOnlyList<T> shown, IReadOnlyList<T> picked, T anchor, T clicked, bool toggle, bool range, bool keep, bool arrow = false)
        where T : notnull
    {
        var pickedSet = new HashSet<T>(picked);

        if (range)
        {
            return Ranged(shown, picked, pickedSet, anchor, clicked, arrow);
        }

        if (toggle)
        {
            List<T> toggled = [.. picked];
            if (!pickedSet.Contains(clicked))
            {
                toggled.Add(clicked);
            }
            else if (!keep)
            {
                toggled.Remove(clicked);
            }

            return toggled;
        }

        return keep && pickedSet.Contains(clicked) ? [.. picked] : [clicked];
    }

    /// <summary>
    /// What a dragged rectangle selects: what it covers, <paramref name="covered"/>, combined with the
    /// selection at the press, <paramref name="before"/>, as <paramref name="how"/> says. The item active
    /// at the press stays active while it is selected; otherwise the last covered item becomes active.
    /// </summary>
    /// <remarks>
    /// Always computed from the selection at the press, never from the last result, so a rectangle that
    /// grows over an item and shrinks off it again leaves it as it was.
    /// </remarks>
    /// <typeparam name="T">What identifies a row.</typeparam>
    /// <param name="before">The selection when the rectangle was pressed, in its order.</param>
    /// <param name="covered">What it covers, in display order.</param>
    /// <param name="how">How it combines them.</param>
    public static List<T> Boxed<T>(IReadOnlyList<T> before, IReadOnlyList<T> covered, BoxPick how)
        where T : notnull
    {
        var beforeSet = new HashSet<T>(before);
        var coveredSet = new HashSet<T>(covered);

        IEnumerable<T> picks = how switch
        {
            BoxPick.Add => before.Concat(covered.Where(each => !beforeSet.Contains(each))),
            BoxPick.TakeAway => before.Where(each => !coveredSet.Contains(each)),
            BoxPick.Flip => before.Where(each => !coveredSet.Contains(each))
                .Concat(covered.Where(each => !beforeSet.Contains(each))),
            _ => covered,
        };

        List<T> boxed = [.. picks.Distinct()];
        if (before.Count > 0 && boxed.Remove(before[^1]))
        {
            boxed.Add(before[^1]);
        }

        return boxed;
    }

    /// <summary>What a Shift+click on <paramref name="clicked"/> picks, among the rows on screen.</summary>
    private static List<T> Ranged<T>(IReadOnlyList<T> shown, IReadOnlyList<T> picked, HashSet<T> pickedSet, T anchor, T clicked, bool arrow)
        where T : notnull
    {
        EqualityComparer<T> same = EqualityComparer<T>.Default;

        if (same.Equals(clicked, anchor))
        {
            return [.. picked];
        }

        int at = IndexOf(shown, clicked);
        int first = -1;
        int last = -1;
        for (int row = 0; row < shown.Count; row++)
        {
            if (pickedSet.Contains(shown[row]))
            {
                first = first < 0 ? row : first;
                last = row;
            }
        }

        if (first < 0 || at < 0)
        {
            return [clicked];
        }

        int from = IndexOf(shown, anchor);
        int way = from < 0 ? 0 : Math.Sign(at - from);

        // Added to what is picked: a row between the first and the last picked, with the rows between
        // it and the side the row clicked last is not on; one beyond the last, with the rows after the
        // last; one before the first, with the rows before the first. Not one Up or Down reached.
        if (!arrow && picked.Count > 1 && !pickedSet.Contains(clicked))
        {
            (int From, int To)? added =
                first < at && at < last ? (way > 0 ? (first, at) : (at, last))
                : way > 0 && at > last ? (last + 1, at)
                : way < 0 && at < first ? (at, first - 1)
                : null;

            if (added is (int low, int high))
            {
                return [.. picked.Union(Between(shown, low, high))];
            }
        }

        // Otherwise one run of rows, from the end of what is picked nearest to it, or towards it.
        (int start, int end) =
            at > last ? (first, at)
            : at >= first && at < last ? (way > 0 ? (at, last) : (first, at))
            : (at, last);

        return [.. Between(shown, start, end)];
    }

    /// <summary>The rows on screen from <paramref name="low"/> to <paramref name="high"/>, both included.</summary>
    private static IEnumerable<T> Between<T>(IReadOnlyList<T> shown, int low, int high)
    {
        for (int row = low; row <= high; row++)
        {
            yield return shown[row];
        }
    }

    /// <summary>Where <paramref name="row"/> is on screen, or -1.</summary>
    private static int IndexOf<T>(IReadOnlyList<T> shown, T row)
    {
        EqualityComparer<T> same = EqualityComparer<T>.Default;
        for (int at = 0; at < shown.Count; at++)
        {
            if (same.Equals(shown[at], row))
            {
                return at;
            }
        }

        return -1;
    }
}
