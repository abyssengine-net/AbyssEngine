using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>Which kind of device a player last used; see <see cref="PlayerInput.LastDevice"/>.</summary>
public enum InputDeviceKind
{
    /// <summary>None yet.</summary>
    None = 0,

    /// <summary>The keyboard and the mouse.</summary>
    KeyboardMouse = 1,

    /// <summary>A gamepad.</summary>
    Gamepad = 2,
}

/// <summary>Whose gamepad it is, which is what its buttons are labeled: A, Cross or B for the one at the bottom.</summary>
public enum GamepadKind
{
    /// <summary>One of another maker's, or one that does not say: its buttons named by where they are.</summary>
    Other,

    /// <summary>Microsoft's: A, B, X, Y.</summary>
    Xbox,

    /// <summary>Sony's: Cross, Circle, Square, Triangle.</summary>
    PlayStation,

    /// <summary>Nintendo's: B, A, Y, X, the bottom one B.</summary>
    Nintendo,
}

/// <summary>The device a player last used.</summary>
/// <param name="Kind">The keyboard and mouse, or a gamepad.</param>
/// <param name="Vendor">A gamepad's maker's number, as USB numbers them; zero for the keyboard, or a pad that does not say.</param>
public readonly record struct InputDevice(InputDeviceKind Kind, ushort Vendor)
{
    /// <summary>Whose gamepad it is, by its maker's number; <see cref="GamepadKind.Other"/> for the keyboard and mouse.</summary>
    public GamepadKind Gamepad => Kind != InputDeviceKind.Gamepad ? GamepadKind.Other : Vendor switch
    {
        0x045E => GamepadKind.Xbox,
        0x054C => GamepadKind.PlayStation,
        0x057E => GamepadKind.Nintendo,
        _ => GamepadKind.Other,
    };
}

/// <summary>Laid out as <c>abyss_core::input::actions::DeviceState</c> is.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct DeviceReading
{
    public readonly uint Kind;
    public readonly uint Vendor;
    public readonly uint Changed;
}

/// <summary>A player's own binding, in place of the game's: what <see cref="PlayerInput.Rebind"/> puts there.</summary>
/// <param name="Binding">The identity of the game's binding it is in place of.</param>
/// <param name="Part">Which part of a composite — <c>up</c>, <c>negative</c> — or null for the whole binding.</param>
/// <param name="Source">What it reads.</param>
public readonly record struct Rebinding(ulong Binding, string? Part, BindingSource Source);

/// <summary>What <see cref="PlayerInput.Rebind"/> did.</summary>
/// <param name="Source">What the binding reads now.</param>
/// <param name="Previous">What it read before.</param>
/// <param name="Clashes">The other actions of its map the player has on <paramref name="Source"/> too, which the game may move or tell them of.</param>
public sealed record RebindResult(BindingSource Source, BindingSource Previous, IReadOnlyList<InputAction> Clashes);

/// <summary>What <see cref="GameCode.Rebind"/> listens for.</summary>
public sealed record RebindOptions
{
    /// <summary>Escape or Start cancels, the binding's own device alone is heard, and every mouse button.</summary>
    public static RebindOptions Default { get; } = new();

    /// <summary>What cancels it, leaving the binding as it was: Escape and a gamepad's Start.</summary>
    public IReadOnlyList<BindingSource> Cancel { get; init; } = [BindingSource.Of(Key.Escape), BindingSource.Of(GamepadButton.Start)];

    /// <summary>
    /// Whether whatever device is used is bound: false hears the device the binding reads now
    /// alone — the keyboard and mouse for a key, a gamepad for a button — so a menu with a column
    /// for each keeps them apart.
    /// </summary>
    public bool AnyDevice { get; init; }

    /// <summary>The mouse buttons heard; a game whose menu is clicked through may leave the left one out.</summary>
    public MouseButtons Mouse { get; init; } = MouseButtons.Left | MouseButtons.Right | MouseButtons.Middle | MouseButtons.Back | MouseButtons.Forward;
}

