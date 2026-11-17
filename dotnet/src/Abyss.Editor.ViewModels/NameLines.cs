namespace Abyss.Editor.ViewModels;

/// <summary>
/// A file's name, broken into the lines it takes under its icon, with an ellipsis where it is cut.
/// </summary>
/// <remarks>
/// <para>
/// <b>A name breaks where a person would break it</b>: after an underscore, a dash or a space, and
/// before the extension, so <c>abyss_128.png</c> is <c>abyss_128</c> over <c>.png</c> rather than
/// <c>abyss_12</c> over <c>8.png</c>. Only a piece too wide for a line on its own is broken
/// between letters, since there is nowhere better.
/// </para>
/// <para>
/// <b>What does not fit in the lines there are is cut, with an ellipsis</b>, on the last one; the
/// whole name is in the path along the bottom of the panel and in the item's tooltip. The width is
/// measured by the caller, so this knows nothing of fonts and is tested with a ruler of its own.
/// </para>
/// </remarks>
public static class NameLines
{
    /// <summary>What a cut name ends with.</summary>
    public const string Ellipsis = "\u2026";

    /// <summary>Breaks <paramref name="name"/> into at most <paramref name="most"/> lines no wider than <paramref name="width"/>.</summary>
    /// <param name="name">The name.</param>
    /// <param name="width">How wide a line may be, in whatever <paramref name="measure"/> measures.</param>
    /// <param name="measure">How wide a piece of text is.</param>
    /// <param name="most">How many lines there are room for; one cuts the name to a single line.</param>
    public static IReadOnlyList<string> Of(string name, float width, Func<string, float> measure, int most)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(measure);
        ArgumentOutOfRangeException.ThrowIfLessThan(most, 1);

        if (measure(name) <= width)
        {
            return [name];
        }

        List<string> lines = [];
        string line = string.Empty;

        foreach (string piece in Pieces(name))
        {
            if (measure(line + piece) <= width)
            {
                line += piece;
                continue;
            }

            if (line.Length > 0)
            {
                lines.Add(line);
                line = string.Empty;
            }

            // Too wide on its own: as many letters as fit on each line, and the rest carried on.
            string rest = piece;
            while (measure(rest) > width)
            {
                int fits = Letters(rest, width, measure);
                if (fits >= rest.Length)
                {
                    break;
                }

                lines.Add(rest[..fits]);
                rest = rest[fits..];
            }

            line = rest;
        }

        if (line.Length > 0)
        {
            lines.Add(line);
        }

        if (lines.Count > most)
        {
            // The last line there is room for takes all that is left, cut to fit with an ellipsis.
            string left = string.Concat(lines.Skip(most - 1));
            lines.RemoveRange(most - 1, lines.Count - (most - 1));
            lines.Add(Cut(left, width, measure));
        }

        // A line broken after a space would be centered half a space to the left of its icon.
        return [.. lines.Select(each => each.TrimEnd(' '))];
    }

    /// <summary>The name in the pieces it may break between.</summary>
    private static IEnumerable<string> Pieces(string name)
    {
        // The extension is from the first dot that is not the name's first letter, so
        // orbit.scene.abyss keeps .scene.abyss together and .gitignore stays whole.
        int dot = name.IndexOf('.', 1);
        string stem = dot > 0 ? name[..dot] : name;

        int start = 0;
        for (int at = 0; at < stem.Length; at++)
        {
            if (stem[at] is '_' or '-' or ' ')
            {
                yield return stem[start..(at + 1)];
                start = at + 1;
            }
        }

        if (start < stem.Length)
        {
            yield return stem[start..];
        }

        if (dot > 0)
        {
            yield return name[dot..];
        }
    }

    /// <summary>How many of <paramref name="text"/>'s first letters fit, never splitting a surrogate pair.</summary>
    private static int Letters(string text, float width, Func<string, float> measure)
    {
        int fits = 0;
        for (int at = 1; at <= text.Length; at++)
        {
            if (at < text.Length && char.IsLowSurrogate(text[at]))
            {
                continue;
            }

            if (measure(text[..at]) > width)
            {
                break;
            }

            fits = at;
        }

        // At least one letter a line, or a line narrower than a letter would never end.
        return fits > 0 ? fits : char.IsHighSurrogate(text[0]) && text.Length > 1 ? 2 : 1;
    }

    /// <summary><paramref name="text"/> with as much taken off its end as makes it fit with an ellipsis.</summary>
    private static string Cut(string text, float width, Func<string, float> measure)
    {
        if (measure(text) <= width)
        {
            return text;
        }

        int keep = text.Length;
        while (keep > 0 && measure(text[..keep] + Ellipsis) > width)
        {
            keep--;
            if (keep > 0 && char.IsLowSurrogate(text[keep]))
            {
                keep--;
            }
        }

        return text[..keep].TrimEnd() + Ellipsis;
    }
}
