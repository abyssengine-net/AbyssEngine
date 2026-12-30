using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's input actions - kept in <c>settings/input.json</c> and in its pack, made and changed from
/// code - and a world's players asking about them each frame, driven by keys, the mouse and gamepads
/// written into it as the devices would write them.
/// </summary>
public sealed class InputActionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-input-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public InputActionsTests() => Directory.CreateDirectory(_root);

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
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A world with no clock: every hold is zero seconds long.</summary>
    private World Bare()
    {
        World world = World.Create();
        _worlds.Add(world);
        return world;
    }

    /// <summary>A world with assets, and so with the game's clock.</summary>
    private World Clocked()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        return world;
    }

    private static void Frame(World world) => Assert.True(world.RunBevyFrame());

    private static string Paths(InputActions actions) => string.Join(", ", actions.AllActions.Select(action => action.Path));

    /// <summary>
    /// A game with no file has the default actions: Player's on, UI's off above it; they are written
    /// where a game keeps them and read back as they were, every identity with them.
    /// </summary>
    [Fact]
    public void TheActionsAreKeptInTheGamesSettings()
    {
        Assert.Equal("settings/input.json", InputActions.PathName);
        Assert.Equal(Path.Combine(_root, "settings", "input.json"), InputActions.FileIn(_root));

        InputActions none = InputActions.Read(_root);
        Assert.Equal(
            "Player/Move, Player/Look, Player/Jump, Player/Interact, UI/Navigate, UI/Submit, UI/Cancel, UI/Point, UI/Click, UI/Scroll",
            Paths(none));
        Assert.Equal((0, true), (none.Map("Player")!.Priority, none.Map("Player")!.Enabled));
        Assert.Equal((10, false), (none.Map("UI")!.Priority, none.Map("UI")!.Enabled));
        InputAction move = none.Find("Player/Move")!;
        Assert.Equal(ActionType.Vector2, move.Type);
        Assert.Equal(["W", "S", "A", "D"], move.Bindings[0].Parts.Select(part => part.Source.Name));
        Assert.Equal(["up", "down", "left", "right"], move.Bindings[0].Parts.Select(part => part.Name));
        Assert.Equal((BindingSource.Of(GamepadStick.Left), 0.2f), (move.Bindings[2].Source, move.Bindings[2].Deadzone));
        Assert.Equal(BindingSource.Of(GamepadButton.South), none.Find("Jump")!.Bindings[1].Source);

        none.Write(_root);
        InputActions read = InputActions.Read(_root);
        Assert.Equal(none.ToJson(), read.ToJson());
        Assert.Equal(none.AllActions.Select(action => action.Id), read.AllActions.Select(action => action.Id));
        Assert.Equal(none.ToJson(), read.Copy().ToJson());
        Assert.Contains("\"abyssInput\": 1", read.ToJson(), StringComparison.Ordinal);

        // Every map, action and binding has an identity of its own.
        var ids = new HashSet<ulong>(none.Maps.Select(map => map.Id));
        foreach (InputAction action in none.AllActions)
        {
            Assert.True(ids.Add(action.Id));
            Assert.All(action.Bindings, binding => Assert.True(ids.Add(binding.Id)));
        }
    }

    /// <summary>
    /// Code makes maps and actions and binds them; what does not fit an action is refused saying why,
    /// as are two of one name; what is made is written as the engine reads it and read back.
    /// </summary>
    [Fact]
    public void CodeMakesMapsActionsAndBindings()
    {
        var actions = new InputActions();
        InputMap driving = actions.AddMap("Driving", priority: 5);
        InputAction steer = driving.Add(
            "Steer",
            ActionType.Axis,
            Bind.Keys(Key.A, Key.D),
            Bind.Axis(GamepadAxis.LeftStickX) with { Deadzone = 0.3f, Scale = 2f, InvertX = true });
        InputAction throttle = driving.Add("Throttle", ActionType.Button, Bind.Button(GamepadButton.RightTrigger));
        InputBinding added = throttle.Bind(Bind.Mouse(MouseInput.Left));
        Assert.NotEqual(0ul, added.Id);
        Assert.Equal(2, throttle.Bindings.Count);
        Assert.True(throttle.Unbind(added.Id));
        Assert.False(throttle.Unbind(added.Id));

        Assert.Throws<ArgumentException>(() => actions.AddMap("Driving"));
        Assert.Throws<ArgumentException>(() => actions.AddMap("  "));
        Assert.Throws<ArgumentException>(() => driving.Add("Steer", ActionType.Button));
        ArgumentException wide = Assert.Throws<ArgumentException>(() => driving.Add("Look", ActionType.Axis, Bind.Stick(GamepadStick.Right)));
        Assert.Contains("Driving/Look's binding reads two numbers, and its action wants one", wide.Message, StringComparison.Ordinal);
        Assert.Null(driving.Action("Look"));
        ArgumentException composite = Assert.Throws<ArgumentException>(() => throttle.Bind(Bind.Keys(Key.A, Key.D)));
        Assert.Contains("a button takes none", composite.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => steer.Bind(Bind.Key(Key.W) with { Deadzone = 1f }));
        Assert.Throws<ArgumentException>(() => steer.Bind(Bind.Key(Key.W) with { InvertY = true }));
        Assert.Throws<ArgumentException>(() => steer.Bind(Bind.Key(Key.W) with { Id = steer.Id }));

        InputActions read = InputActions.Parse(actions.ToJson());
        Assert.Equal("Driving/Steer, Driving/Throttle", Paths(read));
        Assert.Equal(5, read.Map("Driving")!.Priority);
        InputBinding stick = read.Find("Steer")!.Bindings[1];
        Assert.Equal((0.3f, 2f, true, false), (stick.Deadzone, stick.Scale, stick.InvertX, stick.InvertY));
        Assert.Contains("\"invert\": true", actions.ToJson(), StringComparison.Ordinal);

        Assert.True(driving.Remove("Throttle"));
        Assert.True(actions.RemoveMap("Driving"));
        Assert.Empty(actions.Maps);

        // And the engine reads it as it is.
        World world = Bare();
        world.UseInputActions(read);
        Assert.Equal("Driving/Steer, Driving/Throttle", Paths(world.InputActions));
    }

    /// <summary>An action is found by its map and name, or by its name where one map alone has it.</summary>
    [Fact]
    public void AnActionIsFoundByItsPathOrItsName()
    {
        InputActions actions = InputActions.Default();
        Assert.Same(actions.Find("Player/Jump"), actions.Find("Jump"));
        Assert.Null(actions.Find("Player/Submit"));
        Assert.Null(actions.Find("Fly"));

        actions.Map("Player")!.Add("Cancel", ActionType.Button, Bind.Key(Key.Backspace));
        ArgumentException both = Assert.Throws<ArgumentException>(() => actions.Find("Cancel"));
        Assert.Contains("Player and UI both have an action called Cancel", both.Message, StringComparison.Ordinal);
        Assert.Equal("UI/Cancel", actions.Find("UI/Cancel")!.Path);

        World world = Bare();
        Assert.Throws<ArgumentException>(() => world.Input.Pressed("Fly"));
        Assert.Throws<ArgumentException>(() => world.Input.Enable("Flying"));
        InputAction elsewhere = new InputActions().AddMap("Other").Add("Wave", ActionType.Button);
        Assert.Throws<ArgumentException>(() => world.Input.Pressed(elsewhere));
    }

    [Fact]
    public void AFileThatIsNotActionsIsRefusedSayingWhy()
    {
        string Id() => InputActions.NewId().ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        string One(string type, string binding) =>
            $$"""{"abyssInput": 1, "maps": [{"id": "{{Id()}}", "name": "Player", "actions": [{"id": "{{Id()}}", "name": "Act", "type": "{{type}}", "bindings": [{"id": "{{Id()}}", {{binding}}}]}]}]}""";

        (string Json, string Says)[] cases =
        [
            ("{}", "which version"),
            ("""{"abyssInput": 2, "maps": []}""", "version 2"),
            ("""{"abyssInput": 1}""", "no maps"),
            ("""{"abyssInput": 1, "maps": [{"id": "12", "name": "Player"}]}""", "not sixteen hexadecimal digits"),
            ("""{"abyssInput": 1, "maps": [{"id": 7, "name": "Player"}]}""", "not sixteen hexadecimal digits"),
            ("""{"abyssInput": 1, "maps": [{"id": "0000000000000001", "name": "A"}, {"id": "0000000000000001", "name": "B"}]}""", "which another has"),
            ("""{"abyssInput": 1, "maps": [{"id": "0000000000000001", "name": "A"}, {"id": "0000000000000002", "name": "A"}]}""", "two maps are called A"),
            (One("Trigger", "\"key\": \"Space\""), "Trigger: Button, Axis or Vector2"),
            (One("Button", "\"key\": \"Spcae\""), "names no key Spcae"),
            (One("Button", "\"key\": \"space\""), "names no key space"),
            (One("Button", "\"key\": \"5\""), "names no key 5"),
            (One("Button", "\"key\": \"Space\", \"button\": \"South\""), "more than one"),
            (One("Vector2", "\"key\": \"Space\""), "wants two"),
            (One("Axis", "\"composite\": {\"positive\": {\"key\": \"D\"}}"), "has no negative"),
            (One("Axis", "\"composite\": {\"negative\": {\"stick\": \"Left\"}, \"positive\": {\"key\": \"D\"}}"), "not a key, mouse button or gamepad button"),
            (One("Button", "\"key\": \"Space\", \"invertX\": true"), "invert, not invertX"),
            (One("Axis", "\"axis\": \"LeftStickX\", \"deadzone\": 1"), "dead zone"),
        ];

        foreach ((string json, string says) in cases)
        {
            FormatException refused = Assert.Throws<FormatException>(() => InputActions.Parse(json));
            Assert.Contains(says, refused.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A file written by hand without identities is read, each map, action and binding given one out
    /// of where it is: the same each time the file is read, so a player's rebinding stays theirs, none
    /// alike, and written into the file as it is saved; one the file gives is kept.
    /// </summary>
    [Fact]
    public void AFileWithoutIdentitiesIsGivenTheSameOnesEachTime()
    {
        const string Hand = """
            {
              "abyssInput": 1,
              "maps": [
                {
                  "name": "Player",
                  "actions": [
                    { "name": "Jump", "type": "Button", "bindings": [ { "key": "Space" }, { "button": "South" } ] },
                    { "name": "Fire", "type": "Button", "bindings": [ { "id": "00000000000000aa", "key": "F" } ] }
                  ]
                }
              ]
            }
            """;

        InputActions read = InputActions.Parse(Hand);
        InputActions again = InputActions.Parse(Hand);
        Assert.Equal(read.ToJson(), again.ToJson());

        InputMap player = Assert.Single(read.Maps);
        InputAction jump = player.Action("Jump")!;
        ulong[] ids = [player.Id, jump.Id, .. jump.Bindings.Select(binding => binding.Id), player.Action("Fire")!.Id];
        Assert.DoesNotContain(0UL, ids);
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.Equal(0xaaUL, Assert.Single(player.Action("Fire")!.Bindings).Id);

        // Saved, the file says them, and reads back as it was.
        string saved = read.ToJson();
        Assert.Contains($"\"id\": \"{jump.Id:x16}\"", saved, StringComparison.Ordinal);
        Assert.Equal(saved, InputActions.Parse(saved).ToJson());
    }

    /// <summary>
    /// A world that has been told nothing has the default actions, and Space written in as a keyboard
    /// would is Jump pressed on the next frame, held on the one after and released when it comes up.
    /// </summary>
    [Fact]
    public void TheDefaultActionsJumpAndMove()
    {
        World world = Bare();
        Assert.False(world.Input.Held("Jump"));

        world.SimulateKey(Key.Space, down: true);
        Assert.False(world.Input.Pressed("Jump"), "not before the frame");
        Frame(world);
        Assert.True(world.Input.Pressed("Jump"));
        Assert.True(world.Input.Held("Player/Jump"));
        Assert.Equal(1f, world.Input.Value("Jump"));
        Frame(world);
        Assert.False(world.Input.Pressed("Jump"));
        Assert.True(world.Input.Held("Jump"));

        world.SimulateKey(Key.Space, down: false);
        world.SimulateKey(Key.W, down: true);
        world.SimulateKey(Key.D, down: true);
        Frame(world);
        Assert.True(world.Input.Released("Jump"));
        Vector2 move = world.Input.Vector("Move");
        Assert.Equal(1f, move.Length(), 4);
        Assert.True(move.X > 0 && move.Y > 0 && MathF.Abs(move.X - move.Y) < 1e-5f, $"{move}");
    }

    /// <summary>
    /// The UI's map is off until a game switches it on; on, it claims the arrows and Escape it binds
    /// from the Player's map below it, which keeps W A S D - its arrows reading at once, and Enter,
    /// held as it came on, no Submit until it is let go and pressed again; off again, it gives them
    /// back.
    /// </summary>
    [Fact]
    public void AMenuMapSwitchedOnClaimsWhatItBinds()
    {
        World world = Bare();
        PlayerInput input = world.Input;
        Assert.False(input.IsEnabled("UI"));
        Assert.True(input.IsEnabled(world.InputActions.Map("Player")!));

        world.SimulateKey(Key.Enter, down: true);
        world.SimulateKey(Key.ArrowLeft, down: true);
        Frame(world);
        Assert.False(input.Held("Submit"), "the menu's map is off");
        Assert.Equal(new Vector2(-1, 0), input.Vector("Move"));

        input.Enable("UI");
        Assert.True(input.IsEnabled("UI"));
        Frame(world);
        Assert.False(input.Held("Submit"), "Enter was held as the menu's map came on");
        Assert.Equal(new Vector2(-1, 0), input.Vector("Navigate"));
        Assert.Equal(Vector2.Zero, input.Vector("Move"));
        Assert.True(input.Released("Move"), "the arrows are the menu's now");

        world.SimulateKey(Key.A, down: true);
        Frame(world);
        Assert.Equal(new Vector2(-1, 0), input.Vector("Move"));

        world.SimulateKey(Key.Enter, down: false);
        Frame(world);
        world.SimulateKey(Key.Enter, down: true);
        Frame(world);
        Assert.True(input.Pressed("Submit"), "let go of and pressed again");

        input.Disable(world.InputActions.Map("UI")!);
        Frame(world);
        Assert.True(input.Released("Submit"));
    }

    /// <summary>A gamepad plugged in, pressed and pushed drives the default actions; unplugged, they come up.</summary>
    [Fact]
    public void AGamepadDrivesTheDefaultActions()
    {
        World world = Bare();
        SimulatedGamepad pad = world.SimulateGamepad();
        Assert.NotEqual(0ul, pad.Entity);
        Frame(world);

        pad.Press(GamepadButton.South);
        pad.Move(GamepadAxis.LeftStickY, -1f);
        pad.Move(GamepadAxis.RightStickX, 0.6f);
        Frame(world);
        Assert.True(world.Input.Pressed("Jump"));
        Assert.Equal(new Vector2(0, -1), world.Input.Vector("Move"));
        Assert.Equal(0.5f, world.Input.Vector("Look").X, 4);

        pad.Release(GamepadButton.South);
        pad.Press(GamepadButton.West, 0.4f);
        Frame(world);
        Assert.True(world.Input.Released("Jump"));
        Assert.Equal(0.4f, world.Input.Value("Interact"), 4);
        Assert.False(world.Input.Held("Interact"), "not halfway");

        pad.Disconnect();
        Frame(world);
        Assert.True(world.Input.Released("Move"));
    }

    /// <summary>The mouse moving up looks up; its button clicks and its wheel scrolls the menu's map once that is on.</summary>
    [Fact]
    public void TheMouseLooksClicksAndScrolls()
    {
        World world = Bare();
        world.Input.Enable("UI");
        Frame(world);

        world.SimulateMouseMotion(3f, -4f);
        world.SimulateMouseButton(MouseButtons.Left, down: true);
        world.SimulateScroll(0f, 2f);
        Frame(world);
        Assert.Equal(new Vector2(3, 4), world.Input.Vector("Look"));
        Assert.True(world.Input.Pressed("Click"));
        Assert.Equal(new Vector2(0, 2), world.Input.Vector("Scroll"));

        Assert.Throws<AbyssException>(() => world.SimulateMouseButton(MouseButtons.Left | MouseButtons.Right, down: true));
    }

    /// <summary>
    /// Each finger on the screen is read in the order it came down, with where it is and came down and how far it moved,
    /// the frame it lifts too; the first is the mouse as well. A player after the first reads none.
    /// </summary>
    [Fact]
    public void EachFingerIsReadAndTheFirstIsTheMouse()
    {
        World world = Bare();
        world.Input.Enable("UI");
        Frame(world);
        Assert.True(world.Input.Touches.IsEmpty);

        world.SimulateTouch(3, TouchPhase.Started, new Vector2(40, 30));
        world.SimulateTouch(4, TouchPhase.Started, new Vector2(90, 10));
        Frame(world);
        Touch[] touches = world.Input.Touches.ToArray();
        Assert.Equal([3ul, 4ul], touches.Select(touch => touch.Id));
        Assert.True(touches[0].Pressed && !touches[0].Released);
        Assert.Equal((new Vector2(40, 30), new Vector2(40, 30)), (touches[0].Position, touches[0].Start));
        Assert.Equal(new Vector2(40, 30), world.Input.Pointer);
        Assert.True(world.Input.Pressed("Click"), "the first finger is the mouse's left button");
        Assert.True(world.InputOf(1).Touches.IsEmpty);

        world.SimulateTouch(3, TouchPhase.Moved, new Vector2(50, 35));
        world.SimulateTouch(4, TouchPhase.Canceled, new Vector2(90, 10));
        Frame(world);
        touches = world.Input.Touches.ToArray();
        Assert.Equal((new Vector2(50, 35), new Vector2(10, 5), false), (touches[0].Position, touches[0].Delta, touches[0].Pressed));
        Assert.True(touches[1].Released && touches[1].Canceled);

        world.SimulateTouch(3, TouchPhase.Ended, new Vector2(50, 35));
        Frame(world);
        Touch lifted = Assert.Single(world.Input.Touches.ToArray());
        Assert.True(lifted.Released && !lifted.Canceled);
        Assert.Equal(Vector2.Zero, lifted.Delta);
        Frame(world);
        Assert.True(world.Input.Touches.IsEmpty);

        Assert.Throws<AbyssException>(() => world.SimulateTouch(5, (TouchPhase)7, Vector2.Zero));
    }

    /// <summary>A touch is laid out as the engine lays it out: 40 bytes, its fields where the engine has them.</summary>
    [Fact]
    public unsafe void ATouchIsLaidOutAsTheEngineLaysItOut()
    {
        Assert.Equal(40, sizeof(Touch));
        Assert.Equal(40, Marshal.SizeOf<Touch>());
        Assert.Equal([0, 8, 16, 24, 32], new[] { "_id", "_position", "_start", "_delta", "_flags" }.Select(field => (int)Marshal.OffsetOf<Touch>(field)));
    }

    /// <summary>A game asks its gamepads to shake, as often as every frame, and to stop; in a world with none, nothing fails.</summary>
    [Fact]
    public void AGameAsksItsGamepadsToShake()
    {
        World world = Bare();
        world.SimulateGamepad();
        Frame(world);
        world.Input.Rumble(1f, 0.5f, 0.2f);
        Frame(world);
        world.Input.Rumble(1f, 0.5f, 0.2f);
        world.InputOf(1).Rumble(1f, 1f, 1f);
        Frame(world);
        world.Input.StopRumble();
        world.Input.Rumble(float.NaN, 2f, -1f);
        Frame(world);
    }

    /// <summary>A value the mouse moved is an amount to turn by; a stick's is a position, turned by over time.</summary>
    [Fact]
    public void TheMouseGivesAnAmountAndAStickAPosition()
    {
        World world = Bare();
        Frame(world);

        world.SimulateMouseMotion(3f, -4f);
        Frame(world);
        Assert.True(world.Input.State("Look").IsAmount);

        SimulatedGamepad pad = world.SimulateGamepad();
        pad.Move(GamepadAxis.RightStickX, 0.6f);
        Frame(world);
        InputActionState look = world.Input.State("Look");
        Assert.False(look.IsAmount);
        Assert.Equal(0.5f, look.Value, 4);

        pad.Move(GamepadAxis.RightStickX, 0f);
        Frame(world);
        Assert.False(world.Input.State("Look").IsAmount, "nothing moved");
        pad.Disconnect();
    }

    /// <summary>
    /// How long an action has been held is the game's clock's: <c>HeldFor</c> is true on the one frame
    /// a hold gets to its time, and <c>Tapped</c> on letting go of one no longer than its.
    /// </summary>
    [Fact]
    public void HoldingAndTappingAreAskedInCode()
    {
        World world = Clocked();
        Frame(world);
        PlayerInput input = world.Input;

        world.SimulateKey(Key.E, down: true);
        Frame(world);
        Assert.Equal(0f, input.HeldTime("Interact"));
        Assert.True(input.HeldFor("Interact", 0f), "zero seconds is the frame it is pressed");
        Assert.False(input.HeldFor("Interact", 0.01f));

        Thread.Sleep(40);
        Frame(world);
        float held = input.HeldTime("Interact");
        Assert.True(held >= 0.01f, $"{held}");
        Assert.True(input.HeldFor("Interact", 0.01f), "the frame it gets there");
        Assert.False(input.HeldFor("Interact", 0f), "and zero is behind it");

        Thread.Sleep(40);
        Frame(world);
        Assert.False(input.HeldFor("Interact", 0.01f), "once");
        Assert.True(input.HeldTime("Interact") > held);

        world.SimulateKey(Key.E, down: false);
        Frame(world);
        Assert.True(input.HeldTime("Interact") > held, "how long it was, on the frame it ends");
        Assert.True(input.Tapped("Interact", within: 10f));
        Assert.False(input.Tapped("Interact", within: 0.001f));
        Frame(world);
        Assert.False(input.Tapped("Interact", within: 10f));
        Assert.Equal(0f, input.HeldTime("Interact"));
    }

    /// <summary>
    /// Each player has its own maps on and off, and a player after the first reads no devices yet;
    /// a world has up to eight.
    /// </summary>
    [Fact]
    public void EachPlayerHasItsOwnMaps()
    {
        World world = Bare();
        world.InputOf(2).Enable("UI");
        Assert.True(world.InputOf(2).IsEnabled("UI"));
        Assert.False(world.Input.IsEnabled("UI"));
        Assert.Same(world.InputOf(2), world.InputOf(2));
        Assert.Equal(2, world.InputOf(2).Player);

        world.SimulateKey(Key.Space, down: true);
        Frame(world);
        Assert.True(world.InputOf(0).Held("Jump"));
        Assert.False(world.InputOf(1).Held("Jump"));

        Assert.Throws<ArgumentOutOfRangeException>(() => world.InputOf(World.MaxPlayers));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.InputOf(-1));
    }

    /// <summary>New actions start every player again, and what a game is given is a copy of what is in use.</summary>
    [Fact]
    public void NewActionsStartEveryPlayerAgain()
    {
        World world = Bare();
        world.Input.Enable("UI");
        world.SimulateKey(Key.Space, down: true);
        Frame(world);
        Assert.True(world.Input.Held("Jump"));

        InputActions mine = world.InputActions;
        mine.Map("Player")!.Add("Crouch", ActionType.Button, Bind.Key(Key.C));
        Assert.Null(world.InputActions.Find("Crouch"));
        world.UseInputActions(mine);
        Assert.False(world.Input.IsEnabled("UI"), "the maps as the actions say");
        Assert.False(world.Input.Held("Jump"), "nothing held");
        Frame(world);
        Assert.True(world.Input.Pressed("Jump"));
        world.SimulateKey(Key.C, down: true);
        Frame(world);
        Assert.True(world.Input.Pressed(mine.Find("Crouch")!));
    }

    /// <summary>
    /// In a window's loop, which runs Bevy's frames itself, a frame's answers are kept until the frame
    /// ends at <see cref="World.Tick"/>, and the next frame's are read after it.
    /// </summary>
    [Fact]
    public unsafe void AFrameTheLoopRunsIsForgottenAsItEnds()
    {
        World world = Bare();
        void Loop()
        {
            int ran;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_bevy_update(world.Handle, &ran));
        }

        world.SimulateKey(Key.Space, down: true);
        Loop();
        Assert.True(world.Input.Pressed("Jump"));
        world.Tick();

        Loop();
        Assert.False(world.Input.Pressed("Jump"), "the next frame's");
        Assert.True(world.Input.Held("Jump"));
    }

    /// <summary>A system asks its context, which is player zero's, the same through a frame.</summary>
    [Fact]
    public void ASystemAsksItsContext()
    {
        World world = Bare();
        world.SimulateKey(Key.Space, down: true);
        Frame(world);

        bool? jumped = null;
        bool? second = null;
        using var schedule = new Schedule(world);
        schedule.Add("Jumps", [world.Transform().Read()], context =>
        {
            jumped = context.Input.Pressed("Jump");
            second = context.InputOf(1).Held("Jump");
        });
        schedule.Run(1f / 60f);
        Assert.Equal((true, false), (jumped, second));
    }

    /// <summary>
    /// A fixed system reads what happened since the step before began: a press made in frames that
    /// took no step is the next step's, and that step's alone however many steps a frame takes; the
    /// keyboard's snapshot reads the same way, while a frame system goes on reading its frame.
    /// </summary>
    [Fact]
    public void AFixedStepSeesEachPressOnce()
    {
        World world = Bare();
        using var schedule = new Schedule(world);
        var steps = new List<(bool Jump, bool Space, bool Held, bool Released)>();
        schedule.Fixed.Add("Step", [world.Transform().Read()], context => steps.Add((
            context.Input.Pressed("Jump"),
            world.ReadInput().WasPressed(Key.Space),
            context.Input.Held("Jump"),
            context.Input.Released("Jump"))));
        bool framePressed = false;
        schedule.Add("Frame", [world.Transform().Read()], context => framePressed = context.Input.Pressed("Jump"));
        schedule.Run(0f);

        world.SimulateKey(Key.Space, down: true);
        Frame(world);
        Frame(world);
        Assert.False(world.Input.Pressed("Jump"), "a frame later, the frame's press is over");
        schedule.RunFixed(0.02f);
        schedule.RunFixed(0.02f);
        Assert.Equal([(true, true, true, false), (false, false, true, false)], steps);

        world.SimulateKey(Key.Space, down: false);
        Frame(world);
        world.SimulateKey(Key.Space, down: true);
        Frame(world);
        schedule.Run(0f);
        Assert.True(framePressed, "a frame system reads its frame");
        schedule.RunFixed(0.02f);
        Assert.Equal((true, true, true, true), steps[^1]);
    }

    /// <summary>
    /// A game plays with the actions its pack holds, or its folders; one with none has the default
    /// actions, and one whose file cannot be read has them too and says why, as it starts.
    /// </summary>
    [Fact]
    public void AGamePlaysWithTheActionsItsPackOrItsFoldersHold()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);
        Assert.Equal(Paths(InputActions.Default()), Paths(Player.Plan(home, []).Input));

        var flying = new InputActions();
        flying.AddMap("Flying").Add("Climb", ActionType.Axis, Bind.Keys(Key.S, Key.W));
        flying.Write(home);
        PlayerStart folders = Player.Plan(home, []);
        Assert.Equal(("Flying/Climb", (string?)null), (Paths(folders.Input), folders.InputProblem));

        string beside = Path.Combine(home, Pack.Main);
        var packed = new InputActions();
        packed.AddMap("Packed").Add("Go", ActionType.Button, Bind.Key(Key.G));
        Packed(beside, packed.ToJson());
        Assert.Equal("Packed/Go", Paths(Player.Plan(home, []).Input));

        string old = Path.Combine(_root, "old.abypack");
        Packed(old, null);
        Assert.Equal(Paths(InputActions.Default()), Paths(Player.Plan(home, ["--pack", old]).Input));

        string broken = Path.Combine(_root, "broken.abypack");
        Packed(broken, """{"abyssInput": 1}""");
        PlayerStart refused = Player.Plan(home, ["--pack", broken]);
        Assert.Equal(Paths(InputActions.Default()), Paths(refused.Input));
        Assert.Contains("no maps", refused.InputProblem, StringComparison.Ordinal);

        File.Delete(beside);
        File.WriteAllText(InputActions.FileIn(home), "not json");
        PlayerStart unread = Player.Plan(home, []);
        Assert.NotNull(unread.InputProblem);

        // As the game starts, its world uses those actions, and ones that could not be read are said.
        World world = Bare();
        Player.UseInput(world, folders);
        world.SimulateKey(Key.W, down: true);
        Frame(world);
        Assert.Equal(1f, world.Input.Value("Climb"));

        LogReader reader = LogReader.FromNow();
        Player.UseInput(world, unread);
        Assert.NotNull(world.InputActions.Find("Jump"));
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("settings/input.json could not be read, so the game has the default input actions: ", StringComparison.Ordinal));
    }

    /// <summary>
    /// Actions changed while the game plays keep what each player has - a map switched on stays on,
    /// an action held stays held with no second press - and a new action is there; used again, as
    /// Play does, every player starts afresh.
    /// </summary>
    [Fact]
    public void AChangeWhileTheGamePlaysKeepsWhatEachPlayerHas()
    {
        World world = Bare();
        world.Input.Enable("UI");
        world.SimulateKey(Key.Space, down: true);
        Frame(world);
        Assert.True(world.Input.Pressed("Jump"));

        InputActions changed = world.InputActions;
        changed.Map("Player")!.Add("Crouch", ActionType.Button, Bind.Key(Key.C));
        changed.Map("Player")!.Rename(changed.Find("Jump")!, "Leap");
        world.ChangeInputActions(changed);
        Assert.True(world.Input.IsEnabled("UI"), "kept on");
        Assert.True(world.Input.Held("Leap"), "held, as it was");
        Frame(world);
        Assert.True(world.Input.Held("Leap"));
        Assert.False(world.Input.Pressed("Leap"), "no second press");
        Assert.False(world.Input.Held("Crouch"));

        world.UseInputActions(changed);
        Assert.False(world.Input.IsEnabled("UI"), "as the actions say");
    }

    /// <summary>
    /// The editor gives the game the keyboard and the mouse while its Game panel has focus, and
    /// gamepads while it plays: a key the game is not given reads nothing, one held as it is given
    /// it stays the editor's until let go, and a gamepad reads whatever happens to the keyboard.
    /// </summary>
    [Fact]
    public void TheGameReadsWhatTheEditorGivesIt()
    {
        World world = Bare();
        SimulatedGamepad pad = world.SimulateGamepad();
        world.SetGameInput(new GameInput(KeyboardMouse: false, Gamepads: true));
        world.SimulateKey(Key.Space, down: true);
        Frame(world);
        Assert.False(world.Input.Held("Jump"), "the keyboard is the editor's");

        pad.Press(GamepadButton.South);
        Frame(world);
        Assert.True(world.Input.Pressed("Jump"), "a gamepad is the game's");
        pad.Release(GamepadButton.South);
        Frame(world);

        world.SetGameInput(new GameInput(KeyboardMouse: false, Gamepads: false));
        pad.Press(GamepadButton.South);
        Frame(world);
        Assert.False(world.Input.Held("Jump"), "nor gamepads, where it is not given them");
        pad.Release(GamepadButton.South);
        Frame(world);

        world.SetGameInput(new GameInput(KeyboardMouse: true, Gamepads: true));
        Frame(world);
        Assert.False(world.Input.Held("Jump"), "Space was held as the game was given it");
        world.SimulateKey(Key.Space, down: false);
        Frame(world);
        world.SimulateKey(Key.Space, down: true);
        Frame(world);
        Assert.True(world.Input.Pressed("Jump"));

        world.SetGameInput(new GameInput(KeyboardMouse: false, Gamepads: false));
        Frame(world);
        Assert.True(world.Input.Released("Jump"), "what was held comes up");

        Assert.Throws<AbyssException>(() => world.SetGameInput(new GameInput(true, true, Picture: new GamePictureArea(new WindowId(77), 0f, 0f, 10f, 10f))));
    }

    /// <summary>
    /// Listening hears the next key, gamepad button or stick pushed past halfway - not what was held
    /// as it began - whatever the game has of the devices; the mouse only where it is asked to.
    /// What is heard is the source a binding reads: a stick for a vector, its one axis otherwise.
    /// </summary>
    [Fact]
    public void ListeningHearsWhatToBind()
    {
        World world = Bare();
        world.SetGameInput(new GameInput(KeyboardMouse: false, Gamepads: false));
        world.SimulateKey(Key.ShiftLeft, down: true);
        Frame(world);

        world.ListenForInput(true, MouseButtons.None);
        Frame(world);
        Assert.Null(world.HeardInput);
        world.SimulateMouseButton(MouseButtons.Left, down: true);
        Frame(world);
        Assert.Null(world.HeardInput);
        world.SimulateKey(Key.G, down: true);
        Frame(world);
        HeardInput heard = Assert.IsType<HeardInput>(world.HeardInput);
        Assert.Equal((HeardKind.Key, BindingSource.Of(Key.G)), (heard.Kind, heard.ToSource(ActionType.Button)));

        SimulatedGamepad pad = world.SimulateGamepad();
        Frame(world);
        world.ListenForInput(true);
        Frame(world);
        pad.Move(GamepadAxis.RightStickY, -0.9f);
        Frame(world);
        heard = Assert.IsType<HeardInput>(world.HeardInput);
        Assert.Equal((HeardKind.GamepadAxis, -1), (heard.Kind, heard.Sign));
        Assert.Equal(BindingSource.Of(GamepadStick.Right), heard.ToSource(ActionType.Vector2));
        Assert.Equal(BindingSource.Of(GamepadAxis.RightStickY), heard.ToSource(ActionType.Axis));

        world.ListenForInput(false);
        Assert.Null(world.HeardInput);

        // Every mouse button where nothing is said, once all are up.
        world.SimulateMouseButton(MouseButtons.Left, down: false);
        world.ListenForInput(true);
        Frame(world);
        world.SimulateMouseButton(MouseButtons.Right, down: true);
        Frame(world);
        Assert.Equal(HeardKind.MouseButton, Assert.IsType<HeardInput>(world.HeardInput).Kind);
        world.SimulateMouseButton(MouseButtons.Right, down: false);

        // The mouse's side buttons where asked, and not its left.
        world.ListenForInput(true, MouseButtons.Middle | MouseButtons.Back | MouseButtons.Forward);
        Frame(world);
        world.SimulateMouseButton(MouseButtons.Left, down: true);
        Frame(world);
        Assert.Null(world.HeardInput);
        world.SimulateMouseButton(MouseButtons.Forward, down: true);
        Frame(world);
        Assert.Equal(BindingSource.Of(MouseInput.Forward), Assert.IsType<HeardInput>(world.HeardInput).ToSource(ActionType.Button));

        Assert.Equal(BindingSource.Of(MouseInput.Right), new HeardInput(HeardKind.MouseButton, (uint)MouseButtons.Right, 0).ToSource(ActionType.Button));
        Assert.Equal(BindingSource.Of(GamepadButton.East), new HeardInput(HeardKind.GamepadButton, (uint)GamepadButton.East, 0).ToSource(ActionType.Button));
        Assert.Equal(BindingSource.Of(GamepadStick.Left), new HeardInput(HeardKind.GamepadAxis, (uint)GamepadAxis.LeftStickX, 1).ToSource(ActionType.Vector2));
    }

    /// <summary>What a game asks of the cursor is kept: held, hidden, let go, shown.</summary>
    [Fact]
    public void AGameAsksForItsCursorHeldAndHidden()
    {
        World world = Bare();
        Assert.Same(world.Cursor, world.Cursor);
        Assert.False(world.Cursor.IsLocked || world.Cursor.IsHidden);
        world.Cursor.Lock();
        world.Cursor.Hide();
        Assert.True(world.Cursor.IsLocked && world.Cursor.IsHidden);
        world.Cursor.Unlock();
        Assert.Equal((false, true), (world.Cursor.IsLocked, world.Cursor.IsHidden));
        world.Cursor.Show();
        Assert.False(world.Cursor.IsHidden);
        world.Cursor.Lock();
        world.Cursor.Hide();
        world.Cursor.Show();
        Assert.Equal((true, false), (world.Cursor.IsLocked, world.Cursor.IsHidden));
        Frame(world);
    }

    /// <summary>
    /// Maps, actions and bindings are added under names numbered where they are taken, renamed so,
    /// moved, copied with identities of their own and taken away; an action's type changed takes
    /// away the bindings that no longer fit; a binding is replaced by its identity, refused where it
    /// does not fit.
    /// </summary>
    [Fact]
    public void ActionsAreEditedInPlace()
    {
        InputActions actions = InputActions.Default();
        Assert.Equal(["New Map", "New Map 2"], new[] { actions.AddMap().Name, actions.AddMap().Name });
        InputMap player = actions.Map("Player")!;
        Assert.Equal("UI 2", actions.RenameMap(player, "  UI "));
        Assert.Equal("UI 2", actions.RenameMap(player, "   "));
        Assert.Equal("Player", actions.RenameMap(player, "Player"));
        Assert.True(actions.MoveMap(player, 2));
        Assert.False(actions.MoveMap(player, 2));
        Assert.False(actions.MoveMap(player, 9));
        Assert.Equal(["UI", "New Map", "Player", "New Map 2"], actions.Maps.Select(map => map.Name));

        InputMap copy = actions.DuplicateMap(player);
        Assert.Equal(("Player 2", 3), (copy.Name, actions.Maps.ToList().IndexOf(copy)));
        Assert.Equal(player.Actions.Select(action => action.Name), copy.Actions.Select(action => action.Name));
        Assert.DoesNotContain(copy.Id, new[] { player.Id });
        Assert.Empty(copy.Actions.SelectMany(action => action.Bindings).Select(binding => binding.Id).Intersect(player.Actions.SelectMany(action => action.Bindings).Select(binding => binding.Id)));
        Assert.True(actions.RemoveMap(copy));
        Assert.False(actions.RemoveMap(copy));

        Assert.Equal("New Action", player.AddAction().Name);
        Assert.Equal("New Action 2", player.AddAction().Name);
        InputAction jump = player.Action("Jump")!;
        Assert.Equal("Move 2", player.Rename(jump, "Move "));
        Assert.Equal("Jump", player.Rename(jump, "Jump"));
        Assert.True(player.Move(jump, 0));
        Assert.Equal("Jump", player.Actions[0].Name);
        InputAction twin = player.Duplicate(jump);
        Assert.Equal(("Jump 2", 1, 2), (twin.Name, player.Actions.ToList().IndexOf(twin), twin.Bindings.Count));
        Assert.True(player.Remove(twin));

        InputAction move = player.Action("Move")!;
        Assert.Equal(3, move.ChangeType(ActionType.Button));
        Assert.Equal((ActionType.Button, 0), (move.Type, move.Bindings.Count));
        Assert.Equal(0, jump.ChangeType(ActionType.Axis));

        InputBinding space = jump.Bindings[0];
        Assert.True(jump.Replace(space with { Source = BindingSource.Of(Key.J) }));
        Assert.Equal(BindingSource.Of(Key.J), jump.Bindings[0].Source);
        Assert.False(jump.Replace(space with { Id = InputActions.NewId() }));
        Assert.Throws<ArgumentException>(() => jump.Replace(space with { Source = BindingSource.Of(GamepadStick.Left) }));
        Assert.True(jump.MoveBinding(space.Id, 1));
        Assert.False(jump.MoveBinding(space.Id, 5));
        Assert.Equal(space.Id, jump.Bindings[1].Id);
        InputBinding again = Assert.IsType<InputBinding>(jump.DuplicateBinding(space.Id));
        Assert.Equal((3, 2), (jump.Bindings.Count, jump.Bindings.ToList().IndexOf(again)));
        Assert.NotEqual(space.Id, again.Id);
        Assert.Null(jump.DuplicateBinding(12345));

        // What is made is a file the engine reads.
        World world = Bare();
        world.UseInputActions(InputActions.Parse(actions.ToJson()));
    }

    /// <summary>A pack holding the build's settings and, unless there are none, input actions.</summary>
    private static void Packed(string path, string? actions)
    {
        using PackWriter writer = PackWriter.Create(path);
        writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(new BuildSettings().ToJson()));
        if (actions is not null)
        {
            writer.Add(AssetGuid.None, 5, PackEntryKind.Settings, InputActions.PathName, Encoding.UTF8.GetBytes(actions));
        }

        writer.Finish();
    }
}