public sealed partial class PlayerInput
{
    /// <summary>This player's own bindings, in place of the game's.</summary>
    public IReadOnlyList<Rebinding> Rebindings => _world.RebindingsOf(Player);

    /// <summary>
    /// Binds the <paramref name="binding"/>th binding of <paramref name="action"/> — of its
    /// composite, the part <paramref name="part"/> — to <paramref name="source"/> for this player,
    /// in place of the game's, from the next frame; kept in the player's folder, where the game
    /// has one, and read back as it starts again.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Bound even where another action of its map has the source too: the result says which, for
    /// the game to move theirs or tell the player. The game's own source put back is the game's
    /// binding again, nothing of the player's kept for it.
    /// </para>
    /// <para>
    /// <see cref="GameCode.Rebind"/> listens for what the player presses next and binds it.
    /// </para>
    /// </remarks>
    /// <param name="action">The action.</param>
    /// <param name="binding">Which of its bindings, from zero, in the order <see cref="InputAction.Bindings"/> has them.</param>
    /// <param name="source">What it reads now.</param>
    /// <param name="part">For a composite, which part: <c>up</c>, <c>down</c>, <c>left</c> or <c>right</c>; <c>negative</c> or <c>positive</c>.</param>
    /// <exception cref="ArgumentException">No action in use is the one named, a composite's part is not said or is not one of its, or the source does not fit.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The action has no binding <paramref name="binding"/>.</exception>
    public RebindResult Rebind(ActionName action, int binding, BindingSource source, string? part = null) =>
        _world.Rebind(Player, action, binding, part, source);

    /// <summary>What the <paramref name="binding"/>th binding of <paramref name="action"/>, or the part <paramref name="part"/> of it, reads for this player: theirs, or the game's.</summary>
    /// <exception cref="ArgumentException">As <see cref="Rebind"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">As <see cref="Rebind"/>.</exception>
    public BindingSource SourceOf(ActionName action, int binding = 0, string? part = null) =>
        _world.SourceOf(Player, action, binding, part);

    /// <summary>Whether this player has a binding of their own in place of that one.</summary>
    /// <exception cref="ArgumentException">As <see cref="Rebind"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">As <see cref="Rebind"/>.</exception>
    public bool IsRebound(ActionName action, int binding = 0, string? part = null) =>
        _world.IsRebound(Player, action, binding, part);

    /// <summary>Puts the game's binding back in place of this player's own, or a composite's part.</summary>
    /// <returns>Whether they had one there.</returns>
    /// <exception cref="ArgumentException">As <see cref="Rebind"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">As <see cref="Rebind"/>.</exception>
    public bool ResetBinding(ActionName action, int binding = 0, string? part = null) =>
        _world.ResetBinding(Player, action, binding, part);

    /// <summary>Puts the game's bindings back in place of every one of this player's own.</summary>
    public void ResetBindings() => _world.ResetBindings(Player);

    /// <summary>The other actions of <paramref name="action"/>'s map this player has on <paramref name="source"/>.</summary>
    /// <exception cref="ArgumentException">No action in use is the one named.</exception>
    public IReadOnlyList<InputAction> ClashesOf(ActionName action, BindingSource source) => _world.ClashesOf(Player, action, source);

    /// <summary>
    /// What to press for <paramref name="action"/>, named for the device this player last used:
    /// <c>Space</c>, <c>A</c> on one maker's pad and <c>Cross</c> on another's, <c>W/A/S/D</c> for
    /// four keys — its first binding on that device, the player's own where they have one, or its
    /// first at all where none is; nothing for an action with no bindings.
    /// </summary>
    /// <exception cref="ArgumentException">No action in use is the one named.</exception>
    public string Prompt(ActionName action) => _world.Prompt(Player, action, LastDevice);
}

