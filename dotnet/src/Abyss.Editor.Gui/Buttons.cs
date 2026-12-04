using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// The editor's buttons, with their content centered however narrow they are: the only way the
/// editor makes a button.
/// </summary>
/// <remarks>
/// <para>
/// Dear ImGui places a button's label in the space its frame padding leaves, centered if it fits and
/// at the left edge otherwise (Dear ImGui <c>v1.93.1-docking</c>, <c>imgui_widgets.cpp:801</c> and
/// <c>:823</c>, and <c>imgui.cpp:4129-4132</c>). The editor's padding is eight pixels a side
/// (<see cref="GuiStyle"/>), so a square button a line tall (23 pixels at the editor's size) has seven
/// pixels of room for an icon with a fifteen-pixel advance, which then starts eight pixels in, three
/// or four right of center. A button wide enough is centered by the icon's advance, a pixel wider
/// than the box Phosphor centers the icon in.
/// </para>
/// <para>
/// So no editor button is the library's own. An icon-only button has no label, and the icon is drawn
/// over it centered on that box, as the project browser's large icons are (<see cref="Icon"/>); any
/// other button too wide for its padded space has the padding narrowed to center it
/// (<see cref="Text"/>). The editor's tests hold every panel button to these
/// (<c>ButtonsAreTheEditorsOwnTests</c>).
/// </para>
/// </remarks>
public static partial class Buttons
{
    /// <summary>A button that is <paramref name="icon"/>, in the text's color, centered.</summary>
    /// <param name="id">What tells the button from the others in its window; not shown.</param>
    /// <param name="icon">One of <see cref="Icons"/>.</param>
    /// <param name="size">How big the button is; a height of zero is a line's, as a labeled button's.</param>
    /// <returns>Whether it was pressed this frame.</returns>
    public static bool Icon(string id, string icon, Vector2 size)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(icon);

        bool pressed = ImGui.Button("##" + id, size);

