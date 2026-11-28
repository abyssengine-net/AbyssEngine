using System.Numerics;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// F1, which opens the manual's page of what the pointer is over: a component's section in the Inspector, else the
/// panel or window, else the one focused, else the manual's first page. The chords run before the panels draw, so it
/// is what the last frame had under the pointer.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The panel or window the pointer was over at the last frame, by its title, and this frame's so far.</summary>
    private string? _helpPanel, _helpPanelNext;

    /// <summary>The panel or window focused at the last frame, by its title, and this frame's so far.</summary>
    private string? _helpFocused, _helpFocusedNext;

    /// <summary>Whether the pointer was over a component's section in the Inspector at the last frame, and this frame's so far.</summary>
    private bool _helpOnComponent, _helpOnComponentNext;

    /// <summary>The page of that component, null for one with none; and this frame's so far.</summary>
    private Uri? _helpComponent, _helpComponentNext;

    /// <summary>
    /// The page F1 opens now: of the component the pointer was over at the last frame, where it has one; else of the
    /// panel or window it was over, or the one focused; else the manual's first page.
    /// </summary>
    internal Uri HelpPage =>
        (_helpOnComponent ? _helpComponent : null)
        ?? ((_helpPanel ?? _helpFocused) is { } panel ? ManualViewModel.PageOfPanel(panel) : ManualViewModel.AddressOf(ManualViewModel.Home));

    /// <summary>Notes the panel or window being drawn, by its title, as the one under the pointer or focused.</summary>
    private void Helped(string title)
    {
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows))
        {
            _helpPanelNext = title;
        }

        if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
        {
            _helpFocusedNext = title;
        }
    }

    /// <summary>Notes a component's section, from its header's corner to where it ends, as under the pointer where it is.</summary>
    private void HelpedComponent(Uri? page, Vector2 min, Vector2 max)
    {
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows) && ImGui.IsMouseHoveringRect(min, max))
        {
            _helpOnComponentNext = true;
            _helpComponentNext = page;
        }
    }

    /// <summary>
    /// F1, but while somebody types, or the playing game has the keys, where it may be the game's own; the last
    /// frame's notes first taken as this frame's to read, the panels yet to draw.
    /// </summary>
    private void HelpChord()
    {
        (_helpPanel, _helpPanelNext) = (_helpPanelNext, null);
        (_helpFocused, _helpFocusedNext) = (_helpFocusedNext, null);
        (_helpOnComponent, _helpOnComponentNext) = (_helpOnComponentNext, false);
        (_helpComponent, _helpComponentNext) = (_helpComponentNext, null);

        ImGuiIOPtr io = ImGui.GetIO();
        if (io.WantTextInput || io.KeyCtrl || io.KeyShift || io.KeyAlt || GameHasKeyboard)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.F1, false))
        {
            _editor.Manual.Open(HelpPage);
        }
    }
}
