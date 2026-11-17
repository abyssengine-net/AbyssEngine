using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>One bus of a game's mix, as <c>settings/audio.json</c> holds it.</summary>
/// <param name="Id">Its identity, which stays with it as it is renamed: <see cref="AudioMix.Master"/> for Master.</param>
/// <param name="Name">What it is called, which a game's code names it by.</param>
public sealed record AudioBus(ulong Id, string Name)
{
    /// <summary>Its fader, in decibels, from <see cref="AudioMix.LeastVolume"/> to <see cref="AudioMix.MostVolume"/>.</summary>
    public float Volume { get; init; }

    /// <summary>Whether it is muted.</summary>
    public bool Mute { get; init; }

    /// <summary>Whether it is soloed: while any bus is, only those on a soloed bus's way to the speakers are heard.</summary>
    public bool Solo { get; init; }

    /// <summary>The bus it sends to, one before it; Master's is never read, it sending to the speakers.</summary>
    public ulong Send { get; init; }

    /// <summary>Whether its effects are bypassed: each turned dry.</summary>
    public bool Bypass { get; init; }

    /// <summary>Its effects, in the order they run before its fader.</summary>
    public IReadOnlyList<BusEffect> Effects { get; init; } = [];

    /// <summary>
    /// Whether its sounds, and those of every bus that sends to it, follow the game's time scale:
    /// played at their pitch times the scale, held while it is zero. Off, they play at their own
    /// speed whatever the game's time does — music, and an interface's sounds.
    /// </summary>
    public bool FollowsTimeScale { get; init; }

    /// <summary>Whether two are the same bus, as it is now: every setting, and each effect.</summary>
    public bool Equals(AudioBus? other) =>
        other is not null
        && (Id, Name, Volume, Mute, Solo, Send, Bypass, FollowsTimeScale) == (other.Id, other.Name, other.Volume, other.Mute, other.Solo, other.Send, other.Bypass, other.FollowsTimeScale)
        && Effects.SequenceEqual(other.Effects);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(HashCode.Combine(Id, Name, Volume, Mute, Solo, Send, Bypass, FollowsTimeScale), Effects.Count);
}