public abstract partial class GameCode
{
    /// <summary>
    /// Listens for what the player presses next and binds the <paramref name="binding"/>th binding of
    /// <paramref name="action"/> to it, as <see cref="PlayerInput.Rebind"/> does; null where it was
    /// canceled, by Escape or Start unless <paramref name="options"/> say otherwise —
    /// <c>RebindResult? done = await flow.Rebind(input, Actions.Player.Jump);</c>.
    /// </summary>
    /// <remarks>
    /// Heard is what goes down after it begins — not the click that began it — on the device the
    /// binding reads now, and what fits it: a key or button for a button or a composite's part, a
    /// stick for a vector. Anything else is passed over, and it listens on. There is one ear: the
    /// editor's Input page listening as well hears the same.
    /// </remarks>
    /// <exception cref="ArgumentException">As <see cref="PlayerInput.Rebind"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">As <see cref="PlayerInput.Rebind"/>.</exception>
    public async Task<RebindResult?> Rebind(PlayerInput input, ActionName action, int binding = 0, string? part = null, RebindOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        RebindOptions said = options ?? RebindOptions.Default;
        InputAction found = World.InputActionNamed(action);
        InputDeviceKind device = said.AnyDevice ? InputDeviceKind.None : InputNames.DeviceOf(input.SourceOf(action, binding, part));
        ActionType reads = part is null ? found.Type : ActionType.Button;

        BindingSource? heard = null;
        World.ListenForInput(true, said.Mouse);

        // A game stopped mid-wait never comes back here, so it stops listening as it stops.
        using CancellationTokenRegistration stop = Stopping.Register(() => World.StopListeningQuietly());
        try
        {
            await Until(() =>
            {
                if (World.HeardInput is not { } next)
                {
                    return false;
                }

                BindingSource source = next.ToSource(reads);
                if (said.Cancel.Contains(source))
                {
                    return true;
                }

                bool fits = (device == InputDeviceKind.None || InputNames.DeviceOf(source) == device)
                    && (part is null ? new InputBinding { Source = source }.Problem(found.Type) is null : source.IsPressed);
                if (fits)
                {
                    heard = source;
                    return true;
                }

                World.ListenForInput(true, said.Mouse);
                return false;
            }).ConfigureAwait(true);
        }
        finally
        {
            World.StopListeningQuietly();
        }

        return heard is { } bound ? input.Rebind(action, binding, bound, part) : null;
    }
}

public sealed unsafe partial class World
{
    /// <summary>The version of the players' bindings file this build writes, and the newest it reads.</summary>
    private const int BindingsVersion = 1;

    private const string BindingsFile = Preferences.InputBindingsName + ".json";

    private readonly List<Rebinding>?[] _rebindings = new List<Rebinding>?[MaxPlayers];

    internal IReadOnlyList<Rebinding> RebindingsOf(int player)
    {
        lock (_inputLock)
        {
            return [.. _rebindings[player] ?? []];
        }
    }

    internal RebindResult Rebind(int player, ActionName name, int binding, string? part, BindingSource source)
    {
        ThrowIfDisposed();
        RebindResult result;
        lock (_inputLock)
        {
            InputAction action = InputActionNamed(name);
            InputBinding bound = BindingAt(action, binding);
            BindingSource original = OriginalOf(action, binding, bound, part);
            if (Misfit(action, part, source) is { } why)
            {
                throw new ArgumentException($"{action.Path}'s binding {binding} cannot read {source}: it {why}", nameof(source));
            }

            BindingSource previous = Effective(player, bound.Id, part) ?? original;
            List<Rebinding> kept = [.. (_rebindings[player] ?? []).Where(rebinding => !(rebinding.Binding == bound.Id && rebinding.Part == part))];
            if (source != original)
            {
                kept.Add(new Rebinding(bound.Id, part, source));
            }

            Push(player, kept);
            result = new RebindResult(source, previous, Clashes(player, action, source));
        }

        SaveBindings();
        return result;
    }

