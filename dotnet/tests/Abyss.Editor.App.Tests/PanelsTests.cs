using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The editor's own panels, drawn and clicked, with no window and no GPU.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this covers that the view model tests cannot.</b> Everything about what a panel
/// <i>means</i> — selection, holds, what a search matches — is tested without a toolkit in
/// <c>Abyss.Editor.ViewModels.Tests</c>. What is left over is the drawing: the rules an
/// immediate-mode view has to follow that have nothing to do with the model behind it. The first
/// of those, and the one that cost a crash, is that a view must not restructure a collection in
/// the middle of walking it.
/// </para>
/// <para>
/// Dear ImGui is pure processor work and the engine's painting path was built to run headless, so
/// what is under test here is the real editor: the real panels, the real dock arrangement, and the
/// library's own hit testing.
/// </para>
/// </remarks>
[Collection(GuiCollection.Name)]
public sealed partial class PanelsTests
{
    /// <summary>The surface the panels are laid out against, in logical pixels.</summary>
    private const float Width = 1280f;

    /// <summary>How tall that surface is.</summary>
    private const float Height = 720f;

    /// <summary>
    /// How far in the fold arrows are.
    /// </summary>
    /// <remarks>
    /// The hierarchy is docked down the left, so its left edge is the window's. A row's arrow
    /// starts at the panel's padding; a child row is indented past this and has no arrow, so a
    /// click here either folds a root or selects a child.
    /// </remarks>
    private const float ArrowX = 14f;

    /// <summary>Far enough right to be past the arrow and on the name, which is what selects.</summary>
    private const float NameX = 90f;

    /// <summary>How many entities have children, and therefore arrows.</summary>
    private const int Roots = 24;

    /// <summary>Nothing to post to: nothing here reaches a world through the panels.</summary>
    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
            // The panels queue work for an engine thread that does not exist here. Dropping it is
            // right: what is under test is the drawing, and a capture that never arrives is the
            // ordinary state of a panel between refreshes.
        }
    }

    private static string FontPath =>
        Path.Combine(
            AppContext.BaseDirectory,
            "assets",
            "fonts",
            "Roboto",
            "Roboto-VariableFont_wdth,wght.ttf");

    private static World Painting()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        world.EnablePainting();
        return world;
    }

    private static string IconFontPath =>
        Path.Combine(AppContext.BaseDirectory, "assets", "fonts", "Phosphor", "Phosphor-Fill.ttf");

    /// <summary>The interface as the editor starts it: Roboto at fifteen pixels, with Phosphor's icons.</summary>
    private static GuiRuntime Start(World world) =>
        GuiRuntime.Create(world, new GuiOptions { FontPath = FontPath, IconFontPath = IconFontPath, FontSize = 15f });

    /// <summary>An editor showing a tree deep enough to fill the hierarchy panel with arrows.</summary>
    private static EditorViewModel Editor()
    {
        var editor = new EditorViewModel(new Nowhere());
        List<EntitySnapshot> entities = Tree();
        editor.Apply(new InspectionSnapshot(1, 0, entities.Count, 0, entities, [], null));
        return editor;
    }

    /// <summary>The tree <see cref="Editor"/> shows: roots, each with a leaf under it.</summary>
    private static List<EntitySnapshot> Tree()
    {
        var entities = new List<EntitySnapshot>();
        for (uint root = 1; root <= Roots; root++)
        {
            uint parent = root * 2;
            entities.Add(new EntitySnapshot(parent, parent, 0, $"Root {root}"));
            entities.Add(new EntitySnapshot(parent + 1, parent + 1, 0, $"Leaf {root}", parent));
        }

        return entities;
    }

    /// <summary>Draws one frame of the whole editor.</summary>
    private static void Frame(GuiRuntime gui, Panels panels, in InputState input, bool restored = false)
    {
        gui.BeginFrame(1f / 60f, Width, Height, input);
        panels.Draw(restored);
        gui.EndFrame();
    }

    /// <summary>The one entity copied or cut in the hierarchy and whether it was cut, or nulls for none or several.</summary>
    private static (ulong? Entity, bool? IsCut) Held(EditorViewModel editor) =>
        editor.Hierarchy.Clipboard is [Clipboard one] ? (one.Entity, one.IsCut) : (null, null);

    /// <summary>A few frames with nothing happening, which is long enough for anything to settle.</summary>
    private static void Settle(GuiRuntime gui, Panels panels, bool restored = false)
    {
        for (int frame = 0; frame < 4; frame++)
        {
            Frame(gui, panels, default, restored);
        }
    }

    /// <summary>Where the scene begins across the window: the right edge of whatever is left of it.</summary>
    private static float SceneX(Panels panels) =>
        Assert.IsType<(uint, float, float, float, float)>(panels.Scene).Item2;

    /// <summary>Presses and releases the left button at a point, which is the whole of a click.</summary>
    /// <remarks>
    /// Four frames because that is what the library needs: the snapshot reports a press and a
    /// release as single frames and keeps nothing in between, and a control reports on the
    /// release. The frame in front is what makes the point hovered.
    /// </remarks>
    private static void Click(GuiRuntime gui, Panels panels, float x, float y)
    {
        Frame(gui, panels, GuiInputProbe.At(x, y));
        Frame(gui, panels, GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        Frame(gui, panels, GuiInputProbe.At(x, y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
    }

    /// <summary>Clicks at a point, as <see cref="Click(GuiRuntime, Panels, float, float)"/> does, and lets the frames after it settle.</summary>
    private static void Click(GuiRuntime gui, Panels panels, Vector2 at)
    {
        Click(gui, panels, at.X, at.Y);
        Settle(gui, panels);
    }
}
