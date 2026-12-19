using System.Text.Json;
using Abyss.Core;
using ModelContextProtocol;

namespace Abyss.Editor.Agents;

/// <summary>What a step of <c>send_input</c> does.</summary>
internal enum StepKind
{
    /// <summary>A key or button goes down.</summary>
    Down,

    /// <summary>A key or button comes up.</summary>
    Up,

    /// <summary>Nothing, for a time: a frame at least.</summary>
    Wait,

    /// <summary>The mouse moves.</summary>
    Move,

    /// <summary>The wheel turns.</summary>
    Scroll,

    /// <summary>A gamepad's stick or trigger is pushed to a value.</summary>
    Axis,
}

/// <summary>What a key or button step presses: a key, a mouse button or a gamepad's button.</summary>
internal enum ControlKind
{
    /// <summary>None: the step presses nothing.</summary>
    None,

    /// <summary>A key of the keyboard.</summary>
    Key,

    /// <summary>A mouse button.</summary>
    Mouse,

    /// <summary>A gamepad's button.</summary>
    Button,
}

/// <summary>One step of <c>send_input</c>, as it is played: a step given is one or a few of these.</summary>
internal sealed record InputStep(StepKind Kind)
{
    /// <summary>What it presses or lets go of, for <see cref="StepKind.Down"/> and <see cref="StepKind.Up"/>.</summary>
    public ControlKind Control { get; init; }

    /// <summary>The key, for a key's step.</summary>
    public Key Key { get; init; }

    /// <summary>The mouse button, for a mouse button's step.</summary>
    public MouseButtons Mouse { get; init; }

    /// <summary>The gamepad's button, for its step.</summary>
    public GamepadButton Button { get; init; }

    /// <summary>The gamepad's axis, for <see cref="StepKind.Axis"/>.</summary>
    public GamepadAxis Axis { get; init; }

    /// <summary>How long a <see cref="StepKind.Wait"/> lasts; none for a frame.</summary>
    public TimeSpan Wait { get; init; }

    /// <summary>How far, for a move or a turn of the wheel; the axis's value in <see cref="X"/>.</summary>
    public float X { get; init; }

    /// <summary>How far down, for a move, or the wheel's other way.</summary>
    public float Y { get; init; }

    /// <summary>Whether it uses a gamepad, which is connected for the input.</summary>
    public bool UsesPad => Control == ControlKind.Button || Kind == StepKind.Axis;

    /// <summary>The steps one step given plays.</summary>
    /// <exception cref="McpException">It is not a step, saying what one is.</exception>
    public static IEnumerable<InputStep> Read(JsonElement step)
    {
        if (step.ValueKind != JsonValueKind.Object)
        {
            throw Refused($"{step.GetRawText()} is not a step");
        }

        if (step.TryGetProperty("wait", out JsonElement wait))
        {
            return [new InputStep(StepKind.Wait) { Wait = Time(wait, "wait") }];
        }

        if (step.TryGetProperty("move", out JsonElement move))
        {
            (float x, float y) = Pair(move, "move");
            return [new InputStep(StepKind.Move) { X = x, Y = y }];
        }

        if (step.TryGetProperty("scroll", out JsonElement scroll))
        {
            (float x, float y) = Pair(scroll, "scroll");
            return [new InputStep(StepKind.Scroll) { X = x, Y = y }];
        }

        TimeSpan? held = step.TryGetProperty("for", out JsonElement lasting) ? Time(lasting, "for") : null;
        if (step.TryGetProperty("axis", out JsonElement axis))
        {
            GamepadAxis named = Named<GamepadAxis>(axis, "axis");
            float value = step.TryGetProperty("value", out JsonElement given) && given.TryGetDouble(out double number) && double.IsFinite(number)
                ? (float)Math.Clamp(number, -1, 1)
                : throw Refused("an axis step gives its value, -1 to 1: {\"axis\": \"LeftStickX\", \"value\": 1}");
            var pushed = new InputStep(StepKind.Axis) { Axis = named, X = value };
            return held is { } time ? [pushed, new InputStep(StepKind.Wait) { Wait = time }, pushed with { X = 0 }] : [pushed];
        }

        InputStep pressed;
        if (step.TryGetProperty("key", out JsonElement key))
        {
            pressed = new InputStep(StepKind.Down) { Control = ControlKind.Key, Key = Named<Key>(key, "key") };
        }
        else if (step.TryGetProperty("mouse", out JsonElement mouse))
        {
            MouseButtons button = Named<MouseButtons>(mouse, "mouse");
            pressed = button != MouseButtons.None
                ? new InputStep(StepKind.Down) { Control = ControlKind.Mouse, Mouse = button }
                : throw Refused("None is no mouse button");
        }
        else if (step.TryGetProperty("button", out JsonElement button))
        {
            pressed = new InputStep(StepKind.Down) { Control = ControlKind.Button, Button = Named<GamepadButton>(button, "button") };
        }
        else
        {
            throw Refused($"{step.GetRawText()} is not a step: a step is a key, mouse, button, axis, move, scroll or wait");
        }

        if (step.TryGetProperty("down", out JsonElement down))
        {
            return down.ValueKind switch
            {
                JsonValueKind.True => [pressed],
                JsonValueKind.False => [pressed with { Kind = StepKind.Up }],
                _ => throw Refused("down is true or false"),
            };
        }

        return [pressed, new InputStep(StepKind.Wait) { Wait = held ?? TimeSpan.Zero }, pressed with { Kind = StepKind.Up }];
    }

