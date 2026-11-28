using System.Numerics;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Builds a default arrangement of docked panels.
/// </summary>
/// <remarks>
/// <para>
/// <b>These functions are Dear ImGui's internal header's</b>, which the binding has as
/// <see cref="ImGuiInternal"/>: the dock builder.
/// </para>
/// <para>
/// <b>Why that is worth doing rather than shipping an ini file.</b> The alternative is to write out
/// the settings document the library would have saved, which means inventing dock node
/// identifiers, parent links and split ratios by hand and keeping them consistent - a format with
/// no compiler behind it, describing a tree, maintained in a string literal. This is a dozen
/// calls that say what the arrangement is, and the library computes the identifiers.
/// </para>
/// <para>
/// <b>What is being depended on, stated plainly.</b> These are internal API and upstream says so:
/// they may change between versions without a deprecation. The library's version is the
/// repository's own (rust/crates/abyss-imgui), the surface used is six functions, and the binding is
/// written from the library it is built with, so one that changes fails to compile rather than
/// misbehaving. That is a smaller thing to own than a hand-written tree format.
/// </para>
/// </remarks>
public sealed class DockLayout
{
    /// <summary>
    /// The flag that says a node occupies space inside a window rather than floating: without it
    /// the root node becomes a window of its own and the panels dock into thin air. An internal
    /// flag, of the internal header's own enum.
    /// </summary>
    private const ImGuiDockNodeFlags IsDockSpace = (ImGuiDockNodeFlags)ImGuiDockNodeFlagsPrivate.DockSpace;

    private readonly uint _root;

    private DockLayout(uint root) => _root = root;

    /// <summary>The identifier the dock space is known by.</summary>
    /// <remarks>
    /// Hashed from a name rather than chosen, because everything else that refers to a node -
    /// including the settings file the library writes afterwards - uses the same hash. Passing an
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
        ImGuiInternal.DockBuilderRemoveNode(dockspace);
        ImGuiInternal.DockBuilderAddNode(dockspace, IsDockSpace);
        ImGuiInternal.DockBuilderSetNodeSize(dockspace, size);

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
        uint strip = ImGuiInternal.DockBuilderSplitNode(node, side, ratio, out _, out uint remainder);
        node = remainder;
        return strip;
    }

    /// <summary>Puts a window in a node.</summary>
    /// <param name="window">The window's title, exactly as it is passed to <c>Begin</c>.</param>
    /// <param name="node">Where it goes.</param>
    public static void Dock(string window, uint node) => ImGuiInternal.DockBuilderDockWindow(window, node);

    /// <summary>Settles the arrangement.</summary>
    public void Finish() => ImGuiInternal.DockBuilderFinish(_root);
}
