using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The inspector knows an entity's link to the renderer by the name the engine gives it.</summary>
public sealed class RendererLinkTests
{
    /// <summary>
    /// A light in a world that renders carries the link under the name the inspector keeps out of
    /// Remove Component: taken with the light and put back by its undo, Bevy panics on an entity still
    /// linked, and the editor ends.
    /// </summary>
    [Fact]
    public void ALightsLinkToTheRendererIsTheOneTheInspectorKeeps()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.GetTempPath()), Rendering = new RenderSetup { Gpu = false } });
        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1, world.CreateScene());
        ulong light = batch.Entities[0];
        world.Apply(commands);

        world.AddComponent(light, world.LayoutOf("DirectionalLight").Id);
        world.RunBevyFrame();

        Assert.Contains(InspectorViewModel.RendererLink, world.ComponentsOf(light).Select(world.NameOf));
    }
}
