using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// A project's own words as the editor shows them: their characters asked of the fallbacks (see
/// <see cref="GuiRuntime.Want"/>), and Arabic and Hebrew in the order they read (see <see cref="TextOrder"/>).
/// </summary>
public static class ShownText
{
    /// <summary>The text box being typed in, by its id, whose text is left as typed.</summary>
    private static uint s_editing;

    /// <summary>
    /// <paramref name="text"/> as it is to be drawn: its characters asked for, and Arabic and Hebrew
    /// joined and in the order they read. For a label, a name or a row, not for what a box edits.
    /// </summary>
    public static string Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        GuiRuntime.Want(text);
        return TextOrder.Visual(text);
    }

    /// <summary>
    /// Before a text box: asks for its text's characters, and where the text has Arabic or Hebrew and
    /// is not being typed in, draws the box's own text clear, for <see cref="EndBox"/> to draw it as it
    /// reads over the box.
    /// </summary>
    /// <param name="label">The box's label, which its id is made of.</param>
    /// <param name="text">What it holds.</param>
    /// <returns>Whether its text is drawn over it, to be given to <see cref="EndBox"/>.</returns>
    /// <remarks>
    /// While typed in, a box keeps the order it is typed in, letters apart, as that is the order the
    /// caret moves through and the order the text is kept in.
    /// </remarks>
    public static bool BeginBox(string label, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        GuiRuntime.Want(text);
        bool covered = ImGui.GetID(label) != s_editing && TextOrder.NeedsOrder(text);
        if (covered)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, 0u);
        }

        return covered;
    }

    /// <summary>
    /// After a text box begun with <see cref="BeginBox"/>: draws its text as it reads over it, against
    /// its right where the text reads right to left, unless it is being typed in now.
    /// </summary>
    /// <param name="covered">What <see cref="BeginBox"/> gave.</param>
    /// <param name="text">What the box holds.</param>
    /// <param name="rightToLeft">Whether it reads right to left, as a cell of an Arabic column does whatever it starts with; by its first letter with a direction when not given.</param>
    public static void EndBox(bool covered, string text, bool? rightToLeft = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        uint id = ImGui.GetItemID();
        bool active = ImGui.IsItemActive();
        if (active)
        {
            s_editing = id;
        }
        else if (s_editing == id)
        {
            s_editing = 0;
        }

        if (!covered)
        {
            return;
        }

        ImGui.PopStyleColor();
        if (active)
        {
            return;
        }

        Vector2 padding = ImGui.GetStyle().FramePadding;
        Vector2 min = ImGui.GetItemRectMin() + padding;
        Vector2 max = ImGui.GetItemRectMax() - padding;
        bool backwards = rightToLeft ?? TextOrder.IsRightToLeft(text);
        string seen = TextOrder.Visual(text, backwards);
        float wide = ImGui.CalcTextSize(seen).X;
        float x = backwards ? MathF.Max(min.X, max.X - wide) : min.X;
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(min, max, true);
        draw.AddText(new Vector2(MathF.Floor(x), min.Y), ImGui.GetColorU32(ImGuiCol.Text), seen);
        draw.PopClipRect();
    }
}
