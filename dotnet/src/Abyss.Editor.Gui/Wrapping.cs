using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// A number dragged past an edge of its window: the pointer comes back at the opposite edge, and the number goes on
/// changing as though it had gone on.
/// </summary>
/// <remarks>
/// <para>
/// Dear ImGui changes a dragged number by how far the pointer moved since the last frame (<c>DragBehaviorT</c>, from
/// <c>io.MouseDelta</c>, imgui_widgets.cpp at <c>v1.93.1-docking</c>), so the jump itself must not reach it: the pointer
/// it is given is the system's moved back by every jump taken, which goes on past the window's edge as the system's
/// cannot. A jump is added once the system's pointer is seen nearer where it was sent than where it was: the system
/// may say where it is a frame or two later than it moved, and a jump added early would drag the number back for
/// those frames. As the button is let go, the interface is given the system's pointer again.
/// </para>
/// <para>
/// Only with panels in windows of their own, where the pointer is read from the desktop, as it is moved there; the
/// engine's snapshot would say where it is only once the system's event about the move arrived.
/// </para>
/// </remarks>
public sealed unsafe partial class GuiRuntime
{
    /// <summary>How near an edge, in points, the pointer is taken to have reached it: a screen's edge stops it on its last pixel.</summary>
    private const float WrapEdge = 2f;

    /// <summary>How far in from the opposite edge, in points, the pointer comes back: past <see cref="WrapEdge"/>, so it does not go back at once.</summary>
    private const float WrapIn = 8f;

    /// <summary>What the pointer the interface is given is moved by from the system's: the jumps the drag under way has taken, back.</summary>
    private Vector2 _wrapped;

    /// <summary>A jump of the system's pointer asked for and not yet seen, in the interface's coordinates; null for none.</summary>
    private (Vector2 From, Vector2 To)? _jump;

    /// <summary>
    /// Moves the system's pointer to a point in the interface's coordinates, saying whether it could: on the desktop,
    /// through the platform, unless a test says. Nothing where the editor's main window is not a real one.
    /// </summary>
    public Func<Vector2, bool> MovePointer { get; set; }

    /// <summary>The pointer the interface is given: the system's, moved back by the jumps of the drag under way.</summary>
    /// <param name="system">Where the system has it, in the interface's coordinates; <see cref="Nowhere"/> for nowhere.</param>
    private Vector2 Wrapped(Vector2 system)
    {
        if (system == Nowhere)
        {
            return system;
        }

        if (_jump is { } jump && Vector2.DistanceSquared(system, jump.To) < Vector2.DistanceSquared(system, jump.From))
        {
            _wrapped += jump.From - jump.To;
            _jump = null;
        }

        return system + _wrapped;
    }

    /// <summary>
    /// As the frame ends: where a number is dragged and the pointer has reached an edge of the window the number is
    /// in, sends it to the opposite edge; with none dragged, gives the interface the system's pointer again.
    /// </summary>
    private void Wrap()
    {
        uint? dragged = Drags.Dragged;
        Drags.Dragged = null;
        ImGuiIOPtr io = ImGui.GetIO();
        if (dragged is not { } id || !_viewports || !ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            _wrapped = Vector2.Zero;
            _jump = null;
            return;
        }

        ImGuiViewport* viewport = ImGuiNative.igFindViewportByID(id);
        if (_jump is not null || viewport == null || io.MousePos == Nowhere)
        {
            return;
        }

        Vector2 system = io.MousePos - _wrapped;
        Vector2 min = viewport->Pos;
        Vector2 max = viewport->Pos + viewport->Size;
        Vector2 to = new(Across(system.X, min.X, max.X), Across(system.Y, min.Y, max.Y));
        if (to != system && MovePointer(to))
        {
            _jump = (system, to);
        }
    }

    /// <summary>Where a coordinate at or past one edge, from <paramref name="min"/> to <paramref name="max"/>, comes back: in from the other; the same where it is between them.</summary>
    private static float Across(float at, float min, float max) =>
        at <= min + WrapEdge ? max - WrapIn : at >= max - WrapEdge ? min + WrapIn : at;

    /// <summary>Moves the desktop's pointer to a point in the interface's coordinates, through the platform: Windows', a Mac's or X11's.</summary>
    private bool MoveOnDesktop(Vector2 at)
    {
        if (_primary is not { Created: true })
        {
            return false;
        }

        Vector2 physical = at * _scale;
        return OperatingSystem.IsWindows() ? Desktop.MoveCursor(physical)
            : OperatingSystem.IsMacOS() ? MacDesktop.MoveCursor(physical, _scale)
            : OperatingSystem.IsLinux() && X11Desktop.MoveCursor(physical);
    }
}
