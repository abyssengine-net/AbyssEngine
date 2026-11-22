using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A scene loading while the game plays, in the hierarchy: its heading says how far along it is,
/// held ready, or going, and its entities are listed only once it is shown.
/// </summary>
public sealed class SceneLoadingTests : IDisposable
{
    private readonly string _assets =
        Path.Combine(Path.GetTempPath(), $"abyss-scene-loading-{Guid.NewGuid():N}");

    public SceneLoadingTests() => Directory.CreateDirectory(Path.Combine(_assets, "scenes"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_assets, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A capture heads a scene that is loading with how far along it is and lists none of what it has
    /// built so far; once it is shown, it lists all of it.
    /// </summary>
    [Fact]
    public void WhatALoadingSceneHasBuiltIsListedOnlyOnceItIsShown()
    {
        var text = new System.Text.StringBuilder("{ \"abyssScene\": 14, \"entities\": [");
        for (int i = 0; i < 100; i++)
        {
            text.Append(i == 0 ? string.Empty : ",").Append($"{{ \"name\": \"Moon {i}\", \"transform\": {{}} }}");
        }

        File.WriteAllText(Path.Combine(_assets, "scenes", "moons.scene"), text.Append("] }").ToString());

        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(_assets) });
        world.SceneLoader.Budget = TimeSpan.Zero;
        SceneId moons = world.SceneLoader.Load("scenes/moons.scene", SceneMode.Additive);
        var inspector = new WorldInspector { Take = 4096 };

        // Far enough that some of it is built, and not so far that all of it is: its file is read on
        // another thread, so waited for by the clock, which a busy machine slows, not by the step.
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(20) && world.SceneLoader.ProgressOf(moons) < 0.5f)
        {
            world.SceneLoader.Step();
            Thread.Sleep(0);
        }

        InspectionSnapshot loading = inspector.Capture(world);
        SceneSnapshot heading = Assert.Single(loading.Scenes!);
        Assert.Equal(SceneState.Loading, heading.State);
        Assert.InRange(heading.Progress, 0.5f, 0.99f);
        Assert.NotEmpty(world.EntitiesIn(moons));
        Assert.DoesNotContain(loading.Entities, row => row.Scene == moons);

        while (world.SceneLoader.StateOf(moons) != SceneState.Active)
        {
            world.SceneLoader.Step();
        }

        InspectionSnapshot shown = inspector.Capture(world);
        Assert.Equal((SceneState.Active, 1f), (shown.Scenes![0].State, shown.Scenes[0].Progress));
        Assert.Equal(100, shown.Entities.Count(row => row.Scene == moons));
    }

    /// <summary>A heading says how far along its scene is while it is not simply shown, and nothing once it is.</summary>
    [Fact]
    public void AHeadingSaysHowFarAlongItsSceneIs()
    {
        var moons = new SceneId(200);
        var hierarchy = new HierarchyViewModel();

        SceneHeadingViewModel Captured(SceneState state, float progress)
        {
            hierarchy.Apply(Snapshots.Of(1, []) with { Scenes = [new(moons, "moons", "scenes/moons.scene", state, progress)] });
            return hierarchy.Headings.Single();
        }

        Assert.Equal("Loading 45%", Captured(SceneState.Loading, 0.457f).Busy);
        Assert.Equal("Ready · held", Captured(SceneState.Ready, 1f).Busy);
        Assert.Equal("Unloading", Captured(SceneState.Unloading, 1f).Busy);
        Assert.Null(Captured(SceneState.Active, 1f).Busy);
        Assert.Null(Captured(SceneState.None, 0f).Busy);
    }
}
