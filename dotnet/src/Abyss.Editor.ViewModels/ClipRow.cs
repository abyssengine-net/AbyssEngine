using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// One of a model's clips as Apply would import it: its name, the take it is cut from and where in
/// it, and the clip as it is imported now, where it is one.
/// </summary>
/// <param name="Name">What it is called: its take's name for a take imported whole, or what its settings name it.</param>
/// <param name="Take">The take it is cut from, by the name the file gives it.</param>
/// <param name="From">Where in its take it starts, in seconds.</param>
/// <param name="To">Where in its take it ends, in seconds.</param>
/// <param name="Rate">How many frames a second its take was made at.</param>
/// <param name="TakeLength">How long its take is, in seconds.</param>
/// <param name="Imported">The clip as imported now, which its timeline and the preview play; null for one Apply has yet to import.</param>
public sealed record ClipRow(string Name, string Take, float From, float To, float Rate, float TakeLength, ModelClip? Imported)
{
    /// <summary>How long it is, in seconds.</summary>
    public float Length => To - From;

    /// <summary>The frame of its take it starts at, as its take's rate counts them.</summary>
    public int FirstFrame => (int)MathF.Round(From * Rate);

    /// <summary>The frame of its take it ends at.</summary>
    public int LastFrame => (int)MathF.Round(To * Rate);

    /// <summary>The last frame of its take.</summary>
    public int TakeFrames => (int)MathF.Round(TakeLength * Rate);
}
