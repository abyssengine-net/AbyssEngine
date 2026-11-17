using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// How the Scene panel draws the scene: asked of the world as the panel is drawn, and drawn shaded
/// where the GPU draws no lines.
/// </summary>
public sealed class SceneDrawTests
{
    /// <summary>
    /// A world with no renderer draws the Scene panel shaded whatever is asked, through the
    /// boundary and through the overlay the panels ask; a number that is no way of drawing is
    /// refused, naming itself.
    /// </summary>
    [Fact]
    public void AWorldWithNoRendererDrawsShaded()
    {
        using World world = World.Create();
        var overlay = new WorldOverlay(world);

        foreach (SceneDraw asked in Enum.GetValues<SceneDraw>())
        {
            Assert.Equal(SceneDraw.Shaded, world.SetSceneDraw(asked));
            Assert.Equal(SceneDraw.Shaded, overlay.Draw(asked));
        }

        // And no grid, asked or not.
        world.SetSceneGrid(true, false);
        overlay.Grid(true, true);

        var refused = Assert.Throws<AbyssException>(() => world.SetSceneDraw((SceneDraw)3));
        Assert.Equal(AbyssStatus.UnknownSceneDraw, refused.Status);
        Assert.Contains("3 is not a way of drawing the Scene panel", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The panel asks the world for the way it was asked to draw, and keeps how the world draws:
    /// a wireframe drawn shaded is the GPU drawing no lines, and nothing else is.
    /// </summary>
    [Fact]
    public void WhatIsAskedIsKeptApartFromWhatIsDrawn()
    {
        var scene = new SceneViewModel();
        var drawsLines = new Drawing(lines: true);
        var drawsNone = new Drawing(lines: false);

        Assert.Equal(SceneDraw.Shaded, scene.Draw);
        scene.Apply(drawsNone);
        Assert.False(scene.LinesRefused, "shaded asked, shaded drawn");

        scene.Draw = SceneDraw.Wireframe;
        scene.Apply(drawsLines);
        Assert.Equal((SceneDraw.Wireframe, SceneDraw.Wireframe), (drawsLines.Asked, scene.Drawn));
        Assert.False(scene.LinesRefused);

        scene.Draw = SceneDraw.ShadedWireframe;
        scene.Apply(drawsNone);
        Assert.Equal((SceneDraw.ShadedWireframe, SceneDraw.Shaded), (drawsNone.Asked, scene.Drawn));
        Assert.True(scene.LinesRefused);
        Assert.Equal(SceneDraw.ShadedWireframe, scene.Draw);
    }

    /// <summary>
    /// The grid is asked of the world as the panel is drawn: on until it is switched off, and
    /// upright in the 2D view.
    /// </summary>
    [Fact]
    public void TheGridIsAskedOfTheWorldUprightIn2D()
    {
        var scene = new SceneViewModel();
        var drawing = new Drawing(lines: true);
        scene.Apply(drawing);
        Assert.Equal((true, false), drawing.Gridded);

        scene.Grid = false;
        scene.Camera.SetTwoD(true, instant: true);
        scene.Apply(drawing);
        Assert.Equal((false, true), drawing.Gridded);
    }

    /// <summary>An overlay that draws only what it is asked to, lines or not, and remembers the last asked.</summary>
    private sealed class Drawing(bool lines) : ISceneOverlay
    {
        public SceneDraw Asked { get; private set; }

        public (bool Shown, bool Upright)? Gridded { get; private set; }

        public void Grid(bool shown, bool upright) => Gridded = (shown, upright);

        public SceneDraw Draw(SceneDraw wanted)
        {
            Asked = wanted;
            return lines ? wanted : SceneDraw.Shaded;
        }

        public IReadOnlyList<SceneMarker> Markers() => [];

        public ReadOnlySpan<OutlineEdge> Outline(IReadOnlyList<ulong> picked, Lens lens) => [];

        public IReadOnlyList<HandlePlacement> Placements(IReadOnlyList<ulong> picked) => [];

        public void Place(IReadOnlyList<Placed> moves)
        {
        }

        public FieldEdit? Field(ulong entity, string component, string field) => null;

        public (ComponentId Component, string Value)? Choice(ulong entity, string component) => null;

        public ReadOnlySpan<GizmoSegment> GameGizmos(IReadOnlyList<ulong> picked) => [];
    }
}
