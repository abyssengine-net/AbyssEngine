using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The status bar while a game is built.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// While the player is built, which has nothing to count, the status bar's bar shows it going on,
    /// as Build Settings' does, where it stood empty.
    /// </summary>
    [Fact]
    public void TheStatusBarShowsThePlayersBuildGoingOn()
    {
        using var folder = new Folders();
        Directory.CreateDirectory(Path.Combine(folder.Root, "scenes"));
        File.WriteAllText(Path.Combine(folder.Root, "scenes", "level.scene"), """{ "abyssScene": 9, "entities": [ { "id": 1, "name": "Lone", "transform": {} } ] }""");
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(folder.Home);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        using var going = new ManualResetEventSlim();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root);
        editor.Build.Platform = GamePlatform.Windows;
        editor.Build.Publisher = new HeldPublisher(going);
        var panels = new Panels(editor);
        Settle(gui, panels);

        editor.Build.Start(Path.Combine(folder.Home, "builds", "windows"));
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (editor.Build.Status is null && waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            editor.Show();
            Settle(gui, panels);
        }

        Settle(gui, panels);
        Assert.StartsWith("Building ", panels.StatusImporting, StringComparison.Ordinal);
        Assert.True(panels.StatusFraction < 0f, $"the bar stood at {panels.StatusFraction}");

        going.Set();
        editor.Build.Finish();
        Settle(gui, panels);
        Assert.Null(panels.StatusFraction);
    }

    /// <summary>Builds the player as long as it is held, then says it made nothing.</summary>
    private sealed class HeldPublisher(ManualResetEventSlim going) : IPlayerPublisher
    {
        public PlayerPublished Publish(string folder, string name, string? resources, CancellationToken stop) => Held(stop);

        public PlayerPublished PublishForWeb(string folder, string name, WebPageChoice page, CancellationToken stop) => Held(stop);

        private PlayerPublished Held(CancellationToken stop)
        {
            WaitHandle.WaitAny([going.WaitHandle, stop.WaitHandle], TimeSpan.FromSeconds(30));
            return new PlayerPublished(null, ["held"], TimeSpan.Zero);
        }
    }
}
