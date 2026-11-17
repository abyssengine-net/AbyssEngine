using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Where the editor's main window was when it was last open, kept in the layout file so that it
/// opens there again: its client area's corner and size in physical pixels, the scale it was drawn
/// at, and whether it was maximized — its corner and size then the ones it goes back to when it is
/// restored.
/// </summary>
/// <param name="X">The client area's left edge on the desktop.</param>
/// <param name="Y">Its top edge.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
/// <param name="Scale">How many physical pixels a logical one was on its monitor.</param>
/// <param name="Maximized">Whether it filled its monitor.</param>
public sealed record EditorWindowPlace(int X, int Y, int Width, int Height, float Scale, bool Maximized)
{
    /// <summary>What its line in the layout file starts with.</summary>
    public const string Key = "MainWindow=";

    /// <summary>The section of the layout file its line is in: the editor's panels', which the editor writes it with.</summary>
    public const string Section = "[Abyss][Panels]";

    private const string MaximizedWord = "maximized";

    /// <summary>Its line in the layout file: <c>MainWindow=x,y,width,height,scale</c>, and <c>,maximized</c> where it was.</summary>
    public string Line => string.Create(
        CultureInfo.InvariantCulture,
        $"{Key}{X},{Y},{Width},{Height},{Scale:0.###}{(Maximized ? "," + MaximizedWord : string.Empty)}");

    /// <summary>Its size in logical pixels, which a window is opened at, the scale it was drawn at taken out.</summary>
    public (int Width, int Height) Logical =>
        (Math.Max(1, (int)MathF.Round(Width / Scale)), Math.Max(1, (int)MathF.Round(Height / Scale)));

    /// <summary>The place a line of the layout file says; null for a line that is not one, or says no window.</summary>
    public static EditorWindowPlace? Parse(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!line.StartsWith(Key, StringComparison.Ordinal))
        {
            return null;
        }

        string[] parts = line[Key.Length..].Split(',');
        if (parts.Length is < 5 or > 6
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)
            || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int width)
            || !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int height)
            || !float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float scale)
            || width < 1 || height < 1 || !float.IsFinite(scale) || scale <= 0f
            || (parts.Length == 6 && parts[5] != MaximizedWord))
        {
            return null;
        }

        return new EditorWindowPlace(x, y, width, height, scale, parts.Length == 6);
    }

    /// <summary>
    /// The place the layout file at <paramref name="path"/> keeps, read before the editor's window is
    /// opened, as the interface reads the rest of the file only after; null where it keeps none, or
    /// cannot be read.
    /// </summary>
    public static EditorWindowPlace? Read(string path)
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        bool inSection = false;
        foreach (string line in lines)
        {
            if (line.StartsWith('['))
            {
                inSection = line.Trim() == Section;
            }
            else if (inSection && Parse(line) is { } place)
            {
                return place;
            }
        }

        return null;
    }

    /// <summary>
    /// Where the window is now, from what the engine says of it: its client area while it is a window
    /// of its own size; the place it had before, maximized, while it fills its monitor; and what was
    /// kept while it is minimized, full screen, or not made yet — closed full screen, it opens as the
    /// window it was before.
    /// </summary>
    /// <param name="was">The place kept until now, if any.</param>
    /// <param name="state">What the engine says of the window, or null where there is none.</param>
    public static EditorWindowPlace? Following(EditorWindowPlace? was, WindowState? state)
    {
        if (state is not { Created: true, Minimized: false, FullScreen: false } now)
        {
            return was;
        }

        var seen = new EditorWindowPlace(now.X, now.Y, (int)now.Width, (int)now.Height, now.Scale, false);
        return now.Maximized ? (was ?? seen) with { Maximized = true } : seen;
    }
}
