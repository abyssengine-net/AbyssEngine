using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// The editor's number drags: Dear ImGui's, taking the same arguments, and while one is dragged the pointer that
/// reaches an edge of the screen comes back at the opposite one, so the number goes on changing however far it is
/// dragged (<see cref="GuiRuntime"/>'s wrapping). Every number drag of the editor's is one of these.
/// </summary>
public static class Drags
{
    /// <summary>Whether a number is dragged this frame. The runtime takes it as the frame ends.</summary>
    internal static bool Dragging { get; set; }

    /// <summary><c>ImGui.DragFloat</c>, its pointer wrapped while dragged.</summary>
    public static bool Float(string label, ref float v, float speed = 1f, float min = 0f, float max = 0f, string format = "%.3f", ImGuiSliderFlags flags = ImGuiSliderFlags.None) =>
        Wrapped(ImGui.DragFloat(label, ref v, speed, min, max, format, flags));

    /// <summary><c>ImGui.DragFloat2</c>, its pointer wrapped while dragged.</summary>
    public static bool Float2(string label, ref Vector2 v, float speed = 1f, float min = 0f, float max = 0f, string format = "%.3f", ImGuiSliderFlags flags = ImGuiSliderFlags.None) =>
        Wrapped(ImGui.DragFloat2(label, ref v, speed, min, max, format, flags));

    /// <summary><c>ImGui.DragInt</c>, its pointer wrapped while dragged.</summary>
    public static bool Int(string label, ref int v, float speed = 1f, int min = 0, int max = 0, string format = "%d", ImGuiSliderFlags flags = ImGuiSliderFlags.None) =>
        Wrapped(ImGui.DragInt(label, ref v, speed, min, max, format, flags));

    /// <summary><c>ImGui.DragInt2</c>, its pointer wrapped while dragged: <paramref name="v"/> the first of two.</summary>
    public static bool Int2(string label, ref int v, float speed = 1f, int min = 0, int max = 0, string format = "%d", ImGuiSliderFlags flags = ImGuiSliderFlags.None) =>
        Wrapped(ImGui.DragInt2(label, ref v, speed, min, max, format, flags));

    /// <summary><c>ImGui.DragInt4</c>, its pointer wrapped while dragged: <paramref name="v"/> the first of four.</summary>
    public static bool Int4(string label, ref int v, float speed = 1f, int min = 0, int max = 0, string format = "%d", ImGuiSliderFlags flags = ImGuiSliderFlags.None) =>
        Wrapped(ImGui.DragInt4(label, ref v, speed, min, max, format, flags));

    /// <summary><c>ImGui.DragScalar</c>, its pointer wrapped while dragged; a null format is the type's own.</summary>
    public static bool Scalar(string label, ImGuiDataType type, nint data, float speed = 1f, nint min = 0, nint max = 0, string? format = null, ImGuiSliderFlags flags = ImGuiSliderFlags.None) =>
        Wrapped(ImGui.DragScalar(label, type, data, speed, min, max, format!, flags));

    /// <summary>Notes the drag just drawn as the one under way: what the runtime wraps the pointer for.</summary>
    private static bool Wrapped(bool changed)
    {
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            Dragging = true;
        }

        return changed;
    }
}
