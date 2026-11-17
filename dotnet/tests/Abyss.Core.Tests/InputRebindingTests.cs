namespace Abyss.Core.Tests;

/// <summary>
/// A player's own bindings in place of the game's — bound in code or by what they press next, kept
/// in their folder and read back as the game starts again — the device they last used, and what a
/// prompt calls a key or a button for it.
/// </summary>
public sealed class InputRebindingTests : IDisposable
{
    private const float Frame = 0.1f;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-rebinding-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was written.
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Made()
    {
        World world = World.Create();
        _worlds.Add(world);
        return world;
    }

    private static void Step(World world) => Assert.True(world.RunBevyFrame());

    /// <summary>Presses <paramref name="key"/> on a frame of its own and lets it go on the next.</summary>
    private static bool Pressed(World world, Key key, ActionName action, int player = 0)
    {
        world.SimulateKey(key, down: true);
        Step(world);
        bool pressed = world.InputOf(player).Pressed(action);
        world.SimulateKey(key, down: false);
        Step(world);
        return pressed;
    }

    /// <summary>
    /// A player's binding put in place reads the key given instead of the game's, for that player
    /// alone, from the next frame; the result says what it read before; and the game's own key put
    /// back keeps nothing of theirs.
    /// </summary>
    [Fact]
    public void APlayersBindingReadsInPlaceOfTheGames()
    {
        World world = Made();
        PlayerInput input = world.Input;

        RebindResult result = input.Rebind("Jump", 0, BindingSource.Of(Key.F));
        Assert.Equal((BindingSource.Of(Key.F), BindingSource.Of(Key.Space)), (result.Source, result.Previous));
        Assert.Empty(result.Clashes);
        Assert.Equal(BindingSource.Of(Key.F), input.SourceOf("Jump"));
        Assert.True(input.IsRebound("Jump"));
        Assert.False(input.IsRebound("Jump", 1));
        Assert.Equal([new Rebinding(world.InputActions.Find("Jump")!.Bindings[0].Id, null, BindingSource.Of(Key.F))], input.Rebindings);
        Assert.Equal(BindingSource.Of(Key.Space), world.InputOf(1).SourceOf("Jump"));

        Assert.True(Pressed(world, Key.F, "Jump"));
        Assert.False(Pressed(world, Key.Space, "Jump"));

        result = input.Rebind("Player/Jump", 0, BindingSource.Of(Key.Space));
        Assert.Equal(BindingSource.Of(Key.F), result.Previous);
        Assert.False(input.IsRebound("Jump"));
        Assert.Empty(input.Rebindings);
        Assert.True(Pressed(world, Key.Space, "Jump"));

        // Actions used again, as Play does, start every player with the game's.
        input.Rebind("Jump", 0, BindingSource.Of(Key.F));
        world.UseInputActions(InputActions.Default());
        Assert.Empty(input.Rebindings);
        Assert.True(Pressed(world, Key.Space, "Jump"));
    }

