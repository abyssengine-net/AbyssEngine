using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The status bar while a game is built.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// While the player is built, which has nothing to count, the status bar's bar shows it going on,
    /// as Build Settings' does, where it stood empty; its line ends at how long it has taken.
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
        Assert.Matches(@"^Building the player · \d+:\d\d$", panels.StatusImporting);
        Assert.True(panels.StatusFraction < 0f, $"the bar stood at {panels.StatusFraction}");

        going.Set();
        editor.Build.Finish();
        Settle(gui, panels);
        Assert.Null(panels.StatusFraction);
    }

    /// <summary>
    /// With a bar on the status line, what follows it - the editor's own words and the account at the right end -
    /// stands level with the words before it, as with none, the bar alone set lower in the middle of the line.
    /// </summary>
    [Fact]
    public void TheStatusLinesWordsStayLevelBesideItsBar()
    {
        using var folder = new Folders();
        Directory.CreateDirectory(Path.Combine(folder.Root, "scenes"));
        File.WriteAllText(Path.Combine(folder.Root, "scenes", "level.scene"), """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Lone", "transform": {} } ] }""");
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(folder.Home);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        using var going = new ManualResetEventSlim();
        var editor = new EditorViewModel(new Immediately(world)) { Status = "QQ" };
        editor.Project.Scan(folder.Root);
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Windows);
        editor.Build.Publisher = new HeldPublisher(going);
        var panels = new Panels(editor);
        Settle(gui, panels);

        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        float line = ImGui.GetMainViewport().Size.Y - 40f;
        float Top(char letter) => AtlasGlyph.Of(face, letter)!.Value.Places().Where(place => place.TopLeft.Y > line).Min(place => place.TopLeft.Y);
        float alone = Top('Q');
        float account = Assert.NotNull(panels.PlaceOfMenuItem("Account")).Min.Y;

        editor.Build.Start(Path.Combine(folder.Home, "builds", "windows"));
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (editor.Build.Status is null && waited.Elapsed < TimeSpan.FromSeconds(30))
        {
            editor.Show();
            Settle(gui, panels);
        }

        editor.Status = "QQ";
        Settle(gui, panels);
        Assert.NotNull(panels.StatusFraction);
        Assert.Equal((alone, alone, account), (Top('B'), Top('Q'), Assert.NotNull(panels.PlaceOfMenuItem("Account")).Min.Y));

        going.Set();
        editor.Build.Finish();
        Settle(gui, panels);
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

    /// <summary>
    /// While the player is built, the pointer resting on Build Settings' progress is told that the first build after
    /// the engine changes takes minutes, which the progress's own line does not say, nor the status bar's.
    /// </summary>
    [Fact]
    public void BuildSettingsProgressSaysWhyThePlayersBuildTakesMinutes()
    {
        using var folder = new Folders();
        Directory.CreateDirectory(Path.Combine(folder.Root, "scenes"));
        File.WriteAllText(Path.Combine(folder.Root, "scenes", "level.scene"), """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Lone", "transform": {} } ] }""");
        new BuildSettings { Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(folder.Home);
        new PlayerSettings { Identifier = "net.example.minutes" }.Write(folder.Home);
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        using var going = new ManualResetEventSlim();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(folder.Root);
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
        Assert.Null(panels.BuildProgressTooltip);
        Assert.Matches(@"^Building the player · \d+:\d\d$", editor.BuildSettings.Working);
        Assert.Matches(@"^Building the player · \d+:\d\d$", panels.StatusImporting);

        // Long enough for the library's wait before a tooltip, the pointer still.
        Vector2 at =Middle(panels.BuildPlaces["progress"]);
        for (int frame = 0; frame < 60; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(at.X, at.Y));
        }

        Assert.Equal(BuildSettingsViewModel.PlayerTakesMinutes, panels.BuildProgressTooltip);

        going.Set();
        editor.Build.Finish();
        Settle(gui, panels);
        Assert.Null(panels.BuildProgressTooltip);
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
