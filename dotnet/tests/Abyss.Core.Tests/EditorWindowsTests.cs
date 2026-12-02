using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Core.Tests;

/// <summary>An editor window's state, as a level checker keeps it; see <see cref="EditorWindowsTests"/>.</summary>
[WindowState]
[StructLayout(LayoutKind.Sequential)]
public partial struct Checked
{
    public float Gap = 4f;
    public bool Prefabs = true;
}

/// <summary>
/// The windows a plugin gives the editor (<see cref="Schedule.EditorWindow(string, EditorWindowDraw)"/>):
/// kept with the plugin that gave them, known by its name and their path, and let go of with the
/// schedule; a path of no name refused, and a state no <c>[WindowState]</c> registered; a window drawn
/// with its state's bytes, which it leaves as it changes them, and one that throws said; and a state's
/// struct described, starting as its initializers say, and never offered by Add Component.
/// </summary>
public sealed class EditorWindowsTests
{
    /// <summary>What a window drew, as a list of what it was asked for.</summary>
    private sealed class Drawn : EditorUi
    {
        public List<string> Said { get; } = [];

        public override bool Fields<T>(ref T state) => Done($"fields {typeof(T).Name}");

        public override bool Number(string label, ref float value) => Done($"number {label} {value}");

        public override bool Number(string label, ref int value) => Done($"number {label} {value}");

        public override bool Toggle(string label, ref bool value) => Done($"toggle {label} {value}");

        public override bool Text(string label, ref string value) => Done($"text {label} {value}");

        public override bool Button(string label) => Done($"button {label}");

        public override void Command(string label, Action<World> run) => Done($"command {label}");

        public override void Heading(string text) => Done($"heading {text}");

        public override void Label(string text) => Done($"label {text}");

        public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0) => Done($"row {text} {icon} {pick}");

        public override void Separator() => Done("separator");