        // The text's color as the library would have drawn the label in it: what was pushed, and
        // faded while disabled.
        Vector2 middle = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2f;
        GuiRuntime.DrawTextIcon(ImGui.GetWindowDrawList(), icon, middle, ImGui.GetColorU32(ImGuiCol.Text));
        return pressed;
    }

    /// <summary>
    /// A button labeled <paramref name="label"/> - words, an icon and words, or an icon alone -
    /// with what it shows in its middle: an icon alone as <see cref="Icon"/> draws it, and anything
    /// too wide for the room the padding leaves with the padding narrowed to center it.
    /// </summary>
    /// <param name="label">What it shows, and after <c>##</c> what tells it from the others, as the library's.</param>
    /// <param name="size">How big it is; zero for as wide, or as tall, as its label makes it.</param>
    /// <returns>Whether it was pressed this frame.</returns>
    public static bool Text(string label, Vector2 size = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);

        if (LoneIcon(label) is { } icon)
        {
            return Icon(label, icon, size);
        }

        float wide = ImGui.CalcTextSize(label, true).X;
        Vector2 padding = ImGui.GetStyle().FramePadding;
        if (size.X <= 0f || wide + (padding.X * 2f) <= size.X)
        {
            return ImGui.Button(label, size);
        }

        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(MathF.Max(0f, MathF.Floor((size.X - wide) / 2f)), padding.Y));
        bool pressed = ImGui.Button(label, size);
        ImGui.PopStyleVar();
        return pressed;
    }

    /// <summary>
    /// A small button - no taller than a line of text, as the library's <c>SmallButton</c> - with
    /// what it shows in its middle: an icon alone drawn centered on its picture.
    /// </summary>
    /// <param name="label">What it shows, and after <c>##</c> what tells it from the others.</param>
    /// <returns>Whether it was pressed this frame.</returns>
    public static bool Small(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);

        if (LoneIcon(label) is not { } icon)
        {
            return ImGui.SmallButton(label);
        }

        Vector2 padding = ImGui.GetStyle().FramePadding;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(padding.X, 0f));
        bool pressed = Icon(label, icon, new Vector2(ImGui.CalcTextSize(icon).X + (padding.X * 2f), 0f));
        ImGui.PopStyleVar();
        return pressed;
    }

    /// <summary>
    /// A selectable that is <paramref name="icon"/>, centered on its picture - a grip a row is dragged
    /// by - where the library would put it at the selectable's left.
    /// </summary>
    /// <param name="id">What tells it from the others in its window; not shown.</param>
    /// <param name="icon">One of <see cref="Icons"/>.</param>
    /// <param name="selected">Whether it is drawn picked.</param>
    /// <param name="flags">The library's flags for it.</param>
    /// <param name="size">How big it is.</param>
    /// <returns>Whether it was clicked this frame.</returns>
    public static bool IconSelectable(string id, string icon, bool selected, ImGuiSelectableFlags flags, Vector2 size)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentException.ThrowIfNullOrEmpty(icon);

        bool clicked = Selectable("##" + id, selected, flags, size);
        Vector2 middle = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2f;
        GuiRuntime.DrawTextIcon(ImGui.GetWindowDrawList(), icon, middle, ImGui.GetColorU32(ImGuiCol.Text));
        return clicked;
    }

    /// <summary>
    /// A selectable whose highlight, picked or under the pointer, has the corners a frame has, where
    /// the library draws it square, its style's SelectableRounding being zero, which it advises against
    /// changing (Dear ImGui at <c>v1.93.1-docking</c>, <c>imgui_widgets.cpp:7688-7689</c>, <c>imgui.h:2469</c>):
    /// the library's own drawn with its highlight's colors made clear, and the highlight drawn under
    /// it in those colors, over the same rectangle, rounded as <see cref="ImGuiStyle.FrameRounding"/>
    /// says. The editor's every selectable; see <see cref="Rounded"/>.
    /// </summary>
    /// <param name="label">What it shows, and what tells it from the others after any <c>##</c>.</param>
    /// <returns>Whether it was clicked this frame.</returns>
    public static bool Selectable(string label) => Selectable(label, false, ImGuiSelectableFlags.None, Vector2.Zero);

    /// <inheritdoc cref="Selectable(string)"/>
    /// <param name="label">What it shows, and what tells it from the others after any <c>##</c>.</param>
    /// <param name="selected">Whether it is drawn picked.</param>
    public static bool Selectable(string label, bool selected) => Selectable(label, selected, ImGuiSelectableFlags.None, Vector2.Zero);

    /// <inheritdoc cref="Selectable(string)"/>
    /// <param name="label">What it shows, and what tells it from the others after any <c>##</c>.</param>
    /// <param name="selected">Whether it is drawn picked.</param>
    /// <param name="flags">The library's flags for it.</param>
    public static bool Selectable(string label, bool selected, ImGuiSelectableFlags flags) => Selectable(label, selected, flags, Vector2.Zero);

    /// <summary>
    /// A row of a list down a pane's side, a frame tall - Build Settings' platforms, Project Settings'
    /// pages: highlighted from one side of the pane to the other, its words set in from its left as a
    /// frame's are, level with a header's above them.
    /// </summary>
    /// <param name="label">What it shows, and what tells it from the others after any <c>##</c>.</param>
    /// <param name="selected">Whether it is drawn picked.</param>
    /// <returns>Whether it was clicked this frame.</returns>
    public static bool PaneRow(string label, bool selected)
    {
        // In by a frame's padding, and widened each way by half the spacing (imgui_widgets.cpp:7571-7576),
        // which twice the padding takes back out to the pane's side.
        ImGuiStylePtr style = ImGui.GetStyle();
        float inset = style.FramePadding.X;
        ImGui.Indent(inset);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(inset * 2f, style.ItemSpacing.Y));
        try
        {
            return Selectable(label, selected, ImGuiSelectableFlags.None, new Vector2(0f, ImGui.GetFrameHeight()));
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.Unindent(inset);
        }
    }

    /// <summary>
    /// A row of a tree down a panel - the hierarchy's entities, the Project panel's folders -
    /// highlighted square, where the editor's other rows are rounded: picked rows one under another
    /// meet as one block.
    /// </summary>
    /// <param name="label">What it shows, and what tells it from the others after any <c>##</c>.</param>
    /// <param name="selected">Whether it is drawn picked.</param>
    /// <param name="flags">The library's flags for it.</param>
    /// <returns>Whether it was clicked this frame.</returns>
    public static bool TreeRow(string label, bool selected, ImGuiSelectableFlags flags) =>
        Selectable(label, selected, flags, Vector2.Zero, square: true);

    /// <inheritdoc cref="Selectable(string)"/>
    /// <param name="label">What it shows, and what tells it from the others after any <c>##</c>.</param>
    /// <param name="selected">Whether it is drawn picked.</param>
    /// <param name="flags">The library's flags for it.</param>
    /// <param name="size">How big it is; zero for as wide as there is room and a line tall.</param>
    public static bool Selectable(string label, bool selected, ImGuiSelectableFlags flags, Vector2 size) =>
        Selectable(label, selected, flags, size, square: false);

    private static bool Selectable(string label, bool selected, ImGuiSelectableFlags flags, Vector2 size, bool square)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);

        // A row across a table's columns is highlighted in the table's background, under them all.
        bool row = (flags & ImGuiSelectableFlags.SpanAllColumns) != 0 && ImGui.TableGetColumnCount() > 0;

        // A row taller than a line, a frame tall beside a list's fields say, has its words in its middle, as a
        // frame has, where the library puts them at its top: by the style's SelectableTextAlign (imgui_widgets.cpp:7710), whose height is 0.
        bool tall = size.Y > ImGui.GetTextLineHeight();
        if (tall)
        {
            ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(ImGui.GetStyle().SelectableTextAlign.X, 0.5f));
        }

        try
        {
            return Rounded(() => ImGui.Selectable(label, selected, flags, size), _ => selected, row, square);
        }
        finally
        {
            if (tall)
            {
                ImGui.PopStyleVar();
            }
        }
    }

    /// <summary>
    /// A menu's item, highlighted under the pointer with a frame's corners, where the library draws a
    /// selectable's highlight square (<c>imgui_widgets.cpp:9827</c> and <c>:9844</c>); its tick is the
    /// library's as ever. See <see cref="Rounded"/>.
    /// </summary>
    /// <param name="label">What it says.</param>
    /// <param name="shortcut">The keys said beside it; null for none.</param>
    /// <param name="selected">Whether it is ticked.</param>
    /// <param name="enabled">Whether it can be picked.</param>
    /// <returns>Whether it was picked this frame.</returns>
    public static bool MenuItem(string label, string? shortcut = null, bool selected = false, bool enabled = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        return Rounded(() => ImGui.MenuItem(label, shortcut, selected, enabled), _ => false, row: false);
    }

    /// <summary>
    /// A menu, its label highlighted under the pointer and while it is open with a frame's corners,
    /// where the library draws it square (<c>imgui_widgets.cpp:9606</c> and <c>:9623</c>). The library
    /// gives back the label as the last item when it opens the menu (<c>:9752-9754</c>), so it is found
    /// as one that does not. See <see cref="Rounded"/>; <see cref="ImGui.EndMenu"/> as ever where it is open.
    /// </summary>
    /// <param name="label">What it says.</param>
    /// <param name="enabled">Whether it can be opened.</param>
    /// <returns>Whether it is open, its items to be drawn.</returns>
    public static bool BeginMenu(string label, bool enabled = true)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        return Rounded(() => ImGui.BeginMenu(label, enabled), open => open, row: false);
    }

    /// <summary>
    /// A tree node, highlighted under the pointer and where its flags say it is picked with a frame's
    /// corners, where the library draws an unframed one's highlight square
    /// (<c>imgui_widgets.cpp:7293-7297</c>); a framed one is the library's own, its frame rounded
    /// already. See <see cref="Rounded"/>; <see cref="ImGui.TreePop"/> as ever where it is open.
    /// </summary>
    /// <param name="label">What it says, and what tells it from the others after any <c>##</c>.</param>
    /// <param name="flags">The library's flags for it.</param>
    /// <returns>Whether it is open.</returns>
    public static bool TreeNode(string label, ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.None)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        return (flags & ImGuiTreeNodeFlags.Framed) != 0
            ? ImGui.TreeNodeEx(label, flags)
            : Rounded(() => ImGui.TreeNodeEx(label, flags), _ => (flags & ImGuiTreeNodeFlags.Selected) != 0, row: false);
    }

    /// <summary>
    /// Draws an item the library highlights with its header colors, with those colors cleared, and draws
    /// the highlight under it instead, with rounded corners like a frame, in the library's colors for
    /// pressed, hovered and selected, over the item's rectangle.
    /// </summary>
    /// <remarks>
    /// The highlight goes on a draw channel of its own, split from the window's and merged back here; for
    /// a row spanning a table's columns it goes in the table's background under every column, where the
    /// library draws such a row's (<c>imgui_widgets.cpp:7613</c> and <c>:7703</c>), since a column's own
    /// channel would be clipped to the column or merged over the others (<c>imgui_tables.cpp:2820-2825</c>).
    /// </remarks>
    /// <param name="item">Draws the item and returns its result.</param>
    /// <param name="picked">Whether, given that result, it is drawn selected.</param>
    /// <param name="row">Whether it is a row spanning a table's columns.</param>
    /// <param name="square">Whether its highlight has square corners instead, as for a tree row; see <see cref="TreeRow"/>.</param>
    internal static bool Rounded(Func<bool> item, Func<bool, bool> picked, bool row, bool square = false)
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        float rounding = square ? 0f : ImGui.GetStyle().FrameRounding;
        if (!row)
        {
            draw.ChannelsSplit(2);
            draw.ChannelsSetCurrent(1);
        }

        ImGui.PushStyleColor(ImGuiCol.Header, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, Vector4.Zero);
        bool said = item();
        ImGui.PopStyleColor(3);

        // The item under the pointer, not only one whose rectangle it is in: the library widens a
        // selectable by half the spacing above and below (imgui_widgets.cpp:7571-7576), which in a
        // table's rows of cell padding overlaps the next row's, and IsItemHovered says yes to both
        // there, where only the first takes the pointer and a click.
        bool hovered = ImGui.IsItemHovered() && ImGuiInternal.GetHoveredID() == ImGui.GetItemID();
        if (hovered || picked(said))
        {
            ImGuiCol color = hovered && ImGui.IsItemActive() ? ImGuiCol.HeaderActive : hovered ? ImGuiCol.HeaderHovered : ImGuiCol.Header;
            Vector2 min = ImGui.GetItemRectMin();
            Vector2 max = ImGui.GetItemRectMax();
            if (row)
            {
                ImGuiInternal.TablePushBackgroundChannel();
                draw.AddRectFilled(min, max, ImGui.GetColorU32(color), rounding);
                ImGuiInternal.TablePopBackgroundChannel();
            }
            else
            {
                // Within what the window shows: the library widens a selectable by half its spacing each way
                // (imgui_widgets.cpp:7571-7576), past the edges of a pane with no padding - a list down a
                // window's side - where its corners would be cut off square. Above and below, only by that
                // much, so a row the window has scrolled part of out of sight is cut off where the window ends.
                Vector2 shownMin = draw.GetClipRectMin();
                Vector2 shownMax = draw.GetClipRectMax();
                float slack = ImGui.GetStyle().ItemSpacing.Y;
                min.X = MathF.Max(min.X, shownMin.X);
                max.X = MathF.Min(max.X, shownMax.X);
                if (min.Y < shownMin.Y && shownMin.Y - min.Y <= slack)
                {
                    min.Y = shownMin.Y;
                }

                if (max.Y > shownMax.Y && max.Y - shownMax.Y <= slack)
                {
                    max.Y = shownMax.Y;
                }

                draw.ChannelsSetCurrent(0);
                draw.AddRectFilled(min, max, ImGui.GetColorU32(color), rounding);
            }
        }

        if (!row)
        {
            draw.ChannelsMerge();
        }

        return said;
    }

    /// <summary>
    /// The icon a label shows and nothing else - one of Phosphor's characters, which are all in the
    /// Private Use Area, before any <c>##</c> - or null for a label that shows words.
    /// </summary>
    public static string? LoneIcon(string label)
    {
        ArgumentNullException.ThrowIfNull(label);

        int hidden = label.IndexOf("##", StringComparison.Ordinal);
        string shown = hidden < 0 ? label : label[..hidden];
        return shown.Length == 1 && char.GetUnicodeCategory(shown[0]) == UnicodeCategory.PrivateUse ? shown : null;
    }
}