    private static TimeSpan Time(JsonElement seconds, string what) =>
        seconds.TryGetDouble(out double number) && double.IsFinite(number) && number >= 0
            ? TimeSpan.FromSeconds(number)
            : throw Refused($"{what} is a number of seconds, not {seconds.GetRawText()}");

    private static (float X, float Y) Pair(JsonElement pair, string what) =>
        pair.ValueKind == JsonValueKind.Array && pair.GetArrayLength() == 2
            && pair[0].TryGetDouble(out double x) && pair[1].TryGetDouble(out double y) && double.IsFinite(x) && double.IsFinite(y)
            ? ((float)x, (float)y)
            : throw Refused($"{what} is two numbers, [x, y]");

    /// <summary>The value of <typeparamref name="T"/> named by <paramref name="name"/>, as settings/input.json names it, ignoring case.</summary>
    private static T Named<T>(JsonElement name, string what)
        where T : struct, Enum
    {
        string given = name.ValueKind == JsonValueKind.String ? name.GetString()!.Trim() : name.GetRawText();
        foreach (string each in Enum.GetNames<T>())
        {
            if (string.Equals(each, given, StringComparison.OrdinalIgnoreCase))
            {
                return Enum.Parse<T>(each);
            }
        }

        throw Refused(what switch
        {
            "key" => $"there is no key called {given}: keys are named as settings/input.json names them, such as Space, W, ArrowLeft, Digit1",
            _ => $"there is no {what} called {given}: the names are {string.Join(", ", Enum.GetNames<T>().Where(each => each != "None"))}",
        });
    }

    private static McpException Refused(string why) => new(why);
}

/// <summary>
/// Plays <c>send_input</c>'s steps into the game a frame's worth at a time, through what the game alone reads
/// (<see cref="World.PlayKey"/>), and a gamepad connected for them where they press one; lets go of all of it once
/// they are done or given up on.
/// </summary>
internal sealed class InputPlayer(IReadOnlyList<InputStep> steps)
{
    private readonly bool _usesPad = steps.Any(step => step.UsesPad);
    private readonly HashSet<GamepadButton> _buttons = [];
    private readonly HashSet<GamepadAxis> _axes = [];
    private SimulatedGamepad? _pad;
    private int _at;
    private TimeSpan? _waiting;
    private bool _letGo;

    /// <summary>Plays a frame's worth of the steps.</summary>
    /// <returns>Whether every step is done, and what was held let go of and read so.</returns>
    public bool Frame(World world, TimeSpan delta)
    {
        // A gamepad is one from the frame after it is connected.
        if (_usesPad && _pad is null)
        {
            _pad = world.SimulateGamepad();
            return false;
        }

        if (_waiting is { } left)
        {
            left -= delta;
            if (left > TimeSpan.Zero)
            {
                _waiting = left;
                return false;
            }

            _waiting = null;
        }

        while (_at < steps.Count)
        {
            InputStep step = steps[_at++];
            switch (step.Kind)
            {
                case StepKind.Wait:
                    _waiting = step.Wait;
                    return false;
                case StepKind.Down or StepKind.Up:
                    Press(world, step, step.Kind == StepKind.Down);
                    break;
                case StepKind.Move:
                    world.PlayMouseMotion(step.X, step.Y);
                    break;
                case StepKind.Scroll:
                    world.PlayScroll(step.X, step.Y);
                    break;
                case StepKind.Axis:
                    _pad!.Move(step.Axis, step.X);
                    _axes.Add(step.Axis);
                    break;
            }
        }

        // What is still held let go of, and read so by a frame, before the input is done.
        if (!_letGo)
        {
            Release(world);
            _letGo = true;
            return false;
        }

        _pad?.Disconnect();
        _pad = null;
        return true;
    }

    /// <summary>Lets go of everything held at once and takes the gamepad away: the input given up on.</summary>
    public void LetGo(World world)
    {
        Release(world);
        _pad?.Disconnect();
        _pad = null;
    }

    private void Press(World world, InputStep step, bool down)
    {
        switch (step.Control)
        {
            case ControlKind.Key:
                world.PlayKey(step.Key, down);
                break;
            case ControlKind.Mouse:
                world.PlayMouseButton(step.Mouse, down);
                break;
            case ControlKind.Button:
                _pad!.Press(step.Button, down ? 1f : 0f);
                if (down)
                {
                    _buttons.Add(step.Button);
                }
                else
                {
                    _buttons.Remove(step.Button);
                }

                break;
        }
    }

    private void Release(World world)
    {
        world.LetGoOfPlayed();
        if (_pad is { } pad)
        {
            foreach (GamepadButton button in _buttons)
            {
                pad.Release(button);
            }

            foreach (GamepadAxis axis in _axes)
            {
                pad.Move(axis, 0f);
            }
        }

        _buttons.Clear();
        _axes.Clear();
    }
}
