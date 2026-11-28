using System.Globalization;

namespace Abyss.Editor.App;

/// <summary>The modifier keys of a native menu item's shortcut, as AppKit's <c>NSEventModifierFlags</c> has them.</summary>
[Flags]
internal enum NativeKeys : ulong
{
    None = 0,
    Shift = 1 << 17,
    Control = 1 << 18,
    Option = 1 << 19,
    Command = 1 << 20,
}

/// <summary>
/// An item of a menu the platform draws in its own menu bar - a Mac's - rather than the editor: what it says and its
/// shortcut; whether it can be chosen, what it says and whether it is ticked, read as its menu opens; and what
/// choosing it does, run in the editor's next frame as a click on the editor's own menu is. Or a separator, a
/// submenu, a submenu made as it opens, or one of AppKit's own actions.
/// </summary>
internal sealed class NativeItem
{
    /// <summary>A line between items.</summary>
    public static NativeItem Separator { get; } = new() { IsSeparator = true };

    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// The SF Symbol beside its title: for an action AppKit gives an image of its own in every application, that
    /// image's, Save's <c>square.and.arrow.down</c>; else the picture of its icon in the editor's own menus. One of
    /// AppKit's own actions (<see cref="Selector"/>) needs none, as AppKit gives it its image itself.
    /// </summary>
    public string? Symbol { get; init; }

    /// <summary>What it says as its menu opens, where that changes: Undo's, which names what it takes back.</summary>
    public Func<string>? Titled { get; init; }

    /// <summary>
    /// Its shortcut as the editor's own menus write it, Ctrl being Cmd on a Mac: <c>Ctrl+Shift+S</c>,
    /// <c>Cmd+Backspace</c>, <c>Enter</c>; see <see cref="NativeShortcut"/>.
    /// </summary>
    public string? Shortcut { get; init; }

    /// <summary>
    /// Whether the editor answers its shortcut itself, as it does every one of its menus' chords: a key pressed then
    /// goes on to the editor, which knows which panel it is for, and the item only says the shortcut and is chosen
    /// with the pointer.
    /// </summary>
    public bool Answered { get; init; }

    /// <summary>Whether it can be chosen as its menu opens; always, where this is null.</summary>
    public Func<bool>? Enabled { get; init; }

    /// <summary>Whether it is ticked as its menu opens; never, where this is null.</summary>
    public Func<bool>? Ticked { get; init; }

    /// <summary>What choosing it does, in the editor's next frame.</summary>
    public Action? Act { get; init; }

    /// <summary>One of AppKit's own actions instead, sent to the window in front or the application: <c>hide:</c>, <c>performMiniaturize:</c>.</summary>
    public string? Selector { get; init; }

    /// <summary>The items of the submenu it opens.</summary>
    public IReadOnlyList<NativeItem>? Items { get; init; }

    /// <summary>The items of the submenu it opens, made afresh each time it opens, where they change.</summary>
    public Func<IReadOnlyList<NativeItem>>? Made { get; init; }

    public bool IsSeparator { get; init; }

    /// <summary>Whether it is the system's Services menu, which the platform fills.</summary>
    public bool IsServices { get; init; }

    /// <summary>Whether it is the menu the platform adds its list of windows to.</summary>
    public bool IsWindows { get; init; }

    /// <summary>Whether it is the Help menu, which the platform gives its search of the menus.</summary>
    public bool IsHelp { get; init; }
}

/// <summary>A shortcut as AppKit's menu item has it: the key's character and the modifiers held with it.</summary>
/// <param name="Key">The character, lowercase; <c>\b</c> for Backspace, <c>\r</c> for Return; empty for none.</param>
/// <param name="Modifiers">The modifiers.</param>
internal readonly record struct NativeShortcut(string Key, NativeKeys Modifiers)
{
    /// <summary>
    /// A shortcut as the editor's menus write it - <c>Ctrl+Shift+S</c>, <c>Alt+Shift+N</c>, <c>Cmd+Backspace</c>,
    /// <c>Enter</c> - as a Mac's: Ctrl and Cmd are Command, as Dear ImGui swaps them there, and Alt is Option.
    /// </summary>
    public static NativeShortcut Parse(string? shortcut)
    {
        if (string.IsNullOrEmpty(shortcut))
        {
            return new NativeShortcut(string.Empty, NativeKeys.None);
        }

        string[] parts = shortcut.Split('+');
        NativeKeys modifiers = NativeKeys.None;
        foreach (string modifier in parts[..^1])
        {
            modifiers |= modifier switch
            {
                "Ctrl" or "Cmd" => NativeKeys.Command,
                "Shift" => NativeKeys.Shift,
                "Alt" or "Option" => NativeKeys.Option,
                _ => NativeKeys.None,
            };
        }

        string key = parts[^1] switch
        {
            "Backspace" => "\b",
            "Enter" => "\r",
            string named when FunctionKey(named) is { } function => function,
            string named => named.ToLowerInvariant(),
        };

        return new NativeShortcut(key, modifiers);
    }

    /// <summary>A function key, <c>F1</c> to <c>F12</c>, as AppKit's character for it, from NSF1FunctionKey on; null for another key.</summary>
    private static string? FunctionKey(string named) =>
        named.Length > 1 && named[0] == 'F'
        && int.TryParse(named.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number is >= 1 and <= 12
            ? ((char)(0xF704 + number - 1)).ToString()
            : null;
}
