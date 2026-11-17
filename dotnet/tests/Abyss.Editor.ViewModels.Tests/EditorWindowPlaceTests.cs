using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>Where the editor's main window was, kept in the layout file and read back before it opens.</summary>
public sealed class EditorWindowPlaceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-window-place-{Guid.NewGuid():N}");

    public EditorWindowPlaceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A window's state as the engine writes it: 24 bytes, its corner, its size, its scale and its flags.</summary>
    private static WindowState State(int x, int y, uint width, uint height, float scale, WindowStateFlags flags)
    {
        Span<byte> bytes = stackalloc byte[24];
        MemoryMarshal.Write(bytes, in x);
        MemoryMarshal.Write(bytes[4..], in y);
        MemoryMarshal.Write(bytes[8..], in width);
        MemoryMarshal.Write(bytes[12..], in height);
        MemoryMarshal.Write(bytes[16..], in scale);
        MemoryMarshal.Write(bytes[20..], in flags);
        return MemoryMarshal.Read<WindowState>(bytes);
    }

    /// <summary>
    /// Its line says its corner, its size, its scale and whether it was maximized, and is read back as
    /// it was written, whatever the machine's decimal mark; a line that is not one is nothing.
    /// </summary>
    [Fact]
    public void ItsLineIsReadBackAsItWasWritten()
    {
        var place = new EditorWindowPlace(-1913, 42, 2544, 1361, 1.25f, true);
        Assert.Equal("MainWindow=-1913,42,2544,1361,1.25,maximized", place.Line);
        Assert.Equal(place, EditorWindowPlace.Parse(place.Line));
        Assert.Equal(place with { Maximized = false }, EditorWindowPlace.Parse("MainWindow=-1913,42,2544,1361,1.25"));
        Assert.Equal((2035, 1089), place.Logical);

        foreach (string line in new[] { "MainWindow=", "MainWindow=1,2,3,4", "MainWindow=1,2,0,4,1", "MainWindow=1,2,3,4,0", "MainWindow=1,2,3,4,NaN", "MainWindow=1,2,3,4,1,big", "GameViewSize=1,2,3,4,1" })
        {
            Assert.Null(EditorWindowPlace.Parse(line));
        }
    }

    /// <summary>
    /// The layout file's place is read from the editor's own section, before the interface reads the
    /// rest; none in a file without one, in another section, or where there is no file.
    /// </summary>
    [Fact]
    public void ThePlaceIsReadFromTheEditorsSectionOfTheLayoutFile()
    {
        string file = Path.Combine(_root, "layout.ini");
        File.WriteAllLines(file, ["[Window][Inspector]", "MainWindow=1,1,1,1,1", "", "[Abyss][Panels]", "Closed=Audio", "MainWindow=240,142,1440,810,1", "", "[Docking][Data]"]);
        Assert.Equal(new EditorWindowPlace(240, 142, 1440, 810, 1f, false), EditorWindowPlace.Read(file));

        File.WriteAllLines(file, ["[Window][Inspector]", "MainWindow=1,1,1,1,1", "[Abyss][Panels]", "Closed=Audio"]);
        Assert.Null(EditorWindowPlace.Read(file));
        Assert.Null(EditorWindowPlace.Read(Path.Combine(_root, "none.ini")));
    }

    /// <summary>
    /// The place follows the window as a window of its own size; while it is maximized, the place it
    /// had before is kept, maximized, to go back to; minimized, full screen, or not made yet, it is
    /// left as it was.
    /// </summary>
    [Fact]
    public void ThePlaceFollowsTheWindowAndKeepsWhereItGoesBackTo()
    {
        WindowStateFlags made = WindowStateFlags.Created;
        EditorWindowPlace? place = EditorWindowPlace.Following(null, State(240, 142, 1440, 810, 1f, made));
        Assert.Equal(new EditorWindowPlace(240, 142, 1440, 810, 1f, false), place);

        EditorWindowPlace? maximized = EditorWindowPlace.Following(place, State(0, 23, 1920, 1017, 1f, made | WindowStateFlags.Maximized));
        Assert.Equal(place! with { Maximized = true }, maximized);

        Assert.Equal(maximized, EditorWindowPlace.Following(maximized, State(-32000, -32000, 0, 0, 1f, made | WindowStateFlags.Minimized)));
        Assert.Equal(maximized, EditorWindowPlace.Following(maximized, State(0, 0, 1440, 810, 1f, WindowStateFlags.None)));
        Assert.Equal(maximized, EditorWindowPlace.Following(maximized, null));

        // Full screen, on a Mac, and on the way in or out, said maximized or not: left as it was, so
        // that closed full screen it opens as the window it was. Taken, the screen was kept as the
        // place to go back to.
        WindowStateFlags full = made | WindowStateFlags.FullScreen;
        Assert.Equal(place, EditorWindowPlace.Following(place, State(0, 68, 3420, 2146, 2f, full)));
        Assert.Equal(place, EditorWindowPlace.Following(place, State(0, 68, 3420, 2146, 2f, full | WindowStateFlags.Maximized)));
        Assert.Equal(maximized, EditorWindowPlace.Following(maximized, State(0, 68, 3420, 2146, 2f, full)));

        // Restored: where it went back to.
        Assert.Equal(place, EditorWindowPlace.Following(maximized, State(240, 142, 1440, 810, 1f, made)));

        // Maximized from the first, with nowhere kept to go back to: its maximized place, kept.
        Assert.Equal(new EditorWindowPlace(0, 23, 1920, 1017, 1f, true), EditorWindowPlace.Following(null, State(0, 23, 1920, 1017, 1f, made | WindowStateFlags.Maximized)));
    }
}
