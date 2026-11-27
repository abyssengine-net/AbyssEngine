using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Orbit;

[assembly: AbyssPlugin<InputCheck>]

namespace Abyss.Orbit;

/// <summary>Moves what carries it with the Move action, and lifts it while Jump is held.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Pilot
{
    /// <summary>How fast it moves, in meters a second.</summary>
    [Range(0f, 20f)]
    public float Speed;
}

/// <summary>A try-out of a player's own settings: how many times the game has been played.</summary>
[Preferences("input-check")]
public sealed partial class CheckSettings
{
    public int Plays;
}

/// <summary>
/// A try-out of input actions: says in the Logs panel what the default actions do, adds a Debug map
/// from code with Toggle UI on Tab and Select, and moves anything with a <see cref="Pilot"/>. R
/// rebinds Jump's keyboard binding to the next key pressed, Backspace puts the game's back, and a
/// change of device says what to press on it.
/// </summary>
public sealed class InputCheck : IPlugin
{
    private static World World = null!;

    /// <inheritdoc/>
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        World = world;

        // An action made from code, beside the ones the game's file (or the default) has.
        InputActions actions = world.InputActions;
        if (actions.Map("Debug") is null)
        {
            InputMap debug = actions.AddMap("Debug");
            debug.Add("ToggleUi", ActionType.Button, Bind.Key(Key.Tab), Bind.Button(GamepadButton.Select));
            debug.Add("LockCursor", ActionType.Button, Bind.Key(Key.L));
            debug.Add("RebindJump", ActionType.Button, Bind.Key(Key.R));
            debug.Add("ResetBindings", ActionType.Button, Bind.Key(Key.Backspace));
            world.UseInputActions(actions);
        }

        schedule.AddFlow("Plays", async flow =>
        {
            await flow.NextFrame();
            CheckSettings settings = World.Preferences.Load<CheckSettings>();
            settings.Plays++;
            World.Preferences.Save(settings);
            Log.Info($"played {settings.Plays} times; kept in {World.Preferences.Folder}");
        });

        schedule.AddFlow("Rebind", async flow =>
        {
            while (true)
            {
                await flow.Until(() => World.Input.Pressed("RebindJump"));
                await flow.NextFrame();
                Log.Info($"press a key for Jump (now {World.Input.Prompt(Actions.Player.Jump)}); Escape cancels");
                RebindResult? done = await flow.Rebind(World.Input, Actions.Player.Jump);
                Log.Info(done is null
                    ? "rebinding canceled"
                    : $"Jump is on {done.Source} now, was {done.Previous}" + (done.Clashes.Count > 0 ? $"; {string.Join(", ", done.Clashes.Select(action => action.Path))} has it too" : ""));
            }
        });

        ComponentType<Transform> transform = world.Transform();
        ComponentType<Pilot> pilot = world.Component<Pilot>();
        schedule.Add("Input check", [transform.Write(), pilot.Read()], context =>
        {
            PlayerInput input = context.Input;
            Say(input);

            Vector2 move = input.Vector(Actions.Player.Move);
            bool lift = input.Pressed(Actions.Player.Jump);
            bool drop = input.Released(Actions.Player.Jump);
            foreach (Chunk chunk in context.Chunks)
            {
                Span<Transform> transforms = chunk.GetSpan<Transform>(0);
                ReadOnlySpan<Pilot> pilots = chunk.GetReadOnlySpan<Pilot>(1);
                for (int i = 0; i < transforms.Length; i++)
                {
                    float speed = pilots[i].Speed > 0 ? pilots[i].Speed : 3f;
                    transforms[i].TranslationX += move.X * speed * context.DeltaTime;
                    transforms[i].TranslationZ -= move.Y * speed * context.DeltaTime;
                    transforms[i].TranslationY += lift ? 1f : drop ? -1f : 0f;
                }
            }
        });
    }

    private static void Say(PlayerInput input)
    {
        if (input.DeviceChanged)
        {
            InputDevice device = input.LastDevice;
            Log.Info($"now on {device.Kind}{(device.Kind == InputDeviceKind.Gamepad ? $" ({device.Gamepad}, maker {device.Vendor:X4})" : "")}: Jump is {input.Prompt(Actions.Player.Jump)}, Move is {input.Prompt(Actions.Player.Move)}");
        }

        if (input.Pressed("ResetBindings"))
        {
            input.ResetBindings();
            Log.Info($"the game's bindings again: Jump is {input.Prompt(Actions.Player.Jump)}");
        }

        if (input.Pressed("LockCursor"))
        {
            if (World.Cursor.IsLocked)
            {
                World.Cursor.Unlock();
                World.Cursor.Show();
            }
            else
            {
                World.Cursor.Lock();
                World.Cursor.Hide();
            }

            Log.Info($"cursor {(World.Cursor.IsLocked ? "locked and hidden: move the mouse to look, Escape lets it go" : "free")}");
        }

        if (World.Cursor.IsLocked && input.Pressed("Look"))
        {
            Log.Info($"looking {input.Vector("Look")}");
        }

        if (input.Pressed("ToggleUi"))
        {
            if (input.IsEnabled("UI"))
            {
                input.Disable("UI");
            }
            else
            {
                input.Enable("UI");
            }

            Log.Info($"UI map {(input.IsEnabled("UI") ? "on: the arrows, Enter and Escape are the menu's" : "off")}");
        }

        foreach (string action in new[] { "Jump", "Interact", "Move", "Submit", "Cancel", "Navigate", "Click" })
        {
            if (input.Pressed(action))
            {
                Log.Info($"{action} pressed {Shown(input, action)}");
            }

            if (input.Released(action))
            {
                Log.Info($"{action} released after {input.HeldTime(action):0.00} s");
            }
        }

        if (input.HeldFor("Interact", 0.5f))
        {
            Log.Info("Interact held for half a second");
        }

        if (input.Tapped("Jump", 0.2f))
        {
            Log.Info("Jump tapped");
        }

        if (input.Pressed("Click"))
        {
            Log.Info($"clicked at {input.Vector("Point")}");
        }
    }

    private static string Shown(PlayerInput input, string action) =>
        action is "Move" or "Navigate"
            ? input.Vector(action).ToString()
            : input.Value(action).ToString("0.00");
}
