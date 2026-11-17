using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Project Settings' Time page: the game's fixed timestep, its largest frame and its time scale.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A number typed on the Time page is the game's as its box is let go of, by Enter or a click
    /// elsewhere, and not before; held to what a clock can be given, and written to the settings.
    /// </summary>
    [Fact]
    public void TheTimePagesNumbersAreKeptAsTheyAreLetGo()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        editor.Time.Open(folder.Home);
        var panels = new Panels(editor);
        Settle(gui, panels);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces[$"category:{ProjectSettingsViewModel.TimeCategory}"]));
        Assert.Contains("time-largest", panels.SettingsPlaces.Keys);

        Click(gui, panels, Middle(panels.SettingsPlaces["time-step"]));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Type(gui, panels, "0.02");
        Assert.Equal(1.0 / 60.0, editor.Time.FixedTimestep);
        Press(gui, panels, Key.Enter);
        Assert.Equal(0.02, editor.Time.FixedTimestep);
        Assert.Equal(0.02, TimeSettings.Read(folder.Home).FixedTimestep);

        // A scale typed is kept as the box is let go of by a click elsewhere, held to 100 at most.
        (System.Numerics.Vector2 min, System.Numerics.Vector2 max) = panels.SettingsPlaces["time-scale"];
        Click(gui, panels, Middle(panels.SettingsPlaces["time-scale"]));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Type(gui, panels, "250");
        Click(gui, panels, new System.Numerics.Vector2(min.X, max.Y + 80f));
        Assert.Equal(100.0, editor.Time.TimeScale);
        Assert.Equal(100.0, TimeSettings.Read(folder.Home).TimeScale);
    }

    /// <summary>
    /// A number typed on the Time page is kept with the Project panel shut: what a panel leaves until
    /// after the panels are drawn is done whichever of them were, where it had been done by the Project
    /// panel and lost while it was shut or the Logs in front of it.
    /// </summary>
    [Fact]
    public void TheTimePagesNumbersAreKeptWithTheProjectPanelShut()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        editor.Time.Open(folder.Home);
        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Close(Panels.Project);
        Settle(gui, panels);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces[$"category:{ProjectSettingsViewModel.TimeCategory}"]));
        Click(gui, panels, Middle(panels.SettingsPlaces["time-step"]));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Type(gui, panels, "0.025");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);

        Assert.False(panels.IsOpen(Panels.Project));
        Assert.Equal(0.025, editor.Time.FixedTimestep);
        Assert.Equal(0.025, TimeSettings.Read(folder.Home).FixedTimestep);
    }
}
