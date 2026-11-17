using System.Numerics;
using System.Runtime.InteropServices;
using ImGuiNET;

namespace Abyss.Editor.Gui;

/// <summary>
/// Builds a default arrangement of docked panels.
/// </summary>
/// <remarks>
/// <para>
/// <b>These functions are Dear ImGui's, and the binding does not expose them.</b> The dock builder
/// lives in the library's internal header, so ImGui.NET generates no wrapper for it — but the
/// native library it ships exports the symbols, because that is what its C wrapper does with every
/// function it is pointed at. So they are declared here.
/// </para>
/// <para>
/// <b>Why that is worth doing rather than shipping an ini file.</b> The alternative is to write out
/// the settings document the library would have saved, which means inventing dock node
/// identifiers, parent links and split ratios by hand and keeping them consistent — a format with
/// no compiler behind it, describing a tree, maintained in a string literal. This is a dozen
/// calls that say what the arrangement is, and the library computes the identifiers.
/// </para>
/// <para>
/// <b>What is being depended on, stated plainly.</b> These are internal API and upstream says so:
/// they may change between versions without a deprecation. The package version is pinned, the
/// surface used is six functions, and the failure mode if one ever changes is a missing export at
/// startup rather than a silent misbehavior. That is a smaller thing to own than a hand-written
/// tree format.
/// </para>
/// </remarks>
public sealed partial class DockLayout
{
    private const string Library = "cimgui";

    /// <summary>
    /// The flag that says a node occupies space inside a window rather than floating.
    /// </summary>
    /// <remarks>
    /// Written out because it is an internal flag and the binding's public enum does not have it —
    /// <c>ImGuiDockNodeFlags_DockSpace</c>, bit ten. Without it the root node becomes a window of
    /// its own and the panels dock into thin air.
    /// </remarks>
    private const ImGuiDockNodeFlags IsDockSpace = (ImGuiDockNodeFlags)(1 << 10);

    private readonly uint _root;

    private DockLayout(uint root) => _root = root;

    /// <summary>The identifier the dock space is known by.</summary>
    /// <remarks>
    /// Hashed from a name rather than chosen, because everything else that refers to a node —
    /// including the settings file the library writes afterwards — uses the same hash. Passing an
    /// arbitrary number would work until somebody else picked the same one.
    /// </remarks>
    public static uint SpaceId(string name) => ImGui.GetID(name);

    /// <summary>
    /// Throws away whatever arrangement a dock space has and starts an empty one of that size.
    /// </summary>
    /// <remarks>
    /// Called when there is no saved arrangement to restore, and when somebody asks for the
    /// default back. It must run inside a frame, because a node's size comes from the space it is
    /// in and there is no space between frames.
    /// </remarks>
    public static DockLayout Rebuild(uint dockspace, Vector2 size)
    {
        igDockBuilderRemoveNode(dockspace);
        igDockBuilderAddNode(dockspace, IsDockSpace);
        igDockBuilderSetNodeSize(dockspace, size);

        return new DockLayout(dockspace);
    }

    /// <summary>
    /// Cuts a strip off one side of <paramref name="node"/> and returns it.
    /// </summary>
    /// <remarks>
    /// <paramref name="node"/> is updated to what is left, which is what makes a sequence of these
    /// read like the arrangement it produces: take a strip off the left, then off the right of
    /// what remains, then off the bottom of that.
    /// </remarks>
    /// <param name="node">The node to cut, replaced by the remainder.</param>
    /// <param name="side">Which side to take the strip from.</param>
    /// <param name="ratio">How much of the node the strip takes, from zero to one.</param>
    /// <returns>The strip.</returns>
    public static uint Split(ref uint node, ImGuiDir side, float ratio)
    {
        uint strip = igDockBuilderSplitNode(node, side, ratio, out _, out uint remainder);
        node = remainder;
        return strip;
    }

    /// <summary>Puts a window in a node.</summary>
    /// <param name="window">The window's title, exactly as it is passed to <c>Begin</c>.</param>
    /// <param name="node">Where it goes.</param>
    public static void Dock(string window, uint node) => igDockBuilderDockWindow(window, node);

    /// <summary>Settles the arrangement.</summary>
    public void Finish() => igDockBuilderFinish(_root);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial uint igDockBuilderAddNode(uint nodeId, ImGuiDockNodeFlags flags);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void igDockBuilderRemoveNode(uint nodeId);

    /// <summary>
    /// The only one of these that is not a <c>LibraryImport</c>, and the reason is the size.
    /// </summary>
    /// <remarks>
    /// It takes a two-float vector <b>by value</b>, and how a pair of floats is passed differs
    /// between platforms — one general register on Windows, a floating-point register elsewhere.
    /// The source generator refuses to guess and says so; the older marshaller implements each
    /// platform's rule and gets it right. Declaring it this way is the fix rather than a fallback.
    /// </remarks>
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern void igDockBuilderSetNodeSize(uint nodeId, Vector2 size);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial uint igDockBuilderSplitNode(
        uint nodeId,
        ImGuiDir splitDirection,
        float ratioForNodeAtDirection,
        out uint atDirection,
        out uint atOpposite);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void igDockBuilderDockWindow(string window, uint nodeId);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static partial void igDockBuilderFinish(uint nodeId);
}
