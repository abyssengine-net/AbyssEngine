using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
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
        File.WriteAllText(Path.Combine(folder.Root, "scenes", "level.scene"), """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Lone", "transform": {} } ] }""");
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(folder.Home);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        using var going = new ManualResetEventSlim();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root);
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Windows);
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

    /// <summary>
    /// While a build is under way, Build Settings has Stop where Build and Build And Run stand, which stops it; the
    /// window then says it was stopped, and how long it went.
    /// </summary>
    [Fact]
    public void BuildSettingsStopsTheBuildUnderWay()
    {
        using var folder = new Folders();
        Directory.CreateDirectory(Path.Combine(folder.Root, "scenes"));
        File.WriteAllText(Path.Combine(folder.Root, "scenes", "level.scene"), """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Lone", "transform": {} } ] }""");
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(folder.Home);
        // A Mac's app is refused a build without the identifier macOS knows it by, before the player is published.
        new PlayerSettings { Identifier = "net.example.stopped" }.Write(folder.Home);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        using var going = new ManualResetEventSlim();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root);
        // The computer's own, which is the only desktop an editor builds.
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Host);
        editor.BuildSettings.Show(editor.BuildSettings.Profiles.First(profile => profile.Platform == GamePlatform.Host.Name));
        editor.Build.Publisher = new HeldPublisher(going);
        var panels = new Panels(editor);
        Settle(gui, panels);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.ShiftLeft, Key.B);
        Click(gui, panels, Middle(panels.BuildPlaces["build"]));
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!editor.Build.Publishing && waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            editor.Show();
            Settle(gui, panels);
        }

        Assert.True(editor.Build.Publishing);
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.BuildPlaces["stop"]));
        Assert.True(editor.Build.Stopping);
        editor.Build.Finish();
        editor.Show();
        Settle(gui, panels);

        Assert.Equal([GameBuilder.Stopped], editor.Build.Last?.Errors);
        Assert.True(editor.BuildSettings.Stopped);
        Assert.StartsWith("Stopped after 0:", editor.BuildSettings.Outcome, StringComparison.Ordinal);
        Assert.False(going.IsSet);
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
