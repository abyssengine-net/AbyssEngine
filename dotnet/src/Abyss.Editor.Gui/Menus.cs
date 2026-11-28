using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Menu items with an icon in a column of their own.
/// </summary>
/// <remarks>
/// <para>
/// <b>Dear ImGui's own</b>, <c>MenuItemEx</c>, of the library's internal header (see
/// <see cref="DockLayout"/>).
/// </para>
/// <para>
/// <b>What the column is for.</b> A menu keeps the widths of its items' icons, names, shortcuts
/// and ticks as four columns, and once any item has an icon every item's name starts after the
/// icons' column (<c>imgui_widgets.cpp:8558-8577</c> and <c>:9055-9065</c> at
/// <c>v1.91.6-docking</c>). So an item with no icon - a plain <c>ImGui.MenuItem</c>, which is
/// this with none (<c>:9087-9090</c>) - still lines up with the items that have one. An icon put
/// at the front of the name instead would push only that item's name along.
/// </para>
/// <para>
/// <b>Highlighted rounded</b>, as every row of the editor's is, under the pointer
/// (<see cref="Buttons.MenuItem"/>), where the library draws a menu item's highlight square.
/// </para>
/// </remarks>
public static class Menus
{
    /// <summary>A menu item: its name, with an icon before it and a shortcut after it.</summary>
    /// <param name="label">What the item is called.</param>
    /// <param name="icon">One of <see cref="Icons"/>, or null for none.</param>
    /// <param name="shortcut">The keys that do the same, shown at the right as the platform says them (<see cref="Shortcut"/>), or null for none.</param>
    /// <param name="selected">Whether the item has a tick.</param>
    /// <param name="enabled">Whether the item can be chosen.</param>
    /// <returns>Whether it was chosen this frame.</returns>
    public static bool Item(string label, string? icon, string? shortcut = null, bool selected = false, bool enabled = true) =>
        Buttons.Rounded(() => ImGuiInternal.MenuItemEx(label, icon, Shortcut(shortcut), selected, enabled), _ => false, row: false);

    /// <summary>
    /// A shortcut as the platform says its keys: on a Mac, Ctrl is Cmd, as Dear ImGui swaps the two there, and Alt is
    /// Option; elsewhere as it is written.
    /// </summary>
    public static string? Shortcut(string? keys) => keys is not null && OperatingSystem.IsMacOS() ? OnMac(keys) : keys;

    /// <summary>A shortcut as a Mac says its keys: <c>Ctrl+Alt+P</c> as <c>Cmd+Option+P</c>.</summary>
    public static string OnMac(string keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return string.Join('+', keys.Split('+').Select(key => key switch
        {
            "Ctrl" => "Cmd",
            "Alt" => "Option",
            _ => key,
        }));
    }

}