    internal BindingSource SourceOf(int player, ActionName name, int binding, string? part)
    {
        lock (_inputLock)
        {
            InputAction action = InputActionNamed(name);
            InputBinding bound = BindingAt(action, binding);
            return Effective(player, bound.Id, part) ?? OriginalOf(action, binding, bound, part);
        }
    }

    internal bool IsRebound(int player, ActionName name, int binding, string? part)
    {
        lock (_inputLock)
        {
            InputAction action = InputActionNamed(name);
            InputBinding bound = BindingAt(action, binding);
            OriginalOf(action, binding, bound, part);
            return Effective(player, bound.Id, part) is not null;
        }
    }

    internal bool ResetBinding(int player, ActionName name, int binding, string? part)
    {
        ThrowIfDisposed();
        lock (_inputLock)
        {
            InputAction action = InputActionNamed(name);
            InputBinding bound = BindingAt(action, binding);
            OriginalOf(action, binding, bound, part);
            List<Rebinding> had = _rebindings[player] ?? [];
            List<Rebinding> kept = [.. had.Where(rebinding => !(rebinding.Binding == bound.Id && rebinding.Part == part))];
            if (kept.Count == had.Count)
            {
                return false;
            }

            Push(player, kept);
        }

        SaveBindings();
        return true;
    }

    internal void ResetBindings(int player)
    {
        ThrowIfDisposed();
        lock (_inputLock)
        {
            if (_rebindings[player] is not { Count: > 0 })
            {
                return;
            }

            Push(player, []);
        }

        SaveBindings();
    }

    internal IReadOnlyList<InputAction> ClashesOf(int player, ActionName name, BindingSource source)
    {
        lock (_inputLock)
        {
            return Clashes(player, InputActionNamed(name), source);
        }
    }

    internal string Prompt(int player, ActionName name, InputDevice device)
    {
        lock (_inputLock)
        {
            InputAction action = InputActionNamed(name);
            InputDeviceKind wanted = device.Kind == InputDeviceKind.None ? InputDeviceKind.KeyboardMouse : device.Kind;
            InputBinding? first = null;
            foreach (InputBinding binding in action.Bindings)
            {
                InputBinding reads = AsPlayerHasIt(player, binding);
                first ??= reads;
                if (InputNames.DeviceOf(reads) == wanted)
                {
                    return InputNames.Of(reads, device.Gamepad);
                }
            }

            return first is null ? "" : InputNames.Of(first, device.Gamepad);
        }
    }

    /// <summary>Stops listening, as a game stops: nothing said where the world is gone.</summary>
    internal void StopListeningQuietly()
    {
        if (_handle != 0)
        {
            ListenForInput(false);
        }
    }

    /// <summary>
    /// Reads each player's own bindings back from the player's folder — the ones that still fit the
    /// actions in use — as the folder is said and as actions are used; nothing where there is no
    /// folder.
    /// </summary>
    internal void RestoreBindings()
    {
        ThrowIfDisposed();
        if (_inputActions is null || Preferences.Folder is null)
        {
            return;
        }

        List<Rebinding>[] saved = ReadBindings();
        lock (_inputLock)
        {
            for (int player = 0; player < MaxPlayers; player++)
            {
                List<Rebinding> fit = [.. saved[player].Where(rebinding => Fits(_inputActions, rebinding))];
                if (fit.Count > 0 || _rebindings[player] is { Count: > 0 })
                {
                    Push(player, fit);
                }
            }
        }
    }

    /// <summary>Keeps only the players' own bindings that fit the actions in use, as the engine does as they change.</summary>
    private void KeepFittingBindings()
    {
        for (int player = 0; player < MaxPlayers; player++)
        {
            _rebindings[player]?.RemoveAll(rebinding => !Fits(_inputActions!, rebinding));
        }
    }

    /// <summary>Forgets every player's own bindings, as the engine does as actions are used.</summary>
    private void ForgetBindings() => Array.Clear(_rebindings);