    /// <summary>
    /// A composite's part is put in place by its name and the rest stay as they were; what does not
    /// fit is refused, saying why, and the player keeps what they had.
    /// </summary>
    [Fact]
    public void ACompositesPartIsPutInPlaceAndWhatDoesNotFitIsRefused()
    {
        World world = Made();
        PlayerInput input = world.Input;
        input.Rebind("Move", 0, BindingSource.Of(Key.I), "up");
        Assert.Equal(BindingSource.Of(Key.I), input.SourceOf("Move", 0, "up"));
        Assert.Equal(BindingSource.Of(Key.S), input.SourceOf("Move", 0, "down"));

        world.SimulateKey(Key.I, down: true);
        Step(world);
        Assert.Equal(1f, input.Vector("Move").Y);
        world.SimulateKey(Key.I, down: false);
        world.SimulateKey(Key.W, down: true);
        Step(world);
        Assert.Equal(0f, input.Vector("Move").Y);
        world.SimulateKey(Key.W, down: false);

        ArgumentException noPart = Assert.Throws<ArgumentException>(() => input.Rebind("Move", 0, BindingSource.Of(Key.F)));
        Assert.Contains("is a composite: say which of its parts", noPart.Message, StringComparison.Ordinal);
        Assert.Contains("is no composite, and has no part up", Assert.Throws<ArgumentException>(() => input.Rebind("Jump", 0, BindingSource.Of(Key.F), "up")).Message, StringComparison.Ordinal);
        Assert.Contains("has no part forward", Assert.Throws<ArgumentException>(() => input.Rebind("Move", 0, BindingSource.Of(Key.F), "forward")).Message, StringComparison.Ordinal);
        Assert.Contains("reads two numbers, and its action wants one", Assert.Throws<ArgumentException>(() => input.Rebind("Jump", 0, BindingSource.Of(GamepadStick.Left))).Message, StringComparison.Ordinal);
        Assert.Contains("a key, mouse button or gamepad button", Assert.Throws<ArgumentException>(() => input.Rebind("Move", 0, BindingSource.Of(MouseInput.Motion), "up")).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => input.Rebind("Jump", 2, BindingSource.Of(Key.F)));
        Assert.Throws<ArgumentOutOfRangeException>(() => input.Rebind("Jump", -1, BindingSource.Of(Key.F)));
        Assert.Throws<ArgumentException>(() => input.Rebind("Fly", 0, BindingSource.Of(Key.F)));
        Assert.Single(input.Rebindings);

        // A stick for a vector, a button for a button: what fits.
        input.Rebind("Move", 2, BindingSource.Of(GamepadStick.Right));
        input.Rebind("Jump", 1, BindingSource.Of(GamepadButton.North));
        Assert.Equal(3, input.Rebindings.Count);

        // Another part of the same composite, the first kept.
        input.Rebind("Move", 0, BindingSource.Of(Key.J), "left");
        Assert.Equal(4, input.Rebindings.Count);
        Assert.Equal((BindingSource.Of(Key.I), BindingSource.Of(Key.J)), (input.SourceOf("Move", 0, "up"), input.SourceOf("Move", 0, "left")));
    }

    /// <summary>
    /// A key another action of the map has is bound all the same, and the result names that action;
    /// what clashes is asked in advance too, by the player's own bindings, not by another map's.
    /// </summary>
    [Fact]
    public void AClashIsBoundAndSaid()
    {
        World world = Made();
        PlayerInput input = world.Input;

        RebindResult result = input.Rebind("Interact", 0, BindingSource.Of(Key.Space));
        Assert.Equal(["Player/Jump"], result.Clashes.Select(action => action.Path));
        Assert.Equal(["Player/Jump"], input.ClashesOf("Interact", BindingSource.Of(Key.Space)).Select(action => action.Path));
        Assert.Equal(["Player/Move"], input.ClashesOf("Jump", BindingSource.Of(Key.W)).Select(action => action.Path));
        Assert.Empty(input.ClashesOf("Jump", BindingSource.Of(Key.Enter)));

        input.Rebind("Move", 0, BindingSource.Of(Key.I), "up");
        Assert.Empty(input.ClashesOf("Jump", BindingSource.Of(Key.W)));
        Assert.Equal(["Player/Move"], input.ClashesOf("Jump", BindingSource.Of(Key.I)).Select(action => action.Path));
    }

    /// <summary>A binding put back is the game's again, and all of a player's at once; each says whether there was one.</summary>
    [Fact]
    public void BindingsArePutBack()
    {
        World world = Made();
        PlayerInput input = world.Input;
        input.Rebind("Jump", 0, BindingSource.Of(Key.F));
        input.Rebind("Move", 0, BindingSource.Of(Key.I), "up");
        world.InputOf(1).Rebind("Jump", 0, BindingSource.Of(Key.G));

        Assert.True(input.ResetBinding("Jump"));
        Assert.False(input.ResetBinding("Jump"));
        Assert.False(input.ResetBinding("Move", 0, "down"));
        Assert.Equal(BindingSource.Of(Key.Space), input.SourceOf("Jump"));
        Assert.Single(input.Rebindings);

        input.ResetBindings();
        Assert.Empty(input.Rebindings);
        Assert.Equal(BindingSource.Of(Key.W), input.SourceOf("Move", 0, "up"));
        Assert.Equal(BindingSource.Of(Key.G), world.InputOf(1).SourceOf("Jump"));
    }

