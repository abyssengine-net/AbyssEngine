using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Project Settings' Input page in the editor: a game's actions read as it opens and as their file
/// changes on disk, each change written, told to the world and a step of the undo, a binding picked
/// from a list or heard, and what cannot be read left as it is.
/// </summary>
public sealed class InputActionsViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-input-page-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public InputActionsViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
    }

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private (EditorViewModel Editor, World World) Opened()
    {
        string assets = Path.Combine(_game, "assets");
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        return (editor, world);
    }

    private InputActions Written() => InputActions.Read(_game);

    private static int Index(InputMap map, string action) => map.Actions.ToList().FindIndex(found => found.Name == action);

    /// <summary>A game with no file shows the default actions and writes nothing until one is changed; then the file is written and the world told.</summary>
    [Fact]
    public void AGameOpenedShowsItsActionsAndWritesNothingUntilChanged()
    {
        (EditorViewModel editor, World world) = Opened();
        InputActionsViewModel input = editor.Input;
        Assert.True(input.HasGame);
        Assert.Null(input.WhyNot);
        Assert.Equal(["Player", "UI"], input.Actions.Maps.Select(map => map.Name));
        Assert.False(File.Exists(InputActions.FileIn(_game)));

        Assert.True(input.AddMap());
        Assert.Equal(["Player", "UI", "New Map"], Written().Maps.Select(map => map.Name));
        Assert.Equal(new InputPick(2), input.Picked);
        Assert.NotNull(world.InputActions.Map("New Map"));
        Assert.Equal(1, editor.History.Count);
        Assert.Equal("Undo Add Input Map", editor.History.UndoName);
    }

    /// <summary>Each change is written and told as it is made, Ctrl+Z writes and tells what was before, and Ctrl+Y does it again.</summary>
    [Fact]
    public void EachChangeIsAStepOfTheUndo()
    {
        (EditorViewModel editor, World world) = Opened();
        InputActionsViewModel input = editor.Input;
        InputMap player = input.Actions.Map("Player")!;
        int jump = Index(player, "Jump");

        Assert.True(input.RenameAction(0, jump, "Leap"));
        Assert.NotNull(Written().Find("Player/Leap"));
        Assert.NotNull(world.InputActions.Find("Leap"));
        Assert.True(input.SetPriority(1, 3));
        Assert.True(input.SetOnAtStart(1, true));
        Assert.Equal((3, true), (Written().Map("UI")!.Priority, Written().Map("UI")!.Enabled));
        Assert.False(input.RenameAction(0, jump, "Leap"), "changing nothing is no change");
        Assert.Equal(3, editor.History.Count);

        editor.History.Undo.Execute(null);
        editor.History.Undo.Execute(null);
        editor.History.Undo.Execute(null);
        Assert.NotNull(Written().Find("Player/Jump"));
        Assert.NotNull(world.InputActions.Find("Jump"));
        Assert.NotNull(input.Actions.Find("Jump"));
        Assert.Equal((10, false), (Written().Map("UI")!.Priority, Written().Map("UI")!.Enabled));

        editor.History.Redo.Execute(null);
        Assert.NotNull(world.InputActions.Find("Leap"));
    }

    /// <summary>A dead zone dragged is one step of the undo, however many frames the drag takes, and so is a scale.</summary>
    [Fact]
    public void AValueDraggedIsOneStep()
    {
        (EditorViewModel editor, _) = Opened();
        InputActionsViewModel input = editor.Input;
        InputMap player = input.Actions.Map("Player")!;
        int move = Index(player, "Move");
        InputBinding stick = player.Actions[move].Bindings[2];
        input.Pick(new InputPick(0, move, stick.Id));

        foreach (float deadzone in new[] { 0.25f, 0.3f, 0.35f })
        {
            Assert.True(input.SetDeadzone(deadzone));
            editor.History.Hold(7);
        }

        // Another value, or a rename, while the control is still held, is a step of its own.
        Assert.True(input.SetScale(2f));
        editor.History.Hold(7);
        Assert.True(input.RenameAction(0, move, "Walk"));
        editor.History.Hold(7);
        editor.History.Hold(0);
        Assert.Equal(0.35f, Written().Find("Walk")!.Bindings[2].Deadzone);
        Assert.Equal(3, editor.History.Count);
        editor.History.Undo.Execute(null);
        Assert.Equal(2, editor.History.Count);
        Assert.False(input.SetScale(float.NaN));

        // Dragged back to where it began, there is nothing to undo.
        int steps = editor.History.Count;
        Assert.True(input.SetScale(3f));
        editor.History.Hold(9);
        Assert.True(input.SetScale(2f));
        editor.History.Hold(9);
        editor.History.Hold(0);
        Assert.Equal(steps, editor.History.Count);
        Assert.Equal(2f, Written().Find("Move")!.Bindings[2].Scale);

        editor.History.Undo.Execute(null);
        editor.History.Undo.Execute(null);
        Assert.Equal(0.2f, Written().Find("Move")!.Bindings[2].Deadzone);
        Assert.Equal(1f, Written().Find("Move")!.Bindings[2].Scale);
    }

    /// <summary>An action made a Button loses the bindings a Button cannot have, says how many, and Ctrl+Z gives them back.</summary>
    [Fact]
    public void ChangingTheTypeTakesAwayWhatNoLongerFitsAndSaysSo()
    {
        (EditorViewModel editor, _) = Opened();
        InputActionsViewModel input = editor.Input;
        int move = Index(input.Actions.Map("Player")!, "Move");

        Assert.True(input.SetType(0, move, ActionType.Button));
        Assert.Equal((ActionType.Button, 0), (Written().Find("Move")!.Type, Written().Find("Move")!.Bindings.Count));
        Assert.StartsWith("3 bindings that no longer fit a Button taken away", input.Said, StringComparison.Ordinal);
        Assert.False(input.SetType(0, move, ActionType.Button), "the same type is no change");

        editor.History.Undo.Execute(null);
        Assert.Equal((ActionType.Vector2, 3), (Written().Find("Move")!.Type, Written().Find("Move")!.Bindings.Count));

        int jump = Index(input.Actions.Map("Player")!, "Jump");
        Assert.True(input.SetType(0, jump, ActionType.Axis));
        Assert.Null(input.Said);
    }

    /// <summary>
    /// A binding's source is picked from the list, or heard: Listen hears the next key pressed in the
    /// world, binds it and stops. A composite's part takes something pressed, and is refused, said
    /// on the page, a stick. A binding added listens for what it should be.
    /// </summary>
    [Fact]
    public void ABindingIsPickedOrHeard()
    {
        (EditorViewModel editor, World world) = Opened();
        InputActionsViewModel input = editor.Input;
        InputMap player = input.Actions.Map("Player")!;
        int jump = Index(player, "Jump");
        ulong space = player.Actions[jump].Bindings[0].Id;

        input.Pick(new InputPick(0, jump, space));
        Assert.True(input.SetSource(BindingSource.Of(Key.J)));
        Assert.Equal(BindingSource.Of(Key.J), Written().Find("Jump")!.Bindings[0].Source);

        Assert.True(input.Listen());
        Assert.True(input.Listening);
        world.RunBevyFrame();
        world.SimulateKey(Key.K, down: true);
        world.RunBevyFrame();
        editor.Show();
        Assert.False(input.Listening);
        Assert.Equal(BindingSource.Of(Key.K), Written().Find("Jump")!.Bindings[0].Source);

        // A side button is heard; the left, which is the page's, is not.
        Assert.True(input.Listen());
        world.RunBevyFrame();
        world.SimulateMouseButton(MouseButtons.Left, down: true);
        world.RunBevyFrame();
        world.SimulateMouseButton(MouseButtons.Left, down: false);
        world.RunBevyFrame();
        editor.Show();
        Assert.True(input.Listening);
        world.SimulateMouseButton(MouseButtons.Back, down: true);
        world.RunBevyFrame();
        editor.Show();
        Assert.Equal(BindingSource.Of(MouseInput.Back), Written().Find("Jump")!.Bindings[0].Source);
        Assert.NotNull(world.InputActions.Find("Jump")!.Bindings.FirstOrDefault(binding => binding.Source == BindingSource.Of(MouseInput.Back)));

        int move = Index(player, "Move");
        InputBinding keys = player.Actions[move].Bindings[0];
        input.Pick(new InputPick(0, move, keys.Id));
        Assert.False(input.Listen(), "a composite listens for a part");
        input.Pick(new InputPick(0, move, keys.Id, "up"));
        Assert.True(input.SetSource(BindingSource.Of(Key.I)));
        Assert.Equal(BindingSource.Of(Key.I), Written().Find("Move")!.Bindings[0].Parts.Single(part => part.Name == "up").Source);
        Assert.False(input.SetSource(BindingSource.Of(GamepadStick.Left)));
        Assert.Contains("Left Stick cannot be that", input.Said, StringComparison.Ordinal);

        input.Pick(new InputPick(0, jump));
        Assert.True(input.AddBinding(NewBinding.Single));
        Assert.True(input.Listening);
        Assert.Equal(3, Written().Find("Jump")!.Bindings.Count);
        Assert.Equal(input.PickedAction!.Bindings[^1].Id, input.Picked.Binding);
        input.StopListening();
        Assert.False(input.Listening);
        Assert.False(input.AddBinding(NewBinding.VectorComposite));
        Assert.Contains("Up/Down/Left/Right composite drives a Vector2", input.Said, StringComparison.Ordinal);
        input.Pick(new InputPick(0, move));
        Assert.True(input.AddBinding(NewBinding.VectorComposite));
        Assert.Equal("up", input.Picked.Part);
    }

    /// <summary>Maps, actions and bindings are copied, moved and taken away, what is picked following them.</summary>
    [Fact]
    public void RowsAreCopiedMovedAndTakenAway()
    {
        (EditorViewModel editor, _) = Opened();
        InputActionsViewModel input = editor.Input;

        Assert.True(input.DuplicateMap(0));
        Assert.Equal(["Player", "Player 2", "UI"], Written().Maps.Select(map => map.Name));
        Assert.Equal(new InputPick(1), input.Picked);
        Assert.True(input.MoveMap(1, 2));
        Assert.Equal(["Player", "UI", "Player 2"], Written().Maps.Select(map => map.Name));
        Assert.True(input.RenameMap(2, "Vehicle"));
        Assert.True(input.RemoveMap(2));
        Assert.Equal(["Player", "UI"], Written().Maps.Select(map => map.Name));

        input.Pick(new InputPick(0));
        Assert.True(input.AddAction());
        Assert.Equal("New Action", Written().Map("Player")!.Actions[^1].Name);
        int added = Written().Map("Player")!.Actions.Count - 1;
        Assert.Equal(new InputPick(0, added), input.Picked);
        Assert.True(input.DuplicateAction(0, 0));
        Assert.Equal("Move 2", Written().Map("Player")!.Actions[1].Name);
        Assert.True(input.MoveAction(0, 1, 0));
        Assert.Equal("Move 2", Written().Map("Player")!.Actions[0].Name);
        Assert.True(input.RemoveAction(0, 0));
        Assert.Equal("Move", Written().Map("Player")!.Actions[0].Name);

        InputAction jump = Written().Find("Jump")!;
        int at = Index(Written().Map("Player")!, "Jump");
        Assert.True(input.DuplicateBinding(0, at, jump.Bindings[0].Id));
        Assert.Equal(3, Written().Find("Jump")!.Bindings.Count);
        Assert.True(input.MoveBinding(0, at, jump.Bindings[0].Id, 2));
        Assert.Equal(jump.Bindings[0].Id, Written().Find("Jump")!.Bindings[2].Id);
        Assert.True(input.RemoveBinding(0, at, jump.Bindings[0].Id));
        Assert.Equal(2, Written().Find("Jump")!.Bindings.Count);

        input.Pick(new InputPick(0, at, Written().Find("Jump")!.Bindings[0].Id));
        Assert.True(input.SetInvertX(true));
        Assert.True(Written().Find("Jump")!.Bindings[0].InvertX);
        int move = Index(Written().Map("Player")!, "Move");
        input.Pick(new InputPick(0, move, Written().Find("Move")!.Bindings[2].Id));
        Assert.True(input.SetInvertY(true));
        Assert.True(Written().Find("Move")!.Bindings[2].InvertY);
        Assert.True(input.SetDeadzone(null));
        Assert.Null(Written().Find("Move")!.Bindings[2].Deadzone);
    }

    /// <summary>The file changed by something else is read again, and the world told; one the editor wrote is not read again.</summary>
    [Fact]
    public void AFileChangedOnDiskIsReadAgain()
    {
        (EditorViewModel editor, World world) = Opened();
        InputActionsViewModel input = editor.Input;
        Assert.True(input.AddMap());
        Assert.False(input.Poll(), "the editor wrote it");

        var flying = new InputActions();
        flying.AddMap("Flying").Add("Climb", ActionType.Axis, Bind.Keys(Key.S, Key.W));
        flying.Write(_game);
        File.SetLastWriteTimeUtc(InputActions.FileIn(_game), DateTime.UtcNow.AddSeconds(5));
        editor.Show();
        Assert.Equal(["Flying"], input.Actions.Maps.Select(map => map.Name));
        Assert.NotNull(world.InputActions.Find("Climb"));
        Assert.False(input.Poll());
    }

    /// <summary>A file that cannot be read is said in amber and left as it is: the page changes nothing, and the world keeps what it had.</summary>
    [Fact]
    public void AFileThatCannotBeReadIsLeftAsItIs()
    {
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        File.WriteAllText(InputActions.FileIn(_game), "not json");
        (EditorViewModel editor, World world) = Opened();
        InputActionsViewModel input = editor.Input;
        Assert.StartsWith("settings/input.json could not be read, so it is left as it is", input.Problem, StringComparison.Ordinal);
        Assert.Equal(input.Problem, input.WhyNot);
        Assert.False(input.AddMap());
        Assert.False(input.Listen());
        Assert.Equal("not json", File.ReadAllText(InputActions.FileIn(_game)));
        Assert.NotNull(world.InputActions.Find("Jump"));
    }

    /// <summary>With no game open the page changes nothing.</summary>
    [Fact]
    public void WithNoGameNothingChanges()
    {
        var input = new InputActionsViewModel(new Immediately(null!));
        input.Open(string.Empty);
        Assert.False(input.HasGame);
        Assert.NotNull(input.WhyNot);
        Assert.False(input.AddMap());
        Assert.False(input.Write("{}"));
        Assert.False(input.Poll());
    }

    /// <summary>Keys, buttons and sticks are named as people say them.</summary>
    [Theory]
    [InlineData(SourceKind.Key, "Space", "Space")]
    [InlineData(SourceKind.Key, "ArrowUp", "Up Arrow")]
    [InlineData(SourceKind.Key, "ShiftLeft", "Left Shift")]
    [InlineData(SourceKind.Key, "ControlRight", "Right Ctrl")]
    [InlineData(SourceKind.Key, "Digit1", "1")]
    [InlineData(SourceKind.Key, "Numpad5", "Num 5")]
    [InlineData(SourceKind.Key, "NumpadEnter", "Num Enter")]
    [InlineData(SourceKind.Key, "PageUp", "Page Up")]
    [InlineData(SourceKind.Key, "BracketLeft", "Left Bracket")]
    [InlineData(SourceKind.Mouse, "Left", "Mouse Left Button")]
    [InlineData(SourceKind.Mouse, "Motion", "Mouse Motion")]
    [InlineData(SourceKind.Mouse, "Back", "Mouse Back Button (X1)")]
    [InlineData(SourceKind.Mouse, "Forward", "Mouse Forward Button (X2)")]
    [InlineData(SourceKind.Button, "South", "South")]
    [InlineData(SourceKind.Button, "LeftShoulder", "Left Shoulder")]
    [InlineData(SourceKind.Button, "DPadUp", "D-Pad Up")]
    [InlineData(SourceKind.Axis, "LeftStickX", "Left Stick X")]
    [InlineData(SourceKind.Stick, "Right", "Right Stick")]
    [InlineData(SourceKind.Stick, "DPad", "D-Pad")]
    public void NamesAreWrittenAsPeopleSayThem(SourceKind kind, string name, string said)
    {
        Assert.Equal(said, InputActionsViewModel.Describe(new BindingSource(kind, name)));
    }

    [Fact]
    public void ABindingSaysWhatItIs()
    {
        Assert.Equal("Up/Down/Left/Right Composite", InputActionsViewModel.Describe(Bind.Keys(Key.W, Key.S, Key.A, Key.D)));
        Assert.Equal("Negative/Positive Composite", InputActionsViewModel.Describe(Bind.Keys(Key.A, Key.D)));
        Assert.Equal("Space", InputActionsViewModel.Describe(Bind.Key(Key.Space)));
        Assert.Equal(("Keyboard", "Mouse", "Gamepad"), (InputActionsViewModel.DeviceOf(BindingSource.Of(Key.A)), InputActionsViewModel.DeviceOf(BindingSource.Of(MouseInput.Left)), InputActionsViewModel.DeviceOf(BindingSource.Of(GamepadStick.Left))));
    }

    /// <summary>The page says what the game's code calls the action or the map picked, as the build writes it.</summary>
    [Fact]
    public void ThePageSaysWhatTheCodeCallsWhatIsPicked()
    {
        (EditorViewModel editor, _) = Opened();
        InputActionsViewModel input = editor.Input;
        Assert.Equal("Actions.Maps.Player", input.PickedCodeName);
        input.Pick(new InputPick(0, Index(input.Actions.Map("Player")!, "Jump")));
        Assert.Equal("Actions.Player.Jump", input.PickedCodeName);

        Assert.True(input.AddAction());
        Assert.Equal("Actions.Player.NewAction", input.PickedCodeName);
        input.Pick(new InputPick(1));
        Assert.Equal("Actions.Maps.UI", input.PickedCodeName);
        input.Pick(new InputPick(5));
        Assert.Null(input.PickedCodeName);
    }

    /// <summary>
    /// What the players of the game played in the editor bound is kept in the project's cache, and
    /// forgotten from the page: the file gone and the playing game's players given the game's
    /// bindings again; with nothing bound there is nothing to forget.
    /// </summary>
    [Fact]
    public void ThePlayersBindingsAreForgotten()
    {
        (EditorViewModel editor, World world) = Opened();
        InputActionsViewModel input = editor.Input;
        Assert.False(input.HasPlayersBindings);
        Assert.False(input.ForgetPlayersBindings());

        world.Preferences.UseFolder(Preferences.InProject(_game));
        world.Input.Rebind("Jump", 0, BindingSource.Of(Key.F));
        world.InputOf(3).Rebind("Jump", 0, BindingSource.Of(Key.G));
        string file = Path.Combine(_game, "cache", "preferences", "input-bindings.json");
        Assert.True(File.Exists(file));
        Assert.True(input.HasPlayersBindings);

        Assert.True(input.ForgetPlayersBindings());
        Assert.False(File.Exists(file));
        Assert.False(input.HasPlayersBindings);
        Assert.Empty(world.Input.Rebindings);
        Assert.Empty(world.InputOf(3).Rebindings);
        Assert.Equal("The players' bindings are forgotten: each has the game's again.", input.Said);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
