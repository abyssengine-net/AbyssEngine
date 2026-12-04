using System.Runtime.InteropServices;
using Abyss.DearImGui;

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
/// <c>ErrorRecoveryTryToRecoverState</c> (<c>imgui_internal.h</c> at <c>v1.93.1-docking</c>, lines 1530
/// and 4213-4214), which is what its <c>EndFrame</c> does for a whole frame and what it offers callers
/// whose code throws; both of the internal header - see <see cref="DockLayout"/> for what depending on
/// internal API means here.
/// </remarks>
public static unsafe class Recovery
{
    /// <summary>How deep each of the library's stacks was, as its <c>ImGuiErrorRecoveryState</c> says.</summary>
    public struct State : IEquatable<State>
    {
        internal ImGuiErrorRecoveryState Sizes;

        /// <inheritdoc/>
        public readonly bool Equals(State other) => Bytes(in this).SequenceEqual(Bytes(in other));

        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is State other && Equals(other);

        /// <inheritdoc/>
        public override readonly int GetHashCode()
        {
            var hash = default(HashCode);
            hash.AddBytes(Bytes(in this));
            return hash.ToHashCode();
        }

        private static ReadOnlySpan<byte> Bytes(in State state) => MemoryMarshal.AsBytes(new ReadOnlySpan<State>(in state));

        /// <summary>Whether the two are as deep as each other in every stack.</summary>
        public static bool operator ==(State left, State right) => left.Equals(right);

        /// <summary>Whether the two differ in how deep any stack is.</summary>
        public static bool operator !=(State left, State right) => !left.Equals(right);
    }

    /// <summary>Notes how deep each of the library's stacks is now. Inside a frame.</summary>
    public static State Store()
    {
        State state = default;
        ImGuiNative.igErrorRecoveryStoreState(&state.Sizes);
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
            ImGuiNative.igErrorRecoveryTryToRecoverState(&state.Sizes);
        }
        finally
        {
            io.ConfigErrorRecoveryEnableAssert = asserts;
            io.ConfigErrorRecoveryEnableTooltip = tooltip;
        }
    }

}
