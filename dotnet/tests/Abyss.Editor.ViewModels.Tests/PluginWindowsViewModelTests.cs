using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The windows plugins give the editor: the game's own first in the Window menu, then each
/// package's under its name; opened, brought forward once, and closed; each state starting as its
/// initializers say, kept for this person in the project's cache as the window leaves it, and read
/// again by the next editor, across the scripts built again with a field more; a record that cannot
/// be read no record; a struct's fields drawn as rows over its bytes; and a window's command one step
/// of the undo.
/// </summary>
public sealed class PluginWindowsViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-plugin-windows-{Guid.NewGuid():N}");

    public PluginWindowsViewModelTests() => Directory.CreateDirectory(Path.Combine(_game, "assets"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A level checker's state, as a game's code would declare it, described by hand where the generator would.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Check
    {
        public float Gap;
        public int Steps;
    }

    /// <summary>The same state as the scripts built again have it, with a field more.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct CheckMore
    {
        public float Gap;
        public int Steps;
        public float Shade;
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>Draws nothing: what a test hands a window's draw.</summary>
    private sealed class Nowhere : EditorUi
    {
        public override bool Fields<T>(ref T state) => false;

        public override bool Number(string label, ref float value) => false;

        public override bool Number(string label, ref int value) => false;

        public override bool Toggle(string label, ref bool value) => false;

        public override bool Text(string label, ref string value) => false;

        public override bool Button(string label) => false;

        public override void Command(string label, Action<World> run)
        {
        }

        public override void Heading(string text)
        {
        }

        public override void Label(string text)
        {
        }

        public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0) => false;

        public override void Separator()
        {
        }
    }

    private static ComponentType<Check> Register(World world) => world.RegisterWindowState(
        [new ComponentFieldSpec("Gap", 0, FieldKind.F32, 1), new ComponentFieldSpec("Steps", 4, FieldKind.I32, 1)],
        [new FieldHint("Gap") { Tooltip = "How wide." }],
        "Tests.Check",
        new Check { Gap = 4f, Steps = 2 });

    private static ComponentType<CheckMore> RegisterMore(World world) => world.RegisterWindowState(
        [new ComponentFieldSpec("Gap", 0, FieldKind.F32, 1), new ComponentFieldSpec("Steps", 4, FieldKind.I32, 1), new ComponentFieldSpec("Shade", 8, FieldKind.F32, 1)],
        [],
        "Tests.CheckMore",
        new CheckMore { Gap = 1f, Steps = 1, Shade = 0.5f });

    private static EditorWindowItem Window(string path, Type? plugin) => new(path, plugin, default, (_, _, _) => { });

    /// <summary>
    /// The game's own windows come first, outside any package, then each package's by its name; one
    /// opened shows and is brought forward once, and closed no longer shows.
    /// </summary>
    [Fact]
    public void TheGamesWindowsComeFirstAndOpenOnesShow()
    {
        var menus = new PluginMenusViewModel();
        menus.Use([], [("System.Text", "Words")]);
        var windows = new PluginWindowsViewModel(menus);
        EditorWindowItem words = Window("Checks/Level Check", typeof(System.Text.StringBuilder));
        EditorWindowItem own = Window("Notes", typeof(PluginWindowsViewModelTests));
        windows.Use([words, own], _ => null);

        IReadOnlyList<PluginWindowGroup> groups = windows.Groups();
        Assert.Equal([null, "Words"], groups.Select(group => group.Package));
        Assert.Equal([own], groups[0].Windows);
        Assert.Empty(windows.Showing);

        windows.Open(words);
        Assert.Equal([words], windows.Showing);
        Assert.True(windows.TakeFocus(words));
        Assert.False(windows.TakeFocus(words));
        Assert.True(windows.Changed);

        windows.Close(words);
        Assert.Empty(windows.Showing);
        Assert.False(windows.IsOpen(words));
    }

    /// <summary>
    /// A window's state starts as its initializers say, is kept as its draw leaves it, written to the
    /// project's cache, and read again by the next editor with the window open; the scripts built
    /// again with a field more keep what it had, the new field starting as its initializer says.
    /// </summary>
    [Fact]
    public void AStateIsKeptAsTheWindowLeavesIt()
    {
        using World world = World.Create();
        Register(world);
        var schedule = new Schedule(world);
        schedule.EditorWindow("Level Check", (EditorUi _, World _, ref Check check) => check.Gap += 1f);
        var windows = new PluginWindowsViewModel(new PluginMenusViewModel());
        Assert.True(windows.Load(_game));
        windows.Use(world.EditorWindows, world.EditorWindowStateOf);

        EditorWindowItem window = Assert.Single(windows.Windows);
        Assert.Equal((4f, 2), (MemoryMarshal.Read<Check>(windows.StateOf(window)).Gap, MemoryMarshal.Read<Check>(windows.StateOf(window)).Steps));
        windows.Open(window);
        windows.Save();

        Assert.True(world.DrawEditorWindow(window, new Nowhere(), windows.StateOf(window)));
        windows.Drawn(window);
        Assert.True(windows.Changed);
        windows.Save();
        Assert.False(windows.Changed);
        Assert.True(File.Exists(Path.Combine(_game, "cache", PluginWindowsViewModel.FileName)));

        // Nothing drawn changes nothing kept.
        windows.Drawn(window);
        Assert.False(windows.Changed);

        var again = new PluginWindowsViewModel(new PluginMenusViewModel());
        Assert.True(again.Load(_game));
        Assert.Null(again.Problem);
        again.Use(world.EditorWindows, world.EditorWindowStateOf);
        Assert.True(again.IsOpen(window));
        Assert.Equal(5f, MemoryMarshal.Read<Check>(again.StateOf(window)).Gap);

        // The scripts built again: the same window, its state with a field more.
        schedule.Dispose();
        RegisterMore(world);
        using var rebuilt = new Schedule(world);
        rebuilt.EditorWindow("Level Check", (EditorUi _, World _, ref CheckMore _) => { });
        again.Use(world.EditorWindows, world.EditorWindowStateOf);
        CheckMore more = MemoryMarshal.Read<CheckMore>(again.StateOf(Assert.Single(again.Windows)));
        Assert.Equal((5f, 2, 0.5f), (more.Gap, more.Steps, more.Shade));
    }

    /// <summary>A record that cannot be read is no record: said, every window closed and as it starts.</summary>
    [Fact]
    public void ARecordThatCannotBeReadIsNone()
    {
        Directory.CreateDirectory(Path.Combine(_game, "cache"));
        File.WriteAllText(Path.Combine(_game, "cache", PluginWindowsViewModel.FileName), "{ not json");
        var windows = new PluginWindowsViewModel(new PluginMenusViewModel());

        Assert.True(windows.Load(_game));
        Assert.NotNull(windows.Problem);
        EditorWindowItem window = Window("Notes", null);
        windows.Use([window], _ => null);
        Assert.False(windows.IsOpen(window));
        Assert.Empty(windows.StateOf(window));
        Assert.False(windows.Load(string.Empty));
    }

    /// <summary>A struct's fields are rows over its bytes: shown as they say, and an edit written into them.</summary>
    [Fact]
    public void AStructsFieldsAreRowsOverItsBytes()
    {
        using World world = World.Create();
        ComponentType<Check> state = Register(world);
        SettingsType described = Assert.IsType<SettingsType>(world.EditorWindowStateOf(state.Id));
        var fields = new StructFieldsViewModel("Check", described.Fields, described.Hints, described.Start.Length);

        byte[] bytes = MemoryMarshal.AsBytes<Check>([new Check { Gap = 3f, Steps = 7 }]).ToArray();
        fields.Show(bytes);
        Assert.Equal(["Gap", "Steps"], fields.Component.Fields.Select(field => field.Name));
        Assert.Equal(3.0, fields.Component.Fields[0].Values[0].Value, 5);
        Assert.Equal("How wide.", fields.Component.Fields[0].Tooltip);
        Assert.False(fields.Edited);

        fields.Component.Fields[1].Values[0].Value = 9.0;
        Assert.True(fields.Take(bytes));
        Assert.Equal(9, MemoryMarshal.Read<Check>(bytes).Steps);
        Assert.Throws<ArgumentException>(() => fields.Show([1, 2]));
    }

    /// <summary>A window's command is one step of the undo, named as its button, as a Tools command is.</summary>
    [Fact]
    public void AWindowsCommandIsAStepOfTheUndo()
    {
        using World world = World.Create();
        ComponentType<Check> state = Register(world);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(state.Id), 1).Entities[0];
        world.Apply(commands);
        var editor = new EditorViewModel(new Immediately(world));

        editor.RunCommand("Fix All", into => into.WriteComponent(entity, state.Id, 0, BitConverter.GetBytes(9f)));
        editor.Show();
        Assert.Equal("Undo Fix All", editor.History.UndoName);

        editor.History.Undo.Execute(null);
        Span<byte> bytes = stackalloc byte[8];
        world.ReadComponent(entity, state.Id, bytes);
        Assert.Equal(4f, BitConverter.ToSingle(bytes));
    }
}