/// <summary>
/// A game's mix: its buses, as the Audio tab lays them out — <c>settings/audio.json</c> beside the
/// game's assets.
/// </summary>
/// <remarks>
/// <para>
/// <b>Master first</b>, sending to the speakers; every other bus sends to Master or to a bus before
/// it, so a sound played on one is mixed through it, through each it sends to, and through Master.
/// A bus is known by an identity the editor gives it, which an Audio Source's Output keeps and
/// which stays with it as it is renamed; a game's code names a bus by its name
/// (<see cref="PlayOptions.Bus"/>, <see cref="WorldAudio.SetBusVolume"/>).
/// </para>
/// <para>
/// A game with no <c>audio.json</c> has Master alone. The engine checks a mix as this does, so one
/// this reads is one it plays (<c>abyss_core::audio::bus</c>).
/// </para>
/// <para>
/// <b>An identity is never given twice</b>: the file keeps the next one to give, so a bus added
/// after one was taken away is not the bus an Audio Source that played on the old one names. That
/// source plays on Master, as a sound on a bus the mix has not does.
/// </para>
/// </remarks>
public sealed class AudioMix
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "audio.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/audio.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads: 2 since a bus has effects.</summary>
    public const int CurrentVersion = 2;

    /// <summary>Master's identity.</summary>
    public const ulong Master = 0;

    /// <summary>The quietest a fader goes, in decibels.</summary>
    public const float LeastVolume = -80f;

    /// <summary>The loudest a fader goes, in decibels.</summary>
    public const float MostVolume = 6f;

    /// <summary>What a bus added is called, a number after it where that is taken.</summary>
    public const string NewBusName = "New Bus";

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly List<AudioBus> _buses;
    private ulong _next;

    /// <summary>Master alone, at zero decibels: the mix of a game that has said nothing of one.</summary>
    public AudioMix()
        : this([new AudioBus(Master, "Master")], 1)
    {
    }

    private AudioMix(List<AudioBus> buses, ulong next)
    {
        _buses = buses;
        _next = Math.Max(next, buses.Max(bus => bus.Id) + 1);
    }

    /// <summary>Its buses, in their order, Master first.</summary>
    public IReadOnlyList<AudioBus> Buses => _buses;

    /// <summary>Where a game keeps it: <c>settings/audio.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's mix; Master alone for one with no <c>audio.json</c>.</summary>
    /// <exception cref="FormatException">The file is not a mix this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static AudioMix Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new AudioMix();
    }

    /// <summary>A mix from its text.</summary>
    /// <exception cref="FormatException">It is not a mix this build reads, saying why.</exception>
    public static AudioMix Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssAudio", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of a mix it is (\"abyssAudio\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            if (!root.TryGetProperty("buses", out JsonElement written) || written.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException("it has no buses");
            }

            var buses = new List<AudioBus>();
            foreach (JsonElement bus in written.EnumerateArray())
            {
                buses.Add(new AudioBus(bus.GetProperty("id").GetUInt64(), bus.GetProperty("name").GetString() ?? string.Empty)
                {
                    Volume = bus.TryGetProperty("volume", out JsonElement volume) ? volume.GetSingle() : 0f,
                    Mute = bus.TryGetProperty("mute", out JsonElement mute) && mute.GetBoolean(),
                    Solo = bus.TryGetProperty("solo", out JsonElement solo) && solo.GetBoolean(),
                    Send = bus.TryGetProperty("send", out JsonElement send) ? send.GetUInt64() : Master,
                    Bypass = bus.TryGetProperty("bypass", out JsonElement bypass) && bypass.GetBoolean(),
                    FollowsTimeScale = bus.TryGetProperty("followsTimeScale", out JsonElement timed) && timed.GetBoolean(),
                    Effects = bus.TryGetProperty("effects", out JsonElement effects)
                        ? [.. effects.EnumerateArray().Select((effect, at) => ReadEffect(effect, bus, at))]
                        : [],
                });
            }

            if (Problem(buses) is { } problem)
            {
                throw new FormatException(problem);
            }

            ulong next = root.TryGetProperty("next", out JsonElement given) ? given.GetUInt64() : 0;
            return new AudioMix(buses, next);
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new FormatException($"it is not a mix: {refused.Message}", refused);
        }
    }

    /// <summary>
    /// An effect as the file holds it — <c>{"kind": "lowPass", "on": false, "cutoff": 2400}</c>,
    /// a setting it leaves out where it starts and one out of its range kept to it — refused as the
    /// engine refuses it: no kind or one there is not, a setting its kind has not, or no number or
    /// no choice of its.
    /// </summary>
    private static BusEffect ReadEffect(JsonElement effect, JsonElement bus, int at)
    {
        string where = $"{bus.GetProperty("name").GetString()}'s effect {at}";
        if (effect.ValueKind != JsonValueKind.Object || !effect.TryGetProperty("kind", out JsonElement key) || key.ValueKind != JsonValueKind.String)
        {
            throw new FormatException($"{where} says no kind");
        }

        BusEffectType type = BusEffects.Keyed(key.GetString()!) ?? throw new FormatException($"{where}: {key.GetString()} is no kind of effect");
        var read = new BusEffect(type.Kind);
        foreach (JsonProperty property in effect.EnumerateObject())
        {
            if (property.Name == "kind")
            {
                continue;
            }

            if (property.Name == "on")
            {
                if (property.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    throw new FormatException($"{where}: its on is no tick");
                }

                read = read with { On = property.Value.GetBoolean() };
                continue;
            }

            BusEffectField field = type.Fields.FirstOrDefault(each => each.Key == property.Name)
                ?? throw new FormatException($"{where}: {type.Name} has no {property.Name}");
            float? amount = field.IsChoice
                ? property.Value.ValueKind == JsonValueKind.String && Array.IndexOf([.. field.ChoiceKeys], property.Value.GetString()) is var choice and >= 0 ? choice : null
                : property.Value.ValueKind == JsonValueKind.Number && property.Value.GetSingle() is var number && float.IsFinite(number) ? number : null;
            read = read.With(field.Value, amount ?? throw new FormatException($"{where}: its {property.Name} is not one it can be"));
        }

        return read;
    }

    /// <summary>
    /// What is wrong with <paramref name="buses"/> as a mix, as the engine says it: Master not first,
    /// two buses of one identity or one name, one with no name, one sending to a bus not before it,
    /// or a volume that is no number; null for nothing.
    /// </summary>
    private static string? Problem(List<AudioBus> buses)
    {
        if (buses.Count == 0 || buses[0].Id != Master)
        {
            return "its first bus is not Master, of identity zero";
        }

        for (int at = 0; at < buses.Count; at++)
        {
            AudioBus bus = buses[at];
            List<AudioBus> before = buses[..at];
            if (bus.Name.Trim().Length == 0)
            {
                return $"bus {bus.Id} has no name";
            }

            if (before.Exists(other => other.Id == bus.Id))
            {
                return $"two buses are {bus.Id}";
            }

            if (before.Exists(other => other.Name == bus.Name))
            {
                return $"two buses are called {bus.Name}";
            }

            if (at > 0 && !before.Exists(other => other.Id == bus.Send))
            {
                return $"{bus.Name} sends to {bus.Send}, which is no bus before it";
            }

            if (!float.IsFinite(bus.Volume))
            {
                return $"{bus.Name}'s volume is no number";
            }
        }

        return null;
    }

    /// <summary>The mix as its file holds it, which the engine reads as it is: what each bus says that a bus does not start with.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssAudio", CurrentVersion);
            writer.WriteNumber("next", _next);
            writer.WriteStartArray("buses");
            foreach (AudioBus bus in _buses)
            {
                writer.WriteStartObject();
                writer.WriteNumber("id", bus.Id);
                writer.WriteString("name", bus.Name);
                if (bus.Volume != 0f)
                {
                    writer.WriteNumber("volume", bus.Volume);
                }

                if (bus.Mute)
                {
                    writer.WriteBoolean("mute", true);
                }

                if (bus.Solo)
                {
                    writer.WriteBoolean("solo", true);
                }

                if (bus.Id != Master)
                {
                    writer.WriteNumber("send", bus.Send);
                }

                if (bus.Bypass)
                {
                    writer.WriteBoolean("bypass", true);
                }

                if (bus.FollowsTimeScale)
                {
                    writer.WriteBoolean("followsTimeScale", true);
                }

                if (bus.Effects.Count > 0)
                {
                    writer.WriteStartArray("effects");
                    foreach (BusEffect effect in bus.Effects)
                    {
                        WriteEffect(writer, effect);
                    }

                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>An effect as the file holds it: its kind, <c>"on": false</c> where it is off, and every setting, a choice by its key.</summary>
    private static void WriteEffect(Utf8JsonWriter writer, BusEffect effect)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", effect.Type.Key);
        if (!effect.On)
        {
            writer.WriteBoolean("on", false);
        }

        for (int at = 0; at < effect.Values.Count; at++)
        {
            BusEffectField field = effect.Type.Fields[at];
            if (field.IsChoice)
            {
                writer.WriteString(field.Key, field.ChoiceKeys[(int)effect.Values[at]]);
            }
            else
            {
                writer.WriteNumber(field.Key, effect.Values[at]);
            }
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes the mix into a game's folder.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>A copy, to change without changing this.</summary>
    public AudioMix Copy() => new([.. _buses], _next);

    /// <summary>The bus of identity <paramref name="id"/>, or null.</summary>
    public AudioBus? Find(ulong id) => _buses.Find(bus => bus.Id == id);

    /// <summary>The bus called <paramref name="name"/>, or null; names are matched as they are written.</summary>
    public AudioBus? Named(string name) => _buses.Find(bus => bus.Name == name);

    /// <summary>
    /// Adds a bus after the others, sending to Master: <see cref="NewBusName"/>, or that and the first
    /// number after it no bus is called, under an identity no bus of the mix has had.
    /// </summary>
    /// <returns>The bus added.</returns>
    public AudioBus Add()
    {
        var added = new AudioBus(_next++, Free(NewBusName, null)) { Send = Master };
        _buses.Add(added);
        return added;
    }

    /// <summary>Takes a bus away — never Master — each bus that sent to it sending to Master.</summary>
    /// <returns>Whether there was such a bus to take away.</returns>
    public bool Remove(ulong id)
    {
        int at = _buses.FindIndex(bus => bus.Id == id);
        if (at <= 0)
        {
            return false;
        }

        _buses.RemoveAt(at);
        for (int other = at; other < _buses.Count; other++)
        {
            if (_buses[other].Send == id)
            {
                _buses[other] = _buses[other] with { Send = Master };
            }
        }

        return true;
    }

    /// <summary>
    /// Calls a bus <paramref name="name"/>, trimmed, and the first number after it no other bus is
    /// called where one is called that; a name of nothing but spaces leaves it as it was, and so does
    /// Master's, which is always Master.
    /// </summary>
    /// <returns>What it is called now.</returns>
    public string? Rename(ulong id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        string trimmed = name.Trim();
        int at = _buses.FindIndex(bus => bus.Id == id);
        if (at < 0)
        {
            return null;
        }

        if (at > 0 && trimmed.Length > 0 && trimmed != _buses[at].Name)
        {
            _buses[at] = _buses[at] with { Name = Free(trimmed, id) };
        }

        return _buses[at].Name;
    }

    /// <summary>Turns a bus's fader to <paramref name="volume"/> decibels, held between the least and the most it goes; a volume that is no number is the least.</summary>
    public void SetVolume(ulong id, float volume) =>
        Change(id, bus => bus with { Volume = float.IsNaN(volume) ? LeastVolume : Math.Clamp(volume, LeastVolume, MostVolume) });

    /// <summary>Mutes a bus, or lifts its mute.</summary>
    public void SetMute(ulong id, bool mute) => Change(id, bus => bus with { Mute = mute });

    /// <summary>Solos a bus, or lifts its solo.</summary>
    public void SetSolo(ulong id, bool solo) => Change(id, bus => bus with { Solo = solo });

    /// <summary>Has a bus send to <paramref name="send"/>, which must be one before it.</summary>
    /// <returns>Whether it could: a bus that is not Master, sending to one before it.</returns>
    public bool SetSend(ulong id, ulong send)
    {
        int at = _buses.FindIndex(bus => bus.Id == id);
        if (at <= 0 || !SendsFor(id).Any(bus => bus.Id == send))
        {
            return false;
        }

        _buses[at] = _buses[at] with { Send = send };
        return true;
    }

    /// <summary>The buses a bus may send to: every one before it, Master first; none for Master.</summary>
    public IEnumerable<AudioBus> SendsFor(ulong id)
    {
        int at = _buses.FindIndex(bus => bus.Id == id);
        return at <= 0 ? [] : _buses.Take(at);
    }

    /// <summary><paramref name="name"/>, or it and the first number from two after it that no bus but <paramref name="except"/> is called.</summary>
    private string Free(string name, ulong? except)
    {
        string attempt = name;
        for (int number = 2; _buses.Exists(bus => bus.Id != except && bus.Name == attempt); number++)
        {
            attempt = string.Create(CultureInfo.InvariantCulture, $"{name} {number}");
        }

        return attempt;
    }

    /// <summary>Bypasses a bus's effects, each turned dry, or lifts it.</summary>
    public void SetBypass(ulong id, bool bypass) => Change(id, bus => bus with { Bypass = bypass });

    /// <summary>Makes a bus's sounds, and those of the buses that send to it, follow the game's time scale, or play at their own speed.</summary>
    public void SetFollowsTimeScale(ulong id, bool follows) => Change(id, bus => bus with { FollowsTimeScale = follows });

    /// <summary>
    /// The bus a sound on bus <paramref name="id"/> follows the game's time scale through: the bus
    /// itself where it says so, or the nearest it sends to on its way to the speakers that does;
    /// null where none does, and for a bus there is not.
    /// </summary>
    public AudioBus? FollowsTimeScaleThrough(ulong id)
    {
        AudioBus? bus = Find(id);
        for (int step = 0; bus is not null && step <= Buses.Count; step++)
        {
            if (bus.FollowsTimeScale)
            {
                return bus;
            }

            if (bus.Id == Master)
            {
                return null;
            }

            bus = Find(bus.Send);
        }

        return null;
    }

    /// <summary>Adds an effect of <paramref name="kind"/> at the bottom of a bus's list, every setting where it starts.</summary>
    /// <returns>Where it is in the list, or -1 for a bus there is not.</returns>
    public int AddEffect(ulong id, BusEffectKind kind)
    {
        int at = -1;
        Change(id, bus =>
        {
            at = bus.Effects.Count;
            return bus with { Effects = [.. bus.Effects, new BusEffect(kind)] };
        });
        return at;
    }

    /// <summary>Takes a bus's effect <paramref name="index"/> away.</summary>
    /// <returns>Whether there was one.</returns>
    public bool RemoveEffect(ulong id, int index) =>
        Effects(id, index, effects => effects.RemoveAt(index));

    /// <summary>Moves a bus's effect from <paramref name="from"/> to <paramref name="to"/>, the others making room.</summary>
    /// <returns>Whether both places are in its list and differ.</returns>
    public bool MoveEffect(ulong id, int from, int to) =>
        from != to
        && Find(id) is { } bus && to >= 0 && to < bus.Effects.Count
        && Effects(id, from, effects =>
        {
            BusEffect moved = effects[from];
            effects.RemoveAt(from);
            effects.Insert(to, moved);
        });

    /// <summary>Ticks a bus's effect <paramref name="index"/> on, or off, turning it dry.</summary>
    /// <returns>Whether there was one.</returns>
    public bool SetEffectOn(ulong id, int index, bool on) =>
        Effects(id, index, effects => effects[index] = effects[index] with { On = on });

    /// <summary>Changes a setting of a bus's effect <paramref name="index"/>, kept to its range.</summary>
    /// <returns>Whether there was one with that setting, and the amount was a number.</returns>
    public bool SetEffectValue(ulong id, int index, BusEffectValue value, float amount) =>
        Find(id) is { } bus && index >= 0 && index < bus.Effects.Count
        && bus.Effects[index].Type.IndexOf(value) >= 0 && !float.IsNaN(amount)
        && Effects(id, index, effects => effects[index] = effects[index].With(value, amount));

    /// <summary>Puts every setting of a bus's effect <paramref name="index"/> back where a new one starts, keeping it on or off.</summary>
    /// <returns>Whether there was one.</returns>
    public bool ResetEffect(ulong id, int index) =>
        Effects(id, index, effects => effects[index] = new BusEffect(effects[index].Kind) with { On = effects[index].On });

    /// <summary>Changes a bus's list of effects as <paramref name="change"/> does, for an <paramref name="index"/> in it.</summary>
    private bool Effects(ulong id, int index, Action<List<BusEffect>> change)
    {
        if (Find(id) is not { } bus || index < 0 || index >= bus.Effects.Count)
        {
            return false;
        }

        List<BusEffect> effects = [.. bus.Effects];
        change(effects);
        Change(id, held => held with { Effects = effects });
        return true;
    }

    private void Change(ulong id, Func<AudioBus, AudioBus> change)
    {
        int at = _buses.FindIndex(bus => bus.Id == id);
        if (at >= 0)
        {
            _buses[at] = change(_buses[at]);
        }
    }
}
