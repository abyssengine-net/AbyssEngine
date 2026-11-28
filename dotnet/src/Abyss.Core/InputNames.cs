using System.Text;

namespace Abyss.Core;

/// <summary>
/// What keys and buttons are called where a player reads them: <c>Space</c>, <c>Up Arrow</c>,
/// <c>Left Shift</c>; a gamepad's by its maker - <c>A</c>, <c>Cross</c> or <c>B</c> for the one at
/// the bottom. What <see cref="PlayerInput.Prompt"/> says, for a game's own menus as well.
/// </summary>
public static class InputNames
{
    /// <summary>What <paramref name="source"/> is called, a gamepad's button as <paramref name="pad"/>'s maker labels it.</summary>
    public static string Of(BindingSource source, GamepadKind pad = GamepadKind.Other) => source.Kind switch
    {
        SourceKind.Key => Key(source.Name),
        SourceKind.Mouse => source.Name switch
        {
            "Left" or "Right" or "Middle" or "Back" or "Forward" => $"Mouse {source.Name} Button",
            _ => $"Mouse {source.Name}",
        },
        SourceKind.Stick => source.Name == nameof(GamepadStick.DPad) ? "D-Pad" : $"{source.Name} Stick",
        SourceKind.Button => Enum.TryParse(source.Name, out GamepadButton button) ? Button(button, pad) : Words(source.Name),
        _ => Words(source.Name),
    };

    /// <summary>
    /// What <paramref name="binding"/> is called: its source, or a composite's parts one after
    /// another - <c>W/A/S/D</c>, up, left, down and right as they sit on the keys; <c>A/D</c>.
    /// </summary>
    public static string Of(InputBinding binding, GamepadKind pad = GamepadKind.Other)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (binding.Source is { } source)
        {
            return Of(source, pad);
        }

        string[] order = ["up", "left", "down", "right", "negative", "positive"];
        return string.Join('/', binding.Parts
            .OrderBy(part => Array.IndexOf(order, part.Name) is int at && at >= 0 ? at : order.Length)
            .Select(part => Of(part.Source, pad)));
    }

    /// <summary>A key's name as people say it: <c>ArrowUp</c> is Up Arrow, <c>ShiftLeft</c> Left Shift, <c>Digit1</c> 1.</summary>
    public static string Key(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name switch
        {
            _ when name.StartsWith("Arrow", StringComparison.Ordinal) => $"{name[5..]} Arrow",
            _ when name.StartsWith("Digit", StringComparison.Ordinal) => name[5..],
            _ when name.StartsWith("Numpad", StringComparison.Ordinal) => $"Num {Words(name[6..])}",
            _ when name.EndsWith("Left", StringComparison.Ordinal) && name.Length > 4 => $"Left {Short(name[..^4])}",
            _ when name.EndsWith("Right", StringComparison.Ordinal) && name.Length > 5 => $"Right {Short(name[..^5])}",
            _ => Words(name),
        };
    }

    /// <summary>
    /// A gamepad's button as <paramref name="pad"/>'s maker labels it; by where it is - South, Left
    /// Shoulder - for <see cref="GamepadKind.Other"/>.
    /// </summary>
    public static string Button(GamepadButton button, GamepadKind pad = GamepadKind.Other)
    {
        string name = button.ToString();
        if (name.StartsWith("DPad", StringComparison.Ordinal))
        {
            return $"D-Pad {name[4..]}";
        }

        return (pad, button) switch
        {
            (GamepadKind.Xbox, _) => button switch
            {
                GamepadButton.South => "A",
                GamepadButton.East => "B",
                GamepadButton.West => "X",
                GamepadButton.North => "Y",
                GamepadButton.LeftShoulder => "LB",
                GamepadButton.RightShoulder => "RB",
                GamepadButton.LeftTrigger => "LT",
                GamepadButton.RightTrigger => "RT",
                GamepadButton.Select => "View",
                GamepadButton.Start => "Menu",
                GamepadButton.LeftStickPress => "LS",
                _ => "RS",
            },
            (GamepadKind.PlayStation, _) => button switch
            {
                GamepadButton.South => "Cross",
                GamepadButton.East => "Circle",
                GamepadButton.West => "Square",
                GamepadButton.North => "Triangle",
                GamepadButton.LeftShoulder => "L1",
                GamepadButton.RightShoulder => "R1",
                GamepadButton.LeftTrigger => "L2",
                GamepadButton.RightTrigger => "R2",
                GamepadButton.Select => "Create",
                GamepadButton.Start => "Options",
                GamepadButton.LeftStickPress => "L3",
                _ => "R3",
            },
            (GamepadKind.Nintendo, _) => button switch
            {
                GamepadButton.South => "B",
                GamepadButton.East => "A",
                GamepadButton.West => "Y",
                GamepadButton.North => "X",
                GamepadButton.LeftShoulder => "L",
                GamepadButton.RightShoulder => "R",
                GamepadButton.LeftTrigger => "ZL",
                GamepadButton.RightTrigger => "ZR",
                GamepadButton.Select => "−",
                GamepadButton.Start => "+",
                GamepadButton.LeftStickPress => "Left Stick Press",
                _ => "Right Stick Press",
            },
            _ => Words(name),
        };
    }

    /// <summary>Which device <paramref name="source"/> is on: the keyboard and mouse, or a gamepad.</summary>
    public static InputDeviceKind DeviceOf(BindingSource source) =>
        source.Kind is SourceKind.Key or SourceKind.Mouse ? InputDeviceKind.KeyboardMouse : InputDeviceKind.Gamepad;

    /// <summary>Which device <paramref name="binding"/> is on: its source's, or a composite's first part's.</summary>
    public static InputDeviceKind DeviceOf(InputBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        return binding.Source is { } source ? DeviceOf(source)
            : binding.Parts.Count > 0 ? DeviceOf(binding.Parts[0].Source)
            : InputDeviceKind.None;
    }

    private static string Short(string name) => name switch
    {
        "Control" => "Ctrl",
        _ => Words(name),
    };

    /// <summary>A name written together, <c>LeftShoulder</c>, as words: Left Shoulder.</summary>
    private static string Words(string name)
    {
        var words = new StringBuilder(name.Length + 4);
        for (int at = 0; at < name.Length; at++)
        {
            if (at > 0 && char.IsUpper(name[at]) && !char.IsUpper(name[at - 1]) && name[at - 1] != ' ')
            {
                words.Append(' ');
            }

            words.Append(name[at]);
        }

        return words.ToString().Trim();
    }
}
