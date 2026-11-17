namespace Abyss.Editor.ViewModels;

/// <summary>
/// What a rectangle dragged over the Scene panel, or over the Project panel's items, does with what
/// it covers, and with what was picked as it was pressed.
/// </summary>
public enum BoxPick
{
    /// <summary>Picks what it covers, alone: a drag with neither Shift nor Ctrl.</summary>
    Alone,

    /// <summary>Adds what it covers to what was picked: Shift.</summary>
    Add,

    /// <summary>Takes what it covers away from what was picked: Ctrl, or Cmd on a Mac, in the Scene panel.</summary>
    TakeAway,

    /// <summary>
    /// Picks what it covers that was not picked, and lets go of what it covers that was: Ctrl, or
    /// Cmd on a Mac, in the Project panel, as a Ctrl+click there adds an item or takes it away.
    /// </summary>
    Flip,
}
