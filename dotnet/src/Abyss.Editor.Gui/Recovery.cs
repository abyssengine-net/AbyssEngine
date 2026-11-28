using System.Runtime.InteropServices;
using ImGuiNET;

namespace Abyss.Editor.Gui;

/// <summary>
/// What a panel had begun, pushed and opened, noted before it draws and put back when its drawing
/// throws, so the frame goes on and the panels after it are drawn.
/// </summary>
/// <remarks>
/// <b>The library's own recovery, from its internal header.</b> Dear ImGui keeps how deep each of its
/// stacks is - windows, ids, trees, colors, style values, fonts, focus scopes, groups, item flags,
/// popups, disabled blocks - in an <c>ImGuiErrorRecoveryState</c>, notes it with
/// <c>ErrorRecoveryStoreState</c> and ends, pops and closes back down to it with
/// <c>ErrorRecoveryTryToRecoverState</c> (<c>imgui_internal.h</c> at <c>v1.91.6-docking</c>, lines 1293
/// and 3772-3773), which is what its <c>EndFrame</c> does for a whole frame and what it offers callers
/// whose code throws. The binding generates no wrapper for either; the native library exports both,
/// as it does the dock builder - see <see cref="DockLayout"/> for what depending on internal API means
/// here.
/// </remarks>
public static unsafe partial class Recovery
{
    private const string Library = "cimgui";

    /// <summary>How deep each of the library's stacks was: eleven <see cref="short"/>s, twenty-two bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct State : IEquatable<State>
    {
        private const int Count = 11;
        private fixed short _sizes[Count];

        /// <inheritdoc/>
        public readonly bool Equals(State other)
        {
            for (int index = 0; index < Count; index++)
            {
                if (_sizes[index] != other._sizes[index])
                {
                    return false;
                }
            }

            return true;
        }

        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is State other && Equals(other);

        /// <inheritdoc/>
        public override readonly int GetHashCode()
        {
            var hash = default(HashCode);
            for (int index = 0; index < Count; index++)
            {
                hash.Add(_sizes[index]);
            }

            return hash.ToHashCode();
        }

        /// <summary>Whether the two are as deep as each other in every stack.</summary>
        public static bool operator ==(State left, State right) => left.Equals(right);

        /// <summary>Whether the two differ in how deep any stack is.</summary>
        public static bool operator !=(State left, State right) => !left.Equals(right);
    }

    /// <summary>Notes how deep each of the library's stacks is now. Inside a frame.</summary>
    public static State Store()
    {
        State state;
        igErrorRecoveryStoreState(&state);
        return state;
    }

    /// <summary>
    /// Ends, pops and closes everything begun, pushed and opened since <paramref name="state"/> was
    /// noted, as a throw left it. The library says each one it ends, by an assertion and a tooltip of
    /// its own unless told not to; neither is wanted for a throw the editor reports itself, so both are
    /// off while it recovers. Inside a frame.
    /// </summary>
    public static void Recover(State state)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        bool asserts = io.ConfigErrorRecoveryEnableAssert;
        bool tooltip = io.ConfigErrorRecoveryEnableTooltip;
        io.ConfigErrorRecoveryEnableAssert = false;
        io.ConfigErrorRecoveryEnableTooltip = false;
        try
        {
            igErrorRecoveryTryToRecoverState(&state);
        }
        finally
        {
            io.ConfigErrorRecoveryEnableAssert = asserts;
            io.ConfigErrorRecoveryEnableTooltip = tooltip;
        }
    }

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void igErrorRecoveryStoreState(State* state);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void igErrorRecoveryTryToRecoverState(State* state);
}
