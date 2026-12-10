using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// The platform's input method for the interface's text boxes, which is how Japanese, Chinese and
/// Korean are typed: on in the window a box is typed in, what it offers listed under the caret, and
/// what it composes shown there until it commits it, when it is typed; off elsewhere, so a key is a
/// key for a shortcut.
/// </summary>
/// <remarks>
/// <para>
/// The library says where the caret of the box being typed in is, and in which viewport, through
/// <c>Platform_SetImeDataFn</c> as a frame ends, when that changed (Dear ImGui at
/// <c>v1.93.1-docking</c>, <c>imgui.cpp:6466-6476</c>, <c>imgui_widgets.cpp:5783-5791</c>). It
/// draws no composition: a platform's own text field draws it inline, and a Mac's input method
/// leaves it to the application.
/// </para>
/// <para>
/// A box for a number, or a password, gets none, as a browser's and a game's text fields do: a
/// number's digits are typed as keys, and a composed password would be shown before it is hidden.
/// </para>
/// </remarks>
public sealed unsafe partial class GuiRuntime
{
    /// <summary>
    /// What a box for a number or a password is made with, which gets no input method: the number
    /// boxes the library makes itself, a drag field typed in and <c>InputScalar</c>'s, are told by
    /// <c>LocalizeDecimalPoint</c> alone (imgui_widgets.cpp:3838 and :3903 at v1.93.1-docking).
    /// </summary>
    private const ImGuiInputTextFlags NoLetters =
        ImGuiInputTextFlags.Password
        | ImGuiInputTextFlags.CharsDecimal
        | ImGuiInputTextFlags.CharsHexadecimal
        | ImGuiInputTextFlags.CharsScientific
        | (ImGuiInputTextFlags)ImGuiInputTextFlagsPrivate.LocalizeDecimalPoint;

    /// <summary>The runtime the library's call reaches; one is current at a time, as a context is.</summary>
    private static GuiRuntime? s_typedInto;

    /// <summary>What the library last said of the box being typed in.</summary>
    private ImGuiPlatformImeData _caret;

    /// <summary>The window the input method was last turned on in, and its caret there; null for off.</summary>
    private (WindowId Window, Vector2 Caret)? _method;

    /// <summary>
    /// The window the input method is wanted in as the last frame ended, and the caret there, in the
    /// window's logical pixels; null for none. What the world is asked for, which turns it on where
    /// it has that window.
    /// </summary>
    internal (WindowId Window, Vector2 Caret)? InputMethodWanted { get; private set; }

    private void InstallInputMethod()
    {
        s_typedInto = this;
        ImGui.GetPlatformIO().Platform_SetImeDataFn =
            (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, ImGuiViewport*, ImGuiPlatformImeData*, void>)&OnSetImeData;
    }

    private void RemoveInputMethod()
    {
        if (ReferenceEquals(s_typedInto, this))
        {
            s_typedInto = null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnSetImeData(IntPtr context, ImGuiViewport* viewport, ImGuiPlatformImeData* data)
    {
        if (s_typedInto is { } gui && data != null)
        {
            gui._caret = *data;
        }
    }

    /// <summary>
    /// Turns the input method on in the window of a box being typed in that takes letters, its list
    /// under the caret's line, and off where none is; as a frame ends, once the library has said.
    /// </summary>
    private void TellInputMethod()
    {
        (WindowId Window, Vector2 Caret)? wanted = null;
        if (_caret.WantVisible != 0 && TakesLetters() && WindowOf(_caret.ViewportId) is { } window)
        {
            // The library says the caret from the desktop's corner where panels have windows of
            // their own, and from the main window's otherwise; its viewport's corner is the same.
            ImGuiViewport* viewport = ImGuiNative.igFindViewportByID(_caret.ViewportId);
            Vector2 corner = viewport == null ? Vector2.Zero : viewport->Pos;
            wanted = (window, _caret.InputPos - corner + new Vector2(0f, _caret.InputLineHeight));
        }

        InputMethodWanted = wanted;
        if (wanted == _method)
        {
            return;
        }

        // A window gone since is asked again the next frame, as one is there or not.
        _method = _world.SetInputMethod(wanted?.Window, wanted?.Caret ?? default) ? wanted : null;
    }

    /// <summary>Whether the box being typed in takes letters, which a number's and a password's do not.</summary>
    private static bool TakesLetters()
    {
        ImGuiInputTextState* state = ImGuiInternal.GetInputTextState(ImGuiInternal.GetActiveID()).NativePtr;
        return state == null || (state->Flags & NoLetters) == 0;
    }

    /// <summary>
    /// Draws what the input method is composing at the caret of the box being typed in, over what
    /// follows it, on the box's own ground and underlined as a platform's text field shows it, with
    /// the method's caret or the part it is choosing for; until it commits it, which the box has.
    /// </summary>
    private void DrawComposition()
    {
        if (_method is not { } method || _world.CompositionOf(method.Window) is not { } composed)
        {
            return;
        }

        ImGuiViewport* viewport = ImGuiNative.igFindViewportByID(_caret.ViewportId);
        if (viewport == null)
        {
            return;
        }

        ImDrawListPtr drawn = ImGui.GetForegroundDrawList(viewport);
        string text = composed.Text;

        // The library says the caret a pixel left of where it draws it, so Windows' input method
        // covers it (imgui_widgets.cpp:5781).
        Vector2 at = _caret.InputPos + new Vector2(1f, 0f);
        float line = _caret.InputLineHeight;
        Vector2 end = at + new Vector2(ImGui.CalcTextSize(text).X, line);
        float X(int units) => at.X + ImGui.CalcTextSize(text, 0, Math.Clamp(units, 0, text.Length)).X;

        drawn.AddRectFilled(at, end, ImGui.GetColorU32(ImGuiCol.WindowBg));
        drawn.AddRectFilled(at, end, ImGui.GetColorU32(ImGuiCol.FrameBg));
        if (composed.CaretStart >= 0 && composed.CaretEnd > composed.CaretStart)
        {
            drawn.AddRectFilled(
                new Vector2(X(composed.CaretStart), at.Y),
                new Vector2(X(composed.CaretEnd), end.Y),
                ImGui.GetColorU32(ImGuiCol.TextSelectedBg));
        }

        uint ink = ImGui.GetColorU32(ImGuiCol.Text);
        drawn.AddText(at, ink, text);
        drawn.AddLine(new Vector2(at.X, end.Y - 1f), new Vector2(end.X, end.Y - 1f), ink);
        if (composed.CaretStart >= 0 && composed.CaretEnd == composed.CaretStart)
        {
            float x = X(composed.CaretStart);
            drawn.AddLine(new Vector2(x, at.Y), new Vector2(x, end.Y), ImGui.GetColorU32(ImGuiCol.InputTextCursor));
        }
    }
}