    /// <summary>
    /// A player's bindings are kept in their folder as they change and read back as the folder is
    /// said, before the actions or after; one that no longer fits the actions is left out; all of
    /// them put back leaves no file; and a file that cannot be read gives the game's, saying so.
    /// </summary>
    [Fact]
    public void BindingsAreKeptAndReadBackAsTheGameStartsAgain()
    {
        World first = Made();
        first.Preferences.UseFolder(_root);
        first.Input.Rebind("Jump", 0, BindingSource.Of(Key.F));
        first.InputOf(2).Rebind("Move", 0, BindingSource.Of(Key.I), "up");
        string file = Path.Combine(_root, Preferences.InputBindingsName + ".json");
        Assert.Contains("\"abyssInputBindings\": 1", File.ReadAllText(file), StringComparison.Ordinal);

        // The folder said after the actions.
        World second = Made();
        second.Preferences.UseFolder(_root);
        Assert.Equal(BindingSource.Of(Key.F), second.Input.SourceOf("Jump"));
        Assert.Equal(BindingSource.Of(Key.I), second.InputOf(2).SourceOf("Move", 0, "up"));
        Assert.True(Pressed(second, Key.F, "Jump"));

        // And before them: Play starts with the actions used again.
        InputActions changed = InputActions.Default();
        changed.Map("Player")!.Remove("Jump");
        second.UseInputActions(changed);
        Assert.Empty(second.Input.Rebindings);
        Assert.Equal(BindingSource.Of(Key.I), second.InputOf(2).SourceOf("Move", 0, "up"));
        second.UseInputActions(InputActions.Default());
        Assert.Equal(BindingSource.Of(Key.F), second.Input.SourceOf("Jump"));

        // A change as the game plays keeps those that still fit.
        second.ChangeInputActions(changed);
        Assert.Empty(second.Input.Rebindings);
        Assert.Single(second.InputOf(2).Rebindings);

        second.UseInputActions(InputActions.Default());
        second.Input.ResetBindings();
        second.InputOf(2).ResetBindings();
        Assert.False(File.Exists(file));

        foreach (string broken in new[] { "{", "{ \"abyssInputBindings\": 2, \"players\": [] }", "{ \"abyssInputBindings\": 1 }" })
        {
            File.WriteAllText(file, broken);
            LogReader reader = LogReader.FromNow();
            World third = Made();
            third.Preferences.UseFolder(_root);
            Assert.Empty(third.Input.Rebindings);
            List<LogEntry> said = [];
            reader.Read(said);
            Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("The players' bindings (input-bindings.json) could not be read", StringComparison.Ordinal));
        }