        private bool Done(string what)
        {
            Said.Add(what);
            return false;
        }
    }

    /// <summary>A plugin of two windows, one with a state, and one that throws.</summary>
    private sealed class Windows : IPlugin
    {
        public void Build(Schedule schedule)
        {
            schedule.EditorWindow(" Checks / Notes ", (ui, _) => ui.Label("nothing to note"));
            schedule.EditorWindow("Level Check", (EditorUi ui, World _, ref Checked check) =>
            {
                ui.Fields(ref check);
                ui.Heading("2 problems");
                ui.Row("Gap after Ledge (3)", EditorIcon.Warning, 7);
                check.Gap += 1f;
            });
            schedule.EditorWindow("Broken", (_, _) => throw new InvalidOperationException("broken"));
        }
    }

    /// <summary>
    /// A plugin's code asks a window of its own to show, by the plugin and its path as it was given:
    /// the editor takes each once, in the order asked, a window asked for twice taken once; another
    /// plugin's path, or one no window has, shows nothing; and a window let go of with its schedule is
    /// not shown.
    /// </summary>
    [Fact]
    public void APluginShowsItsOwnWindowOnce()
    {
        using World world = World.Create();
        Checked.Register(world);
        var schedule = new Schedule(world);
        schedule.AddPlugin(new Windows());
        Assert.Empty(world.TakeEditorWindowsToShow());

        Assert.True(world.ShowEditorWindow(typeof(Windows), "Level Check"));
        Assert.True(world.ShowEditorWindow(typeof(Windows), "Checks/ Notes"));
        Assert.True(world.ShowEditorWindow(typeof(Windows), "Level Check"));
        Assert.False(world.ShowEditorWindow(typeof(Windows), "Notes"));
        Assert.False(world.ShowEditorWindow(typeof(EditorWindowsTests), "Level Check"));
        Assert.Equal(["Level Check", "Checks/Notes"], world.TakeEditorWindowsToShow().Select(window => window.Path));
        Assert.Empty(world.TakeEditorWindowsToShow());

        Assert.True(world.ShowEditorWindow(typeof(Windows), "Broken"));
        schedule.Dispose();
        Assert.Empty(world.TakeEditorWindowsToShow());
        Assert.False(world.ShowEditorWindow(typeof(Windows), "Broken"));
    }

    /// <summary>
    /// Each window is kept as the plugin's that gave it, in its order, its path trimmed, known by the
    /// plugin's name and its path; the world's version moves as they come and go, with the schedule.
    /// </summary>
    [Fact]
    public void APluginsWindowsAreKeptAsItsAndGoWithItsSchedule()
    {
        using World world = World.Create();
        ComponentType<Checked> state = Checked.Register(world);
        int before = world.EditorWindowsVersion;
        var schedule = new Schedule(world);
        schedule.AddPlugin(new Windows());
        schedule.EditorWindow("Loose", (_, _) => { });

        Assert.Equal(["Checks/Notes", "Level Check", "Broken", "Loose"], world.EditorWindows.Select(window => window.Path));
        Assert.Equal([typeof(Windows), typeof(Windows), typeof(Windows), null], world.EditorWindows.Select(window => window.Plugin));
        Assert.Equal(("Notes", "Checks"), (world.EditorWindows[0].Name, Assert.Single(world.EditorWindows[0].Folders)));
        Assert.Equal($"{typeof(Windows).FullName}/Level Check", world.EditorWindows[1].Key);
        Assert.Equal("/Loose", world.EditorWindows[3].Key);
        Assert.Equal((state.Id, ComponentType<Checked>.Size), (world.EditorWindows[1].State, world.EditorWindows[1].StateSize));
        Assert.Equal((default, 0), (world.EditorWindows[0].State, world.EditorWindows[0].StateSize));
        Assert.True(world.EditorWindowsVersion > before);

        int full = world.EditorWindowsVersion;
        schedule.Dispose();
        Assert.Empty(world.EditorWindows);
        Assert.True(world.EditorWindowsVersion > full);
    }

    /// <summary>A path with a part that is nothing is no window, nor is a state no <c>[WindowState]</c> registered.</summary>
    [Fact]
    public void WhatIsNoWindowIsRefused()
    {
        using World world = World.Create();
        using var schedule = new Schedule(world);
        Assert.Throws<ArgumentException>(() => schedule.EditorWindow("Checks/", (_, _) => { }));
        Assert.Throws<InvalidOperationException>(() => schedule.EditorWindow("Level Check", (EditorUi _, World _, ref Checked _) => { }));
        Assert.Empty(world.EditorWindows);
    }

    /// <summary>
    /// A window draws with what it is given, its state the bytes it is handed, left as it changed it;
    /// one that throws draws nothing more and says so, and a state of the wrong length is refused.
    /// </summary>
    [Fact]
    public void AWindowDrawsWithItsStateAndOneThatThrowsIsSaid()
    {
        using World world = World.Create();
        Checked.Register(world);
        using var schedule = new Schedule(world);
        schedule.AddPlugin(new Windows());
        var ui = new Drawn();

        EditorWindowItem check = world.EditorWindows[1];
        byte[] state = MemoryMarshal.AsBytes<Checked>([new Checked()]).ToArray();
        Assert.True(world.DrawEditorWindow(check, ui, state));
        Assert.Equal(["fields Checked", "heading 2 problems", "row Gap after Ledge (3) Warning 7"], ui.Said);
        Assert.Equal(5f, MemoryMarshal.Read<Checked>(state).Gap);
        Assert.True(MemoryMarshal.Read<Checked>(state).Prefabs);

        Assert.True(world.DrawEditorWindow(world.EditorWindows[0], ui, []));
        Assert.Equal("label nothing to note", ui.Said[^1]);
        Assert.False(world.DrawEditorWindow(world.EditorWindows[2], ui, []));
        Assert.False(world.DrawEditorWindow(world.EditorWindows[2], ui, []));
        Assert.Throws<ArgumentException>(() => world.DrawEditorWindow(check, ui, []));
    }

    /// <summary>
    /// A window's state is described as settings are - its fields by name, what it starts as its
    /// initializers - and Add Component never offers it.
    /// </summary>
    [Fact]
    public void AStatesStructIsDescribedAndNeverAdded()
    {
        using World world = World.Create();
        ComponentType<Checked> state = Checked.Register(world);

        SettingsType described = Assert.IsType<SettingsType>(world.EditorWindowStateOf(state.Id));
        Assert.Equal(["Gap", "Prefabs"], described.Fields.Select(field => field.Name));
        Assert.Equal(new Checked().Gap, MemoryMarshal.Read<Checked>(described.Start).Gap);
        Assert.Null(world.EditorWindowStateOf(default));
        Assert.Equal(state.Id, Checked.Register(world).Id);
        Assert.DoesNotContain(world.AddableComponents(), component => component.Name == described.Name);
    }
}