    /// <summary>Tells the engine <paramref name="player"/>'s own bindings and keeps them; under <see cref="_inputLock"/>.</summary>
    private void Push(int player, List<Rebinding> rebindings)
    {
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_input_set_overrides(_handle, (uint)player, ToJson(rebindings)), nameof(AbyssFfi.abyss_input_set_overrides));
        _rebindings[player] = rebindings;
    }

    /// <summary>The player's own source for a binding, or a composite's part, or null where they have the game's.</summary>
    private BindingSource? Effective(int player, ulong binding, string? part)
    {
        foreach (Rebinding rebinding in _rebindings[player] ?? [])
        {
            if (rebinding.Binding == binding && rebinding.Part == part)
            {
                return rebinding.Source;
            }
        }

        return null;
    }

    /// <summary>A binding as a player has it: their own sources in place of the game's.</summary>
    private InputBinding AsPlayerHasIt(int player, InputBinding binding) => binding.Source is not null
        ? binding with { Source = Effective(player, binding.Id, null) ?? binding.Source }
        : binding with { Parts = [.. binding.Parts.Select(part => part with { Source = Effective(player, binding.Id, part.Name) ?? part.Source })] };

    private List<InputAction> Clashes(int player, InputAction action, BindingSource source)
    {
        var clashes = new List<InputAction>();
        foreach (InputAction other in action.Map.Actions)
        {
            if (other.Id != action.Id && other.Bindings.Any(binding => Reads(AsPlayerHasIt(player, binding), source)))
            {
                clashes.Add(other);
            }
        }

        return clashes;
    }

    private static bool Reads(InputBinding binding, BindingSource source) =>
        binding.Source == source || binding.Parts.Any(part => part.Source == source);

    private static InputBinding BindingAt(InputAction action, int binding)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(binding);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(binding, action.Bindings.Count);
        return action.Bindings[binding];
    }

    /// <summary>What the game's binding reads, or its composite's part, refusing a part not said or not one of its.</summary>
    private static BindingSource OriginalOf(InputAction action, int at, InputBinding binding, string? part)
    {
        if (binding.Source is { } source)
        {
            return part is null
                ? source
                : throw new ArgumentException($"{action.Path}'s binding {at} is no composite, and has no part {part}.", nameof(part));
        }

        if (part is null)
        {
            throw new ArgumentException($"{action.Path}'s binding {at} is a composite: say which of its parts.", nameof(part));
        }

        foreach (CompositePart found in binding.Parts)
        {
            if (found.Name == part)
            {
                return found.Source;
            }
        }

        throw new ArgumentException($"{action.Path}'s binding {at} has no part {part}.", nameof(part));
    }

    /// <summary>Why <paramref name="source"/> does not fit a binding of <paramref name="action"/>, or its part; null where it does.</summary>
    private static string? Misfit(InputAction action, string? part, BindingSource source) => part is null
        ? new InputBinding { Source = source }.Problem(action.Type)
        : source.IsPressed ? null : "is a composite's part, which is a key, mouse button or gamepad button";

    /// <summary>Whether a player's own binding still fits the actions: its binding there, its part one of the binding's, and its source of the shape.</summary>
    private static bool Fits(InputActions actions, Rebinding rebinding)
    {
        foreach (InputAction action in actions.AllActions)
        {
            foreach (InputBinding binding in action.Bindings)
            {
                if (binding.Id == rebinding.Binding)
                {
                    bool partFits = rebinding.Part is null ? binding.Source is not null : binding.Parts.Any(part => part.Name == rebinding.Part);
                    return partFits && Misfit(action, rebinding.Part, rebinding.Source) is null;
                }
            }
        }

        return false;
    }

    private static string ToJson(List<Rebinding> rebindings)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteRebindings(writer, rebindings);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void WriteRebindings(Utf8JsonWriter writer, List<Rebinding> rebindings)
    {
        writer.WriteStartArray();
        foreach (Rebinding rebinding in rebindings)
        {
            writer.WriteStartObject();
            writer.WriteString("binding", rebinding.Binding.ToString("x16", System.Globalization.CultureInfo.InvariantCulture));
            if (rebinding.Part is { } part)
            {
                writer.WriteString("part", part);
            }

            writer.WriteString(rebinding.Source.Field, rebinding.Source.Name);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Keeps every player's own bindings in the player's folder, where there is one; a failure is said in the log, the bindings kept as they are.</summary>
    private void SaveBindings()
    {
        try
        {
            if (Preferences.Folder is null)
            {
                return;
            }

            List<Rebinding>[] lists;
            lock (_inputLock)
            {
                lists = [.. _rebindings.Select(list => list is null ? new List<Rebinding>() : [.. list])];
            }

            if (lists.All(list => list.Count == 0))
            {
                Preferences.Delete(BindingsFile);
                return;
            }

            using var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("abyssInputBindings", BindingsVersion);
                writer.WriteStartArray("players");
                for (int player = 0; player < lists.Length; player++)
                {
                    if (lists[player].Count == 0)
                    {
                        continue;
                    }

                    writer.WriteStartObject();
                    writer.WriteNumber("player", player);
                    writer.WritePropertyName("bindings");
                    WriteRebindings(writer, lists[player]);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            Preferences.Write(BindingsFile, [.. buffer.ToArray(), (byte)'\n']);
        }
        catch (AbyssException unwritten)
        {
            Log.Write(LogSeverity.Warning, "input", $"The players' bindings could not be kept: {unwritten.Message}");
        }
    }

    /// <summary>Each player's own bindings as the player's folder has them; none for a player it has none of, or a file that cannot be read, said in the log.</summary>
    private List<Rebinding>[] ReadBindings()
    {
        var lists = new List<Rebinding>[MaxPlayers];
        for (int player = 0; player < MaxPlayers; player++)
        {
            lists[player] = [];
        }

        try
        {
            if (Preferences.ReadText(BindingsFile) is not { } text)
            {
                return lists;
            }

            using JsonDocument document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssInputBindings", out JsonElement version)
                || !version.TryGetInt32(out int number)
                || number < 1
                || number > BindingsVersion)
            {
                throw new JsonException($"it is not players' bindings this build reads (\"abyssInputBindings\" up to {BindingsVersion})");
            }

            foreach (JsonElement player in root.GetProperty("players").EnumerateArray())
            {
                int at = player.GetProperty("player").GetInt32();
                if (at < 0 || at >= MaxPlayers)
                {
                    continue;
                }

                foreach (JsonElement item in player.GetProperty("bindings").EnumerateArray())
                {
                    if (RebindingOf(item) is { } read)
                    {
                        lists[at].Add(read);
                    }
                }
            }
        }
        catch (Exception unread) when (unread is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or AbyssException)
        {
            Log.Write(LogSeverity.Warning, "input", $"The players' bindings ({BindingsFile}) could not be read, so they have the game's: {unread.Message}");
            for (int player = 0; player < MaxPlayers; player++)
            {
                lists[player].Clear();
            }
        }

        return lists;
    }

    /// <summary>One player's own binding as the file has it, or null where it names nothing this build knows.</summary>
    private static Rebinding? RebindingOf(JsonElement item)
    {
        if (!item.TryGetProperty("binding", out JsonElement written)
            || !ulong.TryParse(written.GetString(), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out ulong binding))
        {
            return null;
        }

        string? part = item.TryGetProperty("part", out JsonElement named) ? named.GetString() : null;
        foreach (string field in BindingSource.Fields)
        {
            if (item.TryGetProperty(field, out JsonElement value)
                && value.GetString() is { } name
                && BindingSource.Named(field, name) is { } source)
            {
                return new Rebinding(binding, part, source);
            }
        }

        return null;
    }
}