        // A folder of no file takes the last folder's bindings away.
        World fourth = Made();
        fourth.Preferences.UseFolder(_root);
        File.Delete(file);
        fourth.Input.Rebind("Jump", 0, BindingSource.Of(Key.F));
        fourth.Preferences.UseFolder(Path.Combine(_root, "elsewhere"));
        Assert.Empty(fourth.Input.Rebindings);
    }

    /// <summary>
    /// A game played from its folders keeps its player's data in the project's cache, as the editor
    /// does, and reads back what they bound there; one played from its pack keeps it where the
    /// platform keeps a game's, by its company and its name.
    /// </summary>
    [Fact]
    public void AGameKeepsItsPlayersDataWhereItPlaysFrom()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);
        string cache = Player.CacheOf(typeof(InputRebindingTests).Assembly, home);
        World first = Made();
        first.Preferences.UseFolder(Path.Combine(cache, Preferences.CacheFolder));
        first.Input.Rebind("Jump", 0, BindingSource.Of(Key.F));

        World folders = Made();
        Player.UseInput(folders, Player.Plan(home, []));
        Player.UsePreferences(folders, Player.Plan(home, []), typeof(InputRebindingTests).Assembly, "Abyss Tests", "Rebinding");
        Assert.Equal(Path.GetFullPath(Path.Combine(cache, Preferences.CacheFolder)), Path.GetFullPath(folders.Preferences.Folder!));
        Assert.Equal(BindingSource.Of(Key.F), folders.Input.SourceOf("Jump"));

        World packed = Made();
        Player.UsePreferences(packed, Player.Plan(home, []) with { Pack = Path.Combine(home, Pack.Main) }, typeof(InputRebindingTests).Assembly, "Abyss Tests", "Rebinding");
        Assert.EndsWith(Path.Combine("Abyss Tests", "Rebinding"), packed.Preferences.Folder!, StringComparison.Ordinal);
    }

    /// <summary>The default actions' identities are the same every time, so what is rebound of them is found again.</summary>
    [Fact]
    public void TheDefaultActionsKeepTheirIdentities()
    {
        static ulong[] Identities(InputActions actions) =>
            [.. actions.Maps.Select(map => map.Id), .. actions.AllActions.Select(action => action.Id), .. actions.AllActions.SelectMany(action => action.Bindings).Select(binding => binding.Id)];

        ulong[] once = Identities(InputActions.Default());
        Assert.Equal(once, Identities(InputActions.Default()));
        Assert.Equal(once.Length, once.Distinct().Count());
        Assert.DoesNotContain(0UL, once);
    }

    /// <summary>
    /// With no window there is no game's picture for the cursor to be over, so no player has a
    /// pointer, the first included, asked again in the frame and in the next.
    /// </summary>
    [Fact]
    public void WithNoWindowNoPlayerHasAPointer()
    {
        World world = Made();
        Step(world);
        Assert.Null(world.Input.Pointer);
        Assert.Null(world.Input.Pointer);
        Assert.Null(world.InputOf(1).Pointer);
        Step(world);
        Assert.Null(world.Input.Pointer);
    }

    /// <summary>
    /// The device a player last used is what did something last, said changed on the frame it does;
    /// a gamepad's maker says whose; and a prompt names an action's binding on that device, the
    /// player's own where they have one — a key, a composite's keys, a pad's button by its label.
    /// </summary>
    [Fact]
    public void APromptNamesWhatToPressOnTheDeviceInHand()
    {
        World world = Made();
        PlayerInput input = world.Input;
        Assert.Equal(new InputDevice(InputDeviceKind.None, 0), input.LastDevice);
        Assert.Equal("Space", input.Prompt("Jump"));
        Assert.Equal("W/A/S/D", input.Prompt("Move"));

        world.SimulateKey(Key.Q, down: true);
        Step(world);
        Assert.Equal((InputDeviceKind.KeyboardMouse, true), (input.LastDevice.Kind, input.DeviceChanged));
        Step(world);
        Assert.False(input.DeviceChanged);
        world.SimulateKey(Key.Q, down: false);

        SimulatedGamepad sony = world.SimulateGamepad(vendor: 0x054C);
        Step(world);
        sony.Press(GamepadButton.East);
        Step(world);
        Assert.Equal(new InputDevice(InputDeviceKind.Gamepad, 0x054C), input.LastDevice);
        Assert.Equal(GamepadKind.PlayStation, input.LastDevice.Gamepad);
        Assert.True(input.DeviceChanged);
        Assert.Equal("Cross", input.Prompt("Jump"));
        Assert.Equal("Left Stick", input.Prompt("Move"));
        input.Rebind("Jump", 1, BindingSource.Of(GamepadButton.North));
        Assert.Equal("Triangle", input.Prompt("Jump"));
        sony.Release(GamepadButton.East);

        SimulatedGamepad microsoft = world.SimulateGamepad(vendor: 0x045E);
        Step(world);
        microsoft.Move(GamepadAxis.LeftStickX, 0.9f);
        Step(world);
        Assert.Equal(GamepadKind.Xbox, input.LastDevice.Gamepad);
        Assert.Equal("Y", input.Prompt("Jump"));
        Assert.Equal("X", input.Prompt("Interact"));
        Assert.Equal("Mouse Position", input.Prompt("Point"));

        world.SimulateMouseMotion(40f, 0f);
        Step(world);
        Assert.Equal(InputDeviceKind.KeyboardMouse, input.LastDevice.Kind);
        input.Rebind("Move", 0, BindingSource.Of(Key.I), "up");
        Assert.Equal("I/A/S/D", input.Prompt("Move"));
        Assert.Equal("Mouse Motion", input.Prompt("Look"));
        Assert.Equal(GamepadKind.Other, input.LastDevice.Gamepad);
    }

    /// <summary>What keys and buttons are called, by the pad's maker for a button.</summary>
    [Fact]
    public void KeysAndButtonsAreCalledAsPeopleSayThem()
    {
        Assert.Equal("Up Arrow", InputNames.Of(BindingSource.Of(Key.ArrowUp)));
        Assert.Equal("Left Ctrl", InputNames.Of(BindingSource.Of(Key.ControlLeft)));
        Assert.Equal("1", InputNames.Of(BindingSource.Of(Key.Digit1)));
        Assert.Equal("Mouse Back Button", InputNames.Of(BindingSource.Of(MouseInput.Back)));
        Assert.Equal("D-Pad", InputNames.Of(BindingSource.Of(GamepadStick.DPad)));
        Assert.Equal("Left Stick X", InputNames.Of(BindingSource.Of(GamepadAxis.LeftStickX)));
        Assert.Equal("D-Pad Up", InputNames.Of(BindingSource.Of(GamepadButton.DPadUp), GamepadKind.PlayStation));

        (GamepadKind Pad, string[] Names)[] labels =
        [
            (GamepadKind.Other, ["South", "East", "West", "North", "Left Shoulder", "Right Shoulder", "Left Trigger", "Right Trigger", "Select", "Start", "Left Stick Press", "Right Stick Press"]),
            (GamepadKind.Xbox, ["A", "B", "X", "Y", "LB", "RB", "LT", "RT", "View", "Menu", "LS", "RS"]),
            (GamepadKind.PlayStation, ["Cross", "Circle", "Square", "Triangle", "L1", "R1", "L2", "R2", "Create", "Options", "L3", "R3"]),
            (GamepadKind.Nintendo, ["B", "A", "Y", "X", "L", "R", "ZL", "ZR", "−", "+", "Left Stick Press", "Right Stick Press"]),
        ];
        foreach ((GamepadKind pad, string[] names) in labels)
        {
            Assert.Equal(names, Enumerable.Range(0, names.Length).Select(button => InputNames.Button((GamepadButton)button, pad)));
        }

        Assert.Equal(GamepadKind.Nintendo, new InputDevice(InputDeviceKind.Gamepad, 0x057E).Gamepad);
        Assert.Equal(GamepadKind.Other, new InputDevice(InputDeviceKind.Gamepad, 0x2DC8).Gamepad);
        Assert.Equal(GamepadKind.Other, new InputDevice(InputDeviceKind.KeyboardMouse, 0x045E).Gamepad);
        Assert.Equal("A/D", InputNames.Of(Bind.Keys(Key.A, Key.D)));
        Assert.Equal(InputDeviceKind.Gamepad, InputNames.DeviceOf(Bind.Composite(BindingSource.Of(GamepadButton.West), BindingSource.Of(GamepadButton.East))));
    }

    /// <summary>
    /// An action named as the build names it is found by its identity, renamed as the game plays,
    /// and by its path where it has none; a map too; and what the code calls each is what the build
    /// writes.
    /// </summary>
    [Fact]
    public void AnActionNamedInCodeIsFoundRenamed()
    {
        World world = Made();
        InputActions actions = world.InputActions;
        InputAction jump = actions.Find("Jump")!;
        InputAction stale = world.InputActions.Find("Jump")!;
        Assert.Equal("Actions.Player.Jump", actions.CodeNameOf(jump));
        Assert.Equal("Actions.Maps.UI", actions.CodeNameOf(actions.Map("UI")!));

        var named = new ActionName("Player/Jump", jump.Id);
        var ui = new MapName("UI", actions.Map("UI")!.Id);
        actions.Map("Player")!.Rename(actions.Find("Jump")!, "Leap");
        actions.RenameMap(actions.Map("UI")!, "Menu");
        world.ChangeInputActions(actions);

        Assert.True(Pressed(world, Key.Space, named));
        Assert.True(Pressed(world, Key.Space, "Leap"));
        Assert.True(Pressed(world, Key.Space, stale));
        Assert.Equal(BindingSource.Of(Key.Space), world.Input.SourceOf(named));
        Assert.Throws<ArgumentException>(() => world.Input.Pressed("Player/Jump"));
        Assert.Throws<ArgumentException>(() => world.Input.Pressed(new ActionName("Player/Jump", 12345)));
        world.Input.Enable(ui);
        Step(world);
        Assert.True(world.Input.IsEnabled("Menu"));
        Assert.Throws<ArgumentException>(() => world.Input.IsEnabled("UI"));
        Assert.Throws<ArgumentNullException>(() => world.Input.Pressed((string)null!));
    }

    /// <summary>
    /// A flow binds what the player presses next: on the binding's own device alone, a key that does
    /// not fit passed over; Escape or Start cancels, the binding as it was; and a game stopping
    /// mid-wait stops listening.
    /// </summary>
    [Fact]
    public void AFlowBindsWhatThePlayerPressesNext()
    {
        World world = Made();
        using var schedule = new Schedule(world);
        SimulatedGamepad pad = world.SimulateGamepad();
        RebindResult? done = null;
        bool ended = false;
        schedule.AddFlow("Rebind", async flow =>
        {
            done = await flow.Rebind(world.Input, Actions.Jump);
            ended = true;
        });
        schedule.Started();
        StepBoth(world);

        pad.Press(GamepadButton.North);
        StepBoth(world);
        world.SimulateKey(Key.G, down: true);
        StepBoth(world);
        Assert.False(ended, "the pad's button is not the keyboard's binding");
        StepBoth(world);
        Assert.True(ended);
        Assert.Equal(BindingSource.Of(Key.G), done!.Source);
        Assert.Equal(BindingSource.Of(Key.G), world.Input.SourceOf("Jump"));
        world.SimulateKey(Key.G, down: false);
        pad.Release(GamepadButton.North);
        StepBoth(world);
        Assert.Null(world.HeardInput);

        // The pad's binding, canceled with Start.
        ended = false;
        schedule.AddFlow("Cancel", async flow =>
        {
            done = await flow.Rebind(world.Input, "Jump", 1);
            ended = true;
        });
        StepBoth(world);
        world.SimulateKey(Key.H, down: true);
        StepBoth(world);
        pad.Press(GamepadButton.Start);
        StepBoth(world);
        StepBoth(world);
        Assert.True(ended);
        Assert.Null(done);
        Assert.Equal(BindingSource.Of(GamepadButton.South), world.Input.SourceOf("Jump", 1));
        world.SimulateKey(Key.H, down: false);
        pad.Release(GamepadButton.Start);

        // A composite's part: a key, the mouse's motion passed over.
        ended = false;
        schedule.AddFlow("Part", async flow =>
        {
            done = await flow.Rebind(world.Input, "Move", 0, "left", new RebindOptions { Cancel = [] });
            ended = true;
        });
        StepBoth(world);
        world.SimulateKey(Key.Escape, down: true);
        StepBoth(world);
        StepBoth(world);
        Assert.True(ended, "nothing cancels it, so Escape is bound");
        Assert.Equal(BindingSource.Of(Key.Escape), world.Input.SourceOf("Move", 0, "left"));
        world.SimulateKey(Key.Escape, down: false);

        // Stopped mid-wait.
        schedule.AddFlow("Stopped", async flow => await flow.Rebind(world.Input, "Interact"));
        StepBoth(world);
        schedule.Stop();
        world.SimulateKey(Key.J, down: true);
        StepBoth(world);
        Assert.Null(world.HeardInput);
    }

    private static void StepBoth(World world)
    {
        world.StepAsync(Frame);
        Assert.True(world.RunBevyFrame());
    }

    /// <summary>Names as the build would write them for the default actions.</summary>
    private static class Actions
    {
        internal static readonly ActionName Jump = new("Player/Jump");
    }
}
